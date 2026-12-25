using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Modules;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;
using ResidApp.Domain.Platform;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Perfil de plataforma (script 0026): lista de centros y alta de un centro con su primera unidad y su primer administrador.
/// Ninguna pantalla muestra residentes ni contenido clínico. Traduce a PlatformApplicationService; la autorización no vive aquí.
/// </summary>
public sealed partial class PlataformaController(PlatformApplicationService service, IModuleSettings moduleSettings, TimeProvider clock, DocumentosCatalogo documents, CenterZoneCache zoneCache, CenterServiceTypeCache serviceTypeCache) : Controller
{
    public async Task<IActionResult> Index([FromServices] PlatformDashboardApplicationService dashboard, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var result = await service.ListCentersAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }

        // ADR 0015: los módulos que vencen pronto (o vencieron sin renovar) de todos los centros, para que nadie se quede sin el servicio por olvido.
        var expiring = await service.ListExpiringModulesAsync(Query(activeScope), ct);
        if (expiring.Ok || expiring.Error!.Code != ApplicationFailureCode.AccessDenied)
        {
            ViewData["Vencimientos"] = new PlatformExpiringModulesViewModel(expiring.Ok ? expiring.Value : null, CenterModuleRules.TodayInMadrid(clock.GetUtcNow()));
        }

        // Lo que requiere atención (panel de Plataforma «Servicio»). Sin acceso no se pinta el bloque: la lista de centros ya lo dice.
        if (result.Ok || result.Error!.Code != ApplicationFailureCode.AccessDenied)
        {
            var figures = await dashboard.ReadCentersAsync(Query(activeScope), ct);
            var invitations = await dashboard.ReadInvitationsAsync(Query(activeScope), ct);
            ViewData["Atencion"] = new PlatformAttentionViewModel(
                figures.Value, invitations.Value, ModulesPending: expiring.Ok && expiring.Value!.Count > 0, ModulesUnread: !expiring.Ok);
        }

