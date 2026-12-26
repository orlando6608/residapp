using Dapper;
using Microsoft.Data.SqlClient;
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
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;
using static ResidApp.IntegrationTests.MedicinaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>Cierre de los episodios al suspender por un ingreso hospitalario (CJ, 2026-12-19, 2.1; Orlando, 2026-12-20 y 2026-12-22; script 0142; dpo-residapp,
/// 2026-12-22): la suspensión cierra sola los episodios abiertos del residente, sin valoración y sin comunicado a la familia, con una fila de auditoría por
/// episodio; la base de datos solo admite ese cierre dentro de la transacción que suspende; y Enfermería y Medicina lo ven en su Inicio durante 7 días al
/// suspender y otros 7 al reanudar. Cada prueba crea su centro.</summary>
public class CierreAlSuspenderTests
{
    private sealed record Setup(SeededProfile Admin, SeededProfile Nurse, SeededProfile Doctor, ResidentId Resident, Guid EventId);

    /// <summary>Un residente con un evento propio de Enfermería, todavía pendiente, y Administración, Enfermería y Medicina en su unidad.</summary>
    private static async Task<Setup> SeedAsync()
    {
        var (nurse, _, eventId) = await SeedOwnEventAsync();
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, nurse.CenterId, nurse.UnitId);
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var resident = ResidentId.From(await ScalarAsync<Guid>("SELECT residente_id FROM dbo.eventos_asistenciales WHERE id = @id", new { id = eventId }));
        return new Setup(admin, nurse, doctor, resident, eventId);
    }

    private static async Task<Guid> RegisterEventAsync(Setup s, ResidentId? resident = null) =>
        (await BuildService(s.Nurse.ExternalSubject).RegisterClinicalEventAsync(new RegisterClinicalEventCommand(
            s.Nurse.ProfileScopeId, s.Nurse.CenterId, resident ?? s.Resident, "Otro episodio (cierre al suspender).", DailyChangeClassification.Ordinario,
            null, Guid.NewGuid()))).Value!.EventId;

    private static Task<ApplicationResult<int>> SuspendAsync(Setup s, Guid? operationId = null) =>
        EstadoResidenteTests.Build(s.Admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, operationId ?? Guid.NewGuid(), "Hospital de referencia."));

    private static Task<ApplicationResult<int>> ResumeAsync(Setup s) =>
        EstadoResidenteTests.Build(s.Admin.ExternalSubject).ResumeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident);

    private static Task<ApplicationResult<IReadOnlyList<SuspensionClosureNotice>>> NoticesAsync(SeededProfile who, DateTimeOffset? now = null) =>
        new ListSuspensionClosures(new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory),
                new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory), new FixedSuspensionSessionIdentityProvider(who.ExternalSubject))
            .ExecuteAsync(who.ProfileScopeId, who.CenterId, now ?? DateTimeOffset.UtcNow);

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    private static Task<string> StateAsync(Guid eventId) => ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

    [Fact]
    public async Task Suspender_CierraLosEpisodiosAbiertos_SinValoracionNiComunicado_ConUnaFilaDeAuditoriaPorEpisodio()
    {
        var s = await SeedAsync();
        var assessed = await RegisterEventAsync(s);
        await StartAndSaveAsync(s.Nurse, assessed);
        var other = await AdministracionResidentesTests.CreateResidentAsync(s.Admin, "Otro residente de la unidad");
        var otherEvent = await RegisterEventAsync(s, other);
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);
        Assert.Equal(new SuspensionPreview(2, false), (await statuses.PreviewSuspendAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value);

        var operationId = Guid.NewGuid();
        var suspended = await SuspendAsync(s, operationId);
        var resent = await SuspendAsync(s, operationId);

        Assert.True(suspended.Ok, suspended.Error?.Message);
        Assert.Equal(2, suspended.Value);
        // Reenviar la misma operación no suspende otra vez y dice lo mismo.
        Assert.True(resent.Ok, resent.Error?.Message);
        Assert.Equal(2, resent.Value);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var suspension = await connection.QuerySingleAsync<(DateTime StartedAt, Guid StartedBy)>(
            "SELECT iniciada_en, iniciada_por_cuenta_id FROM dbo.suspensiones_residente WHERE residente_id = @id", new { id = s.Resident.Value });
        foreach (var eventId in new[] { s.EventId, assessed })
        {
            var row = await connection.QuerySingleAsync<(string State, string Closure, string Communication, Guid ClosedBy, DateTime ClosedAt)>(
                "SELECT estado_codigo, cierre_sistema_codigo, comunicacion_familiar_codigo, cerrado_por_cuenta_id, cerrado_en FROM dbo.eventos_asistenciales WHERE id = @id",
                new { id = eventId });
            Assert.Equal(("CERRADO", "SUSPENSION", "NO_COMUNICAR", s.Admin.AccountId.Value, suspension.StartedAt), row);
            Assert.Equal(1, await CountAuditAsync(eventId, "CLINICAL_EVENT_CLOSE_SUSPENSION"));
            // Con la cuenta y el perfil de quien suspendió, la unidad del episodio, el residente y la hora de la suspensión (dpo-residapp, 2026-12-22).
            Assert.Equal((s.Admin.AccountId.Value, "ADMINISTRACION", s.Nurse.UnitId.Value, s.Resident.Value, "CLINICAL_EVENT", suspension.StartedAt),
                await connection.QuerySingleAsync<(Guid, string, Guid, Guid, string, DateTime)>("""
                    SELECT cuenta_id, perfil_activo, unidad_id, residente_id, tipo_recurso, ocurrido_en FROM dbo.eventos_auditoria WITH (NOLOCK)
                     WHERE recurso_id = @id AND accion_codigo = 'CLINICAL_EVENT_CLOSE_SUSPENSION'
                    """, new { id = eventId }));
        }
        Assert.Equal(s.Admin.AccountId.Value, suspension.StartedBy);
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'RESIDENT_SUSPEND'", new { id = s.Resident.Value }));
        // Ni comunicado a la familia ni texto en la auditoría.
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.comunicaciones_familiares WHERE evento_id IN (@a, @b)", new { a = s.EventId, b = assessed }));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE accion_codigo = 'CLINICAL_EVENT_CLOSE_SUSPENSION' AND recurso_id IN (@a, @b) AND justificacion IS NOT NULL",
            new { a = s.EventId, b = assessed }));
        // La valoración a medias se queda como estaba; el episodio del otro residente sigue abierto.
        Assert.NotNull(await connection.ExecuteScalarAsync<DateTime?>(
            "SELECT valoracion_iniciada_en FROM dbo.eventos_asistenciales WHERE id = @id", new { id = assessed }));
        Assert.NotEqual("CERRADO", await StateAsync(otherEvent));

        // El detalle lo enseña cerrado por el sistema al suspender, y no por quien lo mira.
        var detail = (await new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory).FindAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId))!;
        Assert.Equal(((SystemClosureReason?)SystemClosureReason.Suspension, (SystemProfile?)null, FamilyCommunicationDecision.NoComunicar),
            (detail.Closure!.ClosedBySystem, detail.Closure.ClosedByProfile, detail.Closure.Decision));

        // Al reanudar se dice cuántos cerró esta suspensión, y siguen cerrados.
        var resumed = await ResumeAsync(s);
        Assert.True(resumed.Ok, resumed.Error?.Message);
        Assert.Equal(2, resumed.Value);
        Assert.Equal("CERRADO", await StateAsync(s.EventId));
    }

    [Fact]
    public async Task SinEpisodiosAbiertos_SuspendeComoAntes_YNoCierraNada()
    {
        var s = await SeedAsync();
        var closed = await RegisterEventAsync(s);
        var revision = await StartAndSaveAsync(s.Nurse, closed);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).CloseClinicalEventAsync(CloseCommand(s.Nurse, closed, revision, Guid.NewGuid()))).Ok);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).CloseClinicalEventAsync(
            CloseCommand(s.Nurse, s.EventId, await StartAndSaveAsync(s.Nurse, s.EventId), Guid.NewGuid()))).Ok);

        var suspended = await SuspendAsync(s);

        Assert.True(suspended.Ok, suspended.Error?.Message);
        Assert.Equal(0, suspended.Value);
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @id AND cierre_sistema_codigo IS NOT NULL", new { id = s.Resident.Value }));
        Assert.Equal(0, (await ResumeAsync(s)).Value);
        Assert.Empty((await NoticesAsync(s.Nurse)).Value!);
    }

    [Fact]
    public async Task ConIndicacionesSinCumplir_LaSuspensionLasDejaComoEstaban_YSalenDeLasListas()
    {
        var s = await SeedAsync();
        var revision = await StartAndSaveAsync(s.Nurse, s.EventId);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, revision))).Ok);
        var saved = await StartAndSaveMedicalAsync(s.Doctor, s.EventId);
        Assert.True((await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, saved))).Ok);
        Assert.Contains((await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!, i => i.EventId == s.EventId);

        Assert.Equal(1, (await SuspendAsync(s)).Value);

        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @id AND estado_codigo = 'PENDIENTE_LECTURA'", new { id = s.EventId }));
        Assert.DoesNotContain((await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!, i => i.EventId == s.EventId);
        Assert.DoesNotContain((await BuildMedicina(s.Doctor.ExternalSubject).ListMedicalIndicationsAsync(
            new ListMedicalIndicationsCommand(s.Doctor.ProfileScopeId, s.Doctor.CenterId))).Value!, i => i.EventId == s.EventId);
        // Al reanudar tampoco vuelven: el episodio sigue cerrado.
        Assert.True((await ResumeAsync(s)).Ok);
        Assert.DoesNotContain((await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!, i => i.EventId == s.EventId);
    }

    /// <summary>CJ, 2026-12-26 (1.3): con una lista abierta desde antes de suspender, lo que quedó sin cumplir ya no se puede anotar al volver, y se dice por qué.
    /// Tras un fallecimiento sí se guarda (CJ, 2026-12-19; IndicacionesDeFallecidosTests).</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnaIndicacionDeUnEpisodioQueCerroLaSuspension_NoSePuedeAnotarAlVolver_YDicePorQue(bool readBefore)
    {
        var s = await SeedAsync();
        var nursing = BuildService(s.Nurse.ExternalSubject);
        async Task<Guid> IndicateAsync(Guid eventId)
        {
            Assert.True((await nursing.EscalateClinicalEventAsync(EscalateCommand(s.Nurse, eventId, await StartAndSaveAsync(s.Nurse, eventId)))).Ok);
            var saved = await StartAndSaveMedicalAsync(s.Doctor, eventId);
            Assert.True((await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, eventId, saved))).Ok);
            return await ScalarAsync<Guid>("SELECT id FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId });
        }
        Task<ApplicationResult<int>> RecordAsync(Guid eventId, Guid id, int revision, bool? done, string? incident = null) =>
            nursing.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, eventId, id, revision, done, incident));
        var indication = await IndicateAsync(s.EventId);
        if (readBefore)
        {
            Assert.True((await RecordAsync(s.EventId, indication, 1, null)).Ok);
        }
        var (revision, state) = readBefore ? (2, "LEIDA") : (1, "PENDIENTE_LECTURA");
        Task<ApplicationResult<int>[]> TryAsync() => readBefore
            ? Task.WhenAll(RecordAsync(s.EventId, indication, revision, true), RecordAsync(s.EventId, indication, revision, false, "No estaba en el centro."))
            : Task.WhenAll(RecordAsync(s.EventId, indication, revision, null));
        Assert.Equal(1, (await SuspendAsync(s)).Value);

        // Mientras dura la suspensión, el motivo es la suspensión, como antes.
        Assert.All(await TryAsync(), r => Assert.Equal(ApplicationResultRunner.ResidentSuspendedMessage, r.Error?.Message));

        Assert.True((await ResumeAsync(s)).Ok);
        Assert.All(await TryAsync(), r => Assert.Equal(
            (ApplicationFailureCode.Conflict, ApplicationResultRunner.IndicationClosedAtSuspensionMessage), (r.Error?.Code, r.Error?.Message)));
        Assert.Equal((state, revision), await ReadIndicationAsync(indication));
        Assert.Equal(readBefore ? 1 : 0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE recurso_id = @indication AND accion_codigo <> 'MEDICAL_INDICATION_ISSUE'", new { indication }));

        // En un episodio nuevo, registrado ya de vuelta, se anota como siempre.
        var newEvent = await RegisterEventAsync(s);
        var newIndication = await IndicateAsync(newEvent);
        Assert.True((await RecordAsync(newEvent, newIndication, 1, null)).Ok);
        Assert.True((await RecordAsync(newEvent, newIndication, 2, true)).Ok);
        Assert.Equal(("REALIZADA", 3), await ReadIndicationAsync(newIndication));
    }

    private static async Task<(string State, int Revision)> ReadIndicationAsync(Guid id)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<(string, int)>("SELECT estado_codigo, revision FROM dbo.indicaciones_medicas WHERE id = @id", new { id });
    }

    [Fact]
    public async Task UnComunicadoPreparadoAntesDeSuspender_NoCambia_YLaSuspensionNoCreaNinguno()
    {
        // dpo-residapp (2026-12-22): un comunicado ya preparado se publica a su hora y no puede llevar nada del cierre al suspender.
        var s = await SeedAsync();
        const string text = "Ha pasado unos días tranquilos (comunicado preparado antes de suspender).";
        var revision = await StartAndSaveAsync(s.Nurse, s.EventId);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).CloseClinicalEventAsync(CloseCommand(
            s.Nurse, s.EventId, revision, Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Ordinaria, text))).Ok);
        var open = await RegisterEventAsync(s);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        const string communications = """
            SELECT STRING_AGG(CONCAT(c.evento_id, '|', c.texto), ' ; ') FROM dbo.comunicaciones_familiares c
              JOIN dbo.eventos_asistenciales ea ON ea.id = c.evento_id WHERE ea.residente_id = @id
            """;
        var before = await connection.ExecuteScalarAsync<string>(communications, new { id = s.Resident.Value });
        Assert.Contains(text, before);

        Assert.Equal(1, (await SuspendAsync(s)).Value);

        Assert.Equal("CERRADO", await StateAsync(open));
        Assert.Equal(before, await connection.ExecuteScalarAsync<string>(communications, new { id = s.Resident.Value }));
    }

    [Fact]
    public async Task UnaDerivacionAUrgencias_NoLaCierraLaSuspension_NiSaltandoseLaAplicacion()
    {
        var s = await SeedAsync();
        var service = BuildService(s.Nurse.ExternalSubject);
        Assert.True((await service.ActivateUrgentProtocolAsync(ActivateCommand(s.Nurse, s.EventId, await StartAndSaveAsync(s.Nurse, s.EventId)))).Ok);
        await RegisterEventAsync(s);
        Assert.Equal(new SuspensionPreview(2, true), (await EstadoResidenteTests.Build(s.Admin.ExternalSubject).PreviewSuspendAsync(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident)).Value);

        var refused = await SuspendAsync(s);

        Assert.Equal(ApplicationResultRunner.SuspendUnfinishedReferralMessage, refused.Error!.Message);
        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s.EventId));
        Assert.Equal(0, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @id AND estado_codigo = 'CERRADO'", new { id = s.Resident.Value }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id", new { id = s.Resident.Value }));

        // Con la suspensión guardada en la misma transacción, la base tampoco lo deja.
        var error = await CloseInDatabaseAsync(s, CloseAttempt.Valid);
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", error!.Message);
        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s.EventId));
    }

    [Fact]
    public async Task GuardarEnUnEpisodioQueCerroLaSuspension_DiceQueElResidenteEstaSuspendido_YTrasReanudarQueElEpisodioHaCambiado()
    {
        // Con la pantalla abierta desde antes de suspender: el guardado ya no encuentra el episodio como estaba (está cerrado), pero el motivo es la suspensión.
        var s = await SeedAsync();
        var nursing = BuildService(s.Nurse.ExternalSubject);
        Task<int> RevisionAsync(Guid id) => ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @id", new { id });
        var assessed = await RegisterEventAsync(s);
        var assessedRevision = await StartAndSaveAsync(s.Nurse, assessed);
        var escalated = await RegisterEventAsync(s);
        Assert.True((await nursing.EscalateClinicalEventAsync(EscalateCommand(s.Nurse, escalated, await StartAndSaveAsync(s.Nurse, escalated)))).Ok);
        var pendingRevision = await RevisionAsync(s.EventId);
        var escalatedRevision = await RevisionAsync(escalated);
        Assert.Equal(3, (await SuspendAsync(s)).Value);

        var start = await nursing.StartNursingAssessmentAsync(
            new StartNursingAssessmentCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, pendingRevision));
        var activate = await nursing.ActivateUrgentProtocolAsync(ActivateCommand(s.Nurse, assessed, assessedRevision));
        var medical = await BuildMedicina(s.Doctor.ExternalSubject).StartMedicalAssessmentAsync(
            new StartMedicalAssessmentCommand(s.Doctor.ProfileScopeId, s.Doctor.CenterId, escalated, escalatedRevision));
        Assert.All(new[] { start.Error, activate.Error, medical.Error }, error => Assert.Equal(ApplicationResultRunner.ResidentSuspendedMessage, error?.Message));

        // Reanudado, el episodio sigue cerrado: ya no es la suspensión, sino que el episodio ha cambiado.
        Assert.True((await ResumeAsync(s)).Ok);
        var resumed = await nursing.StartNursingAssessmentAsync(
            new StartNursingAssessmentCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, pendingRevision));
        Assert.Equal(ApplicationFailureCode.Conflict, resumed.Error!.Code);
        Assert.NotEqual(ApplicationResultRunner.ResidentSuspendedMessage, resumed.Error.Message);
    }

    /// <summary>Lo mismo en cada paso de Enfermería y de Medicina que comprueba la revisión del episodio (ClinicalEventConflict): con el episodio en
    /// valoración, en seguimiento, en valoración médica y en seguimiento médico cuando se suspendió.</summary>
    [Fact]
    public async Task ConLaPantallaAbiertaAntesDeSuspender_CadaPasoDeEnfermeriaYDeMedicina_DiceQueElResidenteEstaSuspendido()
    {
        var s = await SeedAsync();
        var nursing = BuildService(s.Nurse.ExternalSubject);
        var medicine = BuildMedicina(s.Doctor.ExternalSubject);
        var assessed = await RegisterEventAsync(s);
        var assessedRevision = await StartAndSaveAsync(s.Nurse, assessed);
        var followed = await RegisterEventAsync(s);
        var followedRevision = (await nursing.StartFollowUpAsync(StartFollowUpCommand(s.Nurse, followed, await StartAndSaveAsync(s.Nurse, followed)))).Value;
        async Task<(Guid Id, int Revision)> MedicalAsync()
        {
            var id = await RegisterEventAsync(s);
            Assert.True((await nursing.EscalateClinicalEventAsync(EscalateCommand(s.Nurse, id, await StartAndSaveAsync(s.Nurse, id)))).Ok);
            return (id, await StartAndSaveMedicalAsync(s.Doctor, id));
        }
        var (medical, medicalRevision) = await MedicalAsync();
        var (medicalFollowed, savedRevision) = await MedicalAsync();
        StartMedicalFollowUpCommand MedicalFollowUp(Guid id, int revision) =>
            new(s.Doctor.ProfileScopeId, s.Doctor.CenterId, id, revision, null, "Tras la radiografía.", "Decidir antibiótico según la radiografía.");
        var medicalFollowedRevision = (await medicine.StartMedicalFollowUpAsync(MedicalFollowUp(medicalFollowed, savedRevision))).Value;
        Assert.Equal(5, (await SuspendAsync(s)).Value);

        var attempts = new (string Step, ApplicationResult<int> Result)[]
        {
            ("guardar la valoración", await nursing.SaveNursingAssessmentAsync(new SaveNursingAssessmentCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, assessed, assessedRevision, "Crepitantes en base derecha.", null, "Se incorpora a 45º.", null, null,
                37.8m, 130, 80, 92, 22, 93, RespiratorySupportCode.AireAmbiente, null, null, null, null, null))),
            ("escalar", await nursing.EscalateClinicalEventAsync(EscalateCommand(s.Nurse, assessed, assessedRevision))),
            ("iniciar un seguimiento", await nursing.StartFollowUpAsync(StartFollowUpCommand(s.Nurse, assessed, assessedRevision))),
            ("cerrar", await nursing.CloseClinicalEventAsync(CloseCommand(s.Nurse, assessed, assessedRevision, Guid.NewGuid()))),
            ("anotar en el seguimiento", await nursing.RecordFollowUpActionAsync(new RecordFollowUpActionCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, followed, followedRevision, FollowUpActionType.Actuacion, "Sin cambios."))),
            ("guardar la valoración médica", await medicine.SaveMedicalAssessmentAsync(SaveMedical(s.Doctor, medical, medicalRevision))),
            ("indicar", await medicine.RegisterMedicalIndicationAsync(Indication(s.Doctor, medical, medicalRevision))),
            ("iniciar un seguimiento médico", await medicine.StartMedicalFollowUpAsync(MedicalFollowUp(medical, medicalRevision))),
            ("cerrar desde Medicina", await medicine.CloseMedicalEventAsync(new CloseMedicalEventCommand(
                s.Doctor.ProfileScopeId, s.Doctor.CenterId, medical, medicalRevision, Guid.NewGuid(), FamilyCommunicationDecision.NoComunicar, null, null))),
            ("anotar en el seguimiento médico", await medicine.RecordMedicalFollowUpActionAsync(new RecordMedicalFollowUpActionCommand(
                s.Doctor.ProfileScopeId, s.Doctor.CenterId, medicalFollowed, medicalFollowedRevision, FollowUpActionType.Actuacion, "Sin cambios."))),
        };

        Assert.All(attempts, attempt => Assert.True(attempt.Result.Error?.Message == ApplicationResultRunner.ResidentSuspendedMessage,
            $"«{attempt.Step}»: {attempt.Result.Error?.Message ?? "se admitió"}"));
        Assert.Equal(5, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @id AND cierre_sistema_codigo = 'SUSPENSION'", new { id = s.Resident.Value }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task LaSuspension_BloqueaLosEpisodiosEnElMismoOrdenQueQuienLosEscribe_YNoSeCruzanNunca()
    {
        // Toda escritura de un episodio se queda primero su fila (PK_ea) y después sus índices, si cambia el estado. La suspensión, que además los cierra,
        // tiene que esperar a la fila sin haberse quedado antes IX_ea_residente: si no, cada una esperaría a la otra (interbloqueo) y una de las dos
        // fallaría con un error genérico. Aquí la escritura es una transacción que se queda la fila, deja empezar la suspensión y luego cambia el estado.
        // PK_ea va nombrado: buscada por UX_ea_scope, que también empieza por id, la transacción se quedaba solo esa clave y no la fila (Orlando, 2026-12-22).
        var s = await SeedAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync(
            "SELECT estado_codigo FROM dbo.eventos_asistenciales WITH (XLOCK, ROWLOCK, FORCESEEK(PK_ea(id))) WHERE id = @id", new { id = s.EventId }, transaction);

        var suspend = Task.Run(() => SuspendAsync(s));
        await Task.Delay(1500);
        var waited = !suspend.IsCompleted;
        await connection.ExecuteAsync("""
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'EN_VALORACION', revision = revision + 1, valoracion_iniciada_por_cuenta_id = @account, valoracion_iniciada_en = SYSUTCDATETIME()
             WHERE id = @id
            """, new { id = s.EventId, account = s.Nurse.AccountId.Value }, transaction);
        transaction.Commit();
        var suspended = await suspend.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(waited, "La suspensión no esperó a la escritura del episodio.");
        Assert.True(suspended.Ok, suspended.Error?.Message);
        Assert.Equal(1, suspended.Value);
        Assert.Equal("CERRADO", await StateAsync(s.EventId));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task DosEnviosALaVezDeLaMismaSuspension_DanLosDosElMismoResultado_YSuspendeUnaVez()
    {
        // Orlando (2026-12-22): con la misma operación, el segundo envío espera a la ficha y encuentra la suspensión del primero, en vez de chocar con ella y
        // decir que el residente ya estaba suspendido. Aquí una transacción se queda la ficha (como LockResidentAsync) para que los dos envíos lleguen a la vez
        // a bloquearla; antes, los dos habían mirado ya si era un reenvío y el segundo chocaba.
        var s = await SeedAsync();
        var operationId = Guid.NewGuid();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("SELECT estado FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @residentId AND centro_id = @centerId",
            new { residentId = s.Resident.Value, centerId = s.Admin.CenterId.Value }, transaction);

        var first = Task.Run(() => SuspendAsync(s, operationId));
        var second = Task.Run(() => SuspendAsync(s, operationId));
        await Task.Delay(1500);
        var waited = !first.IsCompleted && !second.IsCompleted;
        transaction.Commit();
        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(waited, "Los dos envíos no esperaron a la ficha.");
        Assert.All(results, result => Assert.True(result.Ok, result.Error?.Message));
        Assert.All(results, result => Assert.Equal(1, result.Value));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id", new { id = s.Resident.Value }));
        Assert.Equal(1, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @id AND accion_codigo = 'RESIDENT_SUSPEND'", new { id = s.Resident.Value }));
        Assert.Equal("CERRADO", await StateAsync(s.EventId));
    }

    [Fact]
    public async Task LaBaseDeDatos_SoloAdmiteElCierreAlSuspender_EnLaTransaccionQueSuspende_ConSuAutorSuHoraYSinComunicado()
    {
        var s = await SeedAsync();

        // Sin suspensión, con la de una transacción anterior o con una sin transacción (las que ya existían antes de 0142), no.
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(s, CloseAttempt.WithoutSuspension))!.Message);
        Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(s, CloseAttempt.LegacySuspension))!.Message);
        // Con la suspensión de la misma transacción, pero otro autor, otra hora u otra comunicación, tampoco.
        foreach (var attempt in new[] { CloseAttempt.OtherAccount, CloseAttempt.OtherTime, CloseAttempt.WithCommunication })
        {
            Assert.Contains("CLINICAL_EVENT_TRANSITION_INVALID", (await CloseInDatabaseAsync(s, attempt))!.Message);
        }
        // Y con todo en orden, sí (la prueba lo deshace).
        Assert.Null(await CloseInDatabaseAsync(s, CloseAttempt.Valid));
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));

        // Una suspensión guardada antes no deja cerrar después: su transacción ya terminó.
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await SuspensionAnteriorAlBloqueo.RegistrarAsync(connection, s.Resident.Value, s.Admin.AccountId.Value);
        var later = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync("""
            UPDATE ea SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = s.iniciada_por_cuenta_id, cerrado_en = s.iniciada_en,
                   comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'SUSPENSION'
              FROM dbo.eventos_asistenciales ea JOIN dbo.suspensiones_residente s ON s.residente_id = ea.residente_id AND s.finalizada_en IS NULL
             WHERE ea.id = @id
            """, new { id = s.EventId }));
        Assert.True(later.Message.Contains("CLINICAL_EVENT_TRANSITION_INVALID") || later.Message.Contains("RESIDENT_SUSPENDED"), later.Message);
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
    }

    /// <summary>Las suspensiones que ya existían antes de 0142 no tienen transacción (NULL) y siguen parando toda escritura sobre sus episodios, también un cierre
    /// al suspender; y en la transacción que suspende, la guarda solo deja pasar ese cierre.</summary>
    [Fact]
    public async Task UnaSuspensionSinTransaccion_SigueParandoTodo_YLaQueSuspendeSoloDejaPasarSuCierre()
    {
        var s = await SeedAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        const string insert = """
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en, transaccion_id)
            SELECT NEWID(), residente_id, centro_id, unidad_id, @account, SYSUTCDATETIME(), {0}
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL
            """;
        // Empezar la valoración: un paso válido del episodio, que solo puede parar la suspensión.
        const string touch = """
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'EN_VALORACION', revision = revision + 1, valoracion_iniciada_por_cuenta_id = @nurse, valoracion_iniciada_en = SYSUTCDATETIME()
             WHERE id = @id
            """;
        var parameters = new { id = s.EventId, resident = s.Resident.Value, account = s.Admin.AccountId.Value, nurse = s.Nurse.AccountId.Value };

        // En la misma transacción que suspende, una escritura que no es el cierre al suspender se para.
        using (var transaction = connection.BeginTransaction())
        {
            await connection.ExecuteAsync(string.Format(insert, "CURRENT_TRANSACTION_ID()"), parameters, transaction);
            var same = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(touch, parameters, transaction));
            Assert.Contains("RESIDENT_SUSPENDED", same.Message);
            transaction.Rollback();
        }

        await connection.ExecuteAsync(string.Format(insert, "NULL"), parameters);
        var write = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(touch, parameters));
        var close = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync("""
            UPDATE ea SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = s.iniciada_por_cuenta_id, cerrado_en = s.iniciada_en,
                   comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'SUSPENSION'
              FROM dbo.eventos_asistenciales ea JOIN dbo.suspensiones_residente s ON s.residente_id = ea.residente_id AND s.finalizada_en IS NULL
             WHERE ea.id = @id
            """, parameters));
        var started = await BuildService(s.Nurse.ExternalSubject).StartNursingAssessmentAsync(
            new StartNursingAssessmentCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, 1));

        Assert.Contains("RESIDENT_SUSPENDED", write.Message);
        Assert.True(close.Message.Contains("RESIDENT_SUSPENDED") || close.Message.Contains("CLINICAL_EVENT_TRANSITION_INVALID"), close.Message);
        Assert.Equal(ApplicationFailureCode.Conflict, started.Error!.Code);
        Assert.Contains("suspendido", started.Error.Message);
        Assert.Equal(("PENDIENTE", 1), await connection.QuerySingleAsync<(string, int)>(
            "SELECT estado_codigo, revision FROM dbo.eventos_asistenciales WHERE id = @id", parameters));
        // Al reanudar, su episodio sigue abierto y se puede trabajar, como hasta ahora.
        Assert.Equal(0, (await ResumeAsync(s)).Value);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).StartNursingAssessmentAsync(
            new StartNursingAssessmentCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, 1))).Ok);
    }

    [Fact]
    public async Task LaTransaccionDeLaSuspension_NoSeCambia()
    {
        var s = await SeedAsync();
        Assert.True((await SuspendAsync(s)).Ok);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.NotNull(await connection.ExecuteScalarAsync<long?>(
            "SELECT transaccion_id FROM dbo.suspensiones_residente WHERE residente_id = @id", new { id = s.Resident.Value }));

        foreach (var value in new[] { "CURRENT_TRANSACTION_ID()", "NULL" })
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(
                $"UPDATE dbo.suspensiones_residente SET transaccion_id = {value} WHERE residente_id = @id", new { id = s.Resident.Value }));
            Assert.Contains("RESIDENT_SUSPENSION_END_ONLY", error.Message);
        }
        // Reanudar sigue pudiendo terminarla.
        Assert.True((await ResumeAsync(s)).Ok);
    }

    [Fact]
    public async Task ElAvisoDelInicio_EnfermeriaLoVe7DiasAlSuspenderY7AlReanudar_YMedicinaSoloSiLlevabaElEpisodio()
    {
        var s = await SeedAsync();
        var assessed = await RegisterEventAsync(s);
        await StartAndSaveAsync(s.Nurse, assessed);
        Assert.Empty((await NoticesAsync(s.Nurse)).Value!);

        Assert.Equal(2, (await SuspendAsync(s)).Value);
        var suspendedAt = DateTimeOffset.UtcNow;

        var notice = Assert.Single((await NoticesAsync(s.Nurse)).Value!);
        Assert.Equal((s.Resident, 2, 1, (DateTimeOffset?)null), (notice.ResidentId, notice.EventsClosed, notice.NeverAssessed, notice.ResumedAt));
        // Ninguno era de Medicina: ni escalado ni propio.
        Assert.Empty((await NoticesAsync(s.Doctor)).Value!);
        Assert.Single((await NoticesAsync(s.Nurse, suspendedAt.AddDays(7).AddMinutes(-5))).Value!);
        Assert.Empty((await NoticesAsync(s.Nurse, suspendedAt.AddDays(7).AddMinutes(5))).Value!);

        Assert.Equal(2, (await ResumeAsync(s)).Value);
        var resumedAt = DateTimeOffset.UtcNow;
        var back = Assert.Single((await NoticesAsync(s.Nurse)).Value!);
        Assert.NotNull(back.ResumedAt);
        Assert.Single((await NoticesAsync(s.Nurse, resumedAt.AddDays(7).AddMinutes(-5))).Value!);
        Assert.Empty((await NoticesAsync(s.Nurse, resumedAt.AddDays(7).AddMinutes(5))).Value!);
    }

    [Fact]
    public async Task ElAvisoDelInicio_MedicinaVeElEscaladoQueLlevaba_YCadaPerfilCuentaComoSinValorarLoQueNoHabiaEmpezadoEl()
    {
        var s = await SeedAsync();
        var revision = await StartAndSaveAsync(s.Nurse, s.EventId);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, revision))).Ok);
        var started = await RegisterEventAsync(s);
        revision = await StartAndSaveAsync(s.Nurse, started);
        Assert.True((await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, started, revision))).Ok);
        await StartAndSaveMedicalAsync(s.Doctor, started);

        Assert.Equal(2, (await SuspendAsync(s)).Value);

        // El primero lo valoró Enfermería, pero Medicina no lo había empezado: es «sin valorar» para Medicina y no para Enfermería, que sí lo valoró.
        var doctor = Assert.Single((await NoticesAsync(s.Doctor)).Value!);
        var nurse = Assert.Single((await NoticesAsync(s.Nurse)).Value!);
        Assert.Equal((2, 1), (doctor.EventsClosed, doctor.NeverAssessed));
        Assert.Equal((2, 0), (nurse.EventsClosed, nurse.NeverAssessed));
    }

    [Fact]
    public async Task ElAvisoDelInicio_NoSaleTrasLaBaja_NiEnOtraUnidad_NiAAdministracion()
    {
        var s = await SeedAsync();
        var otherUnit = await AdministracionResidentesTests.AddUnitAsync(s.Nurse.CenterId);
        var elsewhere = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, otherUnit);
        Assert.Equal(1, (await SuspendAsync(s)).Value);
        Assert.Single((await NoticesAsync(s.Nurse)).Value!);

        Assert.Empty((await NoticesAsync(elsewhere)).Value!);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await NoticesAsync(s.Admin)).Error!.Code);

        // Ya sin episodios abiertos, se le puede dar de baja sin reanudar; la baja termina la suspensión y no es una vuelta: el aviso se va.
        var discharged = await EstadoResidenteTests.Build(s.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.TrasladoOtroCentro, null));
        Assert.True(discharged.Ok, discharged.Error?.Message);
        Assert.Empty((await NoticesAsync(s.Nurse)).Value!);
    }

    [Fact]
    public async Task SuspenderReanudarYVolverASuspender_CadaSuspensionCuentaYAvisaSoloLoQueCerroElla()
    {
        var s = await SeedAsync();
        Assert.Equal(1, (await SuspendAsync(s)).Value);
        Assert.Equal(1, (await ResumeAsync(s)).Value);
        await RegisterEventAsync(s);
        await RegisterEventAsync(s);

        Assert.Equal(2, (await SuspendAsync(s)).Value);

        // Un aviso por suspensión: la primera ya volvió (y lo dice 7 días), la segunda no.
        var notices = (await NoticesAsync(s.Nurse)).Value!;
        Assert.Equal(2, notices.Count);
        Assert.Equal((2, (DateTimeOffset?)null), (notices[0].EventsClosed, notices[0].ResumedAt));
        Assert.Equal(1, notices[1].EventsClosed);
        Assert.NotNull(notices[1].ResumedAt);
        Assert.Equal(2, (await ResumeAsync(s)).Value);
    }

    /// <summary>Una suspensión anterior a 0142 (sin transacción) dejó sus episodios abiertos y siguen esperando a que se reanude, como antes: la baja, salvo por
    /// fallecimiento, se niega y no se puede avisar de ella, y no sale el aviso del Inicio. El fallecimiento los cierra él, con su anotación, y termina la
    /// suspensión.</summary>
    [Fact]
    public async Task ConUnaSuspensionAnterior_LaBajaYSuAvisoSeNiegan_YElFallecimientoCierraSusEpisodios()
    {
        var s = await SeedAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en, transaccion_id)
            SELECT NEWID(), residente_id, centro_id, unidad_id, @account, SYSUTCDATETIME(), NULL
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL
            """, new { resident = s.Resident.Value, account = s.Admin.AccountId.Value });
        var statuses = EstadoResidenteTests.Build(s.Admin.ExternalSubject);
        DischargeResidentCommand Discharge(ResidentDischargeReason reason) =>
            new(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid(), reason, null);

        Assert.Equal(ApplicationResultRunner.DischargeOpenEventsMessage,
            (await statuses.DischargeAsync(Discharge(ResidentDischargeReason.TrasladoOtroCentro))).Error?.Message);
        Assert.Equal(ApplicationResultRunner.DischargeNoticeNotApplicableMessage,
            (await statuses.NotifyDischargeAsync(s.Admin.ProfileScopeId, s.Admin.CenterId, s.Resident, Guid.NewGuid())).Error?.Message);
        Assert.Equal("PENDIENTE", await StateAsync(s.EventId));
        Assert.Empty((await NoticesAsync(s.Nurse)).Value!);

        var died = await statuses.DischargeAsync(Discharge(ResidentDischargeReason.Fallecimiento));

        Assert.True(died.Ok, died.Error?.Message);
        Assert.Equal(("CERRADO", "FALLECIMIENTO"), await connection.QuerySingleAsync<(string, string)>(
            "SELECT estado_codigo, cierre_sistema_codigo FROM dbo.eventos_asistenciales WHERE id = @id", new { id = s.EventId }));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @id AND finalizada_en IS NULL", new { id = s.Resident.Value }));
    }

    private enum CloseAttempt { WithoutSuspension, LegacySuspension, OtherAccount, OtherTime, WithCommunication, Valid }

    /// <summary>Intenta el cierre al suspender directamente en la base, en una transacción que se deshace siempre: guarda antes la suspensión (salvo
    /// WithoutSuspension; LegacySuspension la guarda sin transacción, como las que ya existían) y cierra con lo que cambie el intento. Devuelve el error, o null si
    /// la base lo admitió.</summary>
    private static async Task<SqlException?> CloseInDatabaseAsync(Setup s, CloseAttempt attempt)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        var startedAt = new DateTime(DateTime.UtcNow.Ticks - DateTime.UtcNow.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
        var parameters = new
        {
            id = s.EventId, resident = s.Resident.Value, account = s.Admin.AccountId.Value, startedAt,
            closedBy = attempt == CloseAttempt.OtherAccount ? s.Nurse.AccountId.Value : s.Admin.AccountId.Value,
            closedAt = attempt == CloseAttempt.OtherTime ? startedAt.AddSeconds(1) : startedAt,
            communication = attempt == CloseAttempt.WithCommunication ? "PREPARAR" : "NO_COMUNICAR",
        };
        if (attempt != CloseAttempt.WithoutSuspension)
        {
            var transactionColumn = attempt == CloseAttempt.LegacySuspension ? ", transaccion_id" : "";
            var transactionValue = attempt == CloseAttempt.LegacySuspension ? ", NULL" : "";
            await connection.ExecuteAsync($"""
                INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en{transactionColumn})
                SELECT NEWID(), residente_id, centro_id, unidad_id, @account, @startedAt{transactionValue}
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL
                """, parameters, transaction);
        }
        try
        {
            await connection.ExecuteAsync("""
                UPDATE dbo.eventos_asistenciales
                   SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @closedBy, cerrado_en = @closedAt,
                       comunicacion_familiar_codigo = @communication, cierre_sistema_codigo = 'SUSPENSION'
                 WHERE id = @id
                """, parameters, transaction);
            return null;
        }
        catch (SqlException error)
        {
            return error;
        }
        finally
        {
            transaction.Rollback();
        }
    }
}

file sealed class FixedSuspensionSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
