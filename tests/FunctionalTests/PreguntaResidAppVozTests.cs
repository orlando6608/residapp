using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResidApp.IA;
using ResidApp.Web.Controllers;
using ResidApp.Web.Pregunta;
using Xunit;

namespace ResidApp.FunctionalTests;

/// <summary>
/// El micrófono de «Pregunta a ResidApp» (ADR 0022, paso 3; lectura del DPO, apartado 15), por HTTP y contra un Mistral falso: no hay ninguna llamada real a internet.
/// Que falla cerrado (interruptor, responsable, su clave y un modelo autorizado), que va siempre a la dirección europea con la clave de la página y no con la del dictado,
/// que solo manda el modelo, el idioma y el audio, cómo sale cada fallo (402, 5xx, 307), los dos topes y que los registros no llevan nada de lo dicho, ni la IP, ni la clave.
/// </summary>
public sealed class PreguntaResidAppVozTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>, IDisposable
{
    private const string Api = "/pendientes-cj/api/pregunta/";
    private const string Europea = "https://api.eu.mistral.ai/";
    private const string ClavePagina = "clave-falsa-de-la-pagina";
    private const string ClaveDictado = "clave-falsa-del-dictado";
    private const string Marca = "ZETACEBOLLAMORADA";
    private static readonly byte[] Audio = Encoding.ASCII.GetBytes("AUDIO-FALSO-QUE-NO-ES-VOZ");

    private static readonly (string, string)[] Responsable =
    [
        (PreguntaResidAppController.ResponsableClave, "Responsable de prueba"),
        (PreguntaResidAppController.ContactoClave, "contacto@ejemplo.test"),
    ];

    /// <summary>El micrófono encendido: el interruptor, el responsable, la clave de la página y sin espera antes del reintento.</summary>
    private static readonly (string, string)[] Encendido =
    [
        (PreguntaResidAppController.MicrofonoClave, "true"), .. Responsable,
        ("IA:Pregunta:ApiKey", ClavePagina), ("IA:Pregunta:EsperaReintentoMilisegundos", "0"),
    ];

    private readonly string _raiz = Path.Combine(Path.GetTempPath(), "residapp-pregunta-voz-" + Guid.NewGuid().ToString("N"));
    private readonly List<WebApplicationFactory<Program>> _apps = [];

    public void Dispose()
    {
        foreach (var app in _apps)
        {
            app.Dispose();
        }

        if (Directory.Exists(_raiz))
        {
            Directory.Delete(_raiz, recursive: true);
        }
    }

    private WebApplicationFactory<Program> App(MistralFalso mistral, IEnumerable<(string Clave, string Valor)>? ajustes = null, Action<IWebHostBuilder>? mas = null)
    {
        var app = factory.WithWebHostBuilder(builder =>
        {
            builder.UseSetting("PendientesCj:CarpetaRespuestas", Path.Combine(_raiz, "respuestas"));
            foreach (var (clave, valor) in ajustes ?? [])
            {
                builder.UseSetting(clave, valor);
            }

            // El cliente de la página sigue siendo el de Program.cs (su dirección y su clave); solo cambia lo que hay al otro lado.
            builder.ConfigureTestServices(services => services.AddHttpClient<PreguntaVoz>().ConfigurePrimaryHttpMessageHandler(() => mistral));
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
        var pagina = Regex.Match(await client.GetStringAsync("/pendientes-cj/pregunta"), "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]+)\"");
        Assert.True(pagina.Success, "La página no lleva el token anti-CSRF.");
        client.DefaultRequestHeaders.Add("RequestVerificationToken", pagina.Groups[1].Value);
        return client;
    }

    private static Task<HttpResponseMessage> VozAsync(
        HttpClient client, byte[]? audio = null, string? tipo = "audio/webm", bool cabecera = true, string ruta = "voz", string? ip = null) =>
        EnviarAsync(client, new ByteArrayContent(audio ?? Audio), tipo, cabecera, ruta, ip);

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient client, HttpContent contenido, string? tipo, bool cabecera = true, string ruta = "voz", string? ip = null)
    {
        if (tipo is not null)
        {
            contenido.Headers.ContentType = MediaTypeHeaderValue.Parse(tipo);
        }

        var request = new HttpRequestMessage(HttpMethod.Post, Api + ruta) { Content = contenido };
        if (cabecera)
        {
            request.Headers.Add(PreguntaResidAppController.Cabecera, "1");
        }

        if (ip is not null)
        {
            request.Headers.Add(IpDeCabecera.Cabecera, ip);
        }

        return client.SendAsync(request);
    }

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage response) =>
        JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.Clone();

