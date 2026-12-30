namespace ResidApp.Domain.Scheduling;

/// <summary>«Mis turnos» (script 0146; Orlando, 2026-12-30): cada persona ve los turnos de sus equipos, de hoy en adelante, si Administración lo ha encendido en el centro.</summary>
public static class StaffSchedule
{
    /// <summary>Cuatro semanas, contando hoy. Igual en todos los centros.</summary>
    public const int Days = 28;

    public const string DisabledCode = "STAFF_SCHEDULE_DISABLED";
    public const string ConflictCode = "STAFF_SCHEDULE_REVISION_CONFLICT";
    public const string ConfirmationCode = "STAFF_SCHEDULE_CONFIRMATION_REQUIRED";
}
