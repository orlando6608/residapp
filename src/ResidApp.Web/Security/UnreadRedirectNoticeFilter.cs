using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Extensions.Options;
using ResidApp.Application.Errors;

namespace ResidApp.Web.Security;

/// <summary>
/// Aviso general de los fallos de lectura (decisión de Orlando, 2026-11-29). Muchas acciones, si no se puede leer lo que se va a abrir o a cambiar, vuelven a otra pantalla sin decir nada, y al
/// enviar un formulario parece que se ha guardado. Si durante la petición ha fallado algo por un motivo que no es la falta de acceso, un dato incorrecto ni un conflicto, y se responde con una
/// redirección que no lleva ya su propio aviso, la pantalla de destino lo dice (lo pintan las plantillas de página). Sin acceso se sigue volviendo sin explicar, como si no existiera.
/// </summary>
public sealed class UnreadRedirectNoticeFilter : IResultFilter
{
    private const string TempDataKey = "AvisoSinCargar";
    public const string OpeningMessage = "No se ha podido cargar lo que ibas a abrir, así que ves esta otra pantalla. Vuelve a intentarlo.";
    public const string SendingMessage =
        "No se ha podido completar lo que has enviado, así que ves esta otra pantalla. Comprueba si se ha guardado antes de repetirlo.";

    /// <summary>Las claves con las que las pantallas ya explican qué ha pasado.</summary>
    private static readonly string[] OwnNotices = ["Mensaje", "Error", "ErrorInicio", "FotoError", "LogoError"];

    private static readonly object Failed = new();

    /// <summary>Lo llama el observador de fallos de los casos de uso (Program.cs). Fuera de una petición no hay nada que recordar.</summary>
    public static void Record(HttpContext? context, ApplicationFailure failure)
    {
        if (failure.Code == ApplicationFailureCode.Unavailable && context is not null)
        {
            context.Items[Failed] = true;
        }
    }

    /// <summary>Si en esta petición ha fallado una lectura: quien iba a poner su propio aviso al volver a otra pantalla deja que salga el general.</summary>
    public static bool ReadFailed(HttpContext context) => context.Items.ContainsKey(Failed);

    /// <summary>El aviso que dejó la vuelta anterior, o null. Solo abre TempData si la petición trae su cookie: abrirlo sin ella añadiría a todas las páginas, también a las públicas, una cabecera
    /// Set-Cookie que la borra.</summary>
    public static string? Pending(ViewContext view)
    {
        var cookie = view.HttpContext.RequestServices.GetRequiredService<IOptions<CookieTempDataProviderOptions>>().Value.Cookie.Name!;
        return view.HttpContext.Request.Cookies.ContainsKey(cookie) ? view.TempData[TempDataKey] as string : null;
    }

    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.Result is not IKeepTempDataResult || context.Controller is not Controller controller || !context.HttpContext.Items.ContainsKey(Failed))
        {
            return;
        }

        if (!OwnNotices.Any(controller.TempData.ContainsKey))
        {
            controller.TempData[TempDataKey] = HttpMethods.IsPost(context.HttpContext.Request.Method) ? SendingMessage : OpeningMessage;
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
