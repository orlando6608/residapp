using System.Text.Encodings.Web;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;
using static ResidApp.IntegrationTests.MedicinaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>La vuelta de Urgencias en el mismo episodio (CJ, 2026-12-30; plan aprobado por Orlando el 2027-01-02; script 0147; dpo-residapp, 2027-01-02): quién la
/// registra, a qué estado vuelve el episodio, qué se corrige y qué se anula, y qué deja de verse. Cada prueba crea su centro.</summary>
public class VueltaUrgenciasTests
{
    private const string Summary = "Curar la herida de la frente cada 48 horas.";

    internal sealed record Setup(SeededProfile Nurse, SeededProfile Mate, SeededProfile Doctor, ResidentId Resident, Guid EventId)
    {
        /// <summary>El perfil que llevaba el protocolo urgente.</summary>
        public required SeededProfile Lead { get; init; }
    }

    internal static readonly SqlChangeInboxDirectory Directory = new(TestDatabase.ConnectionFactory);

    internal static EmergencyReturnApplicationService Returns(SeededProfile who) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), Directory, new Identity(who.ExternalSubject),
        new SqlEmergencyReturnRepository(TestDatabase.ConnectionFactory));

    /// <summary>Un episodio con el informe de derivación firmado, llevado por Enfermería o, escalado antes, por Medicina.</summary>
    internal static async Task<Setup> SeedReferredAsync(SystemProfile lead = SystemProfile.Enfermeria, bool indicateBefore = false)
    {
        var (nurse, mate, eventId) = await SeedOwnEventAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var revision = await StartAndSaveAsync(nurse, eventId);
        var resident = (await DetailAsync(nurse, eventId)).ResidentId;
        if (lead == SystemProfile.Enfermeria)
        {
            revision = Done(await BuildService(nurse.ExternalSubject).ActivateUrgentProtocolAsync(ActivateCommand(nurse, eventId, revision)));
            Done(await BuildService(nurse.ExternalSubject).SignReferralReportAsync(SignCommand(nurse, eventId, revision, Guid.NewGuid())));
            return new Setup(nurse, mate, doctor, resident, eventId) { Lead = nurse };
        }

        Done(await BuildService(nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(nurse, eventId, revision)));
        revision = await StartAndSaveMedicalAsync(doctor, eventId);
        var medicine = BuildMedicina(doctor.ExternalSubject);
        if (indicateBefore)
        {
            revision = Done(await medicine.RegisterMedicalIndicationAsync(Indication(doctor, eventId, revision)));
        }
        revision = Done(await medicine.ActivateUrgentProtocolAsync(ActivateCommand(doctor, eventId, revision)));
        Done(await medicine.SignReferralReportAsync(SignCommand(doctor, eventId, revision, Guid.NewGuid())));
        return new Setup(nurse, mate, doctor, resident, eventId) { Lead = doctor };
    }

    internal static int Done(ApplicationResult<int> result)
    {
        Assert.True(result.Ok, result.Error?.Message);
        return result.Value;
    }

    internal static void Done(ApplicationResult<bool> result) => Assert.True(result.Ok, result.Error?.Message);

    internal static void Fails(ApplicationResult<int> result, ApplicationFailureCode code, string fragment)
    {
        Assert.False(result.Ok, "Se ha guardado y no debía.");
        Assert.Equal(code, result.Error!.Code);
        Assert.Contains(fragment, result.Error.Message);
    }

    internal static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    internal static Task<string> StateAsync(Setup s) => ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @EventId", new { s.EventId });

    internal static Task<int> RevisionAsync(Setup s) => ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @EventId", new { s.EventId });

    internal static async Task<EmergencyReturnTarget> TargetAsync(Setup s, SeededProfile who) => new(who.ProfileScopeId, who.CenterId, s.EventId, await RevisionAsync(s));

    internal static EmergencyReturnInput Input(
        string? whatToDo = Summary, HospitalReportStatus report = HospitalReportStatus.ConInforme, DateTimeOffset? arrivedAt = null, string? treatment = null) =>
        new(arrivedAt ?? DateTimeOffset.UtcNow, report, whatToDo, treatment, null, null, "Archivador del control de la planta");

    internal static readonly ReturnAssessmentInput NoAssessment = new(null, null, null);

    internal static async Task<int> RegisterAsync(Setup s, SeededProfile who, EmergencyReturnInput? input = null, ReturnAssessmentInput? assessment = null) =>
        Done(await Returns(who).RegisterAsync(await TargetAsync(s, who), input ?? Input(), assessment ?? NoAssessment));

    internal static async Task<EmergencyReturnDetail> ReturnAsync(Setup s, SeededProfile? who = null) =>
        (await FindAsync(s, who ?? s.Nurse))!.EmergencyReturn;

    internal static Task<PendingChangeDetail?> FindAsync(Setup s, SeededProfile who) => Directory.FindAsync(who.ProfileScopeId, who.CenterId, s.EventId);

    internal static async Task<Guid> AddPendingAsync(Setup s, SeededProfile who, SystemProfile responsible = SystemProfile.Enfermeria, string what = "Conseguir el informe del alta.",
        DateOnly? due = null)
    {
        Done(await Returns(who).AddPendingAsync(await TargetAsync(s, who), what, responsible, due ?? CenterTime.Today.AddDays(1), null));
        return (await ReturnAsync(s)).Pendings[^1].Id;
    }

    /// <summary>Cierra el episodio tras la derivación, con su llamada y la actualización relevante.</summary>
    internal static async Task<ApplicationResult<int>> CloseAsync(Setup s)
    {
        var (lead, medicine) = (s.Lead, s.Lead == s.Doctor);
        if (await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.intentos_llamada_familia WHERE evento_id = @EventId", new { s.EventId }) == 0)
        {
            var call = CallCommand(lead, s.EventId, await RevisionAsync(s));
            Done(medicine ? await BuildMedicina(lead.ExternalSubject).RecordFamilyCallAttemptAsync(call) : await BuildService(lead.ExternalSubject).RecordFamilyCallAttemptAsync(call));
        }
        const string text = "Ha vuelto de Urgencias y está tranquilo (prueba de la vuelta).";
        return medicine
            ? await BuildMedicina(lead.ExternalSubject).CloseMedicalEventAsync(new CloseMedicalEventCommand(lead.ProfileScopeId, lead.CenterId, s.EventId,
                await RevisionAsync(s), Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Relevante, text))
            : await BuildService(lead.ExternalSubject).CloseClinicalEventAsync(CloseCommand(
                lead, s.EventId, await RevisionAsync(s), Guid.NewGuid(), FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Relevante, text));
    }

    [Theory]
    [InlineData(SystemProfile.Enfermeria, SystemProfile.Enfermeria, "EN_VALORACION")]
    [InlineData(SystemProfile.Medicina, SystemProfile.Medicina, "EN_VALORACION_MEDICA")]
    [InlineData(SystemProfile.Medicina, SystemProfile.Enfermeria, "EN_VALORACION_MEDICA")]
    public async Task Registrar_VuelveALaValoracionDeQuienLoLlevaba_YQuedaQuienCuandoYUnaAuditoriaSinTexto(SystemProfile lead, SystemProfile by, string state)
    {
        var s = await SeedReferredAsync(lead);
        var who = by == SystemProfile.Medicina ? s.Doctor : s.Nurse;
        var arrivedAt = DateTimeOffset.UtcNow;
        var before = await RevisionAsync(s);

        var revision = await RegisterAsync(s, who, Input(arrivedAt: arrivedAt), new ReturnAssessmentInput("Somnoliento respecto a lo habitual.", null, "Nivel de conciencia."));

        Assert.Equal((state, before + 1), (await StateAsync(s), revision));
        var detail = (await FindAsync(s, s.Nurse))!;
        Assert.True(detail.ReturnedFromEmergency);
        Assert.False(detail.CanRegisterReturn);
        var entry = detail.EmergencyReturn.Current!.Current!;
        Assert.Equal((by, who == s.Nurse, Summary, HospitalReportStatus.ConInforme),
            (entry.Profile, entry.ByCurrentAccount, entry.Content!.WhatToDo, entry.Content.Report));
        Assert.True((entry.Content.ArrivedAt - arrivedAt).Duration() < TimeSpan.FromSeconds(1));
        Assert.Equal("Somnoliento respecto a lo habitual.", Assert.Single(detail.EmergencyReturn.Assessments).Current!.Content!.UsualState);
        Assert.Null(detail.Closure);

        // Una fila de auditoría por cada cosa escrita, con la cuenta y el perfil, y sin texto (dpo-residapp, condición 7).
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var audits = (await connection.QueryAsync<(string Action, Guid Account, string Profile, string? Text)>("""
            SELECT accion_codigo, cuenta_id, perfil_activo, justificacion FROM dbo.eventos_auditoria WITH (NOLOCK)
             WHERE residente_id = @id AND (accion_codigo LIKE 'EMERGENCY[_]RETURN%' OR accion_codigo LIKE 'RETURN[_]%')
             ORDER BY accion_codigo
            """, new { id = s.Resident.Value })).ToList();
        Assert.Equal(
            [("EMERGENCY_RETURN_REGISTER", who.AccountId.Value, by.ToCode(), null), ("RETURN_ASSESSMENT_REGISTER", who.AccountId.Value, by.ToCode(), (string?)null)], audits);

        // Las bandejas llevan la etiqueta.
        if (lead == SystemProfile.Enfermeria)
        {
            var inbox = (await BuildService(s.Nurse.ExternalSubject).ListPendingChangesAsync(new ListPendingChangesCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, ResidApp.Domain.Auxiliar.DailyChangeClassification.Ordinario))).Value!;
            Assert.True(Assert.Single(inbox, e => e.EventId == s.EventId).ReturnedFromEmergency);
        }
        else
        {
            var inbox = (await BuildMedicina(s.Doctor.ExternalSubject).ListEscalationsAsync(new ListEscalationsCommand(s.Doctor.ProfileScopeId, s.Doctor.CenterId))).Value!;
            Assert.True(Assert.Single(inbox, e => e.EventId == s.EventId).ReturnedFromEmergency);
        }
    }

    [Theory]
    [InlineData(HospitalReportStatus.SinInforme)]
    [InlineData(HospitalReportStatus.IncompletoOIlegible)]
    [InlineData(HospitalReportStatus.SinNuevasIndicaciones)]
    public async Task Registrar_SinInformeOIncompleto_GuardaLaLlegadaSinExigirResumen(HospitalReportStatus report)
    {
        var s = await SeedReferredAsync();

        await RegisterAsync(s, s.Nurse, Input(whatToDo: null, report: report));

        var content = (await ReturnAsync(s)).Current!.Current!.Content!;
        Assert.Equal((report, null), (content.Report, content.WhatToDo));
    }

    [Fact]
    public async Task Registrar_ConDatosQueNoValen_LoExplicaYNoGuardaNada()
    {
        var s = await SeedReferredAsync();
        async Task<ApplicationResult<int>> TryAsync(EmergencyReturnInput input) => await Returns(s.Nurse).RegisterAsync(await TargetAsync(s, s.Nurse), input, NoAssessment);

        Fails(await TryAsync(Input(whatToDo: "  ")), ApplicationFailureCode.InvalidInput, "resume al menos uno de los cuatro apartados");
        Fails(await TryAsync(Input(arrivedAt: DateTimeOffset.UtcNow.AddMinutes(30))), ApplicationFailureCode.InvalidInput, "no puede ser futura");
        Fails(await TryAsync(Input(arrivedAt: DateTimeOffset.UtcNow.AddHours(-3))), ApplicationFailureCode.InvalidInput, "anterior a la firma");
        Fails(await TryAsync(Input(whatToDo: new string('a', EmergencyReturn.MaxTextLength + 1))), ApplicationFailureCode.InvalidInput, "más largo");
        Fails(await TryAsync(Input() with { LlegadaEn = null }), ApplicationFailureCode.InvalidInput, "fecha y hora de llegada");

        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s));
        Assert.False((await ReturnAsync(s)).Any);

        // Y con una vuelta ya registrada no cabe otra.
        await RegisterAsync(s, s.Nurse);
        Fails(await TryAsync(Input()), ApplicationFailureCode.Conflict, "ya no admite esto");
        Assert.Single((await ReturnAsync(s)).Returns);
    }

    [Fact]
    public async Task SoloEnfermeriaYMedicinaQueVenElEpisodio_RegistranYVenLosAvisos()
    {
        var s = await SeedReferredAsync();
        var others = new List<SeededProfile> { s.Doctor, await SeedFixture.CreateProfileAsync(SystemProfile.Enfermeria) };
        foreach (var profile in new[] { SystemProfile.Auxiliar, SystemProfile.Administracion, SystemProfile.DireccionClinica })
        {
            others.Add(await SeedFixture.AddProfileToCenterAsync(profile, s.Nurse.CenterId, s.Nurse.UnitId));
        }

        foreach (var who in others)
        {
            // Medicina no ve un episodio que no se le ha escalado, y eso no cambia (dpo-residapp, condición 9).
            var denied = await Returns(who).RegisterAsync(await TargetAsync(s, who), Input(), NoAssessment);
            Assert.Equal(ApplicationFailureCode.AccessDenied, denied.Error?.Code);
        }
        foreach (var who in others.Skip(2))
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Returns(who).ListNoticesAsync(who.ProfileScopeId, who.CenterId)).Error?.Code);
        }
        // Ni con el ámbito de otra persona.
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Returns(s.Mate).RegisterAsync(await TargetAsync(s, s.Nurse), Input(), NoAssessment)).Error?.Code);

        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.vueltas_urgencias WHERE evento_id = @EventId", new { s.EventId }));
    }

    [Theory]
    [InlineData(SystemProfile.Enfermeria)]
    [InlineData(SystemProfile.Medicina)]
    public async Task LaValoracionAnterior_NoSeSobrescribe_PeroSuAutorLaPuedeCorregir(SystemProfile lead)
    {
        var s = await SeedReferredAsync(lead);
        await RegisterAsync(s, s.Lead);

        if (lead == SystemProfile.Enfermeria)
        {
            var nursing = BuildService(s.Nurse.ExternalSubject);
            Fails(await nursing.SaveNursingAssessmentAsync(new SaveNursingAssessmentCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, await RevisionAsync(s),
                "Otra cosa.", null, null, null, null, null, null, null, null, null, null, null, null, null, null, null, null)), ApplicationFailureCode.Conflict, "de antes de la derivación");
            Done(await nursing.CorrectNursingAssessmentAsync(new CorrectNursingAssessmentCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, 0, "Lado equivocado.", "Crepitantes en base izquierda.",
                null, null, null, null, 37.8m, 130, 80, 92, 22, 93, null, null, null, null, null, null)));
            Assert.Equal("Crepitantes en base derecha.", await ScalarAsync<string>(
                "SELECT TOP (1) hallazgos FROM dbo.valoraciones_enfermeria_versiones WHERE evento_id = @EventId ORDER BY guardado_en DESC", new { s.EventId }));
            Assert.True((await FindAsync(s, s.Nurse))!.NursingAssessmentBeforeReferral);
        }
        else
        {
            var medicine = BuildMedicina(s.Doctor.ExternalSubject);
            Fails(await medicine.SaveMedicalAssessmentAsync(SaveMedical(s.Doctor, s.EventId, await RevisionAsync(s), "Otra cosa.")), ApplicationFailureCode.Conflict, "de antes de la derivación");
            Done(await medicine.CorrectMedicalAssessmentAsync(new CorrectMedicalAssessmentCommand(
                s.Doctor.ProfileScopeId, s.Doctor.CenterId, s.EventId, 0, "Exploración anotada en el lado equivocado.", "Crepitantes en base izquierda.",
                "Posible infección respiratoria.", "Se solicita radiografía.", null, null, null, 96, null, 91, null, null, null, null, null, null)));
            Assert.Equal("Crepitantes bibasales.", await ScalarAsync<string>(
                "SELECT TOP (1) hallazgos_exploracion FROM dbo.valoraciones_medicas_versiones WHERE evento_id = @EventId ORDER BY guardado_en DESC", new { s.EventId }));
            Assert.True((await FindAsync(s, s.Doctor))!.MedicalAssessmentBeforeReferral);
        }
    }

    [Fact]
    public async Task SiEnfermeriaEscalaDespuesDeLaVuelta_MedicinaEmpiezaSuValoracionYTieneConductaNormal()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        Done(await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, await RevisionAsync(s))));

        var saved = await StartAndSaveMedicalAsync(s.Doctor, s.EventId);
        Done(await BuildMedicina(s.Doctor.ExternalSubject).SaveMedicalAssessmentAsync(SaveMedical(s.Doctor, s.EventId, saved, "Mejor que a la llegada.")));

        var detail = (await FindAsync(s, s.Doctor))!;
        Assert.False(detail.MedicalAssessmentBeforeReferral);
        Assert.True(detail.ReturnedFromEmergency);
    }

    [Fact]
    public async Task Corregir_AñadeOtraFilaYConservaLaAnterior_LaVueltaCualquiera_LaValoracionSoloSuAutor()
    {
        var s = await SeedReferredAsync();
        var stale = await TargetAsync(s, s.Mate);
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        var detail = await ReturnAsync(s);
        var (vuelta, valoracion) = (detail.Current!.RecordId, detail.Assessments[0].RecordId);

        // Con la pantalla abierta desde antes no se pisa lo que hizo otra persona.
        var conflict = await Returns(s.Mate).CorrectAsync(stale, vuelta, Input("Otra cosa."));
        Assert.Equal(ApplicationFailureCode.Conflict, conflict.Error?.Code);

        Done(await Returns(s.Mate).CorrectAsync(await TargetAsync(s, s.Mate), vuelta, Input("Curar la herida cada 24 horas.")));
        Fails(await Returns(s.Mate).CorrectAssessmentAsync(await TargetAsync(s, s.Mate), valoracion, new ReturnAssessmentInput("Peor.", null, null)),
            ApplicationFailureCode.Conflict, "solo la corrige quien la escribió");
        Done(await Returns(s.Nurse).CorrectAssessmentAsync(await TargetAsync(s, s.Nurse), valoracion, new ReturnAssessmentInput("Algo más dormido.", null, null)));
        Fails(await Returns(s.Nurse).CorrectAssessmentAsync(await TargetAsync(s, s.Nurse), valoracion, NoAssessment), ApplicationFailureCode.InvalidInput, "al menos uno de los tres textos");

        detail = await ReturnAsync(s, s.Mate);
        Assert.Equal([Summary, "Curar la herida cada 24 horas."], detail.Current!.Entries.Select(e => e.Content!.WhatToDo));
        Assert.Equal([false, true], detail.Current.Entries.Select(e => e.ByCurrentAccount));
        Assert.Equal(EmergencyReturnAmendmentReason.DatoMalAnotado, detail.Current.Current!.Reason);
        Assert.Equal(["Como siempre.", "Algo más dormido."], detail.Assessments[0].Entries.Select(e => e.Content!.UsualState));
        Assert.Equal("EN_VALORACION", await StateAsync(s));
        Assert.Equal(1, await CountAuditAsync(vuelta, "EMERGENCY_RETURN_CORRECT"));
        Assert.Equal(1, await CountAuditAsync(valoracion, "RETURN_ASSESSMENT_CORRECT"));

        // En la línea temporal la primera queda marcada como sustituida.
        var timeline = await Directory.ListTimelineAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident);
        Assert.Equal([(true, false), (false, true)], timeline.OfType<TimelineEntry.EmergencyReturnRecorded>().Select(e => (e.Marks.Correction, e.Marks.CorrectedLater)));
    }

    [Theory]
    [InlineData(SystemProfile.Enfermeria)]
    [InlineData(SystemProfile.Medicina)]
    public async Task UnPendienteAbierto_FrenaElCierre_YResueltoOAnuladoNo(SystemProfile lead)
    {
        var s = await SeedReferredAsync(lead);
        await RegisterAsync(s, s.Lead);
        var first = await AddPendingAsync(s, s.Lead);
        var second = await AddPendingAsync(s, s.Lead, what: "Preguntar por la última dosis.");

        Fails(await CloseAsync(s), ApplicationFailureCode.Conflict, "queda algún pendiente de la vuelta");

        Fails(await Returns(s.Lead).ResolvePendingAsync(await TargetAsync(s, s.Lead), first, ReturnPendingOutcome.NoConseguido, " "), ApplicationFailureCode.InvalidInput, "explica por qué");
        Done(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), first, ReturnPendingOutcome.NoConseguido, "El hospital no lo tiene."));
        Fails(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), first, ReturnPendingOutcome.Conseguido, null), ApplicationFailureCode.Conflict, "ya no admite esto");
        Fails(await CloseAsync(s), ApplicationFailureCode.Conflict, "queda algún pendiente de la vuelta");
        Done(await Returns(s.Lead).VoidPendingAsync(await TargetAsync(s, s.Lead), second, EmergencyReturnAmendmentReason.DatoMalAnotado));

        Done(await CloseAsync(s));
        var pendings = (await ReturnAsync(s)).Pendings;
        Assert.Equal((ReturnPendingOutcome.NoConseguido, "El hospital no lo tiene."), (pendings[0].Result!.Outcome, pendings[0].Result!.Note));
        // Anulado por un dato mal anotado, el texto se sigue viendo.
        Assert.Equal(("Preguntar por la última dosis.", EmergencyReturnAmendmentReason.DatoMalAnotado), (pendings[1].Item!.What, pendings[1].Void!.Reason!.Value));
        Fails(await Returns(s.Lead).AddPendingAsync(await TargetAsync(s, s.Lead), "Algo.", SystemProfile.Enfermeria, CenterTime.Today, null), ApplicationFailureCode.Conflict, "");
    }

    [Fact]
    public async Task UnPendienteParaMedicina_ExigeQueVeaElEpisodio()
    {
        var s = await SeedReferredAsync();
        Fails(await Returns(s.Nurse).AddPendingAsync(await TargetAsync(s, s.Nurse), "El informe.", SystemProfile.Enfermeria, CenterTime.Today, null),
            ApplicationFailureCode.Conflict, "ya no admite esto");
        await RegisterAsync(s, s.Nurse);

        Fails(await Returns(s.Nurse).AddPendingAsync(await TargetAsync(s, s.Nurse), "Revisar la pauta.", SystemProfile.Medicina, CenterTime.Today, null),
            ApplicationFailureCode.Conflict, "antes hay que escalarlo");
        Fails(await Returns(s.Nurse).AddPendingAsync(await TargetAsync(s, s.Nurse), "El informe.", SystemProfile.Auxiliar, CenterTime.Today, null),
            ApplicationFailureCode.InvalidInput, "a qué perfil le toca");
        Assert.Empty((await ReturnAsync(s)).Pendings);

        Done(await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, await RevisionAsync(s))));
        await AddPendingAsync(s, s.Nurse, SystemProfile.Medicina, "Revisar la pauta.", CenterTime.Today.AddDays(-1));
        await AddPendingAsync(s, s.Nurse, SystemProfile.Medicina, "Pedir cita.", CenterTime.Today.AddDays(-3));
        await AddPendingAsync(s, s.Nurse);

        // Cada perfil ve los suyos, con los que antes vencen primero.
        Assert.Equal([CenterTime.Today.AddDays(-3), CenterTime.Today.AddDays(-1)], (await NoticesAsync(s.Doctor)).Pendings.Select(p => p.DueDate));
        Assert.Equal([CenterTime.Today.AddDays(1)], (await NoticesAsync(s.Nurse)).Pendings.Select(p => p.DueDate));
    }

    private static async Task<EmergencyReturnNotices> NoticesAsync(SeededProfile who)
    {
        var notices = await Returns(who).ListNoticesAsync(who.ProfileScopeId, who.CenterId);
        Assert.True(notices.Ok, notices.Error?.Message);
        return notices.Value!;
    }

    [Theory]
    [InlineData("valoración de la vuelta")]
    [InlineData("indicación")]
    [InlineData("seguimiento")]
    [InlineData("cierre")]
    public async Task LaVueltaQueAnotaEnfermeria_LaTienePendienteMedicinaHastaQueEscribeAlgo(string step)
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse);

        async Task ExpectAsync(bool pending)
        {
            foreach (var who in new[] { s.Nurse, s.Doctor })
            {
                Assert.Equal(pending, (await NoticesAsync(who)).Unreviewed.Any(u => u.EventId == s.EventId));
                // El detalle aplica la misma regla.
                Assert.Equal(pending, (await FindAsync(s, who))!.ReturnPendingMedicalReview);
            }
        }
        await ExpectAsync(true);
        // Lo que escriba Enfermería no cuenta como revisión.
        Done(await Returns(s.Nurse).AddAssessmentAsync(await TargetAsync(s, s.Nurse), new ReturnAssessmentInput("Como siempre.", null, null)));
        await ExpectAsync(true);

        var medicine = BuildMedicina(s.Doctor.ExternalSubject);
        var revision = await RevisionAsync(s);
        switch (step)
        {
            case "valoración de la vuelta":
                Done(await Returns(s.Doctor).AddAssessmentAsync(await TargetAsync(s, s.Doctor), new ReturnAssessmentInput(null, "Sin fiebre.", null)));
                break;
            case "indicación":
                Done(await medicine.RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, revision)));
                break;
            case "seguimiento":
                Done(await medicine.StartMedicalFollowUpAsync(new StartMedicalFollowUpCommand(
                    s.Doctor.ProfileScopeId, s.Doctor.CenterId, s.EventId, revision, CenterTime.Today.AddDays(1), null, "Ver evolución.", null)));
                break;
            default:
                Done(await CloseAsync(s));
                break;
        }
        await ExpectAsync(false);
    }

    [Fact]
    public async Task UnaVueltaQueAnotaMedicina_OEnUnEpisodioDeEnfermeria_NoQuedaPendienteDeRevision()
    {
        var byDoctor = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(byDoctor, byDoctor.Doctor);
        Assert.Empty((await NoticesAsync(byDoctor.Doctor)).Unreviewed);

        var ofNursing = await SeedReferredAsync();
        await RegisterAsync(ofNursing, ofNursing.Nurse);
        await AddPendingAsync(ofNursing, ofNursing.Nurse);
        Assert.Empty((await NoticesAsync(ofNursing.Nurse)).Unreviewed);
        // Medicina no se entera de un episodio que no se le ha escalado.
        var unseen = await NoticesAsync(ofNursing.Doctor);
        Assert.Empty(unseen.Unreviewed);
        Assert.Empty(unseen.Pendings);
    }

    [Theory]
    [InlineData(SystemProfile.Enfermeria, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, "PROTOCOLO_URGENTE")]
    [InlineData(SystemProfile.Medicina, EmergencyReturnAmendmentReason.ResidenteEquivocado, "PROTOCOLO_URGENTE_MEDICO")]
    public async Task AnularLaVuelta_SiNadieHaHechoNada_RegresaAlProtocolo_YSePuedeRegistrarOtra(SystemProfile lead, EmergencyReturnAmendmentReason reason, string state)
    {
        var s = await SeedReferredAsync(lead);
        await RegisterAsync(s, s.Nurse);
        var id = (await ReturnAsync(s)).Current!.RecordId;

        Fails(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), id, null, true), ApplicationFailureCode.InvalidInput, "elige el motivo");
        Fails(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), id, EmergencyReturnAmendmentReason.DatoMalAnotado, true), ApplicationFailureCode.InvalidInput, "elige el motivo");
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), id, reason, true));

        Assert.Equal(state, await StateAsync(s));
        var detail = (await FindAsync(s, s.Nurse))!;
        Assert.False(detail.ReturnedFromEmergency);
        Assert.True(detail.CanRegisterReturn);
        Assert.Equal(1, await CountAuditAsync(id, "EMERGENCY_RETURN_VOID"));
        Fails(await Returns(s.Nurse).CorrectAsync(await TargetAsync(s, s.Nurse), id, Input()), ApplicationFailureCode.Conflict, "ya no admite esto");

        // De vuelta en el protocolo, todo sigue como antes: se registra la vuelta de verdad y se cierra.
        await RegisterAsync(s, s.Lead);
        Assert.Equal(2, (await ReturnAsync(s)).Returns.Count);
        Done(await CloseAsync(s));
    }

    [Theory]
    [InlineData(true, "PROTOCOLO_URGENTE")]
    [InlineData(false, "EN_VALORACION")]
    public async Task AnularLaVueltaConValoracionesYPendientes_LosAnulaSiSePide_YSiQuedaAlgoElEpisodioNoRegresa(bool includeRest, string state)
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        await AddPendingAsync(s, s.Nurse);
        var id = (await ReturnAsync(s)).Current!.RecordId;

        Done(await Returns(s.Mate).VoidAsync(await TargetAsync(s, s.Mate), id, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, includeRest));

        Assert.Equal(state, await StateAsync(s));
        var detail = await ReturnAsync(s);
        Assert.Equal(includeRest, detail.Assessments[0].Current is null);
        Assert.Equal(includeRest ? 0 : 1, detail.OpenPendings.Count);
        // «Todavía no había vuelto» no oculta lo escrito.
        Assert.Equal("Como siempre.", detail.Assessments[0].Entries[0].Content!.UsualState);
        Assert.True((await FindAsync(s, s.Nurse))!.CanRegisterReturn);
        if (!includeRest)
        {
            await RegisterAsync(s, s.Nurse);
            Assert.Equal("EN_VALORACION", await StateAsync(s));
        }
    }

    [Fact]
    public async Task AnularLaVuelta_SiYaSeEscalo_ElEpisodioSeQuedaDondeEsta_YSePuedeRegistrarLaVueltaAlli()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        Done(await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, s.EventId, await RevisionAsync(s))));

        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        Assert.Equal("ESCALADO_MEDICINA", await StateAsync(s));

        await RegisterAsync(s, s.Nurse);
        Assert.Equal("ESCALADO_MEDICINA", await StateAsync(s));
        Assert.True((await FindAsync(s, s.Doctor))!.ReturnedFromEmergency);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnotadaEnElResidenteEquivocado_ElTextoDejaDeVerseEnTodasLasLecturas_YSoloQuedaQueSeAnulo(bool afterClosing)
    {
        // dpo-residapp (2027-01-02, apartado 5): es un dato de otra persona; ninguna lectura lo devuelve, tampoco a Dirección con justificación ni tras un traslado.
        const string secret = "TEXTO-DE-OTRA-PERSONA";
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse, Input($"{secret} uno", treatment: $"{secret} dos") with { UbicacionInforme = $"{secret} tres" },
            new ReturnAssessmentInput($"{secret} cuatro", $"{secret} cinco", $"{secret} seis"));
        var registered = await ReturnAsync(s);
        Done(await Returns(s.Nurse).CorrectAsync(await TargetAsync(s, s.Nurse), registered.Current!.RecordId, Input($"{secret} siete")));
        Done(await Returns(s.Nurse).CorrectAssessmentAsync(await TargetAsync(s, s.Nurse), registered.Assessments[0].RecordId, new ReturnAssessmentInput($"{secret} ocho", null, null)));
        var pending = await AddPendingAsync(s, s.Nurse, what: $"{secret} nueve");
        Done(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), pending, ReturnPendingOutcome.Conseguido, $"{secret} diez"));
        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId, ["CLINICAL_DETAIL_READ"]);
        if (afterClosing)
        {
            Done(await CloseAsync(s));
        }

        async Task<IReadOnlyList<string>> ReadAllAsync()
        {
            var reads = new List<string>();
            void Add<T>(T value) => reads.Add(JsonSerializer.Serialize<object?>(value, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }));
            foreach (var who in new[] { s.Nurse, s.Doctor })
            {
                Add((await FindAsync(s, who))!.EmergencyReturn);
                Add((await Directory.ListTimelineAsync(who.ProfileScopeId, who.CenterId, s.Resident)).Cast<object>());
                Add(await Directory.ListClosedEventsAsync(who.ProfileScopeId, who.CenterId, s.Resident));
                Add(await NoticesAsync(who));
            }
            Add((await Directory.ListDirectionTimelineAsync(direction.ProfileScopeId, direction.CenterId, s.Resident, includeAuthorNames: true)).Cast<object>());
            Add(await new SqlSupervisionDirectory(TestDatabase.ConnectionFactory).FindEpisodeAsync(direction.ProfileScopeId, direction.CenterId, s.EventId));
            return reads;
        }
        var before = string.Concat(await ReadAllAsync());
        Assert.All(new[] { "uno", "dos", "tres", "cuatro", "siete", "ocho", "nueve", "diez" }, n => Assert.Contains($"{secret} {n}", before));
        var state = await StateAsync(s);

        if (afterClosing)
        {
            Fails(await Returns(s.Doctor).VoidAsync(await TargetAsync(s, s.Doctor), registered.Current.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true), ApplicationFailureCode.Conflict, "");
        }
        Done(await Returns(s.Doctor).VoidAsync(await TargetAsync(s, s.Doctor), registered.Current.RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));

        Assert.All(await ReadAllAsync(), read => Assert.DoesNotContain(secret, read));
        Assert.Equal(afterClosing ? state : "PROTOCOLO_URGENTE_MEDICO", await StateAsync(s));
        var timeline = await Directory.ListTimelineAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident);
        Assert.Equal([ReturnNoteKind.Vuelta, ReturnNoteKind.Valoracion, ReturnNoteKind.Pendiente],
            timeline.OfType<TimelineEntry.ReturnNoteVoided>().Where(v => v.Reason == EmergencyReturnAmendmentReason.ResidenteEquivocado && v.Profile == SystemProfile.Medicina)
                .Select(v => v.Kind).Order());
        Assert.Empty(timeline.OfType<TimelineEntry.EmergencyReturnRecorded>());
        // La fila se conserva en la base.
        Assert.Equal(2, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.vueltas_urgencias WHERE evento_id = @EventId AND que_hacer LIKE @like", new { s.EventId, like = secret + "%" }));
    }

    [Fact]
    public async Task AnuladaPorResidenteEquivocado_TampocoSaleEnElHistorialDeLaUnidadNueva()
    {
        const string secret = "TEXTO-DE-OTRA-PERSONA";
        var s = await SeedReferredAsync();
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput($"{secret} uno", null, null));
        Done(await Returns(s.Nurse).AddAssessmentAsync(await TargetAsync(s, s.Nurse), new ReturnAssessmentInput("Vigente.", null, null)));
        Done(await CloseAsync(s));
        var nurse = await HistorialTrasTrasladoTests.TransferToNewUnitAsync(admin, s.Resident);
        var declaration = await HistorialTrasTrasladoTests.DeclareHistoryAsync(nurse, s.Resident);
        async Task<string> ReadAsync() => JsonSerializer.Serialize<object>(new object?[]
        {
            (await Directory.FindAsync(nurse.ProfileScopeId, nurse.CenterId, s.EventId, transferDeclarationId: declaration))!.EmergencyReturn,
            (await Directory.ListTimelineAsync(nurse.ProfileScopeId, nurse.CenterId, s.Resident, transferDeclarationId: declaration)).Cast<object>().ToList(),
        });
        Assert.Contains(secret, await ReadAsync());

        Done(await Returns(s.Nurse).VoidAssessmentAsync(await TargetAsync(s, s.Nurse), (await Directory.FindAsync(
            nurse.ProfileScopeId, nurse.CenterId, s.EventId, transferDeclarationId: declaration))!.EmergencyReturn.Assessments[0].RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado));

        var after = await ReadAsync();
        Assert.DoesNotContain(secret, after);
        Assert.Contains("Vigente.", after);
    }

    [Theory]
    [InlineData(SystemProfile.Enfermeria)]
    [InlineData(SystemProfile.Medicina)]
    public async Task UnSeguimientoAnterior_SeRetomaConElPlanNuevo_YElProtocoloNoSeActivaOtraVez(SystemProfile lead)
    {
        var (nurse, mate, eventId) = await SeedOwnEventAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var who = lead == SystemProfile.Medicina ? doctor : nurse;
        var s = new Setup(nurse, mate, doctor, (await DetailAsync(nurse, eventId)).ResidentId, eventId) { Lead = who };
        var nursing = BuildService(nurse.ExternalSubject);
        var medicine = BuildMedicina(doctor.ExternalSubject);
        var saved = await StartAndSaveAsync(nurse, eventId);
        var later = CenterTime.Today.AddDays(3);
        async Task<ApplicationResult<int>> FollowAsync(DateOnly due) => lead == SystemProfile.Medicina
            ? await medicine.StartMedicalFollowUpAsync(new StartMedicalFollowUpCommand(doctor.ProfileScopeId, doctor.CenterId, eventId, await RevisionAsync(s), due, null, "Ver evolución.", null))
            : await nursing.StartFollowUpAsync(StartFollowUpCommand(nurse, eventId, await RevisionAsync(s), due));
        async Task<ApplicationResult<int>> ActivateAsync() => lead == SystemProfile.Medicina
            ? await medicine.ActivateUrgentProtocolAsync(ActivateCommand(doctor, eventId, await RevisionAsync(s)))
            : await nursing.ActivateUrgentProtocolAsync(ActivateCommand(nurse, eventId, await RevisionAsync(s)));
        if (lead == SystemProfile.Medicina)
        {
            Done(await nursing.EscalateClinicalEventAsync(EscalateCommand(nurse, eventId, saved)));
            await StartAndSaveMedicalAsync(doctor, eventId);
        }
        Done(await FollowAsync(CenterTime.Today));
        Done(await ActivateAsync());
        var sign = SignCommand(who, eventId, await RevisionAsync(s), Guid.NewGuid());
        Done(lead == SystemProfile.Medicina ? await medicine.SignReferralReportAsync(sign) : await nursing.SignReferralReportAsync(sign));
        await RegisterAsync(s, who);

        Fails(await ActivateAsync(), ApplicationFailureCode.Conflict, "registra un episodio nuevo");
        Done(await FollowAsync(later));

        Assert.Equal(lead == SystemProfile.Medicina ? "EN_SEGUIMIENTO_MEDICO" : "EN_SEGUIMIENTO", await StateAsync(s));
        var detail = (await FindAsync(s, who))!;
        var tracking = lead == SystemProfile.Medicina ? detail.Medical.FollowUp!.Tracking : detail.FollowUp!;
        Assert.Equal(later, tracking.DueDate);
        Assert.Equal(FollowUpActionType.Reprogramacion, Assert.Single(tracking.Actions).Type);
        Done(await CloseAsync(s));
    }

    [Fact]
    public async Task DespuesDeLaVuelta_LosDosPerfilesAnotanLlamadas_YLaLineaTemporalDiceCual()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        // En el protocolo solo la anota quien lo lleva.
        Assert.False((await BuildService(s.Nurse.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(s.Nurse, s.EventId, await RevisionAsync(s)))).Ok);
        await RegisterAsync(s, s.Nurse);

        Done(await BuildService(s.Nurse.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(s.Nurse, s.EventId, await RevisionAsync(s), contact: "Su hija")));
        Done(await BuildMedicina(s.Doctor.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(s.Doctor, s.EventId, await RevisionAsync(s), contact: "Su hijo")));

        var calls = (await Directory.ListTimelineAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident)).OfType<TimelineEntry.FamilyCallAttempted>();
        Assert.Equal([("Su hija", SystemProfile.Enfermeria), ("Su hijo", SystemProfile.Medicina)], calls.Select(c => (c.Contact, c.Profile!.Value)).Order());
        Assert.Equal("EN_VALORACION_MEDICA", await StateAsync(s));
    }

    [Fact]
    public async Task LasIndicacionesAnteriores_SiguenEnLasListasYSeCumplen_YSinCumplirFrenanElCierre()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        await RegisterAsync(s, s.Nurse);
        var nursing = BuildService(s.Nurse.ExternalSubject);
        async Task<IReadOnlyList<MedicalIndicationListItem>> ListAsync() =>
            (await nursing.ListPendingIndicationsAsync(new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!;

        var indication = Assert.Single(await ListAsync(), i => i.EventId == s.EventId).Indication;
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await CloseAsync(s)).Error?.Code);
        Task<ApplicationResult<int>> RecordAsync(int revision, bool? done) => nursing.RecordIndicationProgressAsync(
            new RecordIndicationProgressCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, indication.Id, revision, done));
        Assert.True((await RecordAsync(indication.Revision, null)).Ok);
        Assert.True((await RecordAsync(indication.Revision + 1, true)).Ok);

        Done(await CloseAsync(s));
        var detail = (await FindAsync(s, s.Nurse))!;
        Assert.False(detail.ClosedAfterReferral);
    }

    [Fact]
    public async Task ConElEpisodioAbiertoDespuesDeLaVuelta_NoSePuedeSuspender_LoCierraUnaPersona()
    {
        // Orlando, 2027-01-02: otro ingreso con el episodio abierto tras la vuelta; antes lo cierra una persona.
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Task<ApplicationResult<int>> SuspendAsync() => status.SuspendAsync(new SuspendResidentCommand(
            admin.ProfileScopeId, admin.CenterId, s.Resident, Guid.NewGuid(), "Hospital de referencia."));

        Assert.True((await status.PreviewSuspendAsync(admin.ProfileScopeId, admin.CenterId, s.Resident)).Value!.UnfinishedReferral);
        Assert.Equal(ApplicationResultRunner.SuspendUnfinishedReferralMessage, (await SuspendAsync()).Error?.Message);
        Assert.Equal("EN_VALORACION", await StateAsync(s));

        Done(await CloseAsync(s));
        Assert.Equal(0, Done(await SuspendAsync()));
        // Con el residente ya suspendido, lo anotado en el residente equivocado todavía se puede anular.
        var id = (await ReturnAsync(s)).Current!.RecordId;
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), id, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));
        Assert.True((await ReturnAsync(s)).Returns[0].WrongResident);
    }

    [Fact]
    public async Task Direccion_VeCuandoVolvio_SinElResumenNiLosPendientes()
    {
        var s = await SeedReferredAsync();
        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId);
        var supervision = new SqlSupervisionDirectory(TestDatabase.ConnectionFactory);
        async Task<DateTimeOffset?> ReturnedAtAsync() =>
            Assert.Single(await supervision.ListReferralsAsync(direction.ProfileScopeId, direction.CenterId), r => r.EventId == s.EventId).ReturnedAt;
        Assert.Null(await ReturnedAtAsync());

        await RegisterAsync(s, s.Nurse);
        await AddPendingAsync(s, s.Nurse);

        var returnedAt = (await ReturnAsync(s)).Current!.Current!.Content!.ArrivedAt;
        Assert.Equal(returnedAt, await ReturnedAtAsync());
        var episode = (await supervision.FindEpisodeAsync(direction.ProfileScopeId, direction.CenterId, s.EventId))!;
        var milestone = Assert.Single(episode.Milestones, m => m.Kind == SupervisionMilestoneKind.VueltaDeUrgencias);
        Assert.Equal((returnedAt, SystemProfile.Enfermeria), (milestone.At, milestone.Profile!.Value));

        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        Assert.Null(await ReturnedAtAsync());
    }

    [Fact]
    public async Task LaBaseDeDatos_NoDejaCambiarNiBorrarNada_NiMoverElEpisodioSinSuFila()
    {
        var s = await SeedReferredAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task RejectedAsync(string sql, string expected)
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(sql, new { s.EventId }));
            Assert.Contains(expected, error.Message);
        }
        const string leave = "UPDATE dbo.eventos_asistenciales SET estado_codigo = 'EN_VALORACION', revision = revision + 1 WHERE id = @EventId";
        await RejectedAsync(leave, "CLINICAL_EVENT_TRANSITION_INVALID");

        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        var pending = await AddPendingAsync(s, s.Nurse);
        Done(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), pending, ReturnPendingOutcome.Conseguido, null));
        foreach (var table in new[] { "vueltas_urgencias", "vueltas_urgencias_valoraciones", "vueltas_urgencias_pendientes", "vueltas_urgencias_pendientes_resueltos" })
        {
            await RejectedAsync($"UPDATE dbo.{table} SET registrado_en = SYSUTCDATETIME() WHERE evento_id = @EventId", "EMERGENCY_RETURN_IMMUTABLE");
            await RejectedAsync($"DELETE FROM dbo.{table} WHERE evento_id = @EventId", "EMERGENCY_RETURN_IMMUTABLE");
        }
        // Tampoco se regresa al protocolo sin la anulación de esta misma transacción.
        await RejectedAsync("UPDATE dbo.eventos_asistenciales SET estado_codigo = 'PROTOCOLO_URGENTE', revision = revision + 1 WHERE id = @EventId", "CLINICAL_EVENT_TRANSITION_INVALID");
        // Una anulación no puede llevar texto.
        await RejectedAsync("""
            INSERT INTO dbo.vueltas_urgencias (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, que_hacer, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), registro_id, 2, 'ANULACION', 'RESIDENTE_EQUIVOCADO', evento_id, residente_id, centro_id, 'Texto', perfil_codigo, registrado_por_cuenta_id, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias WHERE evento_id = @EventId
            """, "CK_vu_");
        // Ni una fila mezclar el episodio con otro residente.
        await RejectedAsync("""
            INSERT INTO dbo.vueltas_urgencias_pendientes (id, evento_id, residente_id, centro_id, que_falta, perfil_responsable_codigo, fecha_prevista, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT TOP (1) NEWID(), p.evento_id, other.id, p.centro_id, 'Algo', 'ENFERMERIA', SYSUTCDATETIME(), p.perfil_codigo, p.registrado_por_cuenta_id, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias_pendientes p JOIN dbo.residentes other ON other.id <> p.residente_id WHERE p.evento_id = @EventId
            """, "FK_vup_");
    }

    [Theory]
    [InlineData(ReturnNoteKind.Vuelta)]
    [InlineData(ReturnNoteKind.Valoracion)]
    [InlineData(ReturnNoteKind.Pendiente)]
    public async Task LoYaAnuladoPorOtroMotivo_SePuedeMarcarDespuesComoDeOtroResidente_YDejaDeVerse_SinTocarElEpisodio(ReturnNoteKind kind)
    {
        // Se anula porque estaba mal anotado o porque no había vuelto, y luego se descubre que era de otra persona: su texto no puede quedar visible para siempre.
        const string secret = "TEXTO-DE-OTRA-PERSONA";
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse, Input($"{secret} vuelta"), new ReturnAssessmentInput($"{secret} valoración", null, null));
        var pending = await AddPendingAsync(s, s.Nurse, what: $"{secret} pendiente");
        var first = await ReturnAsync(s);
        var id = kind switch { ReturnNoteKind.Vuelta => first.Current!.RecordId, ReturnNoteKind.Valoracion => first.Assessments[0].RecordId, _ => pending };
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), first.Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        // Entretanto ha vuelto de verdad, con su valoración y su pendiente.
        await RegisterAsync(s, s.Nurse, Input("Lo de verdad."), new ReturnAssessmentInput("Como siempre.", null, null));
        await AddPendingAsync(s, s.Nurse, what: "Pedir la cita.");
        async Task<string> ReadAsync() => JsonSerializer.Serialize<object>(new object?[]
        {
            await ReturnAsync(s), (await Directory.ListTimelineAsync(s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.Resident)).Cast<object>().ToList(),
        }, new JsonSerializerOptions { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        string[] texts = [$"{secret} vuelta", $"{secret} valoración", $"{secret} pendiente"];
        var before = await ReadAsync();
        Assert.All(texts, t => Assert.Contains(t, before));
        var (state, revision) = (await StateAsync(s), await RevisionAsync(s));

        async Task<ApplicationResult<int>> VoidAsync(EmergencyReturnAmendmentReason reason) => kind switch
        {
            ReturnNoteKind.Vuelta => await Returns(s.Doctor).VoidAsync(await TargetAsync(s, s.Doctor), id, reason, true),
            ReturnNoteKind.Valoracion => await Returns(s.Doctor).VoidAssessmentAsync(await TargetAsync(s, s.Doctor), id, reason),
            _ => await Returns(s.Doctor).VoidPendingAsync(await TargetAsync(s, s.Doctor), id, reason),
        };
        if (kind != ReturnNoteKind.Valoracion)
        {
            // Dos veces por el mismo motivo, no.
            Fails(await VoidAsync(kind == ReturnNoteKind.Vuelta ? EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto : EmergencyReturnAmendmentReason.DatoMalAnotado),
                ApplicationFailureCode.Conflict, "ya no admite esto");
        }
        Assert.Equal(revision + 1, Done(await VoidAsync(EmergencyReturnAmendmentReason.ResidenteEquivocado)));

        var after = await ReadAsync();
        Assert.All(texts, t => Assert.Equal(t != texts[(int)kind], after.Contains(t)));
        // Lo de verdad sigue vigente, el episodio no se mueve y Medicina sigue teniendo la vuelta por revisar.
        var detail = (await FindAsync(s, s.Doctor))!;
        Assert.Equal((state, "Lo de verdad."), (await StateAsync(s), detail.EmergencyReturn.Current!.Current!.Content!.WhatToDo));
        Assert.Equal("Como siempre.", Assert.Single(detail.EmergencyReturn.Assessments, a => a.Current is not null).Current!.Content!.UsualState);
        Assert.Equal("Pedir la cita.", Assert.Single(detail.EmergencyReturn.OpenPendings).Item!.What);
        Assert.True(detail.ReturnPendingMedicalReview);
        Assert.Contains((await NoticesAsync(s.Doctor)).Unreviewed, u => u.EventId == s.EventId);
        Assert.Equal(EmergencyReturnAmendmentReason.ResidenteEquivocado, detail.EmergencyReturn.VoidReason(kind, id));
        Fails(await VoidAsync(EmergencyReturnAmendmentReason.ResidenteEquivocado), ApplicationFailureCode.Conflict, "ya no admite esto");
    }

    [Fact]
    public async Task AnularLaVueltaPorResidenteEquivocadoConElResto_AlcanzaTambienLoQueYaEstabaAnulado()
    {
        const string secret = "TEXTO-DE-OTRA-PERSONA";
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse, Input(secret));
        var pending = await AddPendingAsync(s, s.Nurse, what: secret);
        Done(await Returns(s.Nurse).VoidPendingAsync(await TargetAsync(s, s.Nurse), pending, EmergencyReturnAmendmentReason.DatoMalAnotado));
        Assert.Equal(secret, (await ReturnAsync(s)).Pendings[0].Item!.What);

        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));

        var detail = await ReturnAsync(s);
        Assert.True(detail.Returns[0].WrongResident);
        Assert.True(detail.Pendings[0].WrongResident);
        Assert.Null(detail.Pendings[0].Item);
        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(s));
    }

    [Fact]
    public async Task AnularLaVuelta_UnaLlamadaNoImpideRegresarAlProtocolo_YUnaIndicacionNuevaSi()
    {
        // Una llamada vale igual en el protocolo; una indicación ya es conducta de Medicina después de la vuelta.
        var called = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(called, called.Nurse);
        Done(await BuildService(called.Nurse.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(called.Nurse, called.EventId, await RevisionAsync(called))));
        async Task VoidAsync(Setup s) => Done(await Returns(s.Nurse).VoidAsync(
            await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        await VoidAsync(called);
        Assert.Equal("PROTOCOLO_URGENTE_MEDICO", await StateAsync(called));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.intentos_llamada_familia WHERE evento_id = @EventId", new { called.EventId }));

        var indicated = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(indicated, indicated.Nurse);
        Done(await BuildMedicina(indicated.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(indicated.Doctor, indicated.EventId, await RevisionAsync(indicated))));
        await VoidAsync(indicated);
        Assert.Equal("CON_INDICACION_PENDIENTE", await StateAsync(indicated));
        Assert.True((await FindAsync(indicated, indicated.Nurse))!.CanRegisterReturn);
    }

    [Fact]
    public async Task ConElEpisodioCerradoOSinInformeFirmado_NoSeAnotaNiSeCorrigeNada()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        var pending = await AddPendingAsync(s, s.Nurse);
        Done(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), pending, ReturnPendingOutcome.Conseguido, null));
        Done(await CloseAsync(s));
        var detail = await ReturnAsync(s);
        var (vuelta, valoracion) = (detail.Current!.RecordId, detail.Assessments[0].RecordId);
        var (service, revision) = (Returns(s.Nurse), await RevisionAsync(s));
        var target = await TargetAsync(s, s.Nurse);
        foreach (var result in new[]
        {
            await service.RegisterAsync(target, Input(), NoAssessment), await service.CorrectAsync(target, vuelta, Input("Otra cosa.")),
            await service.AddAssessmentAsync(target, new ReturnAssessmentInput("Peor.", null, null)),
            await service.CorrectAssessmentAsync(target, valoracion, new ReturnAssessmentInput("Peor.", null, null)),
            await service.AddPendingAsync(target, "Algo.", SystemProfile.Enfermeria, CenterTime.Today, null),
            await service.ResolvePendingAsync(target, pending, ReturnPendingOutcome.Conseguido, null),
            await service.VoidAsync(target, vuelta, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true),
            await service.VoidPendingAsync(target, pending, EmergencyReturnAmendmentReason.DatoMalAnotado),
        })
        {
            Fails(result, ApplicationFailureCode.Conflict, "");
        }
        Assert.Equal(("CERRADO", revision), (await StateAsync(s), await RevisionAsync(s)));
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.vueltas_urgencias WHERE evento_id = @EventId", new { s.EventId }));

        // Cerrado sin haber registrado la vuelta: ya no se registra.
        var closed = await SeedReferredAsync();
        Done(await CloseAsync(closed));
        Fails(await Returns(closed.Nurse).RegisterAsync(await TargetAsync(closed, closed.Nurse), Input(), NoAssessment), ApplicationFailureCode.Conflict, "");

        // Y con el protocolo activo sin informe, tampoco: todavía no se ha derivado.
        var (nurse, mate, eventId) = await SeedOwnEventAsync();
        Done(await BuildService(nurse.ExternalSubject).ActivateUrgentProtocolAsync(ActivateCommand(nurse, eventId, await StartAndSaveAsync(nurse, eventId))));
        var unsigned = new Setup(nurse, mate, nurse, default!, eventId) { Lead = nurse };
        Fails(await Returns(nurse).RegisterAsync(await TargetAsync(unsigned, nurse), Input(), NoAssessment), ApplicationFailureCode.InvalidInput, "Revisa los datos");
        Assert.Equal("PROTOCOLO_URGENTE", await StateAsync(unsigned));
    }

    [Fact]
    public async Task OtraUnidad_ResidenteRestringidoOAmbitoRevocado_NiEscribenNiVenAvisos()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse);
        await AddPendingAsync(s, s.Nurse);
        Assert.NotEmpty((await NoticesAsync(s.Nurse)).Pendings);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        var elsewhere = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, await AdministracionResidentesTests.AddUnitAsync(s.Nurse.CenterId));
        var restricted = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, s.Nurse.UnitId);
        var other = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente De Otra Persona");
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ScopeId, @CenterId, @ResidentId, SYSUTCDATETIME(), @AccountId)
            """, new { ScopeId = restricted.ProfileScopeId, CenterId = s.Nurse.CenterId.Value, ResidentId = other.Value, AccountId = admin.AccountId.Value });
        var revoked = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, s.Nurse.CenterId, s.Nurse.UnitId);
        await connection.ExecuteAsync(
            "UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @AccountId WHERE id = @Id",
            new { Id = revoked.ProfileScopeId, AccountId = admin.AccountId.Value });
        var (vuelta, revision) = ((await ReturnAsync(s)).Current!.RecordId, await RevisionAsync(s));

        foreach (var who in new[] { elsewhere, restricted, revoked })
        {
            var target = await TargetAsync(s, who);
            foreach (var result in new[]
            {
                await Returns(who).CorrectAsync(target, vuelta, Input("Otra cosa.")),
                await Returns(who).AddPendingAsync(target, "Algo.", SystemProfile.Enfermeria, CenterTime.Today, null),
                await Returns(who).VoidAsync(target, vuelta, EmergencyReturnAmendmentReason.ResidenteEquivocado, true),
            })
            {
                Assert.Equal(ApplicationFailureCode.AccessDenied, result.Error?.Code);
            }
        }
        Assert.Equal(revision, await RevisionAsync(s));
        foreach (var who in new[] { elsewhere, restricted })
        {
            var notices = await NoticesAsync(who);
            Assert.Empty(notices.Pendings);
            Assert.Empty(notices.Unreviewed);
        }
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Returns(revoked).ListNoticesAsync(revoked.ProfileScopeId, revoked.CenterId)).Error?.Code);
    }

    [Fact]
    public async Task TrasUnTraslado_LosPendientesYElAvisoPasanALaUnidadNueva_PorOrdenDeVencimiento()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        await RegisterAsync(s, s.Nurse);
        var today = CenterTime.Today;
        foreach (var time in new TimeOnly?[] { null, new(18, 30), new(9, 0) })
        {
            Done(await Returns(s.Nurse).AddPendingAsync(await TargetAsync(s, s.Nurse), "Conseguir el informe.", SystemProfile.Enfermeria, today, time));
        }

        var nurse = await HistorialTrasTrasladoTests.TransferToNewUnitAsync(admin, s.Resident);

        // El mismo día, primero los que tienen hora.
        var notices = await NoticesAsync(nurse);
        Assert.Equal([new TimeOnly(9, 0), new TimeOnly(18, 30), null], notices.Pendings.Select(p => p.DueTime));
        Assert.Single(notices.Unreviewed, u => u.EventId == s.EventId);
        foreach (var who in new[] { s.Nurse, s.Doctor })
        {
            Assert.Empty((await NoticesAsync(who)).Pendings);
            Assert.Empty((await NoticesAsync(who)).Unreviewed);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Returns(who).AddAssessmentAsync(await TargetAsync(s, who), new ReturnAssessmentInput("Algo.", null, null))).Error?.Code);
        }
        var pending = (await ReturnAsync(s, nurse)).Pendings[0].Id;
        Done(await Returns(nurse).ResolvePendingAsync(await TargetAsync(s, nurse), pending, ReturnPendingOutcome.Conseguido, null));
    }

    [Fact]
    public async Task SiFalleceConUnPendienteAbierto_ElEpisodioSeCierra_YElPendienteNoPareceResueltoNiSaleEnElInicio()
    {
        // La baja por fallecimiento cierra el episodio como siempre (Bloque Q); el pendiente queda sin resolver (dpo-residapp, apartado 8).
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        var pending = await AddPendingAsync(s, s.Nurse);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);

        var died = await EstadoResidenteTests.Build(admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            admin.ProfileScopeId, admin.CenterId, s.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));

        Assert.True(died.Ok, died.Error?.Message);
        Assert.Equal("CERRADO", await StateAsync(s));
        Assert.Empty((await NoticesAsync(s.Nurse)).Pendings);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.vueltas_urgencias_pendientes_resueltos WHERE pendiente_id = @pending", new { pending }));
        Assert.False((await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), pending, ReturnPendingOutcome.Conseguido, null)).Ok);
    }

    [Fact]
    public async Task LasIndicaciones_SiguenEnLaListaDeMedicina_DespuesDeLaVueltaYAlCerrarEnfermeria_YSinVueltaNo()
    {
        async Task<IReadOnlyList<MedicalIndicationListItem>> ListAsync(Setup s) => [.. (await BuildMedicina(s.Doctor.ExternalSubject).ListMedicalIndicationsAsync(
            new ListMedicalIndicationsCommand(s.Doctor.ProfileScopeId, s.Doctor.CenterId))).Value!.Where(i => i.EventId == s.EventId)];

        // La de antes de derivar no desaparece porque el episodio vuelva a la valoración médica.
        var s = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        Assert.Single(await ListAsync(s));
        await RegisterAsync(s, s.Nurse);
        Assert.Equal(ClinicalEventStatus.EnValoracionMedica, Assert.Single(await ListAsync(s)).EventStatus);

        // Enfermería no puede cumplirla y cierra: Medicina tiene que seguir viendo esa incidencia, que no ha visto al cerrar.
        Done(await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, await RevisionAsync(s))));
        var nursing = BuildService(s.Nurse.ExternalSubject);
        foreach (var indication in (await ListAsync(s)).Select(i => i.Indication))
        {
            Assert.True((await nursing.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, indication.Id, indication.Revision, null))).Ok);
            Assert.True((await nursing.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, indication.Id, indication.Revision + 1, false, "No hay material."))).Ok);
        }
        Done(await nursing.RecordFamilyCallAttemptAsync(CallCommand(s.Nurse, s.EventId, await RevisionAsync(s))));
        Done(await nursing.CloseClinicalEventAsync(CloseCommand(s.Nurse, s.EventId, await RevisionAsync(s), Guid.NewGuid(),
            FamilyCommunicationDecision.Preparar, FamilyCommunicationType.Relevante, "Ha vuelto de Urgencias y está tranquilo (prueba de la vuelta).")));
        Assert.Equal([MedicalIndicationStatus.NoRealizada, MedicalIndicationStatus.NoRealizada], (await ListAsync(s)).Select(i => i.Indication.Status));

        // Cerrado sin volver, salen de las listas (CJ, 2026-12-19); lo mismo si la vuelta era de otro residente.
        var left = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        Done(await CloseAsync(left));
        Assert.Empty(await ListAsync(left));
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));
        Assert.Empty(await ListAsync(s));
    }

    [Fact]
    public async Task ElAvisoDeRevision_VuelveConUnaCorreccionDeEnfermeria_ONoSiCorrigeMedicina_YVuelveSiSeAnulaLaValoracionMedica()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse);
        var vuelta = (await ReturnAsync(s)).Current!.RecordId;
        async Task ExpectAsync(bool pending)
        {
            Assert.Equal(pending, (await NoticesAsync(s.Doctor)).Unreviewed.Any(u => u.EventId == s.EventId));
            Assert.Equal(pending, (await FindAsync(s, s.Doctor))!.ReturnPendingMedicalReview);
        }

        Done(await Returns(s.Doctor).AddAssessmentAsync(await TargetAsync(s, s.Doctor), new ReturnAssessmentInput("Como siempre.", null, null)));
        await ExpectAsync(false);
        Done(await Returns(s.Doctor).VoidAssessmentAsync(await TargetAsync(s, s.Doctor), (await ReturnAsync(s)).Assessments[0].RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado));
        await ExpectAsync(true);
        Done(await Returns(s.Doctor).AddAssessmentAsync(await TargetAsync(s, s.Doctor), new ReturnAssessmentInput("Como siempre.", null, null)));
        Done(await Returns(s.Nurse).CorrectAsync(await TargetAsync(s, s.Nurse), vuelta, Input("Curar cada 24 horas.")));
        await ExpectAsync(true);
        Done(await Returns(s.Doctor).CorrectAsync(await TargetAsync(s, s.Doctor), vuelta, Input("Curar cada 12 horas.")));
        await ExpectAsync(false);
    }

    [Fact]
    public async Task AlRegistrarLaVuelta_ElEpisodioSaleDeLosProtocolosUrgentes_YVuelveSiSeAnula_ConSuFirmaDeEntonces()
    {
        // De esa lista sale el aviso de la derivación de más de 24 horas sin cerrar.
        var s = await SeedReferredAsync();
        async Task<UrgentProtocolSummary?> ListedAsync() => (await BuildService(s.Nurse.ExternalSubject).ListUrgentProtocolsAsync(
            new ListUrgentProtocolsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!.SingleOrDefault(p => p.EventId == s.EventId);
        var signedAt = (await ListedAsync())!.ReferralSignedAt;
        Assert.NotNull(signedAt);

        await RegisterAsync(s, s.Nurse);
        Assert.Null(await ListedAsync());

        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        Assert.Equal(signedAt, (await ListedAsync())!.ReferralSignedAt);
    }

    [Fact]
    public async Task Direccion_TrasCorregirLaVuelta_VeLaHoraNueva_YSiEraDeOtroResidente_Ninguna()
    {
        var s = await SeedReferredAsync();
        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId);
        var supervision = new SqlSupervisionDirectory(TestDatabase.ConnectionFactory);
        async Task<(DateTimeOffset? List, DateTimeOffset? Episode)> SeenAsync() => (
            Assert.Single(await supervision.ListReferralsAsync(direction.ProfileScopeId, direction.CenterId), r => r.EventId == s.EventId).ReturnedAt,
            (await supervision.FindEpisodeAsync(direction.ProfileScopeId, direction.CenterId, s.EventId))!.Milestones.SingleOrDefault(m => m.Kind == SupervisionMilestoneKind.VueltaDeUrgencias)?.At);
        await RegisterAsync(s, s.Nurse);
        var vuelta = (await ReturnAsync(s)).Current!.RecordId;
        var corrected = DateTimeOffset.UtcNow.AddMinutes(3);

        Done(await Returns(s.Nurse).CorrectAsync(await TargetAsync(s, s.Nurse), vuelta, Input(arrivedAt: corrected)));

        var (list, episode) = await SeenAsync();
        Assert.True((list!.Value - corrected).Duration() < TimeSpan.FromSeconds(1));
        Assert.Equal(list, episode);
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), vuelta, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));
        Assert.Equal((null, null), await SeenAsync());
    }

    [Fact]
    public async Task CadaPasoDeUnPendienteYLaAnulacionDeUnaValoracion_DejanSuAuditoriaSinTexto()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        var pending = await AddPendingAsync(s, s.Nurse);
        Done(await Returns(s.Mate).ResolvePendingAsync(await TargetAsync(s, s.Mate), pending, ReturnPendingOutcome.NoConseguido, "No lo tienen."));
        Done(await Returns(s.Mate).VoidPendingAsync(await TargetAsync(s, s.Mate), pending, EmergencyReturnAmendmentReason.ResidenteEquivocado));
        var assessment = (await ReturnAsync(s)).Assessments[0].RecordId;
        Done(await Returns(s.Mate).VoidAssessmentAsync(await TargetAsync(s, s.Mate), assessment, EmergencyReturnAmendmentReason.ResidenteEquivocado));

        foreach (var (resource, action, who) in new[]
        {
            (pending, "RETURN_PENDING_OPEN", s.Nurse), (pending, "RETURN_PENDING_RESOLVE", s.Mate), (pending, "RETURN_PENDING_VOID", s.Mate), (assessment, "RETURN_ASSESSMENT_VOID", s.Mate),
        })
        {
            Assert.Equal(1, await CountAuditAsync(resource, action));
            Assert.Equal(1, await ScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK)
                 WHERE residente_id = @Resident AND accion_codigo = @action AND cuenta_id = @Account AND justificacion IS NULL
                """, new { Resident = s.Resident.Value, action, Account = who.AccountId.Value }));
        }
    }

    [Fact]
    public async Task LaBaseDeDatos_TampocoAdmiteAnotarCerradoOSuspendido_NiOtroAutor_NiNadaDetrasDeUnaAnulacion()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse, assessment: new ReturnAssessmentInput("Como siempre.", null, null));
        var pending = await AddPendingAsync(s, s.Nurse);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task RejectedAsync(string sql, string expected)
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(sql, new { s.EventId, Mate = s.Mate.AccountId.Value }));
            Assert.Contains(expected, error.Message);
        }
        static string Assess(int number, string action, string? reason, string? text, string account = "registrado_por_cuenta_id") => $"""
            INSERT INTO dbo.vueltas_urgencias_valoraciones (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, estado_habitual, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), registro_id, {number}, '{action}', {(reason is null ? "NULL" : $"'{reason}'")}, evento_id, residente_id, centro_id, {(text is null ? "NULL" : $"'{text}'")}, perfil_codigo, {account}, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias_valoraciones WHERE evento_id = @EventId AND numero = 1
            """;
        static string Void(int number, string reason) => $"""
            INSERT INTO dbo.vueltas_urgencias (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), registro_id, {number}, 'ANULACION', '{reason}', evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias WHERE evento_id = @EventId AND numero = 1
            """;
        static string Close(string outcome, string? reason) => $"""
            INSERT INTO dbo.vueltas_urgencias_pendientes_resueltos (id, pendiente_id, evento_id, residente_id, centro_id, resultado_codigo, motivo_codigo, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), id, evento_id, residente_id, centro_id, '{outcome}', {(reason is null ? "NULL" : $"'{reason}'")}, perfil_codigo, registrado_por_cuenta_id, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias_pendientes WHERE evento_id = @EventId
            """;
        static string Pend(string responsible) => $"""
            INSERT INTO dbo.vueltas_urgencias_pendientes (id, evento_id, residente_id, centro_id, que_falta, perfil_responsable_codigo, fecha_prevista, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), evento_id, residente_id, centro_id, 'Algo', '{responsible}', SYSUTCDATETIME(), perfil_codigo, registrado_por_cuenta_id, SYSUTCDATETIME()
              FROM dbo.vueltas_urgencias WHERE evento_id = @EventId AND numero = 1
            """;
        const string rejected = "EMERGENCY_RETURN_NOT_APPLICABLE";

        // El responsable es un perfil de los dos; una valoración solo la corrige su autor y las cadenas no se saltan números.
        await RejectedAsync(Pend("AUXILIAR"), "CK_vup_responsable");
        await RejectedAsync(Assess(2, "CORRECCION", "DATO_MAL_ANOTADO", "Peor.", "@Mate"), rejected);
        await RejectedAsync(Assess(3, "CORRECCION", "DATO_MAL_ANOTADO", "Peor."), rejected);

        // Detrás de una anulación solo cabe la de residente equivocado, y una vez.
        await connection.ExecuteAsync(Assess(2, "ANULACION", "TODAVIA_NO_HABIA_VUELTO", null), new { s.EventId });
        await RejectedAsync(Assess(3, "CORRECCION", "DATO_MAL_ANOTADO", "Peor."), rejected);
        await RejectedAsync(Assess(3, "ANULACION", "TODAVIA_NO_HABIA_VUELTO", null), rejected);
        await connection.ExecuteAsync(Assess(3, "ANULACION", "RESIDENTE_EQUIVOCADO", null), new { s.EventId });
        await RejectedAsync(Assess(4, "ANULACION", "RESIDENTE_EQUIVOCADO", null), rejected);
        await connection.ExecuteAsync(Close("ANULADO", "DATO_MAL_ANOTADO"), new { s.EventId });
        await RejectedAsync(Close("CONSEGUIDO", null), rejected);
        await RejectedAsync(Close("ANULADO", "TODAVIA_NO_HABIA_VUELTO"), rejected);
        await connection.ExecuteAsync(Close("ANULADO", "RESIDENTE_EQUIVOCADO"), new { s.EventId });
        await RejectedAsync(Close("ANULADO", "RESIDENTE_EQUIVOCADO"), "UX_vupr_anulado");
        Assert.True((await ReturnAsync(s)).Pendings.Single(p => p.Id == pending).WrongResident);

        // Cerrado y suspendido, lo mismo: nada, salvo residente equivocado.
        Done(await CloseAsync(s));
        await RejectedAsync(Pend("ENFERMERIA"), rejected);
        await RejectedAsync(Void(2, "TODAVIA_NO_HABIA_VUELTO"), rejected);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        Assert.True((await EstadoResidenteTests.Build(admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            admin.ProfileScopeId, admin.CenterId, s.Resident, Guid.NewGuid(), "Hospital de referencia."))).Ok);
        await RejectedAsync(Pend("ENFERMERIA"), "RESIDENT_SUSPENDED");
        await RejectedAsync(Void(2, "TODAVIA_NO_HABIA_VUELTO"), "RESIDENT_SUSPENDED");
        await connection.ExecuteAsync(Void(2, "RESIDENTE_EQUIVOCADO"), new { s.EventId });
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task CerrarMientrasOtraPersonaAnotaUnPendiente_SoloGanaUna_YNuncaQuedaCerradoConElPendienteAbierto()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var s = await SeedReferredAsync();
            await RegisterAsync(s, s.Nurse);
            Done(await BuildService(s.Nurse.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(s.Nurse, s.EventId, await RevisionAsync(s))));
            var target = await TargetAsync(s, s.Mate);

            var results = await Task.WhenAll(
                Task.Run(() => CloseAsync(s)),
                Task.Run(() => Returns(s.Mate).AddPendingAsync(target, "Conseguir el informe.", SystemProfile.Enfermeria, CenterTime.Today, null)));

            Assert.Single(results, r => r.Ok);
            Assert.Equal(results[0].Ok ? ("CERRADO", 0) : ("EN_VALORACION", 1), (await StateAsync(s), (await ReturnAsync(s)).OpenPendings.Count));
        }
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task DosPersonasRegistranLaVueltaALaVez_SoloSeGuardaUna()
    {
        var s = await SeedReferredAsync();
        var (nurse, mate) = (await TargetAsync(s, s.Nurse), await TargetAsync(s, s.Mate));

        var results = await Task.WhenAll(
            Task.Run(() => Returns(s.Nurse).RegisterAsync(nurse, Input("Primera."), NoAssessment)),
            Task.Run(() => Returns(s.Mate).RegisterAsync(mate, Input("Segunda."), NoAssessment)));

        Assert.Equal(ApplicationFailureCode.Conflict, Assert.Single(results, r => !r.Ok).Error!.Code);
        Assert.Single(results, r => r.Ok);
        Assert.Single((await ReturnAsync(s)).Returns);
    }

    internal sealed class Identity(string externalSubject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
            Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
    }
}
