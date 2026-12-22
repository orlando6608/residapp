using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>Baja, reactivación y suspensión por ingreso hospitalario (script 0041, CJ 2026-10-07). Cada prueba crea su propio centro.</summary>
public class EstadoResidenteTests
{
    internal static ResidentStatusApplicationService Build(string externalSubject)
    {
        var session = new FixedStatusSessionIdentityProvider(externalSubject);
        return new ResidentStatusApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), session,
            new AdministrationAccessResolver(new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), session),
            new SqlResidentStatusRepository(TestDatabase.ConnectionFactory), new SqlResidentStatusDirectory(TestDatabase.ConnectionFactory));
    }

    private static async Task<T> QueryAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    private static DischargeResidentCommand Discharge(
        SeededProfile admin, ResidentId resident, ResidentDischargeReason reason = ResidentDischargeReason.Fallecimiento,
        string? text = null, Guid? operationId = null) =>
        new(admin.ProfileScopeId, admin.CenterId, resident, operationId ?? Guid.NewGuid(), reason, text);

    private static SuspendResidentCommand Suspend(SeededProfile admin, ResidentId resident, Guid? operationId = null) =>
        new(admin.ProfileScopeId, admin.CenterId, resident, operationId ?? Guid.NewGuid(), "Hospital de referencia.");

    private static async Task<int> ResidentsInListAsync(SeededProfile admin) =>
        (await AdministracionResidentesTests.Build(admin.ExternalSubject).ListResidentsAsync(
            new AdministracionQuery(admin.ProfileScopeId, admin.CenterId))).Value!.Count;

    [Fact]
    public async Task Baja_CierraLaEstancia_ConservaLosDatosQuinceAnios_YSaleDeLaListaActiva_YUnReenvioYaNoLoEncuentra()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Baja Integración");
        var service = Build(admin.ExternalSubject);
        var operationId = Guid.NewGuid();
        Assert.Equal(1, await ResidentsInListAsync(admin));

        var result = await service.DischargeAsync(Discharge(admin, resident, ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia.", operationId));
        var resent = await service.DischargeAsync(Discharge(admin, resident, ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia.", operationId));

        Assert.True(result.Ok);
        Assert.Equal(ApplicationFailureCode.AccessDenied, resent.Error!.Code);
        Assert.Equal(0, await ResidentsInListAsync(admin));
        Assert.Equal("INACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @id AND vigente_hasta IS NULL", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.episodios_residente_centro WHERE residente_id = @id AND vigente_hasta IS NULL", new { id = resident.Value }));
        Assert.Equal(1, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @id", new { id = resident.Value }));
        Assert.Equal(1, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'RESIDENT_DISCHARGE'", new { id = resident.Value }));

        var discharged = Assert.Single((await service.ListDischargedAsync(admin.ProfileScopeId, admin.CenterId)).Value!);
        Assert.Equal(resident, discharged.ResidentId);
        Assert.Equal(ResidentDischargeReason.AltaVoluntaria, discharged.Reason);
        Assert.Equal("Vuelve con su familia.", discharged.ReasonText);
        Assert.Equal(DateOnly.FromDateTime(discharged.DischargedAt.UtcDateTime).AddYears(15), discharged.RetainUntil);
        Assert.Equal(ResidentRetentionStatus.Vigente, ResidentDischarge.RetentionStatus(discharged.RetainUntil, CenterTime.Today));
    }

    [Fact]
    public async Task Baja_OtroMotivoExigeTexto_YUnResidenteAjenoOUnaNoAdministracionSonAccesoDenegado()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Baja Validación");
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var otherAdmin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);

        var withoutText = await Build(admin.ExternalSubject).DischargeAsync(Discharge(admin, resident, ResidentDischargeReason.Otro, "  "));
        var byNurse = await Build(nurse.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
        var foreign = await Build(otherAdmin.ExternalSubject).DischargeAsync(Discharge(otherAdmin, resident));

        Assert.Equal(ApplicationFailureCode.InvalidInput, withoutText.Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, byNurse.Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, foreign.Error!.Code);
        Assert.Equal("ACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
    }

    [Fact]
    public async Task Reactivar_AbreUnaEstanciaNueva_VuelveALaLista_YUnReenvioNoLaRepite()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Reactivación Integración");
        var service = Build(admin.ExternalSubject);
        Assert.True((await service.DischargeAsync(Discharge(admin, resident))).Ok);
        var operationId = Guid.NewGuid();
        var command = new ReactivateResidentCommand(admin.ProfileScopeId, admin.CenterId, resident, operationId, admin.UnitId, null, null);

        var result = await service.ReactivateAsync(command);
        var resent = await service.ReactivateAsync(command);
        var again = await service.ReactivateAsync(command with { OperacionId = Guid.NewGuid() });

        Assert.True(result.Ok);
        Assert.Equal(ApplicationFailureCode.AccessDenied, resent.Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, again.Error!.Code);
        Assert.Equal(1, await ResidentsInListAsync(admin));
        Assert.Equal("ACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
        Assert.Equal(2, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.episodios_residente_centro WHERE residente_id = @id", new { id = resident.Value }));
        Assert.Empty((await service.ListDischargedAsync(admin.ProfileScopeId, admin.CenterId)).Value!);
        Assert.Equal(1, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @id AND reactivada_en IS NOT NULL", new { id = resident.Value }));
        Assert.Equal(1, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'RESIDENT_REACTIVATE'", new { id = resident.Value }));
    }

    [Fact]
    public async Task Reactivar_EnUnaUnidadFueraDelAmbito_EsAccesoDenegado_YElResidenteSigueDeBaja()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Reactivación Ámbito");
        var foreign = await AdministracionResidentesTests.AddUnitAsync(admin.CenterId);
        var service = Build(admin.ExternalSubject);
        Assert.True((await service.DischargeAsync(Discharge(admin, resident))).Ok);

        var result = await service.ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), foreign, null, null));

        Assert.Equal(ApplicationFailureCode.AccessDenied, result.Error!.Code);
        Assert.Equal("INACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
    }

    // La pantalla solo enseña las camas de la unidad elegida, pero es el navegador quien las filtra: el que decide es el servidor.
    [Fact]
    public async Task Reactivar_ConHabitacionOPlazaDeOtraUnidad_SeRechazaSinEscribirNada_YConUnaDeLaSuyaVuelveAElla()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var otherUnit = await AdministracionResidentesTests.AddUnitAsync(admin.CenterId);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, SYSUTCDATETIME(), @AccountId)
                """, new { admin.ProfileScopeId, CenterId = admin.CenterId.Value, UnitId = otherUnit.Value, AccountId = admin.AccountId.Value });
        }
        // Antes de crear las camas: con alguna libre, el alta obliga a elegirla.
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Reactivación Cama");
        var estructura = AdministracionResidentesTests.BuildEstructura(admin.ExternalSubject);
        async Task<(Guid RoomId, Guid PlaceId)> RoomWithPlaceAsync(UnitId unitId)
        {
            var roomId = (await estructura.CreateRoomAsync(new CreateRoomCommand(admin.ProfileScopeId, admin.CenterId, Guid.NewGuid(), unitId, "Habitación 1"))).Value;
            return (roomId, (await estructura.CreatePlaceAsync(new CreatePlaceCommand(admin.ProfileScopeId, admin.CenterId, Guid.NewGuid(), roomId, "Cama A"))).Value);
        }
        var own = await RoomWithPlaceAsync(admin.UnitId);
        var foreign = await RoomWithPlaceAsync(otherUnit);
        var service = Build(admin.ExternalSubject);
        Assert.True((await service.DischargeAsync(Discharge(admin, resident))).Ok);
        Task<ApplicationResult<bool>> ReactivateAsync(Guid? roomId, Guid? placeId) => service.ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), admin.UnitId, roomId, placeId));

        var foreignPlace = await ReactivateAsync(null, foreign.PlaceId);
        var foreignRoom = await ReactivateAsync(foreign.RoomId, null);

        Assert.Equal(ApplicationFailureCode.InvalidInput, foreignPlace.Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, foreignRoom.Error!.Code);
        Assert.Equal("INACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
        Assert.Equal(1, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.episodios_residente_centro WHERE residente_id = @id", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @id AND vigente_hasta IS NULL", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @id AND reactivada_en IS NOT NULL", new { id = resident.Value }));

        var back = await ReactivateAsync(null, own.PlaceId);

        Assert.True(back.Ok, back.Error?.Message);
        Assert.Equal(1, await QueryAsync<int>("""
            SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente
             WHERE residente_id = @id AND vigente_hasta IS NULL AND unidad_id = @unit AND habitacion_id = @RoomId AND plaza_id = @PlaceId
            """, new { id = resident.Value, unit = admin.UnitId.Value, own.RoomId, own.PlaceId }));
    }

    // Reactivar en otra unidad dejaba el episodio donde nadie de la nueva lo veía, o un basal a medias que impedía empezar otro (Orlando, 2026-12-03).
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Reactivar_EnOtraUnidadConAlgoPendiente_SeRechazaSinEscribirNada_YEnLaSuyaSiVuelve_YSePuedeTrasladar(bool basalDraft)
    {
        var (admin, _, resident, eventId, otherUnit) = await SeedDischargedWithPendingAsync(basalDraft);
        var service = Build(admin.ExternalSubject);

        var elsewhere = await service.ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), otherUnit, null, null));

        Assert.Equal(ApplicationFailureCode.InvalidInput, elsewhere.Error!.Code);
        Assert.Equal(ApplicationResultRunner.ReactivationOtherUnitMessage, elsewhere.Error.Message);
        Assert.Equal("INACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
        Assert.Equal(1, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.episodios_residente_centro WHERE residente_id = @id", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @id AND reactivada_en IS NOT NULL", new { id = resident.Value }));

        var back = await service.ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), admin.UnitId, null, null));
        var transfer = await new ResidentTransferApplicationService(
                new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedStatusSessionIdentityProvider(admin.ExternalSubject),
                new SqlResidentTransferRepository(TestDatabase.ConnectionFactory))
            .TransferAsync(new TransferResidentCommand(admin.ProfileScopeId, admin.CenterId, resident, admin.UnitId, otherUnit, null, null, Guid.NewGuid()));

        Assert.True(back.Ok, back.Error?.Message);
        Assert.Equal(new TransferResidentResult(basalDraft ? 0 : 1, basalDraft), transfer.Value);
        if (!basalDraft)
        {
            Assert.Equal(otherUnit.Value, await QueryAsync<Guid>("SELECT unidad_id FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        }
    }

    [Fact]
    public async Task Reactivar_TrasCerrarEnfermeriaElEpisodioConElResidenteDeBaja_ValeCualquierUnidad()
    {
        var (admin, nurse, resident, eventId, otherUnit) = await SeedDischargedWithPendingAsync(basalDraft: false);
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        var closed = await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).CloseClinicalEventAsync(new CloseClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, eventId, revision, Guid.NewGuid(), FamilyCommunicationDecision.NoComunicar, null, null));

        var elsewhere = await Build(admin.ExternalSubject).ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), otherUnit, null, null));

        Assert.True(closed.Ok, closed.Error?.Message);
        Assert.True(elsewhere.Ok, elsewhere.Error?.Message);
    }

    /// <summary>Un residente dado de baja (no por fallecimiento) con un episodio abierto, o con un basal a medias, en su unidad, y otra unidad en el
    /// ámbito de Administración. EventId solo vale si es un episodio. Con un episodio abierto esa baja ya no se puede dar: queda en las anteriores.</summary>
    private static async Task<(SeededProfile Admin, SeededProfile Nurse, ResidentId Resident, Guid EventId, UnitId OtherUnit)> SeedDischargedWithPendingAsync(bool basalDraft)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var otherUnit = await AdministracionResidentesTests.AddUnitAsync(admin.CenterId);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, SYSUTCDATETIME(), @AccountId)
                """, new { admin.ProfileScopeId, CenterId = admin.CenterId.Value, UnitId = otherUnit.Value, AccountId = admin.AccountId.Value });
        }

        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Reactivación Episodio");
        var eventId = Guid.Empty;
        if (basalDraft)
        {
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.basales_borrador
                    (id, residente_id, centro_id, creado_en_unidad_id, creado_por_cuenta_id, creado_por_perfil, creado_en,
                     actualizado_por_cuenta_id, actualizado_por_perfil, actualizado_en)
                VALUES (NEWID(), @residentId, @centerId, @unitId, @accountId, 'ENFERMERIA', SYSUTCDATETIME(), @accountId, 'ENFERMERIA', SYSUTCDATETIME())
                """, new { residentId = resident.Value, centerId = admin.CenterId.Value, unitId = admin.UnitId.Value, accountId = nurse.AccountId.Value });
        }
        else
        {
            eventId = (await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
                nurse.ProfileScopeId, nurse.CenterId, resident, "Tos desde la mañana.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        }

        if (basalDraft)
        {
            Assert.True((await Build(admin.ExternalSubject).DischargeAsync(Discharge(admin, resident, ResidentDischargeReason.AltaVoluntaria))).Ok);
        }
        else
        {
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            await BajaAnteriorAlBloqueo.RegistrarAsync(connection, resident.Value, admin.AccountId.Value);
        }

        return (admin, nurse, resident, eventId, otherUnit);
    }

    [Fact]
    public async Task Suspension_ImpideEscribirSobreElResidente_YReanudarLoDevuelve()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Suspensión Integración");
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        var openEvent = (await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Tos desde la mañana.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!;
        var service = Build(admin.ExternalSubject);

        var suspended = await service.SuspendAsync(Suspend(admin, resident));
        var twice = await service.SuspendAsync(Suspend(admin, resident));
        var newEvent = await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Otro episodio.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()));
        var start = await nursing.StartNursingAssessmentAsync(new StartNursingAssessmentCommand(
            nurse.ProfileScopeId, nurse.CenterId, openEvent.EventId, 1));

        Assert.True(suspended.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, twice.Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, newEvent.Error!.Code);
        Assert.Contains("suspendido", newEvent.Error.Message);
        Assert.Equal(ApplicationFailureCode.Conflict, start.Error!.Code);
        Assert.NotNull((await service.FindSuspensionAsync(admin.ProfileScopeId, admin.CenterId, resident)).Value);
        Assert.Equal(1, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'RESIDENT_SUSPEND'", new { id = resident.Value }));

        Assert.True((await service.ResumeAsync(admin.ProfileScopeId, admin.CenterId, resident)).Ok);
        var resumed = await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Episodio tras reanudar.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()));
        var notSuspended = await service.ResumeAsync(admin.ProfileScopeId, admin.CenterId, resident);

        Assert.True(resumed.Ok);
        Assert.Null((await service.FindSuspensionAsync(admin.ProfileScopeId, admin.CenterId, resident)).Value);
        Assert.Equal(ApplicationFailureCode.Conflict, notSuspended.Error!.Code);
    }

    [Fact]
    public async Task Baja_PorFallecimiento_CierraSolaLosEventosAbiertos_ConUnaAnotacionDeSistema_YOtroMotivoNo()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var deceased = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Fallecimiento Integración");
        var leaving = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Alta Voluntaria Integración");
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        async Task<Guid> OpenEventAsync(ResidentId resident) => (await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Disnea progresiva.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        var deceasedEvent = await OpenEventAsync(deceased);
        var leavingEvent = await OpenEventAsync(leaving);
        var service = Build(admin.ExternalSubject);

        var closed = await service.DischargeAsync(Discharge(admin, deceased, ResidentDischargeReason.Fallecimiento));
        var rejected = await service.DischargeAsync(Discharge(admin, leaving, ResidentDischargeReason.AltaVoluntaria));

        Assert.Equal(1, closed.Value!.EventsClosed);
        Assert.Equal(ApplicationFailureCode.Conflict, rejected.Error!.Code);
        Assert.Equal("CERRADO", await QueryAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = deceasedEvent }));
        Assert.Equal("FALLECIMIENTO", await QueryAsync<string>("SELECT cierre_sistema_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = deceasedEvent }));
        Assert.Equal(admin.AccountId.Value, await QueryAsync<Guid>("SELECT cerrado_por_cuenta_id FROM dbo.eventos_asistenciales WHERE id = @id", new { id = deceasedEvent }));
        Assert.Equal("PENDIENTE", await QueryAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = leavingEvent }));
        var detail = (await nursing.FindPendingChangeDetailAsync(new FindPendingChangeDetailCommand(nurse.ProfileScopeId, nurse.CenterId, deceasedEvent))).Value;
        Assert.True(detail!.Closure!.ClosedBySystemForDeath);
    }

    // Orlando y dpo-residapp (2026-12-22): como al suspender, una fila de auditoría sin texto por cada episodio que cierra, con la cuenta y el perfil de quien
    // da la baja, la unidad del episodio y la hora de la baja. Solo por fallecimiento y si cierra alguno; la auditoría de Administración no la enseña.
    [Fact]
    public async Task Baja_PorFallecimiento_DejaUnaFilaDeAuditoriaPorEpisodioCerrado_YSinEpisodiosOPorOtroMotivoNinguna()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var deceased = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Fallecimiento Auditoría");
        var withoutEvents = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Fallecimiento Sin Episodios");
        var leaving = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Alta Voluntaria Sin Episodios");
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        async Task<Guid> OpenEventAsync() => (await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, deceased, "Disnea progresiva.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        Guid[] events = [await OpenEventAsync(), await OpenEventAsync()];
        var service = Build(admin.ExternalSubject);

        var died = await service.DischargeAsync(Discharge(admin, deceased));
        var diedWithoutEvents = await service.DischargeAsync(Discharge(admin, withoutEvents));
        var left = await service.DischargeAsync(Discharge(admin, leaving, ResidentDischargeReason.AltaVoluntaria));

        Assert.Equal(2, died.Value!.EventsClosed);
        Assert.True(diedWithoutEvents.Ok, diedWithoutEvents.Error?.Message);
        Assert.True(left.Ok, left.Error?.Message);
        var dischargedAt = await QueryAsync<DateTime>("SELECT dada_en FROM dbo.bajas_residente WHERE residente_id = @id", new { id = deceased.Value });
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        foreach (var eventId in events)
        {
            Assert.Equal((admin.AccountId.Value, "ADMINISTRACION", admin.UnitId.Value, deceased.Value, "CLINICAL_EVENT", (string?)null, dischargedAt),
                await connection.QuerySingleAsync<(Guid, string, Guid, Guid, string, string?, DateTime)>("""
                    SELECT cuenta_id, perfil_activo, unidad_id, residente_id, tipo_recurso, justificacion, ocurrido_en FROM dbo.eventos_auditoria WITH (NOLOCK)
                     WHERE recurso_id = @id AND accion_codigo = 'CLINICAL_EVENT_CLOSE_DEATH'
                    """, new { id = eventId }));
        }
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id IN (@a, @b) AND accion_codigo = 'CLINICAL_EVENT_CLOSE_DEATH'",
            new { a = withoutEvents.Value, b = leaving.Value }));
        Assert.False(ResidApp.Domain.Audit.AdministrativeAudit.IsAdministrative("CLINICAL_EVENT_CLOSE_DEATH"));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Baja_PorFallecimiento_BloqueaLosEpisodiosEnElMismoOrdenQueQuienLosEscribe_YNoSeCruzanNunca()
    {
        // Como en la suspensión: toda escritura de un episodio se queda primero su fila (PK_ea) y después sus índices, si cambia el estado. La baja por
        // fallecimiento, que los cierra, tiene que esperar a la fila sin haberse quedado antes IX_ea_residente: si no, cada una esperaría a la otra
        // (interbloqueo; Orlando, 2026-12-22). Aquí la escritura es una transacción que se queda la fila, deja empezar la baja y luego cambia el estado.
        // PK_ea va nombrado: buscada por UX_ea_scope, que también empieza por id, la transacción se quedaría solo esa clave y no la fila.
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Fallecimiento Concurrencia");
        var eventId = (await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Disnea progresiva.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(
            "SELECT estado_codigo FROM dbo.eventos_asistenciales WITH (XLOCK, ROWLOCK, FORCESEEK(PK_ea(id))) WHERE id = @id", new { id = eventId }, transaction);

        var discharge = Task.Run(() => Build(admin.ExternalSubject).DischargeAsync(Discharge(admin, resident)));
        await Task.Delay(1500);
        var waited = !discharge.IsCompleted;
        await connection.ExecuteAsync("""
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'EN_VALORACION', revision = revision + 1, valoracion_iniciada_por_cuenta_id = @account, valoracion_iniciada_en = SYSUTCDATETIME()
             WHERE id = @id
            """, new { id = eventId, account = nurse.AccountId.Value }, transaction);
        transaction.Commit();
        var died = await discharge.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(waited, "La baja no esperó a la escritura del episodio.");
        Assert.True(died.Ok, died.Error?.Message);
        Assert.Equal(1, died.Value!.EventsClosed);
        Assert.Equal("CERRADO", await QueryAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = eventId }));
    }

    // CJ, 2026-12-17: no se suspende con la derivación a Urgencias sin terminar; terminarla es firmar el informe, anotar la llamada y cerrar el episodio.
    [Theory]
    [InlineData(SystemProfile.Enfermeria)]
    [InlineData(SystemProfile.Medicina)]
    public async Task Suspension_ConLaDerivacionSinTerminar_SeRechazaSinEscribirNada_YTrasCerrarElEpisodioSiSeHace(SystemProfile profile)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Suspensión Con Derivación");
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        var eventId = (await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Disnea brusca.", DailyChangeClassification.Prioritario, null, Guid.NewGuid()))).Value!.EventId;
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        var service = Build(admin.ExternalSubject);

        async Task AssertRefusedAsync()
        {
            var refused = await service.SuspendAsync(Suspend(admin, resident));
            Assert.Equal(ApplicationFailureCode.Conflict, refused.Error!.Code);
            Assert.Equal(ApplicationResultRunner.SuspendUnfinishedReferralMessage, refused.Error.Message);
            Assert.Equal(0, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id", new { id = resident.Value }));
        }

        if (profile == SystemProfile.Medicina)
        {
            var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, admin.CenterId, admin.UnitId);
            var medicine = MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject);
            Assert.True((await nursing.EscalateClinicalEventAsync(new EscalateClinicalEventCommand(
                nurse.ProfileScopeId, nurse.CenterId, eventId, revision, "Disnea pese al oxígeno."))).Ok);
            revision = await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(doctor, eventId);
            revision = (await medicine.ActivateUrgentProtocolAsync(EnfermeriaApplicationServiceTests.ActivateCommand(doctor, eventId, revision))).Value;
            await AssertRefusedAsync();
            revision = (await medicine.SignReferralReportAsync(EnfermeriaApplicationServiceTests.SignCommand(doctor, eventId, revision, Guid.NewGuid()))).Value;
            await AssertRefusedAsync();
            revision = (await medicine.RecordFamilyCallAttemptAsync(EnfermeriaApplicationServiceTests.CallCommand(doctor, eventId, revision))).Value;
            await AssertRefusedAsync();
            Assert.True((await medicine.CloseMedicalEventAsync(new CloseMedicalEventCommand(doctor.ProfileScopeId, doctor.CenterId, eventId, revision, Guid.NewGuid(),
                FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Relevante, "Ha sido trasladado a Urgencias."))).Ok);
        }
        else
        {
            revision = (await nursing.ActivateUrgentProtocolAsync(EnfermeriaApplicationServiceTests.ActivateCommand(nurse, eventId, revision))).Value;
            await AssertRefusedAsync();
            revision = (await nursing.SignReferralReportAsync(EnfermeriaApplicationServiceTests.SignCommand(nurse, eventId, revision, Guid.NewGuid()))).Value;
            await AssertRefusedAsync();
            revision = (await nursing.RecordFamilyCallAttemptAsync(EnfermeriaApplicationServiceTests.CallCommand(nurse, eventId, revision))).Value;
            await AssertRefusedAsync();
            Assert.True((await nursing.CloseClinicalEventAsync(new CloseClinicalEventCommand(nurse.ProfileScopeId, nurse.CenterId, eventId, revision, Guid.NewGuid(),
                FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Relevante, "Ha sido trasladado a Urgencias."))).Ok);
        }

        Assert.True((await service.SuspendAsync(Suspend(admin, resident))).Ok);
    }

    // CJ, 2026-12-08: salvo por fallecimiento, no se da de baja a un residente con episodios abiertos.
    [Theory]
    [InlineData(ResidentDischargeReason.AltaVoluntaria)]
    [InlineData(ResidentDischargeReason.TrasladoOtroCentro)]
    [InlineData(ResidentDischargeReason.Otro)]
    public async Task Baja_ConUnEpisodioAbierto_SeRechazaSinEscribirNada_YTrasCerrarloSiSeHace(ResidentDischargeReason reason)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Baja Con Episodio");
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        var eventId = (await nursing.RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Tos desde la mañana.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        var service = Build(admin.ExternalSubject);

        var load = await service.PreviewDischargeAsync(admin.ProfileScopeId, admin.CenterId, resident);
        var rejected = await service.DischargeAsync(Discharge(admin, resident, reason, "Motivo de la baja."));

        Assert.Equal(1, load.Value!.OpenEvents);
        Assert.Equal(ApplicationFailureCode.Conflict, rejected.Error!.Code);
        Assert.Equal(ApplicationResultRunner.DischargeOpenEventsMessage, rejected.Error.Message);
        Assert.Equal("ACTIVE", await QueryAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @id", new { id = resident.Value }));
        Assert.Equal(0, await QueryAsync<int>("SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @id", new { id = resident.Value }));
        Assert.Equal("PENDIENTE", await QueryAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = eventId }));

        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        Assert.True((await nursing.CloseClinicalEventAsync(new CloseClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, eventId, revision, Guid.NewGuid(), FamilyCommunicationDecision.NoComunicar, null, null))).Ok);

        Assert.Equal(0, (await service.PreviewDischargeAsync(admin.ProfileScopeId, admin.CenterId, resident)).Value!.OpenEvents);
        Assert.True((await service.DischargeAsync(Discharge(admin, resident, reason, "Motivo de la baja."))).Ok);
    }

    // La suspensión cierra los episodios abiertos (script 0142): un suspendido ya no tiene ninguno, así que se le puede dar de baja sin reanudar su atención.
    [Fact]
    public async Task Baja_DeUnSuspendidoQueTeniaUnEpisodioAbierto_SeAcepta_PorqueLoCerroLaSuspension()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Suspendido Con Episodio");
        Assert.True((await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Caída.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Ok);
        var service = Build(admin.ExternalSubject);
        Assert.Equal(1, (await service.SuspendAsync(Suspend(admin, resident))).Value);

        var discharged = await service.DischargeAsync(Discharge(admin, resident, ResidentDischargeReason.TrasladoOtroCentro));

        Assert.True(discharged.Ok, discharged.Error?.Message);
        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id AND finalizada_en IS NULL", new { id = resident.Value }));
    }

    [Fact]
    public async Task LaBaseDeDatos_NoDejaCerrarUnEventoComoSistemaSinUnaBajaPorFallecimientoDeEsaTransaccion()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Cierre Ilegal");
        var eventId = (await EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, "Tos.", DailyChangeClassification.Ordinario, null, Guid.NewGuid()))).Value!.EventId;
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();

        var ex = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => connection.ExecuteAsync("""
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @accountId, cerrado_en = SYSUTCDATETIME(),
                   comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'FALLECIMIENTO'
             WHERE id = @eventId
            """, new { accountId = admin.AccountId.Value, eventId }));

        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", ex.Message);
    }

    [Fact]
    public async Task Baja_DeUnResidenteSuspendido_TerminaLaSuspension()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Baja Suspendido");
        var service = Build(admin.ExternalSubject);
        Assert.True((await service.SuspendAsync(Suspend(admin, resident))).Ok);

        Assert.True((await service.DischargeAsync(Discharge(admin, resident))).Ok);

        Assert.Equal(0, await QueryAsync<int>(
            "SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id AND finalizada_en IS NULL", new { id = resident.Value }));
    }
}

file sealed class FixedStatusSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