    private static HttpResponseMessage Texto(string texto) =>
        new(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["text"] = texto }.ToJsonString(), Encoding.UTF8, "application/json") };

    private static HttpResponseMessage Estado(HttpStatusCode estado) => new(estado) { Content = new StringContent("{\"detail\":\"" + Marca + "\"}") };

    // ---- Falla cerrado ----

    [Theory]
    [InlineData(null, true, true, null, false)]                              // nada encendido
    [InlineData("true", true, true, null, true)]                             // todo
    [InlineData("true", false, true, null, false)]                           // sin responsable ni contacto
    [InlineData("true", true, false, null, false)]                           // sin la clave de la página
    [InlineData("sí", true, true, null, false)]                              // un valor que no es «true»
    [InlineData("true", true, true, "voxtral-mini-latest", false)]           // un alias que se mueve
    [InlineData("true", true, true, "voxtral-mini-transcribe-3-1", false)]   // un modelo de vista previa
    [InlineData("true", true, true, "", false)]                              // sin modelo
    [InlineData("true", true, true, "voxtral-mini-2602", true)]              // el autorizado, escrito
    public async Task ElMicrofono_FallaCerrado_YEncendidoElEstadoDaElResponsable(string? valor, bool responsable, bool clave, string? modelo, bool encendido)
    {
        var ajustes = new List<(string, string)>();
        if (valor is not null)
        {
            ajustes.Add((PreguntaResidAppController.MicrofonoClave, valor));
        }

        if (responsable)
        {
            ajustes.AddRange(Responsable);
        }

        if (clave)
        {
            ajustes.Add(("IA:Pregunta:ApiKey", ClavePagina));
        }

        if (modelo is not null)
        {
            ajustes.Add(("IA:Pregunta:Modelo", modelo));
        }

        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, ajustes));

        var estado = await JsonAsync(await client.GetAsync(Api + "estado"));
        var voz = await VozAsync(client);

        Assert.Equal(encendido, estado.GetProperty("microfono").GetBoolean());
        Assert.Equal(encendido ? "Responsable de prueba" : null, estado.GetProperty("responsable").GetString());
        Assert.Equal(encendido ? "contacto@ejemplo.test" : null, estado.GetProperty("contacto").GetString());
        Assert.Equal(encendido ? HttpStatusCode.OK : HttpStatusCode.NotFound, voz.StatusCode);
        Assert.Equal(encendido ? 1 : 0, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task UnaClaveDeSoloEspacios_DejaElMicrofonoApagado()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, [(PreguntaResidAppController.MicrofonoClave, "true"), .. Responsable, ("IA:Pregunta:ApiKey", "   ")]));

        Assert.False((await JsonAsync(await client.GetAsync(Api + "estado"))).GetProperty("microfono").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await VozAsync(client)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task ConLaClaveDelDictadoYSinLaDeLaPagina_ElMicrofonoEstaApagado()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, [(PreguntaResidAppController.MicrofonoClave, "true"), .. Responsable, ("IA:Mistral:ApiKey", ClaveDictado)]));

        Assert.False((await JsonAsync(await client.GetAsync(Api + "estado"))).GetProperty("microfono").GetBoolean());
        Assert.Equal(HttpStatusCode.NotFound, (await VozAsync(client)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task ConElMicrofonoApagado_Contesta404AntesDeMirarElTipoOElTamano_YNoLlamaAMistral()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, [.. Responsable, ("IA:Pregunta:ApiKey", ClavePagina)]));

        var sinTipo = await VozAsync(client, tipo: null);
        var enorme = await VozAsync(client, new byte[PreguntaResidAppController.MaxAudioBytes + 1]);
        var sinCabecera = await VozAsync(client, cabecera: false);

        Assert.Equal(HttpStatusCode.NotFound, sinTipo.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, enorme.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, sinCabecera.StatusCode);
        Assert.Equal("El micrófono no está disponible. Puedes escribir tu pregunta.", (await JsonAsync(sinTipo)).GetProperty("mensaje").GetString());
        Assert.Empty(mistral.Llamadas);
    }

    // ---- Lo que se admite ----

    [Fact]
    public async Task SinLaCabeceraPropia_403_SinLlamarAMistral()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.Forbidden, (await VozAsync(client, cabecera: false)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("application/json")]
    [InlineData("text/plain")]
    [InlineData("multipart/form-data; boundary=x")]
    [InlineData("audio/wav")]
    [InlineData("audio/mpeg")]
    [InlineData("audio/webmx")]
    public async Task UnTipoQueNoEsDeLaLista_415_SinLlamarAMistral(string? tipo)
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await VozAsync(client, tipo: tipo)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task UnAudioDemasiadoGrande_413_YUnoVacio_400_SinLlamarAMistral()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await VozAsync(client, new byte[PreguntaResidAppController.MaxAudioBytes + 1])).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await VozAsync(client, [])).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await VozAsync(client, new byte[PreguntaResidAppController.MaxAudioBytes])).StatusCode);
        Assert.Single(mistral.Llamadas);
    }

    [Fact]
    public async Task UnAudioSinLongitudDeclarada_QuePasaDelTope_413_SinLlamarAMistral()
    {
        // Sin Content-Length (como un envío por trozos): el tope lo vigila la lectura, no la cabecera.
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));
        var contenido = new StreamContent(new SinLongitud(new byte[PreguntaResidAppController.MaxAudioBytes + 1]));

        var response = await EnviarAsync(client, contenido, "audio/webm");

        Assert.Null(contenido.Headers.ContentLength);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, response.StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task SinElTokenAntiCsrf_NoSeAdmite()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));
        client.DefaultRequestHeaders.Remove("RequestVerificationToken");

        Assert.Equal(HttpStatusCode.BadRequest, (await VozAsync(client)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    // ---- Lo que se manda a Mistral ----

    [Theory]
    [InlineData("audio/webm;codecs=opus", "audio/webm", ".webm")]
    [InlineData("audio/ogg; codecs=opus", "audio/ogg", ".ogg")]
    [InlineData("audio/mp4", "audio/mp4", ".mp4")]
    [InlineData("AUDIO/WEBM", "audio/webm", ".webm")]
    public async Task MandaSoloElModeloElIdiomaYElAudio_ALaDireccionEuropea_ConLaClaveDeLaPagina(string tipo, string enviado, string extension)
    {
        var mistral = new MistralFalso(_ => Texto("  ¿Cómo se registra una caída?  "));
        // También con la clave del dictado puesta: la página no la usa.
        var client = await ConClaveAsync(App(mistral, [.. Encendido, ("IA:Mistral:ApiKey", ClaveDictado), ("IA:Mistral:SoloUe", "false")]));

        var response = await VozAsync(client, tipo: tipo);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.True(response.Headers.CacheControl?.NoStore);
        var cuerpo = await JsonAsync(response);
        Assert.Equal("¿Cómo se registra una caída?", cuerpo.GetProperty("texto").GetString());
        Assert.False(cuerpo.GetProperty("largo").GetBoolean());
        Assert.False(cuerpo.GetProperty("conDatos").GetBoolean());

        var llamada = Assert.Single(mistral.Llamadas);
        Assert.Equal(Europea + "v1/audio/transcriptions", llamada.Url);
        Assert.Equal("Bearer " + ClavePagina, llamada.Autorizacion);
        Assert.Equal(["model", "language", "file"], llamada.Partes.Select(p => p.Nombre));
        Assert.Equal("voxtral-mini-2602", llamada.Partes[0].Valor);
        Assert.Equal("es", llamada.Partes[1].Valor);
        Assert.Equal("audio" + extension, llamada.Partes[2].Fichero);
        Assert.Equal(enviado, llamada.Partes[2].Tipo);
        Assert.Equal(Encoding.ASCII.GetString(Audio), llamada.Partes[2].Valor);
        // Nada de diarización, marcas de tiempo, voces de referencia ni contexto (ADR 0022, apartado 2).
        Assert.DoesNotMatch("diariz|timestamp|speaker|context", llamada.Cuerpo);
    }

    [Fact]
    public async Task ElIdiomaYElModelo_NoLosEligeQuienPregunta()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.OK, (await VozAsync(client, ruta: "voz?language=en&model=voxtral-mini-latest&diarize=true")).StatusCode);

        var llamada = Assert.Single(mistral.Llamadas);
        Assert.Equal(["model", "language", "file"], llamada.Partes.Select(p => p.Nombre));
        Assert.Equal("voxtral-mini-2602", llamada.Partes[0].Valor);
        Assert.Equal("es", llamada.Partes[1].Valor);
        Assert.Equal(Europea + "v1/audio/transcriptions", llamada.Url);
    }

    [Theory]
    [InlineData("Development", "")]
    [InlineData("Staging", "Desarrollo")]
    [InlineData("Staging", "")]
    public void LaDireccionEsSiempreLaEuropea_YLaClaveLaDeLaPagina_EnCualquierEntorno(string entorno, string declarado)
    {
        // Con todo lo que cambia la dirección del dictado apuntando a la general, y una dirección inventada para la página: ninguna cambia la suya.
        using var app = new EntornoFactory(entorno,
            ("Entorno:Tipo", declarado), ("IA:Mistral:SoloUe", "false"), ("IA:Mistral:ApiKey", ClaveDictado), ("IA:Pregunta:ApiKey", ClavePagina),
            ("IA:Pregunta:Direccion", "https://otro.invalid/"), ("IA:Pregunta:BaseUrl", "https://otro.invalid/"));

        var client = app.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(PreguntaVoz));

        Assert.Equal(new Uri(Europea), client.BaseAddress);
        Assert.Equal(new AuthenticationHeaderValue("Bearer", ClavePagina), client.DefaultRequestHeaders.Authorization);
    }

    [Fact]
    public void UnaRedireccion_NoSeSigue_ParaQueElAudioNoVayaAOtroSitio()
    {
        using var app = new EntornoFactory("Staging", ("Entorno:Tipo", ""));

        var handler = app.Services.GetRequiredService<IHttpMessageHandlerFactory>().CreateHandler(nameof(PreguntaVoz));
        while (handler is DelegatingHandler outer)
        {
            handler = outer.InnerHandler!;
        }

        Assert.False(Assert.IsType<SocketsHttpHandler>(handler).AllowAutoRedirect);
    }

    // ---- Lo que vuelve ----

    [Fact]
    public async Task UnaTranscripcionLargaOConUnDato_SeDevuelveEntera_ConSusIndicadores()
    {
        var largo = string.Concat(Enumerable.Repeat("una residente se ha caído en el pasillo ", 20)) + "y su DNI es 12345678Z";
        var mistral = new MistralFalso(_ => Texto(largo));
        var client = await ConClaveAsync(App(mistral, Encendido));

        var cuerpo = await JsonAsync(await VozAsync(client));

        Assert.Equal(largo, cuerpo.GetProperty("texto").GetString());
        Assert.True(cuerpo.GetProperty("largo").GetBoolean());
        Assert.True(cuerpo.GetProperty("conDatos").GetBoolean());
    }

    [Theory]
    [InlineData(600, false)]
    [InlineData(601, true)]
    public async Task Largo_EsPasarDe600Caracteres(int caracteres, bool largo)
    {
        var client = await ConClaveAsync(App(new MistralFalso(_ => Texto(new string('a', caracteres))), Encendido));

        var cuerpo = await JsonAsync(await VozAsync(client));

        Assert.Equal(caracteres, cuerpo.GetProperty("texto").GetString()!.Length);
        Assert.Equal(largo, cuerpo.GetProperty("largo").GetBoolean());
    }

    [Fact]
    public async Task UnSilencio_DevuelveUnTextoVacio_QueNoEsUnFallo()
    {
        var client = await ConClaveAsync(App(new MistralFalso(_ => Texto("   ")), Encendido));

        var response = await VozAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("", (await JsonAsync(response)).GetProperty("texto").GetString());
    }

    [Theory]
    [InlineData(HttpStatusCode.PaymentRequired, 1)]     // el tope de gasto de Mistral: sin reintento
    [InlineData(HttpStatusCode.Unauthorized, 1)]        // una clave anulada
    [InlineData(HttpStatusCode.TemporaryRedirect, 1)]   // una redirección: no se sigue ni se repite
    [InlineData(HttpStatusCode.InternalServerError, 2)] // un fallo pasajero: un reintento
    [InlineData(HttpStatusCode.TooManyRequests, 2)]
    public async Task UnFalloDeMistral_Sale503_ConElMensajeGenerico(HttpStatusCode estado, int llamadas)
    {
        var mistral = new MistralFalso(_ =>
        {
            var respuesta = Estado(estado);
            respuesta.Headers.Location = estado == HttpStatusCode.TemporaryRedirect ? new Uri("https://otro.invalid/v1/audio/transcriptions") : null;
            return respuesta;
        });
        var client = await ConClaveAsync(App(mistral, Encendido));

        var response = await VozAsync(client);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        var texto = await response.Content.ReadAsStringAsync();
        Assert.Equal("No se ha podido pasar a texto lo que has dicho. Vuelve a intentarlo o escribe tu pregunta.",
            JsonDocument.Parse(texto).RootElement.GetProperty("mensaje").GetString());
        Assert.DoesNotContain(Marca, texto);
        Assert.Equal(llamadas, mistral.Llamadas.Count);
        Assert.All(mistral.Llamadas, l => Assert.StartsWith(Europea, l.Url));
    }

    [Fact]
    public async Task UnFalloPasajeroSeguidoDeUnaRespuesta_SeReintentaUnaVez()
    {
        var mistral = new MistralFalso(_ => Estado(HttpStatusCode.BadGateway), _ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        var response = await VozAsync(client);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task UnaRespuestaQueNoEsJson_Sale503_SinAnotarSuContenido()
    {
        var registro = new Registro();
        var mistral = new MistralFalso(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Marca + " no es JSON") });
        var client = await ConClaveAsync(App(mistral, Encendido, builder => Capturar(builder, registro, IPAddress.Parse("203.0.113.78"))));

        var response = await VozAsync(client);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.DoesNotContain(Marca, await response.Content.ReadAsStringAsync());
        Assert.DoesNotContain(registro.Lineas, l => l.Contains(Marca, StringComparison.Ordinal) || l.Contains("ZETA", StringComparison.Ordinal));
    }

    [Fact]
    public async Task UnFalloDeRed_SeReintentaUnaVez_YSale503()
    {
        var mistral = new MistralFalso(_ => throw new HttpRequestException("sin red"));
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await VozAsync(client)).StatusCode);
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task UnaRespuestaSinTexto_Sale503()
    {
        var mistral = new MistralFalso(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"otra\":1}", Encoding.UTF8, "application/json") });
        var client = await ConClaveAsync(App(mistral, Encendido));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await VozAsync(client)).StatusCode);
    }

    // ---- Los topes ----

    [Fact]
    public async Task ElTopeDiario_CuentaAntesDeEnviar_YNoDevuelveLaCuentaSiMistralFalla()
    {
        var mistral = new MistralFalso(_ => Estado(HttpStatusCode.PaymentRequired), _ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, [.. Encendido, (TopeDiarioVoz.Clave, "2")]));

        var primera = await VozAsync(client);
        var segunda = await VozAsync(client);
        var tercera = await VozAsync(client);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, primera.StatusCode);
        Assert.Equal(HttpStatusCode.OK, segunda.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, tercera.StatusCode);
        Assert.Equal("Hoy ya se han hecho todas las preguntas habladas que admite el servicio. Escribe tu pregunta o vuelve a intentarlo mañana.",
            (await JsonAsync(tercera)).GetProperty("mensaje").GetString());
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task ElLimitePorMinuto_EsElDelMicrofono_YNoElDeLasPreguntasEscritas()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, [.. Encendido, (PreguntaResidAppController.VozPorMinutoClave, "2")]));

        var respuestas = new List<HttpStatusCode>();
        for (var i = 0; i < 3; i++)
        {
            respuestas.Add((await VozAsync(client)).StatusCode);
        }

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests], respuestas);
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task ElLimitePorMinuto_PorDefectoEsSeis_YCadaIpTieneElSuyo()
    {
        var mistral = new MistralFalso(_ => Texto("Hola"));
        var client = await ConClaveAsync(App(mistral, Encendido, builder => builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpDeCabecera()))));

        var primera = new List<HttpStatusCode>();
        for (var i = 0; i < 7; i++)
        {
            primera.Add((await VozAsync(client, ip: "203.0.113.1")).StatusCode);
        }

        var otra = await VozAsync(client, ip: "203.0.113.2");

        Assert.Equal([.. Enumerable.Repeat(HttpStatusCode.OK, 6), HttpStatusCode.TooManyRequests], primera);
        Assert.Equal(HttpStatusCode.OK, otra.StatusCode);
        Assert.Equal(7, mistral.Llamadas.Count);
    }

    [Fact]
    public void ElTopeDiario_SeguroAlaVez_YEmpiezaDeNuevoAlCambiarElDiaDeMadrid()
    {
        // 22:59 UTC del 23 de diciembre son las 23:59 en Madrid; un minuto después ya es el 24.
        var reloj = new Reloj(new DateTimeOffset(2026, 12, 23, 22, 59, 0, TimeSpan.Zero));
        var tope = new TopeDiarioVoz(reloj, new ConfigurationBuilder().AddInMemoryCollection([new(TopeDiarioVoz.Clave, "30")]).Build());

        var concedidas = 0;
        Parallel.For(0, 100, _ =>
        {
            if (tope.Reservar())
            {
                Interlocked.Increment(ref concedidas);
            }
        });

        Assert.Equal(30, concedidas);
        reloj.Ahora = reloj.Ahora.AddMinutes(1);
        Assert.True(tope.Reservar());

        // En verano Madrid va a UTC+2: 21:59 UTC del 1 de julio son las 23:59; un minuto después ya es el 2.
        var verano = new Reloj(new DateTimeOffset(2027, 7, 1, 21, 59, 0, TimeSpan.Zero));
        var deVerano = new TopeDiarioVoz(verano, new ConfigurationBuilder().AddInMemoryCollection([new(TopeDiarioVoz.Clave, "1")]).Build());
        Assert.True(deVerano.Reservar());
        Assert.False(deVerano.Reservar());
        verano.Ahora = verano.Ahora.AddMinutes(1);
        Assert.True(deVerano.Reservar());

        // Sin el ajuste o con un valor que no es un número, 30 (la cifra decidida); con 0, ninguna.
        foreach (var valor in new string?[] { null, "muchas" })
        {
            var porDefecto = new TopeDiarioVoz(reloj, new ConfigurationBuilder().AddInMemoryCollection([new(TopeDiarioVoz.Clave, valor)]).Build());
            Assert.Equal(30, Enumerable.Range(0, 40).Count(_ => porDefecto.Reservar()));
        }

        var cero = new TopeDiarioVoz(reloj, new ConfigurationBuilder().AddInMemoryCollection([new(TopeDiarioVoz.Clave, "0")]).Build());
        Assert.False(cero.Reservar());
    }

    // ---- Los registros ----

    [Fact]
    public async Task LosRegistros_NoLlevanNadaDeLoDicho_NiLaIp_NiLaClave_EnNingunCamino()
    {
        var registro = new Registro();
        var ip = IPAddress.Parse("203.0.113.77");
        var dicho = "¿Cómo se registra una caída " + Marca + "?";
        var respuestas = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(
        [
            _ => Texto(dicho),                                  // 200
            _ => Texto(""),                                     // un silencio
            _ => Estado(HttpStatusCode.PaymentRequired),        // 402
            _ => Estado(HttpStatusCode.InternalServerError),    // 5xx, dos veces
            _ => Estado(HttpStatusCode.InternalServerError),
            _ =>
            {
                var redireccion = Estado(HttpStatusCode.TemporaryRedirect);
                redireccion.Headers.Location = new Uri("https://otro.invalid/" + Marca);
                return redireccion;
            },
        ]);
        var mistral = new MistralFalso(_ => respuestas.Dequeue()(_));
        var client = await ConClaveAsync(App(mistral, [.. Encendido, (TopeDiarioVoz.Clave, "5"), (PreguntaResidAppController.VozPorMinutoClave, "100")], builder => Capturar(builder, registro, ip)));
        var apagado = await ConClaveAsync(App(new MistralFalso(_ => Texto(dicho)), [], builder => Capturar(builder, registro, ip)));

        var estados = new List<HttpStatusCode>
        {
            (await VozAsync(client)).StatusCode,
            (await VozAsync(client)).StatusCode,
            (await VozAsync(client)).StatusCode,
            (await VozAsync(client)).StatusCode,
            (await VozAsync(client)).StatusCode,
            (await VozAsync(client)).StatusCode,                                       // el tope diario (5)
            (await VozAsync(client, [])).StatusCode,
            (await VozAsync(client, cabecera: false)).StatusCode,
            (await VozAsync(client, tipo: "audio/wav")).StatusCode,
            (await VozAsync(client, new byte[PreguntaResidAppController.MaxAudioBytes + 1])).StatusCode,
            (await VozAsync(apagado)).StatusCode,
        };

        Assert.Equal(
        [
            HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable, HttpStatusCode.ServiceUnavailable,
            HttpStatusCode.TooManyRequests, HttpStatusCode.BadRequest, HttpStatusCode.Forbidden, HttpStatusCode.UnsupportedMediaType,
            HttpStatusCode.RequestEntityTooLarge, HttpStatusCode.NotFound,
        ], estados);
        var lineas = registro.Lineas;
        Assert.Contains(lineas, l => l.Contains("IA pregunta-voz: modelo voxtral-mini-2602, respuesta 200", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("respuesta 402", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("respuesta 500", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("respuesta 307", StringComparison.Ordinal));
        Assert.Contains(lineas, l => l.Contains("en api.eu.mistral.ai", StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(Marca, StringComparison.Ordinal) || l.Contains("caída", StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(ip.ToString(), StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(ClavePagina, StringComparison.Ordinal));
        Assert.DoesNotContain(lineas, l => l.Contains(Encoding.ASCII.GetString(Audio), StringComparison.Ordinal));
    }

    // ---- La página ----

    [Fact]
    public async Task LaPagina_TraeElMicrofonoComoPideLaLecturaDelDpo()
    {
        var html = await (await ConClaveAsync(App(new MistralFalso(_ => Texto("Hola")), Encendido))).GetStringAsync("/pendientes-cj/pregunta");

        // La primera capa, con el micrófono encendido (lectura del DPO, 15.4), y que ya no dice solo «sin IA».
        Assert.Contains("<p data-si=\"microfono\"><strong>Si usas el micrófono (es opcional; puedes escribir).</strong>", html);
        Assert.Contains("<strong>puede conservar lo que recibe (el audio y el texto) mientras dure su contrato con Orlando y hasta 30 días después de que termine</strong>", html);
        Assert.Contains("Puedes pulsar «Descartar» y no se envía nada.", html);
        // El audio sale al pulsar «Parar y enviar», no al empezar a grabar (lectura del DPO, 16.3).
        Assert.Contains("Al pulsar «Hablar», la página graba; al pulsar «Parar y enviar», el audio sale de tu aparato", html);
        // Con el guardado: de lo hablado se guarda el texto, nunca el audio (16.4).
        Assert.Contains("<span data-si=\"microfono\"> Si has preguntado hablando, se guarda el texto del recuadro, nunca el audio.</span>", html);
        Assert.Contains("escribiendo a <span data-contacto></span>.</p>", html);
        Assert.Contains("<span data-si=\"microfono\"> Solo el micrófono usa una IA, para pasar tu voz a texto", html);
        Assert.Contains("\"informar\": estado.guardar || estado.avance || estado.microfono", html);
        // Junto al botón, adónde va la voz; «Descartar» mientras graba; un minuto como mucho, con una tasa baja.
        Assert.Contains("Tu voz se manda a Mistral para pasarla a texto.", html);
        Assert.Contains("id=\"descartar-voz\"", html);
        Assert.Contains("const maxSegundos = 60;", html);
        Assert.Contains("audioBitsPerSecond: 32000", html);
        Assert.Contains("Esto ya ha pasado por Mistral. Si era un dato real de una persona, bórralo del recuadro y avisa a ", html);
        // El audio no va a ningún elemento ni a ninguna dirección, ni se guarda en el navegador.
        Assert.DoesNotContain("<audio", html);
        Assert.DoesNotContain("new Audio(", html);
        Assert.DoesNotContain("srcObject", html);
        Assert.DoesNotContain("createObjectURL", html);
        Assert.DoesNotContain("localStorage", html);
        Assert.DoesNotContain("sessionStorage", html);
        Assert.DoesNotContain("indexedDB", html);
    }

    // ---- Ayudantes ----

    private static void Capturar(IWebHostBuilder builder, Registro registro, IPAddress ip)
    {
        builder.ConfigureLogging(logging => logging.AddProvider(registro).AddFilter<Registro>(null, LogLevel.Trace));
        builder.ConfigureTestServices(services => services.AddSingleton<IStartupFilter>(new IpFija(ip)));
    }

    /// <summary>Una llamada a Mistral: la dirección, la autorización y las partes del formulario (nombre, valor, fichero y tipo).</summary>
    private sealed record Llamada(string Url, string? Autorizacion, string Cuerpo, List<(string Nombre, string Valor, string? Fichero, string? Tipo)> Partes);

    /// <summary>El otro lado del cliente de la página: anota cada llamada y contesta con la respuesta que toca (la última se repite).</summary>
    private sealed class MistralFalso(params Func<HttpRequestMessage, HttpResponseMessage>[] respuestas) : HttpMessageHandler
    {
        public ConcurrentQueue<Llamada> Cola { get; } = new();

        public List<Llamada> Llamadas => [.. Cola];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var partes = new List<(string, string, string?, string?)>();
            var cuerpo = "";
            if (request.Content is MultipartFormDataContent multipart)
            {
                cuerpo = await multipart.ReadAsStringAsync(cancellationToken);
                foreach (var parte in multipart)
                {
                    var disposicion = parte.Headers.ContentDisposition!;
                    partes.Add((disposicion.Name!.Trim('"'), await parte.ReadAsStringAsync(cancellationToken), disposicion.FileName?.Trim('"'),
                        parte.Headers.ContentType?.MediaType));
                }
            }

            Cola.Enqueue(new Llamada(request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), cuerpo, partes));
            return respuestas[Math.Min(Cola.Count, respuestas.Length) - 1](request);
        }
    }

    /// <summary>Un cuerpo que no dice su longitud: no se puede buscar en él.</summary>
    private sealed class SinLongitud(byte[] datos) : Stream
    {
        private readonly MemoryStream _datos = new(datos);

        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => _datos.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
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

    private sealed class Reloj(DateTimeOffset ahora) : TimeProvider
    {
        public DateTimeOffset Ahora { get; set; } = ahora;

        public override DateTimeOffset GetUtcNow() => Ahora;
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

    /// <summary>Da a cada petición una IP conocida, para comprobar que no acaba en ningún registro.</summary>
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
