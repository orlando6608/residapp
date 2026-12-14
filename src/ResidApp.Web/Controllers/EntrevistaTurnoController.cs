using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// La API de la entrevista «Cuéntanos cómo es tu turno» (/entrevista-turno/api; docs/entrevista-turno/README.md). Anónimo como RespuestasCjController: la puerta de las rutas
/// de la persona que contesta es su cookie, que el middleware de Program.cs exige antes de llegar aquí; las de lectura (<c>lectura</c>) son solo de Orlando, con su clave en
/// la cabecera, y el middleware las deja pasar sin cookie. Lo escrito es un borrador que Orlando no recibe hasta que la persona pulsa «Listo para Orlando».
/// Ninguna escritura es un POST: son PUT o DELETE, que un formulario de otra web no puede enviar y que el navegador no manda desde otra web sin pedir permiso (aquí no se
/// concede), además de la cookie SameSite=Lax; por eso no llevan token antiforgery, igual que RespuestasCjController. No se guarda nada antes de aceptar el texto de información.
/// </summary>
[AllowAnonymous]
[Route("entrevista-turno/api")]
[EnableRateLimiting(RateLimitPolicy)]
public sealed partial class EntrevistaTurnoController(EntrevistaTurnoStore store, EntrevistaTurnoAccess access, TimeProvider clock) : ControllerBase
{
    public const string RateLimitPolicy = "entrevista-turno";

    private bool _bodyTooLarge; // lo deja ReadJsonAsync para BodyError

    [GeneratedRegex("^[0-9-]{1,20}$")]
    private static partial Regex VersionRegex();

    /// <summary>Lo que hay guardado, para la propia persona: 204 si no hay nada.</summary>
    [HttpGet("estado")]
    public async Task<IActionResult> Estado(CancellationToken ct)
    {
        var document = await store.ReadAsync(ct);
        return document is null ? NoContent() : Ok(document);
    }

    /// <summary>Acepta la versión <c>version</c> del texto de información: <c>{"version": "2026-12-14"}</c>.</summary>
    [HttpPut("aceptar")]
    public async Task<IActionResult> Aceptar(CancellationToken ct)
    {
        if (await ReadJsonAsync(ct) is not { } body)
        {
            return BodyError();
        }

        using (body)
        {
            if (!body.RootElement.TryGetProperty("version", out var version) || version.ValueKind != JsonValueKind.String || !VersionRegex().IsMatch(version.GetString()!))
            {
                return BadRequest();
            }

            await store.AcceptAsync(version.GetString()!, clock.GetUtcNow(), ct);
            return NoContent();
        }
    }

    /// <summary>Sustituye lo escrito: un objeto con <c>respuestas</c> (objeto). 409 si no se ha aceptado el texto de información.</summary>
    [HttpPut("respuestas")]
    public async Task<IActionResult> Respuestas(CancellationToken ct)
    {
        if (await ReadJsonAsync(ct) is not { } body)
        {
            return BodyError();
        }

        using (body)
        {
            var root = body.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("respuestas", out var answers) || answers.ValueKind != JsonValueKind.Object)
            {
                return BadRequest();
            }

            return await store.SaveAsync(root.Clone(), clock.GetUtcNow(), ct) ? NoContent() : Conflict();
        }
    }

    /// <summary>«Listo para Orlando». 409 si no se ha aceptado el texto de información.</summary>
    [HttpPut("listo")]
    public async Task<IActionResult> Listo(CancellationToken ct)
    {
        if (!Request.HasJsonContentType())
        {
            return StatusCode(StatusCodes.Status415UnsupportedMediaType);
        }

        return await store.MarkReadyAsync(clock.GetUtcNow(), ct) ? NoContent() : Conflict();
    }

    /// <summary>«Retirarme y borrar lo que he escrito»: borra lo escrito y deja solo la anotación sin contenido.</summary>
    [HttpDelete("respuestas")]
    public async Task<IActionResult> Retirar(CancellationToken ct)
    {
        await store.DeleteAsync("retirada", clock.GetUtcNow(), ct);
        return NoContent();
    }

    /// <summary>La lectura de Orlando (tools/entrevista-turno.ps1). Mientras sea un borrador, solo la aceptación y la fecha del último cambio, nunca lo escrito; 204 si no hay
    /// nada.</summary>
    [HttpGet("lectura")]
    public async Task<IActionResult> Lectura(CancellationToken ct)
    {
        if (!access.IsOrlando(Request))
        {
            return await RejectAsync(ct);
        }

        var document = await store.ReadAsync(ct);
        if (document is null)
        {
            return NoContent();
        }

        return Ok(document.Listo is null ? document with { Contenido = null } : document);
    }

    /// <summary>Orlando borra lo escrito al cerrar la entrevista (plazos en docs/entrevista-turno/README.md).</summary>
    [HttpDelete("lectura")]
    public async Task<IActionResult> Borrar(CancellationToken ct)
    {
        if (!access.IsOrlando(Request))
        {
            return await RejectAsync(ct);
        }

        await store.DeleteAsync("borrado", clock.GetUtcNow(), ct);
        return NoContent();
    }

    /// <summary>Una pausa por intento fallido, como en la clave de CJ: no hace fuerte la clave, solo frena los intentos a ritmo de máquina.</summary>
    private async Task<IActionResult> RejectAsync(CancellationToken ct)
    {
        await Task.Delay(TimeSpan.FromSeconds(1), ct);
        return Unauthorized();
    }

    private IActionResult BodyError() =>
        !Request.HasJsonContentType() ? StatusCode(StatusCodes.Status415UnsupportedMediaType)
        : _bodyTooLarge ? StatusCode(StatusCodes.Status413PayloadTooLarge)
        : BadRequest();

    /// <summary>El cuerpo como JSON, si es JSON y no pasa del máximo; null si no.</summary>
    private async Task<JsonDocument?> ReadJsonAsync(CancellationToken ct)
    {
        if (!Request.HasJsonContentType())
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int read;
        while ((read = await Request.Body.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > EntrevistaTurnoStore.MaxBytes)
            {
                _bodyTooLarge = true;
                return null;
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            return JsonDocument.Parse(Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
