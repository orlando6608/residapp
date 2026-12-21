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
using ResidApp.Web.Models;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Corregir la asistencia» (script 0141), por HTTP y con SQL real: por dónde se llega, qué enseña y qué no, qué dice al guardar y qué dice cuando no se puede leer o no hay permiso. Las reglas de los
/// casos de uso y de la base tienen sus pruebas de integración.
/// </summary>
public class CorregirAsistenciaPaginasTests(WebAppFactory factory) : IClassFixture<WebAppFactory>
{
    private const string Token = "__RequestVerificationToken";
    private const string PlatformCenterId = "5F3A1C00-0000-4000-8000-000000000001";
    private const string Resident = "Persona de baja que asistió (ficticia)";
    private const string Third = "Tercero Inventado Lopez";
    private const string Note = "Nota que no debe salir";
    private const string Denied = "No puedes corregir los datos de esta persona con tus unidades actuales.";

    private static SqlConnectionFactory Db => new(WebAppFactory.TestConnectionString);

    private static DateOnly Today => CenterTime.TodayAt(DateTimeOffset.UtcNow);

    /// <summary>El último día del mes anterior, para tener anotaciones en dos meses.</summary>
    private static DateOnly LastMonth => new DateOnly(Today.Year, Today.Month, 1).AddDays(-1);

    private Guid _centerId;
    private Guid _resident;
    private Guid _unit;
    private Guid _adminAccount;
    private readonly Guid _absence = Guid.NewGuid();
    private readonly Guid _restriction = Guid.NewGuid();

    private string PageUrl => $"/Administracion/CorregirAsistencia?residenteId={_resident}";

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

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private async Task<int> CountAsync(string table)
    {
        using var connection = await Db.OpenAsync();
        return await connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM dbo.{table} WHERE centro_id = @_centerId", new { _centerId });
    }

    /// <summary>Una cuenta con ese perfil en el centro y, si se indica, con esa unidad concedida.</summary>
    private async Task<(string Subject, Guid AccountId)> AddProfileAsync(string profile, Guid? unit)
    {
        var accountId = Guid.NewGuid();
        var subject = $"corr-{Guid.NewGuid():N}"[..28];
        await ExecuteAsync("""
            DECLARE @scope UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scope, @accountId, @_centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), @scope, @_centerId, @unit, SYSUTCDATETIME(), @accountId WHERE @unit IS NOT NULL;
            """, new { accountId, subject, _centerId, profile, unit });
        return (subject, accountId);
    }

    private async Task<Guid> AddResidentAsync(string name) =>
        (await new SqlResidentRepository(Db).CreateWithInitialLocationAsync(new CreateResidentInput(
            AccountId.From(_adminAccount), SystemProfile.Administracion, CenterId.From(_centerId), UnitId.From(_unit), name,
            new DateOnly(1940, 5, 20), DocumentedSexCode.NoConsta, null, null, null, null, null, Guid.NewGuid(), LocationPending: true))).ResidentId.Value;

    /// <summary>Un centro nuevo por el alta real de Plataforma, con una Administración. Devuelve su identificador de acceso.</summary>
    private async Task<string> NewCenterAsync(string type = "CentroDeDia")
    {
        var platformAccount = Guid.NewGuid();
        var platformSubject = $"corr-plat-{Guid.NewGuid():N}"[..28];
        await ExecuteAsync($"""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@platformAccount, @platformSubject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @platformAccount, '{PlatformCenterId}', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @platformAccount)
            """, new { platformAccount, platformSubject });
        var platform = await LoginAsync(platformSubject);
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var name = $"Centro Correcciones {suffix} (ficticio)";
        var created = await SendAsync(platform, "/Plataforma/NuevoCentro", "/Plataforma/NuevoCentro",
            ("Form.OperacionId", Guid.NewGuid().ToString()), ("Form.NombreCentro", name), ("Form.NombreUnidad", "Sala 1"),
            ("Form.IdentificadorAdministrador", $"corr-alta-{suffix}"), ("Form.NombreAdministrador", "Alta (ficticia)"), ("Form.TipoDeServicio", type), ("Form.ConfirmoTipo", "true"));
        Assert.Equal(HttpStatusCode.Redirect, created.StatusCode);
        using (var connection = await Db.OpenAsync())
        {
            _centerId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.centros WITH (NOLOCK) WHERE nombre_visible = @name", new { name });
            _unit = await connection.ExecuteScalarAsync<Guid>("SELECT TOP (1) id FROM dbo.unidades WHERE centro_id = @_centerId", new { _centerId });
        }

        (var subject, _adminAccount) = await AddProfileAsync("ADMINISTRACION", _unit);
        return subject;
    }

