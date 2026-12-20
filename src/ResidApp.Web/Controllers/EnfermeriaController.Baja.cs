using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Cierre por baja (CJ, 2026-12-17, 2.1 B y 2.2 B; Orlando, 2026-12-20; script 0139): la baja que espera de un residente y el cierre de cada episodio
/// suyo que lleva Enfermería, sin valoración y con un motivo corto. Las vistas son las de Medicina (Views/Shared); la autorización y las reglas viven en
/// <see cref="DischargeClosures"/> y en la base de datos.</summary>
public sealed partial class EnfermeriaController
{
    public async Task<IActionResult> BajaEsperando(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(BajaEsperando), new { residenteId }) });
        }
        if (residenteId == Guid.Empty)
        {
            return RedirectToAction(nameof(Index));
        }

        var result = await dischargeClosures.FindAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        if (result.Ok && result.Value is null)
        {
            TempData["Error"] = DischargeClosureDisplay.NoticeGoneMessage;
            return RedirectToAction(nameof(Index));
        }

        return View("~/Views/Shared/BajaEsperando.cshtml", new BajaEsperandoViewModel(result.Ok ? result.Value : null, nameof(DetalleCambio)));
    }

    public async Task<IActionResult> CerrarPorBaja(Guid eventoId, CancellationToken ct)
    {
        var detail = await FindEventAsync(eventoId, ct);
        if (detail is null)
        {
            TempData["Error"] = DischargeClosureDisplay.EpisodeNotFoundMessage;
            return RedirectToAction(nameof(Index));
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var waiting = await dischargeClosures.FindAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), detail.ResidentId, ct);
        if (DischargeClosureDisplay.CannotOpen(waiting, eventoId) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToAction(nameof(BajaEsperando), new { residenteId = detail.ResidentId.Value });
        }

        return View("~/Views/Shared/CerrarPorBaja.cshtml",
            new CerrarPorBajaViewModel(detail, waiting.Value, CerrarPorBajaFormModel.For(detail), nameof(DetalleCambio)));
    }

    /// <summary>Idempotente por OperacionId, como el cierre normal. Ante un error se conserva lo escrito.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CerrarPorBaja([Bind(Prefix = "Form")] CerrarPorBajaFormModel form, CancellationToken ct)
    {
        var detail = await FindEventAsync(form.EventoId, ct);
        if (detail is null)
        {
            return EpisodeNotFoundOnSave();
        }

        var activeScope = ActiveProfileScopeCookie.Read(Request)!;
        var centroId = CenterId.From(activeScope.CenterId);
        if (ModelState.IsValid)
        {
            var preparar = form.Comunicacion == FamilyCommunicationDecision.Preparar;
            var result = await dischargeClosures.CloseAsync(new CloseForDischargeCommand(
                activeScope.ProfileScopeId, centroId, form.EventoId, form.Revision, form.OperacionId, form.Motivo,
                form.Comunicacion, preparar ? form.TipoComunicacion : null, preparar ? form.TextoComunicacion : null), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = DischargeClosureDisplay.ClosedMessage(preparar);
                return RedirectToAction(nameof(BajaEsperando), new { residenteId = detail.ResidentId.Value });
            }

            ModelState.AddModelError(string.Empty, DischargeClosureDisplay.FailureMessage(result.Error!, ConcurrencyMessage));
        }

        var waiting = await dischargeClosures.FindAsync(activeScope.ProfileScopeId, centroId, detail.ResidentId, ct);
        return View("~/Views/Shared/CerrarPorBaja.cshtml",
            new CerrarPorBajaViewModel(detail, waiting.Ok ? waiting.Value : null, form, nameof(DetalleCambio), !waiting.Ok));
    }
}
