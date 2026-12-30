using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Dapper;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ResidApp.Domain.Modules;
using ResidApp.IA;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Controllers;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// La ayuda de uso preguntando de viva voz (ADR 0025, paso 1), contra un Mistral falso: qué contesta, cada motivo para no enviar el audio, qué se manda y que no queda rastro de lo dicho.
/// </summary>
public sealed class AyudaHabladaTests(WebAppFactory factory) : IClassFixture<WebAppFactory>, IDisposable
{
    private const string Ruta = "/Ayuda/Hablar";
    private const string Token = "__RequestVerificationToken";
    private const string ClaveAyuda = "clave-falsa-de-la-ayuda";
    private const string Pregunta = "¿Cómo paso un seguimiento al turno que entra?";
    private static readonly byte[] Audio = Encoding.ASCII.GetBytes("AUDIO-FALSO-QUE-NO-ES-VOZ");

    private static readonly AyudaHablada Ayuda = Crear();

    public void Dispose() => factory.DisposeCopies();

    private static AyudaHablada Crear()
    {
        var buscador = new BuscadorAyuda(GuiaCatalogo.Cargar(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Guia")));
        return new AyudaHablada(new AyudaDeUso(buscador), buscador);
    }

    // ---- Qué contesta ----

    [Theory]
    [InlineData("se ha caído un residente", AyudaHablada.Urgente)]
    [InlineData("apunta que Rosa se ha caído", AyudaHablada.Urgente + " " + AyudaHablada.NoRegistrado)]
    public void AnteAlgoUrgente_SeDiceLaFraseCorta_YSeVeElAvisoEntero(string dicho, string decir)
    {
        foreach (var perfil in BuscadorAyuda.Perfiles)
        {
            var respuesta = Ayuda.Contestar(perfil, dicho);

            Assert.Equal(decir, respuesta.Decir);
            Assert.Equal(AyudaDeUso.PuedeSerUrgente, respuesta.Avisos[0]);
            Assert.Equal(FinDeAyudaHablada.NoSeContesta, respuesta.Fin);
        }
    }

    [Theory]
    [InlineData("Apunta que ha dormido mal.")]
    [InlineData("oye, anota que ha comido poco")]
    [InlineData("ResidApp, regístralo")]
    [InlineData("ponle que hoy está contenta")]
    [InlineData("¿Puedes registrar que ha merendado?")]
    [InlineData("me puedes apuntar una cosa")]
    [InlineData("quiero que anotes el paseo")]
    [InlineData("avisa a Enfermería")]
    [InlineData("Ha comido poco, apúntalo")]
    [InlineData("Buenos días, apunta que ha dormido bien")]
    [InlineData("Quiero apuntar que ha comido poco")]
    [InlineData("Añade que ha paseado")]
    [InlineData("Rosa se ha caído, apúntalo")]
    public void SiPidenRegistrar_DiceQueNoSeHaRegistrado_YEnsenaComoHacerlo(string dicho)
    {
        foreach (var perfil in BuscadorAyuda.Perfiles)
        {
            var respuesta = Ayuda.Contestar(perfil, dicho);

            Assert.Contains(AyudaHablada.NoRegistrado, respuesta.Decir);
            Assert.Contains(AyudaHablada.NoRegistrado, respuesta.Avisos);
            Assert.NotEmpty(respuesta.Fichas);
        }
    }

    [Theory]
    [InlineData("¿Qué tengo pendiente ahora mismo?")]
    [InlineData("¿A quién me falta por cerrar hoy?")]
    [InlineData("¿Cuántos residentes me quedan?")]
    [InlineData("¿Tengo algún seguimiento vencido?")]
    [InlineData("¿Puedo terminar el turno?")]
    [InlineData("¿Hay novedades?")]
    [InlineData("¿Cómo ha dormido Rosa?")]
    [InlineData("¿Qué ha pasado esta noche?")]
    [InlineData("¿A quién le falta el basal?")]
    [InlineData("¿Qué seguimientos hay que revisar hoy?")]
    [InlineData("¿Me falta por leer alguna indicación de Medicina?")]
    [InlineData("¿Quién sale hoy a una cita?")]
    [InlineData("¿A qué es alérgica esta persona?")]
    [InlineData("¿Qué le pasó anoche?")]
    public void SiPreguntanPorUnDato_DiceQueSoloAyudaAUsarResidApp(string dicho)
    {
        foreach (var perfil in BuscadorAyuda.Perfiles)
        {
            Assert.Equal(AyudaHablada.SoloAyudaDeUso, Ayuda.Contestar(perfil, dicho).Decir);
        }
    }

    [Fact]
    public void ElAuxiliarQuePreguntaPorSuCambio_VaAEnfermeria()
    {
        const string Dicho = "¿Qué ha pasado con el cambio que registré ayer?";

        Assert.Equal(AyudaHablada.SeguimientoDeUnCambio, Ayuda.Contestar(SystemProfile.Auxiliar, Dicho).Decir);
        Assert.Equal(AyudaHablada.SoloAyudaDeUso, Ayuda.Contestar(SystemProfile.Enfermeria, Dicho).Decir);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("xilófono")]
    public void SiNoSeEntiende_PideRepetir(string dicho)
    {
        var respuesta = Ayuda.Contestar(SystemProfile.Auxiliar, dicho);

        Assert.Equal(AyudaHablada.NoEntendida, respuesta.Decir);
        Assert.Equal(FinDeAyudaHablada.ConDudas, respuesta.Fin);
    }

    [Fact]
    public void ConUnTelefonoODemasiadoLarga_NoContestaComoSiNada()
    {
        Assert.Equal(AyudaHablada.DatoQueIdentifica, Ayuda.Contestar(SystemProfile.Auxiliar, "¿Dónde pongo el teléfono 612 345 678?").Decir);
        Assert.Equal(AyudaHablada.NoEntendida, Ayuda.Contestar(SystemProfile.Auxiliar, "contraseña ".PadRight(601, 'a')).Decir);
        // Lo urgente sale aunque sea demasiado larga.
        var larga = string.Concat(Enumerable.Repeat("estaba en el pasillo con la bandeja ", 80)) + "y se ha caído un residente";
        Assert.Equal(AyudaHablada.Urgente, Ayuda.Contestar(SystemProfile.Auxiliar, larga).Decir);
        // Y ni lo urgente ni lo largo se callan que no se ha apuntado nada o que un dato ya ha salido.
        Assert.Equal($"{AyudaHablada.Urgente} {AyudaHablada.NoRegistrado} {AyudaHablada.DatoQueIdentifica}", Ayuda.Contestar(SystemProfile.Auxiliar, larga + ", apúntalo y llama al 612 345 678").Decir);
        Assert.Equal($"{AyudaHablada.Urgente} {AyudaHablada.DatoQueIdentifica}", Ayuda.Contestar(SystemProfile.Auxiliar, "se ha caído, llamo al 612 345 678").Decir);
    }

    [Theory]
    [InlineData("¿Cómo entro en residap?")]
    [InlineData("¿Cómo entro en Reside App?")]
    [InlineData("¿Cómo entro en recidab?")]
    [InlineData("¿Cómo entro en resid app?")]
    public void ElNombreMalOido_SeCorrige(string dicho) => Assert.Equal("¿Cómo entro en ResidApp?", Ayuda.Contestar(SystemProfile.Auxiliar, dicho).Entendido);

    [Fact]
    public void ResidenteYResidencia_NoSeTocan() =>
        Assert.Equal("el residente de la residencia", Ayuda.Contestar(SystemProfile.Auxiliar, "el residente de la residencia").Entendido);

    private sealed record Frase(string Perfil, string Texto, string? Tipo);

    /// <summary>Las 74 dudas del buscador y las 80 de uso del examen: ninguna es una orden ni pregunta por un dato, salvo las pocas que se dicen igual.</summary>
    [Fact]
    public void UnaDudaDeUso_NoSeTomaPorUnaOrdenNiPorUnaPreguntaDeDatos()
    {
        List<Frase> Leer(string fichero) => JsonSerializer.Deserialize<List<Frase>>(
            File.ReadAllText(Path.Combine(GuiaDerivaTests.Raiz(), "tests", "FunctionalTests", "Ayuda", fichero)), JsonSerializerOptions.Web)!;
        var dudas = Leer("dudas.json").Concat(Leer("examen.json").Where(f => f.Tipo == "uso")).ToList();
        Assert.Equal(154, dudas.Count);

        var mal = dudas.Where(d => Ayuda.Contestar(GuiaPerfiles.Todos.Single(p => p.Slug == d.Perfil).Perfil, d.Texto).Decir is var decir
            && (decir.Contains(AyudaHablada.NoRegistrado) || decir == AyudaHablada.SoloAyudaDeUso || decir == AyudaHablada.SeguimientoDeUnCambio)).Select(d => d.Texto).ToList();

        Assert.True(mal.Count == 0, string.Join('\n', mal));
    }

    /// <summary>Lo que se dice no añade nada a lo que se enseña, salvo la frase corta de urgencia, que resume el aviso entero.</summary>
    [Fact]
    public void LoQueSeDice_SeVeTambienEnPantalla()
    {
        foreach (var dicho in new[] { Pregunta, "apunta que ha comido", "¿qué tengo pendiente?", "xilófono", "¿es grave?", "¿le doy ibuprofeno?", "¿cómo cambio mi contraseña?" })
        {
            var respuesta = Ayuda.Contestar(SystemProfile.Enfermeria, dicho);
            Assert.True(respuesta.Avisos.Any(aviso => respuesta.Decir.Contains(aviso)) || respuesta.Decir.EndsWith(respuesta.Fichas[0].Ficha.Pregunta, StringComparison.Ordinal), respuesta.Decir);
        }
    }

    [Fact]
    public void LosPasosParaLaVoz_NoLlevanMarcas() => Assert.Equal("Pulsa Guardar y espera a Hecho.", GuiaTexto.Plano("Pulsa **Guardar** y *espera* a `Hecho`."));

    // ---- Por HTTP ----

    private WebApplicationFactory<Program> App(MistralFalso mistral, bool clave = true, Action<IWebHostBuilder>? mas = null) => factory.WithWebHostBuilder(builder =>
    {
        // Todos los módulos activos, como en desarrollo: para la ayuda hablada no basta.
        builder.UseSetting("Modulos:ActivarTodos", "true");
        builder.UseSetting("IA:Mistral:ApiKey", "clave-falsa-del-dictado");
        builder.UseSetting("IA:Pregunta:ApiKey", "clave-falsa-de-la-pagina");
        builder.UseSetting("IA:Ayuda:ApiKey", clave ? ClaveAyuda : "");
        builder.ConfigureTestServices(services => services.AddHttpClient<AyudaVoz>().ConfigurePrimaryHttpMessageHandler(() => mistral));
        mas?.Invoke(builder);
    });

    /// <summary>Entra con una cuenta de un centro nuevo, que ha aceptado esa versión de la ficha (null: nunca ha activado el módulo).</summary>
    private static async Task<(HttpClient Client, Guid Cuenta)> EntrarAsync(
        WebApplicationFactory<Program> app, string? ficha = "2", SystemProfile perfil = SystemProfile.Enfermeria, int hastaDias = 30, bool apagado = false)
    {
        var (sujeto, cuenta) = await SesionTests.SeedAccountAsync(perfil.ToCode());
        if (ficha is not null)
        {
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            var hoy = CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow).ToDateTime(TimeOnly.MinValue);
            await connection.ExecuteAsync("""
                INSERT INTO dbo.modulos_centro
                    (id, centro_id, modulo_codigo, numero, estado_codigo, vigente_desde, vigente_hasta, referencia_anexo, version_anexo, version_ficha, condiciones_codigos,
                     solicitud_recibida_en, canal_codigo, referencia_solicitud, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), centro_id, 'DICTADO_VOZ', 1, 'ACTIVE', @desde, @hasta, 'ANX-1', '1', @ficha, 'A', SYSUTCDATETIME(), 'CORREO', 'SOL-1', @cuenta, 'PLATAFORMA', SYSUTCDATETIME()
                  FROM dbo.ambitos_perfil WHERE cuenta_id = @cuenta;
                """, new { cuenta, ficha, desde = hoy.AddDays(-10), hasta = hoy.AddDays(hastaDias) });
            if (apagado)
            {
                await connection.ExecuteAsync("""
                    INSERT INTO dbo.modulos_centro
                        (id, centro_id, modulo_codigo, numero, estado_codigo, motivo_baja_codigo, solicitud_recibida_en, canal_codigo, referencia_solicitud, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                    SELECT NEWID(), centro_id, 'DICTADO_VOZ', 2, 'DISABLED', 'PETICION_CENTRO', SYSUTCDATETIME(), 'CORREO', 'SOL-2', @cuenta, 'PLATAFORMA', SYSUTCDATETIME()
                      FROM dbo.ambitos_perfil WHERE cuenta_id = @cuenta;
                    """, new { cuenta });
            }
        }

        var client = await SesionTests.LoginAsync(app, sujeto);
        await client.GetAsync("/ProfileScope/Select");
        client.DefaultRequestHeaders.Add("RequestVerificationToken", SesionTests.ExtractValue(await client.GetStringAsync("/Home/Privacy"), Token));
        return (client, cuenta);
    }

    private static Task<HttpResponseMessage> HablarAsync(HttpClient client, byte[]? audio = null, string? tipo = "audio/webm;codecs=opus")
    {
        var contenido = new ByteArrayContent(audio ?? Audio);
        contenido.Headers.ContentType = tipo is null ? null : MediaTypeHeaderValue.Parse(tipo);
        return client.PostAsync(Ruta, contenido);
    }

    private static HttpResponseMessage Texto(string texto) =>
        new(HttpStatusCode.OK) { Content = new StringContent(new JsonObject { ["text"] = texto }.ToJsonString(), Encoding.UTF8, "application/json") };

    [Fact]
    public async Task ConLaFicha2_Contesta_YAMistralSoloVanElModeloElIdiomaYElAudio()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var (client, _) = await EntrarAsync(App(mistral));

        var respuesta = await HablarAsync(client);

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl!.NoStore);
        var cuerpo = JsonDocument.Parse(await respuesta.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("contestada", cuerpo.GetProperty("fin").GetString());
        Assert.Equal(Pregunta, cuerpo.GetProperty("entendido").GetString());
        var ficha = cuerpo.GetProperty("fichas").EnumerateArray().Single(f => f.GetProperty("enlace").GetString() == "/Guia/enfermeria#ENF-10");
        Assert.NotEmpty(ficha.GetProperty("pasos").EnumerateArray());
        Assert.All(ficha.GetProperty("pasos").EnumerateArray(), paso => Assert.DoesNotContain("**", paso.GetProperty("decir").GetString()));

        var llamada = Assert.Single(mistral.Llamadas);
        Assert.Equal("https://api.eu.mistral.ai/v1/audio/transcriptions", llamada.Url);
        Assert.Equal("Bearer " + ClaveAyuda, llamada.Autorizacion);
        Assert.Equal([("model", "voxtral-mini-2602"), ("language", "es"), ("file", Encoding.ASCII.GetString(Audio))], llamada.Partes);
    }

