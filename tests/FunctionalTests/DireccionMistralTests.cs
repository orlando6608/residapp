using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Infrastructure.IA;

namespace ResidApp.FunctionalTests;

/// <summary>A qué dirección de Mistral llama la aplicación (ADR 0011): la general solo en un entorno que declara ser de desarrollo; en cualquier otro, la europea.
/// «Production» no se arranca en las pruebas (la CI está en UTC y se detiene antes por la zona horaria): «Staging» sin declarar cuenta como producción.</summary>
public class DireccionMistralTests
{
    private const string General = "https://api.mistral.ai/";
    private const string Europea = "https://api.eu.mistral.ai/";

    [Theory]
    [InlineData("Development", "", null, General)]
    [InlineData("Staging", "Desarrollo", null, General)]
    [InlineData("Staging", "", null, Europea)]
    [InlineData("Staging", "desarrollo", null, Europea)]
    [InlineData("Staging", "Produccion", null, Europea)]
    [InlineData("Staging", " Desarrollo", null, Europea)]
    [InlineData("Staging", "", "false", Europea)]
    [InlineData("Development", "", "true", Europea)]
    [InlineData("Staging", "Desarrollo", "true", Europea)]
    public void LaDireccion_DependeDelEntornoDeclarado_YSoloUeSoloPuedeForzarLaEuropea(string environment, string declared, string? soloUe, string expected)
    {
        using var factory = soloUe is null
            ? FactoryWith(environment, ("Entorno:Tipo", declared))
            : FactoryWith(environment, ("Entorno:Tipo", declared), ("IA:Mistral:SoloUe", soloUe));

        Assert.Equal(new Uri(expected), Address(factory));
    }

    [Fact]
    public void UnaDireccionPuestaEnLaConfiguracion_NoSeUsa()
    {
        using var factory = FactoryWith("Staging", ("Entorno:Tipo", ""),
            ("IA:Mistral:BaseUrl", "https://otro.invalid/"), ("IA:Mistral:BaseUrlUe", "https://otro.invalid/"));

        Assert.Equal(new Uri(Europea), Address(factory));
    }

    [Fact]
    public void UnValorDeSoloUeQueNoEsTrueNiFalse_ImpideArrancar()
    {
        using var factory = FactoryWith("Staging", ("Entorno:Tipo", "Desarrollo"), ("IA:Mistral:SoloUe", "1"));

        Assert.ThrowsAny<Exception>(() => factory.CreateClient());
    }

    [Fact]
    public void UnaRedireccion_NoSeSigue_ParaQueElAudioNoVayaAOtroSitio()
    {
        using var factory = FactoryWith("Staging", ("Entorno:Tipo", ""));

        var handler = factory.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(MistralClient));
        while (handler is DelegatingHandler outer)
        {
            handler = outer.InnerHandler!;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    private static Uri? Address(ResidentsFlowTests.WebAppFactory factory) =>
        factory.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(MistralClient)).BaseAddress;

    private static ResidentsFlowTests.WebAppFactory FactoryWith(string environment, params (string Key, string Value)[] settings) =>
        new EnvironmentFactory(environment, settings);

    private sealed class EnvironmentFactory(string environment, (string Key, string Value)[] settings) : ResidentsFlowTests.WebAppFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(environment);
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(settings.ToDictionary(s => s.Key, s => (string?)s.Value)));
        }
    }
}
