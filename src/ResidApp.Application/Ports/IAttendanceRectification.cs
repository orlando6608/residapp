using ResidApp.Domain.Attendance;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

// Corregir lo ya anotado del Centro de Día donde ninguna otra pantalla puede (script 0141; Orlando, 2026-12-21; docs/privacidad/correccion-asistencia-baja-suspension-lectura-dpo.md). Solo
// Administración, persona por persona y con alguna de las unidades de día donde estuvo en su ámbito; si no, el mismo «acceso denegado» que ante quien no existe o nunca asistió. No salen de la
// consulta la nota de «Otro motivo», el motivo de una ausencia ni quién anotó (solo su perfil y el día).

/// <summary>Por qué lo de esta persona se corrige aquí. En <see cref="EtapaAnterior"/> no hay nada especial: las marcas se corrigen como siempre y aquí solo salen las ausencias y las restricciones que
/// las demás pantallas ya no enseñan.</summary>
public enum RectificationSituation
{
    DeBaja,
    Suspendida,
    SinServicio,
    EtapaAnterior,
}

/// <summary>La última anotación de un día. <paramref name="Number"/> es la versión que ve quien corrige.</summary>
public sealed record RectifiableMark(DateOnly Date, int Number, AttendanceState State, AttendanceCause? Cause, AbsenceEntry Entry);

public sealed record RectifiableAbsence(Guid Id, DateOnly From, DateOnly To, AbsenceEntry Registered, AbsenceEntry? Shortened);

/// <summary><paramref name="Months"/>: los meses con algo anotado, del último al primero; <paramref name="Marks"/> son las de <paramref name="Month"/>. <paramref name="Restrictions"/> es nulo si no se
/// han pedido: sus nombres solo se leen, y se registra, al pulsar para verlos.</summary>
public sealed record AttendanceRectification(
    ResidentId ResidentId, string ResidentName, RectificationSituation Situation, DateOnly? Since,
    IReadOnlyList<DateOnly> Months, DateOnly? Month, IReadOnlyList<RectifiableMark> Marks,
    IReadOnlyList<RectifiableAbsence> Absences, bool HasRestrictions, IReadOnlyList<ReturnHomeRestriction>? Restrictions);

public interface IAttendanceRectificationStore
{
    /// <summary>El centro tiene o tuvo alguna unidad de Centro de Día: si no, no hay nada que corregir y no se ofrece.</summary>
    Task<bool> CenterHadDayUnitsAsync(AttendanceActor actor, CancellationToken ct = default);

    /// <summary>Queda registrado quién lo abre antes de devolver nada, y aparte si se piden los nombres de las restricciones.</summary>
    Task<AttendanceRectification> OpenAsync(AttendanceActor actor, ResidentId residentId, DateOnly? month, bool withRestrictions, CancellationToken ct = default);

    /// <summary>Una fila nueva, sin nota; la anterior queda. Si ya constaba así no escribe nada, y quien llama no lo distingue: si lo dijera, se sabría si había nota.</summary>
    Task RectifyMarkAsync(
        AttendanceActor actor, ResidentId residentId, DateOnly date, int expectedNumber, AttendanceState state, AttendanceCause? cause, RectificationReason reason, CancellationToken ct = default);

    /// <summary>Anula la ausencia, o la acorta si trae un último día.</summary>
    Task RectifyAbsenceAsync(AttendanceActor actor, ResidentId residentId, Guid absenceId, DateOnly? newTo, RectificationReason reason, CancellationToken ct = default);

    Task RemoveRestrictionAsync(AttendanceActor actor, ResidentId residentId, Guid restrictionId, bool eraseName, RectificationReason reason, CancellationToken ct = default);
}
