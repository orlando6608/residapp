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
    public const string Idioma = Transcripcion.Idioma;

    /// <summary>Los tipos de audio que se aceptan (los que graba el navegador), con la extensión del fichero que se manda.</summary>
    public static IReadOnlyDictionary<string, string> Tipos => Transcripcion.Tipos;

    /// <summary>El texto entendido, sin espacios en los extremos (vacío si no se ha entendido nada). Si no se puede, <see cref="InvalidOperationException"/>.</summary>
    public Task<string> TranscribirAsync(byte[] audio, string tipo, CancellationToken ct) =>
        Transcripcion.PedirAsync(
            http, logger, TimeSpan.FromMilliseconds(options.Value.EsperaReintentoMilisegundos), Operacion, options.Value.Modelo, audio, tipo, maxAttempts: 2, ct);
}
