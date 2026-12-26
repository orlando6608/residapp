using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>El aviso general de los fallos de lectura: una acción que vuelve a otra pantalla porque algo ha fallado lo dice allí; sin fallo, sin acceso o con un aviso propio, no.</summary>
public class AvisoSinCargarPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private const string Opening = UnreadRedirectNoticeFilter.OpeningMessage;
    private const string Sending = UnreadRedirectNoticeFilter.SendingMessage;

    [Fact]
    public async Task UnaVueltaPorUnaLecturaQueFalla_LoDiceEnLaPantallaDeDestino_YSoloUnaVez()
    {
        var url = $"/Administracion/NombreUnidad?unidadId={Guid.NewGuid()}";
        var (subject, _) = await SesionTests.SeedAccountAsync("ADMINISTRACION");

        // La unidad no existe y todo se lee: se vuelve sin avisar.
        var working = await ClientAsync(factory, subject);
        var (quietTarget, quiet) = await FollowAsync(working, await working.GetAsync(url));
        Assert.StartsWith("/Administracion/Estructura", quietTarget);
        Assert.DoesNotContain(Opening, quiet);

        var failing = await ClientAsync(Failing(services =>
            ResidentsFlowTests.FailMethod<ICenterStructureDirectory>(services, nameof(ICenterStructureDirectory.ListUnitsAsync))), subject);
        var (target, page) = await FollowAsync(failing, await failing.GetAsync(url));
        Assert.StartsWith("/Administracion/Estructura", target);
        Assert.Contains(Opening, page);
        Assert.DoesNotContain(Opening, await ReadAsync(failing, "/Administracion"));

        var posted = await PostAsync(failing, "/Administracion/NombreUnidad", "/Administracion/NuevaUnidad",
            new() { ["Form.UnidadId"] = Guid.NewGuid().ToString(), ["Form.Nombre"] = "Unidad inventada" });
        var (_, sent) = await FollowAsync(failing, posted);
        Assert.Contains(Sending, sent);
        Assert.DoesNotContain(Opening, sent);
    }

    [Fact]
    public async Task SiLaVueltaYaLlevaSuAviso_NoSeAnadeElGeneral()
    {
        var (subject, _) = await SesionTests.SeedAccountAsync("ADMINISTRACION");
        var failing = await ClientAsync(Failing(services =>
            ResidentsFlowTests.FailMethod<ICenterStructureRepository>(services, nameof(ICenterStructureRepository.ChangeUnitStatusAsync))), subject);

        var posted = await PostAsync(failing, $"/Administracion/EstadoUnidad?unidadId={Guid.NewGuid()}&activa=false", "/Administracion/NuevaUnidad", []);
        var (_, page) = await FollowAsync(failing, posted);

        Assert.Contains("No se ha podido completar la operación.", page);
        Assert.DoesNotContain(Sending, page);
    }

    [Theory]
    [InlineData("Alergias")]
    [InlineData("Enfermedades")]
    [InlineData("Medicacion")]
    public async Task LaFichaDeAntecedentes_SiNoPuedeLeerAlResidente_LoDiceEnElInicio(string section)
    {
        var url = $"/FichaAntecedentes/{section}?residenteId={Guid.NewGuid()}";
        var (subject, _) = await SesionTests.SeedAccountAsync("ENFERMERIA");

        var working = await ClientAsync(factory, subject);
        var (_, quiet) = await FollowAsync(working, await working.GetAsync(url));
        Assert.DoesNotContain(Opening, quiet);

        var failing = await ClientAsync(Failing(services =>
            services.AddScoped(_ => System.Reflection.DispatchProxy.Create<IEnfermeriaResidentDirectory, ClinicoFalloDeLecturaPagesTests.FailingPort>())), subject);
        var (_, page) = await FollowAsync(failing, await failing.GetAsync(url));
        Assert.Contains(Opening, page);

        var posted = await PostAsync(failing, $"/FichaAntecedentes/{section}", "/Cuenta", new() { ["Form.ResidenteId"] = Guid.NewGuid().ToString() });
        var (_, sent) = await FollowAsync(failing, posted);
        Assert.Contains(Sending, sent);
    }

    /// <summary>Todas las pantallas que buscan al residente antes de abrirse; en la línea temporal, también al pasar a otro tramo.</summary>
    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria/LineaTemporal?")]
    [InlineData("ENFERMERIA", "/Enfermeria/LineaTemporal?semana=2026-01-05&")]
    [InlineData("ENFERMERIA", "/Enfermeria/LineaTemporal?todo=true&")]
    [InlineData("ENFERMERIA", "/Enfermeria/Residente?")]
    [InlineData("ENFERMERIA", "/Enfermeria/Historial?")]
    [InlineData("ENFERMERIA", "/Enfermeria/VersionBasal?version=1&")]
    [InlineData("ENFERMERIA", "/Enfermeria/RegistrarEvento?")]
    [InlineData("ENFERMERIA", "/Enfermeria/Trasladar?")]
    [InlineData("MEDICINA", "/Medicina/LineaTemporal?")]
    [InlineData("MEDICINA", "/Medicina/LineaTemporal?semana=2026-01-05&")]
    [InlineData("MEDICINA", "/Medicina/LineaTemporal?todo=true&")]
    [InlineData("MEDICINA", "/Medicina/Residente?")]
    [InlineData("MEDICINA", "/Medicina/Historial?")]
    [InlineData("MEDICINA", "/Medicina/VersionBasal?version=1&")]
    [InlineData("MEDICINA", "/Medicina/RegistrarEvento?")]
    public async Task UnaPantallaDelResidente_SiNoPuedeLeerlo_LoDiceEnLaLista(string profile, string path)
    {
        var url = $"{path}residenteId={Guid.NewGuid()}";
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);

        // Todo se lee y el residente no es de su ámbito: se vuelve sin explicarlo.
        var working = await ClientAsync(factory, subject);
        var (quietTarget, quiet) = await FollowAsync(working, await working.GetAsync(url));
        Assert.EndsWith("/Residentes", quietTarget);
        Assert.DoesNotContain(Opening, quiet);

        var failing = await ClientAsync(Failing(services =>
            services.AddScoped(_ => System.Reflection.DispatchProxy.Create<IEnfermeriaResidentDirectory, ClinicoFalloDeLecturaPagesTests.FailingPort>())), subject);
        var (target, page) = await FollowAsync(failing, await failing.GetAsync(url));
        Assert.EndsWith("/Residentes", target);
        Assert.Contains(Opening, page);
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "comun.json")]
    public void ElManualYLaGuiaDicenLosMismosMensajes(params string[] path)
    {
        // La Guía no comprueba los textos que viven en Security: se atan aquí.
        var text = File.ReadAllText(Path.Combine([GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", .. path]));

        Assert.Contains(Opening, text);
        Assert.Contains(Sending, text);
    }

    private WebApplicationFactory<Program> Failing(Action<IServiceCollection> failure) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(failure));

    private static async Task<HttpClient> ClientAsync(WebApplicationFactory<Program> app, string subject)
    {
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private static async Task<string> ReadAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

    private static async Task<(string Target, string Page)> FollowAsync(HttpClient client, HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var target = response.Headers.Location!.OriginalString;
        return (target, await ReadAsync(client, target));
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string tokenPage, Dictionary<string, string> fields)
    {
        var html = await client.GetStringAsync(tokenPage);
        fields["__RequestVerificationToken"] = Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        return await client.PostAsync(path, new FormUrlEncodedContent(fields));
    }
}
