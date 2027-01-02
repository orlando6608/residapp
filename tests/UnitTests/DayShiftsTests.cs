using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>Los turnos del día (script 0148): parten las 24 horas sin pisarse, y el reloj del centro dice cuál está en curso.</summary>
public class DayShiftsTests
{
    private static readonly Guid Morning = Guid.NewGuid();
    private static readonly Guid Afternoon = Guid.NewGuid();
    private static readonly Guid Night = Guid.NewGuid();

    private static readonly DateOnly Monday = new(2026, 10, 5);

    /// <summary>Mañana de 08:00 a 15:00, tarde de 15:00 a 22:00 y noche de 22:00 a 08:00.</summary>
    private static readonly DayShift[] Three =
    [
        new(Morning, "Mañana", T("08:00"), T("15:00")), new(Afternoon, "Tarde", T("15:00"), T("22:00")), new(Night, "Noche", T("22:00"), T("08:00")),
    ];

    private static TimeOnly T(string time) => TimeOnly.Parse(time);

    private static DateTime At(int day, string time) => Monday.AddDays(day).ToDateTime(T(time));

    [Theory]
    [InlineData("08:00-15:00 15:00-22:00 22:00-08:00", true)]
    [InlineData("07:00-19:00 19:00-07:00", true)]
    [InlineData("00:00-08:00 08:00-16:00 16:00-00:00", true)]
    // Un solo turno de 24 horas: empieza y acaba a la misma hora.
    [InlineData("08:00-08:00", true)]
    // Queda un hueco de 15:00 a 16:00.
    [InlineData("08:00-15:00 16:00-22:00 22:00-08:00", false)]
    // La tarde pisa una hora de la mañana.
    [InlineData("08:00-15:00 14:00-22:00 22:00-08:00", false)]
    // Suman 24 horas, pero dos empiezan a la vez y queda la noche sin cubrir.
    [InlineData("08:00-16:00 08:00-16:00 16:00-00:00", false)]
    // Suman 24 horas y no coinciden los inicios, pero se pisan de 12:00 a 16:00 y falta de 20:00 a 00:00.
    [InlineData("00:00-08:00 08:00-16:00 12:00-20:00", false)]
    [InlineData("08:00-15:00", false)]
    public void LosTurnosDelDia_CubrenLas24HorasSinPisarse(string shifts, bool covers) =>
        Assert.Equal(covers, DayShifts.Covers(shifts.Split(' ').Select(s => s.Split('-')).Select(p => (T(p[0]), T(p[1]))).ToList()));

    [Fact]
    public void SinTurnosMarcados_NoHayCobertura_NiTurnoEnCurso()
    {
        Assert.False(DayShifts.Covers([]));
        Assert.Null(DayShifts.Current([], At(0, "10:00")));
        Assert.Null(DayShifts.Previous([], At(0, "10:00")));
        Assert.Null(DayShifts.Resolve([], At(0, "10:00"), new DayShiftOccurrence(Morning, Monday)));
    }

    [Theory]
    [InlineData("08:00", "M", 0)]
    [InlineData("14:59", "M", 0)]
    [InlineData("15:00", "T", 0)]
    [InlineData("21:59", "T", 0)]
    [InlineData("22:00", "N", 0)]
    [InlineData("23:59", "N", 0)]
    // Pasada la medianoche sigue siendo el turno de noche que empezó la víspera: no se reinicia a las 00:00.
    [InlineData("00:00", "N", -1)]
    [InlineData("07:59", "N", -1)]
    public void ElTurnoEnCurso_LoDiceElReloj_YElDeNocheEsUnoSolo(string now, string shift, int day) =>
        Assert.Equal(new DayShiftOccurrence(Id(shift), Monday.AddDays(day)), DayShifts.Current(Three, At(0, now)));

    [Theory]
    [InlineData("08:00", "N", -1)]
    [InlineData("15:00", "M", 0)]
    [InlineData("22:00", "T", 0)]
    [InlineData("00:30", "T", -1)]
    public void ElTurnoAnterior_EsElQueAcababaCuandoEmpezoElQueEstaEnCurso(string now, string shift, int day) =>
        Assert.Equal(new DayShiftOccurrence(Id(shift), Monday.AddDays(day)), DayShifts.Previous(Three, At(0, now)));

    [Fact]
    public void ConUnSoloTurnoDe24Horas_ElAnteriorEsElMismoTurnoDeLaVispera()
    {
        DayShift[] one = [new(Morning, "Día", T("08:00"), T("08:00"))];

        Assert.Equal(new DayShiftOccurrence(Morning, Monday), DayShifts.Current(one, At(0, "08:00")));
        Assert.Equal(new DayShiftOccurrence(Morning, Monday.AddDays(-1)), DayShifts.Current(one, At(0, "07:59")));
        Assert.Equal(new DayShiftOccurrence(Morning, Monday.AddDays(-1)), DayShifts.Previous(one, At(0, "08:00")));
    }

    [Fact]
    public void UnCierre_SeApuntaAlTurnoEnCurso_OAlInmediatamenteAnterior_YANingunOtro()
    {
        var now = At(0, "15:05");
        var afternoon = new DayShiftOccurrence(Afternoon, Monday);
        var morning = new DayShiftOccurrence(Morning, Monday);

        // Sin indicar turno, el que está en curso.
        Assert.Equal(afternoon, DayShifts.Resolve(Three, now, null));
        Assert.Equal(afternoon, DayShifts.Resolve(Three, now, afternoon));
        // Quien termina de anotar pasadas las 15:00 puede cerrar el turno de mañana.
        Assert.Equal(morning, DayShifts.Resolve(Three, now, morning));
        // El de noche ya queda dos turnos atrás, y el de mañana del día anterior no es «el anterior».
        foreach (var stale in new[] { new DayShiftOccurrence(Night, Monday.AddDays(-1)), new DayShiftOccurrence(Morning, Monday.AddDays(-1)), new DayShiftOccurrence(Guid.NewGuid(), Monday) })
        {
            Assert.Equal(DayShifts.StaleCode, Assert.Throws<DomainValidationException>(() => DayShifts.Resolve(Three, now, stale)).Message);
        }
    }

    private static Guid Id(string shift) => shift switch { "M" => Morning, "T" => Afternoon, _ => Night };
}
