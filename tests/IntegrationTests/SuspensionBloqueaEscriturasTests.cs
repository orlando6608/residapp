using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Authorization;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.EnfermeriaApplicationServiceTests;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Con un residente suspendido por un ingreso hospitalario no se escribe nada clínico (guía de Administración; script 0041, ampliado por el 0129 con lo que
/// todavía se admitía: corregir y rectificar valoraciones, confirmar la lectura de una indicación y tocar el borrador del basal). Decisión de Orlando,
/// 2026-12-11. La ficha de alergias, enfermedades y medicación sigue pudiéndose actualizar. Al reanudar al residente, lo mismo ya se guarda: queda pendiente,
/// no perdido. Menos una indicación de un episodio que cerró la suspensión: al volver no se anota, y si hace falta Medicina la vuelve a indicar (CJ, 2026-12-26).
/// </summary>
public class SuspensionBloqueaEscriturasTests
{
    [Theory]
    [InlineData("corregir valoración de Enfermería")]
    [InlineData("rectificar")]
    [InlineData("corregir valoración médica")]
    [InlineData("rectificar valoración médica")]
    [InlineData("leer indicación")]
    [InlineData("indicación realizada")]
    [InlineData("indicación no realizada")]
    public async Task Con_el_residente_suspendido_no_se_guarda_y_al_reanudar_si_salvo_las_indicaciones(string operation)
    {
        var (enfermera, _, eventId) = await SeedOwnEventAsync();
        var revision = await StartAndSaveAsync(enfermera, eventId);
        SeededProfile? medica = null;
        Guid indication = Guid.Empty;
        var indicationRevision = 0;
        if (operation is "corregir valoración médica" or "rectificar valoración médica" or "leer indicación" or "indicación realizada" or "indicación no realizada")
        {
            medica = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, enfermera.CenterId, enfermera.UnitId);
            Assert.True((await BuildService(enfermera.ExternalSubject).EscalateClinicalEventAsync(EscalateCommand(enfermera, eventId, revision))).Ok);
            var medical = await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(medica, eventId);
            Assert.True((await MedicinaApplicationServiceTests.BuildMedicina(medica.ExternalSubject)
                .RegisterMedicalIndicationAsync(MedicinaApplicationServiceTests.Indication(medica, eventId, medical))).Ok);
            var registered = (await DetailAsync(enfermera, eventId)).Medical.Indications.Single();
            (indication, indicationRevision) = (registered.Id, registered.Revision);
            if (operation is "indicación realizada" or "indicación no realizada")
            {
                var read = await BuildService(enfermera.ExternalSubject).RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                    enfermera.ProfileScopeId, enfermera.CenterId, eventId, indication, indicationRevision));
                Assert.True(read.Ok, read.Error?.Message);
                indicationRevision = (await DetailAsync(enfermera, eventId)).Medical.Indications.Single().Revision;
            }
        }
        else
        {
            Assert.True((await BuildService(enfermera.ExternalSubject).CloseClinicalEventAsync(CloseCommand(enfermera, eventId, revision, Guid.NewGuid()))).Ok);
        }

        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, enfermera.CenterId, enfermera.UnitId);
        var resident = (await DetailAsync(enfermera, eventId)).ResidentId;
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        var suspended = await status.SuspendAsync(new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, resident, Guid.NewGuid(), "Hospital de referencia."));
        Assert.True(suspended.Ok, suspended.Error?.Message);

        Task<ApplicationResult<bool>> Attempt() => operation switch
        {
            "corregir valoración de Enfermería" => Ok(BuildService(enfermera.ExternalSubject).CorrectNursingAssessmentAsync(new CorrectNursingAssessmentCommand(
                enfermera.ProfileScopeId, enfermera.CenterId, eventId, 0, "Lado equivocado.", "Crepitantes en base izquierda.",
                null, null, null, null, 37.8m, 130, 80, 92, 22, 93, null, null, null, null, null, null))),
            "rectificar" => Ok(BuildService(enfermera.ExternalSubject, TimeSpan.Zero).RectifyAssessmentAsync(new RectifyAssessmentCommand(
                enfermera.ProfileScopeId, enfermera.CenterId, eventId, 0, "La crepitación era en la base izquierda.", "Lado equivocado.",
                SystemProfile.Enfermeria))),
            "corregir valoración médica" => Ok(MedicinaApplicationServiceTests.BuildMedicina(medica!.ExternalSubject).CorrectMedicalAssessmentAsync(
                new CorrectMedicalAssessmentCommand(medica.ProfileScopeId, medica.CenterId, eventId, 0, "Exploración anotada en el lado equivocado.",
                    "Crepitantes en base izquierda.", "Posible infección respiratoria.", "Se solicita radiografía.",
                    null, null, null, 96, null, 91, null, null, null, null, null, null))),
            "rectificar valoración médica" => Ok(MedicinaApplicationServiceTests.BuildMedicina(medica!.ExternalSubject, TimeSpan.Zero).RectifyAssessmentAsync(
                new RectifyAssessmentCommand(medica.ProfileScopeId, medica.CenterId, eventId, 0, "La crepitación era en la base izquierda.", "Lado equivocado.",
                    SystemProfile.Medicina))),
            "indicación realizada" or "indicación no realizada" => Ok(BuildService(enfermera.ExternalSubject).RecordIndicationProgressAsync(
                new RecordIndicationProgressCommand(enfermera.ProfileScopeId, enfermera.CenterId, eventId, indication, indicationRevision,
                    operation == "indicación realizada", operation == "indicación realizada" ? null : "No hay material."))),
            _ => Ok(BuildService(enfermera.ExternalSubject).RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                enfermera.ProfileScopeId, enfermera.CenterId, eventId, indication, indicationRevision))),
        };

        var whileSuspended = await Attempt();
        Assert.False(whileSuspended.Ok, $"Se admite «{operation}» con el residente suspendido.");
        Assert.Contains("suspendido", whileSuspended.Error!.Message);

        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, resident)).Ok);
        var afterResuming = await Attempt();
        if (operation is "leer indicación" or "indicación realizada" or "indicación no realizada")
        {
            Assert.Equal(ApplicationResultRunner.IndicationClosedAtSuspensionMessage, afterResuming.Error?.Message);
            return;
        }

        Assert.True(afterResuming.Ok, $"«{operation}» no se admite ni al reanudar: {afterResuming.Error?.Message}");
    }

    /// <summary>El recorrido urgente entero: con el residente suspendido no avanza ningún paso y, al reanudar, cada uno se guarda.</summary>
    [Theory]
    [InlineData("activar")]
    [InlineData("anotar")]
    [InlineData("firmar el informe")]
    [InlineData("anotar la llamada")]
    public async Task Con_el_residente_suspendido_no_avanza_el_recorrido_urgente_y_al_reanudar_si(string step)
    {
        var (nurse, _, eventId) = await SeedOwnEventAsync();
        var service = BuildService(nurse.ExternalSubject);
        var revision = await StartAndSaveAsync(nurse, eventId);
        if (step != "activar")
        {
            revision = await DoneAsync(service.ActivateUrgentProtocolAsync(ActivateCommand(nurse, eventId, revision)));
        }

        if (step == "anotar la llamada")
        {
            revision = await DoneAsync(service.SignReferralReportAsync(SignCommand(nurse, eventId, revision, Guid.NewGuid())));
        }

        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, nurse.CenterId, nurse.UnitId);
        var resident = (await DetailAsync(nurse, eventId)).ResidentId;
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await SuspensionAnteriorAlBloqueo.RegistrarAsync(connection, resident.Value, admin.AccountId.Value);
        }

        var operation = Guid.NewGuid();
        Task<ApplicationResult<int>> Attempt() => step switch
        {
            "activar" => service.ActivateUrgentProtocolAsync(ActivateCommand(nurse, eventId, revision)),
            "anotar" => service.RecordUrgentProtocolEntryAsync(new RecordUrgentProtocolEntryCommand(
                nurse.ProfileScopeId, nurse.CenterId, eventId, revision, UrgentProtocolEntryType.Actuacion, "Oxígeno a 2 litros.")),
            "firmar el informe" => service.SignReferralReportAsync(SignCommand(nurse, eventId, revision, operation)),
            _ => service.RecordFamilyCallAttemptAsync(CallCommand(nurse, eventId, revision)),
        };
        var before = await DetailAsync(nurse, eventId);

        var whileSuspended = await Attempt();

        Assert.Equal(ApplicationResultRunner.ResidentSuspendedMessage, whileSuspended.Error?.Message);
        var after = await DetailAsync(nurse, eventId);
        Assert.Equal((before.Status, before.Revision), (after.Status, after.Revision));
        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, resident)).Ok);
        await DoneAsync(Attempt());
    }

    private static async Task<int> DoneAsync(Task<ApplicationResult<int>> operation)
    {
        var result = await operation;
        Assert.True(result.Ok, result.Error?.Message);
        return result.Value;
    }

    [Fact]
    public async Task Con_el_residente_suspendido_no_se_guardan_areas_ni_Barthel_ni_se_cancela_el_borrador()
    {
        var (admin, nurse, residentId, baseline) = await SeedDraftAsync("Residente Borrador Suspendido", withBarthel: false);
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);

        var area = BaselineTestData.NineAreas()[0];
        var saveArea = await baseline.SaveBaselineDraftAreaAsync(
            new SaveBaselineDraftAreaCommand(nurse.ProfileScopeId, nurse.CenterId, residentId, area.Area, area.Answer, "Cambio"));
        Task<ApplicationResult<bool>> SaveBarthel() => baseline.SaveBaselineDraftBarthelAsync(new SaveBaselineDraftBarthelCommand(
            nurse.ProfileScopeId, nurse.CenterId, residentId, new DateOnly(2026, 9, 14), BaselineTestData.FullBarthelItems()));
        var saveBarthel = await SaveBarthel();
        var cancel = await baseline.CancelBaselineDraftAsync(new CancelBaselineDraftCommand(nurse.ProfileScopeId, nurse.CenterId, residentId, "Se repite"));

        foreach (var (name, result) in new[] { ("un área", saveArea), ("el Barthel", saveBarthel), ("cancelar el borrador", cancel) })
        {
            Assert.False(result.Ok, $"Se admite {name} con el residente suspendido.");
            Assert.True(result.Error!.Message.Contains("suspendido"), $"{name}: {result.Error.Message}");
        }

        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, residentId)).Ok);
        Assert.True((await SaveBarthel()).Ok, "Al reanudar, el Barthel tampoco se guarda.");
    }

    /// <summary>D1-P05 (0138): tampoco lo cancela, con el residente suspendido, quien puede aportar cuando quien lo creó ya no puede firmarlo. Al reanudar, sí.</summary>
    [Fact]
    public async Task Con_el_residente_suspendido_no_se_cancela_el_borrador_de_quien_ya_no_puede_firmarlo()
    {
        var (admin, nurse, residentId, _) = await SeedDraftAsync("Residente Borrador Ajeno Suspendido", withBarthel: true);
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, admin.CenterId, admin.UnitId,
            [ResidentBaselinePermission.BaselineInitialComplete.ToCode()]);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                UPDATE dbo.permisos_perfil SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By
                 WHERE ambito_perfil_id = @Scope AND permiso_codigo = 'BASELINE_INITIAL_COMPLETE'
                """, new { Scope = nurse.ProfileScopeId, By = admin.AccountId.Value });
        }
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);
        Task<ApplicationResult<bool>> Cancel() => BaselineService(doctor.ExternalSubject).CancelBaselineDraftAsync(
            new CancelBaselineDraftCommand(doctor.ProfileScopeId, doctor.CenterId, residentId, "Hay que rehacerlo"));

        var whileSuspended = await Cancel();

        Assert.False(whileSuspended.Ok, "Se cancela el borrador ajeno con el residente suspendido.");
        Assert.Contains("suspendido", whileSuspended.Error!.Message);
        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, residentId)).Ok);
        var afterResume = await Cancel();
        Assert.True(afterResume.Ok, afterResume.Error?.Message);
    }

    /// <summary>Volver a guardar un Barthel corrige su cabecera y sus ítems (0136). Con suspensión no se toca nada.</summary>
    [Fact]
    public async Task Con_el_residente_suspendido_no_se_sustituye_el_Barthel_ya_guardado()
    {
        var (admin, nurse, residentId, baseline) = await SeedDraftAsync("Residente Barthel Suspendido", withBarthel: true);
        Assert.True((await EstadoResidenteTests.Build(admin.ExternalSubject).SuspendAsync(
            new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);

        var result = await baseline.SaveBaselineDraftBarthelAsync(new SaveBaselineDraftBarthelCommand(
            nurse.ProfileScopeId, nurse.CenterId, residentId, new DateOnly(2026, 9, 15), BaselineTestData.LowestBarthelItems()));

        Assert.False(result.Ok);
        Assert.Contains("suspendido", result.Error!.Message);
        var barthel = (await baseline.LoadBaselineDraftAsync(new LoadBaselineDraftCommand(nurse.ProfileScopeId, nurse.CenterId, residentId))).Value!.Barthel!;
        Assert.Equal(new DateOnly(2026, 9, 14), barthel.AssessmentDate);
        Assert.Equal(100, barthel.TotalScore);
        Assert.Equal(BaselineTestData.FullBarthelItems().OrderBy(i => i.ItemCode), barthel.Items.OrderBy(i => i.ItemCode));
    }

    /// <summary>0136: las respuestas ya se pueden modificar, así que su tabla rechaza el cambio por sí misma, aunque no se toque la cabecera.</summary>
    [Fact]
    public async Task Con_el_residente_suspendido_la_base_rechaza_cambiar_una_respuesta_del_Barthel_y_al_reanudar_no()
    {
        var (admin, _, residentId, _) = await SeedDraftAsync("Residente Respuesta Suspendido", withBarthel: true);
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Task<int> ChangeAnswer() => connection.ExecuteAsync(
            "UPDATE dbo.basales_borrador_barthel_items SET puntuacion_otorgada = 0 WHERE residente_id = @id AND item_codigo = 'COMER'", new { id = residentId.Value });

        var rejected = await Assert.ThrowsAsync<SqlException>(ChangeAnswer);

        Assert.Equal(50454, rejected.Number);
        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, residentId)).Ok);
        Assert.Equal(1, await ChangeAnswer());
    }

    [Fact]
    public async Task Con_el_residente_suspendido_no_se_firma_el_basal_y_al_reanudar_si()
    {
        var (admin, nurse, residentId, baseline) = await SeedDraftAsync("Residente Firma Suspendido", withBarthel: true);
        var draft = (await baseline.LoadBaselineDraftAsync(new LoadBaselineDraftCommand(nurse.ProfileScopeId, nurse.CenterId, residentId))).Value!;
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);
        Task<ApplicationResult<SignBaselineDraftResult>> Sign() => baseline.SignBaselineAsync(new SignBaselineCommand(
            nurse.ProfileScopeId, nurse.CenterId, residentId, draft.Id, draft.DraftRevision, Guid.NewGuid()));

        var whileSuspended = await Sign();
        Assert.False(whileSuspended.Ok, "Se firma el basal con el residente suspendido.");
        Assert.Contains("suspendido", whileSuspended.Error!.Message);

        Assert.True((await status.ResumeAsync(admin.ProfileScopeId, admin.CenterId, residentId)).Ok);
        var afterResuming = await Sign();
        Assert.True(afterResuming.Ok, afterResuming.Error?.Message);
    }

    /// <summary>Un residente con su borrador de basal ya empezado: las nueve áreas y, si se pide, el Barthel.</summary>
    private static async Task<(SeededProfile Admin, SeededProfile Nurse, ResidentId ResidentId, ResidentBaselineApplicationService Baseline)> SeedDraftAsync(
        string name, bool withBarthel)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId,
            [ResidentBaselinePermission.BaselineInitialComplete.ToCode()]);
        var residentId = await AdministracionResidentesTests.CreateResidentAsync(admin, name);
        var baseline = BaselineService(nurse.ExternalSubject);
        Assert.True((await baseline.CreateBaselineDraftAsync(new CreateBaselineDraftCommand(nurse.ProfileScopeId, nurse.CenterId, residentId,
            BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()))).Ok);
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            Assert.True((await baseline.SaveBaselineDraftAreaAsync(
                new SaveBaselineDraftAreaCommand(nurse.ProfileScopeId, nurse.CenterId, residentId, area, answer, null))).Ok);
        }
        if (withBarthel)
        {
            Assert.True((await baseline.SaveBaselineDraftBarthelAsync(new SaveBaselineDraftBarthelCommand(
                nurse.ProfileScopeId, nurse.CenterId, residentId, new DateOnly(2026, 9, 14), BaselineTestData.FullBarthelItems()))).Ok);
        }
        return (admin, nurse, residentId, baseline);
    }

    /// <summary>Trasladar a un residente suspendido sigue siendo posible y se lleva (cancela) su borrador, que no es una escritura clínica de nadie.</summary>
    [Fact]
    public async Task Trasladar_a_un_residente_suspendido_cancela_su_borrador_igualmente()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId,
            [ResidentBaselinePermission.BaselineInitialComplete.ToCode()]);
        var residentId = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Traslado Suspendido");
        Assert.True((await BaselineService(nurse.ExternalSubject).CreateBaselineDraftAsync(new CreateBaselineDraftCommand(
            nurse.ProfileScopeId, nurse.CenterId, residentId, BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null,
            new DateOnly(2026, 9, 14), Guid.NewGuid()))).Ok);
        Assert.True((await EstadoResidenteTests.Build(admin.ExternalSubject).SuspendAsync(
            new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);

        var destination = await AdministracionResidentesTests.AddUnitAsync(admin.CenterId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, SYSUTCDATETIME(), @AccountId)
            """, new { admin.ProfileScopeId, CenterId = admin.CenterId.Value, UnitId = destination.Value, AccountId = admin.AccountId.Value });
        var transfer = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new Identity(admin.ExternalSubject),
            new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));

        var moved = await transfer.TransferAsync(new TransferResidentCommand(
            admin.ProfileScopeId, admin.CenterId, residentId, admin.UnitId, destination, null, null, Guid.NewGuid()));

        Assert.True(moved.Ok, moved.Error?.Message);
        Assert.Equal("CANCELLED", await connection.ExecuteScalarAsync<string>(
            "SELECT estado FROM dbo.basales_borrador WHERE residente_id = @Id", new { Id = residentId.Value }));
    }

    /// <summary>Decisión de Orlando (2026-12-11): anotar una alergia o un cambio de medicación conocido durante el ingreso protege al residente cuando vuelva.</summary>
    [Fact]
    public async Task Con_el_residente_suspendido_la_ficha_de_alergias_se_sigue_actualizando()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, [ProfilePermissions.HealthBackgroundEdit]);
        var residentId = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Ficha Suspendido");
        Assert.True((await EstadoResidenteTests.Build(admin.ExternalSubject).SuspendAsync(
            new SuspendResidentCommand(admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), null))).Ok);
        var health = new HealthBackgroundApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new Identity(nurse.ExternalSubject),
            new SqlHealthBackgroundRepository(TestDatabase.ConnectionFactory));

        var saved = await health.SaveAllergiesAsync(new SaveAllergiesCommand(nurse.ProfileScopeId, nurse.CenterId, residentId, 0, null,
            new AllergyRecordContent(HealthBackgroundState.ConEntradas, [new AllergyItem(AllergyItemType.Alergia, "Fármaco Beta", null)], null)));

        Assert.True(saved.Ok, saved.Error?.Message);
    }

    private static async Task<ApplicationResult<bool>> Ok<T>(Task<ApplicationResult<T>> operation)
    {
        var result = await operation;
        return result.Ok ? ApplicationResult<bool>.Success(true) : ApplicationResult<bool>.Failed(result.Error!);
    }

    private static ResidentBaselineApplicationService BaselineService(string externalSubject)
    {
        var evidenceProvider = new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory);
        var scopes = new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory);
        var session = new Identity(externalSubject);
        var baselines = new SqlBaselineRepository(TestDatabase.ConnectionFactory);
        return new ResidentBaselineApplicationService(
            new CreateResident(evidenceProvider, session, new SqlResidentRepository(TestDatabase.ConnectionFactory)),
            new SignBaseline(evidenceProvider, session, baselines),
            new ReadDirectionBaseline(evidenceProvider, session, baselines, new SqlChangeInboxDirectory(TestDatabase.ConnectionFactory)),
            new CreateBaselineDraft(evidenceProvider, session, baselines),
            new LoadBaselineDraft(scopes, baselines, session),
            new SaveBaselineDraftArea(scopes, baselines, session),
            new SaveBaselineDraftBarthel(scopes, baselines, session),
            new CancelBaselineDraft(scopes, baselines, session));
    }

    private sealed class Identity(string externalSubject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
            Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
    }
}
