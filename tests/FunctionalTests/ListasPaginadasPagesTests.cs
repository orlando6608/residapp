using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Appointments;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>Los comunicados a la familia y «Todas» las solicitudes de cita se pintan de 50 en 50. Las lecturas se sustituyen por unas falsas con
/// 120 filas numeradas.</summary>
public class ListasPaginadasPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private const int Many = 120;

    [Theory]
    [InlineData("ADMINISTRACION", "/Administracion/Comunicados")]
    [InlineData("DIRECCION_CLINICA", "/Direccion/Comunicados")]
    public async Task Comunicados_SePintanDe50En50_ConEnlacesALaAnteriorYLaSiguiente(string profile, string url)
    {
        var client = await ClientAsync(profile, services => services.AddScoped<IFamilyCommunicationDirectory, ManyCommunications>());

        var first = await PageAsync(client, url);
        var last = await PageAsync(client, $"{url}?pagina=3");
        var beyond = await PageAsync(client, $"{url}?pagina=99");
        var notANumber = await PageAsync(client, $"{url}?pagina=abc");

        Assert.Equal(Enumerable.Range(1, 50), Numbers(first));
        Assert.Contains("Página 1 de 3 · del 1 al 50 de 120", first);
        Assert.Contains($"href=\"{url}?pagina=2\" rel=\"next\">Siguiente</a>", first);
        Assert.DoesNotContain("rel=\"prev\"", first);
        Assert.Equal(Enumerable.Range(101, 20), Numbers(last));
        Assert.Contains($"href=\"{url}?pagina=2\" rel=\"prev\">Anterior</a>", last);
        Assert.DoesNotContain("rel=\"next\"", last);
        Assert.Equal(Numbers(last), Numbers(beyond));
        Assert.Equal(Numbers(first), Numbers(notANumber));
        // El resumen por unidad de Dirección cuenta todos los comunicados, no solo los de la página.
        if (profile == "DIRECCION_CLINICA")
        {
            Assert.Contains("<td class=\"text-end\">120</td>", last);
        }
    }

    [Fact]
    public async Task TodasLasSolicitudes_VanDe50En50_LasMasRecientesPrimero_YAbiertasSeVenEnteras()
    {
        var client = await ClientAsync("ADMINISTRACION", services => services.AddScoped(_ =>
        {
            var repository = DispatchProxy.Create<IAppointmentRequestRepository, ManyRequests>();
            return repository;
        }));

        var first = await PageAsync(client, "/Administracion/SolicitudesCitas?todas=true");
        var second = await PageAsync(client, "/Administracion/SolicitudesCitas?todas=true&pagina=2");
        var open = await PageAsync(client, "/Administracion/SolicitudesCitas");

        // La lectura las da de la más antigua (1) a la más reciente (120).
        Assert.Equal(Enumerable.Range(71, 50).Reverse(), Numbers(first));
        Assert.Contains("Las más recientes primero.", first);
        Assert.Contains("href=\"/Administracion/SolicitudesCitas?todas=true&pagina=2\" rel=\"next\">Siguiente</a>", first);
        Assert.Equal(Enumerable.Range(21, 50).Reverse(), Numbers(second));
        Assert.Contains("href=\"/Administracion/SolicitudesCitas?todas=true&pagina=1\" rel=\"prev\">Anterior</a>", second);
        Assert.Equal(Enumerable.Range(1, Many), Numbers(open));
        Assert.DoesNotContain("Páginas de la lista", open);
    }

    private async Task<HttpClient> ClientAsync(string profile, Action<IServiceCollection> replace)
    {
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(replace));
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private static async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

    private static IReadOnlyList<int> Numbers(string page) =>
        [.. Regex.Matches(page, "Persona número (\\d+)<").Select(match => int.Parse(match.Groups[1].Value))];

    private sealed class ManyCommunications : IFamilyCommunicationDirectory
    {
        public Task<IReadOnlyList<AdministrationFamilyCommunication>> ListAsync(
            FamilyCommunicationAccess access, DateTimeOffset since, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<AdministrationFamilyCommunication>>([.. Enumerable.Range(1, Many).Select(n => new AdministrationFamilyCommunication(
                Guid.NewGuid(), Guid.NewGuid(), ResidentId.New(), $"Persona número {n}", "Unidad Sur", FamilyCommunicationType.Ordinaria, "Texto ficticio",
                DateTimeOffset.UtcNow.AddMinutes(-n), null, DateTimeOffset.UtcNow.AddMinutes(-n), [], null))]);
    }

    public class ManyRequests : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod?.Name == nameof(IAppointmentRequestRepository.ListAsync)
                ? Task.FromResult<IReadOnlyList<AdministrationAppointmentRequest>>([.. Enumerable.Range(1, Many).Select(n => new AdministrationAppointmentRequest(
                    Guid.NewGuid(), Guid.NewGuid(), $"Persona número {n}", "Familiar ficticio", "Hija", AppointmentTeam.Medico, AppointmentModality.Presencial,
                    AppointmentRequestReason.Resultados, null, new AppointmentAvailability([], AppointmentDayPart.Indiferente), AppointmentRequestStatus.Cancelada,
                    DateTimeOffset.UtcNow.AddMinutes(n - Many), null, null, null, null, false, null, []))])
                : throw new NotSupportedException(targetMethod?.Name);
    }
}
