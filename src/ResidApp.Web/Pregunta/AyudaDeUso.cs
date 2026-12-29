using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>Lo que contesta la ayuda: un aviso de los de CJ, si la duda toca lo clínico, y las fichas que se ofrecen como opciones. Son datos, no un trozo de página: así
/// lo podrá usar también la voz (propuesta de la interfaz operativa con voz, 8.1).</summary>
public sealed record RespuestaAyuda(string? Aviso, IReadOnlyList<BuscadorGuia.Entrada> Fichas);

/// <summary>
/// La ayuda de uso por escrito (ADR 0024): la persona escribe cómo se hace algo en ResidApp y salen, como mucho, tres fichas ya escritas de la Guía. Sin IA, sin leer datos
/// de residentes y sin guardar ni anotar la pregunta. Lo clínico no se contesta: sale una frase fija. Las frases, y qué palabras las hacen salir, las fija CJ
/// (docs/pendientes-cj/ayuda-de-uso-cj.html, preguntas 1.1 a 1.4): **estas son las propuestas, sin confirmar**, y la ayuda no llega a la aplicación hasta que conteste.
/// Una pregunta clínica que las palabras no reconozcan saca fichas de la Guía, nunca un consejo.
/// </summary>
public sealed class AyudaDeUso(BuscadorAyuda buscador)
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

    private static readonly string[] Grave = [" grave ", " peligroso ", " es normal que "];
    private static readonly string[] Tratamiento =
        [" le doy ", " darle algo ", " darle un ", " le damos ", " dosis ", " paracetamol ", " ibuprofeno ", " que tratamiento le ", " que antibiotico ", " que le pongo ", " que le receto "];

    /// <summary>Quien pregunta dónde se apunta algo, o por un botón, pregunta cómo se usa la aplicación: «¿Dónde apunto que le he dado paracetamol?».</summary>
    private static readonly HashSet<string> DeUso =
        ["boton", "pantalla", "donde", "indicacion", "indicaciones", .. "apunto apuntar apuntarlo anoto anotar anotarlo registro registrar registrarlo".Split(' ')];

    /// <summary>Con qué palabras se nombran los seis motivos prioritarios del Auxiliar (docs/flujos-clinicos/registro-cotidiano-auxiliar.md): se comparan por su raíz.</summary>
    private static readonly HashSet<string> MotivosPrioritarios = [.. Palabras.Raices(
        "grave urgente conciencia consciente inconsciente desmayo desmayado despierta reacciona contesta " +
        "caída caído golpe golpeado herida sangre sangra fractura " +
        "fiebre infección " +
        "dolor duele " +
        "respira respirar ahoga atragantado asfixia " +
        "ictus convulsión paralizado")];

    public RespuestaAyuda Contestar(SystemProfile perfil, string pregunta)
    {
        var palabras = Palabras.Normalizadas(pregunta);
        var frase = $" {string.Join(' ', palabras)} ";
        var hallado = buscador.Buscar(perfil, pregunta);
        if (!palabras.Any(DeUso.Contains))
        {
            if (Grave.Any(frase.Contains))
            {
                return perfil == SystemProfile.Auxiliar ? Clinica(GraveAuxiliar, "AUX-06") : Clinica(GraveEnfermeria, "ENF-08", "ENF-12");
            }

            if (Tratamiento.Any(frase.Contains))
            {
                return perfil == SystemProfile.Auxiliar ? Clinica(TratamientoAuxiliar) : Clinica(TratamientoEnfermeria, "ENF-08");
            }
        }

        return new RespuestaAyuda(Palabras.Raices(pregunta).Any(MotivosPrioritarios.Contains) ? PuedeSerUrgente : null, hallado.Fichas);

        // Primero, la frase y sus fichas; las que ha encontrado el buscador, detrás y solo si encajan de verdad: así una duda de uso mal reconocida no se queda sin contestar.
        RespuestaAyuda Clinica(string aviso, params string[] codigos) =>
            new(aviso, [.. codigos.Select(c => buscador.Ficha(perfil, c)).OfType<BuscadorGuia.Entrada>().Concat(hallado.Encaja ? hallado.Fichas : []).Distinct().Take(BuscadorGuia.Maximo)]);
    }
}
