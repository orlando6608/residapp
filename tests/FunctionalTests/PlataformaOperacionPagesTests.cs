using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Modules;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Correo;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Operación técnica» de Plataforma en la página. Las tareas de los servidores de prueba anotan su latido de verdad en la base compartida, así que las pruebas de la pantalla le
/// dan filas fijas con un lector que antes autoriza con el real. Los ajustes de correo, dictado y módulos se fijan aquí: los secretos de usuario de la máquina no cuentan.
/// </summary>
public class PlataformaOperacionPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static SqlConnectionFactory Db => new(ResidentsFlowTests.WebAppFactory.TestConnectionString);

    private static readonly Dictionary<string, string?> Quiet = new()
    {
        ["Correo:Activo"] = "false", ["Correo:CadenaConexion"] = "", ["IA:Mistral:ApiKey"] = "", ["Modulos:ActivarTodos"] = "false", ["Plataforma:EnlaceAzure"] = "",
    };

    private static async Task<string> SeedOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var subject = $"optec-plat-{Guid.NewGuid():N}"[..30];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '5F3A1C00-0000-4000-8000-000000000001', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId);
            """, new { accountId, subject });
        return subject;
    }

    private static async Task<HttpClient> EnterAsync(WebApplicationFactory<Program> app, string subject)
    {
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private static async Task<string> MainAsync(HttpClient client, string path)
    {
        var response = await client.GetAsync(path);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        return WebUtility.HtmlDecode(Regex.Match(body, "<main.*?</main>", RegexOptions.Singleline).Value);
    }

    private static List<string> Badges(string page) => Regex.Matches(page, "badge text-bg-warning me-1\">(R\\d)<").Select(m => m.Groups[1].Value).ToList();

    /// <summary>Las ocho tareas con una vuelta correcta ahora mismo, también en su franja: ninguna regla de R1 a R4 salta.</summary>
    private static List<TaskHeartbeat> AllFine(DateTimeOffset now) =>
        Enum.GetValues<BackgroundTask>().Select(task => new TaskHeartbeat(task, TaskRunState.Succeeded, now, now, 1, null, TaskRuns.HasWindow(task) ? now : null)).ToList();

    /// <summary>El servidor con los ajustes fijos y, si se da, el lector de prueba y la hora de arranque.</summary>
    private WebApplicationFactory<Program> App(
        Func<IPlatformOperationsReader, IPlatformOperationsReader>? reader = null, DateTimeOffset? start = null, Dictionary<string, string?>? settings = null) =>
        factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, configuration) => configuration.AddInMemoryCollection(Quiet).AddInMemoryCollection(settings ?? []));
            builder.ConfigureTestServices(services =>
            {
                if (reader is not null)
                {
                    services.AddScoped(provider => reader(new SqlPlatformOperations(provider.GetRequiredService<SqlConnectionFactory>())));
                }

                if (start is { } at)
                {
                    services.AddSingleton(new ServiceStart(at));
                }
            });
        });

    [Fact]
    public async Task Plataforma_VeLaSalud_LasTareas_LasReglasEnOrden_YLaVersion_YElPanelEnlazaAquí()
    {
        var now = DateTimeOffset.UtcNow;
        TaskHeartbeat[] rows =
        [
            new(BackgroundTask.ChangeNotice, TaskRunState.Off, now.AddMinutes(-5), null, null, null, null),
            new(BackgroundTask.Reminder, TaskRunState.Failed, now.AddSeconds(-10), now.AddDays(-2), 7, "SqlException", now.AddDays(-2)),
            new(BackgroundTask.ExternalNotice, TaskRunState.NoIdentity, now.AddSeconds(-10), null, 2, null, now),
            new(BackgroundTask.CjAnswersNotice, TaskRunState.Succeeded, now.AddSeconds(-30), now.AddSeconds(-30), 4, null, null),
            new(BackgroundTask.EmailLogPurge, TaskRunState.Succeeded, now.AddHours(-1), now.AddHours(-1), 9, null, null),
        ];
        PlatformCenterModuleChange[] dictation = [new("Residencia Ficticia del Dictado", new CenterModuleChange(1, true, DateOnly.MinValue, DateOnly.MaxValue))];
        using var app = App(real => new Scripted(real, rows, dictation, 4321), start: now.AddMinutes(-10));
        var client = await EnterAsync(app, await SeedOperatorAsync());

        var panel = await MainAsync(client, "/Plataforma/Panel");
        Assert.Contains("href=\"/Plataforma/Operacion\"", panel);
        Assert.Contains("aria-current=\"page\" href=\"/Plataforma/Panel\">Servicio</a>", panel);

        var page = await MainAsync(client, "/Plataforma/Operacion");
        Assert.Contains("aria-current=\"page\" href=\"/Plataforma/Operacion\">Operación técnica</a>", page);
        Assert.DoesNotContain("style=", page);

        // R1: el aviso de notas a CJ no ha dado ninguna vuelta en 10 minutos; R2 y R4, el recordatorio; R3, los avisos externos; R5, el centro con el dictado; R6, la base.
        Assert.Equal(["R1", "R2", "R3", "R4", "R5", "R6"], Badges(page));
        Assert.Contains("«Aviso de notas a CJ» no ha dado ninguna vuelta desde que arrancó la aplicación", page);
        Assert.Contains("No consta ninguna vuelta correcta del recordatorio de cita en la franja de", page);
        Assert.Contains("«Avisos de citas externas» no hace nada: su conexión a la base de datos no es del rol «residapp_tareas».", page);
        Assert.Contains("La última vuelta de «Recordatorio de cita» terminó con un error (SqlException).", page);
        Assert.Contains("el módulo está activo en «Residencia Ficticia del Dictado»", page);
        Assert.Contains("href=\"/Plataforma\">Ir a Centros</a>", page);
        Assert.Contains("La base de datos ha tardado 4321 ms en una consulta mínima", page);

        // Salud, solo por configuración y sin valores.
        Assert.Contains("Responde: 4321 ms en una consulta mínima.", page);
        Assert.Contains("Apagado (ajuste «Correo__Activo»), sin cadena de conexión.", page);
        Assert.Contains("Sin clave global: el dictado no funciona en ningún centro.", page);

        // Las tareas, en su orden; las que este servidor de pruebas no ejecuta lo dicen aunque tengan fila.
        foreach (var text in new[] { "Apagada por configuración", "Sin identidad propia", "SqlException", "Sin ninguna vuelta todavía", "No se ejecuta en este entorno" })
        {
            Assert.Contains(text, page);
        }

        // La tabla: las nueve tareas en su orden fijo, con sus columnas; la lista del móvil, en el mismo orden. Las horas, en la de Madrid.
        static string M(DateTimeOffset at) => TimeZoneInfo.ConvertTime(at, CenterTime.Madrid).ToString("dd/MM/yyyy 'a las' HH:mm", CultureInfo.InvariantCulture);
        Assert.Equal(["Tarea", "Estado", "Última vuelta", "Última correcta", "Duración", "Tipo de error"],
            Regex.Matches(page, "<th scope=\"col\">(.*?)</th>").Select(m => m.Groups[1].Value));
        var table = Regex.Match(page, "<tbody>(.*?)</tbody>", RegexOptions.Singleline).Groups[1].Value;
        var lines = Regex.Matches(table, "<tr>(.*?)</tr>", RegexOptions.Singleline).Select(row => string.Join(" | ",
            Regex.Matches(row.Groups[1].Value, "<t[hd][^>]*>(.*?)</t[hd]>", RegexOptions.Singleline).Select(cell => cell.Groups[1].Value.Trim()))).ToList();
        Assert.Equal(
            [
                $"Aviso de cambio de cita | Apagada por configuración | {M(now.AddMinutes(-5))} | Ninguna | — | —",
                $"Recordatorio de cita | Error | {M(now.AddSeconds(-10))} | {M(now.AddDays(-2))} | 7 ms | SqlException",
                $"Avisos de citas externas | Sin identidad propia | {M(now.AddSeconds(-10))} | Ninguna | 2 ms | —",
                "Cierre de avisos sin resolver | No se ejecuta en este entorno | — | — | — | —",
                "Purga del registro de correos | No se ejecuta en este entorno | — | — | — | —",
                "Purga de códigos de acceso | No se ejecuta en este entorno | — | — | — | —",
                $"Aviso de respuestas de CJ | Correcta | {M(now.AddSeconds(-30))} | {M(now.AddSeconds(-30))} | 4 ms | —",
                "Aviso de notas a CJ | Sin ninguna vuelta todavía | — | — | — | —",
                "Cierre de sesiones terminadas | No se ejecuta en este entorno | — | — | — | —",
            ],
            lines);
        Assert.Equal(lines.Select(line => line.Split(" | ")[0]), Regex.Matches(page, "<div class=\"fw-semibold\">(.*?)</div>").Select(m => m.Groups[1].Value));

        Assert.Matches("Versión desplegada</dt>\\s*<dd[^>]*>\\d+\\.\\d+\\.\\d+</dd>", page);
        Assert.Contains("Sin configurar: falta el ajuste «Plataforma__EnlaceAzure» de la Web App", page);
    }

    [Theory]
    [InlineData("https://portal.azure.com/#@ficticio.example/dashboard", true)]
    [InlineData("https://ms.portal.azure.com/#@ficticio.example/dashboard", true)]
    [InlineData("javascript:alert(1)", false)]
    [InlineData("http://portal.azure.com/", false)]
    [InlineData("https://portal.azure.com.example.test/", false)]
    [InlineData("https://portal.azure.com@malo.example.test/", false)]
    [InlineData("https://noportal.azure.com/", false)]
    public async Task ElEnlaceDeAzure_SoloSiEsUnaDireccionHttpsDelPortal(string link, bool shown)
    {
        using var app = App(settings: new() { ["Plataforma:EnlaceAzure"] = link });
        var page = await MainAsync(await EnterAsync(app, await SeedOperatorAsync()), "/Plataforma/Operacion");

        Assert.Equal(shown, page.Contains($"<a href=\"{link}\" rel=\"noreferrer\">Abrir el panel de Azure</a>"));
        Assert.Equal(shown, page.Contains("Abrir el panel de Azure"));
        Assert.Equal(!shown, page.Contains("Sin configurar: falta el ajuste «Plataforma__EnlaceAzure»"));
        Assert.DoesNotContain("javascript:", page);
        Assert.DoesNotContain("malo.example.test", page);
    }

    [Fact]
    public async Task LaSalud_DiceSiHayCadenaDeCorreoYClaveDelDictado_SinEnsenarSusValores()
    {
        using var app = App(settings: new()
        {
            ["Correo:CadenaConexion"] = "endpoint=https://secreto-ficticio.example.test/;accesskey=CLAVE-FICTICIA-ZX81",
            ["Correo:Remitente"] = "DoNotReply@remitente-ficticio.example.test",
            ["IA:Mistral:ApiKey"] = "MISTRAL-FICTICIA-QW42",
        });
        var client = await EnterAsync(app, await SeedOperatorAsync());
        var response = await client.GetAsync("/Plataforma/Operacion");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

        Assert.Contains("Apagado (ajuste «Correo__Activo»), con cadena de conexión.", body);
        Assert.Contains("Clave global puesta.", body);
        foreach (var secret in new[] { "secreto-ficticio", "CLAVE-FICTICIA-ZX81", "remitente-ficticio", "MISTRAL-FICTICIA-QW42" })
        {
            Assert.DoesNotContain(secret, body, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Theory]
    [InlineData("1500", 1200, null)]
    [InlineData("1500", 1501, 1500)]
    [InlineData("abc", 1001, 1000)]
    [InlineData("0", 1001, 1000)]
    [InlineData("-5", 1001, 1000)]
    public async Task R6_TomaElUmbralDeSuAjuste_YSiNoEsUnNumeroPositivo_El_De_1000ms(string threshold, int pingMs, int? applied)
    {
        var now = DateTimeOffset.UtcNow;
        using var app = App(real => new Scripted(real, AllFine(now), [], pingMs), start: now.AddMinutes(-1), settings: new() { ["Plataforma:UmbralBaseLentaMs"] = threshold });
        var page = await MainAsync(await EnterAsync(app, await SeedOperatorAsync()), "/Plataforma/Operacion");

        if (applied is { } ms)
        {
            Assert.Equal(["R6"], Badges(page));
            Assert.Contains($"La base de datos ha tardado {pingMs} ms en una consulta mínima (el umbral provisional es de {ms} ms).", page);
        }
        else
        {
            Assert.Empty(Badges(page));
        }
    }

    [Fact]
    public async Task SinSesion_LlevaAEntrar()
    {
        using var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.True(SesionTests.RedirectsToLogin(await client.GetAsync("/Plataforma/Operacion")));
    }

    [Fact]
    public async Task OtroPerfil_NoVeNadaDeOperacionTecnica()
    {
        var (subject, _) = await SesionTests.SeedAccountAsync("ADMINISTRACION");
        using var app = App();
        var page = await MainAsync(await EnterAsync(app, subject), "/Plataforma/Operacion");

        Assert.Contains("text-danger", page);
        foreach (var text in new[] { "Salud", "Tareas en segundo plano", "Recordatorio de cita", "Versión desplegada", "Correo__Activo", "Recomendaciones", "Operación técnica</a>" })
        {
            Assert.DoesNotContain(text, page);
        }
    }

    [Theory]
    [InlineData("latido", "No se ha podido cargar el latido de las tareas. Vuelve a intentarlo.", "No se han podido comprobar las reglas R1 a R4")]
    [InlineData("base", "No ha respondido a una consulta mínima.", "La base de datos no ha respondido a una consulta mínima.")]
    [InlineData("modulos", "No se ha podido comprobar la regla R5 (dictado sin clave): no se han podido cargar los módulos de los centros. Vuelve a intentarlo.", "Recomendaciones")]
    public async Task UnaLecturaQueFalla_LoDiceEnSuSitio_YNoDaSusReglasPorCumplidas(string read, string message, string other)
    {
        using var app = App(real => new Scripted(real, [], [], null, read));
        var page = await MainAsync(await EnterAsync(app, await SeedOperatorAsync()), "/Plataforma/Operacion");

        Assert.Contains(message, page);
        Assert.Contains(other, page);
        Assert.DoesNotContain("Ninguna: todo lo que se comprueba aquí está en orden.", page);
        Assert.Contains("Salud", page);
        Assert.Equal(read != "latido", page.Contains("Sin ninguna vuelta todavía"));
    }

    [Fact]
    public async Task SiFallanTodasLasLecturas_SoloDiceQueNoSeHaPodidoCargar()
    {
        using var app = App(real => new Scripted(real, [], [], null, "todo"));
        var page = await MainAsync(await EnterAsync(app, await SeedOperatorAsync()), "/Plataforma/Operacion");

        Assert.Contains("No se ha podido cargar «Operación técnica». Vuelve a intentarlo.", page);
        Assert.DoesNotContain("Salud", page);
        Assert.DoesNotContain("Correo__Activo", page);
    }

    [Fact]
    public async Task ConTodoEnOrden_DiceQueNoHayRecomendaciones()
    {
        var now = DateTimeOffset.UtcNow;
        using var app = App(real => new Scripted(real, AllFine(now), [], 2), start: now.AddMinutes(-1));
        var page = await MainAsync(await EnterAsync(app, await SeedOperatorAsync()), "/Plataforma/Operacion");

        Assert.Contains("Ninguna: todo lo que se comprueba aquí está en orden.", page);
        Assert.Empty(Badges(page));
    }

    /// <summary>Con el correo apagado, cada tarea de aviso anota al arrancar que está apagada: un servidor nuevo deja la fila del aviso de cambio con su hora. Con el usuario limitado
    /// de la aplicación (en el CI) esto prueba además que sus permisos bastan para escribir el latido.</summary>
    [Fact]
    public async Task UnServidorNuevo_AnotaElLatidoDeSusTareas_ConLaConexionDeLaAplicacion()
    {
        Assert.IsType<SqlTaskHeartbeatWriter>(factory.Services.GetRequiredService<ITaskHeartbeatWriter>());
        Assert.NotNull(factory.Services.GetRequiredService<TaskHeartbeatRecorder>());

        var before = DateTime.UtcNow.AddSeconds(-1);
        using var app = App();
        using var client = app.CreateClient();
        var deadline = DateTime.UtcNow.AddSeconds(20);
        using var connection = await Db.OpenAsync();
        while (await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.latidos_tareas WHERE tarea = N'AVISO_CAMBIO_CITA' AND ultima_vuelta_en >= @before", new { before }) == 0)
        {
            Assert.True(DateTime.UtcNow < deadline, "El servidor nuevo no anotó el latido del aviso de cambio.");
            await Task.Delay(100);
        }
    }

    /// <summary>El lector de la pantalla con filas fijas. Antes de cada lectura autoriza con el real; <paramref name="failing"/> hace fallar una lectura («todo», las tres).</summary>
    private sealed class Scripted(
        IPlatformOperationsReader real, IReadOnlyList<TaskHeartbeat> heartbeats, IReadOnlyList<PlatformCenterModuleChange> modules, int? pingMs, string? failing = null)
        : IPlatformOperationsReader
    {
        private static InvalidOperationException Failure() => new("Fallo de prueba.");

        public async Task<IReadOnlyList<TaskHeartbeat>> ReadHeartbeatsAsync(PlatformAccess access, CancellationToken ct = default)
        {
            await real.ReadHeartbeatsAsync(access, ct);
            return failing is "latido" or "todo" ? throw Failure() : heartbeats;
        }

        public async Task<DatabasePing> PingAsync(PlatformAccess access, CancellationToken ct = default)
        {
            var ping = await real.PingAsync(access, ct);
            return failing is "base" or "todo" ? throw Failure() : pingMs is { } ms ? new DatabasePing(ms) : ping;
        }

        public async Task<IReadOnlyList<PlatformCenterModuleChange>> ListLastModuleChangesAsync(PlatformAccess access, string moduleCode, CancellationToken ct = default)
        {
            await real.ListLastModuleChangesAsync(access, moduleCode, ct);
            return failing is "modulos" or "todo" ? throw Failure() : modules;
        }
    }
}
