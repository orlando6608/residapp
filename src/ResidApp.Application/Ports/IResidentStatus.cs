using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Un residente dado de baja (script 0041). RetainUntil es hasta cuándo se conservan sus datos; la lista y la ficha son de solo lectura.</summary>
public sealed record DischargedResident(
    ResidentId ResidentId, string DisplayName, DateOnly BirthDate, DocumentedSexCode DocumentedSex, string LastUnitName,
    ResidentDischargeReason Reason, string? ReasonText, DateTimeOffset DischargedAt, DateOnly RetainUntil);

/// <summary>Suspensión abierta de un residente por un ingreso hospitalario prolongado: sigue activo pero no se puede actuar sobre él.</summary>
public sealed record ResidentSuspension(Guid Id, DateTimeOffset Since, string? Note);

/// <summary>Lo que hizo una baja además de darla (CJ, portal 1.1 B; scripts 0042 y 0078): eventos abiertos cerrados por fallecimiento, citas futuras canceladas
/// y solicitudes de cita abiertas cerradas, más las citas externas abiertas de hoy en adelante canceladas (script 0101).</summary>
public sealed record DischargeOutcome(int EventsClosed, int AppointmentsCancelled, int AppointmentRequestsClosed, int ExternalAppointmentsCancelled = 0);

/// <summary>Las citas futuras, las solicitudes de cita abiertas y las citas externas abiertas de hoy en adelante del residente: lo que una baja cancelaría y cerraría ahora mismo.
/// OpenEvents, sus episodios sin cerrar: salvo por fallecimiento, impiden la baja. Notice, el aviso de baja vivo (script 0139), si lo hay; Suspended, si está suspendido
/// por un ingreso hospitalario (entonces no se avisa: sus episodios no se pueden cerrar hasta que se reanude su atención).</summary>
public sealed record ResidentAppointmentLoad(
    int FutureAppointments, int OpenRequests, int ExternalAppointments = 0, int OpenEvents = 0, DischargeNoticeState? Notice = null, bool Suspended = false);

/// <summary>El aviso de baja vivo de un residente (ni retirado ni terminado por la baja; script 0139) y cuándo se avisó. Puede estar caducado
/// (<see cref="DischargeNotice.IsExpired"/>): sigue vivo hasta que Administración vuelve a avisar o lo retira, pero ya no permite cerrar por baja.</summary>
public sealed record DischargeNoticeState(Guid Id, DateTimeOffset NotifiedAt);

public sealed record DischargeResidentInput(
    AdministrativeResidentTarget Target, Guid OperationId, ResidentDischargeReason Reason, string? ReasonText);

/// <summary>OperationId es el identificador del episodio nuevo, así que un reenvío no reactiva dos veces.</summary>
public sealed record ReactivateResidentInput(
    AccountId AccountId, CenterId CenterId, ResidentId ResidentId, Guid OperationId, UnitId UnitId, Guid? RoomId, Guid? PlaceId);

public sealed record SuspendResidentInput(AdministrativeResidentTarget Target, Guid OperationId, string? Note);

/// <summary>
/// Baja, reactivación y suspensión del residente (script 0041). Cada una es una transacción con su auditoría y su identificador de
/// operación: un reenvío no repite nada. Estado que ya no cuadra (el residente ya no está activo, ya estaba suspendido, no hay baja que
/// reactivar...): RESIDENT_STATUS_CONFLICT.
/// </summary>
public interface IResidentStatusRepository
{
    /// <summary>Cierra el episodio y la ubicación vigentes, pone al residente inactivo, termina su suspensión si la tenía y guarda la baja
    /// (los datos no se borran). Si el motivo es fallecimiento, cierra además los eventos abiertos con una anotación de sistema (script 0042).
    /// Cancela además las citas futuras y cierra las solicitudes de cita abiertas del residente (script 0078; la suspensión no las toca). Devuelve las tres cifras.</summary>
    Task<DischargeOutcome> DischargeAsync(DischargeResidentInput input, CancellationToken ct = default);

