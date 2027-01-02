using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Platform;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Los turnos del día (script 0148): Administración marca qué turnos del catálogo parten el día del centro. Con ellos, el cierre del Auxiliar va por turno;
/// sin ninguno, por día. No dicen quién trabaja ni cuándo.</summary>
public sealed partial class AdministracionController
{
    [HttpGet]
    public async Task<IActionResult> TurnosDelDia([FromServices] DayShiftsApplicationService dayShifts, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(TurnosDelDia)) });
        }

        // Si no se pueden leer los turnos del día o el catálogo, el modelo los lleva a null: la pantalla lo dice y no ofrece cambiarlos.
        var state = await dayShifts.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        var shifts = await turnos.ListShiftsAsync(Query(activeScope), ct);
        return new[] { state.Error, shifts.Error }.All(error => error is null || error.Code == ApplicationFailureCode.Unavailable)
            ? View(new TurnosDelDiaViewModel(state.Value, shifts.Value))
            : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> TurnosDelDia([FromServices] DayShiftsApplicationService dayShifts, int version, Guid[]? marcados, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        // Un centro que solo es Centro de Día cierra siempre una vez al día: no hay turnos del día que marcar, y la pantalla lo dice.
        if (CurrentCenterService.IsDayCenter)
        {
            return RedirectToAction(nameof(TurnosDelDia));
        }

        var result = await dayShifts.SetAsync(
            new SetDayShiftsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), version, marcados ?? []), ct);
        if (!result.Ok && result.Error!.Code == ApplicationFailureCode.AccessDenied)
        {
            return RedirectToAction("Index", "Home");
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = !result.Ok ? result.Error!.Message
            : marcados is not { Length: > 0 } ? "Guardado: el centro cierra ahora una vez al día."
            : CurrentCenterService.Offers(CenterServiceType.CentroDeDia)
                ? "Guardado: el personal auxiliar cierra ahora una vez por turno. Las unidades de Centro de Día siguen cerrando una vez al día."
                : "Guardado: el personal auxiliar cierra ahora una vez por turno.";
        return RedirectToAction(nameof(TurnosDelDia));
    }
}
