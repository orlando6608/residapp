using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Structure;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Un centro con los dos servicios (ADR 0020, script 0127, PR A): los procedimientos de Plataforma que añaden y quitan un servicio y crean unidades, con la petición del centro y su auditoría sin
/// unidad; la asistencia por persona en un centro mixto (condición 1.1 del DPO: a quien está en una unidad de residencia no se le anota nada ni sale en ninguna lectura); el apagado automático al
/// desactivar la última unidad de día; y el horario de comunicados por servicio. Los procedimientos se llaman con el ámbito de Plataforma en la sesión de SQL, como en producción.
/// Va en la colección <c>AvisoCambioCita</c>, como <see cref="TipoServicioCentroTests"/>: una prueba deja la corrección de una unidad a medias unos segundos, con la fila del centro bloqueada.
/// </summary>
[Collection("AvisoCambioCita")]
public partial class SegundoServicioTests
{
    private sealed class FixedTenant(TenantScope? scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult(scope);
    }

    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed record Operator(string Subject, Guid AccountId, Guid ProfileScopeId);

    /// <summary>Un centro de día con una unidad de residencia añadida por Plataforma y una persona en cada una.</summary>
    private sealed record Mixed(Day Center, Guid ResidenceUnitId, Guid ResidenceResidentId, Operator Op);

    private static DateOnly Today => CenterTime.TodayAt(DateTimeOffset.UtcNow);

    private static string Code() => $"seg-{Guid.NewGuid():N}"[..20];

