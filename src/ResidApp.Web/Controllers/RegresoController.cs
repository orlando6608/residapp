using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Regreso a casa del Centro de Día (ADR 0021): cómo vuelve cada persona, quién no puede llevársela y los dos interruptores. La autorización no vive aquí: cada caso de uso y el almacén la vuelven a
/// comprobar. Los mensajes no repiten nunca un nombre escrito, y ninguna pantalla se guarda en la caché (llevan nombres de terceros). [Authorize] repite lo que ya exige la política global.
/// </summary>
[Authorize]
[SoloCentroDeDia]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class RegresoController(ReturnHomeApplicationService returnHome) : Controller
{
    /// <summary>En solo consulta (el centro ya no ofrece Centro de Día) no queda nadie en una unidad de día: no hay nada que abrir aquí.</summary>
    private bool ServiceEnded => SoloCentroDeDiaAttribute.ReadOnly(HttpContext);

    private IActionResult ToAttendance(string? error = null)
    {
        if (error is not null)
        {
            TempData["Error"] = error;
        }

        return RedirectToAction("Index", "Asistencia");
    }

    /// <summary>Borrar un nombre no se deshace: sin la confirmación marcada no se toca nada.</summary>
    private RedirectToActionResult ErasureNotConfirmed(Guid residenteId)
    {
        TempData["Error"] = "No se ha borrado nada: falta marcar la confirmación.";
        return RedirectToAction(nameof(Persona), new { residenteId });
    }

    [HttpGet]
    public async Task<IActionResult> Persona(Guid residenteId, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        if (ServiceEnded)
        {
            return ToAttendance();
        }

        var result = await returnHome.OpenPersonAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), ct);
        if (result.Ok)
        {
            return View(new RegresoPersonaViewModel(residenteId, result.Value, scope.Profile, null));
        }

        return View(new RegresoPersonaViewModel(
            residenteId, null, scope.Profile, result.Error!.Code == ApplicationFailureCode.Unavailable ? RegresoDisplay.Unread : result.Error.Message));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Fijar(Guid residenteId, int version, ReturnMode? medio, bool constaPorEscrito, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        if (medio is null)
        {
            TempData["Error"] = "Elige cómo vuelve a casa.";
            return RedirectToAction(nameof(Persona), new { residenteId });
        }

        var result = await returnHome.SetModeAsync(new SetReturnModeCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), version, medio.Value, constaPorEscrito), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = result.Value == version ? "No hay cambios: ya estaba anotado así." : "Guardado cómo vuelve a casa.";
        }
        else
        {
            TempData["Error"] = result.Error!.Message;
        }

        return RedirectToAction(nameof(Persona), new { residenteId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Anotar(Guid residenteId, string? nombre, bool constaPorEscrito, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        var result = await returnHome.AddRestrictionAsync(new AddDeliveryRestrictionCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), nombre, constaPorEscrito), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok ? "Restricción de entrega anotada." : result.Error!.Message;
        return RedirectToAction(nameof(Persona), new { residenteId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Retirar(Guid residenteId, Guid restriccionId, bool borrarNombre, bool confirmaBorrar, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        if (borrarNombre && !confirmaBorrar)
        {
            return ErasureNotConfirmed(residenteId);
        }

        var result = await returnHome.RemoveRestrictionAsync(new DeliveryRestrictionChangeCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), restriccionId), borrarNombre, ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? borrarNombre ? "Restricción retirada y nombre borrado." : "Restricción retirada."
            : result.Error!.Message;
        return RedirectToAction(nameof(Persona), new { residenteId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> BorrarNombre(Guid residenteId, Guid restriccionId, bool confirmaBorrar, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        if (!confirmaBorrar)
        {
            return ErasureNotConfirmed(residenteId);
        }

        var result = await returnHome.EraseNameAsync(new DeliveryRestrictionChangeCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), restriccionId), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok ? "Nombre borrado. La restricción sigue anotada, sin nombre." : result.Error!.Message;
        return RedirectToAction(nameof(Persona), new { residenteId });
    }

    [HttpGet]
    public async Task<IActionResult> Ajustes(CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            return ToAttendance("Solo Administración activa o desactiva el regreso a casa.");
        }

        if (ServiceEnded)
        {
            return ToAttendance();
        }

        var state = await returnHome.ReadCenterAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ct);
        // El Inicio no pinta «Error»: lo dice el aviso general de los fallos de lectura (UnreadRedirectNoticeFilter).
        return state.Ok ? View(new RegresoAjustesViewModel(state.Value!, null)) : RedirectToAction("Index", "Home");
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Ajustes(
        ReturnHomeFunction funcion, int version, bool encender, bool informada, bool eipd, bool autoridad, bool personal, bool entiendo, CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            return ToAttendance("Solo Administración activa o desactiva el regreso a casa.");
        }

        if (!encender && funcion == ReturnHomeFunction.RestriccionEntrega && !entiendo)
        {
            TempData["Error"] = "No se ha desactivado: falta confirmar que el personal dejará de ver las restricciones.";
            return RedirectToAction(nameof(Ajustes));
        }

        var result = await returnHome.SetFunctionAsync(new SetReturnHomeFunctionCommand(
            scope.ProfileScopeId, CenterId.From(scope.CenterId), funcion, version, encender, new ReturnHomeConfirmations(informada, eipd, autoridad, personal)), ct);
        if (result.Ok)
        {
            var name = funcion == ReturnHomeFunction.ComoVuelve ? "«Cómo vuelve»" : "«Restricción de entrega»";
            TempData["Mensaje"] = encender ? $"{name} está activada." : $"{name} está desactivada. Lo ya anotado se conserva.";
        }
        else
        {
            TempData["Error"] = result.Error!.Message;
        }

        return RedirectToAction(nameof(Ajustes));
    }

    private ActiveProfileScopeCookieValue? Scope() =>
        ActiveProfileScopeCookie.Read(Request) is { } scope && ReturnHomeRules.CanRead(scope.Profile) ? scope : null;
}
