using Microsoft.Extensions.DependencyInjection;

namespace ResidApp.FunctionalTests;

/// <summary>Las copias de la aplicación que arrancan las pruebas desaparecen de la memoria al soltarlas (<see cref="SoltarAlParar"/>). Si falla al actualizar .NET, ninguna otra
/// prueba lo notará, pero una pasada completa volverá a ocupar cerca de 9 GB.</summary>
public class CopiasEnMemoriaTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    [Fact]
    public async Task CopiasSoltadas_DesaparecenDeLaMemoria()
    {
        // No se mira una sola: la última que arranca la guarda ApplicationResultRunner.FailureObserver y, con el equipo saturado, alguna tarda en irse. Sin el arreglo siguen las diez.
        var copies = new List<WeakReference>();
        while (copies.Count < 10 && copies.All(copy => copy.IsAlive))
        {
            copies.Add(await UseAndDisposeAsync());
            GC.Collect();
        }

        Assert.Contains(copies, copy => !copy.IsAlive);
    }

    // En un método aparte, para que ninguna variable de la prueba sujete la copia.
    private async Task<WeakReference> UseAndDisposeAsync()
    {
        var app = factory.WithWebHostBuilder(_ => { });
        // La pantalla de entrada lleva asp-append-version, que es lo que pondría a vigilar los ficheros estáticos; el cliente HTTP pondría en marcha su temporizador.
        (await app.CreateClient().GetAsync("/Acceso/Entrar")).EnsureSuccessStatusCode();
        app.Services.GetRequiredService<IHttpClientFactory>().CreateClient();
        var copy = new WeakReference(app.Services);
        factory.DisposeCopies();
        return copy;
    }
}
