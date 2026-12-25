using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Regreso a casa del Centro de Día (ADR 0021), pantallas por HTTP y con SQL real: los ajustes, el indicador en la lista del día sin nombres, la pantalla de la persona, quién entra, lo que se dice
/// cuando una lectura falla, el aviso del traslado y el apagado al inactivar la última unidad de día. Las reglas de los casos de uso tienen sus pruebas de integración.
/// </summary>
public class RegresoPaginasTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Token = "__RequestVerificationToken";
    private const string PlatformCenterId = "5F3A1C00-0000-4000-8000-000000000001";
    private const string Resident = "Persona que vuelve (ficticia)";
    private const string Third = "Tercero Inventado Lopez";

    private static SqlConnectionFactory Db => new(WebAppFactory.TestConnectionString);

    private Guid _centerId;
    private Guid _resident;
    private Guid _unit;
    private Guid _adminAccount;

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static string Text(string html) => WebUtility.HtmlDecode(html);

    private async Task<HttpClient> LoginAsync(string subject, WebApplicationFactory<Program>? app = null)
    {
        var client = (app ?? factory).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(client, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    /// <summary>Una cuenta con ese perfil en el centro y con su unidad concedida. Devuelve su identificador de acceso.</summary>
    private async Task<string> AddProfileAsync(string profile)
    {
        var accountId = Guid.NewGuid();
        var subject = $"reg-{Guid.NewGuid():N}"[..28];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @scope UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scope, @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, @unit, SYSUTCDATETIME(), @accountId);
            """, new { accountId, subject, centerId = _centerId, profile, unit = _unit });
        return subject;
    }

    private async Task<string> LoginPlatformSubjectAsync()
    {
        var accountId = Guid.NewGuid();
        var subject = $"reg-plat-{Guid.NewGuid():N}"[..28];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync($"""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '{PlatformCenterId}', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject });
        return subject;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string formUrl, string url, params (string Key, string Value)[] fields)
    {
        var form = await client.GetStringAsync(formUrl);
        return await client.PostAsync(url, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, ExtractValue(form, Token)))));
    }

    /// <summary>Un Centro de Día nuevo por el alta real de Plataforma, con una persona y una Administración. Devuelve la sesión de esa Administración y su identificador de acceso.</summary>
    private async Task<(HttpClient Admin, string Subject)> NewCenterAsync()
    {
        var platform = await LoginAsync(await LoginPlatformSubjectAsync());
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var name = $"Centro Regreso {suffix} (ficticio)";
        var response = await SendAsync(platform, "/Plataforma/NuevoCentro", "/Plataforma/NuevoCentro",
            ("Form.OperacionId", Guid.NewGuid().ToString()), ("Form.NombreCentro", name), ("Form.NombreUnidad", "Sala 1"),
            ("Form.IdentificadorAdministrador", $"reg-alta-{suffix}"), ("Form.NombreAdministrador", "Alta (ficticia)"),
            ("Form.TipoDeServicio", "CentroDeDia"), ("Form.ConfirmoTipo", "true"));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using (var connection = await Db.OpenAsync())
        {
            _centerId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.centros WITH (NOLOCK) WHERE nombre_visible = @name", new { name });
            _unit = await connection.ExecuteScalarAsync<Guid>("SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId = _centerId });
        }

        var subject = await AddProfileAsync("ADMINISTRACION");
        using (var connection = await Db.OpenAsync())
        {
            _adminAccount = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @subject", new { subject });
        }

        _resident = (await new SqlResidentRepository(Db).CreateWithInitialLocationAsync(new CreateResidentInput(
            AccountId.From(_adminAccount), SystemProfile.Administracion, CenterId.From(_centerId), UnitId.From(_unit), Resident,
            new DateOnly(1940, 5, 20), DocumentedSexCode.NoConsta, null, null, null, null, null, Guid.NewGuid(), LocationPending: true))).ResidentId.Value;
        return (await LoginAsync(subject), subject);
    }

    private static Task<HttpResponseMessage> SwitchAsync(HttpClient admin, string function, int version, bool enable, params (string, string)[] extra) =>
        SendAsync(admin, "/Regreso/Ajustes", "/Regreso/Ajustes",
            [("funcion", function), ("version", version.ToString()), ("encender", enable ? "true" : "false"), .. extra]);

    private static async Task EnableBothAsync(HttpClient admin)
    {
        Assert.Equal(HttpStatusCode.Redirect, (await SwitchAsync(admin, "ComoVuelve", 0, true, ("informada", "true"), ("eipd", "true"))).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await SwitchAsync(admin, "RestriccionEntrega", 0, true, ("informada", "true"), ("eipd", "true"), ("autoridad", "true"), ("personal", "true"))).StatusCode);
    }

    private string PersonUrl => $"/Regreso/Persona?residenteId={_resident}";

    private Task<HttpResponseMessage> AddThirdAsync(HttpClient client) =>
        SendAsync(client, PersonUrl, "/Regreso/Anotar", ("residenteId", _resident.ToString()), ("nombre", Third), ("constaPorEscrito", "true"));

    private async Task<int> ScalarAsync(string sql)
    {
        using var connection = await Db.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(sql, new { centerId = _centerId });
    }

    [Fact]
    public async Task Administracion_lo_activa_Enfermeria_lo_anota_y_la_lista_del_dia_avisa_sin_ningun_nombre_de_tercero()
    {
        var (admin, _) = await NewCenterAsync();
        // Sin nada encendido, Administración va a los ajustes de la asistencia, que enlazan estos.
        Assert.Equal("/Asistencia/Ajustes", (await admin.GetAsync("/Asistencia")).Headers.Location!.OriginalString);
        Assert.Contains("href=\"/Regreso/Ajustes\"", await admin.GetStringAsync("/Asistencia/Ajustes"));

        var incomplete = await SwitchAsync(admin, "RestriccionEntrega", 0, true, ("informada", "true"), ("eipd", "true"));
        Assert.Contains("falta marcar alguna confirmación", Text(await admin.GetStringAsync(incomplete.Headers.Location)));
        await EnableBothAsync(admin);

        // Con el regreso a casa encendido, Administración ya ve la lista aunque la asistencia no se haya activado nunca.
        var list = Text(await admin.GetStringAsync("/Asistencia"));
        Assert.Contains("Vuelve: no consta", list);
        Assert.DoesNotContain("Restricción de entrega</span>", list);
        // Y puede mirar un día anterior sin que la saquen de la lista.
        var yesterday = CenterTime.TodayAt(DateTimeOffset.UtcNow).AddDays(-1);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/Asistencia?fecha={yesterday:yyyy-MM-dd}")).StatusCode);

        var nurse = await LoginAsync(await AddProfileAsync("ENFERMERIA"));
        var empty = Text(await nurse.GetStringAsync(PersonUrl));
        Assert.Contains("Sin restricciones anotadas en la aplicación.", empty);
        Assert.Contains("<strong>No consta.</strong>", empty);
        Assert.DoesNotContain("value=\"Solo\" checked", empty);
        var set = await SendAsync(nurse, PersonUrl, "/Regreso/Fijar", ("residenteId", _resident.ToString()), ("version", "0"), ("medio", "Familia"));
        Assert.Contains("Guardado cómo vuelve a casa.", Text(await nurse.GetStringAsync(set.Headers.Location)));
        var added = await AddThirdAsync(nurse);
        var person = await nurse.GetAsync(added.Headers.Location);
        Assert.Equal("no-store", person.Headers.CacheControl!.ToString().Split(',')[0]);
        var page = Text(await person.Content.ReadAsStringAsync());
        Assert.Contains(Third, page);
        Assert.Contains("no entregues", page);
        // Enfermería no retira, y el nombre no viaja en el título ni en un aria-label.
        Assert.DoesNotContain("/Regreso/Retirar", page);
        Assert.DoesNotContain(Third, Regex.Match(page, "<title>(.*?)</title>", RegexOptions.Singleline).Value);
        Assert.DoesNotContain(Regex.Matches(page, "aria-label=\"([^\"]*)\""), match => match.Value.Contains(Third));

        var auxiliary = await LoginAsync(await AddProfileAsync("AUXILIAR"));
        var day = Text(await auxiliary.GetStringAsync("/Asistencia"));
        Assert.Contains("Vuelve: Con su familia", day);
        // La asistencia no se ha activado nunca: se dice por qué sale la lista, sin hablar de lo que otros han anotado.
        Assert.Contains("La asistencia no está activada en este centro: la lista se muestra para el regreso a casa.", day);
        Assert.DoesNotContain("La asistencia está desactivada", day);
        Assert.DoesNotContain("Aquí solo ves", day);
        Assert.Contains("Restricción de entrega</span>", day);
        Assert.Contains("Ver quién no puede llevársela", day);
        Assert.DoesNotContain(Third, day);
        var opened = Text(await auxiliary.GetStringAsync(PersonUrl));
        Assert.Contains(Third, opened);
        Assert.DoesNotContain("/Regreso/Fijar", opened);
        Assert.DoesNotContain("/Regreso/Anotar", opened);

        // Un día pasado no dice cómo vuelve nadie.
        Assert.DoesNotContain("Vuelve:", await auxiliary.GetStringAsync($"/Asistencia?fecha={CenterTime.TodayAt(DateTimeOffset.UtcNow).AddDays(-1):yyyy-MM-dd}"));

        var doctor = await LoginAsync(await AddProfileAsync("MEDICINA"));
        var medical = Text(await doctor.GetStringAsync("/Asistencia"));
        Assert.DoesNotContain("Vuelve:", medical);
        Assert.DoesNotContain("Restricción de entrega", medical);
        var refused = await doctor.GetAsync(PersonUrl);
        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.Equal("/", refused.Headers.Location!.OriginalString);

        var audit = Text(await admin.GetStringAsync("/Administracion/Auditoria"));
        // Se miran las filas, no el desplegable del filtro, que lleva todas las acciones visibles.
        Assert.Contains("<div class=\"fw-semibold\">«Cómo vuelve» activado</div>", audit);
        Assert.Contains("<div class=\"fw-semibold\">«Restricción de entrega» activada</div>", audit);
        Assert.Contains("<div class=\"fw-semibold\">Restricción de entrega anotada</div>", audit);
        Assert.Contains("<div class=\"fw-semibold\">Restricciones de entrega de una persona consultadas</div>", audit);
        Assert.DoesNotContain(Third, audit);

        var id = ExtractValue(await admin.GetStringAsync(PersonUrl), "restriccionId");
        // Sin marcar la confirmación no se borra ni se retira nada.
        var unconfirmed = await SendAsync(admin, PersonUrl, "/Regreso/Retirar", ("residenteId", _resident.ToString()), ("restriccionId", id), ("borrarNombre", "true"));
        var kept = Text(await admin.GetStringAsync(unconfirmed.Headers.Location));
        Assert.Contains("No se ha borrado nada", kept);
        Assert.Contains(Third, kept);
        Assert.Contains("Si la persona anotada pide que se borre, no lo borres", kept);
        var removed = await SendAsync(admin, PersonUrl, "/Regreso/Retirar",
            ("residenteId", _resident.ToString()), ("restriccionId", id), ("borrarNombre", "true"), ("confirmaBorrar", "true"));
        var after = Text(await admin.GetStringAsync(removed.Headers.Location));
        Assert.Contains("Restricción retirada y nombre borrado.", after);
        Assert.DoesNotContain(Third, after);
        Assert.Equal(0, await ScalarAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE centro_id = @centerId"));

        // «Borrar solo el nombre»: sin la confirmación no borra; con ella, la restricción sigue anotada sin nombre.
        await AddThirdAsync(admin);
        var second = ExtractValue(await admin.GetStringAsync(PersonUrl), "restriccionId");
        var notTicked = await SendAsync(admin, PersonUrl, "/Regreso/BorrarNombre", ("residenteId", _resident.ToString()), ("restriccionId", second));
        Assert.Contains(Third, Text(await admin.GetStringAsync(notTicked.Headers.Location)));
        var erased = await SendAsync(admin, PersonUrl, "/Regreso/BorrarNombre",
            ("residenteId", _resident.ToString()), ("restriccionId", second), ("confirmaBorrar", "true"));
        var nameless = Text(await admin.GetStringAsync(erased.Headers.Location));
        Assert.DoesNotContain(Third, nameless);
        Assert.Contains("Hay una restricción sin nombre", nameless);

        var changes = Text(await admin.GetStringAsync("/Administracion/Auditoria"));
        Assert.Contains("<div class=\"fw-semibold\">Restricción de entrega retirada</div>", changes);
        Assert.Contains("<div class=\"fw-semibold\">Nombre de una restricción de entrega borrado</div>", changes);
        Assert.DoesNotContain(Third, changes);

        // Apagar la restricción pide decir que se entiende la consecuencia.
        var unticked = await SwitchAsync(admin, "RestriccionEntrega", 1, false);
        Assert.Contains("No se ha desactivado", Text(await admin.GetStringAsync(unticked.Headers.Location)));
        var off = await SwitchAsync(admin, "RestriccionEntrega", 1, false, ("entiendo", "true"));
        Assert.Contains("está desactivada", Text(await admin.GetStringAsync(off.Headers.Location)));
    }

    [Theory]
    [InlineData(nameof(IReturnHomeStore.ListDayAsync))]
    [InlineData(nameof(IReturnHomeStore.OpenPersonAsync))]
    public async Task Si_no_se_puede_leer_lo_dice_y_no_ofrece_anotar_ni_da_por_vacio(string method)
    {
        var (admin, subject) = await NewCenterAsync();
        await EnableBothAsync(admin);
        await AddThirdAsync(admin);
        var failing = await LoginAsync(subject, factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IReturnHomeStore>(services, method))));

        var url = method == nameof(IReturnHomeStore.ListDayAsync) ? "/Asistencia" : PersonUrl;
        var page = Text(await failing.GetStringAsync(url));

        Assert.Contains("No se ha podido cargar cómo vuelve cada persona ni las restricciones de entrega.", page);
        Assert.Contains("consulta con Administración antes de entregar", page);
        Assert.DoesNotContain("Sin restricciones anotadas", page);
        Assert.DoesNotContain("No consta", page);
        Assert.DoesNotContain("Vuelve: no consta", page);
        Assert.DoesNotContain("/Regreso/Anotar", page);
        Assert.DoesNotContain("/Regreso/Fijar", page);
        Assert.DoesNotContain("/Regreso/Persona", page);
    }

    [Theory]
    [InlineData(nameof(IAttendanceStore.ReadCenterAsync))]
    [InlineData(nameof(IAttendanceStore.ListDayAsync))]
    public async Task Sin_poder_leer_la_asistencia_se_dice_que_tampoco_se_ven_las_restricciones(string method)
    {
        var (admin, subject) = await NewCenterAsync();
        await EnableBothAsync(admin);
        await AddThirdAsync(admin);
        var failing = await LoginAsync(subject, factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IAttendanceStore>(services, method))));

        var page = Text(await failing.GetStringAsync("/Asistencia"));

        Assert.Contains("Sin la lista no se muestran cómo vuelve cada persona ni las restricciones de entrega.", page);
        Assert.DoesNotContain(Third, page);
    }

    [Fact]
    public async Task Sin_poder_leer_los_interruptores_no_se_abren_los_ajustes_y_la_ultima_unidad_no_se_inactiva_sin_preguntar()
    {
        var (admin, subject) = await NewCenterAsync();
        await EnableBothAsync(admin);
        var failing = await LoginAsync(subject, factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IReturnHomeStore>(services, nameof(IReturnHomeStore.ReadCenterAsync)))));

        var settings = await failing.GetAsync("/Regreso/Ajustes");
        Assert.Equal(HttpStatusCode.Redirect, settings.StatusCode);
        Assert.Equal("/", settings.Headers.Location!.OriginalString);
        Assert.Contains("No se ha podido cargar lo que ibas a abrir", Text(await failing.GetStringAsync(settings.Headers.Location)));

        var asked = await SendAsync(failing, "/Administracion/Estructura", "/Administracion/EstadoUnidad",
            ("unidadId", _unit.ToString()), ("activa", "false"), ("confirmada", "false"));
        Assert.Equal(HttpStatusCode.OK, asked.StatusCode);
        var warning = Text(await asked.Content.ReadAsStringAsync());
        Assert.Contains("No se ha podido comprobar si el regreso a casa está activado.", warning);
        // No promete que lo anotado se pueda seguir consultando: no se sabe.
        Assert.DoesNotContain("se puede seguir consultando", warning);
        Assert.Equal(1, await ScalarAsync("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @centerId AND estado = 'ACTIVE'"));
    }

    [Fact]
    public async Task Inactivar_la_ultima_unidad_de_dia_avisa_de_que_se_apaga_el_regreso_a_casa_y_al_confirmar_lo_apaga()
    {
        var (admin, _) = await NewCenterAsync();
        await EnableBothAsync(admin);
        // Sin nadie en la unidad: la persona se quita para poder inactivarla.
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = SYSUTCDATETIME() WHERE residente_id = @resident", new { resident = _resident });
        }

        var asked = await SendAsync(admin, "/Administracion/Estructura", "/Administracion/EstadoUnidad",
            ("unidadId", _unit.ToString()), ("activa", "false"), ("confirmada", "false"));
        var page = Text(await asked.Content.ReadAsStringAsync());
        Assert.Contains("se apagará el regreso a casa («Cómo vuelve» y «Restricción de entrega»)", page);
        Assert.Contains("El personal dejará de ver las restricciones de entrega.", page);
        Assert.DoesNotContain("la asistencia diaria se apagará", page);

        var confirmed = await SendAsync(admin, "/Administracion/Estructura", "/Administracion/EstadoUnidad",
            ("unidadId", _unit.ToString()), ("activa", "false"), ("confirmada", "true"));
        Assert.Equal(HttpStatusCode.Redirect, confirmed.StatusCode);
        Assert.Equal(2, await ScalarAsync("SELECT COUNT(*) FROM dbo.regreso_funcion_centro WHERE centro_id = @centerId AND numero = 2 AND activa = 0"));
        Assert.Equal(2, await ScalarAsync("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId AND accion_codigo IN (N'RETURN_MODE_OFF', N'DELIVERY_RESTRICTION_OFF')"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(true, true)]
    public async Task El_traslado_a_la_Residencia_avisa_de_la_restriccion_sin_nombres_y_dice_si_no_se_ha_podido_comprobar(bool unread, bool nurse)
    {
        var (admin, subject) = await NewCenterAsync();
        await EnableBothAsync(admin);
        await AddThirdAsync(admin);
        var platform = await LoginAsync(await LoginPlatformSubjectAsync());
        var residenceUnit = Guid.NewGuid();
        var received = CenterTime.Local(DateTimeOffset.UtcNow.AddHours(-1)).DateTime.ToString("yyyy-MM-ddTHH:mm");
        var page = $"/Plataforma/Centro?centroId={_centerId}";
        await SendAsync(platform, page, "/Plataforma/AnadirServicio",
            ("CentroId", _centerId.ToString()), ("Servicio", "Residencia"), ("SolicitudRecibidaEn", received), ("Canal", "Correo"), ("Confirmo", "true"), ("ConfirmoSolicitante", "true"));
        var created = await SendAsync(platform, page, "/Plataforma/CrearUnidad",
            ("CentroId", _centerId.ToString()), ("OperacionId", residenceUnit.ToString()), ("Nombre", "Planta (ficticia)"), ("Servicio", "Residencia"),
            ("SolicitudRecibidaEn", received), ("Canal", "Telefono"), ("Confirmo", "true"), ("ConfirmoSolicitante", "true"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @residenceUnit, SYSUTCDATETIME(), @account FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND cuenta_id = @account
                """, new { centerId = _centerId, residenceUnit, account = _adminAccount });
        }

        var who = subject;
        if (nurse)
        {
            who = await AddProfileAsync("ENFERMERIA");
            using var connection = await Db.OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @residenceUnit, SYSUTCDATETIME(), @account
                  FROM dbo.ambitos_perfil perfil JOIN dbo.cuentas cuenta ON cuenta.id = perfil.cuenta_id WHERE cuenta.sujeto_externo = @who;
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), perfil.id, perfil.centro_id, @permission, SYSUTCDATETIME(), @account
                  FROM dbo.ambitos_perfil perfil JOIN dbo.cuentas cuenta ON cuenta.id = perfil.cuenta_id WHERE cuenta.sujeto_externo = @who
                """, new { residenceUnit, account = _adminAccount, who, permission = ProfilePermissions.ResidentTransfer });
        }

        var client = unread
            ? await LoginAsync(who, factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IReturnHomeStore>(services, nameof(IReturnHomeStore.HasRestrictionAsync)))))
            : await LoginAsync(who);
        var form = Text(await client.GetStringAsync($"/{(nurse ? "Enfermeria" : "Administracion")}/Trasladar?residenteId={_resident}"));

        // El aviso va ligado al destino Residencia; que se muestre al elegirlo lo hace el JavaScript de la página.
        Assert.Matches("data-aviso-destino=\"RESIDENCIA\"[^>]*>\\s*" + (unread
            ? "No se ha podido comprobar si esta persona tiene una restricción de entrega"
            : "Esta persona tiene una restricción de entrega anotada en el Centro de Día\\."), form);
        Assert.DoesNotContain(Third, form);
    }
}
