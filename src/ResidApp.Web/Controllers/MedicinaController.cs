using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vertical Medicina: MED-01 (inicio con contadores), MED-02/MED-03 (bandeja y detalle de escalados, con las
/// fuentes de solo lectura), MED-04/MED-05 (empezar y guardar la valoración médica), MED-06 a MED-09
/// (conducta médica con la salida "registrar indicaciones" y el seguimiento de las indicaciones emitidas),
/// MED-10 a MED-12 (seguimiento médico, su bandeja y la continuidad entre turnos), MED-13 (protocolo urgente;
/// la derivación llegará en su bloque), MED-15 a MED-17 (cierre médico con la decisión de comunicación
/// familiar) y MED-18 a MED-20 (evento propio, lista y ficha de residentes). Traduce a
/// MedicinaApplicationService; la autorización y las reglas de negocio no viven aquí.
/// </summary>
public sealed partial class MedicinaController(
    MedicinaApplicationService service, ResidentBaselineApplicationService baselineService, FindEmergencyContact findEmergencyContact,
    ListMilestoneWarnings milestoneWarnings, ListPendingFamilyCommunications listFamilyCommunications,
    CorrectFamilyCommunication correctFamilyCommunication, TransferHistoryAccess transferHistory, HealthBackgroundApplicationService healthBackground,
    ReadDraftCancelledNotice draftCancelledNotice, ListActiveScopeUnits listUnits, DischargeClosures dischargeClosures, ListSuspensionClosures suspensionClosures,
    EmergencyReturnApplicationService emergencyReturns, TimeProvider clock) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var centroId = CenterId.From(activeScope.CenterId);
        var escalados = await service.ListEscalationsAsync(new ListEscalationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var indicaciones = await service.ListMedicalIndicationsAsync(new ListMedicalIndicationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var seguimientos = await service.ListMedicalFollowUpsAsync(new ListMedicalFollowUpsCommand(activeScope.ProfileScopeId, centroId), ct);
        var protocolos = await service.ListUrgentProtocolsAsync(new ListUrgentProtocolsCommand(activeScope.ProfileScopeId, centroId), ct);
        var avisos = await milestoneWarnings.ExecuteAsync(new ListMilestoneWarningsCommand(activeScope.ProfileScopeId, centroId), ct);
        var comunicaciones = await listFamilyCommunications.ExecuteAsync(new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, centroId), ct);
        var bajas = await dischargeClosures.ListAsync(activeScope.ProfileScopeId, centroId, ct);
        var suspensiones = await suspensionClosures.ExecuteAsync(activeScope.ProfileScopeId, centroId, clock.GetUtcNow(), ct);
        var vueltas = await emergencyReturns.ListNoticesAsync(activeScope.ProfileScopeId, centroId, ct);
        if (!escalados.Ok)
        {
            ModelState.AddModelError(string.Empty, escalados.Error!.Message);
        }
        var lista = indicaciones.Ok ? indicaciones.Value : null;
        return View(new MedicinaInicioViewModel(
            escalados.Ok ? escalados.Value!.Count : null, lista?.Count,
            lista?.Count(i => i.Indication.Status == MedicalIndicationStatus.PendienteLectura) ?? 0,
            lista?.Count(i => i.Indication.Status == MedicalIndicationStatus.NoRealizada) ?? 0,
            seguimientos.Ok ? seguimientos.Value!.Count : null,
            seguimientos.Ok ? seguimientos.Value!.Count(s => FollowUpDisplay.IsOverdue(s.DueDate, s.DueTime)) : 0,
            protocolos.Ok ? protocolos.Value!.Count : null, avisos.Ok ? avisos.Value : null,
            comunicaciones.Ok ? comunicaciones.Value!.Count(c => !FamilyCommunicationSchedule.IsPublished(c.ScheduledAt, c.PublishedEarlyAt, DateTimeOffset.UtcNow)) : null,
            bajas.Ok ? bajas.Value : null,
            protocolos.Ok ? DerivacionesSinCerrarModel.Overdue(protocolos.Value!, clock.GetUtcNow()) : null,
            suspensiones.Ok ? suspensiones.Value : null, vueltas.Ok ? vueltas.Value : null));
    }

    /// <summary>Comunicaciones familiares de los eventos del ámbito de Medicina (los que le escalaron o ella observó), con la hora a la que se
    /// publican (CJ, 2026-10-10). Puede corregir su texto hasta que se publiquen, igual que Enfermería.</summary>
    public async Task<IActionResult> Comunicaciones(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Comunicaciones)) });
        }

        var result = await listFamilyCommunications.ExecuteAsync(
            new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<PendingFamilyCommunicationSummary>());
        }

        return View(result.Value);
    }

    /// <summary>Corregir un comunicado a la familia hasta que se publique (CJ, 2026-10-10; script 0049).</summary>
    public async Task<IActionResult> CorregirComunicacion(Guid comunicadoId, CancellationToken ct)
    {
        var (item, failure) = await FindCommunicationAsync(comunicadoId, ct);
        if (failure is not null)
        {
            TempData["Error"] = FamilyCommunicationReadFailure.OnOpen(failure);
            return RedirectToAction(nameof(Comunicaciones));
        }
        if (item is null || !FamilyCommunicationSchedule.CanCorrect(item.ScheduledAt, item.PublishedEarlyAt, DateTimeOffset.UtcNow))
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

        var result = await listFamilyCommunications.ExecuteAsync(
            new ListPendingFamilyCommunicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        return result.Ok ? (result.Value!.FirstOrDefault(c => c.CommunicationId == communicationId), null) : (null, result.Error);
    }

    /// <summary>MED-02: bandeja de escalados (pendientes y en valoración médica), del más antiguo al más reciente.</summary>
    public async Task<IActionResult> Escalados(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Escalados)) });
        }

        var result = await service.ListEscalationsAsync(
            new ListEscalationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<EscalationSummary>());
        }

        return View(result.Value);
    }

    /// <summary>MED-03: detalle de un escalado. Si no existe, no es un escalado o no está en el ámbito, se
    /// vuelve a la bandeja sin distinguir el motivo.</summary>
    public async Task<IActionResult> Escalado(Guid eventoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Escalado), new { eventoId }) });
        }

        var detail = await FindEventAsync(eventoId, ct, TransferHistoryCookie.Read(Request));
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }

        var baseline = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId), ct);
        var links = await emergencyReturns.FindLinkedEventsAsync(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId, TransferHistoryCookie.Read(Request), ct);
        return View(new MedicinaEscaladoViewModel(detail, baseline.Ok ? baseline.Value : null, service.CorrectionWindow, !baseline.Ok, links));
    }

    /// <summary>MED-04 "iniciar valoración médica": registra profesional y hora en servidor. Si el evento
    /// cambió desde que se abrió el detalle, no se empieza y se vuelve al detalle ya recargado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EmpezarValoracion(Guid eventoId, int revision, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await service.StartMedicalAssessmentAsync(
            new StartMedicalAssessmentCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId, revision), ct);
        if (result.Ok)
        {
            return RedirectToAction(nameof(Valoracion), new { eventoId });
        }

        TempData["Error"] = result.Error!.Code == ApplicationFailureCode.Conflict && result.Error.Message != ApplicationResultRunner.ResidentSuspendedMessage
            ? ConcurrencyMessage
            : result.Error.Message;
        return RedirectToAction(nameof(Escalado), new { eventoId });
    }

    /// <summary>MED-05: formulario de valoración médica, solo sobre un evento cuya valoración médica ya se empezó.</summary>
    public async Task<IActionResult> Valoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (detail.Status != ClinicalEventStatus.EnValoracionMedica || detail.MedicalAssessmentBeforeReferral)
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new ValoracionMedicaViewModel(detail, ValoracionMedicaFormModel.From(detail)));
    }

    /// <summary>MED-05 "guardar borrador". Ante un conflicto no se sobrescribe el trabajo ajeno: se vuelve a
    /// mostrar lo escrito, con la revisión antigua, y se pide recargar. Con «indicar» (el botón «Guardar e indicar a Enfermería») guarda igual y salta al
    /// formulario de indicaciones, sin pasar por el detalle ni la conducta.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Valoracion([Bind(Prefix = "Form")] ValoracionMedicaFormModel form, bool indicar, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        if (!ModelState.IsValid)
        {
            return View(new ValoracionMedicaViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.SaveMedicalAssessmentAsync(new SaveMedicalAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision,
            form.HallazgosExploracion, form.Valoracion, form.Actuaciones,
            form.TemperaturaCelsius, form.TensionSistolica, form.TensionDiastolica, form.FrecuenciaCardiaca,
            form.FrecuenciaRespiratoria, form.SaturacionO2, form.SoporteRespiratorio, form.FlujoO2, form.Glucemia,
            form.OtraConstanteNombre, form.OtraConstanteValor, form.OtraConstanteUnidad), ct);
        if (result.Ok)
        {
            if (indicar)
            {
                TempData["MensajeValoracion"] = "Valoración médica guardada. Escribe ahora la indicación para Enfermería.";
                return RedirectToAction(nameof(Indicacion), new { eventoId = form.EventoId });
            }

            TempData["Mensaje"] = "Valoración médica guardada.";
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code == ApplicationFailureCode.Conflict
            ? FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo.")
            : "Revisa los datos: la valoración necesita al menos un dato, la PA con ambas cifras, el flujo de O₂ solo con oxigenoterapia y la otra constante con nombre y valor.");
        return View(new ValoracionMedicaViewModel(detail, form));
    }

    /// <summary>COR-01: corrección de la valoración médica por su autor, dentro de la ventana y cuando ya no se
    /// puede guardar de forma normal. El servidor vuelve a comprobarlo todo al guardar.</summary>
    public async Task<IActionResult> CorregirValoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (detail.Medical.Assessment is not { } assessment || AmendmentAction(detail) != AssessmentAmendmentAction.Corregir)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new CorreccionValoracionMedicaViewModel(detail, CorreccionValoracionMedicaFormModel.From(detail, assessment)));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirValoracion([Bind(Prefix = "Form")] CorreccionValoracionMedicaFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        if (AmendmentAction(detail) != AssessmentAmendmentAction.Corregir)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }
        if (!ModelState.IsValid)
        {
            return View(new CorreccionValoracionMedicaViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.CorrectMedicalAssessmentAsync(new CorrectMedicalAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Correcciones, form.Motivo,
            form.HallazgosExploracion, form.Valoracion, form.Actuaciones,
            form.TemperaturaCelsius, form.TensionSistolica, form.TensionDiastolica, form.FrecuenciaCardiaca,
            form.FrecuenciaRespiratoria, form.SaturacionO2, form.SoporteRespiratorio, form.FlujoO2, form.Glucemia,
            form.OtraConstanteNombre, form.OtraConstanteValor, form.OtraConstanteUnidad), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Valoración médica corregida.";
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, CorrectionConflictMessage),
            ApplicationFailureCode.AccessDenied => CorrectionUnavailableMessage,
            _ => "Revisa los datos: el motivo es obligatorio, la valoración necesita al menos un dato, la PA con ambas cifras, el flujo de O₂ solo con oxigenoterapia y la otra constante con nombre y valor.",
        });
        return View(new CorreccionValoracionMedicaViewModel(detail, form));
    }

    /// <summary>COR-02: rectificación añadida por el autor de la valoración médica, una vez pasada la ventana.</summary>
    public async Task<IActionResult> RectificarValoracion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (AmendmentAction(detail) != AssessmentAmendmentAction.Rectificar)
        {
            TempData["Error"] = CorrectionUnavailableMessage;
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        var form = new RectificacionFormModel
        {
            EventoId = eventoId, Rectificaciones = detail.Medical.Assessment!.Amendments!.Rectifications.Count,
        };
        return View("~/Views/Shared/RectificarValoracion.cshtml",
            new RectificacionViewModel(detail, "valoración médica", nameof(Escalado), form));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RectificarValoracion([Bind(Prefix = "Form")] RectificacionFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        var model = new RectificacionViewModel(detail, "valoración médica", nameof(Escalado), form);
        if (!ModelState.IsValid)
        {
            return View("~/Views/Shared/RectificarValoracion.cshtml", model);
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RectifyAssessmentAsync(new RectifyAssessmentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Rectificaciones, form.Texto, form.Motivo,
            SystemProfile.Medicina), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Rectificación añadida.";
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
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
            detail.Medical.Assessment?.Amendments, detail.Status == ClinicalEventStatus.EnValoracionMedica && !detail.MedicalAssessmentBeforeReferral,
            service.CorrectionWindow);

    /// <summary>MED-06 "conducta médica": las cuatro salidas, desde una valoración médica guardada, con
    /// indicaciones ya emitidas o al resolver un seguimiento médico. Están disponibles "registrar
    /// indicaciones", "cerrar" e "iniciar seguimiento médico" (este, solo si el evento aún no tuvo uno).</summary>
    public async Task<IActionResult> Conducta(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(detail);
    }

    private static bool CanDecide(PendingChangeDetail detail) =>
        detail.Medical.Assessment is not null
        && detail.Status is ClinicalEventStatus.EnValoracionMedica or ClinicalEventStatus.ConIndicacionPendiente
            or ClinicalEventStatus.EnSeguimientoMedico;

    /// <summary>Además de desde la conducta, se cierra desde el protocolo urgente activo de Medicina.</summary>
    private static bool CanClose(PendingChangeDetail detail) =>
        CanDecide(detail) || (detail.Medical.Assessment is not null && detail.Status == ClinicalEventStatus.ProtocoloUrgenteMedico);

    /// <summary>CJ, 4.2: con indicaciones sin leer o sin resolver no se cierra, salvo en protocolo urgente médico.</summary>
    private static bool HasUnfulfilledIndications(PendingChangeDetail detail) =>
        detail.Status != ClinicalEventStatus.ProtocoloUrgenteMedico
        && detail.Medical.Indications.Any(i => i.Status is MedicalIndicationStatus.PendienteLectura or MedicalIndicationStatus.Leida);

    /// <summary>MED-13: confirmar la activación del protocolo urgente, con una nota opcional.</summary>
    public async Task<IActionResult> ActivarProtocolo(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }
        if (detail.UrgentProtocol is not null)
        {
            // La conducta explica que este evento ya tuvo el suyo y ofrece registrar otro.
            return RedirectToAction(nameof(Conducta), new { eventoId });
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
            return EpisodeNotFoundOnSave(nameof(Escalados));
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
            ApplicationFailureCode.InvalidInput => "Revisa los datos: la nota es demasiado larga. Para activar el protocolo hace falta una valoración médica guardada.",
            _ => result.Error.Message,
        });
        return View(new ActivarProtocoloViewModel(detail, form));
    }

    /// <summary>MED-13: bandeja de protocolos urgentes activos de Medicina.</summary>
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

    /// <summary>MED-13: el protocolo urgente activo, con sus registros y los formularios para documentar
    /// actuaciones, evolución y contactos con servicios.</summary>
    public async Task<IActionResult> Protocolo(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Protocolos));
        }
        if (detail.Status != ClinicalEventStatus.ProtocoloUrgenteMedico || detail.UrgentProtocol is null)
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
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
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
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
        detail.Status == ClinicalEventStatus.ProtocoloUrgenteMedico && detail.UrgentProtocol is not null && detail.Referral is null;

    /// <summary>MED-14: derivar a Urgencias desde el protocolo urgente activo de Medicina. Misma pantalla que
    /// la de Enfermería (DER-01).</summary>
    public async Task<IActionResult> Derivar(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Protocolos));
        }
        if (!CanRefer(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new DerivarViewModel(
            detail, new DerivarFormModel { EventoId = detail.EventId, Revision = detail.Revision, OperacionId = Guid.NewGuid() }, null));
    }

    /// <summary>MED-14: vista previa obligatoria y firma, como en Enfermería.</summary>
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
        // Si no se puede leer el basal o la ficha de alergias, el informe lo dice (no los da por ausentes ni por válidos).
        var health = await healthBackground.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId, ct);
        var zoneUnread = UnreadCenterData.ZoneUnread(HttpContext);
        return (ReferralReportBuilder.Build(detail, baseline.Ok ? baseline.Value : null, identification.Value!, health.Ok ? health.Value : null,
            baselineUnread: !baseline.Ok, zoneUnread: zoneUnread), !baseline.Ok || !health.Ok || zoneUnread);
    }

    /// <summary>MED-16/DER-06: registrar un intento de llamada al contacto familiar tras firmar el informe.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IntentoLlamada([Bind(Prefix = "Call")] IntentoLlamadaFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Protocolos));
        }
        if (detail.Status != ClinicalEventStatus.ProtocoloUrgenteMedico || detail.Referral is null)
        {
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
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
            : RedirectToAction(nameof(Escalado), new { eventoId });
    }


    /// <summary>Un solo seguimiento médico por evento: se inicia desde la conducta si todavía no lo tuvo; si lo tuvo antes de derivar a Urgencias, se retoma.</summary>
    private static bool CanStartFollowUp(PendingChangeDetail detail) =>
        CanDecide(detail) && (detail.Medical.FollowUp is null || (detail.Referral is not null && detail.Status != ClinicalEventStatus.EnSeguimientoMedico));

    /// <summary>MED-10: formulario para iniciar el seguimiento médico desde la conducta.</summary>
    public async Task<IActionResult> IniciarSeguimiento(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (!CanStartFollowUp(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new IniciarSeguimientoMedicoViewModel(
            detail, new IniciarSeguimientoMedicoFormModel { EventoId = detail.EventId, Revision = detail.Revision }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> IniciarSeguimiento([Bind(Prefix = "Form")] IniciarSeguimientoMedicoFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        if (!ModelState.IsValid)
        {
            return View(new IniciarSeguimientoMedicoViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.StartMedicalFollowUpAsync(new StartMedicalFollowUpCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision,
            form.FechaPrevista, form.Criterio, form.Objetivo, form.HoraPrevista), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Seguimiento médico iniciado.";
            return RedirectToAction(nameof(Seguimiento), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: escribe el objetivo e indica una fecha prevista o un criterio de revisión. Hace falta una valoración médica guardada, y cada evento admite un solo seguimiento médico.",
            _ => result.Error.Message,
        });
        return View(new IniciarSeguimientoMedicoViewModel(detail, form));
    }

    /// <summary>MED-11: bandeja compartida de seguimientos médicos abiertos, vencidos incluidos.</summary>
    public async Task<IActionResult> Seguimientos(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Seguimientos)) });
        }

        var result = await service.ListMedicalFollowUpsAsync(
            new ListMedicalFollowUpsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<MedicalFollowUpSummary>());
        }

        return View(result.Value);
    }

    /// <summary>MED-11/MED-12: el seguimiento médico abierto de un evento, con sus acciones y los formularios
    /// para registrar una revisión, reprogramar y, al terminar el turno, transferir o conservar.</summary>
    public async Task<IActionResult> Seguimiento(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Seguimientos));
        }
        if (detail.Status != ClinicalEventStatus.EnSeguimientoMedico || detail.Medical.FollowUp is null)
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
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
            return EpisodeNotFoundOnSave(nameof(Seguimientos));
        }
        if (detail.Medical.FollowUp is null)
        {
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }
        if (!ModelState.IsValid)
        {
            return View(new SeguimientoViewModel(detail, form, await TransferTeamsAsync(detail.EventId, ct)));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RecordMedicalFollowUpActionAsync(new RecordMedicalFollowUpActionCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.Tipo,
            form.Texto, form.FechaPrevista, form.Criterio, form.EquipoEntranteId, form.TransferenciaId, form.HoraPrevista), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = form.Tipo switch
            {
                FollowUpActionType.Reprogramacion => "Seguimiento reprogramado.",
                FollowUpActionType.Transferencia => "Transferencia registrada. El equipo entrante puede confirmar la recepción.",
                FollowUpActionType.Conservacion => "Queda registrado que conservas el seguimiento para tu próxima revisión.",
                FollowUpActionType.Recepcion => "Recepción confirmada.",
                _ => "Revisión registrada.",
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
                FollowUpActionType.Conservacion => "La nota es demasiado larga.",
                _ => "Escribe la revisión antes de registrarla.",
            },
            _ => result.Error.Message,
        });
        return View(new SeguimientoViewModel(detail, form, await TransferTeamsAsync(detail.EventId, ct)));
    }

    /// <summary>MED-07: formulario de una indicación a Enfermería.</summary>
    public async Task<IActionResult> Indicacion(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (!CanDecide(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new IndicacionViewModel(detail, new IndicacionFormModel { EventoId = detail.EventId, Revision = detail.Revision }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Indicacion([Bind(Prefix = "Form")] IndicacionFormModel form, bool otra, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        if (!ModelState.IsValid)
        {
            return View(new IndicacionViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var result = await service.RegisterMedicalIndicationAsync(new RegisterMedicalIndicationCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision,
            form.Texto, form.FechaPrevista, form.Criterio, form.InformacionAdicional, form.HoraPrevista), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = detail.Status == ClinicalEventStatus.EnSeguimientoMedico
                ? "Indicación registrada y seguimiento médico terminado. Enfermería de la unidad la verá en su bandeja de indicaciones."
                : "Indicación registrada. Enfermería de la unidad la verá en su bandeja de indicaciones.";
            return otra
                ? RedirectToAction(nameof(Indicacion), new { eventoId = form.EventoId })
                : RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: escribe la indicación e indica una fecha prevista o un criterio. Hace falta una valoración médica guardada.",
            _ => result.Error.Message,
        });
        return View(new IndicacionViewModel(detail, form));
    }

    /// <summary>MED-15 a MED-17: resumen de la valoración médica, indicaciones aún pendientes y decisión de
    /// comunicación familiar antes de cerrar. Mismos modelos que el cierre de Enfermería.</summary>
    public async Task<IActionResult> Cerrar(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Escalados));
        }
        if (!CanClose(detail))
        {
            return RedirectToAction(nameof(Escalado), new { eventoId });
        }

        return View(new CerrarViewModel(detail, CerrarFormModel.For(detail)));
    }

    /// <summary>Cierre médico idempotente por OperacionId, sin segundo cierre de Enfermería. Las indicaciones
    /// pendientes siguen en la bandeja de Enfermería, salvo si se derivó a Urgencias.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Cerrar([Bind(Prefix = "Form")] CerrarFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave(nameof(Escalados));
        }
        if (!ModelState.IsValid)
        {
            return View(new CerrarViewModel(detail, form));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var preparar = form.Comunicacion == FamilyCommunicationDecision.Preparar;
        var result = await service.CloseMedicalEventAsync(new CloseMedicalEventCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.EventoId, form.Revision, form.OperacionId,
            form.Comunicacion, preparar ? form.TipoComunicacion : null, preparar ? form.TextoComunicacion : null), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = preparar
                ? "Evento cerrado. Enfermería no tiene que cerrarlo. La comunicación familiar queda programada para su publicación."
                : "Evento cerrado. Enfermería no tiene que cerrarlo.";
            return RedirectToAction(nameof(Escalado), new { eventoId = form.EventoId });
        }

        ModelState.AddModelError(string.Empty, result.Error!.Code switch
        {
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(result.Error, ConcurrencyMessage + " Lo que has escrito sigue aquí para que puedas copiarlo."),
            ApplicationFailureCode.InvalidInput when HasUnfulfilledIndications(detail) =>
                "No se puede cerrar el evento mientras queden indicaciones sin cumplir: Enfermería tiene que leerlas y registrar si se realizaron.",
            ApplicationFailureCode.InvalidInput when detail.Referral is not null => ReferralDisplay.CloseMessage,
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: decide si se comunica a la familia y, si preparas la comunicación, elige el tipo y escribe el texto. Para cerrar hace falta una valoración médica guardada.",
            _ => result.Error.Message,
        });
        return View(new CerrarViewModel(detail, form));
    }

    /// <summary>MED-08/MED-09: indicaciones emitidas con su lectura, realización e incidencias.</summary>
    public async Task<IActionResult> Indicaciones(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Indicaciones)) });
        }

        var result = await service.ListMedicalIndicationsAsync(
            new ListMedicalIndicationsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<MedicalIndicationListItem>());
        }

        return View(result.Value);
    }

    /// <summary>MED-19: residentes del ámbito de Medicina, con el mismo criterio que la lista de Enfermería.</summary>
    public async Task<IActionResult> Residentes(ResidentListFilter filtro, CancellationToken ct)
    {
        // ENF-17/MED-19: un valor del filtro mal formado en la URL se ignora (queda sin filtrar), no se muestra como error.
        ModelState.Clear();
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Request.Path + Request.QueryString });
        }

        var result = await service.ListScopeResidentsAsync(
            new ListScopeResidentsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), SystemProfile.Medicina), ct);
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

    /// <summary>MED-20: ficha del residente con su basal vigente, "registrar evento" y, si el ámbito tiene permiso de
    /// basal (historia 8, MED-21), el acceso al módulo común del basal para crearlo o reevaluarlo.</summary>
    public async Task<IActionResult> Residente(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var (scope, resident) = resolved.Value;
        var centroId = CenterId.From(scope.CenterId);
        var baselineResult = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(scope.ProfileScopeId, centroId, resident.ResidentId), ct);
        var canManage = await baselineService.CanManageBaselineAsync(scope.ProfileScopeId, centroId, resident.ResidentId, resident.TieneBasalVigente, ct);
        var openEvents = await service.ListOpenEventsAsync(
            new ListOpenEventsCommand(scope.ProfileScopeId, centroId, resident.ResidentId, SystemProfile.Medicina), ct);
        var contact = await findEmergencyContact.ExecuteAsync(
            new FindScopeResidentCommand(scope.ProfileScopeId, centroId, resident.ResidentId, SystemProfile.Medicina), ct);
        var health = await healthBackground.ReadAsync(scope.ProfileScopeId, centroId, resident.ResidentId, ct);
        var draftNotice = await draftCancelledNotice.ExecuteAsync(
            new ReadDraftCancelledNoticeCommand(scope.ProfileScopeId, centroId, resident.ResidentId), ct);
        return View(new EnfermeriaResidentDetailViewModel(
            resident, baselineResult.Ok ? baselineResult.Value : null, canManage.Ok ? canManage.Value : null, openEvents.Ok ? openEvents.Value : null,
            contact.Ok ? contact.Value : null, HealthBackground: health.Ok ? health.Value : null,
            DraftCancelled: draftNotice.Value, BaselineUnread: !baselineResult.Ok, DraftNoticeUnread: !draftNotice.Ok));
    }

    /// <summary>MED-22 (historia 9): eventos cerrados del residente que ve Medicina (escalados y propios), con el
    /// basal y la ubicación de su fecha (HIS-03), y las versiones firmadas del basal. Vista común con Enfermería.</summary>
    public async Task<IActionResult> Historial(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var (scope, resident) = resolved.Value;
        var centroId = CenterId.From(scope.CenterId);
        var events = await service.ListClosedEventsAsync(
            new ListClosedEventsCommand(scope.ProfileScopeId, centroId, resident.ResidentId, SystemProfile.Medicina, TransferHistoryCookie.Read(Request)), ct);
        var baselines = await service.ReadBaselineHistoryAsync(
            new ReadBaselineHistoryCommand(scope.ProfileScopeId, centroId, resident.ResidentId), ct);
        var previousUnit = await transferHistory.CountAsync(
            new CountTransferHistoryCommand(scope.ProfileScopeId, centroId, resident.ResidentId, SystemProfile.Medicina), ct);
        return View("~/Views/Shared/Historial.cshtml",
            ResidentHistoryViewModel.From(resident, events, baselines, nameof(Escalado), previousUnit));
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
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.Motivo, SystemProfile.Medicina, form.Finalidad), ct);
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


    /// <summary>MED-22 (historia 9): una versión firmada del basal, vigente o histórica, con sus nueve áreas y el Barthel
    /// por ítems. Vista común con Enfermería.</summary>
    public async Task<IActionResult> VersionBasal(Guid residenteId, int version, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var (scope, resident) = resolved.Value;
        var result = await service.ReadBaselineVersionAsync(
            new ReadBaselineVersionCommand(scope.ProfileScopeId, CenterId.From(scope.CenterId), resident.ResidentId, version), ct);
        if (!result.Ok || result.Value is null)
        {
            return RedirectToAction(nameof(Historial), new { residenteId });
        }
        return View("~/Views/Shared/VersionBasal.cshtml", new BaselineVersionViewModel(resident, result.Value));
    }

    /// <summary>MED-03/MED-24 (HIS-02): línea temporal completa del residente, bajo demanda y en solo lectura,
    /// dentro del ámbito; de los eventos, solo los que ve Medicina. Vista común con Enfermería.</summary>
    public async Task<IActionResult> LineaTemporal(Guid residenteId, DateOnly? semana, bool todo, CancellationToken ct)
    {
        var resolved = await ResolveScopeResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var (scope, resident) = resolved.Value;
        var timeline = await service.ReadResidentTimelineAsync(new ReadResidentTimelineCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), resident.ResidentId, SystemProfile.Medicina, TransferHistoryCookie.Read(Request)), ct);
        var previousUnit = await transferHistory.CountAsync(
            new CountTransferHistoryCommand(scope.ProfileScopeId, CenterId.From(scope.CenterId), resident.ResidentId, SystemProfile.Medicina), ct);
        return View("~/Views/Shared/LineaTemporal.cshtml",
            new ResidentTimelineViewModel(resident, timeline.Ok ? timeline.Value : null, nameof(Escalado), previousUnit.Ok ? previousUnit.Value : 0, !previousUnit.Ok, semana, todo));
    }

    /// <summary>MED-18: evento propio de Medicina. Al guardar nace ya en valoración médica, iniciada por quien
    /// lo registra, y se continúa en el formulario de valoración.</summary>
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
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), SystemProfile.Medicina, form.OperacionId, ct);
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
            form.Observacion, form.Clasificacion, form.DatosClinicosPertinentes, form.OperacionId, SystemProfile.Medicina, form.EpisodioAnteriorId);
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
                    resolved.Value.Scope.ProfileScopeId, CenterId.From(resolved.Value.Scope.CenterId), SystemProfile.Medicina, form.OperacionId, ct);
                if (saved is { Ok: true, Value: true })
                {
                    TempData["Mensaje"] = RegistrarEventoFormModel.AvisoSinResidente(saved).Texto;
                    return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
                }
            }

            TempData["Error"] = result.Error!.Message;
            return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
        }

        TempData["Mensaje"] = "Evento registrado. Completa tu valoración médica.";
        return RedirectToAction(nameof(Valoracion), new { eventoId = result.Value!.EventId });
    }

    private const string ConcurrencyMessage =
        "Este evento ha cambiado desde que lo abriste (otro profesional, u otra pestaña o pulsación tuya). Recarga para ver la versión actual antes de continuar.";

    private const string CorrectionUnavailableMessage =
        "No puedes corregir ni rectificar esta valoración: solo lo hace quien la guardó por última vez, cuando ya no se puede seguir editando. Dentro del plazo se corrige; después, se añade una rectificación.";

    private const string CorrectionConflictMessage =
        "La valoración ha cambiado desde que abriste el formulario (otra pestaña o pulsación tuya). Lo que has escrito sigue aquí: vuelve al detalle para ver la versión actual.";

    private async Task<EpisodioDeOrigenModel> OriginEventAsync(Guid? eventoId, Guid residenteId, CancellationToken ct) =>
        EpisodioDeOrigenModel.From(eventoId, eventoId is { } id ? await FindEventAsync(id, ct) : null, residenteId);

    private async Task<PendingChangeDetail?> FindEventAsync(Guid eventoId, CancellationToken ct, Guid? transferDeclarationId = null)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty)
        {
            return null;
        }
        var result = await service.FindEscalationDetailAsync(
            new FindEscalationDetailCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), eventoId, transferDeclarationId), ct);
        return result.Ok ? result.Value : null;
    }

    /// <summary>Una acción de guardar sobre un episodio que ya no se encuentra entre los del profesional (traslado, baja o lectura fallida): volver a la
    /// lista sin decir nada haría creer que se guardó, y lo escrito en la pantalla se pierde.</summary>
    private IActionResult EpisodeNotFoundOnSave(string list = nameof(Index))
    {
        TempData["Error"] = "No se ha guardado: no se ha podido comprobar que el episodio siga entre los tuyos. Puede haberse dado de baja el residente o haber cambiado de unidad.";
        return RedirectToAction(list);
    }

    /// <summary>Compartido por Residente y RegistrarEvento: confirma que el residente está en el ámbito de
    /// Medicina (MED-19, mismo criterio que la lista), sin distinguir "no está en el ámbito" de "no existe".</summary>
    private async Task<(ActiveProfileScopeCookieValue Scope, ScopeResidentSummary Resident)?> ResolveScopeResidentAsync(
        Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || residenteId == Guid.Empty)
        {
            return null;
        }
        var findResult = await service.FindScopeResidentAsync(new FindScopeResidentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), SystemProfile.Medicina), ct);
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
