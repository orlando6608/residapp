using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ResidApp.IA;

/// <summary>
/// Pasa a texto una pregunta hablada de «Pregunta a ResidApp» con Voxtral (ADR 0022, paso 3). Es su propio cliente, con su clave y la dirección europea fijadas al
/// registrarlo, y no el transcriptor del dictado: no implementa sus puertos ni lee sus ajustes (lectura del DPO, apartado 12, cautela 1; lo vigila AislamientoIaTests).
/// A Mistral solo le manda el modelo, el idioma (castellano, fijado aquí) y el audio: nada de diarización, marcas de tiempo, voces de referencia ni contexto (ADR 0022,
/// apartado 2). El audio llega ya en memoria y no se escribe en ningún sitio. El registro sigue la regla de <see cref="MistralEnvio"/>, con su propia operación.
/// </summary>
public sealed class PreguntaVoz(HttpClient http, IOptions<PreguntaVozOptions> options, ILogger<PreguntaVoz> logger)
{
    public const string Operacion = "pregunta-voz";
    public const string Idioma = "es";

    /// <summary>Los tipos de audio que se aceptan (los que graba el navegador), con la extensión del fichero que se manda.</summary>
    public static readonly IReadOnlyDictionary<string, string> Tipos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
    {
        ["audio/webm"] = ".webm",
        ["audio/ogg"] = ".ogg",
        ["audio/mp4"] = ".mp4",
    };

    /// <summary>El texto entendido, sin espacios en los extremos (vacío si no se ha entendido nada). Si no se puede, <see cref="InvalidOperationException"/>.</summary>
    public async Task<string> TranscribirAsync(byte[] audio, string tipo, CancellationToken ct)
    {
        if (!Tipos.TryGetValue(tipo, out var extension))
        {
            throw new ArgumentException("Tipo de audio no admitido.", nameof(tipo));
        }

        var modelo = options.Value.Modelo;
        var body = await MistralEnvio.EnviarAsync(
            http, logger, TimeSpan.FromMilliseconds(options.Value.EsperaReintentoMilisegundos), Operacion, modelo, audio.Length, "v1/audio/transcriptions", () =>
            {
                var file = new ByteArrayContent(audio);
                file.Headers.ContentType = new MediaTypeHeaderValue(tipo.ToLowerInvariant());
                return new MultipartFormDataContent
                {
                    { new StringContent(modelo), "model" },
                    { new StringContent(Idioma), "language" },
                    { file, "file", "audio" + extension },
                };
            }, ct);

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
