using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Appointments;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Families;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.CitasSolicitudesTests;
using static ResidApp.IntegrationTests.PortalFamiliarTests;

namespace ResidApp.IntegrationTests;

/// <summary>Durante un ingreso hospitalario la familia sigue leyendo lo publicado, sin citas ni correos, hasta los 30 días (CJ, 2026-12-19 y 2026-12-26;
/// condiciones en docs/privacidad/acceso-familia-durante-ingreso-lectura-dpo.md). Que los correos no salen lo comprueban las pruebas de cada aviso (caso
/// «suspension»). Cada prueba crea su propio centro.</summary>
public class FamiliaDuranteIngresoTests
{
    private static readonly TimeSpan Limit = TimeSpan.FromDays(FamilyPortalVisibility.SuspensionReadDays);

    private static ResidentStatusApplicationService Status(Setup setup) => EstadoResidenteTests.Build(setup.Admin.ExternalSubject);

    private static async Task SuspendAsync(Setup setup)
    {
        var suspended = await Status(setup).SuspendAsync(new SuspendResidentCommand(
            setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, Guid.NewGuid(), null));
        Assert.True(suspended.Ok, suspended.Error?.Message);
    }

    private static async Task ResumeAsync(Setup setup) =>
        Assert.True((await Status(setup).ResumeAsync(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId)).Ok);

