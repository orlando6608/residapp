using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

public partial class GuiaDerivaTests
{
    /// <summary>
    /// Los avisos generales de zona horaria, tipo de centro, pantallas solo de Residencia y vuelta a otra pantalla viven en Security/, donde la comprobación de los mensajes de las fichas no mira (y las fichas de «Home»
    /// los encuentran en el propio Manual, que está en Views/Home): si uno cambia, el Manual y la Guía tienen que enterarse.
    /// </summary>
    [Fact]
    public void LosAvisosGeneralesDeSecurityEstanEnElManualYEnLaGuia()
    {
        var avisos = new[] { typeof(UnreadCenterData), typeof(UnreadRedirectNoticeFilter), typeof(SoloResidenciaAttribute) }
            .SelectMany(t => t.GetFields(BindingFlags.Public | BindingFlags.Static).Where(f => f.IsLiteral && f.FieldType == typeof(string)))
            .Select(f => (Nombre: $"{f.DeclaringType!.Name}.{f.Name}", Texto: (string)f.GetRawConstantValue()!))
            .ToList();
        Assert.True(avisos.Count >= 7, $"Se esperaban al menos los 7 avisos generales y hay {avisos.Count}: ¿se han movido o renombrado?");

        static string Normal(string texto) => Regex.Replace(WebUtility.HtmlDecode(texto), @"\s+", " ");
        var manual = Normal(File.ReadAllText(Web("Views", "Home", "Manual.cshtml")));
        var guia = Normal(string.Join(" ", Directory.EnumerateFiles(Web("Guia"), "*.json").Select(File.ReadAllText)));

        foreach (var (nombre, texto) in avisos)
        {
            Assert.True(manual.Contains(Normal(texto), StringComparison.Ordinal), $"{nombre} ya no está tal cual en el Manual: «{texto}»");
            Assert.True(guia.Contains(Normal(texto), StringComparison.Ordinal), $"{nombre} ya no está tal cual en ninguna ficha de la Guía: «{texto}»");
        }
    }
}
