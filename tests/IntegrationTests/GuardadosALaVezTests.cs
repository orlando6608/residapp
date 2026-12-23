using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Supervision;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.PortalFamiliarTests;
using Cf = ResidApp.IntegrationTests.TestSupport.TestDatabase;

namespace ResidApp.IntegrationTests;

/// <summary>
/// El mismo guardado desde varios centros a la vez, y dos veces a la vez en el mismo centro. Antes del script 0135 y de los bloqueos que van con él, los guardados de un centro esperaban a los de otro
/// y SQL Server cancelaba uno (error 1205, «No se ha podido completar la operación.»). Se ve sobre todo con pocas filas, es decir, en una base recién creada.
/// </summary>
public class GuardadosALaVezTests
{
    // Impar: los interruptores se encienden en las rondas pares y acaban encendidos (los correos de las citas externas exigen que la familia las vea).
    private const int Rounds = 11;

    private sealed class Id(string s) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(s));
    }

    private static SqlProfileScopeDirectoryProvider Scopes => new(Cf.ConnectionFactory);

    /// <summary>
    /// Ocho centros guardan a la vez once cambios seguidos cada uno. Las cinco primeras rondas, un guardado por centro: ninguno puede fallar. Las demás, dos iguales a la vez en cada centro: entra
    /// uno y el otro es un conflicto, no un error (<paramref name="pairs"/> en falso si repetir el mismo cambio está permitido).
    /// </summary>
    private static async Task AssertNoInterferenceAsync(string name, IReadOnlyList<Func<int, Task<string?>>> centers, bool pairs = true)
    {
        var wrong = await Task.WhenAll(centers.Select(save => Task.Run(async () =>
        {
            for (var round = 0; round < Rounds; round++)
            {
                var r = round;
                var two = pairs && round >= Rounds / 2;
                var errors = await Task.WhenAll(Enumerable.Range(0, two ? 2 : 1).Select(_ => Task.Run(() => save(r))));
                var asExpected = two
                    ? errors.Count(error => error is null) == 1 && errors.Single(error => error is not null)!.StartsWith("Conflict:", StringComparison.Ordinal)
                    : errors[0] is null;
                if (!asExpected)
                {
                    return $"{name}, ronda {round}: {string.Join(" | ", errors.Select(error => error ?? "guardado"))}";
                }
            }

            return null;
        })));
        Assert.All(wrong, Assert.Null);
    }

    private static async Task<List<T>> Eight<T>(Func<Task<T>> create)
    {
        var list = new List<T>();
        for (var i = 0; i < 8; i++) { list.Add(await create()); }
        return list;
    }

    private static string? E<T>(ApplicationResult<T> r) => r.Ok ? null : r.Error!.Code + ": " + r.Error.Message;

    private static Task<SeededProfile> Admin() => SeedFixture.CreateProfileAsync(SystemProfile.Administracion);

    [Fact]
    public async Task La_marca_de_Administracion_principal_no_se_estorba_entre_centros()
    {
        var all = await Eight(async () =>
        {
            var a = await Admin();
            var b = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, a.CenterId, a.UnitId);
            using var c = await Cf.ConnectionFactory.OpenAsync();
            await c.ExecuteAsync("INSERT INTO dbo.administraciones_principales_cambios (id, centro_id, ambito_perfil_id, numero, principal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en) VALUES (NEWID(), @c, @s, 1, 1, @a, 'ADMINISTRACION', SYSUTCDATETIME())",
                new { c = a.CenterId.Value, s = a.ProfileScopeId, a = a.AccountId.Value });
            return (a, b);
        });
        await AssertNoInterferenceAsync("administracion principal", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
        {
            var scope = new SqlAdministrationScope(Cf.ConnectionFactory);
            return E(await new AdministrationScopeApplicationService(new AdministrationAccessResolver(Scopes, new Id(x.a.ExternalSubject)), scope, scope)
                .SetPrincipalAsync(new SetAdministrationPrincipalCommand(x.a.ProfileScopeId, x.a.CenterId, x.b.ProfileScopeId, r % 2 == 0)));
        }))]);
    }

    [Fact]
    public async Task El_interruptor_de_la_asistencia_no_se_estorba_entre_centros()
    {
        var all = await Eight(async () =>
        {
            var d = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
            return await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(d.CenterId), UnitId.From(d.UnitId));
        });
        await AssertNoInterferenceAsync("interruptor asistencia", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await new AttendanceApplicationService(Scopes, new Id(x.ExternalSubject), new SqlAttendanceRepository(Cf.ConnectionFactory), TimeProvider.System)
                .SetCenterAsync(new SetAttendanceCenterCommand(x.ProfileScopeId, x.CenterId, r, r % 2 == 0, r % 2 == 0, r % 2 == 0)))))]);
    }

    private static ExternalAppointmentFamilySettingsApplicationService Settings(SeededProfile by) =>
        new(Scopes, new Id(by.ExternalSubject), new SqlExternalAppointmentRepository(Cf.ConnectionFactory), TimeProvider.System);

    [Fact]
    public async Task Las_citas_externas_de_la_familia_y_suspender_o_reanudar_a_un_residente_no_se_estorban_entre_centros()
    {
        var all = await Eight(() => SetupAsync("Residente Interbloqueo"));
        await AssertNoInterferenceAsync("citas externas: familia del centro", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await Settings(x.Admin).SetCenterAsync(new SetExternalFamilyCenterCommand(x.Admin.ProfileScopeId, x.Admin.CenterId, r, r % 2 == 0, r % 2 == 0, r % 2 == 0, r % 2 == 0)))))]);
        await AssertNoInterferenceAsync("citas externas: correo del centro", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await Settings(x.Admin).SetMailAsync(new SetExternalMailCommand(x.Admin.ProfileScopeId, x.Admin.CenterId, r, r % 2 == 0, r % 2 == 0)))))]);
        await AssertNoInterferenceAsync("citas externas: residente", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await Settings(x.Admin).SetResidentAsync(new SetExternalFamilyResidentCommand(x.Admin.ProfileScopeId, x.Admin.CenterId, x.ResidentId, r, r % 2 == 0)))))]);
        var families = new Dictionary<Guid, Guid>();
        using (var c = await Cf.ConnectionFactory.OpenAsync())
        {
            foreach (var x in all) { families[x.LinkId] = await c.ExecuteScalarAsync<Guid>("SELECT familiar_id FROM dbo.residentes_familiares WHERE id = @l", new { l = x.LinkId }); }
        }

        await AssertNoInterferenceAsync("citas externas: correo de un familiar", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await Settings(x.Admin).SetFamilyMemberMailAsync(new SetExternalFamilyMemberMailCommand(x.Admin.ProfileScopeId, x.Admin.CenterId, x.ResidentId, families[x.LinkId], r, r % 2 == 0)))))]);
        await AssertNoInterferenceAsync("suspender y reanudar residente", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
        {
            var service = EstadoResidenteTests.Build(x.Admin.ExternalSubject);
            return r % 2 == 0
                ? E(await service.SuspendAsync(new SuspendResidentCommand(x.Admin.ProfileScopeId, x.Admin.CenterId, x.ResidentId, Guid.NewGuid(), null)))
                : E(await service.ResumeAsync(x.Admin.ProfileScopeId, x.Admin.CenterId, x.ResidentId));
        }))]);
    }

    [Fact]
    public async Task Los_modulos_de_un_centro_no_se_estorban_entre_centros()
    {
        var account = Guid.NewGuid();
        var scope = Guid.NewGuid();
        var subject = $"test-vez-{Guid.NewGuid():N}"[..28];
        using (var c = await Cf.ConnectionFactory.OpenAsync())
        {
            await c.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@account, @subject, N'Operador', 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@scope, @account, @center, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @account)
                """, new { account, subject, scope, center = PlatformCenter.Id });
        }

        var f = Cf.ConnectionFactory;
        var all = await Eight(Admin);
        var today = CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        await AssertNoInterferenceAsync("módulos del centro", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
        {
            var service = new PlatformApplicationService(Scopes, new Id(subject), new SqlPlatformCenterDirectory(f), new SqlPlatformCenterRepository(f, TestDatabase.SessionPolicy), new SqlAccessInvitationRepository(f),
                new SqlCenterModuleRepository(f), TimeProvider.System, new SqlCenterTimeZones(f), new SqlCenterTimeZones(f), new SqlCenterServiceTypes(f));
            return E(await service.ChangeCenterModuleAsync(r % 2 == 0
                ? new(scope, CenterId.From(PlatformCenter.Id), x.CenterId, CenterModules.DictadoVoz, true, today.AddDays(-1), today.AddDays(30), "ANX-2026-A", "1", true, null, DateTimeOffset.UtcNow.AddHours(-2), ModuleRequestChannel.Correo)
                : new(scope, CenterId.From(PlatformCenter.Id), x.CenterId, CenterModules.DictadoVoz, false, null, null, null, null, false, ModuleDisableReason.PeticionCentro, DateTimeOffset.UtcNow.AddHours(-1), ModuleRequestChannel.Telefono)));
        }))], pairs: false);
    }

    [Fact]
    public async Task La_correccion_de_un_comunicado_no_se_estorba_entre_centros()
    {
        var all = await Eight(async () =>
        {
            var (nurse, _, eventId) = await EnfermeriaApplicationServiceTests.SeedOwnEventAsync();
            var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
            var closed = await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).CloseClinicalEventAsync(
                EnfermeriaApplicationServiceTests.CloseCommand(nurse, eventId, revision, Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Ordinaria, "Texto ficticio."));
            Assert.True(closed.Ok, closed.Error?.Message);
            using var c = await Cf.ConnectionFactory.OpenAsync();
            return (nurse, id: await c.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId }));
        });
        await AssertNoInterferenceAsync("corregir comunicado", [.. all.Select(x => new Func<int, Task<string?>>(async r =>
            E(await new CorrectFamilyCommunication(Scopes, new Id(x.nurse.ExternalSubject), new SqlFamilyCommunicationCorrection(Cf.ConnectionFactory))
                .ExecuteAsync(new CorrectFamilyCommunicationCommand(x.nurse.ProfileScopeId, x.nurse.CenterId, x.id, r, FamilyCommunicationType.Ordinaria, $"Texto ficticio {r}.")))))]);
    }

    /// <summary>Antes del script 0136, volver a guardar el Barthel borraba el anterior y, al borrar sus respuestas en cascada, SQL Server bloqueaba también las de otros residentes.
    /// Cada guardado, también el de un área, sube además la revisión de su borrador.</summary>
    [Fact]
    public async Task Las_areas_y_el_Barthel_de_un_borrador_de_basal_no_se_estorban_entre_residentes()
    {
        var repository = new SqlBaselineRepository(Cf.ConnectionFactory);
        var all = await Eight(async () =>
        {
            var admin = await Admin();
            var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Barthel A La Vez");
            var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
            await repository.CreateDraftAsync(new CreateBaselineDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, resident,
                BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()));
            return new OwnedActiveDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, resident);
        });
        static async Task<string?> Try(Func<Task> save)
        {
            try
            {
                await save();
                return null;
            }
            catch (SqlException error)
            {
                return $"SQL {error.Number}: {error.Message}";
            }
        }

        await AssertNoInterferenceAsync("Barthel del basal", [.. all.Select(x => new Func<int, Task<string?>>(r =>
            Try(() => repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(x, new DateOnly(2026, 9, 1 + r), BaselineTestData.FullBarthelItems())))))], pairs: false);
        var areas = BaselineTestData.NineAreas();
        await AssertNoInterferenceAsync("áreas del basal", [.. all.Select(x => new Func<int, Task<string?>>(r =>
            Try(() => repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(x, areas[r % areas.Count].Area, areas[r % areas.Count].Answer, $"Ficticio {r}")))))], pairs: false);
    }

    [Fact]
    public async Task El_horario_de_comunicados_los_rangos_y_los_plazos_no_se_estorban_entre_centros()
    {
        var admins = await Eight(Admin);
        await AssertNoInterferenceAsync("horario de comunicados", [.. admins.Select(x => new Func<int, Task<string?>>(async r =>
            E(await new FamilyCommunicationScheduleApplicationService(new AdministrationAccessResolver(Scopes, new Id(x.ExternalSubject)), new SqlFamilyCommunicationScheduleRepository(Cf.ConnectionFactory))
                .SaveAsync(new SaveFamilyCommunicationScheduleCommand(x.ProfileScopeId, x.CenterId, r, new TimeOnly(19, 1 + r), 120)))))]);
        var directors = await Eight(() => SeedFixture.CreateProfileAsync(SystemProfile.DireccionClinica, ["REFERENCE_RANGES_MANAGE", ProfilePermissions.ProcessDeadlinesManage]));
        await AssertNoInterferenceAsync("rangos de referencia", [.. directors.Select(x => new Func<int, Task<string?>>(async r =>
            E(await new ReferenceRangesApplicationService(Scopes, new Id(x.ExternalSubject), new SqlReferenceRangeRepository(Cf.ConnectionFactory))
                .SaveAsync(new SaveReferenceRangesCommand(x.ProfileScopeId, x.CenterId, r, [new ReferenceRangeCommandItem(VitalSignCode.Temperatura, 35m, 38m + r / 10m)])))))]);
        await AssertNoInterferenceAsync("plazos de los hitos", [.. directors.Select(x => new Func<int, Task<string?>>(async r =>
            E(await new ProcessDeadlinesApplicationService(Scopes, new Id(x.ExternalSubject), new SqlProcessDeadlineRepository(Cf.ConnectionFactory))
                .SaveAsync(new SaveProcessDeadlinesCommand(x.ProfileScopeId, x.CenterId, r, [new ProcessDeadlineCommandItem(ProcessMilestone.ValoracionMedica, 700 + r, 30)])))))]);
    }
}
