using System.Net;
using ResidApp.Application.Email;
using ResidApp.Domain.Enfermeria;

namespace ResidApp.FunctionalTests;

/// <summary>El flujo de trabajo ilustrado (wwwroot/flujo-de-trabajo.html) es una página estática que pide sesión, como el Manual, y el
/// pie de página la enlaza junto al Manual y a los documentos de CJ. No va detrás de la clave de CJ.</summary>
public class FlujoDeTrabajoPageTests : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private readonly ResidentsFlowTests.WebAppFactory _factory;

    public FlujoDeTrabajoPageTests(ResidentsFlowTests.WebAppFactory factory) => _factory = factory;

    private async Task<HttpClient> SignedInAsync() => await SesionTests.LoginAsync(_factory, (await SesionTests.SeedAccountAsync()).Subject);

    [Fact]
    public async Task Footer_LinksToTheWorkflowPage()
    {
        var html = await (await SignedInAsync()).GetStringAsync("/Home/Privacy");

        Assert.Contains("href=\"/flujo-de-trabajo.html\">Flujo de trabajo</a>", html);
    }

    [Fact]
    public async Task WorkflowPage_IsServedWithoutTheCjKey_WithBrandAndLinkBackToTheApp()
    {
        var response = await (await SignedInAsync()).GetAsync("/flujo-de-trabajo.html");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<img src=\"/images/logo.svg\"", html);
        Assert.Contains("Plataforma Asistencial Geriátrica", html);
        Assert.Contains("<a href=\"/\">← Volver a ResidApp</a>", html);
    }

    /// <summary>La hora y el margen de los comunicados que cuenta la página son los de partida del código: si cambian, esta prueba avisa.</summary>
    [Fact]
    public async Task WorkflowPage_CuentaElHorarioDePartidaDeCadaServicio()
    {
        var flow = await (await SignedInAsync()).GetStringAsync("/flujo-de-trabajo.html");
        var (home, day) = (FamilyCommunicationScheduleSettings.Default, FamilyCommunicationScheduleSettings.DayCenterDefault);

        Assert.Contains($"las {home.PublicationTime:HH\\:mm} y {home.MarginMinutes} minutos en una Residencia y las " +
            $"{day.PublicationTime:HH\\:mm} y {day.MarginMinutes} minutos en un Centro de Día", flow);
        Assert.Contains($"las {home.PublicationTime:HH\\:mm} con {home.Margin.TotalHours} hora de margen en una Residencia y las " +
            $"{day.PublicationTime:HH\\:mm} con {day.MarginMinutes} minutos en un Centro de Día", flow);
    }

    /// <summary>El Manual cuenta los dos avisos por correo de las citas y cita el asunto real del aviso de cambio (si cambia la plantilla, esta prueba avisa): no vuelve a decir que
    /// la aplicación no manda ningún correo al reprogramar o cancelar.</summary>
    [Fact]
    public async Task Manual_CuentaElAvisoDeCambioDeCita_ConElAsuntoRealDeLaPlantilla()
    {
        var client = await SignedInAsync();
        var html = await client.GetStringAsync("/Home/Manual");
        var flow = await client.GetStringAsync("/flujo-de-trabajo.html");

        Assert.Contains(ChangeNoticeTemplate.Render("es", "https://dev.example.test").Subject, html);
        Assert.Contains(ResidApp.Infrastructure.Correo.CorreoOptions.RemitenteDefecto, html);
        Assert.DoesNotContain("no le manda ningún correo", html);
        Assert.DoesNotContain("Todavía no hay avisos ni recordatorios", flow);
        Assert.DoesNotContain("la aplicación no envía correos", html);
    }
}
