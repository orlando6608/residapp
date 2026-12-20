using ResidApp.Domain.Enfermeria;

namespace ResidApp.FunctionalTests;

/// <summary>
/// El horario con el que nace un Centro de Día (script 0140: 17:30 y 1 hora de margen; CJ, 2026-12-19) lo cuentan igual el Manual y las fichas, y ninguno vuelve a
/// dar los 30 minutos de antes como valor de partida: solo como el de los centros ya creados, que lo conservan. El Flujo de trabajo lo vigila
/// <see cref="FlujoDeTrabajoPageTests"/>.
/// </summary>
public class HorarioCentroDeDiaDocumentacionTests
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

    [Fact]
    public void ElManual_DaElHorarioDePartidaDelCodigo()
    {
        var day = FamilyCommunicationScheduleSettings.DayCenterDefault;
        var manual = Read("Views", "Home", "Manual.cshtml");

        Assert.Contains($"{day.PublicationTime:HH\\:mm} y {day.MarginMinutes} minutos en un Centro de Día, y resumen semanal", manual);
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("wwwroot", "flujo-de-trabajo.html")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    [InlineData("Guia", "plataforma.json")]
    public void NingunDocumento_DaLos30MinutosComoValorDePartidaDeUnCentroDeDia(params string[] parts)
    {
        var text = Read(parts);

        Assert.Equal(60, FamilyCommunicationScheduleSettings.DayCenterDefault.MarginMinutes);
        foreach (var old in new[] { "17:30 y 30 minutos en un Centro de Día", "17:30 con 30 minutos en un Centro de Día", "17:30 y con 30 minutos en un Centro de Día",
                     "las 17:30 con 30 minutos (los que", "Centro de Día: 17:30 y 30 minutos", "<strong>17:30</strong> con <strong>30 minutos</strong>" })
        {
            Assert.DoesNotContain(old, text);
        }
    }
}
