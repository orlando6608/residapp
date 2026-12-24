namespace ResidApp.IA;

/// <summary>
/// Los ajustes de las respuestas con IA de «Pregunta a ResidApp» en Documentos de CJ (ADR 0023): la misma clave de Mistral que el micrófono de la página
/// (<c>IA__Pregunta__ApiKey</c>, de su espacio de trabajo con tope de gasto) y sus propios modelos. La dirección no es un ajuste: siempre la europea
/// (<see cref="PreguntaVozOptions.Direccion"/>). Sin clave, o con un ajuste que no está en sus listas, no contesta la IA. El interruptor y los límites son de la
/// página (<c>PendientesCj:Pregunta:…</c>).
/// </summary>
public sealed class PreguntaTextoOptions
{
    /// <summary>Los modelos que pueden elegir qué se lee, con su nombre fijo. Uno nuevo entra con un cambio de código revisado y las mismas condiciones que los de la voz.</summary>
    public static readonly IReadOnlyList<string> ModelosParaElegir = ["mistral-small-2603"];

    /// <summary>Los que pueden redactar. Uno nuevo necesita, además, superar la prueba de precisión (<c>tools/PruebaPregunta</c>): el pequeño no la superó.</summary>
    public static readonly IReadOnlyList<string> ModelosParaRedactar = ["mistral-large-4-0"];

    private static readonly string[] Razonamientos = ["low", "medium", "high"];

    public string? ApiKey { get; set; }

    /// <summary>El que elige qué fichas hay que leer: el pequeño, que es rápido.</summary>
    public string ModeloElegir { get; set; } = "mistral-small-2603";

    /// <summary>El que redacta la respuesta: el grande, porque el pequeño confundía conceptos parecidos (cerrar un turno y cerrar un episodio) en la prueba de precisión.</summary>
    public string ModeloTexto { get; set; } = "mistral-large-4-0";

    /// <summary>Cuánto razona antes de redactar (<c>reasoning_effort</c>). Lo que razona no se usa ni se registra.</summary>
    public string Razonamiento { get; set; } = "low";

    /// <summary>Lo que se espera por cada llamada. La respuesta normal más lenta de la prueba de precisión tardó unos 35 segundos.</summary>
    public int TiempoEsperaSegundos { get; set; } = 40;

    /// <summary>Lo que se espera por la respuesta entera: da para repetir una llamada que se ha quedado colgada. Pasado ese tiempo, se deja.</summary>
    public int TiempoTotalSegundos { get; set; } = 80;

    /// <summary>Espera antes del único reintento ante un fallo transitorio.</summary>
    public int EsperaReintentoMilisegundos { get; set; } = 1000;

    /// <summary>Hay clave, y los modelos y el razonamiento son de los admitidos. La página pide además el interruptor y el responsable.</summary>
    public bool Lista => !string.IsNullOrWhiteSpace(ApiKey) && ModelosParaElegir.Contains(ModeloElegir) && ModelosParaRedactar.Contains(ModeloTexto) && Razonamientos.Contains(Razonamiento);
}
