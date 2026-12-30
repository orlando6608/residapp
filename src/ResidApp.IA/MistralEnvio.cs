using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace ResidApp.IA;

/// <summary>
/// El envío a Mistral que comparten el dictado (<c>MistralClient</c>) y la voz de «Pregunta a ResidApp» (<see cref="PreguntaVoz"/>), cada uno con su propio
/// <see cref="HttpClient"/> (su clave y su dirección). Un tiempo de espera y <b>un</b> reintento (ninguno en la ayuda hablada: quien pregunta de viva voz no espera el doble), solo ante un fallo transitorio (429, 5xx, red o tiempo agotado). Registra la
/// operación, el modelo, el estado, el tamaño del audio, la duración, los tokens y a qué servidor se llamó; <b>nunca</b> el audio, el texto ni el prompt, ni el cuerpo de un
/// error (ADR 0011 y 0022, apartado 7). Cualquier fallo sale como <see cref="NoDisponible"/>, sin detalles que puedan llevar contenido.
/// </summary>
internal static class MistralEnvio
{
    public const string NoDisponible = "VOICE_DICTATION_UNAVAILABLE";

    public static async Task<string> EnviarAsync(
        HttpClient http, ILogger logger, TimeSpan wait, string operation, string model, long audioBytes, string route, Func<HttpContent> content, CancellationToken ct,
        int maxAttempts = 2)
    {
        var clock = Stopwatch.StartNew();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                using var request = content();
                using var response = await http.PostAsync(route, request, ct);
                var status = (int)response.StatusCode;
                var transient = status == 429 || status >= 500;
                if (response.IsSuccessStatusCode)
                {
                    var body = await response.Content.ReadAsStringAsync(ct);
                    Log(http, logger, operation, model, audioBytes, clock.ElapsedMilliseconds, status, body);
                    return body;
                }
                if (!transient || attempt >= maxAttempts)
                {
                    logger.LogWarning("IA {Operacion}: modelo {Modelo}, respuesta {Estado}, {Ms} ms, en {Servidor}",
                        operation, model, status, clock.ElapsedMilliseconds, http.BaseAddress?.Host);
                    throw new InvalidOperationException(NoDisponible);
                }
                logger.LogInformation("IA {Operacion}: respuesta {Estado}, se reintenta una vez", operation, status);
            }
            catch (HttpRequestException) when (attempt < maxAttempts)
            {
                logger.LogInformation("IA {Operacion}: fallo de red, se reintenta una vez", operation);
            }
            catch (TaskCanceledException) when (attempt < maxAttempts && !ct.IsCancellationRequested)
            {
                logger.LogInformation("IA {Operacion}: tiempo agotado, se reintenta una vez", operation);
            }
            catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException && !ct.IsCancellationRequested)
            {
                logger.LogWarning("IA {Operacion}: modelo {Modelo}, fallo definitivo de red o de tiempo, en {Servidor}", operation, model, http.BaseAddress?.Host);
                throw new InvalidOperationException(NoDisponible);
            }
            await Task.Delay(wait, ct);
        }
    }

    private static void Log(HttpClient http, ILogger logger, string operation, string model, long audioBytes, long milliseconds, int status, string body)
    {
        long? promptTokens = null, completionTokens = null;
        try
        {
            var usage = JsonNode.Parse(body)?["usage"];
            promptTokens = usage?["prompt_tokens"]?.GetValue<long>();
            completionTokens = usage?["completion_tokens"]?.GetValue<long>();
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException or FormatException)
        {
            // Sin cifras de uso: no es un fallo.
        }
        logger.LogInformation(
            "IA {Operacion}: modelo {Modelo}, respuesta {Estado}, {Bytes} bytes de audio, {Ms} ms, tokens {Entrada}/{Salida}, en {Servidor}",
            operation, model, status, audioBytes, milliseconds, promptTokens, completionTokens, http.BaseAddress?.Host);
    }
}
