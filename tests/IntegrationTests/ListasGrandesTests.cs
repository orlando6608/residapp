using Dapper;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Appointments;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// SQL Server admite 2.100 parámetros por consulta y Dapper pone uno por elemento de un <c>IN @lista</c> (SqlIdList). Cada prueba pasa de
/// 2.100 filas y comprueba que la pantalla las lee todas, cada una con lo que cuelga de ella. Siembran uno por la aplicación y lo multiplican
/// por SQL.
/// </summary>
public class ListasGrandesTests
{
    private const int Many = 2_150;

    /// <summary>Una tabla temporal #n con los números del 1 a @many.</summary>
    private const string Numbers = """
        SELECT TOP (@many) ROW_NUMBER() OVER (ORDER BY (SELECT NULL)) AS n INTO #n FROM sys.all_columns a CROSS JOIN sys.all_columns b;
        """;

    /// <summary>Copia el evento de Enfermería sembrado @many veces: cerrado, escalado a Medicina, con una indicación y con un comunicado que
    /// después se corrige y se retira.</summary>
    private static async Task<(SeededProfile Enfermera, SeededProfile Medica, SeededProfile Admin, ResidentId Resident)> SeedClosedEventsAsync()
    {
        var (enfermera, _, eventId) = await EnfermeriaApplicationServiceTests.SeedOwnEventAsync();
        var medica = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, enfermera.CenterId, enfermera.UnitId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, enfermera.CenterId, enfermera.UnitId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var resident = await connection.ExecuteScalarAsync<Guid>("SELECT residente_id FROM dbo.eventos_clinicos WHERE id = @eventId", new { eventId });
        await connection.ExecuteAsync($"""
            {Numbers}
            SELECT NEWID() AS id, n, DATEADD(SECOND, -n * 30, SYSUTCDATETIME()) AS en INTO #e FROM #n;
            INSERT dbo.eventos_clinicos (id, residente_id, centro_id, unidad_id, observacion, clasificacion_codigo, registrado_por_cuenta_id, registrado_por_perfil, ocurrido_en)
                SELECT e.id, o.residente_id, o.centro_id, o.unidad_id, o.observacion, o.clasificacion_codigo, o.registrado_por_cuenta_id, o.registrado_por_perfil, e.en
                  FROM #e e CROSS JOIN dbo.eventos_clinicos o WHERE o.id = @eventId;
            INSERT dbo.eventos_asistenciales (id, residente_id, centro_id, unidad_id, origen_codigo, evento_clinico_id, clasificacion_codigo, recibido_en, estado_codigo,
                    valoracion_iniciada_por_cuenta_id, valoracion_iniciada_en, cerrado_por_cuenta_id, cerrado_en, comunicacion_familiar_codigo)
                SELECT c.id, c.residente_id, c.centro_id, c.unidad_id, 'EVENTO_ENFERMERIA', c.id, c.clasificacion_codigo, e.en, 'CERRADO',
                       @account, e.en, @account, e.en, 'PREPARAR'
                  FROM #e e JOIN dbo.eventos_clinicos c ON c.id = e.id;
            INSERT dbo.eventos_contexto (evento_id, centro_id, residente_id, capturado_en)
                SELECT id, @center, @resident, en FROM #e;
            INSERT dbo.escalados_medicina (id, evento_id, residente_id, centro_id, motivo, escalado_por_cuenta_id, escalado_en)
                SELECT NEWID(), id, @resident, @center, N'Dato ficticio', @account, en FROM #e;
            INSERT dbo.indicaciones_medicas (id, evento_id, residente_id, centro_id, texto, criterio, emitida_por_cuenta_id, emitida_en)
                SELECT NEWID(), id, @resident, @center, N'Dato ficticio', N'Dato ficticio', @doctor, en FROM #e;
            SELECT NEWID() AS cid, id, en INTO #c FROM #e;
            INSERT dbo.comunicaciones_familiares (id, evento_id, residente_id, centro_id, tipo_codigo, texto, preparado_por_cuenta_id, preparado_en)
                SELECT cid, id, @resident, @center, 'ORDINARIA', N'Dato ficticio', @account, en FROM #c;
            INSERT dbo.comunicaciones_familiares_correctoras (id, comunicacion_id, centro_id, residente_id, tipo_codigo, texto, publicada_por_cuenta_id, publicada_en)
                SELECT NEWID(), cid, @center, @resident, 'ORDINARIA', N'Corrección ficticia', @account, SYSUTCDATETIME() FROM #c;
            INSERT dbo.comunicaciones_familiares_retiradas (id, comunicacion_id, centro_id, residente_id, motivo, retirada_por_cuenta_id, retirada_en)
                SELECT NEWID(), cid, @center, @resident, N'Dato ficticio', @account, SYSUTCDATETIME() FROM #c;
            """, new
        {
            many = Many, eventId, resident, center = enfermera.CenterId.Value, account = enfermera.AccountId.Value, doctor = medica.AccountId.Value,
        });
        return (enfermera, medica, admin, ResidentId.From(resident));
    }

