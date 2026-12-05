using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Hora de publicación y margen de los comunicados por centro (script 0051) y, desde el 0127, por servicio del centro (ADR 0020, punto 18). Mismo patrón que SqlProcessDeadlineRepository: la versión es
/// el número de filas de historial del centro y al guardar se lee con UPDLOCK/HOLDLOCK para que dos guardados simultáneos no pasen ambos la comprobación. Todo servicio tiene su fila (scripts 0114 y
/// 0127); el horario de CJ (FamilyCommunicationScheduleSettings.Default) solo es el respaldo si faltara en un centro de un solo servicio. Leer y guardar los hace Administración del centro, comprobado en
/// la misma transacción; con varios servicios, la pantalla del horario por servicio llega con el PR B y hasta entonces se rechaza con FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES, sin leer ni
/// cambiar «el primero» (lectura del DPO, 6.9.4).
/// </summary>
public sealed class SqlFamilyCommunicationScheduleRepository(SqlConnectionFactory connections) : IFamilyCommunicationScheduleRepository
{
    public async Task<FamilyCommunicationScheduleView> ReadAsync(AccountAdministrationAccess access, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, null, access, ct);
        var settings = await ReadEffectiveAsync(connection, null, access.CenterId, ct);
        var history = (await connection.QueryAsync<HistoryRow>(new CommandDefinition("""
            SELECT hora_anterior AS PreviousTime, margen_anterior_minutos AS PreviousMargin, resumen_anterior_codigo AS PreviousSummary,
                   hora_nueva AS NewTime, margen_nuevo_minutos AS NewMargin, resumen_nuevo_codigo AS NewSummary,
                   CAST(CASE WHEN cambiado_por_cuenta_id = @AccountId THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount, cambiado_en AS ChangedAt
              FROM dbo.comunicados_horario_centro_historial
             WHERE centro_id = @CenterId
             ORDER BY cambiado_en DESC
            """, new { AccountId = access.AccountId.Value, CenterId = access.CenterId.Value }, cancellationToken: ct)))
            .Select(h => new FamilyCommunicationScheduleChange(
                Settings(h.PreviousTime, h.PreviousMargin, h.PreviousSummary), Settings(h.NewTime, h.NewMargin, h.NewSummary), h.ByCurrentAccount,
                new DateTimeOffset(DateTime.SpecifyKind(h.ChangedAt, DateTimeKind.Utc))))
            .ToList();
        return new FamilyCommunicationScheduleView(settings, history, history.Count);
    }

    public async Task<int> SaveAsync(
        AccountAdministrationAccess access, int expectedVersion, FamilyCommunicationScheduleSettings desired, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, transaction, access, ct);

        var version = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @CenterId
            """, new { CenterId = access.CenterId.Value }, transaction, cancellationToken: ct));
        if (version != expectedVersion)
        {
            throw new DomainValidationException("FAMILY_COMMUNICATION_SCHEDULE_REVISION_CONFLICT");
        }

        var service = await SingleServiceAsync(connection, transaction, access.CenterId, ct);
        var current = await ReadForServiceAsync(connection, transaction, access.CenterId, service, ct);
        if (current == desired)
        {
            return version;
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var parameters = new
        {
            CenterId = access.CenterId.Value, PreviousTime = current.PublicationTime.ToTimeSpan(), PreviousMargin = current.MarginMinutes,
            NewTime = desired.PublicationTime.ToTimeSpan(), NewMargin = desired.MarginMinutes, AccountId = access.AccountId.Value,
            PreviousSummary = current.SummaryFrequency.ToCode(), NewSummary = desired.SummaryFrequency.ToCode(),
            OccurredAt = occurredAt, Id = Guid.NewGuid(), AuditId = Guid.NewGuid(), Service = service.ToCode(),
        };
        // Todo servicio tiene su fila (scripts 0114 y 0127) y siempre queda una, también al volver al horario de siempre. La aplicación puede borrar e insertar en esta tabla pero no actualizar (0091): se
        // sustituye la fila del servicio dentro de la misma transacción. Las de servicios dados de baja se conservan.
        await connection.ExecuteAsync(new CommandDefinition("""
            DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId AND servicio_codigo = @Service;

            INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
            VALUES (@CenterId, @Service, @NewTime, @NewMargin, @NewSummary);

            INSERT INTO dbo.comunicados_horario_centro_historial
                (id, centro_id, servicio_codigo, hora_anterior, margen_anterior_minutos, resumen_anterior_codigo, hora_nueva, margen_nuevo_minutos, resumen_nuevo_codigo,
                 cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (@Id, @CenterId, @Service, @PreviousTime, @PreviousMargin, @PreviousSummary, @NewTime, @NewMargin, @NewSummary, @AccountId, 'ADMINISTRACION', @OccurredAt);

            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
            VALUES (@AuditId, @AccountId, 'ADMINISTRACION', @CenterId, 'FAMILY_COMMUNICATION_SCHEDULE', @CenterId, 'FAMILY_SCHEDULE_UPDATE', @OccurredAt);
            """, parameters, transaction, cancellationToken: ct));
        transaction.Commit();
        return version + 1;
    }

    public async Task<FamilyCommunicationScheduleSettings> GetEffectiveAsync(CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await ReadEffectiveAsync(connection, null, centerId, ct);
    }

    /// <summary>El horario de un centro de un solo servicio: el de la fila de ese servicio, o el de CJ si no la tuviera. Con varios servicios, FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES.</summary>
    internal static async Task<FamilyCommunicationScheduleSettings> ReadEffectiveAsync(
        IDbConnection connection, IDbTransaction? transaction, CenterId centerId, CancellationToken ct) =>
        await ReadForServiceAsync(connection, transaction, centerId, await SingleServiceAsync(connection, transaction, centerId, ct), ct);

    /// <summary>
    /// El horario que rige para una persona (ADR 0020, punto 18 y decisión 6 del 0127): el del servicio de la unidad de su ubicación abierta o, si no tiene (de baja), el de la unidad del episodio
    /// <paramref name="eventId"/>. Si no hay ninguna de las dos, el del único servicio del centro, que en un centro así es el de cualquiera de sus unidades; con varios, falla con
    /// FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE y nunca se usa el horario de CJ. Lo usan el cierre de un evento, dentro de su transacción, para fijar la hora del comunicado, y el resumen del Portal Familiar.
    /// </summary>
    internal static async Task<FamilyCommunicationScheduleSettings> ReadForResidentAsync(
        IDbConnection connection, IDbTransaction? transaction, CenterId centerId, Guid residentId, Guid? eventId, CancellationToken ct)
    {
        var code = await connection.ExecuteScalarAsync<string?>(new CommandDefinition("""
            SELECT COALESCE(
                (SELECT unit.tipo_de_servicio
                   FROM dbo.intervalos_ubicacion_residente location WITH (FORCESEEK (IX_rli_residente (residente_id)))
                   JOIN dbo.unidades unit ON unit.id = location.unidad_id AND unit.centro_id = location.centro_id
                  WHERE location.residente_id = @ResidentId AND location.centro_id = @CenterId AND location.vigente_hasta IS NULL),
                (SELECT unit.tipo_de_servicio
                   FROM dbo.eventos_asistenciales episode JOIN dbo.unidades unit ON unit.id = episode.unidad_id AND unit.centro_id = episode.centro_id
                  WHERE episode.id = @EventId AND episode.centro_id = @CenterId AND episode.residente_id = @ResidentId))
            """, new { CenterId = centerId.Value, ResidentId = residentId, EventId = eventId }, transaction, cancellationToken: ct));
        if (code is not null)
        {
            return await ReadForServiceAsync(connection, transaction, centerId, EnumCode.ParseCode<CenterServiceType>(code), ct);
        }

        var services = CenterServiceCodes.Parse(await ServiceCodesAsync(connection, transaction, centerId, ct));
        return services is [var only]
            ? await ReadForServiceAsync(connection, transaction, centerId, only, ct)
            : throw new DomainValidationException("FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE");
    }

    /// <summary>La fila de ese servicio. Si falta, el horario de CJ solo en un centro cuyo único servicio es ese; si no, FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE (lectura del DPO, 6.9.2).</summary>
    private static async Task<FamilyCommunicationScheduleSettings> ReadForServiceAsync(
        IDbConnection connection, IDbTransaction? transaction, CenterId centerId, CenterServiceType service, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<ScheduleRow>(new CommandDefinition("""
            SELECT hora_publicacion AS PublicationTime, margen_minutos AS Margin, resumen_frecuencia_codigo AS Summary
              FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId AND servicio_codigo = @Service
            """, new { CenterId = centerId.Value, Service = service.ToCode() }, transaction, cancellationToken: ct));
        if (row is not null)
        {
            return Settings(row.PublicationTime, row.Margin, row.Summary);
        }

        return CenterServiceCodes.Parse(await ServiceCodesAsync(connection, transaction, centerId, ct)) is [var only] && only == service
            ? FamilyCommunicationScheduleSettings.Default
            : throw new DomainValidationException("FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE");
    }

    /// <summary>El único servicio del centro; con varios (o ninguno), FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES.</summary>
    private static async Task<CenterServiceType> SingleServiceAsync(IDbConnection connection, IDbTransaction? transaction, CenterId centerId, CancellationToken ct) =>
        CenterServiceCodes.Single(await ServiceCodesAsync(connection, transaction, centerId, ct))
        ?? throw new DomainValidationException("FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES");

    private static Task<string?> ServiceCodesAsync(IDbConnection connection, IDbTransaction? transaction, CenterId centerId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            $"SELECT {CenterServiceCodes.ListSql} FROM dbo.centros center WHERE center.id = @CenterId", new { CenterId = centerId.Value }, transaction, cancellationToken: ct));

    private static FamilyCommunicationScheduleSettings Settings(TimeSpan time, int marginMinutes, string summaryCode) =>
        new(TimeOnly.FromTimeSpan(time), TimeSpan.FromMinutes(marginMinutes), EnumCode.ParseCode<FamilyCommunicationSummaryFrequency>(summaryCode));

    private sealed record ScheduleRow(TimeSpan PublicationTime, int Margin, string Summary);

    private sealed record HistoryRow(
        TimeSpan PreviousTime, int PreviousMargin, string PreviousSummary, TimeSpan NewTime, int NewMargin, string NewSummary, bool ByCurrentAccount,
        DateTime ChangedAt);
}