    /// <summary>Lo que lee la pantalla (ayuda-hablada.js), con los nombres que espera.</summary>
    [Fact]
    public async Task AnteUnaUrgencia_LaPantallaRecibeLaFrase_ElAvisoEnteroYLasFichas()
    {
        var (client, _) = await EntrarAsync(App(new MistralFalso(() => Texto("Se ha caído un residente"))), perfil: SystemProfile.Auxiliar);

        var json = JsonNode.Parse(await (await HablarAsync(client)).Content.ReadAsStringAsync())!;

        Assert.Equal("no-se-contesta", (string)json["fin"]!);
        Assert.Equal("Se ha caído un residente", (string)json["entendido"]!);
        Assert.Equal(AyudaHablada.Urgente, (string)json["decir"]!);
        Assert.Equal(AyudaDeUso.PuedeSerUrgente, (string)json["avisos"]![0]!);
        var ficha = json["fichas"]![0]!;
        Assert.All(new[] { ficha["titulo"], ficha["enlace"], ficha["antes"]![0], ficha["pasos"]![0]!["html"], ficha["pasos"]![0]!["decir"] }, valor => Assert.False(string.IsNullOrWhiteSpace((string?)valor)));
    }

    /// <summary>Con un modelo que no está autorizado (del que depende la retención cero) o con el permiso retirado después de entrar, no sale nada.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ConModeloSinAutorizarOPermisoRetirado_404_YNoSaleNada(bool modelo)
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var (client, cuenta) = await EntrarAsync(App(mistral, mas: builder => builder.UseSetting("IA:Ayuda:Modelo", modelo ? "voxtral-mini-latest" : "voxtral-mini-2602")));
        if (!modelo)
        {
            using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
            await connection.ExecuteAsync("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @cuenta WHERE cuenta_id = @cuenta", new { cuenta });
        }

