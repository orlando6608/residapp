using System.Net;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResidApp.FunctionalTests;

/// <summary>
/// /healthz, la comprobación de salud del health check de App Service (fase 1 de Operación técnica; lectura del DPO, apartado 6): anónima,
/// con un cuerpo fijo, sin cookies y sin pasar por la sesión, que es lo que consultaría la base.
/// </summary>
public class HealthzTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    [Fact]
    public async Task SinSesion_Responde200ConUnCuerpoFijo_YSinCookies()
    {
        var response = await factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }).GetAsync("/healthz");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("ok", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task ConUnaSesionCerrada_NoLaComprueba()
    {
        // Una sesión cerrada se busca en dbo.sesiones en cada petición y, al no valer, se borra la cookie (SessionCookieEvents). En una página pública
        // pasa (control); en /healthz no, porque no llega a la autenticación.
        var (subject, _) = await SesionTests.SeedAccountAsync();
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var cookie = SesionTests.SessionCookie(await SesionTests.PostLoginAsync(client, subject));
        var home = await client.GetStringAsync("/Acceso/Solicitar");
        await client.PostAsync("/Acceso/Salir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SesionTests.ExtractValue(home, "__RequestVerificationToken"),
        }));
        var reused = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        reused.DefaultRequestHeaders.Add("Cookie", cookie);

        var publicPage = await reused.GetAsync("/Home/Privacy");
        var health = await reused.GetAsync("/healthz");

        Assert.Contains(publicPage.Headers.GetValues("Set-Cookie"), value => value.StartsWith("residapp_sesion=;", StringComparison.Ordinal));
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.False(health.Headers.Contains("Set-Cookie"));
    }
}
