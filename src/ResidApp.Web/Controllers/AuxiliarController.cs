using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Vertical Auxiliar: AUX-01 (mis residentes), AUX-02 (registro cotidiano del residente) y AUX-03
/// (consulta del basal vigente) del grupo A1; AUX-04 (Sin cambios) y AUX-05 (No valorable) del grupo A2;
/// AUX-06 a AUX-12 (Registrar cambio) de los grupos A3+A4. Traduce a AuxiliarApplicationService; la
/// autorización y las reglas de negocio no viven aquí.
/// </summary>
public sealed partial class AuxiliarController(AuxiliarApplicationService service, ExternalAppointmentsApplicationService externalAppointments) : Controller
{
    public async Task<IActionResult> Index(CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var command = new ListAssignedResidentsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId));
        var result = await service.ListAssignedResidentsAsync(command, ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<AssignedResidentSummary>());
        }

        return View(result.Value);
    }

    public async Task<IActionResult> Registro(Guid residenteId, CancellationToken ct)
    {
        var detail = await LoadResidentDetailAsync(residenteId, ct);
        return detail is null
            ? RedirectToAction(nameof(Index))
            : View(new AuxiliarRegistroViewModel(detail.Resident, detail.Baseline, Guid.NewGuid(), Guid.NewGuid(), detail.BaselineUnread));
    }

    public async Task<IActionResult> Basal(Guid residenteId, CancellationToken ct)
    {
        var detail = await LoadResidentDetailAsync(residenteId, ct);
        return detail is null ? RedirectToAction(nameof(Index)) : View(detail);
    }

    /// <summary>AUX-04: no lleva campos propios más allá del residente y el OperacionId de idempotencia,
    /// así que no hace falta un FormModel dedicado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SinCambios(Guid residenteId, Guid operacionId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Registro), new { residenteId }) });
        }

        var command = new RegisterDailyClosureCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId),
            DailyClosureType.SinCambios, Motivo: null, operacionId);
        var result = await service.RegisterDailyClosureAsync(command, ct);
        if (result.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            return await NotSavedNoticeAsync(operacionId, ct);
        }
        // El aviso, en la tarjeta de este residente (Index.cshtml).
        TempData["Fila"] = residenteId.ToString("N");
        if (await NoticeConflictAsync(result.Error, operacionId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        // Redirige siempre (patrón post-redirect-get): a diferencia de Residents/Create o Baseline/Sign,
        // este formulario no tiene campos propios que conservar tras un fallo, así que no hace falta
        // volver a mostrar la vista con el ModelState — un mensaje flash basta.
        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Cierre registrado: sin cambios."
            : FailureText(result.Error!);
        return RedirectToAction(nameof(Index));
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> NoValorable(NoValorableFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Registro), new { residenteId = form.ResidenteId }) });
        }

        if (!ModelState.IsValid)
        {
            // Con motivo, lo que falla es la longitud (la caja corta en 500, pero cada salto de línea llega como dos caracteres).
            TempData["Error"] = string.IsNullOrWhiteSpace(form.Motivo)
                ? "Indica un motivo para marcar el día como no valorable."
                : "No se ha registrado: el motivo puede tener como mucho 500 caracteres. Acórtalo y vuelve a intentarlo.";
            return RedirectToAction(nameof(Registro), new { residenteId = form.ResidenteId });
        }

        var command = new RegisterDailyClosureCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId),
            DailyClosureType.NoValorable, form.Motivo, form.OperacionId);
        var result = await service.RegisterDailyClosureAsync(command, ct);
        if (result.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            return await NotSavedNoticeAsync(form.OperacionId, ct);
        }
        TempData["Fila"] = form.ResidenteId.ToString("N");
        if (await NoticeConflictAsync(result.Error, form.OperacionId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? "Cierre registrado: día marcado como no valorable."
            : FailureText(result.Error!);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>AUX-06/AUX-07/AUX-08/AUX-09/AUX-10 (grupo A3): una sola pantalla con las diez áreas
    /// (checklist de opciones rápidas en siete de ellas, texto libre en todas), temperatura opcional y
    /// clasificación. No persiste nada — eso solo ocurre al confirmar (ConfirmarCambio, grupo A4).</summary>
    public async Task<IActionResult> RegistrarCambio(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveAssignedResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return RedirectToAction(nameof(Index));
        }
        // Con ausencia temporal no se registra nada: su ficha lo explica y no ofrece ninguna acción.
        if (resolved.Value.Resident.AusenciaTemporal)
        {
            return RedirectToAction(nameof(Registro), new { residenteId });
        }

        ViewBag.Resident = resolved.Value.Resident;
        return View(new RegistrarCambioFormModel { ResidenteId = residenteId, OperacionId = Guid.NewGuid() });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RegistrarCambio(RegistrarCambioFormModel form, bool editar, CancellationToken ct)
    {
        var resolved = await ResolveAssignedResidentAsync(form.ResidenteId, ct);
        if (resolved is null)
        {
            return await NotSavedNoticeAsync(form.OperacionId, ct);
        }

        ViewBag.Resident = resolved.Value.Resident;

        // «Volver a editar» desde ConfirmarCambio: reenvía los campos ocultos y el formulario vuelve relleno, sin
        // validar todavía; mismo OperacionId, así que la idempotencia no cambia.
        if (editar)
        {
            return View(form);
        }

        // AUX-06: exige al menos un área con contenido (texto u opción marcada) o la temperatura (CJ, 2026-10-25), y la temperatura
        // entre 34,0 y 42,0 °C. AUX-10: un prioritario exige motivo de catálogo cerrado. Comprobación temprana para no llegar a
        // AUX-11A/11B con datos incompletos; el caso de uso (ConfirmarCambio) vuelve a exigir esto igual, por si se salta este paso.
        if (BuildAreas(form).Count == 0 && form.Temperatura is null)
        {
            ModelState.AddModelError(string.Empty, "Selecciona al menos un área con contenido o anota la temperatura.");
        }
        if (form.Temperatura is { } temperatura && !DailyChangeTemperature.IsValid(temperatura))
        {
            ModelState.AddModelError(nameof(form.Temperatura), "La temperatura tiene que estar entre 34,0 y 42,0 °C. Revísala: suele ser un error al dictarla o al escribirla.");
        }
        if (form.Clasificacion == DailyChangeClassification.Prioritario && form.MotivoPrioritario is null)
        {
            ModelState.AddModelError(nameof(form.MotivoPrioritario), "Elige el motivo prioritario.");
        }

        return ModelState.IsValid ? View("ConfirmarCambio", form) : View(form);
    }

    /// <summary>AUX-11A (ordinario) / AUX-11B+AUX-12 (prioritario, con el aviso directo documentado aquí
    /// mismo): confirmación final, la única que realmente escribe en dbo.cierres_cotidianos_residente.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> ConfirmarCambio(RegistrarCambioFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(RegistrarCambio), new { residenteId = form.ResidenteId }) });
        }
        // Sin JavaScript o con datos manipulados: se vuelve a pintar con lo enviado (redirigir abría el formulario vacío
        // y se perdía lo escrito).
        if (!ModelState.IsValid || (form.Clasificacion == DailyChangeClassification.Prioritario && string.IsNullOrWhiteSpace(form.AvisoDirecto)))
        {
            var resolved = await ResolveAssignedResidentAsync(form.ResidenteId, ct);
            if (resolved is null)
            {
                return await NotSavedNoticeAsync(form.OperacionId, ct);
            }

            ViewBag.Resident = resolved.Value.Resident;
            if (!ModelState.IsValid)
            {
                ModelState.AddModelError(string.Empty, "Revisa los datos del cambio antes de confirmar.");
                return View(nameof(RegistrarCambio), form);
            }
            ModelState.AddModelError(nameof(form.AvisoDirecto), "Documenta el aviso directo antes de confirmar un evento prioritario.");
            return View(form);
        }

        var areas = BuildAreas(form);
        var command = new RegisterDailyChangeCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId),
            areas, form.Temperatura, form.Clasificacion!.Value, form.MotivoPrioritario, form.AvisoDirecto, form.OperacionId);
        var result = await service.RegisterDailyChangeAsync(command, ct);
        if (result.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            return await NotSavedNoticeAsync(form.OperacionId, ct);
        }
        TempData["Fila"] = form.ResidenteId.ToString("N");
        if (await NoticeConflictAsync(result.Error, form.OperacionId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Cambio registrado: enviado a la bandeja {(form.Clasificacion == DailyChangeClassification.Prioritario ? "prioritaria" : "ordinaria")} de Enfermería."
            : FailureText(result.Error!);
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Traduce AreaTexto + AreaOpciones (AUX-07) a la lista de áreas con contenido: cada opción
    /// marcada llega como "AREA_CODE:OPCION_CODE" (ver RegistrarCambioFormModel.AreaOpciones); una entrada
    /// con código de área o de opción desconocido se descarta en vez de fallar, ya que el propio caso de
    /// uso vuelve a validar contra el catálogo cerrado.</summary>
    private static List<RegisterDailyChangeAreaCommand> BuildAreas(RegistrarCambioFormModel form)
    {
        var opcionesPorArea = new Dictionary<DailyChangeAreaCode, List<DailyChangeAreaOptionCode>>();
        foreach (var entrada in form.AreaOpciones)
        {
            var partes = entrada.Split(':', 2);
            if (partes.Length != 2 ||
                !EnumCode.TryParseCode<DailyChangeAreaCode>(partes[0], out var area) ||
                !EnumCode.TryParseCode<DailyChangeAreaOptionCode>(partes[1], out var opcion))
            {
                continue;
            }
            if (!opcionesPorArea.TryGetValue(area, out var lista))
            {
                opcionesPorArea[area] = lista = [];
            }
            lista.Add(opcion);
        }

        var areas = new List<RegisterDailyChangeAreaCommand>();
        foreach (var area in Enum.GetValues<DailyChangeAreaCode>())
        {
            var texto = form.AreaTexto.GetValueOrDefault(area.ToCode());
            var opciones = (IReadOnlyList<DailyChangeAreaOptionCode>)opcionesPorArea.GetValueOrDefault(area, []);
            if (opciones.Count == 0 && string.IsNullOrWhiteSpace(texto))
            {
                continue;
            }
            areas.Add(new RegisterDailyChangeAreaCommand(area, opciones, string.IsNullOrWhiteSpace(texto) ? null : texto));
        }
        return areas;
    }

    /// <summary>Compartido por AUX-02, AUX-03 y RegistrarCambio: confirma que el residente está asignado
    /// (AUX-01, mismo criterio que la lista). Si no lo está, el llamador redirige a AUX-01 sin distinguir
    /// "no asignado" de "no existe".</summary>
    /// <summary>Se pulsó «Guardar» y el residente ya no está entre los asignados (baja, traslado o reasignación): volver a la lista sin decir nada
    /// haría creer que se guardó. Mira si esa pulsación ya se había guardado antes (reenvío) y lo dice; sin poder comprobarlo, no afirma nada.</summary>
    private async Task<IActionResult> NotSavedNoticeAsync(Guid operacionId, CancellationToken ct)
    {
        var (key, text) = RegistrarEventoFormModel.AvisoSinResidente(await WasAlreadySavedAsync(operacionId, ct));
        TempData[key] = text;
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Reenvío de un cierre ya guardado con algo distinto (la unidad tras un traslado entre las suyas, o un dato cambiado al volver atrás):
    /// entra en la huella de la petición y sale un conflicto genérico. Si esa pulsación sí se guardó, o no se puede comprobar, lo dice y devuelve
    /// true; si no hay nada guardado, se queda el conflicto.</summary>
    private async Task<bool> NoticeConflictAsync(ApplicationFailure? error, Guid operacionId, CancellationToken ct)
    {
        if (error?.Code != ApplicationFailureCode.Conflict)
        {
            return false;
        }
        var saved = await WasAlreadySavedAsync(operacionId, ct);
        if (saved is { Ok: true, Value: false })
        {
            return false;
        }
        var (key, text) = RegistrarEventoFormModel.AvisoSinResidente(saved);
        TempData[key] = text;
        return true;
    }

    /// <summary>El rechazo sale en la tarjeta de la lista, donde no se dice el motivo hospitalario de una ausencia (CJ, 2026-12-30): el Auxiliar tiene su propio texto.</summary>
    private static string FailureText(ApplicationFailure error) => error.Message == ApplicationResultRunner.ResidentSuspendedMessage
        ? "No se ha guardado: esta persona consta con ausencia temporal. Si ya ha vuelto, avisa a Administración para que reanude su atención."
        : error.Message;

    private async Task<ApplicationResult<bool>?> WasAlreadySavedAsync(Guid operacionId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        return activeScope is null ? null : await service.WasDailyClosureAlreadySavedAsync(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), operacionId, ct);
    }

    private async Task<(ActiveProfileScopeCookieValue Scope, AssignedResidentSummary Resident)?> ResolveAssignedResidentAsync(
        Guid residenteId, CancellationToken ct)
    {
        if (residenteId == Guid.Empty)
        {
            return null;
        }
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return null;
        }
        var centroId = CenterId.From(activeScope.CenterId);
        var findResult = await service.FindAssignedResidentAsync(
            new FindAssignedResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId)), ct);
        return !findResult.Ok || findResult.Value is null ? null : (activeScope, findResult.Value);
    }

    private async Task<AuxiliarResidentDetailViewModel?> LoadResidentDetailAsync(Guid residenteId, CancellationToken ct)
    {
        var resolved = await ResolveAssignedResidentAsync(residenteId, ct);
        if (resolved is null)
        {
            return null;
        }
        var (activeScope, resident) = resolved.Value;
        var centroId = CenterId.From(activeScope.CenterId);
        var baselineResult = await service.ReadCurrentBaselineAsync(
            new ReadCurrentBaselineCommand(activeScope.ProfileScopeId, centroId, resident.ResidentId), ct);
        return new AuxiliarResidentDetailViewModel(resident, baselineResult.Ok ? baselineResult.Value : null, !baselineResult.Ok);
    }
}