    /// <summary>Un Centro de Día con una persona que vino el último día del mes pasado y hoy no (con nota), con una ausencia y una restricción de entrega, y ya de baja.</summary>
    private async Task<string> NewDischargedPersonAsync()
    {
        var subject = await NewCenterAsync();
        var (_, nurse) = await AddProfileAsync("ENFERMERIA", _unit);
        _resident = await AddResidentAsync(Resident);
        await ExecuteAsync("""
            UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -40, creado_en) WHERE id = @_resident;
            INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
            SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -40, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @_resident ORDER BY vigente_desde;
            INSERT INTO dbo.asistencia_dia (id, centro_id, residente_id, fecha, numero, estado_codigo, causa_codigo, nota, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
            VALUES (NEWID(), @_centerId, @_resident, @lastMonth, 1, 'ASISTIO', NULL, NULL, @nurse, 'ENFERMERIA', SYSUTCDATETIME()),
                   (NEWID(), @_centerId, @_resident, @today, 1, 'NO_ASISTIO', 'OTRO', @Note, @nurse, 'ENFERMERIA', SYSUTCDATETIME());
            INSERT INTO dbo.ausencias_programadas (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@_absence, @_centerId, @_resident, 'REGISTRADA', @_absence, DATEADD(DAY, 2, @today), DATEADD(DAY, 6, @today), 'INGRESO_HOSPITALARIO', @nurse, 'ENFERMERIA', SYSUTCDATETIME());
            INSERT INTO dbo.regreso_funcion_centro
                (id, centro_id, funcion_codigo, numero, activa, confirma_informada, confirma_eipd, confirma_autoridad, confirma_personal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @_centerId, N'RESTRICCION_ENTREGA', 1, 1, 1, 1, 1, 1, @_adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
            INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@_restriction, @_centerId, @_resident, N'ALTA', @_restriction, @_adminAccount, 'ADMINISTRACION', SYSUTCDATETIME());
            INSERT INTO dbo.restriccion_entrega_nombre (restriccion_id, centro_id, residente_id, nombre) VALUES (@_restriction, @_centerId, @_resident, @Third);

            WAITFOR DELAY '00:00:00.010'; -- la etapa que se cierra acaba de abrirse, y la base no admite una sin duración (CK_rli_time)
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @episode UNIQUEIDENTIFIER = (SELECT episodio_id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @_resident AND vigente_hasta IS NULL);
            INSERT INTO dbo.bajas_residente (id, residente_id, centro_id, episodio_id, unidad_id, motivo_codigo, conservar_hasta, dada_por_cuenta_id, dada_en)
            VALUES (NEWID(), @_resident, @_centerId, @episode, @_unit, 'ALTA_VOLUNTARIA', DATEADD(YEAR, 15, CAST(@now AS DATE)), @_adminAccount, @now);
            UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE residente_id = @_resident AND vigente_hasta IS NULL;
            UPDATE dbo.residentes SET estado = 'INACTIVE', motivo_inactivacion = N'baja de prueba', inactivado_en = @now, inactivado_por_cuenta_id = @_adminAccount,
                   inactivado_por_perfil = 'ADMINISTRACION' WHERE id = @_resident;
            """, new
        {
            _resident, _centerId, _unit, _adminAccount, _absence, _restriction, nurse, Note, Third,
            today = Today.ToDateTime(TimeOnly.MinValue), lastMonth = LastMonth.ToDateTime(TimeOnly.MinValue),
        });
        return subject;
    }

    private static async Task<HttpResponseMessage> SendAsync(HttpClient client, string formUrl, string url, params (string Key, string Value)[] fields)
    {
        var form = await client.GetStringAsync(formUrl);
        return await client.PostAsync(url, new FormUrlEncodedContent(
            fields.Select(f => new KeyValuePair<string, string>(f.Key, f.Value)).Prepend(new(Token, ExtractValue(form, Token)))));
    }

    /// <summary>Envía una corrección y devuelve la pantalla a la que vuelve.</summary>
    private async Task<string> CorrectAsync(HttpClient client, string action, params (string Key, string Value)[] fields)
    {
        var response = await SendAsync(client, PageUrl, $"/Administracion/{action}", [("residenteId", _resident.ToString()), .. fields]);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/Administracion/CorregirAsistencia", response.Headers.Location!.OriginalString);
        return Text(await client.GetStringAsync(response.Headers.Location));
    }

