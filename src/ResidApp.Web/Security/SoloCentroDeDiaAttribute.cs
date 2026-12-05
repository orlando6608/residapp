using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ResidApp.Domain.Platform;

namespace ResidApp.Web.Security;

/// <summary>
/// La pantalla solo existe en un centro con servicio de Centro de Día, solo o con otros (ADR 0019 y 0020): una Residencia no anota la asistencia diaria. Si el centro del ámbito activo no lo ofrece, no se hace nada y se vuelve al inicio con un
/// aviso, aunque la dirección se escriba a mano. El tipo lo fija el middleware desde la base de datos (<see cref="CurrentCenterService"/>), no la cookie; el almacén lo vuelve a comprobar en cada operación.
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class SoloCentroDeDiaAttribute : ActionFilterAttribute
{
    public const string Aviso = "La asistencia diaria solo existe en un Centro de Día.";

    public override void OnActionExecuting(ActionExecutingContext context)
    {
        var unread = UnreadCenterData.TypeUnread(context.HttpContext);
        if (!unread && CurrentCenterService.Offers(CenterServiceType.CentroDeDia))
        {
            return;
        }

        if (context.Controller is Controller controller)
        {
            // El Inicio solo pinta «ErrorInicio».
            controller.TempData["ErrorInicio"] = unread ? UnreadCenterData.TypeBlocked : Aviso;
        }

        context.Result = new RedirectToActionResult("Index", "Home", null);
    }
}
