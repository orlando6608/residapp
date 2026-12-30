using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace ResidApp.IA;

/// <summary>
/// Pide a Voxtral el texto de un audio, para los dos clientes que transcriben preguntas: <see cref="PreguntaVoz"/> (ADR 0022) y <see cref="AyudaVoz"/> (ADR 0025), cada uno con su
/// <see cref="HttpClient"/> (su clave). Solo manda el modelo, el idioma y el audio, que llega en memoria y no se escribe en ningún sitio.
/// </summary>
internal static class Transcripcion
{
    public const string Idioma = "es";

    public static readonly IReadOnlyDictionary<string, string> Tipos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["audio/webm"] = ".webm",
        ["audio/ogg"] = ".ogg",
        ["audio/mp4"] = ".mp4",
    };

    public static async Task<string> PedirAsync(
        HttpClient http, ILogger logger, TimeSpan wait, string operacion, string modelo, byte[] audio, string tipo, int maxAttempts, CancellationToken ct)
    {
        if (!Tipos.TryGetValue(tipo, out var extension))
        {
            throw new ArgumentException("Tipo de audio no admitido.", nameof(tipo));
        }

        var body = await MistralEnvio.EnviarAsync(
            http, logger, wait, operacion, modelo, audio.Length, "v1/audio/transcriptions", () =>
            {
                var file = new ByteArrayContent(audio);
                file.Headers.ContentType = new MediaTypeHeaderValue(tipo.ToLowerInvariant());
                return new MultipartFormDataContent
                {
                    { new StringContent(modelo), "model" },
                    { new StringContent(Idioma), "language" },
                    { file, "file", "audio" + extension },
                };
            }, ct, maxAttempts);

        // Sin el campo, o si no es JSON, la respuesta no es la esperada: no disponible, sin el mensaje del analizador (puede citar un trozo del cuerpo). Con el campo
        // vacío (un silencio), no se ha entendido nada: no es un fallo.
        string? texto;
        try
        {
            texto = JsonNode.Parse(body)?["text"]?.GetValue<string>();
        }
        catch (JsonException)
        {
            texto = null;
        }

        return texto?.Trim() ?? throw new InvalidOperationException(MistralEnvio.NoDisponible);
    }
}
