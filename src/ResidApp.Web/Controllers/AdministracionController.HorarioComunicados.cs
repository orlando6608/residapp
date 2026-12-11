using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>Hora de publicación y margen de los comunicados a la familia del centro (script 0051; CJ, 2026-10-10): los fija Administración. Solo
/// afectan a los comunicados que se guarden después: la hora de los ya guardados queda fijada.</summary>
public sealed partial class AdministracionController
{
    /// <summary>Con <paramref name="sugeridos"/> el formulario trae el horario sugerido para el tipo de centro, sin guardarlo.</summary>
    public async Task<IActionResult> HorarioComunicados(bool sugeridos = false, CancellationToken ct = default)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(HorarioComunicados)) });
        }

        // El sugerido depende del tipo de centro: si no se ha podido leer, saldría el de una Residencia.
        sugeridos &= !UnreadCenterData.TypeUnread(HttpContext);

        // Con los dos servicios, un horario por servicio (B3a); la lista de servicios la lee el middleware de la base, nunca de la cookie.
        if (OffersSeveralServices())
        {
            return await HorarioPorServicioAsync(activeScope, sugeridos, ct);
        }

        var result = await communicationSchedule.ReadAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        if (!result.Ok)
        {
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View(new HorarioComunicadosViewModel(null, new HorarioComunicadosFormModel()));
        }

        return View(new HorarioComunicadosViewModel(
            result.Value, HorarioComunicadosFormModel.From(sugeridos ? FamilyCommunicationScheduleSettings.SuggestedFor(CurrentCenterService.Type) : result.Value!.Settings, result.Value!.Version),
            RestoredDefaults: sugeridos));
    }

    /// <summary>Hay más de un servicio en el centro del ámbito activo, que el middleware leyó de la base de datos. Sin servicios conocidos, no.</summary>
    private static bool OffersSeveralServices() =>
        CurrentCenterService.Offers(CenterServiceType.Residencia) && CurrentCenterService.Offers(CenterServiceType.CentroDeDia);

    private async Task<IActionResult> HorarioPorServicioAsync(ActiveProfileScopeCookieValue activeScope, bool sugeridos, CancellationToken ct)
    {
        var result = await communicationSchedule.ReadByServiceAsync(activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ct);
        if (!result.Ok)
        {
            // Lo que no se ha podido leer no se muestra como si no existiera: el aviso dice qué pasa y no se ofrece guardar nada.
            ModelState.AddModelError(string.Empty, result.Error!.Message);
            return View("HorarioComunicadosServicios", new HorarioPorServicioViewModel(null, new HorarioPorServicioFormModel()));
        }

        var view = result.Value!;
        var form = sugeridos
            ? HorarioPorServicioFormModel.From(view.Services.Select(s => (s.Service, FamilyCommunicationScheduleSettings.SuggestedFor(s.Service))), FamilyCommunicationScheduleSettings.Default.SummaryFrequency, view.Version)
            : HorarioPorServicioFormModel.From(view.Services.Select(s => (s.Service, s.Settings)), view.SummaryFrequency, view.Version);
        return View("HorarioComunicadosServicios", new HorarioPorServicioViewModel(view, form, sugeridos));
    }

    /// <summary>Guarda el horario de todos los servicios a la vez. Ante un conflicto de versión no se sobrescribe el cambio ajeno: se vuelve a mostrar lo escrito y se pide recargar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HorarioComunicadosServicios([Bind(Prefix = "Form")] HorarioPorServicioFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(HorarioComunicados)) });
        }

        var centerId = CenterId.From(activeScope.CenterId);
        if (ModelState.IsValid)
        {
            var result = await communicationSchedule.SaveByServiceAsync(new SaveFamilyCommunicationSchedulesCommand(
                activeScope.ProfileScopeId, centerId, form.Version, form.Servicios.Select(s => new ServiceScheduleInput(s.Servicio, s.HoraPublicacion, s.MargenMinutos)).ToList(),
                form.ResumenFrecuencia), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Horario de los comunicados guardado. La hora y el margen de cada servicio se aplican a los comunicados que se guarden a partir de ahora; la frecuencia del resumen, desde ya.";
                return RedirectToAction(nameof(HorarioComunicados));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                // También cuando cambiaron los servicios del centro mientras tanto: en los dos casos, recargar.
                ApplicationFailureCode.Conflict when result.Error.Message != ApplicationResultRunner.ScheduleServicesMismatchMessage => "Otra persona ha cambiado el horario o los servicios del centro desde que abriste la pantalla. Recarga para ver lo vigente; lo que has escrito sigue aquí.",
                ApplicationFailureCode.InvalidInput => "Revisa la hora y el margen (de 0 a 1440 minutos) de cada servicio y la frecuencia del resumen.",
                ApplicationFailureCode.AccessDenied => "No tienes acceso a esta pantalla.",
                _ => result.Error.Message,
            });
        }

        var view = await communicationSchedule.ReadByServiceAsync(activeScope.ProfileScopeId, centerId, ct);
        return View("HorarioComunicadosServicios", new HorarioPorServicioViewModel(view.Ok ? view.Value : null, form));
    }

    /// <summary>Ante un conflicto de versión no se sobrescribe el cambio ajeno: se vuelve a mostrar lo escrito y se pide recargar.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> HorarioComunicados([Bind(Prefix = "Form")] HorarioComunicadosFormModel form, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(HorarioComunicados)) });
        }

        var centerId = CenterId.From(activeScope.CenterId);
        if (ModelState.IsValid)
        {
            var result = await communicationSchedule.SaveAsync(new SaveFamilyCommunicationScheduleCommand(
                activeScope.ProfileScopeId, centerId, form.Version, form.HoraPublicacion, form.MargenMinutos, form.ResumenFrecuencia), ct);
            if (result.Ok)
            {
                TempData["Mensaje"] = "Horario de los comunicados guardado. La hora y el margen se aplican a los comunicados que se guarden a partir de ahora; la frecuencia del resumen, desde ya.";
                return RedirectToAction(nameof(HorarioComunicados));
            }

            ModelState.AddModelError(string.Empty, result.Error!.Code switch
            {
                ApplicationFailureCode.Conflict => "Otra persona ha cambiado el horario desde que abriste la pantalla. Recarga para ver el vigente; lo que has escrito sigue aquí.",
                ApplicationFailureCode.InvalidInput => "Revisa la hora, el margen (de 0 a 1440 minutos) y la frecuencia del resumen.",
                ApplicationFailureCode.AccessDenied => "No tienes acceso a esta pantalla.",
                _ => result.Error.Message,
            });
        }

        var view = await communicationSchedule.ReadAsync(activeScope.ProfileScopeId, centerId, ct);
        return View(new HorarioComunicadosViewModel(view.Ok ? view.Value : null, form));
    }
}
