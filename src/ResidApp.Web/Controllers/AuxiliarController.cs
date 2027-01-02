using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Scheduling;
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
public sealed partial class AuxiliarController(
    AuxiliarApplicationService service, ExternalAppointmentsApplicationService externalAppointments, DayShiftsApplicationService dayShifts) : Controller
{
    /// <summary>anterior: para cerrar el turno del día inmediatamente anterior al que está en curso (script 0148), que es lo que le queda a quien termina de anotar
    /// cuando su turno ya ha acabado.</summary>
    public async Task<IActionResult> Index(bool anterior, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Index)) });
        }

        var context = await dayShifts.ContextAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        if (context.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            ModelState.AddModelError(string.Empty, context.Error.Message);
            return View(Array.Empty<AssignedResidentSummary>());
        }
        // Sin saber en qué turno del día está el centro no se puede decir qué está cerrado y qué pendiente, ni cerrar: la pantalla lo dice y la lista solo lleva al
        // estado basal, que no depende del turno (Orlando, 2027-01-02).
        ViewBag.TurnoSinLeer = !context.Ok;
        if (!context.Ok)
        {
            ModelState.AddModelError(string.Empty, "No se han podido cargar los turnos del día. Vuelve a intentarlo.");
        }

        var turno = context.Ok ? new AuxiliarTurnoViewModel(context.Value!, anterior) : AuxiliarTurnoViewModel.PorDia;
        ViewBag.Turno = turno;
        var command = new ListAssignedResidentsCommand(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), turno.Turno);
        var result = await service.ListAssignedResidentsAsync(command, ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(Array.Empty<AssignedResidentSummary>());
        }

        return View(result.Value);
    }

    /// <summary>turnoId y turnoFecha: el turno del día que se eligió en la lista. Viaja en el enlace para que la ficha no cambie de turno sin decirlo si el reloj pasa
    /// de un turno a otro entre una pantalla y la siguiente; sin ellos, el que está en curso.</summary>
    public async Task<IActionResult> Registro(Guid residenteId, Guid? turnoId, DateOnly? turnoFecha, CancellationToken ct)
    {
        var turno = await TurnoElegidoAsync(turnoId, turnoFecha, ct);
        var detail = turno is null ? null : await LoadResidentDetailAsync(residenteId, ct, turno.Turno);
        return detail is null
            ? RedirectToAction(nameof(Index))
            : View(new AuxiliarRegistroViewModel(detail.Resident, detail.Baseline, Guid.NewGuid(), Guid.NewGuid(), turno!, detail.BaselineUnread));
    }

    public async Task<IActionResult> Basal(Guid residenteId, CancellationToken ct)
    {
        var detail = await LoadResidentDetailAsync(residenteId, ct);
        return detail is null ? RedirectToAction(nameof(Index)) : View(detail);
    }

    /// <summary>AUX-04: no lleva campos propios más allá del residente, el OperacionId de idempotencia y el turno del día que se
    /// está cerrando, así que no hace falta un FormModel dedicado.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> SinCambios(Guid residenteId, Guid operacionId, Guid? turnoId, DateOnly? turnoFecha, CancellationToken ct)
    {
        var turno = AuxiliarTurnoViewModel.De(turnoId, turnoFecha);
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Registro), new { residenteId }) });
        }

        var command = new RegisterDailyClosureCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId),
            DailyClosureType.SinCambios, Motivo: null, operacionId, turno);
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
        return await BackToListAsync(turno, ct);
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
            TempData["Error"] = !string.IsNullOrWhiteSpace(form.Motivo)
                ? "No se ha registrado: el motivo puede tener como mucho 500 caracteres. Acórtalo y vuelve a intentarlo."
                : form.TurnoId is null ? "Indica un motivo para marcar el día como no valorable." : "Indica un motivo para marcar el turno como no valorable.";
            return RedirectToAction(nameof(Registro), new { residenteId = form.ResidenteId, turnoId = form.TurnoId, turnoFecha = form.TurnoFecha?.ToString("yyyy-MM-dd") });
        }

        var turno = AuxiliarTurnoViewModel.De(form.TurnoId, form.TurnoFecha);
        var command = new RegisterDailyClosureCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId),
            DailyClosureType.NoValorable, form.Motivo, form.OperacionId, turno);
        var result = await service.RegisterDailyClosureAsync(command, ct);
        if (result.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            return await NotSavedNoticeAsync(form.OperacionId, ct);
        }
        // El turno caducó con la pantalla abierta: el motivo no se pierde. La ficha vuelve a salir, ya en el turno en curso, con el motivo escrito. Sin redirigir: el motivo
        // puede ser un dato de salud y no va a la cookie de TempData, desde la que además podría salir en la ficha de otra persona.
        if (result.Error?.Message == ApplicationResultRunner.DayShiftStaleMessage && await ContextoAsync(ct) is { } contexto)
        {
            var enCurso = new AuxiliarTurnoViewModel(contexto, false);
            if (await LoadResidentDetailAsync(form.ResidenteId, ct, enCurso.Turno) is { Resident.AusenciaTemporal: false } detail)
            {
                ViewData["TurnoCaducado"] = "No se ha guardado: el turno ha cambiado desde que abriste la pantalla. El motivo sigue escrito: si lo marcas otra vez, se apunta "
                    + (enCurso.Para(detail.Resident) is null ? "al día de hoy." : "al turno en curso.");
                return View(nameof(Registro), new AuxiliarRegistroViewModel(
                    detail.Resident, detail.Baseline, Guid.NewGuid(), Guid.NewGuid(), enCurso, detail.BaselineUnread, form.Motivo));
            }
        }
        TempData["Fila"] = form.ResidenteId.ToString("N");
        if (await NoticeConflictAsync(result.Error, form.OperacionId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? turno is null ? "Cierre registrado: día marcado como no valorable." : "Cierre registrado: turno marcado como no valorable."
            : FailureText(result.Error!);
        return await BackToListAsync(turno, ct);
    }

    /// <summary>AUX-06/AUX-07/AUX-08/AUX-09/AUX-10 (grupo A3): una sola pantalla con las diez áreas
    /// (checklist de opciones rápidas en siete de ellas, texto libre en todas), temperatura opcional y
    /// clasificación. No persiste nada — eso solo ocurre al confirmar (ConfirmarCambio, grupo A4).</summary>
    public async Task<IActionResult> RegistrarCambio(Guid residenteId, Guid? turnoId, DateOnly? turnoFecha, CancellationToken ct)
    {
        var turno = await TurnoElegidoAsync(turnoId, turnoFecha, ct);
        var resolved = turno is null ? null : await ResolveAssignedResidentAsync(residenteId, ct);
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
        // El formulario se queda con el turno que había al abrirlo: si cambia mientras se rellena, el cambio se apunta al que se tenía delante.
        var shift = turno!.Para(resolved.Value.Resident);
        return View(new RegistrarCambioFormModel
        {
            ResidenteId = residenteId, OperacionId = Guid.NewGuid(), TurnoId = shift?.ShiftId, TurnoFecha = shift?.Date, Anterior = shift is not null && turno.EsAnterior,
        });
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
        var turno = AuxiliarTurnoViewModel.De(form.TurnoId, form.TurnoFecha);
        var command = new RegisterDailyChangeCommand(
            activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(form.ResidenteId),
            areas, form.Temperatura, form.Clasificacion!.Value, form.MotivoPrioritario, form.AvisoDirecto, form.OperacionId, turno);
        var result = await service.RegisterDailyChangeAsync(command, ct);
        if (result.Error?.Code == ApplicationFailureCode.AccessDenied)
        {
            return await NotSavedNoticeAsync(form.OperacionId, ct);
        }
        // El turno caducó con la pantalla abierta (el reloj ha pasado de dos turnos): lo escrito no se pierde. La confirmación vuelve a salir, apuntada ya al turno
        // en curso, y basta confirmarla otra vez.
        if (result.Error?.Message == ApplicationResultRunner.DayShiftStaleMessage
            && await ContextoAsync(ct) is { } contexto && await ResolveAssignedResidentAsync(form.ResidenteId, ct) is { } again)
        {
            var enCurso = new AuxiliarTurnoViewModel(contexto, false);
            var shift = enCurso.Para(again.Resident);
            (form.TurnoId, form.TurnoFecha, form.Anterior) = (shift?.ShiftId, shift?.Date, false);
            ModelState.Remove(nameof(form.TurnoId));
            ModelState.Remove(nameof(form.Anterior));
            ViewBag.Resident = again.Resident;
            ViewData["TurnoCaducado"] = "No se ha guardado: el turno ha cambiado desde que abriste la pantalla. Lo que has escrito sigue aquí: si lo confirmas otra vez, se apunta "
                + (shift is null ? "al día de hoy." : $"al turno en curso ({enCurso.Nombre}).");
            return View(form);
        }
        TempData["Fila"] = form.ResidenteId.ToString("N");
        if (await NoticeConflictAsync(result.Error, form.OperacionId, ct))
        {
            return RedirectToAction(nameof(Index));
        }

        TempData[result.Ok ? "Mensaje" : "Error"] = result.Ok
            ? $"Cambio registrado: enviado a la bandeja {(form.Clasificacion == DailyChangeClassification.Prioritario ? "prioritaria" : "ordinaria")} de Enfermería."
            : FailureText(result.Error!);
        return await BackToListAsync(turno, ct);
    }

    /// <summary>Los turnos del día del centro a esta hora (script 0148); null si no se han podido leer.</summary>
    private async Task<DayShiftContext?> ContextoAsync(CancellationToken ct) =>
        ActiveProfileScopeCookie.Read(Request) is { } scope
        && await dayShifts.ContextAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), ct) is { Ok: true, Value: { } context }
            ? context
            : null;

    /// <summary>El turno del día que se eligió en la lista y que viaja en el enlace: el que está en curso o el inmediatamente anterior; sin él, el que está en curso.
    /// Null si no se han podido leer los turnos del día o si el elegido ya no se puede cerrar (el reloj ha pasado de dos turnos): quien llama vuelve a
    /// «Mis residentes», que es la pantalla que lo dice, y no ofrece ningún cierre.</summary>
    private async Task<AuxiliarTurnoViewModel?> TurnoElegidoAsync(Guid? turnoId, DateOnly? turnoFecha, CancellationToken ct)
    {
        if (await ContextoAsync(ct) is not { } contexto)
        {
            return null;
        }
        var turno = AuxiliarTurnoViewModel.Elegido(contexto, AuxiliarTurnoViewModel.De(turnoId, turnoFecha));
        if (turno is null)
        {
            TempData["Error"] = "Ese turno ya no se puede cerrar: solo el que está en curso o el inmediatamente anterior.";
        }
        return turno;
    }

    /// <summary>Tras guardar se vuelve a la lista. Si el cierre iba al turno anterior (se eligió así, o el turno cambió con la pantalla abierta), la lista enseña ese
    /// turno: si no, la tarjeta diría «pendiente» justo debajo de «Cierre registrado».</summary>
    private async Task<IActionResult> BackToListAsync(DayShiftOccurrence? turno, CancellationToken ct) =>
        RedirectToAction(nameof(Index), turno is not null && (await ContextoAsync(ct))?.Previous == turno ? new { anterior = true } : null);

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
        Guid residenteId, CancellationToken ct, DayShiftOccurrence? turno = null)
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
            new FindAssignedResidentCommand(activeScope.ProfileScopeId, centroId, ResidentId.From(residenteId), turno), ct);
        return !findResult.Ok || findResult.Value is null ? null : (activeScope, findResult.Value);
    }

    private async Task<AuxiliarResidentDetailViewModel?> LoadResidentDetailAsync(Guid residenteId, CancellationToken ct, DayShiftOccurrence? turno = null)
    {
        var resolved = await ResolveAssignedResidentAsync(residenteId, ct, turno);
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
