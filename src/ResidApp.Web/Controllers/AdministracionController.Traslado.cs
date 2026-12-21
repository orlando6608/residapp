using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Traslado del residente a otra unidad del centro, o a otra habitación o plaza (script 0040; CJ, 2026-10-07).</summary>
public sealed partial class AdministracionController
{
    public async Task<IActionResult> Trasladar(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Trasladar), new { residenteId }) });
        }

        var found = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId)), ct);
        if (!found.Ok)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var resident = found.Value!.Resident;
        return View(await TransferViewAsync(activeScope, resident, new TransferResidentFormModel
        {
            ResidenteId = residenteId,
            UnidadOrigenId = resident.UnitId.Value,
            OperacionId = Guid.NewGuid(),
            UnidadDestinoId = resident.UnitId.Value,
        }, ct));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Trasladar(
        [Bind(Prefix = "Form")] TransferResidentFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var centerId = CenterId.From(activeScope.CenterId);
        var found = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, centerId, ResidentId.From(form.ResidenteId)), ct);
        if (!found.Ok)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var location = form.ParseLocation();
        if (location is null)
        {
            ModelState.AddModelError(nameof(form.Ubicacion), "Elige una ubicación de la lista.");
        }

        if (ModelState.IsValid)
        {
            var result = await transfers.TransferAsync(new TransferResidentCommand(
                activeScope.ProfileScopeId, centerId, ResidentId.From(form.ResidenteId), UnitId.From(form.UnidadOrigenId),
                UnitId.From(form.UnidadDestinoId!.Value), location!.Value.RoomId, location.Value.PlaceId, form.OperacionId), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = TransferTexts.Success(result.Value!, form.UnidadDestinoId != form.UnidadOrigenId);
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, TransferTexts.Failure(result.Error!));
        }

        return View(await TransferViewAsync(activeScope, found.Value!.Resident, form, ct));
    }

    private async Task<TransferResidentViewModel> TransferViewAsync(
        ActiveProfileScopeCookieValue activeScope, AdministrativeResidentSummary resident, TransferResidentFormModel form, CancellationToken ct)
    {
        var centerId = CenterId.From(activeScope.CenterId);
        var units = await listUnits.ExecuteAsync(activeScope.ProfileScopeId, centerId, ct);
        var locations = await listLocations.ExecuteAsync(activeScope.ProfileScopeId, centerId, ct);
        var model = new TransferResidentViewModel(
            resident.ResidentId, resident.DisplayName, resident.UnitName, form,
            units.Ok ? units.Value!.Select(u => new SelectListItem(u.Name, u.UnitId.Value.ToString())).ToList() : null,
            locations.Ok ? locations.Value : null, resident.Service,
            units.Ok ? units.Value!.Where(u => u.Service is not null).ToDictionary(u => u.UnitId.Value, u => u.Service!.Value) : null);
        if (model.Service == ResidApp.Domain.Platform.CenterServiceType.CentroDeDia)
        {
            var restriction = await returnHome.HasRestrictionAsync(activeScope.ProfileScopeId, centerId, model.ResidentId, ct);
            return model with { HasDeliveryRestriction = restriction.Ok ? restriction.Value : null };
        }

        if (!model.MayEnterDayUnit)
        {
            return model;
        }

        var keeps = await transfers.KeepsDayRecordsAsync(activeScope.ProfileScopeId, centerId, model.ResidentId, ct);
        return model with { KeepsDayRecords = keeps.Ok ? keeps.Value : null };
    }
}
