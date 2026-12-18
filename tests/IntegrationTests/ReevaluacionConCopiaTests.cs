using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>La reevaluación del basal empieza con una copia del vigente (CJ, 2026-12-17): se cambia solo lo que haya variado, y lo demás conserva quién lo anotó, su fuente y su fecha.</summary>
public class ReevaluacionConCopiaTests
{
    private static readonly string[] BaselinePermissions = ["BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE"];
    private static readonly DateOnly FirstDate = new(2026, 3, 2);
    private static readonly DateOnly SecondDate = new(2026, 9, 14);
    private static readonly DateOnly ThirdDate = new(2026, 11, 20);

    private readonly SqlBaselineRepository _repository = new(TestDatabase.ConnectionFactory);

    private sealed record AreaRow(string Area, string Answer, string? Observation, Guid Author, string Profile, DateTime RecordedAt, string? Source, string? SourceText, DateTime? Date);

    [Fact]
    public async Task El_primer_basal_empieza_en_blanco()
    {
        var (nurse, _, residentId) = await SeedAsync();

        var created = await CreateAsync(nurse, residentId, BaselineReason.Alta, FirstDate);

        Assert.Null(created.CopiedFromVersionNumber);
        var draft = (await _repository.LoadOwnedDraftAsync(Owner(nurse, residentId)))!;
        Assert.Empty(draft.Areas);
        Assert.Null(draft.Barthel.TotalScore);
        Assert.False(draft.Barthel.IsCopied);
    }

    [Fact]
    public async Task La_reevaluacion_copia_todo_y_al_firmar_solo_lo_cambiado_es_de_quien_reevalua()
    {
        var (first, second, residentId) = await SeedAsync();
        await SignFirstAsync(first, residentId);
        var original = await AreasAsync(residentId, 1);

        var operation = Guid.NewGuid();
        var created = await CreateAsync(second, residentId, BaselineReason.RevisionProgramada, SecondDate, operation);
        var retried = await CreateAsync(second, residentId, BaselineReason.RevisionProgramada, SecondDate, operation);

        Assert.Equal(1, created.CopiedFromVersionNumber);
        Assert.Equal(created, retried);
        var draft = (await _repository.LoadOwnedDraftAsync(Owner(second, residentId)))!;
        Assert.Equal(9, draft.Areas.Count);
        Assert.All(draft.Areas, a => Assert.Equal(new CopiedBaselineInformation(InformationSourceCode.Otra, "Cuaderno ficticio", FirstDate), a.Copied));
        Assert.True(draft.Barthel.IsCopied);
        Assert.Equal((FirstDate, 100), (draft.Barthel.AssessmentDate, draft.Barthel.TotalScore));
        Assert.Equal(BaselineTestData.FullBarthelItems().OrderBy(i => i.ItemCode), draft.Barthel.Items.OrderBy(i => i.ItemCode));

        await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(Owner(second, residentId), BaselineArea.AseoHigiene,
            new PersonalCareAreaAnswer(PersonalCareCode.NoDocumentado, BathingCode.NoDocumentado), "Ha cambiado"));
        var edited = (await _repository.LoadOwnedDraftAsync(Owner(second, residentId)))!;
        Assert.Equal(BaselineArea.AseoHigiene, Assert.Single(edited.Areas, a => a.Copied is null).AreaCode);
        await SignAsync(second, residentId, created.DraftId);

        // Lo firmado antes no cambia; en la versión nueva, lo no tocado conserva el autor, la hora, la fuente y la fecha.
        Assert.Equal(original, await AreasAsync(residentId, 1));
        var signed = await AreasAsync(residentId, 2);
        Assert.Equal(
            original.Where(a => a.Area != "ASEO_HIGIENE").Select(a => a with { Source = "OTRA", SourceText = "Cuaderno ficticio", Date = FirstDate.ToDateTime(default) }),
            signed.Where(a => a.Area != "ASEO_HIGIENE"));
        var changed = signed.Single(a => a.Area == "ASEO_HIGIENE");
        Assert.Equal((second.AccountId.Value, "Ha cambiado", null, null), (changed.Author, changed.Observation, changed.Source, changed.Date));

