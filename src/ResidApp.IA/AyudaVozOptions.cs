namespace ResidApp.IA;

/// <summary>
/// Los ajustes de la ayuda hablada (ADR 0025, apartado 9): su clave de Mistral (<c>IA__Ayuda__ApiKey</c>, de un espacio de trabajo propio con su tope de gasto) y su modelo, aparte de
/// los del dictado y de los de «Pregunta a ResidApp». Quitar una clave no apaga lo de las otras. La dirección no es un ajuste: siempre la europea
/// (<see cref="PreguntaVozOptions.Direccion"/>). Sin clave, o con un modelo que no está autorizado, no se ofrece el micrófono a nadie.
/// </summary>
public sealed class AyudaVozOptions
{
    public const string Section = "IA:Ayuda";

    public string? ApiKey { get; set; }

    public string Modelo { get; set; } = "voxtral-mini-2602";

    public int TiempoEsperaSegundos { get; set; } = 10;

    /// <summary>Hay clave y un modelo autorizado. Además hace falta que el centro tenga el módulo con la ficha 2 (lo mira quien llama).</summary>
    public bool Lista => !string.IsNullOrWhiteSpace(ApiKey) && PreguntaVozOptions.ModelosAutorizados.Contains(Modelo, StringComparer.Ordinal);
}
