using Microsoft.AspNetCore.Mvc.Testing;

namespace ResidApp.FunctionalTests;

/// <summary>El service worker guarda /Home/Offline al instalarse, con las cookies de quien esté entonces en la app, y después la ve cualquiera que use el
/// dispositivo sin red (directrices-pwa-movil.md, §3). La página no puede depender de la sesión ni mostrar identidad, perfil ni centro.</summary>
public class PaginaSinConexionTests : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private readonly ResidentsFlowTests.WebAppFactory _factory;

    public PaginaSinConexionTests(ResidentsFlowTests.WebAppFactory factory) => _factory = factory;

    [Fact]
    public async Task Offline_ConSesionAbierta_NoMuestraIdentidadNiEnlacesDePanel()
    {
        var (subject, _) = await SesionTests.SeedAccountAsync();
        var client = await SesionTests.LoginAsync(_factory, subject);

        var html = await client.GetStringAsync("/Home/Offline");

        Assert.Contains("Sin conexión", html);
        Assert.DoesNotContain(subject, html);
        Assert.DoesNotContain("Sesión de", html);
        Assert.DoesNotContain("Mi panel", html);
        Assert.DoesNotContain("Entrar con otra cuenta", html);
    }

    // Si la red se corta cuando el servidor ya ha recibido el envío, el dato queda guardado y esta página sale igual al volver atrás.
    [Fact]
    public async Task Offline_NoAseguraQueLoEnviadoNoSeHayaGuardadoNiQueNoSeHayaPerdidoNada()
    {
        var html = await _factory.CreateClient().GetStringAsync("/Home/Offline");

        Assert.Contains("la aplicación no puede saber desde aquí si ha llegado a guardarse", html);
        Assert.Contains("comprueba si lo último que registraste está guardado antes de volver a escribirlo", html);
        Assert.DoesNotContain("ningún dato se ha enviado", html);
        Assert.DoesNotContain("no se ha perdido nada", html);
    }
}
