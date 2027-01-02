using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149; docs/tareas/alta-prioridad/pendientes-vuelta-de-urgencias.md). Pantallas comunes a Enfermería y Medicina, que
/// se abren desde el detalle del episodio y vuelven a él. Traduce a EmergencyReturnApplicationService; quién puede y qué admite el episodio no se decide aquí.
/// </summary>
public sealed class VueltaUrgenciasController(
    EmergencyReturnApplicationService returns, EnfermeriaApplicationService nursing, MedicinaApplicationService medicine) : Controller
{
    private const string ChangedMessage =
        "Este evento ha cambiado desde que lo abriste (otro profesional, u otra pestaña o pulsación tuya). Vuelve al detalle para ver cómo está ahora. "
        + "Lo que has escrito sigue aquí para que puedas copiarlo.";

    private const string NotAvailableMessage = "Eso ya no se puede hacer: el episodio ha cambiado. Aquí lo tienes como está ahora.";

    [HttpGet]
    public Task<IActionResult> Registrar(Guid eventoId, CancellationToken ct) => OpenAsync(eventoId, e => e.CanRegisterReturn, e => new VueltaFormModel
    {
        // Sin la zona del centro no se precarga «ahora»: sería la hora de la península.
        EventoId = e.EventId, Revision = e.Revision, LlegadaEn = UnreadCenterData.ZoneUnread(HttpContext) ? null : CenterTime.Now,
    }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Registrar([Bind(Prefix = "Form")] VueltaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.RegisterAsync(target, form.ToInput(), form.Valoracion.ToInput(), ct),
        "Vuelta de Urgencias registrada. El episodio sigue abierto.", ct, writesTime: true);

    [HttpGet]
    public Task<IActionResult> Corregir(Guid eventoId, Guid registroId, CancellationToken ct) => OpenAsync(
        eventoId, e => IsOpen(e) && Return(e, registroId) is not null, e => VueltaFormModel.From(e, registroId, Return(e, registroId)!), ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Corregir([Bind(Prefix = "Form")] VueltaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.CorrectAsync(target, form.RegistroId ?? Guid.Empty, form.ToInput(), ct),
        "Vuelta de Urgencias corregida. Lo anterior se sigue viendo como «Sustituida».", ct, writesTime: true);

    /// <summary>Una valoración nueva o, con registroId, la corrección de la propia.</summary>
    [HttpGet]
    public Task<IActionResult> Valorar(Guid eventoId, Guid? registroId, CancellationToken ct) => OpenAsync(
        eventoId, e => IsOpen(e) && (registroId is { } id ? OwnAssessment(e, id) is not null : e.ReturnedFromEmergency), e =>
        {
            var own = registroId is { } id ? OwnAssessment(e, id) : null;
            return new ValoracionVueltaFormModel
            {
                EventoId = e.EventId, Revision = e.Revision, RegistroId = registroId,
                Valoracion = new ValoracionVueltaCampos { EstadoHabitual = own?.UsualState, Cambios = own?.Changes, Vigilancia = own?.Watch },
            };
        }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Valorar([Bind(Prefix = "Form")] ValoracionVueltaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => form.RegistroId is { } id
            ? returns.CorrectAssessmentAsync(target, id, form.Valoracion.ToInput(), ct)
            : returns.AddAssessmentAsync(target, form.Valoracion.ToInput(), ct),
        form.RegistroId is null ? "Valoración de la vuelta guardada." : "Valoración de la vuelta corregida. Lo anterior se sigue viendo como «Sustituida».", ct);

    [HttpGet]
    public Task<IActionResult> Pendiente(Guid eventoId, CancellationToken ct) => OpenAsync(
        eventoId, e => IsOpen(e) && e.ReturnedFromEmergency, e => new PendienteVueltaFormModel { EventoId = e.EventId, Revision = e.Revision }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Pendiente([Bind(Prefix = "Form")] PendienteVueltaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.AddPendingAsync(target, form.QueFalta, form.Responsable, form.FechaPrevista, form.HoraPrevista, ct), "Pendiente anotado.", ct);

    [HttpGet]
    public Task<IActionResult> Resolver(Guid eventoId, Guid pendienteId, CancellationToken ct) => OpenAsync(
        eventoId, e => IsOpen(e) && e.EmergencyReturn.OpenPendings.Any(p => p.Id == pendienteId),
        e => new ResolverPendienteFormModel { EventoId = e.EventId, Revision = e.Revision, PendienteId = pendienteId }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Resolver([Bind(Prefix = "Form")] ResolverPendienteFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.ResolvePendingAsync(target, form.PendienteId, form.Resultado, form.Nota, ct), "Pendiente resuelto.", ct);

    /// <summary>La confirmación antes de anular. Con el episodio cerrado o si ya se anuló por otro motivo, solo por residente equivocado.</summary>
    [HttpGet]
    public Task<IActionResult> Anular(Guid eventoId, ReturnNoteKind clase, Guid registroId, CancellationToken ct) => OpenAsync(
        eventoId, e => CanVoid(e, clase, registroId), e => new AnularVueltaFormModel
        {
            EventoId = e.EventId, Revision = e.Revision, Clase = clase, RegistroId = registroId,
            AnularResto = clase == ReturnNoteKind.Vuelta && e.EmergencyReturn.VoidReason(clase, registroId) is null,
        }, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> Anular([Bind(Prefix = "Form")] AnularVueltaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => form.Clase switch
        {
            ReturnNoteKind.Vuelta => returns.VoidAsync(target, form.RegistroId, form.Motivo, form.AnularResto, ct),
            ReturnNoteKind.Valoracion => returns.VoidAssessmentAsync(target, form.RegistroId, form.Motivo, ct),
            _ => returns.VoidPendingAsync(target, form.RegistroId, form.Motivo, ct),
        }, $"{EmergencyReturnDisplay.Label(form.Clase)}: se ha anulado.", ct);

    /// <summary>Dar por hecha en el hospital una indicación de Medicina de antes de derivar. Se abre desde «Indicaciones» de Enfermería.</summary>
    [HttpGet]
    public Task<IActionResult> RealizadaEnHospital(Guid eventoId, Guid indicacionId, CancellationToken ct) => OpenAsync(
        eventoId, e => e.Medical.Indications.Any(i => i.Id == indicacionId && i.CanMarkDoneInHospital),
        e => new RealizadaEnHospitalFormModel { EventoId = e.EventId, Revision = e.Revision, IndicacionId = indicacionId }, ct, SystemProfile.Enfermeria);

    /// <summary>Con «Falta el resultado», al guardar sigue en «Anotar un pendiente»: que se hiciera no es que se tenga el resultado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> RealizadaEnHospital([Bind(Prefix = "Form")] RealizadaEnHospitalFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.MarkDoneInHospitalAsync(target, form.IndicacionId, form.Fuente, form.FechaPrueba, ct),
        form.FaltaResultado
            ? "Indicación marcada como realizada en el hospital. Anota ahora el pendiente para conseguir el resultado."
            : "Indicación marcada como realizada en el hospital.",
        ct, writesTime: form.FechaPrueba is not null, next: form.FaltaResultado ? nameof(Pendiente) : null);

    /// <summary>Quitar esa marca. También con el episodio cerrado, que no se reabre.</summary>
    [HttpGet]
    public Task<IActionResult> AnularRealizada(Guid eventoId, Guid indicacionId, CancellationToken ct) => OpenAsync(
        eventoId, e => e.Medical.Indications.Any(i => i.Id == indicacionId && i.Hospital is { Void: null }),
        e => new AnularRealizadaFormModel { EventoId = e.EventId, Revision = e.Revision, IndicacionId = indicacionId }, ct, SystemProfile.Enfermeria);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AnularRealizada([Bind(Prefix = "Form")] AnularRealizadaFormModel form, CancellationToken ct) => SaveAsync(
        form, target => returns.VoidHospitalMarkAsync(target, form.IndicacionId, ct), "Marca «Realizada en el hospital» anulada.", ct);

    /// <summary>La llamada a la familia fuera del protocolo urgente (CJ, 2026-12-30, 2.3): la anotan los dos perfiles. En el protocolo está su propio formulario.</summary>
    [HttpGet]
    public async Task<IActionResult> Llamada(Guid eventoId, CancellationToken ct)
    {
        if (await LoadAsync(eventoId, ct) is not { } loaded)
        {
            return RedirectToAction("Index", "Home");
        }
        if (loaded.Event.UrgentProtocol is { } protocol && protocol.Profile == loaded.Scope.Profile
            && loaded.Event.Status is ClinicalEventStatus.ProtocoloUrgente or ClinicalEventStatus.ProtocoloUrgenteMedico)
        {
            return RedirectToAction("Protocolo", Controller(loaded.Scope.Profile), new { eventoId });
        }
        return loaded.Event.CanRecordCallOutsideProtocol
            ? View(new LlamadaFamiliaModel(loaded.Event, loaded.Scope.Profile, new IntentoLlamadaFormModel { EventoId = eventoId, Revision = loaded.Event.Revision }))
            : NotAvailable(loaded.Scope.Profile, eventoId);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Llamada([Bind(Prefix = "Call")] IntentoLlamadaFormModel form, CancellationToken ct)
    {
        if (await LoadAsync(form.EventoId, ct) is not { } loaded)
        {
            return NotSaved();
        }

        if (UnreadCenterData.ZoneUnread(HttpContext))
        {
            ModelState.AddModelError(string.Empty, UnreadCenterData.TimeNotSaved);
        }
        if (ModelState.IsValid)
        {
            var command = new RecordFamilyCallAttemptCommand(loaded.Scope.ProfileScopeId, CenterId.From(loaded.Scope.CenterId), form.EventoId, form.Revision,
                form.Contacto, form.LlamadoEnOffset, form.Resultado, form.Nota);
            var result = loaded.Scope.Profile == SystemProfile.Medicina
                ? await medicine.RecordFamilyCallAttemptAsync(command, ct)
                : await nursing.RecordFamilyCallAttemptAsync(command, ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Intento de llamada registrado.";
                return BackToEvent(loaded.Scope.Profile, form.EventoId);
            }

            ModelState.AddModelError(string.Empty,
                result.Error!.Code == ApplicationFailureCode.InvalidInput ? ReferralDisplay.CallInvalidMessage : Explain(result.Error));
        }
        return View(new LlamadaFamiliaModel(loaded.Event, loaded.Scope.Profile, form));
    }

    private async Task<IActionResult> OpenAsync<TForm>(
        Guid eventoId, Func<PendingChangeDetail, bool> available, Func<PendingChangeDetail, TForm> form, CancellationToken ct, SystemProfile? only = null)
    {
        if (await LoadAsync(eventoId, ct) is not { } loaded)
        {
            return RedirectToAction("Index", "Home");
        }
        return (only is null || only == loaded.Scope.Profile) && available(loaded.Event)
            ? View(new VueltaPageModel<TForm>(loaded.Event, loaded.Scope.Profile, form(loaded.Event)))
            : NotAvailable(loaded.Scope.Profile, eventoId);
    }

    /// <summary>Guarda y vuelve al detalle o, con next, sigue en esa pantalla del mismo episodio. Si no se ha podido, enseña otra vez la pantalla con lo escrito y el motivo.</summary>
    private async Task<IActionResult> SaveAsync<TForm>(
        TForm form, Func<EmergencyReturnTarget, Task<ApplicationResult<int>>> write, string saved, CancellationToken ct, bool writesTime = false,
        string? next = null)
        where TForm : VueltaFormBase
    {
        if (await LoadAsync(form.EventoId, ct) is not { } loaded)
        {
            return NotSaved();
        }

        if (writesTime && UnreadCenterData.ZoneUnread(HttpContext))
        {
            ModelState.AddModelError(string.Empty, UnreadCenterData.TimeNotSaved);
        }
        if (ModelState.IsValid)
        {
            var result = await write(new EmergencyReturnTarget(loaded.Scope.ProfileScopeId, CenterId.From(loaded.Scope.CenterId), form.EventoId, form.Revision));
            if (result.Ok)
            {
                TempData["Mensaje"] = saved;
                return next is null ? BackToEvent(loaded.Scope.Profile, form.EventoId) : RedirectToAction(next, new { form.EventoId });
            }
            ModelState.AddModelError(string.Empty, Explain(result.Error!));
        }
        return View(new VueltaPageModel<TForm>(loaded.Event, loaded.Scope.Profile, form));
    }

    private static string Explain(ApplicationFailure error) =>
        error.Code == ApplicationFailureCode.Conflict ? FormConflictDisplay.Message(error, ChangedMessage) : error.Message;

    private async Task<(ActiveProfileScopeCookieValue Scope, PendingChangeDetail Event)?> LoadAsync(Guid eventoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || eventoId == Guid.Empty || activeScope.Profile is not (SystemProfile.Enfermeria or SystemProfile.Medicina))
        {
            return null;
        }

        var centerId = CenterId.From(activeScope.CenterId);
        var result = activeScope.Profile == SystemProfile.Medicina
            ? await medicine.FindEscalationDetailAsync(new FindEscalationDetailCommand(activeScope.ProfileScopeId, centerId, eventoId), ct)
            : await nursing.FindPendingChangeDetailAsync(new FindPendingChangeDetailCommand(activeScope.ProfileScopeId, centerId, eventoId), ct);
        return result.Ok && result.Value is { } detail ? (activeScope, detail) : null;
    }

    private static bool IsOpen(PendingChangeDetail evento) => evento.Status != ClinicalEventStatus.Cerrado && !evento.ResidentSuspended;

    private static EmergencyReturn? Return(PendingChangeDetail evento, Guid registroId) =>
        evento.EmergencyReturn.Returns.SingleOrDefault(r => r.RecordId == registroId)?.Current?.Content;

    private static ReturnAssessment? OwnAssessment(PendingChangeDetail evento, Guid registroId) =>
        evento.EmergencyReturn.Assessments.SingleOrDefault(a => a.RecordId == registroId && a.AuthoredByCurrentAccount)?.Current?.Content;

    private static bool CanVoid(PendingChangeDetail evento, ReturnNoteKind clase, Guid registroId) => clase switch
    {
        ReturnNoteKind.Vuelta => evento.EmergencyReturn.Returns.Any(r => r.RecordId == registroId && !r.WrongResident),
        ReturnNoteKind.Valoracion => evento.EmergencyReturn.Assessments.Any(a => a.RecordId == registroId && !a.WrongResident),
        _ => evento.EmergencyReturn.Pendings.Any(p => p.Id == registroId && !p.WrongResident),
    };

    private static string Controller(SystemProfile profile) => profile == SystemProfile.Medicina ? "Medicina" : "Enfermeria";

    private IActionResult BackToEvent(SystemProfile profile, Guid eventoId) =>
        RedirectToAction(profile == SystemProfile.Medicina ? "Escalado" : "DetalleCambio", Controller(profile), new { eventoId });

    private IActionResult NotAvailable(SystemProfile profile, Guid eventoId)
    {
        TempData["Error"] = NotAvailableMessage;
        return BackToEvent(profile, eventoId);
    }

    /// <summary>Se pulsó «Guardar» y el episodio ya no se encuentra (traslado, baja o lectura fallida): irse sin decir nada haría creer que se guardó. Si lo que ha
    /// fallado es una lectura, lo dice el aviso general.</summary>
    private IActionResult NotSaved()
    {
        if (!UnreadRedirectNoticeFilter.ReadFailed(HttpContext))
        {
            TempData["ErrorInicio"] =
                "No se ha guardado: no se ha podido comprobar que el episodio siga entre los tuyos. Puede haberse dado de baja el residente o haber cambiado de unidad.";
        }
        return RedirectToAction("Index", "Home");
    }
}
