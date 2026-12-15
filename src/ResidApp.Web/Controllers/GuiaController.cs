using Microsoft.AspNetCore.Mvc;
using ResidApp.Web.Models;

namespace ResidApp.Web.Controllers;

/// <summary>Guía por perfil: «soy X, ¿cómo hago Y?». Pide sesión, como el Manual y el Flujo de trabajo, y la ve cualquier perfil: no contiene datos de nadie.</summary>
public class GuiaController(GuiaCatalogo catalogo) : Controller
{
    public IActionResult Index() => View(catalogo);

    /// <summary>El capítulo «Para todos». La ruta literal gana a «Guia/{slug}».</summary>
    [HttpGet("Guia/" + GuiaComun.Slug)]
    public IActionResult Comun() => catalogo.Comun is { } comun ? View(comun) : NotFound();

    [HttpGet("Guia/preguntas")]
    public IActionResult Preguntas() => View(catalogo);

    [HttpGet("Guia/matriz")]
    public IActionResult Matriz() => View(catalogo);

    [HttpGet("Guia/glosario")]
    public IActionResult Glosario() => catalogo.Glosario is null ? NotFound() : View(catalogo);

    /// <summary>Todas las guías en un solo documento, para imprimir.</summary>
    [HttpGet("Guia/todo")]
    public IActionResult Todo() => View(catalogo);

    [HttpGet("Guia/{slug}")]
    public IActionResult Perfil(string slug)
    {
        var perfil = catalogo.Perfil(slug);
        return perfil is null ? NotFound() : View(perfil);
    }
}
