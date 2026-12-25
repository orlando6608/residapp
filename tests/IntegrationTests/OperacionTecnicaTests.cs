using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Plataforma «Operación técnica» contra la base (script 0143; lecturas de dpo-residapp del 2026-11-19 y del 2026-12-22): el latido de una tarea se sobrescribe y se relee, la base
/// rechaza un tipo de excepción que no es un nombre de clase y la franja en una tarea que no la tiene, la tabla no lleva nada de personas ni centros, el rol de las tareas no tiene nada
/// sobre ella y R5 lee el último cambio del dictado de cada centro activo. La base la comparten otras pruebas, y las tareas de las pruebas funcionales anotan su latido cada minuto:
/// aquí solo se tocan las filas de las dos purgas, que esas pruebas quitan.
/// </summary>
public class OperacionTecnicaTests
{
    private sealed class Settings(bool activateAll = false, bool thirdPartyConfigured = false) : IModuleSettings
    {
        public bool ActivateAll => activateAll;

        public bool IsThirdPartyConfigured(string moduleCode) => thirdPartyConfigured;
    }

    private sealed record Operator(string Subject, PlatformAccess Access, PlatformQuery Query);

    private static async Task<Operator> CreateOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var subject = $"test-optec-{Guid.NewGuid():N}"[..28];
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scopeId, @accountId, @platform, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject, scopeId, platform = PlatformCenter.Id });
        return new Operator(subject, new PlatformAccess(scopeId, AccountId.From(accountId)), new PlatformQuery(scopeId, CenterId.From(PlatformCenter.Id)));
    }

    private static SqlPlatformOperations Reader(string subject) => new(TestDatabase.PlatformFactoryFor(subject));

    private static PlatformOperationsApplicationService Service(string subject, IModuleSettings settings, bool development = false) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(subject), Reader(subject), settings, new FakeEnvironmentMarker(development),
        TimeProvider.System);

    private static async Task<TaskHeartbeat> RowAsync(Operator op, BackgroundTask task) =>
        (await Reader(op.Subject).ReadHeartbeatsAsync(op.Access)).Single(b => b.Task == task);

    private static DateTimeOffset Seconds(DateTimeOffset at) => new(at.UtcTicks - at.UtcTicks % TimeSpan.TicksPerSecond, TimeSpan.Zero);

    [Fact]
    public async Task El_latido_se_sobrescribe_conserva_la_ultima_correcta_y_solo_guarda_el_tipo_del_error()
    {
        var op = await CreateOperatorAsync();
        var writer = new SqlTaskHeartbeatWriter(TestDatabase.ConnectionFactory);
        var task = BackgroundTask.AccessCodePurge;
        var ok = DateTimeOffset.UtcNow.AddMinutes(-3);

        // Una tarea sin franja no guarda la franja aunque se le pida.
        await writer.WriteAsync(new TaskRun(task, TaskRunState.Succeeded, ok, 12, null, InWindow: true));
        var first = await RowAsync(op, task);
        Assert.Equal((TaskRunState.Succeeded, Seconds(ok), Seconds(ok), 12, (string?)null, (DateTimeOffset?)null),
            (first.State, first.LastRunAt, first.LastSuccessAt, first.DurationMs, first.ExceptionType, first.LastSuccessInWindowAt));

        var failed = ok.AddMinutes(1);
        await writer.WriteAsync(new TaskRun(task, TaskRunState.Failed, failed, 40, "SqlException", false));
        var second = await RowAsync(op, task);
        Assert.Equal((TaskRunState.Failed, Seconds(failed), Seconds(ok), 40, "SqlException"),
            (second.State, second.LastRunAt, second.LastSuccessAt, second.DurationMs, second.ExceptionType));

        // Apagada: sin duración ni tipo; la última correcta sigue siendo la de antes.
        var off = failed.AddMinutes(1);
        await writer.WriteAsync(new TaskRun(task, TaskRunState.Off, off, null, "SqlException", false));
        var third = await RowAsync(op, task);
        Assert.Equal((TaskRunState.Off, Seconds(off), Seconds(ok), (int?)null, (string?)null), (third.State, third.LastRunAt, third.LastSuccessAt, third.DurationMs, third.ExceptionType));

        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.latidos_tareas WHERE tarea = N'PURGA_CODIGOS_ACCESO'"));
    }

    [Fact]
    public async Task Las_18_59_59_y_medio_se_guardan_dentro_de_la_franja()
    {
        // DATETIME2(0) redondea al segundo: sin cortar la fracción, una vuelta a las 18:59:59.6 (19:00 al guardarla) quedaría fuera de la franja que la hizo contar.
        var op = await CreateOperatorAsync();
        var writer = new SqlTaskHeartbeatWriter(TestDatabase.ConnectionFactory);
        var at = new DateTimeOffset(2026, 12, 22, 17, 59, 59, 600, TimeSpan.Zero); // las 18:59:59.6 de Madrid (invierno)
        Assert.True(TaskRuns.InWindow(BackgroundTask.Reminder, at));

        // RECORDATORIO_CITA lo escriben las tareas de las pruebas funcionales: se comprueba la columna dentro de una transacción que se deshace.
        using var connection = new SqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("""
            DELETE FROM dbo.latidos_tareas WHERE tarea = N'PURGA_ENVIOS_CORREO';
            INSERT INTO dbo.latidos_tareas (tarea, estado, ultima_vuelta_en, ultima_correcta_en) VALUES (N'PURGA_ENVIOS_CORREO', N'CORRECTA', @at, @at);
            """, new { at = at.UtcDateTime }, transaction);
        var stored = await connection.ExecuteScalarAsync<DateTime>("SELECT ultima_vuelta_en FROM dbo.latidos_tareas WHERE tarea = N'PURGA_ENVIOS_CORREO'", transaction: transaction);
        transaction.Rollback();
        Assert.Equal(new DateTime(2026, 12, 22, 18, 0, 0), stored); // sin cortar, la base lo redondea a las 19:00 de Madrid

        await writer.WriteAsync(new TaskRun(BackgroundTask.EmailLogPurge, TaskRunState.Succeeded, at, 1, null, false));
        Assert.Equal(new DateTimeOffset(2026, 12, 22, 17, 59, 59, TimeSpan.Zero), (await RowAsync(op, BackgroundTask.EmailLogPurge)).LastRunAt);
    }

    // Cada caso incumple una sola restricción, partiendo de una fila con error de tipo SqlException y sin última correcta.
    [Theory]
    [InlineData("tipo_excepcion = N'Residente Ana García: error'", "CK_latidos_tareas_tipo_caracteres")]
    [InlineData("tipo_excepcion = N'SqlException: timeout'", "CK_latidos_tareas_tipo_caracteres")]
    [InlineData("tipo_excepcion = N'Excepción'", "CK_latidos_tareas_tipo_caracteres")]
    [InlineData("tipo_excepcion = N''", "CK_latidos_tareas_tipo_caracteres")]
    [InlineData("estado = N'CORRECTA', ultima_correcta_en = SYSUTCDATETIME(), tipo_excepcion = N'SqlException'", "CK_latidos_tareas_tipo")]
    [InlineData("tipo_excepcion = NULL", "CK_latidos_tareas_tipo")]
    [InlineData("estado = N'CORRECTA', tipo_excepcion = NULL", "CK_latidos_tareas_correcta")]
    [InlineData("ultima_correcta_franja_en = SYSUTCDATETIME()", "CK_latidos_tareas_franja")]
    [InlineData("estado = N'OTRO', tipo_excepcion = NULL", "CK_latidos_tareas_estado")]
    [InlineData("duracion_ms = -1", "CK_latidos_tareas_duracion")]
    [InlineData("tarea = N'OTRA_TAREA'", "CK_latidos_tareas_tarea")]
    public async Task La_base_rechaza_lo_que_no_es_un_nombre_de_clase_y_la_franja_fuera_de_sus_dos_tareas(string assignment, string constraint)
    {
        var error = await UpdateRejectedAsync(assignment);
        Assert.Equal(547, error.Number); // conflicto con una restricción CHECK
        Assert.Contains($"\"{constraint}\"", error.Message);
    }

    [Fact]
    public async Task Un_tipo_de_mas_de_100_caracteres_no_cabe_en_la_columna()
    {
        var error = await UpdateRejectedAsync("tipo_excepcion = REPLICATE(N'A', 101)");
        Assert.Contains(error.Number, new[] { 2628, 8152 }); // se truncaría
    }

    /// <summary>CIERRE_AVISOS_SIN_RESOLVER no lo anota ningún servidor de las pruebas funcionales: se prueba en una transacción que se deshace.</summary>
    private static async Task<SqlException> UpdateRejectedAsync(string assignment)
    {
        using var connection = new SqlConnection(TestDatabase.ConnectionString);
        await connection.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("""
            DELETE FROM dbo.latidos_tareas WHERE tarea = N'CIERRE_AVISOS_SIN_RESOLVER';
            INSERT INTO dbo.latidos_tareas (tarea, estado, ultima_vuelta_en, tipo_excepcion) VALUES (N'CIERRE_AVISOS_SIN_RESOLVER', N'ERROR', SYSUTCDATETIME(), N'SqlException');
            """, transaction: transaction);

        var error = await Assert.ThrowsAsync<SqlException>(() =>
            connection.ExecuteAsync($"UPDATE dbo.latidos_tareas SET {assignment} WHERE tarea = N'CIERRE_AVISOS_SIN_RESOLVER'", transaction: transaction));
        transaction.Rollback();
        return error;
    }

    [Fact]
    public async Task El_error_de_una_clase_con_un_nombre_raro_se_guarda_como_omitido()
    {
        var op = await CreateOperatorAsync();
        var at = DateTimeOffset.UtcNow;
        await new SqlTaskHeartbeatWriter(TestDatabase.ConnectionFactory).WriteAsync(
            new TaskRun(BackgroundTask.AccessCodePurge, TaskRunState.Failed, at, 3, TaskRuns.ExceptionType(new Excepción()), false));

        var row = await RowAsync(op, BackgroundTask.AccessCodePurge);
        Assert.Equal((TaskRunState.Failed, Seconds(at), TaskRuns.OmittedType), (row.State, row.LastRunAt, row.ExceptionType));
    }

    [Fact]
    public void La_aplicacion_solo_guarda_el_nombre_corto_de_la_clase()
    {
        Assert.Equal("InvalidOperationException", TaskRuns.ExceptionType(new InvalidOperationException("Residente Ana García")));
        Assert.Equal(TaskRuns.OmittedType, TaskRuns.ExceptionType(new Excepción()));
    }

    private sealed class Excepción : Exception;

    [Fact]
    public async Task La_tabla_no_lleva_personas_centros_ni_mensajes_y_el_rol_de_las_tareas_no_tiene_nada_sobre_ella()
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var columns = (await connection.QueryAsync<string>(
            "SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.latidos_tareas') ORDER BY column_id")).ToList();
        Assert.Equal(["tarea", "estado", "ultima_vuelta_en", "ultima_correcta_en", "duracion_ms", "tipo_excepcion", "ultima_correcta_franja_en"], columns);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.identity_columns WHERE object_id = OBJECT_ID(N'dbo.latidos_tareas')"));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT temporal_type FROM sys.tables WHERE object_id = OBJECT_ID(N'dbo.latidos_tareas')"));

        var tasks = (await connection.QueryAsync<(string Permission, string State)>("""
            SELECT permission_name, state_desc FROM sys.database_permissions
             WHERE class = 1 AND major_id = OBJECT_ID(N'dbo.latidos_tareas') AND grantee_principal_id = DATABASE_PRINCIPAL_ID(N'residapp_tareas')
            """)).ToList();
        Assert.Equal(["DELETE", "INSERT", "SELECT", "UPDATE"], tasks.Select(p => p.Permission).Order());
        Assert.All(tasks, p => Assert.Equal("DENY", p.State));
    }

    [Fact]
    public async Task Solo_Plataforma_lee_el_latido()
    {
        var administration = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            Reader(administration.ExternalSubject).ReadHeartbeatsAsync(new PlatformAccess(administration.ProfileScopeId, administration.AccountId)));
        await Assert.ThrowsAsync<AccessDeniedException>(() =>
            Reader(administration.ExternalSubject).PingAsync(new PlatformAccess(administration.ProfileScopeId, administration.AccountId)));

        var result = await Service(administration.ExternalSubject, new Settings()).ReadDictationWithoutKeyAsync(
            new PlatformQuery(administration.ProfileScopeId, administration.CenterId));
        Assert.Equal(ApplicationFailureCode.AccessDenied, result.Error?.Code);
    }

    [Theory]
    [InlineData("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @account")]
    [InlineData("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @account WHERE id = @scope")]
    public async Task Con_la_cuenta_suspendida_o_el_ambito_revocado_ya_no_se_lee_nada(string change)
    {
        var op = await CreateOperatorAsync();
        var reader = Reader(op.Subject);
        await reader.ReadHeartbeatsAsync(op.Access);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            Assert.Equal(1, await connection.ExecuteAsync(change, new { account = op.Access.AccountId.Value, scope = op.Access.ProfileScopeId }));
        }

        await Assert.ThrowsAsync<AccessDeniedException>(() => reader.ReadHeartbeatsAsync(op.Access));
        await Assert.ThrowsAsync<AccessDeniedException>(() => reader.PingAsync(op.Access));
        await Assert.ThrowsAsync<AccessDeniedException>(() => reader.ListLastModuleChangesAsync(op.Access, CenterModules.DictadoVoz));
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(op.Subject, new Settings()).ReadDictationWithoutKeyAsync(op.Query)).Error?.Code);
    }

    [Fact]
    public async Task R5_lee_el_ultimo_cambio_del_dictado_de_cada_centro_activo_y_su_vigencia()
    {
        var op = await CreateOperatorAsync();
        var active = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var disabled = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var expired = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var never = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var closed = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var today = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, CenterTime.Madrid).DateTime);
        await AddChangeAsync(op, active.CenterId, 1, "ACTIVE", today.AddDays(-5), today.AddDays(30));
        await AddChangeAsync(op, disabled.CenterId, 1, "ACTIVE", today.AddDays(-5), today.AddDays(30));
        await AddChangeAsync(op, disabled.CenterId, 2, "DISABLED", null, null);
        await AddChangeAsync(op, expired.CenterId, 1, "ACTIVE", today.AddDays(-30), today.AddDays(-1));
        await AddChangeAsync(op, closed.CenterId, 1, "ACTIVE", today.AddDays(-5), today.AddDays(30));
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.centros SET estado = 'INACTIVE' WHERE id = @id", new { id = closed.CenterId.Value });
        }

        var names = await NamesAsync(active, disabled, expired, never, closed);
        var result = await Service(op.Subject, new Settings()).ReadDictationWithoutKeyAsync(op.Query);

        Assert.True(result.Ok);
        Assert.False(result.Value!.ByDevelopmentSetting);
        Assert.Contains(names[0], result.Value.Centers);
        Assert.DoesNotContain(names[1], result.Value.Centers);
        Assert.DoesNotContain(names[2], result.Value.Centers);
        Assert.DoesNotContain(names[3], result.Value.Centers);
        Assert.DoesNotContain(names[4], result.Value.Centers);

        // Con la clave puesta no se mira nada; con el ajuste de desarrollo en una base de desarrollo, manda el ajuste (como CenterModuleAccess).
        Assert.Equal((false, 0), Shape(await Service(op.Subject, new Settings(thirdPartyConfigured: true)).ReadDictationWithoutKeyAsync(op.Query)));
        Assert.Equal((true, 0), Shape(await Service(op.Subject, new Settings(activateAll: true), development: true).ReadDictationWithoutKeyAsync(op.Query)));
        Assert.False((await Service(op.Subject, new Settings(activateAll: true), development: false).ReadDictationWithoutKeyAsync(op.Query)).Value!.ByDevelopmentSetting);
    }

    private static (bool, int) Shape(ApplicationResult<DictationWithoutKey> result) => (result.Value!.ByDevelopmentSetting, result.Value.Centers.Count);

    private static async Task<List<string>> NamesAsync(params SeededProfile[] profiles)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var names = new List<string>();
        foreach (var profile in profiles)
        {
            names.Add(await connection.ExecuteScalarAsync<string>("SELECT nombre_visible FROM dbo.centros WHERE id = @id", new { id = profile.CenterId.Value }) ?? "");
        }

        return names;
    }

    private static async Task AddChangeAsync(Operator op, CenterId center, int number, string state, DateOnly? from, DateOnly? until)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.modulos_centro
                (id, centro_id, modulo_codigo, numero, estado_codigo, vigente_desde, vigente_hasta, referencia_anexo, version_anexo, version_ficha, condiciones_codigos,
                 motivo_baja_codigo, solicitud_recibida_en, canal_codigo, referencia_solicitud, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @center, 'DICTADO_VOZ', @number, @state, @from, @until,
                    CASE WHEN @state = 'ACTIVE' THEN 'ANX-OPTEC' END, CASE WHEN @state = 'ACTIVE' THEN '1' END, CASE WHEN @state = 'ACTIVE' THEN '1' END,
                    CASE WHEN @state = 'ACTIVE' THEN 'A' END, CASE WHEN @state = 'DISABLED' THEN 'FIN_CONTRATO' END,
                    SYSUTCDATETIME(), 'CORREO', CONCAT('SOL-OPTEC-', @number), @actor, 'PLATAFORMA', SYSUTCDATETIME())
            """, new
        {
            center = center.Value, number, state, from = from?.ToDateTime(TimeOnly.MinValue), until = until?.ToDateTime(TimeOnly.MinValue), actor = op.Access.AccountId.Value,
        });
    }

    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }
}
