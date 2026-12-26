using System.Text.RegularExpressions;

namespace ResidApp.UnitTests;

/// <summary>
/// Las etiquetas «Perfil: …» del Manual ocupan varias líneas si no caben (Orlando, 2026-12-26). Una etiqueta de Bootstrap no se parte sola, y las largas hacían que el Manual
/// se desplazara de lado en el móvil. Lee la vista, no la pantalla: comprueba que ninguna se queda sin la clase que lo evita.
/// </summary>
public class EtiquetasDelManualTests
{
    [Fact]
    public void Las_etiquetas_del_Manual_pueden_ocupar_varias_lineas()
    {
        var manual = File.ReadAllText(Path.Combine(CenterTimeTests.Raiz(), "src", "ResidApp.Web", "Views", "Home", "Manual.cshtml"));
        var labels = Regex.Matches(manual, @"class=""(badge\b[^""]*)""").Select(match => match.Groups[1].Value).ToList();

        Assert.NotEmpty(labels);
        Assert.All(labels, label => Assert.Contains("text-wrap", label));
    }
}
