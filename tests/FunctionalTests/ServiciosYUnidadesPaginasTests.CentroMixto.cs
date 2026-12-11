using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using ResidApp.Application.Ports;
using ResidApp.Shared;
using ResidApp.Web.Controllers;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>El centro con los dos servicios por dentro (ADR 0020): filtro y aviso de traslado en Enfermería y Medicina, ámbitos sin una de las unidades y las acciones de habitaciones y plazas.</summary>
public partial class ServiciosYUnidadesPaginasTests
{
    private const string DayName = "Asistente Dia Ficticio";
    private const string PlantName = "Residente Planta Ficticio";

    private sealed record Mixed(Guid CenterId, string Suffix, HttpClient Admin, Guid DayUnit, Guid ResidenceUnit, string DayResident, string ResidenceResident);

    /// <summary>Un Centro de Día al que Plataforma añade la Residencia y una unidad, con la Administración en las dos y una persona en cada una.</summary>
    private async Task<Mixed> CreateMixedCenterAsync()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, Guid.NewGuid(), "Planta Alta (ficticia)", "Residencia"));
        Guid scopeId, dayUnit, residenceUnit;
        using (var connection = await Db.OpenAsync())
        {
            scopeId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { centerId });
            residenceUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'RESIDENCIA'", new { centerId });
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @residenceUnit, SYSUTCDATETIME(), a.cuenta_id FROM dbo.ambitos_perfil a WHERE a.id = @scopeId
                """, new { scopeId, residenceUnit });
        }

        var admin = await LoginAsync($"b2-admin-{suffix}");
        async Task<string> CreateResidentAsync(Guid unit, string name)
        {
            var created = await PostAsync(admin, "/Residents/Create", "/Residents/Create",
            [
                new("OperacionId", Guid.NewGuid().ToString()), new("AmbitoPerfilId", scopeId.ToString()), new("CentroId", centerId.ToString()), new("UnidadId", unit.ToString()),
                new("NombreVisible", name), new("FechaNacimiento", "1938-02-20"), new("SexoDocumentadoCodigo", "Hombre"),
                new("Familiares[0].NombreVisible", "Hija ficticia"), new("Familiares[0].Relacion", "Hija"), new("Familiares[0].Telefono", "600123456"),
                new("Familiares[0].ContactoPrioritario", "true"),
            ]);
            return Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        }

        var dayResident = await CreateResidentAsync(dayUnit, DayName);
        var residenceResident = await CreateResidentAsync(residenceUnit, PlantName);
        Assert.NotEmpty(dayResident);
        Assert.NotEmpty(residenceResident);
        return new(centerId, suffix, admin, dayUnit, residenceUnit, dayResident, residenceResident);
    }

    /// <summary>Una cuenta del centro con ese perfil, esas unidades y esos permisos, ya con la sesión iniciada.</summary>
    private async Task<HttpClient> LoginStaffAsync(Guid centerId, string profile, Guid[] units, params string[] permissions) =>
        await LoginAsync(await CreateStaffAsync(centerId, profile, units, permissions));

    /// <summary>La misma cuenta sin la sesión iniciada: devuelve su identificador de entrada.</summary>
    private static async Task<string> CreateStaffAsync(Guid centerId, string profile, Guid[] units, params string[] permissions)
    {
        var accountId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var subject = $"b3-{Guid.NewGuid():N}"[..28];
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Profesional B3 (ficticio)', 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@scopeId, @accountId, @centerId, @profile, 'ACTIVE', SYSUTCDATETIME(), @accountId)
                """, new { accountId, subject, scopeId, centerId, profile });
            foreach (var unit in units)
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                    VALUES (NEWID(), @scopeId, @centerId, @unit, SYSUTCDATETIME(), @accountId)
                    """, new { scopeId, centerId, unit, accountId });
            }

            foreach (var permission in permissions)
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                    VALUES (NEWID(), @scopeId, @centerId, @permission, SYSUTCDATETIME(), @accountId)
                    """, new { scopeId, centerId, permission, accountId });
            }
        }

        return subject;
    }

    [Fact]
    public async Task Una_unidad_creada_por_Plataforma_no_la_ve_ninguna_Administracion_hasta_que_la_principal_se_la_anade()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        const string unitName = "Planta Nueva (ficticia)";
        var unitId = Guid.NewGuid();
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CrearUnidad", UnitFields(centerId, unitId, unitName, "Residencia"));
        Guid principalScope, dayUnit;
        using (var connection = await Db.OpenAsync())
        {
            principalScope = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION'", new { centerId });
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId AND tipo_de_servicio = N'CENTRO_DE_DIA'", new { centerId });
        }

        var principal = await LoginAsync($"b2-admin-{suffix}");
        var another = await LoginStaffAsync(centerId, "ADMINISTRACION", [dayUnit]);
        Task<int> GrantedAsync() => CountAsync("SELECT COUNT(*) FROM dbo.ambitos_perfil_unidad WHERE unidad_id = @unitId", new { unitId });
        Task<int> ResidentsInUnitAsync() => CountAsync("SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente WHERE unidad_id = @unitId", new { unitId });
        List<KeyValuePair<string, string>> Admission() =>
        [
            new("OperacionId", Guid.NewGuid().ToString()), new("AmbitoPerfilId", principalScope.ToString()), new("CentroId", centerId.ToString()), new("UnidadId", unitId.ToString()),
            new("NombreVisible", PlantName), new("FechaNacimiento", "1938-02-20"), new("SexoDocumentadoCodigo", "Hombre"),
            new("Familiares[0].NombreVisible", "Hija ficticia"), new("Familiares[0].Relacion", "Hija"), new("Familiares[0].Telefono", "600123456"),
            new("Familiares[0].ContactoPrioritario", "true"),
        ];

        // Recién creada: nadie la tiene, no sale en el alta de ninguna de las dos y un envío preparado a mano no la usa.
        Assert.Equal(0, await GrantedAsync());
        foreach (var admin in new[] { principal, another })
        {
            var form = await GetAsync(admin, "/Residents/Create");
            Assert.DoesNotContain(unitId.ToString(), form);
            Assert.DoesNotContain(unitName, form);
        }

        Assert.DoesNotContain("Id del residente:", await PostAsync(principal, "/Residents/Create", "/Residents/Create", Admission()));
        Assert.Equal(0, await ResidentsInUnitAsync());

        // La otra Administración no puede añadírsela.
        var refused = await PostAsync(another, "/Administracion/Estructura", "/Administracion/AnadirUnidadAlAmbito", [new("unidadId", unitId.ToString())]);
        Assert.Contains("Solo la Administración principal del centro puede añadirse unidades.", refused);
        Assert.Equal(0, await GrantedAsync());

        // La principal la ve como fuera de su ámbito y se la añade.
        var scope = await GetAsync(principal, "/Administracion/AmbitoCentro");
        Assert.Contains(unitName, scope);
        Assert.Contains("Fuera de tu ámbito", scope);
        var added = await PostAsync(principal, "/Administracion/AmbitoCentro", "/Administracion/AnadirUnidadAlAmbito", [new("unidadId", unitId.ToString())]);
        Assert.Contains("Unidad añadida a tu ámbito.", added);
        Assert.Equal(1, await GrantedAsync());

        // Desde entonces, solo ella: la ve en el alta y puede dar de alta en ella.
        Assert.Contains(unitId.ToString(), await GetAsync(principal, "/Residents/Create"));
        Assert.DoesNotContain(unitId.ToString(), await GetAsync(another, "/Residents/Create"));
        Assert.Contains("Id del residente:", await PostAsync(principal, "/Residents/Create", "/Residents/Create", Admission()));
        Assert.Equal(1, await ResidentsInUnitAsync());
    }

    [Fact]
    public async Task El_selector_de_ambito_y_la_hoja_de_invitacion_de_un_centro_con_dos_servicios_llevan_los_dos_nombres()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, suffix) = await CreateCenterAsync(platform, "CentroDeDia");
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        Guid dayUnit;
        using (var connection = await Db.OpenAsync())
        {
            dayUnit = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.unidades WHERE centro_id = @centerId", new { centerId });
        }

        const string label = ">Residencia y Centro de Día</span>";
        var admin = await LoginAsync($"b2-admin-{suffix}");
        var single = await GetAsync(admin, "/ProfileScope/Select?cambiar=true");
        Assert.Matches(new Regex("Solo tienes un ámbito activo:(?:(?!</div>).)*?" + label, RegexOptions.Singleline), single);

        // Con dos ámbitos, cada opción de la lista.
        var subject = await CreateStaffAsync(centerId, "ENFERMERIA", [dayUnit]);
        using (var connection = await Db.OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, @centerId, N'MEDICINA', 'ACTIVE', SYSUTCDATETIME(), id FROM dbo.cuentas WHERE sujeto_externo = @subject
                """, new { centerId, subject });
        }

        // La hoja de invitación, antes de que esa cuenta entre.
        var sheet = await PostAsync(admin, "/Administracion/Estructura", "/Administracion/Invitacion", [new("usuario", subject), new("volver", "/Administracion/Usuarios")]);
        Assert.Matches(new Regex("<dd class=\"col-sm-8\">(?:(?!</dd>).)*?" + label, RegexOptions.Singleline), sheet);

        var staff = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(staff, subject)).StatusCode);
        var selector = await GetAsync(staff, "/ProfileScope/Select");
        Assert.Equal(2, Regex.Matches(selector, "data-tipo-servicio=\"RESIDENCIA,CENTRO_DE_DIA\"").Count);
    }

    [Fact]
    public async Task Corregir_el_tipo_del_centro_con_dos_servicios_no_se_ofrece_y_un_envio_antiguo_dice_por_que()
    {
        var platform = await LoginPlatformAsync();
        var (centerId, _) = await CreateCenterAsync(platform, "CentroDeDia");
        // La pantalla se abrió con un solo servicio, que sí ofrece la corrección.
        Assert.Contains("data-formulario-tipo-servicio", await GetAsync(platform, CenterUrl(centerId)));
        await PostAsync(platform, CenterUrl(centerId), "/Plataforma/AnadirServicio", ServiceFields(centerId, "Residencia"));
        Assert.DoesNotContain("data-formulario-tipo-servicio", await GetAsync(platform, CenterUrl(centerId)));
        var before = await StructureAsync(centerId);

        var result = await PostAsync(platform, CenterUrl(centerId), "/Plataforma/CorregirTipoServicio",
            [new("CentroId", centerId.ToString()), new("TipoDeServicio", "Residencia"), new("Confirmo", "true")]);

        Assert.Contains("ofrece más de un servicio: con varios, el tipo se corrige unidad a unidad.", result);
        Assert.Equal(before, await StructureAsync(centerId));
    }

    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria")]
    [InlineData("MEDICINA", "/Medicina")]
    public async Task El_filtro_Servicio_en_las_listas_de_Enfermeria_y_Medicina_filtra_en_el_servidor_y_no_pasa_a_las_direcciones_de_cada_persona(string profile, string area)
    {
        var center = await CreateMixedCenterAsync();
        var staff = await LoginStaffAsync(center.CenterId, profile, [center.DayUnit, center.ResidenceUnit]);

        var all = await GetAsync(staff, $"{area}/Residentes");
        Assert.Contains("id=\"filtro-servicio\"", all);
        Assert.Matches(new Regex("id=\"filtro-servicio\".*?<option value=\"\">Todos</option>", RegexOptions.Singleline), all);
        Assert.Contains(DayName, all);
        Assert.Contains(PlantName, all);
        Assert.Contains("data-tipo-servicio=\"CENTRO_DE_DIA\"", all);
        Assert.Contains("data-tipo-servicio=\"RESIDENCIA\"", all);

        var onlyResidence = await GetAsync(staff, $"{area}/Residentes?servicio=Residencia");
        Assert.Contains(PlantName, onlyResidence);
        Assert.DoesNotContain(DayName, onlyResidence);
        var onlyDay = await GetAsync(staff, $"{area}/Residentes?servicio=CentroDeDia");
        Assert.Contains(DayName, onlyDay);
        Assert.DoesNotContain(PlantName, onlyDay);

        Assert.Contains($"{area}/Residente?residenteId={center.ResidenceResident}", onlyResidence);
        Assert.DoesNotMatch("href=\"[^\"]*servicio=", onlyResidence);
        Assert.DoesNotMatch("href=\"[^\"]*servicio=", await GetAsync(staff, $"{area}/Residente?residenteId={center.ResidenceResident}"));
    }

    [Fact]
    public async Task La_tarjeta_del_Panel_no_nombra_la_ocupacion_en_un_centro_que_ofrece_Centro_de_Dia()
    {
        // Orlando, 2026-12-10: el Inicio no sabe qué unidades tiene el ámbito, y a quien solo tiene las de día el Panel no se la enseña.
        var center = await CreateMixedCenterAsync();

        var home = await GetAsync(center.Admin, "/");

        Assert.Contains("Cifras y gráficos de altas y bajas", home);
        Assert.DoesNotContain("Cifras y gráficos de ocupación", home);
    }

    [Theory]
    [InlineData("ADMINISTRACION", "/Administracion")]
    [InlineData("ENFERMERIA", "/Enfermeria")]
    [InlineData("MEDICINA", "/Medicina")]
    public async Task Un_ambito_sin_la_unidad_de_dia_no_ofrece_el_filtro_ni_ensena_a_sus_personas_aunque_se_fuerce_en_la_direccion(string profile, string area)
    {
        var center = await CreateMixedCenterAsync();
        var staff = await LoginStaffAsync(center.CenterId, profile, [center.ResidenceUnit]);

        var all = await GetAsync(staff, $"{area}/Residentes");
        Assert.Contains(PlantName, all);
        Assert.DoesNotContain(DayName, all);
        Assert.DoesNotContain("id=\"filtro-servicio\"", all);

        var forced = await GetAsync(staff, $"{area}/Residentes?servicio=CentroDeDia");
        Assert.DoesNotContain(DayName, forced);
        Assert.DoesNotContain(center.DayResident, forced);
        Assert.DoesNotContain("id=\"filtro-servicio\"", forced);
    }

    [Fact]
    public async Task El_traslado_de_Enfermeria_avisa_sin_bloquear_de_lo_que_cambia_al_pasar_al_otro_servicio()
    {
        var center = await CreateMixedCenterAsync();
        var nurse = await LoginStaffAsync(center.CenterId, "ENFERMERIA", [center.DayUnit, center.ResidenceUnit], "RESIDENT_TRANSFER");

        var fromResidence = await GetAsync(nurse, $"/Enfermeria/Trasladar?residenteId={center.ResidenceResident}");
        Assert.Contains("data-aviso-destino=\"CENTRO_DE_DIA\"", fromResidence);
        Assert.Contains("La unidad de destino es de Centro de Día.", fromResidence);
        Assert.DoesNotContain("La unidad de destino es de Residencia.", fromResidence);
        Assert.DoesNotContain("disabled", Regex.Match(fromResidence, "<button type=\"submit\"[^>]*>Trasladar</button>").Value);
        Assert.Contains("/js/traslado.js", fromResidence);

        var fromDay = await GetAsync(nurse, $"/Enfermeria/Trasladar?residenteId={center.DayResident}");
        Assert.Contains("data-aviso-destino=\"RESIDENCIA\"", fromDay);
        Assert.Contains("La unidad de destino es de Residencia.", fromDay);
        Assert.DoesNotContain("La unidad de destino es de Centro de Día.", fromDay);

        // Quien no tiene ninguna unidad del otro servicio no recibe el aviso.
        var onlyResidence = await LoginStaffAsync(center.CenterId, "ENFERMERIA", [center.ResidenceUnit], "RESIDENT_TRANSFER");
        var form = await GetAsync(onlyResidence, $"/Enfermeria/Trasladar?residenteId={center.ResidenceResident}");
        Assert.Contains("Unidad de destino", form);
        Assert.DoesNotContain("data-aviso-destino", form);
    }

    [Fact]
    public async Task El_aviso_de_pasar_al_Centro_de_Dia_depende_de_si_la_persona_ha_estado_un_dia_completo_fuera()
    {
        // Orlando, 2026-12-10: sin un día completo fuera, la etapa de día no se corta y lo anotado sigue valiendo (CJ, 1.3).
        var center = await CreateMixedCenterAsync();
        var neverInDay = await GetAsync(center.Admin, $"/Administracion/Trasladar?residenteId={center.ResidenceResident}");
        Assert.Contains("una pauta anterior no vuelve a valer", neverInDay);
        Assert.DoesNotContain("siguen valiendo la pauta", neverInDay);

        var moved = await PostAsync(center.Admin, $"/Administracion/Trasladar?residenteId={center.DayResident}", "/Administracion/Trasladar",
        [
            new("Form.ResidenteId", center.DayResident), new("Form.UnidadOrigenId", center.DayUnit.ToString()), new("Form.OperacionId", Guid.NewGuid().ToString()),
            new("Form.UnidadDestinoId", center.ResidenceUnit.ToString()), new("Form.Ubicacion", ""),
        ]);
        Assert.Contains("Residente trasladado.", moved);

        var leftToday = await GetAsync(center.Admin, $"/Administracion/Trasladar?residenteId={center.DayResident}");
        Assert.Contains("siguen valiendo la pauta y las ausencias programadas que tenía", leftToday);
        Assert.DoesNotContain("no vuelve a valer", leftToday);
    }

    [Theory]
    [InlineData("ADMINISTRACION", "/Administracion")]
    [InlineData("ENFERMERIA", "/Enfermeria")]
    public async Task Si_no_se_puede_comprobar_si_lo_anotado_sigue_valiendo_el_traslado_lo_dice_y_no_se_bloquea(string profile, string area)
    {
        var center = await CreateMixedCenterAsync();
        var subject = profile == "ADMINISTRACION"
            ? $"b2-admin-{center.Suffix}"
            : await CreateStaffAsync(center.CenterId, profile, [center.DayUnit, center.ResidenceUnit], "RESIDENT_TRANSFER");
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                ResidentsFlowTests.FailMethod<IResidentTransferRepository>(services, nameof(IResidentTransferRepository.KeepsDayRecordsAsync))))
            .CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Redirect, (await SesionTests.PostLoginAsync(failing, subject)).StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);

        var form = await GetAsync(failing, $"{area}/Trasladar?residenteId={center.ResidenceResident}");

        Assert.Contains("alert-warning\" data-aviso-destino=\"CENTRO_DE_DIA\"", form);
        Assert.Contains("No se ha podido comprobar si siguen valiendo su pauta y sus ausencias programadas anteriores. Vuelve a intentarlo.", form);
        Assert.DoesNotContain("no vuelve a valer", form);
        Assert.DoesNotContain("siguen valiendo la pauta", form);
        Assert.DoesNotContain("disabled", Regex.Match(form, "<button type=\"submit\"[^>]*>Trasladar</button>").Value);
    }

    [Fact]
    public async Task En_solo_consulta_no_se_ofrecen_pautas_ausencias_ni_seguimiento_y_ninguna_pantalla_dice_que_no_hay()
    {
        // Visto en Azure dev el 2026-12-10: solo cuentan a quien está ahora en una unidad de día, que tras la baja no es nadie, y afirmaban «no hay» sin haber mirado a nadie.
        var center = await CreateMixedCenterAsync();
        var resident = center.DayResident;
        async Task SendAsync(string getPage, string postPage, params KeyValuePair<string, string>[] fields)
        {
            var html = await center.Admin.GetStringAsync(getPage);
            var response = await center.Admin.PostAsync(postPage, new FormUrlEncodedContent([new(Token, ExtractValue(html, Token)), .. fields]));
            Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        }

        var today = CenterTime.TodayAt(DateTimeOffset.UtcNow);
        var settings = await center.Admin.GetStringAsync("/Asistencia/Ajustes");
        await SendAsync("/Asistencia/Ajustes", "/Asistencia/Ajustes", new("version", ExtractValue(settings, "version")), new("encender", "true"), new("informada", "true"), new("eipd", "true"));
        await SendAsync($"/Asistencia/Pauta?residenteId={resident}", "/Asistencia/Pauta", new("residenteId", resident), new("version", "0"), new("dias", "Monday"));
        await SendAsync("/Asistencia/Ausencias", "/Asistencia/RegistrarAusencia",
            new("residenteId", resident), new("desde", today.AddDays(1).ToString("yyyy-MM-dd")), new("hasta", today.AddDays(2).ToString("yyyy-MM-dd")), new("motivo", "Vacaciones"));

        Assert.Contains("Ver su pauta", await GetAsync(await LoginStaffAsync(center.CenterId, "MEDICINA", [center.DayUnit]), "/Asistencia"));
        await SendAsync($"/Administracion/Trasladar?residenteId={resident}", "/Administracion/Trasladar",
            new("Form.ResidenteId", resident), new("Form.UnidadOrigenId", center.DayUnit.ToString()), new("Form.OperacionId", Guid.NewGuid().ToString()),
            new("Form.UnidadDestinoId", center.ResidenceUnit.ToString()), new("Form.Ubicacion", ""));
        await SendAsync("/Administracion/Estructura", "/Administracion/EstadoUnidad", new("unidadId", center.DayUnit.ToString()), new("activa", "false"), new("confirmada", "true"));
        var platform = await LoginPlatformAsync();
        await PostAsync(platform, CenterUrl(center.CenterId), "/Plataforma/QuitarServicio", ServiceFields(center.CenterId, "CentroDeDia"));

        var index = await GetAsync(center.Admin, "/Asistencia");
        Assert.Contains(DayName, index);
        Assert.Contains("Aquí no se pueden consultar las pautas, la lista de ausencias programadas ni la de seguimiento", index);
        Assert.DoesNotContain("href=\"/Asistencia/Ausencias\"", index);
        Assert.DoesNotContain("href=\"/Asistencia/Seguimiento\"", index);
        Assert.DoesNotContain("Ver su pauta", index);

        // Con la dirección escrita a mano, la pantalla dice que ahí no se consulta, no que no haya nada.
        foreach (var url in new[] { "/Asistencia/Ausencias", "/Asistencia/Seguimiento", $"/Asistencia/Pauta?residenteId={resident}" })
        {
            var page = await GetAsync(center.Admin, url);
            Assert.Contains("En solo consulta no se pueden ver las pautas", page);
            Assert.DoesNotContain("No hay ausencias programadas", page);
            Assert.DoesNotContain("Todas las personas tienen pauta", page);
        }
    }

    [Fact]
    public async Task Ninguna_accion_de_habitaciones_y_plazas_abre_ni_cambia_nada_en_una_unidad_de_Centro_de_Dia()
    {
        var center = await CreateMixedCenterAsync();
        var roomId = Guid.NewGuid();
        var placeId = Guid.NewGuid();
        using (var connection = await Db.OpenAsync())
        {
            // Una habitación y una plaza que solo pueden venir de antes del cierre del hueco: la aplicación ya no las crea.
            await connection.ExecuteAsync("""
                DECLARE @cuenta UNIQUEIDENTIFIER = (SELECT cuenta_id FROM dbo.ambitos_perfil WHERE centro_id = @centerId AND perfil_codigo = 'ADMINISTRACION');
                INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@roomId, @centerId, @dayUnit, N'Habitación antigua', 'ACTIVE', SYSUTCDATETIME(), @cuenta);
                INSERT INTO dbo.plazas (id, centro_id, unidad_id, habitacion_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
                VALUES (@placeId, @centerId, @dayUnit, @roomId, N'Plaza antigua', 'ACTIVE', SYSUTCDATETIME(), @cuenta)
                """, new { centerId = center.CenterId, dayUnit = center.DayUnit, roomId, placeId });
        }

        var unit = center.DayUnit.ToString();
        var room = roomId.ToString();
        var place = placeId.ToString();
        var requests = new (string Action, bool IsPost, string Url, KeyValuePair<string, string>[] Fields)[]
        {
            ("Habitaciones", false, $"/Administracion/Habitaciones?unidadId={unit}", []),
            ("NuevaHabitacion", true, "/Administracion/NuevaHabitacion", [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", unit), new("Form.Nombre", "Otra habitación")]),
            ("NuevaPlaza", true, "/Administracion/NuevaPlaza", [new("Form.OperacionId", Guid.NewGuid().ToString()), new("Form.UnidadId", unit), new("Form.HabitacionId", room), new("Form.Nombre", "Otra plaza")]),
            ("NombreHabitacion", false, $"/Administracion/NombreHabitacion?unidadId={unit}&habitacionId={room}", []),
            ("NombreHabitacion", true, "/Administracion/NombreHabitacion", [new("Form.Id", room), new("Form.UnidadId", unit), new("Form.Nombre", "Nombre cambiado")]),
            ("NombrePlaza", false, $"/Administracion/NombrePlaza?unidadId={unit}&plazaId={place}", []),
            ("NombrePlaza", true, "/Administracion/NombrePlaza", [new("Form.Id", place), new("Form.UnidadId", unit), new("Form.Nombre", "Nombre cambiado")]),
            ("EstadoHabitacion", true, "/Administracion/EstadoHabitacion", [new("unidadId", unit), new("habitacionId", room), new("activa", "false")]),
            ("EstadoPlaza", true, "/Administracion/EstadoPlaza", [new("unidadId", unit), new("plazaId", place), new("activa", "false")]),
        };

        // Una acción nueva solo de Residencia tiene que añadirse a esta lista.
        var marked = typeof(AdministracionController).GetMethods()
            .Where(method => method.GetCustomAttribute<SoloResidenciaAttribute>() is not null)
            .Select(method => (method.Name, method.GetCustomAttribute<HttpPostAttribute>() is not null));
        Assert.Equal(marked.Order(), requests.Select(request => (request.Action, request.IsPost)).Order());

        foreach (var (action, isPost, url, fields) in requests)
        {
            var response = isPost
                ? await center.Admin.PostAsync(url, new FormUrlEncodedContent(
                    [new(Token, ExtractValue(await center.Admin.GetStringAsync("/Administracion/Estructura"), Token)), .. fields]))
                : await center.Admin.GetAsync(url);

            Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{action} ({(isPost ? "POST" : "GET")}): {response.StatusCode}");
            Assert.Equal("/Administracion/Estructura", response.Headers.Location!.OriginalString);
            Assert.Contains("Esa unidad es de Centro de Día, que no tiene habitaciones ni plazas.", await GetAsync(center.Admin, "/Administracion/Estructura"));
        }

        using var check = await Db.OpenAsync();
        Assert.Equal("1|1|Habitación antigua|ACTIVE|Plaza antigua|ACTIVE", await check.ExecuteScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.habitaciones WHERE centro_id = r.centro_id), '|', (SELECT COUNT(*) FROM dbo.plazas WHERE centro_id = r.centro_id), '|',
                          r.nombre_visible, '|', r.estado COLLATE DATABASE_DEFAULT, '|', p.nombre_visible, '|', p.estado COLLATE DATABASE_DEFAULT)
              FROM dbo.habitaciones r JOIN dbo.plazas p ON p.habitacion_id = r.id WHERE r.id = @roomId
            """, new { roomId }));
    }
}
