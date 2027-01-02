using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vertical Enfermería, grupo E1 (navegación base): ENF-01 (inicio, con contadores de las bandejas ya
/// construidas), ENF-17 (residentes del ámbito) y ENF-18 (ficha del residente, con el mismo resumen de
/// basal vigente que AUX-03); grupo E3: ENF-16 (registrar evento propio); grupo E4: ENF-02/ENF-03/ENF-04
/// (bandejas de ordinarios/prioritarios con los cambios de Auxiliar y los eventos propios, y su detalle);
/// grupo E5: ENF-03 a ENF-05 (empezar y guardar la valoración); historia 3: ENF-06/ENF-07A (decisión
/// asistencial y cierre) con la comunicación familiar (ENF-14/ENF-15); historia 4:
/// ENF-07B a ENF-09 (seguimiento, su bandeja y la transferencia de turno); historia 6: ENF-11 (protocolo urgente,
/// sin la derivación todavía). Traduce a EnfermeriaApplicationService; la
/// autorización y las reglas de negocio no viven aquí.
/// </summary>
public sealed partial class EnfermeriaController(
    EnfermeriaApplicationService service, FindEmergencyContact findEmergencyContact, ListMilestoneWarnings milestoneWarnings,
    CorrectFamilyCommunication correctFamilyCommunication, ListEventsReadyToClose readyToClose, ResidentPhotoApplicationService photos,
    HealthBackgroundApplicationService healthBackground,
    TransferHistoryAccess transferHistory, ResidentTransferApplicationService transfers, ListActiveScopeUnits listUnits,
    ListActiveScopeLocations listLocations, ListActiveScopePermissions listPermissions, ReadDraftCancelledNotice draftCancelledNotice, ReturnHomeApplicationService returnHome,
    ResidentBaselineApplicationService baselineService, DischargeClosures dischargeClosures, ListSuspensionClosures suspensionClosures,
    ReviewBaselineYearly baselineReviews, EmergencyReturnApplicationService emergencyReturns, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var ordinarios = await service.ListPendingChangesAsync(
            new ListPendingChangesCommand(activeScope.ProfileScopeId, centroId, DailyChangeClassification.Ordinario), ct);
        var prioritarios = await service.ListPendingChangesAsync(
            new ListPendingChangesCommand(activeScope.ProfileScopeId, centroId, DailyChangeClassification.Prioritario), ct);
        var comunicaciones = await service.ListPendingFamilyCommunicationsAsync(
            new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var seguimientos = await service.ListFollowUpsAsync(new ListFollowUpsCommand(activeScope.ProfileScopeId, centroId), ct);
        var indicaciones = await service.ListPendingIndicationsAsync(new ListPendingIndicationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var protocolos = await service.ListUrgentProtocolsAsync(new ListUrgentProtocolsCommand(activeScope.ProfileScopeId, centroId), ct);
        var escalados = await service.ListOpenEscalationsAsync(new ListOpenEscalationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var avisos = await milestoneWarnings.ExecuteAsync(new ListMilestoneWarningsCommand(activeScope.ProfileScopeId, centroId), ct);
        var paraCerrar = await readyToClose.ExecuteAsync(new ListEventsReadyToCloseCommand(activeScope.ProfileScopeId, centroId), ct);
        var bajas = await dischargeClosures.ListAsync(activeScope.ProfileScopeId, centroId, ct);
        var suspensiones = await suspensionClosures.ExecuteAsync(activeScope.ProfileScopeId, centroId, clock.GetUtcNow(), ct);
        var basales = await baselineReviews.ListAsync(activeScope.ProfileScopeId, centroId, clock.GetUtcNow(), ct);
        var vueltas = await emergencyReturns.ListNoticesAsync(activeScope.ProfileScopeId, centroId, ct);
        return View(new EnfermeriaInicioViewModel(
            ordinarios.Ok ? ordinarios.Value!.Count : null, prioritarios.Ok ? prioritarios.Value!.Count : null,
            seguimientos.Ok ? seguimientos.Value!.Count : null,
            seguimientos.Ok ? seguimientos.Value!.Count(s => FollowUpDisplay.IsOverdue(s.DueDate, s.DueTime)) : 0,
            comunicaciones.Ok ? comunicaciones.Value!.Count(c => !FamilyCommunicationSchedule.IsPublished(c.ScheduledAt, c.PublishedEarlyAt, DateTimeOffset.UtcNow)) : null,
            indicaciones.Ok ? indicaciones.Value!.Count : null,
            indicaciones.Ok ? indicaciones.Value!.Count(i => i.Indication.Status == MedicalIndicationStatus.PendienteLectura) : 0,
            protocolos.Ok ? protocolos.Value!.Count : null,
            escalados.Ok ? escalados.Value!.Count : null, avisos.Ok ? avisos.Value : null, paraCerrar.Ok ? paraCerrar.Value!.Count : null,
            bajas.Ok ? bajas.Value : null,
            protocolos.Ok ? DerivacionesSinCerrarModel.Overdue(protocolos.Value!, clock.GetUtcNow()) : null,
            suspensiones.Ok ? suspensiones.Value : null, basales.Ok ? basales.Value : null,
            vueltas.Ok ? vueltas.Value : null));
    }

    /// <summary>CJ, 4.2: episodios con las indicaciones de Medicina ya cumplidas, que cierra Enfermería.</summary>
    public async Task<IActionResult> ParaCerrar(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(ParaCerrar)) });
        }

        var result = await readyToClose.ExecuteAsync(
            new ListEventsReadyToCloseCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<ReadyToCloseEvent>());
        }

        return View(result.Value);
    }

    /// <summary>ENF-10: indicaciones de Medicina pendientes de leer o de registrar su resultado, compartidas
    /// por la Enfermería de la unidad.</summary>
    public async Task<IActionResult> Indicaciones(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Indicaciones)) });
        }

        var result = await service.ListPendingIndicationsAsync(
            new ListPendingIndicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<MedicalIndicationListItem>());
        }

        return View(result.Value);
    }

    /// <summary>ENF-10: confirmar la lectura (realizada = null) o registrar el resultado de una indicación ya
    /// leída. "No realizada" exige la incidencia. Ante un conflicto se recarga la bandeja con un aviso.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ProgresoIndicacion(
        Guid eventoId, Guid indicacionId, int revision, bool? realizada, string? incidencia, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty || indicacionId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await service.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId, indicacionId, revision, realizada, incidencia), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = realizada switch
            {
                null => "Lectura confirmada. Registra el resultado cuando la hayas realizado o si no ha podido hacerse.",
                true => "Indicación registrada como realizada.",
                false => "Indicación registrada como no realizada, con su incidencia.",
            };
            // Cumplida la última indicación, el episodio lo cierra Enfermería (CJ, 4.2): se lleva al detalle, que ofrece cerrarlo.
            if (realizada is not null && await FindEventAsync(eventoId, ct) is { } detail && CanCloseAfterIndications(detail))
            {
                TempData["Mensaje"] += " Ya están cumplidas todas las indicaciones de este episodio: puedes cerrarlo.";
                return RedirectToAction(nameof(DetalleCambio), new { eventoId });
            }
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict when result.Error.Message
                    is not (ApplicationResultRunner.ResidentChangedMessage or ApplicationResultRunner.ResidentSuspendedMessage
                        or ApplicationResultRunner.IndicationClosedAtSuspensionMessage) =>
                    "Esta indicación ha cambiado desde que abriste la bandeja (otro profesional, u otra pestaña o pulsación tuya). Revisa su estado actual.",
                ApplicationFailureCode.InvalidInput => "Para registrarla como no realizada, describe la incidencia.",
                // La indicación ya no está a su alcance: lo normal es que trasladaran al residente con esta lista abierta.
                ApplicationFailureCode.AccessDenied =>
                    "No se ha guardado: esta indicación ya no está en tu lista. Puede que el residente haya cambiado de unidad.",
                _ => result.Error.Message,
            };
        }
        return RedirectToAction(nameof(Indicaciones));
    }

    /// <summary>ENF-08: bandeja compartida de seguimientos abiertos, vencidos incluidos.</summary>
    public async Task<IActionResult> Seguimientos(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Seguimientos)) });
        }

        var result = await service.ListFollowUpsAsync(
            new ListFollowUpsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<FollowUpSummary>());
        }

        return View(result.Value);
    }

    /// <summary>Escalados abiertos: los eventos que la Enfermería de la unidad escaló a Medicina y siguen abiertos, que
    /// ya no están en sus bandejas. Solo lectura; el detalle muestra la parte médica.</summary>
    public async Task<IActionResult> Escalados(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Escalados)) });
        }

        var result = await service.ListOpenEscalationsAsync(
            new ListOpenEscalationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<OpenEscalationSummary>());
        }

        return View(result.Value);
    }

    /// <summary>Comunicaciones familiares preparadas al cerrar un evento en los últimos 30 días, con su estado de publicación.</summary>
    public async Task<IActionResult> Comunicaciones(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Comunicaciones)) });
        }

        var result = await service.ListPendingFamilyCommunicationsAsync(
            new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<PendingFamilyCommunicationSummary>());
        }

        return View(result.Value);
    }

    /// <summary>Corregir un comunicado a la familia hasta que se publique (CJ, 2026-10-07 y 2026-10-10; script 0049).</summary>
    public async Task<IActionResult> CorregirComunicacion(Guid comunicadoId, CancellationToken ct)
    {
        var (item, failure) = await FindCommunicationAsync(comunicadoId, ct);
        if (failure is not null)
        {
            TempData["Error"] = FamilyCommunicationReadFailure.OnOpen(failure);
            return RedirectToAction(nameof(Comunicaciones));
        }
        if (item is null || !CanCorrect(item))
        {
            TempData["Error"] = "Ese comunicado ya no se puede corregir: ya llegó su hora de publicación o ya está publicado.";
            return RedirectToAction(nameof(Comunicaciones));
        }

        return View(new CorregirComunicacionViewModel(item, new CorregirComunicacionFormModel
        {
            ComunicadoId = item.CommunicationId, Version = item.Version, Tipo = item.Communication.Type, Texto = item.Communication.Text,
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirComunicacion([Bind(Prefix = "Form")] CorregirComunicacionFormModel form, CancellationToken ct)
    {
        var (item, failure) = await FindCommunicationAsync(form.ComunicadoId, ct);
        if (failure is not null)
        {
            ModelState.AddModelError(string.Empty, FamilyCommunicationReadFailure.OnSend(failure));
            return View(new CorregirComunicacionViewModel(null, form));
        }
        if (item is null)
        {
            // Sin ámbito activo, a la lista (que pide elegirlo). Con él, el comunicado ha dejado de ser suyo con el formulario abierto: se dice y
            // no se pierde lo escrito.
            if (ActiveProfileScopeCookie.Read(Request) is null)
            {
                return RedirectToAction(nameof(Comunicaciones));
            }
            ModelState.AddModelError(string.Empty,
                "No se ha guardado: ese comunicado ya no está entre los tuyos. Lo que has escrito sigue aquí para que puedas copiarlo.");
            return View(new CorregirComunicacionViewModel(null, form));
        }
        if (!ModelState.IsValid)
        {
            return View(new CorregirComunicacionViewModel(item, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await correctFamilyCommunication.ExecuteAsync(new CorrectFamilyCommunicationCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.ComunicadoId, form.Version, form.Tipo, form.Texto), ct);
        if (result.Ok)
        {
            // Con la baja la familia pierde el acceso al Portal: la corrección se guarda, pero no la verá.
            TempData["Mensaje"] = item.ResidentDischarged
                ? "Comunicado corregido. El residente está de baja, así que la familia no puede verlo."
                : "Comunicado corregido. La familia verá el texto corregido.";
            return RedirectToAction(nameof(Comunicaciones));
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            // Con el residente suspendido también es un conflicto, pero el motivo es otro.
            ApplicationFailureCode.Conflict when result.Error.Message != ApplicationResultRunner.ResidentSuspendedMessage =>
                "No se ha guardado: alguien lo corrigió antes o ya llegó su hora de publicación. Vuelve a la lista para ver el estado actual. Lo que has escrito sigue aquí para que puedas copiarlo.",
            ApplicationFailureCode.InvalidInput => "Revisa los datos: cambia el texto o el tipo, y escribe un texto de hasta 2000 caracteres.",
            _ => result.Error.Message,
        });
        return View(new CorregirComunicacionViewModel(item, form));
    }

    private async Task<(PendingFamilyCommunicationSummary? Item, ApplicationFailure? Failure)> FindCommunicationAsync(Guid communicationId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return (null, null);
        }

        var result = await service.ListPendingFamilyCommunicationsAsync(
            new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        return result.Ok ? (result.Value!.FirstOrDefault(c => c.CommunicationId == communicationId), null) : (null, result.Error);
    }

    private static bool CanCorrect(PendingFamilyCommunicationSummary item) =>
        FamilyCommunicationSchedule.CanCorrect(item.ScheduledAt, item.PublishedEarlyAt, DateTimeOffset.UtcNow);

    /// <summary>ENF-02: bandeja de cambios ordinarios (AUX-11A) y eventos propios ordinarios (ENF-16).</summary>
    public async Task<IActionResult> Ordinarios(PendingChangeFilter filtro, CancellationToken ct)
    {
        // ENF-02: un valor del filtro mal formado en la URL se ignora (queda sin filtrar), no se muestra como error.
        ModelState.Clear();
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Request.Path + Request.QueryString });
        }

        var result = await service.ListPendingChangesAsync(new ListPendingChangesCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), DailyChangeClassification.Ordinario), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(PendingChangeListViewModel.From([], filtro));
        }

        return View(PendingChangeListViewModel.From(result.Value!, filtro));
    }

    /// <summary>ENF-03: bandeja prioritaria (AUX-11B/AUX-12). Mismo alcance E4 que Ordinarios.</summary>
    public async Task<IActionResult> Prioritarios(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Prioritarios)) });
        }

        var result = await service.ListPendingChangesAsync(new ListPendingChangesCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), DailyChangeClassification.Prioritario), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<PendingChangeSummary>());
        }

        return View(result.Value);
    }

    /// <summary>ENF-04: detalle de un evento recibido (cambio de Auxiliar o evento propio), con el basal
    /// vigente resumido del residente y el estado de su valoración. La línea temporal queda pendiente.</summary>
    public async Task<IActionResult> DetalleCambio(Guid eventoId, CancellationToken ct)
    {
        if (eventoId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(DetalleCambio), new { eventoId }) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var detailResult = await service.FindPendingChangeDetailAsync(
            new FindPendingChangeDetailCommand(activeScope.ProfileScopeId, centroId, eventoId, TransferHistoryCookie.Read(Request)), ct);
        if (!detailResult.Ok || detailResult.Value is null)
        {
            return RedirectToAction(nameof(Index));
        }

        var baselineResult = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, centroId, detailResult.Value.ResidentId), ct);
        var links = await emergencyReturns.FindLinkedEventsAsync(activeScope.ProfileScopeId, centroId, eventoId, TransferHistoryCookie.Read(Request), ct);
        return View(new EnfermeriaChangeDetailViewModel(
            detailResult.Value, baselineResult.Ok ? baselineResult.Value : null, service.CorrectionWindow, !baselineResult.Ok, links));
    }

    /// <summary>ENF-03 "empezar valoración": registra profesional y hora en servidor. Si el evento cambió
    /// desde que se abrió el detalle, no se empieza y se vuelve al detalle ya recargado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EmpezarValoracion(Guid eventoId, int revision, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await service.StartNursingAssessmentAsync(
            new StartNursingAssessmentCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId, revision), ct);
        if (result.Ok)
        {
            return RedirectToAction(nameof(Valoracion), new { eventoId });
        }

        TempData["Error"] = result.Error!.Code == ApplicationFailureCode.Conflict && result.Error.Message != ApplicationResultRunner.ResidentSuspendedMessage
            ? ConcurrencyMessage
            : result.Error.Message;
        return RedirectToAction(nameof(DetalleCambio), new { eventoId });
    }

    /// <summary>ENF-05: formulario de valoración, solo sobre un evento cuya valoración ya se empezó.</summary>
    public async Task<IActionResult> Valoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (detail.Status != ClinicalEventStatus.EnValoracion || detail.NursingAssessmentBeforeReferral)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new ValoracionViewModel(detail, ValoracionFormModel.From(detail)));
    }

    /// <summary>ENF-05 "guardar borrador". Ante un conflicto de concurrencia no se sobrescribe el trabajo
    /// ajeno: se vuelve a mostrar lo escrito, con la revisión antigua, y se pide recargar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Valoracion([Bind(Prefix = "Form")] ValoracionFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (!ModelState.IsValid)
        {
            return View(new ValoracionViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.SaveNursingAssessmentAsync(new SaveNursingAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision,
            form.Hallazgos, form.Valoracion, form.Actuaciones, form.Comunicaciones, form.Resultado,
            form.TemperaturaCelsius, form.TensionSistolica, form.TensionDiastolica, form.FrecuenciaCardiaca,
            form.FrecuenciaRespiratoria, form.SaturacionO2, form.SoporteRespiratorio, form.FlujoO2, form.Glucemia,
            form.OtraConstanteNombre, form.OtraConstanteValor, form.OtraConstanteUnidad), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Valoración guardada.";
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code == ApplicationFailureCode.Conflict
            ? FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo.")
            : "Revisa los datos: la valoración necesita al menos un dato, la PA con ambas cifras, el flujo de O₂ solo con oxigenoterapia y la otra constante con nombre y valor.");
        return View(new ValoracionViewModel(detail, form));
    }

    /// <summary>COR-01: corrección de la valoración por su autor, dentro de la ventana y cuando ya no se puede
    /// guardar de forma normal. El servidor vuelve a comprobarlo todo al guardar.</summary>
    public async Task<IActionResult> CorregirValoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (detail.Assessment is not { } assessment || AmendmentAction(detail) != AssessmentAmendmentAction.Corregir)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new CorreccionValoracionViewModel(detail, CorreccionValoracionFormModel.From(detail, assessment)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirValoracion([Bind(Prefix = "Form")] CorreccionValoracionFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (AmendmentAction(detail) != AssessmentAmendmentAction.Corregir)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }
        if (!ModelState.IsValid)
        {
            return View(new CorreccionValoracionViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.CorrectNursingAssessmentAsync(new CorrectNursingAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Correcciones, form.Motivo,
            form.Hallazgos, form.Valoracion, form.Actuaciones, form.Comunicaciones, form.Resultado,
            form.TemperaturaCelsius, form.TensionSistolica, form.TensionDiastolica, form.FrecuenciaCardiaca,
            form.FrecuenciaRespiratoria, form.SaturacionO2, form.SoporteRespiratorio, form.FlujoO2, form.Glucemia,
            form.OtraConstanteNombre, form.OtraConstanteValor, form.OtraConstanteUnidad), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Valoración corregida.";
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, CorrectionConflictMessage),
            ApplicationFailureCode.AccessDenied => CorrectionUnavailableMessage,
            _ => "Revisa los datos: el motivo es obligatorio, la valoración necesita al menos un dato, la PA con ambas cifras, el flujo de O₂ solo con oxigenoterapia y la otra constante con nombre y valor.",
        });
        return View(new CorreccionValoracionViewModel(detail, form));
    }

    /// <summary>COR-02: rectificación añadida por el autor de la valoración, una vez pasada la ventana.</summary>
    public async Task<IActionResult> RectificarValoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (AmendmentAction(detail) != AssessmentAmendmentAction.Rectificar)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        var form = new RectificacionFormModel
        {
            EventoId = eventoId, Rectificaciones = detail.Assessment!.Amendments!.Rectifications.Count,
        };
        return View("~/Views/Shared/RectificarValoracion.cshtml",
            new RectificacionViewModel(detail, "valoración de Enfermería", nameof(DetalleCambio), form));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RectificarValoracion([Bind(Prefix = "Form")] RectificacionFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        var model = new RectificacionViewModel(detail, "valoración de Enfermería", nameof(DetalleCambio), form);
        if (!ModelState.IsValid)
        {
            return View("~/Views/Shared/RectificarValoracion.cshtml", model);
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RectifyAssessmentAsync(new RectifyAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Rectificaciones, form.Texto, form.Motivo,
            SystemProfile.Enfermeria), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Rectificación añadida.";
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, CorrectionConflictMessage),
            ApplicationFailureCode.AccessDenied => CorrectionUnavailableMessage,
            _ => "Revisa los datos: la rectificación y el motivo son obligatorios. Si todavía estás dentro del plazo, corrige la valoración en lugar de rectificarla.",
        });
        return View("~/Views/Shared/RectificarValoracion.cshtml", model);
    }

    private AssessmentAmendmentAction AmendmentAction(PendingChangeDetail detail) =>
        AssessmentAmendmentDisplay.Action(
            detail.Assessment?.Amendments, detail.Status == ClinicalEventStatus.EnValoracion && !detail.NursingAssessmentBeforeReferral, service.CorrectionWindow);

    /// <summary>ENF-06 "decisión asistencial": las cuatro salidas, desde una valoración ya guardada o desde un
    /// seguimiento que se resuelve. Cerrar e iniciar seguimiento están disponibles; escalado y protocolo
    /// urgente llegan con las historias 5 y 6.</summary>
    public async Task<IActionResult> Decision(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(detail);
    }

    private static bool CanDecide(PendingChangeDetail detail) =>
        detail.Assessment is not null
        && detail.Status is ClinicalEventStatus.EnValoracion or ClinicalEventStatus.EnSeguimiento;

    /// <summary>Además de desde la decisión asistencial, se cierra desde el protocolo urgente activo.</summary>
    private static bool CanClose(PendingChangeDetail detail) =>
        CanDecide(detail) || (detail.Assessment is not null && detail.Status == ClinicalEventStatus.ProtocoloUrgente)
        || CanCloseAfterIndications(detail);

    /// <summary>CJ, 4.2: un episodio con indicaciones de Medicina lo cierra Enfermería cuando todas están cumplidas (realizadas o no
    /// realizadas con incidencia).</summary>
    private static bool CanCloseAfterIndications(PendingChangeDetail detail) =>
        detail.Status == ClinicalEventStatus.ConIndicacionPendiente && detail.Medical.Assessment is not null
        && detail.Medical.Indications.Count > 0 && !HasUnfulfilledIndications(detail);

    private static bool HasUnfulfilledIndications(PendingChangeDetail detail) =>
        detail.Medical.Indications.Any(i => i.Status is MedicalIndicationStatus.PendienteLectura or MedicalIndicationStatus.Leida);

    /// <summary>ENF-11: confirmar la activación del protocolo urgente, con una nota opcional.</summary>
    public async Task<IActionResult> ActivarProtocolo(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }
        if (detail.UrgentProtocol is not null)
        {
            // La decisión asistencial explica que este evento ya tuvo el suyo y ofrece registrar otro.
            return RedirectToAction(nameof(Decision), new { eventoId });
        }

        return View(new ActivarProtocoloViewModel(
            detail, new ActivarProtocoloFormModel { EventoId = detail.EventId, Revision = detail.Revision }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ActivarProtocolo([Bind(Prefix = "Form")] ActivarProtocoloFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (!ModelState.IsValid)
        {
            return View(new ActivarProtocoloViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.ActivateUrgentProtocolAsync(new ActivateUrgentProtocolCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Nota), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Protocolo urgente activado. Documenta las actuaciones cuando puedas: la atención va primero.";
            return RedirectToAction(nameof(Protocolo), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput => "Revisa los datos: la nota es demasiado larga. Para activar el protocolo hace falta una valoración guardada.",
            _ => result.Error.Message,
        });
        return View(new ActivarProtocoloViewModel(detail, form));
    }

    /// <summary>ENF-11: bandeja de protocolos urgentes activos de Enfermería.</summary>
    public async Task<IActionResult> Protocolos(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Protocolos)) });
        }

        var result = await service.ListUrgentProtocolsAsync(
            new ListUrgentProtocolsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<UrgentProtocolSummary>());
        }

        return View(result.Value);
    }

    /// <summary>ENF-11: el protocolo urgente activo, con sus registros y los formularios para documentar
    /// actuaciones, evolución y contactos con servicios.</summary>
    public async Task<IActionResult> Protocolo(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Protocolos));
        }
        if (detail.Status != ClinicalEventStatus.ProtocoloUrgente || detail.UrgentProtocol is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new ProtocoloViewModel(detail, null));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Protocolo([Bind(Prefix = "Form")] ProtocoloRegistroFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Protocolos));
        }
        if (detail.UrgentProtocol is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }
        // Una anotación sin hora no depende de la zona y se guarda igual.
        if (form.ContactadoEn is not null && UnreadCenterData.ZoneUnread(HttpContext))
        {
            ModelState.AddModelError(string.Empty, UnreadCenterData.TimeNotSaved);
        }
        if (!ModelState.IsValid)
        {
            return View(new ProtocoloViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RecordUrgentProtocolEntryAsync(new RecordUrgentProtocolEntryCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Tipo,
            form.Texto, form.Servicio, form.ContactadoEnOffset), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = UrgentProtocolDisplay.SavedMessage(form.Tipo);
            return RedirectToAction(nameof(Protocolo), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput => UrgentProtocolDisplay.InvalidMessage(form.Tipo),
            _ => result.Error.Message,
        });
        return View(new ProtocoloViewModel(detail, form));
    }

    private static bool CanRefer(PendingChangeDetail detail) =>
        detail.Status == ClinicalEventStatus.ProtocoloUrgente && detail.UrgentProtocol is not null && detail.Referral is null;

    /// <summary>ENF-12: derivar a Urgencias desde el protocolo urgente activo: el motivo y la información
    /// adicional que escribe el profesional; el resto del informe son datos automáticos.</summary>
    public async Task<IActionResult> Derivar(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Protocolos));
        }
        if (!CanRefer(detail))
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new DerivarViewModel(
            detail, new DerivarFormModel { EventoId = detail.EventId, Revision = detail.Revision, OperacionId = Guid.NewGuid() }, null));
    }

    /// <summary>ENF-12: "ver la vista previa" (obligatoria, DER-02) y "firmar y generar PDF", que exige la huella
    /// de esa vista previa e idempotente por OperacionId. Si el informe cambió entretanto se muestra la vista
    /// previa nueva para revisarla antes de firmar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Derivar([Bind(Prefix = "Form")] DerivarFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Protocolos));
        }
        if (detail.Referral is not null)
        {
            return RedirectToAction(nameof(Protocolo), new { eventoId = form.EventoId });
        }
        if (!ModelState.IsValid || form.Accion == DerivarFormModel.Editar)
        {
            return View(new DerivarViewModel(detail, form, null));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        if (await BuildReferralSectionsAsync(detail, ct) is not var (sections, unread))
        {
            ModelState.AddModelError(string.Empty, "No se ha podido reunir la información del informe. Recarga e inténtalo de nuevo.");
            return View(new DerivarViewModel(detail, form, null));
        }
        var preview = ReferralReportContent.Compose(sections, new ReferralReportInput(form.Motivo, form.InformacionAdicional, form.Comunicaciones));
        if (form.Accion != DerivarFormModel.Firmar)
        {
            return View(new DerivarViewModel(detail, form, preview));
        }

        var result = await service.SignReferralReportAsync(new SignReferralReportCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.OperacionId,
            sections, form.Motivo, form.InformacionAdicional, form.Huella, form.Comunicaciones), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Informe de derivación firmado. Registra el intento de llamada a la familia cuando puedas: la atención va primero.";
            return RedirectToAction(nameof(Protocolo), new { eventoId = form.EventoId });
        }

        if (result.Error!.Code == ApplicationFailureCode.Conflict)
        {
            ModelState.AddModelError(string.Empty, FormConflictDisplay.Message(
                result.Error, unread && detail.Revision == form.Revision ? ReferralDisplay.ChangedUnreadMessage : ReferralDisplay.ChangedMessage));
            form.Revision = detail.Revision;
            return View(new DerivarViewModel(detail, form, preview));
        }
        ModelState.AddModelError(string.Empty, result.Error.Code == ApplicationFailureCode.InvalidInput
            ? ReferralDisplay.InvalidMessage
            : result.Error.Message);
        return View(new DerivarViewModel(detail, form, null));
    }

    /// <summary>Las partes del informe y si alguna no se ha podido leer; null si no se ha podido leer ni quién es el residente.</summary>
    private async Task<(IReadOnlyList<ReferralReportSection> Sections, bool Unread)?> BuildReferralSectionsAsync(PendingChangeDetail detail, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var identification = await service.FindResidentIdentificationAsync(
            new FindResidentIdentificationCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.EventId), ct);
        if (!identification.Ok)
        {
            return null;
        }
        var baseline = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId), ct);
        var health = await ReadHealthBackgroundAsync(detail, ct);
        var zoneUnread = UnreadCenterData.ZoneUnread(HttpContext);
        return (ReferralReportBuilder.Build(detail, baseline.Ok ? baseline.Value : null, identification.Value!, health, baselineUnread: !baseline.Ok, zoneUnread: zoneUnread),
            !baseline.Ok || health is null || zoneUnread);
    }

    /// <summary>ENF-14/DER-06: registrar un intento de llamada al contacto familiar tras firmar el informe.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IntentoLlamada([Bind(Prefix = "Call")] IntentoLlamadaFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Protocolos));
        }
        if (detail.Status != ClinicalEventStatus.ProtocoloUrgente || detail.Referral is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }
        if (UnreadCenterData.ZoneUnread(HttpContext))
        {
            ModelState.AddModelError(string.Empty, UnreadCenterData.TimeNotSaved);
        }
        if (!ModelState.IsValid)
        {
            return View(nameof(Protocolo), new ProtocoloViewModel(detail, null, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RecordFamilyCallAttemptAsync(new RecordFamilyCallAttemptCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Contacto,
            form.LlamadoEnOffset, form.Resultado, form.Nota), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Intento de llamada registrado.";
            return RedirectToAction(nameof(Protocolo), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput => ReferralDisplay.CallInvalidMessage,
            _ => result.Error.Message,
        });
        return View(nameof(Protocolo), new ProtocoloViewModel(detail, null, form));
    }

    /// <summary>DER-05: el PDF firmado del informe de derivación. Cada descarga queda auditada.</summary>
    public async Task<IActionResult> InformeDerivacion(Guid eventoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await service.DownloadReferralReportAsync(
            new DownloadReferralReportCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId), ct);
        return result.Ok
            ? File(result.Value!.Content, "application/pdf", ReferralDisplay.FileName(result.Value.SignedAt))
            : RedirectToAction(nameof(DetalleCambio), new { eventoId });
    }


    /// <summary>ENF-07B: formulario para iniciar un seguimiento desde la decisión asistencial.</summary>
    public async Task<IActionResult> IniciarSeguimiento(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (detail.Status != ClinicalEventStatus.EnValoracion || detail.Assessment is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new IniciarSeguimientoViewModel(
            detail, new IniciarSeguimientoFormModel { EventoId = detail.EventId, Revision = detail.Revision }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IniciarSeguimiento([Bind(Prefix = "Form")] IniciarSeguimientoFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (!ModelState.IsValid)
        {
            return View(new IniciarSeguimientoViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.StartFollowUpAsync(new StartFollowUpCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision,
            form.FechaPrevista, form.Criterio, form.IndicacionesContinuidad, form.HoraPrevista), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Seguimiento iniciado.";
            return RedirectToAction(nameof(Seguimiento), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: indica una fecha prevista o un criterio de revisión. Para iniciar un seguimiento hace falta una valoración guardada.",
            _ => result.Error.Message,
        });
        return View(new IniciarSeguimientoViewModel(detail, form));
    }

    /// <summary>ENF-10: muestra la información que se enviará a Medicina y pide el motivo del escalado.</summary>
    public async Task<IActionResult> Escalar(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }
        if (!detail.MedicineCanReceiveEscalation)
        {
            // La decisión asistencial explica por qué no se puede escalar y qué hacer.
            return RedirectToAction(nameof(Decision), new { eventoId });
        }

        return View(await EscalarViewAsync(detail, new EscalarFormModel { EventoId = detail.EventId, Revision = detail.Revision }, ct));
    }

    /// <summary>Escalar sin ninguna cuenta de Medicina que lo vaya a recoger dejaría el evento abierto para siempre: solo Medicina lo saca de «Escalado a Medicina».</summary>
    private const string NoMedicineToEscalateMessage =
        "No se ha escalado: ahora ninguna cuenta de Medicina de la aplicación tiene a este residente. Vuelve a la decisión asistencial para seguir el evento o activar el protocolo urgente.";

    /// <summary>ENF-09 "escalar a Medicina": la valoración se cierra y el evento pasa a la bandeja de
    /// escalados de Medicina. Ante un conflicto se conserva lo escrito y se pide recargar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Escalar([Bind(Prefix = "Form")] EscalarFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (!ModelState.IsValid)
        {
            return View(await EscalarViewAsync(detail, form, ct));
        }
        if (!detail.MedicineCanReceiveEscalation)
        {
            ModelState.AddModelError(string.Empty, NoMedicineToEscalateMessage);
            return View(await EscalarViewAsync(detail, form, ct));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.EscalateClinicalEventAsync(new EscalateClinicalEventCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Motivo), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Evento escalado a Medicina.";
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: el motivo del escalado es obligatorio. Para escalar hace falta una valoración guardada.",
            _ => result.Error.Message,
        });
        return View(await EscalarViewAsync(detail, form, ct));
    }

    private async Task<EscalarViewModel> EscalarViewAsync(PendingChangeDetail detail, EscalarFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId), ct);
        return new EscalarViewModel(detail, result.Ok ? result.Value : null, form, !result.Ok);
    }

    /// <summary>La ficha de alergias del residente para el informe de derivación; null si no se pudo leer (el informe lo dice y no la imprime como válida).</summary>
    private async Task<HealthBackgroundView?> ReadHealthBackgroundAsync(PendingChangeDetail detail, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await healthBackground.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId, ct);
        return result.Ok ? result.Value : null;
    }

    /// <summary>ENF-08/ENF-09: el seguimiento abierto de un evento, con sus acciones y los formularios para
    /// registrar una actuación, reprogramar, transferir o confirmar la recepción.</summary>
    public async Task<IActionResult> Seguimiento(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (detail.Status != ClinicalEventStatus.EnSeguimiento || detail.FollowUp is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new SeguimientoViewModel(detail, null, await TransferTeamsAsync(detail.EventId, ct)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Seguimiento([Bind(Prefix = "Form")] SeguimientoAccionFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (detail.FollowUp is null)
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }
        if (!ModelState.IsValid)
        {
            return View(new SeguimientoViewModel(detail, form, await TransferTeamsAsync(detail.EventId, ct)));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RecordFollowUpActionAsync(new RecordFollowUpActionCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Tipo,
            form.Texto, form.FechaPrevista, form.Criterio, form.EquipoEntranteId, form.TransferenciaId, form.HoraPrevista), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = form.Tipo switch
            {
                FollowUpActionType.Reprogramacion => "Seguimiento reprogramado.",
                FollowUpActionType.Transferencia => "Transferencia registrada. Queda pendiente de recepción.",
                FollowUpActionType.Recepcion => "Recepción confirmada.",
                _ => "Actuación registrada.",
            };
            return RedirectToAction(nameof(Seguimiento), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput => form.Tipo switch
            {
                FollowUpActionType.Reprogramacion => "Para reprogramar indica una nueva fecha o criterio y justifica el cambio.",
                FollowUpActionType.Transferencia => "Para transferir elige un equipo de la unidad del residente.",
                _ => "Escribe la actuación antes de registrarla.",
            },
            _ => result.Error.Message,
        });
        return View(new SeguimientoViewModel(detail, form, await TransferTeamsAsync(detail.EventId, ct)));
    }

    /// <summary>ENF-07A: resumen de la valoración y decisión explícita de comunicación familiar
    /// (ENF-14/ENF-15) antes de cerrar.</summary>
    public async Task<IActionResult> Cerrar(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Index));
        }
        if (!CanClose(detail))
        {
            return RedirectToAction(nameof(DetalleCambio), new { eventoId });
        }

        return View(new CerrarViewModel(detail, CerrarFormModel.For(detail)));
    }

    /// <summary>ENF-07A "cerrar": idempotente por OperacionId (repetir el envío no cierra dos veces). Ante un
    /// conflicto se conserva lo escrito y se pide recargar, igual que al guardar la valoración.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cerrar([Bind(Prefix = "Form")] CerrarFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }
        if (!ModelState.IsValid)
        {
            return View(new CerrarViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var preparar = form.Comunicacion == FamilyCommunicationDecision.Preparar;
        var result = await service.CloseClinicalEventAsync(new CloseClinicalEventCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.OperacionId,
            form.Comunicacion, preparar ? form.TipoComunicacion : null, preparar ? form.TextoComunicacion : null), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = preparar
                ? "Evento cerrado. La comunicación familiar queda programada para su publicación."
                : "Evento cerrado.";
            return RedirectToAction(nameof(DetalleCambio), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput when HasUnfulfilledIndications(detail) =>
                "No se puede cerrar el evento mientras queden indicaciones de Medicina sin cumplir: léelas y registra si se realizaron.",
            ApplicationFailureCode.InvalidInput when detail.Referral is not null => ReferralDisplay.CloseMessage,
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: decide si se comunica a la familia y, si preparas la comunicación, elige el tipo y escribe el texto. Para cerrar hace falta una valoración guardada.",
            _ => result.Error.Message,
        });
        return View(new CerrarViewModel(detail, form));
    }

    private const string ConcurrencyMessage =
        "Este evento ha cambiado desde que lo abriste (otro profesional, u otra pestaña o pulsación tuya). Recarga para ver la versión actual antes de continuar.";

    private const string CorrectionUnavailableMessage =
        "No puedes corregir ni rectificar esta valoración: solo lo hace quien la guardó por última vez, cuando ya no se puede seguir editando. Dentro del plazo se corrige; después, se añade una rectificación.";

    private const string CorrectionConflictMessage =
        "La valoración ha cambiado desde que abriste el formulario (otra pestaña o pulsación tuya). Lo que has escrito sigue aquí: vuelve al detalle para ver la versión actual.";

    private async Task<PendingChangeDetail?> FindEventAsync(Guid eventoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty)
        {
            return null;
        }
        var result = await service.FindPendingChangeDetailAsync(
            new FindPendingChangeDetailCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId), ct);
        return result.Ok ? result.Value : null;
    }

    public async Task<IActionResult> Residentes(ResidentListFilter filtro, CancellationToken ct)
    {
        // ENF-17/MED-19: un valor del filtro mal formado en la URL se ignora (queda sin filtrar), no se muestra como error.
        ModelState.Clear();
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Request.Path + Request.QueryString });
        }

        var command = new ListScopeResidentsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId));
        var result = await service.ListScopeResidentsAsync(command, ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(ResidentListViewModel.From([], filtro));
        }

        // El filtro «Servicio» sale si el ámbito tiene unidades de más de un servicio (ADR 0020, punto 21); si no se han podido leer, se avisa.
        var scopeUnits = await listUnits.ExecuteAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        IReadOnlyList<ResidApp.Domain.Platform.CenterServiceType>? scopeServices = null;
        if (scopeUnits.Ok)
        {
            scopeServices = ResidentListViewModel.ServicesOf(scopeUnits.Value!);
        }
        else
        {
            ModelState.AddModelError(string.Empty, "No se han podido comprobar los servicios de tu ámbito, así que puede faltar el filtro «Servicio». Vuelve a intentarlo.");
        }

        return View(ResidentListViewModel.From(result.Value!, filtro, scopeServices));
    }

    public async Task<IActionResult> Residente(Guid residenteId, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Residentes));
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Residente), new { residenteId }) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindScopeResidentAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        if (!findResult.Ok || findResult.Value is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var baselineResult = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId), ct);
        var canManage = await baselineService.CanManageBaselineAsync(
            activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, findResult.Value.TieneBasalVigente, ct);
        var openEvents = await service.ListOpenEventsAsync(
            new ListOpenEventsCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, SystemProfile.Enfermeria), ct);
        var contact = await findEmergencyContact.ExecuteAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId), ct);
        var photo = await photos.ReadEditorAsync(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, ct);
        var health = await healthBackground.ReadAsync(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, ct);
        var draftNotice = await draftCancelledNotice.ExecuteAsync(
            new ReadDraftCancelledNoticeCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId), ct);
        return View(new EnfermeriaResidentDetailViewModel(findResult.Value, baselineResult.Ok ? baselineResult.Value : null,
            CanManageBaseline: canManage.Ok ? canManage.Value : null,
            OpenEvents: openEvents.Ok ? openEvents.Value : null, EmergencyContacts: contact.Ok ? contact.Value : null, Photo: photo.Value,
            HealthBackground: health.Ok ? health.Value : null, CanTransfer: await CanTransferAsync(activeScope, ct),
            DraftCancelled: draftNotice.Value, BaselineUnread: !baselineResult.Ok, DraftNoticeUnread: !draftNotice.Ok));
    }

    /// <summary>ENF-23/ENF-24 (historia 11): eventos cerrados del residente, con el basal y la ubicación de su
    /// fecha (HIS-03), y las versiones firmadas del basal. Parcial común con Medicina.</summary>
    public async Task<IActionResult> Historial(Guid residenteId, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Residentes));
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Historial), new { residenteId }) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindScopeResidentAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        if (!findResult.Ok || findResult.Value is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var residentId = findResult.Value.ResidentId;
        var events = await service.ListClosedEventsAsync(
            new ListClosedEventsCommand(activeScope.ProfileScopeId, centroId, residentId, SystemProfile.Enfermeria, TransferHistoryCookie.Read(Request)), ct);
        var baselines = await service.ReadBaselineHistoryAsync(
            new ReadBaselineHistoryCommand(activeScope.ProfileScopeId, centroId, residentId), ct);
        var previousUnit = await transferHistory.CountAsync(
            new CountTransferHistoryCommand(activeScope.ProfileScopeId, centroId, residentId, SystemProfile.Enfermeria), ct);
        return View("~/Views/Shared/Historial.cshtml",
            ResidentHistoryViewModel.From(findResult.Value, events, baselines, nameof(DetalleCambio), previousUnit));
    }

    /// <summary>Historial tras un traslado (CJ, tercera tanda 5.2 C; 0077): pide con un motivo los episodios cerrados de la unidad anterior del residente.
    /// La petición vale 1 hora y se recuerda en una cookie con solo su id; cada lectura la revalida y la audita en SQL.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PedirHistorialAnterior(PedirHistorialAnteriorFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await transferHistory.DeclareAsync(new DeclareTransferHistoryCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.Motivo, SystemProfile.Enfermeria, form.Finalidad), ct);
        if (result.Ok)
        {
            TransferHistoryCookie.Write(Response, result.Value);
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "Elige para qué los necesitas; con «Otro motivo», escribe cuál (hasta " + ResidApp.Domain.Residents.TransferHistoryRequest.MaxTextLength + " caracteres).",
                ApplicationFailureCode.AccessDenied or ApplicationFailureCode.Conflict =>
                    "No se pueden abrir los episodios de la unidad anterior de este residente.",
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(form.Retorno == nameof(LineaTemporal) ? nameof(LineaTemporal) : nameof(Historial), new { residenteId = form.ResidenteId });
    }


    /// <summary>ENF-24 (historia 11): una versión firmada del basal, vigente o histórica, con sus nueve áreas y el
    /// Barthel por ítems. Vista común con Medicina.</summary>
    public async Task<IActionResult> VersionBasal(Guid residenteId, int version, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Residentes));
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope",
                new { returnUrl = Url.Action(nameof(VersionBasal), new { residenteId, version }) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindScopeResidentAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        if (!findResult.Ok || findResult.Value is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var result = await service.ReadBaselineVersionAsync(
            new ReadBaselineVersionCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, version), ct);
        if (!result.Ok || result.Value is null)
        {
            return RedirectToAction(nameof(Historial), new { residenteId });
        }
        // La pregunta anual (script 0145) se contesta aquí, con el basal delante (Orlando, 2026-12-26), y solo sobre la versión vigente.
        var reviews = result.Value.Header.IsCurrent
            ? await baselineReviews.ListAsync(activeScope.ProfileScopeId, centroId, clock.GetUtcNow(), ct)
            : null;
        return View("~/Views/Shared/VersionBasal.cshtml", new BaselineVersionViewModel(findResult.Value, result.Value,
            reviews?.Value?.FirstOrDefault(r => r.ResidentId == findResult.Value.ResidentId && r.VersionNumber == version), ReviewUnread: reviews?.Ok == false));
    }

    /// <summary>Pregunta anual del basal (CJ, 2026-12-19 y 2026-12-26; script 0145): Enfermería contesta «Sigue igual» sobre la versión que tiene delante.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmarBasal(Guid residenteId, int version, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await baselineReviews.ConfirmAsync(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), version, clock.GetUtcNow(), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Anotado: el basal sigue igual. Se volverá a preguntar dentro de un año.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code == ApplicationFailureCode.AccessDenied
                ? "No se ha guardado: ya no puedes confirmar el basal de este residente. Puede que se haya dado de baja, que haya cambiado de unidad o que ya no tengas el permiso de reevaluar."
                : result.Error.Message;
        }
        return RedirectToAction(nameof(Historial), new { residenteId });
    }

    /// <summary>ENF-04/HIS-02: línea temporal completa del residente, bajo demanda y en solo lectura, dentro del
    /// ámbito (decisión del usuario, 2026-09-30). Vista común con Medicina. Por tramos: el que contiene la semana pedida o, con todo, entera.</summary>
    public async Task<IActionResult> LineaTemporal(Guid residenteId, DateOnly? semana, bool todo, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Residentes));
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(LineaTemporal), new { residenteId }) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindScopeResidentAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        if (!findResult.Ok || findResult.Value is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var timeline = await service.ReadResidentTimelineAsync(new ReadResidentTimelineCommand(
            activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, SystemProfile.Enfermeria, TransferHistoryCookie.Read(Request)), ct);
        var previousUnit = await transferHistory.CountAsync(
            new CountTransferHistoryCommand(activeScope.ProfileScopeId, centroId, findResult.Value.ResidentId, SystemProfile.Enfermeria), ct);
        return View("~/Views/Shared/LineaTemporal.cshtml",
            new ResidentTimelineViewModel(findResult.Value, timeline.Ok ? timeline.Value : null, nameof(DetalleCambio), previousUnit.Ok ? previousUnit.Value : 0, !previousUnit.Ok, semana, todo));
    }

    /// <summary>ENF-16: formulario de alta. Al guardar se continúa en el detalle del evento, desde donde
    /// se empieza su valoración.</summary>
    public async Task<IActionResult> RegistrarEvento(Guid residenteId, Guid? episodioAnteriorId, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        ViewBag.Resident = resolved.Value.Resident;
        ViewBag.Origen = await OriginEventAsync(episodioAnteriorId, residenteId, ct);
        return View(new RegistrarEventoFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarEvento(RegistrarEventoFormModel form, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(form.ResidenteId, ct);
        if (resolved is null)
        {
            // Se pulsó «Guardar»: volver a la lista sin decir nada haría creer que se guardó.
            var activeScope = ActiveProfileScopeCookie.Read(Request);
            var saved = activeScope is null ? null : await service.WasClinicalEventAlreadySavedAsync(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), SystemProfile.Enfermeria, form.OperacionId, ct);
            var (key, text) = RegistrarEventoFormModel.AvisoSinResidente(saved);
            TempData[key] = text;
            return RedirectToAction(nameof(Residentes));
        }
        if (!ModelState.IsValid)
        {
            ViewBag.Resident = resolved.Value.Resident;
            ViewBag.Origen = await OriginEventAsync(form.EpisodioAnteriorId, form.ResidenteId, ct);
            return View(form);
        }

        var command = new RegisterClinicalEventCommand(
            resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), ResidentId.From(form.ResidenteId),
            form.Observacion, form.Clasificacion, form.DatosClinicosPertinentes, form.OperacionId, EpisodioAnteriorId: form.EpisodioAnteriorId);
        var result = await service.RegisterClinicalEventAsync(command, ct);
        if (result.Error?.Message == ApplicationResultRunner.LinkedEventNotApplicableMessage)
        {
            // Lo escrito se conserva y la pantalla ya no lleva el episodio anterior: guardar otra vez lo registra sin enlace, y lo dice.
            ModelState.AddModelError(string.Empty, result.Error.Message);
            ViewBag.Resident = resolved.Value.Resident;
            return View(form);
        }
        if (!result.Ok)
        {
            // Reenvío de algo ya guardado tras un cambio de unidad dentro de su ámbito: la unidad entra en la huella de la petición y sale un conflicto
            // genérico. Si esa pulsación sí se guardó, se dice, en vez de dejar creer que hay que repetirla.
            if (result.Error!.Code == ApplicationFailureCode.Conflict)
            {
                var saved = await service.WasClinicalEventAlreadySavedAsync(
                    resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), SystemProfile.Enfermeria, form.OperacionId, ct);
                if (saved is { Ok: true, Value: true })
                {
                    TempData["Mensaje"] = RegistrarEventoFormModel.AvisoSinResidente(saved).Texto;
                    return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
                }
            }

            TempData["Error"] = result.Error!.Message;
            return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
        }

        // ENF-16 "guardar y continuar directamente la valoración": al detalle del evento recién creado.
        TempData["Mensaje"] = "Evento registrado. Ya puedes empezar su valoración.";
        return RedirectToAction(nameof(DetalleCambio), new { eventoId = result.Value!.EventId });
    }

    /// <summary>Una acción de guardar sobre un episodio que ya no se encuentra entre los del profesional (traslado, baja o lectura fallida): volver a la
    /// lista sin decir nada haría creer que se guardó, y lo escrito en la pantalla se pierde.</summary>
    private IActionResult EpisodeNotFoundOnSave(string list = nameof(Index))
    {
        TempData["Error"] = "No se ha guardado: no se ha podido comprobar que el episodio siga entre los tuyos. Puede haberse dado de baja el residente o haber cambiado de unidad.";
        return RedirectToAction(list);
    }

    private async Task<EpisodioDeOrigenModel> OriginEventAsync(Guid? eventoId, Guid residenteId, CancellationToken ct) =>
        EpisodioDeOrigenModel.From(eventoId, eventoId is { } id ? await FindEventAsync(id, ct) : null, residenteId);

    /// <summary>Compartido por Residente y RegistrarEvento: confirma que el residente está en el ámbito
    /// (ENF-17, mismo criterio que la lista). Si no lo está, el llamador redirige a ENF-17 sin distinguir
    /// "no está en el ámbito" de "no existe".</summary>
    private async Task<(ActiveProfileScopeCookieValue Scope, ScopeResidentSummary Resident)?> ResolveScopeResidentAsync(
        Guid residenteId, CancellationToken ct)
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
        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindScopeResidentAsync(
            new FindScopeResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        return !findResult.Ok || findResult.Value is null ? null : (activeScope, findResult.Value);
    }

    /// <summary>Los equipos activos de la unidad del evento, para elegir el entrante de una transferencia; sin ellos, no se puede transferir. Null: no se han podido leer.</summary>
    private async Task<IReadOnlyList<TransferTeam>?> TransferTeamsAsync(Guid eventId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.ListTransferTeamsAsync(
            new ListTransferTeamsQuery(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventId), ct);
        return result.Ok ? result.Value : null;
    }
}
