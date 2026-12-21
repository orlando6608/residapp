using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Attendance;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Corregir la asistencia ya anotada de quien está de baja, suspendido o en un centro que ya no ofrece Centro de Día (script 0141; Orlando, 2026-12-21). Se entra por la persona, no por «Asistencia»,
/// que en esos casos no la enseña. Sin permiso sobre esa persona, el texto es el mismo haya asistido o no (lectura del DPO, condición 1). Nada se guarda en la caché.
/// </summary>
public sealed partial class AdministracionController
{
    private const string RectificationDenied = "No puedes corregir los datos de esta persona con tus unidades actuales.";

    [HttpGet]
    [ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public async Task<IActionResult> CorregirAsistencia(Guid residenteId, DateOnly? mes, bool restricciones, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(CorregirAsistencia), new { residenteId }) });
        }

        var result = await rectification.OpenAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), mes, restricciones, ct);
        return View(new CorregirAsistenciaViewModel(residenteId, result.Value, result.Ok ? null : RectificationFailure(result.Error!, "No se ha podido cargar lo anotado de esta persona. Vuelve a intentarlo.")));
    }

    /// <summary><paramref name="resultado"/> es «Vino» o la causa por la que no vino: una sola elección, sin un campo que dependa de otro.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirDiaAsistencia(Guid residenteId, DateOnly fecha, int version, string? resultado, RectificationReason? motivo, DateOnly? mes, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var came = resultado == nameof(AttendanceState.Asistio);
        AttendanceCause? cause = Enum.GetValues<AttendanceCause>().Where(option => option.ToString() == resultado).Select(option => (AttendanceCause?)option).FirstOrDefault();
        AttendanceState? state = came ? AttendanceState.Asistio : cause is null ? null : AttendanceState.NoAsistio;
        var result = await rectification.RectifyMarkAsync(new RectifyMarkCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), fecha, version, state, cause, motivo), ct);
        // El mismo texto tuviera o no nota el día, y se haya escrito o no una versión nueva (condición 5).
        return Rectified(result, residenteId, $"El {AsistenciaDisplay.Date(fecha)} consta como «{(state is { } value ? CorregirAsistenciaDisplay.Mark(value, cause) : null)}»{(cause == AttendanceCause.Otro ? ", sin nota" : "")}.", mes);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> AnularAusenciaAnotada(Guid residenteId, Guid ausenciaId, RectificationReason? motivo, DateOnly? mes, CancellationToken ct) =>
        RectifyAbsenceAsync(residenteId, ausenciaId, null, motivo, "Ausencia anulada.", mes, ct);

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AcortarAusenciaAnotada(Guid residenteId, Guid ausenciaId, DateOnly? nuevoHasta, RectificationReason? motivo, DateOnly? mes, CancellationToken ct)
    {
        if (nuevoHasta is { } last)
        {
            return await RectifyAbsenceAsync(residenteId, ausenciaId, last, motivo, $"Ausencia acortada: termina el {AsistenciaDisplay.Date(last)}.", mes, ct);
        }

        // Sin fecha no se puede acortar, y no se anula en su lugar.
        TempData["Error"] = "No se ha guardado: escribe el nuevo último día.";
        return RedirectToAction(nameof(CorregirAsistencia), new { residenteId, mes = MonthRoute(mes) });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RetirarRestriccionAnotada(
        Guid residenteId, Guid restriccionId, bool borrarNombre, bool confirmaBorrar, RectificationReason? motivo, DateOnly? mes, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (borrarNombre && !confirmaBorrar)
        {
            // Borrar un nombre no se deshace: sin la confirmación no se toca nada.
            TempData["Error"] = "No se ha borrado nada: falta marcar la confirmación.";
            return RedirectToAction(nameof(CorregirAsistencia), new { residenteId, mes = MonthRoute(mes) });
        }

        var result = await rectification.RemoveRestrictionAsync(new RectifyRestrictionCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), restriccionId, borrarNombre, motivo), ct);
        return Rectified(result, residenteId, borrarNombre ? "Restricción retirada y nombre borrado." : "Restricción retirada.", mes);
    }

    private async Task<IActionResult> RectifyAbsenceAsync(Guid residenteId, Guid ausenciaId, DateOnly? newTo, RectificationReason? motivo, string done, DateOnly? mes, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await rectification.RectifyAbsenceAsync(new RectifyAbsenceCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ausenciaId, newTo, motivo), ct);
        return Rectified(result, residenteId, done, mes);
    }

    private RedirectToActionResult Rectified(ApplicationResult<bool> result, Guid residenteId, string done, DateOnly? mes)
    {
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok ? done : RectificationFailure(result.Error!, "No se ha podido guardar. Vuelve a cargar la pantalla y comprueba cómo ha quedado.");
        return RedirectToAction(nameof(CorregirAsistencia), new { residenteId, mes = MonthRoute(mes) });
    }

    private static string? MonthRoute(DateOnly? mes) => mes?.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture);

    private static string RectificationFailure(ApplicationFailure error, string unavailable) => error.Code switch
    {
        ApplicationFailureCode.AccessDenied => RectificationDenied,
        ApplicationFailureCode.Unavailable => unavailable,
        _ => error.Message,
    };

    /// <summary>Se ofrece a cualquier persona de un centro que tiene o tuvo Centro de Día, sin decir quién asistió. Si no se ha podido saber, también: la pantalla lo comprueba y lo dice.</summary>
    private async Task<bool> OffersRectificationAsync(ActiveProfileScopeCookieValue activeScope, CancellationToken ct)
    {
        var had = await rectification.CenterHadDayUnitsAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        return !had.Ok || had.Value;
    }
}