    [Fact]
    public async Task Administracion_llega_desde_las_bajas_corrige_y_ve_como_ha_quedado_sin_nota_ni_nombres()
    {
        var admin = await LoginAsync(await NewDischargedPersonAsync());
        var list = Text(await admin.GetStringAsync("/Administracion/Bajas"));
        Assert.Contains($"href=\"{PageUrl}\"", list);
        Assert.Contains("puedes corregir lo que ya esté anotado del Centro de Día", list);

        var response = await admin.GetAsync(PageUrl);
        Assert.Contains("no-store", response.Headers.CacheControl!.ToString());
        var page = Text(await response.Content.ReadAsStringAsync());
        Assert.Contains($"Corregir la asistencia de {Resident}</h1>", page);
        Assert.Contains($"De baja en el centro desde el {Today:dd/MM/yyyy}.", page);
        Assert.Contains($"data-dia=\"{Today:yyyy-MM-dd}\"", page);
        Assert.DoesNotContain($"data-dia=\"{LastMonth:yyyy-MM-dd}\"", page);
        Assert.Contains($"Anotado el {Today:dd/MM/yyyy} por Enfermería.", page);
        Assert.Contains($"Del {Today.AddDays(2):dd/MM/yyyy} al {Today.AddDays(6):dd/MM/yyyy}", page);
        Assert.Contains("Ver y retirar", page);
        // Ni la nota, ni el motivo de la ausencia, ni el nombre del tercero; el de la persona, solo en su título y en ningún atributo.
        Assert.DoesNotContain(Note, page);
        Assert.DoesNotContain("ospitalari", page);
        Assert.DoesNotContain(Third, page);
        Assert.DoesNotContain(Resident, Regex.Match(page, "<title>(.*?)</title>", RegexOptions.Singleline).Value);
        Assert.Equal(1, Regex.Count(page, Regex.Escape(Resident)));

        // El otro mes, y al corregir se vuelve a él.
        var before = Text(await admin.GetStringAsync($"{PageUrl}&mes={new DateOnly(LastMonth.Year, LastMonth.Month, 1):yyyy-MM-dd}"));
        Assert.Contains($"data-dia=\"{LastMonth:yyyy-MM-dd}\"", before);
        Assert.DoesNotContain($"data-dia=\"{Today:yyyy-MM-dd}\"", before);
        var absent = await CorrectAsync(admin, "CorregirDiaAsistencia",
            ("fecha", $"{LastMonth:yyyy-MM-dd}"), ("version", "1"), ("resultado", "SinAviso"), ("motivo", "ErrorDelCentro"), ("mes", ExtractValue(before, "mes")));
        Assert.Contains($"El {LastMonth:dd/MM/yyyy} consta como «No vino · No avisó».", absent);
        Assert.Contains($"data-dia=\"{LastMonth:yyyy-MM-dd}\"", absent);
        Assert.Contains($"Anotado el {Today:dd/MM/yyyy} por Administración.", absent);
        // Un mes sin nada anotado: se enseña el último que tiene algo, y se dice cuál.
        Assert.Contains($"data-dia=\"{Today:yyyy-MM-dd}\"", Text(await admin.GetStringAsync($"{PageUrl}&mes=2001-01-01")));

        // Quitar la nota y repetirlo dicen lo mismo: no se sabe si había una.
        var same = $"El {Today:dd/MM/yyyy} consta como «No vino · Otro motivo», sin nota.";
        Assert.Contains(same, await CorrectAsync(admin, "CorregirDiaAsistencia", ("fecha", $"{Today:yyyy-MM-dd}"), ("version", "1"), ("resultado", "Otro"), ("motivo", "PeticionDeLaPersona")));
        Assert.Contains(same, await CorrectAsync(admin, "CorregirDiaAsistencia", ("fecha", $"{Today:yyyy-MM-dd}"), ("version", "2"), ("resultado", "Otro"), ("motivo", "PeticionDeLaPersona")));
        Assert.Equal(4, await CountAsync("asistencia_dia"));

        Assert.Contains("escribe el nuevo último día", await CorrectAsync(admin, "AcortarAusenciaAnotada", ("ausenciaId", _absence.ToString()), ("motivo", "ErrorDelCentro")));
        Assert.Equal(1, await CountAsync("ausencias_programadas"));
        Assert.Contains($"Ausencia acortada: termina el {Today.AddDays(4):dd/MM/yyyy}.",
            await CorrectAsync(admin, "AcortarAusenciaAnotada", ("ausenciaId", _absence.ToString()), ("nuevoHasta", $"{Today.AddDays(4):yyyy-MM-dd}"), ("motivo", "ErrorDelCentro")));
        var annulled = await CorrectAsync(admin, "AnularAusenciaAnotada", ("ausenciaId", _absence.ToString()), ("motivo", "ErrorDelCentro"));
        Assert.Contains("Ausencia anulada.", annulled);
        Assert.Contains("No hay ninguna ausencia que corregir aquí.", annulled);

        // El nombre solo sale al pedirlo, y en ningún atributo.
        var named = Text(await admin.GetStringAsync($"{PageUrl}&restricciones=true"));
        Assert.Contains($"text-break\">{Third}</div>", named);
        Assert.Equal(1, Regex.Count(named, Regex.Escape(Third)));
        Assert.Contains("sigue en sus copias de seguridad hasta que caducan", named);
        Assert.Contains("falta marcar la confirmación",
            await CorrectAsync(admin, "RetirarRestriccionAnotada", ("restriccionId", _restriction.ToString()), ("borrarNombre", "true"), ("motivo", "PeticionDeLaPersona")));
        Assert.Equal((1, 1), (await CountAsync("restriccion_entrega"), await CountAsync("restriccion_entrega_nombre")));
        var removed = await CorrectAsync(admin, "RetirarRestriccionAnotada",
            ("restriccionId", _restriction.ToString()), ("borrarNombre", "true"), ("confirmaBorrar", "true"), ("motivo", "PeticionDeLaPersona"), ("mes", ExtractValue(before, "mes")));
        Assert.Contains("Restricción retirada y nombre borrado.", removed);
        Assert.Contains($"data-dia=\"{LastMonth:yyyy-MM-dd}\"", removed);
        Assert.DoesNotContain("Restricción de entrega</h2>", removed);
        Assert.Equal((2, 0), (await CountAsync("restriccion_entrega"), await CountAsync("restriccion_entrega_nombre")));

        // La auditoría del centro dice quién y por qué, sin lo que había.
        var audit = Text(await admin.GetStringAsync("/Administracion/Auditoria"));
        Assert.Contains("<div class=\"fw-semibold\">Pantalla «Corregir la asistencia» de una persona abierta</div>", audit);
        Assert.Contains("<div class=\"fw-semibold\">Día de asistencia corregido por Administración</div>", audit);
        Assert.Contains("<div class=\"fw-semibold\">Ausencia programada acortada al corregir la asistencia</div>", audit);
        Assert.Contains("<div class=\"small\">Por qué: Lo pide la persona o su representante</div>", audit);
        Assert.Contains("<div class=\"small\">Por qué: El centro ha detectado un error</div>", audit);
        Assert.DoesNotContain(Third, audit);
        Assert.DoesNotContain(Note, audit);
        Assert.DoesNotContain("Otro motivo", audit);
    }

