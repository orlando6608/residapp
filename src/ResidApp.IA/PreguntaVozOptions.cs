namespace ResidApp.IA;

/// <summary>
/// Los ajustes de la voz de «Pregunta a ResidApp» en Documentos de CJ (ADR 0022, paso 3), aparte de los del dictado: su clave de Mistral (<c>IA__Pregunta__ApiKey</c>, de un
/// espacio de trabajo propio con su tope de gasto) y su modelo. La dirección no es un ajuste: siempre la europea (decisión de Orlando, 2026-12-23), en cualquier entorno.
/// Quitar la clave del dictado no apaga la página, ni quitar esta apaga el dictado. Sin clave o con un modelo fuera de <see cref="ModelosAutorizados"/>, el micrófono no se
/// ofrece. El interruptor y los límites son de la página (<c>PendientesCj:Pregunta:…</c>).
/// </summary>
public sealed class PreguntaVozOptions
{
    public const string Section = "IA:Pregunta";

    /// <summary>La europea: Mistral anuncia que la inferencia se ejecuta en centros de datos de la UE y de la AELC (ADR 0011). Fija a propósito: ningún ajuste la cambia.</summary>
    public const string Direccion = "https://api.eu.mistral.ai/";

    /// <summary>
    /// Los modelos con los que se ofrece el micrófono, con su nombre fijo (lectura del DPO, apartado 15.7). Uno nuevo entra con un cambio de código revisado, y solo si: no es
    /// «Labs» ni «Public Preview» (Mistral no les aplica la desactivación del entrenamiento ni la retención cero), lo cubre la retención cero, lo ofrece la dirección europea
    /// y su nombre no es un alias que se mueve (como «-latest»). <c>voxtral-mini-2602</c> está en desuso: Mistral lo retira entre febrero y abril de 2027.
    /// </summary>
    public static readonly IReadOnlyList<string> ModelosAutorizados = ["voxtral-mini-2602"];

    public string? ApiKey { get; set; }

    public string Modelo { get; set; } = "voxtral-mini-2602";

    public int TiempoEsperaSegundos { get; set; } = 30;

    /// <summary>Espera antes del único reintento ante un fallo transitorio.</summary>
    public int EsperaReintentoMilisegundos { get; set; } = 1000;

    /// <summary>Hay clave y un modelo autorizado. El micrófono pide además el interruptor y el responsable (los mira la página).</summary>
    public bool Lista => !string.IsNullOrWhiteSpace(ApiKey) && ModelosAutorizados.Contains(Modelo, StringComparer.Ordinal);
}
