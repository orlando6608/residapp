using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Web.Models;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>Aviso de baja y cierre «por baja» por HTTP (CJ, 2026-12-17, 2.1 B y 2.2 B; Orlando, 2026-12-20; script 0139): Administración avisa desde «Dar de
/// baja», Enfermería lo ve en su Inicio y cierra el episodio con un motivo, y Administración da la baja. El motivo solo lo ven los perfiles clínicos: ni
/// Administración ni la familia. Y cada lectura nueva, fallando, lo dice en vez de enseñarse como «no hay».</summary>
public class CierrePorBajaPagesTests(WebAppFactory factory) : IClassFixture<WebAppFactory>
{
    private const string Reason = "Cierro por la baja del residente; sin novedades (motivo funcional de prueba).";
    private const string Observation = "Tos desde la mañana (cierre por baja funcional).";
    private const string FamilyText = "Ha pasado unos días tranquilos (cierre por baja funcional).";

    private sealed record Seed(string Admin, Guid AdminScope, Guid CenterId, Guid UnitId, string Nurse, string Doctor);

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{Regex.Escape(inputName)}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<string> BodyAsync(HttpResponseMessage response) => WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());

    private static async Task<HttpClient> LoginAsync(WebApplicationFactory<Program> app, string subject)
    {
        var client = app.CreateClient();
        (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>Envía el formulario de pageUrl a url con su token antiforgery; sigue la redirección y devuelve la página final.</summary>
    private static async Task<string> PostAsync(HttpClient client, string url, string pageUrl, Dictionary<string, string> fields)
    {
        var page = await client.GetStringAsync(pageUrl);
        fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
        return await BodyAsync(await client.PostAsync(url, new FormUrlEncodedContent(fields)));
    }

    /// <summary>Un centro con una unidad y Administración, Enfermería y Medicina en ella.</summary>
    private static async Task<Seed> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var (adminId, nurseId, doctorId) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var (adminScope, nurseScope, doctorScope) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var centerId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @now DATETIME2(3) = SYSUTCDATETIME();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en)
            VALUES (@adminId, @admin, 'ACTIVE', @now), (@nurseId, @nurse, 'ACTIVE', @now), (@doctorId, @doctor, 'ACTIVE', @now);
            INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@centerId, @code, @code, 'ACTIVE', @now);
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'RESIDENCIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unitId, @centerId, @code, @code, 'ACTIVE', @now, N'RESIDENCIA');
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@adminScope, @adminId, @centerId, 'ADMINISTRACION', 'ACTIVE', @now, @adminId),
                   (@nurseScope, @nurseId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @adminId),
                   (@doctorScope, @doctorId, @centerId, 'MEDICINA', 'ACTIVE', @now, @adminId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @adminScope, @centerId, @unitId, @now, @adminId), (NEWID(), @nurseScope, @centerId, @unitId, @now, @adminId),
                   (NEWID(), @doctorScope, @centerId, @unitId, @now, @adminId);
            """, new
        {
            adminId, nurseId, doctorId, admin = $"baja-adm-{suffix}", nurse = $"baja-enf-{suffix}", doctor = $"baja-med-{suffix}",
            centerId, unitId, adminScope, nurseScope, doctorScope, code = $"BAJA-{suffix}",
        });
        return new Seed($"baja-adm-{suffix}", adminScope, centerId, unitId, $"baja-enf-{suffix}", $"baja-med-{suffix}");
    }

    private static async Task<string> CreateResidentAsync(HttpClient admin, Seed seed, string name)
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

    /// <summary>Un evento propio registrado en la app por Enfermería (o por Medicina, con area «/Medicina»); devuelve su id.</summary>
    private static async Task<Guid> RegisterEventAsync(HttpClient nurse, string residentId, string area = "/Enfermeria")
    {
        var page = await nurse.GetStringAsync($"{area}/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync($"{area}/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Observacion"] = Observation, ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        return await connection.ExecuteScalarAsync<Guid>(
            "SELECT TOP (1) id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId ORDER BY recibido_en DESC", new { residentId = Guid.Parse(residentId) });
    }

    private static Task<string> NotifyAsync(HttpClient admin, string residentId)
    {
        var page = $"/Administracion/DarDeBaja?residenteId={residentId}";
        return PostAsync(admin, "/Administracion/AvisarBaja", page, new() { ["residenteId"] = residentId, ["operacionId"] = Guid.NewGuid().ToString() });
    }

    private static async Task<string> CloseForDischargeAsync(
        HttpClient nurse, Guid eventId, string reason, string decision = "NoComunicar", string? text = null, string area = "/Enfermeria")
    {
        var url = $"{area}/CerrarPorBaja?eventoId={eventId}";
        var page = await nurse.GetStringAsync(url);
        var fields = new Dictionary<string, string>
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(page, "Form.Revision"), ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.Motivo"] = reason, ["Form.Comunicacion"] = decision,
        };
        if (text is not null)
        {
            fields["Form.TipoComunicacion"] = "Ordinaria";
            fields["Form.TextoComunicacion"] = text;
        }
        return await PostAsync(nurse, $"{area}/CerrarPorBaja", url, fields);
    }

    [Fact]
    public async Task AdministracionAvisa_EnfermeriaCierraPorBaja_YElMotivoNoLoVenNiAdministracionNiLaFamilia()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Funcional");
        var eventId = await RegisterEventAsync(nurse, residentId);

        // Administración no puede dar la baja y avisa desde la misma pantalla.
        var before = await BodyAsync(await admin.GetAsync($"/Administracion/DarDeBaja?residenteId={residentId}"));
        Assert.Contains("Avisar a Enfermería y Medicina", before);
        Assert.Contains("Si la baja es por fallecimiento, no avises", before);
        var notified = await NotifyAsync(admin, residentId);
        Assert.Contains("Aviso enviado: Enfermería y Medicina verán en su Inicio", notified);
        Assert.Contains("Retirar el aviso", notified);

        // Enfermería lo ve en su Inicio; Medicina no, porque el episodio no es suyo.
        var home = await BodyAsync(await nurse.GetAsync("/Enfermeria"));
        Assert.Contains("Bajas que esperan a que cierres episodios", home);
        Assert.Contains($"/Enfermeria/BajaEsperando?residenteId={residentId}", home);
        Assert.Contains("1 episodio abierto", home);
        Assert.DoesNotContain("Bajas que esperan", await BodyAsync(await doctor.GetAsync("/Medicina")));
        var waiting = await BodyAsync(await nurse.GetAsync($"/Enfermeria/BajaEsperando?residenteId={residentId}"));
        Assert.Contains($"/Enfermeria/CerrarPorBaja?eventoId={eventId}", waiting);
        var form = await BodyAsync(await nurse.GetAsync($"/Enfermeria/CerrarPorBaja?eventoId={eventId}"));
        Assert.Contains(Observation, form);
        Assert.Contains(DischargeClosureDisplay.IrreversibleWarning, form);
        Assert.Contains("no anticipes la baja", form);

        // Sin motivo no cierra y lo dice; con motivo cierra y prepara lo de la familia.
        Assert.Contains("Escribe el motivo del cierre por baja.", await CloseForDischargeAsync(nurse, eventId, ""));
        var closed = await CloseForDischargeAsync(nurse, eventId, Reason, "Preparar", FamilyText);
        Assert.Contains("Episodio cerrado por baja. La comunicación familiar queda programada", closed);
        Assert.Contains("No te queda ningún episodio abierto de este residente.", closed);
        var detail = await BodyAsync(await nurse.GetAsync($"/Enfermeria/DetalleCambio?eventoId={eventId}"));
        Assert.Contains("Cerrado por baja por ti", detail);
        Assert.Contains(Reason, detail);
        Assert.DoesNotContain("Bajas que esperan", await BodyAsync(await nurse.GetAsync("/Enfermeria")));

        // Administración sabe que ya puede dar la baja, pero no ve el motivo en ningún sitio.
        var discharge = await BodyAsync(await admin.GetAsync($"/Administracion/DarDeBaja?residenteId={residentId}"));
        Assert.Contains("Ya no le quedan episodios abiertos: puedes darle la baja.", discharge);
        Assert.Contains("Residentes?atencion=BajaPreparada", await BodyAsync(await admin.GetAsync("/Administracion")));
        var adminPages = new[]
        {
            discharge, await BodyAsync(await admin.GetAsync($"/Administracion/Residente?residenteId={residentId}")),
            await BodyAsync(await admin.GetAsync("/Administracion/Auditoria")), await BodyAsync(await admin.GetAsync("/Administracion/Residentes?atencion=BajaPreparada")),
        };
        Assert.All(adminPages, page => Assert.DoesNotContain(Reason, page));
        Assert.Contains("Residente Baja Funcional", adminPages[3]);

        // La familia ve la comunicación publicada, y no el motivo.
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @id", new { id = Guid.Parse(residentId) });
        var communicationId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId });
        var authorization = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        Assert.Contains("Acceso al Portal Familiar creado.", await PostAsync(admin, "/Administracion/AccesoPortalFamiliar", authorization,
            new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject }));
        foreach (var (change, expected) in new[] { ("Abrir", "0"), ("Activar", "1") })
        {
            await PostAsync(admin, "/Administracion/AutorizacionFamiliar", authorization, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected, ["Form.Cambio"] = change,
            });
        }
        Assert.Contains("Comunicado publicado antes de su hora.", await PostAsync(admin, "/Administracion/PublicarComunicado", "/Administracion/Comunicados",
            new() { ["comunicadoId"] = communicationId.ToString() }));
        var family = await LoginAsync(factory, subject);
        var portal = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}"));
        var item = await BodyAsync(await family.GetAsync($"/Familia/Residente/{linkId}/Comunicado/{communicationId}"));
        Assert.Contains(FamilyText, item);
        Assert.All(new[] { portal, item }, page => Assert.DoesNotContain(Reason, page));
        Assert.All(new[] { portal, item }, page => Assert.DoesNotContain(Observation, page));
    }

    /// <summary>El aviso no guarda unidad (dpo-residapp, 2026-12-20): al trasladar al residente, sus episodios abiertos se van con él y la baja que espera
    /// sale del Inicio de la unidad antigua, que ya no ve su nombre ni puede cerrar, y aparece en el de la nueva.</summary>
    [Fact]
    public async Task AlTrasladarAlResidente_LaBajaQueEsperaPasaALaUnidadNueva()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Traslado");
        var eventId = await RegisterEventAsync(nurse, residentId);
        await NotifyAsync(admin, residentId);

        var (destinationId, destinationNurseId, destinationScope) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var destinationNurse = $"baja-enf-destino-{Guid.NewGuid():N}"[..30];
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                DECLARE @now DATETIME2(3) = SYSUTCDATETIME();
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
                VALUES (@destinationId, @centerId, @code, N'Planta destino baja', 'ACTIVE', @now, N'RESIDENCIA');
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @destinationId, @now, cuenta_id FROM dbo.ambitos_perfil WHERE id = @adminScope;
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@destinationNurseId, @destinationNurse, 'ACTIVE', @now);
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@destinationScope, @destinationNurseId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @destinationNurseId);
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @destinationScope, @centerId, @destinationId, @now, @destinationNurseId);
                """, new
            {
                destinationId, centerId = seed.CenterId, code = $"BAJA-DEST-{destinationId:N}"[..30], adminScope = seed.AdminScope, destinationNurseId,
                destinationNurse, destinationScope,
            });
        }
        var transferPage = $"/Administracion/Trasladar?residenteId={residentId}";
        var transferForm = await admin.GetStringAsync(transferPage);
        Assert.Contains("Residente trasladado.", await PostAsync(admin, "/Administracion/Trasladar", transferPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(transferForm, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(transferForm, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destinationId.ToString(),
        }));

        // La unidad antigua: ni en el Inicio ni en la baja que espera, y no puede abrir el cierre.
        Assert.DoesNotContain("Residente Baja Traslado", await BodyAsync(await nurse.GetAsync("/Enfermeria")));
        Assert.DoesNotContain("Residente Baja Traslado", await BodyAsync(await nurse.GetAsync($"/Enfermeria/BajaEsperando?residenteId={residentId}")));
        Assert.DoesNotContain("Motivo del cierre por baja", await BodyAsync(await nurse.GetAsync($"/Enfermeria/CerrarPorBaja?eventoId={eventId}")));

        // La unidad nueva: lo ve y lo cierra.
        var newNurse = await LoginAsync(factory, destinationNurse);
        var home = await BodyAsync(await newNurse.GetAsync("/Enfermeria"));
        Assert.Contains("Bajas que esperan a que cierres episodios", home);
        Assert.Contains($"/Enfermeria/BajaEsperando?residenteId={residentId}", home);
        Assert.Contains("· Planta destino baja · 1 episodio abierto", home);
        Assert.Contains("Episodio cerrado por baja.", await CloseForDischargeAsync(newNurse, eventId, Reason));
    }

    /// <summary>Administración puede retirar el aviso mientras exista (Orlando, 2026-12-20): también con el residente suspendido, que no deja volver a
    /// avisar, y cuando ya no le quedan episodios, porque mientras dure se podrían cerrar por baja los que se registren.</summary>
    [Fact]
    public async Task RetirarElAviso_SeOfreceConElResidenteSuspendido_YSinEpisodios()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Retirar");
        await RegisterEventAsync(nurse, residentId);
        await NotifyAsync(admin, residentId);
        var page = $"/Administracion/DarDeBaja?residenteId={residentId}";

        var suspendPage = $"/Administracion/Suspender?residenteId={residentId}";
        var suspendForm = await admin.GetStringAsync(suspendPage);
        Assert.Contains("Residente suspendido", await PostAsync(admin, "/Administracion/Suspender", suspendPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(suspendForm, "Form.OperacionId"), ["Form.ConfirmoCierre"] = "true",
        }));
        // La suspensión cerró su episodio (script 0142): ya no le quedan abiertos, y el aviso se puede retirar aunque siga suspendido.
        var suspended = await BodyAsync(await admin.GetAsync(page));
        Assert.Contains("Ya no le quedan episodios abiertos: puedes darle la baja.", suspended);
        Assert.Contains("Retirar el aviso</button>", suspended);
        Assert.DoesNotContain("Volver a avisar</button>", suspended);
        Assert.DoesNotContain("Avisar a Enfermería y Medicina</button>", suspended);

        Assert.Contains("Atención reanudada", await PostAsync(admin, "/Administracion/Reanudar", $"/Administracion/Residente?residenteId={residentId}",
            new() { ["residenteId"] = residentId }));
        var empty = await BodyAsync(await admin.GetAsync(page));
        Assert.Contains("Ya no le quedan episodios abiertos: puedes darle la baja.", empty);
        Assert.Contains("Si al final no la das, retíralo", empty);

        var withdrawn = await PostAsync(admin, "/Administracion/RetirarAvisoBaja", page,
            new() { ["residenteId"] = residentId, ["avisoId"] = ExtractValue(empty, "avisoId") });

        Assert.Contains("Aviso retirado: Enfermería y Medicina ya no lo ven.", withdrawn);
        Assert.DoesNotContain("Ya no le quedan episodios abiertos", withdrawn);
        Assert.DoesNotContain("Retirar el aviso</button>", withdrawn);
    }

    /// <summary>Medicina, por la app entera: ve en su Inicio la baja que espera de un evento suyo (Enfermería no, porque no lo lleva) y lo cierra. Dirección
    /// Clínica ve en la trazabilidad el aviso y el cierre por baja, sin el motivo (dpo-residapp, 2026-12-20, condición 6).</summary>
    [Fact]
    public async Task Medicina_CierraPorBajaUnEventoSuyo_YDireccionVeElCierreEnLaTrazabilidad_SinElMotivo()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Medicina");
        var eventId = await RegisterEventAsync(doctor, residentId, "/Medicina");
        await NotifyAsync(admin, residentId);

        var home = await BodyAsync(await doctor.GetAsync("/Medicina"));
        Assert.Contains("Bajas que esperan a que cierres episodios", home);
        Assert.Contains($"/Medicina/BajaEsperando?residenteId={residentId}", home);
        Assert.DoesNotContain("Bajas que esperan", await BodyAsync(await nurse.GetAsync("/Enfermeria")));
        var waiting = await BodyAsync(await doctor.GetAsync($"/Medicina/BajaEsperando?residenteId={residentId}"));
        Assert.Contains($"/Medicina/CerrarPorBaja?eventoId={eventId}", waiting);
        Assert.Contains($"/Medicina/Escalado?eventoId={eventId}", waiting);

        Assert.Contains("Episodio cerrado por baja.", await CloseForDischargeAsync(doctor, eventId, Reason, area: "/Medicina"));
        var detail = await BodyAsync(await doctor.GetAsync($"/Medicina/Escalado?eventoId={eventId}"));
        Assert.Contains("Cerrado por baja por ti", detail);
        Assert.Contains(Reason, detail);
        Assert.DoesNotContain("Bajas que esperan", await BodyAsync(await doctor.GetAsync("/Medicina")));

        var direction = $"baja-dir-{Guid.NewGuid():N}"[..21];
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @account UNIQUEIDENTIFIER = NEWID(), @scope UNIQUEIDENTIFIER = NEWID();
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@account, @direction, 'ACTIVE', @now);
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@scope, @account, @centerId, 'DIRECCION_CLINICA', 'ACTIVE', @now, @account);
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scope, @centerId, @unitId, @now, @account);
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scope, @centerId, 'CLINICAL_DETAIL_READ', @now, @account);
                """, new { direction, centerId = seed.CenterId, unitId = seed.UnitId });
        }
        var director = await LoginAsync(factory, direction);
        var traceability = await PostAsync(director, "/Baseline/Direction", "/Baseline/Direction", new()
        {
            ["OperacionId"] = Guid.NewGuid().ToString(), ["ResidenteId"] = residentId, ["TipoRecurso"] = "CLINICAL_TRACEABILITY",
            ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión del cierre por baja (prueba funcional).",
        });

        Assert.Contains("Trazabilidad clínica auditada", traceability);
        Assert.Contains("Evento cerrado por baja, sin valoración", traceability);
        Assert.Contains("Aviso de Administración: la baja espera a que se cierren los episodios", traceability);
        Assert.DoesNotContain(Reason, traceability);
    }

    /// <summary>Con una indicación sin cumplir, el detalle de un evento cerrado por baja dice que ya no sale en Indicaciones y no ofrece ir allí (Orlando, 2026-12-21).
    /// Con el evento abierto sigue en las listas y el botón está.</summary>
    [Theory]
    [InlineData("/Enfermeria")]
    [InlineData("/Medicina")]
    public async Task ConUnaIndicacionSinCumplir_ElDetalleDelCierrePorBaja_DiceQueYaNoSaleEnIndicaciones(string closedFrom)
    {
        const string name = "Residente Baja Con Indicacion";
        const string indication = "Control de SpO2 cada 4 horas.";
        const string notice = "El evento se cerró por baja: lo que quedó sin cumplir ya no sale en Indicaciones.";
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var doctor = await LoginAsync(factory, seed.Doctor);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, name);
        var eventId = await RegisterEventAsync(doctor, residentId, "/Medicina");
        async Task MedicalFormAsync(string action, string field, string text)
        {
            var url = $"/Medicina/{action}?eventoId={eventId}";
            await PostAsync(doctor, $"/Medicina/{action}", url, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(await doctor.GetStringAsync(url), "Form.Revision"), [field] = text,
                ["Form.Criterio"] = "Si baja de 90 %, avisar.",
            });
        }
        await MedicalFormAsync("Valoracion", "Form.HallazgosExploracion", "Crepitantes bibasales.");
        await MedicalFormAsync("Indicacion", "Form.Texto", indication);
        var (nurseDetail, doctorDetail) = ($"/Enfermeria/DetalleCambio?eventoId={eventId}", $"/Medicina/Escalado?eventoId={eventId}");
        await NotifyAsync(admin, residentId);

        var open = await BodyAsync(await nurse.GetAsync(nurseDetail));
        Assert.Contains(indication, open);
        Assert.Contains("Ir a Indicaciones", open);
        Assert.DoesNotContain(notice, open);
        Assert.DoesNotContain(notice, await BodyAsync(await doctor.GetAsync(doctorDetail)));
        Assert.Contains(name, await BodyAsync(await nurse.GetAsync("/Enfermeria/Indicaciones")));

        Assert.Contains("Episodio cerrado por baja.", await CloseForDischargeAsync(closedFrom == "/Medicina" ? doctor : nurse, eventId, Reason, area: closedFrom));

        Assert.DoesNotContain(name, await BodyAsync(await nurse.GetAsync("/Enfermeria/Indicaciones")));
        Assert.DoesNotContain(name, await BodyAsync(await doctor.GetAsync("/Medicina/Indicaciones")));
        var closed = await BodyAsync(await nurse.GetAsync(nurseDetail));
        Assert.Contains(indication, closed);
        Assert.Contains(notice, closed);
        Assert.DoesNotContain("Ir a Indicaciones", closed);
        var medical = await BodyAsync(await doctor.GetAsync(doctorDetail));
        Assert.Contains(indication, medical);
        Assert.Contains(notice, medical);
    }

    /// <summary>Un aviso caducado con episodios aún abiertos sale en «Requiere atención» de Administración, con su lista, y desaparece al volver a avisar.</summary>
    [Fact]
    public async Task UnAvisoCaducado_SaleEnElInicioDeAdministracion_YVolverAAvisarLoQuita()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var nurse = await LoginAsync(factory, seed.Nurse);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Caducada");
        await RegisterEventAsync(nurse, residentId);
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.avisos_baja (id, centro_id, residente_id, avisado_por_cuenta_id, avisado_en)
                SELECT NEWID(), @centerId, @residentId, cuenta_id, DATEADD(DAY, -31, SYSUTCDATETIME()) FROM dbo.ambitos_perfil WHERE id = @adminScope
                """, new { centerId = seed.CenterId, residentId = Guid.Parse(residentId), adminScope = seed.AdminScope });
        }
        const string expiredLink = "Residentes?atencion=AvisoBajaCaducado";

        Assert.Contains(expiredLink, await BodyAsync(await admin.GetAsync("/Administracion")));
        var list = await BodyAsync(await admin.GetAsync($"/Administracion/{expiredLink}"));
        Assert.Contains("Con el aviso de baja caducado y episodios aún abiertos", list);
        Assert.Contains("Residente Baja Caducada", list);
        Assert.DoesNotContain("Bajas que esperan", await BodyAsync(await nurse.GetAsync("/Enfermeria")));
        var page = await BodyAsync(await admin.GetAsync($"/Administracion/DarDeBaja?residenteId={residentId}"));
        Assert.Contains("caducó el", page);
        Assert.Contains("Volver a avisar</button>", page);

        Assert.Contains("Aviso enviado", await NotifyAsync(admin, residentId));

        Assert.DoesNotContain(expiredLink, await BodyAsync(await admin.GetAsync("/Administracion")));
        Assert.Contains("Bajas que esperan a que cierres episodios", await BodyAsync(await nurse.GetAsync("/Enfermeria")));
    }

    /// <summary>Si al abrir el cierre no se puede leer el aviso, lo dice y no enseña el formulario.</summary>
    [Fact]
    public async Task ElCierre_SiAlAbrirloNoPuedeLeerElAviso_LoDice_YNoEnsenaElFormulario()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Cierre Sin Leer");
        var eventId = await RegisterEventAsync(await LoginAsync(factory, seed.Nurse), residentId);
        await NotifyAsync(admin, residentId);

        var page = await BodyAsync(await (await LoginAsync(Failing(), seed.Nurse)).GetAsync($"/Enfermeria/CerrarPorBaja?eventoId={eventId}"));

        Assert.Contains("No se ha podido comprobar el aviso de baja de este residente. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("Motivo del cierre por baja", page);
    }

    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria")]
    [InlineData("MEDICINA", "/Medicina")]
    public async Task ElInicio_SiNoPuedeLeerLasBajasQueEsperan_LoDice(string profile, string url)
    {
        const string unread = "No se han podido cargar las bajas que esperan a que cierres sus episodios. Vuelve a intentarlo.";
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);

        Assert.DoesNotContain(unread, await BodyAsync(await (await LoginAsync(factory, subject)).GetAsync(url)));
        Assert.Contains(unread, await BodyAsync(await (await LoginAsync(Failing(), subject)).GetAsync(url)));
    }

    [Theory]
    [InlineData("ENFERMERIA", "/Enfermeria")]
    [InlineData("MEDICINA", "/Medicina")]
    public async Task LaBajaQueEspera_SiNoSePuedeLeer_LoDice_YNoOfreceCerrar(string profile, string url)
    {
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);

        var page = await BodyAsync(await (await LoginAsync(Failing(), subject)).GetAsync($"{url}/BajaEsperando?residenteId={Guid.NewGuid()}"));

        Assert.Contains("No se ha podido cargar la baja que espera. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("Cerrar por baja<", page);
    }

    /// <summary>Al volver a enseñar el formulario tras un error, si no se puede leer el aviso lo dice; el cierre lo vuelve a comprobar la base de datos.</summary>
    [Theory]
    [InlineData(false, "/Enfermeria")]
    [InlineData(true, "/Medicina")]
    public async Task ElFormulario_SiAlVolverNoPuedeLeerElAviso_LoDice(bool medicine, string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(factory, seed.Admin);
        var who = medicine ? seed.Doctor : seed.Nurse;
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Sin Leer");
        var eventId = await RegisterEventAsync(await LoginAsync(factory, who), residentId, area);
        await NotifyAsync(admin, residentId);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var revision = await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

        var failing = await LoginAsync(Failing(), who);
        var page = await BodyAsync(await failing.PostAsync($"{area}/CerrarPorBaja", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await failing.GetStringAsync($"{area}/RegistrarEvento?residenteId={residentId}"), "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = revision.ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Motivo"] = "", ["Form.Comunicacion"] = "NoComunicar",
        })));

        Assert.Contains("No se ha podido comprobar ahora el aviso de baja.", page);
        Assert.Contains("Escribe el motivo del cierre por baja.", page);
    }

    private WebApplicationFactory<Program> Failing() => factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        services.AddScoped(_ => DispatchProxy.Create<IDischargeClosureDirectory, ClinicoFalloDeLecturaPagesTests.FailingPort>())));
}