    [Theory]
    [InlineData("SinAviso", null)]
    [InlineData("SinAviso", "PorqueSi")]
    [InlineData(null, "ErrorDelCentro")]
    [InlineData("Quizá", "ErrorDelCentro")]
    [InlineData("1", "ErrorDelCentro")]
    public async Task Sin_elegir_como_queda_y_por_que_no_se_guarda_y_se_dice(string? result, string? reason)
    {
        var admin = await LoginAsync(await NewDischargedPersonAsync());

        var page = await CorrectAsync(admin, "CorregirDiaAsistencia",
            [("fecha", $"{Today:yyyy-MM-dd}"), ("version", "1"), .. result is null ? [] : new[] { ("resultado", result) }, .. reason is null ? [] : new[] { ("motivo", reason) }]);

        Assert.Contains("No se ha guardado: elige cómo debe quedar y por qué se corrige.", page);
        Assert.Equal(2, await CountAsync("asistencia_dia"));
    }

    [Fact]
    public async Task Sin_permiso_se_dice_lo_mismo_de_quien_asistio_y_de_quien_no_existe_y_los_demas_perfiles_no_entran()
    {
        await NewDischargedPersonAsync();
        var (elsewhere, _) = await AddProfileAsync("ADMINISTRACION", null);
        var admin = await LoginAsync(elsewhere);

        var attended = Text(await admin.GetStringAsync(PageUrl));
        var unknown = Text(await admin.GetStringAsync($"/Administracion/CorregirAsistencia?residenteId={Guid.NewGuid()}"));

        static string Main(string html) => Regex.Match(html, "<h1.*?</h1>.*?data-correccion-sin-datos>.*?</div>", RegexOptions.Singleline).Value;
        Assert.Contains(Denied, Main(attended));
        Assert.Equal(Main(unknown), Main(attended));
        Assert.DoesNotContain(Resident, attended);
        Assert.DoesNotContain("Guardar la corrección", attended);

        var (nurseSubject, _) = await AddProfileAsync("ENFERMERIA", _unit);
        var nurse = await LoginAsync(nurseSubject);
        var refused = await nurse.GetAsync(PageUrl);
        Assert.Equal(HttpStatusCode.Redirect, refused.StatusCode);
        Assert.DoesNotContain("CorregirAsistencia", refused.Headers.Location!.OriginalString);
        // Los envíos de los demás perfiles los rechaza el caso de uso.
        var sent = await SendAsync(nurse, "/Asistencia", "/Administracion/CorregirDiaAsistencia", ("residenteId", _resident.ToString()),
            ("fecha", $"{Today:yyyy-MM-dd}"), ("version", "1"), ("resultado", "Asistio"), ("motivo", "ErrorDelCentro"));
        Assert.StartsWith("/Administracion/CorregirAsistencia", sent.Headers.Location!.OriginalString);
        Assert.Equal(2, await CountAsync("asistencia_dia"));
    }

