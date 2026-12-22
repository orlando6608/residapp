using System.Text.RegularExpressions;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Cierre al suspender por un ingreso hospitalario (script 0142; CJ, 2026-12-19; Orlando, 2026-12-20 y 2026-12-22): el Manual y la Guía de Administración
/// decían que los demás episodios abiertos «no lo impiden», sin contar que la suspensión los cierra, y nada explicaba el aviso del Inicio. Si un documento
/// vuelve a la frase antigua o deja de contarlo, contradice a la app.
/// </summary>
public class CierreAlSuspenderDocumentacionTests
{
    /// <summary>El texto con los espacios y saltos de línea seguidos reducidos a uno: el Manual parte las frases en varias líneas.</summary>
    private static string Read(params string[] parts) =>
        Regex.Replace(File.ReadAllText(Path.Combine([GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", .. parts])), @"\s+", " ");

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "administracion.json")]
    public void ElManualYLaGuiaDeAdministracion_CuentanQueLaSuspensionCierraLosEpisodios_YPidenLaCasilla(params string[] parts)
    {
        var text = Read(parts);

        Assert.Contains("la suspensión los cierra sola", text);
        Assert.Contains("Entiendo que se cerrarán sus episodios abiertos y que no se pueden reabrir.", text);
        Assert.Contains("No se ha podido comprobar cuántos episodios abiertos tiene. Vuelve a intentarlo.", text);
        Assert.DoesNotContain("abiertos no lo impiden.", text);
    }

    [Fact]
    public void ElFlujoDeTrabajo_CuentaQueLaSuspensionCierraLosEpisodios()
    {
        var text = Read("wwwroot", "flujo-de-trabajo.html");

        Assert.Contains("cierra sus episodios abiertos e impide registrar nada", text);
        Assert.Contains("Los demás episodios abiertos los cierra sola la suspensión", text);
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    public void ElManualYLasGuiasClinicas_ExplicanElAvisoDelInicio_YQueNoLeerloNoEsQueNoHaya(params string[] parts)
    {
        var text = Read(parts);

        Assert.Contains("Episodios cerrados al suspender por un ingreso hospitalario", text);
        Assert.Contains("No se ha podido comprobar si al suspender a algún residente se cerraron episodios tuyos. Vuelve a intentarlo.", text);
    }
}
