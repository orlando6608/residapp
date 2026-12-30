using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace ResidApp.IA;

/// <summary>
/// Pasa a texto una duda de uso dicha de viva voz por Auxiliar o Enfermería (ADR 0025, paso 1). Es su propio cliente, con su clave y siempre la dirección europea: no usa los puertos
/// ni los ajustes del dictado ni los de «Pregunta a ResidApp» (lo vigila AislamientoIaTests). A Mistral solo le manda el modelo, el idioma y el audio. Sin reintento: quien pregunta
/// está esperando, y puede repetir o escribir.
/// </summary>
public sealed class AyudaVoz(HttpClient http, IOptions<AyudaVozOptions> options, ILogger<AyudaVoz> logger)
{
    public const string Operacion = "ayuda-voz";

    /// <summary>Los tipos de audio que se aceptan (los que graba el navegador).</summary>
    public static IReadOnlyDictionary<string, string> Tipos => Transcripcion.Tipos;

    /// <summary>El texto entendido (vacío si no se ha entendido nada). Si no se puede, <see cref="InvalidOperationException"/>.</summary>
    public Task<string> TranscribirAsync(byte[] audio, string tipo, CancellationToken ct) =>
        Transcripcion.PedirAsync(http, logger, TimeSpan.Zero, Operacion, options.Value.Modelo, audio, tipo, maxAttempts: 1, ct);
}
