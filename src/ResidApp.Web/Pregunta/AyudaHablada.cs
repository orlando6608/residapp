using System.Text.RegularExpressions;
using ResidApp.Shared;

namespace ResidApp.Web.Pregunta;

/// <summary>Cómo ha acabado una pregunta hablada (ADR 0025, apartado 7). Lo que no se ha podido hacer (sin permiso, sin poder transcribir) no llega aquí: es un error HTTP.</summary>
public enum FinDeAyudaHablada
{
    Contestada,
    ConDudas,
    NoSeContesta,
}

/// <summary>Lo que contesta la ayuda hablada. <paramref name="Decir"/> es lo que lee la voz, y no añade nada a lo que se enseña: <paramref name="Avisos"/> y <paramref name="Fichas"/>.</summary>
public sealed record RespuestaHablada(
    FinDeAyudaHablada Fin, string Entendido, string Decir, IReadOnlyList<string> Avisos, IReadOnlyList<BuscadorGuia.Entrada> Fichas);

/// <summary>
/// La ayuda de uso cuando se pregunta hablando (ADR 0025, paso 1): lo mismo que <see cref="AyudaDeUso"/>, más lo que solo pasa de viva voz, que es pedir que ResidApp apunte algo o
/// preguntar por el turno. Todo son reglas: el texto ya transcrito no va a ninguna IA, y no se lee ningún dato, tampoco los nombres de los residentes (decisión de Orlando, 2026-12-30).
/// Lo clínico va siempre el primero. Las frases son de CJ (2026-12-30) y no se cambian sin él, salvo <see cref="SoloAyudaDeUso"/> y <see cref="DatoQueIdentifica"/>.
/// </summary>
public sealed partial class AyudaHablada(AyudaDeUso ayuda, BuscadorAyuda buscador)
{
    /// <summary>Lo que dice la voz ante algo que puede ser urgente. En pantalla va el aviso completo, <see cref="AyudaDeUso.PuedeSerUrgente"/>.</summary>
    public const string Urgente = "ResidApp no avisa a nadie. Activa ya el protocolo del centro. Si es una emergencia, llama al 112.";
    public const string NoRegistrado = "No se ha registrado nada. Te muestro cómo hacerlo.";
    public const string SeguimientoDeUnCambio = "Consulta con Enfermería el seguimiento de ese cambio.";
    public const string NoEntendida = "No he entendido la pregunta. ¿Puedes repetirla?";

    public const string SoloAyudaDeUso = "Solo te ayudo a usar ResidApp. Los datos del turno y de los residentes, míralos en la pantalla.";
    public const string DatoQueIdentifica = "Parece que has dicho un teléfono, un DNI u otro dato que identifica a alguien. Ya se ha enviado para pasarlo a texto. Para esta ayuda no hace falta: la próxima vez, no lo digas.";

    public RespuestaHablada Contestar(SystemProfile perfil, string transcrito)
    {
        var texto = ComoSuenaResidApp().Replace(transcrito.Trim(), "ResidApp");
        if (texto.Length is 0 or > AyudaDeUso.MaxCaracteres)
        {
            // Lo urgente se mira también en lo que es demasiado largo para buscarlo.
            return SenalesClinicas.EsUrgente(texto)
                ? new RespuestaHablada(FinDeAyudaHablada.NoSeContesta, texto, Urgente, [AyudaDeUso.PuedeSerUrgente], [])
                : new RespuestaHablada(FinDeAyudaHablada.ConDudas, texto, NoEntendida, [NoEntendida], []);
        }

        var respuesta = ayuda.Contestar(perfil, texto);
        var frase = string.Join(' ', Palabras.Normalizadas(texto));
        var pideRegistrar = PideRegistrar().IsMatch(frase);
        // Quien pide que se apunte tiene que saber siempre que no se ha apuntado, también si además es urgente. Si ninguna ficha encaja, la de registrar un cambio o un evento.
        var fichas = !pideRegistrar || (respuesta.Fichas.Count > 0 && !respuesta.SinFichaClara) ? respuesta.Fichas
            : [.. new[] { buscador.Ficha(perfil, perfil == SystemProfile.Auxiliar ? "AUX-05" : "ENF-03")! }.Concat(respuesta.Fichas).Distinct().Take(BuscadorGuia.Maximo)];
        string[] noRegistrado = pideRegistrar ? [NoRegistrado] : [];
        RespuestaHablada Con(FinDeAyudaHablada fin, IEnumerable<string> dichos, IEnumerable<string>? vistos = null) =>
            new(fin, texto, string.Join(' ', dichos), [.. vistos ?? dichos], fichas);

        if (respuesta.Avisos.Count > 0)
        {
            return Con(FinDeAyudaHablada.NoSeContesta, respuesta.Avisos.Select(a => a == AyudaDeUso.PuedeSerUrgente ? Urgente : a).Concat(noRegistrado), respuesta.Avisos.Concat(noRegistrado));
        }

        if (DatosQueIdentifican.Contiene(texto))
        {
            return Con(FinDeAyudaHablada.NoSeContesta, [DatoQueIdentifica, .. noRegistrado]);
        }

        if (pideRegistrar)
        {
            return Con(FinDeAyudaHablada.NoSeContesta, noRegistrado);
        }

        if (perfil == SystemProfile.Auxiliar && PreguntaPorSuCambio().IsMatch(frase))
        {
            return Con(FinDeAyudaHablada.NoSeContesta, [SeguimientoDeUnCambio]);
        }

        if (PreguntaPorComoEsta().IsMatch(frase) || (PreguntaPorElTurno().IsMatch(frase) && !PreguntaPorLaAplicacion().IsMatch(frase)))
        {
            return Con(FinDeAyudaHablada.NoSeContesta, [SoloAyudaDeUso]);
        }

        // Con el recordatorio de la escrita: la voz a texto puede fallar justo en la palabra que habría sacado el aviso de urgencia.
        if (respuesta.SinFichaClara || fichas.Count == 0)
        {
            return Con(FinDeAyudaHablada.ConDudas, [NoEntendida], [NoEntendida, AyudaDeUso.NoHayFichaClara]);
        }

        // Empieza por a qué contesta: el título de la primera, que también se ve.
        return new RespuestaHablada(FinDeAyudaHablada.Contestada, texto,
            fichas.Count == 1 ? $"Hay una ficha: {fichas[0].Ficha.Pregunta}" : $"Hay {fichas.Count} fichas. La primera: {fichas[0].Ficha.Pregunta}", [], fichas);
    }

