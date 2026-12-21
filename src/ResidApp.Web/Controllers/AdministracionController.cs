using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Families;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vertical Administración, bloque 1 (historia 1): ADM-01 (inicio), ADM-02 (lista de residentes del ámbito) y ADM-03
/// (ficha administrativa con historial de ubicación y corrección de identidad). Bloque 2: familiares, autorizaciones y
/// contacto urgente. Bloque 3 (historia 4, 0023): ADM-12 y ADM-13, cuentas profesionales con sus perfiles, unidades y
/// residentes de Auxiliar. Ninguna pantalla muestra basal, Barthel ni contenido clínico. Traduce a
/// AdministracionApplicationService; la autorización no vive aquí. [Authorize] repite, para todas sus acciones (también las de los ficheros parciales),
/// lo que ya exige la política global (sesión iniciada) para que CodeQL lo vea; el permiso lo comprueba cada caso de uso.
/// </summary>
[Authorize]
public sealed partial class AdministracionController(
    AdministracionApplicationService service, ResidentTransferApplicationService transfers, ResidentStatusApplicationService statuses,
    ListActiveScopeUnits listUnits,
    ListActiveScopeLocations listLocations, AdministracionEstructuraApplicationService estructura,
    AdministracionTurnosApplicationService turnos, AdministrationScopeApplicationService scopeAdmin,
    FamilyCommunicationPublicationApplicationService familyCommunications, FamilyCommunicationScheduleApplicationService communicationSchedule,
    AppointmentServiceApplicationService appointmentService, AppointmentRequestsApplicationService appointmentRequests,
    AdministrationOverviewApplicationService overview, AdministracionIntercambioApplicationService intercambio,
    AdministracionCentroApplicationService centro, ResidentPhotoApplicationService photos,
    AdministracionOrganigramaApplicationService organigrama, Microsoft.Extensions.Options.IOptions<PrivacidadOptions> privacidad,
    ExternalAppointmentsApplicationService externalAppointments, ExternalAppointmentFamilySettingsApplicationService externalFamily,
    AttendanceApplicationService attendance, ReturnHomeApplicationService returnHome, AttendanceRectificationApplicationService rectification) : Controller
{
    /// <summary>Quien no tiene activo el perfil de Administración no ve estas pantallas: se le lleva a su inicio, en vez de enseñarle una pantalla
    /// vacía con un aviso. Solo orienta (la cookie del ámbito no está firmada): cada caso de uso vuelve a autorizar. Los envíos (POST) pasan,
    /// para que respondan con su propio mensaje.</summary>
    public override void OnActionExecuting(ActionExecutingContext context)
    {
        if (HttpMethods.IsGet(Request.Method) && ActiveProfileScopeCookie.Read(Request) is { } scope && scope.Profile != SystemProfile.Administracion)
        {
            context.Result = RedirectToAction("Index", "Home");
        }

        base.OnActionExecuting(context);
    }

    /// <summary>
    /// Habitaciones y plazas solo existen en las unidades de residencia (ADR 0020, punto 22). Con los dos servicios, `SoloResidencia` deja pasar al centro (tiene Residencia) y aquí se comprueba la unidad
    /// de la petición, con su tipo leído de la base: una unidad de Centro de Día, o una cuyo tipo no se ha podido leer, no abre ni cambia nada, aunque la dirección se escriba a mano. Con un solo
    /// servicio no hace falta: lo decide `SoloResidencia`.
    /// </summary>
    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        if (context.ActionDescriptor.EndpointMetadata.OfType<SoloResidenciaAttribute>().Any()
            && CurrentCenterService.Offers(CenterServiceType.Residencia) && CurrentCenterService.Offers(CenterServiceType.CentroDeDia)
            && ActiveProfileScopeCookie.Read(Request) is { } scope && UnitIdOf(context) is { } unitId)
        {
            var units = await estructura.ListStructureUnitsAsync(Query(scope), context.HttpContext.RequestAborted);
            var unit = units.Ok ? units.Value!.FirstOrDefault(u => u.UnitId.Value == unitId) : null;
            if (!units.Ok || unit is not null && unit.Service != CenterServiceType.Residencia)
            {
                TempData["Error"] = !units.Ok ? "No se ha podido comprobar de qué servicio es la unidad, así que no se abre ni se guarda nada. Vuelve a intentarlo." : SoloResidenciaAttribute.AvisoUnidad;
                context.Result = RedirectToAction(nameof(Estructura));
                return;
            }
        }

        await base.OnActionExecutionAsync(context, next);
    }

    /// <summary>La unidad a la que se refiere la petición de habitaciones y plazas: el argumento `unidadId` o la propiedad `UnidadId` del formulario.</summary>
    private static Guid? UnitIdOf(ActionExecutingContext context)
    {
        foreach (var argument in context.ActionArguments)
        {
            if (argument is { Key: "unidadId", Value: Guid id })
            {
                return id;
            }

            if (argument.Value?.GetType().GetProperty("UnidadId")?.GetValue(argument.Value) is Guid formId)
            {
                return formId;
            }
        }

        return null;
    }

    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var result = await service.ListResidentsAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }

        var accounts = await service.ListAccountsAsync(Query(activeScope), ct);
        // El bloque «Requiere atención» es un añadido: si alguna de sus lecturas falla, el inicio sigue y el bloque dice qué falta.
        var attention = await overview.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        var communications = await familyCommunications.ListAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        // Los avisos de citas externas son un añadido: si alguna de sus lecturas falla, el inicio sigue y lo dice en su bloque.
        var uncovered = await externalAppointments.ListUncoveredAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        // De esas citas, las que alguien de la familia ha ofrecido y el personal aún no ha confirmado (PR 6): siguen en la lista, marcadas como «ofrecido, sin confirmar».
        var offered = uncovered.Ok && uncovered.Value!.Count > 0
            ? await externalFamily.ListOfferedAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), [.. uncovered.Value.Select(u => u.Id)], ct)
            : null;
        var overdueExternal = await externalAppointments.ListOverdueAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), null, ct);
        var discharged = await statuses.ListDischargedAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        var today = CenterTime.Today;
        return View(new AdministracionInicioViewModel(
            result.Ok ? result.Value!.Count : null, accounts.Ok ? accounts.Value!.Count : null, attention.Value,
            communications.Ok ? AdministrationCommunicationsSummary.From(communications.Value!, DateTimeOffset.UtcNow) : null,
            accounts.Ok ? accounts.Value!.Count(ProfessionalAccountAttention.NeedsReview) : null,
            uncovered.Ok ? uncovered.Value : null, externalAppointments.TodayAtCenter(), overdueExternal.Ok ? overdueExternal.Value : null,
            offered is { Ok: true } ? offered.Value : null,
            accounts.Ok ? accounts.Value!.Count(ProfessionalAccountAttention.HasOpenInvitation) : null,
            accounts.Ok ? accounts.Value!.Count(a => ProfessionalAccountAttention.HasExpiredInvitation(a, DateTimeOffset.UtcNow)) : 0,
            discharged.Ok ? discharged.Value!.Count(r => ResidentDischarge.RetentionStatus(r.RetainUntil, today) != ResidentRetentionStatus.Vigente) : null,
            offered is { Ok: false }));
    }

    public async Task<IActionResult> Residentes(AdministrativeResidentFilter filtro, CancellationToken ct)
    {
        // ADM-02: un valor del filtro mal formado en la URL se ignora (queda sin filtrar), no se muestra como error.
        ModelState.Clear();
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Request.Path + Request.QueryString });
        }

        var today = CenterTime.Today;
        var result = await service.ListResidentsAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, ReadFailure(result.Error!, "No se han podido cargar los residentes. Vuelve a intentarlo."));
            return View(AdministrativeResidentListViewModel.From([], filtro, today));
        }

        // El filtro «Servicio» sale si el ámbito tiene unidades de más de un servicio (ADR 0020, punto 21); si no se han podido leer, se avisa.
        var scopeUnits = await listUnits.ExecuteAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        IReadOnlyList<CenterServiceType>? scopeServices = null;
        if (scopeUnits.Ok)
        {
            scopeServices = ResidentListViewModel.ServicesOf(scopeUnits.Value!);
        }
        else
        {
            ModelState.AddModelError(string.Empty, ReadFailure(scopeUnits.Error!, "No se han podido comprobar los servicios de tu ámbito, así que puede faltar el filtro «Servicio». Vuelve a intentarlo."));
        }

        // Los motivos de atención solo se leen si se filtra por uno.
        IReadOnlyList<ResidentAttention>? attention = null;
        if (filtro.Atencion is not null)
        {
            var flagged = await service.ListResidentAttentionAsync(Query(activeScope), today, ct);
            if (!flagged.Ok)
            {
                ModelState.AddModelError(string.Empty, ReadFailure(flagged.Error!, "No se ha podido comprobar qué residentes requieren atención. Vuelve a intentarlo."));
                return View(AdministrativeResidentListViewModel.From(result.Value!, filtro, today, scopeServices: scopeServices));
            }

            attention = flagged.Value;
        }

        return View(AdministrativeResidentListViewModel.From(result.Value!, filtro, today, attention, scopeServices));
    }

    /// <summary>ADM-03: si el residente no existe o no está en el ámbito, se vuelve a la lista sin distinguir el motivo.</summary>
    public async Task<IActionResult> Residente(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Residente), new { residenteId }) });
        }

        var result = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId)), ct);
        if (!result.Ok)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var suspension = await statuses.FindSuspensionAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        var photo = await photos.ReadEditorAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), ct);
        return View(new AdministrativeResidentViewModel(result.Value!, CenterTime.Today, suspension.Value, photo.Value, SuspensionUnread: !suspension.Ok, OffersRectification: await OffersRectificationAsync(activeScope, ct)));
    }

    public async Task<IActionResult> CorregirIdentidad(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(CorregirIdentidad), new { residenteId }) });
        }

        var result = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId)), ct);
        if (!result.Ok)
        {
            return RedirectToAction(nameof(Residentes));
        }

        var resident = result.Value!.Resident;
        return View(new CorrectIdentityViewModel(resident, new CorrectIdentityFormModel
        {
            ResidenteId = residenteId,
            CorreccionesEsperadas = result.Value.Corrections.Count,
            NombreVisible = resident.DisplayName,
            FechaNacimiento = resident.BirthDate,
            SexoDocumentado = resident.DocumentedSex,
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> CorregirIdentidad([Bind(Prefix = "Form")] CorrectIdentityFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var centerId = CenterId.From(activeScope.CenterId);
        var residentId = ResidentId.From(form.ResidenteId);
        var current = await service.FindResidentAsync(new FindAdministrativeResidentQuery(activeScope.ProfileScopeId, centerId, residentId), ct);
        if (!current.Ok)
        {
            return RedirectToAction(nameof(Residentes));
        }

        if (ModelState.IsValid)
        {
            var result = await service.CorrectIdentityAsync(new CorrectResidentIdentityCommand(
                activeScope.ProfileScopeId, centerId, residentId, form.NombreVisible, form.FechaNacimiento!.Value,
                form.SexoDocumentado, form.Motivo, form.CorreccionesEsperadas), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Identidad corregida.";
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict =>
                    "La identidad ha cambiado desde que abriste el formulario. Revisa los datos vigentes y, si hace falta, vuelve a enviar la corrección.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa los datos: el nombre no puede quedar vacío, la fecha de nacimiento no puede ser futura, el motivo es obligatorio y algo tiene que cambiar.",
                _ => result.Error.Message,
            });
            if (result.Error.Code == ApplicationFailureCode.Conflict)
            {
                // La ficha se muestra ya actualizada y lo escrito se conserva; el siguiente envío parte de la corrección vigente.
                form.CorreccionesEsperadas = current.Value!.Corrections.Count;
            }
        }

        return View(new CorrectIdentityViewModel(current.Value!.Resident, form));
    }

    /// <summary>ADM-09 (0022): añadir un familiar. No abre su autorización (FAM-01).</summary>
    public async Task<IActionResult> AnadirFamiliar(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(AnadirFamiliar), new { residenteId }) });
        }

        var detail = await FindAsync(activeScope, residenteId, ct);
        return detail is null
            ? RedirectToAction(nameof(Residentes))
            : View("Familiar", new FamilyMemberViewModel(detail.Resident, new FamilyMemberFormModel
            {
                ResidenteId = residenteId,
                OperacionId = Guid.NewGuid(),
            }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AnadirFamiliar([Bind(Prefix = "Form")] FamilyMemberFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var detail = await FindAsync(activeScope, form.ResidenteId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        if (form.ConfirmarCorreo && string.IsNullOrWhiteSpace(form.Correo))
        {
            ModelState.AddModelError("Form.Correo", "Escribe el correo para poder confirmarlo.");
        }

        if (ModelState.IsValid)
        {
            var result = await service.AddFamilyMemberAsync(new AddFamilyMemberCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.OperacionId,
                form.NombreVisible, form.Relacion, form.Telefono, form.Correo, form.Referente, form.TutorLegal, form.ConfirmarCorreo), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Familiar añadido. No tiene autorización de acceso hasta que la abras y la actives.";
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, FamilyMemberError(result.Error!, editing: false));
        }

        return View("Familiar", new FamilyMemberViewModel(detail.Resident, form));
    }

    /// <summary>Vincular a este residente un familiar que ya existe en el centro (CJ, 2026-10-10: se busca por nombre o teléfono entre todos los
    /// familiares del centro, no solo los de las unidades del ámbito). No abre su autorización (FAM-01).</summary>
    public async Task<IActionResult> VincularFamiliar(Guid residenteId, string? q, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(VincularFamiliar), new { residenteId }) });
        }

        var detail = await FindAsync(activeScope, residenteId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        return View(new LinkFamilyViewModel(
            detail.Resident, await LinkableFamilyAsync(activeScope, residenteId, q, ct),
            new LinkFamilyFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid(), Q = q }, q));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> VincularFamiliar([Bind(Prefix = "Form")] LinkFamilyFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var detail = await FindAsync(activeScope, form.ResidenteId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        if (ModelState.IsValid)
        {
            var result = await service.LinkFamilyMemberAsync(new LinkFamilyMemberCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.OperacionId,
                form.FamiliarId!.Value, form.Relacion), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Familiar vinculado. No tiene autorización de acceso hasta que la abras y la actives.";
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "Escribe la relación con el residente (hasta 100 caracteres).",
                ApplicationFailureCode.Conflict => "Ese familiar ya está vinculado a este residente.",
                ApplicationFailureCode.AccessDenied => "Ese familiar ya no está disponible. Búscalo de nuevo.",
                _ => result.Error.Message,
            });
        }

        return View(new LinkFamilyViewModel(detail.Resident, await LinkableFamilyAsync(activeScope, form.ResidenteId, form.Q, ct), form, form.Q));
    }

    /// <summary>Los familiares del centro que coinciden, o null si no se ha podido buscar (no es lo mismo que no encontrar a nadie).</summary>
    private async Task<IReadOnlyList<LinkableFamilyMember>?> LinkableFamilyAsync(
        ActiveProfileScopeCookieValue activeScope, Guid residenteId, string? search, CancellationToken ct)
    {
        var result = await service.ListLinkableFamilyAsync(new LinkableFamilyQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), search), ct);
        return result.Ok ? result.Value : null;
    }

    /// <summary>ADM-08 (0022): editar nombre, relación, teléfono y correo de un familiar del residente.</summary>
    public async Task<IActionResult> EditarFamiliar(Guid residenteId, Guid vinculoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(EditarFamiliar), new { residenteId, vinculoId }) });
        }

        var detail = await FindAsync(activeScope, residenteId, ct);
        var member = detail?.Family.FirstOrDefault(f => f.LinkId == vinculoId);
        if (member is null)
        {
            return detail is null ? RedirectToAction(nameof(Residentes)) : RedirectToAction(nameof(Residente), new { residenteId });
        }

        if (member.IsAnonymized)
        {
            TempData["Mensaje"] = "Este familiar está anonimizado: ya no se puede cambiar.";
            return RedirectToAction(nameof(Residente), new { residenteId });
        }

        return View("Familiar", new FamilyMemberViewModel(
            detail!.Resident, EditForm(residenteId, member), member.OtherResidentLinks, member.EmailConfirmedAt, member.PortalAccount is not null,
            member.NoticesOptOutAt));
    }

    /// <summary>El formulario de edición con los datos actuales del familiar y su versión (ver FamilyMemberData.Version).</summary>
    private static FamilyMemberFormModel EditForm(Guid residenteId, ResidentFamilyMember member) => new()
    {
        ResidenteId = residenteId,
        VinculoId = member.LinkId,
        Version = new FamilyMemberData(member.DisplayName, member.Relationship, member.Phone, member.Email, member.IsReferent, member.IsLegalGuardian).Version,
        NombreVisible = member.DisplayName,
        Relacion = member.Relationship,
        Telefono = member.Phone,
        Correo = member.Email,
        Referente = member.IsReferent,
        TutorLegal = member.IsLegalGuardian,
    };

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EditarFamiliar([Bind(Prefix = "Form")] FamilyMemberFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var detail = await FindAsync(activeScope, form.ResidenteId, ct);
        if (detail is null || form.VinculoId is not { } linkId)
        {
            return RedirectToAction(nameof(Residentes));
        }

        if (form.ConfirmarCorreo && string.IsNullOrWhiteSpace(form.Correo))
        {
            ModelState.AddModelError("Form.Correo", "Escribe el correo para poder confirmarlo.");
        }

        if (ModelState.IsValid)
        {
            var result = await service.UpdateFamilyMemberAsync(new UpdateFamilyMemberCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), linkId,
                form.NombreVisible, form.Relacion, form.Telefono, form.Correo, form.Version ?? string.Empty, form.Referente, form.TutorLegal, form.ConfirmarCorreo), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = FamilyMemberSavedMessage(result.Value, removed: string.IsNullOrWhiteSpace(form.Correo));
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            if (result.Error!.Code == ApplicationFailureCode.AccessDenied)
            {
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            if (result.Error.Code == ApplicationFailureCode.Conflict)
            {
                // Otra persona cambió al familiar mientras se editaba: se enseñan los datos actuales y se pide revisarlos.
                var fresh = await FindAsync(activeScope, form.ResidenteId, ct);
                var current = fresh?.Family.FirstOrDefault(f => f.LinkId == linkId);
                if (fresh is null || current is null)
                {
                    return RedirectToAction(nameof(Residentes));
                }

                ModelState.Clear();
                ModelState.AddModelError(string.Empty,
                    "Otra persona ha cambiado los datos de este familiar mientras los editabas. Aquí tienes los datos actuales: revísalos y vuelve a guardar si aún hace falta.");
                return View("Familiar", new FamilyMemberViewModel(
                    fresh.Resident, EditForm(form.ResidenteId, current), current.OtherResidentLinks, current.EmailConfirmedAt, current.PortalAccount is not null,
                    current.NoticesOptOutAt));
            }

            ModelState.AddModelError(string.Empty, FamilyMemberError(result.Error, editing: true));
        }

        var shown = detail.Family.FirstOrDefault(f => f.LinkId == linkId);
        return View("Familiar", new FamilyMemberViewModel(
            detail.Resident, form, shown?.OtherResidentLinks ?? 0, shown?.EmailConfirmedAt, shown?.PortalAccount is not null, shown?.NoticesOptOutAt));
    }

    /// <summary>Tras cambiar el correo con el que entra un familiar, Administración tiene que saber si la dirección anterior se ha enterado.</summary>
    private static string FamilyMemberSavedMessage(FamilyEmailNotice notice, bool removed)
    {
        const string Saved = "Datos del familiar guardados.";
        if (notice == FamilyEmailNotice.NotNeeded)
        {
            return Saved;
        }

        return Saved + " Se han cerrado sus sesiones abiertas. "
            + (notice == FamilyEmailNotice.Sent
                ? "Aviso enviado a la dirección anterior; no podemos asegurar que llegue."
                : "No consta que el aviso a la dirección anterior haya salido: avise por teléfono.")
            + (removed ? " Sin correo no podrá entrar en el portal." : string.Empty);
    }

    /// <summary>Baja de avisos por familiar (script 0123). bajaVista son los instantes (ticks UTC) de la baja que enseñaba la pantalla; vacío si no estaba de baja.
    /// [Authorize] repite lo que ya exige la política global (sesión iniciada) para que CodeQL lo vea; el permiso lo comprueba el caso de uso.</summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AvisosFamiliar(Guid residenteId, Guid vinculoId, bool baja, long? bajaVista, bool pedida, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var seen = bajaVista is { } ticks && ticks >= 0 && ticks <= DateTimeOffset.MaxValue.Ticks ? new DateTimeOffset(ticks, TimeSpan.Zero) : (DateTimeOffset?)null;
        var result = await service.SetFamilyNoticesOptOutAsync(new SetFamilyNoticesOptOutCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), vinculoId, baja, seen, pedida), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = baja
                ? "Baja anotada: no se le enviarán avisos por correo sobre citas."
                : "Baja quitada: esta persona puede volver a recibir los avisos por correo.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code == ApplicationFailureCode.Conflict
                ? "Los avisos de esta persona ya habían cambiado. Revisa cómo están ahora."
                : result.Error.Message;
        }

        return RedirectToAction(nameof(Residente), new { residenteId });
    }

    /// <summary>Quitar solo la confirmación de la dirección del familiar (CJ, 2026-11-02): ante una dirección dudosa o un aviso que llegó a quien no debía. Con la versión
    /// de los datos que enseñaba la pantalla. No es la forma de dejar de recibir avisos: para eso está la baja (AvisosFamiliar).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> QuitarConfirmacionCorreo(Guid residenteId, Guid vinculoId, string? version, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.RemoveFamilyEmailConfirmationAsync(new RemoveFamilyEmailConfirmationCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), vinculoId, version ?? string.Empty), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Confirmación de la dirección quitada: no se enviarán avisos a ese correo hasta que se vuelva a confirmar.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code == ApplicationFailureCode.Conflict
                ? "La dirección ya había cambiado o ya no estaba confirmada. Revisa los datos del familiar."
                : result.Error.Message;
        }

        return RedirectToAction(nameof(Residente), new { residenteId });
    }

    /// <summary>ADM-10/ADM-11 (0022): la autorización de acceso de un familiar, con su historial y los cambios posibles.</summary>
    public async Task<IActionResult> AutorizacionFamiliar(
        Guid residenteId, Guid vinculoId, [FromServices] AccessInvitationsApplicationService invitations, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(AutorizacionFamiliar), new { residenteId, vinculoId }) });
        }

        var detail = await FindAsync(activeScope, residenteId, ct);
        var member = detail?.Family.FirstOrDefault(f => f.LinkId == vinculoId);
        if (member is null)
        {
            return detail is null ? RedirectToAction(nameof(Residentes)) : RedirectToAction(nameof(Residente), new { residenteId });
        }

        if (member.IsAnonymized)
        {
            TempData["Mensaje"] = "Este familiar está anonimizado: ya no tiene autorización de acceso.";
            return RedirectToAction(nameof(Residente), new { residenteId });
        }

        if (member.PortalAccount is { } portalAccount)
        {
            ViewData["EstadoInvitacion"] = await InvitationStatusAsync(
                activeScope, portalAccount, Url.Action(nameof(AutorizacionFamiliar), new { residenteId, vinculoId })!, invitations, ct);
        }
        return View(new FamilyAuthorizationViewModel(detail!.Resident, member, CenterTime.Today,
            new FamilyAuthorizationFormModel
            {
                ResidenteId = residenteId,
                VinculoId = vinculoId,
                CambiosEsperados = member.AuthorizationChanges.Count,
            }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AutorizacionFamiliar(
        [Bind(Prefix = "Form")] FamilyAuthorizationFormModel form, [FromServices] AccessInvitationsApplicationService invitations, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var centerId = CenterId.From(activeScope.CenterId);
        var residentId = ResidentId.From(form.ResidenteId);
        if (ModelState.IsValid)
        {
            var result = await service.ChangeFamilyAuthorizationAsync(new ChangeFamilyAuthorizationCommand(
                activeScope.ProfileScopeId, centerId, residentId, form.VinculoId, form.Cambio, form.ValidaHasta, form.Motivo,
                form.CambiosEsperados), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = form.Cambio switch
                {
                    FamilyAuthorizationChange.Abrir => "Autorización abierta: queda pendiente hasta que la actives.",
                    FamilyAuthorizationChange.Activar => "Autorización activada.",
                    FamilyAuthorizationChange.Suspender => "Autorización suspendida.",
                    _ => "Autorización revocada.",
                };
                return RedirectToAction(nameof(AutorizacionFamiliar), new { residenteId = form.ResidenteId, vinculoId = form.VinculoId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict =>
                    "La autorización ha cambiado desde que abriste la pantalla. Revisa su estado y, si hace falta, vuelve a hacer el cambio.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa los datos: suspender y revocar piden motivo, la fecha «válida hasta» no puede ser anterior a hoy y el cambio tiene que ser posible desde el estado actual.",
                _ => result.Error.Message,
            });
        }

        // Se vuelve a leer: tras un conflicto, la pantalla muestra el estado vigente y el siguiente envío parte de él.
        var detail = await FindAsync(activeScope, form.ResidenteId, ct);
        var member = detail?.Family.FirstOrDefault(f => f.LinkId == form.VinculoId);
        if (member is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        form.CambiosEsperados = member.AuthorizationChanges.Count;
        if (member.PortalAccount is { } portalAccount)
        {
            ViewData["EstadoInvitacion"] = await InvitationStatusAsync(activeScope, portalAccount,
                Url.Action(nameof(AutorizacionFamiliar), new { residenteId = form.ResidenteId, vinculoId = form.VinculoId })!, invitations, ct);
        }
        return View(new FamilyAuthorizationViewModel(detail!.Resident, member, CenterTime.Today, form));
    }

    /// <summary>Portal Familiar (0052): da al familiar acceso al portal con su propia cuenta; la autorización se gestiona aparte.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AccesoPortalFamiliar(Guid residenteId, Guid vinculoId, string? usuario, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.GrantFamilyPortalAccessAsync(new GrantFamilyPortalAccessCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId), vinculoId, usuario), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = "Acceso al Portal Familiar creado. Para que pueda entrar, entrégale su invitación de acceso (abajo); para que vea la información, su autorización tiene que estar Activa.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput when result.Error.Message == ApplicationResultRunner.FamilyEmailRequiredMessage => result.Error.Message,
                ApplicationFailureCode.InvalidInput =>
                    "Revisa el usuario: de 3 a 200 caracteres, sin espacios (letras, números y . _ - @).",
                ApplicationFailureCode.Conflict => "Ese usuario ya existe o este familiar ya tiene acceso. Recarga la pantalla para ver su estado.",
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(nameof(AutorizacionFamiliar), new { residenteId, vinculoId });
    }

    /// <summary>ADM-08 (0022, 0044): designar, cambiar o quitar los contactos urgentes (puede haber varios) entre los familiares del residente.</summary>
    public async Task<IActionResult> ContactoUrgente(Guid residenteId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(ContactoUrgente), new { residenteId }) });
        }

        var detail = await FindAsync(activeScope, residenteId, ct);
        return detail is null
            ? RedirectToAction(nameof(Residentes))
            : View(new EmergencyContactViewModel(detail, new EmergencyContactFormModel
            {
                ResidenteId = residenteId,
                DesignacionesEsperadas = detail.EmergencyContacts.Count,
                VinculosIds = detail.CurrentEmergencyContacts.ToList(),
            }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ContactoUrgente([Bind(Prefix = "Form")] EmergencyContactFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (ModelState.IsValid)
        {
            var result = await service.DesignateEmergencyContactAsync(new DesignateEmergencyContactCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId), form.VinculosIds,
                form.DesignacionesEsperadas, form.MotivoSinContacto), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = form.VinculosIds.Count == 0 ? "Contactos urgentes guardados: el residente queda sin contacto urgente." : "Contactos urgentes guardados.";
                return RedirectToAction(nameof(Residente), new { residenteId = form.ResidenteId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict =>
                    "Los contactos urgentes han cambiado desde que abriste la pantalla. Revisa los vigentes y, si hace falta, vuelve a elegir.",
                ApplicationFailureCode.InvalidInput => form.VinculosIds.Count == 0
                    ? "Marca a quién avisar o, si el residente no tiene contacto urgente, escribe el motivo (hasta 500 caracteres)."
                    : "No has cambiado ningún contacto urgente.",
                _ => result.Error.Message,
            });
        }

        var detail = await FindAsync(activeScope, form.ResidenteId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Residentes));
        }

        form.DesignacionesEsperadas = detail.EmergencyContacts.Count;
        return View(new EmergencyContactViewModel(detail, form));
    }

    /// <summary>ADM-12 (0023): las cuentas con algún perfil en el centro. Con <paramref name="revisar"/>, solo las que conviene revisar
    /// (ProfessionalAccountAttention, el enlace del inicio).</summary>
    public async Task<IActionResult> Usuarios(bool revisar, bool invitacion, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Usuarios)) });
        }

        // Un valor mal formado en la URL se ignora (queda sin filtrar): un error en la pantalla es solo que no se ha podido leer.
        ModelState.Clear();
        var result = await service.ListAccountsAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, ReadFailure(result.Error!, "No se han podido cargar las cuentas. Vuelve a intentarlo."));
        }

        ViewData["Revisar"] = revisar;
        ViewData["Invitacion"] = invitacion;
        var accounts = result.Value ?? [];
        return View(revisar ? accounts.Where(ProfessionalAccountAttention.NeedsReview).ToList()
            : invitacion ? accounts.Where(ProfessionalAccountAttention.HasOpenInvitation).ToList()
            : accounts);
    }

    /// <summary>ADM-13: si la cuenta no tiene perfiles en el centro, se vuelve a la lista sin distinguir el motivo.</summary>
    public async Task<IActionResult> Usuario(
        Guid cuentaId, [FromServices] AccessInvitationsApplicationService invitations, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Usuario), new { cuentaId }) });
        }

        var detail = await FindAccountAsync(activeScope, cuentaId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Usuarios));
        }

        if (!detail.IsOwnAccount)
        {
            ViewData["EstadoInvitacion"] = await InvitationStatusAsync(
                activeScope, detail.Account.Subject, Url.Action(nameof(Usuario), new { cuentaId })!, invitations, ct);
        }
        return View(detail);
    }

    public async Task<IActionResult> NuevoUsuario(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(NuevoUsuario)) });
        }

        var units = await AdministratorUnitsAsync(activeScope, ct);
        return View(new NewProfessionalAccountViewModel(new NewProfessionalAccountFormModel
        {
            OperacionId = Guid.NewGuid(),
            Unidades = units is { Count: 1 } ? [units[0].UnitId.Value] : [],
        }, units));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NuevoUsuario([Bind(Prefix = "Form")] NewProfessionalAccountFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (form.Unidades.Count == 0)
        {
            ModelState.AddModelError("Form.Unidades", "Elige al menos una unidad.");
        }

        if (ModelState.IsValid)
        {
            var result = await service.CreateAccountAsync(new CreateProfessionalAccountCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.OperacionId, form.Identificador, form.NombreVisible,
                form.Perfil!.Value, form.Unidades), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Usuario dado de alta. Para que pueda entrar, entrégale su invitación de acceso (abajo).";
                return RedirectToAction(nameof(Usuario), new { cuentaId = result.Value.Value });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => "Ya existe una cuenta con ese identificador de acceso.",
                ApplicationFailureCode.InvalidInput =>
                    "Revisa los datos: el identificador lleva de 3 a 200 caracteres sin espacios (letras, dígitos, «.», «_», «-» o «@»), el nombre es obligatorio y hay que elegir un perfil y al menos una unidad de tu ámbito.",
                _ => result.Error.Message,
            });
        }

        return View(new NewProfessionalAccountViewModel(form, await AdministratorUnitsAsync(activeScope, ct)));
    }

    public async Task<IActionResult> NombreUsuario(Guid cuentaId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(NombreUsuario), new { cuentaId }) });
        }

        var detail = await FindAccountAsync(activeScope, cuentaId, ct);
        if (detail is null || detail.IsOwnAccount)
        {
            return detail is null ? RedirectToAction(nameof(Usuarios)) : RedirectToAction(nameof(Usuario), new { cuentaId });
        }

        return View(new RenameProfessionalAccountViewModel(detail.Account, new RenameProfessionalAccountFormModel
        {
            CuentaId = cuentaId,
            NombreVisible = detail.Account.DisplayName,
        }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NombreUsuario([Bind(Prefix = "Form")] RenameProfessionalAccountFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var detail = await FindAccountAsync(activeScope, form.CuentaId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Usuarios));
        }

        if (ModelState.IsValid)
        {
            var result = await service.RenameAccountAsync(new RenameProfessionalAccountCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(form.CuentaId), form.NombreVisible), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Nombre guardado.";
                return RedirectToAction(nameof(Usuario), new { cuentaId = form.CuentaId });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code == ApplicationFailureCode.InvalidInput
                ? "Escribe un nombre distinto del actual. No se cambia el nombre de tu propia cuenta ni el de una con perfiles en otros centros."
                : result.Error.Message);
        }

        return View(new RenameProfessionalAccountViewModel(detail.Account, form));
    }

    /// <summary>ADM-12: estado es el que se quiere (Suspended para suspender, Active para reactivar).</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EstadoUsuario(Guid cuentaId, AccountStatus estado, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.ChangeAccountStatusAsync(new ChangeAccountStatusCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId), estado), ct);
        return AfterAccountChange(result, cuentaId, null,
            estado == AccountStatus.Suspended
                ? "Cuenta suspendida: no podrá entrar con ningún perfil hasta que la reactives."
                : "Cuenta reactivada.",
            invalid: "No se puede cambiar el estado: la cuenta tiene perfiles vigentes en otros centros, o es la tuya.",
            conflict: "La cuenta ya estaba en ese estado.");
    }

    public async Task<IActionResult> ConcederPerfil(Guid cuentaId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(ConcederPerfil), new { cuentaId }) });
        }

        var detail = await FindAccountAsync(activeScope, cuentaId, ct);
        if (detail is null || detail.IsOwnAccount)
        {
            return detail is null ? RedirectToAction(nameof(Usuarios)) : RedirectToAction(nameof(Usuario), new { cuentaId });
        }

        var units = await AdministratorUnitsAsync(activeScope, ct);
        return View(new GrantAccountProfileViewModel(detail.Account, new GrantAccountProfileFormModel
        {
            CuentaId = cuentaId,
            OperacionId = Guid.NewGuid(),
            Unidades = units is { Count: 1 } ? [units[0].UnitId.Value] : [],
        }, GrantableProfiles(detail), units));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConcederPerfil([Bind(Prefix = "Form")] GrantAccountProfileFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var detail = await FindAccountAsync(activeScope, form.CuentaId, ct);
        if (detail is null)
        {
            return RedirectToAction(nameof(Usuarios));
        }

        if (form.Unidades.Count == 0)
        {
            ModelState.AddModelError("Form.Unidades", "Elige al menos una unidad.");
        }

        if (ModelState.IsValid)
        {
            var result = await service.GrantProfileAsync(new GrantAccountProfileCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(form.CuentaId), form.OperacionId,
                form.Perfil!.Value, form.Unidades), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Perfil concedido. Vale desde la siguiente pantalla que abra la persona.";
                return RedirectToAction(nameof(PerfilUsuario), new { cuentaId = form.CuentaId, ambitoId = result.Value });
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => "La cuenta ya tiene ese perfil vigente en este centro.",
                ApplicationFailureCode.InvalidInput =>
                    "Elige un perfil y al menos una unidad de tu ámbito. Tu propia cuenta no se cambia desde aquí.",
                _ => result.Error.Message,
            });
        }

        return View(new GrantAccountProfileViewModel(detail.Account, form, GrantableProfiles(detail), await AdministratorUnitsAsync(activeScope, ct)));
    }

    /// <summary>ADM-13: un perfil de la cuenta, con sus unidades, sus residentes (Auxiliar) y su historial.</summary>
    public async Task<IActionResult> PerfilUsuario(Guid cuentaId, Guid ambitoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(PerfilUsuario), new { cuentaId, ambitoId }) });
        }

        var detail = await FindAccountAsync(activeScope, cuentaId, ct);
        var profile = detail?.Account.Profiles.FirstOrDefault(p => p.ProfileScopeId == ambitoId);
        if (profile is null)
        {
            return detail is null ? RedirectToAction(nameof(Usuarios)) : RedirectToAction(nameof(Usuario), new { cuentaId });
        }

        var scopeView = profile.Profile == SystemProfile.Administracion
            ? await scopeAdmin.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct)
            : null;
        var model = new AccountProfileViewModel(detail!, profile, await AdministratorUnitsAsync(activeScope, ct), [],
            scopeView is null ? false : scopeView.Ok ? scopeView.Value!.IsPrincipal : null);
        if (model.CanChange && profile.Profile == SystemProfile.Auxiliar)
        {
            var residents = await service.ListAssignableResidentsAsync(new FindProfessionalAccountQuery(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId)), ambitoId, ct);
            model = model with { AssignableResidents = residents.Ok ? residents.Value : null };
        }

        return View(model);
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RevocarPerfil(Guid cuentaId, Guid ambitoId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.RevokeProfileAsync(new RevokeAccountProfileCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId), ambitoId), ct);
        return AfterAccountChange(result, cuentaId, ambitoId, "Perfil revocado. Si hace falta otra vez, hay que concederlo de nuevo.",
            invalid: "Este perfil no se puede revocar desde aquí.",
            conflict: "El perfil ya estaba revocado.");
    }

    /// <summary>ADM-13: conceder (conceder = true) o revocar una unidad del perfil.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UnidadPerfil(Guid cuentaId, Guid ambitoId, Guid unidadId, bool conceder, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.ChangeProfileUnitAsync(new ChangeAccountProfileUnitCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId), ambitoId, UnitId.From(unidadId),
            conceder), ct);
        return AfterAccountChange(result, cuentaId, ambitoId,
            conceder ? "Unidad concedida." : "Unidad revocada.",
            invalid: conceder
                ? "Solo puedes conceder unidades de tu ámbito."
                : "No se puede revocar: es la última unidad del perfil (revoca el perfil) o no es de tu ámbito.",
            conflict: "Las unidades del perfil han cambiado desde que abriste la pantalla. Revisa las vigentes.");
    }

    /// <summary>ADM-13 (0024): conceder (conceder = true) o revocar un permiso del catálogo del perfil.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> PermisoPerfil(Guid cuentaId, Guid ambitoId, string? permiso, bool conceder, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.ChangeProfilePermissionAsync(new ChangeAccountProfilePermissionCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId), ambitoId, permiso, conceder), ct);
        return AfterAccountChange(result, cuentaId, ambitoId,
            conceder ? "Permiso concedido." : "Permiso revocado.",
            invalid: "Ese permiso no es de este perfil.",
            conflict: "Los permisos del perfil han cambiado desde que abriste la pantalla. Revisa los vigentes.");
    }

    /// <summary>ADM-13: asignar (asignar = true) o retirar un residente de un perfil Auxiliar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ResidentePerfil(Guid cuentaId, Guid ambitoId, Guid residenteId, bool asignar, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var result = await service.ChangeProfileResidentAsync(new ChangeAccountProfileResidentCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId), ambitoId,
            ResidentId.From(residenteId), asignar), ct);
        return AfterAccountChange(result, cuentaId, ambitoId,
            asignar ? "Residente asignado." : "Residente retirado.",
            invalid: "Solo se asignan residentes de las unidades del perfil y de tu ámbito.",
            conflict: "Los residentes asignados han cambiado desde que abriste la pantalla. Revisa los vigentes.");
    }

    /// <summary>ADM-28: auditoría administrativa. Un valor mal formado en la URL se ignora; un periodo imposible se explica.</summary>
    public async Task<IActionResult> Auditoria(AuditFilter filtro, CancellationToken ct)
    {
        ModelState.Clear();
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Request.Path + Request.QueryString });
        }

        var today = CenterTime.Today;
        var period = filtro.Period();
        var (from, to) = period.Resolve(today);
        // Sin las cuentas el filtro «Cuenta afectada» no se puede elegir, pero la elegida se conserva: no se dice «Todas».
        var accountList = await service.ListAccountsAsync(Query(activeScope), ct);
        var accounts = accountList.Value ?? [];
        if (period.Validate(today) is { } periodError)
        {
            ModelState.AddModelError(string.Empty, periodError);
            return View(new AuditViewModel(filtro, from, to, null, accounts, !accountList.Ok));
        }

        var result = await estructura.ListAuditAsync(new ListAdministrativeAuditQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), from, to,
            ResidApp.Domain.Audit.AdministrativeAudit.IsAdministrative(filtro.Accion) ? filtro.Accion : null,
            filtro.Cuenta is { } account ? AccountId.From(account) : null), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }

        return View(new AuditViewModel(filtro, from, to, result.Value, accounts, !accountList.Ok));
    }

    /// <summary>ADM-05 (0025): las unidades concedidas al ámbito de Administración, con alta, renombrado e inactivación.</summary>
    public async Task<IActionResult> Estructura(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Estructura)) });
        }

        var result = await estructura.ListStructureUnitsAsync(Query(activeScope), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
        }

        return View(result.Value ?? []);
    }

    public IActionResult NuevaUnidad()
    {
        if (ActiveProfileScopeCookie.Read(Request) is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(NuevaUnidad)) });
        }

        return View(new NewUnitViewModel(new NewUnitFormModel { OperacionId = Guid.NewGuid() }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NuevaUnidad([Bind(Prefix = "Form")] NewUnitFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        if (ModelState.IsValid)
        {
            var result = await estructura.CreateUnitAsync(new CreateUnitCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), form.OperacionId, null, form.Nombre), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Unidad creada. Ya la ofrecen el alta de residentes y la gestión de usuarios de tu ámbito.";
                return RedirectToAction(nameof(Estructura));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict when result.Error.Message != ApplicationResultRunner.UnitCreatePlatformOnlyMessage => "Ya existe una unidad con ese nombre en el centro.",
                ApplicationFailureCode.InvalidInput => "Revisa los datos: el nombre es obligatorio y lleva como mucho 200 caracteres.",
                _ => result.Error.Message,
            });
        }

        return View(new NewUnitViewModel(form));
    }

    public async Task<IActionResult> NombreUnidad(Guid unidadId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(NombreUnidad), new { unidadId }) });
        }

        var unit = await FindStructureUnitAsync(activeScope, unidadId, ct);
        return unit is null
            ? RedirectToAction(nameof(Estructura))
            : View(new RenameUnitViewModel(unit, new RenameUnitFormModel { UnidadId = unidadId, Nombre = unit.Name }));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NombreUnidad([Bind(Prefix = "Form")] RenameUnitFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var unit = await FindStructureUnitAsync(activeScope, form.UnidadId, ct);
        if (unit is null)
        {
            return RedirectToAction(nameof(Estructura));
        }

        if (ModelState.IsValid)
        {
            var result = await estructura.RenameUnitAsync(new RenameUnitCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), UnitId.From(form.UnidadId), form.Nombre), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Nombre guardado.";
                return RedirectToAction(nameof(Estructura));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => "Ya existe otra unidad con ese nombre en el centro.",
                ApplicationFailureCode.InvalidInput => "Escribe un nombre distinto del actual.",
                _ => result.Error.Message,
            });
        }

        return View(new RenameUnitViewModel(unit, form));
    }

    /// <summary>ADM-05: Activa es el estado que se quiere (false para inactivar, true para reactivar). Inactivar la última unidad de Centro de Día activa del centro con la asistencia
    /// encendida la apaga (script 0127): antes se pide confirmar en una página aparte (ADR 0020, punto 12). Si no se ha podido leer el estado de la asistencia, también, diciendo que no se ha
    /// podido comprobar. Solo avisa: si entre la página y la confirmación cambia otra unidad, manda lo que encuentre la base al inactivar.
    /// [Authorize] repite lo que ya exige la política global (sesión iniciada) para que CodeQL lo vea; el permiso lo comprueba el caso de uso.</summary>
    [HttpPost]
    [Authorize]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> EstadoUnidad(Guid unidadId, bool activa, bool confirmada, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope");
        }

        var onlyResidence = CurrentCenterService.Offers(CenterServiceType.Residencia) && !CurrentCenterService.Offers(CenterServiceType.CentroDeDia);
        if (!activa && !confirmada && !onlyResidence)
        {
            var state = await attendance.ReadCenterAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
            var returning = await returnHome.ReadCenterAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
            var unread = !state.Ok || !returning.Ok;
            var anyOn = (state.Ok && state.Value!.Active) || (returning.Ok && returning.Value!.AnyActive);
            var dayUnits = state.Ok ? state.Value!.ActiveDayUnits : returning.Ok ? returning.Value!.ActiveDayUnits : null;
            // Si se sabe que no es la última unidad de día, no hay nada que confirmar aunque falte una de las dos lecturas.
            var isLast = dayUnits is null || (dayUnits is [var last] && last.Value == unidadId);
            if (isLast && (unread || anyOn))
            {
                var unit = await FindStructureUnitAsync(activeScope, unidadId, ct);
                return View("InactivarUltimaUnidadDia", new LastDayUnitViewModel(unidadId, unit?.Name)
                {
                    AttendanceUnread = !state.Ok,
                    ReturnHomeUnread = !returning.Ok,
                    Attendance = state.Ok && state.Value!.Active,
                    HowReturns = returning.Ok && returning.Value!.HowReturns.Active,
                    Restriction = returning.Ok && returning.Value!.Restriction.Active,
                });
            }
        }

        var result = await estructura.ChangeUnitStatusAsync(new ChangeUnitStatusCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), UnitId.From(unidadId), activa), ct);
        if (result.Ok)
        {
            TempData["Mensaje"] = activa
                ? "Unidad reactivada."
                : "Unidad inactivada: ya no se ofrece en el alta de residentes ni en la gestión de usuarios.";
        }
        else
        {
            TempData["Error"] = result.Error!.Code switch
            {
                ApplicationFailureCode.InvalidInput => "No se puede inactivar una unidad con residentes ubicados en ella.",
                ApplicationFailureCode.Conflict when result.Error.Message != ApplicationResultRunner.UnitServiceNotOfferedMessage => "La unidad ya estaba en ese estado.",
                _ => result.Error.Message,
            };
        }

        return RedirectToAction(nameof(Estructura));
    }

    private async Task<StructureUnit?> FindStructureUnitAsync(ActiveProfileScopeCookieValue activeScope, Guid unidadId, CancellationToken ct) =>
        (await estructura.ListStructureUnitsAsync(Query(activeScope), ct)).Value?.FirstOrDefault(u => u.UnitId.Value == unidadId);

    /// <summary>Tras un cambio pedido desde la ficha de la cuenta (ambitoId null) o de uno de sus perfiles: el mensaje o
    /// el error vuelven con TempData. Una cuenta ajena vuelve a la lista sin distinguir el motivo.</summary>
    private IActionResult AfterAccountChange(
        ApplicationResult<bool> result, Guid cuentaId, Guid? ambitoId, string done, string invalid, string conflict)
    {
        if (result.Ok)
        {
            TempData["Mensaje"] = done;
        }
        else if (result.Error!.Code == ApplicationFailureCode.AccessDenied)
        {
            return RedirectToAction(nameof(Usuarios));
        }
        else
        {
            TempData["Error"] = result.Error.Code switch
            {
                ApplicationFailureCode.InvalidInput => invalid,
                ApplicationFailureCode.Conflict => conflict,
                _ => result.Error.Message,
            };
        }

        return ambitoId is { } scope
            ? RedirectToAction(nameof(PerfilUsuario), new { cuentaId, ambitoId = scope })
            : RedirectToAction(nameof(Usuario), new { cuentaId });
    }

    private async Task<ProfessionalAccountDetail?> FindAccountAsync(ActiveProfileScopeCookieValue activeScope, Guid cuentaId, CancellationToken ct)
    {
        var result = await service.FindAccountAsync(new FindProfessionalAccountQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), AccountId.From(cuentaId)), ct);
        return result.Ok ? result.Value : null;
    }

    /// <summary>El aviso de una lectura que falla: sin acceso, el de la aplicación; si no, qué no se ha podido cargar.</summary>
    private static string ReadFailure(ApplicationFailure error, string unread) => error.Code == ApplicationFailureCode.AccessDenied ? error.Message : unread;

    private async Task<IReadOnlyList<ScopeUnit>?> AdministratorUnitsAsync(ActiveProfileScopeCookieValue activeScope, CancellationToken ct)
    {
        var result = await service.ListAdministrationUnitsAsync(Query(activeScope), ct);
        return result.Ok ? result.Value : null;
    }

    /// <summary>Los perfiles concedibles que la cuenta no tiene vigentes en este centro.</summary>
    private static IReadOnlyList<SystemProfile> GrantableProfiles(ProfessionalAccountDetail detail) => ProfessionalAccount.GrantableProfiles
        .Where(p => !detail.Account.Profiles.Any(g => g.Active && g.Profile == p))
        .ToList();

    /// <summary>La ficha del residente si está en el ámbito activo de Administración; null si no, sin distinguir el motivo.</summary>
    private async Task<AdministrativeResidentDetail?> FindAsync(ActiveProfileScopeCookieValue activeScope, Guid residenteId, CancellationToken ct)
    {
        var result = await service.FindResidentAsync(new FindAdministrativeResidentQuery(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId)), ct);
        return result.Ok ? result.Value : null;
    }

    private static string FamilyMemberError(ApplicationFailure error, bool editing) => error.Code == ApplicationFailureCode.InvalidInput
        ? "Revisa los datos: nombre, relación y teléfono son obligatorios; el teléfono lleva entre 6 y 15 dígitos y el correo, si lo escribes, una sola «@»."
          + (editing ? " Además, algo tiene que cambiar." : "")
        : error.Message;

    private static AdministracionQuery Query(ActiveProfileScopeCookieValue activeScope) =>
        new(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId));
}
