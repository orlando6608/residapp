using System.Net;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Infrastructure.Persistence;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>Cierre de los episodios al suspender por un ingreso hospitalario, por HTTP (CJ, 2026-12-19, 2.1; Orlando, 2026-12-20 y 2026-12-22; script 0142;
/// dpo-residapp, 2026-12-22): Administración ve cuántos episodios se cierran, sin su contenido, y lo confirma con una casilla; Enfermería y Medicina lo ven en
/// su Inicio y en cada episodio, cerrado por el sistema y no por quien suspendió. Cada lectura nueva, fallando, lo dice en vez de enseñarse como «no hay». Y
/// quién cerró se dice igual en el detalle, el historial y la línea temporal, también en el cierre por fallecimiento y en el excepcional de Dirección Clínica.</summary>
public class CierreAlSuspenderPagesTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    public void Dispose() => factory.DisposeCopies();

    private const string Observation = "Tos desde la mañana (cierre al suspender funcional).";
    private const string IndicationText = "Control de SpO2 cada 4 horas (cierre al suspender funcional).";
    private const string Notice = "Episodios cerrados al suspender por un ingreso hospitalario";
    private const string ClosedBySuspension = "Cerrado por el sistema al suspender la atención del residente por un ingreso hospitalario";

    internal sealed record Seed(
        string Admin, Guid AdminScope, Guid CenterId, Guid UnitId, string Nurse, string Doctor, string Direction, string Dual, Guid DualAdminScope,
        Guid DualNurseScope);

    internal static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    internal static async Task<string> BodyAsync(HttpResponseMessage response) =>
        WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()).ReplaceLineEndings(" ");

    internal static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, string subject)
    {
        var client = app.CreateClient();
        (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>Envía el formulario de pageUrl a url con su token antiforgery; sigue la redirección y devuelve la página final.</summary>
    internal static async Task<string> PostAsync(HttpClient client, string url, string pageUrl, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pageUrl);
        fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
        return await BodyAsync(await client.PostAsync(url, new FormUrlEncodedContent(fields)));
    }

    internal static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, parameters) ?? throw new InvalidOperationException("Sin resultado.");
    }

    /// <summary>Un centro con una unidad y, en ella, Administración, Enfermería, Medicina, Dirección Clínica y una cuenta con Administración y Enfermería.</summary>
    internal static async Task<Seed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var (adminId, nurseId, doctorId, directionId, dualId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (adminScope, nurseScope, doctorScope, directionScope) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (dualAdminScope, dualNurseScope) = (Guid.NewGuid(), Guid.NewGuid());
        var centerId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en)
            VALUES (@adminId, @admin, 'ACTIVE', @now), (@nurseId, @nurse, 'ACTIVE', @now), (@doctorId, @doctor, 'ACTIVE', @now),
                   (@directionId, @direction, 'ACTIVE', @now), (@dualId, @dual, 'ACTIVE', @now);
            INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@centerId, @code, @code, 'ACTIVE', @now);
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'RESIDENCIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unitId, @centerId, @code, @code, 'ACTIVE', @now, N'RESIDENCIA');
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@adminScope, @adminId, @centerId, 'ADMINISTRACION', 'ACTIVE', @now, @adminId),
                   (@nurseScope, @nurseId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @adminId),
                   (@doctorScope, @doctorId, @centerId, 'MEDICINA', 'ACTIVE', @now, @adminId),
                   (@directionScope, @directionId, @centerId, 'DIRECCION_CLINICA', 'ACTIVE', @now, @adminId),
                   (@dualAdminScope, @dualId, @centerId, 'ADMINISTRACION', 'ACTIVE', @now, @adminId),
                   (@dualNurseScope, @dualId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @adminId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), scope_id, @centerId, @unitId, @now, @adminId
              FROM (VALUES (@adminScope), (@nurseScope), (@doctorScope), (@directionScope), (@dualAdminScope), (@dualNurseScope)) AS s (scope_id);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @directionScope, @centerId, 'CLINICAL_DETAIL_READ', @now, @adminId);
            """, new
        {
            adminId, nurseId, doctorId, directionId, dualId, admin = $"susp-adm-{suffix}", nurse = $"susp-enf-{suffix}", doctor = $"susp-med-{suffix}",
            direction = $"susp-dir-{suffix}", dual = $"susp-dos-{suffix}", centerId, unitId, adminScope, nurseScope, doctorScope, directionScope,
            dualAdminScope, dualNurseScope, code = $"SUSP-{suffix}",
        });
        return new Seed($"susp-adm-{suffix}", adminScope, centerId, unitId, $"susp-enf-{suffix}", $"susp-med-{suffix}", $"susp-dir-{suffix}",
            $"susp-dos-{suffix}", dualAdminScope, dualNurseScope);
    }

    internal static async Task<string> CreateResidentAsync(HttpClient admin, Seed seed, string name)
    {
        var page = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(page, "OperacionId"),
            ["AmbitoPerfilId"] = seed.AdminScope.ToString(), ["CentroId"] = seed.CenterId.ToString(), ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = name, ["FechaNacimiento"] = "1938-02-20", ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Hija " + name, ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456",
            ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        return Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
    }

    /// <summary>Un evento propio registrado en la app por Enfermería; devuelve su id.</summary>
    internal static async Task<Guid> RegisterEventAsync(HttpClient nurse, string residentId)
    {
        var page = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Observacion"] = Observation, ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();
        return await ScalarAsync<Guid>(
            "SELECT TOP (1) id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId ORDER BY recibido_en DESC", new { residentId = Guid.Parse(residentId) });
    }

    /// <summary>Un evento que Enfermería valora y escala, y en el que Medicina, tras valorarlo, deja una indicación sin leer.</summary>
    private static async Task<Guid> EscalatedWithIndicationAsync(HttpClient nurse, HttpClient doctor, string residentId)
    {
        var eventId = await RegisterEventAsync(nurse, residentId);
        async Task<string> RevisionAsync() =>
            (await ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId })).ToString();
        async Task StepAsync(HttpClient client, string area, string action, Dictionary<string, string> fields)
        {
            fields["Form.EventoId"] = eventId.ToString();
            fields["Form.Revision"] = await RevisionAsync();
            await PostAsync(client, $"/{area}/{action}", $"/{area}/{action}?eventoId={eventId}", fields);
        }

        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", $"/Enfermeria/DetalleCambio?eventoId={eventId}",
            new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await StepAsync(nurse, "Enfermeria", "Valoracion", new() { ["Form.Hallazgos"] = "Crepitantes en base derecha." });
        await StepAsync(nurse, "Enfermeria", "Escalar", new() { ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia." });
        await PostAsync(doctor, "/Medicina/EmpezarValoracion", $"/Medicina/Escalado?eventoId={eventId}",
            new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await StepAsync(doctor, "Medicina", "Valoracion", new()
        {
            ["Form.HallazgosExploracion"] = "Crepitantes bibasales.", ["Form.Valoracion"] = "Posible infección respiratoria.",
            ["Form.Actuaciones"] = "Se solicita radiografía.",
        });
        await StepAsync(doctor, "Medicina", "Indicacion", new() { ["Form.Texto"] = IndicationText, ["Form.Criterio"] = "Si baja de 90 %, avisar." });
        Assert.Equal("CON_INDICACION_PENDIENTE", await ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        return eventId;
    }

    private static async Task<string> SuspendAsync(HttpClient admin, string residentId, bool confirm)
    {
        var pageUrl = $"/Administracion/Suspender?residenteId={residentId}";
        var fields = new Dictionary<string, string>
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(await admin.GetStringAsync(pageUrl), "Form.OperacionId"),
            ["Form.Nota"] = "Hospital de referencia.",
        };
        if (confirm)
        {
            fields["Form.ConfirmoCierre"] = "true";
        }
        return await PostAsync(admin, "/Administracion/Suspender", pageUrl, fields);
    }

    private static Task<string> ResumeAsync(HttpClient admin, string residentId) =>
        PostAsync(admin, "/Administracion/Reanudar", $"/Administracion/Residente?residenteId={residentId}", new() { ["residenteId"] = residentId });

    private static async Task SelectAsync(HttpClient client, Guid scope, Guid centerId) =>
        (await client.PostAsync("/ProfileScope/Select", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync("/ProfileScope/Select?cambiar=true"), "__RequestVerificationToken"),
            ["profileScopeId"] = scope.ToString(), ["centerId"] = centerId.ToString(),
        }))).EnsureSuccessStatusCode();

    private static Task<int> SuspensionsAsync(string residentId) =>
        ScalarAsync<int>("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });

    [Fact]
    public async Task Suspender_DiceCuantosEpisodiosSeCierran_PideLaCasilla_YAvisaAEnfermeriaAlSuspenderYAlReanudar()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Funcional");
        var first = await RegisterEventAsync(nurse, residentId);

        // Administración ve cuántos se cerrarán y que no se pueden reabrir, sin su contenido.
        var form = await BodyAsync(await admin.GetAsync($"/Administracion/Suspender?residenteId={residentId}"));
        Assert.Contains("Residente Suspension Funcional tiene 1 episodio abierto", form);
        Assert.Contains("Al suspender se cerrará solo, sin una valoración de cierre y sin comunicado a la familia, y <strong>no se puede reabrir</strong>", form);
        Assert.Contains("Entiendo que se cerrarán sus episodios abiertos y que no se pueden reabrir.", form);
        Assert.DoesNotContain(Observation, form);

        // Sin la casilla no suspende.
        var refused = await SuspendAsync(admin, residentId, confirm: false);
        Assert.Contains("Marca la casilla para confirmar que se cerrarán sus episodios abiertos.", refused);
        Assert.Equal(0, await SuspensionsAsync(residentId));
        Assert.Equal("PENDIENTE", await ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @first", new { first }));

        // Entre la pantalla y la confirmación se registra otro episodio: se cierran los dos y el mensaje dice los que se cerraron de verdad.
        var second = await RegisterEventAsync(nurse, residentId);
        var suspended = await SuspendAsync(admin, residentId, confirm: true);
        Assert.Contains("Residente suspendido: no se puede actuar sobre él hasta que lo reanudes. Se cerraron 2 episodios abiertos, sin una valoración de cierre y "
            + "sin comunicado a la familia; no se pueden reabrir.", suspended);
        Assert.DoesNotContain(Observation, suspended);
        Assert.Equal(2, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.eventos_asistenciales
             WHERE id IN (@first, @second) AND estado_codigo = 'CERRADO' AND cierre_sistema_codigo = 'SUSPENSION' AND comunicacion_familiar_codigo = 'NO_COMUNICAR'
            """, new { first, second }));
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.comunicaciones_familiares WHERE evento_id IN (@first, @second)", new { first, second }));

        // Enfermería lo ve en su Inicio, con el enlace al historial; Medicina no, porque no llevaba ninguno.
        var home = await BodyAsync(await nurse.GetAsync("/Enfermeria"));
        Assert.Contains(Notice, home);
        Assert.Contains($"href=\"/Enfermeria/Historial?residenteId={residentId}\">Residente Suspension Funcional</a>", home);
        Assert.Contains("suspendido por un ingreso hospitalario el", home);
        Assert.Contains("Se cerraron 2 episodios; 2 no se habían llegado a valorar.", home);
        Assert.DoesNotContain(Notice, await BodyAsync(await doctor.GetAsync("/Medicina")));

        // El episodio dice quién lo cerró y lo que pasó, con su contenido intacto; el historial y la línea temporal, lo mismo.
        var detail = await BodyAsync(await nurse.GetAsync($"/Enfermeria/DetalleCambio?eventoId={first}"));
        Assert.Contains(ClosedBySuspension, detail);
        Assert.Contains("Lo cerró el sistema al suspender la atención, sin una valoración de cierre.", detail);
        Assert.Contains(Observation, detail);
        // Nadie lo había empezado a valorar, y lo dice (antes: «Valoración iniciada por otro profesional de Enfermería el .»).
        Assert.Contains("No se llegó a empezar a valorar.", detail);
        Assert.DoesNotContain("Valoración iniciada", detail);
        Assert.Contains("por el sistema, al suspender su atención por un ingreso hospitalario",
            await BodyAsync(await nurse.GetAsync($"/Enfermeria/Historial?residenteId={residentId}")));
        Assert.Matches("Evento cerrado por el sistema al suspender su atención por un ingreso hospitalario</span>(?>\\s*)(?!<span class=\"badge text-bg-light)",
            await BodyAsync(await nurse.GetAsync($"/Enfermeria/LineaTemporal?residenteId={residentId}")));

        // Al reanudar, Administración sabe que siguen cerrados y Enfermería ve que ha vuelto.
        var resumed = await ResumeAsync(admin, residentId);
        Assert.Contains("Atención reanudada: ya se puede actuar sobre el residente. Los 2 episodios que se cerraron al suspender siguen cerrados: lo avisa el "
            + "Inicio de Enfermería y, si alguno era de Medicina, también el suyo.", resumed);
        var back = await BodyAsync(await nurse.GetAsync("/Enfermeria"));
        Assert.Contains("ha vuelto: su atención se reanudó el", back);
        Assert.Contains("Revisa si hace falta registrar un evento nuevo.", back);

        // Dirección Clínica ve en la trazabilidad cada cierre, hecho por la cuenta de Administración que suspendió (dpo-residapp, 2026-12-22).
        var traceability = await PostAsync(await LoginAsync(factory, seed.Direction), "/Baseline/Direction", "/Baseline/Direction", new()
        {
            ["OperacionId"] = Guid.NewGuid().ToString(), ["ResidenteId"] = residentId, ["TipoRecurso"] = "CLINICAL_TRACEABILITY",
            ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión del cierre al suspender (prueba funcional).",
        });
        Assert.Contains("Trazabilidad clínica auditada", traceability);
        Assert.Equal(2, Regex.Matches(traceability,
            "Evento cerrado por el sistema al suspender la atención por un ingreso hospitalario</p>(?:(?!</div>).)*\\(Administración\\)").Count);

        // Una semana después ya no se avisa (el reloj de la app adelantado 8 días).
        var later = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new ShiftedClock(TimeSpan.FromDays(8)))));
        Assert.DoesNotContain(Notice, await BodyAsync(await (await LoginAsync(later, seed.Nurse)).GetAsync("/Enfermeria")));
    }

    [Fact]
    public async Task ConLaListaDeIndicacionesAbiertaDesdeAntesDeSuspender_AlVolverNoSeAnota_YDiceQueElEpisodioSeCerro()
    {
        // CJ, 2026-12-26 (1.3): si hace falta, Medicina la vuelve a indicar en un evento nuevo.
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Indicacion Al Volver");
        var eventId = await EscalatedWithIndicationAsync(nurse, await LoginAsync(factory, seed.Doctor), residentId);
        var openList = await nurse.GetStringAsync("/Enfermeria/Indicaciones");
        Assert.Contains(IndicationText, WebUtility.HtmlDecode(openList));
        await SuspendAsync(admin, residentId, confirm: true);
        await ResumeAsync(admin, residentId);

        var refused = await BodyAsync(await nurse.PostAsync("/Enfermeria/ProgresoIndicacion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(openList, "__RequestVerificationToken"), ["eventoId"] = eventId.ToString(),
            ["indicacionId"] = ExtractValue(openList, "indicacionId"), ["revision"] = ExtractValue(openList, "revision"),
        })));

        Assert.Contains("No se ha guardado: el episodio de esta indicación se cerró al suspender al residente por un ingreso hospitalario. "
            + "Si hace falta, Medicina la vuelve a indicar en un evento nuevo.", refused);
        Assert.DoesNotContain("Esta indicación ha cambiado", refused);
        Assert.DoesNotContain("Lectura confirmada", refused);
        Assert.Equal("PENDIENTE_LECTURA", await ScalarAsync<string>("SELECT estado_codigo FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));
    }

    [Fact]
    public async Task Suspender_SinEpisodiosAbiertos_NoPideLaCasilla_NiDiceQueSeCerroNada()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Sin Episodios");

        var form = await BodyAsync(await admin.GetAsync($"/Administracion/Suspender?residenteId={residentId}"));
        var suspended = await SuspendAsync(admin, residentId, confirm: false);
        var resumed = await ResumeAsync(admin, residentId);

        Assert.DoesNotContain("Form.ConfirmoCierre", form);
        Assert.DoesNotContain("id=\"aviso-episodios\"", form);
        Assert.Contains(">Suspender</button>", form);
        Assert.Contains("Residente suspendido: no se puede actuar sobre él hasta que lo reanudes.</div>", suspended);
        Assert.Contains("Atención reanudada: ya se puede actuar sobre el residente.</div>", resumed);
    }

    [Fact]
    public async Task Suspender_SiNoSePuedenContarLosEpisodios_LoDice_YNoDejaSuspender()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Sin Leer");
        var eventId = await RegisterEventAsync(await LoginAsync(factory, seed.Nurse), residentId);
        var failing = await LoginAsync(factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentStatusDirectory>(services, nameof(IResidentStatusDirectory.PreviewSuspensionAsync)))), seed.Admin);
        const string unread = "No se ha podido comprobar cuántos episodios abiertos tiene. Vuelve a intentarlo.";

        var page = await BodyAsync(await failing.GetAsync($"/Administracion/Suspender?residenteId={residentId}"));
        // Enviado igual, con la casilla marcada, tampoco suspende.
        var posted = await BodyAsync(await failing.PostAsync("/Administracion/Suspender", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await failing.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"), "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.ConfirmoCierre"] = "true",
        })));

        Assert.Contains(unread, page);
        Assert.DoesNotContain(">Suspender</button>", page);
        Assert.DoesNotContain("name=\"Form.OperacionId\"", page);
        Assert.DoesNotContain("episodio abierto", page);
        Assert.Contains(unread, posted);
        Assert.DoesNotContain(">Suspender</button>", posted);
        Assert.Equal(0, await SuspensionsAsync(residentId));
        Assert.Equal("PENDIENTE", await ScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task ElInicio_SiNoSePuedenLeerLosCierresAlSuspender_LoDice(string area)
    {
        var seed = await SeedAsync();
        var failing = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IChangeInboxDirectory>(services, nameof(IChangeInboxDirectory.ListSuspensionClosuresAsync))));

        var home = await BodyAsync(await (await LoginAsync(failing, area == "Enfermeria" ? seed.Nurse : seed.Doctor)).GetAsync($"/{area}"));

        Assert.Contains("No se ha podido comprobar si al suspender a algún residente se cerraron episodios tuyos. Vuelve a intentarlo.", home);
        Assert.DoesNotContain(Notice, home);
    }

    [Fact]
    public async Task ConUnaIndicacionSinCumplir_MedicinaLoVeEnSuInicio_YElDetalleDiceQueSalioDeLasListas()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Indicacion");
        var eventId = await EscalatedWithIndicationAsync(nurse, doctor, residentId);
        Assert.Contains(IndicationText, await BodyAsync(await nurse.GetAsync("/Enfermeria/Indicaciones")));

        Assert.Contains("Se cerró 1 episodio abierto, sin una valoración de cierre y sin comunicado a la familia; no se puede reabrir.",
            await SuspendAsync(admin, residentId, confirm: true));

        // Medicina llevaba el escalado y lo había valorado: le sale, sin «sin valorar».
        var doctorHome = await BodyAsync(await doctor.GetAsync("/Medicina"));
        Assert.Contains(Notice, doctorHome);
        Assert.Contains($"href=\"/Medicina/Historial?residenteId={residentId}\">Residente Suspension Indicacion</a>", doctorHome);
        Assert.Contains("Se cerró 1 episodio.", doctorHome);
        // La indicación ya no sale en las listas y el detalle dice por qué; sigue dentro del episodio.
        const string outOfLists = "El evento se cerró al suspender la atención del residente por un ingreso hospitalario: lo que quedó sin cumplir ya no sale en Indicaciones.";
        Assert.DoesNotContain(IndicationText, await BodyAsync(await nurse.GetAsync("/Enfermeria/Indicaciones")));
        Assert.DoesNotContain(IndicationText, await BodyAsync(await doctor.GetAsync("/Medicina/Indicaciones")));
        foreach (var page in new[]
        {
            await BodyAsync(await doctor.GetAsync($"/Medicina/Escalado?eventoId={eventId}")),
            await BodyAsync(await nurse.GetAsync($"/Enfermeria/DetalleCambio?eventoId={eventId}")),
        })
        {
            Assert.Contains(ClosedBySuspension, page);
            Assert.Contains(IndicationText, page);
            Assert.Contains(outOfLists, page);
        }
    }

    /// <summary>Un escalado que Medicina no llegó a empezar: abierto, dice que todavía no se ha empezado y ofrece iniciarlo; cerrado al suspender, dice que
    /// no se llegó a empezar a valorar, como Enfermería, sin «todavía» ni cómo empezar (recorrido en Azure dev, 2026-12-22).</summary>
    [Fact]
    public async Task UnEscaladoQueMedicinaNoEmpezo_CerradoAlSuspender_DiceQueNoSeLlegoAValorar()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Sin Empezar");
        var eventId = await RegisterEventAsync(nurse, residentId);
        async Task<string> RevisionAsync() =>
            (await ScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId })).ToString();
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", $"/Enfermeria/DetalleCambio?eventoId={eventId}",
            new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        foreach (var (action, field, text) in new[] { ("Valoracion", "Form.Hallazgos", "Crepitantes en base derecha."), ("Escalar", "Form.Motivo", "Disnea progresiva.") })
        {
            await PostAsync(nurse, $"/Enfermeria/{action}", $"/Enfermeria/{action}?eventoId={eventId}",
                new() { ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), [field] = text });
        }
        const string notYet = "Todavía no se ha empezado.";
        const string start = "Iniciar valoración médica";
        var open = await BodyAsync(await doctor.GetAsync($"/Medicina/Escalado?eventoId={eventId}"));
        Assert.Contains(notYet, open);
        Assert.Contains(start, open);

        Assert.Contains("Se cerró 1 episodio abierto", await SuspendAsync(admin, residentId, confirm: true));

        var closed = await BodyAsync(await doctor.GetAsync($"/Medicina/Escalado?eventoId={eventId}"));
        Assert.Contains(ClosedBySuspension, closed);
        Assert.Contains("No se llegó a empezar a valorar.", closed);
        Assert.DoesNotContain(notYet, closed);
        Assert.DoesNotContain(start, closed);
    }

    /// <summary>dpo-residapp (2026-12-22), hallazgo 1: quien suspende puede tener también Enfermería; al ver el episodio, no dice «por ti».</summary>
    [Fact]
    public async Task QuienSuspendeYTieneEnfermeria_NoVeElCierreComoSuyo()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Doble Perfil");
        var eventId = await RegisterEventAsync(await LoginAsync(factory, seed.Nurse), residentId);
        var dual = await LoginAsync(factory, seed.Dual);
        await SelectAsync(dual, seed.DualAdminScope, seed.CenterId);
        Assert.Contains("Se cerró 1 episodio abierto", await SuspendAsync(dual, residentId, confirm: true));
        Assert.Equal(await ScalarAsync<Guid>("SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @scope", new { scope = seed.DualAdminScope }),
            await ScalarAsync<Guid>("SELECT cerrado_por_cuenta_id FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        await SelectAsync(dual, seed.DualNurseScope, seed.CenterId);
        var detail = await BodyAsync(await dual.GetAsync($"/Enfermeria/DetalleCambio?eventoId={eventId}"));
        var history = await BodyAsync(await dual.GetAsync($"/Enfermeria/Historial?residenteId={residentId}"));

        Assert.Contains(ClosedBySuspension, detail);
        Assert.DoesNotContain("Cerrado por ti", detail);
        Assert.Matches("cerrado el [^<]*? por el sistema, al suspender su atención por un ingreso hospitalario", history);
        Assert.DoesNotMatch("cerrado el [^<]*? por Enfermería", history);
    }

    /// <summary>Lo que se arregla de paso (dpo-residapp, 2026-12-22, hallazgo 1): el cierre por fallecimiento y el excepcional de Dirección Clínica no se
    /// atribuyen a Enfermería ni a Medicina en el historial ni en la línea temporal, como ya hacía el detalle con el fallecimiento.</summary>
    [Fact]
    public async Task ElCierrePorFallecimiento_LoAtribuyeAlSistema_EnElDetalleElHistorialYLaLineaTemporal()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Fallecimiento Atribucion");
        var eventId = await RegisterEventAsync(nurse, residentId);
        await PostAsync(admin, "/Administracion/DarDeBaja", $"/Administracion/DarDeBaja?residenteId={residentId}", new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        });
        Assert.Equal("FALLECIMIENTO", await ScalarAsync<string>("SELECT cierre_sistema_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        Assert.Contains("Cerrado por el sistema al dar de baja al residente por fallecimiento",
            await BodyAsync(await nurse.GetAsync($"/Enfermeria/DetalleCambio?eventoId={eventId}")));

        // Registrado por error: al reactivarlo vuelve a su historial, y el episodio sigue cerrado por el sistema.
        Assert.Contains("Residente reactivado.", await PostAsync(admin, "/Administracion/Reactivar", $"/Administracion/Reactivar?residenteId={residentId}", new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.UnidadId"] = seed.UnitId.ToString(),
        }));
        var history = await BodyAsync(await nurse.GetAsync($"/Enfermeria/Historial?residenteId={residentId}"));
        var timeline = await BodyAsync(await nurse.GetAsync($"/Enfermeria/LineaTemporal?residenteId={residentId}"));

        Assert.Matches("cerrado el [^<]*? por el sistema, al dar de baja al residente por fallecimiento", history);
        Assert.DoesNotMatch("cerrado el [^<]*? por Enfermería", history);
        Assert.Matches("Evento cerrado por el sistema al dar de baja al residente por fallecimiento</span>(?>\\s*)(?!<span class=\"badge text-bg-light)", timeline);
    }

    /// <summary>Orlando y dpo-residapp (2026-12-22): como al suspender, Dirección Clínica ve en la trazabilidad cada episodio que cerró la baja por
    /// fallecimiento, hecho por la cuenta de Administración que la dio. La trazabilidad solo se abre con el residente activo: aquí, reactivado porque la baja
    /// fue un error.</summary>
    [Fact]
    public async Task ElCierrePorFallecimiento_SeVeEnLaTrazabilidadDeDireccion_ConLaCuentaDeAdministracion()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Fallecimiento Trazabilidad");
        await RegisterEventAsync(nurse, residentId);
        await RegisterEventAsync(nurse, residentId);
        await PostAsync(admin, "/Administracion/DarDeBaja", $"/Administracion/DarDeBaja?residenteId={residentId}", new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        });
        Assert.Contains("Residente reactivado.", await PostAsync(admin, "/Administracion/Reactivar", $"/Administracion/Reactivar?residenteId={residentId}", new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.UnidadId"] = seed.UnitId.ToString(),
        }));

        var traceability = await PostAsync(await LoginAsync(factory, seed.Direction), "/Baseline/Direction", "/Baseline/Direction", new()
        {
            ["OperacionId"] = Guid.NewGuid().ToString(), ["ResidenteId"] = residentId, ["TipoRecurso"] = "CLINICAL_TRACEABILITY",
            ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión del cierre por fallecimiento (prueba funcional).",
        });
        Assert.Contains("Trazabilidad clínica auditada", traceability);
        Assert.Equal(2, Regex.Matches(traceability,
            "Evento cerrado por el sistema al dar de baja al residente por fallecimiento</p>(?:(?!</div>).)*\\(Administración\\)").Count);
    }

    [Fact]
    public async Task ElCierreExcepcional_LoAtribuyeADireccionClinica_EnElDetalleElHistorialYLaLineaTemporal()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Excepcional Atribucion");
        var eventId = await EscalatedWithIndicationAsync(nurse, doctor, residentId);
        Assert.Contains("Episodio cerrado.", await PostAsync(await LoginAsync(factory, seed.Direction), "/Direccion/CerrarEpisodio",
            $"/Direccion/Episodio?eventoId={eventId}", new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Motivo"] = "La residente fue trasladada a otro hospital.", ["Form.Confirmo"] = "true",
            }));

        foreach (var (client, area, detailAction) in new[] { (nurse, "Enfermeria", "DetalleCambio"), (doctor, "Medicina", "Escalado") })
        {
            var detail = await BodyAsync(await client.GetAsync($"/{area}/{detailAction}?eventoId={eventId}"));
            var history = await BodyAsync(await client.GetAsync($"/{area}/Historial?residenteId={residentId}"));
            var timeline = await BodyAsync(await client.GetAsync($"/{area}/LineaTemporal?residenteId={residentId}"));

            Assert.Contains("Cerrado por Dirección Clínica", detail);
            Assert.DoesNotContain("Cerrado por Medicina", detail);
            Assert.Matches("cerrado el [^<]*? por Dirección Clínica", history);
            Assert.DoesNotMatch("cerrado el [^<]*? por Medicina", history);
            Assert.Matches("Evento cerrado</span>\\s*<span class=\"badge text-bg-light border ms-2\">Dirección Clínica</span>", timeline);
        }
    }

    private sealed class ShiftedClock(TimeSpan shift) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow() + shift;
    }
}
