using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Models;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Asistencia diaria del Centro de Día (ADR 0019, script 0115), pantallas por HTTP y con SQL real: solo existe en un Centro de Día, está apagada hasta que Administración la activa con las dos
/// confirmaciones y, una vez activa, enseña la lista del día. Los casos de uso y el almacén tienen sus propias pruebas de integración.
/// </summary>
public class AsistenciaPaginasTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Token = "__RequestVerificationToken";
    private const string PlatformCenterId = "5F3A1C00-0000-4000-8000-000000000001";

    private static SqlConnectionFactory Db => new(WebAppFactory.TestConnectionString);

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private HttpClient NewClient() => factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private async Task<HttpClient> LoginPlatformAsync()
    {
        var accountId = Guid.NewGuid();
        var subject = $"asis-plat-{Guid.NewGuid():N}"[..28];
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync($"""
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @accountId, '{PlatformCenterId}', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
                """, new { accountId, subject });
        }

        return await LoginAsync(subject);
    }

    private async Task<HttpClient> LoginAsync(string subject)
    {
        var client = NewClient();
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(client, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    /// <summary>Crea un centro del tipo pedido por el alta real de Plataforma y entra con una Administración propia de ese centro.</summary>
    private Task<HttpClient> LoginAdminOfNewCenterAsync(string type) => LoginOfNewCenterAsync(type, "ADMINISTRACION");

    /// <summary>El centro que creó la última llamada a <see cref="LoginOfNewCenterAsync"/>.</summary>
    private Guid _centerId;

    private async Task<HttpClient> LoginOfNewCenterAsync(string type, string profile)
    {
        var platform = await LoginPlatformAsync();
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var name = $"Centro Asistencia {suffix} (ficticio)";
        var page = await platform.GetStringAsync("/Plataforma/NuevoCentro");
        var response = await platform.PostAsync("/Plataforma/NuevoCentro", new FormUrlEncodedContent(
        [
            new(Token, ExtractValue(page, Token)), new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.NombreCentro", name), new("Form.NombreUnidad", "Sala 1"),
            new("Form.IdentificadorAdministrador", $"asis-admin-{suffix}"), new("Form.NombreAdministrador", "Admin Asistencia (ficticio)"),
            new("Form.TipoDeServicio", type), new("Form.ConfirmoTipo", "true"),
        ]));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        var accountId = Guid.NewGuid();
        var subject = $"asis-adm-{Guid.NewGuid():N}"[..28];
        using (var connection = await Db.OpenAsync())
        {
            var centerId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.centros WITH (NOLOCK) WHERE nombre_visible = @name", new { name });
            Assert.NotEqual(Guid.Empty, centerId);
            _centerId = centerId;
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId)
                """, new { accountId, subject, centerId, profile });
        }

        return await LoginAsync(subject);
    }

    [Fact]
    public async Task Una_Residencia_no_tiene_asistencia_y_vuelve_al_inicio_con_un_aviso()
    {
        var admin = await LoginAdminOfNewCenterAsync("Residencia");

        var response = await admin.GetAsync("/Asistencia");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/", response.Headers.Location!.OriginalString);
        Assert.DoesNotContain("href=\"/Asistencia\"", await admin.GetStringAsync("/Administracion"));
    }

    [Theory]
    [InlineData("CentroDeDia")]
    [InlineData("Residencia")]
    public async Task Sin_el_tipo_del_centro_se_avisa_y_las_pantallas_de_un_solo_tipo_no_se_abren_ni_guardan(string type)
    {
        var working = await LoginAdminOfNewCenterAsync(type);
        string subject;
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND cuenta.sujeto_externo LIKE 'asis-adm-%' AND cuenta.sujeto_externo NOT LIKE 'asis-admin-%'",
                new { centerId = _centerId }))!;
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
        }

        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterType)).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        async Task<string> FollowAsync(HttpResponseMessage response, string target)
        {
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal(target, response.Headers.Location!.OriginalString);
            return WebUtility.HtmlDecode(await failing.GetStringAsync(target));
        }

        Assert.DoesNotContain(ResidApp.Web.Security.UnreadCenterData.TypeNotice, WebUtility.HtmlDecode(await working.GetStringAsync("/Administracion")));
        var home = await failing.GetStringAsync("/Administracion");
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeNotice, WebUtility.HtmlDecode(home));

        // El horario sugerido de los comunicados depende del tipo: ni se enseña ni se rellena.
        Assert.Contains("Ver el horario sugerido", WebUtility.HtmlDecode(await working.GetStringAsync("/Administracion/HorarioComunicados")));
        var schedule = WebUtility.HtmlDecode(await failing.GetStringAsync("/Administracion/HorarioComunicados?sugeridos=true"));
        Assert.Contains("No se ha podido cargar el horario sugerido", schedule);
        Assert.DoesNotContain("Ver el horario sugerido", schedule);
        Assert.DoesNotContain("El horario sugerido es", schedule);
        Assert.DoesNotContain("Aquí tienes el horario sugerido", schedule);

        var attendance = await FollowAsync(await failing.GetAsync("/Asistencia"), "/");
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeBlocked, attendance);
        Assert.DoesNotContain("solo existe en un Centro de Día", attendance);

        var rooms = await FollowAsync(await failing.GetAsync($"/Administracion/Habitaciones?unidadId={unit}"), "/Administracion/Estructura");
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeBlocked, rooms);
        var created = await failing.PostAsync("/Administracion/NuevaHabitacion", new FormUrlEncodedContent(
            [new(Token, ExtractValue(home, Token)), new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", unit.ToString()), new("Form.Nombre", "Habitación inventada")]));
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeBlocked, await FollowAsync(created, "/Administracion/Estructura"));
        using var check = await Db.OpenAsync();
        Assert.Equal(0, await check.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = @centerId", new { centerId = _centerId }));
    }

    [Theory]
    [InlineData("CentroDeDia")]
    [InlineData("Residencia")]
    public async Task Sin_el_tipo_del_centro_ninguna_accion_de_un_solo_tipo_se_ejecuta_y_el_Panel_no_pinta_la_ocupacion(string type)
    {
        var working = await LoginAdminOfNewCenterAsync(type);
        string subject;
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND cuenta.sujeto_externo LIKE 'asis-adm-%' AND cuenta.sujeto_externo NOT LIKE 'asis-admin-%'",
                new { centerId = _centerId }))!;
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
        }

        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterType)).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var token = ExtractValue(await failing.GetStringAsync("/Administracion"), Token);
        var resident = Guid.NewGuid();
        var other = Guid.NewGuid();

        // Cada acción de un solo tipo vuelve con el aviso del tipo ilegible, también al enviar el formulario; ninguna llega a ejecutarse.
        async Task BlockedAsync(string method, string url, string target, params (string Name, string Value)[] fields)
        {
            var response = method == "GET"
                ? await failing.GetAsync(url)
                : await failing.PostAsync(url, new FormUrlEncodedContent(fields.Select(f => new KeyValuePair<string, string>(f.Name, f.Value)).Append(new(Token, token))));
            Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{method} {url}: {(int)response.StatusCode}");
            Assert.Equal(target, response.Headers.Location!.OriginalString);
            Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeBlocked, WebUtility.HtmlDecode(await failing.GetStringAsync(target)));
        }

        await BlockedAsync("GET", "/Asistencia", "/");
        await BlockedAsync("GET", $"/Asistencia/Pauta?residenteId={resident}", "/");
        await BlockedAsync("GET", "/Asistencia/Ausencias", "/");
        await BlockedAsync("GET", "/Asistencia/Seguimiento", "/");
        await BlockedAsync("GET", "/Asistencia/Ajustes", "/");
        await BlockedAsync("POST", "/Asistencia/Anotar", "/", ("residenteId", resident.ToString()), ("fecha", "2026-12-01"), ("estado", "Presente"));
        await BlockedAsync("POST", "/Asistencia/Pauta", "/", ("residenteId", resident.ToString()), ("version", "0"), ("dias", "1"));
        await BlockedAsync("POST", "/Asistencia/RegistrarAusencia", "/", ("residenteId", resident.ToString()), ("desde", "2026-12-01"), ("hasta", "2026-12-02"), ("motivo", "Vacaciones"));
        await BlockedAsync("POST", "/Asistencia/AnularAusencia", "/", ("ausenciaId", other.ToString()));
        await BlockedAsync("POST", "/Asistencia/AcortarAusencia", "/", ("ausenciaId", other.ToString()), ("nuevoHasta", "2026-12-01"));
        await BlockedAsync("POST", "/Asistencia/Ajustes", "/", ("version", "0"), ("encender", "true"), ("informada", "true"), ("eipd", "true"));

        const string Structure = "/Administracion/Estructura";
        await BlockedAsync("GET", $"/Administracion/Habitaciones?unidadId={unit}", Structure);
        await BlockedAsync("GET", $"/Administracion/NombreHabitacion?unidadId={unit}&habitacionId={other}", Structure);
        await BlockedAsync("GET", $"/Administracion/NombrePlaza?unidadId={unit}&plazaId={other}", Structure);
        await BlockedAsync("POST", "/Administracion/NuevaHabitacion", Structure, ("Form.OperacionId", Guid.NewGuid().ToString()), ("Form.UnidadId", unit.ToString()), ("Form.Nombre", "Habitación inventada"));
        await BlockedAsync("POST", "/Administracion/NuevaPlaza", Structure, ("Form.OperacionId", Guid.NewGuid().ToString()), ("Form.UnidadId", unit.ToString()), ("Form.HabitacionId", other.ToString()), ("Form.Nombre", "Plaza inventada"));
        await BlockedAsync("POST", "/Administracion/NombreHabitacion", Structure, ("Form.UnidadId", unit.ToString()), ("Form.Id", other.ToString()), ("Form.Nombre", "Otro nombre"));
        await BlockedAsync("POST", "/Administracion/NombrePlaza", Structure, ("Form.UnidadId", unit.ToString()), ("Form.Id", other.ToString()), ("Form.Nombre", "Otro nombre"));
        await BlockedAsync("POST", "/Administracion/EstadoHabitacion", Structure, ("unidadId", unit.ToString()), ("habitacionId", other.ToString()), ("activa", "false"));
        await BlockedAsync("POST", "/Administracion/EstadoPlaza", Structure, ("unidadId", unit.ToString()), ("plazaId", other.ToString()), ("activa", "false"));
        using (var check = await Db.OpenAsync())
        {
            Assert.Equal(0, await check.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = @centerId", new { centerId = _centerId }));
            Assert.Equal(0, await check.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.asistencia_dia WHERE centro_id = @centerId", new { centerId = _centerId }));
        }

        // El Panel de gestión no pinta como propia de una Residencia una ocupación que no se sabe si existe.
        const string Unread = "No se ha podido comprobar el tipo de tu centro, así que no se enseña la ocupación. Vuelve a intentarlo.";
        var panel = WebUtility.HtmlDecode(await working.GetStringAsync("/Administracion/Panel"));
        Assert.DoesNotContain(Unread, panel);
        Assert.Equal(type == "Residencia", panel.Contains("Ocupación actual", StringComparison.Ordinal));
        var panelUnread = WebUtility.HtmlDecode(await failing.GetStringAsync("/Administracion/Panel"));
        Assert.Contains(Unread, panelUnread);
        Assert.DoesNotContain("Ocupación actual", panelUnread);
        Assert.DoesNotContain("Ocupación", panelUnread);
        Assert.DoesNotContain("Ocupación por unidad y edificio", panelUnread);
        Assert.DoesNotContain("Residentes, plazas, altas", panelUnread);

        // La tarjeta del Panel en el Inicio tampoco promete una ocupación que no se sabe si existe.
        Assert.Equal(type == "Residencia", WebUtility.HtmlDecode(await working.GetStringAsync("/")).Contains("Cifras y gráficos de ocupación", StringComparison.Ordinal));
        Assert.DoesNotContain("Cifras y gráficos de ocupación", WebUtility.HtmlDecode(await failing.GetStringAsync("/")));
    }

    [Fact]
    public async Task En_un_Centro_de_Dia_la_asistencia_viene_apagada_y_Administracion_la_activa_con_las_dos_confirmaciones()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        Assert.Contains("href=\"/Asistencia\"", await admin.GetStringAsync("/Administracion"));

        // Apagada: Administración va directa a los ajustes.
        var first = await admin.GetAsync("/Asistencia");
        Assert.Equal(HttpStatusCode.Redirect, first.StatusCode);
        Assert.Equal("/Asistencia/Ajustes", first.Headers.Location!.OriginalString);
        var settings = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Ajustes"));
        Assert.Contains("Ahora la asistencia está desactivada.", settings);
        Assert.Contains("Antes de activarla, confirma estas dos cosas", settings);

        // Sin las dos confirmaciones no se activa.
        var rejected = await admin.PostAsync("/Asistencia/Ajustes", new FormUrlEncodedContent(
            [new(Token, ExtractValue(settings, Token)), new("version", ExtractValue(settings, "version")), new("encender", "true"), new("informada", "true")]));
        Assert.Contains("tienes que marcar las dos confirmaciones", WebUtility.HtmlDecode(await rejected.Content.ReadAsStringAsync()));

        var activated = await admin.PostAsync("/Asistencia/Ajustes", new FormUrlEncodedContent(
            [new(Token, ExtractValue(settings, Token)), new("version", ExtractValue(settings, "version")), new("encender", "true"), new("informada", "true"), new("eipd", "true")]));
        Assert.Equal(HttpStatusCode.Redirect, activated.StatusCode);
        Assert.Contains("Ahora la asistencia está activada.", WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Ajustes")));

        // Activa: la lista del día se abre; Administración la lee pero no ve botones para anotar.
        var list = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia"));
        Assert.Contains("Asistencia del", list);
        Assert.DoesNotContain("name=\"estado\"", list);
        Assert.DoesNotContain("termine el horario del centro", list); // quien solo lee no marca nada: no se le dice cuándo marcar
        Assert.Contains("Ausencias programadas", WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Ausencias")));

        // La lista de seguimiento: solo una consulta, con el texto fijo que dice lo que no es, sin caché y sin contador ni lenguaje de riesgo.
        Assert.Contains("href=\"/Asistencia/Seguimiento\"", list);
        var followUp = await admin.GetAsync("/Asistencia/Seguimiento");
        Assert.Equal(HttpStatusCode.OK, followUp.StatusCode);
        Assert.Contains("no-store", followUp.Headers.CacheControl!.ToString());
        var followUpPage = WebUtility.HtmlDecode(await followUp.Content.ReadAsStringAsync());
        Assert.Contains("Esto no es un aviso de seguridad.", followUpPage);
        Assert.Contains("Esta pantalla no se imprime.", followUpPage);
        Assert.Contains("Nadie lleva 3 o más días seguidos", followUpPage);
        Assert.Contains("Todas las personas tienen pauta.", followUpPage);
        Assert.DoesNotContain("riesgo", followUpPage, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task La_lista_de_seguimiento_pinta_la_fila_de_quien_lleva_tres_dias_sin_venir_con_sus_causas_y_sin_la_nota()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        var (resident, accountId, _) = await AddResidentAsync("Persona en seguimiento (ficticia)");
        using (var connection = await Db.OpenAsync())
        {
            // La ficha es de hace tres días y en los tres consta «No vino».
            await connection.ExecuteAsync("""
                UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -3, creado_en) WHERE id = @resident;
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -3, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident ORDER BY vigente_desde;
                """, new { resident });
            foreach (var (back, cause, note) in new[] { (3, "AVISO_FAMILIA", null), (2, "SIN_AVISO", null), (1, "OTRO", "nota que no sale") })
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.asistencia_dia (id, centro_id, residente_id, fecha, numero, estado_codigo, causa_codigo, nota, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
                    VALUES (NEWID(), @centerId, @resident, @date, 1, 'NO_ASISTIO', @cause, @note, @accountId, 'ENFERMERIA', SYSUTCDATETIME())
                    """, new { centerId = _centerId, resident, date = today.AddDays(-back).ToDateTime(TimeOnly.MinValue), cause, note, accountId });
            }
        }

        static List<string> Cells(string page) => Regex.Matches(
                Regex.Match(page, "aria-labelledby=\"faltas-titulo\".*?</table>", RegexOptions.Singleline).Value, "<t[hd][^>]*>(.*?)</t[hd]>", RegexOptions.Singleline)
            .Select(cell => Regex.Replace(Regex.Replace(cell.Groups[1].Value, "<[^>]+>", " "), @"\s+", " ").Trim()).Skip(4).ToList();
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Seguimiento"));

        var cells = Cells(page);
        Assert.Equal(4, cells.Count);
        // No ha venido nunca: dice desde qué día se ha mirado, aquí el de la ficha.
        Assert.Equal(["Persona en seguimiento (ficticia) Sala 1", "3", $"No consta desde el {AsistenciaDisplay.Date(today.AddDays(-3))}"], cells.Take(3));
        foreach (var cause in new[] { AttendanceCause.AvisoFamilia, AttendanceCause.SinAviso, AttendanceCause.Otro })
        {
            Assert.Contains(EnumDisplay.Label(cause), cells[3]);
        }

        Assert.Contains("No hay personas con días recientes sin anotar.", page);
        Assert.DoesNotContain("nota que no sale", page);

        // Si hoy ya está anotado que ha venido, la cuenta (hasta ayer) no cambia y la fila lo dice.
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.asistencia_dia (id, centro_id, residente_id, fecha, numero, estado_codigo, causa_codigo, nota, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
                VALUES (NEWID(), @centerId, @resident, @date, 1, 'ASISTIO', NULL, NULL, @accountId, 'ENFERMERIA', SYSUTCDATETIME())
                """, new { centerId = _centerId, resident, date = today.ToDateTime(TimeOnly.MinValue), accountId });
        }

        Assert.Equal(["3", AsistenciaDisplay.Date(today)], Cells(WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Seguimiento"))).Skip(1).Take(2));
    }

    /// <summary>Un residente activo en el último centro creado, con la cuenta de Administración y la unidad usadas.</summary>
    private async Task<(Guid Resident, Guid AdminAccount, Guid Unit)> AddResidentAsync(string name)
    {
        using var connection = await Db.OpenAsync();
        var (accountId, unitId) = await connection.QuerySingleAsync<(Guid, Guid)>("""
            SELECT (SELECT TOP (1) cuenta_id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'),
                   (SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @centerId)
            """, new { centerId = _centerId });
        var resident = await new SqlResidentRepository(Db).CreateWithInitialLocationAsync(new CreateResidentInput(
            AccountId.From(accountId), SystemProfile.Administracion, CenterId.From(_centerId), UnitId.From(unitId), name,
            new DateOnly(1940, 5, 20), DocumentedSexCode.NoConsta, null, null, null, null, null, Guid.NewGuid(), LocationPending: true));
        return (resident.ResidentId.Value, accountId, unitId);
    }

    [Fact]
    public async Task Anotar_lleva_el_aviso_a_la_fila_no_ofrece_dias_anteriores_a_la_ficha_y_las_ausencias_no_son_una_tabla()
    {
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        var (resident, adminAccount, unit) = await AddResidentAsync("Persona de la lista (ficticia)");
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = _centerId, unit, adminAccount });
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);

        // Un día anterior a la ficha: la persona no sale en la lista de ese día (desde el 0127, solo quien ese día estaba en una unidad de Centro de Día) y no hay botones.
        var before = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Asistencia?fecha={today.AddDays(-1):yyyy-MM-dd}"));
        Assert.DoesNotContain("Persona de la lista (ficticia)", before);
        Assert.DoesNotContain("name=\"estado\"", before);

        var list = await nurse.GetStringAsync("/Asistencia");
        Assert.Contains("name=\"estado\"", list);
        Assert.DoesNotContain("data-foco-aviso", list);
        // CJ: hay quien llega con horas de retraso y «No vino» se marca al terminar el horario.
        Assert.Contains("si aún no sabes si vendrá, espera a que termine el horario del centro para marcar «No vino»", WebUtility.HtmlDecode(list));

        // El resultado de anotar, también si falla, sale dentro de la fila de esa persona y es el único aviso que pide el foco.
        async Task<string> PostAndReadAsync(string url, params (string Key, string Value)[] fields)
        {
            var response = await nurse.PostAsync(url, new FormUrlEncodedContent(
                fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, ExtractValue(list, Token)))));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return WebUtility.HtmlDecode(await nurse.GetStringAsync(response.Headers.Location));
        }

        foreach (var (state, expected) in new[] { ("NoAsistio", "Revisa lo anotado"), ("Asistio", "Anotado.") })
        {
            var page = await PostAndReadAsync("/Asistencia/Anotar", ("residenteId", resident.ToString()), ("fecha", today.ToString("yyyy-MM-dd")), ("estado", state));
            Assert.Single(Regex.Matches(page, "data-foco-aviso"));
            var row = Regex.Match(page, "<li class=\"list-group-item\">.*?</li>", RegexOptions.Singleline).Value;
            Assert.Matches($"data-foco-aviso>\\s*{Regex.Escape(expected)}", row);
        }

        var absences = await PostAndReadAsync("/Asistencia/RegistrarAusencia",
            ("residenteId", resident.ToString()), ("desde", today.ToString("yyyy-MM-dd")), ("hasta", today.AddDays(2).ToString("yyyy-MM-dd")), ("motivo", "Vacaciones"));
        Assert.DoesNotContain("<table", absences);
        var item = Regex.Match(absences, "<li class=\"list-group-item\">.*?</li>", RegexOptions.Singleline).Value;
        foreach (var expected in new[] { "Persona de la lista (ficticia)", $"Del {today:dd/MM/yyyy} al {today.AddDays(2):dd/MM/yyyy}", "Motivo: Vacaciones", ">Acortar<", ">Anular<" })
        {
            Assert.Contains(expected, item);
        }
    }

    // Decisión de Orlando del 2026-12-21 (ADR 0019): quien gestiona las ausencias ve qué día y con qué perfil se registró cada una y su último acortamiento, sin nombres. Y la ayuda de la nota dice lo que
    // pidió el DPO (3.2, punto 3).
    [Theory]
    [InlineData("ADMINISTRACION", true)]
    [InlineData("ENFERMERIA", true)]
    [InlineData("AUXILIAR", false)]
    [InlineData("MEDICINA", false)]
    public async Task Cada_ausencia_dice_que_dia_y_con_que_perfil_se_registro_y_se_acorto_solo_a_quien_las_gestiona(string profile, bool shown)
    {
        var client = await LoginOfNewCenterAsync("CentroDeDia", profile);
        var (resident, adminAccount, unit) = await AddResidentAsync("Persona con ausencia (ficticia)");
        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = @profile AND @profile <> 'ADMINISTRACION';
                UPDATE dbo.cuentas SET nombre_visible = N'Cuenta que registra (ficticia)' WHERE id = @adminAccount;
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
                DECLARE @absence UNIQUEIDENTIFIER = NEWID();
                INSERT INTO dbo.ausencias_programadas (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@absence, @centerId, @resident, N'REGISTRADA', @absence, @from, @to, N'VACACIONES', @adminAccount, N'ADMINISTRACION', SYSUTCDATETIME());
                INSERT INTO dbo.ausencias_programadas (id, centro_id, residente_id, tipo_codigo, ausencia_id, hasta, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (NEWID(), @centerId, @resident, N'ACORTADA', @absence, @shortened, N'REGRESO_ANTES', @adminAccount, N'ADMINISTRACION', SYSUTCDATETIME());
                """, new
            {
                centerId = _centerId, unit, adminAccount, resident, profile,
                from = today.ToDateTime(TimeOnly.MinValue), to = today.AddDays(9).ToDateTime(TimeOnly.MinValue), shortened = today.AddDays(4).ToDateTime(TimeOnly.MinValue),
            });
        }

        var absences = WebUtility.HtmlDecode(await client.GetStringAsync("/Asistencia/Ausencias"));
        Assert.Contains($"Del {today:dd/MM/yyyy} al {today.AddDays(4):dd/MM/yyyy}", absences);
        foreach (var text in new[]
                 {
                     $"Registrada el {today:dd/MM/yyyy} por Administración.", $"Acortada el {today:dd/MM/yyyy} por Administración.",
                     "ven en cada ausencia qué día se registró o se acortó y con qué perfil, sin el nombre de quien lo hizo.",
                 })
        {
            Assert.Equal(shown, absences.Contains(text, StringComparison.Ordinal));
        }

        Assert.DoesNotContain("Cuenta que registra", Regex.Match(absences, "<main.*</main>", RegexOptions.Singleline).Value);

        // Un día que no toca se dice en la lista y aun así se puede anotar (Administración solo lee).
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.asistencia_pauta (id, centro_id, residente_id, numero, dias_esperados, vigente_desde, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, @resident, 1, @days, '0001-01-01', @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
                """, new { centerId = _centerId, resident, adminAccount, days = ResidApp.Domain.Attendance.AttendanceRules.Mask(today.AddDays(1).DayOfWeek) });
        }

        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Asistencia"));
        Assert.Contains("No toca este día según su pauta", list);
        Assert.Equal(profile != "ADMINISTRACION", list.Contains("name=\"estado\"", StringComparison.Ordinal));
        Assert.Equal(profile != "ADMINISTRACION", list.Contains(
            "No escribas enfermedades, diagnósticos, ingresos, nombres de otras personas ni lo que haya contado la familia sobre la salud.", StringComparison.Ordinal));
    }

    // Decisiones de Orlando del 2026-12-21 (ADR 0019): el nombre no va en los aria-label, pero el lector de pantalla lo sigue diciendo; se avisa al elegir una fecha pasada (o futura, en la pauta) y a quien
    // anota se le dice que queda registrado. Enseñar el aviso que toca lo hace aviso-fecha.js: aquí se comprueba lo que recibe.
    [Fact]
    public async Task Las_etiquetas_toman_el_nombre_del_encabezado_las_fechas_llevan_su_aviso_y_a_quien_anota_se_le_dice_que_queda_registrado()
    {
        const string Name = "Persona de las etiquetas (ficticia)";
        const string Recorded = "Queda registrado quién anota cada día.";
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        var (resident, adminAccount, unit) = await AddResidentAsync(Name);
        string adminSubject;
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = _centerId, unit, adminAccount });
            adminSubject = (await connection.ExecuteScalarAsync<string>("SELECT sujeto_externo FROM dbo.cuentas WHERE id = @adminAccount", new { adminAccount }))!;
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        async Task<string> ReadAsync(string url) => WebUtility.HtmlDecode(await nurse.GetStringAsync(url));
        async Task PostAsync(string from, string url, params (string Key, string Value)[] fields)
        {
            var token = ExtractValue(await nurse.GetStringAsync(from), Token);
            var response = await nurse.PostAsync(url, new FormUrlEncodedContent(fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, token))));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        // Lo que diría el lector de pantalla: el aria-label del propio formulario seguido del texto del encabezado al que apunta.
        static string Spoken(string page, string action)
        {
            var form = Regex.Match(page, $"<form[^>]*action=\"/Asistencia/{action}\"[^>]*>").Value;
            string Attribute(string name) => Regex.Match(form, $" {name}=\"([^\"]*)\"").Groups[1].Value;
            return string.Join(' ', Attribute("aria-labelledby").Split(' ').Select(id =>
                id == Attribute("id") ? Attribute("aria-label") : Assert.Single(Regex.Matches(page, $"<h[23][^>]* id=\"{Regex.Escape(id)}\">([^<]*)</h[23]>")).Groups[1].Value));
        }

        var list = await ReadAsync("/Asistencia");
        Assert.Equal($"Anotar la asistencia de {Name}", Spoken(list, "Anotar"));
        Assert.Contains(Recorded, list);
        var admin = await LoginAsync(adminSubject);
        var adminList = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia"));
        Assert.Contains("Aquí solo ves lo que han anotado", adminList);
        Assert.DoesNotContain(Recorded, adminList); // Administración no anota

        await PostAsync("/Asistencia/Ausencias", "/Asistencia/RegistrarAusencia",
            ("residenteId", resident.ToString()), ("desde", today.ToString("yyyy-MM-dd")), ("hasta", today.AddDays(2).ToString("yyyy-MM-dd")), ("motivo", "Vacaciones"));
        var absences = await ReadAsync("/Asistencia/Ausencias");
        Assert.Equal($"Acortar la ausencia de {Name}", Spoken(absences, "AcortarAusencia"));
        Assert.Equal($"Anular la ausencia de {Name}", Spoken(absences, "AnularAusencia"));

        // La primera pauta vale desde siempre y no pide fecha; al cambiarla, sí.
        var patternUrl = $"/Asistencia/Pauta?residenteId={resident}";
        Assert.DoesNotContain("data-aviso-fecha", await ReadAsync(patternUrl));
        await PostAsync(patternUrl, "/Asistencia/Pauta", ("residenteId", resident.ToString()), ("version", "0"), ("dias", "Monday"));
        var pattern = await ReadAsync(patternUrl);

        foreach (var (page, field, kind, text) in new[]
                 {
                     (absences, "desde", "pasada", "Has elegido un primer día que ya ha pasado."),
                     (pattern, "valeDesde", "pasada", "Has elegido una fecha pasada."),
                     (pattern, "valeDesde", "futura", "Esta pauta empezará a contar ese día."),
                 })
        {
            Assert.Contains($"id=\"{field}\"", page);
            Assert.Contains($"role=\"status\" data-avisos-fecha=\"{field}\" data-hoy=\"{today:yyyy-MM-dd}\"", page);
            Assert.Matches($"data-aviso-fecha=\"{kind}\" hidden[^>]*>\\s*{Regex.Escape(text)}", page);
            Assert.Contains("/js/aviso-fecha.js", page);
        }

        foreach (var page in new[] { list, absences, pattern })
        {
            Assert.DoesNotMatch($"aria-label=\"[^\"]*{Regex.Escape(Name)}", page);
        }
    }

    [Fact]
    public async Task Una_ausencia_ya_terminada_sale_plegada_en_Terminadas_y_se_puede_anular()
    {
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        var (resident, adminAccount, unit) = await AddResidentAsync("Persona con ausencia pasada (ficticia)");
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
                -- Desde el 0127 una ausencia no empieza antes de la entrada en la unidad de día: la ficha y la entrada, de hace diez días (decisión 2 del ADR 0020).
                UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -10, creado_en) WHERE id = @resident;
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -10, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident ORDER BY vigente_desde;
                """, new { centerId = _centerId, unit, adminAccount, resident });
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        var empty = await nurse.GetStringAsync("/Asistencia/Ausencias");
        Assert.DoesNotContain("<details", empty);

        async Task<string> PostAndReadAsync(string url, params (string Key, string Value)[] fields)
        {
            var response = await nurse.PostAsync(url, new FormUrlEncodedContent(
                fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, ExtractValue(empty, Token)))));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            return WebUtility.HtmlDecode(await nurse.GetStringAsync(response.Headers.Location));
        }

        var page = await PostAndReadAsync("/Asistencia/RegistrarAusencia",
            ("residenteId", resident.ToString()), ("desde", today.AddDays(-4).ToString("yyyy-MM-dd")), ("hasta", today.AddDays(-2).ToString("yyyy-MM-dd")), ("motivo", "Vacaciones"));

        Assert.Contains("No hay ausencias programadas vigentes ni próximas.", page);
        var ended = Regex.Match(page, "<details[^>]*>.*?</details>", RegexOptions.Singleline).Value;
        Assert.DoesNotContain(" open", ended[..ended.IndexOf('>')]);
        foreach (var expected in new[]
                 { "Terminadas (1)", "Persona con ausencia pasada (ficticia)", $"Del {today.AddDays(-4):dd/MM/yyyy} al {today.AddDays(-2):dd/MM/yyyy}", "Motivo: Vacaciones", ">Acortar<", ">Anular<" })
        {
            Assert.Contains(expected, ended);
        }

        var after = await PostAndReadAsync("/Asistencia/AnularAusencia", ("ausenciaId", ExtractValue(ended, "ausenciaId")));
        Assert.Contains("Ausencia anulada.", after);
        Assert.DoesNotContain("<details", after);
    }

    [Theory]
    [InlineData(nameof(IAttendanceStore.ListDayAsync), "No se han podido cargar las personas, así que ahora no se puede registrar una ausencia. Vuelve a intentarlo.", ">Registrar</button>")]
    [InlineData(nameof(IAttendanceStore.ListEndedAbsencesAsync), "No se han podido cargar las ausencias terminadas. Vuelve a intentarlo.", null)]
    public async Task Ausencias_si_una_lista_no_se_puede_leer_lo_dice_y_no_la_da_por_vacia(string method, string unread, string? notOffered)
    {
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        var (_, adminAccount, unit) = await AddResidentAsync("Persona con lista ilegible (ficticia)");
        string subject;
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = _centerId, unit, adminAccount });
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = 'ENFERMERIA'",
                new { centerId = _centerId }))!;
        }

        var readable = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Asistencia/Ausencias"));
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => ResidentsFlowTests.FailMethod<IAttendanceStore>(services, method)))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync("/Asistencia/Ausencias"));

        Assert.DoesNotContain(unread, readable);
        Assert.Contains(unread, page);
        if (notOffered is not null)
        {
            Assert.Contains(notOffered, readable);
            Assert.DoesNotContain(notOffered, page);
        }
    }

    [Theory]
    [InlineData(nameof(IAttendanceStore.ReadCenterAsync))]
    [InlineData(nameof(IAttendanceStore.ListDayAsync))]
    public async Task La_asistencia_del_dia_si_no_se_puede_leer_lo_dice_y_no_la_da_por_vacia(string method)
    {
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        string subject;
        using (var connection = await Db.OpenAsync())
        {
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = 'ENFERMERIA'",
                new { centerId = _centerId }))!;
        }

        const string unread = "No se ha podido cargar la asistencia de este día. Vuelve a intentarlo.";
        var readable = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Asistencia"));
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => ResidentsFlowTests.FailMethod<IAttendanceStore>(services, method)))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync("/Asistencia"));

        Assert.DoesNotContain(unread, readable);
        Assert.Contains("No hay personas que anotar en tu ámbito.", readable);
        Assert.Contains(unread, page);
        Assert.DoesNotContain("No hay personas que anotar en tu ámbito.", page);
    }

    [Theory]
    [InlineData("ENFERMERIA", "/Asistencia/Pauta?residenteId=", nameof(IAttendanceStore.ReadPatternAsync), "No se ha podido cargar la pauta. Vuelve a intentarlo.")]
    [InlineData("ENFERMERIA", "/Asistencia/Ausencias?residenteId=", nameof(IAttendanceStore.ListAbsencesAsync), "No se han podido cargar las ausencias programadas. Vuelve a intentarlo.")]
    [InlineData("ADMINISTRACION", "/Asistencia/Seguimiento?residenteId=", nameof(IAttendanceStore.ListFollowUpAsync), "No se ha podido cargar la lista de seguimiento. Vuelve a intentarlo.")]
    public async Task Si_la_pantalla_pedida_no_se_puede_leer_se_vuelve_al_dia_diciendo_cual(string profile, string path, string method, string unread)
    {
        var client = await LoginOfNewCenterAsync("CentroDeDia", profile);
        var (resident, adminAccount, unit) = await AddResidentAsync("Persona con pantalla ilegible (ficticia)");
        string subject;
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = _centerId, unit, adminAccount });
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = @profile",
                new { centerId = _centerId, profile }))!;
        }

        // El residente solo lo usa la pauta (y filtra las ausencias); el seguimiento no lo mira.
        var url = path + resident;
        var readable = await client.GetAsync(url);
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => ResidentsFlowTests.FailMethod<IAttendanceStore>(services, method)))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var response = await failing.GetAsync(url);

        Assert.Equal(HttpStatusCode.OK, readable.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var day = WebUtility.HtmlDecode(await failing.GetStringAsync(response.Headers.Location));
        Assert.Contains(unread, day);
    }

    [Fact]
    public async Task Acortar_solo_ofrece_dias_anteriores_al_ultimo_y_no_sale_si_la_ausencia_dura_un_dia()
    {
        var nurse = await LoginOfNewCenterAsync("CentroDeDia", "ENFERMERIA");
        var (resident, adminAccount, unit) = await AddResidentAsync("Persona con ausencias cortas (ficticia)");
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ENFERMERIA';
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
                -- Desde el 0127 una ausencia no empieza antes de la entrada en la unidad de día: la ficha y la entrada, de hace diez días (decisión 2 del ADR 0020).
                UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -10, creado_en) WHERE id = @resident;
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -10, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident ORDER BY vigente_desde;
                """, new { centerId = _centerId, unit, adminAccount, resident });
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        var form = await nurse.GetStringAsync("/Asistencia/Ausencias");
        var page = string.Empty;
        // De un día (vigente y terminada), de tres días (próxima) y de dos (terminada).
        foreach (var (from, to) in new[] { (0, 0), (-8, -8), (2, 4), (-4, -3) })
        {
            var response = await nurse.PostAsync("/Asistencia/RegistrarAusencia", new FormUrlEncodedContent(
            [
                new(Token, ExtractValue(form, Token)), new("residenteId", resident.ToString()), new("desde", today.AddDays(from).ToString("yyyy-MM-dd")),
                new("hasta", today.AddDays(to).ToString("yyyy-MM-dd")), new("motivo", "Vacaciones"),
            ]));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            page = WebUtility.HtmlDecode(await nurse.GetStringAsync(response.Headers.Location));
        }

        var rows = Regex.Matches(page, "<li class=\"list-group-item\">.*?</li>", RegexOptions.Singleline).Select(m => m.Value).ToList();
        Assert.Equal(4, rows.Count);
        string Row(int from, int to) => Assert.Single(rows, row => row.Contains($"Del {today.AddDays(from):dd/MM/yyyy} al {today.AddDays(to):dd/MM/yyyy}"));
        foreach (var oneDay in new[] { Row(0, 0), Row(-8, -8) })
        {
            Assert.DoesNotContain("nuevoHasta", oneDay);
            Assert.DoesNotContain(">Acortar<", oneDay);
            Assert.Contains(">Anular<", oneDay);
        }

        // El nuevo último día va del primero al anterior al último: el último se rechazaría.
        Assert.Contains($"min=\"{today.AddDays(2):yyyy-MM-dd}\" max=\"{today.AddDays(3):yyyy-MM-dd}\"", Row(2, 4));
        Assert.Contains($"min=\"{today.AddDays(-4):yyyy-MM-dd}\" max=\"{today.AddDays(-4):yyyy-MM-dd}\"", Row(-4, -3));
    }

    [Theory]
    [InlineData("AUXILIAR")]
    [InlineData("ENFERMERIA")]
    public async Task Auxiliar_y_Enfermeria_ven_la_asistencia_pero_no_la_lista_de_seguimiento_ni_los_ajustes(string profile)
    {
        var client = await LoginOfNewCenterAsync("CentroDeDia", profile);

        // Nunca activada: se lee la lista (vacía) con el aviso, sin botones para anotar.
        var list = WebUtility.HtmlDecode(await client.GetStringAsync("/Asistencia"));
        Assert.Contains("La asistencia está desactivada", list);
        Assert.DoesNotContain("name=\"estado\"", list);
        Assert.DoesNotContain("Lista de seguimiento", list);

        foreach (var forbidden in new[] { "/Asistencia/Seguimiento", "/Asistencia/Ajustes" })
        {
            var response = await client.GetAsync(forbidden);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/Asistencia", response.Headers.Location!.OriginalString);
        }
    }

    /// <summary>ADR 0020, punto 12: inactivar la última unidad de Centro de Día activa con la asistencia encendida pide confirmar en una página aparte; al confirmar se inactiva y la asistencia
    /// se apaga (script 0127). Con la asistencia apagada, inactivar no pide nada.</summary>
    [Fact]
    public async Task Inactivar_la_ultima_unidad_de_dia_con_la_asistencia_encendida_pide_confirmar_y_al_confirmar_la_apaga()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @unit, SYSUTCDATETIME(), perfil.cuenta_id
                  FROM dbo.ambitos_perfil perfil JOIN dbo.cuentas cuenta ON cuenta.id = perfil.cuenta_id
                 WHERE perfil.centro_id = @centerId AND cuenta.sujeto_externo LIKE 'asis-adm-%'
                """, new { centerId = _centerId, unit });
        }

        async Task<HttpResponseMessage> ChangeAsync(bool active, bool confirmed)
        {
            var structure = await admin.GetStringAsync("/Administracion/Estructura");
            return await admin.PostAsync("/Administracion/EstadoUnidad", new FormUrlEncodedContent(
                [new(Token, ExtractValue(structure, Token)), new("unidadId", unit.ToString()), new("activa", active ? "true" : "false"), new("confirmada", confirmed ? "true" : "false")]));
        }

        async Task<string> UnitStateAsync()
        {
            using var connection = await Db.OpenAsync();
            return (await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.unidades WHERE id = @unit", new { unit }))!;
        }

        // Apagada: se inactiva sin pedir nada, y se reactiva.
        Assert.Equal(HttpStatusCode.Redirect, (await ChangeAsync(active: false, confirmed: false)).StatusCode);
        Assert.Equal("INACTIVE", await UnitStateAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await ChangeAsync(active: true, confirmed: false)).StatusCode);
        Assert.Equal("ACTIVE", await UnitStateAsync());

        var settings = await admin.GetStringAsync("/Asistencia/Ajustes");
        Assert.Equal(HttpStatusCode.Redirect, (await admin.PostAsync("/Asistencia/Ajustes", new FormUrlEncodedContent(
            [new(Token, ExtractValue(settings, Token)), new("version", ExtractValue(settings, "version")), new("encender", "true"), new("informada", "true"), new("eipd", "true")]))).StatusCode);

        // Encendida y es la última: la página de confirmación, sin inactivar todavía.
        var asked = await ChangeAsync(active: false, confirmed: false);
        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var page = WebUtility.HtmlDecode(await asked.Content.ReadAsStringAsync());
        Assert.Contains("¿Inactivar «Sala 1»?", page);
        Assert.Contains("Es la última unidad de Centro de Día activa del centro.", page);
        Assert.Contains("Lo ya anotado no se borra y se puede seguir consultando.", page);
        Assert.Contains("Inactivar y apagar la asistencia", page);
        Assert.Contains("name=\"confirmada\" value=\"true\"", page);
        Assert.Equal("ACTIVE", await UnitStateAsync());

        // Al confirmar: inactiva y la asistencia queda apagada.
        Assert.Equal(HttpStatusCode.Redirect, (await ChangeAsync(active: false, confirmed: true)).StatusCode);
        Assert.Equal("INACTIVE", await UnitStateAsync());
        Assert.Contains("Ahora la asistencia está desactivada.", WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Ajustes")));

        // D2 (ADR 0020, punto 7): el encendido y el apagado automático salen en la auditoría de Administración.
        var audit = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Auditoria"));
        Assert.Contains("Asistencia del centro activada", audit);
        Assert.Contains("Asistencia del centro desactivada", audit);

        // ADR 0020, punto 3: el alta del centro la hizo Plataforma; sale como «Plataforma», sin el nombre de quien la hizo.
        string operatorName;
        using (var connection = await Db.OpenAsync())
        {
            operatorName = (await connection.ExecuteScalarAsync<string>("""
                SELECT COALESCE(actor.nombre_visible, actor.sujeto_externo) FROM dbo.eventos_auditoria ev JOIN dbo.cuentas actor ON actor.id = ev.cuenta_id
                 WHERE ev.centro_id = @centerId AND ev.accion_codigo = N'CENTER_CREATE' AND ev.perfil_activo = N'PLATAFORMA'
                """, new { centerId = _centerId }))!;
        }

        Assert.Contains("Centro creado", audit);
        Assert.DoesNotContain(operatorName, audit);
        Assert.DoesNotContain("(Plataforma)", audit);
    }

    /// <summary>Si no se puede leer el estado de la asistencia, inactivar una unidad de un Centro de Día pide confirmar y dice que no se ha podido comprobar; no inactiva sin preguntar.</summary>
    [Fact]
    public async Task Inactivar_una_unidad_de_dia_sin_poder_leer_la_asistencia_lo_dice_y_pide_confirmar()
    {
        await LoginAdminOfNewCenterAsync("CentroDeDia");
        Guid unit;
        string subject;
        using (var connection = await Db.OpenAsync())
        {
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @unit, SYSUTCDATETIME(), perfil.cuenta_id
                  FROM dbo.ambitos_perfil perfil JOIN dbo.cuentas cuenta ON cuenta.id = perfil.cuenta_id
                 WHERE perfil.centro_id = @centerId AND cuenta.sujeto_externo LIKE 'asis-adm-%'
                """, new { centerId = _centerId, unit });
            subject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND cuenta.sujeto_externo LIKE 'asis-adm-%'",
                new { centerId = _centerId }))!;
        }

        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                ResidentsFlowTests.FailMethod<IAttendanceStore>(services, nameof(IAttendanceStore.ReadCenterAsync))))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var structure = await failing.GetStringAsync("/Administracion/Estructura");
        var asked = await failing.PostAsync("/Administracion/EstadoUnidad", new FormUrlEncodedContent(
            [new(Token, ExtractValue(structure, Token)), new("unidadId", unit.ToString()), new("activa", "false")]));

        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var page = WebUtility.HtmlDecode(await asked.Content.ReadAsStringAsync());
        Assert.Contains("No se ha podido comprobar si la asistencia está activada", page);
        Assert.Contains("Inactivar la unidad", page);
        using var check = await Db.OpenAsync();
        Assert.Equal("ACTIVE", await check.ExecuteScalarAsync<string>("SELECT estado FROM dbo.unidades WHERE id = @unit", new { unit }));
    }

    [Fact]
    public async Task Tras_dar_de_baja_el_Centro_de_Dia_sin_haber_encendido_nunca_la_asistencia_no_hay_nada_que_consultar()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @unit, SYSUTCDATETIME(), perfil.cuenta_id
                  FROM dbo.ambitos_perfil perfil WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = 'ADMINISTRACION'
                   AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad ya WHERE ya.ambito_perfil_id = perfil.id AND ya.unidad_id = @unit)
                """, new { centerId = _centerId, unit });
        }

        await PlatformServiceAsync("AnadirServicio", "Residencia");
        var structure = await admin.GetStringAsync("/Administracion/Estructura");
        Assert.Equal(HttpStatusCode.Redirect, (await admin.PostAsync("/Administracion/EstadoUnidad", new FormUrlEncodedContent(
            [new(Token, ExtractValue(structure, Token)), new("unidadId", unit.ToString()), new("activa", "false"), new("confirmada", "true")]))).StatusCode);
        await PlatformServiceAsync("QuitarServicio", "CentroDeDia");

        // Nunca se encendió: no hay nada anotado, así que ni tarjeta ni pantalla; vuelve al Inicio con el aviso de siempre.
        var home = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion"));
        Assert.DoesNotContain("data-asistencia-solo-consulta", home);
        Assert.DoesNotContain("href=\"/Asistencia\"", home);
        var response = await admin.GetAsync("/Asistencia");
        Assert.Equal("/", response.Headers.Location!.OriginalString);
        Assert.Contains(ResidApp.Web.Security.SoloCentroDeDiaAttribute.Aviso, WebUtility.HtmlDecode(await admin.GetStringAsync("/")));
    }

    /// <summary>Entra con otro perfil del último centro creado.</summary>
    private async Task<HttpClient> LoginExtraProfileAsync(string profile)
    {
        var accountId = Guid.NewGuid();
        var subject = $"asis-ext-{Guid.NewGuid():N}"[..28];
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId)
                """, new { accountId, subject, centerId = _centerId, profile });
        }

        return await LoginAsync(subject);
    }

    /// <summary>Plataforma añade o da de baja un servicio del último centro creado, con la petición del centro.</summary>
    private async Task PlatformServiceAsync(string action, string service)
    {
        var platform = await LoginPlatformAsync();
        var page = await platform.GetStringAsync($"/Plataforma/Centro?centroId={_centerId}");
        var response = await platform.PostAsync($"/Plataforma/{action}", new FormUrlEncodedContent(
        [
            new(Token, ExtractValue(page, Token)), new("CentroId", _centerId.ToString()), new("Servicio", service),
            new("SolicitudRecibidaEn", CenterTime.Local(DateTimeOffset.UtcNow.AddHours(-1)).DateTime.ToString("yyyy-MM-ddTHH:mm")), new("Canal", "Correo"), new("Confirmo", "true"), new("ConfirmoSolicitante", "true"),
        ]));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Contains(action == "AnadirServicio" ? "Servicio añadido" : "Servicio dado de baja", WebUtility.HtmlDecode(await platform.GetStringAsync(response.Headers.Location!)));
    }

    [Fact]
    public async Task Un_centro_con_los_dos_servicios_ofrece_la_asistencia_en_el_Inicio_de_cada_perfil_como_uno_de_solo_Centro_de_Dia()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        var nurse = await LoginExtraProfileAsync("ENFERMERIA");
        var doctor = await LoginExtraProfileAsync("MEDICINA");
        var auxiliary = await LoginExtraProfileAsync("AUXILIAR");

        await PlatformServiceAsync("AnadirServicio", "Residencia");

        // Con los dos servicios, la tarjeta y el botón siguen ahí (antes solo salían con un único Centro de Día), y no es todavía solo consulta.
        foreach (var (client, path) in new[] { (admin, "/Administracion"), (nurse, "/Enfermeria"), (doctor, "/Medicina"), (auxiliary, "/Auxiliar") })
        {
            var home = WebUtility.HtmlDecode(await client.GetStringAsync(path));
            Assert.Contains("href=\"/Asistencia\"", home);
            Assert.DoesNotContain("data-asistencia-solo-consulta", home);
            Assert.DoesNotContain("data-asistencia-no-disponible", home);
        }

        // La pantalla se abre (Administración, que aún no la enciende, va a los ajustes) y la base no deja anotar a quien no está en una unidad de día.
        Assert.Equal("/Asistencia/Ajustes", (await admin.GetAsync("/Asistencia")).Headers.Location!.OriginalString);
        Assert.Equal(HttpStatusCode.OK, (await nurse.GetAsync("/Asistencia")).StatusCode);
    }

    [Fact]
    public async Task Tras_dar_de_baja_el_Centro_de_Dia_la_asistencia_se_abre_solo_para_consultar_y_no_anota_ni_cambia_nada()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        var nurse = await LoginExtraProfileAsync("ENFERMERIA");
        var auxiliary = await LoginExtraProfileAsync("AUXILIAR");
        var doctor = await LoginExtraProfileAsync("MEDICINA");
        Guid unit;
        using (var connection = await Db.OpenAsync())
        {
            unit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @unit, SYSUTCDATETIME(), perfil.cuenta_id
                  FROM dbo.ambitos_perfil perfil WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo IN ('ADMINISTRACION', 'ENFERMERIA') AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad ya WHERE ya.ambito_perfil_id = perfil.id AND ya.unidad_id = @unit)
                """, new { centerId = _centerId, unit });
        }

        await PlatformServiceAsync("AnadirServicio", "Residencia");
        // Administración enciende la asistencia, desactiva la última unidad de día (se apaga sola) y Plataforma da de baja el servicio.
        var settings = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia/Ajustes"));
        Assert.Equal(HttpStatusCode.Redirect, (await admin.PostAsync("/Asistencia/Ajustes", new FormUrlEncodedContent(
            [new(Token, ExtractValue(settings, Token)), new("version", ExtractValue(settings, "version")), new("encender", "true"), new("informada", "true"), new("eipd", "true")]))).StatusCode);
        var structure = await admin.GetStringAsync("/Administracion/Estructura");
        Assert.Equal(HttpStatusCode.Redirect, (await admin.PostAsync("/Administracion/EstadoUnidad", new FormUrlEncodedContent(
            [new(Token, ExtractValue(structure, Token)), new("unidadId", unit.ToString()), new("activa", "false"), new("confirmada", "true")]))).StatusCode);
        await PlatformServiceAsync("QuitarServicio", "CentroDeDia");

        // El Inicio de Administración y de Enfermería ofrece la tarjeta de solo consulta, y no la de siempre; el Auxiliar no tiene nada que anotar.
        foreach (var (client, path) in new[] { (admin, "/Administracion"), (nurse, "/Enfermeria"), (doctor, "/Medicina") })
        {
            var home = WebUtility.HtmlDecode(await client.GetStringAsync(path));
            Assert.Contains("Asistencia (solo consulta)", home);
            Assert.Contains("data-asistencia-solo-consulta", home);
        }

        var auxiliaryHome = WebUtility.HtmlDecode(await auxiliary.GetStringAsync("/Auxiliar"));
        Assert.DoesNotContain("href=\"/Asistencia\"", auxiliaryHome);
        Assert.Equal("/", (await auxiliary.GetAsync("/Asistencia")).Headers.Location!.OriginalString);

        // La pantalla se abre para leer, dice por qué y no ofrece anotar, cambiar la pauta, registrar ausencias ni activar la función.
        foreach (var client in new[] { admin, nurse, doctor })
        {
            var index = WebUtility.HtmlDecode(await client.GetStringAsync("/Asistencia"));
            Assert.Contains("El centro ya no ofrece Centro de Día: esta asistencia es solo de consulta.", index);
            Assert.DoesNotContain("name=\"estado\"", index);
            Assert.DoesNotContain("href=\"/Asistencia/Ajustes\"", index);
            var absences = WebUtility.HtmlDecode(await client.GetStringAsync("/Asistencia/Ausencias"));
            Assert.DoesNotContain("RegistrarAusencia", absences);
        }

        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/Asistencia/Seguimiento")).StatusCode);
        var ajustes = await admin.GetAsync("/Asistencia/Ajustes");
        Assert.Equal("/Asistencia", ajustes.Headers.Location!.OriginalString);

        // Las peticiones que escriben se rechazan aunque se escriba la dirección a mano.
        var index2 = await nurse.GetStringAsync("/Asistencia");
        foreach (var (path, fields) in new (string, (string, string)[])[]
        {
            ("/Asistencia/Anotar", [("residenteId", Guid.NewGuid().ToString()), ("fecha", CenterTime.TodayAt(DateTimeOffset.UtcNow).ToString("yyyy-MM-dd")), ("estado", "Asistio")]),
            ("/Asistencia/RegistrarAusencia", [("residenteId", Guid.NewGuid().ToString()), ("desde", "2026-12-01"), ("hasta", "2026-12-02"), ("motivo", "Vacaciones")]),
            ("/Asistencia/Pauta", [("residenteId", Guid.NewGuid().ToString()), ("version", "0"), ("dias", "1")]),
            ("/Asistencia/AnularAusencia", [("ausenciaId", Guid.NewGuid().ToString())]),
            ("/Asistencia/AcortarAusencia", [("ausenciaId", Guid.NewGuid().ToString()), ("nuevoHasta", "2026-12-01")]),
        })
        {
            var response = await nurse.PostAsync(path, new FormUrlEncodedContent(fields.Select(f => new KeyValuePair<string, string>(f.Item1, f.Item2)).Prepend(new(Token, ExtractValue(index2, Token)))));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.Equal("/", response.Headers.Location!.OriginalString);
        }

        // Administración tampoco puede volver a encenderla sin el servicio, aunque escriba la dirección a mano.
        var adminIndex = await admin.GetStringAsync("/Asistencia");
        var turnOn = await admin.PostAsync("/Asistencia/Ajustes", new FormUrlEncodedContent(
            [new(Token, ExtractValue(adminIndex, Token)), new("version", "2"), new("encender", "true"), new("informada", "true"), new("eipd", "true")]));
        Assert.Equal(HttpStatusCode.Redirect, turnOn.StatusCode);
        Assert.Equal("/", turnOn.Headers.Location!.OriginalString);
        using (var check = await Db.OpenAsync())
        {
            Assert.Equal("2|0", await check.ExecuteScalarAsync<string>("SELECT CONCAT(COUNT(*), '|', (SELECT TOP (1) CAST(activa AS INT) FROM dbo.asistencia_centro WHERE centro_id = @centerId ORDER BY numero DESC)) FROM dbo.asistencia_centro WHERE centro_id = @centerId", new { centerId = _centerId }));
        }

        // Volver a añadir el servicio devuelve la asistencia a lo de siempre: apagada (con lo anotado a la vista) y sin el aviso de solo consulta.
        await PlatformServiceAsync("AnadirServicio", "CentroDeDia");
        Assert.DoesNotContain("data-asistencia-solo-consulta", WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion")));
        Assert.Contains("La asistencia está desactivada", WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia")));
        await PlatformServiceAsync("QuitarServicio", "CentroDeDia");

        // Si no se ha podido leer el estado de la asistencia, no se sabe si hay algo que consultar: se dice y no se abre.
        string subject;
        using (var connection = await Db.OpenAsync())
        {
            subject = (await connection.ExecuteScalarAsync<string>("""
                SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id
                 WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = 'ENFERMERIA'
                """, new { centerId = _centerId }))!;
        }

        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                ResidentsFlowTests.FailMethod<IAttendanceStore>(services, nameof(IAttendanceStore.ReadCenterAsync))))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var unreadHome = WebUtility.HtmlDecode(await failing.GetStringAsync("/Enfermeria"));
        Assert.Contains("data-asistencia-no-disponible", unreadHome);
        Assert.DoesNotContain("data-asistencia-solo-consulta", unreadHome);
        var blocked = await failing.GetAsync("/Asistencia");
        Assert.Equal(HttpStatusCode.Redirect, blocked.StatusCode);
        Assert.Equal("/", blocked.Headers.Location!.OriginalString);
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.TypeBlocked, WebUtility.HtmlDecode(await failing.GetStringAsync("/")));
    }

    [Fact]
    public async Task En_solo_consulta_lo_anotado_antes_de_la_baja_se_lee_y_ni_Direccion_ni_Plataforma_entran_y_si_la_lista_del_dia_falla_se_dice()
    {
        var admin = await LoginAdminOfNewCenterAsync("CentroDeDia");
        var nurse = await LoginExtraProfileAsync("ENFERMERIA");
        var direction = await LoginExtraProfileAsync("DIRECCION_CLINICA");
        const string name = "Persona anotada antes de la baja (ficticia)";
        const string note = "nota anterior a la baja (ficticia)";
        var (resident, adminAccount, dayUnit) = await AddResidentAsync(name);
        string nurseSubject;
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @dayUnit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil perfil
                 WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo IN ('ADMINISTRACION', 'ENFERMERIA')
                   AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad ya WHERE ya.ambito_perfil_id = perfil.id AND ya.unidad_id = @dayUnit);
                INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @centerId, 1, 1, 1, 1, @adminAccount, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = _centerId, dayUnit, adminAccount });
            nurseSubject = (await connection.ExecuteScalarAsync<string>(
                "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @centerId AND perfil.perfil_codigo = 'ENFERMERIA'",
                new { centerId = _centerId }))!;
        }

        static async Task<HttpResponseMessage> SendAsync(HttpClient client, string formUrl, string url, params (string Key, string Value)[] fields)
        {
            var form = await client.GetStringAsync(formUrl);
            return await client.PostAsync(url, new FormUrlEncodedContent(
                fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, ExtractValue(form, Token)))));
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        var marked = await SendAsync(nurse, "/Asistencia", "/Asistencia/Anotar",
            ("residenteId", resident.ToString()), ("fecha", today.ToString("yyyy-MM-dd")), ("estado", "NoAsistio"), ("causa", "Otro"), ("nota", note));
        Assert.Contains("Anotado.", WebUtility.HtmlDecode(await nurse.GetStringAsync(marked.Headers.Location)));

        // La persona pasa a una unidad de Residencia, la de día se queda sin nadie y se desactiva, y Plataforma da de baja el Centro de Día.
        await PlatformServiceAsync("AnadirServicio", "Residencia");
        var platform = await LoginPlatformAsync();
        var residenceUnit = Guid.NewGuid();
        var created = await SendAsync(platform, $"/Plataforma/Centro?centroId={_centerId}", "/Plataforma/CrearUnidad",
            ("CentroId", _centerId.ToString()), ("OperacionId", residenceUnit.ToString()), ("Nombre", "Planta Alta (ficticia)"), ("Servicio", "Residencia"),
            ("SolicitudRecibidaEn", CenterTime.Local(DateTimeOffset.UtcNow.AddHours(-1)).DateTime.ToString("yyyy-MM-ddTHH:mm")), ("Canal", "Telefono"), ("Confirmo", "true"), ("ConfirmoSolicitante", "true"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @residenceUnit, SYSUTCDATETIME(), @adminAccount FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'
                """, new { centerId = _centerId, residenceUnit, adminAccount });
        }

        var moved = await SendAsync(admin, $"/Administracion/Trasladar?residenteId={resident}", "/Administracion/Trasladar",
            ("Form.ResidenteId", resident.ToString()), ("Form.UnidadOrigenId", dayUnit.ToString()), ("Form.OperacionId", Guid.NewGuid().ToString()),
            ("Form.UnidadDestinoId", residenceUnit.ToString()), ("Form.Ubicacion", ""));
        Assert.Equal(HttpStatusCode.Redirect, moved.StatusCode);
        var deactivated = await SendAsync(admin, "/Administracion/Estructura", "/Administracion/EstadoUnidad",
            ("unidadId", dayUnit.ToString()), ("activa", "false"), ("confirmada", "true"));
        Assert.Equal(HttpStatusCode.Redirect, deactivated.StatusCode);
        await PlatformServiceAsync("QuitarServicio", "CentroDeDia");

        // Lo anotado se lee: la persona sale en ese día, con la unidad de entonces, la causa y, para Enfermería, la nota.
        var day = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Asistencia"));
        Assert.Contains("esta asistencia es solo de consulta", day);
        foreach (var expected in new[] { name, "Sala 1", EnumDisplay.Label(AttendanceCause.Otro), note })
        {
            Assert.Contains(expected, day);
        }

        Assert.DoesNotContain("name=\"estado\"", day);
        var adminDay = WebUtility.HtmlDecode(await admin.GetStringAsync("/Asistencia"));
        Assert.Contains(name, adminDay);
        Assert.DoesNotContain(note, adminDay);
        var previousDay = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Asistencia?fecha={today.AddDays(-1):yyyy-MM-dd}"));
        Assert.Contains("No hay nada anotado ese día en tu ámbito.", previousDay);

        // Dirección y Plataforma no entran, tampoco ahora que el centro conserva asistencia que otros perfiles consultan.
        foreach (var client in new[] { direction, platform })
        {
            foreach (var path in new[] { "/Asistencia", $"/Asistencia?fecha={today:yyyy-MM-dd}", "/Asistencia/Ausencias", "/Asistencia/Seguimiento", "/Asistencia/Ajustes" })
            {
                var response = await client.GetAsync(path);
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.Equal("/", response.Headers.Location!.OriginalString);
            }
        }

        // Si la lista del día no se puede leer, se dice y no se da por vacía.
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                ResidentsFlowTests.FailMethod<IAttendanceStore>(services, nameof(IAttendanceStore.ListDayAsync))))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, nurseSubject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var unread = WebUtility.HtmlDecode(await failing.GetStringAsync("/Asistencia"));
        Assert.Contains("No se ha podido cargar la asistencia de este día. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("No hay nada anotado ese día", unread);
        Assert.DoesNotContain(name, unread);
    }
}
