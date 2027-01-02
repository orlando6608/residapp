using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Data.SqlClient;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Baseline;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using ResidApp.Web.Correo;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>Camino feliz a través de ResidApp.Web de verdad (Kestrel de pruebas + pipeline HTTP real):
/// sesión abierta con la entrada de pruebas (EntradaDePruebas) y alta de residente (Residents/Create). Automatiza lo verificado
/// manualmente por curl durante el cableado inicial de la Web.</summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class CambiaLaBaseSinParalelismo
{
    public const string Name = "CambiaLaBaseSinParalelismo";
}

public class ResidentsFlowTests : IClassFixture<ResidentsFlowTests.WebAppFactory>, IDisposable
{
    private readonly WebAppFactory _factory;

    public ResidentsFlowTests(WebAppFactory factory) => _factory = factory;

    public void Dispose() => _factory.DisposeCopies();

    [Fact]
    public async Task LoginAndCreateResident_GoldenPath_Succeeds()
    {
        var seed = await SeedAsync();
        var client = _factory.CreateClient();

        (await SesionTests.PostLoginAsync(client, seed.ExternalSubject)).EnsureSuccessStatusCode();

        var createPage = await client.GetStringAsync("/Residents/Create");

        var response = await client.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Funcional",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }));

        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("Id del residente", body);
    }

    [Fact]
    public async Task Create_RegistraLosFamiliaresDeContacto_ConLaAppEntera_YRechazaUnaFilaAMedias()
    {
        // El alta con familiares por la app real y el usuario limitado: pasan por la seguridad por filas de familiares y contacto urgente.
        var seed = await SeedAsync();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var partialName = $"Residente Familia A Medias {suffix}";
        var completeName = $"Residente Familia {suffix}";
        var admin = await LoginAsync(seed.ExternalSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var page = await admin.GetStringAsync("/Residents/Create");
        Assert.Contains("Familiares de contacto", page);
        Assert.Contains("name=\"Familiares[2].NombreVisible\"", page);
        Dictionary<string, string> Form(string name) => new()
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(page, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = name,
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Mujer",
        };

        var partial = Form(partialName);
        partial["Familiares[0].NombreVisible"] = "Ana Ruiz";
        var rejected = WebUtility.HtmlDecode(await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(partial))).Content.ReadAsStringAsync());

        var complete = Form(completeName);
        complete["Familiares[0].NombreVisible"] = "Ana Ruiz";
        complete["Familiares[0].Relacion"] = "Hija";
        complete["Familiares[0].Telefono"] = "600123456";
        complete["Familiares[0].Referente"] = "true";
        complete["Familiares[1].NombreVisible"] = "Luis Gil";
        complete["Familiares[1].Relacion"] = "Sobrino";
        complete["Familiares[1].Telefono"] = "600765432";
        complete["Familiares[1].TutorLegal"] = "true";
        complete["Familiares[0].ContactoPrioritario"] = "true";
        complete["Familiares[1].ContactoPrioritario"] = "true";
        var noPriority = Form($"Residente Familia Sin Prioritario {suffix}");
        noPriority["Familiares[0].NombreVisible"] = "Ana Ruiz";
        noPriority["Familiares[0].Relacion"] = "Hija";
        noPriority["Familiares[0].Telefono"] = "600123456";
        var rejectedNoPriority = WebUtility.HtmlDecode(await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(noPriority))).Content.ReadAsStringAsync());
        var created = await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(complete));

        Assert.Contains("Revisa los familiares", rejected);
        Assert.Contains("al menos un contacto prioritario", rejectedNoPriority);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.residentes WHERE nombre_visible = @partialName", new { partialName }));
        Assert.Contains("Id del residente", await created.Content.ReadAsStringAsync());
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.residentes_familiares l JOIN dbo.residentes r ON r.id = l.residente_id
             WHERE r.nombre_visible = @completeName
            """, new { completeName }));
        Assert.Equal(new[] { "Ana Ruiz", "Luis Gil" }, (await connection.QueryAsync<string>("""
            SELECT f.nombre_visible FROM dbo.residentes_contacto_urgente d
              JOIN dbo.residentes_familiares l ON l.id = d.vinculo_id JOIN dbo.familiares f ON f.id = l.familiar_id
              JOIN dbo.residentes r ON r.id = d.residente_id WHERE r.nombre_visible = @completeName ORDER BY d.numero
            """, new { completeName })).ToArray());
    }

    [Fact]
    public async Task Create_LaUnidadSeEligeEntreLasDelAmbito_YSusErroresSalenEnEspañol()
    {
        var seed = await SeedAsync();
        var client = _factory.CreateClient();
        (await SesionTests.PostLoginAsync(client, seed.ExternalSubject)).EnsureSuccessStatusCode();

        // Con una sola unidad, ya viene elegida.
        var singleUnitPage = await client.GetStringAsync("/Residents/Create");
        var secondUnitId = await GrantUnitAsync(seed, "Planta funcional dos");
        var createPage = await client.GetStringAsync("/Residents/Create");
        async Task<string> PostWithUnitAsync(string unit) => WebUtility.HtmlDecode(await (await client.PostAsync(
            "/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
                ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
                ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
                ["CentroId"] = seed.CenterId.ToString(),
                ["UnidadId"] = unit,
                ["NombreVisible"] = "Residente Funcional",
                ["FechaNacimiento"] = "1938-02-20",
                ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
            }))).Content.ReadAsStringAsync());
        var empty = await PostWithUnitAsync("");
        var malformed = await PostWithUnitAsync("no-es-un-guid");

        Assert.Contains($"<option selected=\"selected\" value=\"{seed.UnitId}\">", singleUnitPage);
        Assert.DoesNotContain("Elige una unidad", singleUnitPage);
        Assert.Contains("<option value=\"\">Elige una unidad</option>", createPage);
        Assert.Contains($"<option value=\"{secondUnitId}\">Planta funcional dos</option>", createPage);
        Assert.Contains($"<option value=\"{seed.UnitId}\">", createPage);
        Assert.DoesNotContain(Guid.Empty.ToString(), createPage);
        Assert.Contains("Elige la unidad.", WebUtility.HtmlDecode(createPage));
        Assert.Contains("Elige la unidad.", empty);
        Assert.Contains("«no-es-un-guid» no es un valor válido para Unidad.", malformed);
        // Los campos ocultos (ámbito, centro, operación) conservan su mensaje por defecto: no los rellena el usuario.
        foreach (var field in new[] { "Unidad", "Nombre completo", "Fecha de nacimiento", "Sexo documentado", "Referencia interna" })
        {
            Assert.DoesNotContain($"The {field} field", createPage + empty + malformed);
        }

        Assert.DoesNotContain("The field ", createPage);
        Assert.DoesNotContain("is not valid", empty + malformed);
    }

    [Fact]
    public async Task BaselineDirection_ElResidenteSeEligeDeLaLista_YElAmbitoSaleDelActivo()
    {
        // Administración da de alta un residente y Dirección Clínica, en el mismo centro y unidad, lo consulta.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Consulta Dirección",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var direccion = await LoginAsync(await GrantDirectionAsync(seed));

        var queryPage = WebUtility.HtmlDecode(await direccion.GetStringAsync("/Baseline/Direction"));
        async Task<(HttpStatusCode Status, string Body)> QueryAsync(string resident)
        {
            var response = await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(queryPage, "__RequestVerificationToken"),
                ["OperacionId"] = Guid.NewGuid().ToString(),
                ["ResidenteId"] = resident,
                ["TipoRecurso"] = "BASELINE_HISTORY",
                ["Proposito"] = "CONTINUIDAD_ASISTENCIAL",
                ["Justificacion"] = "Revisión de continuidad de un caso (prueba funcional).",
            }));
            return (response.StatusCode, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
        var empty = await QueryAsync("");
        var chosen = await QueryAsync(residentId);

        Assert.NotEmpty(residentId);
        Assert.Contains($"<option value=\"{residentId}\">Residente Consulta Dirección (", queryPage);
        Assert.Contains("<option value=\"\">Elige un residente</option>", queryPage);
        Assert.DoesNotContain("name=\"AmbitoPerfilId\"", queryPage);
        Assert.DoesNotContain("name=\"CentroId\"", queryPage);
        Assert.Equal(HttpStatusCode.OK, empty.Status);
        Assert.Contains("Elige el residente.", empty.Body);
        Assert.Equal(HttpStatusCode.OK, chosen.Status);
        // La consulta se autoriza con el ámbito activo y el residente elegido; como aún no tiene ningún basal firmado, el
        // resultado lo dice en vez de denegar.
        Assert.Contains("Historial de basal auditado", chosen.Body);
        Assert.Contains("Este residente todavía no tiene ningún basal firmado.", chosen.Body);
        Assert.DoesNotContain("No se puede acceder a esta operación.", chosen.Body);
    }

    [Fact]
    public async Task BaselineDirection_LaDeclaracionDeAcceso_ExigeFinalidadYJustificacion_ValeParaElResidente_YTerminaAlSalirOCambiarDeAmbito()
    {
        // CJ (2026-10-06): finalidad y justificación obligatorias, una declaración por residente que vale 1 hora, y termina al cambiar
        // de residente, de ámbito o al cerrar sesión. Por la app real, con el usuario limitado.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentOne = await CreateResidentAsync(admin, seed, "Residente Declaracion Uno Funcional");
        var residentTwo = await CreateResidentAsync(admin, seed, "Residente Declaracion Dos Funcional");
        var directionSubject = await GrantDirectionAsync(seed);
        var direccion = await LoginAsync(directionSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var page = WebUtility.HtmlDecode(await direccion.GetStringAsync("/Baseline/Direction"));

        async Task<string> QueryAsync(string resident, string? purpose, string? justification)
        {
            var fields = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["OperacionId"] = Guid.NewGuid().ToString(),
                ["ResidenteId"] = resident,
                ["TipoRecurso"] = "BASELINE_HISTORY",
            };
            if (purpose is not null) fields["Proposito"] = purpose;
            if (justification is not null) fields["Justificacion"] = justification;
            return WebUtility.HtmlDecode(await (await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }
        Task<int> OpenDeclarationsAsync() => connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.declaraciones_acceso_clinico d JOIN dbo.cuentas c ON c.id = d.cuenta_id
             WHERE c.sujeto_externo = @directionSubject AND d.terminada_en IS NULL AND d.caduca_en > SYSUTCDATETIME()
            """, new { directionSubject });

        var withoutJustification = await QueryAsync(residentOne, "CONTINUIDAD_ASISTENCIAL", "   ");
        var withoutPurpose = await QueryAsync(residentOne, null, "Revisión de un seguimiento vencido (prueba funcional).");
        var oldPurpose = await QueryAsync(residentOne, "SUPERVISION_CLINICA", "Una finalidad que ya no se ofrece.");
        var declaredNothing = await OpenDeclarationsAsync();

        var first = await QueryAsync(residentOne, "CONTINUIDAD_ASISTENCIAL", "Revisión de un seguimiento vencido (prueba funcional).");
        var openAfterFirst = await OpenDeclarationsAsync();
        var minutes = await connection.ExecuteScalarAsync<int>("""
            SELECT TOP 1 DATEDIFF(MINUTE, d.creada_en, d.caduca_en) FROM dbo.declaraciones_acceso_clinico d
             WHERE d.residente_id = @residentOne
             ORDER BY d.creada_en DESC
            """, new { residentOne });
        var rememberedPage = WebUtility.HtmlDecode(await direccion.GetStringAsync($"/Baseline/Direction?residenteId={residentOne}"));
        var reused = await QueryAsync(residentOne, null, null);
        var openAfterReuse = await OpenDeclarationsAsync();
        var other = await QueryAsync(residentTwo, null, null);
        var otherDeclared = await QueryAsync(residentTwo, "INCIDENCIA_RECLAMACION", "Reclamación familiar registrada (prueba funcional).");
        var openAfterOther = await OpenDeclarationsAsync();
        var backToOne = await QueryAsync(residentOne, null, null);

        (await direccion.PostAsync("/Acceso/Salir", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
        }))).EnsureSuccessStatusCode();
        var openAfterLogout = await OpenDeclarationsAsync();

        Assert.Contains("Escribe una justificación breve del acceso.", withoutJustification);
        Assert.Contains("Elige la finalidad del acceso.", withoutPurpose);
        Assert.Contains("Elige la finalidad del acceso.", oldPurpose);
        Assert.Equal(0, declaredNothing);
        Assert.Contains("Historial de basal auditado", first);
        Assert.Contains("Finalidad declarada:", first);
        Assert.Equal(1, openAfterFirst);
        Assert.Equal(60, minutes);
        Assert.Contains("Ya has declarado la finalidad del acceso para este residente", rememberedPage);
        Assert.Contains("Historial de basal auditado", reused);
        Assert.Equal(1, openAfterReuse);
        // Otro residente: la declaración del primero no sirve; al declarar de nuevo, la anterior termina.
        Assert.Contains("Elige la finalidad del acceso.", other);
        Assert.Contains("Historial de basal auditado", otherDeclared);
        Assert.Equal(1, openAfterOther);
        Assert.Contains("Elige la finalidad del acceso.", backToOne);
        Assert.Equal(0, openAfterLogout);
    }

    [Fact]
    public async Task BaselineDirection_LaLineaTemporal_TraeLaListaYLaSemana_EnUnSoloAcceso_SinEnlacesAEventos()
    {
        var seed = await SeedAsync();
        var residentId = await CreateResidentAsync(await LoginAsync(seed.ExternalSubject), seed, "Residente Semana Direccion");
        // Registros con evento y con informe de derivación: los que en Enfermería y Medicina llevan enlaces.
        var direccion = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped(provider =>
            LineaTemporalSemanaTests.Fake<IChangeInboxDirectory>(ActivatorUtilities.CreateInstance<SqlChangeInboxDirectory>(provider),
                (nameof(IChangeInboxDirectory.ListDirectionTimelineAsync), () => Task.FromResult(LineaTemporalSemanaTests.Entries)))))).CreateClient();
        (await SesionTests.PostLoginAsync(direccion, await GrantDirectionAsync(seed))).EnsureSuccessStatusCode();

        var page = WebUtility.HtmlDecode(await (await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await direccion.GetStringAsync("/Baseline/Direction"), "__RequestVerificationToken"),
            ["OperacionId"] = Guid.NewGuid().ToString(), ["ResidenteId"] = residentId, ["TipoRecurso"] = "RESIDENT_TIMELINE",
            ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión de continuidad de un caso (prueba funcional).",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Línea temporal auditada", page);
        Assert.Contains(">Lista</button>", page);
        Assert.Contains(">Semana</button>", page);
        Assert.Contains("src=\"/js/linea-temporal.js", page);
        // Los registros salen en las dos; sin enlaces a pantallas de otros perfiles ni marca en la dirección.
        Assert.All(LineaTemporalSemanaTests.Entries, e => Assert.True(Regex.Matches(page, $">{TimelineDisplay.Title(e)}</span>").Count >= 2));
        Assert.DoesNotContain("Ver evento", page);
        Assert.DoesNotContain("Descargar PDF", page);
        Assert.DoesNotContain("eventoId=", page);
        Assert.Contains("data-recordar=\"no\"", page);
        // Las dos vistas llegan con la misma lectura: cambiar de pestaña no es otro acceso.
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ' AND tipo_recurso = 'RESIDENT_TIMELINE'",
            new { residentId = Guid.Parse(residentId) }));
    }

    /// <summary>Un historial largo se reparte en tramos (TimelineChunk). Para Dirección todos son la misma consulta: una sola fila en la auditoría, por muchos que se abran y aunque
    /// se vuelva a ellos (Orlando, 2026-12-26). Sus enlaces no llevan finalidad ni justificación, así que una declaración terminada no se renueva sola.</summary>
    [Fact]
    public async Task BaselineDirection_LosTramosDeLaLineaTemporal_SonLaMismaConsulta_YNoRenuevanUnaDeclaracionTerminada()
    {
        const string title = "Línea temporal auditada";
        var seed = await SeedAsync();
        var residentId = await CreateResidentAsync(await LoginAsync(seed.ExternalSubject), seed, "Residente Tramos Direccion");
        var fails = false;
        var direccion = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped(provider =>
            LineaTemporalSemanaTests.Fake<IChangeInboxDirectory>(ActivatorUtilities.CreateInstance<SqlChangeInboxDirectory>(provider),
                (nameof(IChangeInboxDirectory.ListDirectionTimelineAsync),
                    () => fails ? throw new InvalidOperationException("Fallo de prueba.") : Task.FromResult(LineaTemporalSemanaTests.Long)))))).CreateClient();
        (await SesionTests.PostLoginAsync(direccion, await GrantDirectionAsync(seed))).EnsureSuccessStatusCode();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<(int Reads, int Declarations)> CountsAsync() => (
            await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ'", new { residentId = Guid.Parse(residentId) }),
            await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.declaraciones_acceso_clinico WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) }));
        async Task<(string Url, string Page)> QueryAsync(string page, params (string Key, string Value)[] more)
        {
            var fields = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(page, "OperacionId"),
                ["ResidenteId"] = residentId, ["TipoRecurso"] = "RESIDENT_TIMELINE",
            };
            foreach (var (key, value) in more) fields[key] = value;
            var response = await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(fields));
            return (response.RequestMessage!.RequestUri!.PathAndQuery, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
        async Task<string> OpenAsync(string url) => WebUtility.HtmlDecode(await direccion.GetStringAsync(url));
        static string Link(string page, string text) => Assert.Single(Regex.Matches(page, $"<a href=\"([^\"]*)\"[^>]*>{Regex.Escape(text)}</a>")).Groups[1].Value;

        var (url, first) = await QueryAsync(await direccion.GetStringAsync("/Baseline/Direction"),
            ("Proposito", "CONTINUIDAD_ASISTENCIAL"), ("Justificacion", "Revisión de continuidad de un caso (prueba funcional)."));
        Assert.Contains("Se ven 100 de 300 registros", first);
        Assert.DoesNotContain("Unidad 10-", first);

        var older = Link(first, "Ver registros anteriores");
        Assert.Equal($"{url}&semana=2026-10-05", older);
        // Desde «Semana», el mismo tramo, abierto en su semana.
        Assert.Equal($"{older}#semana-2026-10-05", Link(first, "‹ Semana anterior"));
        var second = await OpenAsync(older);
        Assert.Contains(title, second);
        Assert.Contains("Se ven 100 de 300 registros", second);
        Assert.Contains("Unidad 10-01", second);
        Assert.DoesNotContain("Unidad 09-", second);
        var whole = await OpenAsync(Link(second, "Ver todo en una página"));
        Assert.Contains("Se ven los 300 registros", whole);
        Assert.Equal(url, Link(whole, "Ver por tramos"));
        foreach (var again in new[] { url, older, older })
        {
            Assert.Contains("Se ven 100 de 300 registros", await OpenAsync(again));
        }
        Assert.Equal((1, 1), await CountsAsync());

        // Un tramo que no se puede leer no se da por vacío. La declaración sigue vigente: no se pide otra, y el formulario que sale sirve a la primera y es otra consulta.
        fails = true;
        var unread = await OpenAsync(older);
        fails = false;
        Assert.Contains("No se ha podido completar la operación.", unread);
        Assert.Contains("Ya has declarado la finalidad del acceso para este residente", unread);
        Assert.DoesNotContain("name=\"Justificacion\"", unread);
        Assert.DoesNotContain(title, unread);
        Assert.DoesNotContain("registros en la línea temporal", unread);
        Assert.Equal((1, 1), await CountsAsync());
        Assert.Contains(title, (await QueryAsync(unread)).Page);
        Assert.Equal((2, 1), await CountsAsync());

        // Con la declaración terminada, los enlaces de una página ya abierta no enseñan nada ni la vuelven a declarar.
        await connection.ExecuteAsync("UPDATE dbo.declaraciones_acceso_clinico SET terminada_en = SYSUTCDATETIME() WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        foreach (var link in new[] { older, Link(first, "Ver todo en una página"), Link(whole, "Ver por tramos") })
        {
            var ended = await OpenAsync(link);
            Assert.Contains("La declaración de acceso de este residente ya no está vigente. Indica de nuevo la finalidad y la justificación.", ended);
            Assert.DoesNotContain(title, ended);
            Assert.DoesNotContain("Unidad 20-", ended);
        }
        Assert.Equal((2, 1), await CountsAsync());
    }

    /// <summary>Recargar la primera consulta reenvía también la finalidad y la justificación: con la declaración terminada no vuelve a enseñar nada, y el formulario que sale
    /// sirve para declarar de nuevo (lleva otra operación).</summary>
    [Theory]
    [InlineData("RESIDENT_TIMELINE", "Línea temporal auditada")]
    [InlineData("CLOSED_EVENTS_HISTORY", "Eventos cerrados auditados")]
    [InlineData("CLINICAL_TRACEABILITY", "Trazabilidad clínica auditada")]
    public async Task BaselineDirection_RecargarUnaConsulta_ConLaDeclaracionTerminada_PideDeclararDeNuevo(string resource, string title)
    {
        var seed = await SeedAsync();
        var residentId = await CreateResidentAsync(await LoginAsync(seed.ExternalSubject), seed, "Residente Recarga Direccion");
        var direccion = await LoginAsync(await GrantDirectionAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> ReadsAsync() => connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ'", new { residentId = Guid.Parse(residentId) });
        async Task<string> PostAsync(Dictionary<string, string> fields) =>
            WebUtility.HtmlDecode(await (await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        Dictionary<string, string> Query(string page) => new()
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(page, "OperacionId"),
            ["ResidenteId"] = residentId, ["TipoRecurso"] = resource,
            ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión de continuidad de un caso (prueba funcional).",
        };
        var query = Query(await direccion.GetStringAsync("/Baseline/Direction"));
        Assert.Contains(title, await PostAsync(query));
        // La segunda, con la declaración vigente: el formulario ya no pide la finalidad ni la justificación.
        var second = Query(await direccion.GetStringAsync($"/Baseline/Direction?residenteId={residentId}"));
        second.Remove("Proposito");
        second.Remove("Justificacion");
        Assert.Contains(title, await PostAsync(second));
        Assert.Equal(2, await ReadsAsync());

        // Reenviar el formulario es la misma consulta: se ve lo mismo y no cuenta dos veces.
        Assert.Contains(title, await PostAsync(query));
        Assert.Contains(title, await PostAsync(second));
        Assert.Equal(2, await ReadsAsync());

        await connection.ExecuteAsync("UPDATE dbo.declaraciones_acceso_clinico SET terminada_en = SYSUTCDATETIME() WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        foreach (var (used, notice) in new[]
        {
            (query, "La declaración de acceso de este residente ya no está vigente. Indica de nuevo la finalidad y la justificación."),
            (second, "Elige la finalidad del acceso."),
        })
        {
            var reloaded = await PostAsync(used);
            Assert.Contains(notice, reloaded);
            Assert.DoesNotContain(title, reloaded);
            Assert.Equal(2, await ReadsAsync());
            Assert.Contains("name=\"Proposito\"", reloaded);
            Assert.Contains("name=\"Justificacion\"", reloaded);
            Assert.NotEqual(used["OperacionId"], ExtractValue(reloaded, "OperacionId"));
        }

        // Y con ese formulario se declara de nuevo a la primera.
        Assert.Contains(title, await PostAsync(Query(await PostAsync(second))));
        Assert.Equal(3, await ReadsAsync());
    }

    /// <summary>La consulta queda registrada al enviar el formulario. Si luego falla la lectura de lo que enseña, no sale como vacía: se dice, sin pedir otra vez la finalidad,
    /// y «Consultar» es otra consulta, con su fila.</summary>
    [Theory]
    [InlineData("RESIDENT_TIMELINE", nameof(IChangeInboxDirectory.ListDirectionTimelineAsync), "Línea temporal auditada")]
    [InlineData("CLOSED_EVENTS_HISTORY", nameof(IChangeInboxDirectory.ListDirectionClosedEventsAsync), "Eventos cerrados auditados")]
    [InlineData("CLINICAL_TRACEABILITY", nameof(IChangeInboxDirectory.ListDirectionTraceabilityAsync), "Trazabilidad clínica auditada")]
    public async Task BaselineDirection_SiFallaLaLecturaDelResultado_LoDice_YConsultarEsOtraConsulta(string resource, string method, string title)
    {
        var seed = await SeedAsync();
        var residentId = await CreateResidentAsync(await LoginAsync(seed.ExternalSubject), seed, "Residente Lectura Fallida");
        var direccion = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IChangeInboxDirectory>(services, method))).CreateClient();
        (await SesionTests.PostLoginAsync(direccion, await GrantDirectionAsync(seed))).EnsureSuccessStatusCode();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var page = await direccion.GetStringAsync("/Baseline/Direction");
        foreach (var rows in new[] { 1, 2 })
        {
            var used = ExtractValue(page, "OperacionId");
            page = WebUtility.HtmlDecode(await (await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = used, ["ResidenteId"] = residentId, ["TipoRecurso"] = resource,
                ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión de continuidad de un caso (prueba funcional).",
            }))).Content.ReadAsStringAsync());

            Assert.Contains("No se ha podido completar la operación.", page);
            Assert.Contains("Ya has declarado la finalidad del acceso para este residente", page);
            Assert.DoesNotContain(title, page);
            Assert.NotEqual(used, ExtractValue(page, "OperacionId"));
            Assert.Equal(rows, await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ'", new { residentId = Guid.Parse(residentId) }));
        }
    }

    /// <summary>Si después de consultar el basal se firma otro (aquí, el primero), recargar no dice que no hay ninguno ni enseña el nuevo sin su fila: pide consultar de nuevo.</summary>
    [Fact]
    public async Task BaselineDirection_RecargarElBasal_TrasFirmarseOtro_PideConsultarDeNuevo()
    {
        const string none = "Este residente todavía no tiene ningún basal firmado.", title = "Basal vigente auditado";
        var seed = await SeedAsync();
        var residentId = await CreateResidentAsync(await LoginAsync(seed.ExternalSubject), seed, "Residente Basal Recarga");
        var direccion = await LoginAsync(await GrantDirectionAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> ReadsAsync() => connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ'", new { residentId = Guid.Parse(residentId) });
        async Task<(string Url, string Page)> QueryAsync(string form)
        {
            var response = await direccion.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(form, "OperacionId"),
                ["ResidenteId"] = residentId, ["TipoRecurso"] = "BASELINE_CURRENT",
                ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = "Revisión del basal (prueba funcional).",
            }));
            return (response.RequestMessage!.RequestUri!.PathAndQuery, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }

        var (url, page) = await QueryAsync(await direccion.GetStringAsync("/Baseline/Direction"));
        Assert.Contains(none, page);
        Assert.Contains(none, WebUtility.HtmlDecode(await direccion.GetStringAsync(url)));
        await SignFirstBaselineAsync(seed, residentId);

        var reloaded = WebUtility.HtmlDecode(await direccion.GetStringAsync(url));
        Assert.Contains("No se ha podido repetir esta consulta. Pulsa «Consultar» para hacerla de nuevo.", reloaded);
        Assert.DoesNotContain(none, reloaded);
        Assert.DoesNotContain(title, reloaded);
        Assert.Equal(0, await ReadsAsync());

        Assert.Contains(title, (await QueryAsync(reloaded)).Page);
        Assert.Equal(1, await ReadsAsync());
    }

    /// <summary>El envío manda al resultado, que tiene su propia dirección: recargar o volver con «Atrás» no reenvía el formulario. Esa dirección solo repite una consulta ya
    /// hecha por esa cuenta y con su declaración vigente; ni inventada ni abierta por otra persona enseña nada o deja una fila (dpo-residapp, 2026-12-26).</summary>
    [Fact]
    public async Task BaselineDirection_ElResultadoTieneSuDireccion_QueSoloRepiteEsaConsulta()
    {
        const string title = "Línea temporal auditada", repeat = "No se ha podido repetir esta consulta. Pulsa «Consultar» para hacerla de nuevo.",
            ended = "La declaración de acceso de este residente ya no está vigente. Indica de nuevo la finalidad y la justificación.";
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Resultado Direccion");
        var otherResidentId = await CreateResidentAsync(admin, seed, "Residente Resultado Otro");
        var subject = await GrantDirectionAsync(seed);
        var (direccion, otherDirection) = (await LoginAsync(subject), await LoginAsync(await GrantDirectionAsync(seed)));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> ReadsAsync() => connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE residente_id = @residentId AND accion_codigo = 'CLINICAL_DETAIL_READ'", new { residentId = Guid.Parse(residentId) });
        static async Task<(string Url, string Page)> QueryAsync(HttpClient client, string resident, string justification)
        {
            var response = await client.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync("/Baseline/Direction"), "__RequestVerificationToken"),
                ["OperacionId"] = Guid.NewGuid().ToString(), ["ResidenteId"] = resident, ["TipoRecurso"] = "RESIDENT_TIMELINE",
                ["Proposito"] = "CONTINUIDAD_ASISTENCIAL", ["Justificacion"] = justification,
            }));
            return (response.RequestMessage!.RequestUri!.PathAndQuery, WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
        static async Task<string> OpenAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        var (url, page) = await QueryAsync(direccion, residentId, "Motivo primero (prueba funcional).");
        Assert.Contains(title, page);
        Assert.Contains("Finalidad declarada:", page);
        Assert.Matches($"^/Baseline/Direction\\?residenteId={residentId}&tipoRecurso=RESIDENT_TIMELINE&operacionId=[0-9a-f-]{{36}}$", url);
        Assert.True((await direccion.GetAsync(url)).Headers.CacheControl!.NoStore);
        Assert.Contains(title, await OpenAsync(direccion, url));
        Assert.Equal(1, await ReadsAsync());

        // Una dirección inventada o cambiada a mano, aun con la declaración vigente; el formulario no vuelve a pedirla.
        foreach (var changed in new[] { Regex.Replace(url, "operacionId=.*", $"operacionId={Guid.NewGuid()}"), url.Replace("RESIDENT_TIMELINE", "CLINICAL_TRACEABILITY") })
        {
            var refused = await OpenAsync(direccion, changed);
            Assert.Contains(repeat, refused);
            Assert.Contains("Ya has declarado la finalidad del acceso para este residente", refused);
            Assert.DoesNotContain("auditada</h1>", refused);
            Assert.DoesNotContain(url[^36..], refused);
        }

        // Otra persona de Dirección, sin declaración y con la suya.
        Assert.Contains(ended, await OpenAsync(otherDirection, url));
        await QueryAsync(otherDirection, residentId, "Motivo de otra persona (prueba funcional).");
        var foreign = await OpenAsync(otherDirection, url);
        Assert.Contains(repeat, foreign);
        Assert.DoesNotContain(title, foreign);
        Assert.Equal(2, await ReadsAsync());

        // Su declaración terminó al declarar para otro residente; una nueva para este, aun con el mismo motivo, no la resucita.
        await QueryAsync(direccion, otherResidentId, "Motivo de otro residente (prueba funcional).");
        var closed = await OpenAsync(direccion, url);
        Assert.Contains(ended, closed);
        Assert.Contains("name=\"Justificacion\"", closed);
        Assert.DoesNotContain("Elige la finalidad del acceso.", closed);
        Assert.DoesNotContain(title, closed);
        await QueryAsync(direccion, residentId, "Motivo primero (prueba funcional).");
        var old = await OpenAsync(direccion, url);
        Assert.Contains(repeat, old);
        Assert.DoesNotContain(title, old);
        Assert.Equal(3, await ReadsAsync());

        // Sin poder leer la declaración no se enseña nada ni se da por terminada.
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.FindActiveAccessDeclarationAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        // La que crea la declaración se enseña sin pasar por su dirección, que no podría comprobarla.
        Assert.Contains(title, (await QueryAsync(failing, residentId, "Motivo sin leer (prueba funcional).")).Page);
        var unread = await OpenAsync(failing, url);
        Assert.Contains("No se ha podido comprobar la declaración de acceso de este residente. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain(ended, unread);
        Assert.DoesNotContain(title, unread);
        Assert.DoesNotContain(">Consultar</button>", unread);

        // Sin el permiso clínico, tampoco la suya con la declaración vigente.
        var (mine, _) = await QueryAsync(direccion, residentId, "Motivo de antes de perder el permiso (prueba funcional).");
        Assert.Contains(title, await OpenAsync(direccion, mine));
        Assert.Equal(1, await connection.ExecuteAsync("""
            UPDATE permission SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = account.id FROM dbo.permisos_perfil permission
              JOIN dbo.ambitos_perfil scope ON scope.id = permission.ambito_perfil_id JOIN dbo.cuentas account ON account.id = scope.cuenta_id
             WHERE account.sujeto_externo = @subject AND permission.permiso_codigo = 'CLINICAL_DETAIL_READ'
            """, new { subject }));
        var reads = await ReadsAsync();
        var revoked = await OpenAsync(direccion, mine);
        Assert.Contains("No se puede acceder a esta operación.", revoked);
        Assert.DoesNotContain(title, revoked);
        Assert.Equal(reads, await ReadsAsync());
    }

    [Fact]
    public async Task EnfermeriaBasal_CreaYCancelaUnBorrador_ConLaAppEntera()
    {
        // Recorrido por la app real con cookie y ámbito: con la app conectada como usuario limitado
        // (RESIDAPP_TEST_APP_CONNECTION_STRING) pasa por la seguridad por filas de las tablas del basal.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Borrador Funcional",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);

        var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
        var afterCreate = WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = Guid.NewGuid().ToString(),
            ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta",
            ["FechaInformacionComun"] = "2026-10-06",
        }))).Content.ReadAsStringAsync());
        // Cambio de perfil en otra pestaña: el formulario se abrió con otro ámbito (campo AmbitoPerfilId) y no se guarda nada; el aviso lo explica.
        var openedScope = ExtractValue(afterCreate, "AmbitoPerfilId");
        var afterOtherTab = WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(afterCreate, "__RequestVerificationToken"),
            ["AmbitoPerfilId"] = Guid.NewGuid().ToString(),
            ["ResidenteId"] = residentId,
            ["Motivo"] = "Desde otra pestaña",
        }))).Content.ReadAsStringAsync());
        var withoutReason = WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(afterCreate, "__RequestVerificationToken"),
            ["AmbitoPerfilId"] = openedScope,
            ["ResidenteId"] = residentId,
            ["Motivo"] = "   ",
        }))).Content.ReadAsStringAsync());
        // Un motivo más largo de lo que admite la base (1000): se dice que es largo, no que falta.
        var tooLong = WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(afterCreate, "__RequestVerificationToken"),
            ["AmbitoPerfilId"] = openedScope,
            ["ResidenteId"] = residentId,
            ["Motivo"] = new string('a', 1001),
        }))).Content.ReadAsStringAsync());
        var afterCancel = WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(afterCreate, "__RequestVerificationToken"),
            ["AmbitoPerfilId"] = openedScope,
            ["ResidenteId"] = residentId,
            ["Motivo"] = "Prueba funcional de la seguridad por filas",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Borrador creado.", afterCreate);
        Assert.Contains("Has cambiado de perfil o de centro en otra pestaña", afterOtherTab);
        Assert.Contains("Indica un motivo para cancelar el borrador.", withoutReason);
        Assert.DoesNotContain("Borrador cancelado.", withoutReason);
        Assert.Contains("No se ha cancelado: el motivo es demasiado largo. Acórtalo y vuelve a intentarlo.", tooLong);
        Assert.DoesNotContain("data-foco-aviso>Indica un motivo", tooLong);
        Assert.DoesNotContain("Borrador cancelado.", tooLong);
        // El aviso se lleva el foco, que si no se queda en el formulario, abajo (data-foco-aviso, site.js).
        Assert.Matches(@"role=""alert"" tabindex=""-1"" data-foco-aviso>No se ha cancelado: el motivo es demasiado largo", tooLong);
        Assert.Matches(@"role=""status"" tabindex=""-1"" data-foco-aviso>Borrador cancelado\.", afterCancel);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.basales_borrador WHERE residente_id = @residentId", new { residentId }));
    }

    [Fact]
    public async Task Enfermeria_CorrigeElBarthelYaGuardadoDeUnBorrador_ConLaAppEntera()
    {
        // Antes del 0132 el segundo guardado fallaba: se borraba la valoración anterior con sus ítems dentro. En CI la app va con el usuario limitado,
        // que no puede borrar ítems sueltos.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Barthel Corregido");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
        await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-10-06",
        }));

        async Task<string> SaveAsync(string comer)
        {
            var form = await nurse.GetStringAsync($"/EnfermeriaBasal/Barthel?residenteId={residentId}");
            var fields = BarthelCatalog.Options.ToDictionary(o => $"Opciones[{o.Key.ToCode()}]", o => o.Value[0].OptionCode);
            fields["Opciones[COMER]"] = comer;
            fields["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken");
            fields["ResidenteId"] = residentId;
            fields["FechaValoracion"] = "2026-10-06";
            return WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/Barthel", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        Assert.Contains("Índice de Barthel guardado.", await SaveAsync("INDEPENDIENTE"));
        Assert.Contains("Índice de Barthel guardado.", await SaveAsync("DEPENDIENTE"));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal((90, 10), await connection.QuerySingleAsync<(int, int)>("""
            SELECT b.puntuacion_total, (SELECT COUNT(*) FROM dbo.basales_borrador_barthel_items i WHERE i.borrador_id = b.borrador_id)
              FROM dbo.basales_borrador_barthel b WHERE b.residente_id = @residentId
            """, new { residentId }));
    }

    [Fact]
    public async Task Enfermeria_SiCorrigeElBasalEnOtraPestanaDespuesDeAbrirLaConfirmacion_NoFirmaLoQueNoHaVisto_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Dos Pestañas");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
        await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-10-06",
        }));
        // Las nueve áreas, directamente: lo que se prueba es el Barthel, la confirmación y la firma.
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();
        var nurseAccount = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject });
        var owner = new OwnedActiveDraftInput(AccountId.From(nurseAccount), SystemProfile.Enfermeria, CenterId.From(seed.CenterId), ResidentId.From(Guid.Parse(residentId)));
        foreach (var (area, answer) in ResidApp.IntegrationTests.TestSupport.BaselineTestData.NineAreas())
        {
            await new SqlBaselineRepository(connections).SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }

        async Task SaveBarthelAsync(string comer)
        {
            var form = await nurse.GetStringAsync($"/EnfermeriaBasal/Barthel?residenteId={residentId}");
            var fields = BarthelCatalog.Options.ToDictionary(o => $"Opciones[{o.Key.ToCode()}]", o => o.Value[0].OptionCode);
            fields["Opciones[COMER]"] = comer;
            fields["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken");
            fields["ResidenteId"] = residentId;
            fields["FechaValoracion"] = "2026-10-06";
            Assert.Contains("Índice de Barthel guardado.", WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/Barthel", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync()));
        }

        async Task<string> SignFromAsync(string confirmation, params string[] more) => WebUtility.HtmlDecode(await (await nurse.PostAsync("/Baseline/Sign", new FormUrlEncodedContent(
            new[] { "__RequestVerificationToken", "AmbitoPerfilId", "CentroId", "ResidenteId", "BorradorId", "RevisionBorradorEsperada", "OperacionId" }.Concat(more)
                .ToDictionary(name => name, name => ExtractValue(confirmation, name))))).Content.ReadAsStringAsync());
        Task<int> SignedAsync() => connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.basales_version WHERE residente_id = @residentId", new { residentId });

        await SaveBarthelAsync("INDEPENDIENTE");
        var firstTab = await nurse.GetStringAsync($"/EnfermeriaBasal/Confirmar?residenteId={residentId}");
        Assert.Contains("100 / 100", firstTab);
        await SaveBarthelAsync("DEPENDIENTE");

        var afterOldTab = await SignFromAsync(firstTab);

        Assert.Equal(0, await SignedAsync());
        Assert.Contains("El borrador ha cambiado desde que abriste esta pantalla, así que no se ha firmado. Revísalo aquí y vuelve a firmarlo.", afterOldTab);
        Assert.Contains("90 / 100", afterOldTab);
        // Una confirmación abierta antes de que llevara «VistoHasta»: se rechaza igual, sin decir qué ha cambiado.
        Assert.DoesNotContain("Ha cambiado", afterOldTab);

        // Qué bloques nombra el aviso (por su enlace) y cuántas tarjetas llevan la etiqueta.
        static (string Links, int Badges) Changed(string html) => (
            string.Join(" ", Regex.Matches(html, "<a class=\"alert-link\" href=\"(#[a-z-]+)\">").Select(m => m.Groups[1].Value)),
            Regex.Matches(html, ">Ha cambiado</span>").Count);
        var seen = await nurse.GetStringAsync($"/EnfermeriaBasal/Confirmar?residenteId={residentId}");
        Assert.Equal(("", 0), Changed(seen));
        var (mobility, mobilityAnswer) = ResidApp.IntegrationTests.TestSupport.BaselineTestData.NineAreas()[0];
        await new SqlBaselineRepository(connections).SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, mobility, mobilityAnswer, "Corregida en otra pestaña"));
        await SaveBarthelAsync("INDEPENDIENTE");

        var twoChanges = await SignFromAsync(seen, "VistoHasta");
        await SaveBarthelAsync("DEPENDIENTE");
        var oneChange = await SignFromAsync(twoChanges, "VistoHasta");

        Assert.Equal(("#area-movilidad #barthel", 2), Changed(twoChanges));
        Assert.Equal(("#barthel", 1), Changed(oneChange));
        Assert.All(new[] { "area-movilidad", "barthel" }, id => Assert.Contains($"id=\"{id}\"", oneChange));
        Assert.Equal(0, await SignedAsync());

        // Si tras el rechazo la confirmación no llega a abrirse (aquí, porque ese residente no tiene borrador), la siguiente que se abra no señala nada.
        var withoutDraft = await CreateResidentAsync(admin, seed, "Residente Sin Borrador");
        Assert.Contains("No tienes un borrador activo para este residente.", await SignFromAsync(seen.Replace(residentId, withoutDraft), "VistoHasta"));
        Assert.Equal(("", 0), Changed(await nurse.GetStringAsync($"/EnfermeriaBasal/Confirmar?residenteId={residentId}")));

        await SignFromAsync(oneChange, "VistoHasta");

        Assert.Equal(1, await SignedAsync());
        Assert.Equal(90, await connection.ExecuteScalarAsync<int>("SELECT puntuacion_total FROM dbo.basales_version_barthel WHERE residente_id = @residentId", new { residentId }));
    }

    /// <summary>La confirmación abierta por su dirección con el borrador a medias no ofrece firmar: dice qué falta, como la pantalla del borrador, y el Barthel sin
    /// guardar sale como pendiente. Con todo completo, sí ofrece firmar. El aviso de quién puede firmar no da por hecho el género de nadie.</summary>
    [Fact]
    public async Task Enfermeria_ConfirmacionConElBorradorAMedias_NoOfreceFirmar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Confirmación Temprana");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
        await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-10-06",
        }));
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();
        var nurseAccount = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject });
        var owner = new OwnedActiveDraftInput(AccountId.From(nurseAccount), SystemProfile.Enfermeria, CenterId.From(seed.CenterId), ResidentId.From(Guid.Parse(residentId)));
        var repository = new SqlBaselineRepository(connections);
        var url = $"/EnfermeriaBasal/Confirmar?residenteId={residentId}";
        const string missing = "Completa las nueve áreas y el índice de Barthel para poder confirmar y firmar.";
        const string whoSigns = "Solo puede firmarla quien creó este borrador, con el mismo perfil.";

        var empty = WebUtility.HtmlDecode(await nurse.GetStringAsync(url));
        foreach (var (area, answer) in ResidApp.IntegrationTests.TestSupport.BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }
        var withoutBarthel = WebUtility.HtmlDecode(await nurse.GetStringAsync(url));
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(
            owner, new DateOnly(2026, 10, 6), ResidApp.IntegrationTests.TestSupport.BaselineTestData.FullBarthelItems()));
        var complete = WebUtility.HtmlDecode(await nurse.GetStringAsync(url));

        Assert.All(new[] { empty, withoutBarthel }, page =>
        {
            Assert.Contains(missing, page);
            Assert.DoesNotContain("Firmar estado basal", page);
            Assert.DoesNotContain("action=\"/Baseline/Sign\"", page);
            Assert.Contains("<p class=\"mb-0\">Pendiente</p>", page);
            Assert.DoesNotContain("/ 100", page);
        });
        Assert.Contains("100 / 100", complete);
        Assert.Contains("Firmar estado basal", complete);
        Assert.Contains("action=\"/Baseline/Sign\"", complete);
        Assert.DoesNotContain(missing, complete);
        Assert.All(new[] { empty, withoutBarthel, complete }, page =>
        {
            Assert.Contains(whoSigns, page);
            Assert.DoesNotContain("tú mismo", page);
        });
    }

    /// <summary>El acceso al basal, en las dos fichas y en la pantalla del borrador, solo con el permiso que toca: el del primer basal si no hay uno firmado y el
    /// de reevaluar si lo hay. Con el otro solo, en su lugar se dice cuál falta (antes salía el botón y, al crear el borrador, «No se puede acceder a esta operación.»).</summary>
    [Theory]
    [InlineData("Enfermeria", false)]
    [InlineData("Enfermeria", true)]
    [InlineData("Medicina", false)]
    [InlineData("Medicina", true)]
    public async Task Basal_SoloSeOfreceConElPermisoQueToca_YSinElDiceCualFalta_ConLaAppEntera(string area, bool signed)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Permiso Basal {area} {signed}");
        if (signed)
        {
            await SignFirstBaselineAsync(seed, residentId);
        }
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var (right, wrong) = signed ? ("BASELINE_REEVALUATE", "BASELINE_INITIAL_COMPLETE") : ("BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task GrantOnlyAsync(string permission, bool revokeOthers) => await connection.ExecuteAsync("""
            UPDATE pp SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = p.cuenta_id
              FROM dbo.permisos_perfil pp JOIN dbo.ambitos_perfil p ON p.id = pp.ambito_perfil_id JOIN dbo.cuentas c ON c.id = p.cuenta_id
             WHERE @revokeOthers = 1 AND c.sujeto_externo = @subject AND pp.revocado_en IS NULL;
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), p.id, p.centro_id, @permission, SYSUTCDATETIME(), p.cuenta_id
              FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @subject;
            """, new { subject, permission, revokeOthers });
        var client = await LoginAsync(subject);
        async Task<(string Sheet, string Draft)> ReadAsync() => (
            WebUtility.HtmlDecode(await client.GetStringAsync($"/{area}/Residente?residenteId={residentId}")),
            WebUtility.HtmlDecode(await client.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}")));
        var button = signed ? "Iniciar reevaluación" : "Crear borrador de basal";
        var missing = signed
            ? "Para reevaluar el basal hace falta el permiso «Reevaluar el basal»: pídeselo a Administración."
            : "Para crear el basal hace falta el permiso «Basal inicial (al alta)»: pídeselo a Administración.";

        await GrantOnlyAsync(wrong, revokeOthers: true);
        var without = await ReadAsync();
        await GrantOnlyAsync(right, revokeOthers: true);
        var with = await ReadAsync();

        Assert.Contains(missing, without.Sheet);
        Assert.DoesNotContain(button, without.Sheet);
        Assert.Contains(missing, without.Draft);
        Assert.DoesNotContain("/EnfermeriaBasal/CrearBorrador", without.Draft);
        Assert.Contains(button, with.Sheet);
        Assert.DoesNotContain(missing, with.Sheet);
        Assert.Contains("/EnfermeriaBasal/CrearBorrador", with.Draft);
        Assert.DoesNotContain(missing, with.Draft);
    }

    /// <summary>Si ya hay un borrador activo de otra persona, la pantalla del borrador dice de qué perfil es (CJ, guía 3, prueba 5), nunca quién, y no ofrece
    /// crear otro (antes decía «No hay ningún borrador activo para este residente.» y, al crearlo, «Revisa los datos de la operación.»). Quien lo empezó lo sigue
    /// viendo como suyo y, cuando lo cancela, los demás ya pueden crear el suyo.</summary>
    [Theory]
    [InlineData("Enfermeria", "Enfermeria", "Enfermería")]
    [InlineData("Enfermeria", "Medicina", "Enfermería")]
    [InlineData("Medicina", "Enfermeria", "Medicina")]
    public async Task BorradorDelBasal_DeOtraPersona_DiceDeQuePerfilEs_YNoOfreceCrearOtroHastaQueSeCancela_ConLaAppEntera(string ownerArea, string viewerArea, string label)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Borrador Ajeno {ownerArea} {viewerArea}");
        async Task<HttpClient> ClinicianAsync(string area)
        {
            if (area == "Enfermeria")
            {
                return await LoginAsync(await GrantNursingAsync(seed));
            }
            var subject = await GrantMedicineAsync(seed);
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), p.id, p.centro_id, 'BASELINE_INITIAL_COMPLETE', SYSUTCDATETIME(), p.cuenta_id
                  FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @subject
                """, new { subject });
            return await LoginAsync(subject);
        }
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";
        var owner = await ClinicianAsync(ownerArea);
        var viewer = await ClinicianAsync(viewerArea);
        var created = WebUtility.HtmlDecode(await (await owner.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await owner.GetStringAsync(url), "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        }))).Content.ReadAsStringAsync());

        var page = WebUtility.HtmlDecode(await viewer.GetStringAsync(url));
        var own = WebUtility.HtmlDecode(await owner.GetStringAsync(url));
        await owner.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(own, "__RequestVerificationToken"), ["ResidenteId"] = residentId, ["Motivo"] = "Prueba de borrador ajeno",
        }));
        var afterCancel = WebUtility.HtmlDecode(await viewer.GetStringAsync(url));

        Assert.Contains("Borrador creado.", created);
        Assert.Contains($"Ya hay un borrador activo de {label} para este residente. Mientras siga abierto no se puede crear otro.", page);
        Assert.DoesNotContain("No hay ningún borrador activo", page);
        Assert.DoesNotContain("/EnfermeriaBasal/CrearBorrador", page);
        Assert.Contains("Borrador activo", own);
        Assert.DoesNotContain("Ya hay un borrador activo de", own);
        Assert.Contains("/EnfermeriaBasal/CrearBorrador", afterCancel);
        Assert.DoesNotContain("Ya hay un borrador activo de", afterCancel);
    }

    /// <summary>Una cuenta con Enfermería y Medicina en el centro empieza el borrador como Enfermería: como Medicina no es suyo (desde el 2026-12-18 puede aportar
    /// a él), y la pantalla dice que ya hay uno de Enfermería en lugar de «No hay ningún borrador activo» y el formulario.</summary>
    [Fact]
    public async Task BorradorDelBasal_PropioConOtroPerfil_DiceDeQuePerfilEs_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Borrador Otro Perfil");
        var subject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var nursingScope = await connection.ExecuteScalarAsync<Guid>("""
            SELECT p.id FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @subject
            """, new { subject });
        // La misma cuenta, también con Medicina y el permiso del primer basal, en el mismo centro y la misma unidad.
        var medicineScope = await connection.ExecuteScalarAsync<Guid>("""
            DECLARE @scope UNIQUEIDENTIFIER = NEWID(), @now DATETIME2(3) = SYSUTCDATETIME();
            DECLARE @account UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @subject);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scope, @account, @centerId, 'MEDICINA', 'ACTIVE', @now, @account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, @unitId, @now, @account);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, 'BASELINE_INITIAL_COMPLETE', @now, @account);
            SELECT @scope;
            """, new { subject, centerId = seed.CenterId, unitId = seed.UnitId });
        var client = await LoginAsync(subject);
        async Task SelectAsync(Guid scope) => (await client.PostAsync("/ProfileScope/Select", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync("/ProfileScope/Select?cambiar=true"), "__RequestVerificationToken"),
            ["profileScopeId"] = scope.ToString(), ["centerId"] = seed.CenterId.ToString(),
        }))).EnsureSuccessStatusCode();
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";

        await SelectAsync(nursingScope);
        var created = WebUtility.HtmlDecode(await (await client.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync(url), "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        }))).Content.ReadAsStringAsync());
        await SelectAsync(medicineScope);
        var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));

        Assert.Contains("Borrador creado.", created);
        Assert.Contains("Ya hay un borrador activo de Enfermería para este residente. Mientras siga abierto no se puede crear otro.", page);
        Assert.DoesNotContain("No hay ningún borrador activo", page);
        Assert.DoesNotContain("/EnfermeriaBasal/CrearBorrador", page);
    }

    /// <summary>Con el permiso que haría falta para crear el borrador, otra persona aporta (CJ, 2026-12-17, 1.2): ve el borrador de Enfermería sin ningún nombre,
    /// cambia un área y no lo puede confirmar ni cancelar; quien lo creó ve el cambio con su nombre, su perfil y la hora (Orlando, 2026-12-18).</summary>
    [Fact]
    public async Task BorradorDelBasal_DeOtraPersona_ConElPermiso_SeAporta_YQuienLoCreoLoVeConElNombre_ConLaAppEntera()
    {
        var (owner, doctor, residentId) = await DraftWithContributorAsync("Residente Borrador Aportado");
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";
        async Task<string> ReadAsync(HttpClient client, string path) => WebUtility.HtmlDecode(await client.GetStringAsync(path));

        var contributing = await ReadAsync(doctor, url);
        var area = await ReadAsync(doctor, $"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=AseoHigiene");
        var saved = WebUtility.HtmlDecode(await (await doctor.PostAsync("/EnfermeriaBasal/Area", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(area, "__RequestVerificationToken"), ["VistoGuardadoEn"] = ExtractValue(area, "VistoGuardadoEn"),
            ["ResidenteId"] = residentId, ["AreaCode"] = "AseoHigiene", ["PersonalCareAssistanceCode"] = "NoDocumentado", ["BathingAssistanceCode"] = "NoDocumentado",
        }))).Content.ReadAsStringAsync());
        var confirm = await ReadAsync(doctor, $"/EnfermeriaBasal/Confirmar?residenteId={residentId}");
        var cancel = WebUtility.HtmlDecode(await (await doctor.PostAsync("/EnfermeriaBasal/CancelarBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(area, "__RequestVerificationToken"), ["ResidenteId"] = residentId, ["Motivo"] = "No es mío",
        }))).Content.ReadAsStringAsync());
        var own = await ReadAsync(owner, url);
        var ownConfirm = await ReadAsync(owner, $"/EnfermeriaBasal/Confirmar?residenteId={residentId}");
        var contributingAfter = await ReadAsync(doctor, url);
        var areaAfter = await ReadAsync(doctor, $"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=AseoHigiene");

        Assert.Contains("Ya hay un borrador activo de Enfermería para este residente. Mientras siga abierto no se puede crear otro.", contributing);
        Assert.Contains("Puedes aportar: cambiar sus áreas y su índice de Barthel. Quien lo creó verá tu nombre, tu perfil y la fecha de cada cambio antes de firmarlo.", contributing);
        Assert.Contains("areaCode=AseoHigiene", contributing);
        Assert.DoesNotContain("/EnfermeriaBasal/CancelarBorrador", contributing);
        Assert.DoesNotContain("Confirmar y firmar", contributing);
        Assert.Equal("0", ExtractValue(area, "VistoGuardadoEn"));
        Assert.Contains("guardada.", saved);
        Assert.Contains("Solo quien creó el borrador puede confirmarlo y firmarlo.", confirm);
        Assert.DoesNotContain("Firmar estado basal", confirm);
        Assert.Contains("No se puede acceder a esta operación.", cancel);
        Assert.Contains("Cancelar borrador", own);
        Assert.Matches(@"Cambiada por Ana Prueba Aporta \(Medicina\) el \d\d/\d\d/\d{4} a las \d\d:\d\d\.", own);
        Assert.Single(Regex.Matches(own, "Cambiada por "));
        Assert.Matches(@"Cambiada por Ana Prueba Aporta \(Medicina\) el \d\d/\d\d/\d{4} a las \d\d:\d\d\.", ownConfirm);
        Assert.Contains("Otras personas han cambiado alguna parte: lo dice debajo de cada una. Revísalas antes de firmar, porque firmas todo el contenido.", ownConfirm);
        Assert.DoesNotContain("por Ana Prueba Aporta", contributingAfter);
        Assert.DoesNotContain("Cambiada por", contributingAfter);
        Assert.DoesNotContain("Cambiada por", areaAfter);
    }

    /// <summary>D1-P05 (Orlando, 2026-12-18; 0138): si quien creó el borrador ya no puede firmarlo (aquí, le han quitado el permiso), quien puede aportar ve, sin
    /// nombres ni la causa, que puede cancelarlo, y lo cancela con un motivo corto; después ya puede crear otro. Quien lo creó, si sigue entrando, lo ve en la ficha.</summary>
    [Fact]
    public async Task BorradorDelBasal_SiQuienLoCreoYaNoPuedeFirmarlo_LoCancelaQuienPuedeAportar_ConLaAppEntera()
    {
        var (owner, doctor, residentId) = await DraftWithContributorAsync("Residente Borrador Sin Quien Lo Creó");
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";
        async Task<string> ReadAsync(HttpClient client, string path) => WebUtility.HtmlDecode(await client.GetStringAsync(path));
        const string absent = "Este borrador lo dejó abierto otra persona y ahora no puede continuarlo desde la aplicación. Si lo cancelas, habrá que crear uno nuevo.";
        const string help = "Escribe solo por qué hay que rehacer el borrador. No pongas nombres, ni datos de salud, ni motivos personales o laborales de ninguna persona.";

        var whileOwnerCanSign = await ReadAsync(doctor, url);
        (string Subject, string? Name) creator;
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            creator = await connection.QuerySingleAsync<(string, string?)>("""
                SELECT c.sujeto_externo, c.nombre_visible FROM dbo.basales_borrador d JOIN dbo.cuentas c ON c.id = d.creado_por_cuenta_id
                 WHERE d.residente_id = @residentId AND d.estado = 'ACTIVE'
                """, new { residentId });
            await connection.ExecuteAsync("""
                UPDATE pp SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = d.creado_por_cuenta_id
                  FROM dbo.permisos_perfil pp
                  JOIN dbo.ambitos_perfil p ON p.id = pp.ambito_perfil_id
                  JOIN dbo.basales_borrador d ON d.creado_por_cuenta_id = p.cuenta_id AND d.creado_por_perfil = p.perfil_codigo AND d.centro_id = p.centro_id
                 WHERE d.residente_id = @residentId AND d.estado = 'ACTIVE' AND pp.permiso_codigo = 'BASELINE_INITIAL_COMPLETE' AND pp.revocado_en IS NULL
                """, new { residentId });
        }
        var orphan = await ReadAsync(doctor, url);
        async Task<string> CancelAsync(string reason) => WebUtility.HtmlDecode(await (await doctor.PostAsync("/EnfermeriaBasal/CancelarBorrador",
            new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(orphan, "__RequestVerificationToken"), ["ResidenteId"] = residentId, ["Motivo"] = reason,
            }))).Content.ReadAsStringAsync());
        var tooLong = await CancelAsync(new string('a', 301));
        var overDatabase = await CancelAsync(new string('a', 1001));
        var cancelled = await CancelAsync("Hay que rehacerlo con la valoración de hoy");
        var ownerRecord = await ReadAsync(owner, $"/Enfermeria/Residente?residenteId={residentId}");

        Assert.DoesNotContain(absent, whileOwnerCanSign);
        Assert.DoesNotContain("/EnfermeriaBasal/CancelarBorrador", whileOwnerCanSign);
        Assert.Contains(absent, orphan);
        Assert.Contains(help, orphan);
        Assert.Contains("maxlength=\"300\"", orphan);
        Assert.Contains("/EnfermeriaBasal/CancelarBorrador", orphan);
        Assert.DoesNotContain("Solo esa persona puede firmarlo o cancelarlo.", orphan);
        Assert.DoesNotContain("antes verá lo que has cambiado", orphan);
        Assert.DoesNotContain(creator.Subject, orphan);
        Assert.True(creator.Name is null || !orphan.Contains(creator.Name, StringComparison.Ordinal));
        Assert.DoesNotContain("permiso", orphan[orphan.IndexOf(absent, StringComparison.Ordinal)..]);
        Assert.DoesNotContain("desactivad", orphan);
        Assert.Contains("No se ha cancelado: el motivo puede tener como mucho 300 caracteres.", tooLong);
        Assert.Contains("No se ha cancelado: el motivo es demasiado largo. Acórtalo y vuelve a intentarlo.", overDatabase);
        Assert.Contains("Borrador cancelado.", cancelled);
        Assert.Contains("Crear borrador", cancelled);
        Assert.Matches(@"Tu borrador de basal de este residente lo canceló otra persona el \d\d/\d\d/\d{4}, porque desde tu cuenta ya no se podía firmar\.", ownerRecord);
        Assert.DoesNotContain("Hay que rehacerlo", ownerRecord);
    }

    /// <summary>Un área con un texto más largo de lo que admite no se guarda, y el aviso dice cuál; antes se guardaba (los «especificar», de 500) o salía «No se ha
    /// podido completar la operación.» (la observación, de 1000). Una regla del área que no se cumple se explica, en lugar de enseñar su código interno.</summary>
    [Fact]
    public async Task BorradorDelBasal_UnAreaConUnTextoDemasiadoLargoOQueNoEncaja_NoSeGuardaYLoDice_ConLaAppEntera()
    {
        var (owner, _, residentId) = await DraftWithContributorAsync("Residente Área Texto Largo");
        var areaUrl = $"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=Movilidad";
        async Task<string> SaveAsync(string otherText, string observation)
        {
            var page = WebUtility.HtmlDecode(await owner.GetStringAsync(areaUrl));
            return WebUtility.HtmlDecode(await (await owner.PostAsync("/EnfermeriaBasal/Area", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["VistoGuardadoEn"] = ExtractValue(page, "VistoGuardadoEn"),
                ["ResidenteId"] = residentId, ["AreaCode"] = "Movilidad", ["DisplacementModeCode"] = "DeambulaConAyudaTecnica", ["TechnicalAidCode"] = "Otra",
                ["TechnicalAidOtherText"] = otherText, ["TransferCode"] = "Independiente", ["Observacion"] = observation,
            }))).Content.ReadAsStringAsync());
        }
        async Task<int> SavedAsync()
        {
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            return await connection.ExecuteScalarAsync<int>("""
                SELECT COUNT(*) FROM dbo.basales_borrador_areas a JOIN dbo.basales_borrador d ON d.id = a.borrador_id
                 WHERE d.residente_id = @residentId AND d.estado = 'ACTIVE' AND a.area_codigo = 'MOVILIDAD'
                """, new { residentId });
        }

        var savedBefore = await SavedAsync();
        var longOther = await SaveAsync(new string('b', 501), "");
        var longObservation = await SaveAsync("Bastón de cuatro puntos", new string('o', 1001));
        var emptyOther = await SaveAsync("", "");
        var savedAfterRejections = await SavedAsync();
        var saved = await SaveAsync(new string('b', 500), new string('o', 1000));

        Assert.Contains("Revisa los datos del área: «Ayuda técnica — especificar» puede tener como mucho 500 caracteres.", longOther);
        Assert.Contains(new string('b', 501), longOther);
        Assert.Contains("Revisa los datos del área: «Observación» puede tener como mucho 1000 caracteres.", longObservation);
        Assert.Contains(new string('o', 1001), longObservation);
        Assert.Contains("Revisa los datos del área: falta un texto. Si eliges «Otra», «Otro» o una opción que pide especificar, escríbelo;", emptyOther);
        foreach (var page in new[] { longOther, longObservation, emptyOther })
        {
            Assert.DoesNotContain("BASELINE_", page);
            Assert.DoesNotContain("No se ha podido completar la operación.", page);
            Assert.DoesNotContain("guardada.", page);
        }
        Assert.Equal(savedBefore, savedAfterRejections);
        Assert.Contains("Área «Movilidad» guardada.", saved);
        Assert.Equal(1, await SavedAsync());
    }

    /// <summary>Un texto más largo de lo que admite un formulario se dice en español, también en lo que comprueba el navegador (data-val-*): por defecto salía
    /// «The field Observación must be a string with a maximum length of 2000.». Lo resuelve SpanishValidationMessages para todos los formularios.</summary>
    [Fact]
    public async Task RegistrarEvento_UnaObservacionDemasiadoLarga_LoDiceEnEspanol_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Observación Larga");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var registerPage = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}"));

        var tooLong = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = new string('c', 2001),
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("data-val-length=\"«Observación» puede tener como mucho 2000 caracteres.\"", registerPage);
        Assert.Matches("field-validation-error[^>]*>«Observación» puede tener como mucho 2000 caracteres\\.<", tooLong);
        foreach (var page in new[] { registerPage, tooLong })
        {
            Assert.DoesNotContain("The field", page);
            Assert.DoesNotContain("maximum length", page);
            Assert.DoesNotMatch("The \\w+ field is required", page);
        }
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId }));
    }

    /// <summary>Si otra persona guarda un área mientras la tienes abierta, al guardar no la pisas: la pantalla la vuelve a abrir como está ahora y lo dice. Guardada
    /// desde ahí, sí se guarda.</summary>
    [Fact]
    public async Task BorradorDelBasal_UnAreaGuardadaPorOtraPersonaMientrasEstabaAbierta_NoSePisa_ConLaAppEntera()
    {
        var (owner, doctor, residentId) = await DraftWithContributorAsync("Residente Borrador Pisado");
        var areaUrl = $"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=AseoHigiene";
        Task<HttpResponseMessage> SaveAsync(HttpClient client, string page, string care) => client.PostAsync("/EnfermeriaBasal/Area", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["VistoGuardadoEn"] = ExtractValue(page, "VistoGuardadoEn"),
            ["ResidenteId"] = residentId, ["AreaCode"] = "AseoHigiene", ["PersonalCareAssistanceCode"] = care, ["BathingAssistanceCode"] = "NoDocumentado",
        }));
        var ownerPage = WebUtility.HtmlDecode(await owner.GetStringAsync(areaUrl));
        var doctorPage = WebUtility.HtmlDecode(await doctor.GetStringAsync(areaUrl));

        await SaveAsync(doctor, doctorPage, "Independiente");
        var stale = WebUtility.HtmlDecode(await (await SaveAsync(owner, ownerPage, "NoDocumentado")).Content.ReadAsStringAsync());
        var afterStale = WebUtility.HtmlDecode(await owner.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}"));
        var again = WebUtility.HtmlDecode(await (await SaveAsync(owner, stale, "NoDocumentado")).Content.ReadAsStringAsync());
        // Un valor que no puede ser una fecha (manipulado) no da un error: se vuelve a abrir el área como está.
        var tampered = new List<HttpResponseMessage>();
        foreach (var seen in new[] { "-1", "9223372036854775807" })
        {
            tampered.Add(await owner.PostAsync("/EnfermeriaBasal/Area", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(stale, "__RequestVerificationToken"), ["VistoGuardadoEn"] = seen,
                ["ResidenteId"] = residentId, ["AreaCode"] = "AseoHigiene", ["PersonalCareAssistanceCode"] = "Independiente", ["BathingAssistanceCode"] = "NoDocumentado",
            })));
        }

        Assert.Contains("No se ha guardado: mientras lo tenías abierto, se ha vuelto a guardar. Aquí tienes cómo está ahora: revísalo y guarda de nuevo si hace falta.", stale);
        Assert.Contains("name=\"AreaCode\"", stale);
        Assert.NotEqual("0", ExtractValue(stale, "VistoGuardadoEn"));
        Assert.Contains("Cambiada por Ana Prueba Aporta (Medicina)", afterStale);
        Assert.Contains("guardada.", again);
        Assert.DoesNotContain("Cambiada por", again);
        foreach (var response in tampered)
        {
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Contains("No se ha guardado: mientras lo tenías abierto, se ha vuelto a guardar.", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }
    }

    /// <summary>Con la pantalla abierta desde antes de que otra persona empezara su borrador, «Crear borrador» no crea otro y lo dice (antes salía «Revisa los
    /// datos de la operación.»); al volver, la pantalla enseña el que hay.</summary>
    [Fact]
    public async Task BorradorDelBasal_CrearloConLaPantallaDeAntes_DiceQueYaHayOtro_ConLaAppEntera()
    {
        var (_, doctor, residentId) = await DraftWithContributorAsync("Residente Borrador Doble");
        var area = await doctor.GetStringAsync($"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=AseoHigiene");

        // Lo mismo que enviaría la pantalla abierta antes de que la enfermera creara el suyo.
        var created = WebUtility.HtmlDecode(await (await doctor.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(area, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("No se ha creado: mientras tenías abierta esta pantalla, se ha empezado otro borrador para este residente (solo puede haber uno). Aquí tienes el que hay ahora.", created);
        Assert.Contains("Ya hay un borrador activo de Enfermería para este residente. Mientras siga abierto no se puede crear otro.", created);
        Assert.DoesNotContain("Revisa los datos de la operación.", created);
        Assert.DoesNotContain("Borrador creado.", created);
    }

    /// <summary>Un borrador de alta de una enfermera y una cuenta de Medicina, «Ana Prueba Aporta», con el permiso del primer basal en la misma unidad.</summary>
    private async Task<(HttpClient Owner, HttpClient Doctor, string ResidentId)> DraftWithContributorAsync(string residentName)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, residentName);
        var doctorSubject = await GrantMedicineAsync(seed);
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), p.id, p.centro_id, 'BASELINE_INITIAL_COMPLETE', SYSUTCDATETIME(), p.cuenta_id
                  FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @doctorSubject;
                UPDATE dbo.cuentas SET nombre_visible = N'Ana Prueba Aporta' WHERE sujeto_externo = @doctorSubject;
                """, new { doctorSubject });
        }
        var owner = await LoginAsync(await GrantNursingAsync(seed));
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";
        var created = WebUtility.HtmlDecode(await (await owner.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(await owner.GetStringAsync(url), "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Borrador creado.", created);
        return (owner, await LoginAsync(doctorSubject), residentId);
    }

    [Fact]
    public async Task Enfermeria_ReevaluaElBasal_PartiendoDeUnaCopiaDelVigente_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Basal Reevaluado");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();
        var nurseAccount = AccountId.From(await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject }));
        // GrantNursingAsync solo concede el basal de alta.
        await connection.ExecuteAsync("""
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), id, centro_id, 'BASELINE_REEVALUATE', SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE cuenta_id = @Id
            """, new { Id = nurseAccount.Value });
        var repository = new SqlBaselineRepository(connections);
        var owner = new OwnedActiveDraftInput(nurseAccount, SystemProfile.Enfermeria, CenterId.From(seed.CenterId), ResidentId.From(Guid.Parse(residentId)));

        async Task<string> CreateAsync(string reason, string date)
        {
            var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
            return WebUtility.HtmlDecode(await (await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
                ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = reason,
                ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = date,
            }))).Content.ReadAsStringAsync());
        }
        async Task<string> GetAsync(string action) => WebUtility.HtmlDecode(await nurse.GetStringAsync($"/EnfermeriaBasal/{action}residenteId={residentId}"));
        async Task SignAsync()
        {
            var confirmation = await GetAsync("Confirmar?");
            await nurse.PostAsync("/Baseline/Sign", new FormUrlEncodedContent(
                new[] { "__RequestVerificationToken", "AmbitoPerfilId", "CentroId", "ResidenteId", "BorradorId", "RevisionBorradorEsperada", "OperacionId" }
                    .ToDictionary(name => name, name => ExtractValue(confirmation, name))));
        }

        // Solo se ofrecen los motivos que encajan con que haya o no un basal firmado.
        async Task<string[]> ReasonsAsync() => Regex.Matches(Regex.Match(await GetAsync("Draft?"), "<select[^>]*Motivo.*?</select>", RegexOptions.Singleline).Value,
            "<option[^>]*>([^<]*)</option>").Select(m => m.Groups[1].Value).ToArray();
        Assert.Equal(["— Elige un motivo —", "Alta"], await ReasonsAsync());
        Assert.Contains("No se ha creado el borrador: «Alta» es el motivo del primer basal", await CreateAsync("RevisionProgramada", "2026-03-02"));

        var first = await CreateAsync("Alta", "2026-03-02");
        Assert.Contains("Borrador creado. Completa ahora las nueve áreas y el índice de Barthel.", first);
        Assert.DoesNotContain("Copiad", first);
        foreach (var (area, answer) in ResidApp.IntegrationTests.TestSupport.BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 3, 2), ResidApp.IntegrationTests.TestSupport.BaselineTestData.FullBarthelItems()));
        Assert.DoesNotContain("Copiado del basal anterior", await GetAsync("Confirmar?"));
        await SignAsync();

        Assert.Equal(["— Elige un motivo —", "Revisión programada", "Cambio funcional consolidado"], await ReasonsAsync());
        // Una pantalla abierta desde antes de la firma todavía ofrecía «Alta».
        var stale = await CreateAsync("Alta", "2026-09-14");
        Assert.Contains("No se ha creado el borrador: «Alta» es el motivo del primer basal", stale);
        Assert.Contains("No hay ningún borrador activo para este residente.", stale);

        var copy = await CreateAsync("RevisionProgramada", "2026-09-14");

        // Está entero desde el principio: se puede firmar sin abrir nada más.
        Assert.Contains("Borrador creado con una copia del basal vigente (versión 1). Cambia solo lo que haya variado y fírmalo.", copy);
        Assert.Equal(9, Regex.Matches(copy, ">Copiada</span>").Count);
        Assert.Equal(9, Regex.Matches(copy, "Información del 02/03/2026").Count);
        Assert.Contains("Copiado (100/100)", copy);
        Assert.Contains("Valorado el 02/03/2026", copy);
        Assert.Contains("Confirmar y firmar", copy);

        // El Barthel trae las respuestas, pero propone la fecha de hoy: con la de entonces, lo cambiado ahora constaría como antiguo.
        var barthel = await GetAsync("Barthel?");
        Assert.Equal(CenterTime.Today.ToString("yyyy-MM-dd"), ExtractValue(barthel, "FechaValoracion"));
        Assert.Contains("Las respuestas están copiadas del Barthel del 02/03/2026.", barthel);
        Assert.Equal(10, Regex.Matches(barthel, "checked=\"checked\"").Count);

        var area1 = await GetAsync("Area?areaCode=AseoHigiene&");
        await nurse.PostAsync("/EnfermeriaBasal/Area", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(area1, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["AreaCode"] = "AseoHigiene", ["PersonalCareAssistanceCode"] = "NoDocumentado", ["BathingAssistanceCode"] = "NoDocumentado",
        }));
        const string note = "Copiado del basal anterior. Información del 02/03/2026; fuente: Valoración directa.";
        var confirmation = await GetAsync("Confirmar?");
        Assert.Equal(8, Regex.Matches(confirmation, Regex.Escape(note)).Count);
        Assert.Contains("Copiado del basal anterior, con la fecha en que se valoró.", confirmation);
        var recorded = $"Anotado por Enfermería el {CenterTime.Today:dd/MM/yyyy}.";
        Assert.Equal(8, Regex.Matches(confirmation, Regex.Escape($"{note} {recorded}")).Count);
        Assert.Contains($"con la fecha en que se valoró. {recorded}", confirmation);
        await SignAsync();

        var version = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/VersionBasal?residenteId={residentId}&version=2"));
        Assert.Contains("Vigente", version);
        Assert.Equal(8, Regex.Matches(version, Regex.Escape(note)).Count);
        Assert.Equal(8, Regex.Matches(version, Regex.Escape($"{note} {recorded}")).Count);
        Assert.Contains($"Valorado el 02/03/2026. {recorded}", version);
        Assert.DoesNotContain("Copiado del basal anterior", WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/VersionBasal?residenteId={residentId}&version=1")));
    }

    [Fact]
    public async Task Enfermeria_RegistraUnEventoYGuardaSuValoracion_ConLaAppEntera()
    {
        // Flujo clínico por la app real con cookie y ámbito: con la app conectada como usuario limitado
        // (RESIDAPP_TEST_APP_CONNECTION_STRING) pasa por la seguridad por filas de los eventos y las valoraciones.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Evento Funcional",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Tos productiva desde la mañana (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        var revision = await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

        var started = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/EmpezarValoracion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(detailPage, "__RequestVerificationToken"),
            ["eventoId"] = eventId.ToString(),
            ["revision"] = revision.ToString(),
        }))).Content.ReadAsStringAsync());
        var revisionAfterStart = await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        var saved = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/Valoracion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(assessmentPage, "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(),
            ["Form.Revision"] = revisionAfterStart.ToString(),
            ["Form.Hallazgos"] = "Crepitantes en base derecha.",
            ["Form.Actuaciones"] = "Se incorpora a 45 grados.",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Evento registrado.", WebUtility.HtmlDecode(detailPage));
        Assert.True(revisionAfterStart > revision, "Empezar la valoración debería subir la revisión del evento.");
        Assert.Contains("Valoración guardada.", saved);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.valoraciones_enfermeria WHERE evento_id = @eventId", new { eventId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.valoraciones_enfermeria_versiones WHERE evento_id = @eventId", new { eventId }));
    }


    [Fact]
    public async Task Enfermeria_RegistraUnEventoDeUnResidenteDadoDeBaja_NoSeGuarda_YLaListaLoDice()
    {
        // El formulario estaba abierto cuando se dio de baja al residente: la ficha redirige a la lista, y es allí donde tiene que verse que no se guardó.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Baja Con Formulario Abierto",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");

        var dischargePage = await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={residentId}");
        await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(dischargePage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "AltaVoluntaria",
        }));

        var landed = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Tos productiva desde la mañana (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal("INACTIVE", await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId }));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId }));
        Assert.Contains("class=\"alert alert-danger\" role=\"alert\"", landed);
        Assert.Contains("No se ha guardado", WebUtility.HtmlDecode(landed));
    }

    [Fact]
    public async Task Medicina_RegistraUnEventoDeUnResidenteDadoDeBaja_NoSeGuarda_YLaListaLoDice()
    {
        // Lo mismo que en Enfermería: el formulario estaba abierto cuando se dio de baja al residente y no hay nada guardado.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Con Formulario Abierto Medicina");
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var registerPage = await doctor.GetStringAsync($"/Medicina/RegistrarEvento?residenteId={residentId}");
        await DarDeBajaPorFallecimientoAsync(admin, residentId);

        var landed = WebUtility.HtmlDecode(await (await doctor.PostAsync("/Medicina/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Tos productiva desde la mañana (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync());

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal("INACTIVE", await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId }));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId }));
        Assert.Matches("alert-danger[^>]*>\\s*No se ha guardado: no se ha podido comprobar que el residente siga entre los tuyos", landed);
    }

    [Theory]
    [InlineData("Enfermeria", false)]
    [InlineData("Medicina", false)]
    [InlineData("Enfermeria", true)]
    [InlineData("Medicina", true)]
    public async Task ReenviarUnEventoYaGuardado_ConElResidenteYaDeBaja_NoDiceQueNoSeGuardo(string area, bool lecturaFalla)
    {
        // Atrás y «Guardar» otra vez, o un reintento: la primera vez sí se guardó. Decir «No se ha guardado» invita a registrarlo dos veces.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = "Residente Reenvio De Evento",
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var professional = await LoginAsync(subject);
        var registerPage = await professional.GetStringAsync($"/{area}/RegistrarEvento?residenteId={residentId}");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Tos productiva desde la mañana (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        };
        (await professional.PostAsync($"/{area}/RegistrarEvento", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();

        var dischargePage = await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={residentId}");
        await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(dischargePage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        }));

        if (lecturaFalla)
        {
            professional = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IClinicalEventRepository>(services, nameof(IClinicalEventRepository.WasRegisteredAsync)))).CreateClient();
            (await SesionTests.PostLoginAsync(professional, subject)).EnsureSuccessStatusCode();
            fields["__RequestVerificationToken"] = ExtractValue(
                await professional.GetStringAsync($"/{area}/Residentes"), "__RequestVerificationToken");
        }

        var landed = WebUtility.HtmlDecode(await (await professional.PostAsync($"/{area}/RegistrarEvento", new FormUrlEncodedContent(fields)))
            .Content.ReadAsStringAsync());

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal("INACTIVE", await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId }));
        Assert.DoesNotContain("No se ha guardado", landed);
        if (lecturaFalla)
        {
            Assert.Matches("alert-danger[^>]*>\\s*No se ha podido comprobar si ha quedado guardado\\.", landed);
            Assert.DoesNotContain("ya estaba guardado", landed);
        }
        else
        {
            Assert.Matches("alert-success[^>]*>\\s*Este registro ya estaba guardado", landed);
        }
    }

    [Fact]
    public async Task Indicaciones_MedicinaNoCierraSinCumplirlas_YEnfermeriaCierraElEpisodio_ConLaAppEntera()
    {
        // CJ, 4.2 por la app real: Medicina indica algo a Enfermería y no puede cerrar mientras esté sin cumplir; al cumplirse, Enfermería
        // lo encuentra en «Para cerrar» y cierra el episodio sobre la valoración médica (el escalado ya cerró la suya).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Cierre Indicaciones Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return client.PostAsync(url, new FormUrlEncodedContent(fields)).ContinueWith(async r => WebUtility.HtmlDecode(await r.Result.Content.ReadAsStringAsync())).Unwrap();
        }

        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Valoracion", assessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha.",
        });
        var escalatePage = await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Escalar", escalatePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia.",
        });
        Assert.Equal("ESCALADO_MEDICINA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        var medicalDetail = await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/EmpezarValoracion", medicalDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var medicalAssessmentPage = await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
        });
        var indicationPage = await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}");
        // La hora prevista es opcional pero necesita fecha: sin ella el formulario lo dice y no se guarda nada.
        var timeWithoutDate = await PostAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Texto"] = "Control de SpO2 cada 4 horas.",
            ["Form.Criterio"] = "Si baja de 90 %, avisar.", ["Form.HoraPrevista"] = "18:30",
        });
        Assert.Contains("Para indicar una hora hay que indicar también la fecha.", timeWithoutDate);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));
        await PostAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Texto"] = "Control de SpO2 cada 4 horas.",
            ["Form.Criterio"] = "Si baja de 90 %, avisar.", ["Form.FechaPrevista"] = "2030-01-15", ["Form.HoraPrevista"] = "18:30",
        });
        Assert.Equal("CON_INDICACION_PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        // Guía de pruebas 2, prueba 5: junto al residente consta el estado del evento, aparte del de cada indicación («Pendiente de lectura»).
        var afterIndication = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"));
        Assert.Contains("Con indicación pendiente</span>", afterIndication);
        // La hora prevista consta junto a la fecha («a las 18:30»), también para Enfermería.
        Assert.Contains("Revisar el 15/01/2030 a las 18:30 · Si baja de 90 %, avisar.", afterIndication);
        Assert.Contains("Revisar el 15/01/2030 a las 18:30", WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Indicaciones")));

        // Medicina ve el bloqueo y, si fuerza el envío, el mensaje.
        var blockedPage = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Cerrar?eventoId={eventId}"));
        Assert.Contains("No se puede cerrar el evento hasta que Enfermería haya leído las indicaciones", blockedPage);
        Assert.Matches("<button[^>]*disabled[^>]*>Cerrar evento</button>", blockedPage);
        var forced = await PostAsync(doctor, "/Medicina/Cerrar", blockedPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "NoComunicar",
        });
        Assert.Contains("No se puede cerrar el evento mientras queden indicaciones sin cumplir", forced);
        Assert.Equal("CON_INDICACION_PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        // Enfermería no lo tiene aún en «Para cerrar»; lee y realiza la indicación, y la pantalla le ofrece cerrar.
        Assert.DoesNotContain("Residente Cierre Indicaciones Funcional", WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/ParaCerrar")));
        var indicationId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId });
        Task<int> IndicationRevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.indicaciones_medicas WHERE id = @indicationId", new { indicationId });
        var inbox = await nurse.GetStringAsync("/Enfermeria/Indicaciones");

        // Si lo trasladan justo al confirmar, el aviso dice ese motivo y no que otro profesional ha cambiado la indicación.
        var transferredMeanwhile = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<IMedicalIndicationRepository, TransferredMeanwhileIndications>())).CreateClient();
        (await SesionTests.PostLoginAsync(transferredMeanwhile, nurseSubject)).EnsureSuccessStatusCode();
        var rejected = await PostAsync(transferredMeanwhile, "/Enfermeria/ProgresoIndicacion", await transferredMeanwhile.GetStringAsync("/Enfermeria/Indicaciones"), new()
        {
            ["eventoId"] = eventId.ToString(), ["indicacionId"] = indicationId.ToString(), ["revision"] = (await IndicationRevisionAsync()).ToString(),
        });
        Assert.Contains("No se ha guardado: mientras lo registrabas, el residente se ha dado de baja o ha cambiado de unidad.", rejected);
        Assert.DoesNotContain("Esta indicación ha cambiado", rejected);

        await PostAsync(nurse, "/Enfermeria/ProgresoIndicacion", inbox, new()
        {
            ["eventoId"] = eventId.ToString(), ["indicacionId"] = indicationId.ToString(), ["revision"] = (await IndicationRevisionAsync()).ToString(),
        });
        var afterDone = await PostAsync(nurse, "/Enfermeria/ProgresoIndicacion", inbox, new()
        {
            ["eventoId"] = eventId.ToString(), ["indicacionId"] = indicationId.ToString(), ["revision"] = (await IndicationRevisionAsync()).ToString(),
            ["realizada"] = "true",
        });
        Assert.Contains("Ya están cumplidas todas las indicaciones de este episodio: puedes cerrarlo.", afterDone);
        Assert.Contains("Cerrar episodio", afterDone);

        var forNurse = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/ParaCerrar"));
        Assert.Contains("Residente Cierre Indicaciones Funcional", forNurse);
        var closePage = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Cerrar?eventoId={eventId}"));
        Assert.Contains("Resumen de la valoración médica", closePage);
        Assert.Contains("Control de SpO2 cada 4 horas.", closePage);
        var closed = await PostAsync(nurse, "/Enfermeria/Cerrar", closePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "NoComunicar",
        });

        Assert.Contains("Evento cerrado.", closed);
        Assert.Contains("Cerrado por ti", closed);
        Assert.Contains("Cerrado por otro profesional de Enfermería", WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}")));
        Assert.Equal("CERRADO", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        Assert.Equal("CERRADA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.valoraciones_medicas WHERE evento_id = @eventId", new { eventId }));
        Assert.DoesNotContain("Residente Cierre Indicaciones Funcional", WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/ParaCerrar")));
    }

    [Fact]
    public async Task Indicaciones_MedicinaRegistraVariasSeguidasSinSalirDelFormulario_ConLaAppEntera()
    {
        // Guía de pruebas 2, prueba 5 (CJ): «Registrar y añadir otra» guarda y devuelve el formulario en blanco, sin pasar por el detalle.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Varias Indicaciones Funcional");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return client.PostAsync(url, new FormUrlEncodedContent(fields)).ContinueWith(async r => WebUtility.HtmlDecode(await r.Result.Content.ReadAsStringAsync())).Unwrap();
        }

        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Valoracion", assessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha.",
        });
        var escalatePage = await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Escalar", escalatePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia.",
        });
        var medicalDetail = await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/EmpezarValoracion", medicalDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var medicalAssessmentPage = await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
        });

        var indicationPage = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}"));
        Assert.Contains("Registrar y añadir otra", indicationPage);
        var afterFirst = await PostAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Texto"] = "Control de SpO2 cada 4 horas.",
            ["Form.Criterio"] = "Si baja de 90 %, avisar.", ["otra"] = "true",
        });
        // Vuelve al formulario en blanco, con el aviso, y la indicación ya guardada.
        Assert.Contains("Indicación registrada.", afterFirst);
        Assert.Contains("Puedes añadir otra.", afterFirst);
        Assert.Contains("Registrar y añadir otra", afterFirst);
        Assert.DoesNotContain("Control de SpO2 cada 4 horas.", afterFirst);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));

        // La segunda, con el botón normal, vuelve al detalle.
        var afterSecond = await PostAsync(doctor, "/Medicina/Indicacion", afterFirst, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Texto"] = "Vigilar la ingesta de líquidos.",
            ["Form.Criterio"] = "Cada turno.",
        });
        Assert.DoesNotContain("Puedes añadir otra.", afterSecond);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));
    }

    private static Task<int> EventRevisionAsync(SqlConnection connection, Guid eventId) =>
        connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

    private static async Task<string> PostFormPageAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
        return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
    }

    /// <summary>Un escalado de Enfermería con la valoración médica ya empezada (estado «En valoración médica») y sin ninguna indicación: el punto de partida de las pruebas
    /// del botón «Guardar e indicar a Enfermería». El llamador cierra la conexión.</summary>
    private async Task<(HttpClient Doctor, Guid EventId, SqlConnection Connection)> EventInMedicalValuationAsync(string residentName)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, residentName);
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });

        await PostFormPageAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await EventRevisionAsync(connection, eventId)).ToString() });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        await PostFormPageAsync(nurse, "/Enfermeria/Valoracion", assessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha.",
        });
        var escalatePage = await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}");
        await PostFormPageAsync(nurse, "/Enfermeria/Escalar", escalatePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia.",
        });
        var medicalDetail = await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}");
        await PostFormPageAsync(doctor, "/Medicina/EmpezarValoracion", medicalDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await EventRevisionAsync(connection, eventId)).ToString() });
        return (doctor, eventId, connection);
    }

    [Fact]
    public async Task Indicaciones_DeUnResidenteFallecido_SalenDeLasListas_YElEpisodioLoDice()
    {
        var (doctor, eventId, connection) = await EventInMedicalValuationAsync("Residente Indicacion Fallecido Funcional");
        using var _ = connection;
        var valuationPage = await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}");
        await PostFormPageAsync(doctor, "/Medicina/Valoracion", valuationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
        });
        var indicationPage = await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}");
        await PostFormPageAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(),
            ["Form.Texto"] = "Control de SpO2 cada 4 horas.", ["Form.Criterio"] = "Si baja de 90 %, avisar.",
        });
        Task<string> SubjectAsync(string profile) => connection.QuerySingleAsync<string>("""
            SELECT TOP (1) account.sujeto_externo FROM dbo.cuentas account
              JOIN dbo.ambitos_perfil scope ON scope.cuenta_id = account.id AND scope.perfil_codigo = @profile
              JOIN dbo.eventos_asistenciales e ON e.centro_id = scope.centro_id AND e.id = @eventId
            """, new { profile, eventId });
        var nurse = await LoginAsync(await SubjectAsync("ENFERMERIA"));
        var admin = await LoginAsync(await SubjectAsync("ADMINISTRACION"));
        var residentId = await connection.QuerySingleAsync<Guid>("SELECT residente_id FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });

        async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));
        const string name = "Residente Indicacion Fallecido Funcional";
        const string notice = "El residente ha fallecido: lo que quedó sin cumplir ya no sale en Indicaciones.";
        var nurseDetail = $"/Enfermeria/DetalleCambio?eventoId={eventId}";
        var doctorDetail = $"/Medicina/Escalado?eventoId={eventId}";

        Assert.Contains(name, await PageAsync(nurse, "/Enfermeria/Indicaciones"));
        Assert.Contains(name, await PageAsync(doctor, "/Medicina/Indicaciones"));
        var before = await PageAsync(nurse, nurseDetail);
        Assert.Contains("Ir a Indicaciones", before);
        Assert.DoesNotContain(notice, before);
        Assert.DoesNotContain(notice, await PageAsync(doctor, doctorDetail));

        await DarDeBajaPorFallecimientoAsync(admin, residentId.ToString());

        Assert.DoesNotContain(name, await PageAsync(nurse, "/Enfermeria/Indicaciones"));
        Assert.DoesNotContain(name, await PageAsync(doctor, "/Medicina/Indicaciones"));
        var after = await PageAsync(nurse, nurseDetail);
        Assert.Contains("Control de SpO2 cada 4 horas.", after);
        Assert.Contains(notice, after);
        Assert.DoesNotContain("Ir a Indicaciones", after);
        var medical = await PageAsync(doctor, doctorDetail);
        Assert.Contains("Control de SpO2 cada 4 horas.", medical);
        Assert.Contains(notice, medical);
    }

    [Fact]
    public async Task Indicaciones_TrasDerivarAUrgenciasYCerrar_SalenDeLasListas_YElEventoLoDice()
    {
        const string name = "Residente Indicacion Derivado Funcional";
        var (doctor, eventId, connection) = await EventInMedicalValuationAsync(name);
        using var _ = connection;
        async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));
        async Task<string> FormAsync(string action, Dictionary<string, string> fields, string? page = null)
        {
            page ??= await doctor.GetStringAsync($"/Medicina/{action}?eventoId={eventId}");
            fields["Form.EventoId"] = eventId.ToString();
            fields["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString();
            return await PostFormPageAsync(doctor, $"/Medicina/{action}", page, fields);
        }
        var nurse = await LoginAsync(await connection.QuerySingleAsync<string>("""
            SELECT TOP (1) account.sujeto_externo FROM dbo.cuentas account
              JOIN dbo.ambitos_perfil scope ON scope.cuenta_id = account.id AND scope.perfil_codigo = 'ENFERMERIA'
              JOIN dbo.eventos_asistenciales e ON e.centro_id = scope.centro_id AND e.id = @eventId
            """, new { eventId }));
        const string indication = "Control de SpO2 cada 4 horas.";
        const string notice = "El evento se cerró tras derivar a Urgencias: lo que quedó sin cumplir ya no sale en Indicaciones.";
        const string stays = "Siguen en la bandeja";
        const string leaves = "Puedes cerrar igualmente porque se ha derivado a Urgencias. Al cerrar, lo que quede sin cumplir deja de salir";
        var nurseDetail = $"/Enfermeria/DetalleCambio?eventoId={eventId}";
        var doctorDetail = $"/Medicina/Escalado?eventoId={eventId}";
        var closeUrl = $"/Medicina/Cerrar?eventoId={eventId}";
        static string Figure(int value, string text) => $@">{value}</span>\s*<span class=""text-body-secondary"">{text}<";

        await FormAsync("Valoracion", new() { ["Form.HallazgosExploracion"] = "Crepitantes bibasales." });
        await FormAsync("Indicacion", new() { ["Form.Texto"] = indication, ["Form.Criterio"] = "Si baja de 90 %, avisar." });
        await FormAsync("ActivarProtocolo", new() { ["Form.Nota"] = "Saturación en descenso." });
        var beforeReferral = await PageAsync(doctor, closeUrl);
        Assert.Contains(stays, beforeReferral);
        Assert.DoesNotContain(leaves, beforeReferral);

        var preview = await FormAsync("Derivar", new() { ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Desaturación que no remonta.", ["Form.Accion"] = "VistaPrevia" });
        Assert.Contains("Informe de derivación firmado.", await FormAsync("Derivar", new()
        {
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"), ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"), ["Form.InformacionAdicional"] = "",
            ["Form.Comunicaciones"] = "", ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        }, preview));

        // Con el evento abierto siguen en las listas y en la cifra del Inicio, y la pantalla de cierre avisa de que saldrán.
        Assert.Contains(name, await PageAsync(nurse, "/Enfermeria/Indicaciones"));
        Assert.Contains(name, await PageAsync(doctor, "/Medicina/Indicaciones"));
        Assert.Matches(Figure(1, "indicación de Medicina pendiente"), await PageAsync(nurse, "/Enfermeria"));
        Assert.Matches(Figure(1, "indicación emitida"), await PageAsync(doctor, "/Medicina"));
        var openDetail = await PageAsync(nurse, nurseDetail);
        Assert.Contains("Ir a Indicaciones", openDetail);
        Assert.DoesNotContain(notice, openDetail);
        Assert.DoesNotContain(notice, await PageAsync(doctor, doctorDetail));
        var afterReferral = await PageAsync(doctor, closeUrl);
        Assert.Contains(leaves, afterReferral);
        Assert.DoesNotContain(stays, afterReferral);

        var protocolPage = await doctor.GetStringAsync($"/Medicina/Protocolo?eventoId={eventId}");
        await PostFormPageAsync(doctor, "/Medicina/IntentoLlamada", protocolPage, new()
        {
            ["Call.EventoId"] = eventId.ToString(), ["Call.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Call.Contacto"] = "Su hija",
            ["Call.LlamadoEn"] = ExtractValue(protocolPage, "Call.LlamadoEn"), ["Call.Resultado"] = "NoContesta", ["Call.Nota"] = "Volver a llamar por la tarde.",
        });
        Assert.Contains("Evento cerrado.", await FormAsync("Cerrar", new()
        {
            ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Relevante",
            ["Form.TextoComunicacion"] = "Ha ido a Urgencias para que la valoren.",
        }));

        Assert.DoesNotContain(name, await PageAsync(nurse, "/Enfermeria/Indicaciones"));
        Assert.DoesNotContain(name, await PageAsync(doctor, "/Medicina/Indicaciones"));
        Assert.Matches(Figure(0, "indicaciones de Medicina pendientes"), await PageAsync(nurse, "/Enfermeria"));
        Assert.Matches(Figure(0, "indicaciones emitidas"), await PageAsync(doctor, "/Medicina"));
        var closedDetail = await PageAsync(nurse, nurseDetail);
        Assert.Contains(indication, closedDetail);
        Assert.Contains(notice, closedDetail);
        Assert.DoesNotContain("Ir a Indicaciones", closedDetail);
        var medical = await PageAsync(doctor, doctorDetail);
        Assert.Contains(indication, medical);
        Assert.Contains(notice, medical);
    }

    [Fact]
    public async Task Indicaciones_DeUnTrasladadoElAvisoDiceQueYaNoEstaEnLaLista_YDeUnSuspendidoSalenConSuEpisodio()
    {
        const string name = "Residente Indicacion Suspendido Trasladado Funcional";
        var (doctor, eventId, connection) = await EventInMedicalValuationAsync(name);
        using var _ = connection;
        await PostFormPageAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(),
            ["Form.Valoracion"] = "Posible infección respiratoria.",
        });
        await PostFormPageAsync(doctor, "/Medicina/Indicacion", await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(),
            ["Form.Texto"] = "Control de SpO2 cada 4 horas.", ["Form.Criterio"] = "Si baja de 90 %, avisar.",
        });
        var accounts = (await connection.QueryAsync<(string Profile, string Subject, Guid ScopeId, Guid CenterId, Guid UnitId, Guid ResidentId)>("""
            SELECT scope.perfil_codigo, account.sujeto_externo, scope.id, scope.centro_id, e.unidad_id, e.residente_id
              FROM dbo.eventos_asistenciales e JOIN dbo.ambitos_perfil scope ON scope.centro_id = e.centro_id
              JOIN dbo.cuentas account ON account.id = scope.cuenta_id
             WHERE e.id = @eventId
            """, new { eventId })).ToDictionary(a => a.Profile);
        var (_, adminSubject, adminScopeId, centerId, unitId, residentId) = accounts["ADMINISTRACION"];
        var nurse = await LoginAsync(accounts["ENFERMERIA"].Subject);
        var indicationId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId });
        async Task<string> ListAsync() => WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Indicaciones"));
        async Task<string> MedicineListAsync() => WebUtility.HtmlDecode(await doctor.GetStringAsync("/Medicina/Indicaciones")).ReplaceLineEndings(" ");
        Task<string> AcknowledgeAsync(string page) => PostFormPageAsync(nurse, "/Enfermeria/ProgresoIndicacion", page, new()
        {
            ["eventoId"] = eventId.ToString(), ["indicacionId"] = indicationId.ToString(), ["revision"] = ExtractValue(page, "revision"),
        });
        Task<string?> IndicationStateAsync() =>
            connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.indicaciones_medicas WHERE id = @indicationId", new { indicationId });
        var admin = await LoginAsync(adminSubject);
        async Task<string> TransferAsync(Guid destination)
        {
            var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
            return await PostFormPageAsync(admin, "/Administracion/Trasladar", transferPage, new()
            {
                ["Form.ResidenteId"] = residentId.ToString(), ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"),
                ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destination.ToString(),
            });
        }

        var active = await ListAsync();
        Assert.Contains(name, active);
        Assert.DoesNotContain("Residente suspendido", active);
        Assert.DoesNotContain("Residente suspendido", await MedicineListAsync());

        // Trasladado a una unidad que no es de esta Enfermería, con la lista abierta de antes: el aviso dice el posible motivo, no «No se puede acceder…».
        var destinationId = await GrantUnitAsync((adminSubject, adminScopeId, centerId, unitId), "Planta destino de la indicacion");
        Assert.Contains("Residente trasladado.", await TransferAsync(destinationId));
        var rejected = await AcknowledgeAsync(active);
        Assert.Matches("alert-danger[^>]*>\\s*No se ha guardado: esta indicación ya no está en tu lista. Puede que el residente haya cambiado de unidad\\.", rejected);
        Assert.DoesNotContain("No se puede acceder a esta operación", rejected);
        Assert.DoesNotContain(name, rejected);
        Assert.Equal("PENDIENTE_LECTURA", await IndicationStateAsync());

        // De vuelta en su unidad, vuelve a la lista.
        Assert.Contains("Residente trasladado.", await TransferAsync(unitId));
        Assert.Contains(name, await ListAsync());

        // Suspendido por un ingreso hospitalario: la suspensión cierra el episodio (script 0142) y la indicación sale de las dos listas, sin cambiar. Con la
        // lista abierta de antes, registrarla dice que está suspendido, no que la indicación ha cambiado. Al reanudar no vuelve: el episodio sigue cerrado, y lo dice.
        var suspendPage = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        Assert.Contains("Se cerró 1 episodio abierto", await PostFormPageAsync(admin, "/Administracion/Suspender", suspendPage, new()
        {
            ["Form.ResidenteId"] = residentId.ToString(), ["Form.OperacionId"] = ExtractValue(suspendPage, "Form.OperacionId"), ["Form.ConfirmoCierre"] = "true",
        }));
        Assert.DoesNotContain(name, await ListAsync());
        Assert.DoesNotContain(name, await MedicineListAsync());
        var whileSuspended = await AcknowledgeAsync(active);
        Assert.Contains("El residente está suspendido por un ingreso hospitalario: no se puede actuar sobre él", whileSuspended);
        Assert.DoesNotContain("Esta indicación ha cambiado", whileSuspended);
        Assert.Equal("PENDIENTE_LECTURA", await IndicationStateAsync());
        await PostFormPageAsync(admin, $"/Administracion/Reanudar?residenteId={residentId}", await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"), new());
        Assert.DoesNotContain(name, await ListAsync());
        Assert.Contains("El evento se cerró al suspender la atención del residente por un ingreso hospitalario: lo que quedó sin cumplir ya no sale en Indicaciones.",
            WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/DetalleCambio?eventoId={eventId}")).ReplaceLineEndings(" "));
    }

    [Fact]
    public async Task Valoracion_GuardarEIndicar_GuardaYSaltaAlFormularioDeIndicaciones_ConLaAppEntera()
    {
        // Guía de pruebas 2, prueba 9 (CJ): desde la valoración, «Guardar e indicar a Enfermería» guarda y abre el formulario de indicaciones, sin pasar por el
        // detalle ni la conducta. «Guardar borrador» sigue yendo al detalle (y es el envío por defecto: va antes en el código).
        var (doctor, eventId, connection) = await EventInMedicalValuationAsync("Residente Guardar E Indicar Funcional");
        using var _ = connection;
        Task<int> VersionsAsync() => connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.valoraciones_medicas_versiones WHERE evento_id = @eventId", new { eventId });

        var medicalAssessmentPage = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"));
        Assert.Contains("Guardar e indicar a Enfermería", medicalAssessmentPage);
        Assert.True(medicalAssessmentPage.IndexOf("Guardar borrador", StringComparison.Ordinal) < medicalAssessmentPage.IndexOf("Guardar e indicar a Enfermería", StringComparison.Ordinal),
            "«Guardar borrador» debe ir antes en el código para ser el envío por defecto.");

        // Sin «indicar» no cambia nada: vuelve al detalle del escalado.
        var afterDraft = await PostFormPageAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
        });
        Assert.Contains("Valoración médica guardada.", afterDraft);
        Assert.DoesNotContain("Escribe ahora la indicación", afterDraft);
        Assert.Contains("Pasar a conducta médica", afterDraft);
        var versionsAfterDraft = await VersionsAsync();

        // Con «indicar» guarda (otra versión, con el contenido nuevo) y salta al formulario de indicaciones, con el aviso de la valoración y sin el «Puedes añadir otra».
        var indicationPage = await PostFormPageAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales y sibilancias.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.", ["indicar"] = "true",
        });
        Assert.Contains("Valoración médica guardada. Escribe ahora la indicación para Enfermería.", indicationPage);
        Assert.Contains("Indicación a Enfermería —", indicationPage);
        Assert.Contains("Registrar y añadir otra", indicationPage);
        Assert.DoesNotContain("Puedes añadir otra.", indicationPage);
        Assert.Equal(versionsAfterDraft + 1, await VersionsAsync());
        Assert.Equal("EN_VALORACION_MEDICA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));

        // El aviso se muestra una sola vez: al recargar el formulario ya no está.
        Assert.DoesNotContain("Escribe ahora la indicación para Enfermería.", WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}")));

        // Desde ahí se registra la indicación como siempre y el evento pasa a «Con indicación pendiente».
        var afterIndication = await PostFormPageAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.Texto"] = "Control de SpO2 cada 4 horas.",
            ["Form.Criterio"] = "Si baja de 90 %, avisar.",
        });
        Assert.Contains("Con indicación pendiente", afterIndication);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));

        // Con el evento ya con indicaciones la valoración no se abre (no se ofrece el botón) y un formulario viejo no puede guardar ni saltar.
        Assert.DoesNotContain("Guardar e indicar a Enfermería", WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}")));
        var versionsBeforeStale = await VersionsAsync();
        var stale = await PostFormPageAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Form.HallazgosExploracion"] = "Un formulario viejo.",
            ["Form.Valoracion"] = "Un formulario viejo.", ["indicar"] = "true",
        });
        Assert.DoesNotContain("Escribe ahora la indicación para Enfermería.", stale);
        Assert.Equal(versionsBeforeStale, await VersionsAsync());
    }

    [Fact]
    public async Task Valoracion_GuardarEIndicar_ConRevisionAntiguaOSinDatos_MuestraElErrorYNoSalta_ConLaAppEntera()
    {
        var (doctor, eventId, connection) = await EventInMedicalValuationAsync("Residente Indicar Con Error Funcional");
        using var _ = connection;
        Task<int> VersionsAsync() => connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.valoraciones_medicas_versiones WHERE evento_id = @eventId", new { eventId });
        var page = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"));
        var revision = await EventRevisionAsync(connection, eventId);

        // Sin ningún dato: «Revisa los datos…», se vuelve a pintar la valoración, no se salta y no se guarda nada.
        var empty = await PostFormPageAsync(doctor, "/Medicina/Valoracion", page, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = revision.ToString(), ["indicar"] = "true",
        });
        Assert.Contains("Revisa los datos: la valoración necesita al menos un dato", empty);
        Assert.DoesNotContain("Indicación a Enfermería —", empty);
        Assert.DoesNotContain("Escribe ahora la indicación para Enfermería.", empty);
        Assert.Equal(0, await VersionsAsync());

        // Con una revisión antigua (otro profesional cambió el evento): se pide recargar, lo escrito sigue en el formulario y no se salta.
        var stale = await PostFormPageAsync(doctor, "/Medicina/Valoracion", page, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (revision - 1).ToString(), ["Form.HallazgosExploracion"] = "Hallazgos que no se pierden.", ["indicar"] = "true",
        });
        Assert.Contains("Lo que has escrito sigue aquí para que puedas copiarlo.", stale);
        Assert.Contains("Hallazgos que no se pierden.", stale);
        Assert.DoesNotContain("Indicación a Enfermería —", stale);
        Assert.Equal(0, await VersionsAsync());

        // Y el aviso no queda guardado para otra pantalla: la indicación se abre sin él.
        Assert.DoesNotContain("Escribe ahora la indicación para Enfermería.", WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}")));
    }

    [Fact]
    public async Task Direccion_CierraUnEpisodioConIndicacionesSinCumplir_ConMotivo_ConLaAppEntera()
    {
        // CJ, tercera 5.1 (script 0075): con una indicación sin cumplir nadie más cierra el episodio; Dirección Clínica sí, con motivo y confirmación.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Cierre Excepcional Funcional");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var direction = await LoginAsync(await GrantDirectionAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return client.PostAsync(url, new FormUrlEncodedContent(fields)).ContinueWith(async r => WebUtility.HtmlDecode(await r.Result.Content.ReadAsStringAsync())).Unwrap();
        }

        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Valoracion", assessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha.",
        });
        var escalatePage = await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}");
        await PostAsync(nurse, "/Enfermeria/Escalar", escalatePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia.",
        });
        var medicalDetail = await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/EmpezarValoracion", medicalDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var medicalAssessmentPage = await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/Valoracion", medicalAssessmentPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
            ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
        });
        var indicationPage = await doctor.GetStringAsync($"/Medicina/Indicacion?eventoId={eventId}");
        await PostAsync(doctor, "/Medicina/Indicacion", indicationPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Texto"] = "Control de SpO2 cada 4 horas.",
            ["Form.Criterio"] = "Si baja de 90 %, avisar.",
        });
        Assert.Equal("CON_INDICACION_PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        // Dirección ve el episodio con el aviso y el formulario (solo hay uno si hay indicaciones abiertas); Enfermería no puede enviarlo.
        var episodeUrl = $"/Direccion/Episodio?eventoId={eventId}";
        var episode = WebUtility.HtmlDecode(await direction.GetStringAsync(episodeUrl));
        Assert.Contains("Cerrar el episodio con indicaciones sin cumplir", episode);
        Assert.Contains("1 indicación médica abierta", episode);
        Assert.Contains("no se tocan", episode);
        Assert.DoesNotContain("Control de SpO2 cada 4 horas.", episode);
        var byNurse = await PostAsync(nurse, "/Direccion/CerrarEpisodio", await nurse.GetStringAsync("/Enfermeria"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Motivo"] = "Intento de Enfermería.", ["Form.Confirmo"] = "true",
        });
        Assert.DoesNotContain("Episodio cerrado", byNurse);
        Assert.Equal("CON_INDICACION_PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        // Sin la casilla de confirmación o sin motivo, no se cierra.
        var withoutConfirmation = await PostAsync(direction, "/Direccion/CerrarEpisodio", episode, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Motivo"] = "Nadie va a cumplirla.",
        });
        var withoutReason = await PostAsync(direction, "/Direccion/CerrarEpisodio", episode, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Motivo"] = "  ", ["Form.Confirmo"] = "true",
        });
        Assert.Contains("Marca la casilla", withoutConfirmation);
        Assert.Contains("Escribe el motivo", withoutReason);
        Assert.Equal("CON_INDICACION_PENDIENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        var closed = await PostAsync(direction, "/Direccion/CerrarEpisodio", episode, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Motivo"] = "La residente fue trasladada a otro hospital.", ["Form.Confirmo"] = "true",
        });

        Assert.Contains("Episodio cerrado. Las indicaciones médicas se quedan sin resolver", closed);
        Assert.Equal(("CERRADO", "DIRECCION_EXCEPCIONAL", "NO_COMUNICAR"), await connection.QuerySingleAsync<(string, string, string)>(
            "SELECT estado_codigo, cierre_sistema_codigo, comunicacion_familiar_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        Assert.Equal("PENDIENTE_LECTURA", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.indicaciones_medicas WHERE evento_id = @eventId", new { eventId }));
        Assert.Equal("La residente fue trasladada a otro hospital.", await connection.ExecuteScalarAsync<string>(
            "SELECT motivo FROM dbo.cierres_excepcionales_direccion WHERE evento_id = @eventId", new { eventId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE recurso_id = @eventId AND accion_codigo = 'CLINICAL_EVENT_CLOSE_EXCEPTIONAL' AND perfil_activo = 'DIRECCION_CLINICA'", new { eventId }));
        // Ya cerrado, el episodio no se abre desde Dirección: vuelve a los pendientes sin distinguir el motivo.
        var reopened = await direction.GetAsync(episodeUrl);
        Assert.DoesNotContain("Cerrar el episodio con indicaciones sin cumplir", WebUtility.HtmlDecode(await reopened.Content.ReadAsStringAsync()));
    }
    [Fact]
    public async Task Enfermeria_DerivaAUrgenciasConComunicaciones_VistaPreviaFirmaYPdf_ConLaAppEntera()
    {
        // La pantalla de derivación de punta a punta: el apartado «Comunicaciones» se escribe, sale en la vista previa, viaja con la
        // huella al firmar y queda en el informe (con el usuario limitado, bajo la seguridad por filas).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Derivacion Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> RevisionAsync(Guid id) => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @id", new { id });

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional de derivación).",
            ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        (await nurse.PostAsync("/Enfermeria/EmpezarValoracion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(detailPage, "__RequestVerificationToken"),
            ["eventoId"] = eventId.ToString(),
            ["revision"] = (await RevisionAsync(eventId)).ToString(),
        }))).EnsureSuccessStatusCode();
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        (await nurse.PostAsync("/Enfermeria/Valoracion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(assessmentPage, "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(),
            ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(),
            ["Form.Hallazgos"] = "Crepitantes bilaterales.",
        }))).EnsureSuccessStatusCode();
        var activatePage = await nurse.GetStringAsync($"/Enfermeria/ActivarProtocolo?eventoId={eventId}");
        (await nurse.PostAsync("/Enfermeria/ActivarProtocolo", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(activatePage, "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(),
            ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(),
        }))).EnsureSuccessStatusCode();

        const string communications = "Contacto telefónico con SEM a las 18 h. Avisamos a la familia del traslado a Urgencias.";
        var referralPage = await nurse.GetStringAsync($"/Enfermeria/Derivar?eventoId={eventId}");
        Assert.Contains("Las alergias a medicamentos, las", WebUtility.HtmlDecode(referralPage));
        Assert.Contains("enfermedades e intervenciones y la medicación habitual salen solas de la ficha del residente", WebUtility.HtmlDecode(referralPage));
        Assert.Contains("aria-describedby=\"derivar-informacion-ayuda\"", referralPage);
        var preview = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/Derivar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(referralPage, "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(),
            ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(),
            ["Form.OperacionId"] = ExtractValue(referralPage, "Form.OperacionId"),
            ["Form.Motivo"] = "Desaturación que no remonta con oxigenoterapia.",
            ["Form.Comunicaciones"] = communications,
            ["Form.Accion"] = "VistaPrevia",
        }))).Content.ReadAsStringAsync());
        var signed = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/Derivar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(preview, "__RequestVerificationToken"),
            ["Form.EventoId"] = eventId.ToString(),
            ["Form.Revision"] = ExtractValue(preview, "Form.Revision"),
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"),
            ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"),
            ["Form.InformacionAdicional"] = "",
            ["Form.Comunicaciones"] = ExtractValue(preview, "Form.Comunicaciones"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"),
            ["Form.Accion"] = "Firmar",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Comunicaciones (opcional)", WebUtility.HtmlDecode(referralPage));
        Assert.Contains("Vista previa del informe", preview);
        Assert.Contains("Alergias e intolerancias a medicamentos", preview);
        Assert.Contains("Ficha pendiente de rellenar en este centro", preview);
        Assert.Contains("Enfermedades e intervenciones", preview);
        Assert.Contains("No equivale a «sin enfermedades»", preview);
        Assert.Contains("Medicación habitual", preview);
        Assert.Contains("No equivale a «no toma medicación»", preview);
        Assert.Contains(communications, preview);
        Assert.Contains("Informe de derivación firmado.", signed);
        Assert.Contains(communications, signed);
        Assert.Equal(communications, await connection.ExecuteScalarAsync<string>(
            "SELECT comunicaciones FROM dbo.informes_derivacion WHERE evento_id = @eventId", new { eventId }));

        // Guía de pruebas 1, prueba 12: tras derivar no hay nada que decidir; «Preparar comunicación» no es un botón que parezca no hacer nada.
        var closePage = await nurse.GetStringAsync($"/Enfermeria/Cerrar?eventoId={eventId}");
        var decisionInput = System.Text.RegularExpressions.Regex.Match(closePage, "<input[^>]*name=\"Form.Comunicacion\"[^>]*>").Value;
        Assert.Contains("type=\"hidden\"", decisionInput);
        Assert.Contains("value=\"Preparar\"", decisionInput);
        Assert.DoesNotContain("type=\"radio\"", closePage);
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task Derivar_SiElBasalNoSePuedeLeer_ElInformeLoDiceYSePuedeFirmar_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Basal Ilegible {area}");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctorSubject = await GrantMedicineAsync(seed);
        var doctor = await LoginAsync(doctorSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<Dictionary<string, string>> EventFields(params (string Name, string Value)[] fields)
        {
            var revision = await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
            var result = new Dictionary<string, string> { ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = revision.ToString() };
            foreach (var (name, value) in fields)
            {
                result[name] = value;
            }
            return result;
        }
        async Task StartAsync(HttpClient client, string url, string page) => await PostAsync(client, url, page, new()
        {
            ["eventoId"] = eventId.ToString(),
            ["revision"] = (await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId })).ToString(),
        });

        await StartAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage);
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"),
            await EventFields(("Form.Hallazgos", "Crepitantes.")));
        if (area == "Medicina")
        {
            await PostAsync(nurse, "/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"),
                await EventFields(("Form.Motivo", "Desaturación.")));
            await StartAsync(doctor, "/Medicina/EmpezarValoracion", await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"));
            await PostAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"),
                await EventFields(("Form.HallazgosExploracion", "Crepitantes bibasales.")));
        }
        var client = area == "Medicina" ? doctor : nurse;
        await PostAsync(client, $"/{area}/ActivarProtocolo", await client.GetStringAsync($"/{area}/ActivarProtocolo?eventoId={eventId}"), await EventFields());

        // Primero con la lectura bien (este residente no tiene basal) y después con la lectura del basal fallando.
        async Task<string> PreviewAsync(HttpClient who)
        {
            var referralPage = await who.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
            return await PostAsync(who, $"/{area}/Derivar", referralPage, await EventFields(
                ("Form.OperacionId", ExtractValue(referralPage, "Form.OperacionId")), ("Form.Motivo", "Desaturación que no remonta."), ("Form.Accion", "VistaPrevia")));
        }
        var readable = await PreviewAsync(client);
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => DispatchProxy.Create<IBaselineRepository, ClinicoFalloDeLecturaPagesTests.FailingPort>()))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, area == "Medicina" ? doctorSubject : nurseSubject)).EnsureSuccessStatusCode();
        var preview = await PreviewAsync(failing);
        var signed = await PostAsync(failing, $"/{area}/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"), ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"),
            ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"), ["Form.InformacionAdicional"] = "", ["Form.Comunicaciones"] = "",
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });

        const string unread = "No se ha podido leer el basal: este dato no es fiable.";
        Assert.Contains("Sin basal vigente registrado.", readable);
        Assert.DoesNotContain(unread, readable);
        Assert.Contains(unread, preview);
        Assert.DoesNotContain("Sin basal vigente registrado.", preview);
        Assert.Contains("Informe de derivación firmado.", signed);
        Assert.Contains("No se ha podido leer el basal", await connection.ExecuteScalarAsync<string>(
            "SELECT contenido_json FROM dbo.informes_derivacion WHERE evento_id = @eventId", new { eventId }));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task Derivar_SiAlFirmarFallaOSeRecuperaUnaLectura_NoLoAtribuyeSoloAOtroProfesional_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Firma Ilegible {area}");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctorSubject = await GrantMedicineAsync(seed);
        var doctor = await LoginAsync(doctorSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionNowAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        async Task<Dictionary<string, string>> EventFields(params (string Name, string Value)[] fields)
        {
            var result = new Dictionary<string, string> { ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString() };
            foreach (var (name, value) in fields)
            {
                result[name] = value;
            }
            return result;
        }
        async Task StartAsync(HttpClient client, string url, string page) => await PostAsync(client, url, page, new()
        {
            ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionNowAsync()).ToString(),
        });

        await StartAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage);
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"),
            await EventFields(("Form.Hallazgos", "Crepitantes.")));
        if (area == "Medicina")
        {
            await PostAsync(nurse, "/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"),
                await EventFields(("Form.Motivo", "Desaturación.")));
            await StartAsync(doctor, "/Medicina/EmpezarValoracion", await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"));
            await PostAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"),
                await EventFields(("Form.HallazgosExploracion", "Crepitantes bibasales.")));
        }
        await PostAsync(area == "Medicina" ? doctor : nurse, $"/{area}/ActivarProtocolo",
            await (area == "Medicina" ? doctor : nurse).GetStringAsync($"/{area}/ActivarProtocolo?eventoId={eventId}"), await EventFields());

        // La misma sesión lee bien o mal según el interruptor, para que cambie entre la vista previa y la firma.
        var broken = false;
        var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ReadCurrentSummaryAsync), _ => broken))).CreateClient();
        (await SesionTests.PostLoginAsync(client, area == "Medicina" ? doctorSubject : nurseSubject)).EnsureSuccessStatusCode();
        async Task<string> PreviewAsync()
        {
            var referralPage = await client.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
            return await PostAsync(client, $"/{area}/Derivar", referralPage, await EventFields(
                ("Form.OperacionId", ExtractValue(referralPage, "Form.OperacionId")), ("Form.Motivo", "Desaturación que no remonta."), ("Form.Accion", "VistaPrevia")));
        }
        Task<string> SignAsync(string preview) => PostAsync(client, $"/{area}/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"), ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"),
            ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"), ["Form.InformacionAdicional"] = "", ["Form.Comunicaciones"] = "",
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });

        var readable = await PreviewAsync();
        broken = true;
        var failedAtSigning = await SignAsync(readable);
        var unreadPreview = await PreviewAsync();
        broken = false;
        var recoveredAtSigning = await SignAsync(unreadPreview);

        const string nowUnread = "El informe ha cambiado desde la vista previa y ahora no se ha podido leer una parte.";
        Assert.Contains(nowUnread, failedAtSigning);
        Assert.DoesNotContain("otro profesional registró algo", failedAtSigning);
        Assert.Contains("No se ha podido leer el basal", failedAtSigning);
        Assert.Contains("o antes no se había podido leer una parte", recoveredAtSigning);
        Assert.DoesNotContain(nowUnread, recoveredAtSigning);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.informes_derivacion WHERE evento_id = @eventId", new { eventId }));
    }

    [Fact]
    public async Task ReanudarAtencion_SiFalla_ElErrorNoSaleComoExito_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Reanudar Fallido");
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentStatusRepository>(services, nameof(IResidentStatusRepository.ResumeAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var form = await failing.GetStringAsync($"/Administracion/Residente?residenteId={residentId}");

        var page = WebUtility.HtmlDecode(await (await failing.PostAsync($"/Administracion/Reanudar?residenteId={residentId}", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken") }))).Content.ReadAsStringAsync());

        Assert.Matches("alert-danger[^>]*>\\s*No se ha podido completar la operación\\.", page);
        Assert.DoesNotMatch("alert-success[^>]*>\\s*No se ha podido", page);
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task FichaDelResidente_SiUnBloqueNoSePuedeLeer_LoDice_YNoLoDaPorVacio(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Ficha Ilegible {area}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        if (area == "Medicina")
        {
            // Con permiso de basal, Medicina ve el mismo botón que Enfermería.
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), p.id, p.centro_id, 'BASELINE_INITIAL_COMPLETE', SYSUTCDATETIME(), p.cuenta_id
                  FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @subject
                """, new { subject });
        }
        var url = $"/{area}/Residente?residenteId={residentId}";
        var failingClient = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ReadCurrentSummaryAsync));
            FailMethod<IEnfermeriaResidentDirectory>(services, nameof(IEnfermeriaResidentDirectory.FindEmergencyContactAsync));
            services.AddScoped(_ => DispatchProxy.Create<IHealthBackgroundRepository, ClinicoFalloDeLecturaPagesTests.FailingPort>());
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failingClient, subject)).EnsureSuccessStatusCode();

        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));
        var failed = WebUtility.HtmlDecode(await failingClient.GetStringAsync(url));

        string[] errors =
        [
            "No se ha podido cargar el estado basal. Vuelve a intentarlo.",
            "No se han podido cargar los antecedentes de salud (alergias, enfermedades y medicación). Vuelve a intentarlo.",
            "No se han podido cargar los contactos urgentes. Vuelve a intentarlo.",
        ];
        string[] contents = ["Sin basal vigente registrado.", "Crear borrador de basal", "Alergias e intolerancias a medicamentos", "Familiar Prueba"];
        Assert.All(contents, text => Assert.Contains(text, readable));
        Assert.All(errors, text => Assert.DoesNotContain(text, readable));
        Assert.All(errors, text => Assert.Contains(text, failed));
        Assert.All(contents, text => Assert.DoesNotContain(text, failed));
        Assert.DoesNotContain("No hay contacto urgente designado", failed);
        Assert.Contains("Eventos abiertos", failed);
    }

    [Fact]
    public async Task EventoAbierto_SiElBasalNoSePuedeLeer_ElDetalleEscalarYElEscaladoLoDicen_YSePuedeEscalar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Detalle Ilegible");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctorSubject = await GrantMedicineAsync(seed);
        var doctor = await LoginAsync(doctorSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }
        async Task<string> GetAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes.",
        });

        var failingApp = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ReadCurrentSummaryAsync))));
        async Task<HttpClient> FailingAsync(string subject)
        {
            var client = failingApp.CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }
        var failingNurse = await FailingAsync(nurseSubject);
        var detailUrl = $"/Enfermeria/DetalleCambio?eventoId={eventId}";
        var escalateUrl = $"/Enfermeria/Escalar?eventoId={eventId}";

        string[] readable = [await GetAsync(nurse, detailUrl), await GetAsync(nurse, escalateUrl)];
        var escalatePage = await failingNurse.GetStringAsync(escalateUrl);
        var failed = new List<string>
        {
            await GetAsync(failingNurse, detailUrl),
            WebUtility.HtmlDecode(escalatePage),
            // El formulario devuelto con un error también tiene que decirlo.
            await PostAsync(failingNurse, "/Enfermeria/Escalar", escalatePage, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "",
            }),
        };
        var escalated = await PostAsync(failingNurse, "/Enfermeria/Escalar", escalatePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Desaturación.",
        });
        var medicalUrl = $"/Medicina/Escalado?eventoId={eventId}";
        readable = [.. readable, await GetAsync(doctor, medicalUrl)];
        failed.Add(await GetAsync(await FailingAsync(doctorSubject), medicalUrl));

        const string error = "No se ha podido cargar el estado basal. Vuelve a intentarlo.";
        const string none = "Sin basal vigente registrado.";
        Assert.All(readable, page => Assert.Contains(none, page));
        Assert.All(readable, page => Assert.DoesNotContain(error, page));
        Assert.All(failed, page => Assert.Contains(error, page));
        Assert.All(failed, page => Assert.DoesNotContain(none, page));
        Assert.Contains("Escribe el motivo del escalado.", failed[2]);
        Assert.Contains("Evento escalado a Medicina.", escalated);
    }

    /// <summary>Sin ninguna cuenta de Medicina que lo recoja, la decisión asistencial no ofrece escalar y dice qué hacer, la página de escalar vuelve a la decisión
    /// y un formulario enviado igualmente no escala: solo Medicina saca un evento de «Escalado a Medicina» (CJ, 1.2 del Centro de Día; Orlando, 2026-12-20).
    /// Con Medicina en la unidad, sí se ofrece y se escala.</summary>
    [Fact]
    public async Task Decision_SinMedicinaQueLoRecoja_NoOfreceEscalar_YElServidorNoEscala_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Sin Medicina");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await nurse.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }
        async Task<string> GetAsync(string url) => WebUtility.HtmlDecode(await nurse.GetStringAsync(url));

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync("/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync("/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        await PostAsync("/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "37,6 ºC.",
        });
        var decisionUrl = $"/Enfermeria/Decision?eventoId={eventId}";
        var escalateLink = $"href=\"/Enfermeria/Escalar?eventoId={eventId}\"";
        Dictionary<string, string> EscalateFields(int revision) => new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = revision.ToString(), ["Form.Motivo"] = "Febrícula persistente.",
        };

        var withoutMedicine = await GetAsync(decisionUrl);
        var escalatePageWithoutMedicine = await GetAsync($"/Enfermeria/Escalar?eventoId={eventId}");
        var rejected = await PostAsync("/Enfermeria/Escalar", withoutMedicine, EscalateFields(await RevisionAsync()));

        Assert.Contains("data-escalar-sin-medicina", withoutMedicine);
        Assert.Contains("ninguna cuenta de Medicina de la aplicación tiene a este residente", withoutMedicine);
        Assert.DoesNotContain(escalateLink, withoutMedicine);
        Assert.Contains("data-escalar-sin-medicina", escalatePageWithoutMedicine);
        Assert.DoesNotContain("Form.Motivo", escalatePageWithoutMedicine);
        Assert.Contains("No se ha escalado: ahora ninguna cuenta de Medicina de la aplicación tiene a este residente.", rejected);
        Assert.Contains("Febrícula persistente.", rejected);
        Assert.Equal("EN_VALORACION", await connection.ExecuteScalarAsync<string>(
            "SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        await GrantMedicineAsync(seed);
        var withMedicine = await GetAsync(decisionUrl);
        var escalated = await PostAsync("/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"), EscalateFields(await RevisionAsync()));

        Assert.DoesNotContain("data-escalar-sin-medicina", withMedicine);
        Assert.Contains(escalateLink, withMedicine);
        Assert.Contains("Evento escalado a Medicina.", escalated);
    }

    [Fact]
    public async Task Auxiliar_SiElBasalNoSePuedeLeer_RegistroYBasalLoDicen_YSePuedeCerrarElTurno_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Auxiliar Basal Ilegible");
        var subject = await GrantAuxiliarAsync(seed, residentId);
        var auxiliar = await LoginAsync(subject);
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.ReadCurrentSummaryAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var registerUrl = $"/Auxiliar/Registro?residenteId={residentId}";
        var baselineUrl = $"/Auxiliar/Basal?residenteId={residentId}";

        string[] readable =
        [
            WebUtility.HtmlDecode(await auxiliar.GetStringAsync(registerUrl)),
            WebUtility.HtmlDecode(await auxiliar.GetStringAsync(baselineUrl)),
        ];
        var registerPage = await failing.GetStringAsync(registerUrl);
        string[] failed = [WebUtility.HtmlDecode(registerPage), WebUtility.HtmlDecode(await failing.GetStringAsync(baselineUrl))];
        var closed = WebUtility.HtmlDecode(await (await failing.PostAsync("/Auxiliar/SinCambios", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["residenteId"] = residentId,
            ["operacionId"] = ExtractValue(registerPage, "operacionId"),
        }))).Content.ReadAsStringAsync());

        const string error = "No se ha podido cargar el estado basal. Vuelve a intentarlo.";
        const string none = "Sin basal vigente registrado";
        Assert.All(readable, page => Assert.Contains(none, page));
        Assert.All(readable, page => Assert.DoesNotContain(error, page));
        Assert.All(failed, page => Assert.Contains(error, page));
        Assert.All(failed, page => Assert.DoesNotContain(none, page));
        Assert.Contains("Consultar estado basal", failed[0]);
        Assert.Contains("Cierre registrado: sin cambios.", closed);
    }

    [Theory]
    [InlineData("Administracion")]
    [InlineData("Enfermeria")]
    public async Task FichaDelResidente_SiLaFotoNoSePuedeLeer_ElRecuadroLoDice_YNoOfreceCambiarla_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Foto Ilegible {area}");
        var subject = area == "Administracion" ? seed.ExternalSubject : await GrantNursingAsync(seed);
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentPhotoRepository>(services, nameof(IResidentPhotoRepository.ReadStatusAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var url = $"/{area}/Residente?residenteId={residentId}";

        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));
        var failed = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        const string error = "No se ha podido cargar la foto del residente. Vuelve a intentarlo.";
        // Administración puede cambiar la foto; Enfermería sin el permiso lee la explicación de que le falta.
        var card = area == "Administracion" ? "Guardar foto" : "Para poner o cambiar la foto hace falta el permiso";
        Assert.Contains("Foto de identificación", readable);
        Assert.Contains(card, readable);
        Assert.DoesNotContain(error, readable);
        Assert.Contains("Foto de identificación", failed);
        Assert.Contains(error, failed);
        Assert.DoesNotContain(card, failed);
        Assert.DoesNotContain("No quiere foto", failed);
    }

    [Theory]
    [InlineData("Administracion")]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task FichaDelResidente_SiLasCitasNoSePuedenLeer_ElBloqueLoDice_YNoDesaparece_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Citas Ilegibles {area}");
        var subject = area switch
        {
            "Administracion" => seed.ExternalSubject,
            "Medicina" => await GrantMedicineAsync(seed),
            _ => await GrantNursingAsync(seed),
        };
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            FailMethod<IExternalAppointmentRepository>(services, nameof(IExternalAppointmentRepository.ListAsync));
            FailMethod<IExternalAppointmentFamilySettings>(services, nameof(IExternalAppointmentFamilySettings.ReadResidentAsync));
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var url = $"/{area}/Residente?residenteId={residentId}";

        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));
        var failed = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        string[] errors =
        [
            "No se han podido cargar las citas externas. Vuelve a intentarlo.",
            "No se ha podido cargar lo que ve la familia de esta persona. Vuelve a intentarlo.",
        ];
        string[] contents = ["No hay citas externas abiertas en los próximos 60 días.", "las citas externas a las familias", "Ver o cambiar lo que ve la familia"];
        Assert.All(contents, text => Assert.Contains(text, readable));
        Assert.All(errors, text => Assert.DoesNotContain(text, readable));
        Assert.All(errors, text => Assert.Contains(text, failed));
        Assert.All(contents, text => Assert.DoesNotContain(text, failed));
        Assert.DoesNotContain("No se ha podido comprobar si hay citas por cerrar.", failed);
        Assert.DoesNotContain("Registrar cita externa", failed);
        Assert.Contains("Ver todas sus citas externas", failed);
        // Solo Administración registra citas aquí (Enfermería sin permiso y Medicina, no).
        Assert.Equal(area == "Administracion", readable.Contains("Registrar cita externa"));
    }

    [Fact]
    public async Task FichaDelResidente_SiSoloFallanLasCitasPorCerrar_ElBloqueLoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Por Cerrar Ilegible");
        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        // Las «por cerrar» son la consulta cuyo último día es anterior a hoy.
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IExternalAppointmentRepository>(
            services, nameof(IExternalAppointmentRepository.ListAsync), arguments => (DateOnly)arguments![2]! < today))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();

        var failed = WebUtility.HtmlDecode(await failing.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"));

        Assert.Contains("No se ha podido comprobar si hay citas por cerrar. Vuelve a intentarlo.", failed);
        Assert.Contains("No hay citas externas abiertas en los próximos 60 días.", failed);
        Assert.DoesNotContain("No se han podido cargar las citas externas.", failed);
    }

    [Fact]
    public async Task FichaAdministrativa_SiLaSuspensionNoSePuedeLeer_LoDice_YNoOfreceSuspenderNiReanudar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspension Ilegible");
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentStatusDirectory>(services, nameof(IResidentStatusDirectory.FindSuspensionAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var url = $"/Administracion/Residente?residenteId={residentId}";
        async Task<string> ReadAsync(HttpClient client) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        var readableActive = await ReadAsync(admin);
        var failedActive = await ReadAsync(failing);
        var form = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        (await admin.PostAsync("/Administracion/Suspender", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(form, "Form.OperacionId"),
            ["Form.Nota"] = "Hospital de prueba.",
        }))).EnsureSuccessStatusCode();
        var readableSuspended = await ReadAsync(admin);
        var failedSuspended = await ReadAsync(failing);

        const string error = "No se ha podido comprobar si el residente está suspendido por ingreso hospitalario. Vuelve a intentarlo.";
        const string suspend = "Suspender (ingreso hospitalario)";
        const string warning = "Suspendido por ingreso hospitalario desde el";
        const string resume = "Reanudar atención";
        Assert.Contains(suspend, readableActive);
        Assert.DoesNotContain(error, readableActive);
        Assert.Contains(warning, readableSuspended);
        Assert.Contains(resume, readableSuspended);
        Assert.DoesNotContain(suspend, readableSuspended);
        Assert.DoesNotContain(error, readableSuspended);
        Assert.All(new[] { failedActive, failedSuspended }, page =>
        {
            Assert.Contains(error, page);
            Assert.DoesNotContain(suspend, page);
            Assert.DoesNotContain(warning, page);
            Assert.DoesNotContain(resume, page);
            Assert.Contains("Dar de baja", page);
        });
    }

    [Fact]
    public async Task DarDeBaja_SiLasCitasNoSePuedenComprobar_LoDice_YNoDejaConfirmar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Citas Ilegibles");
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentStatusDirectory>(services, nameof(IResidentStatusDirectory.CountAppointmentLoadAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var url = $"/Administracion/DarDeBaja?residenteId={residentId}";

        var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        var failed = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        const string error = "No se han podido comprobar las citas y solicitudes a las que afectaría la baja. Vuelve a intentarlo.";
        const string none = "No tiene citas futuras ni solicitudes de cita abiertas";
        const string confirm = "<button type=\"submit\" class=\"btn btn-danger btn-lg\">Dar de baja</button>";
        Assert.Contains(none, readable);
        Assert.Contains(confirm, readable);
        Assert.DoesNotContain(error, readable);
        Assert.Contains(error, failed);
        Assert.DoesNotContain(none, failed);
        Assert.DoesNotContain(confirm, failed);
    }

    // CJ, 2026-12-08: salvo por fallecimiento, no se da de baja a un residente con episodios abiertos.
    [Fact]
    public async Task DarDeBaja_ConUnEpisodioAbierto_LoAvisa_YSoloLaAdmitePorFallecimiento_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Baja Episodio Abierto");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IResidentStatusDirectory>(services, nameof(IResidentStatusDirectory.CountAppointmentLoadAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var url = $"/Administracion/DarDeBaja?residenteId={residentId}";

        var registration = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registration, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registration, "OperacionId"),
            ["Observacion"] = "Tos desde la mañana.",
            ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();

        async Task<string> DischargeAsync(string reason)
        {
            var page = await admin.GetStringAsync(url);
            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId,
                ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
                ["Form.Motivo"] = reason,
            }))).Content.ReadAsStringAsync());
        }

        Task<string?> StateAsync() => connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId });

        var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        var failed = WebUtility.HtmlDecode(await failing.GetStringAsync(url));
        var refused = await DischargeAsync("TrasladoOtroCentro");
        var afterRefusal = await StateAsync();
        var deceased = await DischargeAsync("Fallecimiento");

        const string warning = "tiene 1 episodio abierto";
        Assert.Contains(warning, readable);
        Assert.DoesNotContain(warning, failed);
        Assert.Contains("Tampoco se ha podido comprobar si tiene episodios abiertos.", failed);
        Assert.Contains(ApplicationResultRunner.DischargeOpenEventsMessage, refused);
        Assert.Equal("ACTIVE", afterRefusal);
        Assert.Contains("se ha dado de baja", deceased);
        Assert.Equal("INACTIVE", await StateAsync());
    }

    // Una unidad inactiva puede quedarse en un edificio o una planta que se inactivan después (solo lo impiden las unidades activas).
    // La pantalla tiene que seguir enseñando dónde está: si el desplegable caía en «Sin edificio», «Guardar» le quitaba la ubicación.
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task UbicacionDeUnidad_EnUnEdificioOPlantaInactivos_SigueSeleccionada_YGuardarNoLaQuita(bool buildingActive, bool onFloor)
    {
        var seed = await SeedAsync();
        var buildingId = Guid.NewGuid();
        var floorId = onFloor ? Guid.NewGuid() : (Guid?)null;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.edificios (id, centro_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            SELECT @buildingId, @centerId, 'Edificio Norte', @buildingStatus, SYSUTCDATETIME(), cuenta_id
              FROM dbo.ambitos_perfil WHERE id = @profileScopeId;
            INSERT INTO dbo.plantas (id, centro_id, edificio_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            SELECT @floorId, @centerId, @buildingId, 'Planta 2', 'INACTIVE', SYSUTCDATETIME(), cuenta_id
              FROM dbo.ambitos_perfil WHERE id = @profileScopeId AND @floorId IS NOT NULL;
            UPDATE dbo.unidades SET estado = 'INACTIVE', edificio_id = @buildingId, planta_id = @floorId WHERE id = @unitId;
            """, new
        {
            buildingId, floorId, centerId = seed.CenterId, unitId = seed.UnitId, profileScopeId = seed.ProfileScopeId,
            buildingStatus = buildingActive ? "ACTIVE" : "INACTIVE",
        });
        var admin = await LoginAsync(seed.ExternalSubject);

        var page = await admin.GetStringAsync($"/Administracion/UbicacionUnidad?unidadId={seed.UnitId}");
        var current = floorId is null ? $"b:{buildingId}" : $"f:{buildingId}:{floorId}";
        var posted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/UbicacionUnidad", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["Form.UnidadId"] = seed.UnitId.ToString(),
            ["Form.Ubicacion"] = current,
        }))).Content.ReadAsStringAsync());

        var selected = Regex.Matches(WebUtility.HtmlDecode(page), "<option[^>]*selected=\"selected\"[^>]*>[^<]*</option>").Select(m => m.Value);
        var option = Assert.Single(selected);
        Assert.Contains($"value=\"{current}\"", option);
        Assert.Contains(onFloor ? "Edificio Norte · Planta 2 (ubicación actual, inactiva)" : "Edificio Norte (sin planta) (ubicación actual, inactiva)", option);
        Assert.Contains("Elige un edificio y una planta activos.", posted);
        Task<(Guid? BuildingId, Guid? FloorId)> StoredAsync() => connection.QuerySingleAsync<(Guid? BuildingId, Guid? FloorId)>(
            "SELECT edificio_id, planta_id FROM dbo.unidades WHERE id = @unitId", new { unitId = seed.UnitId });
        Assert.Equal((buildingId, floorId), await StoredAsync());

        // Quitarla a propósito, eligiendo «Sin edificio», sí se puede.
        (await admin.PostAsync("/Administracion/UbicacionUnidad", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["Form.UnidadId"] = seed.UnitId.ToString(),
            ["Form.Ubicacion"] = "",
        }))).EnsureSuccessStatusCode();
        Assert.Equal((null, null), await StoredAsync());
    }

    // ubicaciones.js enseña solo las camas de la unidad elegida: necesita saber de qué lista depende y de qué unidad es cada grupo. Las dos unidades
    // se llaman igual para que no baste con el nombre, y una tercera sin habitaciones no tiene grupo: de ahí sale el aviso de que no hay.
    [Fact]
    public async Task AltaTrasladoYReactivacion_CadaGrupoDeCamasDiceDeQueUnidadEs_YLaPaginaCargaElScript()
    {
        var seed = await SeedAsync();
        var otherUnit = Guid.NewGuid();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @account UNIQUEIDENTIFIER = (SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @profileScopeId);
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            SELECT @otherUnit, centro_id, LEFT(CONCAT('U-', @otherUnit), 20), nombre_visible, 'ACTIVE', SYSUTCDATETIME(), tipo_de_servicio
              FROM dbo.unidades WHERE id = @unitId;
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, @otherUnit, SYSUTCDATETIME(), @account);
            INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            VALUES (NEWID(), @centerId, @unitId, N'Habitación 1', 'ACTIVE', SYSUTCDATETIME(), @account),
                   (NEWID(), @centerId, @otherUnit, N'Habitación 2', 'ACTIVE', SYSUTCDATETIME(), @account);
            """, new { otherUnit, unitId = seed.UnitId, centerId = seed.CenterId, profileScopeId = seed.ProfileScopeId });
        var admin = await LoginAsync(seed.ExternalSubject);
        var staying = await CreateResidentAsync(admin, seed, "Residente Que Se Traslada");
        var leaving = await CreateResidentAsync(admin, seed, "Residente Que Vuelve");
        await DarDeBajaPorFallecimientoAsync(admin, leaving);
        var emptyUnit = await GrantUnitAsync(seed, "Unidad sin habitaciones");
        var nurseSubject = await GrantNursingAsync(seed);
        await connection.ExecuteAsync("""
            DECLARE @account UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject);
            DECLARE @scope UNIQUEIDENTIFIER = (SELECT id FROM dbo.ambitos_perfil WHERE cuenta_id = @account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, @otherUnit, SYSUTCDATETIME(), @account), (NEWID(), @scope, @centerId, @emptyUnit, SYSUTCDATETIME(), @account);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, 'RESIDENT_TRANSFER', SYSUTCDATETIME(), @account);
            """, new { nurseSubject, centerId = seed.CenterId, otherUnit, emptyUnit });
        var nurse = await LoginAsync(nurseSubject);

        foreach (var (client, url) in new[]
        {
            (admin, "/Residents/Create"), (admin, $"/Administracion/Trasladar?residenteId={staying}"),
            (admin, $"/Administracion/Reactivar?residenteId={leaving}"), (nurse, $"/Enfermeria/Trasladar?residenteId={staying}"),
        })
        {
            var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));
            var unitList = Regex.Match(page, "data-ubicaciones-de=\"([^\"]+)\"").Groups[1].Value;

            Assert.Matches($"<select[^>]* id=\"{unitList}\"", page);
            Assert.Contains($"<option value=\"{emptyUnit}\"", page);
            Assert.Contains("data-aviso-ubicacion", page);
            Assert.Contains("/js/ubicaciones.js", page);
            Assert.Equal(new[] { seed.UnitId, otherUnit }.Order(),
                Regex.Matches(page, "<optgroup[^>]* data-unidad=\"([^\"]+)\"").Select(m => Guid.Parse(m.Groups[1].Value)).Order());
        }
    }

    [Fact]
    public async Task UbicacionDeUnidad_SiLosEdificiosNoSePuedenLeer_LoDice_YNoOfreceGuardar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<ICenterLayoutDirectory>(services, nameof(ICenterLayoutDirectory.ListBuildingsAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var url = $"/Administracion/UbicacionUnidad?unidadId={seed.UnitId}";

        var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        var form = await failing.GetStringAsync(url);
        var failed = WebUtility.HtmlDecode(form);
        // Un envío que vuelve a pintar la pantalla (valor no válido) tampoco puede dar por vacía la lista.
        var posted = WebUtility.HtmlDecode(await (await failing.PostAsync("/Administracion/UbicacionUnidad", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"),
            ["Form.UnidadId"] = seed.UnitId.ToString(),
            ["Form.Ubicacion"] = "x:1",
        }))).Content.ReadAsStringAsync());

        const string error = "No se han podido cargar los edificios. Vuelve a intentarlo.";
        const string none = "No hay edificios activos.";
        const string choice = "name=\"Form.Ubicacion\"";
        const string save = ">Guardar</button>";
        Assert.Contains(none, readable);
        Assert.Contains(choice, readable);
        Assert.Contains(save, readable);
        Assert.DoesNotContain(error, readable);
        Assert.Contains("Elige una ubicación de la lista.", posted);
        Assert.All(new[] { failed, posted }, page =>
        {
            Assert.Contains(error, page);
            Assert.DoesNotContain(none, page);
            Assert.DoesNotContain(choice, page);
            Assert.DoesNotContain(save, page);
        });
    }

    [Fact]
    public async Task VincularFamiliar_SiNoSePuedeBuscar_LoDice_YNoAfirmaQueNoExista_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Busqueda Ilegible");
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IAdministracionResidentDirectory>(
            services, nameof(IAdministracionResidentDirectory.ListLinkableFamilyAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var url = $"/Administracion/VincularFamiliar?residenteId={residentId}&q=Zacarias";

        var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        var form = await failing.GetStringAsync(url);
        var failed = WebUtility.HtmlDecode(form);
        // Un envío que vuelve a pintar la pantalla (sin elegir a nadie) tampoco puede decir que no existe.
        var posted = WebUtility.HtmlDecode(await (await failing.PostAsync("/Administracion/VincularFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Q"] = "Zacarias",
        }))).Content.ReadAsStringAsync());

        const string error = "No se ha podido buscar entre los familiares del centro. Vuelve a intentarlo.";
        const string none = "Ningún familiar del centro coincide";
        const string link = ">Vincular familiar</button>";
        Assert.Contains(none, readable);
        Assert.DoesNotContain(error, readable);
        Assert.All(new[] { failed, posted }, page =>
        {
            Assert.Contains(error, page);
            Assert.DoesNotContain(none, page);
            Assert.DoesNotContain(link, page);
        });
    }

    [Fact]
    public async Task CitasPendientes_SiNoSePuedenLeer_ElInicioLaListaYLaAgendaLoDicen_YNoDesaparecen_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        async Task<HttpClient> FailingAsync<T>(string method, Func<object?[]?, bool>? when = null) where T : class
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<T>(services, method, when))).CreateClient();
            (await SesionTests.PostLoginAsync(client, seed.ExternalSubject)).EnsureSuccessStatusCode();
            return client;
        }

        async Task<string> ReadAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        // Las «sin cubrir» son la consulta que empieza hoy; las «por cerrar», la que acaba antes de hoy.
        var noUncovered = await FailingAsync<IExternalAppointmentRepository>(nameof(IExternalAppointmentRepository.ListAsync), arguments => (DateOnly)arguments![1]! == today);
        var noOverdue = await FailingAsync<IExternalAppointmentRepository>(nameof(IExternalAppointmentRepository.ListAsync), arguments => (DateOnly)arguments![2]! < today);
        var noOffered = await FailingAsync<IExternalAppointmentFamilySettings>(nameof(IExternalAppointmentFamilySettings.ListOfferedAsync));
        var noPast = await FailingAsync<IAppointmentServiceRepository>(nameof(IAppointmentServiceRepository.ListPastUnclosedAsync));
        var noAgenda = await FailingAsync<IAppointmentServiceRepository>(nameof(IAppointmentServiceRepository.ListAgendaAsync));

        const string uncoveredError = "No se han podido cargar las citas externas con algo sin cubrir. Vuelve a intentarlo.";
        const string overdueError = "No se ha podido comprobar si hay citas por cerrar. Vuelve a intentarlo.";
        const string offeredError = "No se ha podido comprobar si la familia se ha ofrecido a cubrir alguna de estas citas. Vuelve a intentarlo.";
        const string pastError = "No se ha podido comprobar si hay citas pasadas sin cerrar. Vuelve a intentarlo.";
        const string nothing = "No hay nada pendiente.";
        const string emptyWeek = "No hay citas esta semana.";

        // Centro sin nada que atender: si no se leen las citas externas, no se afirma que no haya nada pendiente.
        var empty = await ReadAsync(admin, "/Administracion");
        Assert.Contains(nothing, empty);
        Assert.All(new[] { uncoveredError, overdueError, offeredError }, error => Assert.DoesNotContain(error, empty));
        foreach (var (client, error) in new[] { (noUncovered, uncoveredError), (noOverdue, overdueError) })
        {
            var page = await ReadAsync(client, "/Administracion");
            Assert.Contains(error, page);
            Assert.DoesNotContain(nothing, page);
        }

        // Con una cita sin cubrir: si no se sabe si la familia se ha ofrecido, la lista sigue y lo dice.
        var residentId = await CreateResidentAsync(admin, seed, "Residente Pendientes Ilegibles");
        var form = await admin.GetStringAsync($"/CitasExternas/Nueva?residenteId={residentId}");
        (await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = today.ToString("yyyy-MM-dd"), ["Form.Tipo"] = "CONSULTA", ["Form.Lugar"] = "Hospital de Prueba",
            ["Form.TransporteModo"] = "FAMILIA", ["Form.AcompananteModo"] = "FAMILIAR", ["Form.Visibilidad"] = "SIN_ESPECIALIDAD",
        }))).EnsureSuccessStatusCode();
        var unknownOffers = await ReadAsync(noOffered, "/Administracion");
        Assert.Contains(offeredError, unknownOffers);
        Assert.Contains("Residente Pendientes Ilegibles", unknownOffers);

        // Con citas externas pendientes no se afirma que no haya nada: salen en su bloque, debajo. El resto de «Requiere atención» se deja a cero.
        const string onlyExternal = "Lo único pendiente son las citas externas de más abajo.";
        var nothingElse = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped<ResidApp.Application.Ports.IAdministrationOverviewReader, NothingElsePending>())).CreateClient();
        (await SesionTests.PostLoginAsync(nothingElse, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var uncoveredHome = await ReadAsync(nothingElse, "/Administracion");
        Assert.Contains("Citas externas con algo sin cubrir", uncoveredHome);
        Assert.DoesNotContain(nothing, uncoveredHome);
        Assert.Contains(onlyExternal, uncoveredHome);

        // La lista de citas externas.
        Assert.DoesNotContain(overdueError, await ReadAsync(admin, "/CitasExternas"));
        var list = await ReadAsync(noOverdue, "/CitasExternas");
        Assert.Contains(overdueError, list);
        Assert.Contains("Residente Pendientes Ilegibles", list);

        // La agenda de citas con la familia.
        var agenda = await ReadAsync(admin, "/Administracion/AgendaCitas");
        Assert.Contains(emptyWeek, agenda);
        // Un valor mal escrito en la dirección no es una semana ilegible: se enseña la actual, vacía.
        Assert.Contains(emptyWeek, await ReadAsync(admin, "/Administracion/AgendaCitas?semana=mal"));
        Assert.DoesNotContain(pastError, agenda);
        Assert.Contains(pastError, await ReadAsync(noPast, "/Administracion/AgendaCitas"));
        Assert.DoesNotContain(emptyWeek, await ReadAsync(noAgenda, "/Administracion/AgendaCitas"));

        // Tampoco con una cita por cerrar.
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("UPDATE dbo.citas_externas SET fecha = @date, version = version + 1 WHERE residente_id = @residentId",
                new { residentId = Guid.Parse(residentId), date = today.AddDays(-1).ToDateTime(TimeOnly.MinValue) });
        }

        var overdueHome = await ReadAsync(nothingElse, "/Administracion");
        Assert.Contains("El día de estas citas ya pasó", overdueHome);
        Assert.DoesNotContain(nothing, overdueHome);
        Assert.Contains(onlyExternal, overdueHome);
    }

    private sealed class NothingElsePending : ResidApp.Application.Ports.IAdministrationOverviewReader
    {
        public Task<ResidApp.Application.Ports.AdministrationOverview> ReadAsync(
            ResidApp.Application.Ports.AccountAdministrationAccess access, ResidApp.Application.Ports.AdministrationOverviewPeriod period, CancellationToken ct = default) =>
            Task.FromResult(new ResidApp.Application.Ports.AdministrationOverview(0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0));
    }

    [Fact]
    public async Task CitaExterna_SiLasOfertasOElPermisoNoSePuedenLeer_LoDice_YNoAfirmaQueFalteElPermiso_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Permiso Ilegible");
        var nurseSubject = await GrantNursingAsync(seed);
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), a.id, a.centro_id, @permission, SYSUTCDATETIME(), a.cuenta_id
                  FROM dbo.ambitos_perfil a JOIN dbo.cuentas c ON c.id = a.cuenta_id WHERE c.sujeto_externo = @nurseSubject
                """, new { nurseSubject, permission = ResidApp.Domain.Accounts.ProfilePermissions.ExternalAppointmentManage });
        }

        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string formPath, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync(formPath), "__RequestVerificationToken");
            return (await client.PostAsync(path, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        var registered = await PostAsync(admin, "/CitasExternas/Nueva", nueva, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = today.ToString("yyyy-MM-dd"), ["Form.Tipo"] = "CONSULTA", ["Form.Lugar"] = "Hospital de Prueba",
            ["Form.TransporteModo"] = "FAMILIA", ["Form.AcompananteModo"] = "FAMILIAR", ["Form.Visibilidad"] = "SIN_ESPECIALIDAD",
        });
        var citaId = Regex.Match(registered.RequestMessage!.RequestUri!.PathAndQuery, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value;
        var ver = $"/CitasExternas/Ver?id={citaId}";

        // Ofertas de la familia que no se pueden leer.
        var withoutOffers = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IExternalAppointmentFamilySettings>(services, nameof(IExternalAppointmentFamilySettings.ReadOffersAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(withoutOffers, seed.ExternalSubject)).EnsureSuccessStatusCode();
        const string offersError = "No se ha podido cargar lo que ha ofrecido la familia. Vuelve a intentarlo.";
        Assert.DoesNotContain(offersError, WebUtility.HtmlDecode(await admin.GetStringAsync(ver)));
        Assert.Contains(offersError, WebUtility.HtmlDecode(await withoutOffers.GetStringAsync(ver)));
        // Al cambiar la cita se dice antes de guardar, también cuando el formulario vuelve con un error.
        var editar = $"/CitasExternas/Editar?id={citaId}";
        const string beforeSaving = offersError + " Si confirmas el transporte o el acompañante, un ofrecimiento suyo dejaría de contar.";
        Assert.DoesNotContain(offersError, WebUtility.HtmlDecode(await admin.GetStringAsync(editar)));
        Assert.Contains(beforeSaving, WebUtility.HtmlDecode(await withoutOffers.GetStringAsync(editar)));
        var invalid = await PostAsync(withoutOffers, "/CitasExternas/Editar", editar, new() { ["Form.CitaId"] = citaId, ["Form.VersionVista"] = "1" });
        Assert.Contains(beforeSaving, WebUtility.HtmlDecode(await invalid.Content.ReadAsStringAsync()));

        // El permiso de Enfermería: solo falla la lectura número failAt desde que se arma (la primera es la de la propia cita).
        var calls = 0;
        var failAt = 0;
        var nurse = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListPermissionsAsync), _ => ++calls == failAt))).CreateClient();
        (await SesionTests.PostLoginAsync(nurse, nurseSubject)).EnsureSuccessStatusCode();
        async Task<string> FailingAsync(int call, Func<Task<HttpResponseMessage>> request)
        {
            (calls, failAt) = (0, call);
            var page = WebUtility.HtmlDecode(await (await request()).Content.ReadAsStringAsync());
            Assert.True(calls >= call, "La lectura del permiso que debía fallar no se ha llegado a hacer.");
            failAt = 0;
            return page;
        }

        const string unread = "No se ha podido comprobar si puedes registrar o cambiar citas. Vuelve a intentarlo.";
        const string change = "Cambiar la cita";
        const string register = "Registrar la siguiente cita";
        const string viewOnly = "Solo puedes ver esta cita";
        const string whoRegisters = "La registran Administración y las Enfermerías con permiso.";
        const string askAdmin = "pídeselo a Administración";
        var readable = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        Assert.Contains(change, readable);
        Assert.DoesNotContain(unread, readable);

        var openDetail = await FailingAsync(2, () => nurse.GetAsync(ver));
        Assert.Contains(unread, openDetail);
        Assert.DoesNotContain(change, openDetail);
        Assert.DoesNotContain(viewOnly, openDetail);

        foreach (var (call, path) in new[] { (1, nueva), (2, $"/CitasExternas/Editar?id={citaId}"), (2, $"/CitasExternas/Cancelar?id={citaId}") })
        {
            var page = await FailingAsync(call, () => nurse.GetAsync(path));
            Assert.Contains(unread, page);
            Assert.DoesNotContain(askAdmin, page);
        }

        await PostAsync(admin, "/CitasExternas/Estado", ver, new() { ["id"] = citaId, ["version"] = "1", ["estado"] = "REALIZADA" });
        Assert.Contains(register, WebUtility.HtmlDecode(await nurse.GetStringAsync(ver)));
        var closedDetail = await FailingAsync(2, () => nurse.GetAsync(ver));
        Assert.Contains(unread, closedDetail);
        Assert.DoesNotContain(register, closedDetail);
        Assert.DoesNotContain(whoRegisters, closedDetail);

        var token = ExtractValue(await nurse.GetStringAsync(ver), "__RequestVerificationToken");
        var next = await FailingAsync(2, () => nurse.PostAsync("/CitasExternas/SiguienteCita", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["id"] = citaId,
        })));
        Assert.Contains(unread, next);
        Assert.DoesNotContain(askAdmin, next);
    }

    [Fact]
    public async Task CitaExterna_SiLaNotaOLaSiguienteCitaNoSePuedenLeer_ElDetalleLoDice_YNoOfreceEscribirlas_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Nota Ilegible");
        var nurseSubject = await GrantNursingAsync(seed);
        var doctorSubject = await GrantMedicineAsync(seed);
        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";

        async Task<HttpResponseMessage> PostAsync(HttpClient client, string path, string formPath, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(await client.GetStringAsync(formPath), "__RequestVerificationToken");
            return (await client.PostAsync(path, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        var registered = await PostAsync(admin, "/CitasExternas/Nueva", nueva, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = today.ToString("yyyy-MM-dd"), ["Form.Tipo"] = "CONSULTA", ["Form.Lugar"] = "Hospital de Prueba",
            ["Form.TransporteModo"] = "FAMILIA", ["Form.AcompananteModo"] = "FAMILIAR", ["Form.Visibilidad"] = "SIN_ESPECIALIDAD",
        });
        var citaId = Regex.Match(registered.RequestMessage!.RequestUri!.PathAndQuery, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value;
        var ver = $"/CitasExternas/Ver?id={citaId}";
        await PostAsync(admin, "/CitasExternas/Estado", ver, new() { ["id"] = citaId, ["version"] = "1", ["estado"] = "REALIZADA" });
        var nurse = await LoginAsync(nurseSubject);
        await PostAsync(nurse, "/CitasExternas/Anotar", $"/CitasExternas/Anotar?id={citaId}", new()
        {
            ["Form.CitaId"] = citaId, ["Form.VersionVista"] = "0", ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Resultado"] = "PENDIENTE_INFORME",
            ["Form.Texto"] = "Recoger el informe el viernes", ["Form.Siguiente"] = "meses", ["Form.SiguienteMeses"] = "6",
        });

        async Task<HttpClient> FailingAsync(string method, string subject)
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IExternalAppointmentRepository>(services, method))).CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }

        async Task<string> ReadAsync(HttpClient client) => WebUtility.HtmlDecode(await client.GetStringAsync(ver));

        const string noteError = "No se ha podido cargar la nota. Vuelve a intentarlo.";
        const string nextError = "No se ha podido cargar la siguiente cita. Vuelve a intentarlo.";
        const string register = "Registrar la siguiente cita";

        var readableNurse = await ReadAsync(nurse);
        var readableAdmin = await ReadAsync(admin);
        Assert.Contains("Recoger el informe el viernes", readableNurse);
        Assert.Contains("Cambiar la nota", readableNurse);
        Assert.Contains(register, readableAdmin);
        Assert.DoesNotContain(noteError, readableNurse);
        Assert.DoesNotContain(nextError, readableAdmin);

        foreach (var subject in new[] { nurseSubject, doctorSubject })
        {
            var page = await ReadAsync(await FailingAsync(nameof(IExternalAppointmentRepository.FindCurrentNoteAsync), subject));
            Assert.Contains(noteError, page);
            Assert.DoesNotContain("Todavía no hay nota", page);
            Assert.DoesNotContain("Anotar al terminar", page);
            Assert.DoesNotContain("Cambiar la nota", page);
            Assert.Contains("Ver versiones anteriores", page);
            Assert.Contains("Siguiente cita prevista", page);
        }

        var failingAdmin = await FailingAsync(nameof(IExternalAppointmentRepository.FindFollowUpAsync), seed.ExternalSubject);
        var failedAdmin = await ReadAsync(failingAdmin);
        var posted = WebUtility.HtmlDecode(await (await PostAsync(failingAdmin, "/CitasExternas/SiguienteCita", nueva, new() { ["id"] = citaId }))
            .Content.ReadAsStringAsync());
        Assert.Contains(nextError, failedAdmin);
        Assert.DoesNotContain(register, failedAdmin);
        Assert.DoesNotContain("Todavía no hay una siguiente cita", failedAdmin);
        Assert.Contains(nextError, posted);
        Assert.DoesNotContain("Es la siguiente cita de la del", posted);
        Assert.DoesNotContain("name=\"Form.CitaOrigenId\"", posted);

        var failedNurse = await ReadAsync(await FailingAsync(nameof(IExternalAppointmentRepository.FindFollowUpAsync), nurseSubject));
        Assert.Contains(nextError, failedNurse);
        Assert.Contains("Recoger el informe el viernes", failedNurse);
    }

    [Theory]
    [InlineData("Enfermeria", "permisos", "No se ha podido comprobar si puedes trasladar a este residente. Vuelve a intentarlo.")]
    [InlineData("Enfermeria", "borrador", "No se ha podido comprobar si han cancelado un borrador tuyo del basal. Vuelve a intentarlo.")]
    [InlineData("Medicina", "borrador", "No se ha podido comprobar si han cancelado un borrador tuyo del basal. Vuelve a intentarlo.")]
    [InlineData("Medicina", "basal", "No se ha podido comprobar si puedes preparar el basal de este residente. Vuelve a intentarlo.")]
    [InlineData("Enfermeria", "basal", "No se ha podido comprobar si puedes preparar el basal de este residente. Vuelve a intentarlo.")]
    public async Task FichaDelResidente_SiUnAvisoOUnPermisoNoSePuedenLeer_LoDice_ConLaAppEntera(string area, string broken, string unread)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Aviso Ilegible {area}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var url = $"/{area}/Residente?residenteId={residentId}";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            switch (broken)
            {
                case "permisos":
                    FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListPermissionsAsync));
                    break;
                case "borrador":
                    FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.FindDraftCancelledByTransferAsync));
                    break;
                default:
                    FailMethod<IAuthorizationEvidenceProvider>(services, nameof(IAuthorizationEvidenceProvider.LoadEvidenceAsync),
                        args => args!.Any(a => a is ResidApp.Application.Authorization.AuthorizationTarget.Draft));
                    break;
            }
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        Assert.DoesNotContain(unread, readable);
        Assert.Contains(unread, page);
    }

    /// <summary>Si no se puede comprobar el permiso del basal, la ficha lo dice y no ofrece el acceso ni dice que falte el permiso.</summary>
    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task FichaDelResidente_SiNoSePuedeComprobarElPermisoDelBasal_NoOfreceElAcceso_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Permiso Sin Comprobar {area}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        if (area == "Medicina")
        {
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            await connection.ExecuteAsync("""
                INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), p.id, p.centro_id, 'BASELINE_INITIAL_COMPLETE', SYSUTCDATETIME(), p.cuenta_id
                  FROM dbo.ambitos_perfil p JOIN dbo.cuentas c ON c.id = p.cuenta_id WHERE c.sujeto_externo = @subject
                """, new { subject });
        }
        var url = $"/{area}/Residente?residenteId={residentId}";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IAuthorizationEvidenceProvider>(services, nameof(IAuthorizationEvidenceProvider.LoadEvidenceAsync),
                args => args!.Any(a => a is ResidApp.Application.Authorization.AuthorizationTarget.Draft)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        Assert.Contains("Crear borrador de basal", readable);
        Assert.Contains("No se ha podido comprobar si puedes preparar el basal de este residente. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("Crear borrador de basal", page);
        Assert.DoesNotContain("Iniciar reevaluación", page);
        Assert.DoesNotContain("hace falta el permiso «Basal inicial (al alta)»", page);
    }

    /// <summary>Sin borrador propio, la pantalla del borrador comprueba el permiso que toca y si ya hay otro activo: si no puede, lo dice y no ofrece crearlo.</summary>
    [Theory]
    [InlineData("permiso", "No se ha podido comprobar si puedes preparar el basal de este residente. Vuelve a intentarlo.")]
    [InlineData("ajeno", "No se ha podido comprobar si ya hay un borrador activo del basal de este residente. Vuelve a intentarlo.")]
    public async Task BorradorDelBasal_SiNoSePuedeComprobarElPermisoOSiHayOtro_LoDice_YNoOfreceCrearlo_ConLaAppEntera(string broken, string unread)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Borrador Sin Comprobar {broken}");
        var subject = await GrantNursingAsync(seed);
        var url = $"/EnfermeriaBasal/Draft?residenteId={residentId}";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            if (broken == "permiso")
            {
                FailMethod<IAuthorizationEvidenceProvider>(services, nameof(IAuthorizationEvidenceProvider.LoadEvidenceAsync),
                    args => args!.Any(a => a is ResidApp.Application.Authorization.AuthorizationTarget.Draft));
            }
            else
            {
                FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.FindActiveDraftProfileAsync));
            }
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        Assert.DoesNotContain(unread, readable);
        Assert.Contains("/EnfermeriaBasal/CrearBorrador", readable);
        Assert.Contains(unread, page);
        Assert.DoesNotContain("/EnfermeriaBasal/CrearBorrador", page);
        Assert.DoesNotContain("No hay ningún borrador activo", page);
    }

    [Fact]
    public async Task CitaExterna_SiLaCitaDeLaQueEsSiguienteNoSePuedeLeer_ElFormularioLoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Origen Ilegible");
        var url = $"/CitasExternas/Nueva?residenteId={residentId}";
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IExternalAppointmentRepository>(services, nameof(IExternalAppointmentRepository.FindAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var token = ExtractValue(await failing.GetStringAsync(url), "__RequestVerificationToken");

        // Sin tipo ni lugar el formulario vuelve, y al volver se lee la cita de la que esta sería la siguiente.
        var page = WebUtility.HtmlDecode(await (await failing.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Form.ResidenteId"] = residentId, ["Form.CitaOrigenId"] = Guid.NewGuid().ToString(),
        }))).Content.ReadAsStringAsync());

        Assert.Contains("No se ha podido cargar la cita de la que esta es la siguiente. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("Es la siguiente cita de la del", page);
    }

    [Fact]
    public async Task Exportar_TrasGuardarUnaPlantillaSinPoderLeerLaLista_LoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        const string url = "/Administracion/Exportar?plantillaGuardada=Plantilla%20inventada";
        const string notChecked = "No se ha podido comprobar la plantilla que acabas de guardar. Vuelve a intentarlo.";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(seed.ExternalSubject)).GetStringAsync(url));
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IExchangeDirectory>(services, nameof(IExchangeDirectory.ListTemplatesAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        Assert.DoesNotContain(notChecked, readable);
        Assert.Contains(notChecked, page);
        Assert.DoesNotContain("Plantilla «Plantilla inventada» guardada.", page);
    }

    [Fact]
    public async Task PerfilDeAdministracion_SiNoSePuedeComprobarSiEresPrincipal_LoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        Guid accountId = Guid.NewGuid(), scopeId = Guid.NewGuid();
        using (var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync())
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@scopeId, @accountId, @centerId, 'ADMINISTRACION', 'ACTIVE', SYSUTCDATETIME(), @accountId);
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @scopeId, @centerId, @unitId, SYSUTCDATETIME(), @accountId)
                """, new { accountId, scopeId, subject = $"otra-adm-{Guid.NewGuid():N}"[..28], centerId = seed.CenterId, unitId = seed.UnitId });
        }

        var url = $"/Administracion/PerfilUsuario?cuentaId={accountId}&ambitoId={scopeId}";
        const string notChecked = "No se ha podido comprobar si puedes marcar o quitar la Administración principal. Vuelve a intentarlo.";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(seed.ExternalSubject)).GetStringAsync(url));
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<IAdministrationScopeDirectory, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = provider.GetRequiredService<SqlAdministrationScope>();
            settings.Method = nameof(IAdministrationScopeDirectory.IsPrincipalAsync);
            return proxy;
        }))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));

        Assert.DoesNotContain(notChecked, readable);
        Assert.Contains(notChecked, page);
        Assert.DoesNotContain("asp-action=\"MarcarPrincipal\"", page);
        Assert.DoesNotContain("/Administracion/MarcarPrincipal", page);
    }

    // Nadie cambia su propia marca de principal (Orlando, 2026-12-03): ni sale el botón ni lo admite el servidor.
    [Fact]
    public async Task LaPrincipal_NoPuedeQuitarseSuPropiaMarca_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var accountId = await connection.ExecuteScalarAsync<Guid>("SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @id", new { id = seed.ProfileScopeId });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.administraciones_principales_cambios (id, centro_id, ambito_perfil_id, numero, principal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @centerId, @scopeId, 1, 1, @accountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { centerId = seed.CenterId, scopeId = seed.ProfileScopeId, accountId });
        var admin = await LoginAsync(seed.ExternalSubject);

        var page = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={accountId}&ambitoId={seed.ProfileScopeId}");
        var posted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/MarcarPrincipal", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["cuentaId"] = accountId.ToString(),
            ["ambitoId"] = seed.ProfileScopeId.ToString(),
            ["principal"] = "false",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Es Administración principal", WebUtility.HtmlDecode(page));
        Assert.DoesNotContain("Quitar la marca de principal", WebUtility.HtmlDecode(page));
        Assert.Contains("No puedes cambiar tu propia marca de principal", posted);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.administraciones_principales_cambios WHERE ambito_perfil_id = @id", new { id = seed.ProfileScopeId }));
    }

    /// <summary>La zona horaria del centro no se puede leer. Su puerto se registra con una fábrica: se envuelve a mano.</summary>
    internal static void BreakCenterZone(IServiceCollection services) =>
        BreakWrapped<ICenterTimeZoneDirectory, SqlCenterTimeZones>(services, nameof(ICenterTimeZoneDirectory.FindZoneCodeForScopeAsync));

    /// <summary>El tipo de servicio del centro no se puede leer.</summary>
    internal static void BreakCenterType(IServiceCollection services) =>
        BreakWrapped<ICenterServiceTypeDirectory, SqlCenterServiceTypes>(services, nameof(ICenterServiceTypeDirectory.FindForScopeAsync));

    private static void BreakWrapped<TPort, TImplementation>(IServiceCollection services, string method) where TPort : class where TImplementation : class, TPort =>
        services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<TPort, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = provider.GetRequiredService<TImplementation>();
            settings.Method = method;
            return proxy;
        });

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task SinLaZonaDelCentro_NoSeGuardanHorasEscritas_YElInformeDeDerivacionLoDice_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Zona Ilegible {area}");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctorSubject = await GrantMedicineAsync(seed);
        var doctor = await LoginAsync(doctorSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionNowAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        async Task<Dictionary<string, string>> Fields(string prefix, params (string Name, string Value)[] fields)
        {
            var result = new Dictionary<string, string> { [$"{prefix}.EventoId"] = eventId.ToString(), [$"{prefix}.Revision"] = (await RevisionNowAsync()).ToString() };
            foreach (var (name, value) in fields)
            {
                result[$"{prefix}.{name}"] = value;
            }
            return result;
        }
        async Task StartAsync(HttpClient client, string url, string page) => await PostAsync(client, url, page, new()
        {
            ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionNowAsync()).ToString(),
        });

        await StartAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage);
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"),
            await Fields("Form", ("Hallazgos", "Crepitantes.")));
        if (area == "Medicina")
        {
            await PostAsync(nurse, "/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"), await Fields("Form", ("Motivo", "Desaturación.")));
            await StartAsync(doctor, "/Medicina/EmpezarValoracion", await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"));
            await PostAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"),
                await Fields("Form", ("HallazgosExploracion", "Crepitantes bibasales.")));
        }
        var working = area == "Medicina" ? doctor : nurse;
        await PostAsync(working, $"/{area}/ActivarProtocolo", await working.GetStringAsync($"/{area}/ActivarProtocolo?eventoId={eventId}"), await Fields("Form"));

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterZone)).CreateClient();
        (await SesionTests.PostLoginAsync(failing, area == "Medicina" ? doctorSubject : nurseSubject)).EnsureSuccessStatusCode();
        var protocolUrl = $"/{area}/Protocolo?eventoId={eventId}";
        Task<int> EntriesAsync() => connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.protocolo_urgente_registros registro JOIN dbo.protocolos_urgentes protocolo ON protocolo.id = registro.protocolo_id WHERE protocolo.evento_id = @eventId", new { eventId });
        var now = DateTime.Now.AddMinutes(-5).ToString("yyyy-MM-ddTHH:mm");

        Assert.DoesNotContain(UnreadCenterData.ZoneNotice, WebUtility.HtmlDecode(await working.GetStringAsync(protocolUrl)));
        var protocol = await failing.GetStringAsync(protocolUrl);
        Assert.Contains(UnreadCenterData.ZoneNotice, WebUtility.HtmlDecode(protocol));
        // «Ahora» solo se precarga cuando se sabe la hora del centro.
        const string prefilledContact = "name=\"Form\\.ContactadoEn\"[^>]*value=\"\\d";
        Assert.Matches(prefilledContact, await working.GetStringAsync(protocolUrl));
        Assert.DoesNotMatch(prefilledContact, protocol);
        var contact = await PostAsync(failing, $"/{area}/Protocolo", protocol,
            await Fields("Form", ("Tipo", "Contacto"), ("Servicio", "SEM"), ("ContactadoEn", now), ("Texto", "Aviso ya escrito")));
        Assert.Contains(UnreadCenterData.TimeNotSaved, contact);
        Assert.Contains("Aviso ya escrito", contact);
        Assert.Equal(0, await EntriesAsync());
        // Lo que no lleva hora se sigue anotando.
        await PostAsync(failing, $"/{area}/Protocolo", protocol, await Fields("Form", ("Tipo", "Evolucion"), ("Texto", "Sigue igual.")));
        Assert.Equal(1, await EntriesAsync());

        // El informe se firma igual y lo dice.
        var referral = await failing.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
        var preview = await PostAsync(failing, $"/{area}/Derivar", referral, await Fields("Form",
            ("OperacionId", ExtractValue(referral, "Form.OperacionId")), ("Motivo", "Desaturación que no remonta."), ("Accion", "VistaPrevia")));
        Assert.Contains(ReferralDisplay.ZoneUnreadLine, preview);
        var signed = await PostAsync(failing, $"/{area}/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"), ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"),
            ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"), ["Form.InformacionAdicional"] = "", ["Form.Comunicaciones"] = "",
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });
        Assert.Contains("Informe de derivación firmado.", signed);
        Assert.Contains("No se ha podido comprobar la hora del centro", await connection.ExecuteScalarAsync<string>(
            "SELECT contenido_json FROM dbo.informes_derivacion WHERE evento_id = @eventId", new { eventId }));

        const string prefilledCall = "name=\"Call\\.LlamadoEn\"[^>]*value=\"\\d";
        Assert.Matches(prefilledCall, await working.GetStringAsync(protocolUrl));
        var signedProtocol = await failing.GetStringAsync(protocolUrl);
        Assert.DoesNotMatch(prefilledCall, signedProtocol);
        var call = await PostAsync(failing, $"/{area}/IntentoLlamada", signedProtocol,
            await Fields("Call", ("Contacto", "Familiar de prueba"), ("LlamadoEn", now), ("Resultado", "Contactado"), ("Nota", "Nota ya escrita")));
        Assert.Contains(UnreadCenterData.TimeNotSaved, call);
        Assert.Contains("Nota ya escrita", call);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.intentos_llamada_familia llamada JOIN dbo.informes_derivacion informe ON informe.id = llamada.informe_id WHERE informe.evento_id = @eventId", new { eventId }));
    }

    [Fact]
    public async Task SinLaZonaDelCentro_ElComunicadoSeProgramaConLaHoraDelCentro_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Comunicado Canarias");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.zonas_centro (id, centro_id, numero, zona_codigo, motivo_codigo, franjas_afectadas, citas_afectadas, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), @CenterId, ISNULL(MAX(numero), 0) + 1, 'Atlantic/Canary', CASE WHEN MAX(numero) IS NULL THEN 'ALTA' ELSE 'CAMBIO_DE_UBICACION' END, 0, 0,
                   (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @ExternalSubject), 'PLATAFORMA', SYSUTCDATETIME()
              FROM dbo.zonas_centro WHERE centro_id = @CenterId
            """, new { seed.CenterId, seed.ExternalSubject });
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionNowAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionNowAsync()).ToString() });
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.Hallazgos"] = "Febrícula.",
        });

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(BreakCenterZone)).CreateClient();
        (await SesionTests.PostLoginAsync(failing, nurseSubject)).EnsureSuccessStatusCode();
        var closePage = await failing.GetStringAsync($"/Enfermeria/Cerrar?eventoId={eventId}");
        Assert.Contains(UnreadCenterData.ZoneNotice, WebUtility.HtmlDecode(closePage));
        var closed = await PostAsync(failing, "/Enfermeria/Cerrar", closePage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Ordinaria", ["Form.TextoComunicacion"] = "Ha tenido algo de fiebre; la vigilamos.",
        });

        Assert.Contains("Evento cerrado.", closed);
        var scheduled = await connection.ExecuteScalarAsync<DateTime>("SELECT publicacion_programada_en FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId });
        var chosen = await connection.ExecuteScalarAsync<TimeSpan?>("SELECT hora_publicacion FROM dbo.comunicados_horario_centro WHERE centro_id = @CenterId", new { seed.CenterId })
            ?? ResidApp.Domain.Enfermeria.FamilyCommunicationSchedule.PublicationTime.ToTimeSpan();
        Assert.Equal(chosen, TimeZoneInfo.ConvertTimeFromUtc(scheduled, TimeZoneInfo.FindSystemTimeZoneById("Atlantic/Canary")).TimeOfDay);
    }

    [Fact]
    public async Task BorradorDeBasal_SiNoSePuedeLeer_NoDiceQueNoHayNiOfreceCrearlo_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Borrador Ilegible");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.LoadOwnedDraftAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, nurseSubject)).EnsureSuccessStatusCode();
        const string unread = "No se ha podido cargar el borrador del basal. Vuelve a intentarlo.";
        const string none = "No hay ningún borrador activo para este residente.";
        var draftUrl = $"/EnfermeriaBasal/Draft?residenteId={residentId}";

        var read = WebUtility.HtmlDecode(await nurse.GetStringAsync(draftUrl));
        Assert.Contains(none, read);
        Assert.DoesNotContain(unread, read);

        foreach (var url in new[]
        {
            draftUrl, $"/EnfermeriaBasal/Area?residenteId={residentId}&areaCode=Movilidad", $"/EnfermeriaBasal/Barthel?residenteId={residentId}",
            $"/EnfermeriaBasal/Confirmar?residenteId={residentId}",
        })
        {
            var page = WebUtility.HtmlDecode(await failing.GetStringAsync(url));
            Assert.Single(Regex.Matches(page, Regex.Escape(unread)));
            Assert.DoesNotContain(none, page);
            Assert.DoesNotContain("Crear borrador", page);
            Assert.DoesNotContain("No tienes un borrador activo", page);
        }
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task SeguimientoEHistorial_LoQueNoSeLeeNoSaleComoSiNoHubiera_ConLaAppEntera(string area)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Seguimiento Ilegible {area}");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctorSubject = await GrantMedicineAsync(seed);
        var doctor = await LoginAsync(doctorSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionNowAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionNowAsync()).ToString() });
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.Hallazgos"] = "Febrícula.",
        });
        if (area == "Medicina")
        {
            await PostAsync(nurse, "/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"), new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.Motivo"] = "Persiste.",
            });
            await PostAsync(doctor, "/Medicina/EmpezarValoracion", await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"), new()
            {
                ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionNowAsync()).ToString(),
            });
            await PostAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"), new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.HallazgosExploracion"] = "Sin foco.",
            });
        }
        var working = area == "Medicina" ? doctor : nurse;
        var start = new Dictionary<string, string>
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionNowAsync()).ToString(), ["Form.Criterio"] = "Control mañana.",
        };
        if (area == "Medicina")
        {
            start["Form.Objetivo"] = "Vigilar la febrícula.";
        }
        await PostAsync(working, $"/{area}/IniciarSeguimiento", await working.GetStringAsync($"/{area}/IniciarSeguimiento?eventoId={eventId}"), start);

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            FailMethod<ITransferTeamDirectory>(services, nameof(ITransferTeamDirectory.ListAsync));
            FailMethod<IChangeInboxDirectory>(services, nameof(IChangeInboxDirectory.CountPreviousUnitClosedEventsAsync));
        })).CreateClient();
        (await SesionTests.PostLoginAsync(failing, area == "Medicina" ? doctorSubject : nurseSubject)).EnsureSuccessStatusCode();

        const string noTeams = "La unidad del residente no tiene equipos activos.";
        const string teamsUnread = "No se han podido cargar los equipos de la unidad, así que ahora no se puede transferir. Vuelve a intentarlo.";
        var followUpUrl = $"/{area}/Seguimiento?eventoId={eventId}";
        var read = WebUtility.HtmlDecode(await working.GetStringAsync(followUpUrl));
        Assert.Contains(noTeams, read);
        Assert.Contains(">Transferir</button>", read);
        var followUp = WebUtility.HtmlDecode(await failing.GetStringAsync(followUpUrl));
        Assert.Contains(teamsUnread, followUp);
        Assert.DoesNotContain(noTeams, followUp);
        Assert.DoesNotContain(">Transferir</button>", followUp);

        const string unitUnread = "No se ha podido comprobar si hay episodios cerrados de una unidad anterior. Vuelve a intentarlo.";
        foreach (var screen in new[] { "Historial", "LineaTemporal" })
        {
            var url = $"/{area}/{screen}?residenteId={residentId}";
            Assert.DoesNotContain(unitUnread, WebUtility.HtmlDecode(await working.GetStringAsync(url)));
            Assert.Contains(unitUnread, WebUtility.HtmlDecode(await failing.GetStringAsync(url)));
        }
    }

    [Fact]
    public async Task Direccion_SiNoSePuedenLeerLosPermisos_LoDice_EnLugarDeQuitarLasTarjetasYElBoton_ConLaAppEntera()
    {
        var (subject, accountId) = await SesionTests.SeedAccountAsync("DIRECCION_CLINICA");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), perfil.id, perfil.centro_id, permiso.codigo, SYSUTCDATETIME(), perfil.cuenta_id
              FROM dbo.ambitos_perfil perfil CROSS JOIN (VALUES ('QUALITY_REVIEW'), ('PROCESS_DEADLINES_MANAGE')) AS permiso(codigo)
             WHERE perfil.cuenta_id = @accountId
            """, new { accountId });
        // El panel se lee (primera consulta del ámbito) y los permisos no (segunda): es lo que antes quitaba las tarjetas sin avisar.
        var failingApp = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethodFromCall<ISupervisionDirectory>(services, nameof(ISupervisionDirectory.FindScopeAsync), 2)));
        var working = await SesionTests.LoginAsync(_factory, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await working.GetAsync("/ProfileScope/Select")).StatusCode);
        var failing = await SesionTests.LoginAsync(failingApp, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await failing.GetAsync("/ProfileScope/Select")).StatusCode);

        const string unread = "No se han podido comprobar tus permisos, así que algunas opciones pueden no aparecer o no abrirse. Vuelve a intentarlo.";
        var start = WebUtility.HtmlDecode(await working.GetStringAsync("/Direccion"));
        Assert.DoesNotContain(unread, start);
        Assert.Contains("href=\"/Direccion/Indicadores\"", start);
        var startUnread = WebUtility.HtmlDecode(await failing.GetStringAsync("/Direccion"));
        Assert.Contains(unread, startUnread);
        Assert.Contains("href=\"/Direccion/Indicadores\"", startUnread);
        Assert.Contains("href=\"/Direccion/Calidad\"", startUnread);

        const string noDeadlines = "así que ahora no se ofrece «Cambiar los plazos del centro». Vuelve a intentarlo.";
        var quality = WebUtility.HtmlDecode(await working.GetStringAsync("/Direccion/Calidad"));
        Assert.Contains(">Cambiar los plazos del centro</a>", quality);
        Assert.DoesNotContain(noDeadlines, quality);
        var qualityUnread = WebUtility.HtmlDecode(await failing.GetStringAsync("/Direccion/Calidad"));
        Assert.Contains(noDeadlines, qualityUnread);
        Assert.DoesNotContain(">Cambiar los plazos del centro</a>", qualityUnread);

        // Con un periodo imposible la pantalla también explica el periodo, sin quitar el botón en silencio.
        var impossible = "/Direccion/Calidad?aplicado=true&desde=2026-10-05&hasta=2026-10-01";
        var allFailing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<ISupervisionDirectory>(services, nameof(ISupervisionDirectory.FindScopeAsync))));
        var failingAlways = await SesionTests.LoginAsync(allFailing, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await failingAlways.GetAsync("/ProfileScope/Select")).StatusCode);
        var period = WebUtility.HtmlDecode(await working.GetStringAsync(impossible));
        Assert.Contains("no puede ser posterior", period);
        Assert.Contains(">Cambiar los plazos del centro</a>", period);
        var periodUnread = WebUtility.HtmlDecode(await failingAlways.GetStringAsync(impossible));
        Assert.Contains("no puede ser posterior", periodUnread);
        Assert.Contains(noDeadlines, periodUnread);
    }

    [Fact]
    public async Task ConsultaDeDireccion_SiNoSePuedeLeerLaDeclaracionNiLosResidentes_LoDice_YNoPideNiRegistraOtraDeclaracion_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Consulta Sin Leer Funcional");
        var directionSubject = await GrantDirectionAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> DeclarationsAsync() => connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.declaraciones_acceso_clinico d JOIN dbo.cuentas c ON c.id = d.cuenta_id WHERE c.sujeto_externo = @directionSubject
            """, new { directionSubject });

        // Las declaraciones que ya existen no se pueden leer; la lista de residentes sí.
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IBaselineRepository>(services, nameof(IBaselineRepository.FindActiveAccessDeclarationAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, directionSubject)).EnsureSuccessStatusCode();
        var page = WebUtility.HtmlDecode(await failing.GetStringAsync("/Baseline/Direction"));
        async Task<string> QueryAsync(string? purpose, string? justification)
        {
            var fields = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["OperacionId"] = Guid.NewGuid().ToString(),
                ["ResidenteId"] = residentId,
                ["TipoRecurso"] = "BASELINE_HISTORY",
            };
            if (purpose is not null) fields["Proposito"] = purpose;
            if (justification is not null) fields["Justificacion"] = justification;
            return WebUtility.HtmlDecode(await (await failing.PostAsync("/Baseline/Direction", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        // La primera consulta declara finalidad y justificación (aún no hay declaración que leer) y se hace; no se puede leer la que acaba de crear.
        var first = await QueryAsync("CONTINUIDAD_ASISTENCIAL", "Revisión de un seguimiento vencido (prueba funcional).");
        Assert.Contains("Historial de basal auditado", first);
        Assert.Contains("No se ha podido cargar la finalidad declarada de esta consulta. Vuelve a intentarlo.", first);
        Assert.DoesNotContain("Finalidad declarada:", first);
        Assert.Equal(1, await DeclarationsAsync());

        // Con la declaración ilegible no se pide otra finalidad ni se registra otra declaración.
        var again = WebUtility.HtmlDecode(await failing.GetStringAsync($"/Baseline/Direction?residenteId={residentId}"));
        Assert.Contains("No se ha podido comprobar la declaración de acceso de este residente. Vuelve a intentarlo.", again);
        Assert.DoesNotContain("name=\"Proposito\"", again);
        Assert.DoesNotContain(">Consultar</button>", again);
        var second = await QueryAsync("INCIDENCIA_RECLAMACION", "Reclamación familiar registrada (prueba funcional).");
        Assert.Contains("así que no se ha hecho la consulta.", second);
        Assert.DoesNotContain("Historial de basal auditado", second);
        Assert.Equal(1, await DeclarationsAsync());

        // La lista de residentes ilegible no se da por vacía.
        var listFailing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IEnfermeriaResidentDirectory>(services, nameof(IEnfermeriaResidentDirectory.ListAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(listFailing, directionSubject)).EnsureSuccessStatusCode();
        var withList = WebUtility.HtmlDecode(await (await LoginAsync(directionSubject)).GetStringAsync("/Baseline/Direction"));
        Assert.Contains("<option value=\"\">Elige un residente</option>", withList);
        var withoutList = WebUtility.HtmlDecode(await listFailing.GetStringAsync("/Baseline/Direction"));
        Assert.Contains("No se ha podido cargar la lista de residentes. Vuelve a intentarlo.", withoutList);
        Assert.DoesNotContain("No hay residentes en tu ámbito.", withoutList);
        Assert.DoesNotContain("<option value=\"\">Elige un residente</option>", withoutList);
    }

    [Fact]
    public async Task Auditoria_SiNoSePuedenLeerLasCuentas_LoDice_YConservaLaCuentaElegida_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var accountId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @Subject", new { Subject = seed.ExternalSubject });
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfessionalAccountDirectory>(services, nameof(IProfessionalAccountDirectory.ListAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();

        var url = $"/Administracion/Auditoria?cuenta={accountId}";
        var read = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        Assert.Contains($"<option value=\"{accountId}\" selected", read);
        Assert.DoesNotContain("No se ha podido cargar la lista de cuentas", read);

        var unread = WebUtility.HtmlDecode(await failing.GetStringAsync(url));
        Assert.Contains("No se ha podido cargar la lista de cuentas, así que no se puede elegir la cuenta afectada. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("<select id=\"cuenta\"", unread);
        // «Buscar» sigue mandando la cuenta que estaba elegida, en lugar de quitar el filtro.
        Assert.Contains($"<input type=\"hidden\" name=\"cuenta\" value=\"{accountId}\"", unread);
        var withoutFilter = WebUtility.HtmlDecode(await failing.GetStringAsync("/Administracion/Auditoria"));
        Assert.Contains("No se ha podido cargar la lista de cuentas", withoutFilter);
        Assert.DoesNotContain("name=\"cuenta\" value=", withoutFilter);
    }

    /// <summary>Como FailMethod, pero la consulta solo falla desde la llamada número fromCall de cada petición (las anteriores van bien).</summary>
    internal static void FailMethodFromCall<T>(IServiceCollection services, string method, int fromCall) where T : class
    {
        var implementation = services.Last(d => d.ServiceType == typeof(T)).ImplementationType!;
        services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<T, FailingFromCall>();
            var settings = (FailingFromCall)(object)proxy;
            settings.Target = ActivatorUtilities.CreateInstance(provider, implementation);
            settings.Method = method;
            settings.FromCall = fromCall;
            return proxy;
        });
    }

    /// <summary>Es público porque DispatchProxy hereda de él.</summary>
    public class FailingFromCall : DispatchProxy
    {
        private int _calls;

        public object Target { get; set; } = null!;

        public string Method { get; set; } = "";

        public int FromCall { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name == Method && ++_calls >= FromCall
            ? throw new InvalidOperationException("Fallo de prueba.")
            : targetMethod.Invoke(Target, args);
    }

    /// <summary>Sustituye un puerto por el de verdad con una sola consulta que falla (siempre, o solo cuando when dice que sí por sus argumentos).</summary>
    internal static void FailMethod<T>(IServiceCollection services, string method, Func<object?[]?, bool>? when = null) where T : class
    {
        var implementation = services.Last(d => d.ServiceType == typeof(T)).ImplementationType!;
        services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<T, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = ActivatorUtilities.CreateInstance(provider, implementation);
            settings.Method = method;
            settings.When = when;
            return proxy;
        });
    }

    /// <summary>Lo que responde el repositorio de verdad si trasladan al residente entre la autorización y la escritura.</summary>
    private sealed class TransferredMeanwhileIndications : IMedicalIndicationRepository
    {
        public Task<int> AcknowledgeAsync(AcknowledgeMedicalIndicationInput input, CancellationToken ct = default) =>
            throw new DomainValidationException("RESIDENT_CHANGED_WHILE_REGISTERING");

        public Task<int> ResolveAsync(ResolveMedicalIndicationInput input, CancellationToken ct = default) =>
            throw new DomainValidationException("RESIDENT_CHANGED_WHILE_REGISTERING");
    }

    /// <summary>Es público porque DispatchProxy hereda de él.</summary>
    public class FailingMethod : DispatchProxy
    {
        public object Target { get; set; } = null!;

        public string Method { get; set; } = "";

        public Func<object?[]?, bool>? When { get; set; }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name == Method && (When?.Invoke(args) ?? true)
            ? throw new InvalidOperationException("Fallo de prueba.")
            : targetMethod.Invoke(Target, args);
    }

    [Fact]
    public async Task BaselineSign_SinPantallaPropia_RedirigeAResidentes()
    {
        var seed = await SeedAsync();
        var client = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        await SesionTests.PostLoginAsync(client, seed.ExternalSubject);
        var tokenPage = await client.GetStringAsync("/Acceso/Solicitar");

        var get = await client.GetAsync("/Baseline/Sign");
        // Sin los campos que rellena la confirmación: antes acababa en un 500 al construir los identificadores.
        var post = await client.PostAsync("/Baseline/Sign", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(tokenPage, "__RequestVerificationToken"),
            ["OperacionId"] = Guid.NewGuid().ToString(),
            ["RevisionBorradorEsperada"] = "1",
        }));

        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
        Assert.Equal("/Enfermeria/Residentes", get.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Redirect, post.StatusCode);
        Assert.Equal("/Enfermeria/Residentes", post.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task Administracion_ConfirmaLaDireccionDelFamiliar_LaQuitaYLaPierdeAlCambiarla_ConLaAppEntera()
    {
        // Script 0084: con el usuario limitado de la aplicación y la seguridad por filas, la casilla se guarda, se enseña, se quita y se pierde al cambiar la dirección.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Dirección Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var addPage = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/AnadirFamiliar?residenteId={residentId}"));
        Assert.Contains("Correo para avisos de ResidApp (opcional)", addPage);
        Assert.Contains("Dirección confirmada con la familia: se la he leído a la persona a quien pertenece y me ha dicho que es correcta", addPage);
        Assert.DoesNotContain("name=\"Form.ConfirmarCorreo\" checked", addPage);
        Assert.Contains(ResidApp.Infrastructure.Correo.CorreoOptions.RemitenteDefecto, addPage);
        var added = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/AnadirFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(addPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(addPage, "Form.OperacionId"),
            ["Form.NombreVisible"] = "Familiar Dirección",
            ["Form.Relacion"] = "Hija",
            ["Form.Telefono"] = "600000000",
            ["Form.Correo"] = "familiar.direccion@example.test",
        }))).Content.ReadAsStringAsync());
        var linkId = await connection.ExecuteScalarAsync<Guid>(
            """
            SELECT l.id FROM dbo.residentes_familiares l JOIN dbo.familiares f ON f.id = l.familiar_id
             WHERE l.residente_id = @residentId AND f.nombre_visible = 'Familiar Dirección'
            """, new { residentId });
        var fichaSinConfirmar = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"));

        async Task<string> EditAsync(string email, bool confirm)
        {
            var page = await admin.GetStringAsync($"/Administracion/EditarFamiliar?residenteId={residentId}&vinculoId={linkId}");
            var form = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId,
                ["Form.VinculoId"] = linkId.ToString(),
                ["Form.Version"] = ExtractValue(page, "Form.Version"),
                ["Form.NombreVisible"] = "Familiar Dirección",
                ["Form.Relacion"] = "Hija",
                ["Form.Telefono"] = "600000000",
                ["Form.Correo"] = email,
            };
            if (confirm)
            {
                form["Form.ConfirmarCorreo"] = "true";
            }

            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/EditarFamiliar", new FormUrlEncodedContent(form))).Content.ReadAsStringAsync());
        }

        var confirmed = await EditAsync("familiar.direccion@example.test", confirm: true);
        var fichaConfirmada = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"));
        var editPage = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/EditarFamiliar?residenteId={residentId}&vinculoId={linkId}"));
        var removed = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/QuitarConfirmacionCorreo", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(editPage.Replace("&#x2B;", "+"), "__RequestVerificationToken"),
            ["residenteId"] = residentId,
            ["vinculoId"] = linkId.ToString(),
            ["version"] = ExtractValue(editPage, "Form.Version"),
        }))).Content.ReadAsStringAsync());
        var withoutAddress = await EditAsync("", confirm: true);

        Assert.Contains("Familiar añadido.", added);
        Assert.Contains("Correo sin confirmar: ResidApp no enviará avisos a esta dirección.", fichaSinConfirmar);
        Assert.Contains("Datos del familiar guardados.", confirmed);
        Assert.Contains("Dirección confirmada el ", fichaConfirmada);
        Assert.DoesNotContain("Correo sin confirmar", fichaConfirmada);
        Assert.Contains("Quitar la confirmación de la dirección", editPage);
        Assert.Contains("Confirmación de la dirección quitada", removed);
        Assert.Contains("Correo sin confirmar: ResidApp no enviará avisos a esta dirección.", removed);
        Assert.Contains("Escribe el correo para poder confirmarlo.", withoutAddress);
        Assert.Equal(
            ["FAMILY_EMAIL_CONFIRM", "FAMILY_EMAIL_UNCONFIRM"],
            (await connection.QueryAsync<string>(
                "SELECT accion_codigo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @residentId AND accion_codigo LIKE 'FAMILY_EMAIL_%' ORDER BY accion_codigo",
                new { residentId })).ToArray());
    }

    [Fact]
    public async Task Administracion_CorrigeIdentidadYGestionaFamiliares_ConLaAppEntera()
    {
        // Identidad corregida, familiar añadido, su autorización abierta y activada y su designación como contacto urgente, por la
        // app real: con el usuario limitado pasan por la seguridad por filas de las cuatro tablas de familias y correcciones.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Familias Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var identityPage = await admin.GetStringAsync($"/Administracion/CorregirIdentidad?residenteId={residentId}");
        var corrected = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/CorregirIdentidad", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(identityPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.CorreccionesEsperadas"] = "0",
            ["Form.NombreVisible"] = "Residente Familias Corregido",
            ["Form.FechaNacimiento"] = "1938-02-21",
            ["Form.SexoDocumentado"] = "Hombre",
            ["Form.Motivo"] = "Error de transcripción (prueba funcional).",
        }))).Content.ReadAsStringAsync());

        var addPage = await admin.GetStringAsync($"/Administracion/AnadirFamiliar?residenteId={residentId}");
        var added = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/AnadirFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(addPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(addPage, "Form.OperacionId"),
            ["Form.NombreVisible"] = "Familiar Funcional",
            ["Form.Relacion"] = "Hija",
            ["Form.Telefono"] = "600000000",
        }))).Content.ReadAsStringAsync());
        var linkId = await connection.ExecuteScalarAsync<Guid>(
            """
            SELECT l.id FROM dbo.residentes_familiares l JOIN dbo.familiares f ON f.id = l.familiar_id
             WHERE l.residente_id = @residentId AND f.nombre_visible = 'Familiar Funcional'
            """, new { residentId });

        var changes = 0;
        foreach (var change in new[] { "Abrir", "Activar" })
        {
            var authorizationPage = await admin.GetStringAsync($"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}");
            await admin.PostAsync("/Administracion/AutorizacionFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(authorizationPage, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId,
                ["Form.VinculoId"] = linkId.ToString(),
                ["Form.CambiosEsperados"] = changes.ToString(),
                ["Form.Cambio"] = change,
            }));
            changes++;
        }

        var contactPage = await admin.GetStringAsync($"/Administracion/ContactoUrgente?residenteId={residentId}");
        var designated = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/ContactoUrgente", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(contactPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.DesignacionesEsperadas"] = "1",
            ["Form.VinculosIds"] = linkId.ToString(),
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Identidad corregida.", corrected);
        Assert.Contains("Familiar añadido.", added);
        Assert.Contains("Contactos urgentes guardados.", designated);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.residentes_identidad_correcciones WHERE residente_id = @residentId", new { residentId }));
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.familiares_autorizaciones_cambios WHERE vinculo_id = @linkId", new { linkId }));
        // El alta ya dejó un contacto prioritario; elegir otro lo quita y añade el nuevo: 1 + 2 designaciones.
        Assert.Equal(3, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.residentes_contacto_urgente WHERE residente_id = @residentId", new { residentId }));

        // Desvincular (script 0045): el único contacto urgente sí se puede desvincular (CJ, 2026-10-10), con aviso: el residente se queda sin contacto
        // urgente y el motivo del desvínculo consta también como motivo de ello; el familiar del alta, que ya no lo es, también.
        async Task<(string Screen, string Result)> UnlinkAsync(string name, string reason)
        {
            var id = await connection.ExecuteScalarAsync<Guid>("""
                SELECT l.id FROM dbo.residentes_familiares l JOIN dbo.familiares f ON f.id = l.familiar_id
                 WHERE l.residente_id = @residentId AND f.nombre_visible = @name
                """, new { residentId, name });
            var page = await admin.GetStringAsync($"/Administracion/DesvincularFamiliar?residenteId={residentId}&vinculoId={id}");
            return (WebUtility.HtmlDecode(page), WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/DesvincularFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId,
                ["Form.VinculoId"] = id.ToString(),
                ["Form.Motivo"] = reason,
            }))).Content.ReadAsStringAsync()));
        }

        var onlyContact = await UnlinkAsync("Familiar Funcional", "Se ha ido a vivir fuera.");
        var unlinkedPage = (await UnlinkAsync("Familiar Prueba", "Ya no tiene relación con el residente.")).Result;

        Assert.Contains("Es el único contacto urgente del residente", onlyContact.Screen);
        Assert.Contains("Familiar desvinculado.", onlyContact.Result);
        Assert.Matches(@"Sin contacto urgente:\s*(<span[^>]*>)?Único contacto urgente desvinculado: Se ha ido a vivir fuera\.", onlyContact.Result);
        Assert.Contains("Familiar desvinculado.", unlinkedPage);
        Assert.Contains("Familiares desvinculados", unlinkedPage);
        Assert.Contains("Ya no tiene relación con el residente.", unlinkedPage);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.residentes_familiares WHERE residente_id = @residentId AND desvinculado_en IS NOT NULL", new { residentId }));
    }

    [Fact]
    public async Task Administracion_TrasladaUnResidenteDeUnidad_ConLaAppEntera()
    {
        // El traslado por la app real con el usuario limitado: cierra y abre la ubicación, guarda el traslado (con seguridad por filas) y
        // audita. Un reenvío del mismo formulario no lo repite; sin permiso de unidad de destino, no se traslada.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Traslado Funcional");
        var destinationId = await GrantUnitAsync(seed, "Planta traslado funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var page = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
        var form = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.UnidadOrigenId"] = ExtractValue(page, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.UnidadDestinoId"] = destinationId.ToString(),
        };
        var moved = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/Trasladar", new FormUrlEncodedContent(form))).Content.ReadAsStringAsync());
        var resent = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/Trasladar", new FormUrlEncodedContent(form))).Content.ReadAsStringAsync());

        Assert.Contains("Residente trasladado.", moved);
        Assert.Contains("Residente trasladado.", resent);
        Assert.Equal(destinationId, await connection.ExecuteScalarAsync<Guid>(
            "SELECT unidad_id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @residentId AND vigente_hasta IS NULL", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.traslados_residente WHERE residente_id = @residentId", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @residentId AND accion_codigo = 'RESIDENT_TRANSFER'", new { residentId }));
    }

    [Theory]
    [InlineData("Administracion")]
    [InlineData("Enfermeria")]
    public async Task Traslado_AOtraUnidad_RecuerdaLasAsignacionesDeAuxiliar_YDentroDeLaUnidadNo_ConLaAppEntera(string area)
    {
        // El traslado no cambia las asignaciones de Auxiliar: en la unidad nueva nadie lo ve en «Mis residentes» hasta que se lo asignan (Orlando, 2026-12-21).
        const string notice = "Los auxiliares de la unidad de destino solo lo verán en «Mis residentes» si lo tienen asignado: lo asigna Administración.";
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Aviso De Asignaciones");
        var destinationId = await GrantUnitAsync(seed, "Planta aviso de asignaciones");
        var roomId = Guid.NewGuid();
        var nurseSubject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @account UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject);
            DECLARE @scope UNIQUEIDENTIFIER = (SELECT id FROM dbo.ambitos_perfil WHERE cuenta_id = @account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, @destinationId, SYSUTCDATETIME(), @account);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @centerId, 'RESIDENT_TRANSFER', SYSUTCDATETIME(), @account);
            INSERT INTO dbo.habitaciones (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            VALUES (@roomId, @centerId, @unitId, N'Habitación del aviso', 'ACTIVE', SYSUTCDATETIME(), @account);
            """, new { nurseSubject, centerId = seed.CenterId, unitId = seed.UnitId, destinationId, roomId });
        var client = area == "Enfermeria" ? await LoginAsync(nurseSubject) : admin;
        async Task<string> TransferAsync(Guid unit, string location)
        {
            var page = await client.GetStringAsync($"/{area}/Trasladar?residenteId={residentId}");
            return await PostFormPageAsync(client, $"/{area}/Trasladar", page, new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(page, "Form.UnidadOrigenId"),
                ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"), ["Form.UnidadDestinoId"] = unit.ToString(), ["Form.Ubicacion"] = location,
            });
        }

        var sameUnit = await TransferAsync(seed.UnitId, $"r:{roomId}");
        var otherUnit = await TransferAsync(destinationId, "");

        Assert.Contains("Residente trasladado.", sameUnit);
        Assert.DoesNotContain("si lo tienen asignado", sameUnit);
        Assert.Contains("Residente trasladado.", otherUnit);
        Assert.Contains(notice, otherUnit);
    }

    [Fact]
    public async Task AltaYFirmaDelBasal_NoEnsenanTextosInternos_ConLaAppEntera()
    {
        // «Vertical Residente/Basal.» y los identificadores no le dicen nada a quien trabaja. El del residente sigue en la página, oculto, para las demás pruebas.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Sin Textos Internos");
        var createPage = WebUtility.HtmlDecode(await admin.GetStringAsync("/Residents/Create"));
        var confirmation = WebUtility.HtmlDecode(await PostFormPageAsync(admin, "/Residents/Create", await admin.GetStringAsync("/Residents/Create"), new()
        {
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"), ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(), ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(), ["NombreVisible"] = "Residente Con Codigo Oculto", ["FechaNacimiento"] = "1938-02-20", ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }));
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        await PostFormPageAsync(nurse, "/EnfermeriaBasal/CrearBorrador", await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}"), new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        });
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();
        var nurseAccount = AccountId.From(await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject }));
        var owner = new OwnedActiveDraftInput(nurseAccount, SystemProfile.Enfermeria, CenterId.From(seed.CenterId), ResidentId.From(Guid.Parse(residentId)));
        var repository = new SqlBaselineRepository(connections);
        foreach (var (baselineArea, answer) in ResidApp.IntegrationTests.TestSupport.BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, baselineArea, answer, null));
        }
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 3, 2), ResidApp.IntegrationTests.TestSupport.BaselineTestData.FullBarthelItems()));
        var confirm = await nurse.GetStringAsync($"/EnfermeriaBasal/Confirmar?residenteId={residentId}");
        var signed = await PostFormPageAsync(nurse, "/Baseline/Sign", confirm,
            new[] { "AmbitoPerfilId", "CentroId", "ResidenteId", "BorradorId", "RevisionBorradorEsperada", "OperacionId" }.ToDictionary(name => name, name => ExtractValue(confirm, name)));

        Assert.Contains("La unidad se elige entre las de tu ámbito activo", createPage);
        Assert.DoesNotContain("Vertical", createPage);
        Assert.Contains("Residente dado de alta", confirmation);
        Assert.Matches("<p hidden>Id del residente: <code>[0-9a-f-]{36}</code></p>", confirmation);
        Assert.Contains("Basal firmado", signed);
        Assert.Contains("Versión número:", signed);
        Assert.DoesNotContain("Id de versión", signed);
    }

    [Fact]
    public async Task UnidadDeDestino_PideLosEpisodiosCerradosDeLaAnterior_ConMotivo_ConLaAppEntera()
    {
        // CJ, tercera 5.2 C (script 0077): tras un traslado, la unidad de destino no ve los episodios cerrados de la anterior; los abre (historial, línea temporal y
        // detalle, solo lectura) con una petición con motivo que vale 1 hora y se audita. Enfermería y Medicina, con la app entera y el usuario limitado.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Historial Traslado Funcional");
        var destinationId = await GrantUnitAsync(seed, "Planta destino historial");
        var nurseOrigin = await LoginAsync(await GrantNursingAsync(seed));
        var doctorOrigin = await LoginAsync(await GrantMedicineAsync(seed));
        var destinationSeed = (seed.ExternalSubject, seed.ProfileScopeId, seed.CenterId, destinationId);
        var nurse = await LoginAsync(await GrantNursingAsync(destinationSeed));
        var doctor = await LoginAsync(await GrantMedicineAsync(destinationSeed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        // Un episodio escalado a Medicina y cerrado por Medicina en la unidad de origen.
        var registerPage = await nurseOrigin.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurseOrigin, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Fiebre desde la tarde (historial funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurseOrigin, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        await PostAsync(nurseOrigin, "/Enfermeria/Valoracion", await nurseOrigin.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Febrícula.",
        });
        await PostAsync(nurseOrigin, "/Enfermeria/Escalar", await nurseOrigin.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Fiebre persistente.",
        });
        await PostAsync(doctorOrigin, "/Medicina/EmpezarValoracion", await doctorOrigin.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"), new()
        {
            ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString(),
        });
        await PostAsync(doctorOrigin, "/Medicina/Valoracion", await doctorOrigin.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Febrícula sin foco.",
        });
        Assert.Contains("Evento cerrado.", await PostAsync(doctorOrigin, "/Medicina/Cerrar", await doctorOrigin.GetStringAsync($"/Medicina/Cerrar?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "NoComunicar",
        }));

        // El traslado a la unidad de destino.
        var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
        Assert.Contains("Residente trasladado.", await PostAsync(admin, "/Administracion/Trasladar", transferPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destinationId.ToString(),
        }));

        foreach (var (client, profile, detail, home) in new[]
                 {
                     (nurse, "Enfermeria", $"/Enfermeria/DetalleCambio?eventoId={eventId}", "Enfermería"),
                     (doctor, "Medicina", $"/Medicina/Escalado?eventoId={eventId}", "Medicina"),
                 })
        {
            // Sin petición: ni el episodio en el historial, ni en el detalle; solo se ofrece pedirlo.
            var history = WebUtility.HtmlDecode(await client.GetStringAsync($"/{profile}/Historial?residenteId={residentId}"));
            Assert.Contains("Episodios cerrados de la unidad anterior", history);
            Assert.Contains("Pedir los episodios de la unidad anterior", history);
            Assert.Contains("No escribas datos de salud ni nombres de personas", history);
            Assert.Contains("Revisión de continuidad asistencial", history);
            Assert.Contains("Otro motivo", history);
            Assert.DoesNotContain("Fiebre desde la tarde", history);
            Assert.DoesNotContain("Fiebre desde la tarde", WebUtility.HtmlDecode(await client.GetStringAsync(detail)));

            // Con «Otro motivo» y sin texto, no se abre.
            var rejected = await PostAsync(client, $"/{profile}/PedirHistorialAnterior", history, new()
            {
                ["ResidenteId"] = residentId, ["Retorno"] = "Historial", ["Finalidad"] = "Otro", ["Motivo"] = "   ",
            });
            Assert.Contains("con «Otro motivo», escribe cuál", rejected);
            Assert.DoesNotContain("Fiebre desde la tarde", rejected);

            // Con motivo: el historial, la línea temporal y el detalle (solo lectura) lo enseñan, marcado.
            var opened = await PostAsync(client, $"/{profile}/PedirHistorialAnterior", history, new()
            {
                ["ResidenteId"] = residentId, ["Retorno"] = "Historial", ["Finalidad"] = "ContinuidadAsistencial", ["Motivo"] = "Tras el traslado.",
            });
            Assert.Contains("Fiebre desde la tarde", opened);
            Assert.Contains("De una unidad anterior", opened);
            Assert.Contains("Tu petición vale 1 hora", opened);
            Assert.DoesNotContain("Pedir los episodios de la unidad anterior", opened);
            var timeline = WebUtility.HtmlDecode(await client.GetStringAsync($"/{profile}/LineaTemporal?residenteId={residentId}"));
            Assert.Contains("De una unidad anterior", timeline);
            Assert.DoesNotContain("Descargar PDF", timeline);
            var opened2 = WebUtility.HtmlDecode(await client.GetStringAsync(detail));
            Assert.Contains("Episodio cerrado de una unidad anterior del residente", opened2);
            Assert.Contains("Fiebre desde la tarde", opened2);
            Assert.DoesNotContain("Rectificar", opened2);
        }

        // Cada petición y cada lectura quedan auditadas con el motivo (2 peticiones, y por cada perfil: historial, línea temporal y detalle).
        Assert.Equal(8, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @residentId AND accion_codigo = 'TRANSFER_HISTORY_READ' AND justificacion = 'Revisión de continuidad asistencial — Tras el traslado.'",
            new { residentId }));
    }

    [Fact]
    public async Task Administracion_SuspendeDaDeBajaYReactivaUnResidente_ConLaAppEntera()
    {
        // Suspensión, reanudación, baja y reactivación por la app real con el usuario limitado: pasan por la seguridad por filas de las
        // tablas de bajas y suspensiones y por los disparadores de la base de datos.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Estado Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        async Task<string> PostAsync(string path, string getPath, Dictionary<string, string> fields)
        {
            var page = await admin.GetStringAsync(getPath);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            if (fields.ContainsKey("Form.OperacionId"))
            {
                fields["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId");
            }

            return WebUtility.HtmlDecode(await (await admin.PostAsync(path, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var suspended = await PostAsync("/Administracion/Suspender", $"/Administracion/Suspender?residenteId={residentId}",
            new() { ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = "", ["Form.Nota"] = "Hospital de prueba." });
        var resumed = await PostAsync($"/Administracion/Reanudar?residenteId={residentId}", $"/Administracion/Residente?residenteId={residentId}", new());
        var discharged = await PostAsync("/Administracion/DarDeBaja", $"/Administracion/DarDeBaja?residenteId={residentId}",
            new() { ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = "", ["Form.Motivo"] = "TrasladoOtroCentro" });
        var reactivated = await PostAsync("/Administracion/Reactivar", $"/Administracion/Reactivar?residenteId={residentId}",
            new() { ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = "", ["Form.UnidadId"] = seed.UnitId.ToString() });

        Assert.Contains("Residente suspendido", suspended);
        Assert.Contains("Atención reanudada", resumed);
        Assert.Contains("se ha dado de baja", discharged);
        Assert.Contains("Residente Estado Funcional", discharged);
        Assert.Contains("Residente reactivado.", reactivated);
        Assert.Equal("ACTIVE", await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.bajas_residente WHERE residente_id = @residentId AND reactivada_en IS NOT NULL", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @residentId AND finalizada_en IS NOT NULL", new { residentId }));
    }

    // Reactivar en otra unidad con un episodio abierto lo dejaba donde nadie de la nueva lo veía (Orlando, 2026-12-03): la pantalla dice qué hacer.
    [Fact]
    public async Task Administracion_ReactivarEnOtraUnidadConUnEpisodioAbierto_LoRechazaYDiceQueHacer_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Reactivar Episodio");
        var otherUnitId = await GrantUnitAsync(seed, "Planta reactivar funcional");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        async Task<string> PostAsync(HttpClient client, string path, string getPath, Dictionary<string, string> fields)
        {
            var page = await client.GetStringAsync(getPath);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            foreach (var name in new[] { "Form.OperacionId", "OperacionId" }.Where(fields.ContainsKey))
            {
                fields[name] = ExtractValue(page, name);
            }

            return WebUtility.HtmlDecode(await (await client.PostAsync(path, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        await PostAsync(nurse, "/Enfermeria/RegistrarEvento", $"/Enfermeria/RegistrarEvento?residenteId={residentId}",
            new() { ["ResidenteId"] = residentId, ["OperacionId"] = "", ["Observacion"] = "Tos desde la mañana.", ["Clasificacion"] = "Ordinario" });
        // Con el episodio abierto esta baja ya no se puede dar (CJ, 2026-12-08): solo queda en las anteriores.
        var accountId = await connection.ExecuteScalarAsync<Guid>("SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @scope", new { scope = seed.ProfileScopeId });
        await BajaAnteriorAlBloqueo.RegistrarAsync(connection, Guid.Parse(residentId), accountId);

        var refused = await PostAsync(admin, "/Administracion/Reactivar", $"/Administracion/Reactivar?residenteId={residentId}",
            new() { ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = "", ["Form.UnidadId"] = otherUnitId.ToString() });

        Assert.Contains(ApplicationResultRunner.ReactivationOtherUnitMessage, refused);
        Assert.Contains("última unidad:", refused);
        Assert.Equal("INACTIVE", await connection.ExecuteScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @residentId", new { residentId }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId AND estado_codigo <> 'CERRADO'", new { residentId }));
    }

    [Fact]
    public async Task Administracion_AnonimizaAUnFamiliar_ConLaAppEntera_SoloSiEsLaPrincipal_YLaFichaLoMuestraAnonimizado()
    {
        // Script 0087 con el usuario limitado de la aplicación y la seguridad por filas: pantalla de confirmación, validación, anonimización y ficha.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Anonimizar Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var addPage = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/AnadirFamiliar?residenteId={residentId}"));
        await admin.PostAsync("/Administracion/AnadirFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(addPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(addPage, "Form.OperacionId"),
            ["Form.NombreVisible"] = "Familiar Anonimizar Funcional",
            ["Form.Relacion"] = "Hija",
            ["Form.Telefono"] = "600000001",
            ["Form.Correo"] = "anonimizar.funcional@example.test",
        }));
        var linkId = await connection.ExecuteScalarAsync<Guid>(
            """
            SELECT l.id FROM dbo.residentes_familiares l JOIN dbo.familiares f ON f.id = l.familiar_id
             WHERE l.residente_id = @residentId AND f.nombre_visible = 'Familiar Anonimizar Funcional'
            """, new { residentId });
        var url = $"/Administracion/AnonimizarFamiliar?residenteId={residentId}&vinculoId={linkId}";

        async Task<string> PostAsync(Dictionary<string, string> fields)
        {
            var page = await admin.GetStringAsync(url);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            fields["Form.ResidenteId"] = residentId;
            fields["Form.VinculoId"] = linkId.ToString();
            fields["Form.Version"] = ExtractValue(page, "Form.Version");
            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/AnonimizarFamiliar", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        // Sin ser la principal, la pantalla lo explica y no ofrece nada que enviar.
        var notPrincipal = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        Assert.Contains("del centro puede anonimizar a un familiar", notPrincipal);
        Assert.DoesNotContain("name=\"Form.Confirmado\"", notPrincipal);
        Assert.Contains("Anonimizar a este familiar", WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/EditarFamiliar?residenteId={residentId}&vinculoId={linkId}")));

        // Con la marca de principal: avisa de lo que pasa y de lo que no, y pide quién lo pide y la confirmación.
        await connection.ExecuteAsync("""
            INSERT INTO dbo.administraciones_principales_cambios (id, centro_id, ambito_perfil_id, numero, principal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, id, 1, 1, cuenta_id, 'ADMINISTRACION', SYSUTCDATETIME()
              FROM dbo.ambitos_perfil WHERE id = @scope
            """, new { scope = seed.ProfileScopeId });
        var confirmPage = WebUtility.HtmlDecode(await admin.GetStringAsync(url));
        Assert.Contains("Esto no se puede deshacer", confirmPage);
        Assert.Contains("Qué no cambia", confirmPage);
        Assert.Contains("La propia persona", confirmPage);
        Assert.Contains("Elige…", confirmPage);

        var withoutChoice = await PostAsync(new() { ["Form.Confirmado"] = "true" });
        Assert.Contains("Elige quién lo pide.", withoutChoice);
        var withoutConfirmation = await PostAsync(new() { ["Form.Motivo"] = "PeticionDelInteresado" });
        Assert.Contains("hay que comprobar la identidad", withoutConfirmation);
        Assert.Equal("Familiar Anonimizar Funcional", await connection.ExecuteScalarAsync<string>(
            "SELECT f.nombre_visible FROM dbo.familiares f JOIN dbo.residentes_familiares l ON l.familiar_id = f.id WHERE l.id = @linkId", new { linkId }));

        var done = await PostAsync(new() { ["Form.Motivo"] = "PeticionDelInteresado", ["Form.Confirmado"] = "true" });

        Assert.Contains("Familiar anonimizado. Anótalo en el registro de derechos de tu centro.", done);
        Assert.Contains("Persona anonimizada", done);
        Assert.Contains("Anonimizado", done);
        Assert.DoesNotContain("Familiar Anonimizar Funcional", done);
        Assert.DoesNotContain("anonimizar.funcional@example.test", done);
        Assert.Equal("-", await connection.ExecuteScalarAsync<string>(
            "SELECT f.telefono FROM dbo.familiares f JOIN dbo.residentes_familiares l ON l.familiar_id = f.id WHERE l.id = @linkId", new { linkId }));
        Assert.Contains("ya no se puede cambiar", WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/EditarFamiliar?residenteId={residentId}&vinculoId={linkId}")));
        Assert.Contains("ya está anonimizado", WebUtility.HtmlDecode(await admin.GetStringAsync(url)));
    }

    [Fact]
    public async Task Administracion_ConElInterruptorDeAnonimizarApagado_NoOfreceElBoton_YLaRutaResponde404_SinTocarAlFamiliar()
    {
        // Docs/privacidad/antes-de-datos-reales.md, apartado 8: apagado por defecto y en todo entorno con centros reales; solo se enciende en Development y en Azure dev.
        var seed = await SeedAsync();
        var off = _factory.WithWebHostBuilder(builder => builder.UseSetting("Privacidad:AnonimizarFamiliarActivo", "false"));
        var admin = off.CreateClient();
        (await SesionTests.PostLoginAsync(admin, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var residentId = await CreateResidentAsync(admin, seed, "Residente Anonimizar Apagado");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var addPage = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/AnadirFamiliar?residenteId={residentId}"));
        await admin.PostAsync("/Administracion/AnadirFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(addPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(addPage, "Form.OperacionId"),
            ["Form.NombreVisible"] = "Familiar Anonimizar Apagado",
            ["Form.Relacion"] = "Hija",
            ["Form.Telefono"] = "600000002",
        }));
        var linkId = await connection.ExecuteScalarAsync<Guid>(
            """
            SELECT l.id FROM dbo.residentes_familiares l JOIN dbo.familiares f ON f.id = l.familiar_id
             WHERE l.residente_id = @residentId AND f.nombre_visible = 'Familiar Anonimizar Apagado'
            """, new { residentId });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.administraciones_principales_cambios (id, centro_id, ambito_perfil_id, numero, principal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, id, 1, 1, cuenta_id, 'ADMINISTRACION', SYSUTCDATETIME()
              FROM dbo.ambitos_perfil WHERE id = @scope
            """, new { scope = seed.ProfileScopeId });

        var editPage = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/EditarFamiliar?residenteId={residentId}&vinculoId={linkId}"));
        Assert.DoesNotContain("Anonimizar a este familiar", editPage);

        var url = $"/Administracion/AnonimizarFamiliar?residenteId={residentId}&vinculoId={linkId}";
        Assert.Equal(HttpStatusCode.NotFound, (await admin.GetAsync(url)).StatusCode);
        var post = await admin.PostAsync("/Administracion/AnonimizarFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(editPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.VinculoId"] = linkId.ToString(),
            ["Form.Motivo"] = "PeticionDelInteresado",
            ["Form.Confirmado"] = "true",
        }));
        Assert.Equal(HttpStatusCode.NotFound, post.StatusCode);
        Assert.Equal("Familiar Anonimizar Apagado", await connection.ExecuteScalarAsync<string>(
            "SELECT f.nombre_visible FROM dbo.familiares f JOIN dbo.residentes_familiares l ON l.familiar_id = f.id WHERE l.id = @linkId", new { linkId }));
    }

    /// <summary>La prueba del plazo desactiva un momento un disparador, y eso cambia la base para todas las demás: va en una colección que no
    /// se ejecuta a la vez que ninguna otra de este proyecto (los demás proyectos de pruebas sí pueden coincidir).</summary>
    [Collection(CambiaLaBaseSinParalelismo.Name)]
    public sealed class PlazoDeConservacionDeLasBajas(WebAppFactory factory) : IClassFixture<WebAppFactory>
    {
        [Fact]
        public Task Administracion_VeElPlazoDeConservacionDeLasBajas_Con15Anos_YAvisaDeLosVencidosYLosProximos_ConLaAppEntera() =>
            new ResidentsFlowTests(factory).ComprobarPlazoDeConservacionDeLasBajasAsync();
    }

    private async Task ComprobarPlazoDeConservacionDeLasBajasAsync()
    {
        // Art. 12 de la Llei 21/2000 (Ley 16/2010): 15 años desde la baja. La lista de bajas avisa de lo vencido y de lo que vence en 12 meses, y dice que no se borra nada.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var vigente = await CreateResidentAsync(admin, seed, "Residente Plazo Vigente");
        var vencido = await CreateResidentAsync(admin, seed, "Residente Plazo Vencido");
        var proximo = await CreateResidentAsync(admin, seed, "Residente Plazo Proximo");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        foreach (var residentId in new[] { vigente, vencido, proximo })
        {
            var page = await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={residentId}");
            Assert.Contains("se conservan 15 años desde la baja", WebUtility.HtmlDecode(page));
            var response = await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId,
                ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
                ["Form.Motivo"] = "AltaVoluntaria",
            }));
            Assert.Contains("Sus datos se conservan 15 años", WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()));
        }

        var expected = DateOnly.FromDateTime(await connection.ExecuteScalarAsync<DateTime>(
            "SELECT dada_en FROM dbo.bajas_residente WHERE residente_id = @residentId", new { residentId = vigente })).AddYears(15);
        Assert.Equal(expected, DateOnly.FromDateTime(await connection.ExecuteScalarAsync<DateTime>(
            "SELECT conservar_hasta FROM dbo.bajas_residente WHERE residente_id = @residentId", new { residentId = vigente })));

        // El disparador de la baja no deja cambiar conservar_hasta: se desactiva solo para colocar dos fechas de prueba y se vuelve a activar.
        await connection.ExecuteAsync("DISABLE TRIGGER dbo.TR_bjr_guard ON dbo.bajas_residente");
        try
        {
            await connection.ExecuteAsync("UPDATE dbo.bajas_residente SET conservar_hasta = DATEADD(DAY, -1, CAST(SYSUTCDATETIME() AS DATE)) WHERE residente_id = @residentId", new { residentId = vencido });
            await connection.ExecuteAsync("UPDATE dbo.bajas_residente SET conservar_hasta = DATEADD(MONTH, 6, CAST(SYSUTCDATETIME() AS DATE)) WHERE residente_id = @residentId", new { residentId = proximo });
        }
        finally
        {
            await connection.ExecuteAsync("ENABLE TRIGGER dbo.TR_bjr_guard ON dbo.bajas_residente");
        }

        var list = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Bajas"));
        Assert.Contains("1 con el plazo vencido y 1 que vence en los próximos 12 meses", list);
        Assert.Contains("no borra nada", list);
        Assert.Single(Regex.Matches(list, "Plazo vencido</span>"));
        Assert.Single(Regex.Matches(list, "Vence en menos de 12 meses</span>"));
    }

    [Fact]
    public async Task Auxiliar_RegistraSoloLaTemperatura_ConAviso_YFueraDeRangoNoPasa()
    {
        // CJ, 2026-10-25 (dictado-por-voz-confirmaciones-cj 2.5, 3.1 y 3.2): un cambio con solo la temperatura se puede registrar, con un aviso
        // en la confirmación; fuera de 34,0–42,0 °C el formulario no deja seguir.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var resident = await CreateResidentAsync(admin, seed, "Residente Solo Temperatura Funcional");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, resident));
        var page = await auxiliar.GetStringAsync($"/Auxiliar/RegistrarCambio?residenteId={resident}");
        async Task<string> PostAsync(string path, string temperatura)
        {
            var response = await auxiliar.PostAsync(path, new FormUrlEncodedContent(new[]
            {
                KeyValuePair.Create("__RequestVerificationToken", ExtractValue(page, "__RequestVerificationToken")),
                KeyValuePair.Create("ResidenteId", resident),
                KeyValuePair.Create("OperacionId", ExtractValue(page, "OperacionId")),
                KeyValuePair.Create("Temperatura", temperatura),
                KeyValuePair.Create("__Invariant", "Temperatura"),
                KeyValuePair.Create("Clasificacion", "Ordinario"),
            }));
            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        }

        var fueraDeRango = await PostAsync("/Auxiliar/RegistrarCambio", "378");
        var confirmacion = await PostAsync("/Auxiliar/RegistrarCambio", "38.5");
        var registrado = await PostAsync("/Auxiliar/ConfirmarCambio", "38.5");

        Assert.Contains("La temperatura tiene que estar entre 34,0 y 42,0 °C", fueraDeRango);
        Assert.Contains("Solo has anotado la temperatura", confirmacion);
        Assert.Contains("Cambio registrado", registrado);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(38.5m, await connection.ExecuteScalarAsync<decimal>(
            "SELECT temperatura_celsius FROM dbo.cierres_cotidianos_residente WHERE residente_id = @resident", new { resident }));
    }

    [Theory]
    [InlineData("SinCambios", "Cierre registrado: sin cambios.")]
    [InlineData("NoValorable", "Cierre registrado: día marcado como no valorable.")]
    [InlineData("Cambio", "Cambio registrado: enviado a la bandeja ordinaria de Enfermería.")]
    public async Task Auxiliar_TrasUnCierre_ElAvisoSaleEnLaTarjetaDeEseResidente_GuardadoORechazado(string accion, string message)
    {
        // La lista ocupa varias pantallas de móvil: el aviso va en la tarjeta del residente y recibe el foco (site.js), para no tener que bajar otra
        // vez desde arriba. Un cierre rechazado (residente suspendido) sale en el mismo sitio, y al volver a entrar no se repite.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var first = await CreateResidentAsync(admin, seed, "A Primera Tarjeta Funcional");
        var closed = await CreateResidentAsync(admin, seed, "B Segunda Tarjeta Funcional");
        var last = await CreateResidentAsync(admin, seed, "C Tercera Tarjeta Funcional");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, first, closed, last));
        async Task<string> SendAsync((string Url, Dictionary<string, string> Fields) form) =>
            WebUtility.HtmlDecode(await (await auxiliar.PostAsync(form.Url, new FormUrlEncodedContent(form.Fields))).Content.ReadAsStringAsync());

        var saved = await SendAsync(await CierreDelAuxiliarAsync(auxiliar, accion, closed));
        var openForm = await CierreDelAuxiliarAsync(auxiliar, accion, closed);
        var suspendPage = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={closed}");
        var suspendResponse = await admin.PostAsync("/Administracion/Suspender", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(suspendPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = closed, ["Form.OperacionId"] = ExtractValue(suspendPage, "Form.OperacionId"), ["Form.ConfirmoCierre"] = "true",
        }));
        suspendResponse.EnsureSuccessStatusCode();
        // Un cambio guardado abre un episodio, y la suspensión lo cierra (script 0142); un cierre sin cambios o no valorable no abre ninguno.
        var suspended = WebUtility.HtmlDecode(await suspendResponse.Content.ReadAsStringAsync());
        Assert.Contains("Residente suspendido: no se puede actuar sobre él hasta que lo reanudes.", suspended);
        Assert.Equal(accion == "Cambio", suspended.Contains("Se cerró 1 episodio abierto", StringComparison.Ordinal));
        var rejected = await SendAsync(openForm);
        var reopened = await auxiliar.GetStringAsync("/Auxiliar");

        foreach (var (list, role) in new[] { (saved, "status"), (rejected, "alert") })
        {
            Assert.Single(Regex.Matches(list, $"role=\"{role}\" tabindex=\"-1\" data-foco-aviso"));
            Assert.InRange(list.IndexOf("data-foco-aviso", StringComparison.Ordinal),
                list.IndexOf($"residenteId={first}", StringComparison.Ordinal), list.IndexOf($"residenteId={closed}", StringComparison.Ordinal));
        }
        Assert.Single(Regex.Matches(saved, Regex.Escape(message)));
        Assert.DoesNotContain(message, rejected);
        Assert.DoesNotContain("data-foco-aviso", reopened);
    }

    private static async Task SuspenderAsync(HttpClient admin, string residentId)
    {
        var page = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        Assert.Contains("Residente suspendido: no se puede actuar sobre él hasta que lo reanudes.", await PostFormPageAsync(admin, "/Administracion/Suspender", page, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"), ["Form.ConfirmoCierre"] = "true",
        }));
    }

    /// <summary>CJ, 2026-12-30: quien está ingresado sale al final, en «Ausencias temporales», sin decir el motivo, sin contar como pendiente y sin las tres
    /// salidas del cierre. Al reanudar vuelve a su sitio, y si ese día ya tenía un cierre, sigue constando.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Auxiliar_ConUnResidenteSuspendido_SaleEnAusenciasTemporales_SinMotivoNiAcciones_YVuelveASuSitio(bool cerradoAntes)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var first = await CreateResidentAsync(admin, seed, "A Presente Funcional");
        var away = await CreateResidentAsync(admin, seed, "B Ausente Funcional");
        var last = await CreateResidentAsync(admin, seed, "C Presente Funcional");
        var alsoAway = await CreateResidentAsync(admin, seed, "A Ausente Funcional");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, first, away, last, alsoAway));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> ListAsync() => WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/Auxiliar"));
        static int At(string list, string residentId) => list.IndexOf($"residenteId={residentId}", StringComparison.Ordinal);
        if (cerradoAntes)
        {
            var (url, fields) = await CierreDelAuxiliarAsync(auxiliar, "SinCambios", away);
            (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }
        Assert.DoesNotContain("Ausencia", await ListAsync());

        await SuspenderAsync(admin, away);
        await SuspenderAsync(admin, alsoAway);
        var list = await ListAsync();
        var record = WebUtility.HtmlDecode(await auxiliar.GetStringAsync($"/Auxiliar/Registro?residenteId={away}"));
        var change = await auxiliar.GetAsync($"/Auxiliar/RegistrarCambio?residenteId={away}");

        var group = list.IndexOf("Ausencias temporales (2)", StringComparison.Ordinal);
        Assert.True(At(list, first) < At(list, last) && At(list, last) < group && group < At(list, alsoAway) && At(list, alsoAway) < At(list, away),
            "Las personas ausentes tienen que ir al final, en su grupo y por orden alfabético.");
        Assert.Equal(2, Regex.Count(list[..group], "Cierre cotidiano: Pendiente"));
        Assert.Equal(2, Regex.Count(list[group..], "Ausencia temporal</span>"));
        Assert.Equal(2, Regex.Count(list[group..], "Cierre cotidiano: no corresponde"));
        Assert.DoesNotMatch("Pendiente|Cerrado hoy", list[group..]);
        Assert.Contains("Si la persona ya ha vuelto, avisa a Administración para que reanude su atención.", record);
        Assert.Contains("Estado basal vigente", record);
        Assert.DoesNotMatch("Confirmar sin cambios|Auxiliar/RegistrarCambio|Marcar no valorable", record);
        Assert.Equal(cerradoAntes, record.Contains("Turno ya cerrado hoy", StringComparison.Ordinal));
        Assert.Equal("/Auxiliar/Registro", change.RequestMessage!.RequestUri!.AbsolutePath);
        foreach (var page in new[] { list, record })
        {
            Assert.DoesNotMatch("(?i)hospital|ingres[oa]|suspendid", page);
        }

        var adminRecord = await admin.GetStringAsync($"/Administracion/Residente?residenteId={away}");
        Assert.Contains("Atención reanudada", await PostFormPageAsync(admin, $"/Administracion/Reanudar?residenteId={away}", adminRecord, new()));
        var back = await ListAsync();
        Assert.Contains("Ausencias temporales (1)", back);
        Assert.True(At(back, first) < At(back, away) && At(back, away) < At(back, last) && At(back, last) < At(back, alsoAway), "Al reanudar vuelve a su sitio alfabético.");
        Assert.Equal(cerradoAntes ? 2 : 3, Regex.Count(back, "Cierre cotidiano: Pendiente"));
        Assert.Contains("Confirmar sin cambios", await auxiliar.GetStringAsync($"/Auxiliar/Registro?residenteId={away}"));
        // Ni la suspensión ni la vuelta crean o borran cierres.
        Assert.Equal(cerradoAntes ? 1 : 0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id IN (@away, @alsoAway)", new { away, alsoAway }));
    }

    /// <summary>Con la pantalla abierta de antes de la suspensión no se guarda nada, y el aviso, que sale en la lista, no dice el motivo hospitalario (CJ, 2026-12-30).</summary>
    [Theory]
    [InlineData("SinCambios")]
    [InlineData("NoValorable")]
    [InlineData("Cambio")]
    public async Task Auxiliar_GuardarConLaPantallaAbiertaDeAntesDeLaAusencia_NoGuarda_YNoDiceElMotivo(string accion)
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Ausente {accion}");
        var present = await CreateResidentAsync(admin, seed, "Z Presente Funcional");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId, present));
        var (url, fields) = await CierreDelAuxiliarAsync(auxiliar, accion, residentId);
        await SuspenderAsync(admin, residentId);

        var landed = WebUtility.HtmlDecode(await (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());

        Assert.Contains("No se ha guardado: esta persona consta con ausencia temporal. Si ya ha vuelto, avisa a Administración para que reanude su atención.", landed);
        Assert.DoesNotMatch("(?i)hospital|ingres[oa]|suspendid", landed);
        // El aviso, en la tarjeta de la persona ausente, no en la de quien está presente.
        Assert.InRange(landed.IndexOf("data-foco-aviso", StringComparison.Ordinal),
            landed.IndexOf("Ausencias temporales (1)", StringComparison.Ordinal), landed.IndexOf($"residenteId={residentId}", StringComparison.Ordinal));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @residentId", new { residentId }));
    }

    /// <summary>Un motivo de «no valorable» más largo de 500 caracteres (la caja corta en 500, pero cada salto de línea llega como dos) dice que es largo, no
    /// «Indica un motivo…», y no se registra el cierre.</summary>
    [Fact]
    public async Task Auxiliar_NoValorableConUnMotivoDemasiadoLargo_DiceQueEsLargo_YNoCierra()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var resident = await CreateResidentAsync(admin, seed, "Residente No Valorable Largo");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, resident));
        async Task<string> SendAsync(string reason)
        {
            var (url, fields) = await CierreDelAuxiliarAsync(auxiliar, "NoValorable", resident);
            fields["Motivo"] = reason;
            return WebUtility.HtmlDecode(await (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var empty = await SendAsync("   ");
        var tooLong = await SendAsync(string.Join("\r\n", Enumerable.Repeat(new string('m', 99), 5)) + "m");

        Assert.Contains("Indica un motivo para marcar el día como no valorable.", empty);
        Assert.Contains("No se ha registrado: el motivo puede tener como mucho 500 caracteres. Acórtalo y vuelve a intentarlo.", tooLong);
        Assert.DoesNotContain("Indica un motivo para marcar", tooLong);
        Assert.DoesNotContain("Cierre registrado", tooLong);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @resident", new { resident }));
    }

    [Fact]
    public async Task Auxiliar_RegistraSinCambiosYUnCambioConOpciones_ConLaAppEntera()
    {
        // Los tres cierres cotidianos por la app real: el «sin cambios» (cierre del residente) y un cambio con un área de texto
        // y otra con opción rápida (cierre, áreas y opciones), con el usuario limitado.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var quietResident = await CreateResidentAsync(admin, seed, "Residente Sin Cambios Funcional");
        var changedResident = await CreateResidentAsync(admin, seed, "Residente Con Cambio Funcional");
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, quietResident, changedResident));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var quietPage = await auxiliar.GetStringAsync($"/Auxiliar/Registro?residenteId={quietResident}");
        var quiet = WebUtility.HtmlDecode(await (await auxiliar.PostAsync("/Auxiliar/SinCambios", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(quietPage, "__RequestVerificationToken"),
            ["residenteId"] = quietResident,
            ["operacionId"] = Guid.NewGuid().ToString(),
        }))).Content.ReadAsStringAsync());

        var changePage = await auxiliar.GetStringAsync($"/Auxiliar/RegistrarCambio?residenteId={changedResident}");
        var changed = WebUtility.HtmlDecode(await (await auxiliar.PostAsync("/Auxiliar/ConfirmarCambio", new FormUrlEncodedContent(new[]
        {
            KeyValuePair.Create("__RequestVerificationToken", ExtractValue(changePage, "__RequestVerificationToken")),
            KeyValuePair.Create("ResidenteId", changedResident),
            KeyValuePair.Create("OperacionId", ExtractValue(changePage, "OperacionId")),
            KeyValuePair.Create("AreaOpciones", "ALIMENTACION_HIDRATACION:NULA_INGESTA"),
            KeyValuePair.Create("AreaTexto[ESTADO_CONCIENCIA]", "Más somnoliento de lo habitual (prueba funcional)."),
            KeyValuePair.Create("Clasificacion", "Ordinario"),
        }))).Content.ReadAsStringAsync());

        // Guía de pruebas 1, prueba 4: un prioritario sin el aviso directo vuelve a la confirmación, y el campo obligatorio avisa en español
        // (jQuery Validate lo hacía en inglés: «This field is required.»).
        var withoutNotice = WebUtility.HtmlDecode(await (await auxiliar.PostAsync("/Auxiliar/ConfirmarCambio", new FormUrlEncodedContent(new[]
        {
            KeyValuePair.Create("__RequestVerificationToken", ExtractValue(changePage, "__RequestVerificationToken")),
            KeyValuePair.Create("ResidenteId", changedResident),
            KeyValuePair.Create("OperacionId", Guid.NewGuid().ToString()),
            KeyValuePair.Create("AreaOpciones", "ALIMENTACION_HIDRATACION:NULA_INGESTA"),
            KeyValuePair.Create("Clasificacion", "Prioritario"),
            KeyValuePair.Create("MotivoPrioritario", "AlteracionConcienciaEstadoGeneral"),
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Documenta el aviso directo antes de confirmar", withoutNotice);
        Assert.Contains("Este campo es obligatorio.", withoutNotice);

        Assert.Contains("Cierre registrado: sin cambios.", quiet);
        Assert.Contains("Cambio registrado", changed);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @quietResident", new { quietResident }));
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.cierres_cotidianos_cambio_areas area
              JOIN dbo.cierres_cotidianos_residente closure ON closure.id = area.cierre_id
             WHERE closure.residente_id = @changedResident
            """, new { changedResident }));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.cierres_cotidianos_cambio_area_opciones option_row
              JOIN dbo.cierres_cotidianos_cambio_areas area ON area.id = option_row.area_id
              JOIN dbo.cierres_cotidianos_residente closure ON closure.id = area.cierre_id
             WHERE closure.residente_id = @changedResident
            """, new { changedResident }));
    }

    [Fact]
    public async Task Administracion_ConcedeYRevocaUnPermisoYAsignaUnResidente_ConLaAppEntera()
    {
        // Los permisos y las asignaciones de residente se escriben por la app real con el usuario limitado, y la autorización de la
        // cuenta afectada (que lee esas mismas tablas en cada petición) refleja el cambio: el Auxiliar ve al residente mientras está asignado.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Asignado Funcional");
        var auxiliarSubject = await GrantAuxiliarAsync(seed);
        var nurseSubject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (auxiliarAccount, auxiliarScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @auxiliarSubject",
            new { auxiliarSubject });
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject",
            new { nurseSubject });
        var auxiliar = await LoginAsync(auxiliarSubject);

        async Task<string> ChangeAsync(string action, Guid account, Guid scope, Dictionary<string, string> fields)
        {
            var page = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={account}&ambitoId={scope}");
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            fields["cuentaId"] = account.ToString();
            fields["ambitoId"] = scope.ToString();
            return WebUtility.HtmlDecode(await (await admin.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var before = await auxiliar.GetStringAsync("/Auxiliar");
        var assigned = await ChangeAsync("ResidentePerfil", auxiliarAccount, auxiliarScope,
            new() { ["residenteId"] = residentId, ["asignar"] = "true" });
        var whileAssigned = await auxiliar.GetStringAsync("/Auxiliar");
        var retired = await ChangeAsync("ResidentePerfil", auxiliarAccount, auxiliarScope,
            new() { ["residenteId"] = residentId, ["asignar"] = "false" });
        var afterRetired = await auxiliar.GetStringAsync("/Auxiliar");

        var granted = await ChangeAsync("PermisoPerfil", nurseAccount, nurseScope,
            new() { ["permiso"] = "BASELINE_REEVALUATE", ["conceder"] = "true" });
        var revoked = await ChangeAsync("PermisoPerfil", nurseAccount, nurseScope,
            new() { ["permiso"] = "BASELINE_REEVALUATE", ["conceder"] = "false" });

        Assert.DoesNotContain("Residente Asignado Funcional", WebUtility.HtmlDecode(before));
        Assert.Contains("Residente asignado.", assigned);
        Assert.Contains("Residente Asignado Funcional", WebUtility.HtmlDecode(whileAssigned));
        Assert.Contains("Residente retirado.", retired);
        Assert.DoesNotContain("Residente Asignado Funcional", WebUtility.HtmlDecode(afterRetired));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.ambitos_perfil_residente WHERE ambito_perfil_id = @auxiliarScope AND revocado_en IS NOT NULL", new { auxiliarScope }));
        Assert.Contains("Permiso concedido.", granted);
        Assert.Contains("Permiso revocado.", revoked);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.permisos_perfil WHERE ambito_perfil_id = @nurseScope AND permiso_codigo = 'BASELINE_REEVALUATE' AND revocado_en IS NOT NULL",
            new { nurseScope }));
    }

        // El día anterior, no hoy: la base de datos comprueba que la fecha de la firma no pase del día UTC de la grabación, y en la primera hora tras la medianoche de Madrid el día de Madrid ya es el siguiente.
    private static DateOnly SignedYesterday => CenterTime.Today.AddDays(-1);

    [Fact]
    public async Task FotoDelResidente_AdministracionLaPone_EnfermeriaLaVeYLaQuita_ConLaAppEntera()
    {
        // Estudio de mercado R2 (scripts 0059 y 0071): el primer formulario con fichero de la app. La foto se guarda con quién firmó el
        // consentimiento y cuándo, llega sin EXIF a la lista de Enfermería, la imagen se sirve como JPEG sin que el navegador la reinterprete, y
        // una Auxiliar sin el residente asignado recibe un 404. Enfermería solo la cambia con el permiso que Administración da en su perfil.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Foto Funcional");
        var otherResident = await CreateResidentAsync(admin, seed, "Residente Sin Foto Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, otherResident));
        static byte[] Segment(byte marker, byte[] payload) => [0xFF, marker, 0, (byte)(payload.Length + 2), .. payload];
        byte[] image = [.. Segment(0xDA, [1, 1, 0, 0, 63, 0]), 0x12, 0x34, 0xFF, 0xD9];

        async Task<string> SaveAsync(bool consent, string signedOn = "")
        {
            var record = await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}");
            using var form = new MultipartFormDataContent
            {
                { new StringContent(ExtractValue(record, "__RequestVerificationToken")), "__RequestVerificationToken" },
                { new StringContent(residentId), "Form.ResidenteId" },
            };
            if (consent)
            {
                form.Add(new StringContent("Representante"), "Form.Firmante");
                form.Add(new StringContent(signedOn.Length > 0 ? signedOn : SignedYesterday.ToString("yyyy-MM-dd")), "Form.FechaConsentimiento");
            }
            var file = new ByteArrayContent([0xFF, 0xD8, .. Segment(0xE1, [.. "Exif\0\0GPS 40.4168 N"u8]), .. image]);
            file.Headers.ContentType = new("image/jpeg");
            form.Add(file, "Form.Foto", "foto.jpg");
            return WebUtility.HtmlDecode(await (await admin.PostAsync("/FotoResidente/Guardar", form)).Content.ReadAsStringAsync());
        }

        var withoutConsent = await SaveAsync(consent: false);
        var futureConsent = await SaveAsync(consent: true, signedOn: CenterTime.Today.AddDays(1).ToString("yyyy-MM-dd"));
        var saved = await SaveAsync(consent: true);
        var list = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Residentes"));
        var photoUrl = Regex.Match(list, $"/FotoResidente/Ver\\?residenteId={residentId}&v=\\d+").Value;
        var photo = await nurse.GetAsync(photoUrl);
        var byOutsider = await auxiliar.GetAsync(photoUrl);
        var nurseRecordWithoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject",
            new { nurseSubject });
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        var granted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "RESIDENT_PHOTO_MANAGE", ["conceder"] = "true",
        }))).Content.ReadAsStringAsync());
        var nurseRecord = await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}");
        var removed = WebUtility.HtmlDecode(await (await nurse.PostAsync($"/FotoResidente/Quitar?residenteId={residentId}", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["__RequestVerificationToken"] = ExtractValue(nurseRecord, "__RequestVerificationToken") })))
            .Content.ReadAsStringAsync());

        Assert.Contains("Indica quién firmó el consentimiento y la fecha de la firma para guardar la foto.", withoutConsent);
        Assert.Contains("La fecha de la firma no puede ser posterior a hoy.", futureConsent);
        Assert.Contains("Foto guardada.", saved);
        Assert.Contains($"Consentimiento firmado por su representante el {SignedYesterday:dd/MM/yyyy}.", saved);
        Assert.Contains("Poner, cambiar y quitar la foto del residente", WebUtility.HtmlDecode(profilePage));
        Assert.Contains("pídeselo a Administración", nurseRecordWithoutPermission);
        Assert.DoesNotContain("Guardar foto", nurseRecordWithoutPermission);
        Assert.Contains("Permiso concedido.", granted);
        Assert.Contains("Ubicación actual", saved);
        Assert.Contains("Sin habitación asignada", saved);
        Assert.NotEmpty(photoUrl);
        Assert.Equal(HttpStatusCode.OK, photo.StatusCode);
        Assert.Equal("image/jpeg", photo.Content.Headers.ContentType?.MediaType);
        Assert.Equal("nosniff", Assert.Single(photo.Headers.GetValues("X-Content-Type-Options")));
        Assert.True(photo.Headers.CacheControl?.NoStore);
        Assert.Equal([0xFF, 0xD8, .. image], await photo.Content.ReadAsByteArrayAsync());
        Assert.Equal(HttpStatusCode.NotFound, byOutsider.StatusCode);
        Assert.Contains("Foto de identificación", nurseRecord);
        Assert.Contains("Foto quitada.", removed);
        Assert.Equal(HttpStatusCode.NotFound, (await nurse.GetAsync(photoUrl)).StatusCode);
    }

    [Fact]
    public async Task FichaDeAntecedentes_EnfermeriaLaRellenaConPermiso_MedicinaLaVe_AuxiliarNo_ConLaAppEntera()
    {
        // Ficha de antecedentes de salud, fase 1 (script 0094): sin el permiso HEALTH_BACKGROUND_EDIT que da Administración, Enfermería la ve «pendiente» pero no la
        // cambia; con él, la guarda; otra pantalla abierta antes no la pisa; Medicina la ve; una Auxiliar no llega al formulario. Los nombres de fármacos son inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Ficha Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId));
        var recordUrl = $"/Enfermeria/Residente?residenteId={residentId}";
        var formUrl = $"/FichaAntecedentes/Alergias?residenteId={residentId}";

        var pending = WebUtility.HtmlDecode(await nurse.GetStringAsync(recordUrl));
        var withoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        var granted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "HEALTH_BACKGROUND_EDIT", ["conceder"] = "true",
        }))).Content.ReadAsStringAsync());
        var form = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));
        var token = ExtractValue(form, "__RequestVerificationToken");

        Task<string> PostAsync(Dictionary<string, string> fields) => PostFichaAsync(nurse, token, residentId, fields);
        var withoutChoice = await PostAsync(new() { ["Form.VersionVista"] = "0" });
        var saved = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_REFIERE", ["Form.Fuente"] = "RESIDENTE",
            ["Form.Filas[0].Tipo"] = "INTOLERANCIA", ["Form.Filas[0].Nombre"] = "Fármaco Alfa", ["Form.Filas[0].Reaccion"] = "náuseas",
        });
        var stale = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_CONSTA",
        });
        var changed = await PostAsync(new()
        {
            ["Form.VersionVista"] = "1", ["Form.Estado"] = "CON_ENTRADAS", ["Form.Motivo"] = "ACTUALIZACION",
            ["Form.Filas[0].Tipo"] = "ALERGIA", ["Form.Filas[0].Nombre"] = "Fármaco Beta", ["Form.Filas[0].Reaccion"] = "",
        });
        var byDoctor = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Residente?residenteId={residentId}"));
        var byDoctorWithoutPermission = WebUtility.HtmlDecode(await doctor.GetStringAsync(formUrl));
        var byAuxiliar = WebUtility.HtmlDecode(await auxiliar.GetStringAsync(formUrl));

        Assert.Contains("Antecedentes de salud", pending);
        Assert.Contains("Ficha pendiente de rellenar en este centro", pending);
        Assert.Contains("pídeselo a Administración", pending);
        Assert.DoesNotContain("Rellenar las alergias", pending);
        Assert.Contains("hace falta el permiso «Rellenar y cambiar la ficha de antecedentes de salud»", withoutPermission);
        Assert.Contains("Rellenar y cambiar la ficha de antecedentes de salud", WebUtility.HtmlDecode(profilePage));
        Assert.Contains("Permiso concedido.", granted);
        Assert.Contains("Revisa que sea la persona correcta.", form);
        Assert.Contains("Residente Ficha Funcional", form);
        Assert.Contains("autocomplete=\"off\"", form);
        var stateRadios = Regex.Matches(form, "<input[^>]*name=\"Form.Estado\"[^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(3, stateRadios.Count);
        Assert.All(stateRadios, radio => Assert.DoesNotContain("checked", radio));
        Assert.Contains("Revisa la ficha:", withoutChoice);
        Assert.Contains("Ficha de alergias guardada.", saved);
        Assert.Contains("No refiere alergias a medicamentos.", saved);
        Assert.Contains("Intolerancia o efecto adverso: Fármaco Alfa (náuseas)", saved);
        Assert.Contains("Fuente: el propio residente.", saved);
        Assert.Contains("Esta ficha no se revisa de forma periódica", saved);
        Assert.DoesNotContain("revisad", saved, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Cambiar las alergias", saved);
        Assert.Contains("Otra persona ha guardado esta ficha mientras la editabas", stale);
        Assert.Contains("Ficha de alergias guardada.", changed);
        Assert.Contains("Alergia a: Fármaco Beta", changed);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.fichas_antecedentes_versiones WHERE residente_id = @residentId", new { residentId }));
        Assert.Contains("Alergia a: Fármaco Beta", byDoctor);
        Assert.Contains("por Enfermería", byDoctor);
        Assert.Contains("pídeselo a Administración", byDoctor);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byDoctorWithoutPermission);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byAuxiliar);
        Assert.DoesNotContain("Fármaco Beta", byAuxiliar);
    }

    [Fact]
    public async Task FichaDeAntecedentes_EnfermedadesEIntervenciones_SeRellenanConPermiso_ConAnioOpcional_ConLaAppEntera()
    {
        // Ficha de antecedentes de salud, fase 2 (script 0096): con el permiso HEALTH_BACKGROUND_EDIT, Enfermería guarda la lista con el año opcional; un año futuro o que no es un
        // número se rechaza sin guardar; «sin enfermedades» no admite filas; la ayuda de la pantalla está y no hay cuadros de texto largos; Medicina la ve; una Auxiliar no llega
        // al formulario. Las enfermedades son inventadas.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Enfermedades Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId));
        var formUrl = $"/FichaAntecedentes/Enfermedades?residenteId={residentId}";
        var withoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));
        var pending = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "HEALTH_BACKGROUND_EDIT", ["conceder"] = "true",
        }));
        var form = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));
        var token = ExtractValue(form, "__RequestVerificationToken");

        Task<string> PostAsync(Dictionary<string, string> fields) => PostFichaAsync(nurse, token, residentId, fields, "Enfermedades");
        var withoutChoice = await PostAsync(new() { ["Form.VersionVista"] = "0" });
        var futureYear = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS",
            ["Form.Filas[0].Tipo"] = "ENFERMEDAD", ["Form.Filas[0].Nombre"] = "Enfermedad Alfa", ["Form.Filas[0].Anio"] = (CenterTime.Now.Year + 1).ToString(),
        });
        var wordYear = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS",
            ["Form.Filas[0].Tipo"] = "ENFERMEDAD", ["Form.Filas[0].Nombre"] = "Enfermedad Alfa", ["Form.Filas[0].Anio"] = "hace años",
        });
        var noneWithRows = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_REFIERE",
            ["Form.Filas[0].Tipo"] = "ENFERMEDAD", ["Form.Filas[0].Nombre"] = "Enfermedad Alfa",
        });
        var rejectedCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.fichas_antecedentes_versiones WHERE residente_id = @residentId", new { residentId });
        var saved = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS", ["Form.Fuente"] = "INFORME_MEDICO",
            ["Form.Filas[0].Tipo"] = "ENFERMEDAD", ["Form.Filas[0].Nombre"] = "Enfermedad Alfa", ["Form.Filas[0].Anio"] = "",
            ["Form.Filas[1].Tipo"] = "INTERVENCION", ["Form.Filas[1].Nombre"] = "Intervención Beta", ["Form.Filas[1].Anio"] = "1999",
        });
        var stale = await PostAsync(new() { ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_CONSTA" });
        var byDoctor = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Residente?residenteId={residentId}"));
        var byDoctorForm = WebUtility.HtmlDecode(await doctor.GetStringAsync(formUrl));
        var byAuxiliar = WebUtility.HtmlDecode(await auxiliar.GetStringAsync(formUrl));

        Assert.Contains("Enfermedades e intervenciones", pending);
        Assert.Contains("No equivale a «sin enfermedades»", pending);
        Assert.DoesNotContain("Rellenar las enfermedades e intervenciones", pending);
        Assert.Contains("hace falta el permiso «Rellenar y cambiar la ficha de antecedentes de salud»", withoutPermission);
        // La ayuda del DPO está visible y no hay cuadros de texto largos; el año tiene su casilla.
        Assert.Contains("Solo enfermedades e intervenciones de esta persona.", form);
        Assert.Contains("No escribas antecedentes de familiares, nombres de otras personas, explicaciones ni opiniones.", form);
        Assert.DoesNotContain("<textarea", ContenidoDeLaPantalla(form));
        Assert.Contains("Año (si se sabe)", form);
        Assert.Contains("Revisa que sea la persona correcta.", form);
        Assert.Contains("Residente Enfermedades Funcional", form);
        Assert.Contains("autocomplete=\"off\"", form);
        var stateRadios = Regex.Matches(form, "<input[^>]*name=\"Form.Estado\"[^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(3, stateRadios.Count);
        Assert.All(stateRadios, radio => Assert.DoesNotContain("checked", radio));
        Assert.Contains("Revisa la ficha:", withoutChoice);
        Assert.Contains("Revisa la ficha:", futureYear);
        Assert.Contains("Revisa la ficha:", wordYear);
        Assert.Contains("Revisa la ficha:", noneWithRows);
        Assert.Equal(0, rejectedCount);
        Assert.Contains("Ficha de enfermedades e intervenciones guardada.", saved);
        Assert.Contains("Enfermedad: Enfermedad Alfa", saved);
        Assert.DoesNotContain("Enfermedad: Enfermedad Alfa (", saved);
        Assert.Contains("Intervención: Intervención Beta (1999)", saved);
        Assert.Contains("Fuente: informe médico.", saved);
        Assert.Contains("Cambiar las enfermedades e intervenciones", saved);
        Assert.DoesNotContain("revisad", saved, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Otra persona ha guardado esta ficha mientras la editabas", stale);
        // El formulario se vuelve a abrir precargado con lo guardado (si no, el siguiente guardado vaciaría la lista sin avisar), con el año en su casilla y el motivo a elegir.
        Assert.Contains("value=\"Enfermedad Alfa\"", stale);
        Assert.Contains("value=\"Intervención Beta\"", stale);
        Assert.Contains("value=\"1999\"", stale);
        Assert.Matches("<input[^>]*name=\"Form.Estado\"[^>]*value=\"CON_ENTRADAS\"[^>]*checked", stale);
        Assert.Contains("¿Por qué guardas una versión nueva?", stale);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.fichas_antecedentes_versiones WHERE residente_id = @residentId AND apartado_codigo = 'ENFERMEDADES'", new { residentId }));
        Assert.Contains("Intervención: Intervención Beta (1999)", byDoctor);
        Assert.Contains("pídeselo a Administración", byDoctor);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byDoctorForm);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byAuxiliar);
        Assert.DoesNotContain("Intervención Beta", byAuxiliar);
    }

    [Fact]
    public async Task FichaDeAntecedentes_MedicacionHabitual_SeRellenaConPermiso_ConDosisYPautaObligatorias_ConLaAppEntera()
    {
        // Ficha de antecedentes de salud, fase 3 (script 0097): con el permiso HEALTH_BACKGROUND_EDIT, Enfermería guarda la lista con nombre, dosis y pauta (obligatorias; «no consta» vale);
        // una fila sin dosis, una pauta que es un guion, o «No refiere» con filas se rechazan sin guardar; la ayuda del DPO está visible y no hay cuadros de texto largos; Medicina la ve con la
        // cautela de que es una copia; una Auxiliar no llega al formulario. Los fármacos son inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Medicacion Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId));
        var formUrl = $"/FichaAntecedentes/Medicacion?residenteId={residentId}";
        var withoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));
        var pending = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "HEALTH_BACKGROUND_EDIT", ["conceder"] = "true",
        }));
        var form = WebUtility.HtmlDecode(await nurse.GetStringAsync(formUrl));
        var token = ExtractValue(form, "__RequestVerificationToken");

        Task<string> PostAsync(Dictionary<string, string> fields) => PostFichaAsync(nurse, token, residentId, fields, "Medicacion");
        var withoutChoice = await PostAsync(new() { ["Form.VersionVista"] = "0" });
        var withoutDose = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS",
            ["Form.Filas[0].Nombre"] = "Fármaco Alfa", ["Form.Filas[0].Dosis"] = "", ["Form.Filas[0].Pauta"] = "cada 8 h",
        });
        var dashSchedule = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS",
            ["Form.Filas[0].Nombre"] = "Fármaco Alfa", ["Form.Filas[0].Dosis"] = "1 g", ["Form.Filas[0].Pauta"] = "-",
        });
        var noneWithRows = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_REFIERE",
            ["Form.Filas[0].Nombre"] = "Fármaco Alfa", ["Form.Filas[0].Dosis"] = "1 g", ["Form.Filas[0].Pauta"] = "cada 8 h",
        });
        var rejectedCount = await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.fichas_antecedentes_versiones WHERE residente_id = @residentId", new { residentId });
        var saved = await PostAsync(new()
        {
            ["Form.VersionVista"] = "0", ["Form.Estado"] = "CON_ENTRADAS", ["Form.Fuente"] = "RECETA_ELECTRONICA",
            ["Form.Filas[0].Nombre"] = "Fármaco Alfa", ["Form.Filas[0].Dosis"] = "1 g", ["Form.Filas[0].Pauta"] = "cada 8 h",
            ["Form.Filas[1].Nombre"] = "Fármaco Beta", ["Form.Filas[1].Dosis"] = "no consta", ["Form.Filas[1].Pauta"] = "si precisa",
        });
        var stale = await PostAsync(new() { ["Form.VersionVista"] = "0", ["Form.Estado"] = "NO_CONSTA" });
        var byDoctor = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Residente?residenteId={residentId}"));
        var byDoctorForm = WebUtility.HtmlDecode(await doctor.GetStringAsync(formUrl));
        var byAuxiliar = WebUtility.HtmlDecode(await auxiliar.GetStringAsync(formUrl));

        Assert.Contains("Medicación habitual", pending);
        Assert.Contains("No equivale a «no toma medicación»", pending);
        Assert.DoesNotContain("Rellenar la medicación habitual", pending);
        Assert.Contains("hace falta el permiso «Rellenar y cambiar la ficha de antecedentes de salud»", withoutPermission);
        // La ayuda del DPO está visible, con la cautela de que es una copia; sin cuadros de texto largos; nada de observaciones.
        Assert.Contains("Copia informativa: la fuente es la receta electrónica o la hoja de tratamiento oficial del centro; si no coinciden, manda la oficial.", form);
        Assert.Contains("No anotes si la toma o no", form);
        Assert.DoesNotContain("<textarea", ContenidoDeLaPantalla(form));
        Assert.Contains("Revisa que sea la persona correcta.", form);
        Assert.Contains("autocomplete=\"off\"", form);
        var stateRadios = Regex.Matches(form, "<input[^>]*name=\"Form.Estado\"[^>]*>").Select(m => m.Value).ToList();
        Assert.Equal(3, stateRadios.Count);
        Assert.All(stateRadios, radio => Assert.DoesNotContain("checked", radio));
        foreach (var rejected in new[] { withoutChoice, withoutDose, dashSchedule, noneWithRows })
        {
            Assert.Contains("Revisa la ficha:", rejected);
        }
        Assert.Equal(0, rejectedCount);
        Assert.Contains("Ficha de medicación habitual guardada.", saved);
        Assert.Contains("Fármaco Alfa, 1 g, cada 8 h", saved);
        Assert.Contains("Fármaco Beta, no consta, si precisa", saved);
        Assert.Contains("Fuente: receta electrónica.", saved);
        Assert.Contains("Cambiar la medicación habitual", saved);
        Assert.DoesNotContain("revisad", saved, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("Otra persona ha guardado esta ficha mientras la editabas", stale);
        Assert.Contains("value=\"Fármaco Alfa\"", stale);
        Assert.Contains("value=\"no consta\"", stale);
        Assert.Matches("<input[^>]*name=\"Form.Estado\"[^>]*value=\"CON_ENTRADAS\"[^>]*checked", stale);
        Assert.Contains("Última modificación el", stale);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.fichas_antecedentes_versiones WHERE residente_id = @residentId AND apartado_codigo = 'MEDICACION'", new { residentId }));
        Assert.Contains("Fármaco Beta, no consta, si precisa", byDoctor);
        Assert.Contains(ResidApp.Web.Models.HealthBackgroundDisplay.MedicationCopyNotice, byDoctor);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byDoctorForm);
        Assert.DoesNotContain("Revisa que sea la persona correcta.", byAuxiliar);
        Assert.DoesNotContain("Fármaco Beta", byAuxiliar);
    }

    [Fact]
    public async Task Traslado_EnfermeriaSoloConElPermiso_ConLaAppEntera_YQuienCreoElBorradorVeElAviso()
    {
        // El traslado por Enfermería (script 0108): sin el permiso no hay botón ni formulario; Administración se lo concede, Enfermería traslada y todo queda con su perfil;
        // el borrador de basal que había creado Medicina se cancela y Medicina lo ve en la ficha del residente, sin el contenido; quien trasladó no ve ese aviso.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Traslado Enfermería");
        var destinationId = await GrantUnitAsync(seed, "Planta traslado enfermería");
        var nurseSubject = await GrantNursingAsync(seed);
        var doctorSubject = await GrantMedicineAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var (doctorAccount, doctorScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @doctorSubject", new { doctorSubject });
        // Las dos cuentas ven también la unidad de destino (si no, el residente dejaría de verse al trasladarlo).
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @nurseScope, @centerId, @destinationId, SYSUTCDATETIME(), @nurseAccount),
                   (NEWID(), @doctorScope, @centerId, @destinationId, SYSUTCDATETIME(), @doctorAccount)
            """, new { nurseScope, doctorScope, centerId = seed.CenterId, destinationId, nurseAccount, doctorAccount });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.basales_borrador
                (id, residente_id, centro_id, creado_en_unidad_id, creado_por_cuenta_id, creado_por_perfil, creado_en,
                 actualizado_por_cuenta_id, actualizado_por_perfil, actualizado_en)
            VALUES (NEWID(), @residentId, @centerId, @unitId, @doctorAccount, 'MEDICINA', SYSUTCDATETIME(), @doctorAccount, 'MEDICINA', SYSUTCDATETIME())
            """, new { residentId, centerId = seed.CenterId, unitId = seed.UnitId, doctorAccount });
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(doctorSubject);

        var recordWithoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));
        var formWithoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Trasladar?residenteId={residentId}"));
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        var granted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "RESIDENT_TRANSFER", ["conceder"] = "true",
        }))).Content.ReadAsStringAsync());
        var recordWithPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));
        var page = await nurse.GetStringAsync($"/Enfermeria/Trasladar?residenteId={residentId}");
        var moved = WebUtility.HtmlDecode(await (await nurse.PostAsync("/Enfermeria/Trasladar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId,
            ["Form.UnidadOrigenId"] = ExtractValue(page, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.UnidadDestinoId"] = destinationId.ToString(),
        }))).Content.ReadAsStringAsync());
        var doctorRecord = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/Residente?residenteId={residentId}"));
        var nurseRecordAfter = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));

        Assert.DoesNotContain($"/Enfermeria/Trasladar?residenteId={residentId}", recordWithoutPermission);
        Assert.Contains("No tienes permiso para trasladar residentes.", formWithoutPermission);
        Assert.DoesNotContain("Trasladar residente", formWithoutPermission);
        Assert.Contains("Trasladar a un residente de unidad, habitación o plaza", granted);
        Assert.Contains($"/Enfermeria/Trasladar?residenteId={residentId}", recordWithPermission);
        Assert.Contains("Planta traslado enfermería", WebUtility.HtmlDecode(page));
        Assert.Contains("Residente trasladado.", moved);
        Assert.Contains("Se canceló el borrador de basal", moved);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.traslados_residente WHERE residente_id = @residentId AND trasladado_por_perfil = 'ENFERMERIA' AND trasladado_por_cuenta_id = @nurseAccount",
            new { residentId, nurseAccount }));
        Assert.Contains("Tu borrador de basal de este residente se canceló por un traslado de unidad el", doctorRecord);
        Assert.DoesNotContain("se canceló por un traslado de unidad", nurseRecordAfter);
        Assert.DoesNotContain("Residente trasladado.", doctorRecord);
    }

    [Fact]
    public async Task UnidadesUbicacionesOPermisoIlegibles_AltaTrasladoYReactivacion_LoDicen_YNoOfrecenGuardar_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Unidades Ilegibles");
        var dischargedId = await CreateResidentAsync(admin, seed, "Residente Baja Unidades Ilegibles");
        var dischargePage = await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={dischargedId}");
        await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(dischargePage, "__RequestVerificationToken"), ["Form.ResidenteId"] = dischargedId,
            ["Form.OperacionId"] = ExtractValue(dischargePage, "Form.OperacionId"), ["Form.Motivo"] = "TrasladoOtroCentro",
        }));
        var nurseSubject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), a.id, a.centro_id, p.codigo, SYSUTCDATETIME(), a.cuenta_id
              FROM dbo.ambitos_perfil a JOIN dbo.cuentas c ON c.id = a.cuenta_id
             CROSS JOIN (VALUES ('RESIDENT_TRANSFER'), ('RESIDENT_IDENTITY_CREATE')) p(codigo)
             WHERE c.sujeto_externo = @nurseSubject
            """, new { nurseSubject });

        var withoutUnits = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListUnitsAsync))));
        var withoutLocations = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<ILocationOptionsDirectory>(services, nameof(ILocationOptionsDirectory.ListAsync))));
        var withoutPermissions = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListPermissionsAsync))));

        static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> host, string subject)
        {
            var client = host.CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }

        static async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        const string unitsError = "No se han podido cargar las unidades. Vuelve a intentarlo.";
        const string locationsError = "No se han podido cargar las ubicaciones disponibles. Vuelve a intentarlo.";
        var screens = new[]
        {
            (Subject: seed.ExternalSubject, Url: "/Residents/Create", Submit: "Dar de alta</button>"),
            (Subject: seed.ExternalSubject, Url: $"/Administracion/Trasladar?residenteId={residentId}", Submit: "Trasladar</button>"),
            (Subject: seed.ExternalSubject, Url: $"/Administracion/Reactivar?residenteId={dischargedId}", Submit: "Reactivar</button>"),
            (Subject: nurseSubject, Url: "/Residents/Create", Submit: "Dar de alta</button>"),
            (Subject: nurseSubject, Url: $"/Enfermeria/Trasladar?residenteId={residentId}", Submit: "Trasladar</button>"),
        };
        foreach (var (subject, url, submit) in screens)
        {
            var readable = await PageAsync(await LoginAsync(subject), url);
            Assert.Contains(submit, readable);
            Assert.DoesNotContain(unitsError, readable);
            Assert.DoesNotContain(locationsError, readable);

            var noUnits = await PageAsync(await SignInAsync(withoutUnits, subject), url);
            Assert.Contains(unitsError, noUnits);
            Assert.DoesNotContain("no tiene ninguna unidad", noUnits);
            Assert.DoesNotContain(submit, noUnits);

            var noLocations = await PageAsync(await SignInAsync(withoutLocations, subject), url);
            Assert.Contains(locationsError, noLocations);
            Assert.DoesNotContain(submit, noLocations);
        }

        // Un alta que vuelve con errores y sin las unidades conserva lo escrito, sin ofrecer guardar.
        var adminWithoutUnits = await SignInAsync(withoutUnits, seed.ExternalSubject);
        var tokenPage = await adminWithoutUnits.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        var posted = WebUtility.HtmlDecode(await (await adminWithoutUnits.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(tokenPage, "__RequestVerificationToken"), ["NombreVisible"] = "Nombre ya escrito",
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Nombre ya escrito", posted);
        Assert.Contains(unitsError, posted);
        Assert.DoesNotContain("Dar de alta</button>", posted);

        // Sin poder comprobar el permiso no se dice que no se tenga.
        var nurseWithoutPermissions = await SignInAsync(withoutPermissions, nurseSubject);
        var admission = await PageAsync(nurseWithoutPermissions, "/Residents/Create");
        Assert.Contains("No se ha podido comprobar si puedes dar de alta residentes. Vuelve a intentarlo.", admission);
        Assert.DoesNotContain("no tiene permiso para dar de alta", admission);
        Assert.DoesNotContain("Dar de alta</button>", admission);
        var transfer = await PageAsync(nurseWithoutPermissions, $"/Enfermeria/Trasladar?residenteId={residentId}");
        Assert.Contains("No se ha podido comprobar si puedes trasladar residentes. Vuelve a intentarlo.", transfer);
        Assert.DoesNotContain("No tienes permiso para trasladar residentes.", transfer);
    }

    [Fact]
    public async Task UnidadesDeQuienGestionaIlegibles_UsuariosEquiposVinculacionesYPlanificacion_LoDicen_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        await GrantUnitAsync(seed, "Planta para conceder");
        var nurseSubject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListUnitsAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();

        const string error = "No se han podido cargar las unidades. Vuelve a intentarlo.";
        var profileUrl = $"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}";
        var screens = new[]
        {
            (Url: "/Administracion/NuevoUsuario", Offered: "Dar de alta</button>", Error: error),
            (Url: "/Administracion/NuevoEquipo", Offered: "Crear equipo</button>", Error: error),
            (Url: $"/Administracion/ConcederPerfil?cuentaId={nurseAccount}", Offered: "Conceder perfil</button>", Error: error),
            (Url: profileUrl, Offered: "Conceder unidad</button>", Error: "No se han podido cargar tus unidades, así que ahora no se pueden conceder ni revocar. Vuelve a intentarlo."),
            (Url: "/Administracion/Vinculaciones", Offered: "Crear la hoja</button>", Error: error),
            (Url: "/Administracion/Planificacion", Offered: "Todas las de mi ámbito", Error: error),
        };
        foreach (var screen in screens)
        {
            var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(screen.Url));
            Assert.Contains(screen.Offered, readable);
            Assert.DoesNotContain(screen.Error, readable);

            var unread = WebUtility.HtmlDecode(await failing.GetStringAsync(screen.Url));
            Assert.Contains(screen.Error, unread);
            Assert.DoesNotContain(screen.Offered, unread);
            Assert.DoesNotContain("Tu ámbito no tiene", unread);
        }

        // Un alta que vuelve con errores y sin las unidades conserva lo escrito, sin ofrecer guardar.
        var token = ExtractValue(await failing.GetStringAsync(profileUrl), "__RequestVerificationToken");
        foreach (var (action, field, offered) in new[] { ("NuevoUsuario", "Form.NombreVisible", "Dar de alta</button>"), ("NuevoEquipo", "Form.Nombre", "Crear equipo</button>") })
        {
            var posted = WebUtility.HtmlDecode(await (await failing.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = token, [field] = "Nombre ya escrito",
            }))).Content.ReadAsStringAsync());
            Assert.Contains("Nombre ya escrito", posted);
            Assert.Contains(error, posted);
            Assert.DoesNotContain(offered, posted);
        }

        // El filtro de unidad pedido se mantiene aunque no se pueda enseñar la lista.
        var filtered = await failing.GetStringAsync($"/Administracion/Planificacion?unidad={seed.UnitId}");
        Assert.Equal(seed.UnitId.ToString(), ExtractValue(filtered, "unidad"));
        const string kept = "Se mantiene el filtro de la unidad que habías elegido.";
        Assert.Contains(kept, WebUtility.HtmlDecode(filtered));
        Assert.DoesNotContain(kept, WebUtility.HtmlDecode(await failing.GetStringAsync("/Administracion/Planificacion")));
    }

    [Fact]
    public async Task Planificacion_EnsenaLosNombresDelEquipo_YSiNoSePuedeLeerLoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = 'Nuria Ficticia' WHERE sujeto_externo = @nurseSubject", new { nurseSubject });
        var nurseAccount = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject });

        async Task PostAsync(string formPage, string action, Dictionary<string, string> fields)
        {
            var page = await admin.GetStringAsync(formPage);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            fields["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId");
            (await admin.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        await PostAsync("/Administracion/NuevoTurno", "NuevoTurno", new() { ["Form.Nombre"] = "Turno con nombres", ["Form.Inicio"] = "07:00", ["Form.Fin"] = "15:00" });
        await PostAsync("/Administracion/NuevoEquipo", "NuevoEquipo", new() { ["Form.Nombre"] = "Equipo con nombres", ["Form.UnidadId"] = seed.UnitId.ToString() });
        var teamId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.equipos WHERE centro_id = @CenterId", new { seed.CenterId });
        var shiftId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.turnos_catalogo WHERE centro_id = @CenterId AND nombre_visible = 'Turno con nombres'", new { seed.CenterId });
        await PostAsync($"/Administracion/MiembrosEquipo?equipoId={teamId}", "MiembroEquipo", new()
        {
            ["equipoId"] = teamId.ToString(), ["cuentaId"] = nurseAccount.ToString(), ["anadir"] = "true",
        });
        var day = CenterTime.Today.AddDays(1);
        await PostAsync("/Administracion/PlanificarTurno", "PlanificarTurno", new()
        {
            ["Form.EquipoId"] = teamId.ToString(), ["Form.TurnoId"] = shiftId.ToString(), ["Form.Desde"] = day.ToString("yyyy-MM-dd"),
            ["Form.Hasta"] = day.ToString("yyyy-MM-dd"), ["Form.Dias"] = day.DayOfWeek.ToString(),
        });
        // El mismo equipo en una fecha pasada, que la pantalla no deja planificar.
        await connection.ExecuteAsync("""
            INSERT INTO dbo.planificacion_turnos (id, centro_id, unidad_id, equipo_id, turno_id, fecha, lote_id, creado_en, creado_por_cuenta_id)
            SELECT NEWID(), centro_id, unidad_id, equipo_id, turno_id, @past, NEWID(), creado_en, creado_por_cuenta_id
              FROM dbo.planificacion_turnos WHERE equipo_id = @teamId;
            """, new { teamId, past = CenterTime.Today.AddDays(-10).ToDateTime(TimeOnly.MinValue) });
        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<ISchedulePlanDirectory>(services, nameof(ISchedulePlanDirectory.ListScheduleAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, seed.ExternalSubject)).EnsureSuccessStatusCode();

        var readable = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Planificacion"));
        var past = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/Planificacion?desde={CenterTime.Today.AddDays(-14):yyyy-MM-dd}"));
        var unread = WebUtility.HtmlDecode(await (await failing.GetAsync("/Administracion/Planificacion")).Content.ReadAsStringAsync());

        Assert.Equal(2, Regex.Matches(readable, "\\(1 miembro\\)</span>").Count); // La lista del móvil y la tabla.
        Assert.Equal(2, Regex.Matches(readable, ">Nuria Ficticia</div>").Count);
        // En una fecha pasada sale el equipo, pero no quiénes: los miembros pueden haber cambiado.
        Assert.Equal(2, Regex.Matches(past, "\\(1 miembro\\)</span>").Count);
        Assert.DoesNotContain("Nuria Ficticia", past);
        // Si la lectura falla, ni «nada planificado» ni un equipo sin nadie: la pantalla dice que no se ha podido.
        Assert.DoesNotContain("No hay nada planificado", unread);
        Assert.DoesNotContain("Equipo con nombres", unread);
        Assert.Contains("No se ha podido completar la operación.", unread);
    }

    [Fact]
    public async Task MisTurnos_ApagadoNoAbre_EncendidoEnsenaLosDeSuEquipo_YSiNoSePuedeLeerLoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        const string link = "href=\"/MisTurnos\"";
        async Task<string> ReadAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await (await client.GetAsync(url)).Content.ReadAsStringAsync());
        HttpClient Failing(string method) => _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IStaffScheduleStore>(services, method))).CreateClient();
        async Task<string> SwitchAsync(params (string Key, string Value)[] fields)
        {
            var page = await admin.GetStringAsync("/Administracion/TurnosPersonal");
            var form = fields.ToDictionary(f => f.Key, f => f.Value);
            form["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            form["version"] = ExtractValue(page, "version");
            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/TurnosPersonal", new FormUrlEncodedContent(form))).Content.ReadAsStringAsync());
        }

        // Apagado: ni acceso en el inicio ni dirección que abra.
        Assert.DoesNotContain(link, await ReadAsync(nurse, "/Enfermeria"));
        var closed = await ReadAsync(nurse, "/MisTurnos");
        Assert.Contains("Tu centro no tiene activado «Mis turnos».", closed);
        Assert.DoesNotContain("<h1 class=\"h3 d-flex align-items-center gap-2\">", closed);

        // Encender exige la confirmación; quien no es Administración no llega al ajuste.
        Assert.Contains("Ahora está desactivado.", await SwitchAsync(("encender", "true")));
        Assert.DoesNotContain("Turnos que ve el personal", await ReadAsync(nurse, "/Administracion/TurnosPersonal"));
        Assert.Contains("Ahora está activado.", await SwitchAsync(("encender", "true"), ("informado", "true")));

        Assert.Contains(link, await ReadAsync(nurse, "/Enfermeria"));
        Assert.Contains("No estás en ningún equipo.", await ReadAsync(nurse, "/MisTurnos"));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var today = CenterTime.Today.ToDateTime(TimeOnly.MinValue);
        var teamId = Guid.NewGuid();
        await connection.ExecuteAsync("""
            DECLARE @nurse UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject);
            INSERT INTO dbo.equipos (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            VALUES (@teamId, @CenterId, @UnitId, N'Equipo propio', 'ACTIVE', SYSUTCDATETIME(), @nurse);
            INSERT INTO dbo.equipos_miembros (id, centro_id, equipo_id, cuenta_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @CenterId, @teamId, @nurse, SYSUTCDATETIME(), @nurse);
            """, new { seed.CenterId, seed.UnitId, teamId, nurseSubject });
        Assert.Contains("No hay nada planificado para tus equipos en las próximas cuatro semanas.", await ReadAsync(nurse, "/MisTurnos"));

        await connection.ExecuteAsync("""
            DECLARE @shift UNIQUEIDENTIFIER = NEWID(), @nurse UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject);
            INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
            VALUES (@shift, @CenterId, N'Noche larga', '22:00', '06:00', 'ACTIVE', SYSUTCDATETIME(), @nurse);
            INSERT INTO dbo.planificacion_turnos (id, centro_id, unidad_id, equipo_id, turno_id, fecha, lote_id, conflicto_justificacion, creado_en, creado_por_cuenta_id)
            VALUES (NEWID(), @CenterId, @UnitId, @teamId, @shift, @today, NEWID(), N'Baja de una compañera', SYSUTCDATETIME(), @nurse);
            """, new { seed.CenterId, seed.UnitId, teamId, nurseSubject, today });
        var mine = await ReadAsync(nurse, "/MisTurnos");
        Assert.Contains("Noche larga, de 22:00 a 06:00 (termina al día siguiente)", mine);
        Assert.DoesNotContain("(en curso)", mine);
        await connection.ExecuteAsync("""
            DECLARE @shift UNIQUEIDENTIFIER = NEWID(), @nurse UNIQUEIDENTIFIER = (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject);
            INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
            VALUES (@shift, @CenterId, N'Guardia de ayer', '23:59', '23:59', 'ACTIVE', SYSUTCDATETIME(), @nurse);
            INSERT INTO dbo.planificacion_turnos (id, centro_id, unidad_id, equipo_id, turno_id, fecha, lote_id, creado_en, creado_por_cuenta_id)
            VALUES (NEWID(), @CenterId, @UnitId, @teamId, @shift, @yesterday, NEWID(), SYSUTCDATETIME(), @nurse);
            """, new { seed.CenterId, seed.UnitId, teamId, nurseSubject, yesterday = today.AddDays(-1) });
        var night = await ReadAsync(nurse, "/MisTurnos");
        Assert.Contains("Desde ayer, ", night);
        Assert.Contains("(en curso)", night);
        Assert.Contains("Equipo propio", mine);
        Assert.Contains("Equipo ahora: Sin nombre", mine);
        Assert.Contains("puede cambiar. Si tienes dudas, pregunta a tu centro.", mine);
        Assert.DoesNotContain("Baja de una compañera", mine);
        Assert.DoesNotContain("olapamiento", mine);
        // La cabecera de la aplicación enseña a cada persona su propio identificador si no tiene nombre; la página, nunca.
        Assert.DoesNotContain(nurseSubject, mine[mine.IndexOf("<h1", StringComparison.Ordinal)..]);

        // Si no se puede leer, se dice: ni «ningún equipo» ni «nada planificado», y el acceso del inicio no desaparece.
        var unreadShifts = Failing(nameof(IStaffScheduleStore.ListMineAsync));
        (await SesionTests.PostLoginAsync(unreadShifts, nurseSubject)).EnsureSuccessStatusCode();
        var unread = await ReadAsync(unreadShifts, "/MisTurnos");
        Assert.Contains("No se han podido cargar tus turnos. Vuelve a intentarlo.", unread);
        Assert.DoesNotContain("No estás en ningún equipo", unread);
        Assert.DoesNotContain("No hay nada planificado", unread);
        var unreadState = Failing(nameof(IStaffScheduleStore.ReadStateAsync));
        (await SesionTests.PostLoginAsync(unreadState, nurseSubject)).EnsureSuccessStatusCode();
        Assert.Contains(link, await ReadAsync(unreadState, "/Enfermeria"));
        var unreadAdmin = Failing(nameof(IStaffScheduleStore.ReadStateAsync));
        (await SesionTests.PostLoginAsync(unreadAdmin, seed.ExternalSubject)).EnsureSuccessStatusCode();
        var unreadSetting = await ReadAsync(unreadAdmin, "/Administracion/TurnosPersonal");
        Assert.Contains("No se ha podido cargar si está activado. Vuelve a intentarlo.", unreadSetting);
        Assert.DoesNotContain("Ahora está desactivado.", unreadSetting);
        Assert.DoesNotContain("name=\"encender\"", unreadSetting);

        // Administración llega al ajuste desde la planificación, y al poner o cambiar un nombre se le avisa de que lo verá el personal.
        Assert.Contains("href=\"/Administracion/TurnosPersonal\"", await ReadAsync(admin, "/Administracion/Planificacion"));
        var shiftId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.turnos_catalogo WHERE centro_id = @CenterId AND nombre_visible = N'Noche larga'", new { seed.CenterId });
        foreach (var naming in new[] { "NuevoEquipo", "NuevoTurno", $"NombreEquipo?equipoId={teamId}", $"NombreTurno?turnoId={shiftId}" })
        {
            Assert.Contains("este nombre lo ve el personal del equipo: no escribas nombres de personas ni motivos.", await ReadAsync(admin, $"/Administracion/{naming}"));
        }

        // Apagar vuelve a cerrar la pantalla.
        Assert.Contains("Ahora está desactivado.", await SwitchAsync(("encender", "false")));
        Assert.Contains("Tu centro no tiene activado «Mis turnos».", await ReadAsync(nurse, "/MisTurnos"));
    }

    /// <summary>Script 0148: Administración marca los turnos del día y el cierre del Auxiliar pasa a contar por turno; quien termina de anotar con su turno ya acabado
    /// puede cerrar el inmediatamente anterior. Los turnos se colocan según la hora a la que corre la prueba (el que empezó a la hora en punto de ahora se llama
    /// «Mañana»; el siguiente, «Tarde», y el anterior, «Noche»), para que valga a cualquier hora.</summary>
    [Fact]
    public async Task TurnosDelDia_AdministracionLosMarca_ElAuxiliarCierraPorTurno_TambienElAnterior_YSiNoSePuedenLeerLoDice_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var first = await CreateResidentAsync(admin, seed, "A Turno Funcional");
        var second = await CreateResidentAsync(admin, seed, "B Turno Funcional");
        var auxiliarSubject = await GrantAuxiliarAsync(seed, first, second);
        var auxiliar = await LoginAsync(auxiliarSubject);
        async Task<string> ReadAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await (await client.GetAsync(url)).Content.ReadAsStringAsync());
        async Task<HttpClient> FailingAsync<T>(string method, string subject) where T : class
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<T>(services, method))).CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }

        async Task<HttpClient> BothFailingAsync()
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                FailMethod<IDayShiftStore>(services, nameof(IDayShiftStore.ReadAsync));
                FailMethod<IAssignedResidentDirectory>(services, nameof(IAssignedResidentDirectory.ListAsync));
            })).CreateClient();
            (await SesionTests.PostLoginAsync(client, auxiliarSubject)).EnsureSuccessStatusCode();
            return client;
        }

        const string unreadText = "No se han podido cargar los turnos del día. Vuelve a intentarlo.";
        const string settingUrl = "/Administracion/TurnosDelDia";

        // Sin turnos del día todo sigue por día, y la pantalla de Administración lo dice. Solo Administración llega a ella.
        var byDay = await ReadAsync(auxiliar, "/Auxiliar");
        Assert.Equal(2, Regex.Count(byDay, "Cierre cotidiano: Pendiente"));
        Assert.DoesNotContain("Turno en curso", byDay);
        Assert.DoesNotContain("turnoId=", byDay);
        Assert.Contains($"href=\"{settingUrl}\"", await ReadAsync(admin, "/Administracion/Turnos"));
        var empty = await ReadAsync(admin, settingUrl);
        Assert.Contains("Ahora el centro cierra una vez al día.", empty);
        Assert.Contains("El centro no tiene turnos activos.", empty);
        Assert.DoesNotContain("Marca los turnos del día", await ReadAsync(auxiliar, settingUrl));

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var hour = CenterTime.Now.Hour;
        TimeSpan At(int offset) => TimeSpan.FromHours((hour + offset) % 24);
        var (morning, afternoon, night) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        foreach (var (id, name, start, end) in new[] { (morning, "Mañana", At(0), At(8)), (afternoon, "Tarde", At(8), At(16)), (night, "Noche", At(16), At(0)) })
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
                VALUES (@id, @CenterId, @name, @start, @end, 'ACTIVE', SYSUTCDATETIME(), (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @ExternalSubject))
                """, new { id, seed.CenterId, name, start, end, seed.ExternalSubject });
        }

        async Task<string> MarkAsync(params Guid[] marked)
        {
            var page = await admin.GetStringAsync(settingUrl);
            var form = new List<KeyValuePair<string, string>>
            {
                new("__RequestVerificationToken", ExtractValue(page, "__RequestVerificationToken")), new("version", ExtractValue(page, "version")),
            };
            form.AddRange(marked.Select(id => new KeyValuePair<string, string>("marcados", id.ToString())));
            return WebUtility.HtmlDecode(await (await admin.PostAsync(settingUrl, new FormUrlEncodedContent(form))).Content.ReadAsStringAsync());
        }

        // Dos de los tres dejan un hueco: no se guarda. Con los tres, el cierre pasa a ir por turno.
        var gap = await MarkAsync(morning, afternoon);
        Assert.Contains("Los turnos del día tienen que estar activos y cubrir las 24 horas sin pisarse", gap);
        Assert.Contains("Ahora el centro cierra una vez al día.", gap);
        var marked = await MarkAsync(morning, afternoon, night);
        Assert.Contains("Guardado: el personal auxiliar cierra ahora una vez por turno.", marked);
        Assert.Contains("Ahora el cierre va por turno:", marked);
        Assert.Equal(3, Regex.Count(marked, "name=\"marcados\"[^>]* checked"));

        // Un turno del día no se inactiva desde «Turnos del centro»: antes hay que cambiar los turnos del día.
        var catalog = await admin.GetStringAsync("/Administracion/Turnos");
        Assert.Contains("Este turno es uno de los turnos del día.", await PostFormPageAsync(
            admin, "/Administracion/EstadoTurno", catalog, new() { ["turnoId"] = night.ToString(), ["activo"] = "false" }));

        // El Auxiliar ve en qué turno está, y cada residente, pendiente en ese turno.
        var list = await ReadAsync(auxiliar, "/Auxiliar");
        Assert.Contains("Turno en curso: <strong>Mañana</strong>.", list);
        Assert.Contains("Cerrar el turno anterior (Noche)", list);
        Assert.Equal(2, Regex.Count(list, "Turno de mañana: pendiente"));
        Assert.DoesNotContain("Cierre cotidiano:", list);
        // El turno elegido viaja en el enlace: la ficha no cambia de turno sin decirlo aunque el reloj pase a otro entre la lista y la ficha.
        string LinkTo(string page, string screen, string resident) => Regex.Match(page, $@"/Auxiliar/{screen}\?residenteId={resident}[^""]*").Value;
        Assert.StartsWith($"/Auxiliar/Registro?residenteId={first}&turnoId={morning}&turnoFecha=", LinkTo(list, "Registro", first));

        // Cierra a la primera persona: queda cerrada en el turno en curso y la otra sigue pendiente.
        var record = await ReadAsync(auxiliar, $"/Auxiliar/Registro?residenteId={first}");
        Assert.Equal(morning.ToString(), ExtractValue(record, "turnoId"));
        Assert.DoesNotContain("Estás cerrando el turno anterior", record);
        var closed = await PostFormPageAsync(auxiliar, "/Auxiliar/SinCambios", record, new()
        {
            ["residenteId"] = first, ["operacionId"] = ExtractValue(record, "operacionId"), ["turnoId"] = ExtractValue(record, "turnoId"), ["turnoFecha"] = ExtractValue(record, "turnoFecha"),
        });
        Assert.Contains("Cierre registrado: sin cambios.", closed);
        Assert.Equal(1, Regex.Count(closed, "Turno de mañana: cerrado"));
        Assert.Equal(1, Regex.Count(closed, "Turno de mañana: pendiente"));
        Assert.Contains("Turno de mañana ya cerrado", await ReadAsync(auxiliar, $"/Auxiliar/Registro?residenteId={first}"));

        // El turno anterior es otro: en él nadie está cerrado, y lo que se registre desde ahí se apunta a ese turno.
        var previous = await ReadAsync(auxiliar, "/Auxiliar?anterior=true");
        Assert.Contains("Estás cerrando el turno anterior: <strong>Noche</strong>", previous);
        Assert.Contains("Volver al turno en curso (Mañana)", previous);
        Assert.Equal(2, Regex.Count(previous, "Turno de noche: pendiente"));
        Assert.StartsWith($"/Auxiliar/Registro?residenteId={second}&turnoId={night}&turnoFecha=", LinkTo(previous, "Registro", second));
        var late = await ReadAsync(auxiliar, LinkTo(previous, "Registro", second));
        Assert.Contains("Estás cerrando el turno anterior: <strong>Noche</strong>", late);
        Assert.Equal(night.ToString(), ExtractValue(late, "TurnoId"));
        var lateClosed = await PostFormPageAsync(auxiliar, "/Auxiliar/NoValorable", late, new()
        {
            ["ResidenteId"] = second, ["OperacionId"] = ExtractValue(late, "OperacionId"), ["Motivo"] = "Dormía (prueba funcional).",
            ["TurnoId"] = ExtractValue(late, "TurnoId"), ["TurnoFecha"] = ExtractValue(late, "TurnoFecha"),
        });
        // La lista vuelve enseñando el turno anterior, para que la tarjeta no diga «pendiente» debajo de «Cierre registrado».
        Assert.Contains("Cierre registrado: turno marcado como no valorable.", lateClosed);
        Assert.Contains("Estás cerrando el turno anterior", lateClosed);
        Assert.Equal(1, Regex.Count(lateClosed, "Turno de noche: cerrado"));

        // Un cambio del turno anterior: las dos pantallas lo recuerdan y el cambio queda apuntado a ese turno.
        var changeLink = LinkTo(await ReadAsync(auxiliar, LinkTo(previous, "Registro", first)), "RegistrarCambio", first);
        Assert.StartsWith($"/Auxiliar/RegistrarCambio?residenteId={first}&turnoId={night}&turnoFecha=", changeLink);
        var change = await ReadAsync(auxiliar, changeLink);
        Assert.Contains("Estás cerrando el turno anterior, no el que está en curso.", change);
        var changeFields = new Dictionary<string, string>
        {
            ["ResidenteId"] = first, ["OperacionId"] = ExtractValue(change, "OperacionId"), ["Temperatura"] = "38.5", ["__Invariant"] = "Temperatura", ["Clasificacion"] = "Ordinario",
            ["TurnoId"] = ExtractValue(change, "TurnoId"), ["TurnoFecha"] = ExtractValue(change, "TurnoFecha"), ["Anterior"] = ExtractValue(change, "Anterior"),
        };
        var confirm = await PostFormPageAsync(auxiliar, "/Auxiliar/RegistrarCambio", change, new(changeFields));
        Assert.Contains("Confirmar cambio", confirm);
        Assert.Contains("Estás cerrando el turno anterior, no el que está en curso.", confirm);
        Assert.Equal(night.ToString(), ExtractValue(confirm, "TurnoId"));
        var sent = await PostFormPageAsync(auxiliar, "/Auxiliar/ConfirmarCambio", confirm, new(changeFields));
        Assert.Contains("Cambio registrado: enviado a la bandeja ordinaria de Enfermería.", sent);
        Assert.Equal(2, Regex.Count(sent, "Turno de noche: cerrado"));
        Assert.Equal(night, await connection.ExecuteScalarAsync<Guid?>(
            "SELECT turno_id FROM dbo.cierres_cotidianos_residente WHERE residente_id = @first AND tipo_codigo = 'CAMBIO_ENVIADO'", new { first }));

        // En el turno en curso, la segunda persona sigue pendiente.
        var current = await ReadAsync(auxiliar, "/Auxiliar");
        Assert.Equal(1, Regex.Count(current, "Turno de mañana: cerrado"));
        Assert.Equal(1, Regex.Count(current, "Turno de mañana: pendiente"));

        // Una pantalla que se quedó abierta más de un turno ya no vale: lo dice y no guarda nada.
        var closures = await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE centro_id = @CenterId", new { seed.CenterId });
        var stale = await PostFormPageAsync(auxiliar, "/Auxiliar/SinCambios", record, new()
        {
            ["residenteId"] = second, ["operacionId"] = Guid.NewGuid().ToString(), ["turnoId"] = afternoon.ToString(), ["turnoFecha"] = ExtractValue(record, "turnoFecha"),
        });
        Assert.Contains("No se ha guardado: el turno ha cambiado desde que abriste la pantalla.", stale);
        Task<int> ClosuresAsync() => connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE centro_id = @CenterId", new { seed.CenterId });
        Assert.Equal(closures, await ClosuresAsync());

        // Un enlace a ese turno, que ya no es ni el que está en curso ni el anterior, vuelve a la lista y lo dice.
        var today = ExtractValue(record, "turnoFecha");
        foreach (var screen in new[] { "Registro", "RegistrarCambio" })
        {
            var gone = await auxiliar.GetAsync($"/Auxiliar/{screen}?residenteId={second}&turnoId={afternoon}&turnoFecha={today}");
            Assert.Equal("/Auxiliar", gone.RequestMessage!.RequestUri!.AbsolutePath);
            Assert.Contains("Ese turno ya no se puede cerrar", WebUtility.HtmlDecode(await gone.Content.ReadAsStringAsync()));
        }

        // «No valorable» con el turno caducado no pierde el motivo: la ficha vuelve a salir, en el turno en curso, con el motivo escrito. Sin motivo, lo pide.
        var staleReason = await PostFormPageAsync(auxiliar, "/Auxiliar/NoValorable", record, new()
        {
            ["ResidenteId"] = second, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "No estaba (prueba funcional).", ["TurnoId"] = afternoon.ToString(), ["TurnoFecha"] = today,
        });
        Assert.Contains("El motivo sigue escrito: si lo marcas otra vez, se apunta al turno en curso.", staleReason);
        Assert.Contains(">No estaba (prueba funcional).</textarea>", staleReason);
        Assert.Equal(morning.ToString(), ExtractValue(staleReason, "TurnoId"));
        // El motivo puede ser un dato de salud: la ficha sale en la propia respuesta, sin redirigir con él en una cookie, y no aparece en la ficha de otra persona.
        var staleResponse = await auxiliar.PostAsync("/Auxiliar/NoValorable", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(record, "__RequestVerificationToken"), ["ResidenteId"] = second, ["OperacionId"] = Guid.NewGuid().ToString(),
            ["Motivo"] = "No estaba (prueba funcional).", ["TurnoId"] = afternoon.ToString(), ["TurnoFecha"] = today,
        }));
        Assert.Equal("/Auxiliar/NoValorable", staleResponse.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.False(staleResponse.Headers.TryGetValues("Set-Cookie", out var cookies) && cookies.Any(c => c.Contains("TempData") && !c.Contains("expires=Thu, 01 Jan 1970")));
        Assert.DoesNotContain("No estaba (prueba funcional).", await ReadAsync(auxiliar, $"/Auxiliar/Registro?residenteId={first}"));
        Assert.Contains("Indica un motivo para marcar el turno como no valorable.", await PostFormPageAsync(auxiliar, "/Auxiliar/NoValorable", record, new()
        {
            ["ResidenteId"] = second, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "", ["TurnoId"] = morning.ToString(), ["TurnoFecha"] = today,
        }));

        // «Registrar cambio» tampoco pierde lo escrito: la confirmación vuelve a salir apuntada al turno en curso, y basta confirmarla otra vez.
        var staleFields = new Dictionary<string, string>(changeFields)
        {
            ["ResidenteId"] = second, ["OperacionId"] = Guid.NewGuid().ToString(), ["TurnoId"] = afternoon.ToString(), ["TurnoFecha"] = today,
            ["AreaTexto[ESTADO_CONCIENCIA]"] = "Más dormida de lo habitual (prueba funcional).",
        };
        var kept = await PostFormPageAsync(auxiliar, "/Auxiliar/ConfirmarCambio", confirm, new(staleFields));
        Assert.Contains("Lo que has escrito sigue aquí: si lo confirmas otra vez, se apunta al turno en curso (Mañana).", kept);
        Assert.Contains("Más dormida de lo habitual (prueba funcional).", kept);
        Assert.DoesNotContain("Estás cerrando el turno anterior", kept);
        Assert.Equal(morning.ToString(), ExtractValue(kept, "TurnoId"));
        Assert.Equal(today, ExtractValue(kept, "TurnoFecha"));
        Assert.Equal(closures, await ClosuresAsync());
        staleFields["TurnoId"] = ExtractValue(kept, "TurnoId");
        staleFields["Anterior"] = ExtractValue(kept, "Anterior");
        Assert.Contains("Cambio registrado: enviado a la bandeja ordinaria de Enfermería.", await PostFormPageAsync(auxiliar, "/Auxiliar/ConfirmarCambio", kept, new(staleFields)));
        Assert.Equal(morning, await connection.ExecuteScalarAsync<Guid?>(
            "SELECT turno_id FROM dbo.cierres_cotidianos_residente WHERE residente_id = @second AND tipo_codigo = 'CAMBIO_ENVIADO'", new { second }));

        // Solo Administración cambia los turnos del día, también si el formulario se envía a mano.
        await PostFormPageAsync(auxiliar, settingUrl, record, new() { ["version"] = "1" });
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT MAX(numero) FROM dbo.turnos_del_dia_centro WHERE centro_id = @CenterId", new { seed.CenterId }));

        // Si no se pueden leer los turnos del día, «Mis residentes» lo dice: ni cerrado ni pendiente, ni «no tienes residentes», y no se llega a ningún cierre.
        // Los residentes sí salen, y cada uno abre solo su estado basal (Orlando, 2027-01-02).
        var unread = await FailingAsync<IDayShiftStore>(nameof(IDayShiftStore.ReadAsync), auxiliarSubject);
        var unreadList = await ReadAsync(unread, "/Auxiliar");
        Assert.Contains(unreadText, unreadList);
        Assert.DoesNotMatch("(?i): pendiente|: cerrado|Cierre cotidiano|Turno en curso|No tienes residentes", unreadList);
        Assert.DoesNotContain("/Auxiliar/Registro", unreadList);
        foreach (var resident in new[] { first, second })
        {
            Assert.Contains($"href=\"/Auxiliar/Basal?residenteId={resident}\"", unreadList);
            var basal = await unread.GetAsync($"/Auxiliar/Basal?residenteId={resident}");
            Assert.Equal("/Auxiliar/Basal", basal.RequestMessage!.RequestUri!.AbsolutePath);
        }
        Assert.Contains("Mientras tanto no se ve quién está cerrado ni se puede cerrar o registrar un cambio.", unreadList);
        Assert.DoesNotContain("Mientras tanto no se ve", await ReadAsync(auxiliar, "/Auxiliar"));
        // Si además falla la lista, no se ofrece nada ni se dice que no haya residentes.
        var nothing = await ReadAsync(await BothFailingAsync(), "/Auxiliar");
        Assert.Contains(unreadText, nothing);
        Assert.DoesNotMatch("No tienes residentes|Mientras tanto no se ve|/Auxiliar/Basal", nothing);
        foreach (var screen in new[] { "Registro", "RegistrarCambio" })
        {
            var bounced = await unread.GetAsync($"/Auxiliar/{screen}?residenteId={first}");
            Assert.Equal("/Auxiliar", bounced.RequestMessage!.RequestUri!.AbsolutePath);
            Assert.DoesNotMatch("Confirmar sin cambios|Marcar no valorable", await bounced.Content.ReadAsStringAsync());
        }

        // Administración tampoco puede cambiarlos sin leerlos: ni los turnos del día ni el catálogo.
        foreach (var unreadAdmin in new[]
        {
            await FailingAsync<IDayShiftStore>(nameof(IDayShiftStore.ReadAsync), seed.ExternalSubject),
            await FailingAsync<ISchedulingDirectory>(nameof(ISchedulingDirectory.ListShiftsAsync), seed.ExternalSubject),
        })
        {
            var unreadSetting = await ReadAsync(unreadAdmin, settingUrl);
            Assert.Contains(unreadText, unreadSetting);
            Assert.DoesNotMatch("name=\"marcados\"|Ahora el centro cierra|Ahora el cierre va por turno|El centro no tiene turnos activos", unreadSetting);
        }

        // Al quitarlos todos el centro vuelve a cerrar por día: lo cerrado hoy cuenta, fuera del turno que fuera.
        Assert.Contains("Guardado: el centro cierra ahora una vez al día.", await MarkAsync());
        var backByDay = await ReadAsync(auxiliar, "/Auxiliar");
        Assert.Equal(2, Regex.Count(backByDay, "Cierre cotidiano: Cerrado hoy"));
        Assert.DoesNotContain("Turno en curso", backByDay);
        Assert.Contains("Turno ya cerrado hoy", await ReadAsync(auxiliar, $"/Auxiliar/Registro?residenteId={second}"));
    }

    /// <summary>Las unidades de Centro de Día cierran por día aunque el centro tenga turnos del día (script 0148): a quien solo tiene residentes de Centro de Día no se
    /// le habla de turnos, y a quien los tiene de los dos tipos, solo para los de residencia.</summary>
    [Fact]
    public async Task TurnosDelDia_ConUnidadesDeCentroDeDia_SoloSeHablaDeTurnoParaLasDeResidencia_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var day = seed with { UnitId = Guid.NewGuid() };
        await connection.ExecuteAsync("""
            INSERT INTO dbo.servicios_centro_constancia
                (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, N'CENTRO_DE_DIA', 1, 1, N'PETICION_CENTRO', N'CENTRO_DE_DIA-0001', N'CORREO', DATEADD(MINUTE, -5, SYSUTCDATETIME()), cuenta_id, N'PLATAFORMA', SYSUTCDATETIME()
              FROM dbo.ambitos_perfil WHERE id = @profileScopeId;
            INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'CENTRO_DE_DIA');
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@unitId, @centerId, @code, N'Sala de día (ficticia)', 'ACTIVE', SYSUTCDATETIME(), N'CENTRO_DE_DIA');
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), id, centro_id, @unitId, SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE id = @profileScopeId
            """, new { centerId = day.CenterId, unitId = day.UnitId, code = $"FUNC-DIA-{day.UnitId:N}"[..30], profileScopeId = day.ProfileScopeId });
        var admin = await LoginAsync(seed.ExternalSubject);
        var resident = await CreateResidentAsync(admin, seed, "A Residencia Turno");
        var dayResident = await CreateResidentAsync(admin, day, "B Dia Turno");
        async Task<string> ReadAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await (await client.GetAsync(url)).Content.ReadAsStringAsync());

        var hour = CenterTime.Now.Hour;
        TimeSpan At(int offset) => TimeSpan.FromHours((hour + offset) % 24);
        (Guid Id, string Name, TimeSpan Start, TimeSpan End)[] shifts = [(Guid.NewGuid(), "Mañana", At(0), At(8)), (Guid.NewGuid(), "Tarde", At(8), At(16)), (Guid.NewGuid(), "Noche", At(16), At(0))];
        foreach (var (id, name, start, end) in shifts)
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
                VALUES (@id, @CenterId, @name, @start, @end, 'ACTIVE', SYSUTCDATETIME(), (SELECT id FROM dbo.cuentas WHERE sujeto_externo = @ExternalSubject))
                """, new { id, seed.CenterId, name, start, end, seed.ExternalSubject });
        }
        const string settingUrl = "/Administracion/TurnosDelDia";
        var setting = await admin.GetStringAsync(settingUrl);
        var form = new List<KeyValuePair<string, string>>
        {
            new("__RequestVerificationToken", ExtractValue(setting, "__RequestVerificationToken")), new("version", ExtractValue(setting, "version")),
        };
        form.AddRange(shifts.Select(shift => new KeyValuePair<string, string>("marcados", shift.Id.ToString())));
        // Con los dos servicios, el aviso de guardado dice lo que pasa en cada uno.
        Assert.Contains(
            "Guardado: el personal auxiliar cierra ahora una vez por turno. Las unidades de Centro de Día siguen cerrando una vez al día.",
            WebUtility.HtmlDecode(await (await admin.PostAsync(settingUrl, new FormUrlEncodedContent(form))).Content.ReadAsStringAsync()));

        // Solo Centro de Día: ni «Turno en curso» ni «turno anterior», aunque se pida a mano; la tarjeta y la ficha siguen por día y el cierre no lleva turno.
        var dayOnly = await LoginAsync(await GrantAuxiliarAsync(day, dayResident));
        foreach (var url in new[] { "/Auxiliar", "/Auxiliar?anterior=true" })
        {
            var page = await ReadAsync(dayOnly, url);
            Assert.Contains("Cierre cotidiano: Pendiente", page);
            Assert.DoesNotMatch("Turno en curso|turno anterior|Turno de |turnoId=", page);
        }
        var dayRecord = await ReadAsync(dayOnly, $"/Auxiliar/Registro?residenteId={dayResident}");
        Assert.DoesNotMatch("name=\"turnoId\"|name=\"TurnoId\"|turnoId=|turno anterior", dayRecord);
        var dayClosed = await PostFormPageAsync(dayOnly, "/Auxiliar/SinCambios", dayRecord, new() { ["residenteId"] = dayResident, ["operacionId"] = ExtractValue(dayRecord, "operacionId") });
        Assert.Contains("Cierre cotidiano: Cerrado hoy", dayClosed);
        Assert.Null(await connection.ExecuteScalarAsync<Guid?>("SELECT turno_id FROM dbo.cierres_cotidianos_residente WHERE residente_id = @dayResident", new { dayResident }));

        // De los dos tipos: se habla de turno, la persona de residencia va por turno y la de Centro de Día sigue por día, ya cerrada hoy mire el turno que mire.
        var bothSubject = await GrantAuxiliarAsync(seed, resident, dayResident);
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), scope.id, scope.centro_id, @unitId, SYSUTCDATETIME(), scope.cuenta_id
              FROM dbo.ambitos_perfil scope JOIN dbo.cuentas account ON account.id = scope.cuenta_id
             WHERE account.sujeto_externo = @bothSubject
            """, new { unitId = day.UnitId, bothSubject });
        var both = await LoginAsync(bothSubject);
        var mixed = await ReadAsync(both, "/Auxiliar");
        Assert.Contains("Turno en curso: <strong>Mañana</strong>.", mixed);
        Assert.Contains("Turno de mañana: pendiente", mixed);
        Assert.Contains("Cierre cotidiano: Cerrado hoy", mixed);
        Assert.Contains($"/Auxiliar/Registro?residenteId={resident}&turnoId={shifts[0].Id}", mixed);
        Assert.Contains($"/Auxiliar/Registro?residenteId={dayResident}\"", mixed);
        var mixedPrevious = await ReadAsync(both, "/Auxiliar?anterior=true");
        Assert.Contains("A quien está en una unidad de Centro de Día se le cierra el día, como siempre.", mixedPrevious);
        Assert.Contains("Turno de noche: pendiente", mixedPrevious);
        Assert.Contains("Cierre cotidiano: Cerrado hoy", mixedPrevious);

        // Un cambio en la unidad de Centro de Día tampoco lleva turno, aunque el formulario lo mande.
        var dayChange = await ReadAsync(both, $"/Auxiliar/RegistrarCambio?residenteId={dayResident}");
        var current = await ReadAsync(both, $"/Auxiliar/Registro?residenteId={resident}");
        var fields = new Dictionary<string, string>
        {
            ["ResidenteId"] = dayResident, ["OperacionId"] = ExtractValue(dayChange, "OperacionId"), ["Temperatura"] = "38.5", ["__Invariant"] = "Temperatura", ["Clasificacion"] = "Ordinario",
            ["TurnoId"] = ExtractValue(current, "turnoId"), ["TurnoFecha"] = ExtractValue(current, "turnoFecha"),
        };
        var dayConfirm = await PostFormPageAsync(both, "/Auxiliar/RegistrarCambio", dayChange, new(fields));
        Assert.Contains("Cambio registrado: enviado a la bandeja ordinaria de Enfermería.", await PostFormPageAsync(both, "/Auxiliar/ConfirmarCambio", dayConfirm, new(fields)));
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @dayResident AND turno_id IS NOT NULL", new { dayResident }));
    }

    [Theory]
    [InlineData("Auxiliar")]
    [InlineData("Medicina")]
    public async Task MisTurnos_EnElInicioDeAuxiliarYDeMedicina_SaleSoloConElCentroEncendido(string profile)
    {
        var seed = await SeedAsync();
        var subject = await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var newSubject = $"functional-mt-{Guid.NewGuid():N}"[..28];
        await connection.ExecuteAsync("""
            DECLARE @account UNIQUEIDENTIFIER = NEWID(), @scope UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@account, @newSubject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scope, @account, @CenterId, @code, 'ACTIVE', SYSUTCDATETIME(), @account);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @scope, @CenterId, @UnitId, SYSUTCDATETIME(), @account);
            """, new { newSubject, seed.CenterId, seed.UnitId, code = profile.ToUpperInvariant() });
        var client = await LoginAsync(newSubject);
        const string link = "href=\"/MisTurnos\"";

        Assert.DoesNotContain(link, await client.GetStringAsync($"/{profile}"));
        await connection.ExecuteAsync("""
            INSERT INTO dbo.turnos_personal_centro (id, centro_id, numero, activa, confirma_informado, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), @CenterId, 1, 1, 1, id, 'ADMINISTRACION', SYSUTCDATETIME() FROM dbo.cuentas WHERE sujeto_externo = @subject
            """, new { seed.CenterId, subject });

        Assert.Contains(link, await client.GetStringAsync($"/{profile}"));
        Assert.Contains("No estás en ningún equipo.", WebUtility.HtmlDecode(await client.GetStringAsync("/MisTurnos")));
    }

    [Fact]
    public async Task ListasIlegibles_MiembrosAsignablesPlanificarYZonas_NoParecenVacias_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        await CreateResidentAsync(admin, seed, "Residente Listas Ilegibles");
        var auxiliarySubject = await GrantAuxiliarAsync(seed);
        await GrantNursingAsync(seed);
        var platformSubject = $"functional-plat-{Guid.NewGuid().ToString("N")[..12]}";
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @accountId UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @platformSubject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '5F3A1C00-0000-4000-8000-000000000001', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId);
            """, new { platformSubject });
        var (auxiliaryAccount, auxiliaryScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @auxiliarySubject", new { auxiliarySubject });

        async Task CreateAsync(string action, Dictionary<string, string> fields)
        {
            var page = await admin.GetStringAsync($"/Administracion/{action}");
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            fields["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId");
            (await admin.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        await CreateAsync("NuevoTurno", new() { ["Form.Nombre"] = "Turno ilegible", ["Form.Inicio"] = "07:00", ["Form.Fin"] = "15:00" });
        await CreateAsync("NuevoEquipo", new() { ["Form.Nombre"] = "Equipo ilegible", ["Form.UnidadId"] = seed.UnitId.ToString() });
        var teamId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.equipos WHERE centro_id = @CenterId", new { seed.CenterId });

        async Task<HttpClient> FailingAsync(string subject, Action<IServiceCollection> failure)
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(failure)).CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }

        var platform = await LoginAsync(platformSubject);
        var zoneCenterUrl = $"/Plataforma/Centro?centroId={seed.CenterId}";
        // El catálogo de zonas se registra con una fábrica: se envuelve a mano.
        Action<IServiceCollection> withoutZones = services => services.AddScoped(provider =>
        {
            var proxy = DispatchProxy.Create<ICenterTimeZoneDirectory, FailingMethod>();
            var settings = (FailingMethod)(object)proxy;
            settings.Target = provider.GetRequiredService<SqlCenterTimeZones>();
            settings.Method = nameof(ICenterTimeZoneDirectory.ListCatalogAsync);
            return proxy;
        });
        var screens = new (string Subject, HttpClient Readable, Action<IServiceCollection> Failure, string Url, string Offered, string Error, string Empty)[]
        {
            (seed.ExternalSubject, admin, services => FailMethod<ISchedulingDirectory>(services, nameof(ISchedulingDirectory.ListEligibleMembersAsync)),
                $"/Administracion/MiembrosEquipo?equipoId={teamId}", "Añadir</button>",
                "No se han podido cargar las cuentas que se pueden añadir. Vuelve a intentarlo.", "No hay más cuentas que se puedan añadir"),
            (seed.ExternalSubject, admin, services => FailMethod<IProfessionalAccountDirectory>(services, nameof(IProfessionalAccountDirectory.ListAssignableResidentsAsync)),
                $"/Administracion/PerfilUsuario?cuentaId={auxiliaryAccount}&ambitoId={auxiliaryScope}", "Asignar</button>",
                "No se han podido cargar los residentes que se pueden asignar. Vuelve a intentarlo.", "No hay más residentes de sus unidades"),
            (seed.ExternalSubject, admin, services => FailMethod<ISchedulingDirectory>(services, nameof(ISchedulingDirectory.ListShiftsAsync)),
                "/Administracion/PlanificarTurno", "Planificar</button>", "No se han podido cargar los turnos. Vuelve a intentarlo.", "Hacen falta al menos un"),
            (seed.ExternalSubject, admin, services => FailMethod<ISchedulingDirectory>(services, nameof(ISchedulingDirectory.ListTeamsAsync)),
                "/Administracion/PlanificarTurno", "Planificar</button>", "No se han podido cargar los equipos. Vuelve a intentarlo.", "Hacen falta al menos un"),
            (platformSubject, platform, withoutZones, "/Plataforma/NuevoCentro", "Crear centro</button>",
                "No se han podido cargar las zonas horarias. Vuelve a intentarlo.", "No hay otra zona disponible"),
            (platformSubject, platform, withoutZones, zoneCenterUrl, "Cambiar la zona horaria</button>",
                "No se han podido cargar las zonas horarias. Vuelve a intentarlo.", "No hay otra zona disponible"),
        };
        foreach (var screen in screens)
        {
            var readable = WebUtility.HtmlDecode(await screen.Readable.GetStringAsync(screen.Url));
            Assert.Contains(screen.Offered, readable);
            Assert.DoesNotContain(screen.Error, readable);

            var unread = WebUtility.HtmlDecode(await (await FailingAsync(screen.Subject, screen.Failure)).GetStringAsync(screen.Url));
            Assert.Contains(screen.Error, unread);
            Assert.DoesNotContain(screen.Empty, unread);
            Assert.DoesNotContain(screen.Offered, unread);
        }

        // Una lista ilegible y la otra vacía (un centro sin equipos): se avisa y se puede salir.
        var empty = await SeedAsync();
        var oneUnread = WebUtility.HtmlDecode(await (await FailingAsync(empty.ExternalSubject,
            services => FailMethod<ISchedulingDirectory>(services, nameof(ISchedulingDirectory.ListShiftsAsync)))).GetStringAsync("/Administracion/PlanificarTurno"));
        Assert.Contains("No se han podido cargar los turnos. Vuelve a intentarlo.", oneUnread);
        Assert.Contains(">Cancelar</a>", oneUnread);
        Assert.DoesNotContain("Hacen falta al menos un", oneUnread);

        // Una planificación que vuelve con errores y sin los turnos conserva lo escrito, sin ofrecer planificar.
        var withoutShifts = await FailingAsync(seed.ExternalSubject, services => FailMethod<ISchedulingDirectory>(services, nameof(ISchedulingDirectory.ListShiftsAsync)));
        var token = ExtractValue(await withoutShifts.GetStringAsync($"/Administracion/MiembrosEquipo?equipoId={teamId}"), "__RequestVerificationToken");
        var posted = WebUtility.HtmlDecode(await (await withoutShifts.PostAsync("/Administracion/PlanificarTurno", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Form.Saltar"] = "Festivos ya escritos",
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Festivos ya escritos", posted);
        Assert.Contains("No se han podido cargar los turnos. Vuelve a intentarlo.", posted);
        Assert.DoesNotContain("Planificar</button>", posted);
    }

    [Fact]
    public async Task CitasExternasIlegibles_ListaCalendarioResidentesYAjustesDeFamilia_LoDicen_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Fuera Ilegible");

        async Task<HttpClient> FailingAsync<T>(string method) where T : class
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<T>(services, method))).CreateClient();
            (await SesionTests.PostLoginAsync(client, seed.ExternalSubject)).EnsureSuccessStatusCode();
            return client;
        }

        static async Task<string> PageAsync(HttpClient client, string url) => WebUtility.HtmlDecode(await client.GetStringAsync(url));

        // La lista y el calendario: se vuelve al Inicio, que lo dice una vez.
        const string appointmentsError = "No se han podido cargar las citas externas. Vuelve a intentarlo.";
        var withoutList = await FailingAsync<IExternalAppointmentRepository>(nameof(IExternalAppointmentRepository.ListAsync));
        foreach (var url in new[] { "/CitasExternas", "/CitasExternas/Mes", "/CitasExternas/Semana" })
        {
            Assert.DoesNotContain(appointmentsError, await PageAsync(admin, url));
            Assert.Contains(appointmentsError, await PageAsync(withoutList, url));
        }
        Assert.DoesNotContain(appointmentsError, await PageAsync(withoutList, "/"));
        // El aviso de lo que se intentaba no se queda pendiente para otra pantalla: sale junto al de la lista.
        var nurseSubject = await GrantNursingAsync(seed);
        var nurseWithoutList = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IExternalAppointmentRepository>(services, nameof(IExternalAppointmentRepository.ListAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(nurseWithoutList, nurseSubject)).EnsureSuccessStatusCode();
        var refused = await PageAsync(nurseWithoutList, "/CitasExternas/Nueva");
        Assert.Contains("pídeselo a Administración. " + appointmentsError, refused);

        // Los residentes: ni se ofrece registrar ni una lista filtrada pasa por la de todos.
        const string residentsError = "No se han podido cargar los residentes. Vuelve a intentarlo.";
        const string register = "Registrar la cita</button>";
        var withoutResidents = await FailingAsync<IAdministracionResidentDirectory>(nameof(IAdministracionResidentDirectory.ListAsync));
        foreach (var url in new[] { "/CitasExternas/Nueva", $"/CitasExternas/Nueva?residenteId={residentId}" })
        {
            Assert.Contains(register, await PageAsync(admin, url));
            var page = await PageAsync(withoutResidents, url);
            Assert.Contains(residentsError, page);
            Assert.DoesNotContain(register, page);
            Assert.DoesNotContain("Elige un residente", page);
            Assert.DoesNotContain("Revisa que sea la persona correcta", page);
        }
        var filtered = await PageAsync(withoutResidents, $"/CitasExternas?residenteId={residentId}");
        Assert.Contains("No se ha podido cargar el nombre del residente. La lista sigue filtrada por esa persona. Vuelve a intentarlo.", filtered);
        var token = ExtractValue(await withoutResidents.GetStringAsync("/CitasExternas/AjustesFamilia"), "__RequestVerificationToken");
        var posted = WebUtility.HtmlDecode(await (await withoutResidents.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, ["Form.ResidenteId"] = residentId, ["Form.Lugar"] = "Lugar ya escrito",
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Lugar ya escrito", posted);
        Assert.Contains(residentsError, posted);
        Assert.DoesNotContain(register, posted);

        // Ajustes para la familia: los avisos por correo, también cuando la pantalla vuelve por no marcar las confirmaciones.
        const string mailHeading = "Avisos por correo de las citas externas";
        const string mailError = "No se han podido cargar los avisos por correo de las citas externas. Vuelve a intentarlo.";
        var settingsToken = ExtractValue(await admin.GetStringAsync("/CitasExternas/AjustesFamilia"), "__RequestVerificationToken");
        var rejected = WebUtility.HtmlDecode(await (await admin.PostAsync("/CitasExternas/AjustesFamilia", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = settingsToken, ["version"] = "0", ["encender"] = "true",
        }))).Content.ReadAsStringAsync());
        Assert.Contains("tienes que marcar las tres confirmaciones", rejected);
        Assert.Contains(mailHeading, rejected);
        Assert.DoesNotContain(mailError, rejected);
        var withoutMail = await PageAsync(
            await FailingAsync<IExternalAppointmentFamilySettings>(nameof(IExternalAppointmentFamilySettings.ReadMailAsync)), "/CitasExternas/AjustesFamilia");
        Assert.Contains(mailHeading, withoutMail);
        Assert.Contains(mailError, withoutMail);
        Assert.DoesNotContain("Los avisos por correo están apagados", withoutMail);

        // Las personas de la familia de un residente.
        const string membersError = "No se han podido cargar las personas de la familia. Vuelve a intentarlo.";
        var familyUrl = $"/CitasExternas/FamiliaResidente?residenteId={residentId}";
        Assert.DoesNotContain(membersError, await PageAsync(admin, familyUrl));
        var withoutMembers = await PageAsync(
            await FailingAsync<IExternalAppointmentFamilySettings>(nameof(IExternalAppointmentFamilySettings.ListFamilyMembersAsync)), familyUrl);
        Assert.Contains(membersError, withoutMembers);
        Assert.DoesNotContain("no tiene familiares con vínculo vigente", withoutMembers);
    }

    [Fact]
    public async Task PlataformaEInvitacionIlegibles_VencimientosCentroYAcceso_NoDesaparecen_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Acceso Ilegible");
        var nurseSubject = await GrantNursingAsync(seed);
        var platformSubject = $"functional-plat-{Guid.NewGuid().ToString("N")[..12]}";
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            DECLARE @accountId UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @platformSubject, 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @accountId, '5F3A1C00-0000-4000-8000-000000000001', 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId);
            """, new { platformSubject });
        var nurseAccount = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject });
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var portalPage = await admin.GetStringAsync(authorizationUrl);
        (await admin.PostAsync("/Administracion/AccesoPortalFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(portalPage, "__RequestVerificationToken"), ["residenteId"] = residentId,
            ["vinculoId"] = linkId.ToString(), ["usuario"] = $"familia-{Guid.NewGuid():N}"[..20],
        }))).EnsureSuccessStatusCode();

        async Task<string> FailingPageAsync(string subject, Action<IServiceCollection> failure, string url)
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(failure)).CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return WebUtility.HtmlDecode(await client.GetStringAsync(url));
        }

        // Los puertos de la zona y del tipo de servicio se registran con una fábrica: se envuelven a mano.
        static Action<IServiceCollection> Wrapped<TPort, TImplementation>(string method) where TPort : class where TImplementation : class, TPort =>
            services => services.AddScoped(provider =>
            {
                var proxy = DispatchProxy.Create<TPort, FailingMethod>();
                var settings = (FailingMethod)(object)proxy;
                settings.Target = provider.GetRequiredService<TImplementation>();
                settings.Method = method;
                return proxy;
            });

        var platform = await LoginAsync(platformSubject);
        var centerUrl = $"/Plataforma/Centro?centroId={seed.CenterId}";
        var screens = new (HttpClient Readable, string Subject, Action<IServiceCollection> Failure, string Url, string Error, string Offered)[]
        {
            (platform, platformSubject, services => FailMethod<ICenterModuleRepository>(services, nameof(ICenterModuleRepository.ListExpiringAsync)),
                "/Plataforma", "No se han podido comprobar los módulos que vencen. Vuelve a intentarlo.", "Nuevo centro"),
            (platform, platformSubject, services => FailMethod<ICenterModuleRepository>(services, nameof(ICenterModuleRepository.ListChangesAsync)),
                centerUrl, "No se han podido cargar los módulos opcionales. Vuelve a intentarlo.", "Vigente desde"),
            (platform, platformSubject, Wrapped<ICenterTimeZoneRepository, SqlCenterTimeZones>(nameof(ICenterTimeZoneRepository.GetAsync)),
                centerUrl, "No se ha podido cargar la zona horaria. Vuelve a intentarlo.", "Zona actual:"),
            (platform, platformSubject, Wrapped<ICenterServiceTypeRepository, SqlCenterServiceTypes>(nameof(ICenterServiceTypeRepository.GetAsync)),
                centerUrl, "No se ha podido cargar el tipo de servicio. Vuelve a intentarlo.", "Tipo actual:"),
            (admin, seed.ExternalSubject, services => FailMethod<IAccessInvitationRepository>(services, nameof(IAccessInvitationRepository.FindStatusAsync)),
                $"/Administracion/Usuario?cuentaId={nurseAccount}", "No se ha podido cargar el acceso de esta cuenta. Vuelve a intentarlo.", "Crear invitación de"),
            (admin, seed.ExternalSubject, services => FailMethod<IAccessInvitationRepository>(services, nameof(IAccessInvitationRepository.FindStatusAsync)),
                authorizationUrl, "No se ha podido cargar el acceso de esta cuenta. Vuelve a intentarlo.", "Crear invitación de"),
        };
        foreach (var screen in screens)
        {
            var readable = WebUtility.HtmlDecode(await screen.Readable.GetStringAsync(screen.Url));
            Assert.Contains(screen.Offered, readable);
            Assert.DoesNotContain(screen.Error, readable);

            var unread = await FailingPageAsync(screen.Subject, screen.Failure, screen.Url);
            Assert.Contains(screen.Error, unread);
            if (screen.Url != "/Plataforma")
            {
                Assert.DoesNotContain(screen.Offered, unread);
            }
        }

        // Si no se puede leer el centro, se vuelve a la lista diciéndolo.
        var list = await FailingPageAsync(platformSubject,
            services => FailMethod<IPlatformCenterDirectory>(services, nameof(IPlatformCenterDirectory.FindAsync)), centerUrl);
        Assert.Contains("No se ha podido cargar el centro. Vuelve a intentarlo.", list);
        // Sin el perfil de Plataforma no se habla de vencimientos sin leer: se dice que no hay acceso.
        var denied = WebUtility.HtmlDecode(await (await admin.GetAsync("/Plataforma")).Content.ReadAsStringAsync());
        Assert.DoesNotContain("No se han podido comprobar los módulos que vencen", denied);
    }

    [Fact]
    public async Task PortalFamiliar_SiNoSePuedenLeerLasCitasFuera_NiLaListaNiElMesNiLaFicha_DicenQueNoHayNiQueNadieSeEncarga_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Citas Fuera Ilegibles");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];

        async Task PostAsync(string action, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(await admin.GetStringAsync(authorizationUrl), "__RequestVerificationToken");
            (await admin.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        await PostAsync("AccesoPortalFamiliar", new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync("AutorizacionFamiliar", new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        foreach (var (method, path) in new[]
                 {
                     (nameof(IFamilyExternalAppointments.ListAsync), ""), (nameof(IFamilyExternalAppointments.ListAsync), "/Mes"),
                     (nameof(IFamilyExternalAppointments.FindAsync), $"/{Guid.NewGuid()}"),
                 })
        {
            var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => FailMethod<IFamilyExternalAppointments>(services, method))).CreateClient();
            (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
            var response = await failing.GetAsync($"/Familia/Residente/{linkId}/CitasFuera{path}");
            var unread = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Contains("No hemos podido cargar la información", unread);
            Assert.Contains("Esto no significa que no haya novedades", unread);
            Assert.DoesNotContain("No hay citas", unread);
            Assert.DoesNotContain("Me encargo yo", unread);
        }
    }

    [Fact]
    public async Task PortalFamiliar_SiNoSePuedeComprobarSiHayCitasFuera_LoDiceConUnAvisoNeutro_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Portal Fuera Ilegible");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId = Guid.Parse(residentId) });
        var authorizationUrl = $"/Administracion/AutorizacionFamiliar?residenteId={residentId}&vinculoId={linkId}";
        var subject = $"familia-{Guid.NewGuid():N}"[..20];

        async Task PostAsync(string action, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(await admin.GetStringAsync(authorizationUrl), "__RequestVerificationToken");
            (await admin.PostAsync($"/Administracion/{action}", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
        }

        await PostAsync("AccesoPortalFamiliar", new() { ["residenteId"] = residentId, ["vinculoId"] = linkId.ToString(), ["usuario"] = subject });
        foreach (var (change, expected) in new[] { ("Abrir", 0), ("Activar", 1) })
        {
            await PostAsync("AutorizacionFamiliar", new()
            {
                ["Form.ResidenteId"] = residentId, ["Form.VinculoId"] = linkId.ToString(), ["Form.CambiosEsperados"] = expected.ToString(), ["Form.Cambio"] = change,
            });
        }

        const string error = "No se ha podido comprobar si hay citas fuera del centro. Vuelve a intentarlo.";
        var url = $"/Familia/Residente/{linkId}";
        var readable = WebUtility.HtmlDecode(await (await LoginAsync(subject)).GetStringAsync(url));
        Assert.Contains("Citas con el equipo asistencial", readable);
        Assert.DoesNotContain(error, readable);

        var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IFamilyExternalAppointments>(services, nameof(IFamilyExternalAppointments.IsAvailableAsync)))).CreateClient();
        (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
        var unread = WebUtility.HtmlDecode(await failing.GetStringAsync(url));
        Assert.Contains("Citas con el equipo asistencial", unread);
        Assert.Contains(error, unread);
        Assert.DoesNotContain("CitasFuera", unread);
        Assert.DoesNotContain("/CitasFuera", unread);
    }

    [Fact]
    public async Task ListasDeResidentes_SinPoderLeerLosServiciosDelAmbito_AvisanQuePuedeFaltarElFiltroServicio_YSiguenMostrandoLaLista_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        await CreateResidentAsync(admin, seed, "Residente Filtro Servicio Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var doctorSubject = await GrantMedicineAsync(seed);
        const string error = "No se han podido comprobar los servicios de tu ámbito, así que puede faltar el filtro «Servicio». Vuelve a intentarlo.";

        foreach (var (subject, url) in new[] { (seed.ExternalSubject, "/Administracion/Residentes"), (nurseSubject, "/Enfermeria/Residentes"), (doctorSubject, "/Medicina/Residentes") })
        {
            var readable = _factory.WithWebHostBuilder(builder => { }).CreateClient();
            (await SesionTests.PostLoginAsync(readable, subject)).EnsureSuccessStatusCode();
            var ok = WebUtility.HtmlDecode(await readable.GetStringAsync(url));
            Assert.DoesNotContain(error, ok);

            var failing = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListUnitsAsync)))).CreateClient();
            (await SesionTests.PostLoginAsync(failing, subject)).EnsureSuccessStatusCode();
            var unread = WebUtility.HtmlDecode(await failing.GetStringAsync(url));
            Assert.Contains(error, unread);
            Assert.Contains("Residente Filtro Servicio Funcional", unread);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ListasPorUrgencia_DicenElServicioDeLaUnidadDeCadaFila_SoloConLosDosEnElAmbito_AunSinPoderLeerLasUnidades_ConLaAppEntera(bool twoServices)
    {
        var seed = await SeedAsync();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        // Con los dos servicios, los episodios van en la unidad de Centro de Día: la etiqueta de la fila no puede salir de suponer Residencia.
        var work = seed;
        if (twoServices)
        {
            work = seed with { UnitId = Guid.NewGuid() };
            await connection.ExecuteAsync("""
                INSERT INTO dbo.servicios_centro_constancia
                    (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), centro_id, N'CENTRO_DE_DIA', 1, 1, N'PETICION_CENTRO', N'CENTRO_DE_DIA-0001', N'CORREO', DATEADD(MINUTE, -5, SYSUTCDATETIME()), cuenta_id, N'PLATAFORMA', SYSUTCDATETIME()
                  FROM dbo.ambitos_perfil WHERE id = @profileScopeId;
                INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'CENTRO_DE_DIA');
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
                VALUES (@unitId, @centerId, @code, N'Sala de día (ficticia)', 'ACTIVE', SYSUTCDATETIME(), N'CENTRO_DE_DIA');
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), id, centro_id, @unitId, SYSUTCDATETIME(), cuenta_id FROM dbo.ambitos_perfil WHERE id = @profileScopeId
                """, new { centerId = work.CenterId, unitId = work.UnitId, code = $"FUNC-DIA-{work.UnitId:N}"[..30], profileScopeId = work.ProfileScopeId });
        }

        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(work);
        var doctorSubject = await GrantMedicineAsync(work);
        if (twoServices)
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), scope.id, scope.centro_id, @unitId, SYSUTCDATETIME(), scope.cuenta_id
                  FROM dbo.ambitos_perfil scope JOIN dbo.cuentas account ON account.id = scope.cuenta_id
                 WHERE account.sujeto_externo IN (@nurseSubject, @doctorSubject)
                """, new { unitId = seed.UnitId, nurseSubject, doctorSubject });
        }
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(doctorSubject);

        async Task<string> PostAsync(HttpClient client, string url, string getUrl, Dictionary<string, string> fields)
        {
            var page = await client.GetStringAsync(getUrl);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            if (fields.ContainsKey("OperacionId"))
            {
                fields["OperacionId"] = ExtractValue(page, "OperacionId");
            }
            var response = await client.PostAsync(url, new FormUrlEncodedContent(fields));
            response.EnsureSuccessStatusCode();
            return WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        }

        Task<int> RevisionAsync(Guid eventId) => connection.ExecuteScalarAsync<int>(
            "SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        async Task<Guid> RegisterAsync(string residentId, string classification)
        {
            await PostAsync(nurse, "/Enfermeria/RegistrarEvento", $"/Enfermeria/RegistrarEvento?residenteId={residentId}", new()
            {
                ["ResidenteId"] = residentId, ["OperacionId"] = "", ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = classification,
            });
            return await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        }

        async Task<Guid> AssessedAsync(string name)
        {
            var eventId = await RegisterAsync(await CreateResidentAsync(admin, work, name), "Ordinario");
            await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", $"/Enfermeria/DetalleCambio?eventoId={eventId}", new()
            {
                ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync(eventId)).ToString(),
            });
            await PostAsync(nurse, "/Enfermeria/Valoracion", $"/Enfermeria/Valoracion?eventoId={eventId}", new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(), ["Form.Hallazgos"] = "Febrícula.",
            });
            return eventId;
        }

        async Task<Guid> AssessedByMedicineAsync(string name)
        {
            var eventId = await AssessedAsync(name);
            await PostAsync(nurse, "/Enfermeria/Escalar", $"/Enfermeria/Escalar?eventoId={eventId}", new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(), ["Form.Motivo"] = "Persiste.",
            });
            await PostAsync(doctor, "/Medicina/EmpezarValoracion", $"/Medicina/Escalado?eventoId={eventId}", new()
            {
                ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync(eventId)).ToString(),
            });
            await PostAsync(doctor, "/Medicina/Valoracion", $"/Medicina/Valoracion?eventoId={eventId}", new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(), ["Form.HallazgosExploracion"] = "Sin foco.",
            });
            return eventId;
        }

        async Task<Guid> WithIndicationAsync(string name)
        {
            var eventId = await AssessedByMedicineAsync(name);
            await PostAsync(doctor, "/Medicina/Indicacion", $"/Medicina/Indicacion?eventoId={eventId}", new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync(eventId)).ToString(),
                ["Form.Texto"] = "Control de temperatura.", ["Form.Criterio"] = "Si sube, avisar.",
            });
            return eventId;
        }

        // Un episodio por lista.
        await RegisterAsync(await CreateResidentAsync(admin, work, "Fila Prioritaria"), "Prioritario");

        var escalated = await AssessedAsync("Fila Escalada");
        await PostAsync(nurse, "/Enfermeria/Escalar", $"/Enfermeria/Escalar?eventoId={escalated}", new()
        {
            ["Form.EventoId"] = escalated.ToString(), ["Form.Revision"] = (await RevisionAsync(escalated)).ToString(), ["Form.Motivo"] = "Persiste.",
        });

        var nursingFollowUp = await AssessedAsync("Fila Seguimiento Enfermeria");
        await PostAsync(nurse, "/Enfermeria/IniciarSeguimiento", $"/Enfermeria/IniciarSeguimiento?eventoId={nursingFollowUp}", new()
        {
            ["Form.EventoId"] = nursingFollowUp.ToString(), ["Form.Revision"] = (await RevisionAsync(nursingFollowUp)).ToString(),
            ["Form.Criterio"] = "Control mañana.",
        });

        var medicalFollowUp = await AssessedByMedicineAsync("Fila Seguimiento Medicina");
        await PostAsync(doctor, "/Medicina/IniciarSeguimiento", $"/Medicina/IniciarSeguimiento?eventoId={medicalFollowUp}", new()
        {
            ["Form.EventoId"] = medicalFollowUp.ToString(), ["Form.Revision"] = (await RevisionAsync(medicalFollowUp)).ToString(),
            ["Form.Criterio"] = "Control mañana.", ["Form.Objetivo"] = "Vigilar la febrícula.",
        });

        var protocol = await AssessedAsync("Fila Protocolo");
        await PostAsync(nurse, "/Enfermeria/ActivarProtocolo", $"/Enfermeria/ActivarProtocolo?eventoId={protocol}", new()
        {
            ["Form.EventoId"] = protocol.ToString(), ["Form.Revision"] = (await RevisionAsync(protocol)).ToString(),
        });

        var medicalProtocol = await AssessedByMedicineAsync("Fila Protocolo Medico");
        await PostAsync(doctor, "/Medicina/ActivarProtocolo", $"/Medicina/ActivarProtocolo?eventoId={medicalProtocol}", new()
        {
            ["Form.EventoId"] = medicalProtocol.ToString(), ["Form.Revision"] = (await RevisionAsync(medicalProtocol)).ToString(),
        });

        await WithIndicationAsync("Fila Indicacion Pendiente");
        var fulfilled = await WithIndicationAsync("Fila Para Cerrar");
        var indicationId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.indicaciones_medicas WHERE evento_id = @fulfilled", new { fulfilled });
        foreach (var done in new[] { null, "true" })
        {
            var fields = new Dictionary<string, string>
            {
                ["eventoId"] = fulfilled.ToString(), ["indicacionId"] = indicationId.ToString(),
                ["revision"] = (await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.indicaciones_medicas WHERE id = @indicationId", new { indicationId })).ToString(),
            };
            if (done is not null)
            {
                fields["realizada"] = done;
            }
            await PostAsync(nurse, "/Enfermeria/ProgresoIndicacion", "/Enfermeria/Indicaciones", fields);
        }

        var unitName = await connection.ExecuteScalarAsync<string>("SELECT nombre_visible FROM dbo.unidades WHERE id = @unitId", new { unitId = work.UnitId });
        var failingFactory = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            FailMethod<IProfileScopeDirectoryProvider>(services, nameof(IProfileScopeDirectoryProvider.ListUnitsAsync))));
        async Task<HttpClient> FailingAsync(string subject)
        {
            var client = failingFactory.CreateClient();
            (await SesionTests.PostLoginAsync(client, subject)).EnsureSuccessStatusCode();
            return client;
        }
        var unreadNurse = await FailingAsync(nurseSubject);
        var unreadDoctor = await FailingAsync(doctorSubject);

        // La cabecera ya dice los servicios del centro: lo que haya de más en una lista son etiquetas de fila.
        async Task<int> LabelsAsync(HttpClient client, string url) => Regex.Matches(await client.GetStringAsync(url), "data-tipo-servicio=").Count;

        // En «Residentes», todavía todas las personas son del mismo servicio: sin poder leer las unidades, la etiqueta no se puede perder.
        foreach (var (client, url) in new[]
        {
            (await FailingAsync(seed.ExternalSubject), "/Administracion/Residentes"), (unreadNurse, "/Enfermeria/Residentes"), (unreadDoctor, "/Medicina/Residentes"),
        })
        {
            var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));
            Assert.Contains("No se han podido comprobar los servicios de tu ámbito", page);
            Assert.Contains("Fila Prioritaria", page);
            Assert.True(twoServices == page.Contains("data-tipo-servicio=\"CENTRO_DE_DIA\""), url);
            Assert.True(twoServices || await LabelsAsync(client, url) == await LabelsAsync(client, url[..url.LastIndexOf('/')]), url);
        }

        const string residentialRow = "Fila Prioritaria de Residencia";
        if (twoServices)
        {
            await RegisterAsync(await CreateResidentAsync(admin, seed, residentialRow), "Prioritario");
        }

        string Label(string unit, string code) => $@"{Regex.Escape(unit)}\s*<span[^>]*data-tipo-servicio=""{code}""";
        foreach (var (nursing, medicine) in new[] { (nurse, doctor), (unreadNurse, unreadDoctor) })
        {
            foreach (var (client, url, row) in new[]
            {
                (nursing, "/Enfermeria/Prioritarios", "Fila Prioritaria"),
                (nursing, "/Enfermeria/Escalados", "Fila Escalada"),
                (nursing, "/Enfermeria/Seguimientos", "Fila Seguimiento Enfermeria"),
                (nursing, "/Enfermeria/Protocolos", "Fila Protocolo"),
                (nursing, "/Enfermeria/Indicaciones", "Fila Indicacion Pendiente"),
                (nursing, "/Enfermeria/ParaCerrar", "Fila Para Cerrar"),
                (medicine, "/Medicina/Escalados", "Fila Escalada"),
                (medicine, "/Medicina/Seguimientos", "Fila Seguimiento Medicina"),
                (medicine, "/Medicina/Protocolos", "Fila Protocolo Medico"),
                (medicine, "/Medicina/Indicaciones", "Fila Indicacion Pendiente"),
            })
            {
                var page = WebUtility.HtmlDecode(await client.GetStringAsync(url));
                Assert.True(page.Contains(row), $"{url}: falta la fila.");
                if (twoServices)
                {
                    Assert.True(Regex.IsMatch(page, Label(unitName!, "CENTRO_DE_DIA")), $"{url}: falta el servicio de la fila.");
                }
                else
                {
                    Assert.True(await LabelsAsync(client, url) == await LabelsAsync(client, url[..url.LastIndexOf('/')]), $"{url}: con un solo servicio no se etiqueta la fila.");
                }
            }

            if (twoServices)
            {
                // Cada fila dice el de su unidad, no uno para toda la lista.
                var priority = WebUtility.HtmlDecode(await nursing.GetStringAsync("/Enfermeria/Prioritarios"));
                Assert.Contains(residentialRow, priority);
                Assert.Matches(Label((await connection.ExecuteScalarAsync<string>(
                    "SELECT nombre_visible FROM dbo.unidades WHERE id = @unitId", new { unitId = seed.UnitId }))!, "RESIDENCIA"), priority);
            }
        }
    }

    [Fact]
    public async Task ListasDeAdministracionIlegibles_NoDicenQueNoHayaNadaNiEnsenanCeros_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);

        async Task<string> FailingPageAsync(Action<IServiceCollection> failure, string url)
        {
            var client = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(failure)).CreateClient();
            (await SesionTests.PostLoginAsync(client, seed.ExternalSubject)).EnsureSuccessStatusCode();
            return WebUtility.HtmlDecode(await client.GetStringAsync(url));
        }

        static Action<IServiceCollection> Failing<TPort>(string method) where TPort : class => services => FailMethod<TPort>(services, method);
        // Los puertos del ámbito y de los comunicados se registran con una fábrica: se envuelven a mano.
        static Action<IServiceCollection> Wrapped<TPort, TImplementation>(string method) where TPort : class where TImplementation : class, TPort =>
            services => services.AddScoped(provider =>
            {
                var proxy = DispatchProxy.Create<TPort, FailingMethod>();
                var settings = (FailingMethod)(object)proxy;
                settings.Target = provider.GetRequiredService<TImplementation>();
                settings.Method = method;
                return proxy;
            });

        var residents = Failing<IAdministracionResidentDirectory>(nameof(IAdministracionResidentDirectory.ListAsync));
        var accounts = Failing<IProfessionalAccountDirectory>(nameof(IProfessionalAccountDirectory.ListAsync));
        var screens = new (string Url, Action<IServiceCollection> Failure, string Error, string[] NotSaid)[]
        {
            ("/Administracion/Residentes", residents, "No se han podido cargar los residentes. Vuelve a intentarlo.", ["No hay residentes en tu ámbito."]),
            ("/Administracion/Residentes?atencion=SinContactoUrgente",
                Failing<IAdministracionResidentDirectory>(nameof(IAdministracionResidentDirectory.ListAttentionAsync)),
                "No se ha podido comprobar qué residentes requieren atención. Vuelve a intentarlo.", ["Ningún residente coincide", "No hay residentes en tu ámbito."]),
            ("/Administracion/Usuarios", accounts, "No se han podido cargar las cuentas. Vuelve a intentarlo.", ["No hay cuentas con perfil"]),
            ("/Administracion/Usuarios?invitacion=true", accounts, "No se han podido cargar las cuentas. Vuelve a intentarlo.", ["No hay ninguna invitación sin usar que puedas renovar."]),
            ("/Administracion/Usuarios?revisar=true", accounts, "No se han podido cargar las cuentas. Vuelve a intentarlo.", ["No hay ninguna cuenta que revisar."]),
            ("/Administracion/Bajas", Failing<IResidentStatusDirectory>(nameof(IResidentStatusDirectory.ListDischargedAsync)),
                "No se han podido cargar los residentes dados de baja. Vuelve a intentarlo.", ["No hay residentes dados de baja"]),
            ("/Administracion/SolicitudesCitas", Failing<IAppointmentRequestRepository>(nameof(IAppointmentRequestRepository.ListAsync)),
                "No se han podido cargar las solicitudes de cita. Vuelve a intentarlo.", ["No hay solicitudes"]),
            ("/Administracion/Exportar", Failing<IExchangeDirectory>(nameof(IExchangeDirectory.ListTemplatesAsync)),
                "No se han podido cargar las plantillas de exportación. Vuelve a intentarlo.", ["Aún no hay plantillas", "Analizar el fichero</button>"]),
            ("/Administracion/AmbitoCentro", Wrapped<IAdministrationScopeDirectory, SqlAdministrationScope>(nameof(IAdministrationScopeDirectory.IsPrincipalAsync)),
                "No se ha podido cargar el ámbito del centro. Vuelve a intentarlo.", ["trabaja solo sobre las unidades", "El centro no tiene unidades activas."]),
            ("/Administracion", residents, "No se ha podido cargar cuántos residentes hay. Vuelve a intentarlo.", ["residentes en tu ámbito</span>"]),
            ("/Administracion", accounts, "No se ha podido cargar cuántas cuentas hay. Vuelve a intentarlo.", ["cuentas con perfil en el centro</span>"]),
            ("/Administracion", Wrapped<IFamilyCommunicationDirectory, SqlFamilyCommunicationPublication>(nameof(IFamilyCommunicationDirectory.ListAsync)),
                "No se han podido cargar los comunicados a la familia.", ["Comunicados a la familia: 0 programados"]),
        };
        foreach (var screen in screens)
        {
            var readable = WebUtility.HtmlDecode(await admin.GetStringAsync(screen.Url));
            Assert.DoesNotContain(screen.Error, readable);

            var unread = await FailingPageAsync(screen.Failure, screen.Url);
            Assert.Contains(screen.Error, unread);
            Assert.All(screen.NotSaid, text => Assert.DoesNotContain(text, unread));
        }
    }

    [Fact]
    public async Task CitasExternas_AdministracionRegistra_EnfermeriaConPermiso_MedicinaSoloVe_AuxiliarNo_ConLaAppEntera()
    {
        // Citas externas, PR 2 (script 0101): Administración registra y cambia siempre; Enfermería, solo con el permiso EXTERNAL_APPOINTMENT_MANAGE que le da Administración; Medicina
        // las ve; una Auxiliar no entra. El aviso del inicio de Administración no lleva ni la especialidad ni el lugar. Las ayudas del DPO están junto a los campos y no hay
        // cuadros de texto largos. Nombres, lugares y motivos inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Cita Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId));
        var day = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(3).ToString("yyyy-MM-dd");
        var farDay = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(40).ToString("yyyy-MM-dd");

        async Task<(string Html, string? Id)> PostAsync(HttpClient client, string path, string formPath, Dictionary<string, string> fields)
        {
            var page = await client.GetStringAsync(formPath);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            var response = await client.PostAsync(path, new FormUrlEncodedContent(fields));
            var query = response.RequestMessage!.RequestUri!.PathAndQuery;
            return (WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()), Regex.Match(query, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value is { Length: > 0 } id ? id : null);
        }

        Dictionary<string, string> Fields(string date, string place = "Hospital de Prueba") => new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = date, ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = "CARDIOLOGIA", ["Form.Lugar"] = place,
            ["Form.TransporteModo"] = "SIN_DETERMINAR", ["Form.AcompananteModo"] = "SIN_DETERMINAR", ["Form.Visibilidad"] = "VISIBLE",
        };

        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        var form = WebUtility.HtmlDecode(await admin.GetStringAsync(nueva));
        var withoutType = await PostAsync(admin, "/CitasExternas/Nueva", nueva, new() { ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = day });
        var registered = await PostAsync(admin, "/CitasExternas/Nueva", nueva, Fields(day));
        var citaId = registered.Id;
        var adminHome = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion"));
        var nurseWithoutPermission = WebUtility.HtmlDecode(await nurse.GetStringAsync(nueva));
        var nurseList = WebUtility.HtmlDecode(await nurse.GetStringAsync("/CitasExternas"));
        var doctorNew = WebUtility.HtmlDecode(await doctor.GetStringAsync(nueva));
        var doctorList = WebUtility.HtmlDecode(await doctor.GetStringAsync("/CitasExternas"));
        var doctorView = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/CitasExternas/Ver?id={citaId}"));
        var auxiliarList = WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/CitasExternas"));
        var extremeDates = await admin.GetAsync("/CitasExternas?desde=9999-12-31&hasta=0001-01-01");

        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (nurseAccount, nurseScope) = await connection.QuerySingleAsync<(Guid, Guid)>(
            "SELECT c.id, a.id FROM dbo.cuentas c JOIN dbo.ambitos_perfil a ON a.cuenta_id = c.id WHERE c.sujeto_externo = @nurseSubject", new { nurseSubject });
        var profilePage = await admin.GetStringAsync($"/Administracion/PerfilUsuario?cuentaId={nurseAccount}&ambitoId={nurseScope}");
        var granted = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PermisoPerfil", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(profilePage, "__RequestVerificationToken"), ["cuentaId"] = nurseAccount.ToString(),
            ["ambitoId"] = nurseScope.ToString(), ["permiso"] = "EXTERNAL_APPOINTMENT_MANAGE", ["conceder"] = "true",
        }))).Content.ReadAsStringAsync());
        var nurseForm = WebUtility.HtmlDecode(await nurse.GetStringAsync(nueva));
        var nurseRecord = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));

        var editar = $"/CitasExternas/Editar?id={citaId}";
        var editPage = WebUtility.HtmlDecode(await nurse.GetStringAsync(editar));
        Dictionary<string, string> Edit(string date, string version, string transport, string motive = "") => new(Fields(date))
        {
            ["Form.CitaId"] = citaId!, ["Form.VersionVista"] = version, ["Form.TransporteModo"] = transport, ["Form.TransporteConfirmado"] = "true",
            ["Form.AcompananteModo"] = "NO_NECESITA", ["Form.MotivoCodigo"] = motive,
        };
        var coveredByNurse = await PostAsync(nurse, "/CitasExternas/Editar", editar, Edit(day, "1", "FAMILIA"));
        var adminHomeCovered = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion"));
        var rescheduleWithoutReason = await PostAsync(nurse, "/CitasExternas/Editar", editar, Edit(farDay, "2", "FAMILIA"));
        var staleEdit = await PostAsync(nurse, "/CitasExternas/Editar", editar, Edit(day, "1", "CENTRO"));
        var rescheduled = await PostAsync(nurse, "/CitasExternas/Editar", editar, Edit(farDay, "2", "FAMILIA", "CAMBIO_DEL_HOSPITAL"));

        var ver = $"/CitasExternas/Ver?id={citaId}";
        // Una cita futura no se puede dar por realizada; el día de la cita sí (decisión de Orlando, 2026-11-18): se mueve a hoy por SQL.
        var tooEarly = await PostAsync(nurse, "/CitasExternas/Estado", ver, new() { ["id"] = citaId!, ["version"] = "3", ["estado"] = "REALIZADA" });
        var futureView = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        await connection.ExecuteAsync("UPDATE dbo.citas_externas SET fecha = @date, version = version + 1 WHERE id = @id",
            new { id = citaId, date = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).ToDateTime(TimeOnly.MinValue) });
        var todayView = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        var done = await PostAsync(nurse, "/CitasExternas/Estado", ver, new() { ["id"] = citaId!, ["version"] = "4", ["estado"] = "REALIZADA" });
        var afterDone = WebUtility.HtmlDecode(await nurse.GetStringAsync(editar));

        var second = await PostAsync(admin, "/CitasExternas/Nueva", nueva, Fields(day, "Centro de Salud de Prueba"));
        var cancelar = $"/CitasExternas/Cancelar?id={second.Id}";
        var withoutReason = await PostAsync(admin, "/CitasExternas/Cancelar", cancelar, new() { ["Form.CitaId"] = second.Id!, ["Form.VersionVista"] = "1" });
        var dischargePreview = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={residentId}"));
        var cancelled = await PostAsync(admin, "/CitasExternas/Cancelar", cancelar,
            new() { ["Form.CitaId"] = second.Id!, ["Form.VersionVista"] = "1", ["Form.MotivoCodigo"] = "CAMBIO_EN_EL_CENTRO" });

        Assert.Contains("Revisa que sea la persona correcta.", form);
        Assert.Contains("Residente Cita Funcional", form);
        Assert.Contains("autocomplete=\"off\"", form);
        Assert.Contains("Solo el nombre del hospital o centro. No escribas el servicio, la unidad ni el motivo.", form);
        Assert.Contains("Solo lo que hay que llevar o hacer para salir. Las indicaciones clínicas van por Medicina, no aquí.", form);
        Assert.Contains("maxlength=\"80\"", form);
        Assert.Contains("maxlength=\"100\"", form);
        Assert.DoesNotContain("<textarea", form);
        Assert.Contains("Revisa la cita:", withoutType.Html);
        Assert.NotNull(citaId);
        Assert.Contains("Cita externa registrada.", registered.Html);
        Assert.Contains("Por confirmar", registered.Html);
        Assert.Contains("falta transporte y acompañante", registered.Html);
        Assert.Contains("Cardiología", registered.Html);
        Assert.Contains("Citas externas con algo sin cubrir", adminHome);
        Assert.Contains("Residente Cita Funcional", adminHome);
        Assert.Contains("falta transporte y acompañante", adminHome);
        Assert.DoesNotContain("Cardiología", adminHome);
        Assert.DoesNotContain("Hospital de Prueba", adminHome);
        Assert.Contains("hace falta el permiso «Registrar y cambiar las citas externas de los residentes»", nurseWithoutPermission);
        Assert.DoesNotContain("Registrar una cita externa", nurseList);
        Assert.Contains("Residente Cita Funcional", nurseList);
        Assert.Contains("Las registra Administración", doctorNew);
        Assert.Contains("Residente Cita Funcional", doctorList);
        Assert.DoesNotContain("Registrar una cita externa", doctorList);
        Assert.DoesNotContain("Cambiar la cita", doctorView);
        Assert.Contains("Solo puedes ver esta cita.", doctorView);
        Assert.DoesNotContain("Pruebas, consultas y tratamientos de los residentes fuera del centro", auxiliarList);
        Assert.Equal(HttpStatusCode.OK, extremeDates.StatusCode);
        Assert.Contains("Permiso concedido.", granted);
        Assert.Contains("Revisa que sea la persona correcta.", nurseForm);
        Assert.Contains("Registrar cita externa", nurseRecord);
        Assert.Contains("Cambiar la cita externa", editPage);
        Assert.Contains("Cita externa guardada.", coveredByNurse.Html);
        Assert.Contains("Cubierta", coveredByNurse.Html);
        Assert.DoesNotContain("Citas externas con algo sin cubrir", adminHomeCovered);
        Assert.Contains("Revisa la cita:", rescheduleWithoutReason.Html);
        Assert.Contains("Otra persona ha cambiado esta cita", staleEdit.Html);
        Assert.Contains("Cita externa guardada.", rescheduled.Html);
        Assert.Contains("Ese cambio de estado no es posible", tooEarly.Html);
        Assert.DoesNotContain(">Dar por realizada</button>", futureView);
        Assert.Contains("se podrán marcar desde el día de la cita", futureView);
        Assert.Contains(">Dar por realizada</button>", todayView);
        Assert.Contains("Estado de la cita guardado.", done.Html);
        Assert.Contains("La cita está cerrada y no se puede cambiar.", done.Html);
        Assert.Contains("La cita ya está cerrada", afterDone);
        Assert.Contains("Elige el motivo de la cancelación.", withoutReason.Html);
        Assert.Contains("Al dar de baja se cancelarán solas las citas externas abiertas", dischargePreview);
        Assert.Contains("Cita externa cancelada.", cancelled.Html);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas_externas_cambios WHERE cita_id = @id AND accion_codigo = 'REPROGRAMADA'", new { id = citaId }));
        Assert.Equal("CAMBIO_DEL_HOSPITAL", await connection.ExecuteScalarAsync<string>("SELECT motivo_codigo FROM dbo.citas_externas_cambios WHERE cita_id = @id AND accion_codigo = 'REPROGRAMADA'", new { id = citaId }));

        // Por cerrar: una cita abierta cuyo día ya pasó (se mueve por SQL, la pantalla no deja registrar una pasada) sale en el inicio de Administración, en la lista y en la ficha.
        var third = await PostAsync(admin, "/CitasExternas/Nueva", nueva, Fields(day, "Clínica Ficticia"));
        await connection.ExecuteAsync("UPDATE dbo.citas_externas SET fecha = @date, version = version + 1 WHERE id = @id",
            new { id = third.Id, date = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(-2).ToDateTime(TimeOnly.MinValue) });
        var overdueHome = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion"));
        var overdueList = WebUtility.HtmlDecode(await doctor.GetStringAsync("/CitasExternas"));
        var overdueRecord = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));
        Assert.Contains("Citas externas por cerrar", overdueHome);
        Assert.DoesNotContain("Clínica Ficticia", overdueHome);
        Assert.Contains("Citas externas por cerrar", overdueList);
        Assert.Contains("Las cierran Administración y las Enfermerías con permiso.", overdueList);
        Assert.Contains("Por cerrar:", overdueRecord);

        // Doble envío del formulario de registrar (script 0102): el mismo formulario, enviado dos veces, deja una sola cita.
        var doublePage = WebUtility.HtmlDecode(await admin.GetStringAsync(nueva));
        var operation = ExtractValue(doublePage, "Form.OperacionId");
        Assert.NotEqual(Guid.Empty.ToString(), operation);
        var doublePlace = $"Hospital Doble Envío {Guid.NewGuid():N}"[..40];
        var doubleFields = Fields(day, doublePlace);
        doubleFields["Form.OperacionId"] = operation;
        doubleFields["__RequestVerificationToken"] = ExtractValue(doublePage, "__RequestVerificationToken");
        var firstSend = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(doubleFields));
        var secondSend = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(doubleFields));
        Assert.Equal(firstSend.RequestMessage!.RequestUri!.AbsolutePath, secondSend.RequestMessage!.RequestUri!.AbsolutePath);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas_externas WHERE lugar = @doublePlace", new { doublePlace }));
    }

    [Fact]
    public async Task CitasExternas_CalendarioDelPersonal_YVistaDelAuxiliar_SinEspecialidadNiLugar_ConLaAppEntera()
    {
        // PR 3: calendario mensual y semanal del personal y las citas de hoy y mañana del Auxiliar. El Auxiliar no recibe la especialidad ni el lugar (el servidor no los devuelve). Datos inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Calendario Funcional");
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var auxiliar = await LoginAsync(await GrantAuxiliarAsync(seed, residentId));
        var tomorrow = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).AddDays(1);
        var secretPlace = $"Hospital Calendario {Guid.NewGuid():N}"[..40];

        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync(nueva));
        var registered = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.Fecha"] = tomorrow.ToString("yyyy-MM-dd"), ["Form.Hora"] = "10:30", ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = "ONCOLOGIA", ["Form.Lugar"] = secretPlace,
            ["Form.TransporteModo"] = "AMBULANCIA", ["Form.AcompananteModo"] = "PERSONAL_CENTRO", ["Form.PrepAyuno"] = "true", ["Form.PrepTexto"] = "Llevar gafas", ["Form.Visibilidad"] = "VISIBLE",
        }));
        Assert.True(registered.IsSuccessStatusCode);

        var month = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Mes?anio={tomorrow.Year}&mes={tomorrow.Month}"));
        var week = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/CitasExternas/Semana?dia={tomorrow:yyyy-MM-dd}"));
        var onlyUncovered = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Mes?anio={tomorrow.Year}&mes={tomorrow.Month}&sinCubrir=true"));
        var otherUnit = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Semana?dia={tomorrow:yyyy-MM-dd}&unidad={Guid.NewGuid()}"));
        var farMonth = await admin.GetAsync("/CitasExternas/Mes?anio=9999&mes=13");
        var farWeek = await admin.GetAsync("/CitasExternas/Semana?dia=9999-12-31");
        var badValues = await admin.GetAsync("/CitasExternas/Mes?anio=abc&mes=xyz&unidad=nope");
        var auxiliarView = WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/Auxiliar/CitasExternas"));
        var auxiliarHome = WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/Auxiliar"));
        var auxiliarCalendar = WebUtility.HtmlDecode(await auxiliar.GetStringAsync("/CitasExternas/Mes"));
        var staffOnAuxiliarView = WebUtility.HtmlDecode(await admin.GetStringAsync("/Auxiliar/CitasExternas"));

        Assert.Contains(ResidApp.Web.Models.ExternalAppointmentCalendarDisplay.MonthTitle(new DateOnly(tomorrow.Year, tomorrow.Month, 1)), month);
        Assert.Contains("Calendario de citas externas", month);
        Assert.Contains("R. C. F.", month);
        Assert.Contains("Falta transporte y acompañante", month);
        Assert.Contains("Falta transporte y acompañante", onlyUncovered);
        Assert.Contains("Residente Calendario Funcional", week);
        Assert.Contains("Oncología", week);
        Assert.Contains("Sin citas", week);
        Assert.DoesNotContain("Residente Calendario Funcional", otherUnit);
        Assert.Equal(HttpStatusCode.OK, farMonth.StatusCode);
        Assert.True(farMonth.Headers.CacheControl?.NoStore == true, "El calendario no se guarda en el dispositivo (DPO, 5.1).");
        Assert.Equal(HttpStatusCode.OK, farWeek.StatusCode);
        Assert.Equal(HttpStatusCode.OK, badValues.StatusCode);
        Assert.Contains("Citas externas de hoy y mañana", auxiliarView);
        Assert.Contains("Residente Calendario Funcional", auxiliarView);
        Assert.Contains("Mañana", auxiliarView);
        Assert.Contains("10:30", auxiliarView);
        Assert.Contains("Qué preparar: ayuno, Llevar gafas", auxiliarView);
        Assert.Contains("Acompaña: Personal del centro", auxiliarView);
        Assert.Contains("Transporte: Ambulancia", auxiliarView);
        Assert.DoesNotContain(secretPlace, auxiliarView);
        Assert.DoesNotContain("Oncología", auxiliarView);
        Assert.DoesNotContain(">Consulta<", auxiliarView);
        Assert.Contains("Citas externas de hoy y mañana", auxiliarHome);
        Assert.DoesNotContain("Calendario de citas externas", auxiliarCalendar);
        Assert.DoesNotContain("Residente Calendario Funcional", staffOnAuxiliarView);
    }

    [Fact]
    public async Task CitasExternas_Calendario_LimitesDeMes_FiltroDeUnidad_PorCerrar_YPerfilesSinAcceso_ConLaAppEntera()
    {
        // PR 3, revisión de calidad: meses de 28 y 31 días con sus semanas completas, el cambio de año, la unidad elegida que se conserva aunque no tenga citas, la marca «Por cerrar» (y su ausencia en
        // «solo las que tienen algo sin cubrir») y los perfiles que no entran por URL. Datos inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Calendario Limites");
        var direccion = await LoginAsync(await GrantDirectionAsync(seed));
        var anonymous = _factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);
        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync(nueva));
        var registered = await admin.PostAsync("/CitasExternas/Nueva", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            ["Form.Fecha"] = today.AddDays(2).ToString("yyyy-MM-dd"), ["Form.Tipo"] = "PRUEBA", ["Form.TransporteModo"] = "SIN_DETERMINAR", ["Form.AcompananteModo"] = "SIN_DETERMINAR",
            ["Form.Visibilidad"] = "VISIBLE",
        }));
        var citaId = Regex.Match(registered.RequestMessage!.RequestUri!.PathAndQuery, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        static int Rows(string html) => Regex.Matches(html, "<tr>").Count - 1; // menos la fila de los días
        var february = WebUtility.HtmlDecode(await admin.GetStringAsync("/CitasExternas/Mes?anio=2027&mes=2"));
        var august = WebUtility.HtmlDecode(await admin.GetStringAsync("/CitasExternas/Mes?anio=2027&mes=8"));
        var december = WebUtility.HtmlDecode(await admin.GetStringAsync("/CitasExternas/Mes?anio=2026&mes=12"));
        var withUnit = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Mes?anio={today.AddDays(2).Year}&mes={today.AddDays(2).Month}"));
        var unitId = Regex.Match(withUnit, "<option value=\"([0-9a-f-]{36})\"").Groups[1].Value;
        var realUnit = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Semana?dia={today.AddDays(2):yyyy-MM-dd}&unidad={unitId}"));
        var otherUnit = await admin.GetAsync($"/CitasExternas/Semana?dia={today.AddDays(2):yyyy-MM-dd}&unidad={Guid.NewGuid()}");
        var otherUnitHtml = WebUtility.HtmlDecode(await otherUnit.Content.ReadAsStringAsync());
        var uncoveredFilter = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Semana?dia={today.AddDays(2):yyyy-MM-dd}&sinCubrir=true"));
        await connection.ExecuteAsync("UPDATE dbo.citas_externas SET fecha = @date, version = version + 1 WHERE id = @id", new { id = citaId, date = today.AddDays(-1).ToDateTime(TimeOnly.MinValue) });
        var pastWeek = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Semana?dia={today.AddDays(-1):yyyy-MM-dd}"));
        var pastUncovered = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Semana?dia={today.AddDays(-1):yyyy-MM-dd}&sinCubrir=true"));
        var direccionMonth = WebUtility.HtmlDecode(await direccion.GetStringAsync("/CitasExternas/Mes"));
        var direccionWeek = WebUtility.HtmlDecode(await direccion.GetStringAsync("/CitasExternas/Semana"));
        var anonymousMonth = await anonymous.GetAsync("/CitasExternas/Mes");

        Assert.Equal(4, Rows(february));
        Assert.Equal(6, Rows(august));
        Assert.Contains("anio=2027&mes=1", december);
        Assert.Contains("anio=2026&mes=11", december);
        Assert.Contains("Diciembre de 2026", december);
        Assert.NotEmpty(unitId);
        Assert.Contains("Residente Calendario Limites", realUnit);
        Assert.Equal(HttpStatusCode.OK, otherUnit.StatusCode);
        Assert.DoesNotContain("Residente Calendario Limites", otherUnitHtml);
        Assert.Contains("La unidad elegida (sin citas en estas fechas)", otherUnitHtml);
        Assert.Contains("Residente Calendario Limites", uncoveredFilter);
        Assert.Contains("Falta transporte y acompañante", uncoveredFilter);
        Assert.Contains("Por cerrar", pastWeek);
        Assert.DoesNotContain("Falta transporte y acompañante", pastWeek);
        Assert.DoesNotContain("Residente Calendario Limites", pastUncovered);
        Assert.DoesNotContain("Calendario de citas externas", direccionMonth);
        Assert.DoesNotContain("Calendario de citas externas", direccionWeek);
        Assert.Equal(HttpStatusCode.Redirect, anonymousMonth.StatusCode);
        Assert.Contains("/Acceso/Entrar", anonymousMonth.Headers.Location?.OriginalString ?? "");
    }

    [Fact]
    public async Task CitasExternas_NotaAlTerminar_LaEscribeEnfermeria_LaLeenEnfermeriaYMedicina_AdministracionSoloVeLaSiguienteCita_ConLaAppEntera()
    {
        // Citas externas, PR 4 (script 0103): tras una cita realizada, Enfermería (aunque no tenga el permiso de gestionar citas) anota qué cambia para el centro; la leen Enfermería y Medicina;
        // Administración no la lee y solo ve la siguiente cita prevista, con el botón de registrarla (que rellena el formulario y guarda de cuál viene). Retirar no borra. Textos inventados.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Nota Funcional");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var today = ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);

        async Task<(string Html, string? Id)> PostAsync(HttpClient client, string path, string formPath, Dictionary<string, string> fields)
        {
            var page = await client.GetStringAsync(formPath);
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            var response = await client.PostAsync(path, new FormUrlEncodedContent(fields));
            var query = response.RequestMessage!.RequestUri!.PathAndQuery;
            return (WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync()), Regex.Match(query, "([0-9a-f]{8}-[0-9a-f-]{27})").Groups[1].Value is { Length: > 0 } id ? id : null);
        }

        var nueva = $"/CitasExternas/Nueva?residenteId={residentId}";
        var registered = await PostAsync(admin, "/CitasExternas/Nueva", nueva, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = today.ToString("yyyy-MM-dd"), ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = "CARDIOLOGIA", ["Form.Lugar"] = "Hospital de Prueba",
            ["Form.TransporteModo"] = "FAMILIA", ["Form.AcompananteModo"] = "FAMILIAR", ["Form.Visibilidad"] = "SIN_ESPECIALIDAD", ["Form.PrepAyuno"] = "true", ["Form.PrepSilla"] = "true",
        });
        var citaId = registered.Id!;
        var ver = $"/CitasExternas/Ver?id={citaId}";
        var openView = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        Assert.DoesNotContain("Anotar al terminar", openView); // Todavía abierta: nada de nota.
        var done = await PostAsync(admin, "/CitasExternas/Estado", ver, new() { ["id"] = citaId, ["version"] = "1", ["estado"] = "REALIZADA" });
        Assert.Contains("Estado de la cita guardado", done.Html);

        var adminBefore = WebUtility.HtmlDecode(await admin.GetStringAsync(ver));
        var nurseBefore = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        var anotar = $"/CitasExternas/Anotar?id={citaId}";
        var noteForm = WebUtility.HtmlDecode(await nurse.GetStringAsync(anotar));
        var adminGetAnotar = WebUtility.HtmlDecode(await admin.GetStringAsync(anotar));

        Assert.Contains("Registrar la siguiente cita", adminBefore);
        Assert.DoesNotContain("Al terminar", adminBefore);
        Assert.DoesNotContain("Anotar al terminar", adminBefore);
        Assert.Contains("Todavía no hay nota", nurseBefore);
        Assert.Contains("Anotar al terminar", nurseBefore);
        Assert.Contains("No escribas diagnósticos, resultados de pruebas, dosis ni nombres de personas", noteForm);
        Assert.Contains("maxlength=\"150\"", noteForm);
        Assert.DoesNotContain("<textarea", ContenidoDeLaPantalla(noteForm));
        Assert.Contains("Administración verá este dato, y solo este", noteForm);
        Assert.DoesNotContain("name=\"Form.Resultado\"", adminGetAnotar); // Administración no recibe el formulario de la nota.
        Assert.Contains("La nota «al terminar» la escribe Enfermería", adminGetAnotar);

        // Sin el resultado, la nota no vale; con él, se guarda con la siguiente cita en seis meses.
        var withoutResult = await PostAsync(nurse, "/CitasExternas/Anotar", anotar, new() { ["Form.CitaId"] = citaId, ["Form.VersionVista"] = "0", ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Siguiente"] = "ninguna" });
        Assert.Contains("Revisa la nota", withoutResult.Html);
        var operation = Guid.NewGuid().ToString();
        Dictionary<string, string> Note(string version, string result, string text, string next, string months = "", string day = "") => new()
        {
            ["Form.CitaId"] = citaId, ["Form.VersionVista"] = version, ["Form.OperacionId"] = operation, ["Form.Resultado"] = result, ["Form.Texto"] = text,
            ["Form.Siguiente"] = next, ["Form.SiguienteMeses"] = months, ["Form.SiguienteFecha"] = day,
        };
        var saved = await PostAsync(nurse, "/CitasExternas/Anotar", anotar, Note("0", "PENDIENTE_INFORME", "Recoger el informe el viernes", "meses", "6"));
        var resubmitted = await PostAsync(nurse, "/CitasExternas/Anotar", anotar, Note("0", "PENDIENTE_INFORME", "Recoger el informe el viernes", "meses", "6"));

        Assert.Contains("Nota guardada", saved.Html);
        Assert.Contains("Recoger el informe el viernes", saved.Html);
        Assert.Contains("Pendiente de informe", saved.Html);
        Assert.Contains("en 6 meses", saved.Html);
        Assert.Contains("Anotada por", saved.Html);
        Assert.Contains("Nota guardada", resubmitted.Html); // El reenvío del mismo formulario no crea otra versión.

        var doctorView = WebUtility.HtmlDecode(await doctor.GetStringAsync(ver));
        var adminView = WebUtility.HtmlDecode(await admin.GetStringAsync(ver));
        var doctorAnotar = WebUtility.HtmlDecode(await doctor.GetStringAsync(anotar));
        var adminVersions = WebUtility.HtmlDecode(await admin.GetStringAsync($"/CitasExternas/Versiones?id={citaId}"));
        var nurseVersions = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/CitasExternas/Versiones?id={citaId}"));

        Assert.Contains("Recoger el informe el viernes", doctorView);
        Assert.DoesNotContain("Anotar al terminar", doctorView);
        Assert.DoesNotContain("Cambiar la nota", doctorView);
        Assert.DoesNotContain("name=\"Form.Resultado\"", doctorAnotar);
        // Administración: ni el resultado, ni la línea, ni quién la escribió; solo la siguiente cita prevista.
        Assert.Contains("Siguiente cita prevista", adminView);
        Assert.Contains("en 6 meses", adminView);
        Assert.DoesNotContain("Recoger el informe", adminView);
        Assert.DoesNotContain("Pendiente de informe", adminView);
        Assert.DoesNotContain("Anotada por", adminView);
        Assert.DoesNotContain("Al terminar", adminView);
        Assert.DoesNotContain("Recoger el informe", adminVersions);
        Assert.DoesNotContain("<table", adminVersions);
        Assert.Contains("Recoger el informe el viernes", nurseVersions);

        // «Registrar la siguiente cita»: por POST, con el tipo, el lugar y la visibilidad de la de origen, y la fecha sugerida a seis meses; al confirmar guarda de cuál viene.
        var next = await PostAsync(admin, "/CitasExternas/SiguienteCita", ver, new() { ["id"] = citaId });
        Assert.Contains("Es la siguiente cita de la del", next.Html);
        // Copia el tipo, la especialidad, el lugar y qué ve la familia; NO qué preparar, el transporte ni el acompañante (son de cada salida).
        Assert.Contains("value=\"CONSULTA\" selected", next.Html);
        Assert.Contains("value=\"CARDIOLOGIA\" selected", next.Html);
        Assert.DoesNotMatch("name=\"Form.PrepAyuno\"[^>]*checked", next.Html);
        Assert.DoesNotMatch("name=\"Form.PrepSilla\"[^>]*checked", next.Html);
        Assert.DoesNotContain("value=\"FAMILIA\" selected", next.Html);
        Assert.DoesNotContain("value=\"FAMILIAR\" selected", next.Html);
        Assert.Contains("value=\"SIN_DETERMINAR\" selected", next.Html);
        Assert.Contains($"name=\"Form.CitaOrigenId\" value=\"{citaId}\"", next.Html);
        Assert.Contains("Hospital de Prueba", next.Html);
        Assert.Contains(today.AddMonths(6).ToString("yyyy-MM-dd"), next.Html);
        Assert.Matches("id=\"visibilidad-SIN_ESPECIALIDAD\"[^>]*checked", next.Html);
        var nextDay = today.AddMonths(6).ToString("yyyy-MM-dd");
        var created = await PostAsync(admin, "/CitasExternas/Nueva", nueva, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.Fecha"] = nextDay, ["Form.Tipo"] = "CONSULTA", ["Form.Especialidad"] = "CARDIOLOGIA", ["Form.Lugar"] = "Hospital de Prueba",
            ["Form.TransporteModo"] = "SIN_DETERMINAR", ["Form.AcompananteModo"] = "SIN_DETERMINAR", ["Form.Visibilidad"] = "SIN_ESPECIALIDAD", ["Form.CitaOrigenId"] = citaId,
        });
        var adminAfter = WebUtility.HtmlDecode(await admin.GetStringAsync(ver));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        Assert.Contains("Cita externa registrada", created.Html);
        Assert.Equal(Guid.Parse(citaId), await connection.ExecuteScalarAsync<Guid>("SELECT cita_origen_id FROM dbo.citas_externas WHERE id = @id", new { id = created.Id }));
        Assert.Contains("Siguiente cita registrada", adminAfter);
        Assert.DoesNotContain("Registrar la siguiente cita", adminAfter);

        // Retirar no borra: la nota deja de ser la vigente y las versiones se conservan.
        var retired = await PostAsync(nurse, "/CitasExternas/RetirarNota", anotar, new() { ["Form.CitaId"] = citaId, ["Form.VersionVista"] = "1", ["Form.MotivoRetirada"] = "ERROR_DE_REGISTRO" });
        var nurseAfter = WebUtility.HtmlDecode(await nurse.GetStringAsync(ver));
        var versionsAfter = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/CitasExternas/Versiones?id={citaId}"));

        Assert.Contains("Nota retirada", retired.Html);
        Assert.Contains("Todavía no hay nota", nurseAfter);
        Assert.Contains("Nota retirada", versionsAfter);
        Assert.Contains("Recoger el informe el viernes", versionsAfter);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas_externas_notas WHERE cita_id = @id", new { id = citaId }));

        // Tras retirar, la pantalla deja volver a anotar: la versión vista es la de la retirada (2), no 0, y se guarda como tercera versión.
        var againForm = WebUtility.HtmlDecode(await nurse.GetStringAsync(anotar));
        Assert.Contains("name=\"Form.VersionVista\" value=\"2\"", againForm);
        Assert.DoesNotContain("id=\"retirar-titulo\"", againForm); // sin nota vigente no hay nada que retirar
        var again = await PostAsync(nurse, "/CitasExternas/Anotar", anotar, new()
        {
            ["Form.CitaId"] = citaId, ["Form.VersionVista"] = "2", ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Resultado"] = "SIN_CAMBIOS", ["Form.Siguiente"] = "ninguna",
        });
        Assert.Contains("Nota guardada", again.Html);
        Assert.Equal(3, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.citas_externas_notas WHERE cita_id = @id", new { id = citaId }));
    }

    private async Task<string> PostFichaAsync(HttpClient client, string token, string residentId, Dictionary<string, string> fields, string action = "Alergias")
    {
        fields["__RequestVerificationToken"] = token;
        fields["Form.ResidenteId"] = residentId;
        return WebUtility.HtmlDecode(await (await client.PostAsync($"/FichaAntecedentes/{action}", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
    }

    private async Task<string> CreateResidentAsync(
        HttpClient admin, (string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed, string name)
    {
        var createPage = await admin.GetStringAsync("/Residents/Create");
        var created = await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(createPage, "__RequestVerificationToken"),
            ["OperacionId"] = ExtractValue(createPage, "OperacionId"),
            ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(),
            ["CentroId"] = seed.CenterId.ToString(),
            ["UnidadId"] = seed.UnitId.ToString(),
            ["NombreVisible"] = name,
            ["FechaNacimiento"] = "1938-02-20",
            ["SexoDocumentadoCodigo"] = "Hombre",
            ["Familiares[0].NombreVisible"] = "Familiar Prueba", ["Familiares[0].Relacion"] = "Hija", ["Familiares[0].Telefono"] = "600123456", ["Familiares[0].ContactoPrioritario"] = "true",
        }))).Content.ReadAsStringAsync();
        return Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;
    }

    private async Task DarDeBajaPorFallecimientoAsync(HttpClient admin, string residentId)
    {
        var dischargePage = await admin.GetStringAsync($"/Administracion/DarDeBaja?residenteId={residentId}");
        await admin.PostAsync("/Administracion/DarDeBaja", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(dischargePage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Motivo"] = "Fallecimiento",
        }));
    }

    [Theory]
    [InlineData("SinCambios", false, false)]
    [InlineData("NoValorable", false, false)]
    [InlineData("Cambio", false, false)]
    [InlineData("SinCambios", true, false)]
    [InlineData("Cambio", true, false)]
    [InlineData("NoValorable", true, true)]
    public async Task Auxiliar_GuardarConElResidenteYaDeBaja_LoDice_ElReenvioYaGuardadoNoDiceQueNoSeGuardo(string accion, bool reenvio, bool lecturaFalla)
    {
        // Se pulsa «Guardar» con la pantalla abierta de antes de la baja: volver a la lista sin explicación hacía creer que se había guardado.
        // Si era un reenvío de algo que sí se guardó, decir «No se ha guardado» invita a repetirlo.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Auxiliar Baja {accion}");
        var subject = await GrantAuxiliarAsync(seed, residentId);
        var auxiliar = await LoginAsync(subject);
        var page = await auxiliar.GetStringAsync(accion == "Cambio"
            ? $"/Auxiliar/RegistrarCambio?residenteId={residentId}" : $"/Auxiliar/Registro?residenteId={residentId}");
        var token = ExtractValue(page, "__RequestVerificationToken");
        var (url, fields) = accion switch
        {
            "SinCambios" => ("/Auxiliar/SinCambios", new Dictionary<string, string> { ["residenteId"] = residentId, ["operacionId"] = ExtractValue(page, "operacionId") }),
            "NoValorable" => ("/Auxiliar/NoValorable", new Dictionary<string, string>
                { ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Motivo"] = "Rechaza la valoración (prueba funcional)." }),
            _ => ("/Auxiliar/ConfirmarCambio", new Dictionary<string, string>
                { ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Temperatura"] = "38.5", ["__Invariant"] = "Temperatura", ["Clasificacion"] = "Ordinario" }),
        };
        fields["__RequestVerificationToken"] = token;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> GuardadosAsync() => connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @residentId", new { residentId });
        if (reenvio)
        {
            (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();
            Assert.Equal(1, await GuardadosAsync());
        }

        await DarDeBajaPorFallecimientoAsync(admin, residentId);
        if (lecturaFalla)
        {
            auxiliar = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IDailyClosureRepository>(services, nameof(IDailyClosureRepository.WasRegisteredAsync)))).CreateClient();
            (await SesionTests.PostLoginAsync(auxiliar, subject)).EnsureSuccessStatusCode();
            fields["__RequestVerificationToken"] = ExtractValue(await auxiliar.GetStringAsync("/Auxiliar"), "__RequestVerificationToken");
        }

        var landed = WebUtility.HtmlDecode(await (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());

        Assert.Equal(reenvio ? 1 : 0, await GuardadosAsync());
        if (lecturaFalla)
        {
            Assert.Matches("alert-danger[^>]*>\\s*No se ha podido comprobar si ha quedado guardado\\.", landed);
            Assert.DoesNotContain("ya estaba guardado", landed);
            Assert.DoesNotContain("No se ha guardado", landed);
        }
        else if (reenvio)
        {
            Assert.Contains("Este registro ya estaba guardado", landed);
            Assert.DoesNotContain("No se ha guardado", landed);
        }
        else
        {
            Assert.Matches("alert-danger[^>]*>\\s*No se ha guardado: no se ha podido comprobar que el residente siga entre los tuyos", landed);
        }
    }

    [Theory]
    [InlineData("SinCambios", "Traslado", false)]
    [InlineData("NoValorable", "Traslado", false)]
    [InlineData("Cambio", "Traslado", false)]
    [InlineData("Cambio", "DatoCambiado", false)]
    [InlineData("Cambio", "DatoCambiado", true)]
    public async Task Auxiliar_ReenviarUnCierreYaGuardado_ConAlgoDistinto_DiceQueYaEstabaGuardado_YNoDuplica(string accion, string motivo, bool lecturaFalla)
    {
        // La unidad del residente y lo escrito entran en la huella de la petición: el reenvío daba un conflicto genérico, que no decía si había
        // quedado guardado. Pasa tras un traslado entre sus unidades y también al volver atrás, cambiar un dato y enviar otra vez.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Auxiliar Reenvio {accion}");
        var destinationId = await GrantUnitAsync(seed, $"Planta reenvio auxiliar {accion}");
        var subject = await GrantAuxiliarAsync(seed, residentId);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), ap.id, ap.centro_id, @destinationId, SYSUTCDATETIME(), ap.cuenta_id
              FROM dbo.ambitos_perfil ap JOIN dbo.cuentas c ON c.id = ap.cuenta_id WHERE c.sujeto_externo = @subject
            """, new { destinationId, subject });
        var auxiliar = await LoginAsync(subject);
        var (url, fields) = await CierreDelAuxiliarAsync(auxiliar, accion, residentId);
        (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();

        if (motivo == "Traslado")
        {
            var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
            var moved = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/Trasladar", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(transferPage, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"),
                ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destinationId.ToString(),
            }))).Content.ReadAsStringAsync());
            Assert.Contains("Residente trasladado.", moved);
        }
        else
        {
            fields["Temperatura"] = "38.9";
        }

        if (lecturaFalla)
        {
            auxiliar = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
                FailMethod<IDailyClosureRepository>(services, nameof(IDailyClosureRepository.WasRegisteredAsync)))).CreateClient();
            (await SesionTests.PostLoginAsync(auxiliar, subject)).EnsureSuccessStatusCode();
            fields["__RequestVerificationToken"] = ExtractValue(await auxiliar.GetStringAsync("/Auxiliar"), "__RequestVerificationToken");
        }

        var landed = WebUtility.HtmlDecode(await (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());

        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @residentId", new { residentId }));
        Assert.DoesNotContain("entra en conflicto", landed);
        Assert.DoesNotContain("No se ha guardado:", landed);
        if (lecturaFalla)
        {
            Assert.Matches("alert-danger[^>]*>\\s*No se ha podido comprobar si ha quedado guardado\\.", landed);
            Assert.DoesNotContain("ya estaba guardado", landed);
        }
        else
        {
            Assert.Matches("alert-success[^>]*>\\s*Este registro ya estaba guardado", landed);
        }
    }

    [Fact]
    public async Task Auxiliar_UnConflictoSinNadaGuardado_NoDiceQueYaEstaba()
    {
        // La operación consta como empezada, sin terminar: no hay cierre, y decir «ya estaba guardado» sería falso.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Auxiliar Conflicto");
        var subject = await GrantAuxiliarAsync(seed, residentId);
        var auxiliar = await LoginAsync(subject);
        var (url, fields) = await CierreDelAuxiliarAsync(auxiliar, "SinCambios", residentId);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
            SELECT NEWID(), id, @centerId, 'DAILY_CLOSURE_NO_CHANGE', @operationId, REPLICATE('0', 64), 'IN_PROGRESS', SYSUTCDATETIME()
              FROM dbo.cuentas WHERE sujeto_externo = @subject
            """, new { centerId = seed.CenterId, operationId = Guid.Parse(fields["operacionId"]), subject });

        var landed = WebUtility.HtmlDecode(await (await auxiliar.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());

        Assert.Matches("alert-danger[^>]*>\\s*La operación entra en conflicto con una solicitud anterior\\.", landed);
        Assert.DoesNotContain("ya estaba guardado", landed);
    }

    /// <summary>El envío de una de las tres acciones de cierre, tal como sale de su pantalla: URL y campos, con su token.</summary>
    private static async Task<(string Url, Dictionary<string, string> Fields)> CierreDelAuxiliarAsync(HttpClient auxiliar, string accion, string residentId)
    {
        var page = await auxiliar.GetStringAsync(accion == "Cambio"
            ? $"/Auxiliar/RegistrarCambio?residenteId={residentId}" : $"/Auxiliar/Registro?residenteId={residentId}");
        var (url, fields) = accion switch
        {
            "SinCambios" => ("/Auxiliar/SinCambios", new Dictionary<string, string> { ["residenteId"] = residentId, ["operacionId"] = ExtractValue(page, "operacionId") }),
            "NoValorable" => ("/Auxiliar/NoValorable", new Dictionary<string, string>
                { ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Motivo"] = "Rechaza la valoración (prueba funcional)." }),
            _ => ("/Auxiliar/ConfirmarCambio", new Dictionary<string, string>
                { ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(page, "OperacionId"), ["Temperatura"] = "38.5", ["__Invariant"] = "Temperatura", ["Clasificacion"] = "Ordinario" }),
        };
        fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
        return (url, fields);
    }

    [Theory]
    [InlineData("Enfermeria", "Suspendido")]
    [InlineData("Medicina", "Suspendido")]
    [InlineData("Enfermeria", "SinUnidad")]
    [InlineData("Medicina", "SinUnidad")]
    public async Task CorregirUnComunicado_SiYaNoSePuede_DiceElMotivoDeVerdad_YConservaLoEscrito(string area, string cambio)
    {
        // Con el residente suspendido se decía «alguien lo corrigió antes o ya llegó su hora», que era falso; sin la unidad, se volvía a la lista
        // sin ningún aviso y lo escrito se perdía.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Comunicado {area} {cambio}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var professional = await LoginAsync(subject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var communicationId = await PrepararComunicadoAsync(professional, connection, area, residentId);
        var formPage = await professional.GetStringAsync($"/{area}/CorregirComunicacion?comunicadoId={communicationId}");

        if (cambio == "Suspendido")
        {
            var page = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
            (await admin.PostAsync("/Administracion/Suspender", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
                ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(page, "Form.OperacionId"),
            }))).EnsureSuccessStatusCode();
        }
        else
        {
            Assert.Equal(1, await connection.ExecuteAsync("""
                UPDATE au SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = ap.cuenta_id
                  FROM dbo.ambitos_perfil_unidad au JOIN dbo.ambitos_perfil ap ON ap.id = au.ambito_perfil_id
                  JOIN dbo.cuentas c ON c.id = ap.cuenta_id WHERE c.sujeto_externo = @subject
                """, new { subject }));
        }

        var landed = WebUtility.HtmlDecode(await (await professional.PostAsync($"/{area}/CorregirComunicacion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(formPage, "__RequestVerificationToken"),
            ["Form.ComunicadoId"] = communicationId.ToString(), ["Form.Version"] = "0", ["Form.Tipo"] = "Relevante", ["Form.Texto"] = "Texto sin errata.",
        }))).Content.ReadAsStringAsync());

        Assert.Equal(0, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.comunicaciones_familiares_correcciones WHERE comunicacion_id = @communicationId", new { communicationId }));
        Assert.Contains("Texto sin errata.", landed);
        Assert.DoesNotContain("alguien lo corrigió antes", landed);
        Assert.Contains(cambio == "Suspendido"
            ? "El residente está suspendido por un ingreso hospitalario"
            : "No se ha guardado: ese comunicado ya no está entre los tuyos.", landed);
    }

    [Theory]
    [InlineData("Enfermeria", false)]
    [InlineData("Medicina", false)]
    [InlineData("Enfermeria", true)]
    [InlineData("Medicina", true)]
    public async Task CorregirUnComunicado_ElAvisoNoDiceQueLaFamiliaLoVera_SiElResidenteEstaDeBaja(string area, bool deBaja)
    {
        // Con la baja la familia pierde el acceso al Portal: la corrección se guarda, pero decir que la verá era falso (decisión de Orlando, 2026-12-14).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Comunicado Baja {area} {deBaja}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var professional = await LoginAsync(subject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var communicationId = await PrepararComunicadoAsync(professional, connection, area, residentId);
        if (deBaja)
        {
            await DarDeBajaPorFallecimientoAsync(admin, residentId);
        }
        var formPage = await professional.GetStringAsync($"/{area}/CorregirComunicacion?comunicadoId={communicationId}");

        var landed = WebUtility.HtmlDecode(await (await professional.PostAsync($"/{area}/CorregirComunicacion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(formPage, "__RequestVerificationToken"),
            ["Form.ComunicadoId"] = communicationId.ToString(), ["Form.Version"] = "0", ["Form.Tipo"] = "Relevante", ["Form.Texto"] = "Texto sin errata.",
        }))).Content.ReadAsStringAsync());

        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.comunicaciones_familiares_correcciones WHERE comunicacion_id = @communicationId", new { communicationId }));
        var form = WebUtility.HtmlDecode(formPage);
        if (deBaja)
        {
            Assert.Contains("Comunicado corregido. El residente está de baja, así que la familia no puede verlo.", landed);
            Assert.DoesNotContain("La familia verá el texto corregido", landed);
            Assert.Contains("El residente está de baja, así que la familia no puede verlo.", form);
            Assert.DoesNotContain("la familia verá solo el texto vigente", form);
        }
        else
        {
            Assert.Contains("Comunicado corregido. La familia verá el texto corregido.", landed);
            Assert.Contains("la familia verá solo el texto vigente", form);
            Assert.DoesNotContain("está de baja", form);
        }
    }

    /// <summary>Registra un evento, lo valora y lo cierra preparando un comunicado, como en la app: los comunicados solo nacen al cerrar.</summary>
    private static async Task<Guid> PrepararComunicadoAsync(HttpClient professional, System.Data.Common.DbConnection connection, string area, string residentId)
    {
        async Task<string> EnviarAsync(string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await professional.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }
        var registerPage = await professional.GetStringAsync($"/{area}/RegistrarEvento?residenteId={residentId}");
        await EnviarAsync($"/{area}/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<string> RevisionAsync() =>
            (await connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId })).ToString();
        await EnviarAsync($"/{area}/EmpezarValoracion", registerPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await EnviarAsync($"/{area}/Valoracion", await professional.GetStringAsync($"/{area}/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(),
            [area == "Medicina" ? "Form.HallazgosExploracion" : "Form.Hallazgos"] = "Febrícula.",
        });
        var closed = await EnviarAsync($"/{area}/Cerrar", await professional.GetStringAsync($"/{area}/Cerrar?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Ordinaria", ["Form.TextoComunicacion"] = "Texto con una errata.",
        });
        Assert.Contains("Evento cerrado.", closed);
        return await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId });
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task ActuarSobreUnEpisodio_ConElResidenteSuspendido_DiceQueEstaSuspendido_YAlReanudarSeGuarda(string area)
    {
        // Se decía «Este evento ha cambiado… Recarga», que era falso y no servía: al recargar volvía a pasar. Cada acción del episodio se envía con el residente
        // suspendido (no se guarda, dice el motivo y conserva lo escrito) y, al reanudar su atención, el mismo envío se guarda.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : nurseSubject;
        if (area == "Enfermeria")
        {
            // Escalar exige que alguna cuenta de Medicina tenga al residente (Orlando, 2026-12-20).
            await GrantMedicineAsync(seed);
        }
        var professional = area == "Medicina" ? await LoginAsync(subject) : nurse;
        // Sin plazo de corrección, la valoración se rectifica en vez de corregirse.
        var sinPlazo = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton(new AssessmentCorrectionSettings(TimeSpan.Zero)))).CreateClient();
        (await SesionTests.PostLoginAsync(sinPlazo, subject)).EnsureSuccessStatusCode();
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var (residentId, eventId) = ("", Guid.Empty);
        var acciones = new List<string>();
        var sinMotivo = new List<string>();
        Task<string> GuardadoAsync() => connection.QuerySingleAsync<string>("""
            SELECT CONCAT(e.revision, '/', (SELECT COUNT(*) FROM dbo.valoraciones_enfermeria_correcciones WHERE evento_id = e.id), '/',
                   (SELECT COUNT(*) FROM dbo.valoraciones_medicas_correcciones WHERE evento_id = e.id), '/',
                   (SELECT COUNT(*) FROM dbo.valoraciones_rectificaciones WHERE evento_id = e.id))
              FROM dbo.eventos_asistenciales e WHERE e.id = @eventId
            """, new { eventId });
        // El de Medicina es un escalado de Enfermería: en un evento propio la valoración ya nace empezada.
        async Task NuevoEventoAsync(string name)
        {
            residentId = await CreateResidentAsync(admin, seed, $"{name} {area}");
            var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
            var detailPage = await PostFormPageAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
            {
                ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
                ["Observacion"] = "Disnea progresiva (prueba funcional).", ["Clasificacion"] = "Ordinario",
            });
            eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
            if (area == "Medicina")
            {
                async Task<string> RevisionAsync() => (await EventRevisionAsync(connection, eventId)).ToString();
                await PostFormPageAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
                await PostFormPageAsync(nurse, "/Enfermeria/Valoracion", detailPage, new()
                {
                    ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Hallazgos"] = "Disnea de esfuerzo.",
                });
                await PostFormPageAsync(nurse, "/Enfermeria/Escalar", detailPage, new()
                {
                    ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Motivo"] = "Disnea pese al oxígeno.",
                });
            }
        }
        async Task AccionAsync(HttpClient client, string accion, string page, Dictionary<string, string> fields, string? escrito)
        {
            // Directa en la base: con el protocolo urgente sin cerrar, la pantalla ya no deja suspender.
            var accountId = await connection.ExecuteScalarAsync<Guid>("SELECT cuenta_id FROM dbo.ambitos_perfil WHERE id = @scope", new { scope = seed.ProfileScopeId });
            await SuspensionAnteriorAlBloqueo.RegistrarAsync(connection, Guid.Parse(residentId), accountId);
            var antes = await GuardadoAsync();
            var rechazo = await PostFormPageAsync(client, $"/{area}/{accion}", page, fields);
            Assert.Equal(antes, await GuardadoAsync());
            acciones.Add(accion);
            if (!rechazo.Contains("El residente está suspendido por un ingreso hospitalario: no se puede actuar sobre él") || rechazo.Contains("ha cambiado desde")
                || (escrito is not null && !rechazo.Contains("Lo que has escrito sigue aquí")))
            {
                sinMotivo.Add(accion);
            }
            Assert.True(escrito is null || rechazo.Contains(escrito), $"{accion}: se pierde lo escrito.");

            await PostFormPageAsync(admin, $"/Administracion/Reanudar?residenteId={residentId}",
                await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"), new());
            var guardado = await PostFormPageAsync(client, $"/{area}/{accion}", page, fields);
            Assert.DoesNotContain("El residente está suspendido", guardado);
            Assert.True(antes != await GuardadoAsync(), $"{accion}: tampoco se guarda al reanudar.");
        }
        async Task FormularioAsync(string accion, Dictionary<string, string> fields, string? escrito)
        {
            var page = await professional.GetStringAsync($"/{area}/{accion}?eventoId={eventId}");
            fields["Form.EventoId"] = eventId.ToString();
            fields["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString();
            await AccionAsync(professional, accion, page, fields, escrito);
        }
        async Task ValorarAsync()
        {
            var detailPage = await professional.GetStringAsync($"/{area}/{(area == "Medicina" ? "Escalado" : "DetalleCambio")}?eventoId={eventId}");
            await AccionAsync(professional, "EmpezarValoracion", detailPage,
                new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await EventRevisionAsync(connection, eventId)).ToString() }, escrito: null);
            await FormularioAsync("Valoracion", new() { ["Form.Valoracion"] = "Crepitantes en la base derecha." }, "Crepitantes en la base derecha.");
        }

        // El recorrido urgente entero, hasta cerrar.
        await NuevoEventoAsync("Residente Suspendido Urgente");
        await ValorarAsync();
        await FormularioAsync("ActivarProtocolo", new() { ["Form.Nota"] = "Saturación en descenso." }, "Saturación en descenso.");
        await FormularioAsync("Protocolo", new() { ["Form.Tipo"] = "Actuacion", ["Form.Texto"] = "Oxígeno a 2 litros." }, "Oxígeno a 2 litros.");
        var referralPage = await professional.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
        var preview = await PostFormPageAsync(professional, $"/{area}/Derivar", referralPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(),
            ["Form.OperacionId"] = ExtractValue(referralPage, "Form.OperacionId"), ["Form.Motivo"] = "Desaturación que no remonta.", ["Form.Accion"] = "VistaPrevia",
        });
        await AccionAsync(professional, "Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"),
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"), ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        }, "Desaturación que no remonta.");
        var callPage = await professional.GetStringAsync($"/{area}/Protocolo?eventoId={eventId}");
        await AccionAsync(professional, "IntentoLlamada", callPage, new()
        {
            ["Call.EventoId"] = eventId.ToString(), ["Call.Revision"] = (await EventRevisionAsync(connection, eventId)).ToString(), ["Call.Contacto"] = "Su hija",
            ["Call.LlamadoEn"] = ExtractValue(callPage, "Call.LlamadoEn"), ["Call.Resultado"] = "NoContesta", ["Call.Nota"] = "Volver a llamar por la tarde.",
        }, "Volver a llamar por la tarde.");
        await FormularioAsync("Cerrar", new()
        {
            ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Relevante",
            ["Form.TextoComunicacion"] = "Ha ido a Urgencias para que la valoren.",
        }, "Ha ido a Urgencias para que la valoren.");

        // El seguimiento, la salida hacia el otro perfil y la corrección de la valoración.
        await NuevoEventoAsync("Residente Suspendido Seguimiento");
        await ValorarAsync();
        await FormularioAsync("IniciarSeguimiento", new() { ["Form.Criterio"] = "Si empeora la disnea.", ["Form.Objetivo"] = "Vigilar la evolución." }, "Si empeora la disnea.");
        await FormularioAsync("Seguimiento", new() { ["Form.Tipo"] = "Actuacion", ["Form.Texto"] = "Cambio postural." }, "Cambio postural.");
        await (area == "Medicina"
            ? FormularioAsync("Indicacion", new() { ["Form.Texto"] = "Control de la saturación cada 4 horas.", ["Form.Criterio"] = "Si baja, avisar." }, "Control de la saturación cada 4 horas.")
            : FormularioAsync("Escalar", new() { ["Form.Motivo"] = "Disnea pese al oxígeno." }, "Disnea pese al oxígeno."));
        await FormularioAsync("CorregirValoracion", new()
        {
            ["Form.Correcciones"] = "0", ["Form.Motivo"] = "Era el otro lado.", ["Form.Valoracion"] = "Crepitantes en la base izquierda.",
        }, "Crepitantes en la base izquierda.");
        await AccionAsync(sinPlazo, "RectificarValoracion", await sinPlazo.GetStringAsync($"/{area}/RectificarValoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Rectificaciones"] = "0", ["Form.Texto"] = "También sibilancias.", ["Form.Motivo"] = "Faltaba un hallazgo.",
        }, "También sibilancias.");

        Assert.Equal(12, acciones.Distinct().Count());
        Assert.True(sinMotivo.Count == 0, "No dicen que el residente está suspendido: " + string.Join(", ", sinMotivo.Distinct()));
    }

    [Fact]
    public async Task Suspender_ConUnProtocoloUrgenteSinCerrar_DiceQueAntesHayQueCerrarlo_YNoSuspende_ConLaAppEntera()
    {
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Suspender Derivacion");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var page = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        await PostFormPageAsync(nurse, "/Enfermeria/RegistrarEvento", page, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(page, "OperacionId"),
            ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Prioritario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<string> RevisionAsync() => (await EventRevisionAsync(connection, eventId)).ToString();
        await PostFormPageAsync(nurse, "/Enfermeria/EmpezarValoracion", page, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await PostFormPageAsync(nurse, "/Enfermeria/Valoracion", page, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Hallazgos"] = "Crepitantes bilaterales.",
        });
        await PostFormPageAsync(nurse, "/Enfermeria/ActivarProtocolo", page, new() { ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync() });
        Assert.Equal("PROTOCOLO_URGENTE", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));

        // Quien tiene que cerrarlo también lo sabe, sin que Administración se lo diga.
        Assert.Contains("Hasta que cierres el evento, Administración no puede registrar el ingreso en el hospital.",
            WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Protocolo?eventoId={eventId}")));

        var suspendPage = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        var refused = await PostFormPageAsync(admin, "/Administracion/Suspender", suspendPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(suspendPage, "Form.OperacionId"), ["Form.Nota"] = "Hospital ficticio.",
        });

        Assert.Contains(ApplicationResultRunner.SuspendUnfinishedReferralMessage, refused);
        Assert.Contains("Hospital ficticio.", refused);
        Assert.DoesNotContain("ya estaba suspendido", refused);
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @residentId", new { residentId }));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task DerivacionFirmada_SinCerrarMasDe24Horas_ElInicioDeQuienLlevaElProtocoloLoAvisa_ConLaAppEntera(string area)
    {
        // CJ, 2026-12-19; Orlando, 2026-12-20: firmar el informe no cierra el episodio. Pasadas 24 horas sin cerrarlo, el Inicio de quien lleva el protocolo
        // lo recuerda; nada se cierra solo. El reloj de la app se adelanta 25 horas, porque el informe firmado no se puede retocar en la base.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentName = $"Residente Derivacion Sin Cerrar {area}";
        var residentId = await CreateResidentAsync(admin, seed, residentName);
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : nurseSubject;
        var professional = area == "Medicina" ? await LoginAsync(subject) : nurse;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var nurseDetail = await PostFormPageAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<string> RevisionAsync() => (await EventRevisionAsync(connection, eventId)).ToString();
        async Task FormAsync(string action, Dictionary<string, string> fields)
        {
            var page = await professional.GetStringAsync($"/{area}/{action}?eventoId={eventId}");
            fields["Form.EventoId"] = eventId.ToString();
            fields["Form.Revision"] = await RevisionAsync();
            await PostFormPageAsync(professional, $"/{area}/{action}", page, fields);
        }
        // El de Medicina es un escalado de Enfermería, como en ActuarSobreUnEpisodio_ConElResidenteSuspendido_….
        if (area == "Medicina")
        {
            await PostFormPageAsync(nurse, "/Enfermeria/EmpezarValoracion", nurseDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
            await PostFormPageAsync(nurse, "/Enfermeria/Valoracion", nurseDetail, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Hallazgos"] = "Disnea de esfuerzo.",
            });
            await PostFormPageAsync(nurse, "/Enfermeria/Escalar", nurseDetail, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Motivo"] = "Disnea pese al oxígeno.",
            });
        }
        var detail = await professional.GetStringAsync($"/{area}/{(area == "Medicina" ? "Escalado" : "DetalleCambio")}?eventoId={eventId}");
        await PostFormPageAsync(professional, $"/{area}/EmpezarValoracion", detail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await FormAsync("Valoracion", new() { ["Form.Valoracion"] = "Crepitantes en la base derecha." });
        await FormAsync("ActivarProtocolo", new() { ["Form.Nota"] = "Saturación en descenso." });
        const string warning = "Una derivación lleva más de 24 horas sin cerrar";
        var later = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddSingleton<TimeProvider>(new ShiftedClock(TimeSpan.FromHours(25)))));
        async Task<string> HomeLaterAsync(string who, string profile)
        {
            var client = later.CreateClient();
            (await SesionTests.PostLoginAsync(client, who)).EnsureSuccessStatusCode();
            var page = WebUtility.HtmlDecode(await client.GetStringAsync($"/{profile}"));
            Assert.Contains($"Inicio de {(profile == "Medicina" ? "Medicina" : "Enfermería")}", page);
            Assert.Contains("Protocolos urgentes", page);
            return page;
        }

        // Un protocolo sin derivación no avisa, aunque pasen las 24 horas: cuentan desde la firma del informe.
        Assert.DoesNotContain(warning, await HomeLaterAsync(subject, area));

        var referralPage = await professional.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
        var preview = await PostFormPageAsync(professional, $"/{area}/Derivar", referralPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(),
            ["Form.OperacionId"] = ExtractValue(referralPage, "Form.OperacionId"), ["Form.Motivo"] = "Desaturación que no remonta.", ["Form.Accion"] = "VistaPrevia",
        });
        await PostFormPageAsync(professional, $"/{area}/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"),
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"), ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });
        var signedAt = new DateTimeOffset(
            await connection.ExecuteScalarAsync<DateTime>("SELECT firmado_en FROM dbo.informes_derivacion WHERE evento_id = @eventId", new { eventId }), TimeSpan.Zero);

        // Recién firmada, todavía no.
        Assert.DoesNotContain(warning, WebUtility.HtmlDecode(await professional.GetStringAsync($"/{area}")));

        var home = await HomeLaterAsync(subject, area);

        Assert.Contains(warning, home);
        Assert.Matches($"<a href=\"/{area}/Protocolo\\?eventoId={eventId}\">{residentName}</a>", home);
        Assert.Contains($"Derivación firmada el {CenterTime.Local(signedAt).ToString("dd/MM/yyyy HH:mm", System.Globalization.CultureInfo.InvariantCulture)}", home);
        Assert.Equal("PROTOCOLO_URGENTE" + (area == "Medicina" ? "_MEDICO" : ""),
            await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        // Lo ve solo el perfil que lleva el protocolo.
        var other = area == "Medicina" ? ("Enfermeria", nurseSubject) : ("Medicina", await GrantMedicineAsync(seed));
        Assert.DoesNotContain(warning, await HomeLaterAsync(other.Item2, other.Item1));

        // Al cerrar el episodio, el aviso se va.
        var protocolPage = await professional.GetStringAsync($"/{area}/Protocolo?eventoId={eventId}");
        await PostFormPageAsync(professional, $"/{area}/IntentoLlamada", protocolPage, new()
        {
            ["Call.EventoId"] = eventId.ToString(), ["Call.Revision"] = await RevisionAsync(), ["Call.Contacto"] = "Su hija",
            ["Call.LlamadoEn"] = ExtractValue(protocolPage, "Call.LlamadoEn"), ["Call.Resultado"] = "NoContesta", ["Call.Nota"] = "Volver a llamar por la tarde.",
        });
        await FormAsync("Cerrar", new()
        {
            ["Form.OperacionId"] = Guid.NewGuid().ToString(), ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Relevante",
            ["Form.TextoComunicacion"] = "Ha ido a Urgencias para que la valoren.",
        });
        Assert.Equal("CERRADO", await connection.ExecuteScalarAsync<string>("SELECT estado_codigo FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId }));
        Assert.DoesNotContain(warning, await HomeLaterAsync(subject, area));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task CerrarTrasDerivar_SiNingunaLlamadaHablaConLaFamilia_AyudaAPedirleQueLlame_ConLaAppEntera(string area)
    {
        // CJ, 3.2 (2026-12-19); Orlando, 2026-12-20: si ningún intento consta como «Contactado», el formulario de cierre recuerda que el texto diga que el
        // centro ha intentado hablar con la familia y le pida que llame. Sin frase fija: lo escribe quien cierra.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Familia Sin Contactar {area}");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var professional = area == "Medicina" ? await LoginAsync(await GrantMedicineAsync(seed)) : nurse;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var nurseDetail = await PostFormPageAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Dolor torácico (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<string> RevisionAsync() => (await EventRevisionAsync(connection, eventId)).ToString();
        async Task FormAsync(string action, Dictionary<string, string> fields)
        {
            var page = await professional.GetStringAsync($"/{area}/{action}?eventoId={eventId}");
            fields["Form.EventoId"] = eventId.ToString();
            fields["Form.Revision"] = await RevisionAsync();
            await PostFormPageAsync(professional, $"/{area}/{action}", page, fields);
        }
        if (area == "Medicina")
        {
            await PostFormPageAsync(nurse, "/Enfermeria/EmpezarValoracion", nurseDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
            await PostFormPageAsync(nurse, "/Enfermeria/Valoracion", nurseDetail, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Hallazgos"] = "Dolor opresivo.",
            });
            await PostFormPageAsync(nurse, "/Enfermeria/Escalar", nurseDetail, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(), ["Form.Motivo"] = "Dolor que no cede.",
            });
        }
        var detail = await professional.GetStringAsync($"/{area}/{(area == "Medicina" ? "Escalado" : "DetalleCambio")}?eventoId={eventId}");
        await PostFormPageAsync(professional, $"/{area}/EmpezarValoracion", detail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = await RevisionAsync() });
        await FormAsync("Valoracion", new() { ["Form.Valoracion"] = "Sospecha de síndrome coronario." });
        await FormAsync("ActivarProtocolo", new() { ["Form.Nota"] = "Dolor en aumento." });
        var referralPage = await professional.GetStringAsync($"/{area}/Derivar?eventoId={eventId}");
        var preview = await PostFormPageAsync(professional, $"/{area}/Derivar", referralPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = await RevisionAsync(),
            ["Form.OperacionId"] = ExtractValue(referralPage, "Form.OperacionId"), ["Form.Motivo"] = "Dolor torácico que no cede.", ["Form.Accion"] = "VistaPrevia",
        });
        await PostFormPageAsync(professional, $"/{area}/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"),
            ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"), ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });
        async Task CallAsync(string result)
        {
            var protocolPage = await professional.GetStringAsync($"/{area}/Protocolo?eventoId={eventId}");
            await PostFormPageAsync(professional, $"/{area}/IntentoLlamada", protocolPage, new()
            {
                ["Call.EventoId"] = eventId.ToString(), ["Call.Revision"] = await RevisionAsync(), ["Call.Contacto"] = "Su hijo",
                ["Call.LlamadoEn"] = ExtractValue(protocolPage, "Call.LlamadoEn"), ["Call.Resultado"] = result,
            });
        }
        async Task<string> ClosePageAsync()
        {
            var page = WebUtility.HtmlDecode(await professional.GetStringAsync($"/{area}/Cerrar?eventoId={eventId}")).ReplaceLineEndings(" ");
            Assert.Contains("la actualización relevante para la familia es obligatoria", page);
            return page;
        }
        const string help = "Ningún intento de llamada consta como «Contactado». Di en el texto que el centro ha intentado hablar con la familia y pídele que llame al centro.";
        var textarea = new System.Text.RegularExpressions.Regex("<textarea[^>]*name=\"Form.TextoComunicacion\"[^>]*>");

        // Sin ningún intento, lo que falta es registrar uno.
        var withoutCalls = await ClosePageAsync();
        Assert.Contains("Todavía no consta ningún intento de llamada", withoutCalls);
        Assert.DoesNotContain(help, withoutCalls);

        await CallAsync("NoContesta");
        await CallAsync("NumeroErroneo");
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.intentos_llamada_familia WHERE evento_id = @eventId", new { eventId }));
        var notReached = await ClosePageAsync();
        Assert.Contains(help, notReached);
        Assert.Contains("aria-describedby=\"ayuda-sin-contactar\"", textarea.Match(notReached).Value);

        // En cuanto una llamada habla con la familia, la ayuda sobra.
        await CallAsync("Contactado");
        var reached = await ClosePageAsync();
        Assert.DoesNotContain(help, reached);
        Assert.DoesNotContain("aria-describedby", textarea.Match(reached).Value);
    }

    /// <summary>El reloj de la app adelantado un tiempo fijo, para ver lo que sale pasado un plazo sin tocar las filas que no se pueden cambiar.</summary>
    private sealed class ShiftedClock(TimeSpan shift) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => TimeProvider.System.GetUtcNow() + shift;
    }

    [Theory]
    [InlineData("Enfermeria", "DetalleCambio")]
    [InlineData("Medicina", "Escalado")]
    public async Task DetalleDelEvento_ConElResidenteSuspendido_LoMarcaYDiceQueLoCerroLaSuspension_YAlReanudarSeQuitaLaMarca(string area, string detalle)
    {
        // Sin la marca solo se sabía al intentar guardar algo. La suspensión cierra el episodio (script 0142): el detalle lo dice, también al reanudar.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Detalle {area}");
        var professional = await LoginAsync(area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var registerPage = await professional.GetStringAsync($"/{area}/RegistrarEvento?residenteId={residentId}");
        await PostFormPageAsync(professional, $"/{area}/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Febrícula (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        async Task<string> DetalleAsync()
        {
            var page = WebUtility.HtmlDecode(await professional.GetStringAsync($"/{area}/{detalle}?eventoId={eventId}"));
            Assert.Contains("Febrícula (prueba funcional).", page);
            return page.ReplaceLineEndings(" ");
        }
        const string marca = "Residente suspendido";
        const string cierre = "Cerrado por el sistema al suspender la atención del residente por un ingreso hospitalario";

        var before = await DetalleAsync();
        Assert.DoesNotContain(marca, before);
        Assert.DoesNotContain(cierre, before);

        var suspendPage = await admin.GetStringAsync($"/Administracion/Suspender?residenteId={residentId}");
        await PostFormPageAsync(admin, "/Administracion/Suspender", suspendPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.OperacionId"] = ExtractValue(suspendPage, "Form.OperacionId"), ["Form.ConfirmoCierre"] = "true",
        });
        var suspended = await DetalleAsync();
        Assert.Matches($"Residente Detalle {area}</h1>(?:(?!</p>).)*{marca}</span>", suspended);
        Assert.Contains(cierre, suspended);

        await PostFormPageAsync(admin, $"/Administracion/Reanudar?residenteId={residentId}",
            await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"), new());
        var resumed = await DetalleAsync();
        Assert.DoesNotContain(marca, resumed);
        Assert.Contains(cierre, resumed);
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task GuardarUnPasoDeUnEpisodio_ConElResidenteYaTrasladado_LaListaDiceQueNoSeGuardo(string area)
    {
        // El residente se trasladó con el formulario abierto. Antes se volvía a la lista sin decir nada, y quien pulsó «Guardar» creía que su valoración constaba.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Episodio Baja {area}");
        var nurse = await LoginAsync(await GrantNursingAsync(seed));
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Disnea progresiva (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        var assessmentPage = await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}");
        string formPage, url;
        Dictionary<string, string> fields;
        HttpClient professional;
        if (area == "Enfermeria")
        {
            (professional, formPage, url) = (nurse, assessmentPage, "/Enfermeria/Valoracion");
            fields = new() { ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha." };
        }
        else
        {
            await PostAsync(nurse, "/Enfermeria/Valoracion", assessmentPage, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes en base derecha.",
            });
            var escalatePage = await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}");
            await PostAsync(nurse, "/Enfermeria/Escalar", escalatePage, new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Disnea progresiva pese a oxigenoterapia.",
            });
            var medicalDetail = await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}");
            await PostAsync(doctor, "/Medicina/EmpezarValoracion", medicalDetail, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
            (professional, formPage, url) = (doctor, await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"), "/Medicina/Valoracion");
            fields = new()
            {
                ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Crepitantes bibasales.",
                ["Form.Valoracion"] = "Posible infección respiratoria.", ["Form.Actuaciones"] = "Se solicita radiografía.",
            };
        }
        var table = area == "Enfermeria" ? "valoraciones_enfermeria" : "valoraciones_medicas";
        var valoracionesAntes = await connection.ExecuteScalarAsync<string>(
            $"SELECT CONCAT(COUNT(*), '/', MAX(estado_codigo)) FROM dbo.{table} WHERE evento_id = @eventId", new { eventId });

        var destinationId = await GrantUnitAsync(seed, $"Planta traslado {area}");
        var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
        Assert.Contains("Residente trasladado.", await PostAsync(admin, "/Administracion/Trasladar", transferPage, new()
        {
            ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destinationId.ToString(),
        }));
        var landed = await PostAsync(professional, url, formPage, fields);

        Assert.Matches("alert-danger[^>]*>\\s*No se ha guardado: no se ha podido comprobar que el episodio siga entre los tuyos", landed);
        Assert.Equal(valoracionesAntes, await connection.ExecuteScalarAsync<string>(
            $"SELECT CONCAT(COUNT(*), '/', MAX(estado_codigo)) FROM dbo.{table} WHERE evento_id = @eventId", new { eventId }));
    }

    [Theory]
    [InlineData("Enfermeria")]
    [InlineData("Medicina")]
    public async Task ReenviarUnEventoYaGuardado_TrasUnTrasladoDentroDeSuAmbito_DiceQueYaEstabaGuardado_YNoDuplica(string area)
    {
        // El profesional ve las dos unidades: tras el traslado el residente sigue entre los suyos, pero la unidad entra en la huella de la petición
        // y el reenvío daba un conflicto genérico, sin decir que ya constaba.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, $"Residente Reenvio Traslado {area}");
        var destinationId = await GrantUnitAsync(seed, $"Planta reenvio {area}");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), ap.id, ap.centro_id, @destinationId, SYSUTCDATETIME(), ap.cuenta_id
              FROM dbo.ambitos_perfil ap JOIN dbo.cuentas c ON c.id = ap.cuenta_id WHERE c.sujeto_externo = @subject
            """, new { destinationId, subject });
        var professional = await LoginAsync(subject);
        var registerPage = await professional.GetStringAsync($"/{area}/RegistrarEvento?residenteId={residentId}");
        var fields = new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Tos productiva desde la mañana (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        };
        (await professional.PostAsync($"/{area}/RegistrarEvento", new FormUrlEncodedContent(fields))).EnsureSuccessStatusCode();

        var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
        var moved = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/Trasladar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(transferPage, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = residentId, ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"),
            ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"), ["Form.UnidadDestinoId"] = destinationId.ToString(),
        }))).Content.ReadAsStringAsync());
        Assert.Contains("Residente trasladado.", moved);

        var landed = WebUtility.HtmlDecode(await (await professional.PostAsync($"/{area}/RegistrarEvento", new FormUrlEncodedContent(fields)))
            .Content.ReadAsStringAsync());

        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId }));
        Assert.Contains("Este registro ya estaba guardado", landed);
        Assert.DoesNotContain("No se ha guardado", landed);
    }

    [Theory]
    [InlineData("Enfermeria", "EnfermeriaBasal/CrearBorrador", "traslado")]
    [InlineData("Enfermeria", "EnfermeriaBasal/CancelarBorrador", "traslado")]
    [InlineData("Enfermeria", "EnfermeriaBasal/Area", "traslado")]
    [InlineData("Enfermeria", "EnfermeriaBasal/Barthel", "traslado")]
    [InlineData("Enfermeria", "FichaAntecedentes/Alergias", "traslado")]
    [InlineData("Enfermeria", "FichaAntecedentes/Enfermedades", "traslado")]
    [InlineData("Enfermeria", "FichaAntecedentes/Medicacion", "traslado")]
    [InlineData("Medicina", "EnfermeriaBasal/Area", "traslado")]
    [InlineData("Medicina", "FichaAntecedentes/Alergias", "traslado")]
    [InlineData("Enfermeria", "EnfermeriaBasal/Area", "fallecimiento")]
    [InlineData("Enfermeria", "FichaAntecedentes/Alergias", "fallecimiento")]
    [InlineData("Enfermeria", "FichaAntecedentes/Alergias", "lectura")]
    [InlineData("Enfermeria", "EnfermeriaBasal/Area", "lectura")]
    public async Task GuardarElBasalOLaFicha_SinPoderCargarYaAlResidente_DiceQueNoSeHaGuardado(string area, string envio, string motivo)
    {
        // El formulario se abrió antes del traslado o de la baja. Antes se volvía a la lista (o al Inicio) sin decir nada y lo escrito se perdía.
        // Con una lectura fallida ya lo decía el aviso general, y tiene que seguir siendo ese.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Guardar Sin Ambito");
        var subject = area == "Medicina" ? await GrantMedicineAsync(seed) : await GrantNursingAsync(seed);
        var professional = await LoginAsync(subject);
        var token = ExtractValue(await professional.GetStringAsync($"/{area}/RegistrarEvento?residenteId={residentId}"), "__RequestVerificationToken");

        if (motivo == "fallecimiento")
        {
            await DarDeBajaPorFallecimientoAsync(admin, residentId);
        }
        else if (motivo == "traslado")
        {
            var destinationId = await GrantUnitAsync(seed, "Planta de destino");
            var transferPage = await admin.GetStringAsync($"/Administracion/Trasladar?residenteId={residentId}");
            var transferred = await admin.PostAsync("/Administracion/Trasladar", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(transferPage, "__RequestVerificationToken"), ["Form.ResidenteId"] = residentId,
                ["Form.UnidadOrigenId"] = ExtractValue(transferPage, "Form.UnidadOrigenId"), ["Form.OperacionId"] = ExtractValue(transferPage, "Form.OperacionId"),
                ["Form.UnidadDestinoId"] = destinationId.ToString(),
            }));
            Assert.Contains("Residente trasladado.", WebUtility.HtmlDecode(await transferred.Content.ReadAsStringAsync()));
        }
        else
        {
            professional = _factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            {
                if (envio.StartsWith("FichaAntecedentes/", StringComparison.Ordinal))
                {
                    services.AddScoped(_ => DispatchProxy.Create<IHealthBackgroundRepository, ClinicoFalloDeLecturaPagesTests.FailingPort>());
                }
                else
                {
                    services.AddScoped(_ => DispatchProxy.Create<IEnfermeriaResidentDirectory, ClinicoFalloDeLecturaPagesTests.FailingPort>());
                }
            })).CreateClient();
            (await SesionTests.PostLoginAsync(professional, subject)).EnsureSuccessStatusCode();
            token = ExtractValue(await professional.GetStringAsync("/Cuenta"), "__RequestVerificationToken");
        }

        var prefix = envio.StartsWith("FichaAntecedentes/", StringComparison.Ordinal) ? "Form." : "";
        var landed = WebUtility.HtmlDecode(await (await professional.PostAsync($"/{envio}", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token, [$"{prefix}ResidenteId"] = residentId,
        }))).Content.ReadAsStringAsync());

        if (motivo == "lectura")
        {
            Assert.Contains(UnreadRedirectNoticeFilter.SendingMessage, landed);
            Assert.DoesNotContain("que el residente siga entre los tuyos", landed);
        }
        else
        {
            Assert.Matches("alert-danger[^>]*>\\s*No se ha guardado: no se ha podido comprobar que el residente siga entre los tuyos", landed);
        }
    }

    [Fact]
    public async Task Administracion_CambiaElHorarioDeLosComunicados_ConLaAppEntera()
    {
        // CJ, 5.1 (2026-10-10): cada centro elige la hora de publicación y el margen. Con el usuario limitado: lee y escribe bajo la seguridad por filas (0051).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(string time, string margin, string version, string frequency = "Semanal")
        {
            var form = await admin.GetStringAsync("/Administracion/HorarioComunicados");
            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/HorarioComunicados", new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(form, "__RequestVerificationToken"), ["Form.Version"] = version,
                ["Form.HoraPublicacion"] = time, ["Form.MargenMinutos"] = margin, ["Form.ResumenFrecuencia"] = frequency,
            }))).Content.ReadAsStringAsync());
        }

        var initial = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/HorarioComunicados"));
        var invalid = await PostAsync("20:30", "5000", "0");
        var saved = await PostAsync("20:30", "120", "0");
        var stale = await PostAsync("21:00", "30", "0");
        var daily = await PostAsync("20:30", "120", "1", "Diaria");
        var comunicados = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Comunicados"));
        var nurseDenied = await nurse.GetAsync("/Administracion/HorarioComunicados");

        Assert.Contains("Este centro sigue con el horario sugerido.", initial);
        Assert.Contains("El margen va de 0 a 1440 minutos.", invalid);
        Assert.Contains("Horario de los comunicados guardado.", saved);
        Assert.Matches(@"19:00, 60 min y resumen semanal\s*→ 20:30, 120 min y resumen semanal", saved);
        // La frecuencia del resumen (por defecto semanal) se elige en el mismo formulario, con las opciones en español.
        Assert.Contains("Frecuencia del resumen", initial);
        Assert.Contains(">Semanal</option>", initial);
        Assert.Contains(">Diaria</option>", initial);
        Assert.Matches(@"20:30, 120 min y resumen semanal\s*→ 20:30, 120 min y resumen diario", daily);
        Assert.Equal("DIARIA", await connection.ExecuteScalarAsync<string>(
            "SELECT resumen_frecuencia_codigo FROM dbo.comunicados_horario_centro WHERE centro_id = @c", new { c = seed.CenterId }));
        Assert.Contains("Otra persona ha cambiado el horario", stale);
        Assert.Contains("Cambiar la hora de publicación y el margen del centro", comunicados);
        Assert.Equal(("20:30:00", 120), (
            await connection.ExecuteScalarAsync<string>("SELECT CONVERT(VARCHAR(8), hora_publicacion) FROM dbo.comunicados_horario_centro WHERE centro_id = @c", new { c = seed.CenterId }),
            await connection.ExecuteScalarAsync<int>("SELECT margen_minutos FROM dbo.comunicados_horario_centro WHERE centro_id = @c", new { c = seed.CenterId })));
        var deniedPage = WebUtility.HtmlDecode(await nurseDenied.Content.ReadAsStringAsync());
        Assert.Contains(">Inicio</h1>", deniedPage);
        Assert.DoesNotContain("Form.HoraPublicacion", deniedPage);
    }

    [Fact]
    public async Task Comunicados_MedicinaLosVeYCorrige_DireccionLosPublicaAntes_ConLaAppEntera()
    {
        // CJ, 5.3 y 5.4 (2026-10-10): Medicina tiene su pantalla de comunicados, los corrige hasta que se publican, y Dirección Clínica puede
        // publicarlos antes de su hora. Con el usuario limitado: lee y escribe bajo la seguridad por filas.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Comunicados Medicina Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var doctor = await LoginAsync(await GrantMedicineAsync(seed));
        var direction = await LoginAsync(await GrantDirectionAsync(seed));
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        async Task<string> PostAsync(HttpClient client, string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await client.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await PostAsync(nurse, "/Enfermeria/RegistrarEvento", registerPage, new()
        {
            ["ResidenteId"] = residentId, ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Fiebre desde la tarde (prueba funcional).", ["Clasificacion"] = "Ordinario",
        });
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        await PostAsync(nurse, "/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        await PostAsync(nurse, "/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Febrícula.",
        });
        await PostAsync(nurse, "/Enfermeria/Escalar", await nurse.GetStringAsync($"/Enfermeria/Escalar?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Motivo"] = "Fiebre persistente.",
        });
        await PostAsync(doctor, "/Medicina/EmpezarValoracion", await doctor.GetStringAsync($"/Medicina/Escalado?eventoId={eventId}"), new()
        {
            ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString(),
        });
        await PostAsync(doctor, "/Medicina/Valoracion", await doctor.GetStringAsync($"/Medicina/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.HallazgosExploracion"] = "Febrícula sin foco.",
        });
        var closed = await PostAsync(doctor, "/Medicina/Cerrar", await doctor.GetStringAsync($"/Medicina/Cerrar?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.OperacionId"] = Guid.NewGuid().ToString(),
            ["Form.Comunicacion"] = "Preparar", ["Form.TipoComunicacion"] = "Ordinaria", ["Form.TextoComunicacion"] = "Ha tenido algo de fiebre; la vigilamos.",
        });
        Assert.Contains("Evento cerrado.", closed);

        var home = WebUtility.HtmlDecode(await doctor.GetStringAsync("/Medicina"));
        var list = WebUtility.HtmlDecode(await doctor.GetStringAsync("/Medicina/Comunicaciones"));
        var communicationId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.comunicaciones_familiares WHERE evento_id = @eventId", new { eventId });
        var formPage = WebUtility.HtmlDecode(await doctor.GetStringAsync($"/Medicina/CorregirComunicacion?comunicadoId={communicationId}"));
        var corrected = await PostAsync(doctor, "/Medicina/CorregirComunicacion", formPage, new()
        {
            ["Form.ComunicadoId"] = communicationId.ToString(), ["Form.Version"] = "0", ["Form.Tipo"] = "Relevante", ["Form.Texto"] = "Ha tenido fiebre; el equipo la vigila.",
        });
        var directionPage = WebUtility.HtmlDecode(await direction.GetStringAsync("/Direccion/Comunicados"));
        var published = await PostAsync(direction, "/Direccion/PublicarComunicado", directionPage, new() { ["comunicadoId"] = communicationId.ToString() });
        var afterPublication = WebUtility.HtmlDecode(await doctor.GetStringAsync("/Medicina/Comunicaciones"));
        var closedForm = WebUtility.HtmlDecode(await (await doctor.GetAsync($"/Medicina/CorregirComunicacion?comunicadoId={communicationId}")).Content.ReadAsStringAsync());

        Assert.Matches(@"<span class=""cifra"">1</span>\s*<span class=""text-body-secondary"">comunicación familiar pendiente de publicar", home);
        Assert.Contains("Ha tenido algo de fiebre; la vigilamos.", list);
        Assert.Contains("Se publica el", list);
        Assert.Contains("Corregir", list);
        Assert.Contains("Comunicado corregido.", corrected);
        Assert.Contains("Ha tenido fiebre; el equipo la vigila.", corrected);
        Assert.Contains("Publicar ahora", directionPage);
        // La frecuencia por unidad: una fila con un comunicado programado; solo cifras (ni el texto ni el residente salen en esa tabla).
        var frequency = Regex.Match(directionPage, "id=\"frecuencia\".*?</section>", RegexOptions.Singleline).Value;
        Assert.Contains("Frecuencia y estado por unidad", frequency);
        Assert.Matches("<td class=\"text-end\">1</td>", frequency);
        Assert.DoesNotContain("fiebre", frequency);
        Assert.DoesNotContain("Residente", frequency);
        Assert.Contains("Frecuencia y estado por unidad", published);
        Assert.Contains("Comunicado publicado antes de su hora.", published);
        Assert.Contains("Publicado antes de su hora", published);
        Assert.Contains("Publicada antes de su hora", afterPublication);
        Assert.DoesNotContain("CorregirComunicacion?comunicadoId", afterPublication);
        Assert.Contains("ya no se puede corregir", closedForm);
        Assert.Equal("DIRECCION_CLINICA", await connection.ExecuteScalarAsync<string>(
            "SELECT perfil_activo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE accion_codigo = 'FAMILY_COMMUNICATION_PUBLISH_NOW' AND recurso_id = @communicationId", new { communicationId }));
        Assert.Equal("MEDICINA", await connection.ExecuteScalarAsync<string>(
            "SELECT perfil_activo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE accion_codigo = 'FAMILY_COMMUNICATION_CORRECT' AND recurso_id = @communicationId", new { communicationId }));
    }

    [Fact]
    public async Task Alta_SinFamiliaConocida_ExigeElMotivo_YLoMuestranAdministracionEnfermeriaYElProtocolo_ConLaAppEntera()
    {
        // CJ, 2.1 (2026-10-10): un residente puede entrar sin contacto urgente si se indica el motivo; la ficha de Administración y la de
        // Enfermería lo dicen, y la ficha deja volver a designar contactos cuando haya familia.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var name = $"Residente Sin Familia Funcional {Guid.NewGuid().ToString("N")[..8]}";

        async Task<string> CreateAsync(string? reason)
        {
            var page = await admin.GetStringAsync("/Residents/Create");
            var fields = new Dictionary<string, string>
            {
                ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"), ["OperacionId"] = ExtractValue(page, "OperacionId"),
                ["AmbitoPerfilId"] = seed.ProfileScopeId.ToString(), ["CentroId"] = seed.CenterId.ToString(), ["UnidadId"] = seed.UnitId.ToString(),
                ["NombreVisible"] = name, ["FechaNacimiento"] = "1938-02-20", ["SexoDocumentadoCodigo"] = "Hombre",
            };
            if (reason is not null)
            {
                fields["MotivoSinContacto"] = reason;
            }

            return WebUtility.HtmlDecode(await (await admin.PostAsync("/Residents/Create", new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        var rejected = await CreateAsync(null);
        var created = await CreateAsync("Sin familia conocida");
        var residentId = Regex.Match(created, "Id del residente: <code>([0-9a-f-]{36})</code>").Groups[1].Value;

        Assert.Contains("escribe el motivo", rejected);
        Assert.Contains("Id del residente", created);
        Assert.Equal(("SIN_CONTACTO", "Sin familia conocida"), (
            await connection.ExecuteScalarAsync<string>("SELECT accion_codigo FROM dbo.residentes_contacto_urgente WHERE residente_id = @residentId", new { residentId }),
            await connection.ExecuteScalarAsync<string>("SELECT motivo FROM dbo.residentes_contacto_urgente WHERE residente_id = @residentId", new { residentId })));
        var adminFile = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/Residente?residenteId={residentId}"));
        Assert.Matches(@"Sin contacto urgente:\s*(<span[^>]*>)?Sin familia conocida", adminFile);
        Assert.DoesNotContain("no tiene familiares registrados", adminFile);
        var nurseFile = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}"));
        Assert.Matches(@"Sin contacto urgente:\s*(<span[^>]*>)?Sin familia conocida", nurseFile);

        // Con la derivación firmada y sin contacto urgente, la tarjeta de cierre no exige el intento de llamada (el cierre ya lo exime).
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        var detailPage = await (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"), ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"), ["Observacion"] = "Disnea brusca (prueba funcional).", ["Clasificacion"] = "Ordinario",
        }))).Content.ReadAsStringAsync();
        var eventId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.eventos_asistenciales WHERE residente_id = @residentId", new { residentId });
        Task<int> RevisionAsync() => connection.ExecuteScalarAsync<int>("SELECT revision FROM dbo.eventos_asistenciales WHERE id = @eventId", new { eventId });
        async Task<string> PostAsync(string url, string page, Dictionary<string, string> fields)
        {
            fields["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken");
            return WebUtility.HtmlDecode(await (await nurse.PostAsync(url, new FormUrlEncodedContent(fields))).Content.ReadAsStringAsync());
        }

        await PostAsync("/Enfermeria/EmpezarValoracion", detailPage, new() { ["eventoId"] = eventId.ToString(), ["revision"] = (await RevisionAsync()).ToString() });
        await PostAsync("/Enfermeria/Valoracion", await nurse.GetStringAsync($"/Enfermeria/Valoracion?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.Hallazgos"] = "Crepitantes bilaterales.",
        });
        await PostAsync("/Enfermeria/ActivarProtocolo", await nurse.GetStringAsync($"/Enfermeria/ActivarProtocolo?eventoId={eventId}"), new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(),
        });
        var referralPage = await nurse.GetStringAsync($"/Enfermeria/Derivar?eventoId={eventId}");
        var preview = await PostAsync("/Enfermeria/Derivar", referralPage, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = (await RevisionAsync()).ToString(), ["Form.OperacionId"] = ExtractValue(referralPage, "Form.OperacionId"),
            ["Form.Motivo"] = "Desaturación que no remonta.", ["Form.Comunicaciones"] = "Aviso al SEM.", ["Form.Accion"] = "VistaPrevia",
        });
        var signed = await PostAsync("/Enfermeria/Derivar", preview, new()
        {
            ["Form.EventoId"] = eventId.ToString(), ["Form.Revision"] = ExtractValue(preview, "Form.Revision"), ["Form.OperacionId"] = ExtractValue(preview, "Form.OperacionId"),
            ["Form.Motivo"] = ExtractValue(preview, "Form.Motivo"), ["Form.InformacionAdicional"] = "", ["Form.Comunicaciones"] = ExtractValue(preview, "Form.Comunicaciones"),
            ["Form.Huella"] = ExtractValue(preview, "Form.Huella"), ["Form.Accion"] = "Firmar",
        });
        Assert.Contains("Informe de derivación firmado.", signed);
        Assert.Contains("el residente no tiene contacto urgente, así que no hace falta ningún intento de llamada", signed);
        Assert.DoesNotContain("exige al menos un intento de llamada", signed);

        // Se vuelve a designar contacto en cuanto hay familia, y el motivo deja de verse.
        var addPage = await admin.GetStringAsync($"/Administracion/AnadirFamiliar?residenteId={residentId}");
        await admin.PostAsync("/Administracion/AnadirFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(addPage, "__RequestVerificationToken"), ["Form.ResidenteId"] = residentId,
            ["Form.OperacionId"] = ExtractValue(addPage, "Form.OperacionId"), ["Form.NombreVisible"] = "Hija Aparecida", ["Form.Relacion"] = "Hija",
            ["Form.Telefono"] = "600123456",
        }));
        var linkId = await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.residentes_familiares WHERE residente_id = @residentId", new { residentId });
        var contactPage = await admin.GetStringAsync($"/Administracion/ContactoUrgente?residenteId={residentId}");
        var designated = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/ContactoUrgente", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(contactPage, "__RequestVerificationToken"), ["Form.ResidenteId"] = residentId,
            ["Form.DesignacionesEsperadas"] = "1", ["Form.VinculosIds"] = linkId.ToString(),
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Contactos urgentes guardados.", designated);
        Assert.DoesNotContain("Sin contacto urgente: Sin familia conocida\n", WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/Residente?residenteId={residentId}")));
    }

    [Fact]
    public async Task Administracion_BuscaYVinculaUnFamiliarDelCentro_ConLaAppEntera()
    {
        // CJ, 1.1: vincular un familiar que ya existe se busca por nombre o teléfono entre los de todo el centro. Con el usuario limitado
        // lee familiares y vínculos bajo la seguridad por filas.
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var first = await CreateResidentAsync(admin, seed, "Residente Vincular Primero Funcional");
        var second = await CreateResidentAsync(admin, seed, "Residente Vincular Segundo Funcional");
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();

        var empty = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}"));
        var tooShort = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}&q=Fa"));
        var noMatch = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}&q=Zacarias"));
        var found = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}&q=familiar%20PRUEBA"));
        var byPhone = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}&q=600%20123"));

        Assert.Contains("Busca al familiar para vincularlo.", empty);
        Assert.Contains("Busca al familiar para vincularlo.", tooShort);
        Assert.Contains("Ningún familiar del centro coincide con «Zacarias»", noMatch);
        Assert.Contains("Familiar Prueba · 600123456 · vinculado a 1 residente", found);
        Assert.Contains("Familiar Prueba · 600123456 · vinculado a 1 residente", byPhone);

        var familyId = await connection.ExecuteScalarAsync<Guid>(
            "SELECT familiar_id FROM dbo.residentes_familiares WHERE residente_id = @first", new { first });
        var linked = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/VincularFamiliar", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(found, "__RequestVerificationToken"),
            ["Form.ResidenteId"] = second, ["Form.OperacionId"] = ExtractValue(found, "Form.OperacionId"), ["Form.Q"] = "familiar PRUEBA",
            ["Form.FamiliarId"] = familyId.ToString(), ["Form.Relacion"] = "Sobrina",
        }))).Content.ReadAsStringAsync());

        Assert.Contains("Familiar vinculado.", linked);
        Assert.Equal(2, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.residentes_familiares WHERE familiar_id = @familyId AND desvinculado_en IS NULL", new { familyId }));
        var again = WebUtility.HtmlDecode(await admin.GetStringAsync($"/Administracion/VincularFamiliar?residenteId={second}&q=familiar%20PRUEBA"));
        Assert.DoesNotContain("vinculado a 1 residente", again);
    }

    [Fact]
    public async Task Administracion_VeLosComunicadosAFamiliasYLosPublicaAntes_ConLaAppEntera()
    {
        // CJ (2026-10-07): el comunicado se aprueba al guardarlo, sale a una hora fija tras 1 h de margen y Administración puede publicarlo
        // antes. Con el usuario limitado: lee y escribe bajo la seguridad por filas (script 0048).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Comunicado Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Evento para un comunicado (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.comunicaciones_familiares (id, evento_id, residente_id, centro_id, tipo_codigo, texto, preparado_por_cuenta_id, preparado_en)
            SELECT NEWID(), ea.id, ea.residente_id, ea.centro_id, 'ORDINARIA', 'Hoy ha estado tranquila y ha comido bien.', account.id, SYSUTCDATETIME()
              FROM dbo.eventos_asistenciales ea JOIN dbo.cuentas account ON account.sujeto_externo = @subject
             WHERE ea.residente_id = @residentId
            """, new { subject = seed.ExternalSubject, residentId });

        var home = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion"));
        var page = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Comunicados"));
        var communicationId = Regex.Match(page, "name=\"comunicadoId\" value=\"([0-9a-f-]{36})\"").Groups[1].Value;
        var published = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PublicarComunicado", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(page, "__RequestVerificationToken"),
            ["comunicadoId"] = communicationId,
        }))).Content.ReadAsStringAsync());
        var nursePage = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Comunicaciones"));

        Assert.Contains("Comunicados a la familia", home);
        Assert.Contains("Hoy ha estado tranquila y ha comido bien.", page);
        Assert.Contains("Se publica el", page);
        Assert.Contains("Publicar ahora", page);
        Assert.Contains("Comunicado publicado antes de su hora.", published);
        Assert.Contains("Publicado antes de su hora", published);
        Assert.DoesNotContain("Publicar ahora", published);
        Assert.Contains("Publicada antes de su hora", nursePage);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.comunicaciones_familiares_publicacion_anticipada WHERE comunicacion_id = @communicationId", new { communicationId }));
    }

    [Fact]
    public async Task Enfermeria_CorrigeUnComunicadoDentroDelMargen_YDejaDePoderHacerloSiSePublicaAntes_ConLaAppEntera()
    {
        // CJ (2026-10-07): 1 hora de margen para corregir. Con el usuario limitado: la corrección escribe bajo la seguridad por filas (script 0049).
        var seed = await SeedAsync();
        var admin = await LoginAsync(seed.ExternalSubject);
        var residentId = await CreateResidentAsync(admin, seed, "Residente Correccion Funcional");
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        var registerPage = await nurse.GetStringAsync($"/Enfermeria/RegistrarEvento?residenteId={residentId}");
        (await nurse.PostAsync("/Enfermeria/RegistrarEvento", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(registerPage, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId,
            ["OperacionId"] = ExtractValue(registerPage, "OperacionId"),
            ["Observacion"] = "Evento para corregir un comunicado (prueba funcional).",
            ["Clasificacion"] = "Ordinario",
        }))).EnsureSuccessStatusCode();
        var communicationId = Guid.NewGuid();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.comunicaciones_familiares (id, evento_id, residente_id, centro_id, tipo_codigo, texto, preparado_por_cuenta_id, preparado_en)
            SELECT @communicationId, ea.id, ea.residente_id, ea.centro_id, 'ORDINARIA', 'Texto con una errata.', account.id, SYSUTCDATETIME()
              FROM dbo.eventos_asistenciales ea JOIN dbo.cuentas account ON account.sujeto_externo = @subject
             WHERE ea.residente_id = @residentId
            """, new { communicationId, subject = seed.ExternalSubject, residentId });

        var list = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Comunicaciones"));
        var formPage = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/Enfermeria/CorregirComunicacion?comunicadoId={communicationId}"));
        Task<string> PostAsync(string text, string version) => nurse.PostAsync("/Enfermeria/CorregirComunicacion", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(formPage, "__RequestVerificationToken"),
            ["Form.ComunicadoId"] = communicationId.ToString(),
            ["Form.Version"] = version,
            ["Form.Tipo"] = "Relevante",
            ["Form.Texto"] = text,
        })).ContinueWith(t => t.Result.Content.ReadAsStringAsync()).Unwrap().ContinueWith(t => WebUtility.HtmlDecode(t.Result));
        var empty = await PostAsync("   ", "0");
        var corrected = await PostAsync("Texto sin errata.", "0");
        var stale = await PostAsync("Otro intento con la versión antigua.", "0");
        var publicationPage = WebUtility.HtmlDecode(await admin.GetStringAsync("/Administracion/Comunicados"));
        var adminList = WebUtility.HtmlDecode(await (await admin.PostAsync("/Administracion/PublicarComunicado", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(publicationPage, "__RequestVerificationToken"),
            ["comunicadoId"] = communicationId.ToString(),
        }))).Content.ReadAsStringAsync());
        var afterPublication = WebUtility.HtmlDecode(await nurse.GetStringAsync("/Enfermeria/Comunicaciones"));
        var closedForm = WebUtility.HtmlDecode(await (await nurse.GetAsync($"/Enfermeria/CorregirComunicacion?comunicadoId={communicationId}")).Content.ReadAsStringAsync());

        Assert.Contains("Texto con una errata.", list);
        Assert.Contains("Corregir", list);
        Assert.Contains("Guardar la corrección", formPage);
        Assert.Contains("Escribe el texto para la familia.", empty);
        Assert.Contains("Comunicado corregido.", corrected);
        Assert.Contains("Texto sin errata.", corrected);
        Assert.Contains("Corregido una vez", corrected);
        Assert.Contains("No se ha guardado: alguien lo corrigió antes", stale);
        Assert.Contains("Texto sin errata.", adminList);
        Assert.Contains("Comunicado publicado antes de su hora.", adminList);
        Assert.DoesNotContain("btn btn-outline-primary me-2\">Corregir", afterPublication);
        Assert.Contains("Ese comunicado ya no se puede corregir", closedForm);
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.comunicaciones_familiares_correcciones WHERE comunicacion_id = @communicationId", new { communicationId }));
    }

    /// <summary>Una cuenta de Auxiliar con los residentes dados asignados, en el centro y la unidad de la semilla.</summary>
    private static async Task<string> GrantAuxiliarAsync(
        (string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed, params string[] residentIds)
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var externalSubject = $"functional-aux-{Guid.NewGuid().ToString("N")[..12]}";
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @externalSubject, 'ACTIVE', @now);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'AUXILIAR', 'ACTIVE', @now, @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, @unitId, @now, @accountId);
            """, new { accountId, externalSubject, now, profileScopeId, centerId = seed.CenterId, unitId = seed.UnitId });
        foreach (var residentId in residentIds)
        {
            await connection.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @profileScopeId, @centerId, @residentId, @now, @accountId)
                """, new { profileScopeId, centerId = seed.CenterId, residentId = Guid.Parse(residentId), now, accountId });
        }
        return externalSubject;
    }

    private async Task<HttpClient> LoginAsync(string externalSubject)
    {
        var client = _factory.CreateClient();
        (await SesionTests.PostLoginAsync(client, externalSubject)).EnsureSuccessStatusCode();
        return client;
    }

    /// <summary>Una cuenta de Dirección Clínica con permiso de lectura del detalle clínico, en el centro y la unidad de la semilla.</summary>
    private static async Task<string> GrantDirectionAsync((string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed)
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var externalSubject = $"functional-dir-{Guid.NewGuid().ToString("N")[..12]}";
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @externalSubject, 'ACTIVE', @now);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'DIRECCION_CLINICA', 'ACTIVE', @now, @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, @unitId, @now, @accountId);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, 'CLINICAL_DETAIL_READ', @now, @accountId);
            """, new { accountId, externalSubject, now, profileScopeId, centerId = seed.CenterId, unitId = seed.UnitId });
        return externalSubject;
    }

    /// <summary>Una cuenta de Enfermería con permiso de basal inicial, en el centro y la unidad de la semilla.</summary>
    private static async Task<string> GrantNursingAsync((string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed)
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var externalSubject = $"functional-enf-{Guid.NewGuid().ToString("N")[..12]}";
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @externalSubject, 'ACTIVE', @now);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'ENFERMERIA', 'ACTIVE', @now, @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, @unitId, @now, @accountId);
            INSERT INTO dbo.permisos_perfil (id, ambito_perfil_id, centro_id, permiso_codigo, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, 'BASELINE_INITIAL_COMPLETE', @now, @accountId);
            """, new { accountId, externalSubject, now, profileScopeId, centerId = seed.CenterId, unitId = seed.UnitId });
        return externalSubject;
    }

    /// <summary>Un basal firmado para el residente, de una enfermera nueva con el permiso del primer basal.</summary>
    private async Task SignFirstBaselineAsync((string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed, string residentId)
    {
        var nurseSubject = await GrantNursingAsync(seed);
        var nurse = await LoginAsync(nurseSubject);
        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();
        var nurseAccount = AccountId.From(await connection.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.cuentas WHERE sujeto_externo = @nurseSubject", new { nurseSubject }));
        var hub = await nurse.GetStringAsync($"/EnfermeriaBasal/Draft?residenteId={residentId}");
        await nurse.PostAsync("/EnfermeriaBasal/CrearBorrador", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = ExtractValue(hub, "__RequestVerificationToken"),
            ["ResidenteId"] = residentId, ["OperacionId"] = Guid.NewGuid().ToString(), ["Motivo"] = "Alta",
            ["FuenteInformacionComun"] = "ValoracionDirecta", ["FechaInformacionComun"] = "2026-03-02",
        }));
        var repository = new SqlBaselineRepository(connections);
        var owner = new OwnedActiveDraftInput(nurseAccount, SystemProfile.Enfermeria, CenterId.From(seed.CenterId), ResidentId.From(Guid.Parse(residentId)));
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(owner, area, answer, null));
        }
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(owner, new DateOnly(2026, 3, 2), BaselineTestData.FullBarthelItems()));
        var confirmation = WebUtility.HtmlDecode(await nurse.GetStringAsync($"/EnfermeriaBasal/Confirmar?residenteId={residentId}"));
        await nurse.PostAsync("/Baseline/Sign", new FormUrlEncodedContent(
            new[] { "__RequestVerificationToken", "AmbitoPerfilId", "CentroId", "ResidenteId", "BorradorId", "RevisionBorradorEsperada", "OperacionId" }
                .ToDictionary(name => name, name => ExtractValue(confirmation, name))));
        Assert.Equal(1, await connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.basales_vigentes_residente WHERE residente_id = @residentId", new { residentId }));
    }

    /// <summary>Una cuenta de Medicina en el centro y la unidad de la semilla.</summary>
    private static async Task<string> GrantMedicineAsync((string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed)
    {
        var accountId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var externalSubject = $"functional-med-{Guid.NewGuid().ToString("N")[..12]}";
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @externalSubject, 'ACTIVE', @now);
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'MEDICINA', 'ACTIVE', @now, @accountId);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @profileScopeId, @centerId, @unitId, @now, @accountId);
            """, new { accountId, externalSubject, now, profileScopeId, centerId = seed.CenterId, unitId = seed.UnitId });
        return externalSubject;
    }

    private static async Task<Guid> GrantUnitAsync((string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId) seed, string name)
    {
        var unitId = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow.UtcDateTime;
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        await connection.ExecuteAsync(
            "INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@unitId, @centerId, @code, @name, 'ACTIVE', @now, (SELECT servicio_codigo FROM dbo.servicios_centro WHERE centro_id = @centerId))",
            new { unitId, centerId = seed.CenterId, code = $"FUNC-UNIT-{unitId:N}"[..30], name, now });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            SELECT NEWID(), id, centro_id, @unitId, @now, cuenta_id FROM dbo.ambitos_perfil WHERE id = @profileScopeId
            """, new { unitId, now, profileScopeId = seed.ProfileScopeId });
        return unitId;
    }

    /// <summary>La pantalla sin lo que lleva el diseño común: el panel de la ayuda de uso (ADR 0024) tiene su propio cuadro para escribir la duda.</summary>
    private static string ContenidoDeLaPantalla(string html)
    {
        var main = Regex.Match(html, "<main.*?</main>", RegexOptions.Singleline);
        Assert.True(main.Success, "La página no tiene <main>.");
        return main.Value;
    }

    private static string ExtractValue(string html, string inputName) =>
        Regex.Match(html, $"name=\"{inputName}\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private async Task<(string ExternalSubject, Guid ProfileScopeId, Guid CenterId, Guid UnitId)> SeedAsync()
    {
        var suffix = Guid.NewGuid().ToString("N")[..12];
        var accountId = Guid.NewGuid();
        var centerId = Guid.NewGuid();
        var unitId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var externalSubject = $"functional-{suffix}";
        var now = DateTimeOffset.UtcNow.UtcDateTime;

        var connections = new SqlConnectionFactory(WebAppFactory.TestConnectionString);
        using var connection = await connections.OpenAsync();

        await connection.ExecuteAsync(
            "INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @externalSubject, 'ACTIVE', @now)",
            new { accountId, externalSubject, now });
        await connection.ExecuteAsync(
            "INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@centerId, @code, @code, 'ACTIVE', @now); INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centerId, N'RESIDENCIA')",
            new { centerId, code = $"FUNC-CENTER-{suffix}", now });
        await connection.ExecuteAsync(
            "INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@unitId, @centerId, @code, @code, 'ACTIVE', @now, (SELECT servicio_codigo FROM dbo.servicios_centro WHERE centro_id = @centerId))",
            new { unitId, centerId, code = $"FUNC-UNIT-{suffix}", now });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@profileScopeId, @accountId, @centerId, 'ADMINISTRACION', 'ACTIVE', @now, @accountId)
            """, new { profileScopeId, accountId, centerId, now });
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (@id, @profileScopeId, @centerId, @unitId, @now, @accountId)
            """, new { id = Guid.NewGuid(), profileScopeId, centerId, unitId, now, accountId });

        return (externalSubject, profileScopeId, centerId, unitId);
    }

    public class WebAppFactory : WebApplicationFactory<Program>
    {
        public static string TestConnectionString =>
            Environment.GetEnvironmentVariable("RESIDAPP_TEST_CONNECTION_STRING")
            ?? "Server=ACER-ORLANDO;Database=ResidAppPruebas;Integrated Security=True;MultipleActiveResultSets=true;TrustServerCertificate=True";

        // Cadena con la que se conecta la aplicación. Por defecto es la de las pruebas (db_owner, para la que la seguridad por
        // filas es transparente). Con RESIDAPP_TEST_APP_CONNECTION_STRING la aplicación se conecta con el usuario limitado
        // (database/seguridad/crear_usuario_aplicacion.sql) mientras el sembrado y las comprobaciones siguen con TestConnectionString.
        public static string AppConnectionString =>
            Environment.GetEnvironmentVariable("RESIDAPP_TEST_APP_CONNECTION_STRING") ?? TestConnectionString;

        // Program.cs lee ConnectionStrings:ResidApp directamente sobre builder.Configuration antes de
        // builder.Build() (falla rápido si falta). Las sobrescrituras de WebApplicationFactory vía
        // ConfigureWebHost/ConfigureAppConfiguration solo se aplican en el momento de Build(), demasiado
        // tarde para ese chequeo — por eso se fija aquí como variable de entorno del proceso, que
        // CreateBuilder(args) sí incorpora desde el arranque, sea cual sea el entorno (Development o no).
        public WebAppFactory() =>
            Environment.SetEnvironmentVariable("ConnectionStrings__ResidApp", AppConnectionString);

        private static int _disposals;

        /// <summary>Suelta las copias de la aplicación creadas con WithWebHostBuilder: cada clase que las crea lo llama en su Dispose, que xUnit ejecuta tras cada prueba.
        /// También vacía la lista donde ASP.NET las guarda, que las sujetaría hasta el final de la clase (<see cref="SoltarAlParar"/>).</summary>
        public void DisposeCopies()
        {
            if (Factories.Count == 0)
            {
                return;
            }

            foreach (var copy in Factories)
            {
                copy.Dispose();
            }

            ((List<WebApplicationFactory<Program>>)typeof(WebApplicationFactory<Program>)
                .GetField("_derivedFactories", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(this)!).Clear();

            // Mientras quede memoria en el equipo, .NET aplaza la recogida completa: pidiendo una cada 25 veces, el pico de la suite baja de 5,6 a 3,2 GB y tarda lo mismo.
            if (Interlocked.Increment(ref _disposals) % 25 == 0)
            {
                GC.Collect();
            }
        }

        // En CreateHost y no en ConfigureWebHost, que sobrescriben las fábricas derivadas; WithWebHostBuilder también pasa por aquí.
        protected override IHost CreateHost(IHostBuilder builder)
        {
            builder.ConfigureServices(services =>
            {
                services.AddTransient<IStartupFilter, EntradaDePruebas>();
                services.AddTransient<IStartupFilter, SoltarAlParar>();
                // Sin caducidad no hay temporizador: el de HttpClient, de dos minutos, sujetaría la copia en memoria después de parada (SoltarAlParar).
                services.ConfigureHttpClientDefaults(client => client.SetHandlerLifetime(Timeout.InfiniteTimeSpan));
                // Estas cuatro tareas limpian toda la base con la hora real: a los 2 minutos de arrancar cerraban avisos, códigos y sesiones que las pruebas de integración, a la vez, crean
                // con una hora simulada. Single: si una deja de estar registrada en Program.cs, las pruebas no arrancan.
                foreach (var task in new[] { typeof(UnresolvedNoticeWorker), typeof(AccessCodePurgeWorker), typeof(EmailLogPurgeWorker), typeof(SessionCloseWorker) })
                {
                    services.Remove(services.Single(service => service.ImplementationType == task));
                }
            });
            return base.CreateHost(builder);
        }
    }
}
