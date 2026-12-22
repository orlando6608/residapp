using System.Diagnostics;
using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Escribe el latido de las tareas (script 0143): una fila por tarea que cada vuelta sobrescribe, nunca historia. Va por la conexión principal de la aplicación SIN contexto de
/// ámbito (una <see cref="SqlConnectionFactory"/> sin inquilino: ni sujeto ni centro), porque el rol de las tareas no tiene permiso sobre la tabla. No se audita.
/// </summary>
public sealed class SqlTaskHeartbeatWriter(SqlConnectionFactory connections) : ITaskHeartbeatWriter
{
    public async Task WriteAsync(TaskRun run, CancellationToken ct = default)
    {
        // DATETIME2(0) redondea: las 18:59:59.6 se guardarían como las 19:00:00, fuera de la franja. Se corta al segundo.
        var at = new DateTime(run.At.UtcTicks - run.At.UtcTicks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
        using var connection = await connections.OpenAsync(ct);
        // UPDLOCK y HOLDLOCK: dos copias de la aplicación que estrenan la fila a la vez no chocan con la clave primaria.
        await connection.ExecuteAsync(new CommandDefinition("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            UPDATE dbo.latidos_tareas WITH (UPDLOCK, HOLDLOCK)
               SET estado = @State, ultima_vuelta_en = @At, duracion_ms = @DurationMs, tipo_excepcion = @ExceptionType,
                   ultima_correcta_en = CASE WHEN @State = N'CORRECTA' THEN @At ELSE ultima_correcta_en END,
                   ultima_correcta_franja_en = CASE WHEN @InWindow = 1 THEN @At ELSE ultima_correcta_franja_en END
             WHERE tarea = @Task;
            IF @@ROWCOUNT = 0
                INSERT INTO dbo.latidos_tareas (tarea, estado, ultima_vuelta_en, ultima_correcta_en, duracion_ms, tipo_excepcion, ultima_correcta_franja_en)
                VALUES (@Task, @State, @At, CASE WHEN @State = N'CORRECTA' THEN @At END, @DurationMs, @ExceptionType, CASE WHEN @InWindow = 1 THEN @At END);
            COMMIT TRANSACTION;
            """, new
        {
            Task = run.Task.ToCode(), State = run.State.ToCode(), At = at, run.DurationMs,
            ExceptionType = run.State == TaskRunState.Failed ? run.ExceptionType ?? TaskRuns.OmittedType : null,
            InWindow = run.State == TaskRunState.Succeeded && run.InWindow && TaskRuns.HasWindow(run.Task),
        }, cancellationToken: ct));
    }
}

/// <summary>Lo que lee «Operación técnica» de Plataforma. Antes de cada lectura comprueba en la base que quien la pide sigue siendo Plataforma.</summary>
public sealed class SqlPlatformOperations(SqlConnectionFactory connections) : IPlatformOperationsReader
{
    public async Task<IReadOnlyList<TaskHeartbeat>> ReadHeartbeatsAsync(PlatformAccess access, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        var rows = await connection.QueryAsync<HeartbeatRow>(new CommandDefinition("""
            SELECT tarea AS Task, estado AS State, ultima_vuelta_en AS LastRunAt, ultima_correcta_en AS LastSuccessAt, duracion_ms AS DurationMs,
                   tipo_excepcion AS ExceptionType, ultima_correcta_franja_en AS LastSuccessInWindowAt
              FROM dbo.latidos_tareas
            """, cancellationToken: ct));
        return rows.Select(row => new TaskHeartbeat(
            EnumCode.ParseCode<BackgroundTask>(row.Task), EnumCode.ParseCode<TaskRunState>(row.State), Utc(row.LastRunAt), row.LastSuccessAt is { } success ? Utc(success) : null,
            row.DurationMs, row.ExceptionType, row.LastSuccessInWindowAt is { } inWindow ? Utc(inWindow) : null)).ToList();
    }

    public async Task<DatabasePing> PingAsync(PlatformAccess access, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        var started = Stopwatch.GetTimestamp();
        await connection.ExecuteScalarAsync<int>(new CommandDefinition("SELECT 1", cancellationToken: ct));
        return new DatabasePing((int)Math.Min(int.MaxValue, Math.Round(Stopwatch.GetElapsedTime(started).TotalMilliseconds)));
    }

    public async Task<IReadOnlyList<PlatformCenterModuleChange>> ListLastModuleChangesAsync(PlatformAccess access, string moduleCode, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        var rows = await connection.QueryAsync<ModuleRow>(new CommandDefinition("""
            SELECT center.nombre_visible AS CenterName, change.numero AS Number, change.estado_codigo AS State,
                   CAST(change.vigente_desde AS DATETIME2(0)) AS ValidFrom, CAST(change.vigente_hasta AS DATETIME2(0)) AS ValidUntil
              FROM dbo.modulos_centro change
              JOIN dbo.centros center ON center.id = change.centro_id AND center.estado = 'ACTIVE' AND center.id <> @PlatformCenterId
             WHERE change.modulo_codigo = @ModuleCode
               AND change.numero = (SELECT MAX(other.numero) FROM dbo.modulos_centro other WHERE other.centro_id = change.centro_id AND other.modulo_codigo = change.modulo_codigo)
             ORDER BY center.nombre_visible, center.codigo
            """, new { ModuleCode = moduleCode, PlatformCenterId = PlatformCenter.Id }, cancellationToken: ct));
        return rows.Select(row => new PlatformCenterModuleChange(row.CenterName, new CenterModuleChange(
            row.Number, row.State == "ACTIVE", row.ValidFrom is { } from ? DateOnly.FromDateTime(from) : null,
            row.ValidUntil is { } until ? DateOnly.FromDateTime(until) : null))).ToList();
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed class HeartbeatRow
    {
        public string Task { get; set; } = "";

        public string State { get; set; } = "";

        public DateTime LastRunAt { get; set; }

        public DateTime? LastSuccessAt { get; set; }

        public int? DurationMs { get; set; }

        public string? ExceptionType { get; set; }

        public DateTime? LastSuccessInWindowAt { get; set; }
    }

    private sealed class ModuleRow
    {
        public string CenterName { get; set; } = "";

        public int Number { get; set; }

        public string State { get; set; } = "";

        public DateTime? ValidFrom { get; set; }

        public DateTime? ValidUntil { get; set; }
    }
}
