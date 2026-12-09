using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using ResidApp.Domain.Platform;

namespace ResidApp.Web.Security;

/// <summary>
/// La pantalla solo existe en un centro con servicio de Centro de Día, solo o con otros (ADR 0019 y 0020): una Residencia no anota la asistencia diaria. Si el centro del ámbito activo no lo ofrece, no se hace nada y se vuelve al inicio con un
/// aviso, aunque la dirección se escriba a mano. El tipo lo fija el middleware desde la base de datos (<see cref="CurrentCenterService"/>), no la cookie; el almacén lo vuelve a comprobar en cada operación.
/// Excepción (B3a, ADR 0020 punto 8): tras dar de baja el servicio, quien consulta la asistencia (Administración, Enfermería y Medicina) puede <b>leer</b> lo que quedó anotado; las peticiones que escriben se rechazan
/// igual (<see cref="ReadOnly"/> dice que la petición es así).
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public sealed class SoloCentroDeDiaAttribute : ActionFilterAttribute
{
    public const string Aviso = "La asistencia diaria solo existe en un Centro de Día.";

    private static readonly object ReadOnlyKey = new();

    /// <summary>La petición entró en modo solo consulta: el centro ya no ofrece Centro de Día pero conserva lo anotado.</summary>
    public static bool ReadOnly(HttpContext context) => context.Items.ContainsKey(ReadOnlyKey);

    public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var unread = UnreadCenterData.TypeUnread(context.HttpContext);
        if (!unread && CurrentCenterService.Offers(CenterServiceType.CentroDeDia))
        {
            await next();
            return;
        }

        // Sin el servicio, solo se lee (GET) y solo si la asistencia llegó a encenderse; con un fallo de lectura no se sabe y no se abre.
        var state = HttpMethods.IsGet(context.HttpContext.Request.Method)
            ? await context.HttpContext.RequestServices.GetRequiredService<AttendanceReadOnlyProbe>().ReadAsync(context.HttpContext)
            : AttendanceReadOnlyState.NotApplicable;
        if (state == AttendanceReadOnlyState.ReadOnly)
        {
            context.HttpContext.Items[ReadOnlyKey] = true;
            await next();
            return;
        }

        if (context.Controller is Controller controller)
        {
            // El Inicio solo pinta «ErrorInicio».
            controller.TempData["ErrorInicio"] = unread || state == AttendanceReadOnlyState.Unread ? UnreadCenterData.TypeBlocked : Aviso;
        }

        context.Result = new RedirectToActionResult("Index", "Home", null);
    }
}