    /// <summary>La voz a texto escribe mal el nombre: «residap», «reside app», «recidab».</summary>
    [GeneratedRegex(@"\bre[sc]id?(?:[ei])?[ -]?[aá](?:pp?|b)s?\b", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ComoSuenaResidApp();

    /// <summary>Una orden al empezar («apunta que ha dormido mal»), o pedirle a ResidApp que lo haga («¿puedes anotar…?», «quiero que registres…»).</summary>
    [GeneratedRegex(@"^(?:(?:oye|mira|venga|vale|hola|por|favor|residapp|y|pues|a|ver) )*(?:(?:apunta|anota|registra|marca|guarda|escribe|pon|mete|cierra|firma|envia|manda|avisa|borra|quita|corrige)(?:(?:me|le|les|nos)?(?:lo|la|los|las)?|sel[oa]s?)|(?:quiero|necesito) que (?:me |le |lo |la )*(?:apuntes|anotes|registres|marques|guardes|pongas|escribas|cierres|mandes|avises)|(?:me |le |lo |la )?(?:puedes|podrias) (?:apuntar|anotar|registrar|marcar|guardar|poner|escribir|cerrar|mandar|avisar)[a-z]*)(?: |$)")]
    private static partial Regex PideRegistrar();

    [GeneratedRegex(@"\bque ha(?:n)? (?:pasado|hecho|dicho) (?:con|de|sobre) .*\b(?:cambios?|avisos?)\b|\bhan (?:visto|leido|mirado|valorado) .*\b(?:cambios?|avisos?)\b")]
    private static partial Regex PreguntaPorSuCambio();

    [GeneratedRegex(@"\bcomo (?:camina|anda|come|duerme|deambula|se desplaza|se mueve|esta hoy|ha (?:dormido|comido|pasado|ido|estado))\b|\bque ha pasado\b")]
    private static partial Regex PreguntaPorComoEsta();

    [GeneratedRegex(@"\bcuant[oa]s? .*\b(?:residentes?|cierres?|partes?|seguimientos?|indicaciones|avisos?|pendientes?|citas?|eventos?|protocolos?|cambios?|quedan?|faltan?|tengo)\b|\bque (?:me |nos )?(?:tengo|queda|falta|hay) (?:[a-z]+ )?(?:pendientes?|para (?:hoy|manana)|por [a-z]+|urgente)\b|\bquien(?:es)? (?:me |nos )?(?:faltan?|quedan?|esta|estan|viene|vienen)\b|\b(?:tengo|hay|queda|quedan) (?:algo|algun[oa]?s?|alguien|avisos|indicaciones|seguimientos|citas|cambios|protocolos|eventos|novedades)\b|\b(?:he cerrado a todos|he (?:acabado|terminado)|puedo (?:irme|terminar|acabar)|me he dejado)\b")]
    private static partial Regex PreguntaPorElTurno();

    [GeneratedRegex(@"\b(?:como|donde|sitio|pantalla|boton|significa|quiere decir)\b")]
    private static partial Regex PreguntaPorLaAplicacion();
}
