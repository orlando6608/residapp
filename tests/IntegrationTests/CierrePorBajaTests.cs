using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;
using static ResidApp.IntegrationTests.MedicinaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>Aviso de baja y cierre «por baja» (CJ, 2026-12-17, 2.1 B y 2.2 B; Orlando, 2026-12-20; script 0139): Administración avisa, cada perfil cierra los
/// episodios que lleva con un motivo y sin valoración mientras el aviso está vivo y no ha caducado, y después Administración da la baja. Cada prueba crea su centro.</summary>
public class CierrePorBajaTests
{
    private const string Reason = "Cierro por la baja del residente; sin novedades desde la última nota.";

    private sealed record Setup(SeededProfile Admin, SeededProfile Nurse, SeededProfile Doctor, ResidentId Resident, Guid EventId);

    private static DischargeClosures Build(string externalSubject) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedBajaSessionIdentityProvider(externalSubject),
        new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory), new SqlDischargeClosureDirectory(TestDatabase.ConnectionFactory),
        new SqlDischargeClosureRepository(TestDatabase.ConnectionFactory));

    /// <summary>Un residente con un evento propio de Enfermería, todavía pendiente, y Administración, Enfermería y Medicina en su unidad.</summary>
    private static async Task<Setup> SeedAsync()
    {
        var (nurse, _, eventId) = await SeedOwnEventAsync();
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, nurse.CenterId, nurse.UnitId);
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var resident = ResidentId.From(await ScalarAsync<Guid>("SELECT residente_id FROM dbo.eventos_asistenciales WHERE id = @id", new { id = eventId }));
        return new Setup(admin, nurse, doctor, resident, eventId);
    }

    private static Task<ApplicationResult<bool>> NotifyAsync(Setup s, Guid? operationId = null) =>
        EstadoResidenteTests.Build(s.Admin.ExternalSubject).NotifyDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, operationId ?? Guid.NewGuid());

    private static Task<ApplicationResult<int>> CloseAsync(
        SeededProfile who, Guid eventId, int revision, string? reason = Reason, Guid? operationId = null,
        FamilyCommunicationDecision decision = FamilyCommunicationDecision.NoComunicar, FamilyCommunicationType? type = null, string? text = null) =>
        Build(who.ExternalSubject).CloseAsync(new CloseForDischargeCommand(
            who.ProfileScopeId, who.CenterId, eventId, revision, operationId ?? Guid.NewGuid(), reason, decision, type, text));

    private static async Task<IReadOnlyList<DischargeNoticeItem>> ListAsync(SeededProfile who) =>
        (await Build(who.ExternalSubject).ListAsync(who.ProfileScopeId, who.CenterId)).Value!;

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    private static Task<int> RevisionAsync(Guid eventId) => ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

    private static Task<string> StateAsync(Guid eventId) => ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

    /// <summary>Un aviso vivo con la fecha que se quiera, como si se hubiera dado entonces (la columna no se puede cambiar después).</summary>
    private static async Task<Guid> InsertNoticeAsync(Setup s, DateTime notifiedAt)
    {
        var id = Guid.NewGuid();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.avisos_baja (id, centro_id, residente_id, avisado_por_cuenta_id, avisado_en)
            VALUES (@id, @center, @resident, @account, @notifiedAt)
            """, new { id, center = s.Admin.CenterId.Value, resident = s.Resident.Value, account = s.Admin.AccountId.Value, notifiedAt });
        return id;
    }

    [Fact]
    public async Task Enfermeria_CierraPorBajaConMotivo_SinValoracion_YDespuesAdministracionDaLaBaja()
    {
        var s = await SeedAsync();
        Assert.Empty(await ListAsync(s.Nurse));

        Assert.True((await NotifyAsync(s)).Ok);
        var item = Assert.Single(await ListAsync(s.Nurse));
        Assert.Equal((s.Resident, 1, false), (item.ResidentId, item.OpenEvents, item.ResidentSuspended));
        // Medicina no lleva un evento propio de Enfermería sin escalar: no le sale.
        Assert.Empty(await ListAsync(s.Doctor));
        var waiting = (await Build(s.Nurse.ExternalSubject).FindAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident)).Value!;
        var episode = Assert.Single(waiting.Episodes);
        Assert.Equal((s.EventId, ClinicalEventStatus.Pendiente, false), (episode.EventId, episode.Status, episode.HasReferral));

        var operationId = Guid.NewGuid();
        var closed = await CloseAsync(s.Nurse, s.EventId, 1, "  " + Reason + "  ", operationId);
        var resent = await CloseAsync(s.Nurse, s.EventId, 1, "  " + Reason + "  ", operationId);

        Assert.True(closed.Ok, closed.Error?.Message);
        Assert.Equal(closed.Value, resent.Value);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var row = await connection.QuerySingleAsync<(string State, string Closure, string Communication, Guid ClosedBy)>(
            "SELECT estado_codigo, cierre_sistema_codigo, comunicacion_familiar_codigo, cerrado_por_cuenta_id FROM dbo.eventos_asistenciales WHERE id = @id",
            new { id = s.EventId });
        Assert.Equal(("CERRADO", "POR_BAJA", "NO_COMUNICAR", s.Nurse.AccountId.Value), row);
        var closure = await connection.QuerySingleAsync<(string Reason, string Profile, Guid ClosedBy)>(
            "SELECT motivo, perfil_codigo, cerrado_por_cuenta_id FROM dbo.cierres_por_baja WHERE evento_id = @id", new { id = s.EventId });
        Assert.Equal((Reason, "ENFERMERIA", s.Nurse.AccountId.Value), closure);
        // Una sola fila de auditoría del cierre, sin el motivo; el motivo no está en ninguna.
        Assert.Equal(1, await CountAuditAsync(s.EventId, "CLINICAL_EVENT_CLOSE_DISCHARGE"));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @resident AND justificacion LIKE N'%sin novedades%'",
            new { resident = s.Resident.Value }));

        // El detalle lo enseña cerrado por baja, con el motivo y quién lo cerró; y ya no sale en el Inicio.
        var detail = (await new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory).FindAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId))!;
        Assert.Equal((Reason, SystemProfile.Enfermeria, true), (detail.Closure!.DischargeReason, detail.Closure.ClosedByProfile, detail.Closure.ClosedForDischarge));
        Assert.Empty(await ListAsync(s.Nurse));

        // Administración ya puede dar la baja, y la baja termina el aviso.
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);
        Assert.Equal(0, (await statuses.PreviewDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value!.OpenEvents);
        var discharged = await statuses.DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.avisos_baja a JOIN dbo.bajas_residente b ON b.id = a.terminado_por_baja_id WHERE a.residente_id = @resident",
            new { resident = s.Resident.Value }));
    }

    [Fact]
    public async Task ConComunicacionALaFamilia_LaPreparaComoEnUnCierreNormal()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);

        var closed = await CloseAsync(s.Nurse, s.EventId, 1, decision: FamilyCommunicationDecision.Preparar, type: FamilyCommunicationType.Ordinaria,
            text: "Ha estado tranquila estos días.");

        Assert.True(closed.Ok, closed.Error?.Message);
        Assert.Equal("Ha estado tranquila estos días.", await ScalarAsync<string>(
            "SELECT texto FROM dbo.comunicaciones_familiares WHERE evento_id = @id", new { id = s.EventId }));
        Assert.Equal(1, await CountAuditAsync(s.EventId, "CLINICAL_EVENT_CLOSE_DISCHARGE"));
    }

    [Fact]
    public async Task SinMotivoOConMasDe300_SeRechaza_SinCerrarNada_Y300ExactosSiCierra()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);

        var results = new[]
        {
            await CloseAsync(s.Nurse, s.EventId, 1, null),
            await CloseAsync(s.Nurse, s.EventId, 1, "   "),
            await CloseAsync(s.Nurse, s.EventId, 1, new string('x', DischargeNotice.MaxClosureReasonLength + 1)),
        };

        Assert.All(results, r => Assert.Equal(ApplicationResultRunner.DischargeClosureInvalidMessage, r.Error!.Message));
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_por_baja WHERE evento_id = @id", new { id = s.EventId }));
        Assert.True((await CloseAsync(s.Nurse, s.EventId, 1, new string('x', DischargeNotice.MaxClosureReasonLength))).Ok);
    }

    /// <summary>Cada uno los suyos (Orlando): un escalado sin coger lo cierra Medicina, no Enfermería.</summary>
    [Fact]
    public async Task UnEscaladoSinCoger_LoCierraMedicina_YEnfermeriaNo()
    {
        var s = await SeedAsync();
        var revision = await StartAndSaveAsync(s.Nurse, s.EventId);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, revision))).Ok);
        Assert.True((await NotifyAsync(s)).Ok);
        revision = await RevisionAsync(s.EventId);

        Assert.Empty(await ListAsync(s.Nurse));
        Assert.Equal(1, Assert.Single(await ListAsync(s.Doctor)).OpenEvents);
        var byNurse = await CloseAsync(s.Nurse, s.EventId, revision);
        Assert.Equal(ApplicationResultRunner.DischargeClosureNotApplicableMessage, byNurse.Error!.Message);
        Assert.Equal("ESCALADO_MEDICINA", await StateAsync(s.EventId));

        var byDoctor = await CloseAsync(s.Doctor, s.EventId, revision);

        Assert.True(byDoctor.Ok, byDoctor.Error?.Message);
        Assert.Equal("MEDICINA", await ScalarAsync<string>("SELECT perfil_codigo FROM dbo.cierres_por_baja WHERE evento_id = @id", new { id = s.EventId }));
        Assert.Equal("CERRADO", await StateAsync(s.EventId));
    }

    /// <summary>Con indicaciones sin cumplir cierra igual (Orlando): las indicaciones se quedan dentro del episodio y salen de las listas.</summary>
    [Fact]
    public async Task ConIndicacionesSinCumplir_CierraIgual_YLasIndicacionesSalenDeLasListas()
    {
        var s = await SeedAsync();
        var revision = await StartAndSaveAsync(s.Nurse, s.EventId);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, revision))).Ok);
        var saved = await StartAndSaveMedicalAsync(s.Doctor, s.EventId);
        Assert.True((await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, saved))).Ok);
        Assert.True((await NotifyAsync(s)).Ok);
        Assert.Contains((await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!, i => i.EventId == s.EventId);

        var closed = await CloseAsync(s.Nurse, s.EventId, await RevisionAsync(s.EventId));

        Assert.True(closed.Ok, closed.Error?.Message);
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @id AND estado_codigo = 'PENDIENTE_LECTURA'", new { id = s.EventId }));
        Assert.DoesNotContain((await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!, i => i.EventId == s.EventId);
        Assert.DoesNotContain((await BuildMedicina(s.Doctor.ExternalSubject).ListMedicalIndicationsAsync(
            new ListMedicalIndicationsCommand(s.Doctor.ProfileScopeId, s.Doctor.CenterId))).Value!, i => i.EventId == s.EventId);
    }

    [Fact]
    public async Task SinAviso_ConElAvisoRetirado_OCaducado_NoSeCierraPorBaja()
    {
        var s = await SeedAsync();
        Assert.Equal(ApplicationResultRunner.DischargeNoticeGoneMessage, (await CloseAsync(s.Nurse, s.EventId, 1)).Error!.Message);

        Assert.True((await NotifyAsync(s)).Ok);
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);
        var notice = (await statuses.PreviewDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value!.Notice!;
        Assert.True((await statuses.WithdrawDischargeNoticeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, notice.Id)).Ok);
        Assert.Empty(await ListAsync(s.Nurse));
        Assert.Equal(ApplicationResultRunner.DischargeNoticeGoneMessage, (await CloseAsync(s.Nurse, s.EventId, 1)).Error!.Message);
        Assert.Equal(1, await CountAuditAsync(s.Resident.Value, "DISCHARGE_NOTICE_WITHDRAW"));

        // Un aviso de hace 31 días ya no sale ni deja cerrar; volver a avisar retira el caducado y da uno nuevo.
        await InsertNoticeAsync(s, DateTime.UtcNow.AddDays(-31));
        Assert.Empty(await ListAsync(s.Nurse));
        Assert.Equal(ApplicationResultRunner.DischargeNoticeGoneMessage, (await CloseAsync(s.Nurse, s.EventId, 1)).Error!.Message);
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
        Assert.True((await NotifyAsync(s)).Ok);
        Assert.Single(await ListAsync(s.Nurse));
        Assert.Equal(2, await CountAuditAsync(s.Resident.Value, "DISCHARGE_NOTICE_WITHDRAW"));
        Assert.True((await CloseAsync(s.Nurse, s.EventId, 1)).Ok);
    }

    [Fact]
    public async Task ElAviso_NoSeDaSinEpisodiosAbiertosNiConElResidenteSuspendido_YRepetirloNoDuplica()
    {
        var s = await SeedAsync();
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);

        var operationId = Guid.NewGuid();
        Assert.True((await NotifyAsync(s, operationId)).Ok);
        Assert.True((await NotifyAsync(s, operationId)).Ok);
        Assert.True((await NotifyAsync(s)).Ok);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.avisos_baja WHERE residente_id = @id", new { id = s.Resident.Value }));
        Assert.Equal(1, await CountAuditAsync(s.Resident.Value, "DISCHARGE_NOTICE"));

        // Suspendido: la suspensión cierra el episodio (script 0142), que sale de la lista; cerrarlo con la pantalla de antes dice que está suspendido, y no
        // se vuelve a avisar.
        var other = await SeedAsync();
        Assert.True((await NotifyAsync(other)).Ok);
        var otherStatuses = EstadoResidenteTests.Build(other.Admin.ExternalSubject);
        Assert.Equal(1, (await otherStatuses.SuspendAsync(new SuspendResidentCommand(
            other.Admin.ProfileScopeId, other.Admin.CenterId, other.Resident, Guid.NewGuid(), "Hospital de referencia."))).Value);
        Assert.Empty(await ListAsync(other.Nurse));
        Assert.Equal("CERRADO", await StateAsync(other.EventId));
        var closed = await CloseAsync(other.Nurse, other.EventId, 1);
        Assert.Equal(ApplicationResultRunner.ResidentSuspendedMessage, closed.Error!.Message);
        var notice = (await otherStatuses.PreviewDischargeAsync(other.Admin.ProfileScopeId, other.Admin.CenterId, other.Resident)).Value!.Notice!;
        Assert.True((await otherStatuses.WithdrawDischargeNoticeAsync(other.Admin.ProfileScopeId, other.Admin.CenterId, other.Resident, notice.Id)).Ok);
        Assert.Equal(ApplicationResultRunner.DischargeNoticeNotApplicableMessage, (await NotifyAsync(other)).Error!.Message);

        // Sin episodios abiertos no hay nada que avisar.
        Assert.True((await CloseAsync(s.Nurse, s.EventId, 1)).Ok);
        var notice2 = (await statuses.PreviewDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value!.Notice!;
        Assert.True((await statuses.WithdrawDischargeNoticeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, notice2.Id)).Ok);
        Assert.Equal(ApplicationResultRunner.DischargeNoticeNotApplicableMessage, (await NotifyAsync(s)).Error!.Message);
    }

    [Fact]
    public async Task OtroCentro_NiLoVeNiLoCierra_YAuxiliarOAdministracionTampoco()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);
        var otherNurse = await SeedFixture.CreateProfileAsync(SystemProfile.Enfermeria);

        Assert.Empty(await ListAsync(otherNurse));
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await CloseAsync(otherNurse, s.EventId, 1)).Error!.Code);
        var crossScope = await Build(otherNurse.ExternalSubject).CloseAsync(new CloseForDischargeCommand(
            s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, 1, Guid.NewGuid(), Reason, FamilyCommunicationDecision.NoComunicar, null, null));
        Assert.Equal(ApplicationFailureCode.AccessDenied, crossScope.Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await CloseAsync(s.Admin, s.EventId, 1)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Build(s.Admin.ExternalSubject).ListAsync(s.Admin.ProfileScopeId, s.Admin.CenterId)).Error!.Code);
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
    }

    /// <summary>El aviso es del residente, pero cada perfil solo ve y cierra lo de sus unidades y, si su ámbito se limita a unos residentes, lo de esos.</summary>
    [Fact]
    public async Task OtraUnidadDelMismoCentro_OUnAmbitoLimitadoAOtroResidente_NiLoVeNiLoCierra()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);
        var otherUnit = Guid.NewGuid();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
                SELECT @id, centro_id, @code, @code, 'ACTIVE', SYSUTCDATETIME(), tipo_de_servicio FROM dbo.unidades WHERE id = @unit
                """, new { id = otherUnit, code = $"TEST-UNIT-{Guid.NewGuid().ToString("N")[..12]}", unit = s.Nurse.UnitId.Value });
        }
        var otherUnitNurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, UnitId.From(otherUnit));
        var restrictedNurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, s.Nurse.UnitId);
        var anotherResident = await new SqlResidentRepository(TestDatabase.ConnectionFactory).CreateWithInitialLocationAsync(new CreateResidentInput(
            s.Admin.AccountId, SystemProfile.Administracion, s.Admin.CenterId, s.Admin.UnitId, "Residente Otro Baja", new DateOnly(1944, 4, 4),
            DocumentedSexCode.Hombre, null, null, null, null, null, Guid.NewGuid()));
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scope, @center, @resident, SYSUTCDATETIME(), @account)
                """, new { scope = restrictedNurse.ProfileScopeId, center = s.Admin.CenterId.Value, resident = anotherResident.ResidentId.Value, account = s.Admin.AccountId.Value });
        }

        foreach (var outsider in new[] { otherUnitNurse, restrictedNurse })
        {
            Assert.Empty(await ListAsync(outsider));
            Assert.Null((await Build(outsider.ExternalSubject).FindAsync(outsider.ProfileScopeId, outsider.CenterId, s.Resident)).Value);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await CloseAsync(outsider, s.EventId, 1)).Error!.Code);
        }
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
        Assert.Single(await ListAsync(s.Nurse));
    }

    /// <summary>Dos pestañas: en una se vuelve a avisar sobre el aviso caducado y en la otra se pulsa «Retirar el aviso» del antiguo. No vale como retirada,
    /// porque el nuevo sigue vivo; retirar dos veces el mismo (un doble clic) sí, sin hacer nada la segunda.</summary>
    [Fact]
    public async Task RetirarUnAvisoAntiguo_ConOtroVivo_EsUnConflicto_YRetirarDosVecesElMismoNoHaceNada()
    {
        var s = await SeedAsync();
        var old = await InsertNoticeAsync(s, DateTime.UtcNow.AddDays(-31));
        Assert.True((await NotifyAsync(s)).Ok);
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);

        var stale = await statuses.WithdrawDischargeNoticeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, old);

        Assert.Equal(ApplicationFailureCode.Conflict, stale.Error!.Code);
        Assert.Single(await ListAsync(s.Nurse));
        var live = (await statuses.PreviewDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value!.Notice!;
        Assert.NotEqual(old, live.Id);
        Assert.True((await statuses.WithdrawDischargeNoticeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, live.Id)).Ok);
        Assert.True((await statuses.WithdrawDischargeNoticeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, live.Id)).Ok);
        Assert.Empty(await ListAsync(s.Nurse));
        Assert.Equal(2, await CountAuditAsync(s.Resident.Value, "DISCHARGE_NOTICE_WITHDRAW"));
    }

    /// <summary>El aviso dura 30 días exactos, igual en la lista, en el cierre de la aplicación y en el disparador de la base de datos.</summary>
    [Fact]
    public async Task ElAviso_SirveHastaLos30Dias_YNiUnMinutoMas()
    {
        var live = await SeedAsync();
        await InsertNoticeAsync(live, DateTime.UtcNow.AddDays(-DischargeNotice.ExpiryDays).AddMinutes(2));
        var expired = await SeedAsync();
        await InsertNoticeAsync(expired, DateTime.UtcNow.AddDays(-DischargeNotice.ExpiryDays).AddMinutes(-2));

        Assert.Empty(await ListAsync(expired.Nurse));
        Assert.Equal(ApplicationResultRunner.DischargeNoticeGoneMessage, (await CloseAsync(expired.Nurse, expired.EventId, 1)).Error!.Message);
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(expired, withRowInSameTransaction: true)).Message);
        Assert.Equal("PENDIENTE", await StateAsync(expired.EventId));
        Assert.Single(await ListAsync(live.Nurse));
        Assert.True((await CloseAsync(live.Nurse, live.EventId, 1)).Ok);
    }

    /// <summary>La baja por fallecimiento cierra sola los episodios (script 0042) y termina también el aviso, aunque Administración hubiera avisado antes.</summary>
    [Fact]
    public async Task LaBajaPorFallecimiento_ConUnAvisoVivo_CierraLosEpisodiosYTerminaElAviso()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);

        var discharged = await EstadoResidenteTests.Build(s.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));

        Assert.True(discharged.Ok, discharged.Error?.Message);
        Assert.Equal("FALLECIMIENTO", await ScalarAsync<string>("SELECT cierre_sistema_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = s.EventId }));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.avisos_baja WHERE residente_id = @id AND retirado_en IS NULL AND terminado_por_baja_id IS NULL", new { id = s.Resident.Value }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_por_baja WHERE evento_id = @id", new { id = s.EventId }));
        Assert.Empty(await ListAsync(s.Nurse));
    }

    /// <summary>Mientras dure el aviso, también se cierra por baja un episodio registrado después, aunque sea Prioritario: lo decide quien cierra, viendo el
    /// cambio (Orlando, 2026-12-20, tras la revisión de calidad).</summary>
    [Fact]
    public async Task UnEpisodioRegistradoDespuesDelAviso_AunqueSeaPrioritario_TambienSeCierraPorBaja()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);

        var registered = await BuildService(s.Nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident, "Caída en el pasillo (prueba de cierre por baja).", DailyChangeClassification.Prioritario,
            null, Guid.NewGuid()));

        Assert.True(registered.Ok, registered.Error?.Message);
        Assert.Equal(2, Assert.Single(await ListAsync(s.Nurse)).OpenEvents);
        Assert.True((await CloseAsync(s.Nurse, registered.Value!.EventId, 1)).Ok);
        Assert.Equal("CERRADO", await StateAsync(registered.Value.EventId));
    }

    [Fact]
    public async Task UnaDerivacionAUrgencias_NoSeCierraPorBaja_NiEnLaAplicacionNiEnLaBaseDeDatos()
    {
        var s = await SeedAsync();
        var service = BuildService(s.Nurse.ExternalSubject);
        var revision = (await service.ActivateUrgentProtocolAsync(ActivateCommand(s.Nurse, s.EventId, await StartAndSaveAsync(s.Nurse, s.EventId)))).Value;
        revision = (await service.SignReferralReportAsync(SignCommand(s.Nurse, s.EventId, revision, Guid.NewGuid()))).Value;
        Assert.True((await NotifyAsync(s)).Ok);
        Assert.True(Assert.Single((await Build(s.Nurse.ExternalSubject).FindAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident)).Value!.Episodes).HasReferral);

        var closed = await CloseAsync(s.Nurse, s.EventId, revision);

        Assert.Equal(ApplicationResultRunner.DischargeClosureNotApplicableMessage, closed.Error!.Message);
        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s.EventId));

        // Saltándose la aplicación, con su fila en la misma transacción, tampoco.
        var error = await CloseInDatabaseAsync(s, withRowInSameTransaction: true);
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", error.Message);
    }

    [Fact]
    public async Task LaBaseDeDatos_SoloAdmiteElCierrePorBajaConSuFilaEnLaMismaTransaccion_YUnAvisoVivoSinCaducar()
    {
        var s = await SeedAsync();
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(s, withRowInSameTransaction: false)).Message);

        // Con un aviso caducado, ni con la fila en la misma transacción.
        await InsertNoticeAsync(s, DateTime.UtcNow.AddDays(-31));
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(s, withRowInSameTransaction: true)).Message);
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));

        // La fila del cierre no se cambia ni se borra.
        var other = await SeedAsync();
        Assert.True((await NotifyAsync(other)).Ok);
        Assert.True((await CloseAsync(other.Nurse, other.EventId, 1)).Ok);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var update = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.cierres_por_baja SET motivo = N'Otro' WHERE evento_id = @id", new { id = other.EventId }));
        var delete = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "DELETE FROM dbo.cierres_por_baja WHERE evento_id = @id", new { id = other.EventId }));
        Assert.Contains("DISCHARGE_CLOSURE_IMMUTABLE", update.Message);
        Assert.Contains("DISCHARGE_CLOSURE_IMMUTABLE", delete.Message);
    }

    [Fact]
    public async Task ElAviso_SoloSeRetiraOSeTerminaUnaVez_NoSeBorra_YSoloHayUnoVivo()
    {
        var s = await SeedAsync();
        Assert.True((await NotifyAsync(s)).Ok);
        var id = await ScalarAsync<Guid>("SELECT id FROM dbo.avisos_baja WHERE residente_id = @id", new { id = s.Resident.Value });
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var parameters = new { id, account = s.Admin.AccountId.Value, resident = s.Resident.Value };

        var second = await Assert.ThrowsAsync<SqlException>(() => InsertNoticeAsync(s, DateTime.UtcNow));
        Assert.Contains("UX_avb_vivo", second.Message);
        var delete = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync("DELETE FROM dbo.avisos_baja WHERE id = @id", parameters));
        var moved = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.avisos_baja SET avisado_en = DATEADD(DAY, 1, avisado_en) WHERE id = @id", parameters));
        // Terminarlo sin una baja de esta transacción, tampoco.
        var baja = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.avisos_baja SET terminado_por_baja_id = (SELECT TOP (1) id FROM dbo.bajas_residente) WHERE id = @id", parameters));
        Assert.All(new[] { delete, moved, baja }, e => Assert.Contains("DISCHARGE_NOTICE_IMMUTABLE", e.Message));

        await connection.ExecuteAsync(
            "UPDATE dbo.avisos_baja SET retirado_por_cuenta_id = @account, retirado_en = SYSUTCDATETIME() WHERE id = @id", parameters);
        var again = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
            "UPDATE dbo.avisos_baja SET retirado_en = SYSUTCDATETIME() WHERE id = @id", parameters));
        Assert.Contains("DISCHARGE_NOTICE_IMMUTABLE", again.Message);
    }

    /// <summary>dpo-residapp (2026-12-20), condición 1: el aviso no tiene ninguna columna de texto, para que el motivo de la baja no pueda entrar por ahí.
    /// Si un día hace falta una, se consulta antes al DPO.</summary>
    [Fact]
    public async Task ElAviso_NoTieneNingunaColumnaDeTexto()
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();

        var text = await connection.QueryAsync<string>("""
            SELECT c.name FROM sys.columns c JOIN sys.types t ON t.user_type_id = c.user_type_id
             WHERE c.object_id = OBJECT_ID('dbo.avisos_baja') AND t.name IN ('char', 'nchar', 'varchar', 'nvarchar', 'text', 'ntext', 'xml', 'sql_variant')
            """);

        Assert.NotEqual(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM sys.columns WHERE object_id = OBJECT_ID('dbo.avisos_baja')"));
        Assert.Empty(text);
    }

    /// <summary>Intenta cerrar «por baja» directamente en la base de datos; withRowInSameTransaction guarda antes la fila del cierre en la misma transacción.
    /// Devuelve el error, que tiene que haber.</summary>
    private static async Task<SqlException> CloseInDatabaseAsync(Setup s, bool withRowInSameTransaction)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        var parameters = new { id = s.EventId, account = s.Nurse.AccountId.Value };
        if (withRowInSameTransaction)
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cierres_por_baja (evento_id, centro_id, residente_id, aviso_baja_id, motivo, perfil_codigo, cerrado_por_cuenta_id, cerrado_en)
                SELECT ea.id, ea.centro_id, ea.residente_id, a.id, N'Motivo', 'ENFERMERIA', @account, SYSUTCDATETIME()
                  FROM dbo.eventos_asistenciales ea
                  JOIN dbo.avisos_baja a ON a.residente_id = ea.residente_id AND a.retirado_en IS NULL AND a.terminado_por_baja_id IS NULL
                 WHERE ea.id = @id
                """, parameters, transaction);
        }
        var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync("""
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @account, cerrado_en = SYSUTCDATETIME(),
                   comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'POR_BAJA'
             WHERE id = @id
            """, parameters, transaction));
        transaction.Rollback();
        return error;
    }
}

file sealed class FixedBajaSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
