using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Primera pantalla real del vertical Residente/Basal: alta de residente. Traduce el formulario
/// directamente a CreateResidentCommand; la autorización y las reglas de negocio viven en
/// ResidentBaselineApplicationService, no aquí.</summary>
public sealed class ResidentsController(
    ResidentBaselineApplicationService service, ListActiveScopeUnits listUnits, ListActiveScopeLocations listLocations,
    ListActiveScopePermissions listPermissions) : Controller
{
    public async Task<IActionResult> Create(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Create)) });
        }

        var units = await ShowActiveScopeAsync(activeScope, ct);
        return View(new CreateResidentFormModel
        {
            OperacionId = Guid.NewGuid(),
            AmbitoPerfilId = activeScope.ProfileScopeId,
            CentroId = activeScope.CenterId,
            // Con una sola unidad no hay nada que elegir.
            UnidadId = units is { Count: 1 } ? units[0].UnitId.Value : null,
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(CreateResidentFormModel form, CancellationToken ct)
    {
        if (!ModelState.IsValid)
        {
            await ShowActiveScopeAsync(ActiveProfileScopeCookie.Read(Request), ct);
            return View(form);
        }

        try
        {
            _ = ResidApp.Domain.Families.ResidentFamilyAtAdmission.Validate(form.FamilyInputs(), form.MotivoSinContacto);
        }
        catch (DomainValidationException)
        {
            ModelState.AddModelError(nameof(form.Familiares),
                "Revisa los familiares: marca al menos un contacto prioritario o, si el residente no tiene contacto urgente, escribe el motivo; y cada familiar necesita nombre, relación y un teléfono válido (y un correo válido si lo escribes).");
            await ShowActiveScopeAsync(ActiveProfileScopeCookie.Read(Request), ct);
            return View(form);
        }

        if (form.ParseLocation() is not { } location)
        {
            ModelState.AddModelError(nameof(form.Ubicacion), "Elige una ubicación de la lista.");
            await ShowActiveScopeAsync(ActiveProfileScopeCookie.Read(Request), ct);
            return View(form);
        }

        // Edificio y planta no se mandan: el servidor usa los de la unidad.
        var command = new CreateResidentCommand(
            form.AmbitoPerfilId, CenterId.From(form.CentroId), UnitId.From(form.UnidadId!.Value), form.NombreVisible,
            form.FechaNacimiento!.Value, form.SexoDocumentadoCodigo, form.ReferenciaInterna,
            EdificioId: null, PlantaId: null, location.RoomId, location.PlaceId, form.OperacionId, form.FamilyInputs(), form.MotivoSinContacto,
            form.UbicacionPendiente);

        var result = await service.CreateResidentAsync(command, ct);
        if (!result.Ok)
        {
            // El rechazo de una habitación o cama en una unidad de Centro de Día se muestra tal cual: no es que esté ocupada.
            var chosen = (location.RoomId is not null || location.PlaceId is not null)
                         && result.Error!.Message != ResidApp.Domain.Structure.CenterLayout.RoomUnitNotResidenceText;
            if (result.Error!.Message == ApplicationResultRunner.PlaceRequiredMessage)
            {
                ModelState.AddModelError(nameof(form.Ubicacion), result.Error.Message);
            }
            else
            {
                ModelState.AddModelError(string.Empty, chosen && result.Error.Code == ApplicationFailureCode.Conflict
                    ? "Esa cama ya está ocupada por otro residente. Elige otra o «Pendiente de asignar»."
                    : chosen && result.Error.Code == ApplicationFailureCode.InvalidInput
                        ? "La habitación o la cama elegida no está disponible en esa unidad. Elige otra o «Pendiente de asignar»."
                        : result.Error.Message);
            }
            await ShowActiveScopeAsync(ActiveProfileScopeCookie.Read(Request), ct);
            return View(form);
        }

        TempData["ResidentId"] = result.Value!.ResidentId.Value.ToString();
        return RedirectToAction(nameof(Confirmation));
    }

    public IActionResult Confirmation()
    {
        ViewBag.ResidentId = TempData["ResidentId"];
        return View();
    }

    /// <summary>Deja en la vista lo que depende del ámbito activo y devuelve las unidades. Una lectura que falla queda en null: no es lo mismo que no
    /// tener unidades, camas o permiso.</summary>
    private async Task<IReadOnlyList<ScopeUnit>?> ShowActiveScopeAsync(ActiveProfileScopeCookieValue? activeScope, CancellationToken ct)
    {
        ViewBag.AmbitoCentroNombre = activeScope?.CenterName;
        ViewBag.AmbitoPerfilLabel = activeScope is null ? null : SystemProfileDisplay.Label(activeScope.Profile);
        var result = activeScope is null
            ? null
            : await listUnits.ExecuteAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        var units = result is { Ok: true } ? result.Value : null;
        ViewBag.Unidades = units?.Select(u => new SelectListItem(u.Name, u.UnitId.Value.ToString())).ToList();
        var locations = activeScope is null
            ? null
            : await listLocations.ExecuteAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        ViewBag.Ubicaciones = locations is { Ok: true } ? locations.Value : null;
        // Misma regla que ResidentBaselinePolicy: Administración siempre; Enfermería solo con el permiso. Solo orienta:
        // el alta vuelve a autorizarse al guardarla.
        bool? canCreate = activeScope?.Profile == SystemProfile.Administracion;
        if (activeScope?.Profile == SystemProfile.Enfermeria)
        {
            var permissions = await listPermissions.ExecuteAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
            canCreate = permissions.Ok ? permissions.Value!.Contains(ProfilePermissions.ResidentIdentityCreate) : null;
        }

        ViewBag.PuedeDarDeAlta = canCreate;
        return units;
    }
}
