namespace ResidApp.Domain.Baseline;

/// <summary>
/// Pregunta anual del basal, «¿Sigue igual?» (CJ, 2026-12-19, 1.1 y 1.2, y 2026-12-26, 2.1; script 0145): sale a los 12 meses de firmarlo o de la última vez que
/// se confirmó. Ningún hecho la adelanta, y tras un ingreso hospitalario espera al menos 2 meses desde que el residente vuelve, porque suele haber un deterioro
/// que puede recuperarse. No es una obligación ni un plazo: solo dice desde cuándo se pregunta.
/// </summary>
public static class BaselineAnnualReview
{
    public const int Months = 12;

    public const int MonthsAfterHospital = 2;

    public static DateTimeOffset DueAt(DateTimeOffset signedAt, DateTimeOffset? lastConfirmedAt, DateTimeOffset? lastReturnedFromHospitalAt)
    {
        var yearly = (lastConfirmedAt > signedAt ? lastConfirmedAt.Value : signedAt).AddMonths(Months);
        return lastReturnedFromHospitalAt?.AddMonths(MonthsAfterHospital) is { } recovered && recovered > yearly ? recovered : yearly;
    }
}
