namespace ResidApp.Application.Ports;

/// <summary>Los días que cuentan «caduca pronto» y «próximas» en el inicio de Administración (ADM-01; valores míos, sin confirmar con CJ).</summary>
public static class AdministrationOverviewRules
{
    public const int ExpiringSoonDays = 30;

    public const int ComingAppointmentDays = 7;
}

/// <summary>El momento en que se lee el inicio: el día natural del centro (Today), sus límites UTC y el fin de los próximos días. Hoy es [TodayStart,
/// TomorrowStart); «próximas» es [TomorrowStart, ComingEnd).</summary>
public sealed record AdministrationOverviewPeriod(
    DateOnly Today, DateTimeOffset Now, DateTimeOffset TodayStart, DateTimeOffset TomorrowStart, DateTimeOffset ComingEnd);

/// <summary>ADM-01: lo que Administración tiene que atender, solo con cifras (nada de nombres ni de contenido clínico). Los residentes sin habitación y
/// las autorizaciones son de los residentes de su ámbito; las solicitudes y las citas, de todo el centro, como su bandeja y su agenda.
/// AppointmentsPastUnclosed son las citas confirmadas que ya empezaron y nadie finalizó (CJ, portal 5.8). Con las respuestas de CJ del 2026-10-25:
/// ResidentsWithoutEmergencyContact, sin contacto urgente y sin motivo (tercera 4.4, lo primero); ResidentsLocationPending, sin habitación o sin
/// cama en una unidad con camas (tercera 4.1); PhotosToRenew, fotos de más de 12 meses (foto 2.3). Con el aviso de baja (script 0139): DischargesReady, residentes
/// con el aviso vivo y sin episodios abiertos (ya se les puede dar la baja); DischargeNoticesExpired, avisos caducados con episodios aún abiertos.
/// LongSuspensions, residentes suspendidos por un ingreso desde hace 30 días o más (FamilyPortalVisibility.SuspensionReadDays): su familia ha dejado de leer el portal y hay que
/// comprobar si siguen ingresados.</summary>
public sealed record AdministrationOverview(
    int ResidentsWithoutEmergencyContact, int ResidentsLocationPending, int AuthorizationsPending, int AuthorizationsExpiringSoon,
    int AuthorizationsExpired, int AppointmentRequestsPending, int AppointmentRequestsAwaitingFamily, int AppointmentsToday, int AppointmentsComing,
    int AppointmentsPastUnclosed, int PhotosToRenew, int DischargesReady = 0, int DischargeNoticesExpired = 0, int LongSuspensions = 0)
{
    public int Authorizations => AuthorizationsPending + AuthorizationsExpiringSoon + AuthorizationsExpired;

    public int AppointmentRequests => AppointmentRequestsPending + AppointmentRequestsAwaitingFamily;

    /// <summary>Si no hay nada que atender (las citas de hoy y las próximas informan, no piden nada).</summary>
    public bool NothingPending =>
        ResidentsWithoutEmergencyContact + ResidentsLocationPending + Authorizations + AppointmentRequests + AppointmentsPastUnclosed + PhotosToRenew
        + DischargesReady + DischargeNoticesExpired + LongSuspensions == 0;
}

/// <summary>Lectura de las cifras del inicio de Administración. Comprueba en la propia consulta que quien mira es Administración del centro.</summary>
public interface IAdministrationOverviewReader
{
    Task<AdministrationOverview> ReadAsync(AccountAdministrationAccess access, AdministrationOverviewPeriod period, CancellationToken ct = default);
}
