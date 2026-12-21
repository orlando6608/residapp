using System.Globalization;
using ResidApp.Application.Ports;
using ResidApp.Domain.Attendance;

namespace ResidApp.Web.Models;

/// <summary>Con <paramref name="Error"/> no hay datos: la pantalla lo dice y no ofrece corregir nada.</summary>
public sealed record CorregirAsistenciaViewModel(Guid ResidentId, AttendanceRectification? Data, string? Error);

public static class CorregirAsistenciaDisplay
{
    public static string Mark(AttendanceState state, AttendanceCause? cause) =>
        cause is { } value ? $"{EnumDisplay.Label(state)} · {EnumDisplay.Label(value)}" : EnumDisplay.Label(state);

    /// <summary>«Diciembre de 2026».</summary>
    public static string Month(DateOnly month)
    {
        var text = month.ToString("MMMM 'de' yyyy", CultureInfo.GetCultureInfo("es-ES"));
        return char.ToUpper(text[0], CultureInfo.GetCultureInfo("es-ES")) + text[1..];
    }

    public static string Situation(AttendanceRectification data) => data.Situation switch
    {
        RectificationSituation.DeBaja => data.Since is { } since ? $"De baja en el centro desde el {AsistenciaDisplay.Date(since)}." : "De baja en el centro.",
        RectificationSituation.Suspendida => data.Since is { } since
            ? $"Con la atención suspendida por ingreso hospitalario desde el {AsistenciaDisplay.Date(since)}." : "Con la atención suspendida por ingreso hospitalario.",
        RectificationSituation.SinServicio => "El centro ya no ofrece Centro de Día.",
        _ => "La persona no está de baja ni suspendida: sus días los corrigen Auxiliar, Enfermería o Medicina en «Asistencia». Aquí solo salen las ausencias y las restricciones de entrega de antes, que las demás pantallas ya no enseñan.",
    };
}