    private static async Task<FamilyPortalAccess> AccessAsync(Setup setup)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var row = await connection.QuerySingleAsync<(Guid Scope, Guid Account)>("""
            SELECT scope.id, scope.cuenta_id FROM dbo.ambitos_perfil scope JOIN dbo.cuentas account ON account.id = scope.cuenta_id
             WHERE account.sujeto_externo = @subject AND scope.perfil_codigo = 'FAMILIAR'
            """, new { subject = setup.Subject });
        return new FamilyPortalAccess(row.Scope, AccountId.From(row.Account), setup.Admin.CenterId);
    }

    [Fact]
    public async Task LaLecturaDuraHastaLos30DiasJustos_YDespuesSeCortaEnLasTresPantallas()
    {
        var setup = await SetupAsync("Residente Ingreso Tope");
        // Una relevante (6 meses de ventana), preparada antes del ingreso y con hora de publicación posterior: sale durante el ingreso.
        var communication = await AddCommunicationAsync(
            setup, "Preparada antes del ingreso.", FamilyCommunicationType.Relevante, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(5));
        // En segundos enteros: Dapper redondea los milisegundos de los parámetros, y aquí se mira el momento justo del tope.
        var startedAt = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        await InsertSuspensionAsync(setup, startedAt.UtcDateTime);
        var access = await AccessAsync(setup);
        var reader = new SqlFamilyPortalReader(TestDatabase.ConnectionFactory);

        async Task<(FamilyPortalResident? Listed, FamilyPortalResidentHome? Home, FamilyPortalCommunicationDetail? Detail)> ReadAtAsync(DateTimeOffset now)
        {
            var today = CenterTime.TodayAt(now);
            return ((await reader.ListResidentsAsync(access, today, now)).SingleOrDefault(), await reader.ReadResidentAsync(access, setup.LinkId, today, now),
                await reader.ReadCommunicationAsync(access, setup.LinkId, communication, today, now));
        }

        var beforePublication = await ReadAtAsync(startedAt.AddHours(1));
        var lastMoment = await ReadAtAsync(startedAt + Limit - TimeSpan.FromSeconds(1));
        var limit = await ReadAtAsync(startedAt + Limit);

        Assert.Empty(beforePublication.Home!.Communications);
        Assert.Null(beforePublication.Detail);
        Assert.True(lastMoment.Listed!.OnlyNews);
        Assert.Equal(1, lastMoment.Listed.NewCommunications);
        Assert.True(lastMoment.Home!.Resident.OnlyNews);
        Assert.Equal("Preparada antes del ingreso.", Assert.Single(lastMoment.Home.Communications).Text);
        Assert.True(lastMoment.Detail!.Resident.OnlyNews);
        Assert.Equal((null, null, null), limit);

        // Al reanudarlo, la familia vuelve a verlo como siempre, también pasado el tope.
        await ResumeAsync(setup);
        var afterResuming = await ReadAtAsync(startedAt + Limit);
        Assert.False(afterResuming.Listed!.OnlyNews);
        Assert.Single(afterResuming.Home!.Communications);
    }

    [Fact]
    public async Task DuranteElIngreso_LaFamiliaNoVeNiTocaNingunaCita_YAlReanudarTodoSigueIgual()
    {
        var setup = await SetupAsync("Residente Ingreso Citas");
        await ConfigureAsync(setup);
        var proposed = await SentAsync(setup.Subject, setup.LinkId, AppointmentTeam.Enfermeria);
        Assert.True((await ProposeAsync(setup, proposed.Id, await FarSlotAsync(setup, proposed.Id))).Ok);
        var pending = await SentAsync(setup.Subject, setup.LinkId, AppointmentTeam.Medico);
        var appointment = await CitasTests.InsertAppointmentAsync(setup, AppointmentTeam.Medico, DateTime.UtcNow.AddDays(5));
        var external = await RegisterExternalAsync(setup);
        var scopes = new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory);
        var session = new FixedFamilySessionIdentityProvider(setup.Subject);
        var appointments = new FamilyAppointmentsApplicationService(scopes, session, new SqlFamilyAppointments(TestDatabase.ConnectionFactory));
        var requests = new FamilyAppointmentRequestsApplicationService(scopes, session, new SqlFamilyAppointmentRequests(TestDatabase.ConnectionFactory));
        var externals = new FamilyExternalAppointmentsApplicationService(
            scopes, session, new SqlFamilyExternalAppointments(TestDatabase.ConnectionFactory), TimeProvider.System);
        var query = await QueryAsync(setup.Subject);
        var (scopeId, centerId, link) = (query.AmbitoPerfilId, query.CentroId, setup.LinkId);

        async Task<(bool Listed, Guid? Home)> ProposalAsync() => (
            Assert.Single((await Portal(setup.Subject).ListResidentsAsync(query)).Value!).ProposalAwaitingAnswer,
            (await Portal(setup.Subject).ReadResidentAsync(query, link)).Value!.ProposalRequestId);

        async Task<string> SavedAsync()
        {
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            return await connection.ExecuteScalarAsync<string>("""
                SELECT CONCAT((SELECT STRING_AGG(CONCAT(id, estado_codigo), ',') WITHIN GROUP (ORDER BY id) FROM dbo.citas_solicitudes WHERE residente_id = @id), '|',
                              (SELECT STRING_AGG(CONCAT(id, estado_codigo, inicio_en), ',') WITHIN GROUP (ORDER BY id) FROM dbo.citas WHERE residente_id = @id), '|',
                              (SELECT COUNT(*) FROM dbo.citas_externas_encargos WHERE cita_id = @external))
                """, new { id = setup.ResidentId.Value, external }) ?? string.Empty;
        }

        Assert.Equal((true, (Guid?)proposed.Id), await ProposalAsync());
        Assert.True((await externals.IsAvailableAsync(query, link)).Value);
        var before = await SavedAsync();
        await SuspendAsync(setup);

        Assert.Equal((false, null), await ProposalAsync());
        Assert.False((await externals.IsAvailableAsync(query, link)).Value);
        var start = DateTimeOffset.UtcNow.AddDays(8);
        var denied = new Dictionary<string, ApplicationFailureCode?>
        {
            ["ver citas"] = (await appointments.ReadHomeAsync(query, link)).Error?.Code,
            ["ver una cita"] = (await appointments.ReadAppointmentAsync(query, link, appointment)).Error?.Code,
            ["ver huecos"] = (await appointments.ListSlotsAsync(query, link, AppointmentTeam.Medico, AppointmentModality.Presencial, null)).Error?.Code,
            ["reservar"] = (await appointments.BookAsync(new BookFamilyAppointmentCommand(
                scopeId, centerId, link, AppointmentTeam.Medico, AppointmentModality.Presencial, start, Guid.NewGuid()))).Error?.Code,
            ["reprogramar"] = (await appointments.RescheduleAsync(new RescheduleFamilyAppointmentCommand(scopeId, centerId, link, appointment, start))).Error?.Code,
            ["cancelar una cita"] = (await appointments.CancelAsync(query, link, appointment)).Error?.Code,
            ["ver solicitudes"] = (await requests.ListAsync(query, link)).Error?.Code,
            ["ver una solicitud"] = (await requests.ReadAsync(query, link, proposed.Id)).Error?.Code,
            ["solicitar"] = (await requests.CreateAsync(new CreateFamilyAppointmentRequestCommand(
                scopeId, centerId, link, AppointmentTeam.Medico, AppointmentModality.Presencial, AppointmentRequestReason.Resultados, null, [],
                AppointmentDayPart.Indiferente, Guid.NewGuid()))).Error?.Code,
            ["aceptar"] = (await requests.AcceptAsync(query, link, proposed.Id)).Error?.Code,
            ["pedir otro horario"] = (await requests.RequestAnotherTimeAsync(query, link, proposed.Id)).Error?.Code,
            ["cancelar una solicitud"] = (await requests.CancelAsync(query, link, pending.Id)).Error?.Code,
            ["ver citas fuera"] = (await externals.ListAsync(query, link)).Error?.Code,
            ["ver una cita fuera"] = (await externals.FindAsync(query, link, external)).Error?.Code,
            ["encargarse"] = (await externals.ArrangeAsync(
                query, link, external, ExternalArrangementScope.Transporte, FamilyArrangementAction.Take)).Error?.Code,
        };

        Assert.All(denied, d => Assert.True(d.Value == ApplicationFailureCode.AccessDenied, $"{d.Key}: {d.Value}"));
        Assert.Equal(before, await SavedAsync());

        await ResumeAsync(setup);
        Assert.Equal((true, (Guid?)proposed.Id), await ProposalAsync());
        Assert.True((await appointments.ReadHomeAsync(query, link)).Ok);
    }

    /// <summary>Lo que se publicó y deja de ser cierto con el ingreso se puede corregir o retirar sin esperar a que vuelva, y la familia lo ve. También lo que se
    /// preparó antes y no puede esperar a su hora, como la actualización de una derivación (CJ, 2026-12-19, 3.2).</summary>
    [Fact]
    public async Task DuranteElIngreso_LaPublicacionAnticipada_LaCorreccionYLaRetirada_LleganALaFamilia()
    {
        var setup = await SetupAsync("Residente Ingreso Corregido");
        Task<Guid> PublishedAsync(string text) => AddCommunicationAsync(
            setup, text, FamilyCommunicationType.Ordinaria, DateTime.UtcNow.AddDays(-2), DateTime.UtcNow.AddDays(-1));
        var corrected = await PublishedAsync("El jueves come con su grupo.");
        var withdrawn = await PublishedAsync("El viernes sale de excursión.");
        var prepared = await AddCommunicationAsync(
            setup, "La familia puede llamar al centro.", FamilyCommunicationType.Relevante, DateTime.UtcNow.AddHours(-1), DateTime.UtcNow.AddHours(5));
        await SuspendAsync(setup);
        var publication = new SqlFamilyCommunicationPublication(TestDatabase.ConnectionFactory);
        var staff = new FamilyCommunicationPublicationApplicationService(
            new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedFamilySessionIdentityProvider(setup.Admin.ExternalSubject),
            publication, publication, publication);

        var correction = await staff.PublishCorrectiveAsync(new PublishFamilyCommunicationCorrectiveCommand(
            setup.Admin.ProfileScopeId, setup.Admin.CenterId, corrected, FamilyCommunicationType.Ordinaria, "Corrección: este jueves no come con su grupo."));
        var withdrawal = await staff.WithdrawAsync(new WithdrawFamilyCommunicationCommand(
            setup.Admin.ProfileScopeId, setup.Admin.CenterId, withdrawn, "Ya no es cierto."));
        var beforePublishing = await ListAsync(setup);
        var early = await staff.PublishNowAsync(new PublishFamilyCommunicationCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, prepared));

        Assert.True(correction.Ok, correction.Error?.Message);
        Assert.True(withdrawal.Ok, withdrawal.Error?.Message);
        Assert.True(early.Ok, early.Error?.Message);
        Assert.DoesNotContain(beforePublishing, c => c.Id == prepared);
        var seen = await ListAsync(setup);
        Assert.Equal("La familia puede llamar al centro.", Assert.Single(seen, c => c.Id == prepared).Text);
        Assert.Equal("Corrección: este jueves no come con su grupo.", Assert.Single(seen, c => c.Kind == FamilyPortalCommunicationKind.Corrective).Text);
        Assert.Equal(withdrawn, Assert.Single(seen, c => c.Kind == FamilyPortalCommunicationKind.Withdrawn).Id);
        Assert.DoesNotContain(seen, c => c.Text?.Contains("excursión", StringComparison.Ordinal) == true);
    }

    [Fact]
    public async Task ConDosResidentes_ElIngresoDeUno_NoCambiaLoQueLaMismaFamiliaVeDelOtro()
    {
        var admitted = await SetupAsync("Residente Ingreso Uno");
        await ConfigureAsync(admitted);
        var otherId = await AdministracionResidentesTests.CreateResidentAsync(admitted.Admin, "Residente Sin Ingreso Dos");
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var familyMember = await connection.ExecuteScalarAsync<Guid>("SELECT familiar_id FROM dbo.residentes_familiares WHERE id = @LinkId", new { admitted.LinkId });
        var linked = await AdministracionResidentesTests.Build(admitted.Admin.ExternalSubject).LinkFamilyMemberAsync(new LinkFamilyMemberCommand(
            admitted.Admin.ProfileScopeId, admitted.Admin.CenterId, otherId, Guid.NewGuid(), familyMember, "Sobrina"));
        Assert.True(linked.Ok, linked.Error?.Message);
        await ChangeAsync(admitted.Admin, otherId, linked.Value, FamilyAuthorizationChange.Abrir, 0);
        await ChangeAsync(admitted.Admin, otherId, linked.Value, FamilyAuthorizationChange.Activar, 1);
        foreach (var resident in new[] { admitted, admitted with { ResidentId = otherId, LinkId = linked.Value } })
        {
            var request = await SentAsync(resident.Subject, resident.LinkId, AppointmentTeam.Enfermeria);
            Assert.True((await ProposeAsync(resident, request.Id, await FarSlotAsync(resident, request.Id))).Ok);
        }

        await SuspendAsync(admitted);

        var query = await QueryAsync(admitted.Subject);
        var appointments = new FamilyAppointmentsApplicationService(
            new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedFamilySessionIdentityProvider(admitted.Subject),
            new SqlFamilyAppointments(TestDatabase.ConnectionFactory));
        Assert.Equal(
            [("Residente Ingreso Uno", true, false), ("Residente Sin Ingreso Dos", false, true)],
            (await Portal(admitted.Subject).ListResidentsAsync(query)).Value!.Select(r => (r.ResidentName, r.OnlyNews, r.ProposalAwaitingAnswer)));
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await appointments.ReadHomeAsync(query, admitted.LinkId)).Error?.Code);
        Assert.True((await appointments.ReadHomeAsync(query, linked.Value)).Ok);

        // Pasado el plazo desaparece solo el ingresado.
        var later = DateTimeOffset.UtcNow + Limit;
        var remaining = await new SqlFamilyPortalReader(TestDatabase.ConnectionFactory).ListResidentsAsync(await AccessAsync(admitted), CenterTime.TodayAt(later), later);
        Assert.Equal("Residente Sin Ingreso Dos", Assert.Single(remaining).ResidentName);
    }

    [Fact]
    public async Task UnSegundoIngreso_VuelveAContarLosDias_YElAnteriorYaTerminadoNoCuenta()
    {
        var setup = await SetupAsync("Residente Ingreso Repetido");
        await InsertSuspensionAsync(setup, DateTime.UtcNow.AddDays(-45));
        var query = await QueryAsync(setup.Subject);
        Assert.Empty((await Portal(setup.Subject).ListResidentsAsync(query)).Value!);

        await ResumeAsync(setup);
        await SuspendAsync(setup);

        Assert.True(Assert.Single((await Portal(setup.Subject).ListResidentsAsync(query)).Value!).OnlyNews);
        Assert.True((await Portal(setup.Subject).ReadResidentAsync(query, setup.LinkId)).Ok);
    }

    [Theory]
    [InlineData("baja")]
    [InlineData("revocada")]
    [InlineData("desvinculada")]
    public async Task DuranteElIngreso_LaBajaYLaRetiradaDelPermiso_CortanLaLecturaEnElActo(string change)
    {
        var setup = await SetupAsync("Residente Ingreso Corte");
        await SuspendAsync(setup);
        var query = await QueryAsync(setup.Subject);
        Assert.True((await Portal(setup.Subject).ReadResidentAsync(query, setup.LinkId)).Ok);

        switch (change)
        {
            case "baja":
                Assert.True((await Status(setup).DischargeAsync(new DischargeResidentCommand(
                    setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null))).Ok);
                break;
            case "revocada":
                await ChangeAsync(setup.Admin, setup.ResidentId, setup.LinkId, FamilyAuthorizationChange.Revocar, 2, "Deja de estar autorizado.");
                break;
            default:
                Assert.True((await AdministracionResidentesTests.Build(setup.Admin.ExternalSubject).UnlinkFamilyMemberAsync(new UnlinkFamilyMemberCommand(
                    setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, setup.LinkId, "Ya no es familiar."))).Ok);
                break;
        }

        Assert.Empty((await Portal(setup.Subject).ListResidentsAsync(query)).Value!);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Portal(setup.Subject).ReadResidentAsync(query, setup.LinkId)).Error!.Code);
    }

    [Fact]
    public async Task UnIngresoDe30DiasOMas_LoVeSoloLaAdministracionDeSuUnidad_HastaQueSeReanudaOSeDaDeBaja()
    {
        var setup = await SetupAsync("Residente Ingreso Largo");
        var recent = await AdministracionResidentesTests.CreateResidentAsync(setup.Admin, "Residente Ingreso Reciente");
        var otherUnitAdmin = await SeedFixture.AddProfileToCenterAsync(
            SystemProfile.Administracion, setup.Admin.CenterId, await AdministracionResidentesTests.AddUnitAsync(setup.Admin.CenterId));
        var overviews = new SqlAdministrationOverview(TestDatabase.ConnectionFactory);
        var directory = new SqlAdministracionResidentDirectory(TestDatabase.ConnectionFactory);

        async Task<(int Count, IReadOnlyList<ResidentId> Residents)> LongAsync(SeededProfile admin)
        {
            var overview = await overviews.ReadAsync(
                new AccountAdministrationAccess(admin.ProfileScopeId, admin.AccountId, admin.CenterId),
                AdministrationOverviewApplicationService.PeriodAt(DateTimeOffset.UtcNow, CenterTime.Zone));
            var attention = await directory.ListAttentionAsync(admin.ProfileScopeId, admin.CenterId, CenterTime.Today);
            return (overview.LongSuspensions, [.. attention.Where(a => a.Matches(ResidentAttentionKind.IngresoLargo)).Select(a => a.ResidentId)]);
        }

        await InsertSuspensionAsync(setup with { ResidentId = recent }, DateTime.UtcNow.AddDays(-FamilyPortalVisibility.SuspensionReadDays).AddMinutes(5));
        var onlyRecent = await LongAsync(setup.Admin);
        await InsertSuspensionAsync(setup, DateTime.UtcNow.AddDays(-FamilyPortalVisibility.SuspensionReadDays).AddSeconds(-1));
        var withLong = await LongAsync(setup.Admin);
        var otherUnit = await LongAsync(otherUnitAdmin);
        await ResumeAsync(setup);
        var resumed = await LongAsync(setup.Admin);
        await SuspendAsync(setup);
        var secondStay = await LongAsync(setup.Admin);
        await ResumeAsync(setup);
        await InsertSuspensionAsync(setup, DateTime.UtcNow.AddDays(-45));
        var again = await LongAsync(setup.Admin);
        Assert.True((await Status(setup).DischargeAsync(new DischargeResidentCommand(
            setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null))).Ok);
        var discharged = await LongAsync(setup.Admin);

        Assert.Equal(0, onlyRecent.Count);
        Assert.Empty(onlyRecent.Residents);
        Assert.Equal(1, withLong.Count);
        Assert.Equal(setup.ResidentId, Assert.Single(withLong.Residents));
        Assert.Equal(0, otherUnit.Count);
        Assert.Empty(otherUnit.Residents);
        Assert.Equal(0, resumed.Count);
        Assert.Equal(0, secondStay.Count);
        Assert.Empty(secondStay.Residents);
        Assert.Equal(1, again.Count);
        Assert.Equal(0, discharged.Count);
        Assert.Empty(discharged.Residents);
    }

    private static async Task<Guid> RegisterExternalAsync(Setup setup)
    {
        var scopes = new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory);
        var session = new FixedFamilySessionIdentityProvider(setup.Admin.ExternalSubject);
        var repository = new SqlExternalAppointmentRepository(TestDatabase.ConnectionFactory);
        Assert.True((await new ExternalAppointmentFamilySettingsApplicationService(scopes, session, repository, TimeProvider.System).SetCenterAsync(
            new SetExternalFamilyCenterCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, 0, true, true, true, true))).Ok);
        var registered = await new ExternalAppointmentsApplicationService(scopes, session, repository, TimeProvider.System).RegisterAsync(
            new RegisterExternalAppointmentCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, new ExternalAppointment(
                CenterTime.Today.AddDays(5), new TimeOnly(10, 30), ExternalAppointmentType.Consulta, ExternalAppointmentSpecialty.Cardiologia, "Hospital Ficticio Norte",
                ExternalTransportMode.Familia, ExternalArrangementState.Pendiente, ExternalCompanionMode.Familiar, ExternalArrangementState.Pendiente, null,
                ExternalFamilyVisibility.Visible)));
        Assert.True(registered.Ok, registered.Error?.Message);
        return registered.Value;
    }
}

file sealed class FixedFamilySessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
