using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>«Mis turnos» (script 0146): Auxiliar, Enfermería y Medicina ven los turnos de sus equipos, cuatro semanas vista. Solo lectura. La autorización y el interruptor del centro los comprueba
/// StaffScheduleApplicationService; aquí solo se traduce.</summary>
[Authorize]
public sealed class MisTurnosController(StaffScheduleApplicationService staffSchedule) : Controller
{
    [HttpGet]
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        if (ActiveProfileScopeCookie.Read(Request) is not { } scope || !StaffScheduleApplicationService.StaffProfiles.Contains(scope.Profile))
        {
            return RedirectToAction("Index", "Home");
        }

        var result = await staffSchedule.ListMineAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ct);
        if (!result.Ok && result.Error!.Code != ApplicationFailureCode.Unavailable)
        {
            // Apagada en el centro, se dice; sin acceso se vuelve sin explicar, como en el resto de la aplicación.
            if (result.Error.Code == ApplicationFailureCode.Conflict)
            {
                TempData["ErrorInicio"] = result.Error.Message;
            }

            return RedirectToAction("Index", "Home");
        }

        var today = CenterTime.Today;
        return View(new MisTurnosViewModel(scope.Profile, today, today.AddDays(StaffSchedule.Days - 1), result.Value));
    }
}
