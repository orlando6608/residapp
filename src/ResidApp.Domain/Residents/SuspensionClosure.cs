namespace ResidApp.Domain.Residents;

/// <summary>
/// Cierre de los episodios al suspender la atención por un ingreso hospitalario (CJ, 2026-12-19, aclaraciones-bajas-y-basal-cj 2.1; «opción C» de Orlando,
/// 2026-12-20; script 0142). Los episodios desaparecen de las bandejas de quien los llevaba, así que Enfermería y Medicina lo ven en su Inicio durante
/// NoticeDays días desde que se suspende y otros tantos desde que se reanuda, que es cuando se decide si hace falta un evento nuevo (Orlando, 2026-12-22;
/// no es una cifra legal ni clínica).
/// </summary>
public static class SuspensionClosure
{
    public const int NoticeDays = 7;
}
