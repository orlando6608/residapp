using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>El interruptor de «Mis turnos» (script 0146): Administración decide si el personal del centro ve los turnos de sus equipos. Apagado por defecto.</summary>
public sealed partial class AdministracionController
{
    [HttpGet]
    public async Task<IActionResult> TurnosPersonal([FromServices] StaffScheduleApplicationService staffSchedule, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(TurnosPersonal)) });
        }

        var state = await staffSchedule.ReadStateAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        return state.Ok || state.Error!.Code == ApplicationFailureCode.Unavailable
            ? View(new TurnosPersonalViewModel(state.Value))
            : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TurnosPersonal([FromServices] StaffScheduleApplicationService staffSchedule, int version, bool encender, bool informado, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await staffSchedule.SetStateAsync(
            new SetStaffScheduleCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), version, encender, informado), ct);
        if (!result.Ok && result.Error!.Code == ApplicationFailureCode.AccessDenied)
        {
            return RedirectToAction("Index", "Home");
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = !result.Ok ? result.Error!.Message
            : encender ? "Activado: el personal ya puede ver sus turnos en «Mis turnos»."
            : "Desactivado: el personal ya no ve sus turnos en ResidApp.";
        return RedirectToAction(nameof(TurnosPersonal));
    }
}
