namespace ResidApp.IA;

/// <summary>
/// La IA de la aplicación (ADR 0011). Estos ajustes son los del dictado de «Registrar cambio» (ADR 0009); «Pregunta a ResidApp» (ADR 0022 y 0023) tiene los suyos y su
/// propia clave (<see cref="PreguntaVozOptions"/> y <see cref="PreguntaTextoOptions"/>). Un solo proveedor autorizado, Mistral. Añadir otro proveedor es un cambio legal
/// (contrato de encargado, región de proceso, EIPD) y exige un ADR nuevo: no basta con cambiar un ajuste, y por eso la aplicación no arranca si se configura uno que no está en
/// <see cref="ProveedoresAutorizados"/>.
/// Sin clave, el dictado está desactivado. La clave va en los user-secrets o en un ajuste de la Web App (IA__Mistral__ApiKey), nunca en
/// appsettings.json.
/// </summary>
public sealed class IaOptions
{
    public const string Section = "IA";
    public const string RateLimitPolicy = "dictado";

    public static readonly IReadOnlyList<string> ProveedoresAutorizados = ["Mistral"];

    /// <summary>
    /// Los modelos con los que arranca la aplicación, con su nombre fijo (lectura del DPO del 2026-12-23). Un modelo nuevo entra aquí con un cambio de código
    /// revisado, y solo si: no es «Labs» ni «Public Preview» (Mistral no les aplica la desactivación del entrenamiento ni la retención cero), lo cubre la
    /// retención cero, lo ofrece la dirección europea y su nombre no es un alias que se mueve (como «-latest», que puede cambiar de modelo sin aviso).
    /// <c>voxtral-mini-2602</c> está en desuso: Mistral lo retira entre febrero y abril de 2027 (ver docs/prompts-ia/avisos-abiertos.md).
    /// </summary>
    public static readonly IReadOnlyList<string> ModelosVozAutorizados = ["voxtral-mini-2602"];

    /// <inheritdoc cref="ModelosVozAutorizados"/>
    public static readonly IReadOnlyList<string> ModelosTextoAutorizados = ["mistral-small-2603"];

    public string Proveedor { get; set; } = "Mistral";

    public MistralOptions Mistral { get; set; } = new();

    /// <summary>Peticiones de dictado por minuto y cuenta.</summary>
    public int PeticionesPorMinuto { get; set; } = 6;

    /// <summary>Hay un proveedor autorizado y una clave: el dictado se ofrece. Sin clave, el endpoint responde 404.</summary>
    public bool Activa => !string.IsNullOrWhiteSpace(Mistral.ApiKey);

    /// <summary>Falla cerrado: un proveedor o un modelo que no está en su lista autorizada impide arrancar.</summary>
    public static void Validate(IaOptions options)
    {
        if (!ProveedoresAutorizados.Contains(options.Proveedor, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"IA:Proveedor «{options.Proveedor}» no está autorizado. Los autorizados son: {string.Join(", ", ProveedoresAutorizados)}. " +
                "Añadir otro exige un ADR (contrato de encargado, región de proceso y EIPD), no basta con cambiar un ajuste.");
        }

        ValidateModel("IA:Mistral:ModeloVoz", options.Mistral.ModeloVoz, ModelosVozAutorizados);
        ValidateModel("IA:Mistral:ModeloTexto", options.Mistral.ModeloTexto, ModelosTextoAutorizados);
    }

    private static void ValidateModel(string setting, string model, IReadOnlyList<string> allowed)
    {
        if (!allowed.Contains(model, StringComparer.Ordinal))
        {
            throw new InvalidOperationException(
                $"{setting} «{model}» no está autorizado. Los autorizados son: {string.Join(", ", allowed)}. Añadir otro es un cambio de código revisado " +
                "(ni «Labs» ni «Public Preview», cubierto por la retención cero, ofrecido por la dirección europea y sin alias como «-latest»), no basta con cambiar un ajuste.");
        }
    }
}

public sealed class MistralOptions
{
    /// <summary>Las dos direcciones son fijas a propósito: la clave y el audio solo van a Mistral, no a donde diga un ajuste.
    /// Para esta, la general, Mistral no se compromete a una ubicación de tratamiento (ADR 0011).</summary>
    public const string BaseUrl = "https://api.mistral.ai/";

    /// <summary>La europea: Mistral anuncia que la inferencia se ejecuta en centros de datos de la UE y de la AELC (ADR 0011).</summary>
    public const string BaseUrlUe = "https://api.eu.mistral.ai/";

    /// <summary>Fuerza la europea también en un entorno de desarrollo. Ningún ajuste fuerza la general fuera de él.</summary>
    public bool SoloUe { get; set; }

    /// <summary>La general solo en un entorno que declara ser de desarrollo; en producción o en un entorno sin declarar, la europea.</summary>
    public string Direccion(bool entornoDeDesarrollo) => entornoDeDesarrollo && !SoloUe ? BaseUrl : BaseUrlUe;

    public string? ApiKey { get; set; }

    /// <summary>Uno de <see cref="IaOptions.ModelosVozAutorizados"/>; si no, la aplicación no arranca.</summary>
    public string ModeloVoz { get; set; } = "voxtral-mini-2602";

    /// <summary>Uno de <see cref="IaOptions.ModelosTextoAutorizados"/>; si no, la aplicación no arranca.</summary>
    public string ModeloTexto { get; set; } = "mistral-small-2603";

    public int TiempoEsperaSegundos { get; set; } = 60;

    /// <summary>Espera antes del único reintento ante un fallo transitorio.</summary>
    public int EsperaReintentoMilisegundos { get; set; } = 1000;
}
