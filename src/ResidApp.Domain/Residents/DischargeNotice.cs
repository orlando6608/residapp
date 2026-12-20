using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Domain.Residents;

/// <summary>
/// Aviso de baja y cierre «por baja» de un episodio (CJ, 2026-12-17, bajas-ingresos-y-basal-cj 2.1 B y 2.2 B; Orlando, 2026-12-20; script 0139).
/// Administración avisa a Enfermería y Medicina de que una baja espera a que se cierren los episodios abiertos del residente; mientras el aviso
/// está vivo y no ha caducado, cada perfil cierra los episodios que lleva con un motivo corto, sin valoración. La baja la sigue dando Administración.
/// </summary>
public static class DischargeNotice
{
    /// <summary>Días que dura un aviso (Orlando, 2026-12-20). Después ya no permite cerrar y Administración tiene que volver a avisar o retirarlo.
    /// TR_ea_transition_guard (0139) aplica la misma cifra.</summary>
    public const int ExpiryDays = 30;

    /// <summary>Como el cierre excepcional de Dirección (cierres_por_baja.motivo es NVARCHAR(300)).</summary>
    public const int MaxClosureReasonLength = 300;

    public const string ClosureInvalidCode = "DISCHARGE_CLOSURE_INVALID";

    /// <summary>El episodio ya no está abierto, no lo lleva este perfil o tiene informe de derivación: el cierre por baja no vale.</summary>
    public const string ClosureNotApplicableCode = "DISCHARGE_CLOSURE_NOT_APPLICABLE";

    /// <summary>Ya no hay un aviso vivo sin caducar para el residente (se retiró, caducó o se dio la baja): el cierre por baja no vale.</summary>
    public const string NoticeGoneCode = "DISCHARGE_NOTICE_GONE";

    /// <summary>El residente no tiene episodios abiertos (la baja ya se puede dar) o está suspendido: avisar no tiene sentido o no serviría.</summary>
    public const string NoticeNotApplicableCode = "DISCHARGE_NOTICE_NOT_APPLICABLE";

    /// <summary>Los estados desde los que cada perfil cierra por baja (Orlando, 2026-12-20: «cada uno los suyos»): los que ya cierra hoy, más los pendientes
    /// de valorar (Enfermería) y los escalados que Medicina aún no ha cogido. Entre los dos cubren todos los estados abiertos.</summary>
    public static IReadOnlyList<ClinicalEventStatus> ClosableStates(SystemProfile profile) => profile switch
    {
        SystemProfile.Enfermeria =>
        [
            ClinicalEventStatus.Pendiente, ClinicalEventStatus.EnValoracion, ClinicalEventStatus.EnSeguimiento, ClinicalEventStatus.ProtocoloUrgente,
            ClinicalEventStatus.ConIndicacionPendiente,
        ],
        SystemProfile.Medicina =>
        [
            ClinicalEventStatus.EscaladoMedicina, ClinicalEventStatus.EnValoracionMedica, ClinicalEventStatus.ConIndicacionPendiente,
            ClinicalEventStatus.EnSeguimientoMedico, ClinicalEventStatus.ProtocoloUrgenteMedico,
        ],
        _ => [],
    };

    public static DateTimeOffset ExpiresAt(DateTimeOffset notifiedAt) => notifiedAt.AddDays(ExpiryDays);

    public static bool IsExpired(DateTimeOffset notifiedAt, DateTimeOffset now) => now >= ExpiresAt(notifiedAt);

    /// <summary>El motivo sin espacios sobrantes; si falta o se pasa de largo, DISCHARGE_CLOSURE_INVALID.</summary>
    public static string NormalizeClosureReason(string? reason) =>
        reason?.Trim() is { Length: > 0 and <= MaxClosureReasonLength } trimmed ? trimmed : throw new DomainValidationException(ClosureInvalidCode);
}
