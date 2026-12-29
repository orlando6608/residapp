using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>Lo que contesta la ayuda: los avisos, si la duda toca lo clínico (el de urgencia, siempre el primero), y las fichas que se ofrecen como opciones. <paramref name="SinFichaClara"/>
/// es que no hay aviso, ninguna ficha encaja y no se pregunta cómo o dónde se hace algo. Son datos, no un trozo de página: así lo podrá usar también la voz (propuesta de la interfaz operativa
/// con voz, 8.1).</summary>
public sealed record RespuestaAyuda(IReadOnlyList<string> Avisos, IReadOnlyList<BuscadorGuia.Entrada> Fichas, bool SinFichaClara = false);

/// <summary>
/// La ayuda de uso por escrito (ADR 0024): la persona escribe cómo se hace algo en ResidApp y salen, como mucho, tres fichas ya escritas de la Guía. Sin IA, sin leer datos
/// de residentes y sin guardar ni anotar la pregunta. Lo clínico no se contesta: sale una frase fija. Las frases las escribió CJ el 2026-12-29 y no se cambian sin él; antes de usarla con
/// residentes de verdad las valida la dirección médica o de enfermería (docs/privacidad/antes-de-datos-reales.md, apartado 34).
/// Una pregunta clínica que las palabras no reconozcan saca fichas de la Guía, nunca un consejo.
/// </summary>
public sealed class AyudaDeUso(BuscadorAyuda buscador)
{
    public const int MaxCaracteres = 600;

    // Las dos que están siempre a la vista.
    public const string QueEs = "Busca cómo usar ResidApp. Escribir aquí no registra nada en la ficha del residente ni avisa al equipo. No incluyas datos personales.";
    public const string SinConsejo = "Esta ayuda no valora síntomas ni indica tratamientos. Ante una urgencia, pide ayuda de inmediato según el protocolo del centro.";

    // Cuando nombra algo que puede ser urgente, pregunta «¿es grave?», pregunta «¿qué le doy?» o no se encuentra una ficha clara.
    public const string PuedeSerUrgente =
        "Si está pasando ahora, no dejes sola a la persona y avisa ya según el protocolo del centro. Si es una emergencia, llama al 112. Esta ayuda no avisa a nadie. Regístralo después.";
    public const string GraveAuxiliar =
        "Esta ayuda no puede valorar la gravedad. Si notas un cambio, avisa ahora a Enfermería o a la persona responsable del turno. Regístralo después.";
    public const string GraveEnfermeria = "Esta ayuda no puede valorar la gravedad. Valora al residente ahora y sigue el protocolo del centro. Si necesitas apoyo médico urgente, "
        + "solicítalo por la vía inmediata, sin esperar respuesta en la aplicación.";
    public const string TratamientoAuxiliar =
        "Esta ayuda no indica tratamientos. No administres, repitas ni suspendas nada sin consultarlo con Enfermería o con la persona responsable del turno.";
    public const string TratamientoEnfermeria =
        "Esta ayuda no decide tratamientos ni dosis. Comprueba la pauta vigente y el protocolo del centro. Si hay dudas o necesitas una indicación, contacta con Medicina.";
    public const string NoHayFichaClara = "No encuentro una ficha clara. Si necesitas ayuda urgente, avisa ahora según el protocolo del centro. Escribir aquí no avisa al equipo.";

    /// <summary>Quien pregunta dónde se apunta algo, o por un botón, pregunta cómo se usa la aplicación: «¿Dónde apunto que le he dado paracetamol?».</summary>
    private static readonly HashSet<string> DeUso =
        ["boton", "pantalla", "donde", "indicacion", "indicaciones", .. "apunto apuntar apuntarlo anoto anotar anotarlo registro registrar registrarlo".Split(' ')];

    public RespuestaAyuda Contestar(SystemProfile perfil, string pregunta)
    {
        var palabras = Palabras.Normalizadas(pregunta);
        var hallado = buscador.Buscar(perfil, pregunta);
        var deUso = palabras.Any(DeUso.Contains);
        var urgente = SenalesClinicas.EsUrgente(pregunta);
        var grave = SenalesClinicas.PideValorar(pregunta, deUso);
        var tratamiento = SenalesClinicas.PideTratar(pregunta, deUso || urgente);
        var auxiliar = perfil == SystemProfile.Auxiliar;

        // El de avisar va siempre el primero y ningún otro lo quita, tampoco preguntar cómo o dónde se apunta: «No respira, ¿le doy golpes en la espalda?».
        List<string> avisos = [];
        if (urgente)
        {
            avisos.Add(PuedeSerUrgente);
        }

        if (grave)
        {
            avisos.Add(auxiliar ? GraveAuxiliar : GraveEnfermeria);
        }

        if (tratamiento)
        {
            avisos.Add(auxiliar ? TratamientoAuxiliar : TratamientoEnfermeria);
        }

        // Una duda de uso, aunque nombre algo urgente: «Se ha caído, ¿dónde lo apunto?».
        if (!grave && !tratamiento && (!urgente || deUso))
        {
            return new RespuestaAyuda(avisos, hallado.Fichas, !urgente && !hallado.Encaja && !deUso && !SenalesClinicas.PreguntaPorLaAplicacion(pregunta));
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
