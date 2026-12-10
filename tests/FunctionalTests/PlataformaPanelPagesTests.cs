using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>El «Panel de servicio» de Plataforma y «Requiere atención» de «Centros», vistos en las páginas.</summary>
public class PlataformaPanelPagesTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static SqlConnectionFactory Db => new(ResidentsFlowTests.WebAppFactory.TestConnectionString);

    private static async Task<string> SeedOperatorAsync()
    {
        var accountId = Guid.NewGuid();
        var subject = $"panel-plat-{Guid.NewGuid():N}"[..30];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '5F3A1C00-0000-4000-8000-000000000001', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId);
            """, new { accountId, subject });
        return subject;
    }

    /// <summary>Un centro con una unidad que su Administración tiene, pero sin contraseña y con la invitación caducada.</summary>
    private static async Task<(Guid Id, string Name, string AdminSubject)> SeedCenterAsync()
    {
        var id = Guid.NewGuid();
        var name = $"Residencia Panel {Guid.NewGuid():N}"[..32];
        var admin = $"panel-adm-{Guid.NewGuid():N}"[..24];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @account UNIQUEIDENTIFIER = NEWID(), @scope UNIQUEIDENTIFIER = NEWID(), @unit UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@id, @code, @name, 'ACTIVE', @now);
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@id, N'RESIDENCIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@unit, @id, 'U1', N'Planta 1', 'ACTIVE', @now, N'RESIDENCIA');
            INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@account, @admin, N'Persona Ficticia Que No Debe Salir', 'ACTIVE', @now);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scope, @account, @id, 'ADMINISTRACION', 'ACTIVE', @now, @account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @id, @unit, @now, @account);
            INSERT INTO dbo.invitaciones_acceso (id, cuenta_id, centro_id, tipo, resumen_token, emitida_en, emitida_por_cuenta_id, perfil_emisor, caduca_en)
            VALUES (NEWID(), @account, @id, 'ALTA', @token, DATEADD(DAY, -5, @now), @account, 'PLATAFORMA', DATEADD(DAY, -2, @now));
            """, new { id, name, admin, code = $"PAN-{id:N}"[..24].ToUpperInvariant(), token = $"{Guid.NewGuid():N}{Guid.NewGuid():N}" });
        return (id, name, admin);
    }

    private async Task<HttpClient> EnterAsync(Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program> app, string subject)
    {
        var client = await SesionTests.LoginAsync(app, subject);
        // Con un único ámbito, abrir el selector lo deja elegido.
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

    /// <summary>La fila de la tabla del centro, con sus celdas.</summary>
    private static string RowOf(string page, string centerName) =>
        Regex.Matches(page, "<tr>.*?</tr>", RegexOptions.Singleline).Select(m => m.Value).Single(row => row.Contains(centerName) && row.Contains("<th scope=\"row\">"));

    [Fact]
    public async Task ElInicio_EnlazaAlPanel_YElPanelEnsenaCadaCentro_SinNombresDePersonasNiEstilosEnLinea()
    {
        var center = await SeedCenterAsync();
        var client = await EnterAsync(factory, await SeedOperatorAsync());

        var home = await MainAsync(client, "/");
        var panel = await MainAsync(client, "/Plataforma/Panel");

        Assert.Matches("(?s)href=\"/Plataforma\".*href=\"/Plataforma/Panel\".*href=\"/Plataforma/Documentos\"", home);
        foreach (var text in new[]
                 {
                     "Panel de servicio", "Solo Residencia:", "Solo Centro de Día:", "Residencia y Centro de Día:", "Unidades activas", "Cuentas de personal",
                     "Cuentas en varios centros", "Invitaciones sin usar", "Cuentas de personal por centro", "Datos agregados, no reidentificar.",
                 })
        {
            Assert.Contains(text, panel);
        }

        var row = RowOf(panel, center.Name);
        Assert.Contains("1 de Residencia", row);
        Assert.Contains("1 activa · 0 suspendidas · 0 sin unidades", row);
        Assert.Contains("1 (1 caducada)", row);
        Assert.Contains("No puede entrar", row);
        Assert.DoesNotContain("No se ha", panel);
        Assert.DoesNotContain(center.AdminSubject, panel);
        Assert.DoesNotContain("Persona Ficticia", panel);
        Assert.DoesNotContain("style=", panel);
        Assert.DoesNotContain("<script", panel);
    }

    [Fact]
    public async Task Centros_DiceLoQueRequiereAtencion_YCadaLineaLlevaADondeSeResuelve()
    {
        var center = await SeedCenterAsync();
        var client = await EnterAsync(factory, await SeedOperatorAsync());

        var centers = await MainAsync(client, "/Plataforma");
        var detail = await MainAsync(client, $"/Plataforma/Centro?centroId={center.Id}");

        var link = $"<a href=\"/Plataforma/Centro?centroId={center.Id}\">{center.Name}</a><span>: ";
        Assert.Contains("Requiere atención", centers);
        Assert.Contains(link + "1 invitación de Administración caducada sin usar.</span>", centers);
        Assert.Contains(link + "Ninguna cuenta de Administración puede entrar (alta sin terminar o suspendida).</span>", centers);
        // Con un solo servicio las unidades las crea la Administración: no es un aviso de Plataforma.
        Assert.DoesNotContain(link + "Ofrece", centers);
        Assert.DoesNotContain(link + "Ninguna Administración tiene", centers);
        Assert.DoesNotContain(center.AdminSubject, centers);
        Assert.DoesNotContain("Persona Ficticia", centers);
        Assert.Contains("Su invitación caducó sin usarse el ", detail);
    }

    [Fact]
    public async Task SiLaUnicaAdministracionTrabajaEnDosCentros_ElAvisoLlevaTambienACuentas_QueDiceCuandoCaducoSuInvitacion()
    {
        var center = await SeedCenterAsync();
        var other = await SeedCenterAsync();
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, @Id, 'ADMINISTRACION', 'ACTIVE', SYSUTCDATETIME(), id FROM dbo.cuentas WHERE sujeto_externo = @AdminSubject
                """, new { other.Id, center.AdminSubject });
        }

        var client = await EnterAsync(factory, await SeedOperatorAsync());

        var centers = await MainAsync(client, "/Plataforma");
        var accounts = await MainAsync(client, "/Plataforma/Cuentas");

        var line = Regex.Matches(centers, "<li.*?</li>", RegexOptions.Singleline).Select(m => m.Value)
            .Single(item => item.Contains(center.Name) && item.Contains("puede entrar"));
        Assert.Contains("<a href=\"/Plataforma/Cuentas\">Se resuelve en «Cuentas de varios centros».</a>", line);
        var card = accounts[accounts.IndexOf(center.AdminSubject, StringComparison.Ordinal)..];
        Assert.Contains("Su invitación caducó sin usarse el ", card);
    }

    [Theory]
    [InlineData("centros")]
    [InlineData("cuentas")]
    [InlineData("invitaciones")]
    [InlineData("accesos")]
    public async Task SiUnaLecturaFalla_SeDice_YNoSeEnsenaComoSiNoHubiera(string read)
    {
        var center = await SeedCenterAsync();
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IPlatformDashboardReader>(provider => new Failing(new SqlPlatformDashboard(provider.GetRequiredService<SqlConnectionFactory>()), read))));
        var client = await EnterAsync(failing, await SeedOperatorAsync());

        var centers = await MainAsync(client, "/Plataforma");
        var panel = await MainAsync(client, "/Plataforma/Panel");

        // Los avisos usan los centros y las invitaciones: sin una de las dos, no se puede decir «nada pendiente».
        if (read is "cuentas" or "accesos")
        {
            Assert.DoesNotContain("No se ha podido cargar todo lo que requiere atención.", centers);
        }
        else
        {
            Assert.Contains("No se ha podido cargar todo lo que requiere atención. Vuelve a intentarlo.", centers);
            Assert.DoesNotContain("No hay nada pendiente.", centers);
        }

        switch (read)
        {
            case "centros":
                Assert.Contains("No se ha podido cargar la lista de centros. Vuelve a intentarlo.", panel);
                Assert.Contains("No se han podido cargar las cuentas por centro. Vuelve a intentarlo.", panel);
                Assert.Contains("Ahora mismo no se puede mostrar.", panel);
                Assert.DoesNotContain("Todavía no hay ningún centro.", panel);
                Assert.DoesNotContain("Solo Residencia:", panel);
                break;
            case "cuentas":
                Assert.Contains("No se han podido cargar las cuentas de los centros. Vuelve a intentarlo.", panel);
                Assert.Contains("No se han podido cargar las cuentas por centro. Vuelve a intentarlo.", panel);
                Assert.Contains("Ahora mismo no se puede mostrar.", panel);
                // Las dos columnas que salen de las cuentas (cuentas y «Con passkey») y las cuatro tarjetas: ninguna enseña una cifra.
                Assert.Equal(2, Regex.Matches(RowOf(panel, center.Name), "Sin cargar").Count);
                Assert.Equal(4, Regex.Matches(panel, "Ahora mismo no se puede mostrar.").Count);
                Assert.DoesNotContain("activa ·", panel);
                Assert.DoesNotContain("activas ·", panel);
                Assert.DoesNotContain("No hay cuentas de personal", panel);
                Assert.DoesNotContain("Se bloquean 15 minutos", panel);
                Assert.DoesNotContain("0 de ", panel);
                break;
            case "accesos":
                Assert.Contains("No se han podido cargar los accesos. Vuelve a intentarlo.", panel);
                Assert.DoesNotContain("No hay datos en este periodo.", panel);
                Assert.DoesNotContain("Entradas e intentos fallidos", panel);
                break;
            default:
                Assert.Contains("No se han podido cargar las invitaciones de los centros. Vuelve a intentarlo.", panel);
                Assert.Contains("Ahora mismo no se puede mostrar.", panel);
                Assert.Contains("Sin cargar", RowOf(panel, center.Name));
                Assert.DoesNotContain("Todavía válidas:", panel);
                break;
        }
    }

    private sealed class Failing(IPlatformDashboardReader inner, string read) : IPlatformDashboardReader
    {
        private static InvalidOperationException Failure() => new("Fallo de prueba.");

        public Task<IReadOnlyList<PlatformCenterFigures>> ReadCentersAsync(PlatformAccess access, CancellationToken ct = default) =>
            read == "centros" ? throw Failure() : inner.ReadCentersAsync(access, ct);

        public Task<PlatformAccounts> ReadAccountsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default) =>
            read == "cuentas" ? throw Failure() : inner.ReadAccountsAsync(access, now, ct);

        public Task<IReadOnlyList<PlatformAccessCount>> ReadAccessCountsAsync(PlatformAccess access, DateOnly from, DateOnly to, CancellationToken ct = default) =>
            read == "accesos" ? throw Failure() : inner.ReadAccessCountsAsync(access, from, to, ct);

        public Task<PlatformInvitations> ReadInvitationsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default) =>
            read == "invitaciones" ? throw Failure() : inner.ReadInvitationsAsync(access, now, ct);
    }

    /// <summary>Como el resto de pantallas de Plataforma: a otro perfil se le dice que no, sin cifras ni nombres de ningún centro.</summary>
    [Fact]
    public async Task OtroPerfil_NoVeNingunDatoEnElPanel_NiEnCentros()
    {
        var center = await SeedCenterAsync();
        var (subject, _) = await SesionTests.SeedAccountAsync("ADMINISTRACION");
        var client = await EnterAsync(factory, subject);

        var panel = await MainAsync(client, "/Plataforma/Panel");
        var centers = await MainAsync(client, "/Plataforma");

        Assert.Contains("text-danger", panel);
        foreach (var page in new[] { panel, centers })
        {
            Assert.DoesNotContain(center.Name, page);
            Assert.DoesNotContain("Requiere atención", page);
            Assert.DoesNotContain("Cuentas de personal", page);
        }
    }

    private static PlatformCenterFigures Center(
        string name, CenterServiceType[] services, bool canEnter = true, bool active = true, string[]? orphans = null, params PlatformUnitCount[] units) =>
        new(CenterId.From(Guid.NewGuid()), name, active, DateTimeOffset.UtcNow, services, units, canEnter, orphans ?? []);

    [Fact]
    public void LosAvisos_SalenDeMasAMenosUrgente_SoloDeCentrosActivos_YDicenCadaCosaQueFalta()
    {
        CenterServiceType[] both = [CenterServiceType.Residencia, CenterServiceType.CentroDeDia];
        var mixed = Center("Mixto", both, canEnter: false, orphans: ["Sala A", "Sala B"], units: new PlatformUnitCount(CenterServiceType.CentroDeDia, true, 1));
        var closed = Center("Cerrado", both, canEnter: false, active: false);
        var invitations = new PlatformInvitations([new(mixed.CenterId, 0, 2, 2), new(closed.CenterId, 0, 1, 1)], 0, 3, 1);

        var lines = new PlatformAttentionViewModel([mixed, closed], invitations, ModulesPending: false, ModulesUnread: false).Lines;

        Assert.Equal(
            [
                "Mixto: 2 invitaciones de Administración caducadas sin usar.",
                ": 1 cuenta de varios centros con la invitación caducada sin usar.",
                "Mixto: Ninguna cuenta de Administración puede entrar (alta sin terminar o suspendida).",
                "Mixto: Ofrece Residencia y no tiene ninguna unidad activa de ese servicio.",
                "Mixto: Ninguna Administración tiene asignadas las unidades «Sala A», «Sala B».",
            ],
            lines.Select(l => $"{l.CenterName}: {l.Text}"));
        Assert.True(new PlatformAttentionViewModel(null, invitations, false, false).Unread);
        Assert.True(new PlatformAttentionViewModel([], null, false, false).Unread);
    }

    [Theory]
    [InlineData(0, false, "No hay nada pendiente.")]
    [InlineData(1, false, "Lo único pendiente son los módulos que vencen, más abajo.")]
    [InlineData(0, true, "No hay nada más pendiente, aunque no se han podido comprobar los módulos que vencen (más abajo).")]
    public async Task SinAvisos_SoloDiceQueNoHayNadaSiSePudieronComprobarLosModulos(int expiring, bool unread, string expected)
    {
        var quiet = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped<IPlatformDashboardReader>(_ => new Nothing());
            services.AddScoped<ICenterModuleRepository>(_ => new Expiring(expiring, unread));
        }));
        var client = await EnterAsync(quiet, await SeedOperatorAsync());

        var centers = await MainAsync(client, "/Plataforma");

        var block = Regex.Match(centers, "<section[^>]*aria-labelledby=\"atencion\".*?</section>", RegexOptions.Singleline).Value;
        Assert.Contains(expected, block);
        Assert.DoesNotContain("<ul", block);
    }

    [Fact]
    public void ElAvisoDeQuienNoPuedeEntrar_LlevaACuentas_SiSusAdministracionesSonDeVariosCentros()
    {
        var shared = Center("Compartido", [CenterServiceType.Residencia], canEnter: false) with { AdministrationOnlyShared = true };
        var alone = Center("Solo", [CenterServiceType.Residencia], canEnter: false);

        var lines = new PlatformAttentionViewModel([shared, alone], new PlatformInvitations([], 0, 0, 0), false, false).Lines;

        Assert.Equal([("Compartido", true), ("Solo", false)], lines.Select(l => (l.CenterName!, l.ResolvedInAccounts)));
    }

    [Fact]
    public void LasCifras_SeparanActivosEInactivos_YLosCentrosNuevosSonLosDeLosUltimos30Dias()
    {
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        PlatformCenterFigures Created(string name, int daysAgo, bool active, params PlatformUnitCount[] units) =>
            Center(name, [CenterServiceType.Residencia], active: active, units: units) with { CreatedAt = now.AddDays(-daysAgo) };
        var model = new PlatformPanelViewModel(now.UtcDateTime, now,
            [
                Created("A", 29, true, new PlatformUnitCount(CenterServiceType.Residencia, true, 2), new PlatformUnitCount(CenterServiceType.CentroDeDia, true, 1)),
                Created("B", 30, true, new PlatformUnitCount(CenterServiceType.Residencia, false, 4)),
                Created("C", 31, false),
            ], null, null, DashboardPeriod.At(DashboardRange.SieteDias, now, CenterTime.Madrid), null);

        var cards = PlatformPanelDisplay.Cards(model).ToDictionary(c => c.Title);

        Assert.Equal("3", cards["Centros"].Value);
        Assert.Equal("2", cards["Centros activos"].Value);
        Assert.Equal(["Inactivos: 1", "Dados de alta en los últimos 30 días: 2"], cards["Centros activos"].Details);
        Assert.Equal("3", cards["Unidades activas"].Value);
        Assert.Equal(["De Residencia: 2", "De Centro de Día: 1", "Inactivas, aparte: 4"], cards["Unidades activas"].Details);
    }

    [Fact]
    public async Task ElPanel_EnsenaLosAccesosDe7O30Dias_LasCuentasBloqueadas_YLasPasskeys()
    {
        var center = await SeedCenterAsync();
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("INSERT INTO dbo.eventos_acceso (id, ocurrido_en, tipo, ip) VALUES (NEWID(), SYSUTCDATETIME(), 'CONTRASENA_FALLIDA', N'203.0.113.9')");
        }

        var client = await EnterAsync(factory, await SeedOperatorAsync());

        var week = await MainAsync(client, "/Plataforma/Panel");
        var month = await MainAsync(client, "/Plataforma/Panel?periodo=30d");

        foreach (var text in new[]
                 {
                     "Accesos", "Entradas correctas", "Intentos fallidos", "también las de familias y las de Plataforma", "Cuentas bloqueadas ahora",
                     "Cuentas con passkey", "Con passkey",
                 })
        {
            Assert.Contains(text, week);
        }

        Assert.Contains("0 de 1", RowOf(week, center.Name));
        static string Selected(string page) =>
            Regex.Matches(page, "<a\\s[^>]*aria-current=\"page\"[^>]*>").Select(m => m.Value).Single(a => a.Contains("periodo="));
        Assert.Contains("href=\"/Plataforma/Panel?periodo=7d#accesos\"", Selected(week));
        Assert.Contains("href=\"/Plataforma/Panel?periodo=30d#accesos\"", Selected(month));
        Assert.Contains(">Día</th>", week);
        Assert.Contains(">Semana</th>", month);
        // El panel no enseña de quién ni desde dónde.
        Assert.DoesNotContain("203.0.113.9", week + month);

        // Un fallo de ahora suma en el último tramo, el de hoy.
        static int FailuresToday(string page) => int.Parse(Regex.Matches(page, "Entradas \\d+ · Fallidos (\\d+)").Last().Groups[1].Value);
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("INSERT INTO dbo.eventos_acceso (id, ocurrido_en, tipo) VALUES (NEWID(), SYSUTCDATETIME(), 'CONTRASENA_FALLIDA')");
        }

        Assert.True(FailuresToday(await MainAsync(client, "/Plataforma/Panel")) >= FailuresToday(week) + 1);

        // No hay 12 meses: pedirlos abre 7 días.
        var year = await MainAsync(client, "/Plataforma/Panel?periodo=12m");
        Assert.Contains("href=\"/Plataforma/Panel?periodo=7d#accesos\"", Selected(year));
        Assert.DoesNotContain("12 meses", year);
    }

    [Fact]
    public void LasTarjetasDeBloqueadasYPasskeys_EnsenanSuCifra_YElDenominadorSumaTodasLasCuentasDelCentro()
    {
        var center = CenterId.From(Guid.NewGuid());
        var now = new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
        var accounts = new PlatformAccounts(10, 2, 1, [new PlatformCenterAccounts(center, 5, 2, 1, new Dictionary<SystemProfile, int>(), 4)], 3, 6);
        var model = new PlatformPanelViewModel(now.UtcDateTime, now, [], accounts, null, DashboardPeriod.At(DashboardRange.SieteDias, now, CenterTime.Madrid), null);

        var cards = PlatformPanelDisplay.Cards(model).ToDictionary(c => c.Title);

        Assert.Equal("3", cards["Cuentas bloqueadas ahora"].Value);
        Assert.Equal("6", cards["Cuentas con passkey"].Value);
        Assert.Equal(["De 10 cuentas de personal"], cards["Cuentas con passkey"].Details);
        Assert.Equal("4 de 8", PlatformPanelDisplay.Passkeys(accounts, center));
    }

    [Fact]
    public void LosAccesos_SeSumanPorSemanaEnElPeriodoLargo_SinContarLoQueQuedaFuera()
    {
        // 10/12/2026 es jueves: los 30 días empiezan el 11/11 (miércoles) y el último tramo va del lunes 7 al jueves 10.
        var period = DashboardPeriod.At(DashboardRange.TreintaDias, new DateTimeOffset(2026, 12, 10, 12, 0, 0, TimeSpan.Zero), CenterTime.Madrid);

        var chart = PlatformPanelDisplay.Accesses(period,
        [
            new(new DateOnly(2026, 11, 10), AccessEventType.Entrada, 100),
            new(new DateOnly(2026, 11, 11), AccessEventType.Entrada, 2),
            new(new DateOnly(2026, 12, 7), AccessEventType.Entrada, 3),
            new(new DateOnly(2026, 12, 10), AccessEventType.EntradaPasskey, 4),
            new(new DateOnly(2026, 12, 10), AccessEventType.ContrasenaFallida, 1),
            new(new DateOnly(2026, 12, 10), AccessEventType.InvitacionNoValida, 5),
        ]);

        Assert.Equal("11/11 a 15/11", chart.Rows[0].Label);
        Assert.Equal([2, 0], chart.Rows[0].Values);
        Assert.Equal("07/12 a 10/12", chart.Rows[^1].Label);
        Assert.Equal([7, 6], chart.Rows[^1].Values);
        Assert.Equal("Entradas 7 · Fallidos 6", chart.Rows[^1].Text);
        Assert.Equal(9, chart.Rows.Sum(r => r.Values[0]));
    }

    private sealed class Nothing : IPlatformDashboardReader
    {
        public Task<IReadOnlyList<PlatformCenterFigures>> ReadCentersAsync(PlatformAccess access, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PlatformCenterFigures>>([]);

        public Task<PlatformAccounts> ReadAccountsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default) =>
            Task.FromResult(new PlatformAccounts(0, 0, 0, [], 0, 0));

        public Task<IReadOnlyList<PlatformAccessCount>> ReadAccessCountsAsync(PlatformAccess access, DateOnly from, DateOnly to, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<PlatformAccessCount>>([]);

        public Task<PlatformInvitations> ReadInvitationsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default) =>
            Task.FromResult(new PlatformInvitations([], 0, 0, 0));
    }

    private sealed class Expiring(int count, bool unread) : ICenterModuleRepository
    {
        public Task<IReadOnlyList<PlatformExpiringModule>> ListExpiringAsync(PlatformAccess access, DateOnly from, DateOnly until, CancellationToken ct = default) =>
            unread ? throw new InvalidOperationException("Fallo de prueba.")
                : Task.FromResult<IReadOnlyList<PlatformExpiringModule>>(Enumerable.Range(0, count)
                    .Select(_ => new PlatformExpiringModule(CenterId.From(Guid.NewGuid()), "Centro ficticio", "DICTADO_VOZ", until, [CenterServiceType.Residencia])).ToList());

        public Task<CenterModuleChange?> FindLastAsync(CenterId centerId, string moduleCode, CancellationToken ct = default) => Task.FromResult<CenterModuleChange?>(null);

        public Task<IReadOnlyList<PlatformModuleChange>> ListChangesAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default) => throw new NotSupportedException();

        public Task<string> AppendAsync(PlatformAccess access, NewCenterModuleChange change, DateOnly today, CancellationToken ct = default) => throw new NotSupportedException();
    }

    [Fact]
    public void LosCentrosPorServicio_SumanElTotal_YRecorrenTodosLosTipos()
    {
        var centers = new[]
        {
            Center("A", [CenterServiceType.Residencia]), Center("B", [CenterServiceType.Residencia]),
            Center("C", [CenterServiceType.Residencia, CenterServiceType.CentroDeDia]),
        };

        var groups = PlatformPanelDisplay.ServiceGroups(centers);

        Assert.Equal([("Solo Residencia", 2), ("Solo Centro de Día", 0), ("Residencia y Centro de Día", 1)], groups);
        Assert.Equal(centers.Length, groups.Sum(g => g.Centers));
        // Un tipo nuevo sale solo, sin tocar el panel (ADR 0020, punto 23).
        Assert.All(Enum.GetValues<CenterServiceType>(), type => Assert.Contains(groups, g => g.Group == PlatformPanelDisplay.ServiceGroup([type])));
    }
}
