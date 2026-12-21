using System.Text.RegularExpressions;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Corregir asistencia» y la segunda casilla de Plataforma (script 0141; Orlando, 2026-12-21). Los textos se leen de las vistas: si uno cambia y la Guía, el Manual o el Flujo no, se queda
/// contando pasos con los que la pantalla no guarda, o citando un aviso que ya no es el que sale.
/// </summary>
public partial class CorregirAsistenciaDocumentacionTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", .. parts]));

    [GeneratedRegex("<label[^>]*>([^<]+)</label>")]
    private static partial Regex Label();

    [GeneratedRegex("data-asistencia-solo-consulta>([^<]+)</div>")]
    private static partial Regex EndedServiceNotice();

    [Fact]
    public void LaCasillaDeQuienPide_EstaTalCualEnLasTresFichasDePlataforma_YEnElManual()
    {
        var label = Label().Match(Read("Views", "Plataforma", "_ConfirmoSolicitante.cshtml")).Groups[1].Value;
        Assert.StartsWith("Confirmo que la petición viene", label);

        var forms = Regex.Count(Read("Views", "Plataforma", "_ServiciosYUnidadesCentro.cshtml"), "name=\"_ConfirmoSolicitante\"");
        var steps = Regex.Count(Read("Guia", "plataforma.json"), $"\"texto\": \"[^\"]*«{Regex.Escape(label)}»");
        Assert.Equal(3, forms);
        Assert.Equal(forms, steps);
        Assert.Contains(label, Read("Views", "Home", "Manual.cshtml"));
    }

    [Fact]
    public void ElManual_CitaEnteroElAvisoDeSoloConsulta()
    {
        var notice = EndedServiceNotice().Match(Read("Views", "Asistencia", "Index.cshtml")).Groups[1].Value;

        Assert.StartsWith("El centro ya no ofrece Centro de Día", notice);
        Assert.Contains(notice, Read("Views", "Home", "Manual.cshtml"));
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("wwwroot", "flujo-de-trabajo.html")]
    [InlineData("Guia", "administracion.json")]
    public void ElManualElFlujoYLaGuiaDeAdministracion_CuentanCorregirAsistencia(params string[] parts) =>
        Assert.Contains("Corregir asistencia", Read(parts));
}
