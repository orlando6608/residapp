using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.Mvc.ViewEngines;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Logging;
using ResidApp.IA;
using ResidApp.Web.Controllers;
using ResidApp.Web.Pregunta;
using Xunit;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Las respuestas con IA de «Pregunta a ResidApp» (ADR 0023; lectura del DPO, apartado 17), por HTTP y contra un Mistral falso: no hay ninguna llamada real a internet. Que
/// fallan cerradas, que la comprobación de datos y el catálogo van antes, qué se manda y adónde, que no se enseña nada que no se apoye en la documentación, cómo sale cada fallo, los
/// dos límites y que los registros no llevan nada de lo que se pregunta o se contesta. Lo que contesta el modelo de verdad lo mide <c>tools/PruebaPregunta</c>.
/// </summary>
public sealed class PreguntaResidAppIaTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>, IDisposable
{
    private const string Api = "/pendientes-cj/api/pregunta/";
    private const string Europea = "https://api.eu.mistral.ai/";
    private const string ClavePagina = "clave-falsa-de-la-pagina";
    private const string ClaveDictado = "clave-falsa-del-dictado";
    private const string Marca = "ZETACEBOLLAMORADA";
    private const string Pregunta = "¿Cómo cambio mi contraseña?";
    private const string NoRedactada = "No se ha podido redactar la respuesta. Estas son las fichas del buscador.";

    private static readonly (string, string)[] Responsable =
    [
        (PreguntaResidAppController.ResponsableClave, "Responsable de prueba"),
        (PreguntaResidAppController.ContactoClave, "contacto@ejemplo.test"),
    ];

