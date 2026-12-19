using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>Lo que un borrador de basal no deja hacer: guardar el Barthel a quien no tiene el permiso que haría falta para crearlo o cuando ya no está activo, firmar
/// un Barthel que no está entero, que dos acciones a la vez sobre el mismo borrador dejen una mezcla de las dos, y pisar lo que otra persona ha guardado mientras
/// estaba abierto. Con ese permiso, otra persona aporta (CJ, 2026-12-17, 1.2): queda en la auditoría y quien creó el borrador lo ve con su nombre.</summary>
public class BorradorBasalProteccionesTests
{
    private static readonly string[] BaselinePermissions = ["BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE"];
    private static readonly DateOnly OriginalDate = new(2026, 9, 14);
    private static readonly string Original = Expected(OriginalDate, BaselineTestData.FullBarthelItems());

    private readonly SqlBaselineRepository _repository = new(TestDatabase.ConnectionFactory);

    private sealed record Draft(SeededProfile Nurse, OwnedActiveDraftInput Owner, BaselineDraftId Id);

    [Theory]
    [InlineData("otra cuenta sin el permiso")]
    [InlineData("otro perfil sin el permiso")]
    [InlineData("otro centro")]
    [InlineData("firmado")]
    [InlineData("cancelado")]
    public async Task El_Barthel_de_un_borrador_ajeno_o_que_ya_no_esta_activo_no_se_cambia(string situation)
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var writer = draft.Owner;
        switch (situation)
        {
            // En la misma unidad y con el otro permiso de basal: le falta el que haría falta para crear este borrador, que es de alta (aportar lo exige; Orlando, 2026-12-18).
            case "otra cuenta sin el permiso":
                writer = writer with { AccountId = (await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, ["BASELINE_REEVALUATE"])).AccountId };
                break;
            case "otro perfil sin el permiso":
                await GrantAsync(nurse.AccountId, SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, "BASELINE_REEVALUATE");
                writer = writer with { ActiveProfile = SystemProfile.Medicina };
                break;
            case "otro centro":
                var other = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
                await GrantAsync(nurse.AccountId, SystemProfile.Enfermeria, other.CenterId, other.UnitId);
                writer = writer with { CenterId = other.CenterId };
                break;
            case "firmado":
                await SignAsync(draft, await RevisionAsync(draft));
                break;
            default:
                await _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner, "Se repite"));
                break;
        }
        var revision = await RevisionAsync(draft);

        var rejected = await Assert.ThrowsAsync<DomainValidationException>(() => SaveLowestAsync(writer));

        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", rejected.Code);
        Assert.Equal(Original, await StoredBarthelAsync(draft));
        Assert.Equal(revision, await RevisionAsync(draft));
    }

    /// <summary>Con el permiso que haría falta para crear el borrador, otra cuenta u otro perfil de la misma cambian su Barthel: queda en la auditoría sin el contenido,
    /// quien creó el borrador lo ve con el nombre, el perfil y la hora de quien aportó (quien aporta, sin ningún nombre), solo quien lo creó lo cancela o lo firma,
    /// y la versión firmada conserva la cuenta de quien aportó.</summary>
    [Theory]
    [InlineData("otra cuenta")]
    [InlineData("otro perfil")]
    public async Task Con_el_permiso_otra_persona_aporta_queda_en_la_auditoria_y_solo_firma_quien_lo_creo(string situation)
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        SeededProfile? other = null;
        OwnedActiveDraftInput writer;
        if (situation == "otra cuenta")
        {
            other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
            using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
            await connection.ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = N'Ana Prueba Aporta' WHERE id = @Id", new { Id = other.AccountId.Value });
            writer = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        }
        else
        {
            await GrantAsync(nurse.AccountId, SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
            writer = draft.Owner with { ActiveProfile = SystemProfile.Medicina };
        }
        var revision = await RevisionAsync(draft);

        await SaveLowestAsync(writer);
        var asOwner = (await _repository.LoadOwnedDraftAsync(draft.Owner))!;
        var asWriter = (await _repository.LoadOwnedDraftAsync(writer))!;
        var cancel = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.CancelDraftAsync(new CancelBaselineDraftInput(writer, "No es mío")));
        var sign = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.SignDraftAsync(new SignBaselineDraftInput(
            writer.AccountId, SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, writer.ResidentId, draft.Id, revision + 1, Guid.NewGuid())));
        await SignAsync(draft, revision + 1);

        Assert.Equal(Expected(new DateOnly(2026, 9, 15), BaselineTestData.LowestBarthelItems()), await StoredBarthelAsync(draft, signed: true));
        Assert.True(asOwner.IsOwn);
        Assert.Equal(SystemProfile.Enfermeria, asOwner.CreatedByProfile);
        var contribution = Assert.IsType<BaselineContribution>(asOwner.Barthel.ContributedBy);
        Assert.Equal(other is null ? nurse.ExternalSubject : "Ana Prueba Aporta", contribution.Name);
        Assert.Equal(SystemProfile.Medicina, contribution.Profile);
        Assert.Equal(asOwner.Barthel.RecordedAt, contribution.At);
        Assert.All(asOwner.Areas, area => Assert.Null(area.ContributedBy));
        Assert.False(asWriter.IsOwn);
        Assert.Equal(SystemProfile.Enfermeria, asWriter.CreatedByProfile);
        Assert.Null(asWriter.Barthel.ContributedBy);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", cancel.Code);
        Assert.Equal("BASELINE_SIGN_NOT_AUTHORIZED", sign.Code);
        using var check = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal((writer.AccountId.Value, "MEDICINA", "BARTHEL"), await check.QuerySingleAsync<(Guid, string, string)>("""
            SELECT cuenta_id, perfil_activo, justificacion FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CONTRIBUTE'
            """, new { Id = draft.Id.Value }));
        Assert.Equal((writer.AccountId.Value, "MEDICINA"), await check.QuerySingleAsync<(Guid, string)>(
            "SELECT registrado_por_cuenta_id, registrado_por_perfil FROM dbo.basales_version_barthel WHERE residente_id = @Id", new { Id = draft.Owner.ResidentId.Value }));
    }

    /// <summary>Lo que se guarda tiene que partir de lo que había al abrir el formulario: si otra persona (al aportar, o la misma en otra pestaña) ha guardado esa área
    /// o el Barthel mientras tanto, no se pisa. Sin la comprobación (pantallas abiertas antes de este cambio) se guarda como siempre.</summary>
    [Theory]
    [InlineData("área")]
    [InlineData("Barthel")]
    public async Task Lo_guardado_por_otra_persona_mientras_estaba_abierto_no_se_pisa(string part)
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, BaselinePermissions);
        var writer = draft.Owner with { AccountId = other.AccountId };
        DateTimeOffset? SavedAt(BaselineDraftDetail detail) =>
            part == "área" ? detail.Areas.Single(a => a.AreaCode == BaselineArea.Movilidad).RecordedAt : detail.Barthel.RecordedAt;
        BaselineContribution? ContributedBy(BaselineDraftDetail detail) =>
            part == "área" ? detail.Areas.Single(a => a.AreaCode == BaselineArea.Movilidad).ContributedBy : detail.Barthel.ContributedBy;
        Task SaveAsync(OwnedActiveDraftInput who, bool check, DateTimeOffset? seenAt) => part == "área"
            ? _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(who, BaselineArea.Movilidad, BaselineTestData.NineAreas()[0].Answer, null, check, seenAt))
            : _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(who, OriginalDate, BaselineTestData.FullBarthelItems(), check, seenAt));
        // Las dos personas abren la misma área (o el Barthel) a la vez.
        var opened = SavedAt((await _repository.LoadOwnedDraftAsync(draft.Owner))!);

        await SaveAsync(writer, true, opened);
        var revision = await RevisionAsync(draft);
        var stale = await Assert.ThrowsAsync<DomainValidationException>(() => SaveAsync(draft.Owner, true, opened));
        var notSeen = await Assert.ThrowsAsync<DomainValidationException>(() => SaveAsync(draft.Owner, true, null));
        var afterRejections = (await _repository.LoadOwnedDraftAsync(draft.Owner))!;
        var revisionAfterRejections = await RevisionAsync(draft);
        await SaveAsync(draft.Owner, true, SavedAt(afterRejections));
        var reopened = (await _repository.LoadOwnedDraftAsync(draft.Owner))!;
        await SaveAsync(writer, false, null);

        Assert.Equal("BASELINE_DRAFT_PART_CHANGED", stale.Code);
        Assert.Equal("BASELINE_DRAFT_PART_CHANGED", notSeen.Code);
        Assert.Equal(revision, revisionAfterRejections);
        Assert.NotNull(ContributedBy(afterRejections));
        Assert.Null(ContributedBy(reopened));
        using var check = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(2, await check.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CONTRIBUTE' AND justificacion = @Part",
            new { Id = draft.Id.Value, Part = part == "área" ? "MOVILIDAD" : "BARTHEL" }));
    }

    /// <summary>Con el permiso que haría falta, pero en otra unidad del mismo centro, no se aporta: no se ve el borrador, no se guarda nada y no queda rastro en
    /// la auditoría.</summary>
    [Fact]
    public async Task Desde_otra_unidad_del_mismo_centro_no_se_aporta()
    {
        var draft = await DraftAsync();
        var otherUnit = UnitId.From(Guid.NewGuid());
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
                VALUES (@Id, @Center, @Code, @Code, 'ACTIVE', SYSUTCDATETIME(), (SELECT servicio_codigo FROM dbo.servicios_centro WHERE centro_id = @Center))
                """, new { Id = otherUnit.Value, Center = draft.Nurse.CenterId.Value, Code = $"TEST-UNIT-{Guid.NewGuid():N}"[..22] });
        }
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, draft.Nurse.CenterId, otherUnit, BaselinePermissions);
        var writer = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        var revision = await RevisionAsync(draft);

        var seen = await _repository.LoadOwnedDraftAsync(writer);
        var barthel = await Assert.ThrowsAsync<DomainValidationException>(() => SaveLowestAsync(writer));
        var area = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(writer, BaselineArea.Movilidad, BaselineTestData.NineAreas()[0].Answer, null)));

        Assert.Null(seen);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", barthel.Code);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", area.Code);
        Assert.Equal(Original, await StoredBarthelAsync(draft));
        Assert.Equal(revision, await RevisionAsync(draft));
        Assert.Equal(0, await ContributionsAsync(draft));
    }

    /// <summary>Si a quien aporta le retiran el permiso con el formulario abierto, lo que envía ya no se guarda ni deja rastro en la auditoría, y el borrador
    /// deja de abrírsele.</summary>
    [Fact]
    public async Task Si_le_retiran_el_permiso_con_el_formulario_abierto_ya_no_aporta()
    {
        var draft = await DraftAsync();
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, draft.Nurse.CenterId, draft.Nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var writer = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        var opened = (await _repository.LoadOwnedDraftAsync(writer))!;
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync(
                "UPDATE dbo.permisos_perfil SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By WHERE ambito_perfil_id = @Scope",
                new { By = draft.Nurse.AccountId.Value, Scope = other.ProfileScopeId });
        }
        var revision = await RevisionAsync(draft);

        var rejected = await Assert.ThrowsAsync<DomainValidationException>(() => _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(
            writer, new DateOnly(2026, 9, 15), BaselineTestData.LowestBarthelItems(), true, opened.Barthel.RecordedAt)));

        Assert.False(opened.IsOwn);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", rejected.Code);
        Assert.Equal(Original, await StoredBarthelAsync(draft));
        Assert.Equal(revision, await RevisionAsync(draft));
        Assert.Equal(0, await ContributionsAsync(draft));
        Assert.Null(await _repository.LoadOwnedDraftAsync(writer));
    }

    /// <summary>Quien creó el borrador y quien aporta guardan a la vez el Barthel, abierto en el mismo estado: van uno detrás de otro, y el segundo no pisa al
    /// primero, se rechaza. En la auditoría solo queda la aportación si fue la que se guardó.</summary>
    [Theory]
    [InlineData("quien lo creó")]
    [InlineData("quien aporta")]
    [Trait("Categoria", "Concurrencia")]
    public async Task Quien_lo_creo_y_quien_aporta_guardando_a_la_vez_no_se_pisan(string first)
    {
        var draft = await DraftAsync();
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, draft.Nurse.CenterId, draft.Nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var contributor = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        var opened = (await _repository.LoadOwnedDraftAsync(draft.Owner))!.Barthel.RecordedAt;
        var ownerItems = BaselineTestData.LowestBarthelItems();
        var contributorItems = BaselineTestData.FullBarthelItems();
        contributorItems[0] = new BarthelItem(BarthelItemCode.Comer, "DEPENDIENTE", BarthelCatalog.ScoreOf(BarthelItemCode.Comer, "DEPENDIENTE"));
        var ownerFirst = first == "quien lo creó";
        Task SaveAsync(bool owner) => _repository.SaveBarthelAsync(owner
            ? new SaveBaselineDraftBarthelInput(draft.Owner, new DateOnly(2026, 9, 15), ownerItems, true, opened)
            : new SaveBaselineDraftBarthelInput(contributor, new DateOnly(2026, 9, 16), contributorItems, true, opened));

        // Los dos hacen cola en la ficha del residente, que retiene esta transacción, y se sueltan cuando ya están esperando en el orden de la prueba.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @Id", new { Id = draft.Owner.ResidentId.Value }, holding);
        var firstTask = Task.Run(() => SaveAsync(ownerFirst));
        await WaitForQueueAsync(holder, holding, 1);
        var secondTask = Task.Run(() => SaveAsync(!ownerFirst));
        await WaitForQueueAsync(holder, holding, 2);
        holding.Commit();

        await firstTask.WaitAsync(TimeSpan.FromSeconds(30));
        var error = await Record.ExceptionAsync(() => secondTask.WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.Equal("BASELINE_DRAFT_PART_CHANGED", Assert.IsType<DomainValidationException>(error).Code);
        Assert.Equal(ownerFirst ? Expected(new DateOnly(2026, 9, 15), ownerItems) : Expected(new DateOnly(2026, 9, 16), contributorItems),
            await StoredBarthelAsync(draft));
        Assert.Equal(ownerFirst ? 0 : 1, await ContributionsAsync(draft));
    }

    [Theory]
    [InlineData("sin Barthel")]
    [InlineData("falta una respuesta")]
    [InlineData("el total no cuadra")]
    public async Task No_se_firma_un_Barthel_incompleto_o_cuyo_total_no_cuadra(string problem)
    {
        var draft = await DraftAsync(withBarthel: problem != "sin Barthel");
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var damaged = problem switch
        {
            "falta una respuesta" => await connection.ExecuteAsync("""
                DELETE FROM dbo.basales_borrador_barthel_items
                 WHERE item_codigo = 'ESCALERAS' AND barthel_id = (SELECT id FROM dbo.basales_borrador_barthel WHERE borrador_id = @Id)
                """, new { Id = draft.Id.Value }),
            "el total no cuadra" => await connection.ExecuteAsync(
                "UPDATE dbo.basales_borrador_barthel SET puntuacion_total = 95 WHERE borrador_id = @Id", new { Id = draft.Id.Value }),
            _ => 1,
        };
        Assert.Equal(1, damaged);
        var revision = await RevisionAsync(draft);

        var rejected = await Assert.ThrowsAsync<DomainValidationException>(() => SignAsync(draft, revision));

        Assert.Equal("BASELINE_BARTHEL_INCOMPLETE", rejected.Code);
        Assert.Equal(("ACTIVE", 0), await StateAndVersionsAsync(draft));
    }

    /// <summary>Dos acciones a la vez sobre el mismo borrador van una detrás de otra. La segunda se encuentra lo que dejó la primera: lo guarda entero encima o se rechaza, sin mezclas.</summary>
    [Theory]
    [InlineData("guardar", "guardar", null, "ACTIVE", "el segundo")]
    [InlineData("guardar", "firmar", "BASELINE_DRAFT_REVISION_CONFLICT", "ACTIVE", "el primero")]
    [InlineData("firmar", "guardar", "BASELINE_DRAFT_NOT_AUTHORIZED", "SIGNED", "el original")]
    [InlineData("guardar", "cancelar", null, "CANCELLED", "el primero")]
    [InlineData("cancelar", "guardar", "BASELINE_DRAFT_NOT_AUTHORIZED", "CANCELLED", "el original")]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_acciones_a_la_vez_sobre_el_mismo_borrador_no_se_mezclan(string first, string second, string? secondError, string state, string barthel)
    {
        var draft = await DraftAsync();
        var revision = await RevisionAsync(draft);
        var firstItems = BaselineTestData.LowestBarthelItems();
        var secondItems = BaselineTestData.FullBarthelItems();
        secondItems[0] = new BarthelItem(BarthelItemCode.Comer, "DEPENDIENTE", BarthelCatalog.ScoreOf(BarthelItemCode.Comer, "DEPENDIENTE"));
        Task RunAsync(string action, DateOnly date, IReadOnlyList<BarthelItem> items) => action switch
        {
            "guardar" => _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(draft.Owner, date, items)),
            "firmar" => SignAsync(draft, revision),
            _ => _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner, "Se repite")),
        };

        // Las dos hacen cola en la ficha del residente, que retiene esta transacción, y se sueltan cuando ya están esperando en el orden de la prueba.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @Id", new { Id = draft.Owner.ResidentId.Value }, holding);
        async Task WaitForQueueAsync(int length)
        {
            var limit = DateTime.UtcNow.AddSeconds(30);
            while (await holder.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM sys.dm_exec_requests r
                 WHERE r.blocking_session_id = @@SPID
                    OR r.blocking_session_id IN (SELECT w.session_id FROM sys.dm_exec_requests w WHERE w.blocking_session_id = @@SPID)
                """, transaction: holding) < length)
            {
                Assert.True(DateTime.UtcNow < limit, $"No han llegado a esperar {length} acciones.");
                await Task.Delay(50);
            }
        }
        var firstTask = Task.Run(() => RunAsync(first, new DateOnly(2026, 9, 15), firstItems));
        await WaitForQueueAsync(1);
        var secondTask = Task.Run(() => RunAsync(second, new DateOnly(2026, 9, 16), secondItems));
        await WaitForQueueAsync(2);
        holding.Commit();

        await firstTask.WaitAsync(TimeSpan.FromSeconds(30));
        var error = await Record.ExceptionAsync(() => secondTask.WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.Equal(secondError, error is null ? null : Assert.IsType<DomainValidationException>(error).Code);
        Assert.Equal((state, state == "SIGNED" ? 1 : 0), await StateAndVersionsAsync(draft));
        Assert.Equal(barthel switch
        {
            "el primero" => Expected(new DateOnly(2026, 9, 15), firstItems),
            "el segundo" => Expected(new DateOnly(2026, 9, 16), secondItems),
            _ => Original,
        }, await StoredBarthelAsync(draft));
        if (state == "SIGNED")
        {
            Assert.Equal(Original, await StoredBarthelAsync(draft, signed: true));
        }
    }

    /// <summary>D1-P05 (Orlando, 2026-12-18; 0138): si desde la cuenta y el perfil que crearon el borrador ya no se puede firmar, lo cancela, con motivo, quien tiene
    /// el permiso para crearlo en su unidad. Queda marcado, con una fila de auditoría sin el motivo; quien lo creó ve el aviso y ya se puede crear otro. Mientras
    /// quien lo creó pueda firmarlo, no se cancela así.</summary>
    [Theory]
    [InlineData("cuenta desactivada")]
    [InlineData("sin el perfil")]
    [InlineData("sin la unidad")]
    [InlineData("sin el permiso")]
    public async Task Si_quien_lo_creo_ya_no_puede_firmarlo_lo_cancela_quien_puede_aportar(string cause)
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var canceller = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        var before = (await _repository.LoadOwnedDraftAsync(canceller))!;
        var whileCreatorCanSign = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.CancelDraftAsync(new CancelBaselineDraftInput(canceller, "Hay que rehacerlo")));
        await TakeAwayFromCreatorAsync(nurse, cause, other.AccountId);
        var after = (await _repository.LoadOwnedDraftAsync(canceller))!;

        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(canceller, "Hay que rehacerlo"));

        Assert.True(before.CreatorCanSign);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", whileCreatorCanSign.Code);
        Assert.False(after.CreatorCanSign);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(("CANCELLED", true, other.AccountId.Value, "MEDICINA", "Hay que rehacerlo"), await connection.QuerySingleAsync<(string, bool, Guid, string, string)>(
            "SELECT estado, cancelado_por_creador_ausente, cancelado_por_cuenta_id, cancelado_por_perfil, motivo_cancelacion FROM dbo.basales_borrador WHERE id = @Id",
            new { Id = draft.Id.Value }));
        Assert.Equal((other.AccountId.Value, "MEDICINA", nurse.UnitId.Value, (string?)null), await connection.QuerySingleAsync<(Guid, string, Guid, string?)>(
            "SELECT cuenta_id, perfil_activo, unidad_id, justificacion FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CANCEL_ABSENT'",
            new { Id = draft.Id.Value }));
        var notice = await _repository.FindDraftCancelledByTransferAsync(
            new DraftCancelledNoticeInput(nurse.AccountId, nurse.CenterId, draft.Owner.ResidentId, DateTimeOffset.UtcNow.AddDays(-1)));
        Assert.True(notice?.CreatorAbsent);
        var created = await _repository.CreateDraftAsync(new CreateBaselineDraftInput(other.AccountId, SystemProfile.Medicina, nurse.CenterId, nurse.UnitId,
            draft.Owner.ResidentId, BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null, OriginalDate, Guid.NewGuid()));
        Assert.NotEqual(draft.Id, created.DraftId);
    }

    /// <summary>Quien lo creó ve el aviso de esa cancelación los mismos días que el del traslado: el día catorce justo todavía, un minuto después ya no
    /// (un borrador cancelado es inmutable, así que se adelanta el reloj y no la fecha).</summary>
    [Fact]
    public async Task Quien_lo_creo_ve_el_aviso_de_esa_cancelacion_hasta_el_dia_catorce_justo()
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        await TakeAwayFromCreatorAsync(nurse, "sin el permiso", other.AccountId);
        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina }, "Hay que rehacerlo"));
        var command = new ReadDraftCancelledNoticeCommand(nurse.ProfileScopeId, nurse.CenterId, draft.Owner.ResidentId);
        Task<ApplicationResult<DraftCancelledNotice?>> ReadAtAsync(DateTimeOffset now) => new ReadDraftCancelledNotice(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedNoticeSessionIdentityProvider(nurse.ExternalSubject),
            _repository, new FixedNoticeClock(now)).ExecuteAsync(command);

        var now = await ReadAtAsync(DateTimeOffset.UtcNow);
        Assert.True(now.Ok, now.Error?.Message);
        var cancelledAt = now.Value!.CancelledAt;
        var lastMoment = await ReadAtAsync(cancelledAt.AddDays(ReadDraftCancelledNotice.DaysShown));
        var minuteAfter = await ReadAtAsync(cancelledAt.AddDays(ReadDraftCancelledNotice.DaysShown).AddMinutes(1));

        Assert.True(now.Value.CreatorAbsent);
        Assert.Equal(14, ReadDraftCancelledNotice.DaysShown);
        Assert.True(lastMoment.Value?.CreatorAbsent, lastMoment.Error?.Message ?? "El día catorce justo ya no sale el aviso.");
        Assert.True(minuteAfter.Ok, minuteAfter.Error?.Message);
        Assert.Null(minuteAfter.Value);
    }

    /// <summary>Esa cancelación pide el permiso para crear el borrador y un motivo de 300 caracteres como mucho (lo escribe otra persona; dpo-residapp). Aunque se
    /// salte la aplicación, la base no deja cancelar a otra persona sin la marca, marcar la de quien lo creó ni un motivo más largo.</summary>
    [Fact]
    public async Task La_cancelacion_por_otra_persona_pide_el_permiso_y_un_motivo_corto()
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var canceller = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        var withoutPermission = draft.Owner with
        {
            AccountId = (await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, ["BASELINE_REEVALUATE"])).AccountId,
        };
        await TakeAwayFromCreatorAsync(nurse, "sin el permiso", other.AccountId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        async Task<int?> DatabaseRejectsAsync(Guid account, string profile, bool absent, string reason) =>
            (await Record.ExceptionAsync(() => connection.ExecuteAsync("""
                UPDATE dbo.basales_borrador
                   SET estado = 'CANCELLED', cancelado_en = SYSUTCDATETIME(), cancelado_por_cuenta_id = @Account, cancelado_por_perfil = @Profile,
                       motivo_cancelacion = @Reason, cancelado_por_creador_ausente = @Absent
                 WHERE id = @Id
                """, new { Id = draft.Id.Value, Account = account, Profile = profile, Absent = absent, Reason = reason })) as SqlException)?.Number;

        var notAllowed = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.CancelDraftAsync(new CancelBaselineDraftInput(withoutPermission, "Hay que rehacerlo")));
        var tooLong = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.CancelDraftAsync(new CancelBaselineDraftInput(canceller, new string('a', 301))));
        var rejected = new[]
        {
            await DatabaseRejectsAsync(other.AccountId.Value, "MEDICINA", false, "Hay que rehacerlo"),
            await DatabaseRejectsAsync(nurse.AccountId.Value, "ENFERMERIA", true, "Hay que rehacerlo"),
            await DatabaseRejectsAsync(other.AccountId.Value, "MEDICINA", true, new string('a', 301)),
        };
        var stillActive = await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value });
        var auditedBefore = await AbsentCancellationsAsync(draft);
        // 299 caracteres y un salto de línea, que el navegador envía como dos: cuenta como uno, como en el formulario.
        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(canceller, new string('a', 150) + "\r\n" + new string('a', 149)));

        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", notAllowed.Code);
        Assert.Equal("BASELINE_DRAFT_CANCELLATION_REASON_TOO_LONG", tooLong.Code);
        Assert.Equal(new int?[] { 547, 547, 547 }, rejected);
        Assert.Equal("ACTIVE", stillActive);
        Assert.Equal(0, auditedBefore);
        Assert.Equal(("CANCELLED", 300), await connection.QuerySingleAsync<(string, int)>(
            "SELECT estado, LEN(motivo_cancelacion) FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value }));
        Assert.Equal(1, await AbsentCancellationsAsync(draft));
    }

    /// <summary>En un borrador de reevaluación cuenta el permiso de reevaluar, para quien lo creó y para quien cancela: con solo el del primer basal, quien lo creó
    /// ya no puede firmarlo, y quien solo tiene ese no lo cancela.</summary>
    [Fact]
    public async Task En_una_reevaluacion_cuenta_el_permiso_de_reevaluar_al_cancelar_sin_quien_lo_creo()
    {
        var first = await DraftAsync();
        await SignAsync(first, await RevisionAsync(first));
        var nurse = first.Nurse;
        var reevaluation = await _repository.CreateDraftAsync(new CreateBaselineDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId,
            first.Owner.ResidentId, BaselineReason.RevisionProgramada, InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 10, 1), Guid.NewGuid()));
        var onlyInitial = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var reevaluator = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_REEVALUATE"]);
        Task CancelAsync(SeededProfile who) => _repository.CancelDraftAsync(new CancelBaselineDraftInput(
            first.Owner with { AccountId = who.AccountId, ActiveProfile = SystemProfile.Medicina }, "Hay que rehacerlo"));

        var whileCreatorCanSign = await Assert.ThrowsAsync<DomainValidationException>(() => CancelAsync(reevaluator));
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            UPDATE dbo.permisos_perfil SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By
             WHERE ambito_perfil_id = @Scope AND permiso_codigo = 'BASELINE_REEVALUATE'
            """, new { Scope = nurse.ProfileScopeId, By = reevaluator.AccountId.Value });
        var withInitialOnly = await Assert.ThrowsAsync<DomainValidationException>(() => CancelAsync(onlyInitial));
        await CancelAsync(reevaluator);

        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", whileCreatorCanSign.Code);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", withInitialOnly.Code);
        Assert.Equal((true, reevaluator.AccountId.Value), await connection.QuerySingleAsync<(bool, Guid)>(
            "SELECT cancelado_por_creador_ausente, cancelado_por_cuenta_id FROM dbo.basales_borrador WHERE id = @Id", new { Id = reevaluation.DraftId.Value }));
    }

    /// <summary>La misma cuenta, con su otro perfil, cancela el borrador que creó con el perfil que ya no tiene. Lo ha hecho la misma persona: no le sale el aviso.</summary>
    [Fact]
    public async Task Si_quien_lo_creo_pierde_el_perfil_lo_cancela_la_misma_cuenta_con_su_otro_perfil()
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        await GrantAsync(nurse.AccountId, SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        await TakeAwayFromCreatorAsync(nurse, "sin el perfil", nurse.AccountId);

        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner with { ActiveProfile = SystemProfile.Medicina }, "Hay que rehacerlo"));

        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal((true, nurse.AccountId.Value, "MEDICINA"), await connection.QuerySingleAsync<(bool, Guid, string)>(
            "SELECT cancelado_por_creador_ausente, cancelado_por_cuenta_id, cancelado_por_perfil FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value }));
        Assert.Equal(1, await AbsentCancellationsAsync(draft));
        Assert.Null(await _repository.FindDraftCancelledByTransferAsync(
            new DraftCancelledNoticeInput(nurse.AccountId, nurse.CenterId, draft.Owner.ResidentId, DateTimeOffset.UtcNow.AddDays(-1))));
    }

    /// <summary>Si quien lo creó recupera lo que le faltaba (la cuenta, el perfil, la unidad o el permiso, concedidos de nuevo), vuelve a ser el único que lo cancela.</summary>
    [Theory]
    [InlineData("cuenta desactivada")]
    [InlineData("sin el perfil")]
    [InlineData("sin la unidad")]
    [InlineData("sin el permiso")]
    public async Task Si_quien_lo_creo_lo_recupera_ya_no_lo_cancela_otra_persona(string cause)
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var other = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var canceller = draft.Owner with { AccountId = other.AccountId, ActiveProfile = SystemProfile.Medicina };
        await TakeAwayFromCreatorAsync(nurse, cause, other.AccountId);
        using (var connection = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await connection.ExecuteAsync(cause switch
            {
                "cuenta desactivada" => "UPDATE dbo.cuentas SET estado = 'ACTIVE' WHERE id = @Account",
                "sin el perfil" => "SELECT 1",
                "sin la unidad" => """
                    INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                    VALUES (NEWID(), @Scope, @Center, @Unit, SYSUTCDATETIME(), @By)
                    """,
                _ => """
                    INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                    VALUES (NEWID(), @Scope, @Center, 'BASELINE_INITIAL_COMPLETE', SYSUTCDATETIME(), @By)
                    """,
            }, new { Account = nurse.AccountId.Value, Scope = nurse.ProfileScopeId, Center = nurse.CenterId.Value, Unit = nurse.UnitId.Value, By = other.AccountId.Value });
        }
        if (cause == "sin el perfil")
        {
            await GrantAsync(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId);
        }

        var seen = (await _repository.LoadOwnedDraftAsync(canceller))!;
        var rejected = await Assert.ThrowsAsync<DomainValidationException>(() =>
            _repository.CancelDraftAsync(new CancelBaselineDraftInput(canceller, "Hay que rehacerlo")));

        Assert.True(seen.CreatorCanSign);
        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", rejected.Code);
        Assert.Equal(0, await AbsentCancellationsAsync(draft));
    }

    /// <summary>Quien lo creó, al cancelar su propio borrador, no lo marca como cancelado por otra persona: ni marca, ni esa fila de auditoría, ni aviso.</summary>
    [Fact]
    public async Task La_cancelacion_propia_no_deja_marca_ni_auditoria_de_otra_persona()
    {
        var draft = await DraftAsync();

        await _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner, "Se repite"));

        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(("CANCELLED", false), await connection.QuerySingleAsync<(string, bool)>(
            "SELECT estado, cancelado_por_creador_ausente FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value }));
        Assert.Equal(0, await AbsentCancellationsAsync(draft));
        Assert.Null(await _repository.FindDraftCancelledByTransferAsync(
            new DraftCancelledNoticeInput(draft.Nurse.AccountId, draft.Nurse.CenterId, draft.Owner.ResidentId, DateTimeOffset.UtcNow.AddDays(-1))));
    }

    /// <summary>Dos personas cancelan a la vez un borrador cuyo creador ya no puede firmarlo: van una detrás de otra, la segunda se rechaza y solo queda la primera.</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_personas_cancelan_a_la_vez_un_borrador_sin_quien_lo_creo_y_solo_cuenta_una()
    {
        var draft = await DraftAsync();
        var nurse = draft.Nurse;
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        var otherNurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, ["BASELINE_INITIAL_COMPLETE"]);
        await TakeAwayFromCreatorAsync(nurse, "sin el permiso", doctor.AccountId);
        Task CancelAsync(SeededProfile who, SystemProfile profile) =>
            _repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner with { AccountId = who.AccountId, ActiveProfile = profile }, "Hay que rehacerlo"));

        // Las dos hacen cola en la ficha del residente, que retiene esta transacción, y se sueltan cuando ya están esperando en este orden.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @Id", new { Id = draft.Owner.ResidentId.Value }, holding);
        var firstTask = Task.Run(() => CancelAsync(doctor, SystemProfile.Medicina));
        await WaitForQueueAsync(holder, holding, 1);
        var secondTask = Task.Run(() => CancelAsync(otherNurse, SystemProfile.Enfermeria));
        await WaitForQueueAsync(holder, holding, 2);
        holding.Commit();

        await firstTask.WaitAsync(TimeSpan.FromSeconds(30));
        var error = await Record.ExceptionAsync(() => secondTask.WaitAsync(TimeSpan.FromSeconds(30)));

        Assert.Equal("BASELINE_DRAFT_NOT_AUTHORIZED", Assert.IsType<DomainValidationException>(error).Code);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(doctor.AccountId.Value, await connection.ExecuteScalarAsync<Guid>(
            "SELECT cancelado_por_cuenta_id FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value }));
        Assert.Equal(1, await AbsentCancellationsAsync(draft));
    }

    private static async Task<int> AbsentCancellationsAsync(Draft draft)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CANCEL_ABSENT'", new { Id = draft.Id.Value });
    }

    /// <summary>Quita a quien creó el borrador lo que le hace falta para firmarlo.</summary>
    private static async Task TakeAwayFromCreatorAsync(SeededProfile creator, string cause, AccountId by)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(cause switch
        {
            "cuenta desactivada" => "UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @Account",
            "sin el perfil" => "UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By WHERE id = @Scope",
            "sin la unidad" => "UPDATE dbo.ambitos_perfil_unidad SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By WHERE ambito_perfil_id = @Scope",
            _ => """
                UPDATE dbo.permisos_perfil SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @By
                 WHERE ambito_perfil_id = @Scope AND permiso_codigo = 'BASELINE_INITIAL_COMPLETE'
                """,
        }, new { Account = creator.AccountId.Value, Scope = creator.ProfileScopeId, By = by.Value });
    }

    private async Task<Draft> DraftAsync(bool withBarthel = true)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId, BaselinePermissions);
        var residentId = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Borrador Protegido");
        var created = await _repository.CreateDraftAsync(new CreateBaselineDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, nurse.UnitId, residentId,
            BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null, OriginalDate, Guid.NewGuid()));
        var draft = new Draft(nurse, new OwnedActiveDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, residentId), created.DraftId);
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await _repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(draft.Owner, area, answer, null));
        }
        if (withBarthel)
        {
            await _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(draft.Owner, OriginalDate, BaselineTestData.FullBarthelItems()));
        }
        return draft;
    }

    private Task SaveLowestAsync(OwnedActiveDraftInput owner) =>
        _repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 9, 15), BaselineTestData.LowestBarthelItems()));

    private Task<SignBaselineDraftResult> SignAsync(Draft draft, int revision) => _repository.SignDraftAsync(new SignBaselineDraftInput(
        draft.Nurse.AccountId, SystemProfile.Enfermeria, draft.Nurse.CenterId, draft.Nurse.UnitId, draft.Owner.ResidentId, draft.Id, revision, Guid.NewGuid()));

    /// <summary>Otro ámbito, con un permiso de basal (por defecto el del primer basal), para una cuenta que ya existe.</summary>
    private static async Task GrantAsync(AccountId accountId, SystemProfile profile, CenterId centerId, UnitId unitId, string permission = "BASELINE_INITIAL_COMPLETE")
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@Scope, @Account, @Center, @Profile, 'ACTIVE', SYSUTCDATETIME(), @Account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @Scope, @Center, @Unit, SYSUTCDATETIME(), @Account);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @Scope, @Center, @Permission, SYSUTCDATETIME(), @Account);
            """, new { Scope = Guid.NewGuid(), Account = accountId.Value, Center = centerId.Value, Profile = profile.ToCode(), Unit = unitId.Value, Permission = permission });
    }

    private static async Task<int> ContributionsAsync(Draft draft)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE recurso_id = @Id AND accion_codigo = 'BASELINE_DRAFT_CONTRIBUTE'", new { Id = draft.Id.Value });
    }

    /// <summary>Espera a que haya tantas acciones en cola detrás de la transacción que retiene la ficha del residente.</summary>
    private static async Task WaitForQueueAsync(System.Data.IDbConnection holder, System.Data.IDbTransaction holding, int length)
    {
        var limit = DateTime.UtcNow.AddSeconds(30);
        while (await holder.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM sys.dm_exec_requests r
             WHERE r.blocking_session_id = @@SPID
                OR r.blocking_session_id IN (SELECT w.session_id FROM sys.dm_exec_requests w WHERE w.blocking_session_id = @@SPID)
            """, transaction: holding) < length)
        {
            Assert.True(DateTime.UtcNow < limit, $"No han llegado a esperar {length} acciones.");
            await Task.Delay(50);
        }
    }

    private static async Task<int> RevisionAsync(Draft draft)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<int>("SELECT revision_borrador FROM dbo.basales_borrador WHERE id = @Id", new { Id = draft.Id.Value });
    }

    private static async Task<(string State, int Versions)> StateAndVersionsAsync(Draft draft)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<(string, int)>("""
            SELECT d.estado, (SELECT COUNT(*) FROM dbo.basales_version v WHERE v.residente_id = d.residente_id) FROM dbo.basales_borrador d WHERE d.id = @Id
            """, new { Id = draft.Id.Value });
    }

    /// <summary>El Barthel guardado entero en un texto: fecha, total y cada respuesta con su puntuación.</summary>
    private static async Task<string> StoredBarthelAsync(Draft draft, bool signed = false)
    {
        var table = signed ? "dbo.basales_version_barthel" : "dbo.basales_borrador_barthel";
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var (date, total) = await connection.QuerySingleAsync<(DateTime, int)>(
            $"SELECT fecha_valoracion, puntuacion_total FROM {table} WHERE residente_id = @Id", new { Id = draft.Owner.ResidentId.Value });
        var items = await connection.QueryAsync<(string, string, int)>(
            $"SELECT item_codigo, opcion_seleccionada_codigo, puntuacion_otorgada FROM {table}_items WHERE residente_id = @Id", new { Id = draft.Owner.ResidentId.Value });
        return Text(DateOnly.FromDateTime(date), total, items);
    }

    private static string Expected(DateOnly date, IReadOnlyList<BarthelItem> items) =>
        Text(date, items.Sum(i => i.AwardedScore), items.Select(i => (i.ItemCode.ToCode(), i.SelectedOptionCode, i.AwardedScore)));

    private static string Text(DateOnly date, int total, IEnumerable<(string Item, string Option, int Score)> items) =>
        $"{date:yyyy-MM-dd} {total}: {string.Join(", ", items.Order().Select(i => $"{i.Item}={i.Option}({i.Score})"))}";
}

file sealed class FixedNoticeClock(DateTimeOffset now) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => now;
}

file sealed class FixedNoticeSessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
