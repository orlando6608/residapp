using System.Globalization;
using System.Text.RegularExpressions;
using ResidApp.Domain.Families;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Un ingreso hospitalario ya no corta la lectura de la familia: lee lo publicado 30 días, sin citas (CJ, 2026-12-19 y 2026-12-26; Orlando, 2026-12-26). El Manual, el
/// Flujo, la Guía y la página de Privacidad decían lo contrario. Aquí se mira que lo cuenten como lo hace la aplicación: si cambia el plazo o la frase del portal,
/// hay que cambiarlos a la vez.
/// </summary>
public class IngresoFamiliaDocumentacionTests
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

    private static string Read(string path) => Regex.Replace(File.ReadAllText(Path.Combine(Raiz(), path)), @"\s+", " ");

    [Theory]
    [InlineData("src/ResidApp.Web/Views/Home/Manual.cshtml", "Durante los primeros {0} días desde que se registra el ingreso, la familia sigue leyendo en el Portal Familiar")]
    [InlineData("src/ResidApp.Web/Views/Home/Manual.cshtml", "residentes suspendidos por un ingreso desde hace {0} días o más")]
    [InlineData("src/ResidApp.Web/Views/Home/Privacy.cshtml", "sigue leyendo las novedades publicadas durante {0} días desde que el centro anota el ingreso")]
    [InlineData("src/ResidApp.Web/wwwroot/flujo-de-trabajo.html", "Durante los primeros {0} días desde que se registra el ingreso, la familia sigue leyendo")]
    [InlineData("src/ResidApp.Web/Guia/administracion.json", "Durante {0} días desde que registras el ingreso sigue leyendo en el Portal Familiar")]
    [InlineData("src/ResidApp.Web/Guia/administracion.json", "residentes suspendidos por un ingreso desde hace {0} días o más")]
    [InlineData("src/ResidApp.Web/Guia/enfermeria.json", "La familia puede leerlo durante los primeros {0} días del ingreso")]
    [InlineData("src/ResidApp.Web/Guia/medicina.json", "La familia puede leerlo durante los primeros {0} días del ingreso")]
    [InlineData("src/ResidApp.Web/Guia/glosario.json", "La familia solo puede leer las novedades publicadas, durante {0} días")]
    [InlineData("docs/pendientes-cj/pruebas-6-comunicados-portal-flujo.html", "suspendido por un ingreso desde hace {0} días o más")]
    public void LaDocumentacion_DiceElPlazoQueUsaLaAplicacion(string path, string sentence) =>
        Assert.Contains(string.Format(CultureInfo.InvariantCulture, sentence, FamilyPortalVisibility.SuspensionReadDays), Read(path));

    [Fact]
    public void NingunDocumento_DiceYaQueElIngresoCortaLaLectura()
    {
        var root = Raiz();
        var files = Directory.EnumerateFiles(Path.Combine(root, "src", "ResidApp.Web", "Guia"), "*.json")
            .Concat(Directory.EnumerateFiles(Path.Combine(root, "docs", "pendientes-cj"), "*.html"))
            .Append(Path.Combine(root, "src", "ResidApp.Web", "Views", "Home", "Manual.cshtml"))
            .Append(Path.Combine(root, "src", "ResidApp.Web", "wwwroot", "flujo-de-trabajo.html"))
            .ToList();

        Assert.True(files.Count > 20, $"Solo se han encontrado {files.Count} documentos.");
        foreach (var file in files)
        {
            Assert.DoesNotMatch("no entra al Portal Familiar|no l(o|os) ve(n)? mientras dur(a|e) la suspensión|no los ve hasta que se reanuda", Read(file));
        }
    }

    [Fact]
    public void ElManualYLaGuia_CitanLaFraseDelPortal_YLaGuiaDeLaFamiliaTampocoDaElMotivo()
    {
        const string sentence = "En este momento no puedes ver ni pedir citas en el portal, ni te llegan avisos por correo sobre ellas. Si tenías alguna cita o necesitas algo, llama por teléfono al centro.";
        var family = Read("src/ResidApp.Web/Guia/familia.json");

        Assert.Contains(sentence, Read("src/ResidApp.Web/Views/PortalFamiliar/Residente.cshtml"));
        Assert.Contains(sentence, Read("src/ResidApp.Web/Views/Home/Manual.cshtml"));
        Assert.Contains(sentence, family);

        // El motivo es un dato de salud y el portal no lo dice: la guía que lee la familia no lo da a entender.
        Assert.DoesNotContain("ingreso", family, StringComparison.OrdinalIgnoreCase);
    }
}
