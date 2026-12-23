using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Audit;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Supervision;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Tipo de servicio del centro (ADR 0017, script 0113; desde el 0126, ADR 0020): se elige al crear el centro, queda en la lista <c>servicios_centro</c> y como línea 1 de su constancia
/// (<c>servicios_centro_constancia</c>), y su unidad nace con ese tipo y su línea de alta (<c>tipos_servicio_unidad</c>). Después solo Plataforma corrige un error de alta con el centro sin personas,
/// por el procedimiento <c>corregir_servicio_centro</c> (única vía: la aplicación no puede escribir la lista ni el tipo de las unidades), que cambia también sus unidades. La constancia anterior al
/// 0126 (<c>tipos_servicio_centro</c>) se conserva y ya no admite filas. Estas pruebas abren las conexiones con el contexto de sesión de
/// producción (la fábrica con tenant), porque el procedimiento comprueba por sí mismo el ámbito de Plataforma, y las llamadas a mano se hacen suplantando a un usuario como el real de la aplicación.
/// Va en la colección <c>AvisoCambioCita</c> porque una de ellas deja la corrección parada unos segundos con bloqueos sobre la fila del centro, y las pruebas de esa colección recorren todos los centros
/// (<c>reservar_avisos_citas_externas_en</c>): en paralelo, una de ellas era la víctima de un interbloqueo (1205) y fallaba la CI.
/// </summary>
[Collection("AvisoCambioCita")]
public class TipoServicioCentroTests
{
    private const string AppUser = "residapp_tipo_servicio_test";

    private sealed class FixedTenant(TenantScope? scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult(scope);
    }

    private sealed class FixedIdentity(string externalSubject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
            Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
    }

    private sealed record Operator(string ExternalSubject, AccountId AccountId, Guid ProfileScopeId);

    private sealed record NewCenter(Guid CenterId, string AdminSubject, Guid AdminAccountId);

    // Una sola vez por proceso: cambiar la pertenencia a roles mientras otras pruebas consultan puede bloquearlas.
    private static readonly Lazy<Task> AppUserCreated = new(async () =>
    {
        using var admin = await TestDatabase.ConnectionFactory.OpenAsync();
        await admin.ExecuteAsync($"""
            IF DATABASE_PRINCIPAL_ID(N'{AppUser}') IS NULL CREATE USER {AppUser} WITHOUT LOGIN;
            IF IS_ROLEMEMBER(N'db_datareader', N'{AppUser}') = 0 ALTER ROLE db_datareader ADD MEMBER {AppUser};
            IF IS_ROLEMEMBER(N'residapp_aplicacion', N'{AppUser}') = 0 ALTER ROLE residapp_aplicacion ADD MEMBER {AppUser};
            """);
    });

