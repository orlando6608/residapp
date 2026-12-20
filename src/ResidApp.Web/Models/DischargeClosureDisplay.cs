using ResidApp.Application.Errors;
using ResidApp.Application.Ports;

namespace ResidApp.Web.Models;

/// <summary>Textos del cierre por baja comunes a Enfermería y Medicina (script 0139). La ayuda del motivo y el aviso antes de confirmar son los que propuso
/// dpo-residapp (2026-12-20).</summary>
public static class DischargeClosureDisplay
{
    public const string NoticeGoneMessage =
        "Ya no hay un aviso de baja vigente para ese residente: se ha retirado, ha caducado o ya se ha dado la baja. Si le queda algún episodio abierto, ciérralo con su valoración.";

    public const string EpisodeNotFoundMessage =
        "No se ha podido abrir el episodio: puede estar ya cerrado, haberse dado de baja el residente o haber cambiado de unidad. Vuelve a intentarlo.";

    /// <summary>La ayuda que propuso dpo-residapp (2026-12-20), salvo quién lo ve: Dirección Clínica no ve el motivo en ninguna pantalla (su trazabilidad solo dice
    /// que se cerró por baja y quién), así que se dice solo lo que pasa.</summary>
    public const string ReasonHelp =
        "Escribe solo por qué cierras este episodio sin valoración y, si lo hay, qué queda pendiente de él. Por ejemplo: «Cierro por la baja del residente; sin novedades desde la última nota». " +
        "No escribas el motivo de la baja, nombres de personas, ni diagnósticos o datos que no estén ya en este episodio. Lo verán Enfermería y Medicina dentro del episodio. " +
        "No se puede cambiar ni borrar después. Si dejaste una valoración a medias, se queda como está dentro del episodio.";

    public const string IrreversibleWarning =
        "Este cierre no se puede deshacer y el episodio queda sin valorar. Si la baja no llega a producirse, el episodio seguirá cerrado.";

    /// <summary>Por qué no se puede abrir el cierre por baja de este episodio; null si se puede.</summary>
    public static string? CannotOpen(ApplicationResult<DischargeWaiting?> waiting, Guid eventId)
    {
        if (!waiting.Ok)
        {
            return "No se ha podido comprobar el aviso de baja de este residente. Vuelve a intentarlo.";
        }
        if (waiting.Value is not { } found)
        {
            return NoticeGoneMessage;
        }
        if (found.ResidentSuspended)
        {
            return "No se puede cerrar por baja mientras el residente está suspendido: primero tiene que reanudarse su atención.";
        }
        return found.Episodes.FirstOrDefault(e => e.EventId == eventId) switch
        {
            null => "Este episodio no se puede cerrar por baja: ya está cerrado o no lo llevas tú.",
            { HasReferral: true } => "Este episodio tiene una derivación a Urgencias: se cierra con su cierre normal, con su llamada y su actualización a la familia.",
            _ => null,
        };
    }

    public static string ClosedMessage(bool familyCommunicationPrepared) => familyCommunicationPrepared
        ? "Episodio cerrado por baja. La comunicación familiar queda programada para su publicación."
        : "Episodio cerrado por baja.";

    /// <summary>El error al cerrar, con lo escrito conservado en el formulario.</summary>
    public static string FailureMessage(ApplicationFailure error, string concurrencyMessage)
    {
        const string kept = " Lo que has escrito sigue aquí para que puedas copiarlo.";
        return error.Code switch
        {
            ApplicationFailureCode.Conflict when error.Message is ApplicationResultRunner.DischargeNoticeGoneMessage or ApplicationResultRunner.DischargeClosureNotApplicableMessage =>
                error.Message + kept,
            ApplicationFailureCode.Conflict => FormConflictDisplay.Message(error, concurrencyMessage + kept),
            ApplicationFailureCode.InvalidInput when error.Message == ApplicationResultRunner.DischargeClosureInvalidMessage => error.Message,
            ApplicationFailureCode.InvalidInput =>
                "Revisa los datos: escribe el motivo, decide si se comunica a la familia y, si preparas la comunicación, elige el tipo y escribe el texto.",
            _ => error.Message,
        };
    }

    /// <summary>«1 episodio abierto» o «N episodios abiertos».</summary>
    public static string OpenEpisodes(int count) => count == 1 ? "1 episodio abierto" : $"{count} episodios abiertos";
}
