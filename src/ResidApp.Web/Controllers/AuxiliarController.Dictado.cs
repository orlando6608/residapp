using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Modules;
using ResidApp.IA;
using ResidApp.Shared;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// Dictado por voz de «Registrar cambio» (ADR 0009 y 0011), solo el servidor: recibe un audio de un residente asignado al Auxiliar y devuelve una
/// <b>sugerencia</b> de áreas y opciones para el formulario, que la persona revisa antes de confirmar nada. No guarda ni el audio ni el texto.
/// Es el módulo opcional <c>DICTADO_VOZ</c> (ADR 0015): sin el módulo en el centro del ámbito, o sin <c>IA:Mistral:ApiKey</c> (el interruptor global), responde 404 (<c>[RequiereModulo]</c>);
/// el caso de uso lo vuelve a comprobar con el centro verificado. La pantalla (botón, micrófono y marca «Sugerido por voz») está en
/// <c>Views/Auxiliar/RegistrarCambio.cshtml</c> y <c>dictado.js</c>.
/// </summary>
public sealed partial class AuxiliarController
{
    /// <summary>El audio más el resto del formulario.</summary>
    private const int MaxDictationRequestBytes = (int)SuggestDailyChangeFromVoice.MaxAudioBytes + 64 * 1024;

    [HttpPost]
    [ValidateAntiForgeryToken]
    [EnableRateLimiting(IaOptions.RateLimitPolicy)]
    [RequiereModulo(CenterModules.DictadoVoz)]
    [RequestSizeLimit(MaxDictationRequestBytes)]
    // El audio, solo en memoria: sin este umbral, ASP.NET pasa a un fichero temporal lo que supera 64 KB (dpo-residapp, 2027-01-01).
    [RequestFormLimits(MultipartBodyLengthLimit = MaxDictationRequestBytes, MemoryBufferThreshold = MaxDictationRequestBytes)]
    public async Task<IActionResult> DictarCambio(Guid residenteId, IFormFile? audio, Guid operacionId, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null || residenteId == Guid.Empty || operacionId == Guid.Empty || audio is null)
        {
            return BadRequest(new { mensaje = "Revisa los datos del dictado." });
        }

        await using var stream = audio.OpenReadStream();
        var result = await service.SuggestDailyChangeFromVoiceAsync(
            new SuggestDailyChangeFromVoiceCommand(
                activeScope.ProfileScopeId, CenterId.From(activeScope.CenterId), ResidentId.From(residenteId),
                stream, audio.Length, audio.ContentType ?? string.Empty, operacionId), ct);

        if (!result.Ok)
        {
            var error = result.Error!;
            return error.Code switch
            {
                ApplicationFailureCode.AccessDenied => StatusCode(StatusCodes.Status403Forbidden, new { mensaje = error.Message }),
                ApplicationFailureCode.InvalidInput => BadRequest(new { mensaje = error.Message }),
                // Al Auxiliar no se le dice el motivo hospitalario de una ausencia (CJ, 2026-12-30), como en FailureText.
                ApplicationFailureCode.Conflict when error.Message == ApplicationResultRunner.ResidentSuspendedMessage => Conflict(new
                {
                    mensaje = "No se ha enviado el audio a transcribir: esta persona consta con ausencia temporal. Si ya ha vuelto, avisa a Administración para que reanude su atención.",
                }),
                ApplicationFailureCode.Conflict => Conflict(new { mensaje = error.Message }),
                _ => StatusCode(StatusCodes.Status503ServiceUnavailable,
                    new { mensaje = "El dictado no está disponible ahora. Puedes rellenar el formulario a mano." }),
            };
        }

        return Json(new
        {
            transcripcion = result.Value!.Transcript,
            areas = result.Value.Areas.Select(a => new
            {
                area = a.Area.ToCode(),
                opciones = a.Options.Select(o => o.ToCode()).ToList(),
                texto = a.Text,
            }).ToList(),
            temperatura = result.Value.Temperature,
            temperaturaDescartada = result.Value.RejectedTemperature,
        });
    }
}
