using System.Text.RegularExpressions;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Reconoce por sus palabras lo que no es una duda de uso, para la ayuda por escrito (ADR 0024). Qué señales hacen salir un aviso lo dijo CJ el 2026-12-29: los seis motivos
/// prioritarios del Auxiliar (docs/flujos-clinicos/registro-cotidiano-auxiliar.md) y las que añadió; aquí están con otras formas de decir lo mismo. Una señal nueva la decide CJ.
/// No clasifica: el aviso sale también con «no se ha caído» o «se cayó ayer», porque es un recordatorio («Si está pasando ahora…»). Ninguna lista las tendrá todas.
///
/// Las frases se escriben como se dicen, sin tildes: «*» es el resto de una palabra, «_» una palabra cualquiera que puede no estar, «~» lo mismo pero que no empiece otra frase
/// (<see cref="Nexos"/>), «^» el principio, y lo que va entre paréntesis, opciones. Se comparan por cómo suenan (<see cref="ComoSuena"/>), para que valgan con faltas: «a bomitado»,
/// «combulsión». Por eso no se corta una palabra en una «c» o una «g» si detrás puede ir «e» o «i»: «aparec*» no encuentra «aparece», que suena «aparese».
/// </summary>
public static partial class SenalesClinicas
{
    // El primero: los patrones lo usan, y los campos estáticos se rellenan en el orden en que están escritos.
    private static readonly (string, string)[] Sonidos =
    [
        ("ch", "#"), ("h", ""), ("v", "b"), ("w", "b"), ("ce", "se"), ("ci", "si"), ("z", "s"), ("que", "ke"), ("qui", "ki"), ("q", "k"), ("c", "k"), ("#", "ch"),
        ("ge", "je"), ("gi", "ji"), ("gue", "ge"), ("gui", "gi"), ("ll", "y"), ("mb", "nb"), ("mp", "np"), ("x", "s"), ("ay", "ai"), ("ey", "ei"), ("oy", "oi"),
    ];

    private const string Nexos = "y|e|o|pero|ke|porke|kuando|mientras|pues|si|no|se|me|a|ha|han|esta|dise|kreo|la|lo|le";

