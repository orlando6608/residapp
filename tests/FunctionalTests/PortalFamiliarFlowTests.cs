using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.ActionConstraints;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Infrastructure;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Infrastructure.Persistence;
using static ResidApp.FunctionalTests.ResidentsFlowTests;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>Portal Familiar de punta a punta por HTTP (script 0052): Administración da el acceso y activa la autorización, la familia entra y lee lo
/// publicado, y no ve nada más. Con el usuario limitado (RESIDAPP_TEST_APP_CONNECTION_STRING) pasa por la seguridad por filas.</summary>
public class PortalFamiliarFlowTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Observation = "Observación clínica confidencial del barrido.";

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{inputName}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<string> BodyAsync(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    /// <summary>A menos de un minuto de un límite de media hora, espera a que pase. La misma espera que <c>CitasTests.WaitPastSlotEdgeAsync</c> de las
    /// pruebas de integración, que no se puede usar desde este proyecto.</summary>
    private static async Task WaitPastSlotEdgeAsync()
    {
        var halfHour = TimeSpan.FromMinutes(30);
        var untilEdge = halfHour - TimeSpan.FromTicks(DateTime.UtcNow.Ticks % halfHour.Ticks);
        if (untilEdge < TimeSpan.FromMinutes(1))
        {
            await Task.Delay(untilEdge + TimeSpan.FromSeconds(1));
        }
    }

    private async Task<HttpClient> LoginAsync(string subject, bool followRedirects = true)
    {
        var client = factory.CreateClient(new Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactoryClientOptions { AllowAutoRedirect = followRedirects });
        (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
        return client;
    }

    private static async Task<string> PostAsync(HttpClient client, string url, string pageUrl, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pageUrl);
        fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
        return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
    }

    private sealed record Seed(string Admin, Guid ScopeId, Guid CenterId, Guid UnitId, string Nurse);

    private static async Task<Seed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var adminId = Guid.NewGuid();
        var nurseId = Guid.NewGuid();
        var centerId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var adminScope = Guid.NewGuid();
        var nurseScope = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@adminId, @admin, 'ACTIVE', @now), (@nurseId, @nurse, 'ACTIVE', @now);
            INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@centerId, @code, @code, 'ACTIVE', @now);
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'RESIDENCIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@unitId, @centerId, @unitCode, @unitCode, 'ACTIVE', @now, (SELECT servicio_codigo FROM dbo.servicios_centro WHERE centro_id = @centerId));
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@adminScope, @adminId, @centerId, 'ADMINISTRACION', 'ACTIVE', @now, @adminId),
                   (@nurseScope, @nurseId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @adminId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @adminScope, @centerId, @unitId, @now, @adminId), (NEWID(), @nurseScope, @centerId, @unitId, @now, @adminId);
            """, new
        {
            adminId, nurseId, admin = $"portal-adm-{suffix}", nurse = $"portal-enf-{suffix}", centerId, unitId, adminScope, nurseScope, now,
            code = $"PORTAL-CENTER-{suffix}", unitCode = $"PORTAL-UNIT-{suffix}",
        });
        return new Seed($"portal-adm-{suffix}", adminScope, centerId, unitId, $"portal-enf-{suffix}");
    }

    private static async Task<string> CreateResidentAsync(HttpClient admin, Seed seed, string name, string familyName)
    {
        var page = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(page, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ScopeId.ToString(), ["CentroId"] = seed.CenterId.ToString(), ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = name, ["FechaNacimiento"] = "1938-02-20", ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = familyName, ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456",
            ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        return Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
    }

    /// <summary>Un evento del residente registrado por Enfermería por la app, con un comunicado ya hecho a mano (las horas se eligen).</summary>
    [Fact]
    public async Task Autorizacion_DevueltaConUnError_SigueEnsenandoElAccesoDeLaCuenta_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Acceso Funcional", "Madre Acceso Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var url = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", url, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = $"familia-{Guid.NewGuid():N}"[..20] });

        // Suspender una autorización que no se ha abierto se rechaza y el formulario vuelve.
        var returned = await PostAsync(admin, "/Administracion/AutorizacionFamiliar", url, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "0", ["Form.Cambio"] = "Suspender",
        });

        Assert.Contains("Revisa los datos: suspender y revocar piden motivo", returned);
        Assert.Contains("Entrar en ResidApp", returned);
    }

    private static async Task<Guid> AddCommunicationAsync(
        HttpClient nurse, string nurseSubject, string residentId, string text, DateTime preparedAt, DateTime scheduledAt)
    {
        var page = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Observacion"] = Observation, ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();
        var id = Guid.NewGuid();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.comunicaciones_familiares
                (id, evento_id, residente_id, centro_id, tipo_codigo, texto, preparado_por_cuenta_id, preparado_en, publicacion_programada_en)
            SELECT TOP (1) @id, ea.id, ea.residente_id, ea.centro_id, 'ORDINARIA', @text, (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject), @preparedAt, @scheduledAt
              FROM dbo.eventos_asistenciales ea
             WHERE ea.residente_id = @residentId AND NOT EXISTS (SELECT 1 FROM dbo.comunicaciones_familiares cf WHERE cf.evento_id = ea.id)
             ORDER BY ea.recibido_en DESC
            """, new { id, text, preparedAt, scheduledAt, nurseSubject, residentId = Guid.Parse(residentId) });
        return id;
    }

    [Fact]
    public async Task Familia_DaAccesoAdministracion_LaFamiliaLeeLoPublicado_YNadaMas_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Portal Funcional", "Madre Portal Funcional");
        var foreignResidentId = await CreateResidentAsync(admin, seed, "Residente Ajeno Barrido", "Otra Familia Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var foreignLinkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(foreignResidentId) });
        var now = DateTime.UtcNow;
        var published = await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Hoy ha merendado bien y ha paseado por el jardín.", now.AddHours(-30), now.AddHours(-5));
        await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Esto aún no se ha publicado.", now.AddHours(-1), now.AddHours(20));
        // Uno publicado dentro del último periodo cerrado del resumen semanal (el centro está en el horario de CJ: semanal, corte el domingo a las 19:00).
        var summaryEnd = FamilyCommunicationSchedule.LastClosedSummaryPeriod(
            FamilyCommunicationSummaryFrequency.Semanal, FamilyCommunicationScheduleSettings.Default.PublicationTime, CenterTime.Zone, DateTimeOffset.UtcNow).End;
        await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Contado en el resumen de la semana.", summaryEnd.UtcDateTime.AddHours(-30), summaryEnd.UtcDateTime.AddHours(-2));
        var foreign = await AddCommunicationAsync(nurse, seed.Nurse, foreignResidentId, "Comunicado de un residente ajeno.", now.AddHours(-30), now.AddHours(-5));

        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        async Task<string> ChangeAsync(string change, int expected) => await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
        });

        var granted = await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new()
        {
            ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject,
        });
        var withoutAuthorization = await (await LoginAsync(subject)).GetAsync("/Familia");
        var opened = await ChangeAsync("Abrir", 0);
        var pending = await BodyAsync(await (await LoginAsync(subject)).GetAsync("/Familia"));
        var activated = await ChangeAsync("Activar", 1);

        var family = await LoginAsync(subject);
        // Entrar ya abre su único residente (primera visita); lo publicado después es nuevo en la siguiente.
        await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Publicada después de entrar.", now.AddHours(-2), DateTime.UtcNow);
        var home = await BodyAsync(await family.GetAsync("/Familia"));
        var list = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));
        var detail = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{published}"));
        var foreignLink = await family.GetAsync($"/Familia/Residente/{foreignLinkId}");
        var foreignDetail = await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{foreign}");
        var staffScreen = await family.GetAsync("/Enfermeria");
        var users = await BodyAsync(await admin.GetAsync("/Administracion/Usuarios"));
        var revoked = await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "2", ["Form.Cambio"] = "Revocar",
            ["Form.Motivo"] = "Deja de ser familiar autorizado (prueba funcional).",
        });
        var afterRevocation = await BodyAsync(await family.GetAsync("/Familia"));
        var detailAfterRevocation = await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{published}");

        Assert.Contains("Acceso al Portal Familiar creado.", granted);
        Assert.Contains("Ahora no tienes acceso a ningún residente", WebUtility.HtmlDecode(await withoutAuthorization.Content.ReadAsStringAsync()));
        Assert.Contains("Autorización abierta", opened);
        Assert.Contains("Ahora no tienes acceso a ningún residente", pending);
        Assert.Contains("Autorización activada.", activated);
        Assert.Contains("Residente Portal Funcional", home);
        // El menú del portal lleva a «Mi cuenta» (contraseña, sesiones): la familia no tiene el menú del personal.
        Assert.Contains("href=\"/Cuenta\">Mi cuenta</a>", home);
        // Y allí sigue con la cabecera del portal, no con la del personal («Mi panel», «Cambiar ámbito»).
        var account = await BodyAsync(await family.GetAsync("/Cuenta"));
        Assert.Contains("Cambiar de residente", account);
        Assert.DoesNotContain("Cambiar ámbito", account);
        // Lo publicado desde la visita anterior es nuevo; en la siguiente visita ya no (CJ, tercera 6.3).
        Assert.Contains("badge text-bg-primary\">Nueva</span>", home);
        Assert.Contains("Hay 1 novedad nueva desde tu última visita.", home);
        Assert.DoesNotContain(">Nueva</span>", list);
        Assert.DoesNotContain("novedad nueva", list);
        // Al imprimir, el portal lleva la marca del centro arriba y ResidApp al pie, como el resto de la app (guía de diseño, sección 4).
        var centerName = WebUtility.HtmlDecode(Regex.Replace(
            Regex.Match(home, "<a class=\"navbar-brand[^>]*>(.*?)</a>", RegexOptions.Singleline).Groups[1].Value, "<[^>]+>", "")).Replace("· Familias", "").Trim();
        var printHeader = Regex.Match(home, "impresion-marca.*?impresion-pie", RegexOptions.Singleline).Value;
        Assert.NotEmpty(centerName);
        Assert.Contains("impresion-pagina", home);
        Assert.Contains($"<strong>{WebUtility.HtmlEncode(centerName)}</strong>", printHeader);
        Assert.Contains("Generado con ResidApp", home);
        Assert.Contains("Hoy ha merendado bien y ha paseado por el jardín.", list);
        Assert.Contains("Equipo asistencial del centro", list);
        Assert.DoesNotContain("Esto aún no se ha publicado.", list);
        // El resumen semanal (CJ, tercera 1.1 a 1.5) recopila lo ya publicado en el último periodo cerrado y se suma a los sueltos: sale dos veces.
        Assert.Contains("Resumen semanal", list);
        Assert.Equal(2, Regex.Matches(list, "Contado en el resumen de la semana\\.").Count);
        Assert.DoesNotContain("Resumen diario", list);
        Assert.DoesNotContain("Publicada después de entrar.", Regex.Match(list, "id=\"resumen-titulo\".*?</section>", RegexOptions.Singleline).Value);
        Assert.Contains("Hoy ha merendado bien y ha paseado por el jardín.", detail);
        Assert.Contains("Este portal no es un canal urgente", detail);
        // Nada del evento ni del personal, ni de otros residentes o familiares.
        foreach (var page in new[] { home, list, detail })
        {
            Assert.DoesNotContain(Observation, page);
            Assert.DoesNotContain(seed.Nurse, page);
            Assert.DoesNotContain(subject, page);
            Assert.DoesNotContain("Residente Ajeno Barrido", page);
            Assert.DoesNotContain("Otra Familia Funcional", page);
            Assert.DoesNotContain("600123456", page);
            Assert.DoesNotContain("Documentos de CJ", page);
        }

        Assert.Equal(HttpStatusCode.Forbidden, foreignLink.StatusCode);
        Assert.Contains("No tienes acceso a esto", WebUtility.HtmlDecode(await foreignLink.Content.ReadAsStringAsync()));
        Assert.Equal(HttpStatusCode.Forbidden, foreignDetail.StatusCode);
        Assert.DoesNotContain("Comunicado de un residente ajeno.", WebUtility.HtmlDecode(await foreignDetail.Content.ReadAsStringAsync()));
        Assert.DoesNotContain(Observation, WebUtility.HtmlDecode(await staffScreen.Content.ReadAsStringAsync()));
        Assert.DoesNotContain(subject, users);
        Assert.Contains("Autorización revocada.", revoked);
        Assert.Contains("Ahora no tienes acceso a ningún residente", afterRevocation);
        Assert.Equal(HttpStatusCode.Forbidden, detailAfterRevocation.StatusCode);
        // Entrar (que ya lleva a su único residente), la portada, el historial y el detalle: cuatro lecturas; las denegadas no dejan rastro.
        Assert.Equal(4, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @residentId AND perfil_activo = 'FAMILIAR' AND accion_codigo = 'FAMILY_PORTAL_READ'",
            new { residentId = Guid.Parse(residentId) }));
    }

    /// <summary>Un centro con los dos servicios (ADR 0020, B3a): la familia de una persona de cada servicio lee lo publicado de la suya, con el resumen de su horario, y nada de la otra.</summary>
    [Fact]
    public async Task CentroConLosDosServicios_LaFamiliaDeCadaPersonaLeeLoPublicadoDeLaSuya_YNadaDeLaOtra_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var dayUnit = Guid.NewGuid();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia
                (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, N'CENTRO_DE_DIA', 1, 1, N'PETICION_CENTRO', N'CENTRO_DE_DIA-0001', N'CORREO', DATEADD(MINUTE, -5, SYSUTCDATETIME()), (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @admin), N'PLATAFORMA', SYSUTCDATETIME());
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'CENTRO_DE_DIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@dayUnit, @centerId, @code, @code, 'ACTIVE', SYSUTCDATETIME(), N'CENTRO_DE_DIA');
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), id, centro_id, @dayUnit, SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE centro_id = @centerId;
            DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @centerId;
            INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
            VALUES (@centerId, N'RESIDENCIA', '19:00', 60, N'SEMANAL'), (@centerId, N'CENTRO_DE_DIA', '18:00', 30, N'SEMANAL')
            """, new { centerId = seed.CenterId, admin = seed.Admin, dayUnit, code = $"PORTAL-DIA-{Guid.NewGuid():N}"[..24] });
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residenceResident = await CreateResidentAsync(admin, seed, "Persona de la residencia Portal", "Hija de la residencia Portal");
        var dayResident = await CreateResidentAsync(admin, seed with { UnitId = dayUnit }, "Persona del centro de día Portal", "Hijo del centro de día Portal");
        Assert.NotEmpty(residenceResident);
        Assert.NotEmpty(dayResident);
        var now = DateTime.UtcNow;
        await AddCommunicationAsync(nurse, seed.Nurse, residenceResident, "Comunicado de la persona de la residencia.", now.AddHours(-30), now.AddHours(-5));
        await AddCommunicationAsync(nurse, seed.Nurse, dayResident, "Comunicado de la persona del centro de día.", now.AddHours(-30), now.AddHours(-5));

        async Task<(HttpClient Family, Guid LinkId)> GrantAsync(string residentId)
        {
            var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
            var url = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
            var subject = $"familia-{Guid.NewGuid():N}"[..20];
            await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", url, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", url, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "0", ["Form.Cambio"] = "Abrir",
            });
            Assert.Contains("Autorización activada.", await PostAsync(admin, "/Administracion/AutorizacionFamiliar", url, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "1", ["Form.Cambio"] = "Activar",
            }));
            return (await LoginAsync(subject), linkId);
        }

        var (residenceFamily, residenceLink) = await GrantAsync(residenceResident);
        var (dayFamily, dayLink) = await GrantAsync(dayResident);

        var residenceList = await BodyAsync(await residenceFamily.GetAsync($"/Familia/Residente/{residenceLink}"));
        var dayList = await BodyAsync(await dayFamily.GetAsync($"/Familia/Residente/{dayLink}"));
        var crossed = await residenceFamily.GetAsync($"/Familia/Residente/{dayLink}");

        Assert.Contains("Comunicado de la persona de la residencia.", residenceList);
        Assert.DoesNotContain("Comunicado de la persona del centro de día.", residenceList);
        Assert.Contains("Comunicado de la persona del centro de día.", dayList);
        Assert.DoesNotContain("Comunicado de la persona de la residencia.", dayList);
        Assert.Equal(HttpStatusCode.Forbidden, crossed.StatusCode);
    }

    [Fact]
    public async Task Correctora_YRetirada_LaFamiliaVeLaCorreccionJuntoAlOriginal_YDespuesQueYaNoEstaDisponible_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Correctora Funcional", "Madre Correctora Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var now = DateTime.UtcNow;
        var published = await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Ha tenido fiebre esta tarde.", now.AddHours(-30), now.AddHours(-5));
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        var family = await LoginAsync(subject);
        var staffList = await BodyAsync(await admin.GetAsync("/Administracion/Comunicados"));
        var nurseForm = await nurse.GetAsync($"/Administracion/PublicarCorreccion?comunicadoId={published}");
        var invalid = await PostAsync(admin, "/Administracion/PublicarCorreccion", $"/Administracion/PublicarCorreccion?comunicadoId={published}", new()
        {
            ["Form.ComunicadoId"] = published.ToString(), ["Form.Tipo"] = "Relevante", ["Form.Texto"] = "   ",
        });
        var corrected = await PostAsync(admin, "/Administracion/PublicarCorreccion", $"/Administracion/PublicarCorreccion?comunicadoId={published}", new()
        {
            ["Form.ComunicadoId"] = published.ToString(), ["Form.Tipo"] = "Relevante", ["Form.Texto"] = "Corrección: fue febrícula, no fiebre.",
        });
        var correctedList = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));
        var originalDetail = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{published}"));
        var correctiveId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.comunicaciones_familiares_correctoras WHERE comunicacion_id = @published", new { published });
        var correctiveDetail = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{correctiveId}"));
        var staffAfterCorrection = await BodyAsync(await admin.GetAsync("/Administracion/Comunicados"));
        var withoutReason = await PostAsync(admin, "/Administracion/RetirarComunicado", $"/Administracion/RetirarComunicado?comunicadoId={published}", new()
        {
            ["Form.ComunicadoId"] = published.ToString(), ["Form.Motivo"] = "",
        });
        var withdrawn = await PostAsync(admin, "/Administracion/RetirarComunicado", $"/Administracion/RetirarComunicado?comunicadoId={published}", new()
        {
            ["Form.ComunicadoId"] = published.ToString(), ["Form.Motivo"] = "Motivo interno de la retirada.",
        });
        var withdrawnList = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));
        var withdrawnDetail = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{published}"));
        var correctiveAfterWithdrawal = await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{correctiveId}");
        var staffAfterWithdrawal = await BodyAsync(await admin.GetAsync("/Administracion/Comunicados"));
        var formAfterWithdrawal = await BodyAsync(await admin.GetAsync($"/Administracion/RetirarComunicado?comunicadoId={published}"));

        Assert.Contains("Publicar una corrección", staffList);
        Assert.Contains("Retirar", staffList);
        Assert.Contains(">Inicio</h1>", await BodyAsync(nurseForm));
        Assert.Contains("Escribe el texto de la corrección.", invalid);
        Assert.Contains("Corrección publicada.", corrected);
        Assert.Contains("Corrección publicada", staffAfterCorrection);
        Assert.Contains("Corrección: fue febrícula, no fiebre.", correctedList);
        Assert.Contains("Ha tenido fiebre esta tarde.", correctedList);
        Assert.Contains("Tiene una corrección", correctedList);
        Assert.Contains("Corrige la novedad publicada el", correctedList);
        Assert.Contains("Esta novedad tiene una corrección", originalDetail);
        Assert.Contains("Ver la novedad original", correctiveDetail);
        Assert.Contains("Escribe el motivo de la retirada.", withoutReason);
        Assert.Contains("Comunicado retirado.", withdrawn);
        Assert.Contains("Esta novedad ya no está disponible", withdrawnList);
        Assert.Contains("Esta novedad ya no está disponible", withdrawnDetail);
        foreach (var page in new[] { withdrawnList, withdrawnDetail })
        {
            Assert.DoesNotContain("Ha tenido fiebre esta tarde.", page);
            Assert.DoesNotContain("Corrección: fue febrícula, no fiebre.", page);
            Assert.DoesNotContain("Motivo interno de la retirada.", page);
        }

        Assert.Equal(HttpStatusCode.Forbidden, correctiveAfterWithdrawal.StatusCode);
        Assert.Contains("Motivo interno de la retirada.", staffAfterWithdrawal);
        Assert.DoesNotContain("Publicar una corrección", staffAfterWithdrawal);
        Assert.Contains("Ese comunicado no se puede retirar", formAfterWithdrawal);
    }

    [Fact]
    public async Task Citas_AdministracionConfigura_LaFamiliaReservaSinDuplicar_AdministracionCancela_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Citas Funcional", "Madre Citas Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        var family = await LoginAsync(subject);
        var citasUrl = $"/Familia/Residente/{linkId}/Citas";

        // Con el servicio sin configurar, la familia no ve formularios.
        var beforeConfiguration = await BodyAsync(await family.GetAsync(citasUrl));
        var newBefore = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva"));

        // Administración configura: reserva directa, solo Presencial para el equipo médico, y una franja todos los días.
        var saved = await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "0", ["Servicio.Modo"] = "ReservaDirecta", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        for (var day = 1; day <= 7; day++)
        {
            Assert.Contains("Franja añadida.", await PostAsync(admin, "/Administracion/CitasFranja", "/Administracion/Citas", new()
            {
                ["Franja.Equipo"] = "Medico", ["Franja.DiaSemana"] = day.ToString(), ["Franja.Inicio"] = "08:00", ["Franja.Fin"] = "20:00", ["Franja.DuracionMinutos"] = "30",
            }));
        }

        var invalidWindow = await PostAsync(admin, "/Administracion/CitasFranja", "/Administracion/Citas", new()
        {
            ["Franja.Equipo"] = "Medico", ["Franja.DiaSemana"] = "1", ["Franja.Inicio"] = "10:00", ["Franja.Fin"] = "11:00", ["Franja.DuracionMinutos"] = "30",
        });
        var configuration = await BodyAsync(await admin.GetAsync("/Administracion/Citas"));
        var nurseConfiguration = await BodyAsync(await nurse.GetAsync("/Administracion/Citas"));

        var home = await BodyAsync(await family.GetAsync(citasUrl));
        var chooser = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva"));
        // La primera franja que se ofrece depende de la antelación mínima: si entre leerla y reservarla pasa un límite de media hora, deja de valer.
        await WaitPastSlotEdgeAsync();
        var slotsPage = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva?equipo=Medico&modalidad=Presencial"));
        var review = Regex.Match(slotsPage, "href=\"(/Familia/Residente/[^\"]+/Citas/Revisar[^\"]*)\"").Groups[1].Value;
        var reviewPage = await BodyAsync(await family.GetAsync(review));
        var fields = new Dictionary<string, string>
        {
            ["equipo"] = ExtractValue(reviewPage, "equipo"), ["modalidad"] = ExtractValue(reviewPage, "modalidad"), ["inicio"] = ExtractValue(reviewPage, "inicio"),
            ["operacionId"] = ExtractValue(reviewPage, "operacionId"),
        };

        // Doble pulsación: la misma operación dos veces no duplica la cita.
        var booked = await PostAsync(family, $"{citasUrl}/Reservar", review, new Dictionary<string, string>(fields));
        var bookedAgain = await PostAsync(family, $"{citasUrl}/Reservar", review, new Dictionary<string, string>(fields));
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var homeAfter = await BodyAsync(await family.GetAsync(citasUrl));
        var otherSlots = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva?equipo=Medico&modalidad=Presencial"));
        var start = DateTimeOffset.Parse(fields["inicio"]);

        var agenda = await BodyAsync(await admin.GetAsync($"/Administracion/AgendaCitas?semana={CenterTime.Local(start):yyyy-MM-dd}"));
        var cancelWithoutReason = await PostAsync(admin, "/Administracion/CancelarCita", $"/Administracion/CancelarCita?citaId={appointmentId}", new()
        {
            ["Form.CitaId"] = appointmentId.ToString(), ["Form.Motivo"] = "",
        });
        var cancelled = await PostAsync(admin, "/Administracion/CancelarCita", $"/Administracion/CancelarCita?citaId={appointmentId}", new()
        {
            ["Form.CitaId"] = appointmentId.ToString(), ["Form.Motivo"] = "Motivo interno de la cancelación.",
        });
        var cancelledFamily = await BodyAsync(await family.GetAsync($"{citasUrl}/{appointmentId}"));
        var freeAgain = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva?equipo=Medico&modalidad=Presencial"));

        // Desactivar el servicio: la familia ya no ve formularios de reserva.
        var disabled = await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "1", ["Servicio.Modo"] = "Desactivado", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        var homeDisabled = await BodyAsync(await family.GetAsync(citasUrl));
        var slotsDisabled = await BodyAsync(await family.GetAsync($"{citasUrl}/Nueva?equipo=Medico&modalidad=Presencial"));
        var foreignAppointment = await family.GetAsync($"/Familia/Residente/{Guid.NewGuid()}/Citas/{appointmentId}");

        Assert.Contains("no ofrece reservar citas", beforeConfiguration);
        Assert.DoesNotContain("Reservar una cita", beforeConfiguration);
        Assert.Contains("no ofrece reservar citas", newBefore);
        Assert.Contains("Configuración del servicio de citas guardada", saved);
        Assert.Contains("se solapa con otra", invalidWindow);
        Assert.Contains("Equipo médico", configuration);
        Assert.Contains("Lunes", configuration);
        Assert.DoesNotContain("Guardar el servicio", nurseConfiguration);
        Assert.Contains("Reservar una cita", home);
        Assert.Contains("Las citas no son un canal urgente", home);
        Assert.Contains(ResidApp.Infrastructure.Correo.CorreoOptions.RemitenteDefecto, home);
        Assert.Contains("No tienes citas.", home);
        Assert.Contains("Equipo médico", chooser);
        Assert.DoesNotContain("Equipo de Enfermería", chooser);
        Assert.DoesNotContain("Telefónica", chooser);
        Assert.Contains("Huecos libres", slotsPage);
        Assert.Contains("Confirmar la reserva", reviewPage);
        Assert.Contains("Cita confirmada.", booked);
        Assert.Contains("Cita confirmada.", bookedAgain);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) }));
        Assert.Contains("Confirmada", homeAfter);
        Assert.DoesNotContain($"inicio={fields["inicio"]}", Uri.UnescapeDataString(otherSlots)); // el hueco reservado ya no se ofrece
        Assert.Contains("Residente Citas Funcional", agenda);
        Assert.Contains("Madre Citas Funcional", agenda);
        Assert.Contains("Cancelar", agenda);
        Assert.Contains("Escribe el motivo de la cancelación.", cancelWithoutReason);
        Assert.Contains("Cita cancelada.", cancelled);
        Assert.Contains("Cancelada", cancelledFamily);
        Assert.Contains("por el centro", cancelledFamily);
        Assert.DoesNotContain("Motivo interno de la cancelación.", cancelledFamily);
        Assert.Contains($"inicio={fields["inicio"]}", Uri.UnescapeDataString(freeAgain)); // cancelada, el hueco vuelve a ofrecerse
        Assert.Contains("Configuración del servicio de citas guardada", disabled);
        Assert.Contains("no ofrece reservar citas", homeDisabled);
        Assert.DoesNotContain("Reservar una cita", homeDisabled);
        Assert.DoesNotContain("Revisar", slotsDisabled);
        Assert.Equal(HttpStatusCode.Forbidden, foreignAppointment.StatusCode);
    }

    [Fact]
    public async Task HuecosDeUnaCita_SiNoSePuedenLeer_ProponerYReprogramarLoDicen_YNoOfrecenEnviar_ConLaAppEntera()
    {
        var (seed, admin, family, residentId, requestsUrl, requestId) = await PendingRequestAsync("Residente Huecos Ilegibles", "Madre Huecos Ilegibles");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            FailMethod<IAppointmentRequestRepository>(services, nameof(IAppointmentRequestRepository.ListProposalSlotsAsync));
            FailMethod<IAppointmentServiceRepository>(services, nameof(IAppointmentServiceRepository.ListRescheduleSlotsAsync));
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.Admin)).EnsureSuccessStatusCode();

        const string error = "No se han podido cargar los huecos libres. Vuelve a intentarlo.";
        const string none = "No hay huecos libres de este equipo";

        // Proponer un horario.
        var proposeUrl = $"/Administracion/ProponerCita?solicitudId={requestId}";
        const string send = "Enviar la propuesta</button>";
        var readableProposal = await BodyAsync(await admin.GetAsync(proposeUrl));
        Assert.Contains(send, readableProposal);
        Assert.DoesNotContain(error, readableProposal);
        var failedProposal = await BodyAsync(await failing.GetAsync(proposeUrl));
        var postedProposal = await PostAsync(failing, "/Administracion/ProponerCita", proposeUrl, new()
        {
            ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = "", ["Form.Profesional"] = "Profesional ya escrito",
        });
        Assert.Contains("Profesional ya escrito", postedProposal);
        Assert.All(new[] { failedProposal, postedProposal }, page =>
        {
            Assert.Contains(error, page);
            Assert.DoesNotContain(none, page);
            Assert.DoesNotContain(send, page);
        });

        // Con la cita ya confirmada, reprogramarla.
        var slot = Regex.Match(readableProposal, "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        await PostAsync(admin, "/Administracion/ProponerCita", proposeUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = slot });
        await PostAsync(family, $"{requestsUrl}/{requestId}/Aceptar", $"{requestsUrl}/{requestId}", new());
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var rescheduleUrl = $"/Administracion/ReprogramarCita?citaId={appointmentId}";
        const string reschedule = "Reprogramar la cita</button>";
        var readableReschedule = await BodyAsync(await admin.GetAsync(rescheduleUrl));
        Assert.Contains(reschedule, readableReschedule);
        Assert.DoesNotContain(error, readableReschedule);
        var failedReschedule = await BodyAsync(await failing.GetAsync(rescheduleUrl));
        var postedReschedule = await PostAsync(failing, "/Administracion/ReprogramarCita", rescheduleUrl, new()
        {
            ["Form.CitaId"] = appointmentId.ToString(), ["Form.NuevoInicio"] = "", ["Form.Motivo"] = "Motivo ya escrito",
        });
        Assert.Contains("Motivo ya escrito", postedReschedule);
        Assert.All(new[] { failedReschedule, postedReschedule }, page =>
        {
            Assert.Contains(error, page);
            Assert.DoesNotContain(none, page);
            Assert.DoesNotContain(reschedule, page);
        });
    }

    [Fact]
    public async Task CitaOSolicitudIlegible_AdministracionDiceQueNoSeHaPodidoCargar_YNoCambiaNada_ConLaAppEntera()
    {
        var (seed, admin, family, residentId, requestsUrl, requestId) = await PendingRequestAsync("Residente Cita Ilegible", "Madre Cita Ilegible");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            FailMethod<IAppointmentRequestRepository>(services, nameof(IAppointmentRequestRepository.ReadAsync));
            FailMethod<IAppointmentServiceRepository>(services, nameof(IAppointmentServiceRepository.ListAgendaAsync));
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.Admin)).EnsureSuccessStatusCode();
        const string otherCenter = "no es de este centro";
        const string tokenUrl = "/Administracion/Citas";

        // El formulario se pide en otra pantalla porque la propia, sin la lectura, no llega a abrirse.
        async Task AssertUnreadAsync(string action, string query, Dictionary<string, string> form, string thing, string notDone)
        {
            var opened = await BodyAsync(await failing.GetAsync($"/Administracion/{action}?{query}"));
            Assert.Contains($"No se ha podido cargar {thing}. Vuelve a intentarlo.", opened);
            Assert.DoesNotContain(otherCenter, opened);
            var posted = await PostAsync(failing, $"/Administracion/{action}", tokenUrl, form);
            Assert.Contains($"No se ha podido cargar {thing}, así que {notDone}. Vuelve a intentarlo.", posted);
            Assert.DoesNotContain(otherCenter, posted);
        }

        await AssertUnreadAsync("ProponerCita", $"solicitudId={requestId}",
            new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = "" }, "la solicitud", "no se ha enviado la propuesta");
        await AssertUnreadAsync("CerrarSolicitudCita", $"solicitudId={requestId}",
            new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Motivo"] = "Motivo de prueba" }, "la solicitud", "no se ha cerrado");
        Assert.Equal("PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas_solicitudes WHERE id = @requestId", new { requestId }));

        // Leída bien y de ningún sitio: sigue el mensaje de siempre.
        var unknownRequest = await BodyAsync(await admin.GetAsync($"/Administracion/CerrarSolicitudCita?solicitudId={Guid.NewGuid()}"));
        Assert.Contains("Esa solicitud no se puede cerrar: ya no está abierta o no es de este centro.", unknownRequest);
        var unknownAppointment = await BodyAsync(await admin.GetAsync($"/Administracion/CancelarCita?citaId={Guid.NewGuid()}"));
        Assert.Contains("Esa cita no se puede cancelar: ya no está confirmada o no es de este centro.", unknownAppointment);

        // Con la cita ya confirmada.
        var proposeUrl = $"/Administracion/ProponerCita?solicitudId={requestId}";
        var slot = Regex.Match(await BodyAsync(await admin.GetAsync(proposeUrl)), "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        await PostAsync(admin, "/Administracion/ProponerCita", proposeUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = slot });
        await PostAsync(family, $"{requestsUrl}/{requestId}/Aceptar", $"{requestsUrl}/{requestId}", new());
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });

        await AssertUnreadAsync("ReprogramarCita", $"citaId={appointmentId}",
            new() { ["Form.CitaId"] = appointmentId.ToString(), ["Form.NuevoInicio"] = slot, ["Form.Motivo"] = "Motivo de prueba" }, "la cita", "no se ha reprogramado");
        await AssertUnreadAsync("CancelarCita", $"citaId={appointmentId}",
            new() { ["Form.CitaId"] = appointmentId.ToString(), ["Form.Motivo"] = "Motivo de prueba" }, "la cita", "no se ha cancelado");
        Assert.Equal("CONFIRMADA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas WHERE id = @appointmentId", new { appointmentId }));
    }

    [Fact]
    public async Task SinLaZonaDelCentro_NoSeBloqueaNiSeProponeNiSeReprogramaNiSeReservaUnaHora_ConLaAppEntera()
    {
        var (seed, admin, family, residentId, requestsUrl, requestId) = await PendingRequestAsync("Residente Hora Ilegible", "Madre Hora Ilegible");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var failingApp = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterZone));
        var failing = failingApp.CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.Admin)).EnsureSuccessStatusCode();
        const string notSaved = ResidApp.Web.Security.UnreadCenterData.TimeNotSaved;
        Task<int> CountAsync(string table) => connection.ExecuteScalarAsync<int>($"SELECT COUNT(*) FROM dbo.{table} WHERE centro_id = @CenterId", new { seed.CenterId });

        var day = DateTime.Today.AddDays(3).ToString("yyyy-MM-dd");
        var block = await PostAsync(failing, "/Administracion/CitasBloqueo", "/Administracion/Citas", new()
        {
            ["Bloqueo.Equipo"] = "Medico", ["Bloqueo.Desde"] = $"{day}T09:00", ["Bloqueo.Hasta"] = $"{day}T10:00", ["Bloqueo.Motivo"] = "Motivo de prueba",
        });
        Assert.Contains(notSaved, block);
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.ZoneNotice, block);
        Assert.Equal(0, await CountAsync("citas_bloqueos"));

        var proposeUrl = $"/Administracion/ProponerCita?solicitudId={requestId}";
        var offered = await BodyAsync(await admin.GetAsync(proposeUrl));
        var slot = Regex.Match(offered, "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var proposal = await PostAsync(failing, "/Administracion/ProponerCita", proposeUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = slot });
        Assert.Contains(notSaved, proposal);
        Assert.Equal("PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas_solicitudes WHERE id = @requestId", new { requestId }));

        await PostAsync(admin, "/Administracion/ProponerCita", proposeUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = slot });
        await PostAsync(family, $"{requestsUrl}/{requestId}/Aceptar", $"{requestsUrl}/{requestId}", new());
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var start = await connection.ExecuteScalarAsync<DateTime>("SELECT inicio_en FROM dbo.citas WHERE id = @appointmentId", new { appointmentId });
        var rescheduleUrl = $"/Administracion/ReprogramarCita?citaId={appointmentId}";
        var other = Regex.Match(await BodyAsync(await admin.GetAsync(rescheduleUrl)), "name=\"Form\\.NuevoInicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var moved = await PostAsync(failing, "/Administracion/ReprogramarCita", rescheduleUrl, new()
        {
            ["Form.CitaId"] = appointmentId.ToString(), ["Form.NuevoInicio"] = other, ["Form.Motivo"] = "Motivo ya escrito",
        });
        Assert.Contains(notSaved, moved);
        Assert.Contains("Motivo ya escrito", moved);
        Assert.Equal(start, await connection.ExecuteScalarAsync<DateTime>("SELECT inicio_en FROM dbo.citas WHERE id = @appointmentId", new { appointmentId }));

        var familySubject = await connection.ExecuteScalarAsync<string>(
            "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @CenterId AND perfil.perfil_codigo = 'FAMILIAR'",
            new { seed.CenterId });
        var failingFamily = failingApp.CreateClient();
        (await SesionTests.PostLoginAsync(failingFamily, familySubject!)).EnsureSuccessStatusCode();
        var portal = requestsUrl[..requestsUrl.LastIndexOf('/')];
        var booked = await PostAsync(failingFamily, $"{portal}/Citas/Reservar", $"{requestsUrl}/Nueva", new()
        {
            ["equipo"] = "Medico", ["modalidad"] = "Presencial", ["inicio"] = other, ["operacionId"] = Guid.NewGuid().ToString(),
        });
        Assert.Contains("No se ha podido comprobar la hora de tu centro, así que no se ha confirmado la cita.", booked);
        Assert.Contains(ResidApp.Web.Security.UnreadCenterData.ZoneNotice, booked);
        Assert.Equal(1, await CountAsync("citas"));

        // Cambiar de hora solo se ofrece con la reserva directa.
        await connection.ExecuteAsync("UPDATE dbo.citas_configuracion_centro SET modo_codigo = 'RESERVA_DIRECTA' WHERE centro_id = @CenterId", new { seed.CenterId });
        var changed = await PostAsync(failingFamily, $"{portal}/Citas/Reservar", $"{requestsUrl}/Nueva", new()
        {
            ["equipo"] = "Medico", ["modalidad"] = "Presencial", ["inicio"] = other, ["operacionId"] = Guid.NewGuid().ToString(), ["reprogramar"] = appointmentId.ToString(),
        });
        Assert.Contains("No se ha podido comprobar la hora de tu centro, así que no se ha cambiado la cita.", changed);
        Assert.Equal(start, await connection.ExecuteScalarAsync<DateTime>("SELECT inicio_en FROM dbo.citas WHERE id = @appointmentId", new { appointmentId }));
    }

    [Fact]
    public async Task SinLaZonaDelCentro_NoSeOfrecenHuecos_PorqueSaldrianAOtraHora_ConLaAppEntera()
    {
        var (seed, admin, family, residentId, requestsUrl, requestId) = await PendingRequestAsync("Residente Huecos Sin Hora", "Madre Huecos Sin Hora");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var failingApp = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterZone));
        var failing = failingApp.CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.Admin)).EnsureSuccessStatusCode();
        const string unread = "No se han podido cargar los huecos libres. Vuelve a intentarlo.";

        var proposeUrl = $"/Administracion/ProponerCita?solicitudId={requestId}";
        var offered = await BodyAsync(await admin.GetAsync(proposeUrl));
        var slot = Regex.Match(offered, "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        Assert.NotEmpty(slot);
        var proposal = await BodyAsync(await failing.GetAsync(proposeUrl));
        Assert.Contains(unread, proposal);
        Assert.DoesNotContain("name=\"Form.Inicio\"", proposal);
        Assert.DoesNotContain("Enviar la propuesta", proposal);

        await PostAsync(admin, "/Administracion/ProponerCita", proposeUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = slot });
        var familySubject = await connection.ExecuteScalarAsync<string>(
            "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @CenterId AND perfil.perfil_codigo = 'FAMILIAR'",
            new { seed.CenterId });
        var failingFamily = failingApp.CreateClient();
        (await SesionTests.PostLoginAsync(failingFamily, familySubject!)).EnsureSuccessStatusCode();
        var requestUrl = $"{requestsUrl}/{requestId}";
        // La propuesta se ve, pero no se acepta: la hora que se lee puede no ser la propuesta.
        Assert.Contains("Aceptar y confirmar la cita", await BodyAsync(await family.GetAsync(requestUrl)));
        var proposed = await BodyAsync(await failingFamily.GetAsync(requestUrl));
        Assert.Contains("así que ahora no se puede aceptar la propuesta.", proposed);
        Assert.DoesNotContain("Aceptar y confirmar la cita", proposed);
        Assert.Contains("así que no se ha aceptado la propuesta.", await PostAsync(failingFamily, $"{requestUrl}/Aceptar", requestUrl, new()));
        Assert.Equal("PROPUESTA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas_solicitudes WHERE id = @requestId", new { requestId }));

        await PostAsync(family, $"{requestUrl}/Aceptar", requestUrl, new());
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var reschedule = await BodyAsync(await failing.GetAsync($"/Administracion/ReprogramarCita?citaId={appointmentId}"));
        Assert.Contains(unread, reschedule);
        Assert.DoesNotContain("name=\"Form.NuevoInicio\"", reschedule);
        Assert.DoesNotContain("Reprogramar la cita</button>", reschedule);

        // La familia, con la reserva directa: ni huecos que elegir ni la pantalla de confirmar.
        await connection.ExecuteAsync("UPDATE dbo.citas_configuracion_centro SET modo_codigo = 'RESERVA_DIRECTA' WHERE centro_id = @CenterId", new { seed.CenterId });
        var portal = requestsUrl[..requestsUrl.LastIndexOf('/')];
        var newUrl = $"{portal}/Citas/Nueva?equipo=Medico&modalidad=Presencial";
        var chooser = await BodyAsync(await family.GetAsync(newUrl));
        var offeredHour = Regex.Match(chooser, "/Citas/Revisar\\?[^\"]*inicio=([^&\"]+)").Groups[1].Value;
        Assert.NotEmpty(offeredHour);
        var without = await BodyAsync(await failingFamily.GetAsync(newUrl));
        Assert.Contains(unread, without);
        Assert.DoesNotContain("/Citas/Revisar", without);
        var review = await BodyAsync(await failingFamily.GetAsync($"{portal}/Citas/Revisar?equipo=Medico&modalidad=Presencial&inicio={offeredHour}"));
        Assert.Contains(unread, review);
        Assert.Contains("así que no se ha podido revisar la cita.", review);
        Assert.DoesNotContain("Confirmar la reserva", review);
    }

    [Fact]
    public async Task ElAvisoDeNuevaCita_SaleDeUnaClaveDelServidor_NoDeLoQueTraigaLaDireccion_ConLaAppEntera()
    {
        var (_, _, family, _, requestsUrl, _) = await PendingRequestAsync("Residente Aviso Clave", "Madre Aviso Clave");
        var newUrl = $"{requestsUrl[..requestsUrl.LastIndexOf('/')]}/Citas/Nueva?equipo=Medico&modalidad=Presencial";

        var forged = WebUtility.HtmlDecode(await BodyAsync(await family.GetAsync($"{newUrl}&aviso={Uri.EscapeDataString("Texto inventado en la dirección")}")));
        Assert.DoesNotContain("Texto inventado en la dirección", forged);

        var known = WebUtility.HtmlDecode(await BodyAsync(await family.GetAsync($"{newUrl}&aviso=hueco-ocupado")));
        Assert.Contains("<div class=\"alert alert-danger\" role=\"alert\">Ese hueco ya no está libre. Elige otro.</div>", known);
    }

    [Fact]
    public async Task SinElTipoDelCentro_ElPortalFamiliarLoDice_ConLaAppEntera()
    {
        var (seed, _, family, _, requestsUrl, _) = await PendingRequestAsync("Residente Tipo Sin Leer", "Madre Tipo Sin Leer");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var failingApp = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(ResidentsFlowTests.BreakCenterType));
        var familySubject = await connection.ExecuteScalarAsync<string>(
            "SELECT cuenta.sujeto_externo FROM dbo.cuentas cuenta JOIN dbo.ambitos_perfil perfil ON perfil.cuenta_id = cuenta.id WHERE perfil.centro_id = @CenterId AND perfil.perfil_codigo = 'FAMILIAR'",
            new { seed.CenterId });
        var failingFamily = failingApp.CreateClient();
        (await SesionTests.PostLoginAsync(failingFamily, familySubject!)).EnsureSuccessStatusCode();
        var notice = ResidApp.Web.Security.UnreadCenterData.TypeNotice;

        foreach (var url in new[] { "/Familia", requestsUrl[..requestsUrl.LastIndexOf('/')] })
        {
            Assert.DoesNotContain(notice, WebUtility.HtmlDecode(await family.GetStringAsync(url)));
            Assert.Contains(notice, WebUtility.HtmlDecode(await failingFamily.GetStringAsync(url)));
        }
    }

    /// <summary>Un residente con un familiar activado, el servicio de citas en solicitud previa con franjas todos los días y una solicitud pendiente.</summary>
    private async Task<(Seed Seed, HttpClient Admin, HttpClient Family, string ResidentId, string RequestsUrl, Guid RequestId)> PendingRequestAsync(string resident, string relative)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, resident, relative);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "0", ["Servicio.Modo"] = "SolicitudPrevia", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        for (var day = 1; day <= 7; day++)
        {
            await PostAsync(admin, "/Administracion/CitasFranja", "/Administracion/Citas", new()
            {
                ["Franja.Equipo"] = "Medico", ["Franja.DiaSemana"] = day.ToString(), ["Franja.Inicio"] = "08:00", ["Franja.Fin"] = "20:00", ["Franja.DuracionMinutos"] = "30",
            });
        }

        var family = await LoginAsync(subject);
        var requestsUrl = $"/Familia/Residente/{linkId}/Solicitudes";
        var requestForm = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));
        await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new()
        {
            ["Form.OperacionId"] = ExtractValue(requestForm, "Form.OperacionId"), ["Form.Equipo"] = "Medico", ["Form.Modalidad"] = "Presencial",
            ["Form.Motivo"] = "Resultados", ["Form.Dias"] = "2", ["Form.ParteDelDia"] = "Tarde",
        });
        var requestId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas_solicitudes WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        // Quien llama lee ahora los huecos y usa el primero (ver WaitPastSlotEdgeAsync).
        await WaitPastSlotEdgeAsync();
        return (seed, admin, family, residentId, requestsUrl, requestId);
    }

    [Fact]
    public async Task Solicitudes_LaFamiliaSolicita_AdministracionPropone_LaFamiliaPideOtroHorarioYAcepta_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Solicitud Funcional", "Madre Solicitud Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        var family = await LoginAsync(subject);
        var citasUrl = $"/Familia/Residente/{linkId}/Citas";
        var requestsUrl = $"/Familia/Residente/{linkId}/Solicitudes";

        // En reserva directa o sin configurar, la familia no ve «Solicitar una cita» y el formulario no se abre.
        var directMode = await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "0", ["Servicio.Modo"] = "ReservaDirecta", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        var homeInDirect = await BodyAsync(await family.GetAsync(citasUrl));
        var formInDirect = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));

        // Administración pasa a solicitud previa: ahora sí, y el modo se ve en su pantalla.
        var requestMode = await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "1", ["Servicio.Modo"] = "SolicitudPrevia", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        for (var day = 1; day <= 7; day++)
        {
            Assert.Contains("Franja añadida.", await PostAsync(admin, "/Administracion/CitasFranja", "/Administracion/Citas", new()
            {
                ["Franja.Equipo"] = "Medico", ["Franja.DiaSemana"] = day.ToString(), ["Franja.Inicio"] = "08:00", ["Franja.Fin"] = "20:00", ["Franja.DuracionMinutos"] = "30",
            }));
        }

        var configuration = await BodyAsync(await admin.GetAsync("/Administracion/Citas"));
        var homeInRequests = await BodyAsync(await family.GetAsync(citasUrl));
        var form = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));
        var fields = new Dictionary<string, string>
        {
            ["Form.OperacionId"] = ExtractValue(form, "Form.OperacionId"), ["Form.Equipo"] = "Medico", ["Form.Modalidad"] = "Presencial",
            ["Form.Motivo"] = "Resultados", ["Form.Comentario"] = "Quiero hablar de los análisis (ficticio).", ["Form.Dias"] = "2", ["Form.ParteDelDia"] = "Tarde",
        };

        // Un envío sin motivo no se guarda; el mismo envío dos veces (doble pulsación) crea una sola solicitud.
        var withoutReason = await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new Dictionary<string, string>(fields) { ["Form.Motivo"] = "" });
        var created = await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new Dictionary<string, string>(fields));
        var createdAgain = await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new Dictionary<string, string>(fields));
        var requestId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas_solicitudes WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var secondOpen = await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new Dictionary<string, string>(fields) { ["Form.OperacionId"] = Guid.NewGuid().ToString() });

        // Administración la ve en la bandeja con lo que pidió la familia y propone el primer hueco libre, con un profesional interno.
        var inbox = await BodyAsync(await admin.GetAsync("/Administracion/SolicitudesCitas"));
        var proposePageUrl = $"/Administracion/ProponerCita?solicitudId={requestId}";
        await WaitPastSlotEdgeAsync();
        var proposePage = await BodyAsync(await admin.GetAsync(proposePageUrl));
        var firstSlot = Regex.Match(proposePage, "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        var proposedWithoutSlot = await PostAsync(admin, "/Administracion/ProponerCita", proposePageUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = "" });
        var proposed = await PostAsync(admin, "/Administracion/ProponerCita", proposePageUrl, new()
        {
            ["Form.SolicitudId"] = requestId.ToString(), ["Form.Inicio"] = firstSlot, ["Form.Profesional"] = "Dra. Ficticia Interna",
        });
        var requestUrl = $"{requestsUrl}/{requestId}";
        var proposalPage = await BodyAsync(await family.GetAsync(requestUrl));
        var inboxProposed = await BodyAsync(await admin.GetAsync("/Administracion/SolicitudesCitas"));
        var residentWithProposal = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));

        // Pasan 49 horas sin respuesta: la propuesta caduca (CJ, portal 6.4) y Administración puede volver a proponer.
        await connection.ExecuteAsync(
            "UPDATE dbo.citas_solicitudes SET propuesta_en = DATEADD(HOUR, -49, SYSUTCDATETIME()) WHERE id = @requestId", new { requestId });
        var expiredPage = await BodyAsync(await family.GetAsync(requestUrl));
        var inboxExpired = await BodyAsync(await admin.GetAsync("/Administracion/SolicitudesCitas"));
        var residentAfterExpiry = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));

        // La familia pide otro horario: vuelve a estar pendiente, sin propuesta; Administración la cierra con motivo y la familia lo ve cerrado sin el motivo.
        var anotherTime = await PostAsync(family, $"{requestUrl}/OtroHorario", requestUrl, new());
        var closePageUrl = $"/Administracion/CerrarSolicitudCita?solicitudId={requestId}";
        var closeWithoutReason = await PostAsync(admin, "/Administracion/CerrarSolicitudCita", closePageUrl, new() { ["Form.SolicitudId"] = requestId.ToString(), ["Form.Motivo"] = "" });
        var closed = await PostAsync(admin, "/Administracion/CerrarSolicitudCita", closePageUrl, new()
        {
            ["Form.SolicitudId"] = requestId.ToString(), ["Form.Motivo"] = "Motivo interno del cierre.",
        });
        var closedFamily = await BodyAsync(await family.GetAsync(requestUrl));

        // Una solicitud nueva: Administración propone, la familia acepta (dos veces seguidas) y nace una sola cita.
        var secondForm = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));
        await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new Dictionary<string, string>(fields) { ["Form.OperacionId"] = ExtractValue(secondForm, "Form.OperacionId") });
        var secondId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.citas_solicitudes WHERE residente_id = @residentId AND estado_codigo = 'PENDIENTE'", new { residentId = Guid.Parse(residentId) });
        var secondProposePage = $"/Administracion/ProponerCita?solicitudId={secondId}";
        var secondSlot = Regex.Match(await BodyAsync(await admin.GetAsync(secondProposePage)), "name=\"Form\\.Inicio\"[^>]*value=\"([^\"]+)\"").Groups[1].Value;
        await PostAsync(admin, "/Administracion/ProponerCita", secondProposePage, new() { ["Form.SolicitudId"] = secondId.ToString(), ["Form.Inicio"] = secondSlot });
        var secondUrl = $"{requestsUrl}/{secondId}";
        var secondProposal = await BodyAsync(await family.GetAsync(secondUrl));
        var accepted = await PostAsync(family, $"{secondUrl}/Aceptar", secondUrl, new());
        var acceptedAgain = await PostAsync(family, $"{secondUrl}/Aceptar", secondUrl, new());
        var appointmentId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var start = DateTimeOffset.Parse(secondSlot);
        var agenda = await BodyAsync(await admin.GetAsync($"/Administracion/AgendaCitas?semana={CenterTime.Local(start):yyyy-MM-dd}"));
        var requestAfter = await BodyAsync(await family.GetAsync(secondUrl));

        Assert.DoesNotContain("Solicitar una cita", homeInDirect);
        Assert.Contains("Ahora mismo el centro no admite solicitudes", formInDirect);
        Assert.Contains("Solicitud previa", configuration);
        Assert.Contains("Solicitar una cita", homeInRequests);
        Assert.DoesNotContain("Reservar una cita", homeInRequests);
        Assert.Contains("Elige el motivo de la cita.", withoutReason);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas_solicitudes WHERE motivo_codigo = 'OTRO' AND residente_id = @residentId", new { residentId = Guid.Parse(residentId) }));
        Assert.Contains("Solicitud enviada.", created);
        Assert.Contains("Pendiente de gestión", created);
        Assert.Contains("Solicitud enviada.", createdAgain);
        Assert.Contains("ya tengas una solicitud abierta", secondOpen);
        Assert.Contains("Madre Solicitud Funcional", inbox);
        Assert.Contains("Residente Solicitud Funcional", inbox);
        Assert.Contains("Proponer un horario", inbox);
        Assert.Contains("Quiero hablar de los análisis (ficticio).", inbox);
        Assert.Contains("Martes · por la tarde", inbox);
        Assert.Contains("Elige el hueco que propones.", proposedWithoutSlot);
        Assert.Contains("Propuesta enviada.", proposed);
        // La ayuda y el aviso dicen que el hueco deja de estar reservado cuando la propuesta caduca, no cuando empieza la hora.
        Assert.Contains("hasta que la familia responda o la propuesta caduque: a las 48 horas de hacerla o 24 horas antes de la cita", proposePage);
        Assert.Contains("hasta que la familia responda o la propuesta caduque; la cita solo se confirma si la acepta.", proposed);
        Assert.Contains("profesional (interno): Dra. Ficticia Interna", inboxProposed);
        Assert.Contains("El centro te propone", proposalPage);
        Assert.Contains("Aceptar y confirmar la cita", proposalPage);
        Assert.Contains("Pedir otro horario", proposalPage);
        // El historial dice una sola vez quién lo hizo: «por el centro» lo pone la línea, no la etiqueta.
        Assert.Matches(@"Horario propuesto el \d{2}/\d{2}/\d{4} \d{2}:\d{2} por el centro", proposalPage);
        Assert.Contains("Horario propuesto el ", inboxProposed);
        Assert.DoesNotContain("Dra. Ficticia Interna", proposalPage);
        Assert.Contains("No escribas datos clínicos detallados; el equipo te llamará.", form);
        Assert.Contains("Responde antes del", proposalPage);
        Assert.Contains("si la familia no responde", inboxProposed);
        Assert.Contains("Tienes una propuesta de cita esperando tu respuesta.", residentWithProposal);
        Assert.Contains(requestUrl, residentWithProposal);
        Assert.Contains("Esta propuesta caducó el", expiredPage);
        Assert.DoesNotContain("Aceptar y confirmar la cita", expiredPage);
        Assert.Contains("Pedir otro horario", expiredPage);
        Assert.Contains("Caducó sin respuesta el", inboxExpired);
        Assert.Contains("Proponer un horario", inboxExpired);
        Assert.DoesNotContain("Tienes una propuesta de cita esperando tu respuesta.", residentAfterExpiry);
        Assert.Contains("Hemos avisado al centro de que necesitas otro horario", anotherTime);
        Assert.Contains("Pendiente de gestión", anotherTime);
        Assert.DoesNotContain("Aceptar y confirmar la cita", anotherTime);
        Assert.Contains("Escribe el motivo del cierre.", closeWithoutReason);
        Assert.Contains("Solicitud cerrada.", closed);
        Assert.Contains("Cerrada por el centro", closedFamily);
        Assert.Contains("El centro ha cerrado esta solicitud", closedFamily);
        Assert.Matches(@"Cerrada el \d{2}/\d{2}/\d{4} \d{2}:\d{2} por el centro", closedFamily);
        Assert.DoesNotContain("Motivo interno del cierre.", closedFamily);
        Assert.Contains("El centro te propone", secondProposal);
        Assert.Contains("Cita confirmada.", accepted);
        Assert.Contains("Cita confirmada.", acceptedAgain);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) }));
        Assert.Contains("Madre Solicitud Funcional", agenda);
        Assert.Contains(appointmentId.ToString(), agenda);
        Assert.Contains("Aceptaste la propuesta: la cita está confirmada.", requestAfter);
        Assert.DoesNotContain("Aceptar y confirmar la cita", requestAfter);
        Assert.DoesNotContain("Pedir otro horario", requestAfter);
    }

    [Fact]
    public async Task Baja_AvisaAntesDeLasSolicitudesQueCerraria_YLasCierraAlConfirmar_ConLaAppEntera()
    {
        // CJ (portal, cuarta tanda 1.1 B): la pantalla de baja dice cuántas citas se cancelarán y cuántas solicitudes se cerrarán, y la baja lo hace.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Citas Funcional", "Madre Baja Citas Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        var family = await LoginAsync(subject);
        var requestsUrl = $"/Familia/Residente/{linkId}/Solicitudes";
        await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "0", ["Servicio.Modo"] = "SolicitudPrevia", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        var dischargeUrl = $"/Administracion/DarDeBaja?residenteId={residentId}";
        var withoutLoad = await BodyAsync(await admin.GetAsync(dischargeUrl));
        var form = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));
        await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new()
        {
            ["Form.OperacionId"] = ExtractValue(form, "Form.OperacionId"), ["Form.Equipo"] = "Medico", ["Form.Modalidad"] = "Presencial",
            ["Form.Motivo"] = "Resultados", ["Form.Dias"] = "2", ["Form.ParteDelDia"] = "Tarde",
        });
        var requestId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.citas_solicitudes WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });

        var withLoad = await BodyAsync(await admin.GetAsync(dischargeUrl));
        var discharged = await PostAsync(admin, "/Administracion/DarDeBaja", dischargeUrl, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "AltaVoluntaria",
        });

        Assert.Contains("No tiene citas futuras ni solicitudes de cita abiertas", withoutLoad);
        Assert.DoesNotContain("La familia no recibe ningún aviso", withoutLoad);
        Assert.Contains("0 citas futuras y 1 solicitud abierta", Regex.Replace(withLoad, @"\s+", " "));
        Assert.Contains("La familia no recibe ningún aviso: avísala tú", withLoad);
        Assert.Contains("se ha dado de baja", discharged);
        Assert.Contains("Se cerró 1 solicitud de cita abierta.", discharged);
        Assert.Contains("La familia no recibe aviso: avísala tú.", discharged);
        Assert.Equal("CERRADA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas_solicitudes WHERE id = @requestId", new { requestId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.citas_solicitudes_cambios WHERE solicitud_id = @requestId AND causa_codigo = 'BAJA_RESIDENTE'", new { requestId }));
    }

    [Fact]
    public async Task InicioDeAdministracion_MuestraLoQueRequiereAtencion_SoloCifras_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var emptyHome = await BodyAsync(await admin.GetAsync("/Administracion"));
        var residentId = await CreateResidentAsync(admin, seed, "Residente Inicio Funcional", "Madre Inicio Funcional");

        // Un residente sin habitación y un familiar vinculado sin autorización abierta: dos cosas pendientes.
        var beforeAuthorization = await BodyAsync(await admin.GetAsync("/Administracion"));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        // En solicitud previa, la familia envía una solicitud: pasa a ser una solicitud de cita por gestionar.
        await PostAsync(admin, "/Administracion/Citas", "/Administracion/Citas", new()
        {
            ["Servicio.Version"] = "0", ["Servicio.Modo"] = "SolicitudPrevia", ["Servicio.AntelacionHoras"] = "1", ["Servicio.HorizonteDias"] = "30",
            ["Servicio.Modalidades"] = "MEDICO:PRESENCIAL",
        });
        var family = await LoginAsync(subject);
        var requestsUrl = $"/Familia/Residente/{linkId}/Solicitudes";
        var form = await BodyAsync(await family.GetAsync($"{requestsUrl}/Nueva"));
        await PostAsync(family, requestsUrl, $"{requestsUrl}/Nueva", new()
        {
            ["Form.OperacionId"] = ExtractValue(form, "Form.OperacionId"), ["Form.Equipo"] = "Medico", ["Form.Modalidad"] = "Presencial",
            ["Form.Motivo"] = "Resultados", ["Form.Comentario"] = "Texto de la familia que el inicio no debe enseñar.", ["Form.ParteDelDia"] = "Indiferente",
        });
        var afterRequest = await BodyAsync(await admin.GetAsync("/Administracion"));
        var pastAppointment = Guid.NewGuid();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.citas
                (id, centro_id, residente_id, vinculo_id, cuenta_id, equipo_codigo, modalidad_codigo, inicio_en, fin_en, estado_codigo, operacion_id, creada_en)
            SELECT @id, link.centro_id, link.residente_id, link.id, account.id, 'MEDICO', 'PRESENCIAL', DATEADD(DAY, -2, SYSUTCDATETIME()),
                   DATEADD(MINUTE, 30, DATEADD(DAY, -2, SYSUTCDATETIME())), 'CONFIRMADA', NEWID(), DATEADD(DAY, -3, SYSUTCDATETIME())
              FROM dbo.residentes_familiares link CROSS JOIN dbo.cuentas account
             WHERE link.id = @linkId AND account.sujeto_externo = @subject
            """, new { id = pastAppointment, linkId, subject });
        var withPastAppointment = await BodyAsync(await admin.GetAsync("/Administracion"));
        var agenda = await BodyAsync(await admin.GetAsync("/Administracion/AgendaCitas"));
        var finished = await PostAsync(admin, "/Administracion/FinalizarCita", "/Administracion/AgendaCitas", new() { ["citaId"] = pastAppointment.ToString() });
        var noRoomList = await BodyAsync(await admin.GetAsync("/Administracion/Residentes?atencion=UbicacionPendiente"));
        var expiredList = await BodyAsync(await admin.GetAsync("/Administracion/Residentes?atencion=AutorizacionCaducada"));
        var pendingList = await BodyAsync(await admin.GetAsync("/Administracion/Residentes?atencion=AutorizacionPendiente"));
        var nurseHome = await nurse.GetAsync("/Administracion");

        Assert.Contains("Requiere atención", emptyHome);
        Assert.Contains("No hay nada pendiente.", emptyHome);
        // Las cuentas que conviene revisar (CJ, tercera 4.4): la Enfermería de la semilla tiene su unidad, así que no sale.
        var review = await BodyAsync(await admin.GetAsync("/Administracion/Usuarios?revisar=true"));
        Assert.Contains("Solo las cuentas que conviene revisar", review);
        Assert.DoesNotContain(seed.Nurse, review);
        Assert.Contains("1 residente con la ubicación pendiente (sin habitación o sin cama)", beforeAuthorization);
        Assert.Contains("1 autorización de familiar pendiente de activar", beforeAuthorization);
        Assert.DoesNotContain("No hay nada pendiente.", beforeAuthorization);
        Assert.DoesNotContain("solicitud de cita por gestionar", beforeAuthorization);
        Assert.Contains("1 residente con la ubicación pendiente (sin habitación o sin cama)", afterRequest);
        Assert.Contains("atencion=UbicacionPendiente", WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion")));
        Assert.Contains("Residente Inicio Funcional", noRoomList);
        Assert.Contains("Sin habitación asignada", noRoomList);
        Assert.Contains("Ningún residente coincide", expiredList);
        Assert.Contains("Ningún residente coincide", pendingList);
        Assert.DoesNotContain("pendiente de activar", afterRequest);
        Assert.Contains("1 solicitud de cita por gestionar", afterRequest);
        Assert.Contains("Citas confirmadas: 0 hoy y 0 en los próximos 7 días", afterRequest);
        // Solo cifras: ni el nombre del residente ni lo que escribió la familia salen en el inicio.
        Assert.DoesNotContain("Residente Inicio Funcional", afterRequest);
        Assert.DoesNotContain("Texto de la familia", afterRequest);
        // CJ, portal 5.8: la cita pasada sin finalizar sale en el inicio y arriba de la agenda, de cualquier semana, hasta que se finaliza.
        Assert.DoesNotContain("cita pasada sin cerrar", afterRequest);
        Assert.Contains("1 cita pasada sin cerrar", withPastAppointment);
        Assert.Contains("AgendaCitas#sin-cerrar", withPastAppointment);
        var unclosed = Regex.Match(agenda, "id=\"sin-cerrar\".*?</section>", RegexOptions.Singleline).Value;
        Assert.Contains("Citas pasadas sin cerrar", unclosed);
        Assert.Contains("Residente Inicio Funcional", unclosed);
        Assert.Contains(pastAppointment.ToString(), unclosed);
        Assert.DoesNotContain("Citas pasadas sin cerrar", finished);
        Assert.Equal("FINALIZADA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.citas WHERE id = @pastAppointment", new { pastAppointment }));
        Assert.Contains(">Inicio</h1>", await BodyAsync(nurseHome));
        Assert.DoesNotContain("Requiere atención", await BodyAsync(nurseHome));
    }

    /// <summary>Un ingreso hospitalario (CJ, 2026-12-19 y 2026-12-26): la familia sigue leyendo lo publicado, sin citas y sin que el portal diga por qué, y a los 30
    /// días deja de verlo y lo avisa el Inicio de Administración.</summary>
    [Fact]
    public async Task DuranteUnIngreso_LaFamiliaLeeSinCitasYSinSaberElMotivo_YALos30DiasSeCortaYLoVeAdministracion_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        async Task<(string ResidentId, Guid LinkId, string Subject, Guid Communication)> WithFamilyAsync(string name)
        {
            var residentId = await CreateResidentAsync(admin, seed, name, "Hija de " + name);
            var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
            var subject = $"familia-{Guid.NewGuid():N}"[..20];
            var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
            await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
            foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
            {
                await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
                {
                    ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
                });
            }

            var now = DateTime.UtcNow;
            return (residentId, linkId, subject, await AddCommunicationAsync(nurse, seed.Nurse, residentId, "Ha merendado con su grupo.", now.AddHours(-30), now.AddHours(-5)));
        }

        // La fecha de una suspensión no se puede cambiar después: se inserta ya con la que toca.
        Task SuspendAsync(string residentId, int daysAgo) => connection.ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            SELECT NEWID(), @residentId, @CenterId, @UnitId, cuenta_id, DATEADD(MINUTE, -1, DATEADD(DAY, -@daysAgo, SYSUTCDATETIME())) FROM dbo.ambitos_perfil WHERE id = @ScopeId
            """, new { residentId = Guid.Parse(residentId), daysAgo, seed.CenterId, seed.UnitId, seed.ScopeId });

        var recent = await WithFamilyAsync("Residente Reciente Portal");
        var longer = await WithFamilyAsync("Residente Treinta Portal");
        const string longLink = "Residentes?atencion=IngresoLargo";
        await SuspendAsync(recent.ResidentId, 5);
        var adminBefore = await BodyAsync(await admin.GetAsync("/Administracion"));
        await SuspendAsync(longer.ResidentId, 30);

        // La comprobación de citas fuera del centro falla a propósito: durante el ingreso ni se pregunta, así que no sale su aviso.
        var family = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IFamilyExternalAppointments>(services, nameof(IFamilyExternalAppointments.IsAvailableAsync)))).CreateClient();
        var url = $"/Familia/Residente/{recent.LinkId}";
        // Con un solo residente, entrar lleva directamente a su pantalla: es la primera visita.
        var first = await BodyAsync(await SesionTests.PostLoginAsync(family, recent.Subject));
        const string noAppointments = "En este momento no puedes ver ni pedir citas en el portal, ni te llegan avisos por correo sobre ellas. Si tenías alguna cita o necesitas algo, llama por teléfono al centro.";
        var page = await BodyAsync(await family.GetAsync(url));
        var list = await BodyAsync(await family.GetAsync("/Familia?elegir=true"));
        var detail = await BodyAsync(await family.GetAsync($"{url}/Comunicado/{recent.Communication}"));

        // La primera vez hay una novedad nueva; la segunda, ya leída, la frase dice además que no hay ninguna.
        Assert.Contains("Hay 1 novedad nueva", first);
        Assert.Contains(noAppointments, first);
        Assert.DoesNotContain("Sin novedades nuevas", first);
        Assert.Contains("Ha merendado con su grupo.", page);
        Assert.Contains("Sin novedades nuevas por ahora. " + noAppointments, page);
        Assert.DoesNotContain("Citas con el equipo asistencial", page);
        Assert.DoesNotContain("No se ha podido comprobar", page);
        Assert.Contains("Residente Reciente Portal", list);
        Assert.Contains("Ha merendado con su grupo.", detail);
        foreach (var body in new[] { first, page, list, detail })
        {
            // El motivo es un dato de salud: ni una palabra que lo dé a entender.
            Assert.DoesNotMatch("(?i)hospital|ingres[oa]|suspen", Regex.Match(body, "<main.*?</main>", RegexOptions.Singleline).Value);
        }

        // Las citas tampoco se abren por su dirección directa.
        foreach (var address in new[] { "Citas", "Citas/Nueva", "Solicitudes/Nueva" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await family.GetAsync($"{url}/{address}")).StatusCode);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync($"{url}/CitasFuera")).StatusCode);

        // A los 30 días, la familia deja de verlo y Administración lo encuentra en su Inicio y en la lista.
        var cut = await LoginAsync(longer.Subject);
        Assert.Contains("Ahora no tienes acceso a ningún residente", await BodyAsync(await cut.GetAsync("/Familia")));
        Assert.Equal(HttpStatusCode.Forbidden, (await cut.GetAsync($"/Familia/Residente/{longer.LinkId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await cut.GetAsync($"/Familia/Residente/{longer.LinkId}/Comunicado/{longer.Communication}")).StatusCode);
        Assert.DoesNotContain(longLink, adminBefore);
        var adminHome = await BodyAsync(await admin.GetAsync("/Administracion"));
        Assert.Contains(longLink, adminHome);
        Assert.Contains("1 residente suspendido por un ingreso desde hace 30 días o más: comprueba si sigue en el hospital (si su familia tenía acceso al portal, ya no lo ve)", adminHome);
        var longList = await BodyAsync(await admin.GetAsync($"/Administracion/{longLink}"));
        Assert.Contains("Suspendido por un ingreso desde hace 30 días o más", longList);
        Assert.Contains("Residente Treinta Portal", longList);
        Assert.DoesNotContain("Residente Reciente Portal", longList);
    }

    /// <summary>Antes de suspender, Administración lee qué verá la familia.</summary>
    [Fact]
    public async Task SuspenderResidente_DiceQueLaFamiliaSigueLeyendo30Dias_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspender Familia", "Hija Suspender Familia");

        var page = Regex.Replace(await BodyAsync(await admin.GetAsync($"/Administracion/Suspender?residenteId={residentId}")), "\\s+", " ");

        Assert.Contains("La familia con acceso al Portal Familiar sigue leyendo las novedades durante 30 días, sin citas ni avisos por correo sobre ellas.", page);
        Assert.Contains("El portal no le dice que está ingresado. Después deja de verlo hasta que lo reanudes.", page);
        Assert.Contains("si alguno deja de ser cierto, Administración o Dirección Clínica pueden corregirlo o retirarlo cuando esté publicado.", page);
    }

    [Fact]
    public async Task PortalFamiliar_ConUnPerfilProfesional_NoEntraEnBucleDeRedirecciones_ConLaAppEntera()
    {
        // Un perfil que no es familiar y tiene un solo ámbito: ProfileScope/Select lo vuelve a seleccionar y lo devolvía a la misma ruta de /Familia, en bucle.
        var seed = await SeedAsync();
        var linkId = Guid.NewGuid();
        foreach (var subject in new[] { seed.Nurse, seed.Admin })
        {
            var professional = await LoginAsync(subject);
            foreach (var url in new[] { "/Familia", $"/Familia/Residente/{linkId}", $"/Familia/Residente/{linkId}/Citas", $"/Familia/Residente/{linkId}/Citas/Nueva" })
            {
                var response = await professional.GetAsync(url);
                var body = await BodyAsync(response);
                Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
                Assert.Contains("Esta sección es del Portal Familiar", body);
                Assert.Contains("Cambiar de ámbito", body);
                Assert.DoesNotContain("Volver a mis residentes", body);
            }
        }
    }

    [Fact]
    public async Task Familia_NoAlcanzaNingunaPantallaDelPersonal_ConLaAppEntera()
    {
        // Barrido: con la sesión de una familiar (con acceso a su residente), ninguna ruta GET de los demás controladores devuelve el residente
        // ajeno ni el texto clínico de los eventos. El personal comprueba el perfil en cada caso de uso; esto cubre que ninguna lo olvide.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Propio Barrido", "Familiar Barrido");
        var foreignResidentId = await CreateResidentAsync(admin, seed, "Residente Ajeno Barrido", "Familiar Ajeno Barrido");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var now = DateTime.UtcNow;
        var communicationId = await AddCommunicationAsync(nurse, seed.Nurse, foreignResidentId, "Comunicado ajeno del barrido.", now.AddHours(-30), now.AddHours(-5));
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId = Guid.Parse(foreignResidentId) });
        var subject = $"barrido-{Guid.NewGuid():N}"[..20];
        var url = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", url, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        await PostAsync(admin, "/Administracion/AutorizacionFamiliar", url, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "0", ["Form.Cambio"] = "Abrir",
        });
        await PostAsync(admin, "/Administracion/AutorizacionFamiliar", url, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = "1", ["Form.Cambio"] = "Activar",
        });

        var family = await LoginAsync(subject);
        Assert.Contains("Residente Propio Barrido", await BodyAsync(await family.GetAsync("/Familia")));
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["residenteId"] = foreignResidentId, ["eventoId"] = eventId.ToString(), ["comunicadoId"] = communicationId.ToString(), ["vinculoId"] = linkId.ToString(),
            ["id"] = foreignResidentId, ["residentId"] = foreignResidentId,
        };
        var skipped = new[] { "PortalFamiliar", "Home", "ProfileScope", "AccesoCj" };
        var routes = factory.Services.GetRequiredService<IActionDescriptorCollectionProvider>().ActionDescriptors.Items
            .OfType<ControllerActionDescriptor>()
            .Where(a => !skipped.Contains(a.ControllerName))
            .Where(a => a.ActionConstraints?.OfType<HttpMethodActionConstraint>().All(c => c.HttpMethods.Contains("GET")) ?? true)
            .Select(a => (a.ControllerName, a.ActionName, Parameters: a.Parameters.Where(p => p.ParameterType == typeof(Guid) || p.ParameterType == typeof(Guid?)).Select(p => p.Name).ToList()))
            .ToList();

        var visited = 0;
        foreach (var (controller, action, parameters) in routes)
        {
            var query = string.Join("&", parameters.Select(p => $"{p}={(values.TryGetValue(p, out var value) ? value : Guid.NewGuid().ToString())}"));
            var response = await family.GetAsync($"/{controller}/{action}" + (query.Length > 0 ? "?" + query : ""));
            var body = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            visited++;
            Assert.DoesNotContain("Residente Ajeno Barrido", body);
            Assert.DoesNotContain("Comunicado ajeno del barrido.", body);
            Assert.DoesNotContain(Observation, body);
            Assert.False(response.StatusCode == HttpStatusCode.InternalServerError, $"{controller}/{action}?{query} dio un 500 a la familia: {body[..Math.Min(body.Length, 600)]}");
        }

        Assert.True(visited > 50, $"El barrido solo visitó {visited} rutas.");
    }

    /// <summary>Citas externas para la familia (script 0104; PR 5), de punta a punta por HTTP: con el centro apagado la familia no ve nada ni por la dirección directa; Administración abre con las tres
    /// confirmaciones; la familia ve cada nivel como toca (la especialidad de «sin especialidad» y todo lo oculto no salen en ningún HTML); Enfermería sin el permiso de gestionar citas restringe a
    /// la familia de un residente; y al cerrar, todo vuelve a 404. Nombres, lugares y especialidades inventados.</summary>
    [Fact]
    public async Task CitasExternasParaLaFamilia_InterruptoresNivelesYCortes_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Cita Familia Funcional", "Hija Cita Familia Funcional");
        var foreignResidentId = await CreateResidentAsync(admin, seed, "Residente Ajeno Cita Familia", "Otra Familia Cita");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var foreignLinkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(foreignResidentId) });
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        string Day(int offset) => ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(offset).ToString("yyyy-MM-dd");
        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        async Task<Guid> RegisterAsync(int offset, string specialty, string place, string visibility)
        {
            var page = await admin.GetStringAsync(nueva);
            var response = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
                ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = Day(offset), ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = specialty, ["Form.Lugar"] = place,
                ["Form.TransporteModo"] = "SIN_DETERMINAR", ["Form.AcompananteModo"] = "SIN_DETERMINAR", ["Form.Visibilidad"] = visibility,
            }));
            return Guid.Parse(Regex.Match(response.RequestMessage!.RequestUri!.PathAndQuery, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value);
        }

        var visible = await RegisterAsync(3, "CARDIOLOGIA", "Hospital Visible Prueba", "VISIBLE");
        var withoutSpecialty = await RegisterAsync(4, "NEUROLOGIA", "Hospital Sin Especialidad Prueba", "SIN_ESPECIALIDAD");
        var hidden = await RegisterAsync(5, "ONCOLOGIA", "Lugar Oculto Reconocible", "OCULTA");
        var family = await LoginAsync(subject);
        var home = $"/Familia/Residente/{linkId}";

        // 1. Centro apagado: ni el enlace, ni la lista, ni el mes, ni una cita por su dirección directa. Es el mismo 404 que con una cita ajena o inexistente.
        Assert.DoesNotContain("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        foreach (var url in new[] { $"{home}/CitasFuera", $"{home}/CitasFuera/Mes", $"{home}/CitasFuera/{visible}", $"{home}/CitasFuera/{Guid.NewGuid()}", $"/Familia/Residente/{foreignLinkId}/CitasFuera" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync(url)).StatusCode);
        }

        // 2. Solo Administración abre, y con las tres confirmaciones; el recuento sale antes de abrir.
        var settingsUrl = "/CitasExternas/AjustesFamilia";
        var settings = await BodyAsync(await admin.GetAsync(settingsUrl));
        Assert.Contains("Ahora las familias no ven las citas externas.", settings);
        Assert.Contains("se verían 2 citas abiertas", settings);
        Assert.Contains("1 con especialidad y 1 sin especialidad", settings);
        var nurseSettings = await BodyAsync(await nurse.GetAsync(settingsUrl));
        Assert.Contains("Los ajustes de lo que ve la familia los cambia Administración.", nurseSettings);
        // Un POST directo de Enfermería al interruptor del centro no cambia nada, aunque lleve las tres confirmaciones.
        var nurseToken = ExtractValue(await nurse.GetStringAsync($"/CitasExternas/FamiliaResidente?residenteId={residentId}"), "__RequestVerificationToken");
        var nurseDirect = await nurse.PostAsync(settingsUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = nurseToken, ["version"] = "0", ["encender"] = "true", ["informada"] = "true", ["voluntad"] = "true", ["eipd"] = "true",
        }));
        Assert.Contains("Los ajustes de lo que ve la familia los cambia Administración.", await BodyAsync(nurseDirect));
        Assert.DoesNotContain("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        var withoutConfirmations = await PostAsync(admin, settingsUrl, settingsUrl, new() { ["version"] = "0", ["encender"] = "true", ["informada"] = "true", ["voluntad"] = "true" });
        Assert.Contains("Para abrir las citas externas a las familias tienes que marcar las tres confirmaciones.", withoutConfirmations);
        Assert.DoesNotContain("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        var opened = await PostAsync(admin, settingsUrl, settingsUrl, new()
        {
            ["version"] = "0", ["encender"] = "true", ["informada"] = "true", ["voluntad"] = "true", ["eipd"] = "true",
        });
        Assert.Contains("Las familias ya pueden ver las citas externas.", opened);
        var stale = await PostAsync(admin, settingsUrl, settingsUrl, new() { ["version"] = "0", ["encender"] = "false" });
        Assert.Contains("Otra persona ha cambiado esto mientras lo mirabas.", stale);

        // 3. La familia ve cada nivel como toca, sin caché y sin datos de la cita en el título de la pestaña.
        Assert.Contains("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        var listResponse = await family.GetAsync($"{home}/CitasFuera");
        var list = await BodyAsync(listResponse);
        Assert.Equal(HttpStatusCode.OK, listResponse.StatusCode);
        Assert.Contains("no-store", listResponse.Headers.CacheControl?.ToString());
        Assert.Contains("Hospital Visible Prueba", list);
        Assert.Contains("Consulta fuera del centro: Cardiología", list);
        Assert.Contains("Hospital Sin Especialidad Prueba", list);
        Assert.DoesNotContain("Neurología", list);
        Assert.DoesNotContain("Oncología", list);
        Assert.DoesNotContain("Lugar Oculto Reconocible", list);
        Assert.DoesNotContain("Residente Ajeno Cita Familia", list);
        Assert.DoesNotContain("Me encargo yo", list);
        var title = Regex.Match(list, "<title>.*?</title>", RegexOptions.Singleline).Value;
        Assert.Contains("Citas fuera del centro", title);
        Assert.DoesNotContain("Hospital", title);
        Assert.DoesNotContain("Cardiología", title);
        var detailResponse = await family.GetAsync($"{home}/CitasFuera/{visible}");
        var detail = await BodyAsync(detailResponse);
        Assert.Contains("no-store", detailResponse.Headers.CacheControl?.ToString());
        Assert.Contains("Cardiología", detail);
        Assert.Contains("Esta información la ve quien está autorizado a acompañar a Residente Cita Familia Funcional", detail);
        Assert.DoesNotContain("Me encargo yo", detail);
        Assert.DoesNotContain("No puedo", detail);
        var noSpecialtyDetail = await BodyAsync(await family.GetAsync($"{home}/CitasFuera/{withoutSpecialty}"));
        Assert.Contains("Hospital Sin Especialidad Prueba", noSpecialtyDetail);
        Assert.DoesNotContain("Neurología", noSpecialtyDetail);
        Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync($"{home}/CitasFuera/{hidden}")).StatusCode);
        // El mes de la primera cita (a final de mes caería en el siguiente): se pide por su año y su mes.
        var firstDay = DateOnly.ParseExact(Day(3), "yyyy-MM-dd");
        var month = await BodyAsync(await family.GetAsync($"{home}/CitasFuera/Mes?anio={firstDay.Year}&mes={firstDay.Month}"));
        Assert.Contains("Hay una cita ese día", month);
        Assert.DoesNotContain("Hospital Visible Prueba", month);
        Assert.DoesNotContain("Cardiología", month);

        // 4. Enfermería, sin el permiso de gestionar citas, restringe a la familia de ese residente; el enlace y las citas desaparecen en el acto.
        var residentUrl = $"/CitasExternas/FamiliaResidente?residenteId={residentId}";
        Assert.DoesNotContain("name=\"Form.Fecha\"", await BodyAsync(await nurse.GetAsync(nueva)));
        var residentPage = await BodyAsync(await nurse.GetAsync(residentUrl));
        Assert.Contains("La familia de esta persona ve sus citas externas", residentPage);
        Assert.Contains("Que su familia no vea las citas externas", residentPage);
        var restricted = await PostAsync(nurse, "/CitasExternas/FamiliaResidente", residentUrl, new() { ["residenteId"] = residentId, ["version"] = "0", ["restringir"] = "true" });
        Assert.Contains("La familia ya no ve las citas externas de esta persona.", restricted);
        Assert.DoesNotContain("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        foreach (var url in new[] { $"{home}/CitasFuera", $"{home}/CitasFuera/Mes", $"{home}/CitasFuera/{visible}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync(url)).StatusCode);
        }
        var staleRestriction = await PostAsync(nurse, "/CitasExternas/FamiliaResidente", residentUrl, new() { ["residenteId"] = residentId, ["version"] = "0", ["restringir"] = "true" });
        Assert.Contains("Otra persona ha cambiado esto mientras lo mirabas.", staleRestriction);

        // 5. Quitar la restricción enseña antes cuántas citas se abrirían; Administración lo hace y la familia vuelve a verlas.
        var restrictedPage = Regex.Replace(await BodyAsync(await admin.GetAsync(residentUrl)), "\\s+", " ");
        Assert.Contains("La familia de esta persona no ve sus citas externas.", restrictedPage);
        Assert.Contains("la familia verá 2 citas abiertas", restrictedPage);
        var released = await PostAsync(admin, "/CitasExternas/FamiliaResidente", residentUrl, new() { ["residenteId"] = residentId, ["version"] = "1", ["restringir"] = "false" });
        Assert.Contains("La familia vuelve a ver las citas externas de esta persona.", released);
        Assert.Contains("Hospital Visible Prueba", await BodyAsync(await family.GetAsync($"{home}/CitasFuera")));

        // 6. Al cerrar el centro, todo vuelve a 404; y el formulario del personal ya no dice que la familia no ve nada, y avisa del lugar y qué preparar.
        var closed = await PostAsync(admin, settingsUrl, settingsUrl, new() { ["version"] = "1", ["encender"] = "false" });
        Assert.Contains("Las familias ya no ven las citas externas.", closed);
        Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync($"{home}/CitasFuera")).StatusCode);
        Assert.DoesNotContain("Citas fuera del centro", await BodyAsync(await family.GetAsync(home)));
        var form = await BodyAsync(await admin.GetAsync(nueva));
        Assert.DoesNotContain("La familia aún no ve", form);
        Assert.Contains("no escribas ahí la especialidad", form);
    }

    /// <summary>La familia actúa (script 0105; PR 6), de punta a punta por HTTP: «Me encargo yo», «Ya no puedo» y «No puedo» desde el detalle de la cita; el personal ve el nombre y lo marca como «ofrecido, sin confirmar»;
    /// otra persona recibe el aviso de que ya lo tiene alguien; los avisos por correo del centro los enciende solo Administración, y la baja de una persona es suya. Datos inventados.</summary>
    [Fact]
    public async Task LaFamiliaActua_MeEncargoYoYNoPuedo_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.Admin);
        var nurse = await LoginAsync(seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Actua Funcional", "Hija Actua Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorizationUrl, new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorizationUrl, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        string Day(int offset) => ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(offset).ToString("yyyy-MM-dd");
        var page = await admin.GetStringAsync($"/CitasExternas/Nueva?residenteId={residentId}");
        var created = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = Day(3), ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = "CARDIOLOGIA", ["Form.Lugar"] = "Hospital Actua Prueba",
            ["Form.TransporteModo"] = "FAMILIA", ["Form.AcompananteModo"] = "FAMILIAR", ["Form.Visibilidad"] = "VISIBLE",
        }));
        var appointmentId = Guid.Parse(Regex.Match(created.RequestMessage!.RequestUri!.PathAndQuery, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value);
        var settingsUrl = "/CitasExternas/AjustesFamilia";
        await PostAsync(admin, settingsUrl, settingsUrl, new() { ["version"] = "0", ["encender"] = "true", ["informada"] = "true", ["voluntad"] = "true", ["eipd"] = "true" });

        var family = await LoginAsync(subject);
        var detail = $"/Familia/Residente/{linkId}/CitasFuera/{appointmentId}";
        var action = $"{detail}/Accion";

        // 1. El detalle ofrece los botones y dice, antes de pulsar, qué verán el personal y la familia.
        var before = await BodyAsync(await family.GetAsync(detail));
        Assert.Contains("Me encargo yo del transporte", before);
        Assert.Contains("Me encargo yo del acompañamiento", before);
        Assert.Contains("el personal del centro verá tu nombre. Otros familiares solo verán que lo hará un familiar.", before);
        Assert.DoesNotContain("el centro se pondrá en contacto contigo", before);
        Assert.Contains("No puedo", before);

        // 2. Me encargo yo: queda anotado, sin tocar lo que el personal confirma.
        var taken = await PostAsync(family, action, detail, new() { ["ambito"] = "Transporte", ["accion"] = "Take" });
        Assert.Contains("Anotado: te encargas del transporte.", taken);
        Assert.Contains("te encargas tú, pendiente de confirmar por el centro", taken);
        Assert.Contains("Ya no puedo encargarme del transporte", taken);
        Assert.DoesNotContain("Me encargo yo del transporte", taken);

        // 3. El personal con permiso ve el nombre y que está sin confirmar; Enfermería, sin el permiso de citas, ve «un familiar».
        var staffView = await BodyAsync(await admin.GetAsync($"/CitasExternas/Ver/{appointmentId}"));
        Assert.Contains("Lo que ha ofrecido la familia", staffView);
        Assert.Contains("Ofrecido, sin confirmar", staffView);
        Assert.Contains("Hija Actua Funcional", staffView);
        var nurseView = await BodyAsync(await nurse.GetAsync($"/CitasExternas/Ver/{appointmentId}"));
        Assert.DoesNotContain("Hija Actua Funcional", nurseView);
        Assert.Contains("un familiar", nurseView);

        // 4. Una acción mal formada o de otro vínculo es el mismo 404; no cambia nada.
        Assert.Equal(HttpStatusCode.NotFound, (await PostRawAsync(family, action, detail, new() { ["ambito"] = "Transporte", ["accion"] = "Cualquiera" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostRawAsync(family, $"/Familia/Residente/{Guid.NewGuid()}/CitasFuera/{appointmentId}/Accion", detail, new() { ["ambito"] = "Transporte", ["accion"] = "Release" })).StatusCode);

        // 5. Ya no puedo, y luego No puedo (y volver atrás): el personal solo cuenta, sin nombre.
        Assert.Contains("Anotado: ya no te encargas del transporte.", await PostAsync(family, action, detail, new() { ["ambito"] = "Transporte", ["accion"] = "Release" }));
        var refused = await PostAsync(family, action, detail, new() { ["accion"] = "Refuse" });
        Assert.Contains("Anotado: has dicho que no puedes.", refused);
        Assert.Contains("Quitar el «No puedo»", refused);
        var staffAfter = await BodyAsync(await admin.GetAsync($"/CitasExternas/Ver/{appointmentId}"));
        Assert.Contains("1 persona de la familia ha dicho que no puede.", staffAfter);
        Assert.Contains("Anotado: vuelves a estar disponible.", await PostAsync(family, action, detail, new() { ["accion"] = "UndoRefuse" }));

        // 6. Los avisos por correo los enciende solo Administración, con confirmación; la baja de una persona también.
        var mailUrl = "/CitasExternas/AjustesCorreo";
        var residentUrl = $"/CitasExternas/FamiliaResidente?residenteId={residentId}";
        var nurseMail = await nurse.PostAsync(mailUrl, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await nurse.GetStringAsync(residentUrl), "__RequestVerificationToken"), ["version"] = "0", ["encender"] = "true", ["informada"] = "true",
        }));
        Assert.Contains("Los ajustes de lo que ve la familia los cambia Administración.", await BodyAsync(nurseMail));
        Assert.Contains("tienes que marcar la confirmación", await PostAsync(admin, mailUrl, settingsUrl, new() { ["version"] = "0", ["encender"] = "true" }));
        var enabled = await PostAsync(admin, mailUrl, settingsUrl, new() { ["version"] = "0", ["encender"] = "true", ["informada"] = "true" });
        Assert.Contains("Los avisos por correo de citas externas quedan encendidos.", enabled);
        Assert.Contains("Ahora las familias reciben los avisos por correo de las citas externas.", enabled);

        var familyId = await connection.ExecuteScalarAsync<Guid>("SELECT familiar_id FROM dbo.residentes_familiares WHERE id = @linkId", new { linkId });
        var members = await BodyAsync(await admin.GetAsync(residentUrl));
        Assert.Contains("Hija Actua Funcional", members);
        var optedOut = await PostAsync(admin, "/CitasExternas/FamiliaCorreo", residentUrl, new() { ["residenteId"] = residentId, ["familiarId"] = familyId.ToString(), ["version"] = "0", ["baja"] = "true" });
        Assert.Contains("Esa persona deja de recibir los avisos por correo de citas externas.", optedOut);
        Assert.Contains("Dada de baja de los avisos", optedOut);
        Assert.DoesNotContain("Avisos por correo de las personas de la familia", await BodyAsync(await nurse.GetAsync(residentUrl)));

        // 7. Con la familia del residente restringida, los botones y la acción desaparecen (404).
        await PostAsync(admin, "/CitasExternas/FamiliaResidente", residentUrl, new() { ["residenteId"] = residentId, ["version"] = "0", ["restringir"] = "true" });
        Assert.Equal(HttpStatusCode.NotFound, (await family.GetAsync(detail)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostRawAsync(family, action, $"/Familia/Residente/{linkId}", new() { ["ambito"] = "Transporte", ["accion"] = "Take" })).StatusCode);
    }

    private static async Task<HttpResponseMessage> PostRawAsync(HttpClient client, string url, string pageUrl, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync(pageUrl), "__RequestVerificationToken");
        return await client.PostAsync(url, new FormUrlEncodedContent(fields));
    }
}