    private static async Task<Operator> CreateOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var subject = $"test-tipo-{Guid.NewGuid():N}"[..28];
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Operador de tipos de servicio', 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject, profileScopeId, centerId = PlatformCenter.Id });
        return new Operator(subject, AccountId.From(accountId), profileScopeId);
    }

    private static TenantScope ScopeOf(Operator op) => new(op.ExternalSubject, op.ProfileScopeId);

    private static SqlConnectionFactory FactoryFor(Operator op) => new(TestDatabase.ConnectionString, new FixedTenant(ScopeOf(op)));

    private static PlatformApplicationService BuildPlatform(Operator op)
    {
        var factory = FactoryFor(op);
        return new PlatformApplicationService(
            new SqlProfileScopeDirectoryProvider(factory), new FixedIdentity(op.ExternalSubject), new SqlPlatformCenterDirectory(factory), new SqlPlatformCenterRepository(factory, TestDatabase.SessionPolicy),
            new SqlAccessInvitationRepository(factory), new SqlCenterModuleRepository(factory), TimeProvider.System, new SqlCenterTimeZones(factory), new SqlCenterTimeZones(factory),
            new SqlCenterServiceTypes(factory));
    }

    private static string Code() => $"tip-{Guid.NewGuid():N}"[..20];

    private static CreateCenterCommand CreateCommand(Operator op, Guid centerId, string adminSubject, CenterServiceType? type) => new(
        op.ProfileScopeId, CenterId.From(PlatformCenter.Id), centerId, Code(), "Centro de tipos (ficticio)", Code(), "Sala 1", adminSubject, "Admin Nuevo", TipoDeServicio: type);

    private static async Task<NewCenter> CreateCenterAsync(Operator op, PlatformApplicationService service, CenterServiceType type)
    {
        var centerId = Guid.NewGuid();
        var adminSubject = $"test-adm-{Guid.NewGuid():N}"[..28];
        var created = await service.CreateCenterAsync(CreateCommand(op, centerId, adminSubject, type));
        Assert.True(created.Ok, created.Error?.Message);
        return new NewCenter(centerId, adminSubject, await ScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @adminSubject", new { adminSubject }));
    }

    private static PlatformCenterQuery QueryOf(Operator op, Guid centerId) => new(op.ProfileScopeId, CenterId.From(PlatformCenter.Id), CenterId.From(centerId));

    private static ChangeCenterServiceTypeCommand ChangeOf(Operator op, Guid centerId, CenterServiceType? type) =>
        new(op.ProfileScopeId, CenterId.From(PlatformCenter.Id), CenterId.From(centerId), type);

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado");
    }

    /// <summary>El servicio del centro en la lista (hasta el 0127, uno por centro); falla si no tiene ninguno.</summary>
    private static Task<string> TypeOfAsync(Guid centerId) => ScalarAsync<string>("SELECT servicio_codigo FROM dbo.servicios_centro WHERE centro_id = @centerId", new { centerId });

    /// <summary>Las líneas de la constancia del centro en una cadena, por orden: momento, primero la que deja de estar vigente, servicio y número.</summary>
    private static Task<string> ServiceLinesAsync(Guid centerId) => ScalarAsync<string>("""
        SELECT ISNULL(STRING_AGG(CONCAT(servicio_codigo, '|', numero, '|', CAST(vigente AS INT), '|', motivo_codigo, '|', cambiado_por_perfil), ';')
                      WITHIN GROUP (ORDER BY cambiado_en, vigente, servicio_codigo, numero), N'')
          FROM dbo.servicios_centro_constancia WHERE centro_id = @centerId
        """, new { centerId });

    /// <summary>El tipo de cada unidad del centro y sus líneas de constancia (tipo y motivo, por número), ordenadas por código de unidad.</summary>
    private static Task<string> UnitTypesAsync(Guid centerId) => ScalarAsync<string>("""
        SELECT ISNULL(STRING_AGG(CONCAT(unit.tipo_de_servicio, ':', lines.lineas), ';') WITHIN GROUP (ORDER BY unit.codigo), N'')
          FROM dbo.unidades unit
         CROSS APPLY (SELECT ISNULL(STRING_AGG(CONCAT(h.numero, '|', h.tipo_codigo, '|', h.motivo_codigo, '|', h.cambiado_por_perfil), ',') WITHIN GROUP (ORDER BY h.numero), N'') AS lineas
                        FROM dbo.tipos_servicio_unidad h WHERE h.unidad_id = unit.id) lines
         WHERE unit.centro_id = @centerId
        """, new { centerId });

    private const string InsertResident = """
        INSERT INTO dbo.residentes (id, centro_id, nombre_visible, fecha_nacimiento, fecha_ingreso, sexo_documentado_codigo, estado, creado_en, creado_por_cuenta_id, creado_por_perfil)
        VALUES (NEWID(), @centerId, N'Persona ficticia de tipos', '1940-01-01', '2026-01-01', 'female', 'ACTIVE', SYSUTCDATETIME(), @accountId, 'ADMINISTRACION')
        """;

    private static async Task AddResidentAsync(Guid centerId, Guid accountId)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(InsertResident, new { centerId, accountId });
    }

    private static async Task<SqlConnection> OpenAsAppUserAsync(TenantScope? scope)
    {
        await AppUserCreated.Value;
        // Sin pool y sin MARS: una conexión suplantada no vuelve bien al pool y EXECUTE AS falla con sesiones múltiples.
        var impersonable = new SqlConnectionStringBuilder(TestDatabase.ConnectionString) { Pooling = false, MultipleActiveResultSets = false }.ConnectionString;
        var connection = await new SqlConnectionFactory(impersonable, new FixedTenant(scope)).OpenAsync();
        await connection.ExecuteAsync($"EXECUTE AS USER = N'{AppUser}'");
        return connection;
    }

    private const string Correct = "EXEC dbo.corregir_servicio_centro @centerId, @type, @accountId";

    [Fact]
    public async Task Un_centro_nuevo_guarda_su_servicio_en_la_lista_y_como_linea_1_de_alta_con_su_unidad_del_mismo_tipo_y_un_reenvio_con_otro_tipo_se_rechaza()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var centerId = Guid.NewGuid();
        var adminSubject = $"test-adm-{Guid.NewGuid():N}"[..28];
        var code = Code();
        var unit = Code();
        CreateCenterCommand Create(CenterServiceType type) => new(
            op.ProfileScopeId, CenterId.From(PlatformCenter.Id), centerId, code, "Centro de Día (ficticio)", unit, "Sala 1", adminSubject, "Admin Nuevo", TipoDeServicio: type);

        var created = await service.CreateCenterAsync(Create(CenterServiceType.CentroDeDia));
        Assert.True(created.Ok, created.Error?.Message);

        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(centerId));
        Assert.Equal("CENTRO_DE_DIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(centerId));
        // La línea del centro no lleva petición (es el mismo acto que el alta) y la de la unidad es del mismo instante que la unidad.
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.servicios_centro_constancia
             WHERE centro_id = @centerId AND referencia_solicitud IS NULL AND canal_codigo IS NULL AND solicitud_recibida_en IS NULL
            """, new { centerId }));
        Assert.Equal("CENTRO_DE_DIA:1|CENTRO_DE_DIA|ALTA|PLATAFORMA", await UnitTypesAsync(centerId));
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.tipos_servicio_unidad h JOIN dbo.unidades u ON u.id = h.unidad_id
             WHERE h.centro_id = @centerId AND h.cambiado_en = u.creado_en AND h.cambiado_por_cuenta_id = @accountId
            """, new { centerId, accountId = op.AccountId.Value }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_centro WHERE centro_id = @centerId", new { centerId }));

        // El mismo envío repetido no lo duplica; con otro tipo es la misma petición con otros datos.
        Assert.True((await service.CreateCenterAsync(Create(CenterServiceType.CentroDeDia))).Ok);
        Assert.Equal("CENTRO_DE_DIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(centerId));
        Assert.Equal("CENTRO_DE_DIA:1|CENTRO_DE_DIA|ALTA|PLATAFORMA", await UnitTypesAsync(centerId));
        Assert.False((await service.CreateCenterAsync(Create(CenterServiceType.Residencia))).Ok);
        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(centerId));
    }

    [Fact]
    public async Task Sin_elegir_el_tipo_de_servicio_el_centro_no_se_crea()
    {
        var op = await CreateOperatorAsync();
        var centerId = Guid.NewGuid();

        var result = await BuildPlatform(op).CreateCenterAsync(CreateCommand(op, centerId, $"test-adm-{Guid.NewGuid():N}"[..28], null));

        Assert.False(result.Ok);
        Assert.Equal(ApplicationFailureCode.InvalidInput, result.Error!.Code);
        Assert.Equal("Elige el tipo de servicio: Residencia o Centro de Día.", result.Error.Message);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.centros WHERE id = @centerId", new { centerId }));
    }

    [Fact]
    public async Task Un_reenvio_del_alta_con_el_tipo_original_tras_corregirlo_se_rechaza_y_no_deshace_la_correccion()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var centerId = Guid.NewGuid();
        var adminSubject = $"test-adm-{Guid.NewGuid():N}"[..28];
        var code = Code();
        var unit = Code();
        CreateCenterCommand Create(CenterServiceType type) => new(
            op.ProfileScopeId, CenterId.From(PlatformCenter.Id), centerId, code, "Centro reenviado (ficticio)", unit, "Sala 1", adminSubject, "Admin Nuevo", TipoDeServicio: type);
        Assert.True((await service.CreateCenterAsync(Create(CenterServiceType.CentroDeDia))).Ok);
        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, centerId, CenterServiceType.Residencia))).Ok);

        // El navegador reenvía el formulario original (Centro de Día) con el mismo identificador de operación.
        var resent = await service.CreateCenterAsync(Create(CenterServiceType.CentroDeDia));

        Assert.False(resent.Ok);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(centerId));
        Assert.Equal("CENTRO_DE_DIA|1|1|ALTA_CENTRO|PLATAFORMA;CENTRO_DE_DIA|2|0|ERROR_DE_ALTA|PLATAFORMA;RESIDENCIA|1|1|ERROR_DE_ALTA|PLATAFORMA", await ServiceLinesAsync(centerId));
        Assert.Equal("RESIDENCIA:1|CENTRO_DE_DIA|ALTA|PLATAFORMA,2|RESIDENCIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(centerId));
    }

    [Theory]
    [InlineData(CenterServiceType.Residencia, "19:00:00", 60)]
    [InlineData(CenterServiceType.CentroDeDia, "17:30:00", 60)]
    public async Task Un_centro_nuevo_nace_con_su_fila_de_horario_de_comunicados_segun_su_tipo_y_sin_historial(CenterServiceType type, string time, int margin)
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), type);

        var row = await ScalarAsync<string>(
            "SELECT CONCAT(hora_publicacion, '|', margen_minutos, '|', resumen_frecuencia_codigo) FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId", new { center.CenterId });
        Assert.Equal($"{time}|{margin}|SEMANAL", row);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WHERE centro_id = @CenterId", new { center.CenterId }));
        // Es el mismo horario que ofrece la pantalla como sugerido para ese tipo.
        var suggested = ResidApp.Domain.Enfermeria.FamilyCommunicationScheduleSettings.SuggestedFor(type);
        Assert.Equal(($"{suggested.PublicationTime:HH:mm}:00", suggested.MarginMinutes), (time, margin));
    }

    [Fact]
    public async Task El_procedimiento_del_horario_inicial_solo_lo_ejecuta_Plataforma_no_pisa_una_fila_y_rechaza_el_centro_reservado()
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.CentroDeDia);
        await using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("UPDATE dbo.comunicados_horario_centro SET margen_minutos = 45 WHERE centro_id = @CenterId", new { center.CenterId });

        // Sin ámbito de Plataforma en la sesión (aquí no hay ninguno), rechaza.
        var forbidden = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() =>
            connection.ExecuteAsync("EXEC dbo.fijar_horario_inicial_centro @CenterId", new { center.CenterId }));
        Assert.Contains("FAMILY_SCHEDULE_INITIAL_FORBIDDEN", forbidden.Message);
        Assert.Equal(45, await ScalarAsync<int>("SELECT margen_minutos FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    private static Task<string> ScheduleRowAsync(Guid centerId) => ScalarAsync<string>(
        "SELECT CONCAT(hora_publicacion, '|', margen_minutos, '|', resumen_frecuencia_codigo) FROM dbo.comunicados_horario_centro WHERE centro_id = @centerId", new { centerId });

    private static Task<int> ScheduleChangesAsync(Guid centerId) =>
        ScalarAsync<int>("SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WHERE centro_id = @centerId", new { centerId });

    [Theory]
    [InlineData(CenterServiceType.Residencia, CenterServiceType.CentroDeDia, "17:30:00|60|SEMANAL")]
    [InlineData(CenterServiceType.CentroDeDia, CenterServiceType.Residencia, "19:00:00|60|SEMANAL")]
    public async Task Al_corregir_el_tipo_un_horario_de_comunicados_nunca_cambiado_pasa_al_inicial_del_tipo_nuevo_sin_historial(
        CenterServiceType from, CenterServiceType to, string expected)
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, from);

        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, to))).Ok);

        Assert.Equal(expected, await ScheduleRowAsync(center.CenterId));
        Assert.Equal(0, await ScheduleChangesAsync(center.CenterId));
    }

    [Theory]
    [InlineData(false, "20:00:00|45|DIARIA")]
    [InlineData(true, "19:00:00|60|SEMANAL")]
    public async Task Al_corregir_el_tipo_un_horario_que_la_Administracion_cambio_alguna_vez_no_se_toca_ni_aunque_volviera_al_inicial(bool restored, string expected)
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        var adminScopeId = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        var admin = new AccountAdministrationAccess(adminScopeId, AccountId.From(center.AdminAccountId), CenterId.From(center.CenterId));
        var schedules = new SqlFamilyCommunicationScheduleRepository(TestDatabase.ConnectionFactory);
        var version = await schedules.SaveAsync(admin, 0, new FamilyCommunicationScheduleSettings(new TimeOnly(20, 0), TimeSpan.FromMinutes(45), FamilyCommunicationSummaryFrequency.Diaria));
        if (restored)
        {
            version = await schedules.SaveAsync(admin, version, FamilyCommunicationScheduleSettings.Default);
        }

        // Como el usuario de la aplicación: la seguridad por filas no deja a Plataforma ver el historial del centro, y el procedimiento tiene que verlo igualmente.
        using (var asOperator = await OpenAsAppUserAsync(ScopeOf(op)))
        {
            await asOperator.ExecuteAsync(Correct, new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value });
        }

        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
        Assert.Equal(expected, await ScheduleRowAsync(center.CenterId));
        Assert.Equal(version, await ScheduleChangesAsync(center.CenterId));
    }

    [Fact]
    public async Task Al_corregir_el_tipo_de_un_centro_sin_fila_de_horario_queda_la_del_tipo_nuevo()
    {
        var op = await CreateOperatorAsync();
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);

        Assert.True((await BuildPlatform(op).ChangeCenterServiceTypeAsync(ChangeOf(op, oldCenter.CenterId.Value, CenterServiceType.CentroDeDia))).Ok);

        Assert.Equal("17:30:00|60|SEMANAL", await ScheduleRowAsync(oldCenter.CenterId.Value));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_de_horario_a_medias_se_espera_y_la_correccion_del_tipo_no_lo_pisa()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        using var inFlight = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = inFlight.BeginTransaction();
        await inFlight.ExecuteAsync("""
            UPDATE dbo.comunicados_horario_centro SET hora_publicacion = '20:00' WHERE centro_id = @CenterId;
            INSERT INTO dbo.comunicados_horario_centro_historial
                (id, centro_id, hora_anterior, margen_anterior_minutos, resumen_anterior_codigo, hora_nueva, margen_nuevo_minutos, resumen_nuevo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, '19:00', 60, 'SEMANAL', '20:00', 60, 'SEMANAL', @AdminAccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { center.CenterId, center.AdminAccountId }, transaction);

        var change = Task.Run(() => service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia)));
        await Task.Delay(1500);
        Assert.False(change.IsCompleted, "La corrección debe esperar al cambio de horario que está a medias");
        transaction.Commit();

        var result = await change.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal("20:00:00|60|SEMANAL", await ScheduleRowAsync(center.CenterId));
    }

    /// <summary>Las filas de plazos de un centro en una sola cadena, ordenadas por código de hito.</summary>
    private static Task<string> DeadlineRowsAsync(Guid centerId) => ScalarAsync<string>("""
        SELECT ISNULL(STRING_AGG(CONCAT(hito_codigo, '|', plazo_minutos, '|', plazo_prioritario_minutos), ';') WITHIN GROUP (ORDER BY hito_codigo), N'')
          FROM dbo.plazos_hitos_centro WHERE centro_id = @centerId
        """, new { centerId });

    private static string DefaultDeadlineRows() => string.Join(';', ProcessMilestoneRules.All
        .OrderBy(milestone => milestone.ToCode(), StringComparer.Ordinal)
        .Select(milestone => $"{milestone.ToCode()}|{ProcessMilestoneRules.ToMinutes(ProcessMilestoneRules.Defaults[milestone].Normal)}|{ProcessMilestoneRules.ToMinutes(ProcessMilestoneRules.Defaults[milestone].Priority)}"));

    [Theory]
    [InlineData(CenterServiceType.Residencia)]
    [InlineData(CenterServiceType.CentroDeDia)]
    public async Task Un_centro_nuevo_nace_con_una_fila_por_hito_con_los_plazos_de_CJ_y_sin_historial(CenterServiceType type)
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), type);

        // Los valores que repite el script 0119 son los del código: si se separan, esta prueba lo dice.
        Assert.Equal(DefaultDeadlineRows(), await DeadlineRowsAsync(center.CenterId));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.plazos_hitos_centro_historial WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    [Fact]
    public async Task El_procedimiento_de_los_plazos_iniciales_solo_lo_ejecuta_Plataforma_no_pisa_filas_y_rechaza_el_centro_reservado()
    {
        const string Initial = "EXEC dbo.fijar_plazos_iniciales_centro @centerId";
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        var direction = await SeedFixture.CreateProfileAsync(SystemProfile.DireccionClinica);
        var revoked = await CreateOperatorAsync();
        await using var admin = await TestDatabase.ConnectionFactory.OpenAsync();
        await admin.ExecuteAsync(
            "UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = cuenta_id WHERE id = @ProfileScopeId", new { revoked.ProfileScopeId });
        // Una fila cambiada por el centro, otra que «no se mide» y una que falta.
        await admin.ExecuteAsync("""
            UPDATE dbo.plazos_hitos_centro SET plazo_minutos = 720 WHERE centro_id = @CenterId AND hito_codigo = 'VALORACION_MEDICA';
            UPDATE dbo.plazos_hitos_centro SET plazo_minutos = NULL, plazo_prioritario_minutos = NULL WHERE centro_id = @CenterId AND hito_codigo = 'INFORME_DERIVACION';
            DELETE FROM dbo.plazos_hitos_centro WHERE centro_id = @CenterId AND hito_codigo = 'LLAMADA_FAMILIA';
            """, new { center.CenterId });
        var before = await DeadlineRowsAsync(center.CenterId);

        foreach (var scope in new[] { null, new TenantScope(direction.ExternalSubject, direction.ProfileScopeId), ScopeOf(revoked) })
        {
            await using var forbidden = await OpenAsAppUserAsync(scope);
            var error = await Assert.ThrowsAsync<SqlException>(() => forbidden.ExecuteAsync(Initial, new { centerId = center.CenterId }));
            Assert.Contains("PROCESS_DEADLINES_INITIAL_FORBIDDEN", error.Message);
        }

        Assert.Equal(before, await DeadlineRowsAsync(center.CenterId));

        foreach (var invalid in new[] { PlatformCenter.Id, Guid.NewGuid() })
        {
            await using var platform = await OpenAsAppUserAsync(ScopeOf(op));
            var error = await Assert.ThrowsAsync<SqlException>(() => platform.ExecuteAsync(Initial, new { centerId = invalid }));
            Assert.Contains("PROCESS_DEADLINES_INITIAL_CENTER_INVALID", error.Message);
        }

        // Repone solo la fila que faltaba; repetirlo no cambia nada.
        var expected = DefaultDeadlineRows()
            .Replace("VALORACION_MEDICA|1440|30", "VALORACION_MEDICA|720|30")
            .Replace("INFORME_DERIVACION|30|30", "INFORME_DERIVACION||");
        for (var attempt = 0; attempt < 2; attempt++)
        {
            await using var platform = await OpenAsAppUserAsync(ScopeOf(op));
            await platform.ExecuteAsync(Initial, new { centerId = center.CenterId });
            Assert.Equal(expected, await DeadlineRowsAsync(center.CenterId));
        }
    }

    [Theory]
    [InlineData(CenterServiceType.Residencia, true)]
    [InlineData(CenterServiceType.CentroDeDia, false)]
    public async Task Un_residente_sin_habitacion_solo_tiene_la_ubicacion_pendiente_en_una_residencia(CenterServiceType type, bool expectedPending)
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), type);
        var scopeId = await ScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        var unitId = await ScalarAsync<Guid>("SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @CenterId", new { center.CenterId });
        var resident = (await new SqlResidentRepository(TestDatabase.ConnectionFactory).CreateWithInitialLocationAsync(new CreateResidentInput(
            AccountId.From(center.AdminAccountId), SystemProfile.Administracion, CenterId.From(center.CenterId), UnitId.From(unitId), "Sin habitación (ficticia)",
            new DateOnly(1940, 5, 20), DocumentedSexCode.NoConsta, null, null, null, null, null, Guid.NewGuid(), LocationPending: true))).ResidentId;

        var attention = await new SqlAdministracionResidentDirectory(TestDatabase.ConnectionFactory)
            .ListAttentionAsync(scopeId, CenterId.From(center.CenterId), CenterTime.Today);

        Assert.Equal(expectedPending, attention.Single(row => row.ResidentId == resident).LocationPending);
    }

    [Fact]
    public async Task La_lectura_del_tipo_para_un_ambito_solo_vale_para_su_cuenta_y_su_ambito_vigente_y_no_da_tipo_a_Plataforma()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var day = await CreateCenterAsync(op, service, CenterServiceType.CentroDeDia);
        var residence = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        async Task<Guid> AdminScope(NewCenter center) => await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        var directory = new SqlCenterServiceTypes(TestDatabase.ConnectionFactory);
        var dayScope = await AdminScope(day);

        Assert.Equal([CenterServiceType.CentroDeDia], await directory.FindForScopeAsync(day.AdminSubject, dayScope));
        Assert.Equal([CenterServiceType.Residencia], await directory.FindForScopeAsync(residence.AdminSubject, await AdminScope(residence)));
        // El ámbito de otra cuenta (una cookie manipulada), un ámbito que no existe y el centro de Plataforma no dan tipo.
        Assert.Null(await directory.FindForScopeAsync(residence.AdminSubject, dayScope));
        Assert.Null(await directory.FindForScopeAsync(day.AdminSubject, Guid.NewGuid()));
        Assert.Null(await directory.FindForScopeAsync(op.ExternalSubject, op.ProfileScopeId));

        // Con la cuenta suspendida o el ámbito revocado, tampoco.
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @AdminAccountId", new { day.AdminAccountId });
        Assert.Null(await directory.FindForScopeAsync(day.AdminSubject, dayScope));
        await connection.ExecuteAsync("UPDATE dbo.cuentas SET estado = 'ACTIVE' WHERE id = @AdminAccountId", new { day.AdminAccountId });
        Assert.Equal([CenterServiceType.CentroDeDia], await directory.FindForScopeAsync(day.AdminSubject, dayScope));
        await connection.ExecuteAsync(
            "UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @Op WHERE id = @dayScope", new { Op = op.AccountId.Value, dayScope });
        Assert.Null(await directory.FindForScopeAsync(day.AdminSubject, dayScope));
    }

    [Fact]
    public async Task Dos_correcciones_a_la_vez_a_un_mismo_tipo_dejan_una_sola_fila_y_la_otra_se_rechaza()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        var results = await Task.WhenAll(
            Task.Run(() => service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia))),
            Task.Run(() => service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia))));

        Assert.Equal(1, results.Count(result => result.Ok));
        Assert.Equal(ApplicationFailureCode.Conflict, results.Single(result => !result.Ok).Error!.Code);
        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
        // Una sola corrección: el alta y un cambio en lo que ve Plataforma; en la constancia, el servicio que deja de estar y el que entra.
        Assert.Equal(["ERROR_DE_ALTA", "ALTA_CENTRO"], (await service.GetCenterServiceTypeAsync(QueryOf(op, center.CenterId))).Value!.History.Select(row => row.Reason));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA;RESIDENCIA|2|0|ERROR_DE_ALTA|PLATAFORMA;CENTRO_DE_DIA|1|1|ERROR_DE_ALTA|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        Assert.Equal("CENTRO_DE_DIA:1|RESIDENCIA|ALTA|PLATAFORMA,2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @CenterId AND accion_codigo = N'CENTER_SERVICE_TYPE_CHANGE'", new { center.CenterId }));
    }

    [Fact]
    public async Task Un_centro_anterior_al_tipo_es_una_Residencia_sin_constancia_y_sin_personas()
    {
        var op = await CreateOperatorAsync();
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);

        var state = (await BuildPlatform(op).GetCenterServiceTypeAsync(QueryOf(op, oldCenter.CenterId.Value))).Value!;

        Assert.Equal(CenterServiceType.Residencia, state.Current);
        Assert.Empty(state.History);
        Assert.False(state.HasPeople);
        Assert.True(state.CanBeCorrected);
    }

    [Fact]
    public async Task Plataforma_corrige_un_error_de_alta_en_un_centro_sin_personas_y_quedan_la_constancia_y_la_auditoria()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        var first = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        Assert.True(first.Ok, first.Error?.Message);
        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));

        // Puede volver a corregirse mientras siga sin personas: cada corrección es una fila más.
        var second = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.Residencia));
        Assert.True(second.Ok, second.Error?.Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));

        var state = (await service.GetCenterServiceTypeAsync(QueryOf(op, center.CenterId))).Value!;
        Assert.Equal(CenterServiceType.Residencia, state.Current);
        // Plataforma ve, de la más reciente a la más antigua, cada vez que un servicio pasó a ser el del centro; la numeración es la de cada servicio.
        Assert.Equal([3, 1, 1], state.History.Select(row => row.Number));
        Assert.Equal(["ERROR_DE_ALTA", "ERROR_DE_ALTA", "ALTA_CENTRO"], state.History.Select(row => row.Reason));
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia, CenterServiceType.Residencia], state.History.Select(row => row.Type));
        Assert.Equal(
            "RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA;RESIDENCIA|2|0|ERROR_DE_ALTA|PLATAFORMA;CENTRO_DE_DIA|1|1|ERROR_DE_ALTA|PLATAFORMA;"
            + "CENTRO_DE_DIA|2|0|ERROR_DE_ALTA|PLATAFORMA;RESIDENCIA|3|1|ERROR_DE_ALTA|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        // La unidad cambia con el centro, con una línea por corrección.
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA,2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA,3|RESIDENCIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));

        // La auditoría lleva solo identificadores: la cuenta, el perfil, el centro y el recurso (la línea del servicio que entra); ni el tipo ni el motivo.
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var audit = (await connection.QueryAsync<(Guid Account, string Profile, string Resource, bool IsLine)>("""
            SELECT a.cuenta_id, a.perfil_activo, a.tipo_recurso,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.servicios_centro_constancia l WHERE l.id = a.recurso_id AND l.vigente = 1) THEN 1 ELSE 0 END AS BIT)
              FROM dbo.eventos_auditoria a WHERE a.centro_id = @centerId AND a.accion_codigo = N'CENTER_SERVICE_TYPE_CHANGE'
            """, new { center.CenterId })).ToList();
        Assert.Equal(2, audit.Count);
        Assert.All(audit, row => Assert.Equal((op.AccountId.Value, "PLATAFORMA", "CENTER_SERVICE_TYPE", true), (row.Account, row.Profile, row.Resource, row.IsLine)));
    }

    [Fact]
    public async Task Un_centro_con_personas_ya_no_se_corrige_y_Plataforma_solo_sabe_que_las_tiene()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        await AddResidentAsync(center.CenterId, center.AdminAccountId);

        var state = (await service.GetCenterServiceTypeAsync(QueryOf(op, center.CenterId))).Value!;
        Assert.True(state.HasPeople);
        Assert.False(state.CanBeCorrected);

        var result = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        Assert.False(result.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task Un_familiar_tambien_cuenta_como_persona_aunque_el_centro_no_tenga_residentes()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.familiares (id, centro_id, nombre_visible, telefono, creado_por_cuenta_id, creado_en)
                VALUES (NEWID(), @CenterId, N'Familiar ficticio de tipos', N'600000000', @AdminAccountId, SYSUTCDATETIME())
                """, new { center.CenterId, center.AdminAccountId });
        }

        Assert.True((await service.GetCenterServiceTypeAsync(QueryOf(op, center.CenterId))).Value!.HasPeople);
        var result = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        Assert.False(result.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
    }

    [Fact]
    public async Task El_mismo_tipo_el_centro_reservado_y_un_centro_inexistente_se_rechazan_sin_cambiar_nada()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.CentroDeDia);

        var same = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        Assert.Equal(ApplicationFailureCode.Conflict, same.Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, null))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await service.ChangeCenterServiceTypeAsync(ChangeOf(op, PlatformCenter.Id, CenterServiceType.CentroDeDia))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await service.ChangeCenterServiceTypeAsync(ChangeOf(op, Guid.NewGuid(), CenterServiceType.CentroDeDia))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await service.GetCenterServiceTypeAsync(QueryOf(op, PlatformCenter.Id))).Error!.Code);

        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("CENTRO_DE_DIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        // El centro reservado sigue sin servicio y sin constancia.
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.servicios_centro WHERE centro_id = @Id", new { PlatformCenter.Id }));
        Assert.Equal("", await ServiceLinesAsync(PlatformCenter.Id));
    }

    [Fact]
    public async Task Quien_no_es_Plataforma_no_corrige_el_tipo_ni_llamando_a_mano_al_procedimiento_como_el_usuario_de_la_aplicacion()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        var adminScopeId = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        var parameters = new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = center.AdminAccountId };

        // La Administración del propio centro, firmando con su cuenta.
        using (var asAdmin = await OpenAsAppUserAsync(new TenantScope(center.AdminSubject, adminScopeId)))
        {
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => asAdmin.ExecuteAsync(Correct, parameters))).Message);
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => asAdmin.ExecuteAsync("EXEC dbo.centro_tiene_personas @centerId", parameters))).Message);
            // Tampoco cambia el tipo por la vía ordinaria: la aplicación no puede escribir la lista ni su constancia (DENY) ni el tipo de una unidad (DENY de columna).
            Assert.Equal(229, (await Assert.ThrowsAsync<SqlException>(() =>
                asAdmin.ExecuteAsync("UPDATE dbo.servicios_centro SET servicio_codigo = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Number);
            Assert.Equal(229, (await Assert.ThrowsAsync<SqlException>(() =>
                asAdmin.ExecuteAsync("INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'CENTRO_DE_DIA')", parameters))).Number);
            Assert.Equal(229, (await Assert.ThrowsAsync<SqlException>(() =>
                asAdmin.ExecuteAsync("DELETE FROM dbo.servicios_centro WHERE centro_id = @centerId", parameters))).Number);
            Assert.Equal(230, (await Assert.ThrowsAsync<SqlException>(() =>
                asAdmin.ExecuteAsync("UPDATE dbo.unidades SET tipo_de_servicio = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Number);
        }

        // Sin ámbito ninguno.
        using (var withoutScope = await OpenAsAppUserAsync(null))
        {
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => withoutScope.ExecuteAsync(Correct, parameters))).Message);
        }

        // Plataforma, pero firmando con la cuenta de otra persona.
        using (var asOperator = await OpenAsAppUserAsync(ScopeOf(op)))
        {
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync(Correct, parameters))).Message);
        }

        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task Plataforma_si_corrige_llamando_al_procedimiento_como_el_usuario_de_la_aplicacion_pero_no_puede_dejar_a_mano_una_fila_de_correccion()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        var parameters = new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value };
        var unitId = await ScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @CenterId", new { center.CenterId });

        using var asOperator = await OpenAsAppUserAsync(ScopeOf(op));
        Assert.False(await asOperator.ExecuteScalarAsync<bool>("EXEC dbo.centro_tiene_personas @centerId", parameters));

        // Una corrección a mano no entra: la aplicación no escribe la constancia del centro ni la antigua (DENY), y en la de la unidad solo puede dejar el alta de una unidad nueva
        // (la corrección la para el disparador). Solo el procedimiento puede.
        Assert.Equal(229, (await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'CENTRO_DE_DIA', 1, 1, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, parameters))).Number);
        Assert.Equal(229, (await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync("""
            INSERT INTO dbo.tipos_servicio_centro (id, centro_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, 1, N'CENTRO_DE_DIA', N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, parameters))).Number);
        var stray = await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync("""
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, @unitId, 2, N'CENTRO_DE_DIA', N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, new { parameters.centerId, unitId, parameters.accountId }));
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", stray.Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));

        await asOperator.ExecuteAsync(Correct, parameters);
        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("CENTRO_DE_DIA:1|RESIDENCIA|ALTA|PLATAFORMA,2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task La_constancia_no_se_modifica_ni_se_borra_y_el_tipo_no_se_cambia_a_mano_ni_siendo_dueno_sin_constancia_o_con_personas()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        var parameters = new { centerId = center.CenterId, accountId = op.AccountId.Value };

        // Las tres constancias (la antigua, la del centro y la de sus unidades) no se cambian ni se borran, ni siendo dueño.
        foreach (var (table, column, code) in new[]
                 {
                     ("tipos_servicio_centro", "tipo_codigo", "CENTER_SERVICE_TYPE_HISTORY_IMMUTABLE"),
                     ("servicios_centro_constancia", "servicio_codigo", "CENTER_SERVICES_HISTORY_IMMUTABLE"),
                     ("tipos_servicio_unidad", "tipo_codigo", "UNIT_SERVICE_TYPE_HISTORY_IMMUTABLE"),
                 })
        {
            Assert.Equal(code, (await Assert.ThrowsAsync<SqlException>(() =>
                owner.ExecuteAsync($"UPDATE dbo.{table} SET {column} = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Message);
            Assert.Equal(code, (await Assert.ThrowsAsync<SqlException>(() =>
                owner.ExecuteAsync($"DELETE FROM dbo.{table} WHERE centro_id = @centerId", parameters))).Message);
        }

        // Defensa en profundidad: ni siendo dueño cambia la lista sin una línea de constancia que lo diga, ni el tipo de una unidad sin la suya...
        Assert.Equal("CENTER_SERVICE_TYPE_HISTORY_MISSING", (await Assert.ThrowsAsync<SqlException>(() =>
            owner.ExecuteAsync("UPDATE dbo.servicios_centro SET servicio_codigo = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Message);
        Assert.Equal("UNIT_SERVICE_TYPE_IMMUTABLE", (await Assert.ThrowsAsync<SqlException>(() =>
            owner.ExecuteAsync("UPDATE dbo.unidades SET tipo_de_servicio = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Message);

        // ...ni con la constancia puesta si el centro ya tiene personas.
        await AddResidentAsync(center.CenterId, center.AdminAccountId);
        await owner.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'RESIDENCIA', 2, 0, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME()),
                   (NEWID(), @centerId, N'CENTRO_DE_DIA', 1, 1, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, parameters);
        Assert.Equal("CENTER_SERVICE_TYPE_NOT_EMPTY", (await Assert.ThrowsAsync<SqlException>(() =>
            owner.ExecuteAsync("UPDATE dbo.servicios_centro SET servicio_codigo = N'CENTRO_DE_DIA' WHERE centro_id = @centerId", parameters))).Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_alta_de_residente_a_medias_se_espera_y_el_centro_ya_no_esta_vacio()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        using var inFlight = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = inFlight.BeginTransaction();
        await inFlight.ExecuteAsync(InsertResident, new { centerId = center.CenterId, accountId = center.AdminAccountId }, transaction);

        // La corrección empieza con el alta del residente sin confirmar: no la ve (no está confirmada) pero tampoco decide sin ella; espera.
        var change = Task.Run(() => service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia)));
        await Task.Delay(1500);
        Assert.False(change.IsCompleted, "La corrección debe esperar al alta de residente que está a medias");
        transaction.Commit();

        var result = await change.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(result.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Con_una_correccion_a_medias_un_alta_de_residente_espera_a_que_termine_y_nunca_se_cuela_en_medio()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        // La corrección se hace dentro de una transacción que no se confirma todavía: el bloqueo de la fila del centro dura hasta el final.
        using var correcting = await FactoryFor(op).OpenAsync();
        using var transaction = correcting.BeginTransaction();
        await correcting.ExecuteAsync(Correct, new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value }, transaction);

        var addResident = Task.Run(() => AddResidentAsync(center.CenterId, center.AdminAccountId));
        await Task.Delay(1500);
        Assert.False(addResident.IsCompleted, "El alta del residente debe esperar a que termine la corrección del tipo");
        transaction.Commit();

        await addResident.WaitAsync(TimeSpan.FromSeconds(30));
        // El centro estaba vacío cuando se cambió; el residente entra después, ya en un Centro de Día.
        Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.residentes WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    [Fact]
    public void La_correccion_del_tipo_es_una_accion_de_estructura_que_ve_Administracion()
    {
        // ADM-28 / AUD-01: la pantalla promete «queda en la auditoría del centro»; la lista cerrada de acciones que ve Administración tiene que incluirla (y AuditActionDisplayTests exige su etiqueta).
        Assert.Contains(("CENTER_SERVICE_TYPE_CHANGE", AuditCategory.Estructura), AdministrativeAudit.Actions);
    }

    [Fact]
    public async Task Con_personas_el_usuario_de_la_aplicacion_ve_el_centro_no_vacio_aunque_la_seguridad_por_filas_oculte_a_las_personas()
    {
        // La trampa principal del diseño: con los permisos de la aplicación, Plataforma no ve a ninguna persona del centro (seguridad por filas) y un centro con personas parecería vacío.
        // El procedimiento lee con los permisos del dueño; si no lo hiciera, esta prueba dejaría corregir el tipo.
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        await AddResidentAsync(center.CenterId, center.AdminAccountId);
        var parameters = new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value };

        using var asOperator = await OpenAsAppUserAsync(ScopeOf(op));
        Assert.Equal(0, await asOperator.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.residentes WHERE centro_id = @centerId", parameters));
        Assert.True(await asOperator.ExecuteScalarAsync<bool>("EXEC dbo.centro_tiene_personas @centerId", parameters));
        Assert.Equal("CENTER_SERVICE_TYPE_NOT_EMPTY", (await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync(Correct, parameters))).Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
    }

    [Theory]
    [InlineData("baja")]
    [InlineData("anonimizado")]
    public async Task Un_residente_dado_de_baja_o_un_familiar_anonimizado_tambien_cuentan_como_persona(string kind)
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            if (kind == "baja")
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.residentes (id, centro_id, nombre_visible, fecha_nacimiento, fecha_ingreso, sexo_documentado_codigo, estado, creado_en, creado_por_cuenta_id, creado_por_perfil,
                                                motivo_inactivacion, inactivado_en, inactivado_por_cuenta_id, inactivado_por_perfil)
                    VALUES (NEWID(), @CenterId, N'Persona ficticia de baja', '1940-01-01', '2026-01-01', 'female', 'INACTIVE', SYSUTCDATETIME(), @AdminAccountId, 'ADMINISTRACION',
                            N'Baja de prueba', SYSUTCDATETIME(), @AdminAccountId, 'ADMINISTRACION')
                    """, new { center.CenterId, center.AdminAccountId });
            }
            else
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.familiares (id, centro_id, nombre_visible, telefono, creado_por_cuenta_id, creado_en, anonimizado_en, anonimizado_por_cuenta_id, anonimizado_motivo_codigo)
                    VALUES (NEWID(), @CenterId, N'Persona anonimizada', N'-', @AdminAccountId, SYSUTCDATETIME(), SYSUTCDATETIME(), @AdminAccountId, 'INICIATIVA_DEL_CENTRO')
                    """, new { center.CenterId, center.AdminAccountId });
            }
        }

        Assert.True((await service.GetCenterServiceTypeAsync(QueryOf(op, center.CenterId))).Value!.HasPeople);
        var result = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));
        Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
    }

    [Fact]
    public async Task Un_centro_anterior_al_script_se_corrige_con_la_fila_1_de_correccion_y_se_puede_volver_atras()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var centerId = oldCenter.CenterId.Value;

        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, centerId, CenterServiceType.CentroDeDia))).Ok);
        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, centerId, CenterServiceType.Residencia))).Ok);

        var state = (await service.GetCenterServiceTypeAsync(QueryOf(op, centerId))).Value!;
        Assert.Equal(CenterServiceType.Residencia, state.Current);
        Assert.Equal([2, 1], state.History.Select(row => row.Number));
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia], state.History.Select(row => row.Type));
        Assert.All(state.History, row => Assert.Equal("ERROR_DE_ALTA", row.Reason));
        // Sin línea de alta: la primera de cada servicio es una corrección, y la unidad, sin línea de alta, recibe una por corrección.
        Assert.Equal(
            "RESIDENCIA|1|0|ERROR_DE_ALTA|PLATAFORMA;CENTRO_DE_DIA|1|1|ERROR_DE_ALTA|PLATAFORMA;CENTRO_DE_DIA|2|0|ERROR_DE_ALTA|PLATAFORMA;RESIDENCIA|2|1|ERROR_DE_ALTA|PLATAFORMA",
            await ServiceLinesAsync(centerId));
        Assert.Equal("RESIDENCIA:1|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA,2|RESIDENCIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(centerId));
    }

    [Fact]
    public async Task La_constancia_rechaza_con_su_motivo_un_salto_de_numero_el_mismo_tipo_un_alta_que_no_es_la_primera_y_el_centro_reservado()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();

        async Task<SqlException> InsertAsync(Guid centerId, string type, int number, bool current, string reason) => await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, @type, @number, @current, @reason, @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, new { centerId, type, number, current, reason, accountId = op.AccountId.Value }));

        // Salto de número (no hay línea 2 de ese servicio) y una línea que no cambia el estado de la anterior.
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(center.CenterId, "RESIDENCIA", 3, false, "ERROR_DE_ALTA")).Message);
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(center.CenterId, "RESIDENCIA", 2, true, "ERROR_DE_ALTA")).Message);
        // Cada línea anuncia un cambio de la lista: un servicio que no está no puede «dejar de estar».
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(center.CenterId, "CENTRO_DE_DIA", 1, false, "ERROR_DE_ALTA")).Message);
        // El alta del centro solo es la primera línea del centro (y siempre la 1 de su servicio, vigente: restricción de la tabla).
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(center.CenterId, "CENTRO_DE_DIA", 1, true, "ALTA_CENTRO")).Message);
        Assert.Equal(547, (await InsertAsync(center.CenterId, "CENTRO_DE_DIA", 2, true, "ALTA_CENTRO")).Number);
        // Ni en un centro anterior al script, que ya tiene servicio y ninguna línea: sería una línea suelta, sin el cambio de la lista que anuncia (segunda lectura del DPO).
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(oldCenter.CenterId.Value, "CENTRO_DE_DIA", 1, true, "ALTA_CENTRO")).Message);
        Assert.Equal("", await ServiceLinesAsync(oldCenter.CenterId.Value));
        // Desde el 0127 hay petición del centro que añade o quita un servicio, pero nunca sin sus datos (referencia, canal y fecha de recepción).
        Assert.Equal(547, (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'CENTRO_DE_DIA', 1, 1, N'PETICION_CENTRO', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, new { centerId = center.CenterId, accountId = op.AccountId.Value }))).Number);
        // El centro reservado no es un servicio, y los valores y el perfil son cerrados.
        Assert.Equal("CENTER_SERVICES_HISTORY_INVALID", (await InsertAsync(PlatformCenter.Id, "RESIDENCIA", 1, true, "ALTA_CENTRO")).Message);
        Assert.Equal(547, (await InsertAsync(center.CenterId, "OTRO", 1, true, "ERROR_DE_ALTA")).Number);
        Assert.Equal(547, (await InsertAsync(center.CenterId, "CENTRO_DE_DIA ", 1, true, "ERROR_DE_ALTA")).Number);
        Assert.Equal(547, (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'CENTRO_DE_DIA', 1, 1, N'ERROR_DE_ALTA', @accountId, N'ADMINISTRACION', SYSUTCDATETIME())
            """, new { centerId = center.CenterId, accountId = center.AdminAccountId }))).Number);
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
    }

    [Fact]
    public async Task La_constancia_de_una_unidad_rechaza_un_alta_que_no_es_la_de_su_creacion_y_una_correccion_que_no_cambia_nada()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        var unitId = await ScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @CenterId", new { center.CenterId });
        var oldUnitId = await ScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @Value", new { oldCenter.CenterId.Value });

        async Task<SqlException> InsertAsync(Guid centerId, Guid unit, int number, string type, string reason, string at) => await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync($"""
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), @centerId, @unit, @number, @type, @reason, @accountId, N'PLATAFORMA', {at} FROM dbo.unidades WHERE id = @unit
            """, new { centerId, unit, number, type, reason, accountId = op.AccountId.Value }));

        // Nadie se atribuye el alta de una unidad anterior al script: no es de su mismo instante, o con su instante no lleva su tipo.
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await InsertAsync(oldCenter.CenterId.Value, oldUnitId, 1, "RESIDENCIA", "ALTA", "SYSUTCDATETIME()")).Message);
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await InsertAsync(oldCenter.CenterId.Value, oldUnitId, 1, "CENTRO_DE_DIA", "ALTA", "creado_en")).Message);
        // Ni con su instante y su tipo, si la unidad se creó antes de aplicar el 0126: la base sabe cuándo se aplicó (segunda lectura del DPO).
        var preScriptUnitId = Guid.NewGuid();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@preScriptUnitId, @centerId, @code, @code, 'ACTIVE', '2026-01-01T00:00:00', N'RESIDENCIA')
            """, new { preScriptUnitId, centerId = oldCenter.CenterId.Value, code = Code() });
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await InsertAsync(oldCenter.CenterId.Value, preScriptUnitId, 1, "RESIDENCIA", "ALTA", "creado_en")).Message);
        // Hasta el 0127 ninguna línea lleva la petición del centro, tampoco el alta de una unidad recién creada; sin ella, la misma alta se admite.
        var newCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var newUnitId = Guid.NewGuid();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@newUnitId, @centerId, @code, @code, 'ACTIVE', SYSUTCDATETIME(), N'RESIDENCIA')
            """, new { newUnitId, centerId = newCenter.CenterId.Value, code = Code() });
        const string NewUnitAlta = """
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en,
                                                   cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, id, 1, tipo_de_servicio, N'ALTA', @reference, @channel, CASE WHEN @reference IS NULL THEN NULL ELSE creado_en END, @accountId, N'PLATAFORMA', creado_en
              FROM dbo.unidades WHERE id = @newUnitId
            """;
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync(
            NewUnitAlta, new { reference = (string?)"REF-1", channel = (string?)"CORREO", accountId = op.AccountId.Value, newUnitId }))).Message);
        await owner.ExecuteAsync(NewUnitAlta, new { reference = (string?)null, channel = (string?)null, accountId = op.AccountId.Value, newUnitId });
        Assert.Equal("1|RESIDENCIA|ALTA|", await ScalarAsync<string>(
            "SELECT CONCAT(numero, '|', tipo_codigo, '|', motivo_codigo, '|', referencia_solicitud) FROM dbo.tipos_servicio_unidad WHERE unidad_id = @newUnitId", new { newUnitId }));
        // Una corrección con el tipo que ya tiene o con un salto de número.
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await InsertAsync(center.CenterId, unitId, 2, "RESIDENCIA", "ERROR_DE_ALTA", "SYSUTCDATETIME()")).Message);
        Assert.Equal("UNIT_SERVICE_TYPE_HISTORY_INVALID", (await InsertAsync(center.CenterId, unitId, 3, "CENTRO_DE_DIA", "ERROR_DE_ALTA", "SYSUTCDATETIME()")).Message);
        // Ni se repite un número (tampoco el alta de una unidad que ya la tiene), y el alta solo es la línea 1 (restricciones de la tabla).
        Assert.Equal(2601, (await InsertAsync(center.CenterId, unitId, 1, "RESIDENCIA", "ALTA", "creado_en")).Number);
        Assert.Equal(547, (await InsertAsync(center.CenterId, unitId, 2, "CENTRO_DE_DIA", "ALTA", "creado_en")).Number);

        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:;RESIDENCIA:", await UnitTypesAsync(oldCenter.CenterId.Value));
    }

    [Theory]
    [InlineData("CENTRO_DE_DIA ")]
    [InlineData("centro_de_dia")]
    [InlineData("")]
    public async Task El_procedimiento_no_acepta_un_tipo_que_no_sea_uno_de_los_dos_valores_ni_guarda_un_valor_con_espacio_final(string type)
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        using var asOperator = await OpenAsAppUserAsync(ScopeOf(op));

        var parameters = new { centerId = center.CenterId, type, accountId = op.AccountId.Value };
        if (type.Trim() == "CENTRO_DE_DIA")
        {
            // Con un espacio final, SQL Server lo compara como igual: pasa, pero se guarda siempre el valor canónico (sin el espacio).
            await asOperator.ExecuteAsync(Correct, parameters);
            Assert.Equal("CENTRO_DE_DIA", await TypeOfAsync(center.CenterId));
            Assert.Equal(13, await ScalarAsync<int>("SELECT DATALENGTH(servicio_codigo) / 2 FROM dbo.servicios_centro WHERE centro_id = @CenterId", new { center.CenterId }));
            Assert.Equal(13, await ScalarAsync<int>("SELECT MAX(DATALENGTH(tipo_de_servicio)) / 2 FROM dbo.unidades WHERE centro_id = @CenterId", new { center.CenterId }));
        }
        else
        {
            Assert.Equal("CENTER_SERVICE_TYPE_INVALID", (await Assert.ThrowsAsync<SqlException>(() => asOperator.ExecuteAsync(Correct, parameters))).Message);
            Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        }
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Con_la_correccion_parada_antes_de_cambiar_la_lista_un_alta_de_residente_no_se_cuela()
    {
        // La ventana que protege el bloqueo de la fila del centro: ya se ha comprobado que no hay personas y aún no se ha cambiado el tipo. Para parar el procedimiento justo ahí, otra conexión
        // retiene la línea de constancia que el procedimiento lee un poco después (la numeración). Un alta de residente que empiece entonces tiene que esperar: sin el bloqueo de la fila del centro
        // (con un bloqueo de lectura, que no impide la comprobación de la clave foránea) terminaría antes de que el tipo cambie.
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);

        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        // Todas las columnas: retiene la línea en el índice de la numeración y en la tabla.
        await holder.ExecuteAsync(
            "SELECT * FROM dbo.servicios_centro_constancia WITH (XLOCK, ROWLOCK) WHERE centro_id = @CenterId AND servicio_codigo = N'RESIDENCIA' AND numero = 1", new { center.CenterId }, holding);

        var change = Task.Run(() => service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia)));
        await Task.Delay(1500);
        Assert.False(change.IsCompleted, "La corrección debería estar parada leyendo la constancia");

        var addResident = Task.Run(() => AddResidentAsync(center.CenterId, center.AdminAccountId));
        await Task.Delay(1500);
        Assert.False(addResident.IsCompleted, "El alta del residente no puede terminar mientras la corrección tiene la fila del centro");

        holding.Commit();
        // Al soltar, cada uno sigue por su lado: según quién gane puede haber un interbloqueo (error 1205) y uno de los dos se repite; nunca otro error.
        foreach (var task in new[] { change, addResident })
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(30));
            }
            catch (SqlException error) when (error.Number == 1205)
            {
            }
        }
    }

    [Fact]
    public async Task Quien_no_es_Plataforma_no_corrige_ni_tras_revocar_su_ambito_ni_estando_suspendida_su_cuenta()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        var parameters = new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value };

        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @accountId", parameters);
        }

        try
        {
            using var suspended = await OpenAsAppUserAsync(ScopeOf(op));
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => suspended.ExecuteAsync(Correct, parameters))).Message);
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => suspended.ExecuteAsync("EXEC dbo.centro_tiene_personas @centerId", parameters))).Message);
        }
        finally
        {
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            await connection.ExecuteAsync("UPDATE dbo.cuentas SET estado = 'ACTIVE' WHERE id = @accountId", parameters);
        }

        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @account WHERE id = @scope", new { scope = op.ProfileScopeId, account = op.AccountId.Value });
        }

        using var revoked = await OpenAsAppUserAsync(ScopeOf(op));
        Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() => revoked.ExecuteAsync(Correct, parameters))).Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
    }

    [Fact]
    public async Task Plataforma_ve_el_tipo_en_la_lista_de_centros_y_en_el_ambito_del_centro_pero_el_ambito_de_Plataforma_no_lleva_tipo()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.CentroDeDia);

        var listed = (await service.ListCentersAsync(new PlatformQuery(op.ProfileScopeId, CenterId.From(PlatformCenter.Id)))).Value!;
        Assert.Equal(CenterServiceType.CentroDeDia, listed.Single(c => c.CenterId.Value == center.CenterId).ServiceType);
        Assert.DoesNotContain(listed, c => c.CenterId.Value == PlatformCenter.Id);

        var detail = (await service.FindCenterAsync(QueryOf(op, center.CenterId))).Value!;
        Assert.Equal(CenterServiceType.CentroDeDia, detail.ServiceType);

        var provider = new SqlProfileScopeDirectoryProvider(FactoryFor(op));
        Assert.Null(Assert.Single(await provider.ListActiveAsync(op.ExternalSubject)).ServiceType);
        Assert.Equal(CenterServiceType.CentroDeDia, Assert.Single(await provider.ListActiveAsync(center.AdminSubject)).ServiceType);
    }

    [Fact]
    public async Task La_columna_del_centro_y_el_procedimiento_antiguo_ya_no_existen_y_la_constancia_antigua_ya_no_admite_filas_ni_del_dueno()
    {
        var op = await CreateOperatorAsync();
        var oldCenter = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();

        Assert.Null(await owner.ExecuteScalarAsync<int?>("SELECT COL_LENGTH('dbo.centros', 'tipo_de_servicio')"));
        Assert.Null(await owner.ExecuteScalarAsync<int?>("SELECT OBJECT_ID(N'dbo.corregir_tipo_servicio_centro', N'P')"));
        // Se conserva como prueba de lo contratado antes del 0126, pero ya no entra nada, ni con los permisos del dueño (la aplicación, además, tiene DENY).
        Assert.Equal("CENTER_SERVICE_TYPE_HISTORY_CLOSED", (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.tipos_servicio_centro (id, centro_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, 1, N'CENTRO_DE_DIA', N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """, new { centerId = oldCenter.CenterId.Value, accountId = op.AccountId.Value }))).Message);
        Assert.Equal(0, await owner.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_centro WHERE centro_id = @Value", new { oldCenter.CenterId.Value }));
    }

    [Fact]
    public async Task La_lista_solo_guarda_centro_y_servicio_cada_centro_tiene_al_menos_uno_con_su_constancia_y_el_reservado_ninguno()
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();

        // Sin texto libre, cifras, fechas ni cuentas: eso está en la constancia.
        Assert.Equal(["centro_id", "servicio_codigo"], await owner.QueryAsync<string>("SELECT name FROM sys.columns WHERE object_id = OBJECT_ID(N'dbo.servicios_centro') ORDER BY column_id"));

        // Ni siendo dueño: un segundo servicio sin su línea de constancia (desde el 0127 un centro puede tener varios, pero solo con ella: anadir_servicio_centro), quitar el único, pasarlo a otro
        // centro (uno sin servicio, que se deshace con el error) o dárselo al reservado.
        foreach (var (sql, expected) in new[]
                 {
                     ("INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'CENTRO_DE_DIA')", "CENTER_SERVICE_TYPE_HISTORY_MISSING"),
                     ("DELETE FROM dbo.servicios_centro WHERE centro_id = @centerId", "CENTER_SERVICES_INVALID"),
                     ("""
                     BEGIN TRANSACTION;
                     INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@bareId, @bareCode, N'Centro sin servicio (ficticio)', 'ACTIVE', SYSUTCDATETIME());
                     UPDATE dbo.servicios_centro SET centro_id = @bareId WHERE centro_id = @centerId;
                     COMMIT;
                     """, "CENTER_SERVICES_INVALID"),
                     ("INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@platformId, N'RESIDENCIA')", "CENTER_SERVICES_INVALID"),
                 })
        {
            var bareId = Guid.NewGuid();
            Assert.Equal(expected, (await Assert.ThrowsAsync<SqlException>(() =>
                owner.ExecuteAsync(sql, new { centerId = center.CenterId, bareId, bareCode = Code(), platformId = PlatformCenter.Id }))).Message);
            Assert.Equal(0, await owner.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.centros WHERE id = @bareId", new { bareId }));
        }

        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal(0, await owner.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.servicios_centro WHERE centro_id = @Id", new { PlatformCenter.Id }));
    }

    [Fact]
    public async Task El_servicio_inicial_solo_lo_fija_Plataforma_con_su_cuenta_una_vez_y_nunca_en_el_centro_reservado()
    {
        const string Initial = "EXEC dbo.fijar_servicio_inicial_centro @centerId, @type, @accountId";
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        var adminScopeId = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });

        // La Administración del centro, sin ámbito o Plataforma firmando con otra cuenta.
        foreach (var (scope, account) in new (TenantScope?, Guid)[]
                 {
                     (new TenantScope(center.AdminSubject, adminScopeId), center.AdminAccountId), (null, op.AccountId.Value), (ScopeOf(op), center.AdminAccountId),
                 })
        {
            using var forbidden = await OpenAsAppUserAsync(scope);
            Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", (await Assert.ThrowsAsync<SqlException>(() =>
                forbidden.ExecuteAsync(Initial, new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = account }))).Message);
        }

        using var platform = await OpenAsAppUserAsync(ScopeOf(op));
        async Task<string> FailAsync(Guid centerId, string type) => (await Assert.ThrowsAsync<SqlException>(() =>
            platform.ExecuteAsync(Initial, new { centerId, type, accountId = op.AccountId.Value }))).Message;
        Assert.Equal("CENTER_SERVICE_TYPE_INVALID", await FailAsync(center.CenterId, "OTRO"));
        Assert.Equal("CENTER_SERVICE_TYPE_CENTER_INVALID", await FailAsync(PlatformCenter.Id, "RESIDENCIA"));
        Assert.Equal("CENTER_SERVICE_TYPE_CENTER_INVALID", await FailAsync(Guid.NewGuid(), "RESIDENCIA"));
        // Un centro que ya tiene servicio (aquí, recién creado) no recibe otro alta: para cambiarlo está la corrección.
        Assert.Equal("CENTER_SERVICE_TYPE_SEQUENCE_INVALID", await FailAsync(center.CenterId, "CENTRO_DE_DIA"));

        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
    }

    [Theory]
    [InlineData("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @account")]
    [InlineData("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @account WHERE id = @scope")]
    public async Task El_servicio_inicial_no_lo_fija_una_cuenta_de_Plataforma_suspendida_ni_con_el_ambito_revocado(string change)
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            Assert.Equal(1, await owner.ExecuteAsync(change, new { account = op.AccountId.Value, scope = op.ProfileScopeId }));
        }

        using var connection = await OpenAsAppUserAsync(ScopeOf(op));
        var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "EXEC dbo.fijar_servicio_inicial_centro @centerId, 'CENTRO_DE_DIA', @accountId", new { centerId = center.CenterId, accountId = op.AccountId.Value }));

        Assert.Equal("CENTER_SERVICE_TYPE_FORBIDDEN", error.Message);
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Varias_altas_de_centros_distintos_a_la_vez_dejan_a_cada_uno_con_su_servicio()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);

        // Ocho a la vez, para que se solapen de verdad: con dos, una puede acabar antes de que empiece la otra.
        var centers = await Task.WhenAll(Enumerable.Range(0, 8).Select(async i =>
        {
            var type = i % 2 == 0 ? CenterServiceType.Residencia : CenterServiceType.CentroDeDia;
            return (Type: type.ToCode(), Center: await Task.Run(() => CreateCenterAsync(op, service, type)));
        }));

        foreach (var (type, center) in centers)
        {
            Assert.Equal($"{type}|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
            Assert.Equal($"{type}:1|{type}|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
        }
    }

    [Fact]
    public async Task Pasar_a_Centro_de_Dia_se_rechaza_con_habitaciones_activas_y_se_permite_con_ellas_desactivadas()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        var roomId = Guid.NewGuid();
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            SELECT @roomId, centro_id, id, N'Habitación 1', 'ACTIVE', SYSUTCDATETIME(), @AdminAccountId FROM dbo.unidades WHERE centro_id = @CenterId
            """, new { roomId, center.CenterId, center.AdminAccountId });

        var rejected = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));

        Assert.False(rejected.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, rejected.Error!.Code);
        Assert.Contains("habitaciones activas", rejected.Error.Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));

        await owner.ExecuteAsync("UPDATE dbo.habitaciones SET estado = 'INACTIVE' WHERE id = @roomId", new { roomId });
        var corrected = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));

        Assert.True(corrected.Ok, corrected.Error?.Message);
        Assert.Equal("CENTRO_DE_DIA:1|RESIDENCIA|ALTA|PLATAFORMA,2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task Al_corregir_el_servicio_del_centro_cambian_tambien_sus_unidades_inactivas_cada_una_con_su_linea()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.Residencia);
        // Una segunda unidad, inactiva y anterior al script (sin línea): la decisión 3 del ADR habla de todas sus unidades, activas o no. Su código va después del de la primera.
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (NEWID(), @CenterId, @code, @code, 'INACTIVE', '2026-01-01T00:00:00', N'RESIDENCIA')
            """, new { center.CenterId, code = $"tip-z{Guid.NewGuid():N}"[..20] });

        var corrected = await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia));

        Assert.True(corrected.Ok, corrected.Error?.Message);
        Assert.Equal("CENTRO_DE_DIA:1|RESIDENCIA|ALTA|PLATAFORMA,2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA;CENTRO_DE_DIA:1|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA",
            await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task Ni_siendo_dueno_una_unidad_pasa_a_Centro_de_Dia_con_habitaciones_activas_aunque_lleve_su_linea_de_correccion()
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            SELECT NEWID(), centro_id, id, N'Habitación 1', 'ACTIVE', SYSUTCDATETIME(), @AdminAccountId FROM dbo.unidades WHERE centro_id = @CenterId
            """, new { center.CenterId, center.AdminAccountId });

        // Todo lo que haría la corrección, a mano y en una transacción: el centro pasa (no tiene personas), pero la unidad con habitaciones no, y el error lo deshace todo.
        var error = await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            BEGIN TRANSACTION;
            INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, N'RESIDENCIA', 2, 0, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME()),
                   (NEWID(), @CenterId, N'CENTRO_DE_DIA', 1, 1, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME());
            UPDATE dbo.servicios_centro SET servicio_codigo = N'CENTRO_DE_DIA' WHERE centro_id = @CenterId;
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, id, 2, N'CENTRO_DE_DIA', N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME() FROM dbo.unidades WHERE centro_id = @CenterId;
            UPDATE dbo.unidades SET tipo_de_servicio = N'CENTRO_DE_DIA' WHERE centro_id = @CenterId;
            COMMIT;
            """, new { center.CenterId, accountId = op.AccountId.Value }));

        Assert.Equal("UNIT_SERVICE_TYPE_IMMUTABLE", error.Message);
        Assert.Equal("RESIDENCIA", await TypeOfAsync(center.CenterId));
        Assert.Equal("RESIDENCIA|1|1|ALTA_CENTRO|PLATAFORMA", await ServiceLinesAsync(center.CenterId));
        Assert.Equal("RESIDENCIA:1|RESIDENCIA|ALTA|PLATAFORMA", await UnitTypesAsync(center.CenterId));
    }

    [Fact]
    public async Task El_tipo_de_una_unidad_nueva_tiene_que_ser_el_servicio_de_su_centro_ni_siendo_dueno()
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();

        Assert.Equal("UNIT_SERVICE_TYPE_INVALID", (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (NEWID(), @CenterId, @code, N'Unidad de otro tipo', 'ACTIVE', SYSUTCDATETIME(), N'CENTRO_DE_DIA')
            """, new { center.CenterId, code = Code() }))).Message);
        // Sin valor por defecto: quien crea la unidad dice su tipo.
        Assert.Equal(515, (await Assert.ThrowsAsync<SqlException>(() => owner.ExecuteAsync("""
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en) VALUES (NEWID(), @CenterId, @code, N'Unidad sin tipo', 'ACTIVE', SYSUTCDATETIME())
            """, new { center.CenterId, code = Code() }))).Number);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_unidad_que_se_crea_durante_la_correccion_espera_y_nunca_queda_con_el_servicio_anterior()
    {
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.Residencia);
        var adminScopeId = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        var structure = AdministracionResidentesTests.BuildEstructura(center.AdminSubject);
        CreateUnitCommand NewUnit(string name) => new(adminScopeId, CenterId.From(center.CenterId), Guid.NewGuid(), Code(), name);

        using var correcting = await FactoryFor(op).OpenAsync();
        using var transaction = correcting.BeginTransaction();
        await correcting.ExecuteAsync(Correct, new { centerId = center.CenterId, type = "CENTRO_DE_DIA", accountId = op.AccountId.Value }, transaction);

        var create = Task.Run(() => structure.CreateUnitAsync(NewUnit("Unidad durante la corrección")));
        await Task.Delay(1500);
        Assert.False(create.IsCompleted, "La unidad nueva debe esperar a que termine la corrección del servicio");
        transaction.Commit();

        var result = await create.WaitAsync(TimeSpan.FromSeconds(30));
        // Si leyó el servicio anterior antes de esperar, se rechaza con un aviso para volver a intentarlo; nunca queda una unidad de Residencia en un Centro de Día.
        if (!result.Ok)
        {
            Assert.Equal(ApplicationFailureCode.Conflict, result.Error!.Code);
            Assert.Contains("vuelve a cargar", result.Error.Message);
        }

        Assert.True((await structure.CreateUnitAsync(NewUnit("Unidad después de la corrección"))).Ok);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId AND tipo_de_servicio <> N'CENTRO_DE_DIA'", new { center.CenterId }));
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.unidades u
             WHERE u.centro_id = @CenterId
               AND NOT EXISTS (SELECT 1 FROM dbo.tipos_servicio_unidad h WHERE h.unidad_id = u.id AND h.tipo_codigo = u.tipo_de_servicio
                                  AND h.numero = (SELECT MAX(x.numero) FROM dbo.tipos_servicio_unidad x WHERE x.unidad_id = u.id))
            """, new { center.CenterId }));
    }

    [Fact]
    public async Task Al_dejar_de_ser_Centro_de_Dia_la_correccion_apaga_la_asistencia_firmada_por_Plataforma_y_con_su_auditoria()
    {
        var op = await CreateOperatorAsync();
        var service = BuildPlatform(op);
        var center = await CreateCenterAsync(op, service, CenterServiceType.CentroDeDia);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, 1, 1, 1, 1, @AdminAccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { center.CenterId, center.AdminAccountId });

        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.Residencia))).Ok);

        var last = await connection.QuerySingleAsync<(Guid Id, int Number, bool On, bool Informed, bool Eipd, Guid Account, string Profile)>("""
            SELECT TOP (1) id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil
              FROM dbo.asistencia_centro WHERE centro_id = @CenterId ORDER BY numero DESC
            """, new { center.CenterId });
        Assert.Equal((2, false, false, false, op.AccountId.Value, "PLATAFORMA"), (last.Number, last.On, last.Informed, last.Eipd, last.Account, last.Profile));
        // Como cuando la apaga la Administración: la auditoría de esa fila, sin datos.
        var audit = await connection.QuerySingleAsync<(Guid Account, string Profile, string Resource, Guid ResourceId)>(
            "SELECT cuenta_id, perfil_activo, tipo_recurso, recurso_id FROM dbo.eventos_auditoria WHERE centro_id = @CenterId AND accion_codigo = N'ATTENDANCE_CENTER_OFF'", new { center.CenterId });
        Assert.Equal((op.AccountId.Value, "PLATAFORMA", "ATTENDANCE", last.Id), audit);

        // Volver a Centro de Día no la enciende: eso lo hace la Administración, con sus confirmaciones.
        Assert.True((await service.ChangeCenterServiceTypeAsync(ChangeOf(op, center.CenterId, CenterServiceType.CentroDeDia))).Ok);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.asistencia_centro WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    [Fact]
    public async Task Una_fila_de_asistencia_firmada_por_Plataforma_solo_la_deja_el_procedimiento_y_nunca_enciende()
    {
        const string Insert = """
            INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, 2, @on, 0, 0, @accountId, N'PLATAFORMA', SYSUTCDATETIME())
            """;
        var op = await CreateOperatorAsync();
        var center = await CreateCenterAsync(op, BuildPlatform(op), CenterServiceType.CentroDeDia);
        var adminScopeId = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @CenterId AND perfil_codigo = 'ADMINISTRACION'", new { center.CenterId });
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, 1, 1, 1, 1, @AdminAccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { center.CenterId, center.AdminAccountId });

        // Ni la Administración del centro, como el usuario de la aplicación, firmando como Plataforma.
        using (var asAdmin = await OpenAsAppUserAsync(new TenantScope(center.AdminSubject, adminScopeId)))
        {
            Assert.Equal("ASSISTANCE_CENTER_INVALID", (await Assert.ThrowsAsync<SqlException>(() =>
                asAdmin.ExecuteAsync(Insert, new { centerId = center.CenterId, on = false, accountId = center.AdminAccountId }))).Message);
        }

        // Ni el dueño enciende con una fila de Plataforma (restricción de la tabla).
        Assert.Equal(547, (await Assert.ThrowsAsync<SqlException>(() =>
            owner.ExecuteAsync(Insert, new { centerId = center.CenterId, on = true, accountId = op.AccountId.Value }))).Number);
        Assert.Equal(1, await owner.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.asistencia_centro WHERE centro_id = @CenterId", new { center.CenterId }));
    }
}