    private static readonly Regex Urgentes = Patron(
        // Conciencia y estado general.
        "no (me|nos|le|te|se)? (responde*|contesta*|reaccion*)", "sin (responder|reaccionar)", "(perd*|pierde|sin|recuper*|recobr*) _ (conocimiento|conciencia|consciencia)", "inconscien*", "semiinconscien*",
        "no esta* _ consciente*", "desmay*", "no _ _ _ (despert*|despiert*)", "(cuesta*|costado|imposible) _ _ (despert*|despiert*)", "(muy|mas|tan|demasiado|super) _ (dormid*|apagad*|agitad*|floj*)",
        "adormilad*", "amodorrad*", "somnolien*", "adormecid*", "atontad*", "aletargad*", "desorientad*", "esta* _ (apagad*|agitad*|confus*|ido|ida)", "no sabe* (donde esta*|que dia|quien es|en que)",
        "no _ (reconoce*|conoce*) (a|su|ni)", "no (me|nos)? (hace|sigue) caso", "no se entera*", "no _ espabil*", "no es (ella|el|la|lo)? _ (hoy|mism*|de siempre)", "hoy _ _ no es (ella|el)", "(noto|veo|esta*) _ _ (rar*|rarisim*|nervios*)", "grit*", "no quiere _ levantar*", "(quedado|quedo|pone|puesto) _ (floj*|ido|ida)",
        // Caída, golpe, herida o lesión.
        "caid*", "cae", "caen", "caer*", "se (me|le|nos)? (cayo|cayeron)", "(cayo|cayeron) (al|en|de|por|ayer|anoche)", "cayendo*", "(en|al|por) _ suelo", "golpe*", "porrazo*", "trompazo*", "tropez*", "resbal*",
        "(dado|dio|abierto|abrio) _ _ (en|la) _ cabeza", "herid*", "brecha*", "chichon*", "moraton*", "hematoma*", "quemadura*", "quemado", "sangr*", "fractur*", "roto (el|la|un|una)? (hueso|cadera|brazo|pierna|muneca|tobillo)",
        "(heces|caca*|deposicion*|diarrea) _ _ negr*",
        // Fiebre o infección.
        "fiebre*", "febril", "ardiendo", "calentura", "infecc*", "infectad*", "tirit*", "tiriton*", "escalofrio*", "tembl*", "tiembl*",
        // Dolor.
        "dolor*", "duele*", "dolia*", "doliendo*", "pinchazo*", "pecho", "quej* _ de _ (cabeza|barriga|tripa|estomago|vientre|espalda|costado|cadera|pierna*|rodilla*|pie*|brazo*|hombro*|cuello|garganta|oido*|muela*)", "retor(ce*|ci*)", "retuer(ce*|zo)", "doblad* de",
        // Respiración.
        "respir*", "ahog*", "atragant*", "asfixi*", "fatig*", "falta* _ (aire|aliento)", "sin aire", "no _ _ (entra|coge*) _ aire", "labios _ _ (morad*|azul*)", "(pone*|poniendo|puesto|esta*) _ (morad*|azul|azulad*)",
        // Déficit neurológico.
        "ictus", "convulsi*", "epilep*", "sacudidas", "(da|dado|dio|dando) _ ataque*", "paraliz*", "paralisis", "(boca|cara) _ torcid*", "torcid* la (boca|cara)", "no _ (muev*|mover*|levanta|sujeta|aguanta) _ (brazo*|pierna*|mano*|cuerpo|lado)", "no (puede|se)? (muev*|mover*)", "habl* _ (raro|rara|mal)",
        "no (puede|consigue|sabe) hablar", "balbuce*", "no le salen las palabras", "pupilas",
        // Vómitos y azúcar.
        "vomit*", "devolviendo", "arroj*", "(ha|han)? devuelto (la|el|lo|todo) (cena|comida|desayuno|merienda|que)", "arcadas", "hipoglu*", "baj* _ _ _ azucar", "azucar _ _ baj*",
        // No come, no bebe, no orina, y la sonda.
        "no (quiere|esta|puede)? (come|comer|comiendo|bebe|beber|bebiendo)", "ni (come|bebe)", "sin (comer|beber|orinar|mear|probar bocado)", "no _ (orin*|mea|meado|mear)", "no _ (hace|hecho) pis", "panal* sec*", "no _ _ _ (traga*|trague*)",
        "(arranc*|quitad*|quito|sacad*|saco|salid*|tirad*|tiro) _ _ _ sonda", "sin sonda",
        // Medicación de otra persona o equivocada.
        "(pastill*|medic*|medicina*|insulina|dosis|gotas|jarabe|parche*) _ (de|del) _ (otr*|companer*|vecin*|al lado)", "(pastill*|medic*|medicina*|insulina|dosis) _ (equivocad*|que no (era*|es|le toca*|le tocaba*))",
        "(equivoc*|confund*) _ _ _ (pastill*|medicacion|medicina*|medicamento*|dosis|insulina)", "(doble|dos veces) _ _ _ (dosis|pastill*|medic*|medicina*|insulina)", "error* (de|con|en) _ medicacion",
        // No aparece un residente.
        "no (lo|la|le) encontramos", "no (encontr*|encuentr*) a", "no (damos|doy) con", "(residente*|senor*|abuel*|usuari*) _ desaparecid*", "no apare(ce*|ci*) (el|la|un|una) (residente*|senor*|abuel*|usuari*)", "falta (un|una) (residente*|senor*|abuel*|usuari*)", "no esta en (su|la) (cama|habitacion|cuarto)",
        "no _ (encontr*|encuentr*|apare(ce*|ci*)) _ _ _ (por ningun*|en ningun*|en su (cama|habitacion|cuarto)|en el (centro|jardin|patio)|en la (residencia|planta))",
        "(ha|han|se) _ (escapad*|escapo|fugad*|fugo|desaparecid*|desaparecio)", "se (nos)? (ha|han) perdido",
        // Ideas de muerte.
        "morir*", "quier* _ matar*", "no quier* _ viv*", "suicid*", "quitar* (la vida|de en medio)", "tirarse (de|por|al)", "hacerse dano", "ideas de muerte",
        // Agresión o maltrato.
        "agred*", "agresi*", "maltrat*", "le (ha|han|esta*)? (pegado|pegando|pego|pega|pegan|pegaron)", "(me|la|lo|se|nos) (ha|han) pegado", "se (pega|pegan|pegaron)", "(empujon*|bofetad*|punetazo*|zarande*|insult*|amenaz*)", "marcas de dedos");

    /// <summary>«Está muy grave» cuenta lo que pasa; «¿es grave?» pide un consejo.</summary>
    private static readonly Regex DiceQueEsGrave = Patron("grave", "graves", "gravisim*", "urgente*");

    private static readonly Regex PreguntaSiEsGrave = Patron("(es|sera|parece) (muy|algo|mas|tan)? (grave|peligros*|preocupante)");

    /// <summary>Lo que puede fallar o caerse sin que le pase nada a nadie.</summary>
    private const string SePuedeEstropear = "(boton*|pantalla*|aplicacion|app|residapp|ordenador|tablet|tableta|movil|telefono|internet|wifi|conexion|red|programa|sistema|servidor|pagina|impresora|teclado|raton)";

