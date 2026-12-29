using System.Text.RegularExpressions;
using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>Lo que contesta la ayuda: los avisos de los de CJ, si la duda toca lo clínico (el de urgencia, siempre el primero), y las fichas que se ofrecen como opciones. Son datos, no un trozo de página: así
/// lo podrá usar también la voz (propuesta de la interfaz operativa con voz, 8.1).</summary>
public sealed record RespuestaAyuda(IReadOnlyList<string> Avisos, IReadOnlyList<BuscadorGuia.Entrada> Fichas);

/// <summary>
/// La ayuda de uso por escrito (ADR 0024): la persona escribe cómo se hace algo en ResidApp y salen, como mucho, tres fichas ya escritas de la Guía. Sin IA, sin leer datos
/// de residentes y sin guardar ni anotar la pregunta. Lo clínico no se contesta: sale una frase fija. Las frases, y qué palabras las hacen salir, las fija CJ
/// (docs/pendientes-cj/ayuda-de-uso-cj.html, preguntas 1.1 a 1.4): **estas son las propuestas, sin confirmar**, y la ayuda no llega a la aplicación hasta que conteste.
/// Una pregunta clínica que las palabras no reconozcan saca fichas de la Guía, nunca un consejo.
/// </summary>
public sealed partial class AyudaDeUso(BuscadorAyuda buscador)
{
    public const int MaxCaracteres = 600;

    // Las dos que están siempre a la vista (1.1).
    public const string QueEs = "Aquí solo se pregunta cómo se usa ResidApp: lo que escribas no queda registrado ni lo lee nadie. No pongas nombres.";
    public const string SinConsejo = "ResidApp no da consejo clínico. Ante una urgencia, sigue el protocolo de tu centro.";

    // «¿Es grave?» (1.2), «¿qué le doy?» (1.3) y la duda de uso que nombra algo que puede ser urgente (1.4).
    public const string GraveAuxiliar = "ResidApp no valora si algo es grave. Avisa ya como diga el protocolo de tu centro. Después, regístralo como cambio.";
    public const string GraveEnfermeria = "ResidApp no valora si algo es grave. Sigue el protocolo de tu centro. Si necesitas a Medicina, escálalo.";
    public const string TratamientoAuxiliar = "ResidApp no recomienda tratamientos. Consúltalo con Enfermería.";
    public const string TratamientoEnfermeria = "ResidApp no recomienda tratamientos. Si necesitas una indicación, escálalo a Medicina.";
    public const string PuedeSerUrgente = "Si es una urgencia, avisa ya como diga el protocolo de tu centro. Regístralo después.";

    /// <summary>Pide un consejo aunque pregunte también cómo se apunta: «¿Es peligroso? ¿Lo apunto o espero?».</summary>
    [GeneratedRegex(" (es|sera|parece) ((muy|algo|mas) )?(grave|peligros[oa]) ")]
    private static partial Regex PreguntaSiEsGrave();

    /// <summary>Lo mismo con lo que se le da a alguien. No lo es «le doy» a un botón ni «le doy» de alta.</summary>
    [GeneratedRegex(" (?<!donde )le (doy|damos) (?!(a|al|de alta|de baja) )| darle (algo|un) | que tratamiento le | que antibiotico | que le (pongo|receto) ")]
    private static partial Regex PreguntaQueDar();

    // Estas pueden ser de uso: «¿Dónde apunto que está grave?», «¿Dónde apunto la dosis?».
    private static readonly string[] Grave = [" grave ", " peligroso ", " es normal que "];
    private static readonly string[] Tratamiento = [" dosis ", " paracetamol ", " ibuprofeno "];

    /// <summary>Quien pregunta dónde se apunta algo, o por un botón, pregunta cómo se usa la aplicación: «¿Dónde apunto que le he dado paracetamol?».</summary>
    private static readonly HashSet<string> DeUso =
        ["boton", "pantalla", "donde", "indicacion", "indicaciones", .. "apunto apuntar apuntarlo anoto anotar anotarlo registro registrar registrarlo".Split(' ')];

    /// <summary>Con qué palabras se nombran los seis motivos prioritarios del Auxiliar (docs/flujos-clinicos/registro-cotidiano-auxiliar.md). Se comparan por su raíz, que no
    /// iguala todas las formas de un verbo: por eso van varias de cada uno. Las palabras nuevas («labios morados», «desorientada») las dice CJ.</summary>
    private static readonly HashSet<string> MotivosPrioritarios = [.. Palabras.Raices(
        "grave urgente conciencia consciente inconsciente desmayo desmayado desmayando despierta despertar reacciona reaccionando contesta " +
        "caída caído cae cayó caer caerse cayendo golpe golpeado golpeando herida sangre sangra sangrando fractura " +
        "fiebre infección infectado " +
        "dolor duele doliendo " +
        "respira respirar respirando ahoga ahogando atragantado atragantando asfixia asfixiando " +
        "ictus convulsión convulsionando paralizado parálisis")];

    public RespuestaAyuda Contestar(SystemProfile perfil, string pregunta)
    {
        var palabras = Palabras.Normalizadas(pregunta);
        var frase = $" {string.Join(' ', palabras)} ";
        var hallado = buscador.Buscar(perfil, pregunta);
        var deUso = palabras.Any(DeUso.Contains);
        var grave = PreguntaSiEsGrave().IsMatch(frase) || (!deUso && Grave.Any(frase.Contains));
        var tratamiento = (PreguntaQueDar().IsMatch(frase) && !palabras.Contains("boton")) || (!deUso && Tratamiento.Any(frase.Contains));
        var urgente = Palabras.Raices(pregunta).Any(MotivosPrioritarios.Contains);
        var auxiliar = perfil == SystemProfile.Auxiliar;

        // El de avisar va siempre el primero y ningún otro lo quita: «No respira, ¿le doy golpes en la espalda?».
        List<string> avisos = [];
        if (grave)
        {
            avisos.Add(auxiliar ? GraveAuxiliar : GraveEnfermeria);
        }
        else if (urgente)
        {
            avisos.Add(PuedeSerUrgente);
        }

        if (tratamiento)
        {
            avisos.Add(auxiliar ? TratamientoAuxiliar : TratamientoEnfermeria);
        }

        // Una duda de uso, aunque nombre algo urgente: «Se ha caído, ¿dónde lo apunto?».
        if (!grave && !tratamiento && (!urgente || deUso))
        {
            return new RespuestaAyuda(avisos, hallado.Fichas);
        }

        // Quien pide un consejo, o solo cuenta lo que pasa, ve primero las fichas de avisar. Las del buscador, detrás y solo si encajan de verdad o si además pregunta cómo se usa.
        string[] codigos = (auxiliar, grave || urgente) switch
        {
            (true, true) => ["AUX-06"],
            (true, false) => [],
            (false, true) => ["ENF-08", "ENF-12"],
            (false, false) => ["ENF-08"],
        };
        return new RespuestaAyuda(avisos, [.. codigos.Select(c => buscador.Ficha(perfil, c)).OfType<BuscadorGuia.Entrada>()
            .Concat(hallado.Encaja || deUso ? hallado.Fichas : []).Distinct().Take(BuscadorGuia.Maximo)]);
    }
}