    [Fact]
    public async Task Comunicados_ConMasDe2100_SeLeenTodosConSuCorreccionYSuRetirada()
    {
        var (_, _, admin, _) = await SeedClosedEventsAsync();
        var publication = new SqlFamilyCommunicationPublication(TestDatabase.ConnectionFactory);

        var listed = await publication.ListAsync(
            new(admin.ProfileScopeId, admin.AccountId, admin.CenterId, SystemProfile.Administracion), DateTimeOffset.UtcNow.AddMonths(-6));

        Assert.Equal(Many, listed.Count);
        Assert.All(listed, c => Assert.Single(c.Correctives));
        Assert.All(listed, c => Assert.NotNull(c.Withdrawal));
        Assert.Equal(listed.OrderByDescending(c => c.PreparedAt).Select(c => c.Id), listed.Select(c => c.Id));
    }

    [Fact]
    public async Task EpisodiosCerradosYCronologia_ConMasDe2100DeUnResidente_SeLeenEnteros()
    {
        var (enfermera, _, _, resident) = await SeedClosedEventsAsync();
        var service = EnfermeriaApplicationServiceTests.BuildService(enfermera.ExternalSubject);

        var closed = await service.ListClosedEventsAsync(new ListClosedEventsCommand(
            enfermera.ProfileScopeId, enfermera.CenterId, resident, SystemProfile.Enfermeria));
        var timeline = await service.ReadResidentTimelineAsync(new ReadResidentTimelineCommand(
            enfermera.ProfileScopeId, enfermera.CenterId, resident, SystemProfile.Enfermeria));

        Assert.True(closed.Ok, closed.Error?.Message);
        Assert.Equal(Many, closed.Value!.Count);
        Assert.All(closed.Value, e => Assert.NotNull(e.Context));
        Assert.True(timeline.Ok, timeline.Error?.Message);
        Assert.Equal(Many, timeline.Value!.OfType<Application.Ports.TimelineEntry.IndicationIssued>().Count());
        Assert.Equal(Many, timeline.Value!.OfType<Application.Ports.TimelineEntry.EventClosed>().Count());
        Assert.Equal(timeline.Value!.OrderByDescending(e => e.At).Select(e => e.At), timeline.Value!.Select(e => e.At));
    }

    [Fact]
    public async Task IndicacionesMedicas_ConMasDe2100_SeLeenTodasPorOrdenDeEmision()
    {
        var (_, medica, _, _) = await SeedClosedEventsAsync();

        var result = await MedicinaApplicationServiceTests.BuildMedicina(medica.ExternalSubject)
            .ListMedicalIndicationsAsync(new ListMedicalIndicationsCommand(medica.ProfileScopeId, medica.CenterId));

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(Many, result.Value!.Count);
        Assert.Equal(result.Value.Select(i => i.Indication.IssuedAt).Order(), result.Value.Select(i => i.Indication.IssuedAt));
    }