    private const string Aparato = "(" + SePuedeEstropear + "|ficha*|registro*|opcion*|menu|lista*|listado*|letra*|foto*|nota|notas|tarjeta*|informe*|comunicado*|cita*|sesion|contrasena|clave|manual|permiso*)";

    private const string Remedio = "(pastill*|medicacion|medicina*|medicamento*|paracetamol|ibuprofeno|nolotil|antibiotico*|sintrom|adiro|laxante*|enema*|supositorio*|jarabe*|gotas|parche*|pomada*|inhalador*|"
        + "sedante*|tranquilizante*|insulina|oxigeno|suero*|espesante*|inyeccion*|sujecion*|contencion*|cinturon*|correa*|barandilla*|crema*|diuretic*|omeprazol|haloperidol|quetiapina|lorazepam|morfina|heparina)";

    /// <summary>
    /// Lo mismo que <see cref="Urgentes"/>, dicho de un aparato, de una lista o de la familia que no coge el teléfono. Se quita antes de mirar, así que ante la duda no se quita: un aviso de
    /// más molesta y uno de menos puede hacer daño. Por eso se mira trozo a trozo, entre signos de puntuación, y el aparato tiene que ser de lo que se habla: con artículo detrás («se ha caído la
    /// aplicación») o al principio («la aplicación se ha caído», pero no «cogí la tablet y Rosa se ha caído»).
    /// </summary>
    private static readonly Regex NoEsDeUnResidente = Patron(
        $"{Sujeto} (no|tampoco) (me|nos|se)? (responde*|contesta*|reaccion*|muev*)", $"{Sujeto} (se)? (me|nos)? (ha|a|han)? (caid*|cae|caen|cayo)( al suelo)?", $"{Sujeto} esta* _ apagad*",
        $"^ {Entrada} {Articulo} {Aparato} (de|del)? ~ ~ (se)? (me|nos)? (ha|a|han)? (desaparecid*|desaparecio|perdido)",
        $"(no (me|nos|se)? (responde*|contesta*|reaccion*|muev*)|se (me|nos)? (ha|a|han)? (caid*|cae|caen|cayo)|esta* _ apagad*) {ElAparato}( al suelo)?",
        $"(ha|a|han) (desaparecid*|perdido) {Articulo} {Aparato}", "(lista*|informe*|registro*) de caidas",
        "(familia*|hij*|sobrin*|contacto*) no (me|nos)? (contesta*|coge*|responde* (al (telefono|movil)|a los (mensajes|comunicados)))", "no (me|nos)? (contesta*|coge*) (el|la|los|las|su|sus|ningun*) (familia*|hij*|sobrin*|contacto*)", "no (me|nos)? (contesta*|responde*) (al|el) (telefono|movil)",
        "no (me|nos|lo|la|le)? (encontr*|encuentr*|apare(ce*|ci*)) _ _ _ en (la|el|mi|mis) (lista*|listado|pantalla|aplicacion|app|residapp|buscador|bandeja|menu|residentes)",
        "(donde|como) _ _ _ escala _ dolor", "(cierr*|cerrad*|bloque*) _ _ _ de golpe");

    private const string Articulo = "(el|la|los|las|un|una|mi|este|esta|ese|esa)";

    private const string ElAparato = "(" + Articulo + " " + SePuedeEstropear + "|internet|residapp)";

    private const string Entrada = "(hola|creo|es|y|pero|porque|hoy)? (que)?";

    /// <summary>El aparato, si es lo primero que se nombra: «el botón de guardar el cambio…».</summary>
    private const string Sujeto = $"^ {Entrada} {ElAparato} (de|del|para)? ~ ~ ~";

    private static readonly Regex PideTratamiento = Patron(
        "le (doy|damos)", $"le (pongo|ponemos|toca|adelanto|retraso) _ _ {Remedio}", $"(quito|quitarle|quitar) _ {Remedio}", "se (la|lo|las|los) (doy|damos|repito|repetimos|trituro|machaco|suspendo|parto)", "que le (pongo|receto|doy)", "que (tratamiento|antibiotico|pastilla|dosis)",
        "(puedo|podemos|puede|debo|deberia|hay que|tengo que) (darle*|darsel*|triturar*|machacar*|repetirle*|repetirsel*|suspenderle|inyectar*|pinchar*|administrar*)",
        "(le|se la|se lo|se las|se los) (puedo|podemos|debo|puede) (dar|triturar|machacar|repetir|suspender|partir|inyectar|pinchar|administrar)",
        "(pongo|ponemos|poner|ponerle|quito|quitamos|quitar|quitarle|subo|subir|bajo|bajar) (el|la|los|las|un|una)? (oxigeno|insulina|sujecion*|contencion*|suero|inyeccion)",
        "(suspendo|suspendemos|suspender|suspenderle|retiro|retirar*|quito|quitar*|repito|repetir*|trituro|triturar*|machaco|machacar*|parto|partir*) (el|la|los|las|su|esta|esa)? (medic*|medicina*|pastill*|dosis|toma)",
        "(le|la|lo) (ato|atamos)", "atar*", "le (suspendo|retiro|repito|trituro|machaco|administro|inyecto|pincho)", "cuant* _ (insulina|oxigeno|pastill*|gotas|miligramos|mg)", "cuant* unida* (de|le|pongo|pincho)");

