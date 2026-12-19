using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vertical Enfermería, grupo E2: ENF-19 (alta, ya cubierta por ResidentsController/Create — Enfermería ya
/// tiene permiso allí), ENF-20 (crear borrador y completar las nueve áreas), ENF-21 (Barthel) y ENF-22
/// (confirmación, que reutiliza sin cambios BaselineController/Sign ya existente). Traduce a
/// ResidentBaselineApplicationService (contenido del borrador) y EnfermeriaApplicationService (resolución
/// del residente del ámbito); las reglas de negocio no viven aquí. Es el módulo común del basal: Medicina (historia 8,
/// MED-21) entra por las mismas URLs con su propio ámbito, y la política exige a los dos perfiles el permiso de basal.
/// </summary>
public sealed class EnfermeriaBasalController(ResidentBaselineApplicationService baselineService, EnfermeriaApplicationService enfermeriaService) : Controller
{
    public async Task<IActionResult> Draft(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveAsync(residenteId, ct);
        if (resolved is null)
        {
            return BackToResidents();
        }
        var (activeScope, resident) = resolved.Value;

        var draftCommand = new LoadBaselineDraftCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), resident.ResidentId);
        var draftResult = await baselineService.LoadBaselineDraftAsync(draftCommand, ct);
        if (!draftResult.Ok)
        {
            TempData["Error"] = DraftMessage(draftResult);
        }

        // Sin borrador propio, crearlo solo se ofrece con el permiso que toca y si no hay otro activo que no se pueda abrir (solo puede haber uno).
        bool? canCreate = null;
        SystemProfile? otherDraftProfile = null;
        var otherDraftUnread = true;
        if (draftResult is { Ok: true, Value: null })
        {
            var permission = await baselineService.CanManageBaselineAsync(
                draftCommand.AmbitoPerfilId, draftCommand.CentroId, resident.ResidentId, resident.TieneBasalVigente, ct);
            canCreate = permission.Ok ? permission.Value : null;
            if (canCreate == true)
            {
                var other = await baselineService.FindActiveDraftProfileAsync(draftCommand, ct);
                otherDraftProfile = other.Ok ? other.Value : null;
                otherDraftUnread = !other.Ok;
            }
        }

        ViewBag.CreateForm = new CreateBaselineDraftFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() };
        ViewBag.CancelForm = new CancelBaselineDraftFormModel { ResidenteId = residenteId };
        return View(new BaselineDraftHubViewModel(resident, draftResult.Ok ? draftResult.Value : null, Unread: !draftResult.Ok,
            CanCreate: canCreate, OtherDraftProfile: otherDraftProfile, OtherDraftUnread: otherDraftUnread));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CrearBorrador(CreateBaselineDraftFormModel createForm, CancellationToken ct)
    {
        if (PerfilCambiado(createForm.ResidenteId) is { } cambiado)
        {
            return cambiado;
        }
        var resolved = await ResolveAsync(createForm.ResidenteId, ct);
        if (resolved is null)
        {
            return NotSavedBackToResidents();
        }
        if (!ModelState.IsValid || (createForm.FuenteInformacionComun == InformationSourceCode.Otra && string.IsNullOrWhiteSpace(createForm.FuenteInformacionComunOtroTexto)))
        {
            TempData["Error"] = "Revisa el motivo, la fuente y la fecha de la información antes de crear el borrador.";
            return RedirectToAction(nameof(Draft), new { residenteId = createForm.ResidenteId });
        }

        var activeScope = resolved.Value.Scope;
        var command = new CreateBaselineDraftCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), resolved.Value.Resident.ResidentId, createForm.Motivo!.Value,
            createForm.FuenteInformacionComun!.Value, createForm.FuenteInformacionComunOtroTexto, createForm.FechaInformacionComun!.Value, createForm.OperacionId);
        var result = await baselineService.CreateBaselineDraftAsync(command, ct);

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? result.Value!.CopiedFromVersionNumber is { } version
                ? $"Borrador creado con una copia del basal vigente (versión {version}). Cambia solo lo que haya variado y fírmalo."
                : "Borrador creado. Completa ahora las nueve áreas y el índice de Barthel."
            : result.Error!.Message;
        return RedirectToAction(nameof(Draft), new { residenteId = createForm.ResidenteId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CancelarBorrador(CancelBaselineDraftFormModel cancelForm, CancellationToken ct)
    {
        if (PerfilCambiado(cancelForm.ResidenteId) is { } cambiado)
        {
            return cambiado;
        }
        var resolved = await ResolveAsync(cancelForm.ResidenteId, ct);
        if (resolved is null)
        {
            return NotSavedBackToResidents();
        }
        if (!ModelState.IsValid)
        {
            // Con motivo, lo que falla es la longitud. El límite depende de quién cancela (1000 el propio, 300 el de otra persona), y aquí no se sabe.
            TempData["Error"] = string.IsNullOrWhiteSpace(cancelForm.Motivo)
                ? "Indica un motivo para cancelar el borrador."
                : "No se ha cancelado: el motivo es demasiado largo. Acórtalo y vuelve a intentarlo.";
            return RedirectToAction(nameof(Draft), new { residenteId = cancelForm.ResidenteId });
        }

        var activeScope = resolved.Value.Scope;
        var result = await baselineService.CancelBaselineDraftAsync(
            new CancelBaselineDraftCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), resolved.Value.Resident.ResidentId, cancelForm.Motivo), ct);

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok ? "Borrador cancelado." : result.Error!.Message;
        return RedirectToAction(nameof(Draft), new { residenteId = cancelForm.ResidenteId });
    }

    public async Task<IActionResult> Area(Guid residenteId, BaselineArea areaCode, CancellationToken ct)
    {
        var resolved = await ResolveAsync(residenteId, ct);
        if (resolved is null)
        {
            return BackToResidents();
        }

        var draftResult = await baselineService.LoadBaselineDraftAsync(new LoadBaselineDraftCommand(
            resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), resolved.Value.Resident.ResidentId), ct);
        if (!draftResult.Ok || draftResult.Value is null)
        {
            TempData["Error"] = DraftMessage(draftResult);
            return RedirectToAction(nameof(Draft), new { residenteId });
        }

        var existing = draftResult.Value.Areas.FirstOrDefault(a => a.AreaCode == areaCode);
        var form = existing is null
            ? new BaselineAreaFormModel { ResidenteId = residenteId, AreaCode = areaCode }
            : FillFromAnswer(residenteId, areaCode, existing.Answer, existing.Observation);
        form.VistoGuardadoEn = existing?.RecordedAt.UtcTicks ?? 0;
        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Area(BaselineAreaFormModel form, CancellationToken ct)
    {
        if (PerfilCambiado(form.ResidenteId) is { } cambiado)
        {
            return cambiado;
        }
        var resolved = await ResolveAsync(form.ResidenteId, ct);
        if (resolved is null)
        {
            return NotSavedBackToResidents();
        }

        // Esta pantalla no comprueba en el navegador la longitud de los textos: un texto demasiado largo se dice aquí y no se guarda.
        if (!ModelState.IsValid)
        {
            TempData["Error"] = "Revisa los datos del área: " + string.Join(" ",
                ModelState.Values.SelectMany(entry => entry.Errors).Select(error => error.ErrorMessage).Where(message => message.Length > 0).Distinct());
            return View(form);
        }

        IBaselineAreaAnswer answer;
        try
        {
            answer = BuildAnswer(form);
        }
        catch (DomainValidationException error)
        {
            TempData["Error"] = $"Revisa los datos del área: {AreaRuleMessage(error.Code)}";
            return View(form);
        }

        var activeScope = resolved.Value.Scope;
        var command = new SaveBaselineDraftAreaCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), resolved.Value.Resident.ResidentId, form.AreaCode, answer, form.Observacion,
            form.VistoGuardadoEn is not null, Seen(form.VistoGuardadoEn));
        var result = await baselineService.SaveBaselineDraftAreaAsync(command, ct);

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Área «{BaselineAreaDisplay.Label(form.AreaCode)}» guardada."
            : result.Error!.Message;
        if (PartChanged(result))
        {
            return RedirectToAction(nameof(Area), new { residenteId = form.ResidenteId, areaCode = form.AreaCode });
        }
        return result.Ok ? RedirectToAction(nameof(Draft), new { residenteId = form.ResidenteId }) : View(form);
    }

    public async Task<IActionResult> Barthel(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveAsync(residenteId, ct);
        if (resolved is null)
        {
            return BackToResidents();
        }

        var draftResult = await baselineService.LoadBaselineDraftAsync(new LoadBaselineDraftCommand(
            resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), resolved.Value.Resident.ResidentId), ct);
        if (!draftResult.Ok || draftResult.Value is null)
        {
            TempData["Error"] = DraftMessage(draftResult);
            return RedirectToAction(nameof(Draft), new { residenteId });
        }

        var barthel = draftResult.Value.Barthel;
        var form = new BarthelFormModel
        {
            ResidenteId = residenteId,
            // Guardar un Barthel copiado es volver a valorarlo: con la fecha de entonces, lo cambiado hoy constaría como de hace meses.
            FechaValoracion = barthel.IsCopied ? CenterTime.Today : barthel.AssessmentDate ?? CenterTime.Today,
            Opciones = barthel.Items.ToDictionary(i => i.ItemCode.ToCode(), i => i.SelectedOptionCode),
            VistoGuardadoEn = barthel.RecordedAt?.UtcTicks ?? 0,
        };
        ViewBag.CopiadoDel = barthel.IsCopied ? barthel.AssessmentDate : null;
        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Barthel(BarthelFormModel form, CancellationToken ct)
    {
        if (PerfilCambiado(form.ResidenteId) is { } cambiado)
        {
            return cambiado;
        }
        var resolved = await ResolveAsync(form.ResidenteId, ct);
        if (resolved is null)
        {
            return NotSavedBackToResidents();
        }

        var items = new List<BarthelItem>();
        foreach (var item in Enum.GetValues<BarthelItemCode>())
        {
            if (!form.Opciones.TryGetValue(item.ToCode(), out var optionCode) || string.IsNullOrWhiteSpace(optionCode))
            {
                TempData["Error"] = "Elige una opción para cada uno de los diez ítems.";
                return View(form);
            }
            int score;
            try
            {
                score = BarthelCatalog.ScoreOf(item, optionCode);
            }
            catch (DomainValidationException)
            {
                TempData["Error"] = "Una de las opciones elegidas no es válida.";
                return View(form);
            }
            items.Add(new BarthelItem(item, optionCode, score));
        }

        var activeScope = resolved.Value.Scope;
        var command = new SaveBaselineDraftBarthelCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), resolved.Value.Resident.ResidentId, form.FechaValoracion!.Value, items,
            form.VistoGuardadoEn is not null, Seen(form.VistoGuardadoEn));
        var result = await baselineService.SaveBaselineDraftBarthelAsync(command, ct);

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok ? "Índice de Barthel guardado." : result.Error!.Message;
        if (PartChanged(result))
        {
            return RedirectToAction(nameof(Barthel), new { residenteId = form.ResidenteId });
        }
        return result.Ok ? RedirectToAction(nameof(Draft), new { residenteId = form.ResidenteId }) : View(form);
    }

    public async Task<IActionResult> Confirmar(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveAsync(residenteId, ct);
        if (resolved is null)
        {
            return BackToResidents();
        }

        var draftResult = await baselineService.LoadBaselineDraftAsync(new LoadBaselineDraftCommand(
            resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), resolved.Value.Resident.ResidentId), ct);
        if (!draftResult.Ok || draftResult.Value is null)
        {
            TempData["Error"] = DraftMessage(draftResult);
            return RedirectToAction(nameof(Draft), new { residenteId });
        }

        if (!draftResult.Value.IsOwn)
        {
            TempData["Error"] = "Solo quien creó el borrador puede confirmarlo y firmarlo.";
            return RedirectToAction(nameof(Draft), new { residenteId });
        }

        ViewBag.Resident = resolved.Value.Resident;
        ViewBag.ActiveScope = resolved.Value.Scope;
        return View(draftResult.Value);
    }

    /// <summary>Cuándo estaba guardada la parte al abrir el formulario (0: no lo estaba). Un valor que no puede ser una fecha (manipulado) nunca coincide con lo
    /// guardado, así que esa parte se vuelve a abrir como está, en lugar de un error.</summary>
    private static DateTimeOffset? Seen(long? ticks) => ticks switch
    {
        null or 0 => null,
        < 0 => DateTimeOffset.MinValue,
        _ when ticks > DateTimeOffset.MaxValue.UtcTicks => DateTimeOffset.MinValue,
        _ => new DateTimeOffset(ticks.Value, TimeSpan.Zero),
    };

    /// <summary>Otra persona (o la misma en otra pestaña) ha guardado esa parte mientras estaba abierta: se vuelve a abrir como está ahora, con el aviso, en lugar de
    /// enseñar otra vez lo escrito, que la pisaría con un clic.</summary>
    /// <summary>Qué regla del área no se cumple, en palabras de la pantalla (antes salía el código interno). Las reglas están en Domain/Baseline/Answers.</summary>
    private static string AreaRuleMessage(string code) => code switch
    {
        "BASELINE_OPEN_TEXT_REQUIRED" =>
            "falta un texto. Si eliges «Otra», «Otro» o una opción que pide especificar, escríbelo; y con etiología o GDS, escribe la fecha de la referencia clínica.",
        "BASELINE_OPEN_TEXT_WITHOUT_OPTION" => "hay un «especificar» escrito sin elegir la opción a la que corresponde. Bórralo o elige esa opción.",
        "BASELINE_MULTI_VALUE_INVALID" => "elige al menos una opción en la lista, sin repetir ninguna.",
        "BASELINE_MULTI_VALUE_EXCLUSIVE" => "«Ninguno», «No documentado» y las opciones de ese tipo no se pueden marcar junto con otras.",
        "BASELINE_FEEDING_NOT_APPLICABLE_INVALID" => "«No aplica» en la textura o en los líquidos solo vale si la vía de alimentación es «Enteral».",
        "BASELINE_COGNITION_ETIOLOGY_INVALID" => "la etiología solo se indica si la categoría cognitiva es «Demencia documentada».",
        "BASELINE_COGNITION_SOURCE_INVALID" => "con etiología o GDS, elige la fuente de la referencia clínica (no «No documentado»).",
        "BASELINE_COGNITION_REFERENCE_WITHOUT_DATA" => "la fuente y la fecha de la referencia clínica solo se indican si hay etiología o GDS.",
        "BASELINE_BEHAVIOR_PATTERNS_INVALID" => "los patrones solo se eligen si el estado conductual es «Patrones conductuales habituales».",
        _ => "alguna respuesta no encaja con las demás.",
    };

    private static bool PartChanged(ApplicationResult<bool> result) => result.Error?.Message == ApplicationResultRunner.BaselineDraftPartChangedMessage;

    /// <summary>Por qué no se sigue con el borrador: «no tienes» solo si se ha leído y no lo hay.</summary>
    private static string DraftMessage(ApplicationResult<BaselineDraftDetail?> draft) => draft.Ok
        ? "No tienes un borrador activo para este residente."
        : draft.Error!.Code == ApplicationFailureCode.Unavailable ? "No se ha podido cargar el borrador del basal. Vuelve a intentarlo." : draft.Error.Message;

    private async Task<(ActiveProfileScopeCookieValue Scope, ScopeResidentSummary Resident)?> ResolveAsync(Guid residenteId, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return null;
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return null;
        }
        // Historia 8 de Medicina: el residente se busca en el ámbito del perfil activo (ListScopeResidents solo
        // admite Enfermería y Medicina, y que el perfil sea el del ámbito).
        var findResult = await enfermeriaService.FindScopeResidentAsync(new FindScopeResidentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), activeScope.Profile), ct);
        return !findResult.Ok || findResult.Value is null ? null : (activeScope, findResult.Value);
    }

    /// <summary>El perfil activo vive en una cookie compartida por todas las pestañas: si en otra se cambió de perfil o de centro, este formulario (abierto con el anterior) ya no vale. Sin el campo
    /// (una página abierta antes de este cambio) no se comprueba nada.</summary>
    private IActionResult? PerfilCambiado(Guid residenteId)
    {
        if (!Guid.TryParse(Request.Form["AmbitoPerfilId"], out var abierto) || ActiveProfileScopeCookie.Read(Request)?.ProfileScopeId == abierto)
        {
            return null;
        }
        TempData["Error"] = "Has cambiado de perfil o de centro en otra pestaña, así que no se ha guardado nada. Vuelve a elegir el perfil con el que empezaste y repite el paso.";
        return RedirectToAction(nameof(Draft), new { residenteId });
    }

    private IActionResult BackToResidents() =>
        RedirectToAction("Residentes", BaselineModuleDisplay.ProfileController(Request));

    /// <summary>Un envío sobre un residente que ya no se encuentra (traslado o baja): volver a la lista sin decir nada haría creer que se guardó, y lo
    /// escrito en la pantalla se pierde. Si lo que ha fallado es una lectura, lo dice el aviso general.</summary>
    private IActionResult NotSavedBackToResidents()
    {
        if (!UnreadRedirectNoticeFilter.ReadFailed(HttpContext))
        {
            TempData["Error"] = RegistrarEventoFormModel.NoGuardadoSinResidente;
        }
        return BackToResidents();
    }

    private static BaselineAreaFormModel FillFromAnswer(Guid residenteId, BaselineArea areaCode, IBaselineAreaAnswer answer, string? observation)
    {
        var form = new BaselineAreaFormModel { ResidenteId = residenteId, AreaCode = areaCode, Observacion = observation };
        switch (answer)
        {
            case MobilityAreaAnswer a:
                form.DisplacementModeCode = a.DisplacementModeCode;
                form.TechnicalAidCode = a.TechnicalAidCode;
                form.TechnicalAidOtherText = a.TechnicalAidOtherText;
                form.TransferCode = a.TransferCode;
                break;
            case FeedingAreaAnswer a:
                form.RouteCode = a.RouteCode;
                form.FoodTextureCode = a.FoodTextureCode;
                form.FoodTextureOtherText = a.FoodTextureOtherText;
                form.LiquidConsistencyCode = a.LiquidConsistencyCode;
                form.AssistanceCode = a.AssistanceCode;
                form.SwallowingPrecautionsCode = a.SwallowingPrecautionsCode;
                form.SwallowingPrecautionsText = a.SwallowingPrecautionsText;
                break;
            case ContinenceAreaAnswer a:
                form.UrinationCode = a.UrinationCode;
                form.BowelCode = a.BowelCode;
                form.ManagementCodes = a.ManagementCodes.ToList();
                form.ManagementOtherText = a.ManagementOtherText;
                break;
            case PersonalCareAreaAnswer a:
                form.PersonalCareAssistanceCode = a.PersonalCareAssistanceCode;
                form.BathingAssistanceCode = a.BathingAssistanceCode;
                break;
            case CognitionAreaAnswer a:
                form.CategoryCode = a.CategoryCode;
                form.EtiologyCode = a.EtiologyCode;
                form.EtiologyOtherText = a.EtiologyOtherText;
                form.GdsCode = a.GdsCode;
                form.ClinicalReferenceSourceCode = a.ClinicalReferenceSourceCode;
                form.ClinicalReferenceSourceOtherText = a.ClinicalReferenceSourceOtherText;
                form.ClinicalReferenceDate = a.ClinicalReferenceDate;
                break;
            case CommunicationAreaAnswer a:
                form.ComprehensionCode = a.ComprehensionCode;
                form.ExpressionCode = a.ExpressionCode;
                form.UsualFormsCodes = a.UsualFormsCodes.ToList();
                form.UsualFormOtherText = a.UsualFormOtherText;
                break;
            case BehaviorAreaAnswer a:
                form.StatusCode = a.StatusCode;
                form.PatternCodes = a.PatternCodes.ToList();
                form.PatternOtherText = a.PatternOtherText;
                break;
            case SleepAreaAnswer a:
                form.SleepPatternCodes = a.PatternCodes.ToList();
                break;
            case UsualAidsAreaAnswer a:
                form.AidCodes = a.AidCodes.ToList();
                form.OtherSupportProductText = a.OtherSupportProductText;
                form.OtherSupportText = a.OtherSupportText;
                break;
        }
        return form;
    }

    private static IBaselineAreaAnswer BuildAnswer(BaselineAreaFormModel form) => form.AreaCode switch
    {
        BaselineArea.Movilidad => new MobilityAreaAnswer(
            form.DisplacementModeCode ?? MobilityDisplacementCode.NoDocumentado, form.TechnicalAidCode ?? MobilityAidCode.NoDocumentado,
            form.TechnicalAidOtherText, form.TransferCode ?? MobilityTransferCode.NoDocumentado),
        BaselineArea.Alimentacion => new FeedingAreaAnswer(
            form.RouteCode ?? FeedingRouteCode.NoDocumentado, form.FoodTextureCode ?? FoodTextureCode.NoDocumentado, form.FoodTextureOtherText,
            form.LiquidConsistencyCode ?? LiquidConsistencyCode.NoDocumentado, form.AssistanceCode ?? FeedingAssistanceCode.NoDocumentado,
            form.SwallowingPrecautionsCode ?? SwallowingPrecautionsCode.NoDocumentado, form.SwallowingPrecautionsText),
        BaselineArea.Continencia => new ContinenceAreaAnswer(
            form.UrinationCode ?? ContinenceValueCode.NoDocumentado, form.BowelCode ?? ContinenceValueCode.NoDocumentado,
            form.ManagementCodes.Count == 0 ? [ContinenceManagementCode.NoDocumentado] : form.ManagementCodes, form.ManagementOtherText),
        BaselineArea.AseoHigiene => new PersonalCareAreaAnswer(
            form.PersonalCareAssistanceCode ?? PersonalCareCode.NoDocumentado, form.BathingAssistanceCode ?? BathingCode.NoDocumentado),
        BaselineArea.Cognicion => new CognitionAreaAnswer(
            form.CategoryCode ?? CognitionCategoryCode.SituacionNoDeterminada, form.EtiologyCode, form.EtiologyOtherText, form.GdsCode,
            form.ClinicalReferenceSourceCode, form.ClinicalReferenceSourceOtherText, form.ClinicalReferenceDate),
        BaselineArea.Comunicacion => new CommunicationAreaAnswer(
            form.ComprehensionCode ?? ComprehensionCode.NoDocumentado, form.ExpressionCode ?? ExpressionCode.NoDocumentado,
            form.UsualFormsCodes.Count == 0 ? [CommunicationFormCode.NoDocumentado] : form.UsualFormsCodes, form.UsualFormOtherText),
        BaselineArea.Conducta => new BehaviorAreaAnswer(
            form.StatusCode ?? BehaviorStatusCode.NoDocumentado,
            form.StatusCode == BehaviorStatusCode.PatronesConductualesHabituales ? form.PatternCodes : [], form.PatternOtherText),
        BaselineArea.Sueno => new SleepAreaAnswer(form.SleepPatternCodes.Count == 0 ? [SleepPatternCode.NoDocumentado] : form.SleepPatternCodes),
        BaselineArea.AyudasHabituales => new UsualAidsAreaAnswer(
            form.AidCodes.Count == 0 ? [UsualAidCode.NoDocumentado] : form.AidCodes, form.OtherSupportProductText, form.OtherSupportText),
        _ => throw new DomainValidationException("BASELINE_AREA_PAYLOAD_INVALID"),
    };
}
