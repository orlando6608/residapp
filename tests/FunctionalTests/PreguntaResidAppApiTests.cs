using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResidApp.Web.Controllers;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;
using Xunit;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Pregunta a ResidApp» en Documentos de CJ (ADR 0022, etapa 1, paso 2), por HTTP: la puerta de la clave, los dos interruptores apagados por defecto, la cabecera propia,
/// cada lectura fallando, el borrado de verdad, que listar y quitar funcionan siempre, y que los registros no llevan nada de lo escrito, ni la etiqueta, ni la IP.
/// </summary>
public sealed class PreguntaResidAppApiTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>, IDisposable
{
    private const string Api = "/pendientes-cj/api/pregunta/";
    private const string Pagina = "/pendientes-cj/pregunta";
    private const string Token = "RequestVerificationToken";
    private const string Marca = "ZETACEBOLLAMORADA";

    private static readonly (string, string)[] Responsable =
    [
        (PreguntaResidAppController.ResponsableClave, "Responsable de prueba"),
        (PreguntaResidAppController.ContactoClave, "contacto@ejemplo.test"),
    ];

    private static readonly (string, string)[] Guardar = [(PreguntaResidAppController.GuardarClave, "true"), .. Responsable];

    private static readonly (string, string)[] Avance = [(PreguntaResidAppController.AvanceClave, "true"), .. Responsable];

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "residapp-pregunta-api-" + Guid.NewGuid().ToString("N"));
    private readonly List<WebApplicationFactory<Program>> _apps = [];

    private string Respuestas => Path.Combine(_raiz, "respuestas");

    private string Documentos => Path.Combine(_raiz, "documentos");

    private string Subcarpeta => Path.Combine(Respuestas, PreguntasGuardadasStore.Subcarpeta);

    public void Dispose()
    {
        // Cada servidor de prueba se libera: en el CI de Linux, los vigilantes de ficheros abiertos agotan el límite de inotify (ver RespuestasCjTests).
        foreach (var app in _apps)
        {
            app.Dispose();
        }

        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private WebApplicationFactory<Program> App(IEnumerable<(string Clave, string Valor)>? ajustes = null, Action<IWebHostBuilder>? mas = null)
    {
        var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PendientesCj:CarpetaRespuestas", Respuestas);
            foreach (var (clave, valor) in ajustes ?? [])
            {
                builder.UseSetting(clave, valor);
            }

            builder.ConfigureTestServices(services =>
                services.AddSingleton(sp => new CatalogoDocumentosCj(sp.GetRequiredService<RespuestasCjStore>(), Documentos)));
            mas?.Invoke(builder);
        });
        _apps.Add(app);
        return app;
    }

    private static async Task<HttpClient> ConClaveAsync(WebApplicationFactory<Program> app)
    {
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var form = await client.GetStringAsync("/AccesoCj");
        var token = Regex.Match(form, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;
        var response = await client.PostAsync("/AccesoCj", new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = token,
            ["clave"] = "CJ123",
        }));
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        // Los envíos de la página llevan, en esta cabecera, el token anti-CSRF que ella misma trae, como hace su script: aquí, todas las peticiones del cliente.
        var pagina = Regex.Match(await client.GetStringAsync(Pagina), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(pagina.Success, "La página no lleva el token anti-CSRF.");
        client.DefaultRequestHeaders.Add(Token, pagina.Groups[1].Value);
        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, string ruta, object cuerpo)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Api + ruta) { Content = JsonContent.Create(cuerpo) };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        return client.SendAsync(request);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private void PrepararDocumentos()
    {
        Directory.CreateDirectory(Documentos);
        Directory.CreateDirectory(Respuestas);
        foreach (var (nombre, titulo) in new[] { ("doc-a", "Documento A"), ("doc-b", "Documento B") })
        {
            File.WriteAllText(Path.Combine(Documentos, nombre + ".html"), $"<html><head><title>{titulo}</title></head><body><div data-doc=\"{nombre}\"></div></body></html>");
        }

        File.WriteAllText(Path.Combine(Documentos, "doc-a.notas.json"), """{"documento": "doc-a", "notas": {"q1": "Una nota"}}""");
        File.WriteAllText(Path.Combine(Respuestas, "doc-a.respuestas.json"),
            """{"documento": "doc-a", "guardado": "2026-12-20T10:00:00.000Z", "respondidas": 3, "total": 10, "respuestas": {}}""");
    }

    private IEnumerable<string> ContenidoDeTodosLosFicheros() =>
        Directory.Exists(_raiz) ? Directory.GetFiles(_raiz, "*", SearchOption.AllDirectories).Select(File.ReadAllText) : [];

    // ---- La puerta y el estado ----

    [Fact]
    public async Task SinLaClave_LaPaginaLlevaALaClave_YLaApiNoContesta()
    {
        // La página y la API no piden la sesión de ResidApp (SesionTests cuenta el controlador entre los públicos): las protege la clave de Documentos de CJ, en cada
        // acción. Una acción nueva cambia el número: revisa que también pida la clave antes de subirlo.
        var app = App();
        var client = app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        var acciones = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => e.Metadata.GetMetadata<ControllerActionDescriptor>()?.ControllerName == "PreguntaResidApp")
            .ToList();

        Assert.Equal(8, acciones.Count);
        foreach (var accion in acciones)
        {
            var metodo = accion.Metadata.GetMetadata<HttpMethodMetadata>()!.HttpMethods.Single();
            var ruta = "/" + accion.RoutePattern.RawText;
            var request = new HttpRequestMessage(new HttpMethod(metodo), ruta);
            if (metodo == HttpMethod.Post.Method)
            {
                request.Content = JsonContent.Create(new { texto = "¿Cómo cambio mi contraseña?" });
                request.Headers.Add(PreguntaResidAppController.Cabecera, "1");
            }

            var response = await client.SendAsync(request);
            var esperado = ruta == Pagina ? HttpStatusCode.Redirect : HttpStatusCode.Unauthorized;
            Assert.True(response.StatusCode == esperado, $"{metodo} {ruta} → {(int)response.StatusCode}");
            if (ruta == Pagina)
            {
                Assert.Equal("/AccesoCj?returnUrl=%2Fpendientes-cj%2Fpregunta", response.Headers.Location?.OriginalString);
            }
        }
    }

    [Fact]
    public async Task PorDefecto_LosDosInterruptoresEstanApagados_YNadaSeGuardaEnCache()
    {
        var response = await (await ConClaveAsync(App())).GetAsync(Api + "estado");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var estado = await JsonAsync(response);
        Assert.False(estado.GetProperty("guardar").GetBoolean());
        Assert.False(estado.GetProperty("avance").GetBoolean());
        Assert.Equal(JsonValueKind.Null, estado.GetProperty("responsable").ValueKind);
        Assert.Equal(DatosQueIdentifican.Maximo, estado.GetProperty("maximo").GetInt32());
        Assert.Equal(["queda", "notas", "avance"], estado.GetProperty("catalogo").EnumerateArray().Select(p => p.GetProperty("codigo").GetString()));
    }

    [Theory]
    [InlineData("true", null, null)]                                     // encendidos, pero sin responsable ni contacto
    [InlineData("true", "Responsable de prueba", null)]                  // falta el contacto
    [InlineData("true", null, "contacto@ejemplo.test")]                  // falta el responsable
    [InlineData("true", "   ", "contacto@ejemplo.test")]                 // un responsable que solo son espacios
    [InlineData("sí", "Responsable de prueba", "contacto@ejemplo.test")] // con los dos, pero un valor que no es «true»
    public async Task LosDosInterruptores_FallanCerrados(string valor, string? responsable, string? contacto)
    {
        PrepararDocumentos();
        var ajustes = new List<(string, string)> { (PreguntaResidAppController.GuardarClave, valor), (PreguntaResidAppController.AvanceClave, valor) };
        if (responsable is not null)
        {
            ajustes.Add((PreguntaResidAppController.ResponsableClave, responsable));
        }

        if (contacto is not null)
        {
            ajustes.Add((PreguntaResidAppController.ContactoClave, contacto));
        }

        var client = await ConClaveAsync(App(ajustes));

        var estado = await JsonAsync(await client.GetAsync(Api + "estado"));
        var opinion = await PostAsync(client, "opinion", new { soy = "cj", texto = "¿Cómo cambio mi contraseña?", fichas = new[] { "TOD-05" }, opinion = "sirve" });
        var queda = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = "queda" }));

        Assert.False(estado.GetProperty("guardar").GetBoolean());
        Assert.False(estado.GetProperty("avance").GetBoolean());
        Assert.Equal(JsonValueKind.Null, estado.GetProperty("responsable").ValueKind);
        Assert.Equal(JsonValueKind.Null, estado.GetProperty("contacto").ValueKind);
        Assert.Equal(HttpStatusCode.Conflict, opinion.StatusCode);
        Assert.False(Directory.Exists(Subcarpeta));
        Assert.True(queda.GetProperty("espera").GetBoolean());
        Assert.Equal(0, queda.GetProperty("lineas").GetArrayLength());
    }

    [Theory]
    [InlineData(PreguntaResidAppController.GuardarClave, "guardar", "true")]
    [InlineData(PreguntaResidAppController.AvanceClave, "avance", "true")]
    [InlineData(PreguntaResidAppController.GuardarClave, "guardar", "True")]  // bool.TryParse no distingue mayúsculas
    [InlineData(PreguntaResidAppController.AvanceClave, "avance", " true ")] // ni los espacios de los lados
    public async Task ConCualquierInterruptorEncendido_ElEstadoDaElResponsableYSuContacto(string clave, string propiedad, string valor)
    {
        var estado = await JsonAsync(await (await ConClaveAsync(App([(clave, valor), .. Responsable]))).GetAsync(Api + "estado"));

        Assert.True(estado.GetProperty(propiedad).GetBoolean());
        Assert.Equal("Responsable de prueba", estado.GetProperty("responsable").GetString());
        Assert.Equal("contacto@ejemplo.test", estado.GetProperty("contacto").GetString());
    }

    [Fact]
    public async Task ConSoloElGuardadoEncendido_ElAvanceSigueEsperando()
    {
        PrepararDocumentos();
        var client = await ConClaveAsync(App(Guardar));

        var estado = await JsonAsync(await client.GetAsync(Api + "estado"));
        Assert.False(estado.GetProperty("avance").GetBoolean());
        foreach (var codigo in new[] { "queda", "avance" })
        {
            var respuesta = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = codigo }));
            Assert.True(respuesta.GetProperty("espera").GetBoolean());
            Assert.Equal(0, respuesta.GetProperty("lineas").GetArrayLength());
        }
    }

    [Fact]
    public async Task ConSoloElAvanceEncendido_NoSeGuardaNada()
    {
        var client = await ConClaveAsync(App(Avance));

        var estado = await JsonAsync(await client.GetAsync(Api + "estado"));
        var opinion = await PostAsync(client, "opinion", new { soy = "cj", texto = "¿Cómo cambio mi contraseña?", fichas = new[] { "TOD-05" }, opinion = "sirve" });

        Assert.False(estado.GetProperty("guardar").GetBoolean());
        Assert.Equal(HttpStatusCode.Conflict, opinion.StatusCode);
        Assert.False(Directory.Exists(Subcarpeta));
    }

    [Fact]
    public void LaTareaDiariaDeLaPurga_EstaRegistrada()
    {
        Assert.Single(App().Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<PreguntasGuardadasPurgaWorker>());
    }

    [Fact]
    public async Task LasPeticiones_PidenLaCabeceraPropia_JsonYPocoTamano()
    {
        var client = await ConClaveAsync(App());

        var sinCabecera = await client.PostAsync(Api + "preguntar", JsonContent.Create(new { texto = "hola" }));
        var request = new HttpRequestMessage(HttpMethod.Post, Api + "preguntar") { Content = new StringContent("hola", Encoding.UTF8, "text/plain") };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        var sinJson = await client.SendAsync(request);
        var enorme = await PostAsync(client, "preguntar", new { texto = new string('a', 9000) });
        var larga = await PostAsync(client, "preguntar", new { texto = new string('a', DatosQueIdentifican.Maximo + 1) });
        var vacia = await PostAsync(client, "preguntar", new { texto = "   " });

        Assert.Equal(HttpStatusCode.Forbidden, sinCabecera.StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, sinJson.StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, enorme.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, larga.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, vacia.StatusCode);
    }

    [Theory]
    [InlineData("preguntar", null)]
    [InlineData("opinion", null)]
    [InlineData("guardadas", null)]
    [InlineData("quitar", null)]
    [InlineData("quitar-todas", null)]
    [InlineData("quitar-todas", "0")]
    [InlineData("quitar-todas", "true")]
    public async Task CadaPost_SinLaCabeceraPropia_NoHaceNada(string ruta, string? cabecera)
    {
        var client = await ConClaveAsync(App(Guardar));
        var guardada = await PostAsync(client, "opinion", new { soy = "cj", texto = "una", opinion = "sirve" });
        var id = (await JsonAsync(guardada)).GetProperty("id").GetString();
        var request = new HttpRequestMessage(HttpMethod.Post, Api + ruta) { Content = JsonContent.Create(new { soy = "cj", id, texto = "otra", opinion = "sirve" }) };
        if (cabecera is not null)
        {
            request.Headers.Add(PreguntaResidAppController.Cabecera, cabecera);
        }

        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(request)).StatusCode);
        Assert.Single(Directory.GetFiles(Subcarpeta));
    }

    [Theory]
    [InlineData("preguntar")]
    [InlineData("opinion")]
    [InlineData("guardadas")]
    [InlineData("quitar")]
    [InlineData("quitar-todas")]
    public async Task CadaPost_SinElTokenDeLaPagina_NoHaceNada(string ruta)
    {
        // Los envíos validan el token anti-CSRF que trae la página (decisión de Orlando, 2026-12-22, tras las alertas de CodeQL): sin él, o con el de otra visita, 400 y
        // sin explicación, que es lo que la página traduce por «vuelve a cargar la página».
        var app = App(Guardar);
        var client = await ConClaveAsync(app);
        var guardada = await PostAsync(client, "opinion", new { soy = "cj", texto = "una", opinion = "sirve" });
        var id = (await JsonAsync(guardada)).GetProperty("id").GetString();
        var deOtraVisita = (await ConClaveAsync(app)).DefaultRequestHeaders.GetValues(Token).Single();

        foreach (var token in new[] { null, deOtraVisita })
        {
            client.DefaultRequestHeaders.Remove(Token);
            if (token is not null)
            {
                client.DefaultRequestHeaders.Add(Token, token);
            }

            var response = await PostAsync(client, ruta, new { soy = "cj", id, texto = "otra", opinion = "sirve" });
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("", await response.Content.ReadAsStringAsync());
        }

        Assert.Single(Directory.GetFiles(Subcarpeta));
    }

    [Fact]
    public async Task CadaRespuestaDeLaApi_PideNoGuardarseEnElNavegador()
    {
        PrepararDocumentos();
        var client = await ConClaveAsync(App(Guardar));
        var guardada = await PostAsync(client, "opinion", new { soy = "cj", texto = "una", opinion = "sirve" });
        var id = (await JsonAsync(guardada)).GetProperty("id").GetString();

        var respuestas = new List<HttpResponseMessage>
        {
            guardada,
            await client.GetAsync(Api + "estado"),
            await PostAsync(client, "preguntar", new { catalogo = "notas" }),
            await PostAsync(client, "guardadas", new { soy = "cj" }), // lleva el texto de lo guardado
            await PostAsync(client, "preguntar", new { texto = "DNI 12345678Z" }),
            await PostAsync(client, "opinion", new { soy = "otro", texto = "una", opinion = "sirve" }),
            await PostAsync(client, "quitar", new { soy = "cj", id }),
            await PostAsync(client, "quitar", new { soy = "cj", id }),
            await PostAsync(client, "quitar-todas", new { soy = "cj" }),
            await client.PostAsync(Api + "preguntar", JsonContent.Create(new { texto = "sin cabecera" })),
        };

        Assert.Equal(
            [HttpStatusCode.Created, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity, HttpStatusCode.BadRequest,
             HttpStatusCode.NoContent, HttpStatusCode.NotFound, HttpStatusCode.NoContent, HttpStatusCode.Forbidden],
            respuestas.Select(r => r.StatusCode));
        Assert.All(respuestas, r => Assert.True(r.Headers.CacheControl?.NoStore, $"{(int)r.StatusCode} sin no-store"));
    }

    // ---- Preguntar ----

    [Fact]
    public async Task UnaPreguntaEscrita_DevuelveLasFichasCompletas_ConSuEnlace()
    {
        var response = await PostAsync(await ConClaveAsync(App()), "preguntar", new { texto = "¿Cómo cambio mi contraseña?" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var respuesta = await JsonAsync(response);
        Assert.Equal("fichas", respuesta.GetProperty("tipo").GetString());
        Assert.True(respuesta.GetProperty("encaja").GetBoolean());
        var ficha = respuesta.GetProperty("fichas")[0];
        Assert.Equal("TOD-05", ficha.GetProperty("codigo").GetString());
        Assert.Equal("/Guia/para-todos#TOD-05", ficha.GetProperty("enlace").GetString());
        Assert.Equal("Para todos", ficha.GetProperty("guia").GetString());
        Assert.NotEqual(0, ficha.GetProperty("pasos").GetArrayLength());
        Assert.True(ficha.TryGetProperty("despues", out _));
        Assert.True(ficha.TryGetProperty("dudas", out _));
    }

    [Fact]
    public async Task UnaPreguntaConDatosQueIdentifican_NoSeBusca_YElMensajeNoLaRepite()
    {
        var response = await PostAsync(await ConClaveAsync(App()), "preguntar", new { texto = "una residente con DNI 12345678Z" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var cuerpo = await response.Content.ReadAsStringAsync();
        Assert.Contains("No se ha buscado nada", cuerpo);
        Assert.DoesNotContain("12345678Z", cuerpo);
        Assert.DoesNotContain("residente con", cuerpo);
    }

    [Fact]
    public async Task ElCatalogo_SeReconoceEscrito_YConElAvanceApagadoEspera_SinNingunaCifra()
    {
        PrepararDocumentos();
        var client = await ConClaveAsync(App());

        foreach (var texto in new[] { "¿Qué me queda por contestar?", "¿Qué ha contestado CJ?" })
        {
            var respuesta = await JsonAsync(await PostAsync(client, "preguntar", new { texto }));
            Assert.Equal("catalogo", respuesta.GetProperty("tipo").GetString());
            Assert.True(respuesta.GetProperty("espera").GetBoolean());
            Assert.Equal(CatalogoDocumentosCj.EsperaAceptacion, respuesta.GetProperty("resumen").GetString());
            Assert.Equal(0, respuesta.GetProperty("lineas").GetArrayLength());
        }

        var notas = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = "notas" }));
        Assert.False(notas.GetProperty("espera").GetBoolean());
        Assert.Equal("Documento A", notas.GetProperty("lineas")[0].GetProperty("titulo").GetString());
    }

    [Fact]
    public async Task ConElAvanceEncendido_ContestaConLosDocumentos()
    {
        PrepararDocumentos();
        var client = await ConClaveAsync(App(Avance));

        var queda = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = "queda" }));
        var avance = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = "avance" }));

        Assert.Equal("Te quedan 2 documentos por terminar.", queda.GetProperty("resumen").GetString());
        Assert.Equal("3 de 10 contestadas. Último cambio: 20 de diciembre de 2026.", avance.GetProperty("lineas")[0].GetProperty("texto").GetString());
        Assert.Equal("/pendientes-cj/doc-a.html", avance.GetProperty("lineas")[0].GetProperty("enlace").GetString());
    }

    [Fact]
    public async Task CadaLecturaDelCatalogoFallando_LoDice()
    {
        // Sin la carpeta de los documentos: ni «no hay notas» ni «no te queda nada».
        var client = await ConClaveAsync(App(Avance));

        var notas = await PostAsync(client, "preguntar", new { catalogo = "notas" });
        var queda = await PostAsync(client, "preguntar", new { catalogo = "queda" });
        var avance = await PostAsync(client, "preguntar", new { texto = "¿Qué ha contestado CJ?" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, notas.StatusCode);
        Assert.Equal("No se han podido consultar las notas de ingeniería. Vuelve a intentarlo.", (await JsonAsync(notas)).GetProperty("mensaje").GetString());
        foreach (var response in new[] { queda, avance })
        {
            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal("No se ha podido consultar el avance de los documentos. Vuelve a intentarlo.", (await JsonAsync(response)).GetProperty("mensaje").GetString());
        }

        // Unas respuestas ilegibles: la línea de ese documento lo dice.
        PrepararDocumentos();
        File.WriteAllText(Path.Combine(Respuestas, "doc-a.respuestas.json"), "{ roto");
        var conFallo = await JsonAsync(await PostAsync(client, "preguntar", new { catalogo = "avance" }));
        var linea = conFallo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("titulo").GetString() == "Documento A");
        Assert.True(linea.GetProperty("fallo").GetBoolean());
        Assert.Contains("No se ha podido leer el avance de 1 documento", conFallo.GetProperty("resumen").GetString());
    }

    // ---- Opinión, lista y quitar ----

    [Fact]
    public async Task ConElGuardadoApagado_LaOpinionNoGuardaNada()
    {
        var response = await PostAsync(await ConClaveAsync(App()), "opinion", new { soy = "cj", texto = Marca, opinion = "sirve" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain(ContenidoDeTodosLosFicheros(), c => c.Contains(Marca));
    }

    [Fact]
    public async Task ConElGuardadoApagado_ElConflictoLlegaAntesDeMirarLoEscrito()
    {
        // Con un DNI daría 422 si se mirara el texto: apagado, ni se mira.
        var response = await PostAsync(await ConClaveAsync(App()), "opinion", new { soy = "otro", texto = "DNI 12345678Z", opinion = "quizá" });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.DoesNotContain("12345678Z", await response.Content.ReadAsStringAsync());
        Assert.False(Directory.Exists(Subcarpeta));
    }

    [Fact]
    public async Task SiNoSePuedeGuardar_LoDice_SinDejarNada()
    {
        Directory.CreateDirectory(Respuestas);
        File.WriteAllText(Subcarpeta, "un fichero donde debería ir la carpeta");

        var response = await PostAsync(await ConClaveAsync(App(Guardar)), "opinion", new { soy = "cj", texto = "pregunta " + Marca, opinion = "sirve" });

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal("No se ha podido guardar. Vuelve a intentarlo.", (await JsonAsync(response)).GetProperty("mensaje").GetString());
        Assert.DoesNotContain(ContenidoDeTodosLosFicheros(), c => c.Contains(Marca));
    }

    [Fact]
    public async Task LosLimites_JustoEnElLimiteVale_YUnoMasNo()
    {
        var client = await ConClaveAsync(App(Guardar));
        var seiscientos = new string('a', DatosQueIdentifican.Maximo);

        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, "preguntar", new { texto = seiscientos })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, "opinion",
            new { soy = "cj", texto = seiscientos, fichas = new[] { "TOD-01", "TOD-02", "TOD-03" }, opinion = "sirve", comentario = seiscientos })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, "opinion", new { soy = "cj", texto = seiscientos + "a", opinion = "sirve" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, "opinion", new { soy = "cj", texto = "una", opinion = "sirve", comentario = seiscientos + "a" })).StatusCode);
        Assert.Single(Directory.GetFiles(Subcarpeta));
    }

    [Theory]
    [InlineData("quitar", """{"id": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""")]
    [InlineData("quitar", """{"soy": "cj"}""")]
    [InlineData("quitar", """{"soy": "cj", "id": ""}""")]
    [InlineData("quitar", """{"soy": "cj", "id": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""")]
    [InlineData("quitar", """{"soy": "cj", "id": "aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}""")]
    [InlineData("quitar", """{"soy": "cj", "id": "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA"}""")]
    [InlineData("quitar", """{"soy": "cj", "id": "../../aviso-pendiente"}""")]
    [InlineData("guardadas", """{}""")]
    [InlineData("guardadas", """{"soy": "CJ"}""")]
    [InlineData("quitar-todas", """{}""")]
    [InlineData("quitar-todas", """{"soy": "*"}""")]
    public async Task SinEtiquetaOConUnIdQueNoLoEs_NoSeLeeNiSeQuitaNada(string ruta, string json)
    {
        var client = await ConClaveAsync(App(Guardar));
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, "opinion", new { soy = "cj", texto = "una", opinion = "sirve" })).StatusCode);
        var request = new HttpRequestMessage(HttpMethod.Post, Api + ruta) { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        Assert.Single(Directory.GetFiles(Subcarpeta));
    }

    [Fact]
    public async Task GuardarListarYQuitar_BorraDeVerdad()
    {
        var client = await ConClaveAsync(App(Guardar));

        var guardada = await PostAsync(client, "opinion", new { soy = "cj", texto = "pregunta " + Marca, fichas = new[] { "TOD-05" }, opinion = "no-sirve", comentario = "comentario " + Marca });
        Assert.Equal(HttpStatusCode.Created, guardada.StatusCode);
        var id = (await JsonAsync(guardada)).GetProperty("id").GetString()!;
        Assert.Contains(ContenidoDeTodosLosFicheros(), c => c.Contains(Marca));

        var lista = await JsonAsync(await PostAsync(client, "guardadas", new { soy = "cj" }));
        var pregunta = Assert.Single(lista.GetProperty("preguntas").EnumerateArray());
        Assert.Equal("pregunta " + Marca, pregunta.GetProperty("texto").GetString());
        Assert.Equal(0, (await JsonAsync(await PostAsync(client, "guardadas", new { soy = "orlando" }))).GetProperty("preguntas").GetArrayLength());

        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, "quitar", new { soy = "orlando", id })).StatusCode);
        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, "quitar", new { soy = "cj", id })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PostAsync(client, "quitar", new { soy = "cj", id })).StatusCode);
        Assert.DoesNotContain(ContenidoDeTodosLosFicheros(), c => c.Contains(Marca));
    }

    [Fact]
    public async Task UnComentarioConDatosQueIdentifican_NoSeGuarda()
    {
        var response = await PostAsync(await ConClaveAsync(App(Guardar)), "opinion",
            new { soy = "cj", texto = "¿Cómo cambio mi contraseña?", opinion = "sirve", comentario = "llamad al 600 123 456" });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        var cuerpo = await response.Content.ReadAsStringAsync();
        Assert.Contains("No se ha guardado nada", cuerpo);
        Assert.DoesNotContain("600 123 456", cuerpo);
        Assert.False(Directory.Exists(Subcarpeta));
    }

    public static readonly TheoryData<string> OpinionesNoValidas =
    [
        """{"soy": "otro", "texto": "hola", "opinion": "sirve"}""",
        """{"soy": "cj", "texto": "hola", "opinion": "quizá"}""",
        """{"soy": "cj", "opinion": "sirve"}""",
        """{"soy": "cj", "texto": "hola", "fichas": ["XXX-99"], "opinion": "sirve"}""",
        """{"soy": "cj", "texto": "hola", "fichas": ["TOD-01", "TOD-02", "TOD-03", "TOD-04"], "opinion": "sirve"}""",
        """{"soy": "cj", "catalogo": "otra", "opinion": "sirve"}""",
        """{"soy": "cj", "catalogo": "notas", "fichas": ["TOD-05"], "opinion": "sirve"}""",
        """{"soy": "cj", "texto": "hola", "fichas": "TOD-05", "opinion": "sirve"}""",
    ];

    [Theory]
    [MemberData(nameof(OpinionesNoValidas))]
    public async Task SoloSeGuardaLoQueTieneSentido(string json)
    {
        var client = await ConClaveAsync(App(Guardar));
        var request = new HttpRequestMessage(HttpMethod.Post, Api + "opinion") { Content = new StringContent(json, Encoding.UTF8, "application/json") };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");

        Assert.Equal(HttpStatusCode.BadRequest, (await client.SendAsync(request)).StatusCode);
        Assert.False(Directory.Exists(Subcarpeta));
    }

    [Fact]
    public async Task ListarQuitarYPurgar_FuncionanConElGuardadoApagado()
    {
        var conGuardado = await ConClaveAsync(App(Guardar));
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(conGuardado, "opinion", new { soy = "orlando", catalogo = "notas", opinion = "sirve" })).StatusCode);
        var otra = await PostAsync(conGuardado, "opinion", new { soy = "orlando", texto = "otra", opinion = "no-sirve" });
        var id = (await JsonAsync(otra)).GetProperty("id").GetString();
        var caducada = Path.Combine(Subcarpeta, "2020-01-01_orlando_" + new string('e', 32) + ".json");
        File.WriteAllText(caducada, "{}");

        var apagado = await ConClaveAsync(App());
        Assert.Equal(2, (await JsonAsync(await PostAsync(apagado, "guardadas", new { soy = "orlando" }))).GetProperty("preguntas").GetArrayLength());
        Assert.False(File.Exists(caducada));

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(apagado, "quitar", new { soy = "orlando", id })).StatusCode);
        var lista = await JsonAsync(await PostAsync(apagado, "guardadas", new { soy = "orlando" }));
        var pregunta = Assert.Single(lista.GetProperty("preguntas").EnumerateArray());
        Assert.Equal("¿Dónde hay notas de ingeniería?", pregunta.GetProperty("catalogo").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(apagado, "quitar-todas", new { soy = "orlando" })).StatusCode);
        Assert.Equal(0, (await JsonAsync(await PostAsync(apagado, "guardadas", new { soy = "orlando" }))).GetProperty("preguntas").GetArrayLength());
    }

    [Fact]
    public async Task SiLaListaNoSePuedeCargar_LoDice_YQuitarTodasSigueFuncionando()
    {
        Directory.CreateDirectory(Subcarpeta);
        var hoy = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, ResidApp.Shared.CenterTime.Madrid).DateTime);
        File.WriteAllText(Path.Combine(Subcarpeta, $"{hoy:yyyy-MM-dd}_cj_{new string('f', 32)}.json"), "{ roto " + Marca);
        var client = await ConClaveAsync(App());

        var lista = await PostAsync(client, "guardadas", new { soy = "cj" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, lista.StatusCode);
        Assert.Equal("No se han podido cargar tus preguntas guardadas. Vuelve a intentarlo.", (await JsonAsync(lista)).GetProperty("mensaje").GetString());

        Assert.Equal(HttpStatusCode.NoContent, (await PostAsync(client, "quitar-todas", new { soy = "cj" })).StatusCode);
        Assert.DoesNotContain(ContenidoDeTodosLosFicheros(), c => c.Contains(Marca));
        Assert.Equal(HttpStatusCode.OK, (await PostAsync(client, "guardadas", new { soy = "cj" })).StatusCode);
    }

    // ---- Registros y límite ----

    [Fact]
    public async Task LosRegistros_NoLlevanNadaDeLoEscrito_NiLaEtiqueta_NiLaIp()
    {
        var registro = new Registro();
        var client = await ConClaveAsync(App(Guardar.Concat(Avance), builder => Capturar(builder, registro, IPAddress.Parse("203.0.113.7"))));

        await PostAsync(client, "preguntar", new { texto = "¿Cómo cambio mi contraseña? " + Marca });
        await PostAsync(client, "preguntar", new { texto = Marca + " con DNI 12345678Z" });
        var roto = new HttpRequestMessage(HttpMethod.Post, Api + "preguntar") { Content = new StringContent("{\"texto\": \"" + Marca, Encoding.UTF8, "application/json") };
        roto.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        await client.SendAsync(roto);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await PostAsync(client, "preguntar", new { texto = Marca + new string('x', 9000) })).StatusCode);
        var texto = new HttpRequestMessage(HttpMethod.Post, Api + "preguntar") { Content = new StringContent(Marca + " orlando", Encoding.UTF8, "text/plain") };
        texto.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await client.SendAsync(texto)).StatusCode);
        await PostAsync(client, "preguntar", new { catalogo = "queda" }); // sin la carpeta de los documentos: 503
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, "opinion", new { soy = "orlando", texto = Marca, opinion = "sirve", comentario = "nota " + Marca })).StatusCode);
        await PostAsync(client, "opinion", new { soy = "orlando", texto = Marca, opinion = "sirve", comentario = "correo " + Marca + "@ejemplo.test" });
        File.WriteAllText(Path.Combine(Subcarpeta, $"{DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-1)):yyyy-MM-dd}_orlando_{new string('a', 32)}.json"), "{ roto");
        await PostAsync(client, "guardadas", new { soy = "orlando" }); // ilegible: 503
        Assert.Equal(HttpStatusCode.Created, (await PostAsync(client, "opinion", new { soy = "cj", texto = Marca, opinion = "no-sirve" })).StatusCode);
        await PostAsync(client, "guardadas", new { soy = "cj" });
        await PostAsync(client, "quitar-todas", new { soy = "cj" });
        // Sin el token anti-CSRF, el filtro de ASP.NET Core lo rechaza antes de la acción y anota el motivo, sin nada de lo enviado.
        client.DefaultRequestHeaders.Remove(Token);
        Assert.Equal(HttpStatusCode.BadRequest, (await PostAsync(client, "opinion", new { soy = "orlando", texto = Marca, opinion = "sirve" })).StatusCode);
        Assert.Contains(registro.Lineas, l => l.Contains("antiforgery", StringComparison.OrdinalIgnoreCase));

        Assert.NotEmpty(registro.Lineas);
        // La etiqueta «cj» no se puede buscar sola (está en la dirección /pendientes-cj): se busca como sale en el nombre de los ficheros.
        Assert.DoesNotContain(registro.Lineas, l => l.Contains("_cj_", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registro.Lineas, l => l.Contains(Marca, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registro.Lineas, l => l.Contains("12345678Z", StringComparison.Ordinal));
        Assert.DoesNotContain(registro.Lineas, l => l.Contains("orlando", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(registro.Lineas, l => l.Contains("203.0.113.7", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ElLimiteDePeticiones_PorIp_SinAnotarla()
    {
        var registro = new Registro();
        var client = await ConClaveAsync(App([("PendientesCj:Pregunta:PeticionesPorMinuto", "2")], builder => Capturar(builder, registro, IPAddress.Parse("203.0.113.9"))));

        var estados = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            estados.Add((await PostAsync(client, "preguntar", new { texto = "¿Cómo cambio mi contraseña? " + Marca })).StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], estados);
        Assert.DoesNotContain(registro.Lineas, l => l.Contains("203.0.113.9", StringComparison.Ordinal));
        Assert.DoesNotContain(registro.Lineas, l => l.Contains(Marca, StringComparison.OrdinalIgnoreCase));
    }

    // ---- La página ----

    [Fact]
    public async Task LaPagina_SeSirveConSuAvisoFijo_YNoGuardaNadaEnElNavegador()
    {
        var app = App();
        var sinClave = await app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }).GetAsync(Pagina);
        var response = await (await ConClaveAsync(app)).GetAsync(Pagina);

        Assert.Equal(HttpStatusCode.Redirect, sinClave.StatusCode);
        Assert.Equal("/AccesoCj?returnUrl=%2Fpendientes-cj%2Fpregunta", sinClave.Headers.Location?.OriginalString);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        // La única cookie que podría poner es la técnica del token anti-CSRF, y esa ya la puso el formulario de la clave.
        Assert.False(response.Headers.Contains("Set-Cookie"));
        var html = await response.Content.ReadAsStringAsync();
        Assert.Contains("<title>Pregunta a ResidApp</title>", html);
        Assert.Contains("Lo he leído", html);
        Assert.Contains(">Soy CJ<", html);
        Assert.Contains(">Soy Orlando<", html);
        Assert.Contains("Si te viene a la cabeza un paciente real, cambia el caso entero, no solo el nombre. No lo uses con gente cerca ni en el hospital.", html);
        Assert.Equal(2, Regex.Matches(html, "<textarea[^>]*autocomplete=\"off\"").Count);
        Assert.Equal(2, Regex.Matches(html, "<textarea").Count);
        foreach (var almacen in new[] { "localStorage", "sessionStorage", "indexedDB", "document.cookie", "serviceWorker", "innerHTML" })
        {
            Assert.DoesNotContain(almacen, html);
        }

        Assert.Contains("localService", html);
        Assert.Contains("frase.voice = voz", html);
    }

    [Fact]
    public async Task LaPagina_EsUnaVistaDelServidor_ConSuTokenYElNonceDeSuScript()
    {
        // Vista del servidor y no HTML estático, para llevar el token anti-CSRF de sus envíos (decisión de Orlando, 2026-12-22, tras las alertas de CodeQL). Con ella le llega
        // la política de contenido de la aplicación: su script solo se ejecuta con el nonce de la petición.
        var response = await (await ConClaveAsync(App())).GetAsync(Pagina);
        // El HTML escribe el nonce con entidades (+ como &#x2B;); el navegador las decodifica al comparar.
        var html = WebUtility.HtmlDecode(await response.Content.ReadAsStringAsync());
        var nonce = Regex.Match(response.Headers.GetValues("Content-Security-Policy").Single(), "'nonce-([^']+)'").Groups[1].Value;

        Assert.Single(Regex.Matches(html, "<input[^>]*name=\"__RequestVerificationToken\""));
        Assert.Contains("const token = document.querySelector('input[name=\"__RequestVerificationToken\"]')?.value ?? \"\";", html);
        Assert.Contains("RequestVerificationToken: token", html);
        // El formulario lo envía el script: sin action ni method, ni otro token del ayudante de formularios de Razor.
        Assert.Contains("<form id=\"formulario\" class=\"caja\" novalidate>", html);
        Assert.NotEqual("", nonce);
        Assert.Single(Regex.Matches(html, "<script"));
        Assert.Contains("<script nonce=\"" + nonce + "\">", html);
    }

    [Fact]
    public async Task LaPagina_UsaElMismoPatronQueElServidor()
    {
        // En la vista cada arroba va doble, como pide Razor: se compara la página que recibe el navegador.
        var html = await (await ConClaveAsync(App())).GetStringAsync(Pagina);

        Assert.Contains("String.raw`" + DatosQueIdentifican.Patron + "`", html);
        Assert.Contains("maxlength=\"" + DatosQueIdentifican.Maximo + "\"", html);
    }

    [Fact]
    public async Task LaPrimeraCapa_DiceLoQuePideLaLecturaDePrivacidad()
    {
        var html = await (await ConClaveAsync(App())).GetStringAsync(Pagina);

        // Lo que vale siempre.
        Assert.Contains("Azure (Microsoft), donde está el servidor, recibe tu dirección de internet (IP), como en cualquier visita, y puede anotarla en sus registros técnicos.", html);
        Assert.Contains("Aparte de esta página, Orlando recibe un correo", html);
        // Con el guardado encendido: qué, para qué, la base, que es voluntario, cuánto tiempo y quién lo lee.
        Assert.Contains("Es voluntario: la página funciona igual sin dar tu opinión.", html);
        Assert.Contains("Se guarda porque lo has aceptado por escrito.", html);
        Assert.Contains("Cuánto tiempo: como mucho 6 meses", html);
        Assert.Contains("No es privado entre CJ y Orlando", html);
        // Con el avance encendido: la base y que no sirve para evaluar a CJ.
        Assert.Contains("Se consultan porque CJ lo ha aceptado por escrito.", html);
        Assert.Contains("no para evaluar a CJ", html);
        // Con cualquiera de los dos: el responsable, cómo retirar lo aceptado, los derechos y la reclamación.
        Assert.Matches("<p data-si=\"informar\">Responsable: <span data-responsable></span> \\(<span data-contacto></span>\\)\\.[^<]*retirarlo no afecta a lo hecho antes"
            + "[^<]*Agencia Española de Protección de Datos", html);
        Assert.Contains("\"informar\": estado.guardar || estado.avance", html);
    }

    [Fact]
    public async Task ElIndice_EnlazaLaPagina()
    {
        var client = await ConClaveAsync(App());
        var html = await client.GetStringAsync("/pendientes-cj/index.html");

        Assert.Contains("href=\"pregunta\"", html);
        // El enlace es relativo: desde el índice lleva a la página.
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync(new Uri(new Uri(client.BaseAddress!, "/pendientes-cj/index.html"), "pregunta"))).StatusCode);
        Assert.Contains("<h2>Pregunta a ResidApp</h2>", html);
    }

    // ---- Ayudantes ----

    private static void Capturar(IWebHostBuilder builder, Registro registro, IPAddress ip)
    {
        builder.ConfigureLogging(logging => logging.AddProvider(registro).AddFilter<Registro>(null, LogLevel.Trace));
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpFija(ip)));
    }

    /// <summary>Todo lo que se registra, en cualquier nivel, también las excepciones y los ámbitos (en Azure pueden ir en cada línea).</summary>
    private sealed class Registro : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _lineas = new();

        public IReadOnlyCollection<string> Lineas => [.. _lineas];

        public ILogger CreateLogger(string categoryName) => new Capturador(categoryName, _lineas);

        public void Dispose()
        {
        }

        private sealed class Capturador(string categoria, ConcurrentQueue<string> lineas) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                lineas.Enqueue($"{categoria} ámbito: {state}");
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lineas.Enqueue($"{categoria} {logLevel}: {formatter(state, exception)} {exception}");
        }
    }

    /// <summary>Da a cada petición una IP conocida, para comprobar que no acaba en ningún registro (en el servidor de pruebas no hay ninguna).</summary>
    private sealed class IpFija(IPAddress ip) : IStartupFilter
    {
        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, siguiente) =>
            {
                context.Connection.RemoteIpAddress = ip;
                return siguiente(context);
            });
            next(app);
        };
    }
}
