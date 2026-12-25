using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Servicios y unidades de un centro en la ficha de Plataforma (ADR 0020, B2), por HTTP y con SQL real: añadir y dar de baja un servicio y crear una unidad con la petición del centro, el reenvío que no crea otra,
/// la corrección del tipo de una unidad, lo que ve la Administración en su auditoría y, con cada lectura fallando, que la pantalla lo dice y no ofrece sus acciones.
/// </summary>
public partial class ServiciosYUnidadesPaginasTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Token = "__RequestVerificationToken";
    private const string PlatformCenterId = "5F3A1C00-0000-4000-8000-000000000001";

    private static SqlConnectionFactory Db => new(WebAppFactory.TestConnectionString);

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static string Recibida() => CenterTime.Local(DateTimeOffset.UtcNow.AddHours(-1)).DateTime.ToString("yyyy-MM-ddTHH:mm");

    private async Task<string> CreatePlatformSubjectAsync()
    {
        var accountId = Guid.NewGuid();
        var subject = $"b2-plat-{Guid.NewGuid():N}"[..28];
        using var connection = await Db.OpenAsync();
        await connection.ExecuteAsync($"""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '{PlatformCenterId}', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, subject });
        return subject;
    }

    private async Task<HttpClient> LoginAsync(string subject)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(client, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return client;
    }

    private async Task<HttpClient> LoginPlatformAsync() => await LoginAsync(await CreatePlatformSubjectAsync());

    /// <summary>Envía un formulario con su token y, si responde con una redirección, devuelve la página a la que lleva (con su aviso).</summary>
    private static async Task<string> PostAsync(HttpClient client, string getPage, string postPage, IEnumerable<KeyValuePair<string, string>> fields)
    {
        var html = await client.GetStringAsync(getPage);
        var all = new List<KeyValuePair<string, string>> { new(Token, ExtractValue(html, Token)) };
        all.AddRange(fields);
        var response = await client.PostAsync(postPage, new FormUrlEncodedContent(all));
        return response.StatusCode == HttpStatusCode.Redirect
            ? "REDIRECT:" + WebUtility.HtmlDecode(await client.GetStringAsync(response.Headers.Location!))
            : WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
    }

    private async Task<string> GetAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

    private async Task<(Guid CenterId, string Suffix)> CreateCenterAsync(HttpClient platform, string type)
    {
        var suffix = Guid.NewGuid().ToString("N")[..10];
        var name = $"Centro B2 {suffix} (ficticio)";
        var result = await PostAsync(platform, "/Plataforma/NuevoCentro", "/Plataforma/NuevoCentro",
        [
            new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.NombreCentro", name), new("Form.NombreUnidad", "Sala 1"),
            new("Form.IdentificadorAdministrador", $"b2-admin-{suffix}"), new("Form.NombreAdministrador", "Admin B2 (ficticio)"),
            new("Form.TipoDeServicio", type), new("Form.ConfirmoTipo", "true"),
        ]);
        Assert.Contains("Centro creado.", result);
        using var connection = await Db.OpenAsync();
        return (await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.centros WITH (NOLOCK) WHERE nombre_visible = @name", new { name }), suffix);
    }

    private static string CenterUrl(Guid centerId) => $"/Plataforma/Centro?centroId={centerId}";

    private static List<KeyValuePair<string, string>> ServiceFields(Guid centerId, string service, string? channel = "Correo", bool confirm = true, bool requester = true)
    {
        var fields = new List<KeyValuePair<string, string>> { new("CentroId", centerId.ToString()), new("Servicio", service), new("SolicitudRecibidaEn", Recibida()) };
        if (channel is not null)
        {
            fields.Add(new("Canal", channel));
        }

        if (confirm)
        {
            fields.Add(new("Confirmo", "true"));
        }

        if (requester)
        {
            fields.Add(new("ConfirmoSolicitante", "true"));
        }

        return fields;
    }

    private static List<KeyValuePair<string, string>> UnitFields(Guid centerId, Guid operationId, string name, string service, bool confirm = true, bool requester = true)
    {
        var fields = new List<KeyValuePair<string, string>>
        {
            new("CentroId", centerId.ToString()), new("OperacionId", operationId.ToString()), new("Nombre", name), new("Servicio", service),
            new("SolicitudRecibidaEn", Recibida()), new("Canal", "Telefono"),
        };
        if (confirm)
        {
            fields.Add(new("Confirmo", "true"));
        }

        if (requester)
        {
            fields.Add(new("ConfirmoSolicitante", "true"));
        }

        return fields;
    }

    private static async Task<int> CountAsync(string sql, object parameters)
    {
        using var connection = await Db.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(sql, parameters);
    }

    [Fact]
    public async Task La_ficha_de_un_centro_de_un_servicio_ofrece_anadir_el_otro_no_dar_de_baja_el_unico_ni_crear_unidades()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");

        var sheet = await GetAsync(platform, CenterUrl(centerId));

        Assert.Contains("Servicios y unidades", sheet);
        Assert.Contains("Añadir un servicio", sheet);
        // Solo se ofrece el servicio que falta, sin preseleccionar.
        Assert.Matches(new Regex("<option value=\"Residencia\">Residencia</option>"), sheet);
        Assert.DoesNotMatch(new Regex("<select[^>]*name=\"Servicio\"[^>]*>(?:(?!</select>).)*<option value=\"CentroDeDia\">", RegexOptions.Singleline), sheet);
        Assert.Contains("No se puede dar de baja: Es el único servicio del centro.", sheet);
        Assert.DoesNotContain("data-formulario-quitar-servicio", sheet);
        Assert.Contains("Corregir un error de alta", sheet);
        Assert.Contains("Sala 1", sheet);
        Assert.DoesNotContain("data-formulario-crear-unidad", sheet);
        Assert.Contains("Con un solo servicio, la Administración del centro crea sus unidades", sheet);
        Assert.DoesNotContain("Corregir tipo…", sheet);
    }

    [Fact]
    public async Task Lo_que_viene_de_la_constancia_antigua_dice_que_es_anterior_al_0126_con_un_servicio_y_con_dos()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        using (var connection = await Db.OpenAsync())
        {
            // La constancia antigua ya no admite filas: el disparador se desactiva solo para sembrar una «de antes», dentro de una transacción para que nadie lo vea apagado.
            await connection.ExecuteAsync("""
                SET XACT_ABORT ON;
                BEGIN TRANSACTION;
                DISABLE TRIGGER dbo.TR_tsc_cerrada ON dbo.tipos_servicio_centro;
                INSERT INTO dbo.tipos_servicio_centro (id, centro_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), @centerId, 1, N'CENTRO_DE_DIA', N'ALTA', cambiado_por_cuenta_id, N'PLATAFORMA', '2026-01-15T09:00:00'
                  FROM dbo.servicios_centro_constancia WHERE centro_id = @centerId;
                ENABLE TRIGGER dbo.TR_tsc_cerrada ON dbo.tipos_servicio_centro;
                COMMIT;
                """, new { centerId });
        }

        // La marca va en la línea de enero (la antigua) y en ninguna otra.
        static void OnlyTheOldLineIsMarked(string page)
        {
            var marked = Regex.Matches(page, "<li class=\"list-group-item\">(?:(?!</li>).)*?data-constancia-antigua(?:(?!</li>).)*</li>", RegexOptions.Singleline);
            Assert.Single(marked);
            Assert.Contains("15/01/2026", marked[0].Value);
            Assert.Contains("Constancia antigua, anterior al 0126", marked[0].Value);
        }

        var single = await GetAsync(platform, CenterUrl(centerId));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var several = await GetAsync(platform, CenterUrl(centerId));

        Assert.Contains("Constancia del tipo de servicio", single);
        OnlyTheOldLineIsMarked(single);
        Assert.DoesNotContain("Constancia del tipo de servicio", several);
        OnlyTheOldLineIsMarked(several);
    }

    [Fact]
    public async Task Anadir_un_servicio_pide_confirmacion_y_peticion_y_con_dos_servicios_la_ficha_ofrece_las_unidades()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");

        var before = await GetAsync(platform, CenterUrl(centerId));
        var unconfirmed = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia", confirm: false));
        var noChannel = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia", channel: null));
        var added = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var again = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        Assert.Contains("Marca la casilla para confirmar que el centro ha pedido añadir el servicio.", unconfirmed);
        Assert.Contains("La petición del centro no es válida", noChannel);
        Assert.Contains("Servicio añadido (referencia RESIDENCIA-0001)", added);
        Assert.Contains("data-tipo-servicio=\"RESIDENCIA\"", added);
        Assert.Contains("data-tipo-servicio=\"CENTRO_DE_DIA\"", added);
        // Con dos servicios: ya no se corrige el tipo del centro, se crean unidades y se corrige unidad a unidad.
        Assert.DoesNotContain("Tipo actual:", added);
        Assert.Contains("se corrige unidad a unidad", added);
        Assert.Contains("data-formulario-crear-unidad", added);
        Assert.Contains("Corregir tipo…", added);
        Assert.Contains("Desde este momento", before);
        // Recordatorio de privacidad (DPO, 2026-12-09): el centro revisa su EIPD, su registro y su información; el aviso previo no depende de ningún dato.
        Assert.Contains("data-recordatorio-privacidad", before);
        Assert.Contains("el centro (no Plataforma) tiene que revisar", before);
        Assert.Contains("recuérdale que debe revisar su EIPD, su registro de actividades", added);
        Assert.Contains("Servicio añadido por petición del centro", added);
        Assert.Contains("Petición <code>RESIDENCIA-0001</code>", added);
        Assert.Contains("Alta del centro", added);
        Assert.Contains("El centro ya ofrece ese servicio", again);
    }

    /// <summary>Los tres cambios que se hacen a petición del centro piden confirmar también quién la hizo (Orlando, 2026-12-21): sin esa casilla no se guarda nada, aunque lo demás esté completo.</summary>
    [Fact]
    public async Task Los_cambios_a_peticion_del_centro_piden_confirmar_quien_lo_pide_y_sin_esa_casilla_no_se_guardan()
    {
        const string Missing = "Marca la casilla para confirmar que la petición viene de la dirección o de la Administración principal del centro.";
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        Task<int> ServicesAsync() => CountAsync("SELECT COUNT(*) FROM dbo.servicios_centro WHERE centro_id = @centerId", new { centerId });
        Task<int> UnitsAsync() => CountAsync("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @centerId", new { centerId });
        // Un formulario, desde que se abre hasta que se cierra: su casilla es suya, no la de otro de la misma página.
        static string FormOf(string page, string marker) => Regex.Match(page, $"<form[^>]*{marker}.*?</form>", RegexOptions.Singleline).Value;

        var addForm = FormOf(await GetAsync(platform, CenterUrl(centerId)), "data-formulario-anadir-servicio");
        var notAdded = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia", requester: false));
        var servicesAfterAdd = await ServicesAsync();
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var mixed = await GetAsync(platform, CenterUrl(centerId));
        var notCreated = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia", requester: false));
        var unitsAfterCreate = await UnitsAsync();
        var notRemoved = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/QuitarServicio", ServiceFields(centerId, "Residencia", requester: false));
        var servicesAfterRemove = await ServicesAsync();

        foreach (var form in new[] { addForm, FormOf(mixed, "data-formulario-crear-unidad"), FormOf(mixed, "data-formulario-quitar-servicio") })
        {
            Assert.Matches(new Regex("<input[^>]*type=\"checkbox\"[^>]*name=\"ConfirmoSolicitante\"[^>]*required"), form);
            Assert.Contains("Confirmo que la petición viene de la dirección o de la Administración principal del centro.", form);
        }

        // Cada casilla tiene su propio id: la etiqueta marca la suya.
        var ids = Regex.Matches(mixed, "name=\"ConfirmoSolicitante\" id=\"([^\"]+)\"").Select(match => match.Groups[1].Value).ToList();
        Assert.Equal(2, ids.Count);
        Assert.Equal(ids.Count, ids.Distinct().Count());
        Assert.All(ids, id => Assert.Contains($"for=\"{id}\"", mixed));
        Assert.Contains(Missing, notAdded);
        Assert.Equal(1, servicesAfterAdd);
        Assert.Contains(Missing, notCreated);
        Assert.Equal(1, unitsAfterCreate);
        Assert.Contains(Missing, notRemoved);
        Assert.Equal(2, servicesAfterRemove);

        // Al dar de baja un servicio se recuerda lo que tiene que revisar el centro; lo de corregir la asistencia, solo si es el Centro de Día.
        const string Reminder = "el centro (no Plataforma) tiene que revisar su registro de actividades, su EIPD";
        const string Correction = "su Administración puede corregirlo con «Corregir asistencia»";
        var removeResidence = FormOf(mixed, "data-formulario-quitar-servicio");
        Assert.Contains(Reminder, removeResidence);
        Assert.DoesNotContain(Correction, removeResidence);
        await CountAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE centro_id = @centerId; SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @centerId", new { centerId });
        var removeDayCenter = Regex.Matches(await GetAsync(platform, CenterUrl(centerId)), "<form[^>]*data-formulario-quitar-servicio.*?</form>", RegexOptions.Singleline)
            .Select(match => match.Value).Single(form => form.Contains("value=\"CentroDeDia\"", StringComparison.Ordinal));
        Assert.Contains(Reminder, removeDayCenter);
        Assert.Contains(Correction, removeDayCenter);
    }

    [Fact]
    public async Task Crear_una_unidad_no_pide_codigo_da_su_referencia_y_un_reenvio_no_crea_otra()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var form = await GetAsync(platform, CenterUrl(centerId));
        var operationId = Guid.Parse(Regex.Match(form, "name=\"OperacionId\" value=\"([0-9a-f-]{36})\"").Groups[1].Value);

        var unconfirmed = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Planta Alta (ficticia)", "Residencia", confirm: false));
        var created = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Planta Alta (ficticia)", "Residencia"));
        var resent = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Planta Alta (ficticia)", "Residencia"));

        // El formulario no pide el código: se deriva del nombre.
        Assert.DoesNotContain("name=\"Codigo\"", form);
        Assert.Contains("El código de la unidad se deriva del nombre.", form);
        Assert.Contains("Marca la casilla para confirmar que el centro ha pedido la unidad.", unconfirmed);
        Assert.Contains("Unidad creada (referencia UNIDAD-0001)", created);
        Assert.Contains("Nadie la tiene concedida todavía", created);
        Assert.Contains("Unidad creada (referencia UNIDAD-0001)", resent);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @centerId AND nombre_visible = N'Planta Alta (ficticia)'", new { centerId }));
        Assert.Contains("PLANTA-ALTA-FICTICIA", created);
        Assert.Contains("Unidad creada: Planta Alta (ficticia)", created);
        Assert.Contains("Petición <code>UNIDAD-0001</code>", created);
    }

    [Fact]
    public async Task Corregir_el_tipo_de_una_unidad_se_abre_en_su_pagina_pide_confirmacion_y_cambia_el_tipo()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var operationId = Guid.NewGuid();
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Unidad Mal Elegida (ficticia)", "Residencia"));
        var page = $"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={operationId}";

        var opened = await GetAsync(platform, page);
        var unconfirmed = await PostAsync(platform, page, "/Plataforma/CorregirTipoUnidad", [new("CentroId", centerId.ToString()), new("UnidadId", operationId.ToString()), new("TipoDeServicio", "CentroDeDia")]);
        var corrected = await PostAsync(platform, page, "/Plataforma/CorregirTipoUnidad",
            [new("CentroId", centerId.ToString()), new("UnidadId", operationId.ToString()), new("TipoDeServicio", "CentroDeDia"), new("Confirmo", "true")]);

        Assert.Contains("Corregir el tipo de «Unidad Mal Elegida (ficticia)»", opened);
        Assert.Contains("data-formulario-tipo-unidad", opened);
        Assert.Contains("La unidad pasará de <strong>Residencia</strong> a <strong>Centro de Día</strong>", opened);
        Assert.DoesNotContain("name=\"Canal\"", opened);
        Assert.Contains("Marca la casilla para confirmar la corrección del tipo de la unidad.", unconfirmed);
        Assert.Contains("Tipo de la unidad corregido.", corrected);
        Assert.Equal("CENTRO_DE_DIA", await ScalarTypeAsync(operationId));
        Assert.Contains("Tipo de una unidad corregido", corrected);
        // El aviso de que puede apagarse la asistencia solo sale en una unidad que hoy es de Centro de Día.
        Assert.DoesNotContain("data-aviso-asistencia", opened);
        var reopened = await GetAsync(platform, page);
        Assert.Contains("data-aviso-asistencia", reopened);
        Assert.Contains("la asistencia se apaga (queda en la auditoría)", reopened);
    }

    [Fact]
    public async Task Plataforma_no_corrige_la_ultima_unidad_de_dia_con_el_regreso_a_casa_activado_y_dice_por_que()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var admin = await LoginAsync($"b2-admin-{suffix}");
        await PostAsync(admin, "/Regreso/Ajustes", "/Regreso/Ajustes",
            [new("funcion", "ComoVuelve"), new("version", "0"), new("encender", "true"), new("informada", "true"), new("eipd", "true")]);
        Guid unitId;
        using (var connection = await Db.OpenAsync())
        {
            unitId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { centerId });
        }

        var opened = await platform.GetAsync($"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={unitId}");
        Assert.Equal(HttpStatusCode.Redirect, opened.StatusCode);
        Assert.Contains("El centro tiene activada alguna función de «Regreso a casa»", await GetAsync(platform, opened.Headers.Location!.OriginalString));
        var sent = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CorregirTipoUnidad",
            [new("CentroId", centerId.ToString()), new("UnidadId", unitId.ToString()), new("TipoDeServicio", "Residencia"), new("Confirmo", "true")]);

        Assert.Contains("su Administración tiene que desactivarla", sent);
        Assert.Equal("CENTRO_DE_DIA", await ScalarTypeAsync(unitId));
    }

    private static async Task<string> ScalarTypeAsync(Guid unitId)
    {
        using var connection = await Db.OpenAsync();
        return await connection.ExecuteScalarAsync<string>("SELECT tipo_de_servicio FROM dbo.unidades WHERE id = @unitId", new { unitId }) ?? "";
    }

    [Fact]
    public async Task Dar_de_baja_un_servicio_sin_unidades_activas_se_ofrece_y_se_hace_con_su_peticion()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        var sheet = await GetAsync(platform, CenterUrl(centerId));
        var unconfirmed = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/QuitarServicio", ServiceFields(centerId, "Residencia", confirm: false));
        var removed = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/QuitarServicio", ServiceFields(centerId, "Residencia"));
        var blocked = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/QuitarServicio", ServiceFields(centerId, "CentroDeDia"));

        // La Residencia no tiene unidad: se ofrece darla de baja; el Centro de Día sí la tiene, y se dice por qué no.
        Assert.Contains("Dar de baja el servicio de Residencia", sheet);
        Assert.DoesNotContain("Dar de baja el servicio de Centro de Día", sheet);
        Assert.Contains("No se puede dar de baja: Tiene unidades activas", sheet);
        Assert.Contains("Marca la casilla para confirmar que el centro ha pedido dar de baja el servicio.", unconfirmed);
        Assert.Contains("Servicio dado de baja (referencia RESIDENCIA-0002)", removed);
        Assert.Contains("Servicio dado de baja por petición del centro", removed);
        Assert.Contains("No se puede dar de baja el único servicio del centro", blocked);
    }

    [Fact]
    public async Task La_administracion_del_centro_ve_en_su_auditoria_lo_que_hace_Plataforma_con_la_referencia_de_la_peticion()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var operationId = Guid.NewGuid();
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Unidad Auditada (ficticia)", "Residencia"));
        await PostAsync(platform, $"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={operationId}", "/Plataforma/CorregirTipoUnidad",
            [new("CentroId", centerId.ToString()), new("UnidadId", operationId.ToString()), new("TipoDeServicio", "CentroDeDia"), new("Confirmo", "true")]);
        var admin = await LoginAsync($"b2-admin-{suffix}");

        var audit = await GetAsync(admin, "/Administracion/Auditoria");

        Assert.Contains("Servicio añadido por petición del centro", audit);
        Assert.Contains("Servicio: Residencia", audit);
        Assert.Contains("RESIDENCIA-0001", audit);
        Assert.Contains("Unidad creada", audit);
        Assert.Contains("Unidad Auditada (ficticia)", audit);
        Assert.Contains("UNIDAD-0001", audit);
        Assert.Contains("Tipo de servicio de una unidad corregido", audit);
        Assert.Contains("<th scope=\"col\">Petición</th>", audit);
    }

    [Fact]
    public async Task Con_dos_servicios_la_Administracion_no_ve_Nueva_unidad_sino_que_las_crea_Plataforma()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        var single = await GetAsync(admin, "/Administracion/Estructura");

        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        // La Administración ya había cargado su página (y el servicio del centro, en caché): tras añadir el servicio, ve el cambio de inmediato.
        var several = await GetAsync(admin, "/Administracion/Estructura");

        Assert.Contains("Nueva unidad", single);
        Assert.DoesNotContain("data-unidades-solo-plataforma", single);
        Assert.DoesNotContain("Nueva unidad", several);
        Assert.Contains("data-unidades-solo-plataforma", several);
        Assert.Contains("Tu centro ofrece más de un servicio: las unidades nuevas las crea Plataforma. Pídeselo a Plataforma.", several);
    }

    /// <summary>La página con un método del repositorio de servicios fallando, a la que se entra como Plataforma.</summary>
    private async Task<string> FailingAsync(string subject, string method, string url)
    {
        var client = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped<ICenterServiceTypeRepository>(provider =>
        {
            var proxy = DispatchProxy.Create<ICenterServiceTypeRepository, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = provider.GetRequiredService<SqlCenterServiceTypes>();
            settings.Method = method;
            return proxy;
        }))).CreateClient();
        (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
        return WebUtility.HtmlDecode(await client.GetStringAsync(url));
    }

    [Fact]
    public async Task Con_la_lectura_de_los_servicios_fallando_la_ficha_lo_dice_y_no_ofrece_ni_anadir_ni_dar_de_baja_ni_crear()
    {
        var subject = await CreatePlatformSubjectAsync();
        var platform = await LoginAsync(subject);
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        var readable = await GetAsync(platform, CenterUrl(centerId));
        var unread = await FailingAsync(subject, nameof(ICenterServiceTypeRepository.GetServicesAsync), CenterUrl(centerId));

        Assert.Contains("Dar de baja el servicio de Residencia", readable);
        Assert.DoesNotContain("No se han podido cargar los servicios del centro.", readable);
        Assert.Contains("No se han podido cargar los servicios del centro. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("Dar de baja el servicio", unread);
        Assert.DoesNotContain("data-formulario-anadir-servicio", unread);
        // Sin la lista de servicios tampoco se puede saber si hay que corregir el tipo ni crear una unidad ni qué constancia hay.
        Assert.DoesNotContain("data-formulario-crear-unidad", unread);
        Assert.Contains("No se ha podido cargar la constancia de servicios y unidades. Vuelve a intentarlo.", unread);
    }

    [Fact]
    public async Task Con_la_lectura_de_las_unidades_fallando_la_ficha_lo_dice_y_no_ofrece_crear_ni_corregir()
    {
        var subject = await CreatePlatformSubjectAsync();
        var platform = await LoginAsync(subject);
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        var readable = await GetAsync(platform, CenterUrl(centerId));
        var unread = await FailingAsync(subject, nameof(ICenterServiceTypeRepository.GetUnitsAsync), CenterUrl(centerId));

        Assert.Contains("data-formulario-crear-unidad", readable);
        Assert.Contains("Corregir tipo…", readable);
        Assert.DoesNotContain("No se han podido cargar las unidades del centro.", readable);
        Assert.Contains("No se han podido cargar las unidades del centro. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("data-formulario-crear-unidad", unread);
        Assert.DoesNotContain("Corregir tipo…", unread);
        Assert.DoesNotContain("El centro no tiene ninguna unidad.", unread);
        // Los servicios sí se leyeron: se siguen ofreciendo.
        Assert.Contains("Dar de baja el servicio de Residencia", unread);
    }

    [Fact]
    public async Task Con_la_lectura_de_la_correccion_de_una_unidad_fallando_no_se_ofrece_ninguna_correccion()
    {
        var subject = await CreatePlatformSubjectAsync();
        var platform = await LoginAsync(subject);
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var operationId = Guid.NewGuid();
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, operationId, "Unidad Ilegible (ficticia)", "Residencia"));
        var url = $"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={operationId}";

        var readable = await GetAsync(platform, url);
        var unread = await FailingAsync(subject, nameof(ICenterServiceTypeRepository.GetUnitTypeCorrectionAsync), url);

        Assert.Contains("data-formulario-tipo-unidad", readable);
        Assert.DoesNotContain("No se ha podido cargar la unidad.", readable);
        Assert.Contains("No se ha podido cargar la unidad. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("data-formulario-tipo-unidad", unread);
    }

    [Fact]
    public async Task La_correccion_de_una_unidad_ajena_o_inexistente_se_rechaza_y_no_se_ofrece_nada()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        var response = await platform.GetAsync($"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={Guid.NewGuid()}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        var unknown = WebUtility.HtmlDecode(await platform.GetStringAsync(response.Headers.Location!));

        Assert.Contains("La unidad no existe en este centro", unknown);
        Assert.DoesNotContain("data-formulario-tipo-unidad", unknown);
    }

    private static List<KeyValuePair<string, string>> ScheduleFields(int version, string residenceHour, string residenceMargin, string dayHour = "17:30", string dayMargin = "60", string frequency = "Semanal") =>
    [
        new("Form.Version", version.ToString()), new("Form.ResumenFrecuencia", frequency),
        new("Form.Servicios[0].Servicio", "Residencia"), new("Form.Servicios[0].HoraPublicacion", residenceHour), new("Form.Servicios[0].MargenMinutos", residenceMargin),
        new("Form.Servicios[1].Servicio", "CentroDeDia"), new("Form.Servicios[1].HoraPublicacion", dayHour), new("Form.Servicios[1].MargenMinutos", dayMargin),
    ];

    [Fact]
    public async Task Con_dos_servicios_el_horario_de_los_comunicados_es_uno_por_servicio_se_guarda_con_historial_y_un_conflicto_no_sobrescribe()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        var single = await GetAsync(admin, "/Administracion/HorarioComunicados");

        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var page = await GetAsync(admin, "/Administracion/HorarioComunicados");
        var suggested = await GetAsync(admin, "/Administracion/HorarioComunicados?sugeridos=true");

        // Con un solo servicio, la pantalla de siempre; con dos, una tarjeta por servicio con su horario de partida, sin tocar el del otro.
        Assert.DoesNotContain("data-horario-por-servicio", single);
        Assert.Contains("data-horario-por-servicio", page);
        Assert.Matches(new Regex("data-servicio-horario=\"Residencia\".*?name=\"Form.Servicios\\[0\\].HoraPublicacion\"[^>]*value=\"19:00\".*?name=\"Form.Servicios\\[0\\].MargenMinutos\"[^>]*value=\"60\"", RegexOptions.Singleline), page);
        Assert.Matches(new Regex("data-servicio-horario=\"CentroDeDia\".*?name=\"Form.Servicios\\[1\\].HoraPublicacion\"[^>]*value=\"17:30\".*?name=\"Form.Servicios\\[1\\].MargenMinutos\"[^>]*value=\"60\"", RegexOptions.Singleline), page);
        Assert.Contains("la misma para todo el centro", page);
        Assert.Contains("Este centro sigue con el horario sugerido de cada servicio.", page);
        Assert.Contains("Aquí tienes el horario sugerido de cada servicio", suggested);

        var saved = await PostAsync(admin, "/Administracion/HorarioComunicados", "/Administracion/HorarioComunicadosServicios", ScheduleFields(0, "20:00", "90"));
        Assert.Contains("Horario de los comunicados guardado.", saved);
        Assert.Matches(new Regex("data-servicio-horario=\"Residencia\".*?name=\"Form.Servicios\\[0\\].HoraPublicacion\"[^>]*value=\"20:00\".*?value=\"90\"", RegexOptions.Singleline), saved);
        Assert.Contains("Residencia:", saved);
        Assert.Contains("19:00, 60 min y resumen semanal", saved);
        Assert.Contains("→ 20:00, 90 min y resumen semanal", saved);
        Assert.DoesNotContain("Centro de Día:", saved.Split("data-historial-horario")[1]);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WHERE centro_id = @centerId AND servicio_codigo = 'RESIDENCIA'", new { centerId }));

        // Otra persona abrió la pantalla antes de ese cambio: no se sobrescribe, se dice y lo escrito se conserva.
        var stale = await PostAsync(admin, "/Administracion/HorarioComunicados", "/Administracion/HorarioComunicadosServicios", ScheduleFields(0, "21:00", "45"));
        Assert.Contains("Otra persona ha cambiado el horario o los servicios del centro", stale);
        Assert.Contains("value=\"21:00\"", stale);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.comunicados_horario_centro WHERE centro_id = @centerId AND servicio_codigo = 'RESIDENCIA' AND hora_publicacion = '20:00'", new { centerId }));

        // Una hora o un margen fuera de rango no guardan nada.
        var invalid = await PostAsync(admin, "/Administracion/HorarioComunicados", "/Administracion/HorarioComunicadosServicios", ScheduleFields(1, "20:00", "5000"));
        Assert.DoesNotContain("REDIRECT:", invalid);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WHERE centro_id = @centerId", new { centerId }));
    }

    [Fact]
    public async Task Un_envio_del_horario_sin_exactamente_los_servicios_del_centro_no_dice_que_otra_persona_lo_ha_cambiado()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var admin = await LoginAsync($"b2-admin-{suffix}");
        // La versión es la vigente: nadie ha cambiado nada. Falta un servicio, o va repetido.
        var onlyOne = ScheduleFields(0, "20:00", "90").Where(field => !field.Key.StartsWith("Form.Servicios[1]", StringComparison.Ordinal)).ToList();
        var repeated = ScheduleFields(0, "20:00", "90").Select(field => field.Key == "Form.Servicios[1].Servicio" ? new(field.Key, "Residencia") : field).ToList();

        foreach (var fields in new[] { onlyOne, repeated })
        {
            var page = await PostAsync(admin, "/Administracion/HorarioComunicados", "/Administracion/HorarioComunicadosServicios", fields);
            Assert.Contains("El servicio de ese horario no es uno de los que ofrece el centro: vuelve a cargar la pantalla.", page);
            Assert.DoesNotContain("Otra persona ha cambiado", page);
        }

        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.comunicados_horario_centro_historial WHERE centro_id = @centerId", new { centerId }));
    }

    [Fact]
    public async Task Un_Centro_de_Dia_que_conserva_las_18_00_no_dice_que_sigue_con_el_horario_sugerido_y_nadie_se_las_cambia()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        // Como quedó un centro anterior al script 0128.
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.comunicados_horario_centro SET hora_publicacion = '18:00' WHERE centro_id = @centerId", new { centerId });
        }
        var admin = await LoginAsync($"b2-admin-{suffix}");

        var single = await GetAsync(admin, "/Administracion/HorarioComunicados");
        var singleSuggested = await GetAsync(admin, "/Administracion/HorarioComunicados?sugeridos=true");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var both = await GetAsync(admin, "/Administracion/HorarioComunicados");

        foreach (var page in new[] { single, both })
        {
            Assert.Contains("El horario sugerido", page);
            Assert.Contains("17:30 y 60 minutos", page);
            Assert.Contains("value=\"18:00\"", page);
            Assert.Contains("Nadie ha cambiado el horario de este centro.", page);
            Assert.DoesNotContain("sigue con el horario sugerido", page);
        }
        Assert.Contains("value=\"17:30\"", singleSuggested);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.comunicados_horario_centro WHERE centro_id = @centerId AND servicio_codigo = 'CENTRO_DE_DIA' AND hora_publicacion = '18:00'", new { centerId }));
    }

    [Fact]
    public async Task Con_la_lectura_del_horario_por_servicio_fallando_la_pantalla_lo_dice_y_no_ofrece_guardar()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var subject = $"b2-admin-{suffix}";
        var admin = await LoginAsync(subject);
        var client = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped<IFamilyCommunicationScheduleRepository>(provider =>
        {
            var proxy = DispatchProxy.Create<IFamilyCommunicationScheduleRepository, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = new SqlFamilyCommunicationScheduleRepository(provider.GetRequiredService<SqlConnectionFactory>());
            settings.Method = nameof(IFamilyCommunicationScheduleRepository.ReadByServiceAsync);
            return proxy;
        }))).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(client, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);

        var readable = await GetAsync(admin, "/Administracion/HorarioComunicados");
        var unread = await GetAsync(client, "/Administracion/HorarioComunicados");

        Assert.Contains("data-horario-por-servicio", readable);
        Assert.Contains("data-horario-no-disponible", unread);
        Assert.DoesNotContain("data-horario-por-servicio", unread);
        Assert.DoesNotContain("Guardar", unread);
        Assert.DoesNotContain("Este centro sigue con el horario sugerido", unread);
    }

    [Fact]
    public async Task Si_tras_un_guardado_rechazado_no_se_puede_releer_el_horario_por_servicio_se_dice_y_no_se_ofrece_guardar()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var subject = $"b2-admin-{suffix}";
        var client = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped<IFamilyCommunicationScheduleRepository>(provider =>
        {
            var proxy = DispatchProxy.Create<IFamilyCommunicationScheduleRepository, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = new SqlFamilyCommunicationScheduleRepository(provider.GetRequiredService<SqlConnectionFactory>());
            settings.Method = nameof(IFamilyCommunicationScheduleRepository.ReadByServiceAsync);
            return proxy;
        }))).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(client, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);

        // Un margen fuera de rango se rechaza; al volver a mostrar la pantalla la lectura falla: no se finge un formulario ni un horario.
        var page = await PostAsync(client, "/Administracion/Estructura", "/Administracion/HorarioComunicadosServicios", ScheduleFields(0, "20:00", "5000"));

        Assert.DoesNotContain("REDIRECT:", page);
        Assert.Contains("data-horario-no-disponible", page);
        Assert.DoesNotContain("data-horario-por-servicio", page);
    }

    [Fact]
    public async Task El_filtro_Ubicacion_pendiente_solo_se_ofrece_si_el_ambito_tiene_una_unidad_de_Residencia()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid scopeId, residenceUnit;
        using (var connection = await Db.OpenAsync())
        {
            scopeId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
        }

        // El centro ofrece los dos servicios, pero el ámbito solo tiene la unidad de Centro de Día: «Ubicación pendiente» nunca cuenta para él.
        Assert.DoesNotContain("<option value=\"UbicacionPendiente\"", await GetAsync(admin, "/Administracion/Residentes"));

        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a WHERE a.id = @scopeId
                """, new { scopeId, residenceUnit });
        }

        Assert.Contains("<option value=\"UbicacionPendiente\"", await GetAsync(admin, "/Administracion/Residentes"));
    }

    [Fact]
    public async Task La_lista_de_residentes_de_Administracion_ofrece_el_filtro_Servicio_solo_con_dos_servicios_y_filtra_en_el_servidor()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        Guid scopeId, dayUnit;
        using (var connection = await Db.OpenAsync())
        {
            scopeId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId });
        }

        Task<string> CreateResidentAsync(Guid unit, string name) => PostAsync(admin, "/Residents/Create", "/Residents/Create",
        [
            new("OperacionId", Guid.NewGuid().ToString()), new("AmbitoPerfilId", scopeId.ToString()), new("CentroId", centerId.ToString()), new("UnidadId", unit.ToString()),
            new("NombreVisible", name), new("FechaNacimiento", "1938-02-20"), new("SexoDocumentadoCodigo", "Hombre"),
            new("Familiares[0].NombreVisible", "Hija ficticia"), new("Familiares[0].Relacion", "Hija"), new("Familiares[0].Telefono", "600123456"),
            new("Familiares[0].ContactoPrioritario", "true"),
        ]);
        var dayCreated = await CreateResidentAsync(dayUnit, "Asistente Dia Ficticio");
        Assert.Contains("Id del residente", dayCreated);
        var dayResident = Regex.Match(dayCreated, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;

        // Con un solo servicio no hay filtro ni etiqueta en las filas.
        var single = await GetAsync(admin, "/Administracion/Residentes");
        Assert.DoesNotContain("id=\"filtro-servicio\"", single);
        Assert.DoesNotMatch(new Regex("Sala 1[^<]*<span class=\"badge"), single);

        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid residenceUnit;
        using (var connection = await Db.OpenAsync())
        {
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a WHERE a.id = @scopeId
                """, new { scopeId, residenceUnit });
        }

        var residenceCreated = await CreateResidentAsync(residenceUnit, "Residente Planta Ficticio");
        Assert.Contains("Id del residente", residenceCreated);
        var residenceResident = Regex.Match(residenceCreated, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;

        // Con los dos servicios: el filtro empieza en «Todos», cada fila dice su servicio y se filtra en el servidor.
        var all = await GetAsync(admin, "/Administracion/Residentes");
        Assert.Contains("id=\"filtro-servicio\"", all);
        Assert.Matches(new Regex("id=\"filtro-servicio\".*?<option value=\"\">Todos</option>", RegexOptions.Singleline), all);
        Assert.DoesNotMatch(new Regex("id=\"filtro-servicio\"(?:(?!</select>).)*selected", RegexOptions.Singleline), all);
        Assert.Contains("Asistente Dia Ficticio", all);
        Assert.Contains("Residente Planta Ficticio", all);
        Assert.Matches(new Regex("Sala 1[^<]*<span class=\"badge[^>]*data-tipo-servicio=\"CENTRO_DE_DIA\""), all);
        Assert.Matches(new Regex(@"Planta Alta [(]ficticia[)][^<]*<span class=""badge[^>]*data-tipo-servicio=""RESIDENCIA"""), all);

        var onlyResidence = await GetAsync(admin, "/Administracion/Residentes?servicio=Residencia");
        Assert.Contains("Residente Planta Ficticio", onlyResidence);
        Assert.DoesNotContain("Asistente Dia Ficticio", onlyResidence);
        var onlyDay = await GetAsync(admin, "/Administracion/Residentes?servicio=CentroDeDia");
        Assert.Contains("Asistente Dia Ficticio", onlyDay);
        Assert.DoesNotContain("Residente Planta Ficticio", onlyDay);

        // El formulario de traslado avisa, sin bloquear, solo de lo que cambia al pasar al otro servicio (ADR 0020, punto 9).
        var fromResidence = await GetAsync(admin, $"/Administracion/Trasladar?residenteId={residenceResident}");
        Assert.Contains("data-aviso-destino=\"CENTRO_DE_DIA\"", fromResidence);
        Assert.Contains("La unidad de destino es de Centro de Día.", fromResidence);
        Assert.DoesNotContain("La unidad de destino es de Residencia.", fromResidence);
        Assert.DoesNotContain("disabled", Regex.Match(fromResidence, "<button type=\"submit\"[^>]*>Trasladar</button>").Value);
        var fromDay = await GetAsync(admin, $"/Administracion/Trasladar?residenteId={dayResident}");
        Assert.Contains("data-aviso-destino=\"RESIDENCIA\"", fromDay);
        Assert.Contains("La unidad de destino es de Residencia.", fromDay);
        Assert.DoesNotContain("La unidad de destino es de Centro de Día.", fromDay);
        Assert.Contains("/js/traslado.js", fromDay);

        // Las direcciones de cada persona no llevan el servicio ni el filtro.
        // Con el filtro puesto, ni los enlaces a cada persona ni los de volver a la lista (migas de la ficha y del traslado) llevan el servicio.
        Assert.DoesNotMatch("href=\"[^\"]*servicio=", onlyResidence);
        Assert.Contains($"/Administracion/Residente?residenteId={residenceResident}", onlyResidence);
        foreach (var page in new[] { $"/Administracion/Residente?residenteId={residenceResident}", $"/Administracion/Trasladar?residenteId={residenceResident}" })
        {
            var detail = await GetAsync(admin, page);
            Assert.DoesNotMatch("href=\"[^\"]*servicio=", detail);
        }

        // Un valor que no es un servicio no filtra.
        Assert.Contains("Asistente Dia Ficticio", await GetAsync(admin, "/Administracion/Residentes?servicio=XYZ"));
    }

    [Fact]
    public async Task El_filtro_Servicio_sale_segun_las_unidades_del_ambito_y_no_segun_las_personas_de_la_lista()
    {
        // ADR 0020, punto 21 (Orlando, 2026-12-09): «si el ámbito tiene más de un servicio», haya o no personas en los dos.
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var admin = await LoginAsync($"b2-admin-{suffix}");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid scopeId, residenceUnit;
        using (var connection = await Db.OpenAsync())
        {
            scopeId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
        }

        // El centro ya ofrece los dos servicios, pero el ámbito de esta Administración solo tiene la unidad de Centro de Día: sin filtro.
        Assert.DoesNotContain("id=\"filtro-servicio\"", await GetAsync(admin, "/Administracion/Residentes"));

        // Con la unidad de Residencia en su ámbito sale el filtro, aunque no haya ninguna persona en ella.
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a WHERE a.id = @scopeId
                """, new { scopeId, residenceUnit });
        }

        var withBoth = await GetAsync(admin, "/Administracion/Residentes");
        Assert.Contains("id=\"filtro-servicio\"", withBoth);
        Assert.Contains("<option value=\"Residencia\"", withBoth);
        Assert.Contains("<option value=\"CentroDeDia\"", withBoth);
    }

    [Fact]
    public async Task Un_centro_con_los_dos_servicios_lleva_una_sola_etiqueta_con_los_dos_nombres_en_el_mismo_orden()
    {
        var platform = await LoginPlatformAsync();
        // El servicio de alta es Centro de Día y se añade Residencia después: la etiqueta no sigue el orden de alta, sino el de siempre.
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var single = await GetAsync(platform, "/Plataforma");
        Assert.Contains("data-tipo-servicio=\"CENTRO_DE_DIA\"", single);
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));

        var list = await GetAsync(platform, "/Plataforma");
        Assert.Contains("data-tipo-servicio=\"RESIDENCIA,CENTRO_DE_DIA\"", list);
        Assert.Contains(">Residencia y Centro de Día</span>", list);

        var admin = await LoginAsync($"b2-admin-{suffix}");
        var home = await GetAsync(admin, "/Administracion/Estructura");
        Assert.Contains("data-tipo-servicio=\"RESIDENCIA,CENTRO_DE_DIA\"", home);
        Assert.Contains(">Residencia y Centro de Día</span>", home);
        Assert.DoesNotContain(">Centro de Día</span>", home);
        Assert.DoesNotContain(">Residencia</span>", home);
    }

    [Fact]
    public async Task En_un_centro_con_los_dos_servicios_las_habitaciones_y_plazas_solo_se_ofrecen_y_se_crean_en_unidades_de_residencia()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid dayUnit, residenceUnit;
        using (var connection = await Db.OpenAsync())
        {
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { centerId });
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a
                 WHERE a.centro_id = @centerId AND a.perfil_codigo = 'ADMINISTRACION'
                   AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad ya WHERE ya.ambito_perfil_id = a.id AND ya.unidad_id = @residenceUnit)
                """, new { centerId, residenceUnit });
        }

        var admin = await LoginAsync($"b2-admin-{suffix}");
        var structure = await GetAsync(admin, "/Administracion/Estructura");
        // Solo la unidad de residencia ofrece «Habitaciones y plazas».
        Assert.NotEmpty(Regex.Matches(structure, "Habitaciones y plazas</a>"));
        Assert.Equal(Regex.Matches(structure, "Habitaciones y plazas</a>").Count, Regex.Matches(structure, Regex.Escape($"Habitaciones?unidadId={residenceUnit}")).Count);
        Assert.Contains($"/Administracion/Habitaciones?unidadId={residenceUnit}", structure);
        Assert.DoesNotContain($"/Administracion/Habitaciones?unidadId={dayUnit}", structure);
        Assert.Contains("de cada unidad de residencia", structure);

        // La dirección escrita a mano de la unidad de día no abre nada, y un envío no crea ni nombra nada.
        var blockedPage = await admin.GetAsync($"/Administracion/Habitaciones?unidadId={dayUnit}");
        Assert.Equal(HttpStatusCode.Redirect, blockedPage.StatusCode);
        Assert.Equal("/Administracion/Estructura", blockedPage.Headers.Location!.OriginalString);
        var blocked = await PostAsync(admin, "/Administracion/Estructura", "/Administracion/NuevaHabitacion",
            [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", dayUnit.ToString()), new("Form.Nombre", "Habitación en un Centro de Día")]);
        Assert.Contains("Esa unidad es de Centro de Día, que no tiene habitaciones ni plazas.", blocked);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = @centerId", new { centerId }));

        // En la unidad de residencia sí.
        var created = await PostAsync(admin, "/Administracion/Estructura", "/Administracion/NuevaHabitacion",
            [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", residenceUnit.ToString()), new("Form.Nombre", "Habitación 1 (ficticia)")]);
        Assert.Contains("Habitación creada.", created);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = @centerId AND unidad_id = @residenceUnit", new { centerId, residenceUnit }));

        // Si no se puede leer de qué servicio es la unidad, no se abre ni se guarda nada.
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<ICenterStructureDirectory>(services, nameof(ICenterStructureDirectory.ListUnitsAsync))))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, $"b2-admin-{suffix}")).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);
        var unreadPage = await failing.GetAsync($"/Administracion/Habitaciones?unidadId={residenceUnit}");
        Assert.Equal(HttpStatusCode.Redirect, unreadPage.StatusCode);
        Assert.Equal("/Administracion/Estructura", unreadPage.Headers.Location!.OriginalString);
        Assert.Contains("No se ha podido comprobar de qué servicio es la unidad", WebUtility.HtmlDecode(await failing.GetStringAsync("/Administracion/Estructura")));

        // Un envío con la lectura fallando tampoco escribe nada, ni siquiera en la unidad de residencia.
        var unreadPost = await PostAsync(failing, "/Administracion/Estructura", "/Administracion/NuevaHabitacion",
            [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", residenceUnit.ToString()), new("Form.Nombre", "Habitación con lectura fallando")]);
        Assert.Contains("No se ha podido comprobar de qué servicio es la unidad", unreadPost);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = @centerId AND nombre_visible = N'Habitación con lectura fallando'", new { centerId }));
    }

    [Fact]
    public async Task Un_envio_preparado_a_mano_con_una_cama_de_una_unidad_de_dia_no_se_guarda_y_la_pantalla_dice_por_que()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid scopeId, dayUnit, residenceUnit;
        var placeId = Guid.NewGuid();
        using (var connection = await Db.OpenAsync())
        {
            scopeId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { centerId });
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
            // La Administración tiene las dos unidades y en la de día queda una cama antigua.
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a WHERE a.id = @scopeId;
                DECLARE @room UNIQUEIDENTIFIER = NEWID(), @account UNIQUEIDENTIFIER = (SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @scopeId);
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@room, @centerId, @dayUnit, N'Habitación antigua', 'ACTIVE', SYSUTCDATETIME(), @account);
                INSERT INTO dbo.plazas (id, centro_id, unidad_id, habitacion_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@placeId, @centerId, @dayUnit, @room, N'Cama antigua', 'ACTIVE', SYSUTCDATETIME(), @account)
                """, new { scopeId, centerId, dayUnit, residenceUnit, placeId });
        }

        var admin = await LoginAsync($"b2-admin-{suffix}");
        var bed = $"p:{placeId}";
        Task<string> CreateResidentAsync(Guid unit, string name, string location) => PostAsync(admin, "/Residents/Create", "/Residents/Create",
        [
            new("OperacionId", Guid.NewGuid().ToString()), new("AmbitoPerfilId", scopeId.ToString()), new("CentroId", centerId.ToString()), new("UnidadId", unit.ToString()),
            new("NombreVisible", name), new("FechaNacimiento", "1938-02-20"), new("SexoDocumentadoCodigo", "Hombre"), new("Ubicacion", location),
            new("Familiares[0].NombreVisible", "Hija ficticia"), new("Familiares[0].Relacion", "Hija"), new("Familiares[0].Telefono", "600123456"),
            new("Familiares[0].ContactoPrioritario", "true"),
        ]);

        var admission = await CreateResidentAsync(dayUnit, "Alta Con Cama Ficticia", bed);
        var resident = Regex.Match(await CreateResidentAsync(residenceUnit, "Residente Que Vuelve Ficticio", ""), "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var transfer = await PostAsync(admin, $"/Administracion/Trasladar?residenteId={resident}", "/Administracion/Trasladar",
        [
            new("Form.ResidenteId", resident), new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadOrigenId", residenceUnit.ToString()),
            new("Form.UnidadDestinoId", dayUnit.ToString()), new("Form.Ubicacion", bed),
        ]);
        await PostAsync(admin, $"/Administracion/DarDeBaja?residenteId={resident}", "/Administracion/DarDeBaja",
            [new("Form.ResidenteId", resident), new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.Motivo", "AltaVoluntaria")]);
        var reactivation = await PostAsync(admin, $"/Administracion/Reactivar?residenteId={resident}", "/Administracion/Reactivar",
            [new("Form.ResidenteId", resident), new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", dayUnit.ToString()), new("Form.Ubicacion", bed)]);

        foreach (var page in new[] { admission, transfer, reactivation })
        {
            Assert.Contains("Esa unidad es de Centro de Día, que no tiene habitaciones ni plazas.", page);
        }

        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente WHERE centro_id = @centerId AND unidad_id = @dayUnit", new { centerId, dayUnit }));
    }

    [Fact]
    public async Task Quien_no_es_Plataforma_no_llega_a_las_acciones_de_servicios_y_unidades()
    {
        var anonymous = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        foreach (var path in new[] { "/Plataforma/AnadirServicio", "/Plataforma/QuitarServicio", "/Plataforma/CrearUnidad", "/Plataforma/CorregirTipoUnidad" })
        {
            var response = await anonymous.PostAsync(path, new FormUrlEncodedContent([new("CentroId", Guid.NewGuid().ToString())]));
            Assert.NotEqual(HttpStatusCode.OK, response.StatusCode);
        }

        Assert.NotEqual(HttpStatusCode.OK, (await anonymous.GetAsync($"/Plataforma/CorregirTipoUnidad?centroId={Guid.NewGuid()}&unidadId={Guid.NewGuid()}")).StatusCode);
    }

    /// <summary>Los servicios, las unidades y lo auditado de ellos en un centro: si cambia algo, cambia el texto.</summary>
    private static async Task<string> StructureAsync(Guid centerId)
    {
        using var connection = await Db.OpenAsync();
        return await connection.ExecuteScalarAsync<string>("""
            SELECT CONCAT(
                (SELECT STRING_AGG(servicio_codigo, ',') WITHIN GROUP (ORDER BY servicio_codigo) FROM dbo.servicios_centro WHERE centro_id = @centerId), '|',
                (SELECT STRING_AGG(CONCAT(id, ':', tipo_de_servicio, ':', estado), ',') WITHIN GROUP (ORDER BY id) FROM dbo.unidades WHERE centro_id = @centerId), '|',
                (SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @centerId
                   AND accion_codigo IN (N'CENTER_SERVICE_ADD', N'CENTER_SERVICE_REMOVE', N'UNIT_CREATE', N'UNIT_SERVICE_TYPE_CHANGE')))
            """, new { centerId }) ?? "";
    }

    [Fact]
    public async Task Con_sesion_de_Administracion_y_un_formulario_valido_no_se_cambian_servicios_ni_unidades_de_este_centro_ni_de_otro()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        var (_, otherSuffix) = await CreateCenterAsync(platform, "CentroDeDia");
        HttpClient[] administrations = [await LoginAsync($"b2-admin-{suffix}"), await LoginAsync($"b2-admin-{otherSuffix}")];

        // El mismo envío, primero como Administración (del propio centro y de otro) y después como Plataforma: así consta que el formulario era válido y lo que lo para es el permiso.
        async Task RejectedThenDoneByPlatformAsync(string path, List<KeyValuePair<string, string>> fields)
        {
            var before = await StructureAsync(centerId);
            foreach (var admin in administrations)
            {
                var token = ExtractValue(await admin.GetStringAsync("/Administracion/Estructura"), Token);
                var response = await admin.PostAsync(path, new FormUrlEncodedContent([new(Token, token), .. fields]));

                // Ha pasado la antifalsificación (si no, sería 400) y llega a la acción, que no la hace.
                Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
                Assert.StartsWith("/Plataforma/Centro", response.Headers.Location!.OriginalString);
                Assert.Equal(before, await StructureAsync(centerId));
            }

            await PostAsync(platform, CenterUrl(centerId), path, fields);
            Assert.NotEqual(before, await StructureAsync(centerId));
        }

        await RejectedThenDoneByPlatformAsync("/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await RejectedThenDoneByPlatformAsync("/Plataforma/QuitarServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        var unitId = Guid.NewGuid();
        await RejectedThenDoneByPlatformAsync("/Plataforma/CrearUnidad", UnitFields(centerId, unitId, "Unidad Protegida (ficticia)", "Residencia"));

        var page = $"/Plataforma/CorregirTipoUnidad?centroId={centerId}&unidadId={unitId}";
        foreach (var admin in administrations)
        {
            var response = await admin.GetAsync(page);
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
            Assert.DoesNotContain("Unidad Protegida", await response.Content.ReadAsStringAsync());
        }

        await RejectedThenDoneByPlatformAsync("/Plataforma/CorregirTipoUnidad",
            [new("CentroId", centerId.ToString()), new("UnidadId", unitId.ToString()), new("TipoDeServicio", "CentroDeDia"), new("Confirmo", "true")]);
    }

    [Fact]
    public async Task Plataforma_no_corrige_ni_reutiliza_en_un_centro_la_unidad_de_otro()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        var (otherId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(otherId), "/Plataforma/AnadirServicio", ServiceFields(otherId, "Residencia"));
        var otherUnit = Guid.NewGuid();
        await PostAsync(platform, CenterUrl(otherId), "/Plataforma/CrearUnidad", UnitFields(otherId, otherUnit, "Unidad Del Otro (ficticia)", "Residencia"));
        var own = await StructureAsync(centerId);
        var other = await StructureAsync(otherId);

        var corrected = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CorregirTipoUnidad",
            [new("CentroId", centerId.ToString()), new("UnidadId", otherUnit.ToString()), new("TipoDeServicio", "CentroDeDia"), new("Confirmo", "true")]);
        var reused = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, otherUnit, "Unidad Del Otro (ficticia)", "Residencia"));

        Assert.Contains("La unidad no existe en este centro", corrected);
        Assert.DoesNotContain("Unidad creada (referencia", reused);
        Assert.Equal(own, await StructureAsync(centerId));
        Assert.Equal(other, await StructureAsync(otherId));
    }
}