    /// <summary>Abre un episodio y una ubicación nuevos en la unidad indicada, pone al residente activo y marca la baja como reactivada.
    /// Con un episodio abierto o un borrador de basal en otra unidad no reactiva (RESIDENT_REACTIVATION_OTHER_UNIT): no mueve ni cancela nada.</summary>
    Task ReactivateAsync(ReactivateResidentInput input, CancellationToken ct = default);

    /// <summary>Guarda la suspensión y, en la misma transacción, cierra los episodios abiertos del residente con una anotación de sistema, sin valoración y sin
    /// comunicado a la familia, con una fila de auditoría por episodio (script 0142). Con un protocolo urgente abierto no suspende
    /// (RESIDENT_SUSPEND_UNFINISHED_REFERRAL). Devuelve cuántos episodios cerró; un reenvío no repite nada y devuelve los que cerró la primera vez.</summary>
    Task<int> SuspendAsync(SuspendResidentInput input, CancellationToken ct = default);

    /// <summary>Avisa a Enfermería y Medicina de que la baja del residente espera a que se cierren sus episodios (script 0139). Exige un residente activo, no
    /// suspendido y con algún episodio abierto (si no, DISCHARGE_NOTICE_NOT_APPLICABLE). Con un aviso vivo sin caducar no hace nada; con uno caducado, lo retira y
    /// avisa de nuevo. OperationId es el identificador del aviso nuevo: un reenvío no avisa dos veces.</summary>
    Task NotifyDischargeAsync(AdministrativeResidentTarget target, Guid operationId, CancellationToken ct = default);

    /// <summary>Retira el aviso de baja vivo indicado. Si ya no está vivo (retirado o terminado por la baja), no hace nada, salvo que el residente tenga otro aviso
    /// vivo (otra pestaña volvió a avisar): entonces, RESIDENT_STATUS_CONFLICT. Los cierres por baja ya hechos no se deshacen.</summary>
    Task WithdrawDischargeNoticeAsync(AdministrativeResidentTarget target, Guid noticeId, CancellationToken ct = default);

    /// <summary>Termina la suspensión abierta. Los episodios que cerró al suspender siguen cerrados: devuelve cuántos eran.</summary>
    Task<int> ResumeAsync(AdministrativeResidentTarget target, CancellationToken ct = default);
}

/// <summary>Lecturas de Administración sobre bajas y suspensiones. Los dados de baja se ven con la regla de ámbito de la ficha: unidades
/// concedidas (la última unidad del residente) y, si el ámbito restringe residentes, solo esos.</summary>
public interface IResidentStatusDirectory
{
    Task<IReadOnlyList<DischargedResident>> ListDischargedAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default);

    Task<DischargedResident?> FindDischargedAsync(Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default);

    Task<ResidentSuspension?> FindSuspensionAsync(CenterId centerId, ResidentId residentId, CancellationToken ct = default);

    /// <summary>Cuántas citas futuras y solicitudes abiertas tiene el residente (lo que la baja cancelaría y cerraría), con la hora indicada como «ahora».</summary>
    Task<ResidentAppointmentLoad> CountAppointmentLoadAsync(CenterId centerId, ResidentId residentId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Cuántos episodios abiertos tiene el residente: los que cerraría ahora la suspensión (script 0142), que se enseñan antes de confirmarla; y si
    /// alguno está en protocolo urgente, que impide suspender (CJ, 2026-12-17).</summary>
    Task<SuspensionPreview> PreviewSuspensionAsync(CenterId centerId, ResidentId residentId, CancellationToken ct = default);
}

/// <summary>Lo que la pantalla de suspender dice antes de confirmar: cuántos episodios abiertos cerraría (script 0142) y si hay uno en protocolo urgente, con el
/// que no se puede suspender.</summary>
public sealed record SuspensionPreview(int OpenEvents, bool UnfinishedReferral);
