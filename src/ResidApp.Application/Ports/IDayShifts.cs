using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Los turnos del día vigentes de un centro, por hora de inicio. Number es el cambio que ve quien los cambia (0 si nunca se tocaron). Sin turnos, el centro cierra por día.</summary>
public sealed record DayShiftsState(int Number, IReadOnlyList<DayShift> Shifts);

/// <summary>Los turnos del día (script 0148). No dicen quién trabaja ni cuándo: solo en qué parte del día está el centro.</summary>
public interface IDayShiftStore
{
    Task<DayShiftsState> ReadAsync(CenterId centerId, CancellationToken ct = default);

    /// <summary>Solo Administración. Los turnos tienen que estar activos y cubrir las 24 horas sin pisarse (DAY_SHIFTS_INVALID), o no marcar ninguno. Si otra persona los cambió
    /// antes (expectedNumber) o ya estaban así, DAY_SHIFTS_REVISION_CONFLICT.</summary>
    Task SetAsync(StaffScheduleActor actor, int expectedNumber, IReadOnlyCollection<Guid> shiftIds, CancellationToken ct = default);
}