        var input = new ReadCurrentBaselineSummaryInput(second.CenterId, residentId);
        var version = (await _repository.ReadVersionAsync(input, 2))!;
        Assert.Equal((2, true, 1), (version.Header.VersionNumber, version.Header.IsCurrent, version.Header.ReplacesVersionNumber));
        Assert.Equal((SecondDate, FirstDate, 100), (version.InformationDate, version.BarthelDate, version.Header.BarthelTotal));
        Assert.Equal(8, version.Areas.Count(a => a.Copied?.Date == FirstDate));
        Assert.All((await _repository.ReadVersionAsync(input, 1))!.Areas, a => Assert.Null(a.Copied));
    }

    [Fact]
    public async Task En_la_siguiente_reevaluacion_cada_area_conserva_la_fecha_en_que_se_anoto_de_verdad()
    {
        var (first, second, residentId) = await SeedAsync();
        await SignFirstAsync(first, residentId);
        var created = await CreateAsync(second, residentId, BaselineReason.CambioFuncionalConsolidado, SecondDate);
        await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(Owner(second, residentId), BaselineArea.AseoHigiene,
            new PersonalCareAreaAnswer(PersonalCareCode.NoDocumentado, BathingCode.NoDocumentado), null));
        await SignAsync(second, residentId, created.DraftId);

        Assert.Equal(2, (await CreateAsync(first, residentId, BaselineReason.RevisionProgramada, ThirdDate)).CopiedFromVersionNumber);

        var draft = (await _repository.LoadOwnedDraftAsync(Owner(first, residentId)))!;
        // La fuente de la segunda no lleva texto: no debe heredar el «Otra» de la primera.
        Assert.Equal(new CopiedBaselineInformation(InformationSourceCode.ValoracionDirecta, null, SecondDate), draft.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).Copied);
        Assert.All(draft.Areas.Where(a => a.AreaCode != BaselineArea.AseoHigiene),
            a => Assert.Equal(new CopiedBaselineInformation(InformationSourceCode.Otra, "Cuaderno ficticio", FirstDate), a.Copied));
    }

    [Fact]
    public async Task El_Barthel_copiado_se_corrige_entero_y_pasa_a_ser_de_quien_lo_guarda()
    {
        var (first, second, residentId) = await SeedAsync();
        await SignFirstAsync(first, residentId);
        var created = await CreateAsync(second, residentId, BaselineReason.RevisionProgramada, SecondDate);

        await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(Owner(second, residentId), SecondDate, BaselineTestData.LowestBarthelItems()));

        var barthel = (await _repository.LoadOwnedDraftAsync(Owner(second, residentId)))!.Barthel;
        Assert.False(barthel.IsCopied);
        await SignAsync(second, residentId, created.DraftId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var rows = (await connection.QueryAsync<(int Version, Guid Author, DateTime Date, int Total, int Items)>("""
            SELECT v.numero_version, b.registrado_por_cuenta_id, b.fecha_valoracion, b.puntuacion_total,
                   (SELECT COUNT(*) FROM dbo.basales_version_barthel_items i WHERE i.barthel_id = b.id)
              FROM dbo.basales_version v JOIN dbo.basales_version_barthel b ON b.version_basal_id = v.id
             WHERE v.residente_id = @Id ORDER BY v.numero_version
            """, new { Id = residentId.Value })).ToList();
        Assert.Equal(
            [(1, first.AccountId.Value, FirstDate.ToDateTime(default), 100, 10),
             (2, second.AccountId.Value, SecondDate.ToDateTime(default), BaselineTestData.LowestBarthelItems().Sum(i => i.AwardedScore), 10)],
            rows);
    }

    /// <summary>Firmar sin cambiar nada, dos veces y con otro perfil por medio: en la segunda y la tercera versión todo sigue siendo de quien lo anotó en la primera.</summary>
    [Fact]
    public async Task Firmar_sin_cambiar_nada_conserva_la_autoria_de_la_primera_version_tambien_desde_Medicina_y_en_la_tercera()
    {
        var (nurse, secondNurse, residentId) = await SeedAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, BaselinePermissions);
        await SignFirstAsync(nurse, residentId);
        var copied = (await AreasAsync(residentId, 1))
            .Select(a => a with { Source = "OTRA", SourceText = "Cuaderno ficticio", Date = FirstDate.ToDateTime(default) }).ToList();
        var barthel = await BarthelAsync(residentId, 1);
        Assert.Equal(10, barthel.Count);

        var second = await CreateAsync(doctor, residentId, BaselineReason.RevisionProgramada, SecondDate, profile: SystemProfile.Medicina);
        await SignAsync(doctor, residentId, second.DraftId, SystemProfile.Medicina);
        var third = await CreateAsync(secondNurse, residentId, BaselineReason.RevisionProgramada, ThirdDate);
        await SignAsync(secondNurse, residentId, third.DraftId);

        Assert.Equal(9, copied.Count(a => a.Profile == "ENFERMERIA" && a.Author == nurse.AccountId.Value));
        Assert.Equal(copied, await AreasAsync(residentId, 2));
        Assert.Equal(copied, await AreasAsync(residentId, 3));
        Assert.Equal(barthel, await BarthelAsync(residentId, 2));
        Assert.Equal(barthel, await BarthelAsync(residentId, 3));
    }

    /// <summary>Lo que enseñan la confirmación y la versión firmada: el perfil y la fecha de quien anotó cada parte, no los de quien firma.</summary>
    [Fact]
    public async Task Lo_copiado_dice_el_perfil_y_la_fecha_de_quien_lo_anoto_y_lo_cambiado_los_de_quien_lo_cambia()
    {
        var (nurse, _, residentId) = await SeedAsync();
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, BaselinePermissions);
        await SignFirstAsync(nurse, residentId);
        var input = new ReadCurrentBaselineSummaryInput(nurse.CenterId, residentId);
        var original = (await _repository.ReadVersionAsync(input, 1))!;
        Assert.All(original.Areas, a => Assert.Equal(SystemProfile.Enfermeria, a.RecordedBy!.Profile));

        var created = await CreateAsync(doctor, residentId, BaselineReason.RevisionProgramada, SecondDate, profile: SystemProfile.Medicina);
        var owner = Owner(doctor, residentId, SystemProfile.Medicina);
        await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, BaselineArea.AseoHigiene,
            new PersonalCareAreaAnswer(PersonalCareCode.NoDocumentado, BathingCode.NoDocumentado), null));
        var draft = (await _repository.LoadOwnedDraftAsync(owner))!;
        Assert.Equal(original.BarthelRecordedBy, draft.Barthel.RecordedBy);
        Assert.Equal(SystemProfile.Medicina, draft.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).RecordedBy.Profile);
        Assert.Equal(RecordedBy(original.Areas), draft.Areas.Where(a => a.Copied is not null).OrderBy(a => a.AreaCode).Select(a => (a.AreaCode, a.RecordedBy)));
        await SignAsync(doctor, residentId, created.DraftId, SystemProfile.Medicina);

        var version = (await _repository.ReadVersionAsync(input, 2))!;
        Assert.Equal(SystemProfile.Medicina, version.Header.SignedByProfile);
        Assert.Equal(original.BarthelRecordedBy, version.BarthelRecordedBy);
        Assert.Equal(RecordedBy(original.Areas), RecordedBy(version.Areas));
        var changed = version.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).RecordedBy!;
        Assert.Equal(SystemProfile.Medicina, changed.Profile);
        Assert.True(changed.At > original.Areas.Max(a => a.RecordedBy!.At));

        static IEnumerable<(BaselineArea, BaselineRecordedBy)> RecordedBy(IEnumerable<BaselineAreaSummary> areas) =>
            areas.Where(a => a.AreaCode != BaselineArea.AseoHigiene).OrderBy(a => a.AreaCode).Select(a => (a.AreaCode, a.RecordedBy!));
    }

    /// <summary>A una reevaluación aporta quien tiene el permiso de reevaluar, no el del primer basal, y el rechazo no deja rastro en la auditoría. Lo copiado del basal
    /// anterior no sale como un cambio de otra persona aunque lo anotara otra cuenta: solo lo que se guarda en el borrador (Orlando, 2026-12-18).</summary>
    [Fact]
    public async Task A_una_reevaluacion_aporta_quien_puede_reevaluar_y_lo_copiado_no_sale_como_aportacion()
    {
        var (first, second, residentId) = await SeedAsync();
        var onlyInitial = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, first.CenterId, first.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var reevaluator = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, first.CenterId, first.UnitId, ["BASELINE_REEVALUATE"]);
        await SignFirstAsync(first, residentId);
        var created = await CreateAsync(second, residentId, BaselineReason.RevisionProgramada, SecondDate);
        var owner = Owner(second, residentId);
        var copied = (await _repository.LoadOwnedDraftAsync(owner))!;
        var answer = new PersonalCareAreaAnswer(PersonalCareCode.NoDocumentado, BathingCode.NoDocumentado);
        var withoutPermission = Owner(onlyInitial, residentId, SystemProfile.Medicina);
        var contributor = Owner(reevaluator, residentId, SystemProfile.Medicina);

        var rejectedArea = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(withoutPermission, BaselineArea.AseoHigiene, answer, null)));
        var rejectedBarthel = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(withoutPermission, SecondDate, BaselineTestData.LowestBarthelItems())));
        await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(contributor, BaselineArea.AseoHigiene, answer, null));
        await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(contributor, SecondDate, BaselineTestData.LowestBarthelItems()));
        var changed = (await _repository.LoadOwnedDraftAsync(owner))!;

        Assert.Equal(9, copied.Areas.Count);
        Assert.All(copied.Areas, a => Assert.Null(a.ContributedBy));
        Assert.True(copied.Barthel.IsCopied);
        Assert.Null(copied.Barthel.ContributedBy);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", rejectedArea.Code);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", rejectedBarthel.Code);
        Assert.Equal(SystemProfile.Medicina, changed.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).ContributedBy!.Profile);
        Assert.All(changed.Areas.Where(a => a.AreaCode != BaselineArea.AseoHigiene), a => Assert.Null(a.ContributedBy));
        Assert.Equal(SystemProfile.Medicina, changed.Barthel.ContributedBy!.Profile);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        // Lo copiado es de otra cuenta (la que firmó el primer basal), y aun así no sale como aportación.
        Assert.Equal(first.AccountId.Value, await connection.QuerySingleAsync<Guid>(
            "SELECT DISTINCT registrado_por_cuenta_id FROM dbo.basales_borrador_areas WHERE borrador_id = @Id AND area_codigo <> @Changed",
            new { Id = created.DraftId.Value, Changed = BaselineArea.AseoHigiene.ToCode() }));
        Assert.Equal(
            new[] { (reevaluator.AccountId.Value, BaselineArea.AseoHigiene.ToCode()), (reevaluator.AccountId.Value, "BARTHEL") }.OrderBy(r => r.Item2),
            (await connection.QueryAsync<(Guid, string)>(
                "SELECT cuenta_id, justificacion FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CONTRIBUTE'",
                new { Id = created.DraftId.Value })).OrderBy(r => r.Item2));
    }

    [Fact]
    public async Task Tras_cancelar_un_borrador_editado_el_siguiente_vuelve_a_copiar_el_vigente()
    {
        var (nurse, _, residentId) = await SeedAsync();
        await SignFirstAsync(nurse, residentId);
        await CreateAsync(nurse, residentId, BaselineReason.RevisionProgramada, SecondDate);
        var untouched = (await _repository.LoadOwnedDraftAsync(Owner(nurse, residentId)))!;
        await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(Owner(nurse, residentId), BaselineArea.AseoHigiene,
            new PersonalCareAreaAnswer(PersonalCareCode.NoDocumentado, BathingCode.NoDocumentado), "No debe quedar"));
        await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(Owner(nurse, residentId), SecondDate, BaselineTestData.LowestBarthelItems()));
        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(Owner(nurse, residentId), "Se empieza de nuevo"));

        Assert.Equal(1, (await CreateAsync(nurse, residentId, BaselineReason.RevisionProgramada, ThirdDate)).CopiedFromVersionNumber);

        var draft = (await _repository.LoadOwnedDraftAsync(Owner(nurse, residentId)))!;
        Assert.Equal(9, draft.Areas.Count);
        Assert.Equal(
            untouched.Areas.OrderBy(a => a.AreaCode).Select(a => (a.AreaCode, a.Observation, a.RecordedAt, a.Copied)),
            draft.Areas.OrderBy(a => a.AreaCode).Select(a => (a.AreaCode, a.Observation, a.RecordedAt, a.Copied)));
        Assert.Equal(untouched.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).Answer, draft.Areas.Single(a => a.AreaCode == BaselineArea.AseoHigiene).Answer);
        Assert.Equal((true, FirstDate, 100), (draft.Barthel.IsCopied, draft.Barthel.AssessmentDate, draft.Barthel.TotalScore));
    }

    /// <summary>Cada creación escribe ahora el borrador, nueve áreas y el Barthel en la misma transacción: las de otros centros no deben esperarla ni chocar con ella (error 1205).</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Reevaluar_a_la_vez_en_ocho_centros_no_se_estorba()
    {
        var all = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            var (nurse, _, residentId) = await SeedAsync();
            await SignFirstAsync(nurse, residentId);
            return (nurse, residentId);
        }));

        var errors = await Task.WhenAll(all.Select(x => Task.Run(async () =>
        {
            for (var round = 0; round < 15; round++)
            {
                try
                {
                    await CreateAsync(x.nurse, x.residentId, BaselineReason.RevisionProgramada, SecondDate);
                    await _repository.CancelDraftAsync(new CancelBaselineDraftInput(Owner(x.nurse, x.residentId), "Se repite"));
                }
                catch (SqlException error)
                {
                    return $"ronda {round}, SQL {error.Number}: {error.Message}";
                }
            }
            return null;
        })));

        Assert.All(errors, Assert.Null);
    }

    /// <summary>El permiso que se exige sale del motivo: con «Alta» sobre un basal ya firmado se reevaluaba solo con el permiso del primer basal.</summary>
    [Theory]
    [InlineData(false, BaselineReason.RevisionProgramada)]
    [InlineData(false, BaselineReason.CambioFuncionalConsolidado)]
    [InlineData(true, BaselineReason.Alta)]
    public async Task Un_motivo_que_no_encaja_con_el_basal_no_crea_el_borrador(bool signed, BaselineReason reason)
    {
        var (nurse, _, residentId) = await SeedAsync();
        if (signed)
        {
            await SignFirstAsync(nurse, residentId);
        }

        var refused = await ApplicationResultRunner.RunAsync(() => CreateAsync(nurse, residentId, reason, SecondDate));

        Assert.Equal((ApplicationFailureCode.Conflict, ApplicationResultRunner.BaselineReasonMismatchMessage), (refused.Error!.Code, refused.Error.Message));
        Assert.Null(await _repository.LoadOwnedDraftAsync(Owner(nurse, residentId)));

        var accepted = await CreateAsync(nurse, residentId, signed ? BaselineReason.CambioFuncionalConsolidado : BaselineReason.Alta, SecondDate);
        Assert.Equal(signed ? 1 : null, accepted.CopiedFromVersionNumber);
    }

    /// <summary>La baja no borra el basal: al volver, el que tenía sigue vigente y lo que toca es reevaluarlo (Orlando, 2026-12-17).</summary>
    [Fact]
    public async Task Quien_vuelve_tras_una_baja_conserva_su_basal_y_necesita_una_reevaluacion()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, BaselinePermissions);
        var residentId = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Que Vuelve");
        await SignFirstAsync(nurse, residentId);
        var status = EstadoResidenteTests.Build(admin.ExternalSubject);
        Assert.True((await status.DischargeAsync(new DischargeResidentCommand(
            admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, null))).Ok);
        Assert.True((await status.ReactivateAsync(new ReactivateResidentCommand(
            admin.ProfileScopeId, admin.CenterId, residentId, Guid.NewGuid(), admin.UnitId, null, null))).Ok);

        var refused = await ApplicationResultRunner.RunAsync(() => CreateAsync(nurse, residentId, BaselineReason.Alta, SecondDate));
        Assert.Equal(ApplicationResultRunner.BaselineReasonMismatchMessage, refused.Error!.Message);
        Assert.Equal(1, (await CreateAsync(nurse, residentId, BaselineReason.RevisionProgramada, SecondDate)).CopiedFromVersionNumber);
    }

    private static async Task<(SeededProfile First, SeededProfile Second, ResidentId ResidentId)> SeedAsync()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var first = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, BaselinePermissions);
        var second = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, BaselinePermissions);
        return (first, second, await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Reevaluado"));
    }

    private async Task SignFirstAsync(SeededProfile nurse, ResidentId residentId)
    {
        var created = await _repository.CreateDraftAsync(new CreateBaselineDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, residentId,
            BaselineReason.Alta, InformationSourceCode.Otra, "Cuaderno ficticio", FirstDate, Guid.NewGuid()));
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(Owner(nurse, residentId), area, answer, $"Nota de {area}"));
        }
        await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(Owner(nurse, residentId), FirstDate, BaselineTestData.FullBarthelItems()));
        await SignAsync(nurse, residentId, created.DraftId);
    }

    private Task<CreateBaselineDraftResult> CreateAsync(SeededProfile nurse, ResidentId residentId, BaselineReason reason, DateOnly date, Guid? operation = null,
        SystemProfile profile = SystemProfile.Enfermeria) =>
        _repository.CreateDraftAsync(new CreateBaselineDraftInput(nurse.AccountId, profile, nurse.CenterId, nurse.UnitId, residentId,
            reason, InformationSourceCode.ValoracionDirecta, null, date, operation ?? Guid.NewGuid()));

    private async Task SignAsync(SeededProfile nurse, ResidentId residentId, BaselineDraftId draftId, SystemProfile profile = SystemProfile.Enfermeria) =>
        await _repository.SignDraftAsync(new SignBaselineDraftInput(nurse.AccountId, profile, nurse.CenterId, nurse.UnitId, residentId, draftId,
            (await _repository.LoadOwnedDraftAsync(Owner(nurse, residentId, profile)))!.DraftRevision, Guid.NewGuid()));

    private static OwnedActiveDraftInput Owner(SeededProfile nurse, ResidentId residentId, SystemProfile profile = SystemProfile.Enfermeria) =>
        new(nurse.AccountId, profile, nurse.CenterId, residentId);

    /// <summary>Una fila por ítem, con los datos del Barthel repetidos en cada una.</summary>
    private static async Task<List<(Guid Author, string Profile, DateTime RecordedAt, DateTime Date, int Total, string Item, string Option)>> BarthelAsync(ResidentId residentId, int version)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await connection.QueryAsync<(Guid, string, DateTime, DateTime, int, string, string)>("""
            SELECT b.registrado_por_cuenta_id, b.registrado_por_perfil, b.registrado_en, b.fecha_valoracion, b.puntuacion_total, i.item_codigo, i.opcion_seleccionada_codigo
              FROM dbo.basales_version v
              JOIN dbo.basales_version_barthel b ON b.version_basal_id = v.id
              JOIN dbo.basales_version_barthel_items i ON i.barthel_id = b.id
             WHERE v.residente_id = @Id AND v.numero_version = @version ORDER BY i.item_codigo
            """, new { Id = residentId.Value, version })).ToList();
    }

    private static async Task<List<AreaRow>> AreasAsync(ResidentId residentId, int version)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await connection.QueryAsync<AreaRow>("""
            SELECT a.area_codigo AS Area, a.respuestas_json AS Answer, a.observacion AS Observation, a.registrado_por_cuenta_id AS Author,
                   a.registrado_por_perfil AS Profile, a.registrado_en AS RecordedAt,
                   a.fuente_informacion_sustituta_codigo AS Source, a.fuente_informacion_sustituta_otro_texto AS SourceText, a.fecha_informacion_sustituta AS Date
              FROM dbo.basales_version_areas a JOIN dbo.basales_version v ON v.id = a.version_basal_id
             WHERE v.residente_id = @Id AND v.numero_version = @version ORDER BY a.area_codigo
            """, new { Id = residentId.Value, version })).ToList();
    }
}
