using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;
using static ResidApp.IntegrationTests.MedicinaApplicationServiceTests;
using static ResidApp.IntegrationTests.VueltaUrgenciasTests;

namespace ResidApp.IntegrationTests;

/// <summary>Entrega 2 de la vuelta de Urgencias (CJ, 2026-12-30, 2.2 y 2.4; plan aprobado por Orlando el 2027-01-02; script 0149; dpo-residapp, 2027-01-02, condiciones 20
/// a 27): la indicación que se hizo en el hospital y el episodio que se registra por otra urgencia. Cada prueba crea su centro.</summary>
public class HospitalYEpisodioEnlazadoTests
{
    private const string MarkNotApplicable = "la indicación ha cambiado y ya no admite esto";
    private const string LinkNotApplicable = "ya no se puede enlazar con el episodio del que venías";

    /// <summary>Un episodio de Medicina con una indicación de antes de derivar, ya leída, y la vuelta registrada por Enfermería.</summary>
    private static async Task<(Setup S, Guid IndicationId)> SeedReadIndicationAsync(bool registerReturn = true)
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        if (registerReturn)
        {
            await RegisterAsync(s, s.Nurse);
        }
        var indication = await IndicationAsync(s);
        Done(await ProgressAsync(s, indication, null));
        return (s, indication.Id);
    }

    private static async Task<MedicalIndicationSummary> IndicationAsync(Setup s, SeededProfile? who = null) =>
        Assert.Single((await FindAsync(s, who ?? s.Nurse))!.Medical.Indications);

    private static Task<ApplicationResult<int>> ProgressAsync(Setup s, MedicalIndicationSummary indication, bool? done) =>
        BuildService(s.Nurse.ExternalSubject).RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
            s.Nurse.ProfileScopeId, s.Nurse.CenterId, s.EventId, indication.Id, indication.Revision, done, done == false ? "No ha podido hacerse." : null));

    private static async Task<ApplicationResult<int>> MarkAsync(
        Setup s, SeededProfile who, Guid indicationId, HospitalTestSource? source = HospitalTestSource.InformeDelHospital, DateOnly? date = null) =>
        await Returns(who).MarkDoneInHospitalAsync(await TargetAsync(s, who), indicationId, source, date);

    private static async Task<ApplicationResult<int>> UnmarkAsync(Setup s, SeededProfile who, Guid indicationId) =>
        await Returns(who).VoidHospitalMarkAsync(await TargetAsync(s, who), indicationId);

    private static async Task<IReadOnlyList<MedicalIndicationListItem>> PendingListAsync(Setup s) =>
        (await BuildService(s.Nurse.ExternalSubject).ListPendingIndicationsAsync(new ListPendingIndicationsCommand(s.Nurse.ProfileScopeId, s.Nurse.CenterId))).Value!;

    private static Task<IReadOnlyList<TimelineEntry>> TimelineAsync(Setup s, SeededProfile? who = null) =>
        VueltaUrgenciasTests.Directory.ListTimelineAsync((who ?? s.Nurse).ProfileScopeId, s.Nurse.CenterId, s.Resident);

    private static async Task SuspendAsync(Setup s)
    {
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        Done(await EstadoResidenteTests.Build(admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            admin.ProfileScopeId, admin.CenterId, s.Resident, Guid.NewGuid(), "Hospital de referencia.")));
    }

    // ---- «Realizada en el hospital» ----

    [Theory]
    [InlineData(HospitalTestSource.InformeDelHospital, true)]
    [InlineData(HospitalTestSource.LlamadaAlHospital, false)]
    public async Task MarcadaEnElHospital_QuedaHechaConSuFuenteYSuDia_YNoFrenaElCierre(HospitalTestSource source, bool knownDay)
    {
        var (s, id) = await SeedReadIndicationAsync();
        Assert.True((await IndicationAsync(s)).CanMarkDoneInHospital);
        DateOnly? day = knownDay ? CenterTime.Today : null;

        Done(await MarkAsync(s, s.Nurse, id, source, day));

        foreach (var (who, mine) in new[] { (s.Nurse, true), (s.Mate, false), (s.Doctor, false) })
        {
            var indication = await IndicationAsync(s, who);
            Assert.Equal((MedicalIndicationStatus.Realizada, false), (indication.Status, indication.CanMarkDoneInHospital));
            Assert.Equal((new HospitalTest(source, day), SystemProfile.Enfermeria, mine), (indication.Hospital!.Test, indication.Hospital.Profile, indication.Hospital.ByCurrentAccount));
            Assert.Null(indication.Hospital.Void);
        }
        Assert.DoesNotContain(await PendingListAsync(s), i => i.EventId == s.EventId);
        Assert.Equal(1, await CountAuditAsync(id, "HOSPITAL_MARK_REGISTER"));
        // La línea temporal la cuenta una vez, con su fuente.
        var timeline = await TimelineAsync(s);
        var entry = Assert.Single(timeline.OfType<TimelineEntry.IndicationDoneInHospital>());
        Assert.Equal((new HospitalTest(source, day), false, SystemProfile.Enfermeria), (entry.Test, entry.VoidedLater, entry.Profile!.Value));
        Assert.Empty(timeline.OfType<TimelineEntry.IndicationResolved>());

        Done(await CloseAsync(s));
    }

    [Fact]
    public async Task SoloSeMarcaLoQueCorresponde_YLoQueNoValeNoDejaNada()
    {
        var (s, id) = await SeedReadIndicationAsync(registerReturn: false);
        // Todavía no consta que haya vuelto.
        Assert.False((await IndicationAsync(s)).CanMarkDoneInHospital);
        Fails(await MarkAsync(s, s.Nurse, id), ApplicationFailureCode.Conflict, "ya no admite esto");
        await RegisterAsync(s, s.Nurse);

        Fails(await MarkAsync(s, s.Nurse, id, source: null), ApplicationFailureCode.InvalidInput, "cómo consta");
        Fails(await MarkAsync(s, s.Nurse, id, date: CenterTime.Today.AddDays(-1)), ApplicationFailureCode.InvalidInput, "día");
        Fails(await MarkAsync(s, s.Nurse, id, date: CenterTime.Today.AddDays(1)), ApplicationFailureCode.InvalidInput, "día");
        Fails(await MarkAsync(s, s.Nurse, Guid.NewGuid()), ApplicationFailureCode.Conflict, MarkNotApplicable);
        // Resolver una indicación es de Enfermería: ni Medicina ni Auxiliar.
        Fails(await MarkAsync(s, s.Doctor, id), ApplicationFailureCode.AccessDenied, "");
        var aide = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, s.Nurse.CenterId, s.Nurse.UnitId);
        Fails(await MarkAsync(s, aide, id), ApplicationFailureCode.AccessDenied, "");
        // La de otro episodio, tampoco, aunque se pida con este.
        var (other, otherId) = await SeedReadIndicationAsync();
        Fails(await MarkAsync(s, s.Nurse, otherId), ApplicationFailureCode.Conflict, MarkNotApplicable);
        Fails(await Returns(other.Nurse).MarkDoneInHospitalAsync(await TargetAsync(s, other.Nurse), id, HospitalTestSource.Otra, null), ApplicationFailureCode.AccessDenied, "");

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_hospital WHERE evento_id = @EventId", new { s.EventId }));
        Assert.Equal(MedicalIndicationStatus.Leida, (await IndicationAsync(s)).Status);

        // Con la pantalla abierta desde antes de otro cambio, no se guarda.
        var stale = await TargetAsync(s, s.Nurse);
        await AddPendingAsync(s, s.Nurse);
        Fails(await Returns(s.Nurse).MarkDoneInHospitalAsync(stale, id, HospitalTestSource.Otra, null), ApplicationFailureCode.Conflict, "");
        Done(await MarkAsync(s, s.Mate, id, date: CenterTime.Today));
        Fails(await MarkAsync(s, s.Nurse, id), ApplicationFailureCode.Conflict, MarkNotApplicable);
    }

    [Fact]
    public async Task SinLeerODespuesDeLaDerivacion_NoSeOfreceNiSeGuarda()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        await RegisterAsync(s, s.Nurse);
        var unread = await IndicationAsync(s);
        Assert.False(unread.CanMarkDoneInHospital);
        Fails(await MarkAsync(s, s.Nurse, unread.Id), ApplicationFailureCode.Conflict, MarkNotApplicable);

        Done(await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, await RevisionAsync(s), "Analítica de control.")));
        var after = (await FindAsync(s, s.Nurse))!.Medical.Indications.Single(i => i.Text == "Analítica de control.");
        Done(await ProgressAsync(s, after, null));
        Assert.False((await FindAsync(s, s.Nurse))!.Medical.Indications.Single(i => i.Id == after.Id).CanMarkDoneInHospital);
        Fails(await MarkAsync(s, s.Nurse, after.Id), ApplicationFailureCode.Conflict, MarkNotApplicable);
    }

    [Fact]
    public async Task AnularLaMarca_ConElEpisodioAbierto_LaDejaPendienteOtraVez_YLoQueSePongaDespuesEsLoQueSeVe()
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await MarkAsync(s, s.Nurse, id, date: CenterTime.Today));
        Fails(await UnmarkAsync(s, s.Doctor, id), ApplicationFailureCode.AccessDenied, "");

        // La anula otra persona de Enfermería, sin motivo.
        Done(await UnmarkAsync(s, s.Mate, id));

        var pending = Assert.Single(await PendingListAsync(s), i => i.EventId == s.EventId).Indication;
        Assert.Equal((MedicalIndicationStatus.Leida, (DateTimeOffset?)null, (HospitalMark?)null, true), (pending.Status, pending.ResolvedAt, pending.Hospital, pending.CanMarkDoneInHospital));
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await CloseAsync(s)).Error?.Code);
        Assert.Equal(1, await CountAuditAsync(id, "HOSPITAL_MARK_VOID"));
        var timeline = await TimelineAsync(s);
        Assert.True(Assert.Single(timeline.OfType<TimelineEntry.IndicationDoneInHospital>()).VoidedLater);
        Assert.Equal(SystemProfile.Enfermeria, Assert.Single(timeline.OfType<TimelineEntry.HospitalMarkVoided>()).RecordedBy);
        Fails(await UnmarkAsync(s, s.Nurse, id), ApplicationFailureCode.Conflict, MarkNotApplicable);

        // Se puede volver a marcar y a anular, y al final hacerla aquí: manda la resolución normal, y esa ya no se deshace anulando una marca (condición 22).
        Done(await MarkAsync(s, s.Mate, id, HospitalTestSource.Otra));
        Assert.Equal(HospitalTestSource.Otra, (await IndicationAsync(s)).Hospital!.Test.Source);
        Done(await UnmarkAsync(s, s.Nurse, id));
        Done(await ProgressAsync(s, await IndicationAsync(s), true));
        var done = await IndicationAsync(s);
        Assert.Equal((MedicalIndicationStatus.Realizada, (HospitalMark?)null), (done.Status, done.Hospital));
        Fails(await UnmarkAsync(s, s.Nurse, id), ApplicationFailureCode.Conflict, MarkNotApplicable);
        timeline = await TimelineAsync(s);
        Assert.Equal((2, 2, 1), (timeline.OfType<TimelineEntry.IndicationDoneInHospital>().Count(), timeline.OfType<TimelineEntry.HospitalMarkVoided>().Count(),
            timeline.OfType<TimelineEntry.IndicationResolved>().Count()));
        Done(await CloseAsync(s));
    }

    [Fact]
    public async Task AnularLaMarca_ConElEpisodioCerradoYElResidenteSuspendido_NoReabreNada_YDejaDeDecirQueSeHizo()
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await MarkAsync(s, s.Nurse, id));
        Done(await CloseAsync(s));
        await SuspendAsync(s);

        Done(await UnmarkAsync(s, s.Mate, id));

        Assert.Equal("CERRADO", await StateAsync(s));
        var indication = await IndicationAsync(s, s.Doctor);
        Assert.Equal((SystemProfile.Enfermeria, false), (indication.Hospital!.Void!.Profile, indication.Hospital.Void.ByCurrentAccount));
        // Por dentro no cambia: no aparece nada pendiente en un episodio cerrado.
        Assert.Equal(MedicalIndicationStatus.Realizada, indication.Status);
        Assert.DoesNotContain(await PendingListAsync(s), i => i.EventId == s.EventId);
        Assert.True(Assert.Single((await TimelineAsync(s)).OfType<TimelineEntry.IndicationDoneInHospital>()).VoidedLater);
        // Ya no se puede volver a marcar: está cerrado.
        Fails(await MarkAsync(s, s.Nurse, id), ApplicationFailureCode.Conflict, "");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AnularLaVuelta_ConMarcas_LasAnulaSiSePide_YSiNoElEpisodioNoRegresaAlProtocolo(bool includeRest)
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await MarkAsync(s, s.Nurse, id));

        // Puede anularla Medicina, que no puede anular una marca suelta.
        Done(await Returns(s.Doctor).VoidAsync(
            await TargetAsync(s, s.Doctor), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, includeRest));

        Assert.Equal(includeRest ? "PROTOCOLO_URGENTE_MEDICO" : "EN_VALORACION_MEDICA", await StateAsync(s));
        var indication = await IndicationAsync(s);
        Assert.Equal(includeRest ? MedicalIndicationStatus.Leida : MedicalIndicationStatus.Realizada, indication.Status);
        Assert.Equal(includeRest, indication.Hospital is null);
        Assert.Equal(includeRest ? 1 : 0, await CountAuditAsync(id, "HOSPITAL_MARK_VOID"));
        if (!includeRest)
        {
            // Sin vuelta vigente, la marca que quedó todavía se puede quitar.
            Done(await UnmarkAsync(s, s.Nurse, id));
            Assert.Equal(MedicalIndicationStatus.Leida, (await IndicationAsync(s)).Status);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnularLaVueltaCerradaPorResidenteEquivocado_ConMarcas_SeGuardaEntera(bool suspended)
    {
        // dpo-residapp, condición 20: la marca no puede impedir que se oculte el texto de otra persona.
        const string secret = "TEXTO-DE-OTRA-PERSONA";
        var s = await SeedReferredAsync(SystemProfile.Medicina, indicateBefore: true);
        await RegisterAsync(s, s.Nurse, Input(secret));
        Done(await ProgressAsync(s, await IndicationAsync(s), null));
        var id = (await IndicationAsync(s)).Id;
        Done(await MarkAsync(s, s.Nurse, id));
        Done(await CloseAsync(s));
        if (suspended)
        {
            await SuspendAsync(s);
        }

        Done(await Returns(s.Doctor).VoidAsync(
            await TargetAsync(s, s.Doctor), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));

        Assert.True((await ReturnAsync(s)).Returns[0].WrongResident);
        Assert.Equal("CERRADO", await StateAsync(s));
        Assert.Equal(SystemProfile.Medicina, (await IndicationAsync(s)).Hospital!.Void!.Profile);
    }

    [Fact]
    public async Task CorregirLaLlegada_NoPuedeDejarUnaPruebaHechaDespuesDeVolver()
    {
        // La base deja un día de margen sobre la hora UTC: así se consigue una marca posterior a la llegada sin esperar a mañana. En la primera hora del
        // día del centro, que en UTC todavía es ayer, ese margen no llega y no hay forma de prepararla.
        if (CenterTime.Today > DateOnly.FromDateTime(DateTime.UtcNow))
        {
            return;
        }
        var (s, id) = await SeedReadIndicationAsync();
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(1, "REGISTRO", "OTRA", day: "@Day")}; COMMIT;", new { Id = id, Day = CenterTime.Today.AddDays(1).ToDateTime(default) });
        }
        var recordId = (await ReturnAsync(s)).Current!.RecordId;

        Fails(await Returns(s.Nurse).CorrectAsync(await TargetAsync(s, s.Nurse), recordId, Input("Otro resumen.")), ApplicationFailureCode.InvalidInput, "un día posterior a esa llegada");

        // Tampoco registrando otra vuelta después de anular la primera sin su marca.
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), recordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, false));
        Fails(await Returns(s.Nurse).RegisterAsync(await TargetAsync(s, s.Nurse), Input(), NoAssessment), ApplicationFailureCode.InvalidInput, "un día posterior a esa llegada");
        Done(await UnmarkAsync(s, s.Nurse, id));
        await RegisterAsync(s, s.Nurse);
    }

    private const string DoneSql =
        "UPDATE dbo.indicaciones_medicas SET estado_codigo = 'REALIZADA', revision = revision + 1, resuelta_por_cuenta_id = leida_por_cuenta_id, resuelta_en = SYSUTCDATETIME() WHERE id = @Id";

    private static string MarkSql(int number, string action, string? source, string profile = "ENFERMERIA", string day = "NULL", string account = "ISNULL(resuelta_por_cuenta_id, leida_por_cuenta_id)") => $"""
        INSERT INTO dbo.indicaciones_hospital (id, indicacion_id, numero, accion_codigo, fuente_codigo, fecha_prueba, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
        SELECT NEWID(), id, {number}, '{action}', {(source is null ? "NULL" : $"'{source}'")}, {day}, evento_id, residente_id, centro_id, '{profile}',
               {account}, ISNULL(resuelta_en, SYSUTCDATETIME())
          FROM dbo.indicaciones_medicas WHERE id = @Id
        """;

    [Fact]
    public async Task LaBaseDeDatos_RechazaUnaMarcaPosteriorALaFirmaOSinVueltaVigente()
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, await RevisionAsync(s), "Analítica de control.")));
        var after = (await FindAsync(s, s.Nurse))!.Medical.Indications.Single(i => i.Id != id);
        Done(await ProgressAsync(s, after, null));
        async Task RejectedAsync(Guid indicationId)
        {
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(1, "REGISTRO", "OTRA")}; COMMIT;", new { Id = indicationId }));
            Assert.Contains("HOSPITAL_MARK_NOT_APPLICABLE", error.Message);
        }

        await RejectedAsync(after.Id);
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        await RejectedAsync(id);
    }

    [Fact]
    public async Task LaBaseDeDatos_GuardaLaMarca_SoloDeLaFormaCorrecta()
    {
        var (s, id) = await SeedReadIndicationAsync();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task RejectedAsync(string sql, string expected)
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(sql, new { s.EventId, Id = id, Mate = s.Mate.AccountId.Value }));
            Assert.Contains(expected, error.Message);
        }
        const string rejected = "HOSPITAL_MARK_NOT_APPLICABLE";
        const string undone = "UPDATE dbo.indicaciones_medicas SET estado_codigo = 'LEIDA', revision = revision + 1, resuelta_por_cuenta_id = NULL, resuelta_en = NULL WHERE id = @Id";

        // Sin darla por hecha no hay marca; y ni una fuente fuera de la lista, ni una marca de Medicina, ni una anulación con fuente.
        await RejectedAsync(MarkSql(1, "REGISTRO", "OTRA"), rejected);
        await RejectedAsync(MarkSql(1, "REGISTRO", "ME_LO_HAN_DICHO"), "CK_ih_accion");
        await RejectedAsync(MarkSql(1, "REGISTRO", null), "CK_ih_accion");
        await RejectedAsync(MarkSql(1, "REGISTRO", "OTRA", "MEDICINA"), "CK_ih_accion");
        await RejectedAsync(MarkSql(2, "ANULACION", "OTRA"), "CK_ih_accion");
        // Una realizada de la forma normal no vuelve atrás, ni con una anulación sin marca delante.
        await RejectedAsync($"BEGIN TRAN; {DoneSql}; {undone}; COMMIT;", "MEDICAL_INDICATION_TRANSITION_INVALID");
        await RejectedAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(2, "ANULACION", null)}; COMMIT;", rejected);
        await RejectedAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(1, "REGISTRO", "OTRA", day: "DATEADD(DAY, 3, SYSUTCDATETIME())")}; COMMIT;", rejected);
        await RejectedAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(1, "REGISTRO", "OTRA", day: "DATEADD(DAY, -3, SYSUTCDATETIME())")}; COMMIT;", rejected);
        // La firma quien la dio por hecha, no otra cuenta.
        await RejectedAsync($"BEGIN TRAN; {DoneSql}; {MarkSql(1, "REGISTRO", "OTRA", account: "@Mate")}; COMMIT;", rejected);

        Done(await MarkAsync(s, s.Nurse, id));
        await RejectedAsync(undone, "MEDICAL_INDICATION_TRANSITION_INVALID");
        await RejectedAsync(MarkSql(3, "REGISTRO", "OTRA"), rejected);
        await RejectedAsync("UPDATE dbo.indicaciones_hospital SET fecha_prueba = NULL WHERE indicacion_id = @Id", "EMERGENCY_RETURN_IMMUTABLE");
        await RejectedAsync("DELETE FROM dbo.indicaciones_hospital WHERE indicacion_id = @Id", "EMERGENCY_RETURN_IMMUTABLE");
        // Cerrado, la anulación se guarda y la indicación no vuelve a estar pendiente.
        Done(await CloseAsync(s));
        await RejectedAsync($"BEGIN TRAN; {MarkSql(2, "ANULACION", null)}; {undone}; COMMIT;", "MEDICAL_INDICATION_TRANSITION_INVALID");
        await connection.ExecuteAsync(MarkSql(2, "ANULACION", null), new { Id = id });
        await RejectedAsync(MarkSql(3, "REGISTRO", "OTRA"), rejected);
    }

    [Fact]
    public async Task ConElResidenteSuspendido_LaBaseNoAdmiteMarcarNiEnlazar()
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await ProgressAsync(s, await IndicationAsync(s), true));
        Done(await CloseAsync(s));
        var loose = (await RegisterFromAsync(s, s.Nurse, null)).Value!.EventId;
        await SuspendAsync(s);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task RejectedAsync(string sql)
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(sql, new { s.EventId, Id = id, Loose = loose }));
            Assert.Contains("RESIDENT_SUSPENDED", error.Message);
        }

        await RejectedAsync("""
            INSERT INTO dbo.indicaciones_hospital (id, indicacion_id, numero, accion_codigo, fuente_codigo, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT NEWID(), id, 1, 'REGISTRO', 'OTRA', evento_id, residente_id, centro_id, 'ENFERMERIA', resuelta_por_cuenta_id, resuelta_en FROM dbo.indicaciones_medicas WHERE id = @Id
            """);
        await RejectedAsync("""
            INSERT INTO dbo.episodios_enlazados (evento_id, evento_anterior_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT @Loose, @EventId, ea.residente_id, ea.centro_id, 'ENFERMERIA', i.leida_por_cuenta_id, ea.recibido_en
              FROM dbo.eventos_asistenciales ea JOIN dbo.indicaciones_medicas i ON i.id = @Id WHERE ea.id = @Loose
            """);
        Assert.False((await RegisterFromAsync(s, s.Nurse, s.EventId)).Ok);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.episodios_enlazados WHERE evento_anterior_id = @EventId", new { s.EventId }));
    }

    // ---- Episodio enlazado ----

    private static RegisterClinicalEventCommand FromCommand(Setup s, SeededProfile who, Guid? previousId, Guid? operationId = null, ResidentId? resident = null) => new(
        who.ProfileScopeId, who.CenterId, resident ?? s.Resident, "Otra caída esta noche.", DailyChangeClassification.Prioritario, null, operationId ?? Guid.NewGuid(),
        who == s.Doctor ? SystemProfile.Medicina : SystemProfile.Enfermeria, previousId);

    private static Task<ApplicationResult<ClinicalEventResult>> RegisterFromAsync(Setup s, SeededProfile who, Guid? previousId, Guid? operationId = null, ResidentId? resident = null)
    {
        var command = FromCommand(s, who, previousId, operationId, resident);
        return who == s.Doctor ? BuildMedicina(who.ExternalSubject).RegisterClinicalEventAsync(command) : BuildService(who.ExternalSubject).RegisterClinicalEventAsync(command);
    }

    private static async Task<Setup> LinkedAsync(Setup s, SeededProfile who)
    {
        var registered = await RegisterFromAsync(s, who, s.EventId);
        Assert.True(registered.Ok, registered.Error?.Message);
        return s with { EventId = registered.Value!.EventId, Lead = who };
    }

    private static async Task<LinkedEvents> LinksAsync(Setup s, SeededProfile who, Guid? declarationId = null)
    {
        var read = await Returns(who).FindLinkedEventsAsync(who.ProfileScopeId, who.CenterId, s.EventId, declarationId);
        Assert.True(read.Ok, read.Error?.Message);
        return read.Value!;
    }

    [Fact]
    public async Task OtraUrgencia_NaceEnlazada_YCadaEpisodioEnseñaElOtro_SinCopiarNada()
    {
        var (s, id) = await SeedReadIndicationAsync();
        await AddPendingAsync(s, s.Nurse, what: "Conseguir el informe del alta.", due: CenterTime.Today);
        var resolved = await AddPendingAsync(s, s.Nurse, what: "Ya conseguido.");
        Done(await Returns(s.Nurse).ResolvePendingAsync(await TargetAsync(s, s.Nurse), resolved, ReturnPendingOutcome.Conseguido, null));
        Assert.Equal((null, 0), ((await LinksAsync(s, s.Nurse)).Previous, (await LinksAsync(s, s.Nurse)).Later.Count));
        // La de antes de derivar se hizo en el hospital; de tres de ahora, una queda sin leer y otra leída. Solo esas dos siguen pendientes.
        Done(await MarkAsync(s, s.Nurse, id));
        foreach (var text in new[] { "Sin leer.", "Leída.", "Hecha.", "No hecha." })
        {
            Done(await BuildMedicina(s.Doctor.ExternalSubject).RegisterMedicalIndicationAsync(Indication(s.Doctor, s.EventId, await RevisionAsync(s), text)));
        }
        async Task<MedicalIndicationSummary> NowAsync(string text) => (await FindAsync(s, s.Nurse))!.Medical.Indications.Single(i => i.Text == text);
        foreach (var text in new[] { "Leída.", "Hecha.", "No hecha." })
        {
            Done(await ProgressAsync(s, await NowAsync(text), null));
        }
        Done(await ProgressAsync(s, await NowAsync("Hecha."), true));
        Done(await ProgressAsync(s, await NowAsync("No hecha."), false));
        var (previousState, previousRevision) = (await StateAsync(s), await RevisionAsync(s));

        var next = await LinkedAsync(s, s.Nurse);

        // El anterior no cambia ni se cierra, y lo suyo no pasa al nuevo.
        Assert.Equal((previousState, previousRevision), (await StateAsync(s), await RevisionAsync(s)));
        Assert.Equal("PENDIENTE", await StateAsync(next));
        Assert.Empty((await FindAsync(next, s.Nurse))!.Medical.Indications);
        Assert.Equal(1, await CountAuditAsync(next.EventId, "CLINICAL_EVENT_LINK"));

        var previous = (await LinksAsync(next, s.Nurse)).Previous!.Visible!;
        Assert.Equal((s.EventId, (await FindAsync(s, s.Nurse))!.Status), (previous.EventId, previous.Status));
        Assert.Equal((await ReturnAsync(s)).Current!.Current!.Content!.ArrivedAt, previous.ReturnedAt);
        Assert.NotNull(previous.ReferredAt);
        Assert.Equal(["Sin leer.", "Leída."], previous.Unresolved.Select(i => i.Text));
        Assert.Equal("Conseguir el informe del alta.", Assert.Single(previous.Pendings).What);

        // Del nuevo, el motivo solo cuando se firma su derivación.
        Assert.Equal((next.EventId, (DateTimeOffset?)null, (string?)null), (Later(await LinksAsync(s, s.Nurse)).EventId, Later(await LinksAsync(s, s.Nurse)).ReferredAt, Later(await LinksAsync(s, s.Nurse)).ReferralReason));
        var revision = await StartAndSaveAsync(s.Nurse, next.EventId);
        revision = Done(await BuildService(s.Nurse.ExternalSubject).ActivateUrgentProtocolAsync(ActivateCommand(s.Nurse, next.EventId, revision)));
        Done(await BuildService(s.Nurse.ExternalSubject).SignReferralReportAsync(SignCommand(s.Nurse, next.EventId, revision, Guid.NewGuid())));
        var referred = Later(await LinksAsync(s, s.Nurse));
        Assert.Equal(ReferralReason, referred.ReferralReason);
        Assert.NotNull(referred.ReferredAt);

        var timeline = (await TimelineAsync(s)).OfType<TimelineEntry.EventRegistered>().ToDictionary(e => e.EventId!.Value);
        Assert.Equal(new TimelineLink(true, timeline[next.EventId].At), Assert.Single(timeline[s.EventId].Links));
        Assert.Equal(new TimelineLink(false, timeline[s.EventId].At), Assert.Single(timeline[next.EventId].Links));

        static LinkedEventSummary Later(LinkedEvents links) => Assert.Single(links.Later).Visible!;
    }

    [Fact]
    public async Task ElOtroEpisodio_SoloSeEnseñaAQuienLoPuedeVer()
    {
        // Lo llevó Enfermería sin escalarlo: Medicina no lo ve (dpo-residapp, condición 26).
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        var next = await LinkedAsync(s, s.Mate);
        var revision = await StartAndSaveAsync(s.Nurse, next.EventId);
        Done(await BuildService(s.Nurse.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(s.Nurse, next.EventId, revision)));

        Assert.Equal(new LinkedEvent(null), (await LinksAsync(next, s.Doctor)).Previous);
        var entry = Assert.Single((await TimelineAsync(s, s.Doctor)).OfType<TimelineEntry.EventRegistered>());
        Assert.Equal((next.EventId, new TimelineLink(false, null)), (entry.EventId!.Value, Assert.Single(entry.Links)));
        // Preguntar por el que no ve no dice ni que existe.
        Assert.Equal((null, 0), ((await LinksAsync(s, s.Doctor)).Previous, (await LinksAsync(s, s.Doctor)).Later.Count));
        Assert.NotNull((await LinksAsync(next, s.Nurse)).Previous!.Visible);

        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId, ["CLINICAL_DETAIL_READ"]);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Returns(direction).FindLinkedEventsAsync(direction.ProfileScopeId, direction.CenterId, s.EventId)).Error?.Code);
        var other = await SeedReferredAsync();
        Assert.Equal((null, 0), ((await LinksAsync(next, other.Nurse)).Previous, (await LinksAsync(next, other.Nurse)).Later.Count));
    }

    [Fact]
    public async Task TrasUnTraslado_ElNuevoAbiertoSeVaConElResidente_YDelAnteriorCerradoSoloDiceQueExiste()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        // Se cierra el anterior mientras se escribe el nuevo: se enlaza igual, porque la vuelta sigue vigente.
        Done(await CloseAsync(s));
        var next = await LinkedAsync(s, s.Nurse);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);

        var nurse = await HistorialTrasTrasladoTests.TransferToNewUnitAsync(admin, s.Resident);

        Assert.Equal(new LinkedEvent(null), (await LinksAsync(next, nurse)).Previous);
        var entry = Assert.Single((await TimelineAsync(s, nurse)).OfType<TimelineEntry.EventRegistered>());
        Assert.Equal((next.EventId, new TimelineLink(false, null)), (entry.EventId!.Value, Assert.Single(entry.Links)));
    }

    [Fact]
    public async Task TrasUnTraslado_ElEnlaceDiceQueExisteOtro_SinAbrirloNiContarNadaDeEl()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        var next = await LinkedAsync(s, s.Nurse);
        Done(await CloseAsync(s));
        var revision = await StartAndSaveAsync(s.Nurse, next.EventId);
        Done(await BuildService(s.Nurse.ExternalSubject).CloseClinicalEventAsync(CloseCommand(s.Nurse, next.EventId, revision, Guid.NewGuid())));
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        var nurse = await HistorialTrasTrasladoTests.TransferToNewUnitAsync(admin, s.Resident);
        Assert.Null((await LinksAsync(next, nurse)).Previous);
        var declaration = await HistorialTrasTrasladoTests.DeclareHistoryAsync(nurse, s.Resident);

        Assert.Equal(new LinkedEvent(null), (await LinksAsync(next, nurse, declaration)).Previous);
        Assert.Equal([new LinkedEvent(null)], (await LinksAsync(s, nurse, declaration)).Later);
        // La línea temporal de esa petición, ya auditada, sí trae los dos episodios y por eso dice cuándo fue el otro.
        var timeline = (await VueltaUrgenciasTests.Directory.ListTimelineAsync(nurse.ProfileScopeId, nurse.CenterId, s.Resident, transferDeclarationId: declaration))
            .OfType<TimelineEntry.EventRegistered>().ToDictionary(e => e.EventId!.Value);
        Assert.Equal(new TimelineLink(true, timeline[next.EventId].At), Assert.Single(timeline[s.EventId].Links));
    }

    [Fact]
    public async Task ConUnEpisodioQueNoSirveParaEnlazar_NoSeRegistraNada_YSinEnlaceSi()
    {
        var s = await SeedReferredAsync();
        var (other, _) = await SeedReadIndicationAsync();
        async Task RejectedAsync(SeededProfile who, Guid previousId, ResidentId? resident = null)
        {
            const string count = "SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @id";
            var before = await ScalarAsync<int>(count, new { id = s.Resident.Value });
            var result = await RegisterFromAsync(s, who, previousId, resident: resident);
            Assert.False(result.Ok);
            Assert.Contains(LinkNotApplicable, result.Error!.Message);
            Assert.Equal(before, await ScalarAsync<int>(count, new { id = s.Resident.Value }));
        }

        // Aún no ha vuelto; no existe; es de otro centro; y de otro residente del mismo centro.
        await RejectedAsync(s.Nurse, s.EventId);
        await RegisterAsync(s, s.Nurse);
        await RejectedAsync(s.Nurse, Guid.NewGuid());
        await RejectedAsync(s.Nurse, other.EventId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, s.Nurse.CenterId, s.Nurse.UnitId);
        var neighbour = await new SqlResidentRepository(TestDatabase.ConnectionFactory).CreateWithInitialLocationAsync(new CreateResidentInput(
            admin.AccountId, SystemProfile.Administracion, admin.CenterId, admin.UnitId, "Otra residente", new DateOnly(1940, 1, 1), DocumentedSexCode.Mujer, null, null, null, null, null, Guid.NewGuid()));
        await RejectedAsync(s.Nurse, s.EventId, neighbour.ResidentId);
        // Medicina no lo ve: la misma respuesta.
        await RejectedAsync(s.Doctor, s.EventId);
        // Se anula la vuelta mientras otra persona escribe.
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        await RejectedAsync(s.Nurse, s.EventId);

        Assert.True((await RegisterFromAsync(s, s.Nurse, null)).Ok);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.episodios_enlazados WHERE residente_id = @id", new { id = s.Resident.Value }));
    }

    [Fact]
    public async Task ElMismoEnvioDosVeces_RegistraUnSoloEpisodioConUnEnlace_YVariosPuedenSalirDelMismo()
    {
        var s = await SeedReferredAsync(SystemProfile.Medicina);
        await RegisterAsync(s, s.Nurse);
        var operation = Guid.NewGuid();
        var first = await RegisterFromAsync(s, s.Nurse, s.EventId, operation);
        var again = await RegisterFromAsync(s, s.Nurse, s.EventId, operation);
        Assert.Equal(first.Value!.EventId, again.Value!.EventId);
        // La misma operación sin el enlace es otra petición.
        Assert.False((await RegisterFromAsync(s, s.Nurse, null, operation)).Ok);
        // Y si se anula la vuelta entre los dos envíos, el segundo no dice que no se ha guardado: ya estaba.
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        Assert.Equal(first.Value.EventId, (await RegisterFromAsync(s, s.Nurse, s.EventId, operation)).Value!.EventId);
        await RegisterAsync(s, s.Nurse);

        // Medicina también, y el suyo nace en valoración médica.
        var second = await LinkedAsync(s, s.Doctor);
        Assert.Equal("EN_VALORACION_MEDICA", await StateAsync(second));
        Assert.Equal([first.Value.EventId, second.EventId], (await LinksAsync(s, s.Nurse)).Later.Select(l => l.Visible!.EventId));
    }

    [Fact]
    public async Task AnularLaVuelta_ConOtroEpisodioEnlazado_NoRegresaAlProtocolo_YElEnlaceSigue()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        await AddPendingAsync(s, s.Nurse, what: "TEXTO-DE-OTRA-PERSONA");
        var next = await LinkedAsync(s, s.Nurse);

        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.ResidenteEquivocado, true));

        Assert.Equal("EN_VALORACION", await StateAsync(s));
        var previous = (await LinksAsync(next, s.Nurse)).Previous!.Visible!;
        Assert.Null(previous.ReturnedAt);
        Assert.Empty(previous.Pendings);
        // Se puede volver a registrar la vuelta, y el enlace vuelve a decir cuándo fue.
        await RegisterAsync(s, s.Nurse);
        Assert.NotNull((await LinksAsync(next, s.Nurse)).Previous!.Visible!.ReturnedAt);
    }

    [Fact]
    public async Task LaBaseDeDatos_SoloAdmiteElEnlaceAlNacer_ConVueltaVigente_YNoLoDejaCambiar()
    {
        var s = await SeedReferredAsync();
        await RegisterAsync(s, s.Nurse);
        var next = await LinkedAsync(s, s.Nurse);
        var loose = (await RegisterFromAsync(s, s.Nurse, null)).Value!.EventId;
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task RejectedAsync(string sql, string expected)
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => connection.ExecuteAsync(sql, new { Previous = s.EventId, Next = next.EventId, Loose = loose }));
            Assert.Contains(expected, error.Message);
        }
        static string Link(string from, string to, string at) => $"""
            INSERT INTO dbo.episodios_enlazados (evento_id, evento_anterior_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT {to}, {from}, residente_id, centro_id, 'ENFERMERIA', (SELECT registrado_por_cuenta_id FROM dbo.episodios_enlazados WHERE evento_id = @Next), {at} FROM dbo.eventos_asistenciales WHERE id = {to}
            """;

        await RejectedAsync(Link("@Previous", "@Loose", "SYSUTCDATETIME()"), "LINKED_EVENT_NOT_APPLICABLE");
        await RejectedAsync(Link("@Previous", "@Next", "recibido_en"), "PK_ee");
        // Desde uno sin derivación no cabe enlace.
        await RejectedAsync(Link("@Next", "@Loose", "recibido_en"), "FK_ee_informe");
        await RejectedAsync("UPDATE dbo.episodios_enlazados SET registrado_en = SYSUTCDATETIME() WHERE evento_id = @Next", "EMERGENCY_RETURN_IMMUTABLE");
        await RejectedAsync("DELETE FROM dbo.episodios_enlazados WHERE evento_id = @Next", "EMERGENCY_RETURN_IMMUTABLE");
        Done(await Returns(s.Nurse).VoidAsync(await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
        await RejectedAsync(Link("@Previous", "@Loose", "recibido_en"), "LINKED_EVENT_NOT_APPLICABLE");
    }

    [Fact]
    public async Task Direccion_VeLaMarcaYElEnlaceEnLaConsultaJustificada_YNadaDeElloEnSusListas()
    {
        var (s, id) = await SeedReadIndicationAsync();
        Done(await MarkAsync(s, s.Nurse, id));
        Done(await UnmarkAsync(s, s.Nurse, id));
        var next = await LinkedAsync(s, s.Nurse);
        var direction = await SeedFixture.AddProfileToCenterAsync(SystemProfile.DireccionClinica, s.Nurse.CenterId, s.Nurse.UnitId, ["CLINICAL_DETAIL_READ"]);

        var timeline = await VueltaUrgenciasTests.Directory.ListDirectionTimelineAsync(direction.ProfileScopeId, direction.CenterId, s.Resident, includeAuthorNames: true);

        Assert.True(Assert.Single(timeline.OfType<TimelineEntry.IndicationDoneInHospital>()).VoidedLater);
        Assert.Single(timeline.OfType<TimelineEntry.HospitalMarkVoided>());
        Assert.NotNull(Assert.Single(timeline.OfType<TimelineEntry.EventRegistered>().Single(e => e.EventId == next.EventId).Links).RegisteredAt);
        // Sin justificación no se dice nada del otro episodio (dpo-residapp, condición 27).
        var supervision = new SqlSupervisionDirectory(TestDatabase.ConnectionFactory);
        var lists = System.Text.Json.JsonSerializer.Serialize(new object?[]
        {
            await supervision.FindEpisodeAsync(direction.ProfileScopeId, direction.CenterId, s.EventId),
            (await supervision.ListReferralsAsync(direction.ProfileScopeId, direction.CenterId)).Where(r => r.EventId == s.EventId),
        });
        Assert.Contains(s.EventId.ToString(), lists);
        Assert.DoesNotContain(next.EventId.ToString(), lists);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task AnularLaMarcaMientrasSeCierra_NuncaQuedaCerradoConLaIndicacionPendiente()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var (s, id) = await SeedReadIndicationAsync();
            Done(await MarkAsync(s, s.Nurse, id));
            Done(await BuildMedicina(s.Doctor.ExternalSubject).RecordFamilyCallAttemptAsync(CallCommand(s.Doctor, s.EventId, await RevisionAsync(s))));
            var target = await TargetAsync(s, s.Mate);

            var results = await Task.WhenAll(Task.Run(() => CloseAsync(s)), Task.Run(() => Returns(s.Mate).VoidHospitalMarkAsync(target, id)));

            Assert.Contains(results, r => r.Ok);
            Assert.NotEqual(("CERRADO", MedicalIndicationStatus.Leida), (await StateAsync(s), (await IndicationAsync(s)).Status));
        }
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task HechaAquiYEnElHospitalALaVez_SoloQuedaUnaResolucion()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var (s, id) = await SeedReadIndicationAsync();
            var (indication, target) = (await IndicationAsync(s), await TargetAsync(s, s.Mate));

            var results = await Task.WhenAll(
                Task.Run(() => ProgressAsync(s, indication, true)),
                Task.Run(() => Returns(s.Mate).MarkDoneInHospitalAsync(target, id, HospitalTestSource.Otra, null)));

            Assert.Single(results, r => r.Ok);
            Assert.Equal(results[1].Ok, (await IndicationAsync(s)).Hospital is not null);
        }
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task AnularLaVueltaMientrasSeRegistraOtraUrgencia_ElProtocoloNuncaVuelveConUnEpisodioEnlazado()
    {
        for (var attempt = 0; attempt < 5; attempt++)
        {
            var s = await SeedReferredAsync();
            await RegisterAsync(s, s.Nurse);
            var (target, recordId) = (await TargetAsync(s, s.Nurse), (await ReturnAsync(s)).Current!.RecordId);

            var voiding = Task.Run(() => Returns(s.Nurse).VoidAsync(target, recordId, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto, true));
            var linking = Task.Run(() => RegisterFromAsync(s, s.Mate, s.EventId));
            await Task.WhenAll(voiding, linking);

            Done(await voiding);
            Assert.Equal((await linking).Ok ? "EN_VALORACION" : "PROTOCOLO_URGENTE", await StateAsync(s));
        }
    }
}