        return View(result.Value ?? []);
    }

    public async Task<IActionResult> NuevoCentro(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(NuevoCentro)) });
        }

        return View(new NewCenterViewModel(new NewCenterFormModel { OperacionId = Guid.NewGuid() }, await ZonesAsync(activeScope, ct)));
    }

    /// <summary>Las zonas horarias que se ofrecen, o null si no se han podido leer: entonces no se ofrece ni el alta ni la corrección de la zona.</summary>
    private async Task<IReadOnlyList<CenterTimeZone>?> ZonesAsync(ActiveProfileScopeCookieValue activeScope, CancellationToken ct)
    {
        var result = await service.ListTimeZonesAsync(Query(activeScope), ct);
        return result.Ok ? result.Value : null;
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(CenterLogoForm.MaxRequestBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = CenterLogoForm.MaxRequestBytes)]
    public async Task<IActionResult> NuevoCentro([Bind(Prefix = "Form")] NewCenterFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        byte[]? logo = null;
        if (form.Logo is { Length: > 0 } file)
        {
            if (CenterLogoForm.TooLarge(file))
            {
                ModelState.AddModelError(string.Empty, CenterLogoForm.Invalid);
            }
            else
            {
                logo = await CenterLogoForm.ReadAsync(file, ct);
            }
        }

        if (!form.ConfirmoTipo)
        {
            ModelState.AddModelError("Form.ConfirmoTipo", "Marca la casilla para confirmar el tipo de servicio: no se podrá cambiar cuando el centro tenga personas.");
        }

        if (ModelState.IsValid)
        {
            var result = await service.CreateCenterAsync(new CreateCenterCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.OperacionId, null, form.NombreCentro,
                null, form.NombreUnidad, form.IdentificadorAdministrador, form.NombreAdministrador, logo, form.ZonaHoraria, form.TipoDeServicio), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Centro creado. Para que su administrador pueda entrar, pulsa «Administraciones y unidades» en ese centro y luego «Crear invitación de acceso o de recuperación».";
                return RedirectToAction(nameof(Index));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict =>
                    "Ya existe una cuenta con ese identificador de acceso. Cámbialo y vuelve a intentarlo.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa los datos: el identificador de acceso lleva de 3 a 200 caracteres sin espacios (letras, dígitos, «.», «_», «-» o «@») y los nombres son obligatorios." + (logo is null ? "" : " " + CenterLogoForm.Invalid),
                _ => result.Error.Message,
            });
        }

        return View(new NewCenterViewModel(form, await ZonesAsync(activeScope, ct)));
    }

    /// <summary>CJ, 2026-10-07 (administracion-ambito-familiares-cargos, 1.1): un centro con sus unidades y sus Administraciones, para marcar la
    /// principal y añadir unidades a una Administración. Sin residentes ni contenido clínico.</summary>
    public async Task<IActionResult> Centro(Guid centroId, [FromServices] IEnvironmentMarker environment, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Centro), new { centroId }) });
        }

        var result = await service.FindCenterAsync(new PlatformCenterQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId)), ct);
        if (!result.Ok)
        {
            if (result.Error!.Code != ApplicationFailureCode.AccessDenied)
            {
                const string unread = "No se ha podido cargar el centro. Vuelve a intentarlo.";
                // Si se venía de un cambio que había fallado, su aviso se mantiene.
                TempData["Error"] = TempData["Error"] is string pending ? $"{pending} {unread}" : unread;
            }

            return RedirectToAction(nameof(Index));
        }

        var modules = await service.ListCenterModulesAsync(new PlatformCenterQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId)), ct);
        var zone = await service.GetCenterTimeZoneAsync(new PlatformCenterQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId)), ct);
        if (zone.Ok)
        {
            ViewData["Zona"] = new PlatformCenterTimeZoneViewModel(centroId, zone.Value!, await ZonesAsync(activeScope, ct));
        }

        // Servicios y unidades (ADR 0020, B2): cada parte se lee por separado; la que no se pueda leer llega nula y la pantalla lo dice sin ofrecer sus acciones. La corrección de un error de alta del centro
        // (el tipo y su constancia) solo se lee con un servicio.
        var centerQuery = new PlatformCenterQuery(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId));
        var services = await service.GetCenterServicesAsync(centerQuery, ct);
        CenterServiceTypeState? singleState = null;
        if (services.Ok && services.Value!.Services.Count == 1)
        {
            var serviceType = await service.GetCenterServiceTypeAsync(centerQuery, ct);
            singleState = serviceType.Ok ? serviceType.Value : null;
        }

        var units = await service.GetCenterUnitsAsync(centerQuery, ct);
        ViewData["Servicios"] = new PlatformCenterServicesViewModel(
            centroId, services.Ok ? services.Value : null, singleState, units.Ok ? units.Value : null,
            result.Value!.Administrations.Any(administration => administration.IsPrincipal), Guid.NewGuid());

        ViewData["Modulos"] = new PlatformCenterModulesViewModel(
            centroId, modules.Ok ? modules.Value : null, CenterModules.All.Where(m => m.UsesThirdParty && !moduleSettings.IsThirdPartyConfigured(m.Code)).Select(m => m.Code).ToHashSet(),
            CenterModuleRules.TodayInMadrid(clock.GetUtcNow()), moduleSettings.ActivateAll && await environment.IsDevelopmentDatabaseAsync(ct));
        return View(result.Value);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> MarcarPrincipal(Guid centroId, Guid ambitoId, bool principal, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.SetAdministrationPrincipalAsync(new SetPlatformAdministrationPrincipalCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId), ambitoId, principal), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? (principal ? "Marcada como Administración principal." : "Ya no es Administración principal.")
            : (result.Error!.Code == ApplicationFailureCode.Conflict ? "Ese perfil ya estaba así. Revisa el centro." : result.Error.Message);
        return RedirectToAction(nameof(Centro), new { centroId });
    }

    /// <summary>ADR 0017, script 0113: corrige el tipo de servicio de un centro. Solo Plataforma, solo un error de alta y solo con el centro sin personas (lo comprueba la base de datos).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirTipoServicio(CenterServiceTypeFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca la casilla para confirmar la corrección del tipo de servicio.";
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        var result = await service.ChangeCenterServiceTypeAsync(new ChangeCenterServiceTypeCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.TipoDeServicio), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Tipo de servicio corregido. Queda en la auditoría del centro."
            : result.Error!.Message;
        if (result.Ok)
        {
            serviceTypeCache.Clear();
        }

        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    private const string RequesterUnconfirmedMessage = "Marca la casilla para confirmar que la petición viene de la dirección o de la Administración principal del centro.";

    /// <summary>ADR 0020, B2: añade un servicio al centro a petición suya. Solo Plataforma; la petición (canal y hora) y la casilla de confirmación son obligatorias, y la base lo comprueba todo otra vez.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnadirServicio(CenterServiceChangeFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca la casilla para confirmar que el centro ha pedido añadir el servicio.";
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        if (!form.ConfirmoSolicitante)
        {
            TempData["Error"] = RequesterUnconfirmedMessage;
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        var result = await service.AddCenterServiceAsync(new ChangeCenterServiceCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.Servicio, MadridInstant(form.SolicitudRecibidaEn), form.Canal), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Servicio añadido (referencia {result.Value}). En tu respuesta al centro, anota esa referencia y recuérdale que debe revisar su EIPD, su registro de actividades, la información a las personas atendidas y sus familias, y su contrato con ResidApp. Desde ahora solo Plataforma crea las unidades de este centro. Queda en la auditoría del centro."
            : result.Error!.Message;
        if (result.Ok)
        {
            serviceTypeCache.Clear();
        }

        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>ADR 0020, B2: da de baja un servicio del centro a petición suya (nunca el único ni con una unidad activa de él: lo comprueba la base).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuitarServicio(CenterServiceChangeFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca la casilla para confirmar que el centro ha pedido dar de baja el servicio.";
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        if (!form.ConfirmoSolicitante)
        {
            TempData["Error"] = RequesterUnconfirmedMessage;
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        var result = await service.RemoveCenterServiceAsync(new ChangeCenterServiceCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.Servicio, MadridInstant(form.SolicitudRecibidaEn), form.Canal), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Servicio dado de baja (referencia {result.Value}). Anota esa referencia en tu respuesta al centro. Queda en la auditoría del centro."
            : result.Error!.Message;
        if (result.Ok)
        {
            serviceTypeCache.Clear();
        }

        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>
    /// ADR 0020, B2: crea una unidad de un servicio del centro (solo con más de un servicio). El código se deriva del nombre. El identificador de la unidad lo trae el formulario: un reenvío no crea otra.
    /// La unidad no se concede a nadie: la Administración principal del centro la añade a sus unidades.
    /// </summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CrearUnidad(PlatformUnitFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca la casilla para confirmar que el centro ha pedido la unidad.";
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        if (!form.ConfirmoSolicitante)
        {
            TempData["Error"] = RequesterUnconfirmedMessage;
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        var result = await service.CreatePlatformUnitAsync(new CreatePlatformUnitCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.OperacionId, null, form.Nombre, form.Servicio,
            MadridInstant(form.SolicitudRecibidaEn), form.Canal), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Unidad creada (referencia {result.Value}). Nadie la tiene concedida todavía: avisa al centro para que su Administración principal la añada a sus unidades. Anota esa referencia en tu respuesta al centro."
            : result.Error!.Message;
        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>ADR 0020, B2: abre la corrección del tipo de <b>una</b> unidad; la base dice si se puede (nunca como columna de una lista).</summary>
    [HttpGet]
    public async Task<IActionResult> CorregirTipoUnidad(Guid centroId, Guid unidadId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(CorregirTipoUnidad), new { centroId, unidadId }) });
        }

        var result = await service.GetUnitTypeCorrectionAsync(new PlatformUnitQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId), unidadId), ct);
        if (!result.Ok)
        {
            // Lo que no se ha podido leer no se muestra como si no existiera: el aviso dice qué pasa y no se ofrece ninguna corrección.
            TempData["Error"] = result.Error!.Code == ApplicationFailureCode.Unavailable
                ? "No se ha podido cargar la unidad. Vuelve a intentarlo."
                : result.Error.Message;
            return RedirectToAction(nameof(Centro), new { centroId });
        }

        return View(new PlatformUnitTypeViewModel(centroId, result.Value!));
    }

    /// <summary>ADR 0020, B2: corrige el tipo de una unidad que nunca ha tenido personas (error de alta, sin petición del centro). La base lo comprueba todo otra vez.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirTipoUnidad(UnitTypeFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca la casilla para confirmar la corrección del tipo de la unidad.";
            return RedirectToAction(nameof(CorregirTipoUnidad), new { centroId = form.CentroId, unidadId = form.UnidadId });
        }

        var result = await service.CorrectUnitTypeAsync(new CorrectUnitTypeCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.UnidadId, form.TipoDeServicio), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Tipo de la unidad corregido. Queda en la auditoría del centro."
            : result.Error!.Message;
        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>Script 0109: corrige la zona horaria de un centro. Solo Plataforma, con un motivo de lista cerrada y habiendo visto (y confirmado) lo que se ve afectado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CambiarZona(CenterTimeZoneFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (!form.Confirmo)
        {
            TempData["Error"] = "Marca que has visto lo que se ve afectado para confirmar el cambio de zona.";
            return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
        }

        var result = await service.ChangeCenterTimeZoneAsync(new ChangeCenterTimeZoneCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.ZonaHoraria, form.Motivo,
            new CenterTimeZoneImpact(form.FranjasVistas, form.CitasVistas)), ct);
        if (result.Ok)
        {
            // Este servidor deja de usar la zona vieja enseguida; otro servidor, en cuanto caduque su caché (30 segundos).
            zoneCache.Clear();
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Zona horaria cambiada. Queda en la auditoría del centro. Las pantallas del centro ya muestran las horas en la zona nueva."
            : result.Error!.Message;
        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>ADR 0015: activa o renueva un módulo en un centro, a petición del centro. Las condiciones de la ficha se marcan una a una y han de estar todas.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ActivarModulo(ModuleChangeFormModel form, CancellationToken ct) => ChangeModuleAsync(form, enable: true, ct);

    /// <summary>ADR 0015: apaga un módulo en un centro, a petición del centro y con efecto inmediato; el motivo es de una lista cerrada.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public Task<IActionResult> ApagarModulo(ModuleChangeFormModel form, CancellationToken ct) => ChangeModuleAsync(form, enable: false, ct);

    private async Task<IActionResult> ChangeModuleAsync(ModuleChangeFormModel form, bool enable, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var module = CenterModules.Find(form.ModuloCodigo);
        var allConditions = module is not null && module.PrivacyConditions.All(code => form.Condiciones.Contains(code));
        var result = await service.ChangeCenterModuleAsync(new ChangeCenterModuleCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(form.CentroId), form.ModuloCodigo, enable, form.VigenteDesde, form.VigenteHasta,
            form.ReferenciaAnexo, form.VersionAnexo, allConditions, form.MotivoBaja, MadridInstant(form.SolicitudRecibidaEn), form.Canal), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"{(enable ? "Módulo activado" : "Módulo apagado")} (referencia {result.Value}). Anota esa referencia en tu respuesta al centro. Queda en la auditoría del centro; avisa por escrito a su persona autorizada."
            : result.Error!.Message;
        return RedirectToAction(nameof(Centro), new { centroId = form.CentroId });
    }

    /// <summary>La hora local de Madrid de un campo datetime-local, como instante.</summary>
    private static DateTimeOffset? MadridInstant(DateTime? local)
    {
        if (local is null)
        {
            return null;
        }

        // Una hora de otro siglo (año 0001) no cabe en un instante con desfase: se entrega como una fecha antigua, que el dominio rechaza con su mensaje, en vez de un 500.
        if (local.Value.Year < 2000)
        {
            return DateTimeOffset.UnixEpoch;
        }

        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        var unspecified = DateTime.SpecifyKind(local.Value, DateTimeKind.Unspecified);
        return new DateTimeOffset(unspecified, madrid.GetUtcOffset(unspecified));
    }

    /// <summary>ADR 0007, I2: la invitación de acceso (o de recuperación, si ya tiene contraseña) de una cuenta de Administración del
    /// centro. La hoja con el token se enseña en la respuesta, una sola vez.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> Invitacion(Guid centroId, Guid ambitoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.IssueAdministratorInvitationAsync(new PlatformAdministrationCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId), ambitoId), ct);
        if (!result.Ok)
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "Esa cuenta tiene perfiles vigentes en otros centros: no se le entrega desde aquí.",
                ApplicationFailureCode.Conflict => "La cuenta está suspendida.",
                _ => result.Error.Message,
            };
            return RedirectToAction(nameof(Centro), new { centroId });
        }

        Response.Headers.CacheControl = "no-store";
        var issued = result.Value!;
        return View("HojaInvitacion", new HojaInvitacionViewModel(
            issued.Details.Kind, issued.Details.Subject, issued.Details.DisplayName, issued.Details.CenterName, issued.Details.ExpiresAt,
            Url.Action("Invitacion", "Acceso", new { id = issued.Token }, Request.Scheme)!, Url.Action(nameof(Centro), new { centroId })!,
            issued.Details.Services));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnadirUnidad(Guid centroId, Guid ambitoId, Guid unidadId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.AddUnitToAdministrationAsync(new AddUnitToAdministrationCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), CenterId.From(centroId), ambitoId, UnitId.From(unidadId)), ct);
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Unidad añadida al ámbito de esa Administración. Queda en la auditoría."
            : (result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => "Esa Administración ya tiene la unidad.",
                ApplicationFailureCode.InvalidInput => "Esa unidad no existe o no está activa en el centro.",
                _ => result.Error.Message,
            });
        return RedirectToAction(nameof(Centro), new { centroId });
    }

    /// <summary>ADR 0007, I2b: las cuentas con perfiles en varios centros. Ninguna Administración las suspende ni les entrega invitaciones
    /// (cada una solo retira su propio perfil): lo hace la plataforma, con su soporte.</summary>
    public async Task<IActionResult> Cuentas(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Cuentas)) });
        }

        var result = await service.ListMultiCenterAccountsAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }

        return View(new PlatformMultiCenterAccountsViewModel(result.Value ?? []));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> InvitacionCuenta(Guid cuentaId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.IssueMultiCenterInvitationAsync(new PlatformAccountCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId)), ct);
        if (!result.Ok)
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "Esa cuenta ya no tiene perfiles en varios centros, o es la tuya.",
                ApplicationFailureCode.Conflict => "La cuenta está suspendida.",
                _ => result.Error.Message,
            };
            return RedirectToAction(nameof(Cuentas));
        }

        Response.Headers.CacheControl = "no-store";
        var issued = result.Value!;
        return View("HojaInvitacion", new HojaInvitacionViewModel(
            issued.Details.Kind, issued.Details.Subject, issued.Details.DisplayName, issued.Details.CenterName, issued.Details.ExpiresAt,
            Url.Action("Invitacion", "Acceso", new { id = issued.Token }, Request.Scheme)!, Url.Action(nameof(Cuentas))!,
            issued.Details.Services));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EstadoCuenta(Guid cuentaId, AccountStatus estado, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.ChangeMultiCenterAccountStatusAsync(new PlatformAccountCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId)), estado, ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = estado == AccountStatus.Suspended
                ? "Cuenta suspendida en todos sus centros: no podrá entrar hasta que la reactives."
                : "Cuenta reactivada.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "Esa cuenta ya no tiene perfiles en varios centros, o es la tuya.",
                ApplicationFailureCode.Conflict => "La cuenta ya estaba en ese estado.",
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(nameof(Cuentas));
    }

    private static PlatformQuery Query(ActiveProfileScopeCookieValue activeScope) =>
        new(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId));
}
