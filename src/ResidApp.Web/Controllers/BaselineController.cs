using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Authorization;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Cableado de los otros dos casos de uso ya construidos del vertical Residente/Basal: firma de basal y
/// lectura auditada para Dirección Clínica. La firma ya no tiene pantalla propia: se firma desde
/// EnfermeriaBasal/Confirmar (Enfermería y Medicina), que envía aquí el borrador en campos ocultos; un fallo
/// vuelve a esa confirmación con el mensaje.
/// </summary>
public sealed class BaselineController(
    ResidentBaselineApplicationService service, DireccionApplicationService direccionService, ClinicalAccessDeclarations declarations,
    DownloadDirectionReferralReport downloadReferral) : Controller
{
    public IActionResult Sign() => BackToResidents();

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Sign(SignBaselineFormModel form, CancellationToken ct)
    {
        // Los campos los rellena la confirmación: si faltan, la petición no viene de ella.
        if (!ModelState.IsValid)
        {
            return BackToResidents();
        }

        var command = new SignBaselineCommand(
            form.AmbitoPerfilId!.Value, CenterId.From(form.CentroId!.Value), ResidentId.From(form.ResidenteId!.Value),
            BaselineDraftId.From(form.BorradorId!.Value), form.RevisionBorradorEsperada, form.OperacionId);

        var result = await service.SignBaselineAsync(command, ct);
        if (!result.Ok)
        {
            TempData["Error"] = result.Error!.Message;
            TempData["BasalVistoHasta"] = form.VistoHasta?.ToString(CultureInfo.InvariantCulture);
            return RedirectToAction("Confirmar", "EnfermeriaBasal", new { residenteId = form.ResidenteId });
        }

        ViewBag.VersionNumber = result.Value!.VersionNumber;
        ViewBag.ResidenteId = form.ResidenteId;
        return View("Signed");
    }

    /// <summary>Con <paramref name="residenteId"/> (el enlace «Consultar otro recurso de este residente») la pantalla sabe si
    /// ya hay una declaración vigente para él y, entonces, no vuelve a pedir finalidad ni justificación.</summary>
    public async Task<IActionResult> Direction(Guid? residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Direction)) });
        }

        await ShowResidentsAsync(activeScope, ct);
        var form = new DirectionBaselineQueryModel { OperacionId = Guid.NewGuid(), ResidenteId = residenteId };
        var found = residenteId is { } id ? await FindDeclarationAsync(activeScope, id, ct) : (Declaration: null, Unread: false);
        ViewBag.Declaracion = found.Declaration;
        if (found.Unread)
        {
            DeclarationUnread();
        }

        return View(form);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Direction(DirectionBaselineQueryModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Direction)) });
        }

        var found = form.ResidenteId is { } residentGuid ? await FindDeclarationAsync(activeScope, residentGuid, ct) : (Declaration: null, Unread: false);
        if (found.Unread)
        {
            // Sin poder leer la declaración no se sabe si hay una vigente: pedir otra y registrarla sustituiría lo que no se ha podido leer.
            DeclarationUnread("No se ha podido comprobar la declaración de acceso de este residente, así que no se ha hecho la consulta. Vuelve a intentarlo.");
            await ShowResidentsAsync(activeScope, ct);
            ViewBag.Declaracion = null;
            return View(form);
        }

        var declaration = found.Declaration;
        if (declaration is null)
        {
            // Sin declaración vigente para este residente hay que declarar finalidad y justificación (CJ, 2026-10-06). Los botones de tramo de la línea temporal no las
            // reenvían: si la declaración caducó con la página abierta, se dice y se declara de nuevo.
            if (form.Semana is not null || form.Todo)
            {
                ModelState.AddModelError(string.Empty, "La declaración de acceso de este residente ya no está vigente. Indica de nuevo la finalidad y la justificación.");
            }
            if (!EnumCode.TryParseCode<ClinicalDetailAccessPurpose>(form.Proposito ?? string.Empty, out _))
            {
                ModelState.AddModelError(nameof(form.Proposito), "Elige la finalidad del acceso.");
            }
            if (string.IsNullOrWhiteSpace(form.Justificacion))
            {
                ModelState.AddModelError(nameof(form.Justificacion), "Escribe una justificación breve del acceso.");
            }
        }

        if (!ModelState.IsValid)
        {
            NewOperation(form);
            await ShowResidentsAsync(activeScope, ct);
            ViewBag.Declaracion = declaration;
            return View(form);
        }

        var command = new ReadDirectionBaselineCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId!.Value),
            form.TipoRecurso, form.Proposito, form.OperacionId, form.Justificacion, declaration?.Id);

        var result = await service.ReadDirectionBaselineAsync(command, ct);
        if (!result.Ok)
        {
            // Conflicto: la declaración terminó mientras tanto, o se ha reenviado una consulta (al recargar la página) cuya declaración ya no vale.
            if (result.Error!.Code == ApplicationFailureCode.Conflict)
            {
                NewOperation(form);
            }
            ModelState.AddModelError(string.Empty, result.Error.Code switch
            {
                ApplicationFailureCode.Conflict =>
                    "La declaración de acceso de este residente ya no está vigente. Indica de nuevo la finalidad y la justificación.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa la justificación: es obligatoria y admite hasta 300 caracteres.",
                _ => result.Error.Message,
            });
            await ShowResidentsAsync(activeScope, ct);
            ViewBag.Declaracion = null;
            return View(form);
        }

        // La declaración nueva se identifica con el OperacionId de esta lectura: se recuerda para el resto de pantallas del residente.
        if (declaration is null)
        {
            ClinicalAccessDeclarationCookie.Write(Response, form.OperacionId);
        }
        ViewBag.Headers = result.Value!.Headers;
        ViewBag.Content = result.Value.Content;
        ViewBag.Timeline = result.Value.Timeline;
        ViewBag.ClosedEvents = result.Value.ClosedEvents;
        ViewBag.Amendments = result.Value.Amendments;
        ViewBag.Traceability = result.Value.Traceability;
        ViewBag.ReferralReports = result.Value.ReferralReports;
        if (declaration is null)
        {
            var created = await FindDeclarationAsync(activeScope, form.ResidenteId!.Value, ct, form.OperacionId);
            ViewBag.Declaracion = created.Declaration;
            ViewBag.DeclaracionSinLeer = created.Unread;
        }
        else
        {
            ViewBag.Declaracion = declaration;
        }

        return View("DirectionResult", form);
    }

    /// <summary>DIR-12: el PDF firmado de un informe de derivación de un residente del ámbito. Exige la declaración de acceso vigente de ese
    /// residente (la que crea cualquier lectura del residente); cada descarga queda auditada. Si falla, vuelve a la consulta del residente.</summary>
    public async Task<IActionResult> InformeDerivacion(Guid residenteId, Guid eventoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Direction), new { residenteId }) });
        }

        var declarationId = ClinicalAccessDeclarationCookie.Read(Request);
        var result = declarationId is null
            ? null
            : await downloadReferral.ExecuteAsync(new DownloadDirectionReferralReportCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), eventoId, declarationId.Value), ct);
        if (result is null || !result.Ok)
        {
            TempData["Error"] = "No se ha podido abrir el informe. Si la declaración de acceso de este residente ha caducado, indica de nuevo la finalidad y la justificación.";
            return RedirectToAction(nameof(Direction), new { residenteId });
        }
        return File(result.Value!.Content, "application/pdf", ReferralDisplay.FileName(result.Value.SignedAt));
    }

    /// <summary>La declaración vigente para este residente, según la cookie (o el id indicado, recién creado); Declaration es null si no hay.
    /// Unread: no se ha podido leer, que no es lo mismo que «no hay».</summary>
    private async Task<(ClinicalAccessDeclaration? Declaration, bool Unread)> FindDeclarationAsync(
        ActiveProfileScopeCookieValue activeScope, Guid residentId, CancellationToken ct, Guid? declarationId = null)
    {
        var id = declarationId ?? ClinicalAccessDeclarationCookie.Read(Request);
        if (id is null)
        {
            return (null, false);
        }
        var result = await declarations.FindActiveAsync(activeScope.ProfileScopeId, ResidentId.From(residentId), id.Value, ct);
        return (result.Ok ? result.Value : null, !result.Ok);
    }

    /// <summary>El formulario que vuelve a salir es otra operación: la suya puede haberse usado ya (al recargar una consulta).</summary>
    private void NewOperation(DirectionBaselineQueryModel form)
    {
        ModelState.Remove(nameof(form.OperacionId));
        form.OperacionId = Guid.NewGuid();
    }

    private void DeclarationUnread(string message = "No se ha podido comprobar la declaración de acceso de este residente. Vuelve a intentarlo.")
    {
        ViewBag.DeclaracionSinLeer = true;
        ModelState.AddModelError(string.Empty, message);
    }

    private async Task ShowResidentsAsync(ActiveProfileScopeCookieValue activeScope, CancellationToken ct)
    {
        ViewBag.AmbitoCentroNombre = activeScope.CenterName;
        ViewBag.AmbitoPerfilLabel = SystemProfileDisplay.Label(activeScope.Profile);
        var result = await direccionService.ListResidentsAsync(
            new SupervisionQuery(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId)), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }
        ViewBag.Residentes = result.Value ?? [];
        ViewBag.ResidentesSinLeer = !result.Ok;
    }

    private IActionResult BackToResidents() =>
        RedirectToAction("Residentes", BaselineModuleDisplay.ProfileController(Request));
}
