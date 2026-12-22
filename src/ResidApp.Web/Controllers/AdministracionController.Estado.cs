using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Residents;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Baja y reactivación del residente y suspensión por ingreso hospitalario prolongado (script 0041; CJ, 2026-10-07).</summary>
public sealed partial class AdministracionController
{
    public async Task<IActionResult> Bajas(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Bajas)) });
        }

        var result = await statuses.ListDischargedAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, ReadFailure(result.Error!, "No se han podido cargar los residentes dados de baja. Vuelve a intentarlo."));
        }

        return View(new DischargedResidentsViewModel(result.Value ?? [], CenterTime.Today, await OffersRectificationAsync(activeScope, ct)));
    }

    public async Task<IActionResult> DarDeBaja(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(DarDeBaja), new { residenteId }) });
        }

        var found = await FindActiveResidentAsync(activeScope, residenteId, ct);
        return found is null
            ? RedirectToAction(nameof(Residentes))
            : View(new DischargeResidentViewModel(
                found, new DischargeResidentFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() }, await AppointmentLoadAsync(activeScope, residenteId, ct)));
    }

    /// <summary>Lo que la baja cancelaría y cerraría (citas futuras, solicitudes abiertas y citas externas). Null si no se puede leer: la
    /// pantalla lo dice y no deja confirmar, porque lo cancelado no se restaura.</summary>
    private async Task<ResidentAppointmentLoad?> AppointmentLoadAsync(ActiveProfileScopeCookieValue activeScope, Guid residenteId, CancellationToken ct)
    {
        var load = await statuses.PreviewDischargeAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        return load.Ok ? load.Value : null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> DarDeBaja([Bind(Prefix = "Form")] DischargeResidentFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var found = await FindActiveResidentAsync(activeScope, form.ResidenteId, ct);
        if (found is null)
        {
            // Un reenvío ya hecho: el residente ya no está activo y la lista de bajas lo enseña.
            return RedirectToAction(nameof(Bajas));
        }

        if (ModelState.IsValid)
        {
            var result = await statuses.DischargeAsync(new DischargeResidentCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.OperacionId,
                form.Motivo, form.MotivoTexto), ct);
            if (result.Ok)
            {
                var outcome = result.Value!;
                TempData["Mensaje"] = $"{found.DisplayName} se ha dado de baja. Sus datos se conservan {ResidentDischarge.RetentionYears} años."
                    + (outcome.EventsClosed > 0 ? $" Se {(outcome.EventsClosed == 1 ? "cerró 1 episodio abierto" : $"cerraron {outcome.EventsClosed} episodios abiertos")} por fallecimiento." : string.Empty)
                    + (outcome.AppointmentsCancelled > 0 ? $" Se {(outcome.AppointmentsCancelled == 1 ? "canceló 1 cita futura" : $"cancelaron {outcome.AppointmentsCancelled} citas futuras")}." : string.Empty)
                    + (outcome.AppointmentRequestsClosed > 0 ? $" Se {(outcome.AppointmentRequestsClosed == 1 ? "cerró 1 solicitud de cita abierta" : $"cerraron {outcome.AppointmentRequestsClosed} solicitudes de cita abiertas")}." : string.Empty)
                    + (outcome.ExternalAppointmentsCancelled > 0 ? $" Se {(outcome.ExternalAppointmentsCancelled == 1 ? "canceló 1 cita externa" : $"cancelaron {outcome.ExternalAppointmentsCancelled} citas externas")}." : string.Empty)
                    + (outcome.AppointmentsCancelled + outcome.AppointmentRequestsClosed + outcome.ExternalAppointmentsCancelled > 0 ? " La familia no recibe aviso: avísala tú." : string.Empty);
                return RedirectToAction(nameof(Bajas));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                _ when result.Error.Message == ApplicationResultRunner.DischargeOpenEventsMessage => result.Error.Message,
                ApplicationFailureCode.InvalidInput => "Si el motivo es «Otro motivo», escribe cuál (hasta 500 caracteres).",
                ApplicationFailureCode.Conflict => "El estado del residente ha cambiado mientras preparabas la baja. Revisa su ficha.",
                _ => result.Error.Message,
            });
        }

        return View(new DischargeResidentViewModel(found, form, await AppointmentLoadAsync(activeScope, form.ResidenteId, ct)));
    }

    /// <summary>Avisa a Enfermería y Medicina de que la baja espera a que cierren los episodios abiertos (CJ, 2026-12-17, 2.2 B; script 0139). Con un aviso
    /// caducado, avisa de nuevo. Vuelve a «Dar de baja», que enseña el aviso.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AvisarBaja(Guid residenteId, Guid operacionId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await statuses.NotifyDischargeAsync(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), operacionId, ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Aviso enviado: Enfermería y Medicina verán en su Inicio que la baja espera a que cierren los episodios. "
                + "Cuando no quede ninguno, tu Inicio te lo dirá.";
        }
        else
        {
            TempData["Error"] = StatusChangeError(result.Error!, "No se ha podido avisar. Vuelve a intentarlo.");
        }

        return RedirectToAction(nameof(DarDeBaja), new { residenteId });
    }

    /// <summary>Retira el aviso de baja (script 0139). Los episodios que ya se cerraron por baja siguen cerrados.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetirarAvisoBaja(Guid residenteId, Guid avisoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await statuses.WithdrawDischargeNoticeAsync(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), avisoId, ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Aviso retirado: Enfermería y Medicina ya no lo ven. Los episodios que ya se cerraron por baja siguen cerrados.";
        }
        else
        {
            TempData["Error"] = StatusChangeError(result.Error!, "No se ha podido retirar el aviso. Vuelve a intentarlo.");
        }

        return RedirectToAction(nameof(DarDeBaja), new { residenteId });
    }

    private static string StatusChangeError(ApplicationFailure error, string unavailable) => error switch
    {
        { Message: ApplicationResultRunner.DischargeNoticeNotApplicableMessage } => error.Message,
        { Code: ApplicationFailureCode.Conflict } => "El estado del residente ha cambiado mientras lo hacías. Revisa su ficha.",
        { Code: ApplicationFailureCode.AccessDenied } => "No puedes hacerlo con este residente desde tu perfil.",
        _ => unavailable,
    };

    public async Task<IActionResult> Reactivar(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Reactivar), new { residenteId }) });
        }

        var found = await statuses.FindDischargedAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        return found.Ok
            ? View(await ReactivateViewAsync(activeScope, found.Value!, new ReactivateResidentFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() }, ct))
            : RedirectToAction(nameof(Bajas));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reactivar([Bind(Prefix = "Form")] ReactivateResidentFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var centerId = CenterId.From(activeScope.CenterId);
        var found = await statuses.FindDischargedAsync(activeScope.ProfileScopeId, centerId, ResidentId.From(form.ResidenteId), ct);
        if (!found.Ok)
        {
            // Un reenvío ya hecho: la baja ya no está pendiente y el residente vuelve a estar en la lista.
            return RedirectToAction(nameof(Residentes));
        }

        var location = form.ParseLocation();
        if (location is null)
        {
            ModelState.AddModelError(nameof(form.Ubicacion), "Elige una ubicación de la lista.");
        }

        if (ModelState.IsValid)
        {
            var result = await statuses.ReactivateAsync(new ReactivateResidentCommand(
                activeScope.ProfileScopeId, centerId, ResidentId.From(form.ResidenteId), form.OperacionId, UnitId.From(form.UnidadId!.Value),
                location!.Value.RoomId, location.Value.PlaceId), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Residente reactivado.";
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                _ when result.Error.Message == ApplicationResultRunner.ReactivationOtherUnitMessage
                       || result.Error.Message == ResidApp.Domain.Structure.CenterLayout.RoomUnitNotResidenceText => result.Error.Message,
                ApplicationFailureCode.Conflict => "Esa plaza ya está ocupada, o el estado del residente ha cambiado. Revisa la lista de bajas.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa el destino: tiene que ser una unidad activa de tu ámbito, con una habitación o plaza disponibles de esa unidad.",
                _ => result.Error.Message,
            });
        }

        return View(await ReactivateViewAsync(activeScope, found.Value!, form, ct));
    }

    public async Task<IActionResult> Suspender(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Suspender), new { residenteId }) });
        }

        var found = await FindActiveResidentAsync(activeScope, residenteId, ct);
        return found is null
            ? RedirectToAction(nameof(Residentes))
            : View(new SuspendResidentViewModel(
                found, new SuspendResidentFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() }, await PreviewSuspensionAsync(activeScope, residenteId, ct)));
    }

    /// <summary>Los episodios abiertos que la suspensión cerraría ahora (script 0142) y si hay uno en protocolo urgente, que la impide. Null si no se puede leer:
    /// la pantalla lo dice y no deja suspender, porque el cierre no se deshace (regla de fallos de lectura; Orlando, 2026-12-22).</summary>
    private async Task<SuspensionPreview?> PreviewSuspensionAsync(ActiveProfileScopeCookieValue activeScope, Guid residenteId, CancellationToken ct)
    {
        var preview = await statuses.PreviewSuspendAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        return preview.Ok ? preview.Value : null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Suspender([Bind(Prefix = "Form")] SuspendResidentFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var found = await FindActiveResidentAsync(activeScope, form.ResidenteId, ct);
        if (found is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        // Se vuelve a contar al confirmar: si desde que se abrió la pantalla hay episodios que cerrar, hace falta la casilla. La suspensión cierra los que haya
        // al guardarse y el mensaje dice cuántos fueron. Con un protocolo urgente sin cerrar no se puede suspender: la pantalla lo dice y la casilla sobra.
        var preview = await PreviewSuspensionAsync(activeScope, form.ResidenteId, ct);
        if (preview is { OpenEvents: > 0, UnfinishedReferral: false } && !form.ConfirmoCierre)
        {
            ModelState.AddModelError("Form.ConfirmoCierre", "Marca la casilla para confirmar que se cerrarán sus episodios abiertos.");
        }

        if (preview is { UnfinishedReferral: false } && ModelState.IsValid)
        {
            var result = await statuses.SuspendAsync(new SuspendResidentCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.OperacionId, form.Nota), ct);
            if (result.Ok)
            {
                var closed = result.Value;
                TempData["Mensaje"] = "Residente suspendido: no se puede actuar sobre él hasta que lo reanudes."
                    + (closed > 0
                        ? closed == 1
                            ? " Se cerró 1 episodio abierto, sin una valoración de cierre y sin comunicado a la familia; no se puede reabrir."
                            : $" Se cerraron {closed} episodios abiertos, sin una valoración de cierre y sin comunicado a la familia; no se pueden reabrir."
                        : string.Empty);
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code == ApplicationFailureCode.Conflict
                && result.Error.Message != ApplicationResultRunner.SuspendUnfinishedReferralMessage
                ? "El residente ya estaba suspendido o ha cambiado de estado. Revisa su ficha."
                : result.Error.Message);
        }

        return View(new SuspendResidentViewModel(found, form, preview));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Reanudar(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await statuses.ResumeAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Atención reanudada: ya se puede actuar sobre el residente." + (result.Value switch
            {
                0 => string.Empty,
                1 => " El episodio que se cerró al suspender sigue cerrado: lo avisa el Inicio de Enfermería y, si era de Medicina, también el suyo.",
                var closed => $" Los {closed} episodios que se cerraron al suspender siguen cerrados: lo avisa el Inicio de Enfermería y, si alguno era de Medicina, también el suyo.",
            })
            : result.Error!.Code == ApplicationFailureCode.Conflict ? "El residente no estaba suspendido." : result.Error.Message;
        return RedirectToAction(nameof(Residente), new { residenteId });
    }

    private async Task<AdministrativeResidentSummary?> FindActiveResidentAsync(ActiveProfileScopeCookieValue activeScope, Guid residenteId, CancellationToken ct)
    {
        var found = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId)), ct);
        return found.Ok ? found.Value!.Resident : null;
    }

    private async Task<ReactivateResidentViewModel> ReactivateViewAsync(
        ActiveProfileScopeCookieValue activeScope, DischargedResident resident, ReactivateResidentFormModel form, CancellationToken ct)
    {
        var centerId = CenterId.From(activeScope.CenterId);
        var units = await listUnits.ExecuteAsync(activeScope.ProfileScopeId, centerId, ct);
        var locations = await listLocations.ExecuteAsync(activeScope.ProfileScopeId, centerId, ct);
        return new ReactivateResidentViewModel(
            resident, form,
            units.Ok ? units.Value!.Select(u => new SelectListItem(u.Name, u.UnitId.Value.ToString())).ToList() : null,
            locations.Ok ? locations.Value : null);
    }
}