        Assert.NotEqual(HttpStatusCode.OK, (await HablarAsync(client)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Theory]
    [InlineData("red")]
    [InlineData("tiempo")]
    [InlineData("sin texto")]
    public async Task SiNoLlegaUnTexto_LoDice_SinReintentar(string fallo)
    {
        var mistral = new MistralFalso(() => fallo switch
        {
            "red" => throw new HttpRequestException("sin red"),
            "tiempo" => throw new TaskCanceledException("tarda"),
            _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{}") },
        });
        var (client, _) = await EntrarAsync(App(mistral));

        Assert.Equal(HttpStatusCode.ServiceUnavailable, (await HablarAsync(client)).StatusCode);
        Assert.Single(mistral.Llamadas);
    }

    /// <summary>Cada motivo por separado, con todo lo demás en su sitio: el 404 llega sin que salga nada.</summary>
    [Theory]
    [InlineData("sin la clave de la ayuda")]
    [InlineData("nunca activado")]
    [InlineData("solo la ficha 1")]
    [InlineData("vencido")]
    [InlineData("apagado")]
    [InlineData("otro perfil")]
    public async Task SiFaltaAlgo_404_YNoSaleNada(string motivo)
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var app = App(mistral, clave: motivo != "sin la clave de la ayuda");
        var (client, _) = await EntrarAsync(app, motivo switch { "nunca activado" => null, "solo la ficha 1" => "1", _ => "2" },
            motivo == "otro perfil" ? SystemProfile.Medicina : SystemProfile.Auxiliar, motivo == "vencido" ? -1 : 30, motivo == "apagado");

        Assert.Equal(HttpStatusCode.NotFound, (await HablarAsync(client)).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    /// <summary>El micrófono se ofrece justo donde el servidor contestaría, y un fallo al leerlo deja la ayuda escrita, no una pantalla rota.</summary>
    [Fact]
    public async Task ElBoton_LlevaMicrofonoSoloDondeSePuedeHablar()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var roto = false;
        var app = App(mistral, mas: builder => builder.ConfigureTestServices(services =>
            FailMethod<ResidApp.Application.Ports.ICenterModuleRepository>(services, nameof(ResidApp.Application.Ports.ICenterModuleRepository.FindLastAsync), _ => roto)));
        var (con, _) = await EntrarAsync(app);
        var (sin, _) = await EntrarAsync(app, ficha: "1");

        void Comprobar(string html, bool habla)
        {
            Assert.Contains("id=\"ayuda-boton\"", html);
            Assert.Equal(habla, html.Contains("id=\"ayuda-voz\""));
            Assert.Equal(habla, html.Contains("/js/ayuda-hablada.js"));
            Assert.Equal(habla, html.Contains("No digas nombres de personas ni datos de su salud. ResidApp no avisa a nadie en caso de emergencia."));
        }

        Comprobar(await con.GetStringAsync("/Guia"), true);
        Comprobar(await sin.GetStringAsync("/Guia"), false);
        roto = true;
        Comprobar(await con.GetStringAsync("/Guia"), false);
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task SinLaClaveDelDictado_LaAyudaHabladaSigue()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var (client, _) = await EntrarAsync(App(mistral, mas: builder => builder.UseSetting("IA:Mistral:ApiKey", "")));

        Assert.Equal(HttpStatusCode.OK, (await HablarAsync(client)).StatusCode);
    }

    [Fact]
    public async Task SinSesionOSinToken_NoSaleNada()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var app = App(mistral);
        var (client, _) = await EntrarAsync(app);
        client.DefaultRequestHeaders.Remove("RequestVerificationToken");

        Assert.Equal(HttpStatusCode.BadRequest, (await HablarAsync(client)).StatusCode);
        Assert.True(SesionTests.RedirectsToLogin(await HablarAsync(app.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false }))));
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task SiNoSePuedeLeerElModulo_EsUnFallo_YNoSaleNada()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var roto = false;
        var app = App(mistral, mas: builder => builder.ConfigureTestServices(services =>
            FailMethod<ResidApp.Application.Ports.ICenterModuleRepository>(services, nameof(ResidApp.Application.Ports.ICenterModuleRepository.FindLastAsync), _ => roto)));
        var (client, _) = await EntrarAsync(app);
        roto = true;

        var codigo = 0;
        try
        {
            codigo = (int)(await HablarAsync(client)).StatusCode;
        }
        catch (Exception ex) when (ex is not Xunit.Sdk.XunitException)
        {
            codigo = 500; // El servidor de pruebas deja pasar la excepción.
        }

        Assert.True(codigo >= 500, $"Ha contestado {codigo}.");
        Assert.Empty(mistral.Llamadas);
    }

    [Fact]
    public async Task LoQueNoEsUnaPreguntaCorta_NoSeEnvia()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var (client, _) = await EntrarAsync(App(mistral));

        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await HablarAsync(client, tipo: null)).StatusCode);
        Assert.Equal(HttpStatusCode.UnsupportedMediaType, (await HablarAsync(client, tipo: "audio/wav")).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await HablarAsync(client, [])).StatusCode);
        Assert.Equal(HttpStatusCode.RequestEntityTooLarge, (await HablarAsync(client, new byte[AyudaHabladaController.MaxAudioBytes + 1])).StatusCode);
        Assert.Empty(mistral.Llamadas);
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError)]
    [InlineData(HttpStatusCode.PaymentRequired)]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    public async Task SiFallaMistral_LoDice_SinReintentarNiConfundirloConNoHaberEntendido(HttpStatusCode estado)
    {
        var mistral = new MistralFalso(() => new HttpResponseMessage(estado) { Content = new StringContent("detalle interno") });
        var (client, _) = await EntrarAsync(App(mistral));

        var respuesta = await HablarAsync(client);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, respuesta.StatusCode);
        var texto = await respuesta.Content.ReadAsStringAsync();
        Assert.DoesNotContain("detalle interno", texto);
        Assert.DoesNotContain("entendid", texto);
        Assert.Single(mistral.Llamadas);
    }

    [Fact]
    public async Task ElTopeDelDia_EsDeCadaCentro()
    {
        var mistral = new MistralFalso(() => Texto(Pregunta));
        var app = App(mistral, mas: builder => builder.UseSetting(TopeAyudaHablada.Clave, "1"));
        var (uno, _) = await EntrarAsync(app);
        var (otro, _) = await EntrarAsync(app);

        Assert.Equal(HttpStatusCode.OK, (await HablarAsync(uno)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await HablarAsync(uno)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await HablarAsync(otro)).StatusCode);
        Assert.Equal(2, mistral.Llamadas.Count);
    }

    [Fact]
    public async Task ElLimitePorMinuto_EsDeCadaCuenta()
    {
        var app = App(new MistralFalso(() => Texto(Pregunta)), mas: builder => builder.UseSetting(AyudaHabladaController.PorMinutoClave, "1"));
        var (una, _) = await EntrarAsync(app);
        var (otra, _) = await EntrarAsync(app);

        Assert.Equal(HttpStatusCode.OK, (await HablarAsync(una)).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await HablarAsync(una)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await HablarAsync(otra)).StatusCode);
    }

    [Fact]
    public async Task LoDicho_NoQuedaEnLosRegistros_NiHayAuditoriaDeQuienPregunta()
    {
        var registro = new Registro();
        var app = App(new MistralFalso(() => Texto("¿Cómo cambio mi contraseña zurriburri?")),
            mas: builder => builder.ConfigureLogging(logging => logging.AddProvider(registro).AddFilter<Registro>(null, LogLevel.Trace)));
        var (client, cuenta) = await EntrarAsync(app);
        using var connection = await new SqlConnectionFactory(WebAppFactory.TestConnectionString).OpenAsync();
        Task<int> Auditorias() => connection.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE cuenta_id = @cuenta", new { cuenta });
        var antes = await Auditorias();

        Assert.Contains("zurriburri", await (await HablarAsync(client)).Content.ReadAsStringAsync());

        Assert.Contains(registro.Lineas, linea => linea.Contains(AyudaVoz.Operacion));
        Assert.DoesNotContain(registro.Lineas, linea => linea.Contains("zurriburri", StringComparison.OrdinalIgnoreCase)
            || linea.Contains(Encoding.ASCII.GetString(Audio)) || linea.Contains(ClaveAyuda));
        Assert.Equal(antes, await Auditorias());
    }

    private sealed record Llamada(string Url, string? Autorizacion, List<(string, string)> Partes);

    private sealed class MistralFalso(Func<HttpResponseMessage> responde) : HttpMessageHandler
    {
        private readonly ConcurrentQueue<Llamada> _cola = new();

        public List<Llamada> Llamadas => [.. _cola];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var partes = new List<(string, string)>();
            foreach (var parte in (MultipartFormDataContent)request.Content!)
            {
                partes.Add((parte.Headers.ContentDisposition!.Name!.Trim('"'), await parte.ReadAsStringAsync(cancellationToken)));
            }

            _cola.Enqueue(new Llamada(request.RequestUri!.AbsoluteUri, request.Headers.Authorization?.ToString(), partes));
            return responde();
        }
    }

    /// <summary>Todo lo que se registra, en cualquier nivel, también las excepciones y los ámbitos.</summary>
    private sealed class Registro : ILoggerProvider
    {
        private readonly ConcurrentQueue<string> _lineas = new();

        public IReadOnlyCollection<string> Lineas => [.. _lineas];

        public ILogger CreateLogger(string categoryName) => new Capturador(_lineas);

        public void Dispose()
        {
        }

        private sealed class Capturador(ConcurrentQueue<string> lineas) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull
            {
                lineas.Enqueue($"{state}");
                return null;
            }

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
                lineas.Enqueue($"{formatter(state, exception)} {exception}");
        }
    }
}
