using System.Globalization;
using System.Text;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Las palabras de una pregunta o de una ficha de la Guía, para compararlas sin IA («Pregunta a ResidApp», ADR 0022): en minúsculas, sin tildes, sin las palabras que no
/// distinguen nada («cómo», «de», «veo»…) y reducidas a una raíz corta. Así «derivar», «derivo» y «derivación» quedan en «deriv», y una pregunta en infinitivo encuentra
/// las fichas, que preguntan en primera persona. No es un análisis de la lengua: es una regla fija, igual para la pregunta y para las fichas.
/// </summary>
public static class Palabras
{
    private static readonly HashSet<string> Vacias =
    [
        "como", "que", "cual", "cuales", "donde", "cuando", "quien", "quienes", "cuanto", "cuanta", "cuantos", "cuantas",
        "por", "para", "con", "sin", "sobre", "entre", "desde", "hasta", "del", "las", "los", "una", "uno", "unos", "unas",
        "este", "esta", "estos", "estas", "ese", "esa", "esos", "esas", "eso", "esto", "aqui", "alli",
        "hay", "han", "has", "hemos", "son", "fue", "ser", "estar", "estan", "tengo", "tiene", "tienen", "tienes",
        "puedo", "puede", "pueden", "puedes", "hago", "hace", "hacer", "hacen", "quiero", "quiere", "saber", "sabe", "debo", "debe",
        "tambien", "pero", "muy", "mas", "menos", "todo", "toda", "todos", "todas", "otro", "otra", "otros", "otras",
        "mismo", "misma", "cada", "algo", "alguien", "nada", "nadie", "mis", "tus", "sus", "nos", "les", "ver", "veo", "ves", "dar", "doy",
        "porque", "pues", "entonces", "ahora", "aun", "todavia",
    ];

    // De la más larga a la más corta: se quita la primera que deje al menos tres letras.
    private static readonly string[] Terminaciones =
        ["aciones", "acion", "ciones", "cion", "ados", "adas", "idos", "idas", "ado", "ada", "ido", "ida", "ar", "er", "ir", "an", "en", "as", "es", "os", "a", "e", "o", "s"];

    /// <summary>
    /// Palabras de la calle que la Guía dice de otra forma: se sustituyen por las de la Guía antes de buscar. Es vocabulario, no un valor clínico: «tensión» lleva a
    /// la ficha donde se fijan los rangos de las constantes, nunca a una cifra.
    /// </summary>
    private static readonly Dictionary<string, string[]> Equivalencias = new()
    {
        ["medico"] = ["medicina"], ["medica"] = ["medicina"], ["medicos"] = ["medicina"], ["medicas"] = ["medicina"],
        ["doctor"] = ["medicina"], ["doctora"] = ["medicina"],
        ["enfermera"] = ["enfermeria"], ["enfermero"] = ["enfermeria"], ["enfermeras"] = ["enfermeria"], ["enfermeros"] = ["enfermeria"],
        ["hospital"] = ["urgencias", "derivacion"], ["ambulancia"] = ["urgencias"],
        ["pastilla"] = ["medicacion"], ["pastillas"] = ["medicacion"], ["farmaco"] = ["medicacion"], ["farmacos"] = ["medicacion"],
        ["medicamento"] = ["medicacion"], ["medicamentos"] = ["medicacion"],
        ["tension"] = ["constantes"], ["temperatura"] = ["constantes"], ["fiebre"] = ["constantes"], ["saturacion"] = ["constantes"], ["pulso"] = ["constantes"],
        ["hijo"] = ["familiar"], ["hija"] = ["familiar"], ["hijos"] = ["familiar"], ["hijas"] = ["familiar"],
        ["login"] = ["entro"], ["acceder"] = ["acceso", "entro"],
        ["borrar"] = ["quito", "borro"], ["eliminar"] = ["quito", "borro"],
        ["cerrar"] = ["cierro"], ["cerrado"] = ["cierro"], ["cerrada"] = ["cierro"],
    };

    /// <summary>Las palabras tal cual, en minúsculas y sin tildes («ñ» pasa a «n»), cortando por todo lo que no es letra ni cifra.</summary>
    public static List<string> Normalizadas(string texto)
    {
        var limpio = new StringBuilder(texto.Length);
        foreach (var c in texto.Normalize(NormalizationForm.FormD))
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark)
            {
                continue;
            }

            limpio.Append(char.IsLetterOrDigit(c) ? char.ToLowerInvariant(c) : ' ');
        }

        return [.. limpio.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)];
    }

    /// <summary>La raíz de una palabra ya normalizada: sin su terminación y con seis letras como mucho.</summary>
    public static string Raiz(string palabra)
    {
        foreach (var terminacion in Terminaciones)
        {
            if (palabra.Length - terminacion.Length >= 3 && palabra.EndsWith(terminacion, StringComparison.Ordinal))
            {
                palabra = palabra[..^terminacion.Length];
                break;
            }
        }

        return palabra.Length > 6 ? palabra[..6] : palabra;
    }

    /// <summary>Las raíces de un texto de la Guía: sin las palabras vacías ni las de menos de tres letras.</summary>
    public static IEnumerable<string> Raices(string texto) =>
        Normalizadas(texto).Where(p => p.Length >= 3 && !Vacias.Contains(p)).Select(Raiz);

    /// <summary>Las raíces de una pregunta: como <see cref="Raices"/>, pero con las palabras de la calle cambiadas por las de la Guía.</summary>
    public static IEnumerable<string> DePregunta(string texto) =>
        Normalizadas(texto).SelectMany(p => Equivalencias.TryGetValue(p, out var guia) ? guia : [p])
            .Where(p => p.Length >= 3 && !Vacias.Contains(p)).Select(Raiz);
}
