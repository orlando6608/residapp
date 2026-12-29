using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// La ayuda de uso por escrito (ADR 0024), para Auxiliar y Enfermería. El perfil sale del ámbito activo y solo elige en qué fichas se busca: la Guía entera la puede ver
/// cualquier perfil. La pregunta llega en el cuerpo de un POST, nunca en la dirección (los registros de peticiones de la Web App, si se encendieran, la guardarían), y no
/// se guarda, no se anota y no va en ningún mensaje de error. La página sirve también si falla el JavaScript del panel.
/// </summary>
[Route("Ayuda")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class AyudaController(AyudaDeUso ayuda) : Controller
{
    public const string RateLimitPolicy = "ayuda-de-uso";

    /// <summary>La lleva el panel: con ella vuelve solo la respuesta, y sin ella, la página entera.</summary>
    public const string Cabecera = "X-Ayuda-ResidApp";

    private SystemProfile? Perfil => ActiveProfileScopeCookie.Read(Request)?.Profile is { } perfil && BuscadorAyuda.Perfiles.Contains(perfil) ? perfil : null;

    [HttpGet]
    public IActionResult Index() => Perfil is null ? NotFound() : View(AyudaViewModel.Vacia);

    /// <summary>La pregunta se lee del formulario y no como parámetro: con el registro a nivel de traza, ASP.NET anota los parámetros de cada acción.</summary>
    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(RateLimitPolicy)]
    public async Task<IActionResult> Preguntar(CancellationToken ct)
    {
        if (Perfil is not { } perfil)
        {
            return NotFound();
        }

        var texto = (await Request.ReadFormAsync(ct))["pregunta"].ToString().Trim();
        var modelo = texto.Length switch
        {
            0 => new AyudaViewModel("Escribe tu duda y pulsa «Preguntar».", null),
            > AyudaDeUso.MaxCaracteres => new AyudaViewModel($"Es demasiado larga: como mucho, {AyudaDeUso.MaxCaracteres} caracteres.", null),
            _ => new AyudaViewModel(null, ayuda.Contestar(perfil, texto)),
        };
        return Request.Headers.ContainsKey(Cabecera) ? PartialView("_Respuesta", modelo) : View("Index", modelo);
    }
}
