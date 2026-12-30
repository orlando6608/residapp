using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Quién consulta o cambia: la sesión verificada y su ámbito vigente.</summary>
public sealed record StaffScheduleActor(AccountId AccountId, Guid ProfileScopeId, SystemProfile Profile, CenterId CenterId);

/// <summary>El interruptor del centro. Number es la versión que ve quien cambia (0 si nunca se tocó).</summary>
public sealed record StaffScheduleState(bool Active, int Number);

/// <summary>Un turno de uno de los equipos de la persona. MemberNames son los miembros de ahora; null en un nombre es una cuenta sin nombre visible (nunca su identificador de acceso).
/// No lleva la justificación de un solapamiento, que puede tener datos de salud de un trabajador: ni siquiera se lee (dpo-residapp, 2026-12-30).</summary>
public sealed record StaffShift(DateOnly Date, string ShiftName, TimeOnly Start, TimeOnly End, string UnitName, string TeamName, IReadOnlyList<string?> MemberNames)
{
    public bool CrossesMidnight => Shift.CrossesMidnight(Start, End);
}

/// <summary>InAnyTeam distingue «no estás en ningún equipo» de «no hay nada planificado».</summary>
public sealed record StaffShifts(bool InAnyTeam, IReadOnlyList<StaffShift> Shifts);

public interface IStaffScheduleStore
{
    Task<StaffScheduleState> ReadStateAsync(StaffScheduleActor actor, CancellationToken ct = default);

    /// <summary>Solo Administración. Si otra persona lo cambió antes (expectedNumber) o ya estaba así, conflicto de versión.</summary>
    Task SetStateAsync(StaffScheduleActor actor, int expectedNumber, bool enable, bool informed, CancellationToken ct = default);

    /// <summary>Los turnos de los equipos de los que quien consulta es miembro ahora, en unidades que todavía tiene concedidas. Con la función apagada, STAFF_SCHEDULE_DISABLED.</summary>
    Task<StaffShifts> ListMineAsync(StaffScheduleActor actor, DateOnly from, DateOnly to, CancellationToken ct = default);
}