    [Fact]
    public async Task Si_no_se_puede_leer_o_guardar_lo_dice_no_lo_da_por_vacio_y_no_ofrece_corregir()
    {
        var subject = await NewDischargedPersonAsync();

        WebApplicationFactory<Program> Failing(string method) => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IAttendanceRectificationStore>(services, method)));
        var unread = Text(await (await LoginAsync(subject, Failing(nameof(IAttendanceRectificationStore.OpenAsync)))).GetStringAsync(PageUrl));

        Assert.Contains("No se ha podido cargar lo anotado de esta persona. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("No hay ningún día anotado", unread);
        Assert.DoesNotContain("No hay ninguna ausencia", unread);
        Assert.DoesNotContain("Guardar la corrección", unread);
        Assert.DoesNotContain("name=\"motivo\"", unread);

        var unsaved = await CorrectAsync(await LoginAsync(subject, Failing(nameof(IAttendanceRectificationStore.RectifyMarkAsync))), "CorregirDiaAsistencia",
            ("fecha", $"{Today:yyyy-MM-dd}"), ("version", "1"), ("resultado", "Asistio"), ("motivo", "ErrorDelCentro"));
        Assert.Contains("No se ha podido guardar. Vuelve a cargar la pantalla y comprueba cómo ha quedado.", unsaved);

        // Sin saber si el centro tuvo Centro de Día, el botón se ofrece igual: la pantalla lo comprueba y lo dice.
        var unknown = await LoginAsync(subject, Failing(nameof(IAttendanceRectificationStore.CenterHadDayUnitsAsync)));
        Assert.Contains($"href=\"{PageUrl}\"", Text(await unknown.GetStringAsync("/Administracion/Bajas")));
        _resident = await AddResidentAsync("Persona activa (ficticia)");
        Assert.Contains($"href=\"{PageUrl}\"", Text(await unknown.GetStringAsync($"/Administracion/Residente?residenteId={_resident}")));
    }

    [Theory]
    [InlineData("CentroDeDia", true)]
    [InlineData("Residencia", false)]
    public async Task El_boton_sale_en_la_ficha_de_cualquier_persona_solo_si_el_centro_tiene_o_tuvo_Centro_de_Dia(string type, bool offered)
    {
        var admin = await LoginAsync(await NewCenterAsync(type));
        _resident = await AddResidentAsync("Persona activa (ficticia)");

        var file = Text(await admin.GetStringAsync($"/Administracion/Residente?residenteId={_resident}"));

        Assert.Equal(offered, file.Contains($"href=\"{PageUrl}\"", StringComparison.Ordinal));
        if (offered)
        {
            // Activa y en su unidad de día: se le dice dónde se corrige, sin ofrecer corregir días aquí.
            var page = Text(await admin.GetStringAsync(PageUrl));
            Assert.Contains("sus días los corrigen Auxiliar, Enfermería o Medicina en «Asistencia»", page);
            Assert.DoesNotContain("Días anotados</h2>", page);
            Assert.DoesNotContain("Un día corregido queda sin nota", page);
            Assert.Contains("Volver a su ficha", page);
        }
        else
        {
            Assert.Contains(Denied, Text(await admin.GetStringAsync(PageUrl)));
        }
    }
}
