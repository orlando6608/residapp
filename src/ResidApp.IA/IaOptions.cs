namespace ResidApp.IA;

/// <summary>
/// La IA de la aplicación (ADR 0011). Hoy solo la usa el dictado de «Registrar cambio» (ADR 0009); el ADR 0022 aprueba además pasar a texto las preguntas
/// habladas de «Pregunta a ResidApp», sin construir. Un solo proveedor autorizado, Mistral. Añadir otro proveedor es un cambio legal (contrato de encargado,
/// región de proceso, EIPD) y exige un ADR nuevo: no basta con cambiar un ajuste, y por eso la aplicación no arranca si se configura uno que no está en
/// <see cref="ProveedoresAutorizados"/>.
/// Sin clave, el dictado está desactivado. La clave va en los user-secrets o en un ajuste de la Web App (IA__Mistral__ApiKey), nunca en
/// appsettings.json.
/// </summary>
public sealed class IaOptions
{
    public const string Section = "IA";
    public const string RateLimitPolicy = "dictado";

    public static readonly IReadOnlyList<string> ProveedoresAutorizados = ["Mistral"];

    public string Proveedor { get; set; } = "Mistral";

    public MistralOptions Mistral { get; set; } = new();

    /// <summary>Peticiones de dictado por minuto y cuenta.</summary>
    public int PeticionesPorMinuto { get; set; } = 6;

    /// <summary>Hay un proveedor autorizado y una clave: el dictado se ofrece. Sin clave, el endpoint responde 404.</summary>
    public bool Activa => !string.IsNullOrWhiteSpace(Mistral.ApiKey);

    /// <summary>Falla cerrado: un proveedor que no está en la lista autorizada impide arrancar.</summary>
    public static void Validate(IaOptions options)
    {
        if (!ProveedoresAutorizados.Contains(options.Proveedor, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"IA:Proveedor «{options.Proveedor}» no está autorizado. Los autorizados son: {string.Join(", ", ProveedoresAutorizados)}. " +
                "Añadir otro exige un ADR (contrato de encargado, región de proceso y EIPD), no basta con cambiar un ajuste.");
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

    public string ModeloVoz { get; set; } = "voxtral-mini-latest";

    public string ModeloTexto { get; set; } = "mistral-small-latest";

    public int TiempoEsperaSegundos { get; set; } = 60;

    /// <summary>Espera antes del único reintento ante un fallo transitorio.</summary>
    public int EsperaReintentoMilisegundos { get; set; } = 1000;
}
