using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Una fila del historial del horario de los comunicados: el horario antes y después. De quien lo cambió solo se expone si fue la
/// propia cuenta. <paramref name="Service"/> es el servicio del cambio (ADR 0020, punto 18); nulo en las filas anteriores al script 0127, que son las de «el único servicio del centro» de entonces.</summary>
public sealed record FamilyCommunicationScheduleChange(
    FamilyCommunicationScheduleSettings Previous, FamilyCommunicationScheduleSettings New, bool ChangedByCurrentAccount, DateTimeOffset ChangedAt,
    CenterServiceType? Service = null);

/// <summary>El horario de un servicio del centro (ADR 0020, punto 18).</summary>
public sealed record FamilyCommunicationServiceSchedule(CenterServiceType Service, FamilyCommunicationScheduleSettings Settings);

/// <summary>
/// El horario de un centro con varios servicios (B3a): el de cada servicio vigente, en el orden Residencia y Centro de Día, y la frecuencia del resumen, que es una por centro (CJ, tercera tanda, 1.2) y
/// la comparten todas las filas. El historial dice el servicio de cada cambio. La versión es la misma que la del horario de un solo servicio: el número de filas de historial del centro.
/// </summary>
public sealed record FamilyCommunicationSchedulesView(
    IReadOnlyList<FamilyCommunicationServiceSchedule> Services, FamilyCommunicationSummaryFrequency SummaryFrequency,
    IReadOnlyList<FamilyCommunicationScheduleChange> History, int Version);

/// <summary>El horario vigente del centro (el de CJ salvo lo que el centro haya cambiado), su historial (el más reciente primero) y la versión
/// para la concurrencia optimista (número de cambios registrados en el centro).</summary>
public sealed record FamilyCommunicationScheduleView(
    FamilyCommunicationScheduleSettings Settings, IReadOnlyList<FamilyCommunicationScheduleChange> History, int Version);

/// <summary>
/// Hora de publicación y margen de los comunicados a la familia por centro (script 0051; CJ, 2026-10-10). Lo lee y lo guarda Administración
/// del centro (si no, AccessDenied). Guardar exige la versión leída (si otro cambió el horario entretanto,
/// FAMILY_COMMUNICATION_SCHEDULE_REVISION_CONFLICT), registra una fila de historial y devuelve la nueva versión; sin cambios no registra nada.
/// </summary>
public interface IFamilyCommunicationScheduleRepository
{
    Task<FamilyCommunicationScheduleView> ReadAsync(AccountAdministrationAccess access, CancellationToken ct = default);

    Task<int> SaveAsync(
        AccountAdministrationAccess access, int expectedVersion, FamilyCommunicationScheduleSettings desired, CancellationToken ct = default);

    /// <summary>El horario por servicio de un centro con más de uno (B3a). Con uno solo, FAMILY_COMMUNICATION_SCHEDULE_SINGLE_SERVICE: se usa <see cref="ReadAsync"/>.</summary>
    Task<FamilyCommunicationSchedulesView> ReadByServiceAsync(AccountAdministrationAccess access, CancellationToken ct = default);

    /// <summary>
    /// Guarda de una vez el horario de todos los servicios vigentes del centro con la misma frecuencia de resumen. Cada servicio cambiado deja su fila de historial y hay una sola auditoría; sin cambios no
    /// registra nada. <paramref name="desired"/> tiene que tener exactamente los servicios vigentes (si no, FAMILY_SCHEDULE_SERVICE_INVALID). Devuelve la versión nueva.
    /// </summary>
    Task<int> SaveByServiceAsync(
        AccountAdministrationAccess access, int expectedVersion, IReadOnlyList<FamilyCommunicationServiceSchedule> desired, CancellationToken ct = default);

    /// <summary>El horario que rige hoy en el centro, para fijar la hora de un comunicado al guardarlo. Sin permiso: quien llama ya ha
    /// comprobado su ámbito.</summary>
    Task<FamilyCommunicationScheduleSettings> GetEffectiveAsync(CenterId centerId, CancellationToken ct = default);
}
