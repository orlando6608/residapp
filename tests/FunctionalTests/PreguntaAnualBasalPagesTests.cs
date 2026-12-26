using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>Pregunta anual del basal, «¿Sigue igual?», por HTTP (CJ, 2026-12-19 y 2026-12-26; Orlando, 2026-12-26; script 0145): el Inicio de Enfermería avisa,
/// se contesta en la pantalla del basal vigente y el historial enseña cuándo se confirmó, sin quién. No sale en la ficha, la línea temporal ni a quien no puede
/// contestar, y cada lectura, fallando, lo dice. El basal se firma hoy y la aplicación va con el reloj 13 meses adelantado.</summary>
public class PreguntaAnualBasalPagesTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Unread = "No se ha podido comprobar qué basales cumplen un año y hay que confirmar. Vuelve a intentarlo.";
    private const string VersionUnread = "No se ha podido comprobar si a este basal le toca la pregunta anual de si sigue igual. Vuelve a intentarlo.";

    private sealed record Seed(Guid CenterId, Guid UnitId, string Nurse, Guid NurseId, string Doctor, string NoPermission);

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()).ReplaceLineEndings(" ");

    private static async Task<string> GetAsync(HttpClient client, string url) => await BodyAsync(await client.GetAsync(url));

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, string subject)
    {
        var client = app.CreateClient();
        (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>La aplicación 13 meses después; con failing, sin poder leer a qué basales les toca la pregunta.</summary>
    private WebApplicationFactory<Program> NextYear(bool failing = false) => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
    {
        services.AddSingleton<TimeProvider>(new NextYearClock());
        if (failing)
        {
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ListReviewsDueAsync));
        }
    }));

    private static Task<int> ConfirmationsAsync(Guid residentId) => ScalarAsync("SELECT COUNT(*) FROM dbo.basales_confirmaciones WHERE residente_id = @residentId", residentId);

    private static async Task<int> ScalarAsync(string sql, Guid residentId)
    {
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        return await connection.ExecuteScalarAsync<int>(sql, new { residentId });
    }

    /// <summary>Un centro con una unidad y, en ella, Enfermería y Medicina con los permisos del basal y otra enfermera sin el de reevaluar.</summary>
    private static async Task<Seed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var (centerId, unitId, nurseId, doctorId, otherId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (nurseScope, doctorScope, otherScope) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en, nombre_visible)
            VALUES (@nurseId, @nurse, 'ACTIVE', @now, N'Enfermera Que Confirma'), (@doctorId, @doctor, 'ACTIVE', @now, NULL), (@otherId, @other, 'ACTIVE', @now, NULL);
            INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@centerId, @code, @code, 'ACTIVE', @now);
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'RESIDENCIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unitId, @centerId, @code, @code, 'ACTIVE', @now, N'RESIDENCIA');
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@nurseScope, @nurseId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @nurseId),
                   (@doctorScope, @doctorId, @centerId, 'MEDICINA', 'ACTIVE', @now, @nurseId),
                   (@otherScope, @otherId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @nurseId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), scope_id, @centerId, @unitId, @now, @nurseId FROM (VALUES (@nurseScope), (@doctorScope), (@otherScope)) AS s (scope_id);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), scope_id, @centerId, permission, @now, @nurseId
              FROM (VALUES (@nurseScope, 'BASELINE_INITIAL_COMPLETE'), (@nurseScope, 'BASELINE_REEVALUATE'), (@doctorScope, 'BASELINE_REEVALUATE'),
                           (@otherScope, 'BASELINE_INITIAL_COMPLETE')) AS p (scope_id, permission);
            """, new
        {
            centerId, unitId, nurseId, doctorId, otherId, nurseScope, doctorScope, otherScope, nurse = $"anual-enf-{suffix}", doctor = $"anual-med-{suffix}",
            other = $"anual-sin-{suffix}", code = $"ANUAL-{suffix}",
        });
        return new Seed(centerId, unitId, $"anual-enf-{suffix}", nurseId, $"anual-med-{suffix}", $"anual-sin-{suffix}");
    }

    /// <summary>Un residente de la unidad con su primer basal firmado hoy.</summary>
    private static async Task<Guid> ResidentWithBaselineAsync(Seed seed, string name)
    {
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        var (account, center, unit) = (AccountId.From(seed.NurseId), CenterId.From(seed.CenterId), UnitId.From(seed.UnitId));
        var resident = (await new SqlResidentRepository(connections).CreateWithInitialLocationAsync(new CreateResidentInput(
            account, SystemProfile.Enfermeria, center, unit, name, new DateOnly(1938, 2, 20), ResidApp.Domain.Residents.DocumentedSexCode.Mujer,
            null, null, null, null, null, Guid.NewGuid()))).ResidentId;
        var repository = new SqlBaselineRepository(connections);
        var draft = await repository.CreateDraftAsync(new CreateBaselineDraftInput(
            account, SystemProfile.Enfermeria, center, unit, resident, BaselineReason.Alta, InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()));
        var owner = new OwnedActiveDraftInput(account, SystemProfile.Enfermeria, center, resident);
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 9, 14), BaselineTestData.FullBarthelItems()));
        await repository.SignDraftAsync(new SignBaselineDraftInput(
            account, SystemProfile.Enfermeria, center, unit, resident, draft.DraftId, (await repository.LoadOwnedDraftAsync(owner))!.DraftRevision, Guid.NewGuid()));
        return resident.Value;
    }

    private static async Task<string> ConfirmAsync(HttpClient client, string page, Guid residentId, int version = 1) =>
        await BodyAsync(await client.PostAsync("/Enfermeria/ConfirmarBasal", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["residenteId"] = residentId.ToString(), ["version"] = version.ToString(),
        })));

    [Fact]
    public async Task AlAnio_ElInicioAvisa_SeContestaConElBasalDelante_YElHistorialEnsenaLaFecha()
    {
        var seed = await SeedAsync();
        const string name = "Residente Pregunta Anual";
        var residentId = await ResidentWithBaselineAsync(seed, name);
        var versionUrl = $"/Enfermeria/VersionBasal?residenteId={residentId}&version=1";
        const string question = "¿Sigue igual el basal de " + name + "?";

        // Recién firmado no se pregunta nada, y nadie dice que no se haya podido comprobar.
        var today = await LoginAsync(factory, seed.Nurse);
        var homeToday = await GetAsync(today, "/Enfermeria");
        var versionToday = await GetAsync(today, versionUrl);
        Assert.DoesNotContain("sin revisar", homeToday);
        Assert.DoesNotContain(Unread, homeToday);
        Assert.DoesNotContain(question, versionToday);
        Assert.DoesNotContain(VersionUnread, versionToday);

        // 13 meses después, el Inicio avisa y lleva al basal; allí están la pregunta, las dos respuestas y el contenido.
        var app = NextYear();
        var nurse = await LoginAsync(app, seed.Nurse);
        var home = await GetAsync(nurse, "/Enfermeria");
        Assert.Contains("1 basal lleva un año o más sin revisar: ¿sigue igual?", home);
        Assert.Matches("<details[^>]*open", home);
        Assert.Contains($"href=\"{versionUrl}\">{name}</a>", home);
        Assert.DoesNotContain("Sigue igual</button>", home);
        var page = await GetAsync(nurse, versionUrl);
        Assert.Contains(question, page);
        Assert.Contains("queda anotado con tu nombre, tu perfil y la fecha", page);
        Assert.Contains("Sigue igual</button>", page);
        Assert.Matches($"href=\"/EnfermeriaBasal/Draft\\?residenteId={residentId}\"[^>]*>\\s*Ha cambiado: iniciar reevaluación", page);
        Assert.True(page.IndexOf(question, StringComparison.Ordinal) < page.IndexOf("Movilidad", StringComparison.Ordinal));

        // Medicina lee el mismo basal sin la pregunta, y a la enfermera sin el permiso de reevaluar tampoco se le hace.
        var doctor = await LoginAsync(app, seed.Doctor);
        var noPermission = await LoginAsync(app, seed.NoPermission);
        Assert.DoesNotContain(question, await GetAsync(doctor, $"/Medicina/VersionBasal?residenteId={residentId}&version=1"));
        Assert.DoesNotContain(question, await GetAsync(noPermission, versionUrl));
        Assert.DoesNotContain("sin revisar", await GetAsync(noPermission, "/Enfermeria"));
        Assert.Contains("ya no puedes confirmar el basal de este residente", await ConfirmAsync(noPermission, await GetAsync(noPermission, "/Enfermeria"), residentId));
        Assert.Equal(0, await ConfirmationsAsync(residentId));

        var confirmedOn = CenterTime.Local(TimeProvider.System.GetUtcNow().AddMonths(13));
        var history = await ConfirmAsync(nurse, page, residentId);

        Assert.Contains("Anotado: el basal sigue igual. Se volverá a preguntar dentro de un año.", history);
        var line = $"Confirmado por Enfermería el {confirmedOn.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}";
        Assert.Equal(2, Regex.Matches(history, Regex.Escape(line)).Count); // La tarjeta del móvil y la fila de la tabla.
        Assert.DoesNotContain("Enfermera Que Confirma", history[history.IndexOf("Versiones del basal", StringComparison.Ordinal)..]);
        Assert.Contains(line, await GetAsync(doctor, $"/Medicina/Historial?residenteId={residentId}"));
        Assert.Equal(1, await ConfirmationsAsync(residentId));

        // Pulsar otra vez con la página de antes no deja otra fila, y ya no se pregunta.
        Assert.Contains("Ya no hace falta contestar", await ConfirmAsync(nurse, page, residentId));
        Assert.Equal(1, await ConfirmationsAsync(residentId));
        Assert.DoesNotContain("sin revisar", await GetAsync(nurse, "/Enfermeria"));
        Assert.DoesNotContain(question, await GetAsync(nurse, versionUrl));

        // Ni en la ficha ni en la línea temporal (CJ, 2026-12-19): solo en el historial del basal.
        foreach (var url in new[] { $"/Enfermeria/Residente?residenteId={residentId}", $"/Enfermeria/LineaTemporal?residenteId={residentId}", versionUrl })
        {
            var clean = await GetAsync(nurse, url);
            Assert.Contains(name, clean);
            Assert.DoesNotContain("Confirmado por Enfermería", clean);
        }
    }

    [Fact]
    public async Task ConMuchosALaVez_LaListaQuedaPlegada_YConElBasalReevaluandoseNoSePregunta()
    {
        var seed = await SeedAsync();
        var residents = new List<Guid>();
        foreach (var number in Enumerable.Range(1, 4))
        {
            residents.Add(await ResidentWithBaselineAsync(seed, $"Residente Anual {number}"));
        }
        var nurse = await LoginAsync(NextYear(), seed.Nurse);

        var home = await GetAsync(nurse, "/Enfermeria");
        await new SqlBaselineRepository(new SqlConnectionFactory(WebAppFactory.TestConnectionString)).CreateDraftAsync(new CreateBaselineDraftInput(
            AccountId.From(seed.NurseId), SystemProfile.Enfermeria, CenterId.From(seed.CenterId), UnitId.From(seed.UnitId), ResidentId.From(residents[0]),
            BaselineReason.RevisionProgramada, InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 14), Guid.NewGuid()));
        var withDraft = await GetAsync(nurse, "/Enfermeria");

        Assert.Contains("4 basales llevan un año o más sin revisar: ¿siguen igual?", home);
        Assert.DoesNotMatch("<details[^>]*open", home);
        Assert.Contains("3 basales llevan un año o más sin revisar: ¿siguen igual?", withDraft);
        Assert.Matches("<details[^>]*open", withDraft);
        Assert.DoesNotContain(">Residente Anual 1</a>", withDraft);
        Assert.DoesNotContain("¿Sigue igual el basal de", await GetAsync(nurse, $"/Enfermeria/VersionBasal?residenteId={residents[0]}&version=1"));
    }

    [Fact]
    public async Task SiNoSePuedeLeerAQueBasalesLesToca_LoDicen_YNoOfrecenContestar()
    {
        var seed = await SeedAsync();
        var residentId = await ResidentWithBaselineAsync(seed, "Residente Anual Sin Leer");
        var nurse = await LoginAsync(NextYear(failing: true), seed.Nurse);

        var home = await GetAsync(nurse, "/Enfermeria");
        var version = await GetAsync(nurse, $"/Enfermeria/VersionBasal?residenteId={residentId}&version=1");

        Assert.Contains(Unread, home);
        Assert.DoesNotContain("sin revisar", home);
        Assert.Contains(VersionUnread, version);
        Assert.DoesNotContain("Sigue igual</button>", version);
        // El basal, que sí se ha leído, sigue saliendo entero.
        Assert.Contains("Movilidad", version);
    }

    /// <summary>La página abierta antes de que Administración lo suspenda o le dé de baja: contestar no anota nada y dice por qué (condición 4 de dpo-residapp).</summary>
    [Fact]
    public async Task ConLaPaginaAbierta_SiSeSuspendeOSeDaDeBaja_NoSeAnota_YLoDice()
    {
        var seed = await SeedAsync();
        var residentId = await ResidentWithBaselineAsync(seed, "Residente Anual Que Se Va");
        var nurse = await LoginAsync(NextYear(), seed.Nurse);
        var page = await GetAsync(nurse, $"/Enfermeria/VersionBasal?residenteId={residentId}&version=1");
        Assert.Contains("Sigue igual</button>", page);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        await connection.ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            VALUES (NEWID(), @residentId, @CenterId, @UnitId, @NurseId, SYSUTCDATETIME())
            """, new { residentId, seed.CenterId, seed.UnitId, seed.NurseId });
        Assert.Contains("El residente está suspendido por un ingreso hospitalario", await ConfirmAsync(nurse, page, residentId));

        await connection.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME();
            UPDATE dbo.suspensiones_residente SET finalizada_en = @now, finalizada_por_cuenta_id = @NurseId WHERE residente_id = @residentId;
            UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE residente_id = @residentId;
            UPDATE dbo.episodios_residente_centro SET vigente_hasta = @now WHERE residente_id = @residentId;
            UPDATE dbo.residentes SET estado = 'INACTIVE', motivo_inactivacion = N'Prueba', inactivado_en = @now, inactivado_por_cuenta_id = @NurseId,
                   inactivado_por_perfil = 'ADMINISTRACION' WHERE id = @residentId;
            """, new { residentId, seed.NurseId });
        Assert.Contains("No se ha guardado: ya no puedes confirmar el basal de este residente. Puede que se haya dado de baja", await ConfirmAsync(nurse, page, residentId));
        Assert.Equal(0, await ConfirmationsAsync(residentId));
    }

    /// <summary>Las fechas en que se confirmó se leen con el historial del basal: si falla, se dice, y ninguna versión sale como si nadie la hubiera confirmado.</summary>
    [Fact]
    public async Task SiNoSePuedeLeerElHistorialDelBasal_LoDice_YNoEnsenaVersionesSinConfirmar()
    {
        var seed = await SeedAsync();
        var residentId = await ResidentWithBaselineAsync(seed, "Residente Anual Sin Historial");
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ReadHistoryAsync))));

        foreach (var (subject, area) in new[] { (seed.Nurse, "Enfermeria"), (seed.Doctor, "Medicina") })
        {
            var history = await GetAsync(await LoginAsync(app, subject), $"/{area}/Historial?residenteId={residentId}");
            Assert.Contains("No se ha podido cargar el historial del basal. Vuelve a intentarlo.", history);
            Assert.DoesNotContain("Ver versión", history);
            Assert.DoesNotContain("Confirmado por Enfermería", history);
        }
    }

    private sealed class NextYearClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow().AddMonths(13);
    }
}
