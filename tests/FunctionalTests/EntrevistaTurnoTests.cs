using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResidApp.FunctionalTests;

/// <summary>La entrevista «Cuéntanos cómo es tu turno» (/entrevista-turno; docs/entrevista-turno/README.md): su propia clave, separada de la de CJ; nada se guarda sin aceptar
/// el texto de información; Orlando, con su clave de lectura, no recibe lo escrito hasta «Listo para Orlando»; la retirada lo borra. Solo texto inventado.
/// La carpeta de cada prueba es una temporal.</summary>
public sealed class EntrevistaTurnoTests : IClassFixture<ResidentsFlowTests.WebAppFactory>, IDisposable
{
    private const string ClavePersona = "clave-persona-de-prueba";
    private const string ClaveOrlando = "clave-orlando-de-prueba";
    private const string Pagina = "/entrevista-turno/turno.html";
    private const string Api = "/entrevista-turno/api/";

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "residapp-entrevista-" + Guid.NewGuid().ToString("N"));
    private readonly ResidentsFlowTests.WebAppFactory _baseFactory;
    private readonly List<WebApplicationFactory<Program>> _factories = [];
    private readonly WebApplicationFactory<Program> _factory;

    public EntrevistaTurnoTests(ResidentsFlowTests.WebAppFactory factory)
    {
        _baseFactory = factory;
        _factory = Factory(ClavePersona, ClaveOrlando);
    }

    public void Dispose()
    {
        // Cada servidor de WithWebHostBuilder deja vigilantes de ficheros abiertos: sin liberarlos, el CI de Linux se queda sin instancias de inotify (ver RespuestasCjTests).
        _factories.ForEach(f => f.Dispose());
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private WebApplicationFactory<Program> Factory(string clave, string claveOrlando)
    {
        var factory = _baseFactory.WithWebHostBuilder(builder => builder
            .UseSetting("EntrevistaTurno:Carpeta", _folder)
            .UseSetting("EntrevistaTurno:Clave", clave)
            .UseSetting("EntrevistaTurno:ClaveOrlando", claveOrlando));
        _factories.Add(factory);
        return factory;
    }

    private HttpClient NewClient(WebApplicationFactory<Program>? factory = null) =>
        (factory ?? _factory).CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

    private static string Token(string html) => Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<HttpResponseMessage> PostKeyAsync(HttpClient client, string form, string key, string? returnUrl = null)
    {
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = Token(await client.GetStringAsync(form)), ["clave"] = key };
        if (returnUrl is not null)
        {
            fields["returnUrl"] = returnUrl;
        }

        return await client.PostAsync(form, new FormUrlEncodedContent(fields));
    }

    private async Task<HttpClient> PersonaAsync()
    {
        var client = NewClient();
        var response = await PostKeyAsync(client, "/AccesoEntrevista", ClavePersona);
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(Pagina, response.Headers.Location?.OriginalString);
        return client;
    }

    private static StringContent Json(string json, string mediaType = "application/json") => new(json, Encoding.UTF8, mediaType);

    private static string Respuestas(string texto) =>
        "{\"documento\":\"turno\",\"cuestionario\":\"2026-12-14\",\"respuestas\":{\"A1\":{\"pregunta\":\"P\",\"relato\":\"" + texto + "\",\"respondida\":true}}}";

    private static Task<HttpResponseMessage> AceptarAsync(HttpClient client, string version = "2026-12-14") =>
        client.PutAsync(Api + "aceptar", Json("{\"version\":\"" + version + "\"}"));

    private static Task<HttpResponseMessage> ListoAsync(HttpClient client) => client.PutAsync(Api + "listo", Json("{}"));

    private static Task<HttpResponseMessage> RetirarAsync(HttpClient client) => client.DeleteAsync(Api + "respuestas");

    private Task<HttpResponseMessage> LecturaAsync(HttpMethod method, string? clave = ClaveOrlando, HttpClient? client = null)
    {
        var request = new HttpRequestMessage(method, Api + "lectura");
        if (clave is not null)
        {
            request.Headers.Add("X-Clave-Orlando", clave);
        }

        return (client ?? NewClient()).SendAsync(request);
    }

    private bool HayFichero(string nombre) => File.Exists(Path.Combine(_folder, nombre));

    [Fact]
    public async Task SinClave_LaPaginaRedirigeAlFormularioDeLaClave()
    {
        var response = await NewClient().GetAsync(Pagina);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.StartsWith("/AccesoEntrevista?returnUrl=", response.Headers.Location?.OriginalString);
    }

    [Theory]
    [InlineData("GET", "estado")]
    [InlineData("PUT", "respuestas")]
    [InlineData("PUT", "aceptar")]
    [InlineData("PUT", "listo")]
    [InlineData("DELETE", "respuestas")]
    public async Task SinClave_LaApiDa401_YNoGuardaNada(string method, string ruta)
    {
        var body = ruta == "respuestas" ? Respuestas("no") : ruta == "aceptar" ? "{\"version\":\"2026-12-14\"}" : "{}";
        var request = new HttpRequestMessage(new HttpMethod(method), Api + ruta) { Content = method is "GET" or "DELETE" ? null : Json(body) };

        var response = await NewClient().SendAsync(request);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.False(Directory.Exists(_folder));
    }

    [Fact]
    public async Task ConClave_LaPaginaSeSirve_SinCacheSinIndexarYSinRecursosDeOtrasWebs()
    {
        var response = await (await PersonaAsync()).GetAsync(Pagina);
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Cuéntanos cómo es tu turno", html);
        Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
        Assert.Contains("noindex", string.Join(",", response.Headers.GetValues("X-Robots-Tag")));
        Assert.DoesNotMatch("(src|href)=\"https?://", html);
        // Si no se puede leer lo guardado, la página lo dice (no lo muestra como si estuviera vacío).
        Assert.Contains("No se ha podido cargar lo que tienes guardado.", html);
    }

    [Fact]
    public async Task ClaveIncorrecta_NoDaAcceso()
    {
        var client = NewClient();

        var response = await PostKeyAsync(client, "/AccesoEntrevista", "otra-clave");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Clave incorrecta.", await response.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Pagina)).StatusCode);
    }

    [Fact]
    public async Task ClavePegadaConEspacios_DaAcceso()
    {
        var client = NewClient();

        var response = await PostKeyAsync(client, "/AccesoEntrevista", "  " + ClavePersona + " \t");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(Pagina)).StatusCode);
    }

    [Fact]
    public async Task SinClavesConfiguradas_NadieEntra_NiLaPersonaNiOrlando()
    {
        var factory = Factory("", "");
        var client = NewClient(factory);

        var response = await PostKeyAsync(client, "/AccesoEntrevista", "");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Pagina)).StatusCode);
        var lectura = new HttpRequestMessage(HttpMethod.Get, Api + "lectura");
        lectura.Headers.Add("X-Clave-Orlando", "");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.SendAsync(lectura)).StatusCode);
    }

    [Fact]
    public async Task LaClaveDeCj_NoAbreLaEntrevista()
    {
        var client = NewClient();
        Assert.Equal(HttpStatusCode.Redirect, (await PostKeyAsync(client, "/AccesoCj", "CJ123")).StatusCode);

        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync(Pagina)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync(Api + "estado")).StatusCode);
        Assert.Contains("Clave incorrecta.", await (await PostKeyAsync(client, "/AccesoEntrevista", "CJ123")).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LaClaveDeLaEntrevista_NoAbreLosDocumentosDeCj()
    {
        var client = await PersonaAsync();

        var page = await client.GetAsync("/pendientes-cj/index.html");
        Assert.Equal(HttpStatusCode.Redirect, page.StatusCode);
        Assert.StartsWith("/AccesoCj", page.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/pendientes-cj/api/respuestas/medicacion-primera-ronda-cj")).StatusCode);
        Assert.Contains("Clave incorrecta.", await (await PostKeyAsync(client, "/AccesoCj", ClavePersona)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task LaVueltaTrasLaClave_SoloVaAPaginasDeLaEntrevista()
    {
        var response = await PostKeyAsync(NewClient(), "/AccesoEntrevista", ClavePersona, "/pendientes-cj/index.html");

        Assert.Equal(Pagina, response.Headers.Location?.OriginalString);
    }

    [Fact]
    public async Task GuardarSinAceptar_DaConflicto_YNoGuardaNada()
    {
        var client = await PersonaAsync();

        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync(Api + "respuestas", Json(Respuestas("antes de aceptar")))).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await ListoAsync(client)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync(Api + "estado")).StatusCode);
        Assert.False(HayFichero("turno.json"));
    }

    [Fact]
    public async Task Aceptar_Guardar_YRecuperarLoGuardado()
    {
        var client = await PersonaAsync();

        Assert.Equal(HttpStatusCode.NoContent, (await AceptarAsync(client)).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await client.PutAsync(Api + "respuestas", Json(Respuestas("Turno de noche con dos avisos a la vez")))).StatusCode);

        using var estado = JsonDocument.Parse(await client.GetStringAsync(Api + "estado"));
        var root = estado.RootElement;
        Assert.Equal("2026-12-14", root.GetProperty("aceptacion").GetProperty("version").GetString());
        Assert.Equal(JsonValueKind.Null, root.GetProperty("listo").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, root.GetProperty("ultimoCambio").ValueKind);
        Assert.Equal("Turno de noche con dos avisos a la vez",
            root.GetProperty("contenido").GetProperty("respuestas").GetProperty("A1").GetProperty("relato").GetString());
    }

    [Fact]
    public async Task Orlando_NoRecibeLoEscritoHastaQueEsteListo_YLaPrimeraFechaSeConserva()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Borrador que Orlando no debe ver")));

        using (var borrador = JsonDocument.Parse(await (await LecturaAsync(HttpMethod.Get)).Content.ReadAsStringAsync()))
        {
            Assert.Equal(JsonValueKind.Null, borrador.RootElement.GetProperty("contenido").ValueKind);
            Assert.Equal(JsonValueKind.Null, borrador.RootElement.GetProperty("listo").ValueKind);
            Assert.NotEqual(JsonValueKind.Null, borrador.RootElement.GetProperty("ultimoCambio").ValueKind);
            Assert.Equal("2026-12-14", borrador.RootElement.GetProperty("aceptacion").GetProperty("version").GetString());
        }

        Assert.Equal(HttpStatusCode.NoContent, (await ListoAsync(client)).StatusCode);
        using var listo = JsonDocument.Parse(await (await LecturaAsync(HttpMethod.Get)).Content.ReadAsStringAsync());
        Assert.Equal("Borrador que Orlando no debe ver",
            listo.RootElement.GetProperty("contenido").GetProperty("respuestas").GetProperty("A1").GetProperty("relato").GetString());
        var primera = listo.RootElement.GetProperty("listo").GetString();

        await client.PutAsync(Api + "respuestas", Json(Respuestas("Añadido después de Listo")));
        await ListoAsync(client);
        using var despues = JsonDocument.Parse(await (await LecturaAsync(HttpMethod.Get)).Content.ReadAsStringAsync());
        Assert.Equal(primera, despues.RootElement.GetProperty("listo").GetString());
        Assert.Contains("Añadido después de Listo", despues.RootElement.GetRawText());
    }

    [Fact]
    public async Task LaLecturaDeOrlando_ExigeSuClave_NoLaDeLaPersona()
    {
        var persona = await PersonaAsync();
        await AceptarAsync(persona);

        Assert.Equal(HttpStatusCode.Unauthorized, (await LecturaAsync(HttpMethod.Get, clave: null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LecturaAsync(HttpMethod.Get, clave: "otra")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LecturaAsync(HttpMethod.Get, clave: null, client: persona)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LecturaAsync(HttpMethod.Get, clave: ClavePersona)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await LecturaAsync(HttpMethod.Delete, clave: ClavePersona)).StatusCode);
        Assert.True(HayFichero("turno.json"));
        // La clave de Orlando no abre el formulario.
        Assert.Contains("Clave incorrecta.", await (await PostKeyAsync(NewClient(), "/AccesoEntrevista", ClaveOrlando)).Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Retirarse_BorraLoEscrito_YDejaSoloLaAnotacionSinContenido()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Texto que se retira")));
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Texto que se retira, segunda versión")));
        await ListoAsync(client);

        Assert.Equal(HttpStatusCode.NoContent, (await RetirarAsync(client)).StatusCode);

        Assert.Equal(HttpStatusCode.NoContent, (await client.GetAsync(Api + "estado")).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await LecturaAsync(HttpMethod.Get)).StatusCode);
        Assert.Equal(["registro.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
        var registro = await File.ReadAllTextAsync(Path.Combine(_folder, "registro.json"));
        Assert.DoesNotContain("Texto que se retira", registro);
        Assert.Contains("retirada", registro);
        Assert.Contains("aceptacion", registro);
        // Tras retirarse, no se guarda nada hasta volver a aceptar.
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsync(Api + "respuestas", Json(Respuestas("otra vez")))).StatusCode);
    }

    [Fact]
    public async Task OrlandoBorraAlCerrar_YNoQuedaContenido()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Texto que se borra al cerrar")));
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Texto que se borra al cerrar, bis")));

        Assert.Equal(HttpStatusCode.NoContent, (await LecturaAsync(HttpMethod.Delete)).StatusCode);

        Assert.Equal(["registro.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
        Assert.Contains("borrado", await File.ReadAllTextAsync(Path.Combine(_folder, "registro.json")));
    }

    [Fact]
    public async Task LasEscrituras_ExigenJsonValido_YUnTamanoMaximo()
    {
        var client = await PersonaAsync();

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.PutAsync(Api + "aceptar", Json("{\"version\":\"2026-12-14\"}", "text/plain"))).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.PutAsync(Api + "listo", new FormUrlEncodedContent([]))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await AceptarAsync(client, "<script>")).StatusCode);
        Assert.False(HayFichero("turno.json"));

        await AceptarAsync(client);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync(Api + "respuestas", Json("{\"respuestas\":[]}"))).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsync(Api + "respuestas", Json("no es json"))).StatusCode);
        var grande = Respuestas(new string('x', 300 * 1024));
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await client.PutAsync(Api + "respuestas", Json(grande))).StatusCode);
    }

    [Fact]
    public async Task SiLoGuardadoNoSePuedeLeer_LaApiFalla_YNoLoDaPorVacio()
    {
        var client = await PersonaAsync();
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(Path.Combine(_folder, "turno.json"), "{ esto no es json");

        var response = await client.GetAsync(Api + "estado");

        Assert.False(response.IsSuccessStatusCode);
        Assert.NotEqual(HttpStatusCode.NoContent, response.StatusCode);
    }

    [Theory]
    [InlineData("retirar")]
    [InlineData("borrar")]
    public async Task ConElDocumentoIlegible_RetirarseYBorrar_BorranIgualmente(string quien)
    {
        var client = await PersonaAsync();
        Directory.CreateDirectory(_folder);
        await File.WriteAllTextAsync(Path.Combine(_folder, "turno.json"), "{ ilegible: texto colado");
        await File.WriteAllTextAsync(Path.Combine(_folder, "turno.anterior.json"), "texto colado");
        await File.WriteAllTextAsync(Path.Combine(_folder, "turno.json.tmp"), "texto colado");

        var response = quien == "retirar" ? await RetirarAsync(client) : await LecturaAsync(HttpMethod.Delete);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(["registro.json"], Directory.GetFiles(_folder).Select(Path.GetFileName));
    }

    [Fact]
    public async Task ConElRegistroIlegible_RetirarseBorraLoEscrito_YLoApartaSinTocarlo()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Texto que se retira")));
        await File.WriteAllTextAsync(Path.Combine(_folder, "registro.json"), "[ roto");

        Assert.Equal(HttpStatusCode.NoContent, (await RetirarAsync(client)).StatusCode);

        Assert.False(HayFichero("turno.json") || HayFichero("turno.anterior.json"));
        Assert.Contains("retirada", await File.ReadAllTextAsync(Path.Combine(_folder, "registro.json")));
        Assert.Single(Directory.GetFiles(_folder, "registro.ilegible-*.json"));
        Assert.DoesNotContain(Directory.GetFiles(_folder), f => File.ReadAllText(f).Contains("Texto que se retira"));
    }

    [Fact]
    public async Task TrasQuitarUnDatoColado_DosGuardados_LoSacanTambienDeLaCopiaAnterior()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Dato colado inventado")));

        await client.PutAsync(Api + "respuestas", Json(Respuestas("Sin el dato")));
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Sin el dato, otro cambio")));

        Assert.DoesNotContain(Directory.GetFiles(_folder), f => File.ReadAllText(f).Contains("Dato colado inventado"));
    }

    [Fact]
    public async Task AceptarSinEscribir_YaDaFechaAlBorrador()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);

        using var lectura = JsonDocument.Parse(await (await LecturaAsync(HttpMethod.Get)).Content.ReadAsStringAsync());
        Assert.NotEqual(JsonValueKind.Null, lectura.RootElement.GetProperty("ultimoCambio").ValueKind);
    }

    [Fact]
    public async Task TrasRetirarseYVolverAAceptar_OrlandoNoVeNadaDeAntes()
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Lo de antes")));
        await ListoAsync(client);
        await RetirarAsync(client);

        await AceptarAsync(client);

        using var lectura = JsonDocument.Parse(await (await LecturaAsync(HttpMethod.Get)).Content.ReadAsStringAsync());
        Assert.Equal(JsonValueKind.Null, lectura.RootElement.GetProperty("listo").ValueKind);
        Assert.Equal(JsonValueKind.Null, lectura.RootElement.GetProperty("contenido").ValueKind);
    }

    [Theory]
    [InlineData("GET", "estado")]
    [InlineData("DELETE", "respuestas")]
    [InlineData("PUT", "respuestas")]
    public async Task LaClaveDeOrlando_NoAbreLaApiDeLaPersona(string method, string ruta)
    {
        var request = new HttpRequestMessage(new HttpMethod(method), Api + ruta) { Content = method is "GET" or "DELETE" ? null : Json(Respuestas("x")) };
        request.Headers.Add("X-Clave-Orlando", ClaveOrlando);

        Assert.Equal(HttpStatusCode.Unauthorized, (await NewClient().SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task AlCambiarLaClave_LaCookieYaConcedidaDejaDeValer()
    {
        var login = await PostKeyAsync(NewClient(), "/AccesoEntrevista", ClavePersona);
        var cookie = login.Headers.GetValues("Set-Cookie").Single(c => c.StartsWith("residapp_entrevista_acceso=", StringComparison.Ordinal)).Split(';')[0];
        var otra = NewClient(Factory("clave-nueva", ClaveOrlando));

        var request = new HttpRequestMessage(HttpMethod.Get, Api + "estado");
        request.Headers.Add("Cookie", cookie);

        Assert.Equal(HttpStatusCode.Unauthorized, (await otra.SendAsync(request)).StatusCode);
    }

    [Fact]
    public async Task LasRespuestasDeLaApi_TampocoSeGuardanEnCache()
    {
        var persona = await PersonaAsync();
        await AceptarAsync(persona);

        foreach (var response in new[] { await persona.GetAsync(Api + "estado"), await LecturaAsync(HttpMethod.Get), await NewClient().GetAsync(Api + "estado") })
        {
            Assert.Contains("no-store", response.Headers.CacheControl?.ToString());
            Assert.Contains("noindex", string.Join(",", response.Headers.GetValues("X-Robots-Tag")));
        }
    }

    [Fact]
    public async Task LaPagina_NoGuardaNadaEnElNavegador_YSuVersionDelAvisoSeAcepta()
    {
        var html = await (await PersonaAsync()).GetStringAsync(Pagina);

        Assert.DoesNotMatch("localStorage|sessionStorage|indexedDB", html);
        var aviso = Regex.Match(html, "data-aviso=\"([^\"]*)\"").Groups[1].Value;
        var client = await PersonaAsync();
        Assert.Equal(HttpStatusCode.NoContent, (await AceptarAsync(client, aviso)).StatusCode);
    }

    [Theory]
    [InlineData("aceptar")]
    [InlineData("listo")]
    [InlineData("respuestas")]
    public async Task UnFormularioDeOtraWeb_NoPuedeEscribir_PorqueNingunaEscrituraEsUnPost(string ruta)
    {
        var client = await PersonaAsync();
        await AceptarAsync(client);
        await client.PutAsync(Api + "respuestas", Json(Respuestas("Lo que había")));

        var response = await client.PostAsync(Api + ruta, new FormUrlEncodedContent(new Dictionary<string, string> { ["version"] = "2026-12-14" }));

        // Ninguna ruta de la entrevista acepta POST (lo contesta la ruta de reserva, con un 404): lo que importa es que no cambia nada.
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Contains("Lo que había", await client.GetStringAsync(Api + "estado"));
        Assert.Equal(JsonValueKind.Null, JsonDocument.Parse(await client.GetStringAsync(Api + "estado")).RootElement.GetProperty("listo").ValueKind);
    }

    [Fact]
    public async Task UnaRutaQueNoExiste_Da404_NoElInicioDeSesionDeLaAplicacion()
    {
        var response = await (await PersonaAsync()).GetAsync("/entrevista-turno/no-existe.html");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
