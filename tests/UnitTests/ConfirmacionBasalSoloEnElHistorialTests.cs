namespace ResidApp.UnitTests;

/// <summary>
/// La respuesta «Sigue igual» a la pregunta anual del basal solo se ve en el historial del basal y en la trazabilidad de Dirección Clínica: ni en la ficha, ni en la
/// línea temporal, ni en un PDF, ni en el Portal Familiar (CJ, 2026-12-19 y 2026-12-26; condición 5 de docs/privacidad/pregunta-anual-basal-lectura-dpo.md). Una
/// pantalla o un documento nuevo que la leyera saldría aquí: antes de añadirlo a la lista, hay que decidirlo.
/// </summary>
public class ConfirmacionBasalSoloEnElHistorialTests
{
    private static string[] FilesWith(string text)
    {
        var src = Path.Combine(CenterTimeTests.Raiz(), "src");
        return [.. Directory.EnumerateFiles(src, "*.*", SearchOption.AllDirectories)
            .Where(file => Path.GetExtension(file) is ".cs" or ".cshtml")
            .Where(file => !Path.GetRelativePath(src, file).Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            .Where(file => File.ReadAllText(file).Contains(text, StringComparison.Ordinal))
            .Select(file => Path.GetFileName(file))
            .Order(StringComparer.Ordinal)];
    }

    [Fact]
    public void La_tabla_solo_la_lee_el_repositorio_del_basal() =>
        Assert.Equal(["SqlBaselineRepository.AnnualReview.cs", "SqlBaselineRepository.cs"], FilesWith("basales_confirmaciones"));

    [Fact]
    public void Las_fechas_solo_las_ensena_el_historial_del_basal() =>
        Assert.Equal(["Historial.cshtml"], FilesWith(".Confirmations"));
}
