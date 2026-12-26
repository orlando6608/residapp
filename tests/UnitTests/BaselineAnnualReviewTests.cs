using ResidApp.Domain.Baseline;

namespace ResidApp.UnitTests;

/// <summary>Cuándo se pregunta si el basal sigue igual (CJ, 2026-12-19, 1.1 y 1.2, y 2026-12-26, 2.1).</summary>
public class BaselineAnnualReviewTests
{
    private static DateTimeOffset? Day(string? date) => date is null ? null : new DateTimeOffset(DateTime.Parse(date, System.Globalization.CultureInfo.InvariantCulture), TimeSpan.Zero);

    [Theory]
    // A los 12 meses de firmarlo, y otra vez a los 12 de la última confirmación.
    [InlineData("2026-01-10", null, null, "2027-01-10")]
    [InlineData("2026-01-10", "2027-02-03", null, "2028-02-03")]
    // Un ingreso no la adelanta ni la mueve si acabó hace más de 2 meses.
    [InlineData("2026-01-10", null, "2026-05-01", "2027-01-10")]
    [InlineData("2026-01-10", null, "2026-11-10", "2027-01-10")]
    // El año se cumple durante el ingreso o poco después de volver: espera a los 2 meses de la vuelta.
    [InlineData("2026-01-10", null, "2026-12-20", "2027-02-20")]
    [InlineData("2026-01-10", null, "2027-03-01", "2027-05-01")]
    [InlineData("2026-01-10", "2027-02-03", "2028-01-15", "2028-03-15")]
    // 29 de febrero.
    [InlineData("2028-02-29", null, null, "2029-02-28")]
    public void Se_pregunta_al_anio_y_nunca_antes_de_dos_meses_de_volver_del_hospital(string signed, string? confirmed, string? returned, string expected) =>
        Assert.Equal(Day(expected), BaselineAnnualReview.DueAt(Day(signed)!.Value, Day(confirmed), Day(returned)));
}
