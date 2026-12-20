using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>
/// El aviso de las derivaciones de más de 24 horas sin cerrar (CJ, 2026-12-19; Orlando, 2026-12-20) con varias a la vez: solo salen las firmadas hace más de
/// 24 horas, la más antigua primero, y el título lo dice en plural. El recorrido con la app entera, con una sola, está en <see cref="ResidentsFlowTests"/>.
/// </summary>
public class DerivacionesSinCerrarPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static readonly DateTimeOffset Now = TimeProvider.System.GetUtcNow();

    private static UrgentProtocolSummary Protocol(string name, ClinicalEventStatus status, DateTimeOffset? signedAt) =>
        new(Guid.NewGuid(), new ResidentId(Guid.NewGuid()), name, "Unidad de prueba", status, Now.AddDays(-4), null, null, ReferralSignedAt: signedAt);

    [Fact]
    public void Overdue_SoloLasFirmadasHaceMasDe24Horas_LaMasAntiguaPrimero()
    {
        var recent = Protocol("Reciente", ClinicalEventStatus.ProtocoloUrgente, Now.AddHours(-5));
        var older = Protocol("Antigua", ClinicalEventStatus.ProtocoloUrgente, Now.AddHours(-49));
        var overdue = Protocol("Vencida", ClinicalEventStatus.ProtocoloUrgente, Now.AddHours(-25));
        var unsigned = Protocol("Sin informe", ClinicalEventStatus.ProtocoloUrgente, null);

        Assert.Equal(new[] { "Antigua", "Vencida" }, DerivacionesSinCerrarModel.Overdue([recent, overdue, unsigned, older], Now).Select(p => p.ResidentDisplayName));
        Assert.Empty(DerivacionesSinCerrarModel.Overdue([recent, unsigned], Now));
        Assert.Empty(DerivacionesSinCerrarModel.Overdue([], Now));
    }

    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria", ClinicalEventStatus.ProtocoloUrgente)]
    [InlineData("MEDICINA", "/Medicina", ClinicalEventStatus.ProtocoloUrgenteMedico)]
    public async Task UnInicio_ConVariasDerivacionesSinCerrar_LasCuentaYLasOrdena_SinLasRecientesNiLasQueNoTienenInforme(string profile, string url, ClinicalEventStatus status)
    {
        UrgentProtocolSummary[] protocols =
        [
            Protocol("Residente Reciente", status, Now.AddHours(-5)),
            Protocol("Residente Vencida", status, Now.AddHours(-25)),
            Protocol("Residente Sin Informe", status, null),
            Protocol("Residente Antigua", status, Now.AddHours(-49)),
        ];
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<SqlChangeInboxDirectory>();
            services.AddScoped(sp =>
            {
                var port = DispatchProxy.Create<IChangeInboxDirectory, FixedProtocolsPort>();
                ((FixedProtocolsPort)(object)port).Configure(sp.GetRequiredService<SqlChangeInboxDirectory>(), protocols);
                return port;
            });
        }));

        var page = await PageAsync(app, profile, url);

        Assert.Contains("2 derivaciones llevan más de 24 horas sin cerrar", page);
        var antigua = page.IndexOf("Residente Antigua</a>", StringComparison.Ordinal);
        var vencida = page.IndexOf("Residente Vencida</a>", StringComparison.Ordinal);
        Assert.True(antigua >= 0 && vencida > antigua, "La más antigua tiene que salir primero.");
        var warning = page[page.IndexOf("avisos-derivacion-titulo", StringComparison.Ordinal)..page.IndexOf("</section>", antigua, StringComparison.Ordinal)];
        Assert.DoesNotContain("Residente Reciente", warning);
        Assert.DoesNotContain("Residente Sin Informe", warning);
    }

    private static async Task<string> PageAsync(WebApplicationFactory<Program> app, string profile, string url)
    {
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return WebUtility.HtmlDecode(await client.GetStringAsync(url));
    }

    /// <summary>La lectura real de la bandeja, salvo la de protocolos urgentes, que devuelve siempre los mismos. Es público porque DispatchProxy hereda de él.</summary>
    public class FixedProtocolsPort : DispatchProxy
    {
        private IChangeInboxDirectory _real = null!;
        private IReadOnlyList<UrgentProtocolSummary> _protocols = [];

        public void Configure(IChangeInboxDirectory real, IReadOnlyList<UrgentProtocolSummary> protocols) => (_real, _protocols) = (real, protocols);

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            targetMethod!.Name == nameof(IChangeInboxDirectory.ListUrgentProtocolsAsync)
                ? Task.FromResult(_protocols)
                : targetMethod.Invoke(_real, args);
    }
}
