using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using ResidApp.Application.UseCases;
using ResidApp.IA;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// La ayuda de uso preguntando de viva voz (ADR 0025, paso 1), para Auxiliar y Enfermería. El cuerpo es el audio tal cual y la respuesta son datos: lo que se dice y lo que se enseña,
/// por separado. Antes de leer el audio se comprueba que hay clave, que el ámbito es de la cuenta, el perfil y que el centro aceptó la ficha 2 del módulo: si algo falta, 404, y si no se
/// puede leer, un error; en ningún caso sale nada. Ni el audio ni el texto se guardan, se anotan ni van en un mensaje de error. No deja línea de auditoría (ADR 0025, apartado 8).
/// </summary>
[Route("Ayuda/Hablar")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AyudaHabladaController(CenterModuleAccess modulos, IOptions<AyudaVozOptions> voz) : Controller
{
    public const string RateLimitPolicy = "ayuda-hablada";
    public const string PorMinutoClave = "IA:Ayuda:PorMinuto";

    /// <summary>De sobra para los 15 segundos que graba el navegador, y poco para otra cosa.</summary>
    public const int MaxAudioBytes = 512 * 1024;

    /// <summary>
    /// Si a esta persona se le ofrece el micrófono. Lo pregunta la plantilla en todas las pantallas del perfil, así que un fallo al leerlo no las tumba: queda la ayuda escrita, que
    /// hace lo mismo y no pierde ningún dato (excepción a la norma de los fallos de lectura decidida por Orlando, 2026-12-30). La comprobación que vale es la de <see cref="Hablar"/>. Sin la clave no se consulta la base.
    /// </summary>
    public static async Task<bool> SeOfreceAsync(HttpContext contexto, Guid ambitoId)
    {
        if (!contexto.RequestServices.GetRequiredService<IOptions<AyudaVozOptions>>().Value.Lista)
        {
            return false;
        }

        try
        {
            return await contexto.RequestServices.GetRequiredService<CenterModuleAccess>().SpokenHelpScopeAsync(ambitoId, contexto.RequestAborted) is not null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return false;
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> Hablar(
        [FromServices] AyudaVoz transcriptor, [FromServices] AyudaHablada ayuda, [FromServices] TopeAyudaHablada tope, CancellationToken ct)
    {
        if (!voz.Value.Lista || ActiveProfileScopeCookie.Read(Request) is not { } activo
            || await modulos.SpokenHelpScopeAsync(activo.ProfileScopeId, ct) is not { } ambito || !BuscadorAyuda.Perfiles.Contains(ambito.Profile))
        {
            return NotFound(new { mensaje = "Aquí no se puede preguntar hablando. Escribe tu duda." });
        }

        // Solo el tipo, sin parámetros (como el códec): lo que se manda a Mistral sale de la lista cerrada, no de lo que diga quien llama.
        if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var tipo) || tipo.MediaType.Value is not { } nombre || !AyudaVoz.Tipos.ContainsKey(nombre))
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        // A memoria y sin formulario: los de ASP.NET pasan a un fichero temporal al crecer.
        using var audio = new MemoryStream();
        var trozo = new byte[16 * 1024];
        int leidos;
        while ((leidos = await Request.Body.ReadAsync(trozo, ct)) > 0)
        {
            if (audio.Length + leidos > MaxAudioBytes)
            {
                return StatusCode(StatusCodes.Status413PayloadTooLarge);
            }

            audio.Write(trozo, 0, leidos);
        }

        if (audio.Length == 0)
        {
            return BadRequest();
        }

        if (!tope.Reservar(ambito.CenterId))
        {
            return StatusCode(StatusCodes.Status429TooManyRequests, new { mensaje = "Hoy ya se han hecho todas las preguntas habladas de tu centro. Escribe tu duda." });
        }

        string texto;
        try
        {
            texto = await transcriptor.TranscribirAsync(audio.ToArray(), nombre, ct);
        }
        catch (InvalidOperationException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { mensaje = "No se ha podido pasar a texto lo que has dicho. Vuelve a intentarlo o escribe tu duda." });
        }

        var respuesta = ayuda.Contestar(ambito.Profile, texto);
        return Ok(new
        {
            fin = respuesta.Fin switch
            {
                FinDeAyudaHablada.Contestada => "contestada",
                FinDeAyudaHablada.ConDudas => "con-dudas",
                _ => "no-se-contesta",
            },
            entendido = respuesta.Entendido,
            decir = respuesta.Decir,
            avisos = respuesta.Avisos,
            fichas = respuesta.Fichas.Select(entrada => new
            {
                titulo = entrada.Ficha.Pregunta,
                antes = entrada.Ficha.Antes.Select(antes => GuiaTexto.Html(antes).Value),
                pasos = entrada.Ficha.Pasos.Select(paso => new { html = GuiaTexto.Html(paso.Texto).Value, decir = GuiaTexto.Plano(paso.Texto) }),
                enlace = Url.Ficha(entrada.Slug, entrada.Ficha.Codigo, enTodo: false),
            }),
        });
    }
}
