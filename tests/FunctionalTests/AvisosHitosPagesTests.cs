using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Supervision;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>DIR-11: cada aviso de plazo del Inicio de Enfermería y de Medicina abre la pantalla donde se hace esa tarea.</summary>
public class AvisosHitosPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static readonly Guid EventId = Guid.NewGuid();

    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria", ProcessMilestone.ValoracionEnfermeria, "/Enfermeria/DetalleCambio?eventoId=")]
    [InlineData("ENFERMERIA", "/Enfermeria", ProcessMilestone.RecepcionTransferencia, "/Enfermeria/Seguimiento?eventoId=")]
    [InlineData("ENFERMERIA", "/Enfermeria", ProcessMilestone.InformeDerivacion, "/Enfermeria/Derivar?eventoId=")]
    [InlineData("ENFERMERIA", "/Enfermeria", ProcessMilestone.LlamadaFamilia, "/Enfermeria/Protocolo?eventoId=")]
    [InlineData("MEDICINA", "/Medicina", ProcessMilestone.ValoracionMedica, "/Medicina/Escalado?eventoId=")]
    [InlineData("MEDICINA", "/Medicina", ProcessMilestone.InformeDerivacion, "/Medicina/Derivar?eventoId=")]
    [InlineData("MEDICINA", "/Medicina", ProcessMilestone.LlamadaFamilia, "/Medicina/Protocolo?eventoId=")]
    public async Task CadaAviso_AbreLaPantallaDeSuTarea(string profile, string url, ProcessMilestone milestone, string expected)
    {
        var client = await ClientAsync(profile, [Fact(milestone, profile, DateTime.UtcNow.AddDays(-5))]);

        Assert.Equal(expected + EventId, Assert.Single(WarningLinks(await PageAsync(client, url))));
    }

    [Fact]
    public async Task ElAvisoDeUnaIndicacion_AbreLaBandejaEnEsaIndicacion_AunqueElEventoTengaVarias()
    {
        // El plazo de una indicación empieza al emitirla: con el evento y esa hora se llega a su tarjeta y no a otra del mismo evento.
        var first = DateTime.UtcNow.AddDays(-6);
        var second = DateTime.UtcNow.AddDays(-5);
        var client = await ClientAsync("ENFERMERIA",
            [Fact(ProcessMilestone.LecturaIndicacion, "ENFERMERIA", second), Fact(ProcessMilestone.RealizacionIndicacion, "ENFERMERIA", first)],
            [Indication("Primera indicación", first, MedicalIndicationStatus.Leida), Indication("Segunda indicación", second, MedicalIndicationStatus.PendienteLectura)]);

        var links = WarningLinks(await PageAsync(client, "/Enfermeria"));
        var inbox = await PageAsync(client, "/Enfermeria/Indicaciones");

        Assert.Equal(2, links.Count);
        foreach (var (link, text) in links.Zip(["Primera indicación", "Segunda indicación"]))   // lo que venció antes, primero
        {
            var parts = link.Split('#');
            Assert.Equal("/Enfermeria/Indicaciones", parts[0]);
            var card = inbox.IndexOf($"id=\"{parts[1]}\"", StringComparison.Ordinal);
            Assert.True(card >= 0, $"No hay ninguna tarjeta con id {parts[1]}.");
            Assert.Equal(text, Regex.Match(inbox[card..], "(Primera|Segunda) indicación").Value);
        }
    }

    private static List<string> WarningLinks(string page)
    {
        var section = Regex.Match(page, "<section[^>]*aria-labelledby=\"avisos-hitos-titulo\".*?</section>", RegexOptions.Singleline).Value;
        return Regex.Matches(section, "href=\"([^\"]+)\"").Select(m => m.Groups[1].Value).ToList();
    }

    private static MilestoneFact Fact(ProcessMilestone milestone, string profile, DateTime start) => new(
        milestone, EventId, ResidentId.From(Guid.NewGuid()), "Residente de prueba", UnitId.From(Guid.NewGuid()), "Unidad", false, start, null, false,
        profile == "MEDICINA" ? SystemProfile.Medicina : SystemProfile.Enfermeria);

    private static MedicalIndicationListItem Indication(string text, DateTime issuedAt, MedicalIndicationStatus status) => new(
        EventId, ResidentId.From(Guid.NewGuid()), "Residente de prueba", "Unidad", ResidApp.Domain.Enfermeria.ClinicalEventStatus.ConIndicacionPendiente, null,
        new MedicalIndicationSummary(Guid.NewGuid(), text, null, "Si sube, avisar.", null, false, new DateTimeOffset(issuedAt, TimeSpan.Zero), status, 1, null, null, null));

    private async Task<HttpClient> ClientAsync(
        string profile, IReadOnlyList<MilestoneFact> facts, IReadOnlyList<MedicalIndicationListItem>? indications = null)
    {
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<IChangeInboxDirectory, FakeInbox>();
            var fake = (FakeInbox)(object)proxy;
            fake.Inner = ActivatorUtilities.CreateInstance<SqlChangeInboxDirectory>(provider);
            fake.Facts = facts;
            fake.Indications = indications ?? [];
            return proxy;
        })));
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private static async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

    /// <summary>La lectura real, salvo los hitos y las indicaciones, que se inventan. Es público porque DispatchProxy hereda de él.</summary>
    public class FakeInbox : DispatchProxy
    {
        public IChangeInboxDirectory Inner { get; set; } = null!;
        public IReadOnlyList<MilestoneFact> Facts { get; set; } = [];
        public IReadOnlyList<MedicalIndicationListItem> Indications { get; set; } = [];

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name switch
        {
            nameof(IMilestoneFactDirectory.ListMilestoneFactsAsync) => Task.FromResult(Facts),
            nameof(IChangeInboxDirectory.ListIndicationsAsync) => Task.FromResult(Indications),
            _ => targetMethod.Invoke(Inner, args),
        };
    }
}