    [Fact]
    public async Task SolicitudesDeCita_ConMasDe2100_SeLeenTodasConSuHistorial()
    {
        var setup = await PortalFamiliarTests.SetupAsync("Residente Muchas Solicitudes");
        await CitasSolicitudesTests.ConfigureAsync(setup);
        var first = await CitasSolicitudesTests.SentAsync(setup.Subject, setup.LinkId);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Una a una: toda solicitud nace pendiente y solo puede haber una abierta por residente y equipo. Se confirman de 200 en 200:
            // confirmando cada escritura, la siembra tardaba hasta 30 s con la suite en marcha y agotaba el tiempo de espera.
            await connection.ExecuteAsync("""
                SET NOCOUNT ON;
                UPDATE dbo.citas_solicitudes SET estado_codigo = 'CANCELADA' WHERE id = @id;
                DECLARE @i INT = 1;
                BEGIN TRANSACTION;
                WHILE @i < @many
                BEGIN
                    DECLARE @new UNIQUEIDENTIFIER = NEWID();
                    INSERT dbo.citas_solicitudes (id, centro_id, residente_id, vinculo_id, cuenta_id, equipo_codigo, modalidad_codigo, motivo_codigo,
                            disponibilidad_dias, disponibilidad_franja, estado_codigo, operacion_id, creada_en)
                        SELECT @new, centro_id, residente_id, vinculo_id, cuenta_id, equipo_codigo, modalidad_codigo, motivo_codigo,
                               disponibilidad_dias, disponibilidad_franja, 'PENDIENTE', NEWID(), DATEADD(MINUTE, -@i, creada_en)
                          FROM dbo.citas_solicitudes WHERE id = @id;
                    UPDATE dbo.citas_solicitudes SET estado_codigo = 'CANCELADA' WHERE id = @new;
                    INSERT dbo.citas_solicitudes_cambios (id, centro_id, solicitud_id, numero, accion_codigo, actor_cuenta_id, actor_perfil_codigo, ocurrido_en)
                        SELECT NEWID(), centro_id, @new, 1, 'CREADA', cuenta_id, 'FAMILIAR', creada_en FROM dbo.citas_solicitudes WHERE id = @new;
                    SET @i += 1;
                    IF @i % 200 = 0 BEGIN COMMIT; BEGIN TRANSACTION; END;
                END;
                COMMIT;
                """, new { id = first.Id, many = Many });
        }

