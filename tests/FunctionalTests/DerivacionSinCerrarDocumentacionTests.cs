namespace ResidApp.FunctionalTests;

/// <summary>
/// Firmar la derivación no cierra el episodio, y pasadas 24 horas desde la firma el Inicio de quien lleva el protocolo lo avisa sin cerrar nada (CJ,
/// 2026-12-19; decidido por Orlando el 2026-12-20). El Manual, el Flujo y las fichas de Enfermería y Medicina lo dicen igual, y citan los textos tal
/// como salen en la pantalla; si uno cambia y el otro no, la documentación vuelve a contradecir a la app.
/// </summary>
public class DerivacionSinCerrarDocumentacionTests
{
    private static string Raiz()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "ResidApp.Web", "Guia")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Raiz(), "src", "ResidApp.Web", .. parts]));

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("wwwroot", "flujo-de-trabajo.html")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    public void ElManualElFlujoYLasFichas_DicenQueFirmarNoCierraYQueNadaSeCierraSolo(params string[] parts)
    {
        var text = Read(parts);

        Assert.Contains("24 horas", text);
        Assert.Contains("Nada se cierra solo", text);
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    public void ElManualYLasFichas_CitanElAvisoYElFalloDeLecturaComoLosDiceLaPantalla(params string[] parts)
    {
        var view = Read("Views", "Shared", "_AvisosDerivacion.cshtml");
        var text = Read(parts);

        foreach (var shown in new[]
                 {
                     "Una derivación lleva más de 24 horas sin cerrar",
                     "derivaciones llevan más de 24 horas sin cerrar",
                     "No se ha podido comprobar si hay derivaciones de más de 24 horas sin cerrar. Vuelve a intentarlo.",
                 })
        {
            Assert.Contains(shown, view);
            Assert.Contains(shown, text);
        }
    }
}
