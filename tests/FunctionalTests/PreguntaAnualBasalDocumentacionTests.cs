using System.Text.RegularExpressions;

namespace ResidApp.FunctionalTests;

/// <summary>
/// El Manual y la ficha ENF-32 citan los textos de la pregunta anual del basal tal como salen en la pantalla (CJ, 2026-12-19 y 2026-12-26; script 0145). Si uno
/// cambia y el otro no, la documentación vuelve a contradecir a la app.
/// </summary>
public class PreguntaAnualBasalDocumentacionTests
{
    private static string Read(params string[] parts)
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "ResidApp.Web", "Guia")))
        {
            directory = directory.Parent;
        }

        var root = directory?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
        // El Manual parte las frases en varias líneas.
        return Regex.Replace(File.ReadAllText(Path.Combine([root, "src", .. parts])), @"\s+", " ");
    }

    public static TheoryData<string, string[]> Shown() => new()
    {
        { "basales llevan un año o más sin revisar: ¿siguen igual?", ["ResidApp.Web", "Views", "Shared", "_BasalesPorConfirmar.cshtml"] },
        { "No se ha podido comprobar qué basales cumplen un año y hay que confirmar. Vuelve a intentarlo.", ["ResidApp.Web", "Views", "Shared", "_BasalesPorConfirmar.cshtml"] },
        { "No se ha podido comprobar si a este basal le toca la pregunta anual de si sigue igual. Vuelve a intentarlo.", ["ResidApp.Web", "Views", "Shared", "VersionBasal.cshtml"] },
        { "Ha cambiado: iniciar reevaluación", ["ResidApp.Web", "Views", "Shared", "VersionBasal.cshtml"] },
        { "Anotado: el basal sigue igual. Se volverá a preguntar dentro de un año.", ["ResidApp.Web", "Controllers", "EnfermeriaController.cs"] },
        {
            "No se ha guardado: ya no puedes confirmar el basal de este residente. Puede que se haya dado de baja, que haya cambiado de unidad o que ya no tengas el permiso de reevaluar.",
            ["ResidApp.Web", "Controllers", "EnfermeriaController.cs"]
        },
        {
            "Ya no hace falta contestar: este basal ya se ha confirmado, se ha firmado uno nuevo o se está reevaluando, o el residente acaba de volver de un ingreso.",
            ["ResidApp.Application", "Errors", "ApplicationResult.cs"]
        },
    };

    [Theory]
    [MemberData(nameof(Shown))]
    public void ElManualYLaFicha_CitanLosTextosComoLosDiceLaPantalla(string shown, string[] source)
    {
        Assert.Contains(shown, Read(source));
        Assert.Contains(shown, Read("ResidApp.Web", "Views", "Home", "Manual.cshtml"));
        Assert.Contains(shown, Read("ResidApp.Web", "Guia", "enfermeria.json"));
    }

    [Theory]
    [InlineData("ResidApp.Web", "Views", "Home", "Manual.cshtml")]
    [InlineData("ResidApp.Web", "Guia", "direccion.json")]
    public void ElManualYLaFichaDeDireccion_NombranLaFilaDeLaTrazabilidad(params string[] parts)
    {
        const string row = "Basal confirmado: sigue igual (pregunta anual)";

        Assert.Contains(row, Read("ResidApp.Web", "Models", "TrazabilidadModels.cs"));
        Assert.Contains(row, Read(parts));
    }
}
