using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Una baja que espera, en el Inicio de Enfermería o de Medicina (CJ, 2026-12-17, 2.2 B; script 0139): el residente, la unidad, cuándo se avisó, cuántos
/// de sus episodios abiertos lleva este perfil y si está suspendido. Sin el motivo de la baja, que no guarda nadie (dpo-residapp, 2026-12-20).</summary>
public sealed record DischargeNoticeItem(
    ResidentId ResidentId, string ResidentDisplayName, string UnitName, DateTimeOffset NotifiedAt, int OpenEvents, bool ResidentSuspended);

/// <summary>Un episodio abierto que este perfil puede cerrar. HasReferral: tiene informe de derivación a Urgencias, así que se cierra con el cierre normal.</summary>
public sealed record DischargeOpenEpisode(
    Guid EventId, ClinicalEventOrigin Origin, DailyChangeClassification Classification, ClinicalEventStatus Status, DateTimeOffset ReceivedAt, bool HasReferral);

/// <summary>La baja que espera de un residente, con los episodios abiertos que lleva este perfil.</summary>
public sealed record DischargeWaiting(
    ResidentId ResidentId, string ResidentDisplayName, DateTimeOffset NotifiedAt, bool ResidentSuspended, IReadOnlyList<DischargeOpenEpisode> Episodes);

/// <summary>Cerrar por baja: Reason es el motivo, ya normalizado; Communication, la decisión de comunicación a la familia, como en cualquier cierre (Orlando).</summary>
public sealed record CloseForDischargeInput(
    AccountId AccountId, SystemProfile Profile, CenterId CenterId, Guid EventId, int ExpectedRevision, Guid OperationId, string Reason,
    FamilyCommunicationChoice Communication);

/// <summary>Lecturas del aviso de baja para Enfermería y Medicina, con la regla de ámbito de sus bandejas (SqlChangeInboxDirectory.ScopedEventsFrom): solo los
/// residentes de sus unidades, y Medicina solo los episodios escalados o propios. Los avisos retirados, terminados o caducados no salen.</summary>
public interface IDischargeClosureDirectory
{
    /// <summary>Las bajas que esperan con algún episodio abierto que lleva este perfil, la más antigua primero.</summary>
    Task<IReadOnlyList<DischargeNoticeItem>> ListAsync(Guid profileScopeId, CenterId centerId, SystemProfile profile, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>La baja que espera del residente y sus episodios abiertos que lleva este perfil; null si no hay aviso vigente o el residente no es de su ámbito.</summary>
    Task<DischargeWaiting?> FindAsync(
        Guid profileScopeId, CenterId centerId, SystemProfile profile, ResidentId residentId, DateTimeOffset now, CancellationToken ct = default);
}

/// <summary>El cierre por baja de un episodio (script 0139), en una transacción: comprueba el estado, el aviso vivo y sin caducar y que no haya derivación; guarda
/// la fila inmutable con el motivo, cierra el episodio, deja la auditoría sin el motivo y, si se decide, prepara la comunicación a la familia. Idempotente por
/// OperationId. Devuelve la revisión.</summary>
public interface IDischargeClosureRepository
{
    Task<int> CloseAsync(CloseForDischargeInput input, CancellationToken ct = default);
}