        var result = await new AppointmentRequestsApplicationService(
                new AdministrationAccessResolver(
                    new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedListasSessionIdentityProvider(setup.Admin.ExternalSubject)),
                new SqlAppointmentRequestRepository(TestDatabase.ConnectionFactory))
            .ListAsync(setup.Admin.ProfileScopeId, setup.Admin.CenterId, onlyOpen: false);

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(Many, result.Value!.Count);
        Assert.All(result.Value, r => Assert.NotEmpty(r.Changes));
    }

    [Fact]
    public async Task CitasSinCerrar_ConMasDe2100_SeLeenTodasConSuHistorial()
    {
        var setup = await PortalFamiliarTests.SetupAsync("Residente Muchas Citas");
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync($"""
                {Numbers}
                INSERT dbo.citas (id, centro_id, residente_id, vinculo_id, cuenta_id, equipo_codigo, modalidad_codigo, inicio_en, fin_en, estado_codigo, operacion_id, creada_en)
                    SELECT NEWID(), @center, @resident, @link, c.id, 'MEDICO', 'PRESENCIAL', DATEADD(MINUTE, -30 * (n + 2), SYSUTCDATETIME()),
                           DATEADD(MINUTE, -30 * (n + 1), SYSUTCDATETIME()), 'CONFIRMADA', NEWID(), SYSUTCDATETIME()
                      FROM #n CROSS JOIN dbo.cuentas c WHERE c.sujeto_externo = @subject;
                INSERT dbo.citas_cambios (id, centro_id, cita_id, numero, accion_codigo, actor_cuenta_id, actor_perfil_codigo, ocurrido_en)
                    SELECT NEWID(), centro_id, id, 1, 'CREADA', cuenta_id, 'FAMILIAR', creada_en FROM dbo.citas WHERE centro_id = @center;
                """, new
            {
                many = Many, center = setup.Admin.CenterId.Value, resident = setup.ResidentId.Value, link = setup.LinkId, subject = setup.Subject,
            });
        }

        var result = await new AppointmentServiceApplicationService(
                new AdministrationAccessResolver(
                    new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedListasSessionIdentityProvider(setup.Admin.ExternalSubject)),
                new SqlAppointmentServiceRepository(TestDatabase.ConnectionFactory))
            .ListPastUnclosedAsync(setup.Admin.ProfileScopeId, setup.Admin.CenterId);

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(Many, result.Value!.Count);
        Assert.All(result.Value, a => Assert.NotEmpty(a.Changes));
    }

    [Fact]
    public async Task CitasExternasOfrecidas_ConMasDe2100Identificadores_NoFalla()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var repository = new SqlExternalAppointmentRepository(TestDatabase.ConnectionFactory);

        var offered = await repository.ListOfferedAsync(
            new(admin.AccountId, admin.ProfileScopeId, SystemProfile.Administracion, admin.CenterId),
            [.. Enumerable.Range(0, Many).Select(_ => Guid.NewGuid())], DateOnly.FromDateTime(DateTime.UtcNow));

        Assert.Empty(offered);
    }

    /// <summary>La lista de Plataforma es de todos los centros: al acabar se revocan los perfiles sembrados para no dejarla así al resto de pruebas.
    /// Va con las de concurrencia, que la CI ejecuta después y aparte: en paralelo con las demás, sembrar y revocar miles de perfiles provocaba
    /// interbloqueos (1205) en pruebas ajenas.</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task CuentasConVariosCentros_ConMasDe2100_SeLeenTodasConSusPerfiles()
    {
        var first = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var second = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var prefix = $"muchas-{Guid.NewGuid():N}"[..20];
        var parameters = new { many = Many, prefix, first = first.CenterId.Value, second = second.CenterId.Value, actor = first.AccountId.Value };
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var operatorAccount = Guid.NewGuid();
        var operatorScope = Guid.NewGuid();
        await connection.ExecuteAsync("""
            INSERT dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@operatorAccount, CONCAT(@prefix, N'_operador'), 'ACTIVE', SYSUTCDATETIME());
            INSERT dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@operatorScope, @operatorAccount, @platform, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @operatorAccount);
            """, new { operatorAccount, operatorScope, prefix, platform = PlatformCenter.Id });
        try
        {
            // Cuenta a cuenta: insertar los perfiles de golpe recorre centros entera con páginas de ambitos_perfil bloqueadas y tumba con un 1205 el alta de un centro de otra prueba.
            await connection.ExecuteAsync("""
                SET NOCOUNT ON;
                DECLARE @i INT = 1;
                WHILE @i <= @many
                BEGIN
                    DECLARE @account UNIQUEIDENTIFIER = NEWID();
                    INSERT dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@account, CONCAT(@prefix, N'-', @i), 'ACTIVE', SYSUTCDATETIME());
                    INSERT dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                        VALUES (NEWID(), @account, @first, 'ENFERMERIA', 'ACTIVE', SYSUTCDATETIME(), @actor),
                               (NEWID(), @account, @second, 'ENFERMERIA', 'ACTIVE', SYSUTCDATETIME(), @actor);
                    SET @i += 1;
                END;
                """, parameters);

            var accounts = await new SqlPlatformCenterDirectory(TestDatabase.ConnectionFactory)
                .ListMultiCenterAccountsAsync(new(operatorScope, AccountId.From(operatorAccount)), DateTime.UtcNow);

            var seeded = accounts.Where(a => a.Subject.StartsWith(prefix, StringComparison.Ordinal)).ToList();
            Assert.Equal(Many, seeded.Count);
            Assert.All(seeded, a => Assert.Equal(2, a.Scopes.Count));
        }
        finally
        {
            // Por tandas: el disparador de ambitos_perfil crece con el cuadrado de las filas, y revocar las 4.300 de una vez tardaba unos
            // 26 s con la tabla bloqueada, hasta agotar el tiempo de espera de las pruebas que corren a la vez.
            await connection.ExecuteAsync("""
                WHILE 1 = 1
                BEGIN
                    UPDATE TOP (200) profile SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @actor
                      FROM dbo.ambitos_perfil profile JOIN dbo.cuentas account ON account.id = profile.cuenta_id
                     WHERE account.sujeto_externo LIKE @prefix + N'-%' AND profile.estado = 'ACTIVE';
                    IF @@ROWCOUNT = 0 BREAK;
                END;
                """, parameters);
        }
    }

    private sealed class FixedListasSessionIdentityProvider(string externalSubject) : Application.Ports.ISessionIdentityProvider
    {
        public Task<Application.Ports.VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
            Task.FromResult<Application.Ports.VerifiedIdentity?>(new(externalSubject));
    }
}