    private static async Task<Operator> CreateOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var subject = $"test-seg-{Guid.NewGuid():N}"[..28];
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Operador del segundo servicio', 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject, profileScopeId, centerId = PlatformCenter.Id });
        return new Operator(subject, accountId, profileScopeId);
    }

    private static Task<SqlConnection> OpenAsAsync(Operator op) =>
        new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(op.Subject, op.ProfileScopeId))).OpenAsync();

    private static async Task<string> RequestAsync(Operator op, string procedure, object parameters)
    {
        using var connection = await OpenAsAsync(op);
        var values = new DynamicParameters(parameters);
        values.Add("referencia", dbType: DbType.String, size: 40, direction: ParameterDirection.Output);
        await connection.ExecuteAsync(procedure, values, commandType: CommandType.StoredProcedure);
        return values.Get<string>("referencia");
    }

    private static Task<string> AddServiceAsync(Operator op, Guid centerId, string service, DateTime? receivedAt = null) => RequestAsync(op, "dbo.anadir_servicio_centro", new
    {
        centro_id = centerId, servicio_codigo = service, canal_codigo = "CORREO", recibida_en = receivedAt ?? DateTime.UtcNow.AddMinutes(-5), cuenta_id = op.AccountId,
    });

    private static Task<string> RemoveServiceAsync(Operator op, Guid centerId, string service) => RequestAsync(op, "dbo.quitar_servicio_centro", new
    {
        centro_id = centerId, servicio_codigo = service, canal_codigo = "TICKET", recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = op.AccountId,
    });

    private static Task<string> CreatePlatformUnitAsync(Operator op, Guid centerId, Guid unitId, string type, string? code = null, string? name = null) =>
        RequestAsync(op, "dbo.crear_unidad_plataforma", new
        {
            centro_id = centerId, unidad_id = unitId, codigo = code ?? Code(), nombre = name ?? $"Unidad {Code()} (ficticia)", tipo_codigo = type, canal_codigo = "TELEFONO",
            recibida_en = DateTime.UtcNow.AddMinutes(-5), cuenta_id = op.AccountId,
        });

    private static async Task<Mixed> CreateMixedAsync()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        await AddServiceAsync(op, center.CenterId, "RESIDENCIA");
        var unitId = Guid.NewGuid();
        await CreatePlatformUnitAsync(op, center.CenterId, unitId, "RESIDENCIA");
        var resident = await DayCenterFixture.AddResidentAsync(center.AccountId, center.CenterId, unitId, "Persona de la residencia (ficticia)");
        return new Mixed(center, unitId, resident, op);
    }

    /// <summary>Un perfil del centro con todas las unidades indicadas en su ámbito.</summary>
    private static async Task<SeededProfile> StaffAsync(SystemProfile profile, Guid centerId, Guid grantedBy, params Guid[] units)
    {
        var who = await SeedFixture.AddProfileToCenterAsync(profile, CenterId.From(centerId), UnitId.From(units[0]));
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        foreach (var unit in units.Skip(1))
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scope, @centerId, @unit, SYSUTCDATETIME(), @grantedBy)
                """, new { scope = who.ProfileScopeId, centerId, unit, grantedBy });
        }

        return who;
    }

    private static AttendanceApplicationService Attendance(SeededProfile profile) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(profile.ExternalSubject), new SqlAttendanceRepository(TestDatabase.ConnectionFactory), TimeProvider.System);

    private static AccountAdministrationAccess AccessOf(SeededProfile admin) => new(admin.ProfileScopeId, admin.AccountId, admin.CenterId);

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado");
    }

    private static async Task<int> SqlErrorAsync(Func<Task> action) => (await Assert.ThrowsAsync<SqlException>(action)).Number;

    [Fact]
    public async Task Anadir_y_quitar_un_servicio_dejan_su_linea_con_la_peticion_y_su_auditoria_sin_unidad_y_siguen_sus_reglas()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        var adminScope = await ScalarAsync<Guid>(
            "SELECT id FROM dbo.ambitos_perfil WHERE cuenta_id = @AccountId AND perfil_codigo = 'ADMINISTRACION'", new { center.AccountId });
        var admin = new Operator(center.AdminSubject, center.AccountId, adminScope);

        Assert.Equal(51136, await SqlErrorAsync(() => AddServiceAsync(admin, center.CenterId, "RESIDENCIA")));
        Assert.Equal(51204, await SqlErrorAsync(() => AddServiceAsync(op, center.CenterId, "RESIDENCIA", DateTime.UtcNow.AddHours(1))));
        Assert.Equal(51202, await SqlErrorAsync(() => RemoveServiceAsync(op, center.CenterId, "CENTRO_DE_DIA")));

        Assert.Equal("RESIDENCIA-0001", await AddServiceAsync(op, center.CenterId, "RESIDENCIA"));
        Assert.Equal(51200, await SqlErrorAsync(() => AddServiceAsync(op, center.CenterId, "RESIDENCIA")));
        // El Centro de Día tiene una unidad activa; la residencia, ninguna.
        Assert.Equal(51203, await SqlErrorAsync(() => RemoveServiceAsync(op, center.CenterId, "CENTRO_DE_DIA")));
        Assert.Equal("RESIDENCIA-0002", await RemoveServiceAsync(op, center.CenterId, "RESIDENCIA"));
        Assert.Equal(51201, await SqlErrorAsync(() => RemoveServiceAsync(op, center.CenterId, "RESIDENCIA")));

        Assert.Equal("CENTRO_DE_DIA", await ScalarAsync<string>(
            "SELECT STRING_AGG(servicio_codigo, ',') FROM dbo.servicios_centro WHERE centro_id = @CenterId", new { center.CenterId }));
        Assert.Equal("RESIDENCIA|1|1|RESIDENCIA-0001|CORREO|PLATAFORMA;RESIDENCIA|2|0|RESIDENCIA-0002|TICKET|PLATAFORMA", await ScalarAsync<string>("""
            SELECT STRING_AGG(CONCAT(servicio_codigo, '|', numero, '|', CAST(vigente AS INT), '|', referencia_solicitud, '|', canal_codigo, '|', cambiado_por_perfil), ';')
                   WITHIN GROUP (ORDER BY numero)
              FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId AND motivo_codigo = N'PETICION_CENTRO'
            """, new { center.CenterId }));
        // La auditoría, sin unidad (condición 5.2 del DPO), con la línea como recurso.
        Assert.Equal("CENTER_SERVICE_ADD|PLATAFORMA|1|1;CENTER_SERVICE_REMOVE|PLATAFORMA|1|1", await ScalarAsync<string>("""
            SELECT STRING_AGG(CONCAT(audit.accion_codigo, '|', audit.perfil_activo, '|', CASE WHEN audit.unidad_id IS NULL THEN 1 ELSE 0 END, '|',
                                     CASE WHEN line.id IS NULL THEN 0 ELSE 1 END), ';') WITHIN GROUP (ORDER BY audit.ocurrido_en, audit.accion_codigo)
              FROM dbo.eventos_auditoria audit
              LEFT JOIN dbo.servicios_centro_constancia line ON line.id = audit.recurso_id
             WHERE audit.centro_id = @CenterId AND audit.tipo_recurso = N'CENTER_SERVICE'
            """, new { center.CenterId }));
        // El horario del servicio quitado se conserva, por si vuelve.
        Assert.Equal("CENTRO_DE_DIA,RESIDENCIA", await ScalarAsync<string>(
            "SELECT STRING_AGG(servicio_codigo, ',') WITHIN GROUP (ORDER BY servicio_codigo) FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId", new { center.CenterId }));
    }

    public static TheoryData<string, string?, int?> InvalidRequests => new()
    {
        { "anadir_servicio_centro", null, -5 },
        { "anadir_servicio_centro", "FAX", -5 },
        { "anadir_servicio_centro", "correo", -5 },
        { "anadir_servicio_centro", "CORREO ", -5 },
        { "anadir_servicio_centro", "CORREO", null },
        { "anadir_servicio_centro", "CORREO", 60 },
        { "quitar_servicio_centro", null, -5 },
        { "quitar_servicio_centro", "TICKET ", -5 },
        { "quitar_servicio_centro", "CORREO", 60 },
        { "crear_unidad_plataforma", "OTRO ", -5 },
        { "crear_unidad_plataforma", "CORREO", null },
    };

    /// <summary>Sin una petición completa (vía de la lista cerrada y fecha no futura) no se escribe nada, en ninguno de los tres procedimientos que la piden (condición 2 del DPO).</summary>
    [Theory]
    [MemberData(nameof(InvalidRequests))]
    public async Task Sin_una_peticion_valida_del_centro_ningun_procedimiento_escribe_nada(string procedure, string? channel, int? minutesFromNow)
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var before = await ScalarAsync<int>("""
            SELECT (SELECT COUNT(*) FROM dbo.servicios_centro_constancia WHERE centro_id = @centerId) + (SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE centro_id = @centerId)
                 + (SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId)
            """, new { centerId });
        var receivedAt = minutesFromNow is { } minutes ? DateTime.UtcNow.AddMinutes(minutes) : (DateTime?)null;
        object parameters = procedure == "crear_unidad_plataforma"
            ? new
            {
                centro_id = centerId, unidad_id = Guid.NewGuid(), codigo = Code(), nombre = "Unidad sin petición (ficticia)", tipo_codigo = "RESIDENCIA", canal_codigo = channel,
                recibida_en = receivedAt, cuenta_id = mixed.Op.AccountId,
            }
            : new { centro_id = centerId, servicio_codigo = "RESIDENCIA", canal_codigo = channel, recibida_en = receivedAt, cuenta_id = mixed.Op.AccountId };

        // El centro ya tiene la residencia: si la petición se diera por buena, añadirla fallaría por otro motivo; el código dice que se rechaza por la petición.
        Assert.Equal(51204, await SqlErrorAsync(() => RequestAsync(mixed.Op, $"dbo.{procedure}", parameters)));
        Assert.Equal(before, await ScalarAsync<int>("""
            SELECT (SELECT COUNT(*) FROM dbo.servicios_centro_constancia WHERE centro_id = @centerId) + (SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE centro_id = @centerId)
                 + (SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId)
            """, new { centerId }));
    }

    [Fact]
    public async Task Plataforma_crea_las_unidades_de_un_centro_con_dos_servicios_sin_concederlas_y_la_Administracion_no()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var op = await CreateOperatorAsync();
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId);

        // Con un solo servicio la unidad la crea la Administración, que no elige el tipo.
        Assert.Equal(51213, await SqlErrorAsync(() => CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), "CENTRO_DE_DIA")));

        await AddServiceAsync(op, center.CenterId, "RESIDENCIA");
        var unitId = Guid.NewGuid();
        var code = Code();
        Assert.Equal("UNIDAD-0001", await CreatePlatformUnitAsync(op, center.CenterId, unitId, "RESIDENCIA", code, "Planta de residencia (ficticia)"));
        Assert.Equal(51210, await SqlErrorAsync(() => CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), "RESIDENCIA", code)));
        Assert.Equal(51211, await SqlErrorAsync(() => CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), "RESIDENCIA", name: "Planta de residencia (ficticia)")));
        Assert.Equal("UNIDAD-0002", await CreatePlatformUnitAsync(op, center.CenterId, Guid.NewGuid(), "CENTRO_DE_DIA"));

        Assert.Equal("RESIDENCIA|1|RESIDENCIA|ALTA|PLATAFORMA|UNIDAD-0001|TELEFONO", await ScalarAsync<string>("""
            SELECT CONCAT(unit.tipo_de_servicio, '|', line.numero, '|', line.tipo_codigo, '|', line.motivo_codigo, '|', line.cambiado_por_perfil, '|', line.referencia_solicitud, '|', line.canal_codigo)
              FROM dbo.unidades unit JOIN dbo.tipos_servicio_unidad line ON line.unidad_id = unit.id
             WHERE unit.id = @unitId
            """, new { unitId }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.ambitos_perfil_unidad WHERE unidad_id = @unitId", new { unitId }));
        Assert.Equal("PLATAFORMA|1", await ScalarAsync<string>("""
            SELECT CONCAT(perfil_activo, '|', CASE WHEN unidad_id IS NULL THEN 1 ELSE 0 END)
              FROM dbo.eventos_auditoria WHERE centro_id = @CenterId AND recurso_id = @unitId AND accion_codigo = N'UNIT_CREATE'
            """, new { center.CenterId, unitId }));

        var byAdministration = await Assert.ThrowsAsync<DomainValidationException>(() => new SqlCenterStructureRepository(TestDatabase.ConnectionFactory)
            .CreateUnitAsync(AccessOf(admin), Guid.NewGuid(), new CenterUnitData(Code(), "Unidad de la Administración (ficticia)")));
        Assert.Equal("UNIT_CREATE_PLATFORM_ONLY", byAdministration.Code);
    }

    private static async Task CorrectUnitAsync(Operator op, Guid centerId, Guid unitId, string type)
    {
        using var connection = await OpenAsAsync(op);
        await connection.ExecuteAsync("dbo.corregir_tipo_unidad", new { centro_id = centerId, unidad_id = unitId, tipo_codigo = type, cuenta_id = op.AccountId },
            commandType: CommandType.StoredProcedure);
    }

    [Fact]
    public async Task Plataforma_corrige_el_tipo_de_una_unidad_sin_personas_con_su_linea_y_su_auditoria_y_nunca_el_de_una_que_las_ha_tenido()
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var op = mixed.Op;
        var empty = Guid.NewGuid();
        await CreatePlatformUnitAsync(op, centerId, empty, "RESIDENCIA");

        Assert.Equal(51214, await SqlErrorAsync(() => CorrectUnitAsync(op, centerId, empty, "RESIDENCIA")));
        // Con personas, ahora o antes: la del centro de día y la de la residencia.
        Assert.Equal(51196, await SqlErrorAsync(() => CorrectUnitAsync(op, centerId, mixed.ResidenceUnitId, "CENTRO_DE_DIA")));
        Assert.Equal(51196, await SqlErrorAsync(() => CorrectUnitAsync(op, centerId, mixed.Center.UnitId, "RESIDENCIA")));
        // Una habitación activa no cabe en una unidad de día.
        var room = Guid.NewGuid();
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@room, @centerId, @empty, N'Habitación 1 (ficticia)', 'ACTIVE', SYSUTCDATETIME(), @account)
                """, new { room, centerId, empty, account = mixed.Center.AccountId });
            Assert.Equal(51207, await SqlErrorAsync(() => CorrectUnitAsync(op, centerId, empty, "CENTRO_DE_DIA")));
            await owner.ExecuteAsync("UPDATE dbo.habitaciones SET estado = 'INACTIVE' WHERE id = @room", new { room });
        }

        await CorrectUnitAsync(op, centerId, empty, "CENTRO_DE_DIA");

        Assert.Equal("CENTRO_DE_DIA|1|RESIDENCIA|ALTA|PLATAFORMA;2|CENTRO_DE_DIA|ERROR_DE_ALTA|PLATAFORMA", await ScalarAsync<string>("""
            SELECT CONCAT(MAX(unit.tipo_de_servicio), '|', STRING_AGG(CONCAT(line.numero, '|', line.tipo_codigo, '|', line.motivo_codigo, '|', line.cambiado_por_perfil), ';')
                                                         WITHIN GROUP (ORDER BY line.numero))
              FROM dbo.unidades unit JOIN dbo.tipos_servicio_unidad line ON line.unidad_id = unit.id
             WHERE unit.id = @empty
            """, new { empty }));
        Assert.Equal("PLATAFORMA|1", await ScalarAsync<string>("""
            SELECT CONCAT(audit.perfil_activo, '|', CASE WHEN audit.unidad_id IS NULL THEN 1 ELSE 0 END)
              FROM dbo.eventos_auditoria audit JOIN dbo.tipos_servicio_unidad line ON line.id = audit.recurso_id
             WHERE audit.centro_id = @centerId AND audit.accion_codigo = N'UNIT_SERVICE_TYPE_CHANGE' AND line.unidad_id = @empty
            """, new { centerId, empty }));

        // Con un solo servicio no se corrige una unidad, sino el centro entero.
        var single = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        Assert.Equal(51213, await SqlErrorAsync(() => CorrectUnitAsync(op, single.CenterId, single.UnitId, "RESIDENCIA")));
    }

    /// <summary>Lo mismo que hace la corrección de un tipo (su línea y después el cambio), escrito a mano por el dueño de la base.</summary>
    private static async Task CorrectByHandAsync(Operator op, Guid centerId, Guid unitId, string type)
    {
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            SET XACT_ABORT ON;
            BEGIN TRANSACTION;
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), @centerId, @unitId, ISNULL(MAX(numero), 0) + 1, @type, N'ERROR_DE_ALTA', @accountId, N'PLATAFORMA', SYSUTCDATETIME()
              FROM dbo.tipos_servicio_unidad WHERE unidad_id = @unitId;
            UPDATE dbo.unidades SET tipo_de_servicio = @type WHERE centro_id = @centerId AND id = @unitId;
            COMMIT;
            """, new { centerId, unitId, type, accountId = op.AccountId });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Ni_siendo_dueno_cambia_el_tipo_de_una_unidad_que_tiene_o_ha_tenido_personas(bool alreadyLeft)
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var empty = Guid.NewGuid();
        await CreatePlatformUnitAsync(mixed.Op, centerId, empty, "RESIDENCIA");
        if (alreadyLeft)
        {
            using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
            await owner.ExecuteAsync(
                "UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = SYSUTCDATETIME() WHERE centro_id = @centerId AND vigente_hasta IS NULL", new { centerId });
        }

        Assert.Equal(51196, await SqlErrorAsync(() => CorrectByHandAsync(mixed.Op, centerId, mixed.ResidenceUnitId, "CENTRO_DE_DIA")));
        Assert.Equal(51196, await SqlErrorAsync(() => CorrectByHandAsync(mixed.Op, centerId, mixed.Center.UnitId, "RESIDENCIA")));
        // Lo mismo en una unidad por la que no ha pasado nadie sí entra: lo que para a las otras dos son las personas.
        await CorrectByHandAsync(mixed.Op, centerId, empty, "CENTRO_DE_DIA");

        Assert.Equal("CENTRO_DE_DIA|RESIDENCIA|CENTRO_DE_DIA", await ScalarAsync<string>("""
            SELECT CONCAT((SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @day), '|', (SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @residence), '|',
                          (SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @empty))
            """, new { day = mixed.Center.UnitId, residence = mixed.ResidenceUnitId, empty }));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WHERE centro_id = @centerId AND motivo_codigo = N'ERROR_DE_ALTA'", new { centerId }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_alta_en_una_unidad_cuyo_tipo_se_esta_corrigiendo_espera_y_entra_con_el_tipo_nuevo()
    {
        var mixed = await CreateMixedAsync();
        var centerId = mixed.Center.CenterId;
        var unitId = Guid.NewGuid();
        await CreatePlatformUnitAsync(mixed.Op, centerId, unitId, "RESIDENCIA");

        // La corrección, a medias: el procedimiento ya ha cambiado el tipo dentro de una transacción que sigue abierta.
        using var correcting = await OpenAsAsync(mixed.Op);
        using var correction = correcting.BeginTransaction();
        await correcting.ExecuteAsync("dbo.corregir_tipo_unidad", new { centro_id = centerId, unidad_id = unitId, tipo_codigo = "CENTRO_DE_DIA", cuenta_id = mixed.Op.AccountId },
            correction, commandType: CommandType.StoredProcedure);

        var admission = Task.Run(() => DayCenterFixture.AddResidentAsync(mixed.Center.AccountId, centerId, unitId, "Persona que entra durante la corrección (ficticia)"));
        await Task.Delay(1500);
        Assert.False(admission.IsCompleted, "El alta en la unidad debe esperar a que termine la corrección de su tipo");
        correction.Commit();

        var resident = await admission.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal("CENTRO_DE_DIA", await ScalarAsync<string>("""
            SELECT unit.tipo_de_servicio FROM dbo.intervalos_ubicacion_residente location JOIN dbo.unidades unit ON unit.id = location.unidad_id
             WHERE location.residente_id = @resident AND location.vigente_hasta IS NULL
            """, new { resident }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_pauta_que_llega_mientras_se_traslada_a_la_persona_a_la_residencia_espera_y_no_se_guarda()
    {
        var mixed = await CreateMixedAsync();
        var units = new[] { mixed.Center.UnitId, mixed.ResidenceUnitId };
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        // El traslado, a medias: cierra el intervalo en la unidad de día y abre otro en la residencia, sin confirmar.
        using var mover = await TestDatabase.ConnectionFactory.OpenAsync();
        using var move = mover.BeginTransaction();
        await mover.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @current UNIQUEIDENTIFIER =
                (SELECT id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL);
            UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE id = @current;
            INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
            SELECT NEWID(), residente_id, centro_id, episodio_id, @residenceUnit, @now, NULL, @now, modificado_por_cuenta_id, modificado_por_perfil
              FROM dbo.intervalos_ubicacion_residente WHERE id = @current;
            """, new { resident = mixed.Center.ResidentId, residenceUnit = mixed.ResidenceUnitId }, move);

        var pattern = Task.Run(() => Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(
            nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(mixed.Center.ResidentId), 0, AttendanceRules.Mask(DayOfWeek.Tuesday))));
        await Task.Delay(1500);
        Assert.False(pattern.IsCompleted, "La pauta debe esperar al traslado que está a medias");
        move.Commit();

        Assert.False((await pattern.WaitAsync(TimeSpan.FromSeconds(30))).Ok);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.asistencia_pauta WHERE residente_id = @ResidentId", new { mixed.Center.ResidentId }));
    }

    [Fact]
    public async Task Corregir_a_residencia_la_ultima_unidad_de_dia_apaga_la_asistencia_con_una_fila_de_Plataforma()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var op = await CreateOperatorAsync();
        await AddServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
        var dayUnit = Guid.NewGuid();
        await CreatePlatformUnitAsync(op, center.CenterId, dayUnit, "CENTRO_DE_DIA");
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId, dayUnit);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        await CorrectUnitAsync(op, center.CenterId, dayUnit, "RESIDENCIA");

        Assert.Equal("0|PLATAFORMA|1", await ScalarAsync<string>("""
            SELECT TOP (1) CONCAT(CAST(switch.activa AS INT), '|', switch.cambiado_por_perfil, '|',
                                  (SELECT COUNT(*) FROM dbo.eventos_auditoria audit WHERE audit.recurso_id = switch.id AND audit.accion_codigo = N'ATTENDANCE_CENTER_OFF'))
              FROM dbo.asistencia_centro switch WHERE switch.centro_id = @CenterId ORDER BY switch.numero DESC
            """, new { center.CenterId }));
    }

    [Fact]
    public async Task En_un_centro_con_los_dos_servicios_a_quien_esta_en_la_residencia_no_se_le_anota_nada_ni_sale_en_la_asistencia()
    {
        var mixed = await CreateMixedAsync();
        var units = new[] { mixed.Center.UnitId, mixed.ResidenceUnitId };
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);
        var dayPerson = ResidentId.From(mixed.Center.ResidentId);
        var residencePerson = ResidentId.From(mixed.ResidenceResidentId);
        var weekdays = AttendanceRules.Mask(DayOfWeek.Monday) | AttendanceRules.Mask(DayOfWeek.Thursday);

        // Escribir: a la persona de la unidad de día, sí; a la de la residencia, ni la marca, ni la pauta, ni una ausencia.
        var dayMark = await Attendance(nurse).RecordAsync(new RecordAttendanceCommand(nurse.ProfileScopeId, nurse.CenterId, dayPerson, Today, AttendanceState.Asistio, null, null));
        Assert.True(dayMark.Ok, dayMark.Error?.Message);
        var residenceMark = await Attendance(nurse).RecordAsync(new RecordAttendanceCommand(nurse.ProfileScopeId, nurse.CenterId, residencePerson, Today, AttendanceState.Asistio, null, null));
        Assert.Equal(ApplicationFailureCode.InvalidInput, residenceMark.Error!.Code);
        Assert.Contains("solo se anota de quien está en una unidad de Centro de Día", residenceMark.Error.Message);
        Assert.True((await Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(nurse.ProfileScopeId, nurse.CenterId, dayPerson, 0, weekdays))).Ok);
        Assert.False((await Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(nurse.ProfileScopeId, nurse.CenterId, residencePerson, 0, weekdays))).Ok);
        Assert.False((await Attendance(admin).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            admin.ProfileScopeId, admin.CenterId, residencePerson, Today.AddDays(1), Today.AddDays(2), AbsenceReason.Vacaciones))).Ok);
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT (SELECT COUNT(*) FROM dbo.asistencia_dia WHERE residente_id = @id) + (SELECT COUNT(*) FROM dbo.asistencia_pauta WHERE residente_id = @id)
                 + (SELECT COUNT(*) FROM dbo.ausencias_programadas WHERE residente_id = @id)
            """, new { id = mixed.ResidenceResidentId }));

        // Leer: no sale en la lista del día, ni en el seguimiento, ni en las ausencias, y su pauta no se lee.
        var list = await Attendance(nurse).ListDayAsync(nurse.ProfileScopeId, nurse.CenterId, Today);
        Assert.True(list.Ok, list.Error?.Message);
        Assert.Contains(list.Value!, entry => entry.ResidentId == dayPerson);
        Assert.DoesNotContain(list.Value!, entry => entry.ResidentId == residencePerson);
        var followUp = await Attendance(admin).ListFollowUpAsync(admin.ProfileScopeId, admin.CenterId);
        Assert.True(followUp.Ok, followUp.Error?.Message);
        Assert.DoesNotContain(followUp.Value!.Absences, row => row.ResidentId == residencePerson);
        Assert.DoesNotContain(followUp.Value.Unmarked, row => row.ResidentId == residencePerson);
        Assert.DoesNotContain(followUp.Value.WithoutPattern, row => row.ResidentId == residencePerson);
        var absences = await Attendance(admin).ListAbsencesAsync(admin.ProfileScopeId, admin.CenterId, null);
        Assert.True(absences.Ok, absences.Error?.Message);
        Assert.DoesNotContain(absences.Value!, absence => absence.ResidentId == residencePerson);
        Assert.False((await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, residencePerson)).Ok);
        Assert.True((await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, dayPerson)).Ok);
    }

    [Fact]
    public async Task Desactivar_la_ultima_unidad_de_dia_apaga_la_asistencia_y_una_unidad_de_un_servicio_quitado_no_se_reactiva()
    {
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var op = await CreateOperatorAsync();
        await AddServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
        var dayUnit = Guid.NewGuid();
        await CreatePlatformUnitAsync(op, center.CenterId, dayUnit, "CENTRO_DE_DIA");
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId, dayUnit);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        // La base no deja la asistencia encendida sin ninguna unidad de día activa, ni siendo dueño.
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            Assert.Equal(51208, await SqlErrorAsync(() => owner.ExecuteAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @dayUnit", new { dayUnit })));
        }

        var structure = new SqlCenterStructureRepository(TestDatabase.ConnectionFactory);
        await structure.ChangeUnitStatusAsync(AccessOf(admin), UnitId.From(dayUnit), active: false);

        var state = await Attendance(admin).ReadCenterAsync(admin.ProfileScopeId, admin.CenterId);
        Assert.True(state.Ok, state.Error?.Message);
        Assert.False(state.Value!.Active);
        Assert.Equal("0|0|0|ADMINISTRACION", await ScalarAsync<string>("""
            SELECT TOP (1) CONCAT(CAST(activa AS INT), '|', CAST(confirma_informada AS INT), '|', CAST(confirma_eipd AS INT), '|', cambiado_por_perfil)
              FROM dbo.asistencia_centro WHERE centro_id = @CenterId ORDER BY numero DESC
            """, new { center.CenterId }));
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.eventos_auditoria
             WHERE centro_id = @CenterId AND accion_codigo = N'ATTENDANCE_CENTER_OFF' AND perfil_activo = N'ADMINISTRACION' AND cuenta_id = @AccountId
            """, new { center.CenterId, AccountId = admin.AccountId.Value }));
        // Sin unidad de día activa no se vuelve a encender, y se dice por qué.
        var again = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, state.Value.Number, true, true, true));
        Assert.Equal(ApplicationFailureCode.Conflict, again.Error!.Code);
        Assert.Contains("necesita al menos una unidad de Centro de Día activa", again.Error.Message);

        await RemoveServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
        var reactivate = await Assert.ThrowsAsync<DomainValidationException>(() => structure.ChangeUnitStatusAsync(AccessOf(admin), UnitId.From(dayUnit), active: true));
        Assert.Equal("UNIT_SERVICE_NOT_OFFERED", reactivate.Code);
    }

    [Fact]
    public async Task Cada_persona_toma_el_horario_de_comunicados_del_servicio_de_su_unidad_y_la_pantalla_de_un_solo_horario_no_guarda()
    {
        var mixed = await CreateMixedAsync();
        var centerId = CenterId.From(mixed.Center.CenterId);
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);

        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            Assert.Equal(FamilyCommunicationScheduleSettings.DayCenterDefault,
                await SqlFamilyCommunicationScheduleRepository.ReadForResidentAsync(connection, null, centerId, mixed.Center.ResidentId, null, CancellationToken.None));
            Assert.Equal(FamilyCommunicationScheduleSettings.Default,
                await SqlFamilyCommunicationScheduleRepository.ReadForResidentAsync(connection, null, centerId, mixed.ResidenceResidentId, null, CancellationToken.None));
        }

        var save = await Assert.ThrowsAsync<DomainValidationException>(() => new SqlFamilyCommunicationScheduleRepository(TestDatabase.ConnectionFactory)
            .SaveAsync(AccessOf(admin), 0, new FamilyCommunicationScheduleSettings(new TimeOnly(20, 0), TimeSpan.FromMinutes(45))));
        Assert.Equal("FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES", save.Code);
        Assert.Equal("CENTRO_DE_DIA|17:30:00|60;RESIDENCIA|19:00:00|60", await ScalarAsync<string>("""
            SELECT STRING_AGG(CONCAT(servicio_codigo, '|', hora_publicacion, '|', margen_minutos), ';') WITHIN GROUP (ORDER BY servicio_codigo)
              FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId
            """, new { mixed.Center.CenterId }));
    }

    [Fact]
    public async Task El_Centro_de_Dia_anadido_nace_a_las_17_30_y_el_que_ya_tenia_las_18_00_las_conserva_al_darse_de_baja_y_volver()
    {
        // Scripts 0128 y 0140: la hora y el margen nuevos son solo para lo que nace; una fila que ya existe no se toca.
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.Residencia);
        var op = await CreateOperatorAsync();
        Task<string> DayRowAsync() => ScalarAsync<string>("""
            SELECT CONCAT(hora_publicacion, '|', margen_minutos) FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId AND servicio_codigo = N'CENTRO_DE_DIA'
            """, new { center.CenterId });

        await AddServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
        Assert.Equal("17:30:00|60", await DayRowAsync());

        // Como quedó un centro creado entre el 0128 y el 0140 (17:30 y 30 minutos) y, después, uno anterior al 0128 (18:00 y 30 minutos).
        foreach (var (time, expected) in new[] { ("17:30", "17:30:00|30"), ("18:00", "18:00:00|30") })
        {
            using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
            {
                await connection.ExecuteAsync(
                    "UPDATE dbo.comunicados_horario_centro SET hora_publicacion = @time, margen_minutos = 30 WHERE centro_id = @CenterId AND servicio_codigo = N'CENTRO_DE_DIA'",
                    new { center.CenterId, time });
            }

            await RemoveServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
            await AddServiceAsync(op, center.CenterId, "CENTRO_DE_DIA");
            Assert.Equal(expected, await DayRowAsync());
        }
    }

    private static FamilyCommunicationScheduleApplicationService Schedules(SeededProfile admin) => new(
        new AdministrationAccessResolver(new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(admin.ExternalSubject)),
        new SqlFamilyCommunicationScheduleRepository(TestDatabase.ConnectionFactory));

    private static SaveFamilyCommunicationSchedulesCommand SaveSchedules(
        SeededProfile admin, int version, (CenterServiceType Service, double Hour, int Margin)[] services, FamilyCommunicationSummaryFrequency frequency = FamilyCommunicationSummaryFrequency.Semanal) =>
        new(admin.ProfileScopeId, admin.CenterId, version, services.Select(s => new ServiceScheduleInput(s.Service, TimeOnly.FromTimeSpan(TimeSpan.FromHours(s.Hour)), s.Margin)).ToList(), frequency);

    [Fact]
    public async Task El_horario_por_servicio_se_lee_y_se_guarda_con_version_historial_por_servicio_y_una_sola_frecuencia()
    {
        var mixed = await CreateMixedAsync();
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);
        var schedules = Schedules(admin);

        var initial = (await schedules.ReadByServiceAsync(admin.ProfileScopeId, admin.CenterId)).Value!;
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia], initial.Services.Select(s => s.Service));
        Assert.Equal(FamilyCommunicationScheduleSettings.Default, initial.Services[0].Settings);
        Assert.Equal(FamilyCommunicationScheduleSettings.DayCenterDefault, initial.Services[1].Settings);
        Assert.Empty(initial.History);
        Assert.Equal(0, initial.Version);

        // Solo cambia un servicio: una fila de historial, con su servicio, y el otro horario queda como estaba.
        var first = await schedules.SaveByServiceAsync(SaveSchedules(admin, 0, [(CenterServiceType.Residencia, 20, 90), (CenterServiceType.CentroDeDia, 17.5, 60)]));
        Assert.Equal(1, first.Value);
        // Sin cambios no se anota nada ni sube la versión.
        var unchanged = await schedules.SaveByServiceAsync(SaveSchedules(admin, 1, [(CenterServiceType.Residencia, 20, 90), (CenterServiceType.CentroDeDia, 17.5, 60)]));
        Assert.Equal(1, unchanged.Value);
        // La frecuencia es una por centro: cambiarla escribe una fila de historial por servicio.
        var second = await schedules.SaveByServiceAsync(SaveSchedules(admin, 1, [(CenterServiceType.Residencia, 20, 90), (CenterServiceType.CentroDeDia, 17.5, 60)], FamilyCommunicationSummaryFrequency.Diaria));
        Assert.Equal(3, second.Value);

        var view = (await schedules.ReadByServiceAsync(admin.ProfileScopeId, admin.CenterId)).Value!;
        Assert.Equal(3, view.Version);
        Assert.Equal(FamilyCommunicationSummaryFrequency.Diaria, view.SummaryFrequency);
        Assert.All(view.Services, s => Assert.Equal(FamilyCommunicationSummaryFrequency.Diaria, s.Settings.SummaryFrequency));
        Assert.Equal(new TimeOnly(20, 0), view.Services[0].Settings.PublicationTime);
        Assert.Equal(new TimeOnly(17, 30), view.Services[1].Settings.PublicationTime);
        Assert.Equal(3, view.History.Count);
        Assert.Equal("CENTRO_DE_DIA;RESIDENCIA;RESIDENCIA", string.Join(';', view.History.Select(h => h.Service!.Value.ToCode()).Order()));
        Assert.Equal(2, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @CenterId AND accion_codigo = 'FAMILY_SCHEDULE_UPDATE'", new { mixed.Center.CenterId }));
    }

    [Fact]
    public async Task El_horario_por_servicio_rechaza_una_version_vieja_servicios_que_no_son_los_vigentes_un_centro_de_un_servicio_y_a_quien_no_es_Administracion()
    {
        var mixed = await CreateMixedAsync();
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);
        var schedules = Schedules(admin);
        (CenterServiceType, double, int)[] both = [(CenterServiceType.Residencia, 20, 90), (CenterServiceType.CentroDeDia, 17.5, 60)];

        Assert.Equal(1, (await schedules.SaveByServiceAsync(SaveSchedules(admin, 0, both))).Value);
        var stale = await schedules.SaveByServiceAsync(SaveSchedules(admin, 0, [(CenterServiceType.Residencia, 21, 90), (CenterServiceType.CentroDeDia, 17.5, 60)]));
        Assert.Equal(ApplicationFailureCode.Conflict, stale.Error!.Code);

        foreach (var invalid in new (CenterServiceType, double, int)[][] { [(CenterServiceType.Residencia, 20, 90)], [(CenterServiceType.Residencia, 20, 90), (CenterServiceType.Residencia, 21, 90)], [] })
        {
            var result = await schedules.SaveByServiceAsync(SaveSchedules(admin, 1, invalid));
            Assert.False(result.Ok);
        }

        Assert.False((await Schedules(nurse).ReadByServiceAsync(nurse.ProfileScopeId, nurse.CenterId)).Ok);
        Assert.False((await Schedules(nurse).SaveByServiceAsync(SaveSchedules(nurse, 1, both))).Ok);

        // Un centro con un solo servicio no usa esta pantalla.
        var single = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var singleAdmin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(single.CenterId), UnitId.From(single.UnitId));
        var read = await Schedules(singleAdmin).ReadByServiceAsync(singleAdmin.ProfileScopeId, singleAdmin.CenterId);
        Assert.Equal(ApplicationFailureCode.Conflict, read.Error!.Code);
        Assert.Contains("ofrece un solo servicio", read.Error.Message);
    }

    private static async Task<Guid> RegisterEventAsync(SeededProfile nurse, Guid residentId)
    {
        var registered = await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(residentId), "Evento de la prueba (ficticio).", DailyChangeClassification.Ordinario, null, Guid.NewGuid()));
        Assert.True(registered.Ok, registered.Error?.Message);
        return registered.Value!.EventId;
    }

    private static async Task<Guid> CloseNewEventAsync(SeededProfile nurse, Guid residentId)
    {
        var eventId = await RegisterEventAsync(nurse, residentId);
        await HorarioComunicadosTests.CloseWithCommunicationAsync(nurse, eventId, "Comunicado de la prueba (ficticio).");
        return eventId;
    }

    /// <summary>La hora guardada del comunicado de ese evento es la de ese horario, aplicado al momento en que se preparó.</summary>
    private static async Task AssertScheduledWithAsync(Guid eventId, FamilyCommunicationScheduleSettings settings)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var (preparedAt, scheduledAt) = await connection.QuerySingleAsync<(DateTime, DateTime)>(
            "SELECT preparado_en, publicacion_programada_en FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId });
        Assert.Equal(FamilyCommunicationSchedule.ScheduledAt(new DateTimeOffset(preparedAt, TimeSpan.Zero), settings, CenterTime.Zone).UtcDateTime, scheduledAt);
    }

    private static async Task DischargeAsync(SeededProfile admin, Guid residentId)
    {
        var discharged = await EstadoResidenteTests.Build(admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            admin.ProfileScopeId, admin.CenterId, ResidentId.From(residentId), Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);
    }

    private static async Task<FamilyCommunicationScheduleSettings> ScheduleWithoutEventAsync(Guid centerId, Guid residentId)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await SqlFamilyCommunicationScheduleRepository.ReadForResidentAsync(connection, null, CenterId.From(centerId), residentId, null, CancellationToken.None);
    }

    [Fact]
    public async Task El_comunicado_de_cada_persona_lleva_el_horario_de_su_servicio_y_cambiarlo_solo_vale_para_los_posteriores()
    {
        var mixed = await CreateMixedAsync();
        var units = new[] { mixed.Center.UnitId, mixed.ResidenceUnitId };
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, units);

        var dayBefore = await CloseNewEventAsync(nurse, mixed.Center.ResidentId);
        var residenceBefore = await CloseNewEventAsync(nurse, mixed.ResidenceResidentId);
        await AssertScheduledWithAsync(dayBefore, FamilyCommunicationScheduleSettings.DayCenterDefault);
        await AssertScheduledWithAsync(residenceBefore, FamilyCommunicationScheduleSettings.Default);

        var saved = await Schedules(admin).SaveByServiceAsync(SaveSchedules(admin, 0, [(CenterServiceType.Residencia, 21, 90), (CenterServiceType.CentroDeDia, 16, 15)]));
        Assert.True(saved.Ok, saved.Error?.Message);
        var dayAfter = await CloseNewEventAsync(nurse, mixed.Center.ResidentId);
        var residenceAfter = await CloseNewEventAsync(nurse, mixed.ResidenceResidentId);

        await AssertScheduledWithAsync(dayAfter, new FamilyCommunicationScheduleSettings(new TimeOnly(16, 0), TimeSpan.FromMinutes(15)));
        await AssertScheduledWithAsync(residenceAfter, new FamilyCommunicationScheduleSettings(new TimeOnly(21, 0), TimeSpan.FromMinutes(90)));
        await AssertScheduledWithAsync(dayBefore, FamilyCommunicationScheduleSettings.DayCenterDefault);
        await AssertScheduledWithAsync(residenceBefore, FamilyCommunicationScheduleSettings.Default);
    }

    [Fact]
    public async Task Quien_se_traslada_entre_el_registro_del_evento_y_el_cierre_recibe_el_comunicado_con_el_horario_de_donde_esta_al_cerrar()
    {
        var mixed = await CreateMixedAsync();
        var units = new[] { mixed.Center.UnitId, mixed.ResidenceUnitId };
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var eventId = await RegisterEventAsync(nurse, mixed.Center.ResidentId);
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);

        var moved = await new ResidentTransferApplicationService(
                new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedIdentity(admin.ExternalSubject), new SqlResidentTransferRepository(TestDatabase.ConnectionFactory))
            .TransferAsync(new TransferResidentCommand(admin.ProfileScopeId, admin.CenterId, ResidentId.From(mixed.Center.ResidentId),
                UnitId.From(mixed.Center.UnitId), UnitId.From(mixed.ResidenceUnitId), null, null, Guid.NewGuid()));
        Assert.True(moved.Ok, moved.Error?.Message);

        // El traslado se lleva el evento abierto a la unidad de destino y le sube la revisión.
        var closed = await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).CloseClinicalEventAsync(EnfermeriaApplicationServiceTests.CloseCommand(
            nurse, eventId, revision + 1, Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Ordinaria, "Comunicado tras el traslado (ficticio)."));
        Assert.True(closed.Ok, closed.Error?.Message);

        await AssertScheduledWithAsync(eventId, FamilyCommunicationScheduleSettings.Default);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task De_baja_con_el_evento_sin_cerrar_el_comunicado_toma_el_horario_de_la_unidad_del_evento(bool dayUnit)
    {
        var mixed = await CreateMixedAsync();
        var units = new[] { mixed.Center.UnitId, mixed.ResidenceUnitId };
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, units);
        var residentId = dayUnit ? mixed.Center.ResidentId : mixed.ResidenceResidentId;
        var eventId = await RegisterEventAsync(nurse, residentId);

        // Con el evento sin cerrar esta baja ya no se puede dar (CJ, 2026-12-08): solo queda en las anteriores.
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await BajaAnteriorAlBloqueo.RegistrarAsync(connection, residentId, admin.AccountId.Value);
        }

        await HorarioComunicadosTests.CloseWithCommunicationAsync(nurse, eventId, "Comunicado de una persona de baja (ficticio).");

        await AssertScheduledWithAsync(eventId, dayUnit ? FamilyCommunicationScheduleSettings.DayCenterDefault : FamilyCommunicationScheduleSettings.Default);
    }

    [Fact]
    public async Task Sin_ubicacion_ni_evento_en_un_centro_de_un_servicio_vale_el_horario_de_ese_servicio()
    {
        // De un Centro de Día, para que su horario (17:30) no se confunda con el de CJ.
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var admin = await StaffAsync(SystemProfile.Administracion, center.CenterId, center.AccountId, center.UnitId);

        await DischargeAsync(admin, center.ResidentId);

        Assert.Equal(FamilyCommunicationScheduleSettings.DayCenterDefault, await ScheduleWithoutEventAsync(center.CenterId, center.ResidentId));
    }

    [Fact]
    public async Task Sin_ubicacion_ni_evento_en_un_centro_con_los_dos_servicios_no_se_elige_ningun_horario()
    {
        var mixed = await CreateMixedAsync();
        var admin = await StaffAsync(SystemProfile.Administracion, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);

        await DischargeAsync(admin, mixed.Center.ResidentId);

        var error = await Assert.ThrowsAsync<DomainValidationException>(() => ScheduleWithoutEventAsync(mixed.Center.CenterId, mixed.Center.ResidentId));
        Assert.Equal("FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE", error.Code);
    }

    [Fact]
    public async Task Sin_la_fila_del_horario_en_un_centro_con_dos_servicios_el_cierre_con_comunicado_falla_y_no_toma_el_de_CJ()
    {
        var mixed = await CreateMixedAsync();
        var nurse = await StaffAsync(SystemProfile.Enfermeria, mixed.Center.CenterId, mixed.Center.AccountId, mixed.Center.UnitId, mixed.ResidenceUnitId);
        var eventId = await RegisterEventAsync(nurse, mixed.Center.ResidentId);
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(1, await connection.ExecuteAsync(
            "DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId AND servicio_codigo = N'CENTRO_DE_DIA'", new { mixed.Center.CenterId }));

        Task<ApplicationResult<int>> CloseAsync() => EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).CloseClinicalEventAsync(EnfermeriaApplicationServiceTests.CloseCommand(
            nurse, eventId, revision, Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Ordinaria, "Comunicado sin horario (ficticio)."));

        var closed = await CloseAsync();

        Assert.False(closed.Ok);
        Assert.Equal(ApplicationFailureCode.Unavailable, closed.Error!.Code);
        Assert.Contains("No se ha podido saber qué horario de comunicados le corresponde a esta persona, así que no se ha guardado nada.", closed.Error.Message);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId }));
        Assert.NotEqual("CERRADO", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        // La persona de la otra unidad, cuyo horario sí está, no se ve afectada.
        await AssertScheduledWithAsync(await CloseNewEventAsync(nurse, mixed.ResidenceResidentId), FamilyCommunicationScheduleSettings.Default);

        // Con la fila repuesta, el mismo cierre sale: lo que fallaba era la fila. Además, la base compartida no se queda con el hueco.
        await connection.ExecuteAsync("""
            INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
            VALUES (@CenterId, N'CENTRO_DE_DIA', '17:30', 60, N'SEMANAL')
            """, new { mixed.Center.CenterId });
        var again = await CloseAsync();
        Assert.True(again.Ok, again.Error?.Message);
        await AssertScheduledWithAsync(eventId, FamilyCommunicationScheduleSettings.DayCenterDefault);
    }

    public static TheoryData<string> PlatformProcedures => new() { "anadir_servicio_centro", "quitar_servicio_centro", "crear_unidad_plataforma", "corregir_tipo_unidad" };

    /// <summary>Llama a uno de los cuatro procedimientos con el ámbito de la sesión y la cuenta indicados, y devuelve el número de error.</summary>
    private static async Task<int> CallErrorAsync(string procedure, TenantScope? session, Guid accountId, Guid centerId, Guid unitId)
    {
        using var connection = await new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(session)).OpenAsync();
        var values = new DynamicParameters(new { centro_id = centerId, cuenta_id = accountId });
        if (procedure == "corregir_tipo_unidad")
        {
            values.AddDynamicParams(new { unidad_id = unitId, tipo_codigo = "RESIDENCIA" });
        }
        else
        {
            values.AddDynamicParams(new { canal_codigo = "CORREO", recibida_en = DateTime.UtcNow.AddMinutes(-5) });
            values.AddDynamicParams(procedure == "crear_unidad_plataforma"
                ? new { unidad_id = unitId, codigo = Code(), nombre = $"Unidad {Code()} (ficticia)", tipo_codigo = "CENTRO_DE_DIA" }
                : new { servicio_codigo = procedure == "anadir_servicio_centro" ? "RESIDENCIA" : "CENTRO_DE_DIA" });
            values.Add("referencia", dbType: DbType.String, size: 40, direction: ParameterDirection.Output);
        }

        return await SqlErrorAsync(() => connection.ExecuteAsync($"dbo.{procedure}", values, commandType: CommandType.StoredProcedure));
    }

    [Theory]
    [MemberData(nameof(PlatformProcedures))]
    public async Task Solo_Plataforma_con_su_cuenta_y_su_ambito_vigentes_llama_al_procedimiento_y_nunca_sobre_otro_centro_ni_el_de_Plataforma(string procedure)
    {
        // Los procedimientos van con EXECUTE AS OWNER: no los protege la seguridad por filas, sino su propia comprobación (lectura del DPO, 6.11.1).
        var center = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var other = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(center.CenterId), UnitId.From(center.UnitId));
        var op = await CreateOperatorAsync();
        var suspended = await CreateOperatorAsync();
        var revoked = await CreateOperatorAsync();
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @suspended;
                UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @revokedAccount WHERE id = @revokedScope;
                """, new { suspended = suspended.AccountId, revokedAccount = revoked.AccountId, revokedScope = revoked.ProfileScopeId });
        }

        TenantScope Session(Operator who) => new(who.Subject, who.ProfileScopeId);
        // Con dos servicios, para que crear y corregir lleguen a mirar la unidad (con uno se rechazan antes, con 51213).
        await AddServiceAsync(op, center.CenterId, "RESIDENCIA");
        var before = await ScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId), '|', (SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId),
                          '|', (SELECT STRING_AGG(CONCAT(id, tipo_de_servicio), ',') WITHIN GROUP (ORDER BY id) FROM dbo.unidades WHERE centro_id IN (@CenterId, @otherCenter)))
            """, new { center.CenterId, otherCenter = other.CenterId });

        Assert.Equal(51136, await CallErrorAsync(procedure, null, op.AccountId, center.CenterId, center.UnitId));
        Assert.Equal(51136, await CallErrorAsync(procedure, new TenantScope(admin.ExternalSubject, admin.ProfileScopeId), admin.AccountId.Value, center.CenterId, center.UnitId));
        Assert.Equal(51136, await CallErrorAsync(procedure, Session(op), suspended.AccountId, center.CenterId, center.UnitId));
        Assert.Equal(51136, await CallErrorAsync(procedure, Session(suspended), suspended.AccountId, center.CenterId, center.UnitId));
        Assert.Equal(51136, await CallErrorAsync(procedure, Session(revoked), revoked.AccountId, center.CenterId, center.UnitId));
        Assert.Equal(51131, await CallErrorAsync(procedure, Session(op), op.AccountId, PlatformCenter.Id, center.UnitId));
        Assert.Equal(51131, await CallErrorAsync(procedure, Session(op), op.AccountId, Guid.NewGuid(), center.UnitId));
        if (procedure is "crear_unidad_plataforma" or "corregir_tipo_unidad")
        {
            // Una unidad que ya es de otro centro: ni se corrige desde este (51212) ni se crea otra con su identificador (la clave primaria, 2627; deshace todo).
            Assert.Equal(procedure == "corregir_tipo_unidad" ? 51212 : 2627, await CallErrorAsync(procedure, Session(op), op.AccountId, center.CenterId, other.UnitId));
        }

        Assert.Equal(before, await ScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId), '|', (SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId),
                          '|', (SELECT STRING_AGG(CONCAT(id, tipo_de_servicio), ',') WITHIN GROUP (ORDER BY id) FROM dbo.unidades WHERE centro_id IN (@CenterId, @otherCenter)))
            """, new { center.CenterId, otherCenter = other.CenterId }));
    }
}