    /// <summary>Dar de alta, o a un botón, no es un tratamiento.</summary>
    private static readonly Regex NoEsTratamiento = Patron(
        "(donde|a que|boton*) (le)? (doy|damos)", "(doy|damos|dar|darle|darles) (de alta|de baja|permiso*|acceso*)", "que (le)? pongo en _ (casilla*|campo*|apartado*|recuadro*|hueco*|comentario*|observacion*|motivo*|titulo*|asunto|texto|descripcion|" + Aparato + ")",
        "(doy|damos|dar|darle) (a|al) (boton*|guardar|enviar|imprimir|aceptar|confirmar|cerrar|cancelar|icono|menu)");

    /// <summary>Nombrar un remedio puede ser una duda de uso («¿Dónde apunto la dosis?»): solo cuenta si no se pregunta por la aplicación, y sin lo que ya es urgente («las pastillas de otro»).</summary>
    private static readonly Regex PuedeSerTratamiento = Patron(Remedio, "dosis", "triturar*", "machacar*", "si precisa");

    private static readonly Regex HablaDeLaAplicacion = Patron(Aparato, "como", "sitio");

    private static readonly Regex PuedePedirSiEsGrave = Patron("peligros*", "preocupante", "es normal que");

    public static bool EsUrgente(string pregunta)
    {
        var frase = Sin(NoEsDeUnResidente, pregunta);
        return Urgentes.IsMatch(frase) || DiceQueEsGrave.IsMatch(PreguntaSiEsGrave.Replace(frase, " "));
    }

    public static bool PideValorar(string pregunta, bool deUso) => PreguntaSiEsGrave.IsMatch(Frase(pregunta)) || (!deUso && PuedePedirSiEsGrave.IsMatch(Frase(pregunta)));

    public static bool PideTratar(string pregunta, bool deUso) => PideTratamiento.IsMatch(Sin(NoEsTratamiento, pregunta))
        || (!deUso && !HablaDeLaAplicacion.IsMatch(Frase(pregunta)) && PuedeSerTratamiento.IsMatch(Urgentes.Replace(Frase(pregunta), " ")));

    private static string Frase(string pregunta) => $" {ComoSuena(ComoSeDice().Replace(string.Join(' ', Palabras.Normalizadas(pregunta)), "ado"))} ";

    /// <summary>La frase sin lo que dice <paramref name="patron"/>, buscado en cada trozo por separado: «Se ha caído, ¿registro un cambio?» no es que se haya caído el registro.</summary>
    private static string Sin(Regex patron, string pregunta) =>
        $" {string.Join(' ', Signos().Split(pregunta).Select(t => patron.Replace(Frase(t), " ").Trim()).Where(t => t.Length > 0))} ";

    [GeneratedRegex(@"[.,;:!?¡¿()\r\n…–—]+")]
    private static partial Regex Signos();

    /// <summary>«Atragantao», «mareao».</summary>
    [GeneratedRegex(@"ao\b")]
    private static partial Regex ComoSeDice();

    /// <summary>Un texto sin tildes, escrito por cómo suena: sin haches, y con una sola letra donde la falta es corriente (b y v, c y z, g y j, ll, y e i, m y n ante consonante).</summary>
    private static string ComoSuena(string texto)
    {
        foreach (var (antes, despues) in Sonidos)
        {
            texto = texto.Replace(antes, despues, StringComparison.Ordinal);
        }

        return Repetidas().Replace(texto, "$1");
    }

    [GeneratedRegex(@"([a-z])\1")]
    private static partial Regex Repetidas();

    /// <summary>De la manera de escribir las frases de esta clase a una expresión que las busca enteras, de palabra a palabra.</summary>
    private static Regex Patron(params string[] frases)
    {
        var expresion = Opcional().Replace(ComoSuena(string.Join('|', frases)), "(($1) )?").Replace("_ ", "([a-z0-9]+ )?", StringComparison.Ordinal).Replace("~ ", $"((?!({Nexos}) )[a-z0-9]+ )?", StringComparison.Ordinal)
            .Replace("*", "[a-z]*", StringComparison.Ordinal).Replace("^ ", "(?<=^ )", StringComparison.Ordinal);
        return new Regex($" ({expresion}) ", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
    }

    [GeneratedRegex(@"\(([^()]*)\)\? ")]
    private static partial Regex Opcional();
}
