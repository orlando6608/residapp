using System.Net;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>El estado de una comunicación a la familia dice lo mismo en el detalle del evento cerrado y en «Comunicaciones». Quien la prepara la aprueba al
/// guardarla (CJ, 2026-10-07), así que nunca sale como pendiente de aprobación.</summary>
public class EstadoComunicacionFamiliarTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc + "Z", System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("ENFERMERIA", "Enfermeria", "DetalleCambio", ClinicalEventOrigin.EventoEnfermeria)]
    [InlineData("MEDICINA", "Medicina", "Escalado", ClinicalEventOrigin.EventoMedicina)]
    public async Task ElDetalleYComunicaciones_DicenElMismoEstado(string profile, string area, string detailAction, ClinicalEventOrigin origin)
    {
        PreparedFamilyCommunication communication = null!;
        var (eventId, residentId) = (Guid.NewGuid(), ResidentId.From(Guid.NewGuid()));
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(provider => LineaTemporalSemanaTests.Fake<IChangeInboxDirectory>(
                ActivatorUtilities.CreateInstance<SqlChangeInboxDirectory>(provider),
                (nameof(IChangeInboxDirectory.FindAsync), () => Task.FromResult<PendingChangeDetail?>(new PendingChangeDetail(
                    eventId, origin, residentId, "Residente Estado", UnitId.From(Guid.NewGuid()), "Unidad Jardín", DailyChangeClassification.Ordinario, [], null,
                    "Tos.", null, origin == ClinicalEventOrigin.EventoMedicina ? SystemProfile.Medicina : SystemProfile.Enfermeria, null, null, At("2026-12-10T10:00"),
                    ClinicalEventStatus.Cerrado, 3, true, At("2026-12-10T10:05"), null, [],
                    new ClinicalEventClosure(true, At("2026-12-10T10:30"), FamilyCommunicationDecision.Preparar, communication),
                    null, null, new MedicalDetail(null, null, null, [], null), null, null))),
                (nameof(IChangeInboxDirectory.ListPendingFamilyCommunicationsAsync), () => Task.FromResult<IReadOnlyList<PendingFamilyCommunicationSummary>>(
                    [new(Guid.NewGuid(), eventId, residentId, "Residente Estado", "Unidad Jardín", communication, 0)]))))));
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);

        // Las horas salen en la del centro (Madrid): una sin publicar, una publicada a su hora y otra publicada antes, aunque su hora no haya llegado.
        foreach (var (scheduled, early, expected) in new[]
        {
            ("2099-12-10T18:00", (string?)null, "Se publica el 10/12/2099 19:00"),
            ("2026-12-10T18:00", null, "Publicada el 10/12/2026 19:00"),
            ("2099-12-10T18:00", "2026-12-10T11:15", "Publicada antes de su hora, el 10/12/2026 12:15"),
        })
        {
            communication = new(FamilyCommunicationType.Ordinaria, "Ha tenido algo de tos.", At("2026-12-10T10:30"), At(scheduled), early is null ? null : At(early));
            var detail = WebUtility.HtmlDecode(await client.GetStringAsync($"/{area}/{detailAction}?eventoId={eventId}"));
            var list = WebUtility.HtmlDecode(await client.GetStringAsync($"/{area}/Comunicaciones"));

            Assert.Contains($"{expected} · firmada como «Equipo asistencial del centro»", detail);
            Assert.Contains("Ha tenido algo de tos.", detail);
            Assert.DoesNotContain("Pendiente de aprobación", detail);
            Assert.Contains($"text-bg-{(expected.StartsWith("Se publica", StringComparison.Ordinal) ? "info" : "success")}\">{expected}</span>", list);
        }
    }
}