    /// <summary>La IA encendida: el interruptor, el responsable, la clave de la página y sin espera antes del reintento.</summary>
    private static readonly (string, string)[] Encendida =
    [
        (PreguntaResidAppController.IaClave, "true"), .. Responsable,
        ("IA:Pregunta:ApiKey", ClavePagina), ("IA:Pregunta:EsperaReintentoMilisegundos", "0"),
    ];

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "residapp-pregunta-ia-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        factory.DisposeCopies();
        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private WebApplicationFactory<Program> App(MistralFalso mistral, IEnumerable<(string Clave, string Valor)>? ajustes = null, Action<IWebHostBuilder>? mas = null)
    {
        return factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PendientesCj:CarpetaRespuestas", Path.Combine(_raiz, "respuestas"));
            foreach (var (clave, valor) in ajustes ?? [])
            {
                builder.UseSetting(clave, valor);
            }

            // Los clientes de la página siguen siendo los de Program.cs (su dirección y su clave); solo cambia lo que hay al otro lado.
            builder.ConfigureTestServices(services =>
            {
                services.AddHttpClient<PreguntaTexto>().ConfigurePrimaryHttpMessageHandler(() => mistral);
                services.AddHttpClient<PreguntaVoz>().ConfigurePrimaryHttpMessageHandler(() => mistral);
            });
            mas?.Invoke(builder);
        });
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
        var pagina = Regex.Match(await client.GetStringAsync("/pendientes-cj/pregunta"), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(pagina.Success, "La página no lleva el token anti-CSRF.");
        client.DefaultRequestHeaders.Add("RequestVerificationToken", pagina.Groups[1].Value);
        return client;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient client, object cuerpo, string? ip = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Api + "preguntar") { Content = JsonContent.Create(cuerpo) };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        if (ip is not null)
        {
            request.Headers.Add(IpDeCabecera.Cabecera, ip);
        }

        return client.SendAsync(request);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    /// <summary>Pregunta como la página con la IA encendida, que dice en «ia» que ha avisado de que contesta una IA.</summary>
    private static async Task<JsonElement> PreguntarAsync(HttpClient client, string texto = Pregunta)
    {
        var response = await PostAsync(client, new { texto, ia = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return await JsonAsync(response);
    }

    /// <summary>Pregunta como la página de ahora, que sabe leer la respuesta por partes: lo que elige la IA y, la última, la respuesta.</summary>
    private static async Task<List<JsonElement>> PartesAsync(HttpClient client, string texto = Pregunta)
    {
        var response = await PostAsync(client, new { texto, ia = true, porPartes = true });
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return [.. (await response.Content.ReadAsStringAsync()).Split('\n').Select(l => JsonDocument.Parse(l).RootElement.Clone())];
    }

    private static List<string> Codigos(JsonElement respuesta) => [.. respuesta.GetProperty("fichas").EnumerateArray().Select(f => f.GetProperty("codigo").GetString()!)];

    // ---- Falla cerrada ----

    [Theory]
    [InlineData(null, true, true, null, null, false)]                       // nada encendido
    [InlineData("true", true, true, null, null, true)]                      // todo
    [InlineData("true", false, true, null, null, false)]                    // sin responsable ni contacto
    [InlineData("true", true, false, null, null, false)]                    // sin la clave de la página
    [InlineData("sí", true, true, null, null, false)]                       // un valor que no es «true»
    [InlineData("true", true, true, "mistral-large-latest", null, false)]   // un alias que se mueve, para redactar
    [InlineData("true", true, true, null, "mistral-small-latest", false)]   // o para elegir
    [InlineData("true", true, true, "mistral-5-0-flash", null, false)]      // un modelo de vista previa: la retención cero no lo cubre
    [InlineData("true", true, true, "mistral-small-2603", null, false)]     // el pequeño no superó la prueba de precisión: solo elige
    [InlineData("true", true, true, "", null, false)]                       // sin modelo
    [InlineData("true", true, true, null, null, false, "none")]             // un razonamiento que el modelo no admite
    [InlineData("true", true, true, null, null, false, "")]                 // o vacío: el modelo usaría el más lento
    public async Task LaIa_FallaCerrada_YApagadaContestaElBuscador(string? valor, bool responsable, bool clave, string? redacta, string? elige, bool encendida, string? razona = null)
    {
        var ajustes = new List<(string, string)>();
        if (valor is not null)
        {
            ajustes.Add((PreguntaResidAppController.IaClave, valor));
        }

        if (responsable)
        {
            ajustes.AddRange(Responsable);
        }

        if (clave)
        {
            ajustes.Add(("IA:Pregunta:ApiKey", ClavePagina));
        }

        if (redacta is not null)
        {
            ajustes.Add(("IA:Pregunta:ModeloTexto", redacta));
        }

        if (elige is not null)
        {
            ajustes.Add(("IA:Pregunta:ModeloElegir", elige));
        }

        if (razona is not null)
        {
            ajustes.Add(("IA:Pregunta:Razonamiento", razona));
        }

        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, ajustes));

        var estado = await JsonAsync(await client.GetAsync(Api + "estado"));
        var respuesta = await PreguntarAsync(client);

        Assert.Equal(encendida, estado.GetProperty("ia").GetBoolean());
        Assert.Equal(encendida ? "Responsable de prueba" : null, estado.GetProperty("responsable").GetString());
        Assert.Equal(encendida ? "contacto@ejemplo.test" : null, estado.GetProperty("contacto").GetString());
        Assert.Equal(encendida ? "ia" : "fichas", respuesta.GetProperty("tipo").GetString());
        Assert.Equal(encendida ? 2 : 0, mistral.Llamadas.Count);
        if (!encendida)
        {
            // Como antes de la IA: las fichas, sin ningún aviso.
            Assert.Equal(JsonValueKind.Null, respuesta.GetProperty("aviso").ValueKind);
            Assert.Contains("TOD-05", Codigos(respuesta));
        }
    }

    [Fact]
    public async Task ElMicrofonoNoEnciendeLaIa_NiLaIaElMicrofono()
    {
        var mistral = MistralFalso.Normal();
        var soloMicrofono = await ConClaveAsync(App(mistral, [(PreguntaResidAppController.MicrofonoClave, "true"), .. Responsable, ("IA:Pregunta:ApiKey", ClavePagina)]));
        var soloIa = await ConClaveAsync(App(mistral, Encendida));

        var conMicrofono = await JsonAsync(await soloMicrofono.GetAsync(Api + "estado"));
        var conIa = await JsonAsync(await soloIa.GetAsync(Api + "estado"));

        Assert.True(conMicrofono.GetProperty("microfono").GetBoolean());
        Assert.False(conMicrofono.GetProperty("ia").GetBoolean());
        Assert.False(conIa.GetProperty("microfono").GetBoolean());
        Assert.True(conIa.GetProperty("ia").GetBoolean());
        Assert.Equal("fichas", (await PreguntarAsync(soloMicrofono)).GetProperty("tipo").GetString());
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task ConLaClaveDelDictadoYSinLaDeLaPagina_LaIaEstaApagada()
    {
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, [(PreguntaResidAppController.IaClave, "true"), .. Responsable, ("IA:Mistral:ApiKey", ClaveDictado)]));

        Assert.False((await JsonAsync(await client.GetAsync(Api + "estado"))).GetProperty("ia").GetBoolean());
        Assert.Equal("fichas", (await PreguntarAsync(client)).GetProperty("tipo").GetString());
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task UnaPestanaAbiertaAntesDeEncenderLaIa_NoMandaNadaAMistral()
    {
        // Esa página decía «Esta página contesta sin IA»: hasta que se vuelva a cargar, contesta el buscador, como prometió.
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, Encendida));

        foreach (var cuerpo in new object[] { new { texto = Pregunta }, new { texto = Pregunta, ia = false }, new { texto = Pregunta, ia = "true" } })
        {
            var respuesta = await JsonAsync(await PostAsync(client, cuerpo));
            Assert.Equal("fichas", respuesta.GetProperty("tipo").GetString());
            Assert.Equal(JsonValueKind.Null, respuesta.GetProperty("aviso").ValueKind);
        }

        Assert.Empty(mistral.Llamadas);
    }

    // ---- El orden: datos, catálogo y, al final, Mistral ----

    [Theory]
    [InlineData("¿Cómo cambio la contraseña de 12345678Z?")]
    [InlineData("Escribe a persona@ejemplo.test")]
    [InlineData("Llama al 600 123 456")]
    public async Task UnaPreguntaConUnDatoQueIdentifica_NoLlegaAMistral(string texto)
    {
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, Encendida));

        var response = await PostAsync(client, new { texto, ia = true });

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        Assert.Equal("No se ha enviado nada a Mistral: parece que hay un dato que identifica a alguien. Quítalo y vuelve a preguntar.",
            (await JsonAsync(response)).GetProperty("mensaje").GetString());
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task UnaPreguntaDelCatalogo_SeContestaSinIa_YNoGastaElTope()
    {
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, [.. Encendida, (TopeIa.AlDiaClave, "1")]));

        Assert.Equal("catalogo", (await PreguntarAsync(client, "¿Dónde hay notas de ingeniería?")).GetProperty("tipo").GetString());
        Assert.Equal("catalogo", (await JsonAsync(await PostAsync(client, new { catalogo = "queda" }))).GetProperty("tipo").GetString());
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(client, new { texto = "su DNI es 12345678Z", ia = true })).StatusCode);
        Assert.Empty(mistral.Llamadas);

        // El único hueco del día sigue libre.
        Assert.Equal("ia", (await PreguntarAsync(client)).GetProperty("tipo").GetString());
    }

    // ---- Lo que se manda a Mistral ----

    [Fact]
    public async Task MandaSoloLaPreguntaYLaDocumentacion_ALaDireccionEuropea_ConLaClaveDeLaPagina()
    {
        // Con respuestas de CJ y preguntas guardadas en el servidor, y con la clave del dictado puesta: nada de eso sale.
        var respuestas = Path.Combine(_raiz, "respuestas");
        Directory.CreateDirectory(Path.Combine(respuestas, PreguntasGuardadasStore.Subcarpeta));
        File.WriteAllText(Path.Combine(respuestas, "doc-a.respuestas.json"), "{\"documento\":\"doc-a\",\"respuestas\":{\"q1\":\"" + Marca + "\"}}");
        File.WriteAllText(Path.Combine(respuestas, PreguntasGuardadasStore.Subcarpeta, $"2026-12-24_orlando_{new string('f', 32)}.json"), "{\"texto\":\"" + Marca + "\"}");
        var ip = IPAddress.Parse("203.0.113.77");
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, [.. Encendida, ("IA:Mistral:ApiKey", ClaveDictado), ("IA:Mistral:SoloUe", "false")],
            builder => builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpFija(ip)))));

        // La página no manda la etiqueta; aunque alguien la mande, no sigue adelante.
        var response = await PostAsync(client, new { texto = "  " + Pregunta + " ", ia = true, soy = "orlando", model = "otro", language = "en" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, mistral.Llamadas.Count);
        var (elegir, responder) = (mistral.Llamadas[0], mistral.Llamadas[1]);
        Assert.All(mistral.Llamadas, l =>
        {
            Assert.Equal(Europea + "v1/chat/completions", l.Url);
            Assert.Equal("Bearer " + ClavePagina, l.Autorizacion);
            Assert.Equal(["system", "user"], l.Json["messages"]!.AsArray().Select(m => m!["role"]!.GetValue<string>()));
            Assert.Equal(Pregunta, l.Usuario);
            Assert.Equal(0, l.Json["temperature"]!.GetValue<int>());
            Assert.Equal("json_schema", l.Json["response_format"]!["type"]!.GetValue<string>());
            Assert.True(l.Json["response_format"]!["json_schema"]!["strict"]!.GetValue<bool>());
            foreach (var fuera in new[] { Marca, "orlando", ip.ToString(), "Responsable de prueba", "contacto@ejemplo.test", ClaveDictado })
            {
                Assert.DoesNotContain(fuera, l.Cuerpo, StringComparison.OrdinalIgnoreCase);
                Assert.DoesNotContain(fuera, l.Cabeceras, StringComparison.OrdinalIgnoreCase);
            }
        });

        // Cada una, solo con lo suyo: sin historial, sin herramientas, sin ficheros y sin identificar a nadie.
        Assert.Equal("pregunta_elegir", elegir.Operacion);
        Assert.Equal(["model", "temperature", "messages", "response_format"], elegir.Json.AsObject().Select(p => p.Key));
        Assert.Equal("mistral-small-2603", elegir.Json["model"]!.GetValue<string>());
        Assert.Contains("- TOD-05 (", elegir.Sistema);
        Assert.Contains("- ADM-24 (Administración):", elegir.Sistema);
        Assert.Contains("\n## Flujo de trabajo\n", elegir.Sistema);
        Assert.Contains("\n- manual/entrar-ambito: ", elegir.Sistema);
        Assert.Equal("pregunta_responder", responder.Operacion);
        Assert.Equal(["model", "temperature", "messages", "response_format", "reasoning_effort"], responder.Json.AsObject().Select(p => p.Key));
        Assert.Equal("mistral-large-4-0", responder.Json["model"]!.GetValue<string>());
        Assert.Contains("ResidApp tiene 7 perfiles: Plataforma, Administración, Auxiliar, Enfermería, Medicina, Dirección / Coordinación Clínica, Familia.", responder.Sistema);
        Assert.Contains("Evento (episodio): ", responder.Sistema);
        Assert.Contains("\n## TOD-05 (", responder.Sistema);
    }

    [Fact]
    public async Task LeeLasFichasQueEligeElModeloYLasDelBuscador_OchoComoMucho_YLosCodigosQueNoExistenNoCuentan()
    {
        var mistral = MistralFalso.Normal(["XXX-99", "nada", "ENF-02", "ENF-02", "MED-01", "MED-02", "MED-03", "MED-04", "MED-05", "MED-06", "MED-07", "MED-08"]);
        var client = await ConClaveAsync(App(mistral, Encendida));

        await PreguntarAsync(client);

        var leidas = Regex.Matches(mistral.Llamadas[1].Sistema, @"^## ([A-Z]{3}-\d{2}) \(", RegexOptions.Multiline).Select(m => m.Groups[1].Value);
        Assert.Equal(["ENF-02", "MED-01", "MED-02", "MED-03", "MED-04", "MED-05", "MED-06", "MED-07"], leidas);

        // Si el modelo no elige ninguna, se leen las del buscador.
        var sinElegir = MistralFalso.Normal([]);
        await PreguntarAsync(await ConClaveAsync(App(sinElegir, Encendida)));
        Assert.Contains("\n## TOD-05 (", sinElegir.Llamadas[1].Sistema);
    }

    [Fact]
    public async Task LeeLosApartadosQueEligeElModelo_EnterosYSoloLosDeLaLista_TresComoMucho_YSinPasarDelTamano()
    {
        var apartados = await factory.Services.GetRequiredService<DocumentosUsuario>().ApartadosAsync();
        // El más largo, y otro que con él ya no cabe: ese se salta entero, y entran los siguientes.
        var largo = apartados.MaxBy(a => a.Largo)!;
        var noCabe = apartados.First(a => a != largo && a.Largo + largo.Largo > RespondedorIa.MaximoCaracteres);
        var cortos = apartados.Where(a => a != largo && a != noCabe).OrderBy(a => a.Largo).Take(3).ToList();
        var mistral = MistralFalso.Normal(["TOD-05"], ["manual/cuentas-prueba", "acceso/mantener", "manual/inventado", "nada", "",
            largo.Codigo, noCabe.Codigo, cortos[0].Codigo, largo.Codigo, cortos[1].Codigo, cortos[2].Codigo]);

        await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

        var (lista, leido) = (mistral.Llamadas[0].Sistema, mistral.Llamadas[1].Sistema);
        string Cabecera(DocumentosUsuario.Apartado a) => $"\n## {a.Documento.Titulo}: {a.Titulo}{(a.Detalle.Length > 0 ? $" ({a.Detalle})" : "")}\n";
        Assert.All([largo, cortos[0], cortos[1]], a =>
        {
            Assert.Contains(Cabecera(a), leido);
            Assert.All(a.Trozos, t => Assert.Contains(t.Texto, leido));
        });
        Assert.DoesNotContain(Cabecera(noCabe), leido);
        Assert.DoesNotContain(Cabecera(cortos[2]), leido);
        Assert.Equal(3, apartados.Count(a => leido.Contains(Cabecera(a), StringComparison.Ordinal)));

        // Los que no se mandan tampoco se ofrecen en la lista, y se ofrecen todos los demás. El modelo solo puede contestar con esos códigos.
        Assert.Equal(apartados.Select(a => a.Codigo), mistral.Llamadas[0].Elegibles("apartados"));
        Assert.Contains("TOD-05", mistral.Llamadas[0].Elegibles("fichas"));
        Assert.All(apartados, a => Assert.Contains($"\n- {a.Codigo}: {a.Titulo}", lista));
        Assert.All(DocumentosUsuario.Todos.SelectMany(d => d.NoSeEnvian.Select(id => $"{d.Clave}/{id}")), codigo => Assert.DoesNotContain(codigo, lista));
    }

    [Fact]
    public async Task LoQueNoEstaConstruido_YLosEjemplos_VanDichos()
    {
        var mistral = MistralFalso.Normal([], ["manual/proximamente", "flujo/ejemplo"]);

        await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.All(mistral.Llamadas, l =>
        {
            Assert.Contains("(SIN CONSTRUIR: lo de este apartado no existe todavía en la aplicación)", l.Sistema);
            Assert.Contains("(EJEMPLO INVENTADO: sus personas, sus horas y sus cifras no son reglas de la aplicación)", l.Sistema);
        });
    }

    [Theory]
    [InlineData(false)] // faltan los ficheros publicados
    [InlineData(true)]  // el Manual, que es una vista, no se puede generar
    public async Task SiNoSePuedenLeerLosDocumentos_LoDice_NoMandaNada_YLaVezSiguienteLoVuelveAIntentar(bool manual)
    {
        var registro = new Registro();
        var publicados = factory.Services.GetRequiredService<IWebHostEnvironment>().WebRootFileProvider;
        var entorno = new EntornoDeFicheros { WebRootFileProvider = manual ? publicados : new NullFileProvider() };
        VistasSinManual? vistas = null;
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, Encendida, builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(registro));
            builder.ConfigureTestServices(services => services
                .AddSingleton<IRazorViewEngine>(s => vistas = new VistasSinManual(ActivatorUtilities.CreateInstance<RazorViewEngine>(s)) { Falla = manual })
                .AddSingleton(s => new DocumentosUsuario(entorno, s.GetRequiredService<IServiceScopeFactory>(), s.GetRequiredService<ILogger<DocumentosUsuario>>())));
        }));

        var sinLeer = await PreguntarAsync(client);

        // No es «no lo encuentro»: no se ha leído.
        Assert.Equal(NoRedactada, sinLeer.GetProperty("aviso").GetString());
        Assert.True(sinLeer.GetProperty("fallo").GetBoolean());
        Assert.Contains("TOD-05", Codigos(sinLeer));
        Assert.Empty(mistral.Llamadas);
        Assert.Contains(registro.Lineas, l => l.Contains("Error: No se han podido leer los documentos de uso", StringComparison.Ordinal));

        entorno.WebRootFileProvider = publicados;
        vistas!.Falla = false;
        Assert.Equal("ia", (await PreguntarAsync(client)).GetProperty("tipo").GetString());
    }

    [Theory]
    [InlineData("Development", "")]
    [InlineData("Staging", "Desarrollo")]
    [InlineData("Staging", "")]
    public void LaDireccionEsSiempreLaEuropea_YLaClaveLaDeLaPagina_EnCualquierEntorno(string entorno, string declarado)
    {
        using var app = new EntornoFactory(entorno,
            ("Entorno:Tipo", declarado), ("IA:Mistral:SoloUe", "false"), ("IA:Mistral:ApiKey", ClaveDictado), ("IA:Pregunta:ApiKey", ClavePagina),
            ("IA:Pregunta:Direccion", "https://otro.invalid/"), ("IA:Pregunta:BaseUrl", "https://otro.invalid/"));

        var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PreguntaTexto));

        Assert.Equal(new Uri(Europea), client.BaseAddress);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", ClavePagina), client.DefaultRequestHeaders.Authorization);
        var handler = app.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(PreguntaTexto));
        while (handler is DelegatingHandler outer)
        {
            handler = outer.InnerHandler!;
        }

        // Una 307 o 308 volvería a mandar la pregunta a otro sitio.
        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    // ---- La respuesta ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // cuando el modelo razona, la respuesta llega en trozos
    public async Task LaRespuesta_LlegaMarcada_ConLasFichasDeLasLineasQueCita_YSinLoQueElModeloHaPensado(bool piensa)
    {
        var mistral = new MistralFalso((l, _) => l.Operacion == "pregunta_elegir"
            ? Elige(["TOD-05", "TOD-10"])
            : Contesta([("Se cambia desde tu cuenta.", [l.Linea("TOD-05")]), ("Hay 7 perfiles.", [l.LineaCon("ResidApp tiene 7 perfiles")])], piensa: piensa));
        var client = await ConClaveAsync(App(mistral, Encendida));

        var response = await PostAsync(client, new { texto = Pregunta, ia = true });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var cuerpo = await JsonAsync(response);
        Assert.Equal("ia", cuerpo.GetProperty("tipo").GetString());
        Assert.True(cuerpo.GetProperty("generadoConIa").GetBoolean());
        Assert.Equal("Se cambia desde tu cuenta.\nHay 7 perfiles.", cuerpo.GetProperty("respuesta").GetString());
        // Solo la ficha citada: ni las demás que ha leído, ni nada por la línea del resumen.
        Assert.Equal(["TOD-05"], Codigos(cuerpo));
        Assert.Empty(cuerpo.GetProperty("apartados").EnumerateArray());
        Assert.DoesNotContain(MistralFalso.Pensado, cuerpo.ToString());
    }

    // ---- Lo que elige la IA, antes de la respuesta ----

    [Fact]
    public async Task LoQueEligeLaIa_LlegaAntesDeRedactar_SinLoQueAnadeElBuscador()
    {
        var redactar = new TaskCompletionSource();
        var mistral = MistralFalso.Normal(["MED-04"], ["acceso/passkeys"]);
        mistral.AntesDeRedactar = redactar.Task;
        var client = await ConClaveAsync(App(mistral, Encendida));
        using var request = new HttpRequestMessage(HttpMethod.Post, Api + "preguntar") { Content = JsonContent.Create(new { texto = Pregunta, ia = true, porPartes = true }) };
        request.Headers.Add(PreguntaResidAppController.Cabecera, "1");

        using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead).WaitAsync(TimeSpan.FromSeconds(30));
        using var lector = new StreamReader(await response.Content.ReadAsStreamAsync());
        var primera = JsonDocument.Parse((await lector.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(30)))!).RootElement;

        Assert.False(redactar.Task.IsCompleted);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/x-ndjson", response.Content.Headers.ContentType?.MediaType);
        Assert.True(response.Headers.CacheControl?.NoStore);
        Assert.Equal("elegidas", primera.GetProperty("tipo").GetString());
        // La TOD-05 la encuentra el buscador: se lee, pero no la ha elegido la IA.
        Assert.Equal(["MED-04"], Codigos(primera));
        Assert.NotEmpty(primera.GetProperty("fichas")[0].GetProperty("pasos").EnumerateArray());
        var apartado = Assert.Single(primera.GetProperty("apartados").EnumerateArray().ToList());
        Assert.Equal("Acceso y sesión", apartado.GetProperty("documento").GetString());
        Assert.Equal("/acceso-y-sesion.html#passkeys", apartado.GetProperty("enlace").GetString());
        Assert.False(primera.TryGetProperty("generadoConIa", out _));

        redactar.SetResult();
        var resto = await lector.ReadToEndAsync().WaitAsync(TimeSpan.FromSeconds(30));
        Assert.DoesNotContain("\n", resto); // sin salto de línea: así la página sabe que es la respuesta, y que ha llegado entera
        var ultima = JsonDocument.Parse(resto).RootElement;
        Assert.Equal("ia", ultima.GetProperty("tipo").GetString());
        Assert.True(ultima.GetProperty("generadoConIa").GetBoolean());
        Assert.Contains("TOD-05", mistral.Llamadas[^1].Sistema, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SiVuelveABuscar_MandaTambienLoNuevo_YDespuesLaRespuesta()
    {
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_elegir"
            ? Elige(vez == 1 ? ["MED-04"] : ["ENF-04"])
            : vez == 1 ? Contesta([], encontrada: false) : Contesta([("ResidApp es para residencias y centros de día.", [1])]));

        var partes = await PartesAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.Equal(["elegidas", "elegidas", "ia"], partes.Select(p => p.GetProperty("tipo").GetString()));
        Assert.Equal(["MED-04"], Codigos(partes[0]));
        Assert.Equal(["ENF-04"], Codigos(partes[1]));
    }

    [Fact]
    public async Task SiFallaDespuesDeElegir_LaUltimaParteLoDice_YContestaElBuscador()
    {
        var mistral = new MistralFalso((l, _) => l.Operacion == "pregunta_elegir" ? Elige(["MED-04"]) : Estado(HttpStatusCode.InternalServerError));

        var partes = await PartesAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.Equal(["elegidas", "fichas"], partes.Select(p => p.GetProperty("tipo").GetString()));
        Assert.Equal(NoRedactada, partes[1].GetProperty("aviso").GetString());
        Assert.True(partes[1].GetProperty("fallo").GetBoolean());
        Assert.Contains("TOD-05", Codigos(partes[1]));
    }

    /// <summary>Sin nada elegido (o sin poder preguntar) no hay primera parte: la respuesta es la de siempre, con su tipo de siempre.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task SiNoEligeNada_OFallaAlElegir_ContestaDeUnaVez(bool contesta)
    {
        var mistral = new MistralFalso((l, _) => !contesta ? Estado(HttpStatusCode.PaymentRequired)
            : l.Operacion == "pregunta_elegir" ? Elige([]) : Contesta([("ResidApp es para residencias y centros de día.", [1])]));
        var client = await ConClaveAsync(App(mistral, Encendida));

        var response = await PostAsync(client, new { texto = Pregunta, ia = true, porPartes = true });

        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Equal(contesta ? "ia" : "fichas", (await JsonAsync(response)).GetProperty("tipo").GetString());
    }

    [Fact]
    public async Task DeUnApartado_EnsenaSoloLasLineasQueCita_ConSuDocumentoYSuEnlace()
    {
        var apartado = (await factory.Services.GetRequiredService<DocumentosUsuario>().ApartadosAsync()).Single(a => a.Codigo == "acceso/passkeys");
        var lineas = apartado.Trozos.Where(t => !t.EsTitulo).Select(t => t.Texto).Take(3).ToList();
        var mistral = new MistralFalso((l, _) => l.Operacion == "pregunta_elegir"
            ? Elige(["TOD-05"], ["manual/entrar-ambito", apartado.Codigo])
            : Contesta([("Se entra con una passkey.", [l.LineaCon(lineas[2]), l.LineaCon(lineas[0])]), ("Y se cambia desde tu cuenta.", [l.LineaCon(lineas[0])])]));

        var cuerpo = await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.Equal("ia", cuerpo.GetProperty("tipo").GetString());
        Assert.Empty(Codigos(cuerpo));
        // Ni el otro apartado, que se ha leído y no se cita, ni la misma línea dos veces.
        var citado = Assert.Single(cuerpo.GetProperty("apartados").EnumerateArray().ToList());
        Assert.Equal("Acceso y sesión", citado.GetProperty("documento").GetString());
        Assert.Equal(apartado.Titulo, citado.GetProperty("titulo").GetString());
        Assert.Equal("/acceso-y-sesion.html#passkeys", citado.GetProperty("enlace").GetString());
        Assert.Equal([lineas[2], lineas[0]], citado.GetProperty("lineas").EnumerateArray().Select(l => l.GetString()));
    }

    [Fact]
    public async Task SiLaDocumentacionSoloContestaUnaParte_LoDice()
    {
        var client = await ConClaveAsync(App(new MistralFalso((l, _) => l.Operacion == "pregunta_elegir"
            ? Elige(["TOD-05"]) : Contesta([("Se cambia desde tu cuenta.", [l.Linea("TOD-05")])], completa: false)), Encendida));

        Assert.Equal("Se cambia desde tu cuenta.\nLa documentación no explica todo lo que preguntas.", (await PreguntarAsync(client)).GetProperty("respuesta").GetString());
    }

    [Fact]
    public async Task SiNoLoEncuentra_LoDice_YEnsenaLasFichasDelBuscador()
    {
        var client = await ConClaveAsync(App(new MistralFalso((l, _) => l.Operacion == "pregunta_elegir" ? Elige([]) : Contesta([], encontrada: false)), Encendida));

        var cuerpo = await PreguntarAsync(client);

        Assert.Equal("fichas", cuerpo.GetProperty("tipo").GetString());
        Assert.Equal("La IA no ha encontrado la respuesta en la documentación. Estas son las fichas del buscador.", cuerpo.GetProperty("aviso").GetString());
        Assert.False(cuerpo.GetProperty("fallo").GetBoolean());
        Assert.Contains("TOD-05", Codigos(cuerpo));
        Assert.False(cuerpo.TryGetProperty("generadoConIa", out _));
    }

    [Fact]
    public async Task SiLoLeidoNoContesta_EligeOtraVezEntreLoQueQueda_AntesDeDecirQueNoEsta()
    {
        // La primera vez elige mal; la segunda, sabiendo qué se ha leído ya, bien.
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_elegir"
            ? vez == 1 ? Elige(["ENF-02"], ["flujo/dia"]) : Elige(["ENF-02", "MED-04"], ["flujo/dia", "acceso/passkeys"])
            : vez == 1 ? Contesta([], encontrada: false) : Contesta([("Se cambia desde tu cuenta.", [l.Linea("MED-04")])]));

        var cuerpo = await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.Equal(["MED-04"], Codigos(cuerpo));
        Assert.Equal(["pregunta_elegir", "pregunta_responder", "pregunta_elegir", "pregunta_responder"], mistral.Llamadas.Select(l => l.Operacion));
        Assert.StartsWith(Pregunta + "\n\n(Nota del programa, no de la persona: esto ya se ha leído", mistral.Llamadas[2].Usuario);
        var (primera, segunda) = (mistral.Llamadas[1], mistral.Llamadas[3]);
        Assert.Equal(Pregunta, segunda.Usuario);
        // Lo que ya se ha leído, también lo que encontró el buscador, no se vuelve a mandar ni se puede volver a elegir.
        foreach (var (lista, codigo, leido) in new[] { ("fichas", "ENF-02", "\n## ENF-02 ("), ("fichas", "TOD-05", "\n## TOD-05 ("), ("apartados", "flujo/dia", "\n## Flujo de trabajo: Un día cualquiera") })
        {
            Assert.Contains(leido, primera.Sistema);
            Assert.DoesNotContain(leido, segunda.Sistema);
            Assert.Contains(codigo, mistral.Llamadas[0].Elegibles(lista));
            Assert.DoesNotContain(codigo, mistral.Llamadas[2].Elegibles(lista));
        }

        Assert.Contains("\n## MED-04 (", segunda.Sistema);
        Assert.Contains("\n## Acceso y sesión: Passkeys", segunda.Sistema);
    }

    [Theory]
    [InlineData("ENF-02", "MED-04", 4)] // dos vueltas, y ninguna más
    [InlineData("ENF-02", "ENF-02", 3)] // en la segunda no elige nada nuevo: no hay nada que volver a leer
    [InlineData(null, null, 2)]         // no ha elegido nada: la pregunta no trata de ResidApp
    public async Task SiNoEstaEnNingunSitio_NoSigueBuscando(string? primero, string? despues, int llamadas)
    {
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_elegir" ? Elige((vez == 1 ? primero : despues) is { } ficha ? [ficha] : []) : Contesta([], encontrada: false));

        var cuerpo = await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

        Assert.StartsWith("La IA no ha encontrado la respuesta", cuerpo.GetProperty("aviso").GetString());
        Assert.Equal(llamadas, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task CorrigiendoYVolviendoABuscar_SonSeisLlamadasComoMucho()
    {
        // En la primera vuelta, una respuesta que no vale y, al corregirla, «no está»; en la segunda, dos que no valen.
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_elegir" ? Elige([vez == 1 ? "ENF-02" : "MED-04"])
            : vez == 2 ? Contesta([], encontrada: false) : Contesta([("Pulsa **Botón que no existe**.", [1])]));

        Assert.Equal(NoRedactada, (await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)))).GetProperty("aviso").GetString());
        Assert.Equal(6, mistral.Llamadas.Count);
    }

    [Theory]
    [InlineData("¿Cuánto cuesta ResidApp al mes?", 3)] // el buscador da fichas, pero ninguna encaja
    [InlineData("zxcvb qwerty", 0)]                    // el buscador no da ninguna
    public async Task SiNingunaFichaEncaja_ElAvisoNoLasDaPorBuenas_NiLasAnunciaSiNoHay(string texto, int parecidas)
    {
        var noLoEncuentra = await PreguntarAsync(await ConClaveAsync(App(new MistralFalso((l, _) => l.Operacion == "pregunta_elegir" ? Elige([]) : Contesta([], encontrada: false)), Encendida)), texto);
        var falla = await PreguntarAsync(await ConClaveAsync(App(new MistralFalso((_, _) => Estado(HttpStatusCode.PaymentRequired)), Encendida)), texto);

        // La IA las ha leído y dice que ahí no está: enseñarlas no ayuda.
        Assert.Equal("La IA no ha encontrado la respuesta en la documentación.", noLoEncuentra.GetProperty("aviso").GetString());
        Assert.Empty(Codigos(noLoEncuentra));
        // La IA ha fallado: es lo que hay, dicho como lo que es.
        Assert.Equal("No se ha podido redactar la respuesta." + (parecidas > 0 ? " Esto es lo más parecido que encuentra el buscador." : ""), falla.GetProperty("aviso").GetString());
        Assert.True(falla.GetProperty("fallo").GetBoolean());
        Assert.Equal(parecidas, Codigos(falla).Count);
        Assert.All([noLoEncuentra, falla], r => Assert.False(r.GetProperty("encaja").GetBoolean()));
    }

    public static TheoryData<string, string, bool> Frases() => new()
    {
        // Lo que nombra tiene que estar en lo leído, con sus palabras enteras.
        { "Pulsa **Botón que no existe**.", "suya", false },
        { "Se abre «Pantalla que no existe».", "suya", false },
        { "Se abre «Glosario».", "suya", true },
        // Cada marca se cierra con la suya: una dentro de otra, o una suelta, no deja pasar la siguiente.
        { "Se abre **«Glosario»**.", "suya", true },
        { "Se abre **«Glosario»** o **Botón que no existe**.", "suya", false },
        { "Pulsa **Botón que no existe.", "suya", false },
        { "Pulsa \"Botón que no existe\".", "suya", false },
        { "Pulsa *Botón que no existe*.", "suya", false },
        { "Pulsa `Botón que no existe`.", "suya", false },
        // Las cifras tienen que estar en sus líneas, no en cualquier otra.
        { "Hay 7 perfiles.", "perfiles", true },
        { "Hay 7 perfiles.", "suya", false },
        { "Hay 70 perfiles.", "perfiles", false },
        // Una cifra se mira entera: ni «7» respalda «7.000», ni «7:30».
        { "Hay 7.000 perfiles.", "perfiles", false },
        { "Abre a las 7:30.", "perfiles", false },
        // El número de un paso no es una cifra: ni pide respaldo ni se lo da a un plazo.
        { "1. Entra en tu cuenta.", "suya", true },
        { "Tienes 1 día para cambiarla.", "paso", false },
        // Que la cifra esté en la pregunta no la hace verdad.
        { "En 2 residencias puedes usar la misma cuenta.", "suya", false },
        // Un plazo en letra también es una cifra; un número suelto, no.
        { "Tienes treinta días para cambiarla.", "suya", false },
        { "Tienes cuarenta y ocho horas para cambiarla.", "suya", false },
        { "Hay dos formas de cambiarla.", "suya", true },
        // Cada frase dice en qué se apoya, y la línea existe.
        { "Se cambia desde tu cuenta.", "ninguna", false },
        { "Se cambia desde tu cuenta.", "cero", false },
        { "Se cambia desde tu cuenta.", "inexistente", false },
        { "   ", "suya", false },
    };

    [Theory]
    [MemberData(nameof(Frases))]
    public async Task UnaFraseSinRespaldoEnLaDocumentacion_NoSeEnsena(string frase, string linea, bool vale)
    {
        var mistral = new MistralFalso((l, _) => l.Operacion == "pregunta_elegir" ? Elige(["TOD-05"]) : Contesta([("Se cambia desde tu cuenta.", [l.Linea("TOD-05")]), (frase, linea switch
        {
            "suya" => [l.Linea("TOD-05")],
            "perfiles" => [l.LineaCon("ResidApp tiene 7 perfiles")],
            "paso" => [l.LineaCon("Paso 1. ")],
            "cero" => [0],
            "inexistente" => [99999],
            _ => [],
        })]));
        var client = await ConClaveAsync(App(mistral, Encendida));

        var cuerpo = await PreguntarAsync(client, "Trabajo en 2 residencias, ¿cómo cambio mi contraseña?");

        Assert.Equal(vale ? "ia" : "fichas", cuerpo.GetProperty("tipo").GetString());
        Assert.Equal(vale ? 2 : 3, mistral.Llamadas.Count); // si no vale, se pide corregir una vez, y ninguna más
        if (!vale)
        {
            // Se descarta entera, también la frase buena: quitar una podría dejar unos pasos a medias.
            Assert.Equal(NoRedactada, cuerpo.GetProperty("aviso").GetString());
            Assert.DoesNotContain("Se cambia desde tu cuenta", cuerpo.ToString());
            Assert.Contains("TOD-05", Codigos(cuerpo));
        }
    }

    [Fact]
    public async Task SiLaRespuestaNoVale_SePideOtraVezDiciendoPorQue_YSiEsaValeSeEnsena()
    {
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_elegir" ? Elige(["TOD-05"])
            : vez == 1 ? Contesta([("Pulsa **Botón que no existe**.", [l.Linea("TOD-05")]), ("Se cambia desde tu cuenta.", [l.Linea("TOD-05")])])
            : Contesta([("Se cambia desde tu cuenta.", [l.Linea("TOD-05")])]));
        var client = await ConClaveAsync(App(mistral, Encendida));

        var cuerpo = await PreguntarAsync(client);

        Assert.Equal("Se cambia desde tu cuenta.", cuerpo.GetProperty("respuesta").GetString());
        Assert.Equal(["pregunta_elegir", "pregunta_responder", "pregunta_responder"], mistral.Llamadas.Select(l => l.Operacion));
        Assert.StartsWith(Pregunta, mistral.Llamadas[2].Usuario);
        Assert.EndsWith("\n- «Pulsa **Botón que no existe**.»: **Botón que no existe** no está en la documentación.\n", mistral.Llamadas[2].Usuario);
        Assert.DoesNotContain("Se cambia desde tu cuenta.", mistral.Llamadas[2].Usuario);
        Assert.Equal(mistral.Llamadas[1].Sistema, mistral.Llamadas[2].Sistema);
    }

    [Fact]
    public async Task UnaRespuestaVacia_NoSeEnsena()
    {
        var mistral = new MistralFalso((l, _) => l.Operacion == "pregunta_elegir" ? Elige(["TOD-05"]) : Contesta([]));

        Assert.Equal(NoRedactada, (await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)))).GetProperty("aviso").GetString());
        Assert.Equal(3, mistral.Llamadas.Count);
    }

    // ---- Los fallos ----

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, 1)]     // el tope de gasto de Mistral: sin reintento
    [InlineData(HttpStatusCode.Unauthorized, 1)]        // una clave anulada
    [InlineData(HttpStatusCode.TemporaryRedirect, 1)]   // una redirección: no se sigue ni se repite
    [InlineData(HttpStatusCode.InternalServerError, 2)] // un fallo pasajero: un reintento
    [InlineData(HttpStatusCode.TooManyRequests, 2)]
    public async Task UnFalloDeMistral_SeDice_YContestaElBuscador(HttpStatusCode estado, int llamadas)
    {
        // En cualquiera de las dos llamadas.
        foreach (var operacion in new[] { "pregunta_elegir", "pregunta_responder" })
        {
            var mistral = new MistralFalso((l, _) =>
            {
                if (l.Operacion != operacion)
                {
                    return Elige(["TOD-05"]);
                }

                var respuesta = Estado(estado);
                respuesta.Headers.Location = estado == HttpStatusCode.TemporaryRedirect ? new Uri("https://otro.invalid/v1/chat/completions") : null;
                return respuesta;
            });

            var cuerpo = await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)));

            Assert.Equal("fichas", cuerpo.GetProperty("tipo").GetString());
            Assert.Equal(NoRedactada, cuerpo.GetProperty("aviso").GetString());
            Assert.Contains("TOD-05", Codigos(cuerpo));
            Assert.DoesNotContain(Marca, cuerpo.ToString());
            Assert.Equal(llamadas, mistral.Llamadas.Count(l => l.Operacion == operacion));
            Assert.All(mistral.Llamadas, l => Assert.StartsWith(Europea, l.Url));
        }
    }

    [Theory]
    [InlineData("no es JSON")]
    [InlineData("{\"otra\":1}")]
    [InlineData("{\"choices\":[]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":null}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":\"\"}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":\"{ a medias\"}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":\"{\\\"otra\\\":1}\"}}]}")] // no cumple el esquema: es un fallo, no «no lo he encontrado»
    [InlineData("{\"choices\":[{\"message\":{\"content\":\"{\\\"encontrada\\\":true,\\\"frases\\\":[null],\\\"fichas\\\":[null],\\\"completa\\\":true}\"}}]}")]
    [InlineData("{\"choices\":[{\"message\":{\"content\":[{\"type\":\"thinking\",\"thinking\":[]}]}}]}")] // ha pensado y no ha contestado
    public async Task UnaRespuestaQueNoSeEntiende_SeDice_YContestaElBuscador(string cuerpoDeMistral)
    {
        foreach (var operacion in new[] { "pregunta_elegir", "pregunta_responder" })
        {
            var mistral = new MistralFalso((l, _) => l.Operacion == operacion
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cuerpoDeMistral, Encoding.UTF8, "application/json") } : Elige(["TOD-05"]));

            Assert.Equal(NoRedactada, (await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)))).GetProperty("aviso").GetString());
        }
    }

    [Fact]
    public async Task UnFalloDeRed_SeReintentaUnaVez_YContestaElBuscador()
    {
        var mistral = new MistralFalso((_, _) => throw new HttpRequestException("sin red"));

        Assert.Equal(NoRedactada, (await PreguntarAsync(await ConClaveAsync(App(mistral, Encendida)))).GetProperty("aviso").GetString());
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task SiTardaMasDeLaCuenta_SeDeja_YContestaElBuscador()
    {
        var mistral = MistralFalso.Normal();
        mistral.Retraso = TimeSpan.FromMinutes(5);
        var client = await ConClaveAsync(App(mistral, [.. Encendida, ("IA:Pregunta:TiempoTotalSegundos", "1")]));

        Assert.Equal(NoRedactada, (await PreguntarAsync(client).WaitAsync(TimeSpan.FromSeconds(60))).GetProperty("aviso").GetString());
        Assert.Single(mistral.Llamadas); // ni un reintento: el tiempo es el de la pregunta entera
    }

    /// <summary>Las cifras de la condición 4 de la lectura del DPO (17.10): cambiar una pide volver a leerla.</summary>
    [Fact]
    public void LoQueSeLee_YLoQueSeEspera_TienenLosTopesDeLaLecturaDePrivacidad()
    {
        Assert.Equal((8, 3, 24000), (RespondedorIa.MaximoFichas, RespondedorIa.MaximoApartados, RespondedorIa.MaximoCaracteres));
        Assert.Equal(80, new PreguntaTextoOptions().TiempoTotalSegundos);
    }

    // ---- Los límites ----

    [Fact]
    public async Task ElTopeDiario_CuentaAntesDeEnviar_NoDevuelveLaCuentaSiFalla_YDespuesContestaElBuscador()
    {
        var mistral = new MistralFalso((l, vez) => l.Operacion == "pregunta_responder" ? Contesta([("Se cambia desde tu cuenta.", [l.Linea("TOD-05")])])
            : vez == 1 ? Estado(HttpStatusCode.PaymentRequired) : Elige(["TOD-05"]));
        var client = await ConClaveAsync(App(mistral, [.. Encendida, (TopeIa.AlDiaClave, "2")]));

        var primera = await PreguntarAsync(client);
        var segunda = await PreguntarAsync(client);
        var tercera = await PreguntarAsync(client);

        Assert.Equal(NoRedactada, primera.GetProperty("aviso").GetString());
        Assert.Equal("ia", segunda.GetProperty("tipo").GetString());
        Assert.Equal("Hoy ya se han hecho todas las preguntas a la IA que admite el servicio. Mañana vuelve a contestar. Estas son las fichas del buscador.",
            tercera.GetProperty("aviso").GetString());
        Assert.Contains("TOD-05", Codigos(tercera));
        Assert.Equal(3, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task ElLimitePorMinuto_PorDefectoEsSeis_YCadaIpTieneElSuyo()
    {
        var mistral = MistralFalso.Normal();
        var client = await ConClaveAsync(App(mistral, Encendida, builder => builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpDeCabecera()))));

        var primera = new List<JsonElement>();
        for (var i = 0; i < 7; i++)
        {
            primera.Add(await JsonAsync(await PostAsync(client, new { texto = Pregunta, ia = true }, "203.0.113.1")));
        }

        var otra = await JsonAsync(await PostAsync(client, new { texto = Pregunta, ia = true }, "203.0.113.2"));

        Assert.All(primera.Take(6), r => Assert.Equal("ia", r.GetProperty("tipo").GetString()));
        Assert.Equal("Has hecho muchas preguntas seguidas a la IA. Espera un minuto para que vuelva a contestar. Estas son las fichas del buscador.",
            primera[6].GetProperty("aviso").GetString());
        Assert.Equal("ia", otra.GetProperty("tipo").GetString());
        Assert.Equal(14, mistral.Llamadas.Count);
    }

    [Fact]
    public void ElTopeDiario_PorDefectoEsCincuenta_ParaTodoElServicio()
    {
        using var tope = new TopeIa(TimeProvider.System, new ConfigurationBuilder().Build());

        // Una IP distinta cada vez: el límite por minuto no llega a contar.
        Assert.Equal(50, Enumerable.Range(0, 60).Count(i => tope.Reservar($"203.0.113.{i}") is null));
    }

    /// <summary>Si el tope diario se contara primero, una sola IP insistiendo gastaría las preguntas de todos.</summary>
    [Fact]
    public void LoQueParaElLimitePorMinuto_NoGastaElTopeDiario()
    {
        using var tope = new TopeIa(TimeProvider.System, new ConfigurationBuilder().AddInMemoryCollection([new(TopeIa.PorMinutoClave, "1"), new(TopeIa.AlDiaClave, "2")]).Build());

        Assert.Null(tope.Reservar("203.0.113.1"));
        Assert.StartsWith("Has hecho muchas preguntas seguidas a la IA.", tope.Reservar("203.0.113.1"));
        Assert.StartsWith("Has hecho muchas preguntas seguidas a la IA.", tope.Reservar("203.0.113.1"));
        Assert.Null(tope.Reservar("203.0.113.2"));
        Assert.StartsWith("Hoy ya se han hecho todas las preguntas a la IA", tope.Reservar("203.0.113.3"));
    }

    [Fact]
    public void UnLimitePorMinutoDeCero_NoRompeLaPagina()
    {
        using var tope = new TopeIa(TimeProvider.System, new ConfigurationBuilder().AddInMemoryCollection([new(TopeIa.PorMinutoClave, "0")]).Build());

        Assert.Null(tope.Reservar("203.0.113.1"));
        Assert.StartsWith("Has hecho muchas preguntas seguidas a la IA.", tope.Reservar("203.0.113.1"));
    }

    // ---- Los registros ----

    [Theory]
    [InlineData(false)]
    [InlineData(true)] // con lo que elige la IA por delante
    public async Task LosRegistros_NoLlevanLaPregunta_NiLaRespuesta_NiLasFichas_NiLaIp_NiLaClave_EnNingunCamino(bool porPartes)
    {
        var registro = new Registro();
        var ip = IPAddress.Parse("203.0.113.77");
        var respuestas = new Queue<Func<Llamada, HttpResponseMessage>>(
        [
            _ => Elige(["TOD-05"]), l => Contesta([("Se cambia desde tu cuenta " + Marca + ".", [l.Linea("TOD-05")])], piensa: true),  // 200
            _ => Elige([Marca]), _ => Contesta([], encontrada: false), _ => Elige(["MED-04"]), _ => Contesta([], encontrada: false),    // no lo encuentra, dos vueltas
            _ => Elige(["TOD-05"]), _ => Contesta([("**" + Marca + "**", [1])]), _ => Contesta([("**" + Marca + "**", [1])]),           // no vale, dos veces
            _ => Estado(HttpStatusCode.PaymentRequired),                                                                                // 402
            _ => Elige(["TOD-05"]), _ => Estado(HttpStatusCode.InternalServerError), _ => Estado(HttpStatusCode.InternalServerError),   // 5xx, dos veces
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Marca + " no es JSON") },
            _ => throw new HttpRequestException("sin red"), _ => throw new HttpRequestException("sin red"),
        ]);
        var mistral = new MistralFalso((l, _) => respuestas.Dequeue()(l));
        var client = await ConClaveAsync(App(mistral, [.. Encendida, (TopeIa.PorMinutoClave, "100"), (TopeIa.AlDiaClave, "7")], builder =>
        {
            builder.ConfigureLogging(logging => logging.AddProvider(registro).AddFilter<Registro>(null, LogLevel.Trace));
            builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpFija(ip)));
        }));
        var pregunta = "¿Cómo cambio mi contraseña " + Marca + "?";

        var tipos = new List<string>();
        for (var i = 0; i < 8; i++) // la octava, con el tope del día agotado
        {
            var cuerpo = porPartes ? (await PartesAsync(client, pregunta))[^1] : await PreguntarAsync(client, pregunta);
            tipos.Add(cuerpo.GetProperty("tipo").GetString() + ": " + (cuerpo.TryGetProperty("aviso", out var aviso) ? aviso.GetString() : ""));
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(client, new { texto = Marca + " 12345678Z", ia = true })).StatusCode);

        Assert.Empty(respuestas);
        Assert.Equal("ia: ", tipos[0]);
        Assert.StartsWith("fichas: La IA no ha encontrado", tipos[1]);
        Assert.All(tipos.Skip(2).Take(5), t => Assert.Equal("fichas: " + NoRedactada, t));
        Assert.StartsWith("fichas: Hoy ya se han hecho", tipos[7]);
        var lineas = registro.Lineas;
        Assert.Contains(lineas, l => l.Contains("IA pregunta-elegir: modelo mistral-small-2603, respuesta 200", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("IA pregunta-responder: modelo mistral-large-4-0, respuesta 200", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("respuesta 402", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("respuesta 500", StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(Marca, StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(lineas, l => l.Contains("TOD-05", StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(MistralFalso.Pensado, StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(ip.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(ClavePagina, StringComparison.Ordinal));
    }

    // ---- La página ----

    [Fact]
    public async Task LaPagina_DiceQueContestaUnaIa_AntesYEnLaRespuesta()
    {
        var html = await (await ConClaveAsync(App(MistralFalso.Normal(), Encendida))).GetStringAsync("/pendientes-cj/pregunta");

        // La primera capa y el aviso fijo, solo con la IA encendida; sin ella, los de antes (lectura del DPO, 17.5). Que se vean cuando toca lo mira el recorrido en Chrome (MODO=ia).
        Assert.Contains("<p data-si=\"ia\"><strong>Contesta una inteligencia artificial (IA), y puede equivocarse.</strong> Redacta la respuesta una IA de la empresa francesa Mistral, a partir de la documentación de uso de ResidApp. Las preguntas fijas sobre los documentos de CJ se contestan sin IA cuando la página las reconoce.", html);
        Assert.Contains("<p data-si=\"ia\"><strong>Al pulsar «Preguntar», tu pregunta se envía a Mistral</strong> junto con partes de la documentación de uso de ResidApp, sin tu nombre, tu etiqueta ni tu IP.", html);
        Assert.Contains("Se envía porque CJ lo ha aceptado por escrito; puede retirarlo escribiendo a <span data-contacto></span>.", html);
        Assert.Contains("<strong data-si=\"ia\">Al pulsar «Preguntar», esto se envía a Mistral, una IA.</strong>", html);
        Assert.Contains("<span data-si=\"ia\"> Cada pregunta se contesta por separado: di siempre de qué hablas, porque la IA no recuerda las anteriores.</span>", html);
        Assert.Contains("<p data-si=\"no-ia\">Esta página contesta <strong>sin IA</strong>", html);
        Assert.Contains("\"ia\": estado.ia, \"no-ia\": !estado.ia", html);
        // Quién es el responsable, cómo escribirle y los derechos, también con solo la IA encendida.
        Assert.Contains("\"informar\": estado.guardar || estado.avance || estado.microfono || estado.ia,", html);
        Assert.Contains("preguntar({ texto, ia: estado.ia }", html);
        // Lo que elige la IA mientras redacta va dicho como tal, no como la respuesta (ADR 0023, 4).
        Assert.Contains("pedir(\"preguntar\", { ...cuerpo, porPartes: true }", html);
        Assert.Contains("Mientras tanto, esto es lo que la IA ha elegido para leer. Puede que no todo venga al caso.", html);
        // La respuesta: su título, su marca legible por máquina, el aviso y la voz.
        Assert.Contains("caja.dataset.generadoConIa = \"true\";", html);
        Assert.Contains("\"Respuesta redactada por una IA\"", html);
        Assert.Contains("Puede equivocarse: compruébala en las fichas y los apartados de abajo. No es consejo clínico.", html);
        // No se ofrece dar la opinión (el «false» del final), ni en una respuesta de la IA ni en una en la que ha intervenido (17.6).
        // La voz lee solo la respuesta, sin anunciar la IA: el título se ve a la vez (Orlando, 2026-12-25; lectura del DPO, 17.5).
        Assert.Contains("datos.apartados.map(pintarApartado)], quitarMarcas(datos.respuesta), false);", html);
        Assert.Contains("mostrarRespuesta(nodos, partes.join(\" \"), !datos.aviso);", html);
        // Se pinta como texto, nunca como HTML.
        Assert.DoesNotContain("innerHTML", html);
        Assert.DoesNotContain("insertAdjacentHTML", html);
        Assert.DoesNotContain("document.write", html);
    }

    // ---- Ayudantes ----

    private static HttpResponseMessage Mensaje(string contenido, bool piensa = false)
    {
        JsonNode content = piensa
            ? new JsonArray(
                new JsonObject { ["type"] = "thinking", ["thinking"] = new JsonArray(new JsonObject { ["type"] = "text", ["text"] = MistralFalso.Pensado }) },
                new JsonObject { ["type"] = "text", ["text"] = contenido })
            : contenido;
        var cuerpo = new JsonObject
        {
            ["choices"] = new JsonArray(new JsonObject { ["message"] = new JsonObject { ["role"] = "assistant", ["content"] = content } }),
            ["usage"] = new JsonObject { ["prompt_tokens"] = 10, ["completion_tokens"] = 5 },
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(cuerpo.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private static HttpResponseMessage Elige(string[] fichas, string[]? apartados = null) => Mensaje(JsonSerializer.Serialize(new { fichas, apartados = apartados ?? [] }));

    private static HttpResponseMessage Contesta((string Texto, int[] Lineas)[] frases, bool encontrada = true, bool completa = true, bool piensa = false) =>
        Mensaje(JsonSerializer.Serialize(new { encontrada, frases = frases.Select(f => new { texto = f.Texto, lineas = f.Lineas }), completa }), piensa);

    private static HttpResponseMessage Estado(HttpStatusCode estado) => new(estado) { Content = new StringContent("{\"detail\":\"" + Marca + "\"}") };

    /// <summary>Una llamada a Mistral, tal como sale.</summary>
    private sealed record Llamada(string Url, string? Autorizacion, string Cabeceras, string Cuerpo)
    {
        public JsonNode Json => JsonNode.Parse(Cuerpo)!;

        public string Operacion => Json["response_format"]!["json_schema"]!["name"]!.GetValue<string>();

        public string Sistema => Json["messages"]![0]!["content"]!.GetValue<string>();

        public string Usuario => Json["messages"]![1]!["content"]!.GetValue<string>();

        /// <summary>Los códigos que se pueden elegir en esa lista: «fichas» o «apartados».</summary>
        public List<string> Elegibles(string lista) =>
            [.. Json["response_format"]!["json_schema"]!["schema"]!["properties"]![lista]!["items"]!["enum"]!.AsArray().Select(c => (string)c!)];

        /// <summary>El número de la primera línea de una ficha.</summary>
        public int Linea(string ficha) => Numero($@"^## {ficha} \([\s\S]*?^\[(\d+)\]");

        /// <summary>El número de la línea que lleva ese texto.</summary>
        public int LineaCon(string texto) => Numero($@"^\[(\d+)\] .*{Regex.Escape(texto)}");

        private int Numero(string patron)
        {
            var linea = Regex.Match(Sistema, patron, RegexOptions.Multiline);
            Assert.True(linea.Success, "Lo que lee el modelo no tiene la línea que busca la prueba.");
            return int.Parse(linea.Groups[1].Value);
        }
    }

    /// <summary>El otro lado de los clientes de la página: anota cada llamada y contesta según la operación y las veces que se ha pedido.</summary>
    private sealed class MistralFalso(Func<Llamada, int, HttpResponseMessage> responde) : HttpMessageHandler
    {
        public const string Pensado = "PENSAMIENTO-DEL-MODELO";

        private readonly ConcurrentQueue<Llamada> _cola = new();

        public List<Llamada> Llamadas => [.. _cola];

        public TimeSpan Retraso { get; set; }

        /// <summary>Lo que espera antes de contestar al que redacta.</summary>
        public Task AntesDeRedactar { get; set; } = Task.CompletedTask;

        /// <summary>Elige esas fichas (por defecto, la de la contraseña) y esos apartados, y contesta con una frase apoyada en la primera línea que lee.</summary>
        public static MistralFalso Normal(string[]? fichas = null, string[]? apartados = null) =>
            new((l, _) => l.Operacion == "pregunta_elegir" ? Elige(fichas ?? ["TOD-05"], apartados) : Contesta([("ResidApp es para residencias y centros de día.", [1])]));

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var llamada = new Llamada(request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), request.Headers.ToString() + request.Content!.Headers,
                await request.Content.ReadAsStringAsync(cancellationToken));
            _cola.Enqueue(llamada);
            await Task.Delay(Retraso, cancellationToken);
            await (llamada.Operacion == "pregunta_responder" ? AntesDeRedactar.WaitAsync(cancellationToken) : Task.CompletedTask);
            return responde(llamada, _cola.Count(l => l.Operacion == llamada.Operacion));
        }
    }

    private sealed class EntornoFactory(string entorno, params (string Clave, string Valor)[] ajustes) : ResidentsFlowTests.WebAppFactory
    {
        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseEnvironment(entorno);
            builder.ConfigureAppConfiguration((_, configuration) =>
                configuration.AddInMemoryCollection(ajustes.ToDictionary(a => a.Clave, a => (string?)a.Valor)));
        }
    }

    /// <summary>El entorno que da los ficheros publicados, para poder quitarlos y ponerlos.</summary>
    private sealed class EntornoDeFicheros : IWebHostEnvironment
    {
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        public string WebRootPath { get; set; } = "";

        public string ApplicationName { get; set; } = "";

        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        public string ContentRootPath { get; set; } = "";

        public string EnvironmentName { get; set; } = "";
    }

    /// <summary>Las vistas de la aplicación, menos el Manual mientras <see cref="Falla"/>: da un error cualquiera, como el de una vista que no se puede generar.</summary>
    private sealed class VistasSinManual(IRazorViewEngine vistas) : IRazorViewEngine
    {
        public bool Falla { get; set; }

        public ViewEngineResult GetView(string? executingFilePath, string viewPath, bool isMainPage) =>
            Falla && viewPath.EndsWith("Manual.cshtml", StringComparison.Ordinal) ? throw new FormatException("El Manual no se puede generar.") : vistas.GetView(executingFilePath, viewPath, isMainPage);

        public ViewEngineResult FindView(ActionContext context, string viewName, bool isMainPage) => vistas.FindView(context, viewName, isMainPage);

        public RazorPageResult FindPage(ActionContext context, string pageName) => vistas.FindPage(context, pageName);

        public RazorPageResult GetPage(string executingFilePath, string pagePath) => vistas.GetPage(executingFilePath, pagePath);

        public string? GetAbsolutePath(string? executingFilePath, string? pagePath) => vistas.GetAbsolutePath(executingFilePath, pagePath);
    }

    /// <summary>Da a cada petición la IP de su cabecera <see cref="Cabecera"/>, para probar que el límite por minuto es de cada IP.</summary>
    private sealed class IpDeCabecera : IStartupFilter
    {
        public const string Cabecera = "X-Ip-De-Prueba";

        public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
        {
            app.Use((context, siguiente) =>
            {
                if (IPAddress.TryParse(context.Request.Headers[Cabecera], out var ip))
                {
                    context.Connection.RemoteIpAddress = ip;
                }

                return siguiente(context);
            });
            next(app);
        };
    }

    /// <summary>Da a cada petición una IP conocida, para comprobar que no acaba en ningún registro ni en Mistral.</summary>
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

    /// <summary>Todo lo que se registra, en cualquier nivel y categoría (también las del <see cref="HttpClient"/>), con las excepciones y los ámbitos.</summary>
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
}
