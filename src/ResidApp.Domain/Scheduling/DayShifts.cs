using ResidApp.Shared;

namespace ResidApp.Domain.Scheduling;

/// <summary>Un turno del catálogo que Administración ha marcado como turno del día (script 0148).</summary>
public sealed record DayShift(Guid ShiftId, string Name, TimeOnly Start, TimeOnly End);

/// <summary>Un turno del día concreto: el turno y la fecha en que empezó. El de noche que pasa de medianoche es uno solo, con la fecha de la víspera.</summary>
public sealed record DayShiftOccurrence(Guid ShiftId, DateOnly Date);

/// <summary>
/// Los turnos del día de un centro (docs/producto/turnos-analisis-y-propuesta.md, fase 1). Parten las 24 horas sin pisarse, así que en cada instante hay uno y solo
/// uno en curso. Lo dice el reloj del centro, nunca la planificación del personal: no es el turno de nadie ni dice quién está trabajando.
/// </summary>
public static class DayShifts
{
    /// <summary>Los turnos marcados no cubren las 24 horas, se pisan o alguno no está activo.</summary>
    public const string InvalidCode = "DAY_SHIFTS_INVALID";

    /// <summary>Otra persona los cambió antes, o ya estaban así.</summary>
    public const string ConflictCode = "DAY_SHIFTS_REVISION_CONFLICT";

    /// <summary>El turno al que se quería apuntar un cierre ya no es ni el que está en curso ni el inmediatamente anterior.</summary>
    public const string StaleCode = "DAY_SHIFT_STALE";

    /// <summary>El turno es uno de los turnos del día vigentes y no se puede inactivar.</summary>
    public const string InUseCode = "SHIFT_IS_DAY_SHIFT";

    private static readonly TimeSpan Day = TimeSpan.FromDays(1);

    /// <summary>Cada uno empieza a una hora distinta, entre todos suman 24 horas y cada uno acaba justo cuando empieza otro: cubren el día entero sin pisarse.
    /// Ninguno marcado no es una cobertura (el centro cierra por día): quien llama lo trata aparte.</summary>
    public static bool Covers(IReadOnlyCollection<(TimeOnly Start, TimeOnly End)> shifts) =>
        shifts.Count > 0
        && shifts.Select(s => s.Start).Distinct().Count() == shifts.Count
        && shifts.Aggregate(TimeSpan.Zero, (sum, s) => sum + Length(s.Start, s.End)) == Day
        && shifts.All(s => shifts.Any(next => next.Start == s.End));

    /// <summary>El turno en curso a esa hora del centro; null si el centro no tiene turnos del día.</summary>
    public static DayShiftOccurrence? Current(IReadOnlyCollection<DayShift> shifts, DateTime localNow)
    {
        var today = DateOnly.FromDateTime(localNow);
        var time = TimeOnly.FromDateTime(localNow);
        foreach (var shift in shifts)
        {
            if (!Shift.CrossesMidnight(shift.Start, shift.End))
            {
                if (shift.Start <= time && time < shift.End)
                {
                    return new DayShiftOccurrence(shift.ShiftId, today);
                }
            }
            else if (time >= shift.Start)
            {
                return new DayShiftOccurrence(shift.ShiftId, today);
            }
            else if (time < shift.End)
            {
                return new DayShiftOccurrence(shift.ShiftId, today.AddDays(-1));
            }
        }

        return null;
    }

    /// <summary>El turno inmediatamente anterior al que está en curso: el que acababa justo cuando este empezó.</summary>
    public static DayShiftOccurrence? Previous(IReadOnlyCollection<DayShift> shifts, DateTime localNow) =>
        Current(shifts, localNow) is { } current && shifts.FirstOrDefault(s => s.ShiftId == current.ShiftId) is { } shift
            ? Current(shifts, current.Date.ToDateTime(shift.Start).AddMinutes(-1))
            : null;

    /// <summary>A qué turno se apunta un cierre: el que vio quien lo registra si sigue siendo el que está en curso o el inmediatamente anterior; sin indicarlo, el que está
    /// en curso. Sin turnos del día, ninguno (el centro cierra por día). Un turno más antiguo, o uno que ya no es del día, se rechaza con <see cref="StaleCode"/>.</summary>
    public static DayShiftOccurrence? Resolve(IReadOnlyCollection<DayShift> shifts, DateTime localNow, DayShiftOccurrence? chosen)
    {
        var current = Current(shifts, localNow);
        if (current is null || chosen is null || chosen == current)
        {
            return current;
        }

        return chosen == Previous(shifts, localNow) ? chosen : throw new DomainValidationException(StaleCode);
    }

    private static TimeSpan Length(TimeOnly start, TimeOnly end) => Shift.CrossesMidnight(start, end) ? Day - (start - end) : end - start;
}
