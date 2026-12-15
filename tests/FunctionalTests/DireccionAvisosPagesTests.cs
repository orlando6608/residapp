using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>«Requiere atención» del Inicio de Dirección Clínica. Las cifras contra la base y su coincidencia con las listas se prueban en
/// la integración; aquí, la pantalla: textos, orden, enlaces, nada pendiente y fallo de lectura.</summary>
public class DireccionAvisosPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    [Fact]
    public async Task SinEpisodios_DiceQueNoHayNadaPendiente()
    {
        var page = await StartPageAsync(factory);

        Assert.Contains("Requiere atención", page);
        Assert.Contains("No hay nada pendiente.", page);
        Assert.DoesNotContain("href=\"/Direccion/Pendientes?tipo=", page);
    }

    [Fact]
    public async Task ConPendientes_EnseñaLosCuatroAvisosEnSuOrden_CadaUnoConSuListaFiltrada()
    {
        var page = await StartPageAsync(With(inner => new FakeEpisodes(inner, unit =>
        [
            Urgent(unit),
            Priority(unit), Priority(unit),
            Overdue(unit), Overdue(unit), Overdue(unit),
            NotDone(unit), NotDone(unit), NotDone(unit), NotDone(unit),
            Episode(unit, ClinicalEventStatus.Pendiente),
        ])));

        string[] expected =
        [
            "href=\"/Direccion/Pendientes?tipo=ProtocoloUrgente\">1 episodio con protocolo urgente activo<",
            "href=\"/Direccion/Pendientes?tipo=PrioritarioSinValorar\">2 episodios prioritarios sin valorar<",
            "href=\"/Direccion/Pendientes?tipo=SeguimientoVencido\">3 episodios con el seguimiento pendiente (pasada su fecha prevista)<",
            "href=\"/Direccion/Pendientes?tipo=IndicacionConIncidencia\">4 episodios con alguna indicación no realizada<",
        ];
        var positions = expected.Select(text => page.IndexOf(text, StringComparison.Ordinal)).ToList();
        Assert.All(positions, position => Assert.True(position >= 0));
        Assert.Equal(positions.Order(), positions);
        Assert.DoesNotContain("No hay nada pendiente.", page);
    }

    [Theory]
    [InlineData("ProtocoloUrgente")]
    [InlineData("PrioritarioSinValorar")]
    [InlineData("SeguimientoVencido")]
    [InlineData("IndicacionConIncidencia")]
    public async Task ConUnSoloTipoDePendiente_SoloSaleSuLinea(string type)
    {
        var page = await StartPageAsync(With(inner => new FakeEpisodes(inner, unit =>
        [
            type switch
            {
                "ProtocoloUrgente" => Urgent(unit),
                "PrioritarioSinValorar" => Priority(unit),
                "SeguimientoVencido" => Overdue(unit),
                _ => NotDone(unit),
            },
        ])));

        var link = Assert.Single(Regex.Matches(page, "href=\"/Direccion/Pendientes\\?tipo=([A-Za-z]+)\""));
        Assert.Equal(type, link.Groups[1].Value);
        Assert.DoesNotContain("No hay nada pendiente.", page);
    }

    [Fact]
    public async Task ElFiltroNuevo_EstaEnLaListaDePendientes()
    {
        var client = await ClientAsync(factory);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Pendientes?tipo=PrioritarioSinValorar"));

        Assert.Contains("<option value=\"PrioritarioSinValorar\"", page);
        Assert.Contains(">Prioritario sin valorar</option>", page);
    }

    [Fact]
    public async Task SiFallaLaLectura_NoDiceQueNoHayNadaPendiente_NiPintaCeros_NiQueNoHayUnidades()
    {
        var page = await StartPageAsync(With(inner => new FakeEpisodes(inner, _ => throw new InvalidOperationException("Fallo de prueba."))));

        Assert.Contains("Ahora mismo no se pueden mostrar las cifras de lo que requiere atención.", page);
        Assert.DoesNotContain("No hay nada pendiente.", page);
        Assert.Contains("Ahora mismo no se puede mostrar la cifra.", page);
        Assert.Contains("Ahora mismo no se pueden mostrar las cifras por unidad.", page);
        Assert.DoesNotContain("class=\"cifra\"", page);
        Assert.DoesNotContain("Tu ámbito de supervisión no tiene unidades.", page);
    }

    [Fact]
    public async Task SiFallaLaLectura_LaListaDePendientesNoDiceQueNoHayEpisodios()
    {
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, _ => throw new InvalidOperationException("Fallo de prueba."))));

        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Pendientes"));

        Assert.Contains("Ahora mismo no se puede mostrar la lista de pendientes.", list);
        Assert.DoesNotContain("No hay episodios abiertos.", list);
    }

    [Theory]
    [InlineData("/Direccion/Derivaciones")]
    [InlineData("/Direccion/Derivaciones?cerradas=true")]
    public async Task SiFallaLaLectura_DerivacionesNoDiceQueNoHayNinguna(string url)
    {
        // La lectura inventada de esta clase no sabe leer derivaciones: aquí falla siempre.
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, _ => [])));

        var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));

        Assert.Contains("Ahora mismo no se pueden mostrar las derivaciones.", page);
        Assert.DoesNotContain("No hay derivaciones", page);
    }

    [Fact]
    public async Task ConUnPeriodoImposible_DerivacionesSoloExplicaElPeriodo()
    {
        var client = await ClientAsync(factory);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Derivaciones?cerradas=true&desde=2026-10-05&hasta=2026-10-01"));

        Assert.Contains("La fecha «desde» no puede ser posterior a la fecha «hasta».", page);
        Assert.DoesNotContain("No hay derivaciones", page);
        Assert.DoesNotContain("Ahora mismo no se pueden mostrar las derivaciones.", page);
    }

    [Theory]
    // Las tarjetas dependen del permiso, no de que se hayan podido leer los episodios.
    [InlineData(true)]
    [InlineData(false)]
    public async Task SiFallaLaLecturaDeLosEpisodios_LasTarjetasDeIndicadoresYCalidadSiguenSegunElPermiso(bool withPermission)
    {
        var app = With(inner => new FakeEpisodes(inner, _ => throw new InvalidOperationException("Fallo de prueba.")));
        var (subject, accountId) = await SesionTests.SeedAccountAsync("DIRECCION_CLINICA");
        if (withPermission)
        {
            using var connection = await new SqlConnectionFactory(ResidentsFlowTests.WebAppFactory.TestConnectionString).OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, 'QUALITY_REVIEW', SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE cuenta_id = @accountId
                """, new { accountId });
        }

        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        var start = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion"));

        Assert.Contains("Ahora mismo no se pueden mostrar las cifras de lo que requiere atención.", start);
        Assert.Equal(withPermission, start.Contains("href=\"/Direccion/Indicadores\"", StringComparison.Ordinal));
        Assert.Equal(withPermission, start.Contains("href=\"/Direccion/Calidad\"", StringComparison.Ordinal));
    }

    [Theory]
    // Hoy con la hora ya pasada: pendiente en la lista y en el detalle. Hoy sin hora: todavía no.
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ElSeguimientoDeHoy_SeMarcaEnLaListaYEnElDetalle_SoloSiSuHoraYaPaso(bool withTime, bool marked)
    {
        SupervisionEpisode? seeded = null;
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, unit =>
        [
            seeded ??= Episode(unit, ClinicalEventStatus.EnSeguimiento) with
            {
                HasFollowUp = true, FollowUpDue = CenterTime.Today, FollowUpDueTime = withTime ? TimeOnly.MinValue : null,
            },
        ])));

        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Pendientes"));
        var detail = WebUtility.HtmlDecode(await client.GetStringAsync($"/Direccion/Episodio?eventoId={seeded!.EventId}"));

        // La marca sale dos veces en la lista: en la tarjeta del móvil y en la tabla.
        Assert.Equal(marked ? 2 : 0, Regex.Matches(list, "<span class=\"badge text-bg-warning\">Seguimiento pendiente</span>").Count);
        Assert.Equal(marked, detail.Contains("<span class=\"badge text-bg-warning\">Pendiente</span>", StringComparison.Ordinal));
        Assert.Equal(withTime, detail.Contains(" a las 00:00", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ElResidenteSuspendido_CuentaIgual_YSaleMarcadoEnLaListaYEnElDetalle(bool suspended)
    {
        SupervisionEpisode? seeded = null;
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, unit =>
            [seeded ??= Priority(unit) with { ResidentSuspended = suspended }])));

        var start = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion"));
        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Pendientes"));
        var detail = WebUtility.HtmlDecode(await client.GetStringAsync($"/Direccion/Episodio?eventoId={seeded!.EventId}"));

        const string Mark = "<span class=\"badge text-bg-warning\">Residente suspendido</span>";
        Assert.Contains("1 episodio prioritario sin valorar", start);
        Assert.Equal(suspended ? 2 : 0, Regex.Matches(list, Mark).Count);
        Assert.Equal(suspended ? 1 : 0, Regex.Matches(detail, Mark).Count);
    }

    [Theory]
    // La base de datos rechaza el cierre mientras dure la suspensión: el formulario no se ofrece y la pantalla lo explica.
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConElResidenteSuspendido_ElDetalleNoOfreceElCierreExcepcional_YExplicaPorQue(bool suspended)
    {
        SupervisionEpisode? seeded = null;
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, unit =>
            [seeded ??= Episode(unit, ClinicalEventStatus.EnSeguimiento) with { IndicationsPending = 1, ResidentSuspended = suspended }])));

        await client.GetStringAsync("/Direccion/Pendientes");
        var detail = WebUtility.HtmlDecode(await client.GetStringAsync($"/Direccion/Episodio?eventoId={seeded!.EventId}"));

        Assert.Equal(!suspended, detail.Contains("name=\"Form.Motivo\"", StringComparison.Ordinal));
        Assert.Equal(suspended, detail.Contains("este episodio no se puede cerrar mientras dure la suspensión", StringComparison.Ordinal));
    }

    [Theory]
    // Solo se marca: la baja no cambia lo que Dirección puede hacer con el episodio.
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConElResidenteDeBaja_LaListaYElDetalleLoMarcan(bool discharged)
    {
        SupervisionEpisode? seeded = null;
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, unit =>
            [seeded ??= Episode(unit, ClinicalEventStatus.EnSeguimiento) with { IndicationsPending = 1, ResidentDischarged = discharged }])));

        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Pendientes"));
        var detail = WebUtility.HtmlDecode(await client.GetStringAsync($"/Direccion/Episodio?eventoId={seeded!.EventId}"));

        // La lista pinta cada episodio dos veces: como tarjeta en pantallas estrechas y como fila en las anchas.
        Assert.Equal(discharged ? 2 : 0, Regex.Count(list, "Residente de baja</span>"));
        Assert.Equal(discharged ? 1 : 0, Regex.Count(detail, "Residente de baja</span>"));
        Assert.Contains("name=\"Form.Motivo\"", detail);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task Derivaciones_MarcanAlResidenteSuspendidoODeBaja_SoloEnLosEpisodiosAbiertos(bool suspended, bool discharged)
    {
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, _ => [], unit =>
        [
            Referral(unit, "Residente Abierto") with { ResidentSuspended = suspended, ResidentDischarged = discharged },
            Referral(unit, "Residente Cerrado") with { ResidentSuspended = suspended, ResidentDischarged = discharged, ClosedAt = DateTimeOffset.UtcNow },
        ])));

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Derivaciones?cerradas=true"));

        Assert.Contains("Residente Cerrado", page);
        // Dos veces por derivación (la tarjeta del móvil y la fila de la tabla), y ninguna por la del episodio cerrado.
        Assert.Equal(suspended ? 2 : 0, Regex.Count(page, "<span class=\"badge text-bg-warning\">Residente suspendido</span>"));
        Assert.Equal(discharged ? 2 : 0, Regex.Count(page, "<span class=\"badge text-bg-warning\">Residente de baja</span>"));
    }

    [Theory]
    // El residente se suspende con el detalle ya abierto: se decía «no tiene indicaciones médicas abiertas…», que no era el motivo.
    [InlineData("RESIDENT_SUSPENDED", "El residente está suspendido por un ingreso hospitalario")]
    [InlineData("CLINICAL_EVENT_REVISION_CONFLICT", "Este episodio no tiene indicaciones médicas abiertas")]
    public async Task SiElCierreExcepcionalSeRechaza_LaPantallaDiceElMotivoDeVerdad(string code, string expected)
    {
        SupervisionEpisode? seeded = null;
        var client = await ClientAsync(With(inner => new FakeEpisodes(inner, unit =>
            [seeded ??= Episode(unit, ClinicalEventStatus.EnSeguimiento) with { IndicationsPending = 1 }], closingError: code)));
        await client.GetStringAsync("/Direccion/Pendientes");
        var detail = await client.GetStringAsync($"/Direccion/Episodio?eventoId={seeded!.EventId}");

        var response = await client.PostAsync("/Direccion/CerrarEpisodio", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = SesionTests.ExtractValue(detail, "__RequestVerificationToken"),
            ["Form.EventoId"] = seeded.EventId.ToString(), ["Form.Motivo"] = "Nadie va a cumplirla.", ["Form.Confirmo"] = "true",
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var landed = WebUtility.HtmlDecode(await client.GetStringAsync(response.Headers.Location));

        Assert.Contains(expected, landed);
        Assert.Equal(code == "CLINICAL_EVENT_REVISION_CONFLICT", landed.Contains("Este episodio no tiene indicaciones médicas abiertas", StringComparison.Ordinal));
    }

    [Fact]
    public async Task LasBarrasDeIndicadores_SeDibujanSinEstilosEnLinea()
    {
        var (subject, accountId) = await SesionTests.SeedAccountAsync("DIRECCION_CLINICA");
        using (var connection = await new SqlConnectionFactory(ResidentsFlowTests.WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, 'QUALITY_REVIEW', SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE cuenta_id = @accountId
                """, new { accountId });
        }

        var client = await SesionTests.LoginAsync(factory, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);

        var page = WebUtility.HtmlDecode(await client.GetStringAsync("/Direccion/Indicadores"));
        var main = Regex.Match(page, "<main.*?</main>", RegexOptions.Singleline).Value;

        Assert.Contains("<rect class=\"barra-proporcion-valor\" width=\"0%\"", main);
        // Solo el de las barras: el resumen de errores de ASP.NET trae su propio style="display:none".
        Assert.DoesNotContain("style=\"width", main);
    }

    private WebApplicationFactory<Program> With(Func<ISupervisionDirectory, ISupervisionDirectory> wrap) =>
        factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped(provider =>
            wrap(new SqlSupervisionDirectory(provider.GetRequiredService<SqlConnectionFactory>())))));

    private static async Task<HttpClient> ClientAsync(WebApplicationFactory<Program> app)
    {
        var (subject, _) = await SesionTests.SeedAccountAsync("DIRECCION_CLINICA");
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private static async Task<string> StartPageAsync(WebApplicationFactory<Program> app) =>
        WebUtility.HtmlDecode(await (await ClientAsync(app)).GetStringAsync("/Direccion"));

    private static SupervisionEpisode Episode(
        UnitId unit, ClinicalEventStatus status, DailyChangeClassification classification = DailyChangeClassification.Ordinario) => new(
        Guid.NewGuid(), ResidentId.From(Guid.NewGuid()), "Residente de prueba", unit, "Unidad", ClinicalEventOrigin.EventoEnfermeria,
        classification, status, DateTimeOffset.UtcNow, false, false, null, false, 0, 0);

    private static SupervisionReferral Referral(UnitId unit, string resident) => new(
        Guid.NewGuid(), ResidentId.From(Guid.NewGuid()), resident, unit, "Unidad", SystemProfile.Enfermeria, DateTimeOffset.UtcNow, null, null, 0, null);

    private static SupervisionEpisode Urgent(UnitId unit) => Episode(unit, ClinicalEventStatus.EnSeguimiento) with { HasUrgentProtocol = true };

    private static SupervisionEpisode Priority(UnitId unit) => Episode(unit, ClinicalEventStatus.Pendiente, DailyChangeClassification.Prioritario);

    private static SupervisionEpisode Overdue(UnitId unit) =>
        Episode(unit, ClinicalEventStatus.EnSeguimiento) with { HasFollowUp = true, FollowUpDue = CenterTime.Today.AddDays(-2) };

    private static SupervisionEpisode NotDone(UnitId unit) => Episode(unit, ClinicalEventStatus.EnSeguimiento) with { IndicationsNotDone = 3 };

    /// <summary>La lectura real salvo los episodios abiertos (y, si se pasan, las derivaciones), que se inventan en la primera unidad del ámbito.</summary>
    private sealed class FakeEpisodes(
        ISupervisionDirectory inner, Func<UnitId, IReadOnlyList<SupervisionEpisode>> episodes,
        Func<UnitId, IReadOnlyList<SupervisionReferral>>? referrals = null, string? closingError = null) : ISupervisionDirectory
    {
        public async Task<IReadOnlyList<SupervisionEpisode>> ListOpenEpisodesAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
            episodes((await inner.FindScopeAsync(profileScopeId, centerId, ct))!.Units[0].Id);

        public Task<SupervisionScopeInfo?> FindScopeAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
            inner.FindScopeAsync(profileScopeId, centerId, ct);

        public async Task<SupervisionEpisodeDetail?> FindEpisodeAsync(Guid profileScopeId, CenterId centerId, Guid eventId, CancellationToken ct = default) =>
            (await ListOpenEpisodesAsync(profileScopeId, centerId, ct))
            .Where(e => e.EventId == eventId).Select(e => new SupervisionEpisodeDetail(e, [])).SingleOrDefault();

        public async Task<IReadOnlyList<SupervisionReferral>> ListReferralsAsync(
            Guid profileScopeId, CenterId centerId, DateTime? closedFrom = null, DateTime? closedToExclusive = null, CancellationToken ct = default) =>
            referrals is null ? throw new NotSupportedException() : referrals((await inner.FindScopeAsync(profileScopeId, centerId, ct))!.Units[0].Id);

        public Task<IReadOnlyList<MilestoneFact>> ListMilestoneFactsAsync(
            Guid profileScopeId, CenterId centerId, DateTime from, DateTime toExclusive, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task AuditDirectionViewAsync(Guid profileScopeId, CenterId centerId, string action, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<TransferHistoryRequestPage> ListTransferHistoryRequestsAsync(
            Guid profileScopeId, CenterId centerId, DateTime from, DateTime toExclusive, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task<SupervisionIndicatorFacts> ListIndicatorFactsAsync(
            Guid profileScopeId, CenterId centerId, DateTime from, DateTime toExclusive, CancellationToken ct = default) =>
            throw new NotSupportedException();

        public Task CloseExceptionallyAsync(
            Guid profileScopeId, CenterId centerId, AccountId accountId, Guid eventId, string reason, CancellationToken ct = default) =>
            throw (closingError is null ? new NotSupportedException() : new InvalidOperationException(closingError));
    }
}
