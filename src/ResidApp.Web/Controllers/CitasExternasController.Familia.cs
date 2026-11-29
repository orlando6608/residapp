using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Los dos interruptores de las citas externas para la familia (script 0104; PR 5). «Ajustes para la familia» es del centro y solo lo cambia Administración, con tres confirmaciones al encender.
/// El interruptor del residente lo cambian Administración y la Enfermería de su unidad (sin el permiso de gestionar citas: es una herramienta de privacidad); Medicina solo lo mira. La
/// autorización no vive aquí: cada caso de uso la comprueba. Los mensajes no repiten nada de las citas.
/// </summary>
public sealed partial class CitasExternasController
{
    private const string FamilyCenterAdminMessage = "Los ajustes de lo que ve la familia los cambia Administración.";

    private const string FamilyCenterInvalidMessage = "Para abrir las citas externas a las familias tienes que marcar las tres confirmaciones.";

    private const string FamilyConflictMessage = "Otra persona ha cambiado esto mientras lo mirabas. Aquí tienes cómo está ahora.";

    private const string FamilyResidentMessage = "Solo Administración y la Enfermería de la unidad de esta persona pueden cambiar lo que ve su familia.";

    [HttpGet]
    public async Task<IActionResult> AjustesFamilia(CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            TempData["Error"] = FamilyCenterAdminMessage;
            return RedirectToAction(nameof(Index));
        }

        var state = await familySettings.ReadCenterAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ct);
        if (!state.Ok)
        {
            TempData["Error"] = state.Error!.Message;
            return RedirectToAction(nameof(Index));
        }

        var mail = await familySettings.ReadMailAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ct);
        return View(new ExternalFamilyCenterViewModel(state.Value!, null, mail.Ok ? mail.Value : null));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AjustesFamilia(int version, bool encender, bool informada, bool voluntad, bool eipd, CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            TempData["Error"] = FamilyCenterAdminMessage;
            return RedirectToAction(nameof(Index));
        }

        var centerId = CenterId.From(scope.CenterId);
        var result = await familySettings.SetCenterAsync(new SetExternalFamilyCenterCommand(scope.ProfileScopeId, centerId, version, encender, informada, voluntad, eipd), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = encender ? "Las familias ya pueden ver las citas externas." : "Las familias ya no ven las citas externas.";
            return RedirectToAction(nameof(AjustesFamilia));
        }

        if (result.Error!.Code == ApplicationFailureCode.InvalidInput)
        {
            var state = await familySettings.ReadCenterAsync(scope.ProfileScopeId, centerId, ct);
            if (!state.Ok)
            {
                TempData["Error"] = state.Error!.Message;
                return RedirectToAction(nameof(Index));
            }

            var mail = await familySettings.ReadMailAsync(scope.ProfileScopeId, centerId, ct);
            return View(new ExternalFamilyCenterViewModel(state.Value!, FamilyCenterInvalidMessage, mail.Ok ? mail.Value : null));
        }

        TempData["Error"] = result.Error.Code == ApplicationFailureCode.Conflict ? FamilyConflictMessage : result.Error.Message;
        return RedirectToAction(nameof(AjustesFamilia));
    }

    /// <summary>Los avisos por correo de citas externas del centro (PR 6; script 0105): solo Administración, apagados por defecto; encender pide una confirmación y que las familias vean las citas.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AjustesCorreo(int version, bool encender, bool informada, CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            TempData["Error"] = FamilyCenterAdminMessage;
            return RedirectToAction(nameof(Index));
        }

        var result = await familySettings.SetMailAsync(new SetExternalMailCommand(scope.ProfileScopeId, CenterId.From(scope.CenterId), version, encender, informada), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = encender ? "Los avisos por correo de citas externas quedan encendidos." : "Los avisos por correo de citas externas quedan apagados.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict when result.Error.Message.StartsWith("Primero", StringComparison.Ordinal) => result.Error.Message,
                ApplicationFailureCode.Conflict => FamilyConflictMessage,
                ApplicationFailureCode.InvalidInput => "Para encender los avisos por correo tienes que marcar la confirmación.",
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(nameof(AjustesFamilia));
    }

    /// <summary>Dar de baja (o de alta otra vez) a una persona de la familia de los avisos por correo de citas externas (PR 6): lo registra Administración.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FamiliaCorreo(Guid residenteId, Guid familiarId, int version, bool baja, CancellationToken ct)
    {
        if (Scope() is not { Profile: SystemProfile.Administracion } scope)
        {
            TempData["Error"] = FamilyCenterAdminMessage;
            return RedirectToAction(nameof(Index));
        }

        var result = await familySettings.SetFamilyMemberMailAsync(
            new SetExternalFamilyMemberMailCommand(scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), familiarId, version, baja), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? (baja ? "Esa persona deja de recibir los avisos por correo de citas externas." : "Esa persona vuelve a recibir los avisos por correo de citas externas.")
            : result.Error!.Code == ApplicationFailureCode.Conflict ? FamilyConflictMessage : result.Error.Message;
        return RedirectToAction(nameof(FamiliaResidente), new { residenteId });
    }

    [HttpGet]
    public async Task<IActionResult> FamiliaResidente(Guid residenteId, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        var state = await familySettings.ReadResidentAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), ct);
        if (!state.Ok)
        {
            TempData["Error"] = state.Error!.Message;
            return RedirectToAction(nameof(Index));
        }

        var members = scope.Profile == SystemProfile.Administracion
            ? await familySettings.ListFamilyMembersAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), ct)
            : null;
        return View(new ExternalFamilyResidentViewModel(
            residenteId, state.Value!, scope.Profile != SystemProfile.Medicina, null, members is { Ok: true } ? members.Value : null, members is { Ok: false }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> FamiliaResidente(Guid residenteId, int version, bool restringir, CancellationToken ct)
    {
        if (Scope() is not { } scope)
        {
            return RedirectToAction("Index", "Home");
        }

        if (scope.Profile == SystemProfile.Medicina)
        {
            TempData["Error"] = FamilyResidentMessage;
            return RedirectToAction(nameof(FamiliaResidente), new { residenteId });
        }

        var result = await familySettings.SetResidentAsync(
            new SetExternalFamilyResidentCommand(scope.ProfileScopeId, CenterId.From(scope.CenterId), ResidentId.From(residenteId), version, restringir), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = restringir ? "La familia ya no ve las citas externas de esta persona." : "La familia vuelve a ver las citas externas de esta persona.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => FamilyConflictMessage,
                ApplicationFailureCode.AccessDenied => FamilyResidentMessage,
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(nameof(FamiliaResidente), new { residenteId });
    }
}
