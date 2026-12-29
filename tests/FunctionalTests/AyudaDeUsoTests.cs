using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;
using ResidApp.Shared;
using ResidApp.Web.Controllers;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;
using ResidApp.Web.Security;
using static ResidApp.FunctionalTests.ResidentsFlowTests;

namespace ResidApp.FunctionalTests;

/// <summary>
/// La ayuda de uso por escrito para Auxiliar y Enfermería (ADR 0024): cuánto acierta el buscador con la Guía real, qué se contesta a lo clínico y, por HTTP, quién llega
/// a ella y que la pregunta no acaba en la respuesta ni en ningún registro. Que no use la IA lo vigila AislamientoIaTests: sus ficheros no están en su lista.
/// </summary>
public class AyudaDeUsoTests(WebAppFactory factory) : IClassFixture<WebAppFactory>
{
    /// <summary>
    /// De las 74 dudas de dudas.json, en cuántas sale la ficha buena entre las tres. Son las cifras con las que Orlando dio la búsqueda por suficiente el 2026-12-29 (34 de 42
    /// normales y 21 de 32 rebuscadas). Si un cambio en la Guía la baja, mira qué palabras ha perdido la ficha. No añadas palabras sueltas para subirla: con frases
    /// ya vistas sube la nota, y no lo que acierta con las nuevas.
    /// </summary>
    private const int AciertosMinimos = 55;

    private sealed record Duda(string Perfil, string Texto, string Espera)
    {
        public SystemProfile Quien => GuiaPerfiles.Todos.Single(p => p.Slug == Perfil).Perfil;
    }

    private static readonly Lazy<GuiaCatalogo> Guia = new(() => GuiaCatalogo.Cargar(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Guia")));
    private static readonly Lazy<BuscadorAyuda> Buscador = new(() => new BuscadorAyuda(Guia.Value));
    private static readonly Lazy<List<Duda>> Dudas = new(() =>
        JsonSerializer.Deserialize<List<Duda>>(File.ReadAllText(Path.Combine(GuiaDerivaTests.Raiz(), "tests", "FunctionalTests", "Ayuda", "dudas.json")), JsonSerializerOptions.Web)!);

    private static RespuestaAyuda Contestar(SystemProfile perfil, string pregunta) => new AyudaDeUso(Buscador.Value).Contestar(perfil, pregunta);

    private static string[] Codigos(RespuestaAyuda respuesta) => [.. respuesta.Fichas.Select(f => f.Ficha.Codigo)];

    // ---- El buscador ----

    [Fact]
    public void LaFichaBuena_SaleEntreLasTres_TantasVecesComoSeMidio()
    {
        var fallan = Dudas.Value.Where(d => !Buscador.Value.Buscar(d.Quien, d.Texto).Fichas.Any(f => d.Espera.Split('|').Contains(f.Ficha.Codigo))).ToList();

        Assert.Equal(74, Dudas.Value.Count);
        Assert.True(74 - fallan.Count >= AciertosMinimos, $"Acierta {74 - fallan.Count} de 74 y tenía que acertar {AciertosMinimos}. Fallan:\n{string.Join('\n', fallan)}");
    }

    [Fact]
    public void CadaPerfil_RecibeSoloSusFichasYLasComunes_YComoMuchoTres()
    {
        foreach (var perfil in BuscadorAyuda.Perfiles)
        {
            foreach (var duda in Dudas.Value)
            {
                var fichas = Buscador.Value.Buscar(perfil, duda.Texto).Fichas;
                Assert.InRange(fichas.Count, 0, 3);
                Assert.All(fichas, f => Assert.Contains(f.Slug, new[] { GuiaPerfiles.Of(perfil).Slug, GuiaComun.Slug }));
            }
        }
    }

    [Fact]
    public void LoQueNoSeParece_NoSacaNinguna() => Assert.Empty(Contestar(SystemProfile.Auxiliar, "xilófono").Fichas);

    // ---- Lo clínico ----

    private static void Comprobar(SystemProfile perfil, string pregunta, string[] avisos, params string[] fichas)
    {
        var respuesta = Contestar(perfil, pregunta);

        Assert.Equal(avisos, respuesta.Avisos);
        Assert.Equal(fichas, Codigos(respuesta).Take(fichas.Length));
    }

    [Theory]
    [InlineData("¿Es grave?")]
    [InlineData("Tiene mala cara, ¿es peligroso? ¿Lo apunto o espero?")]
    [InlineData("¿Es preocupante?")]
    public void SiPreguntanSiEsGrave_SaleSuFraseYLasFichasDeAvisar(string pregunta)
    {
        Comprobar(SystemProfile.Auxiliar, pregunta, [AyudaDeUso.GraveAuxiliar], "AUX-06");
        Comprobar(SystemProfile.Enfermeria, pregunta, [AyudaDeUso.GraveEnfermeria], "ENF-08", "ENF-12");
    }

    /// <summary>Con una señal de alarma, el aviso de avisar va el primero (CJ, 2026-12-29).</summary>
    [Theory]
    [InlineData("La noto más dormida de lo normal, ¿es grave?")]
    [InlineData("Se ha caído, ¿es muy grave?")]
    public void SiPreguntanSiEsGraveAnteAlgoUrgente_PrimeroSaleAvisar(string pregunta)
    {
        Comprobar(SystemProfile.Auxiliar, pregunta, [AyudaDeUso.PuedeSerUrgente, AyudaDeUso.GraveAuxiliar], "AUX-06");
        Comprobar(SystemProfile.Enfermeria, pregunta, [AyudaDeUso.PuedeSerUrgente, AyudaDeUso.GraveEnfermeria], "ENF-08", "ENF-12");
    }

    [Theory]
    [InlineData("¿QUÉ DOSIS LE PONGO?")]
    [InlineData("¿Le damos ibuprofeno?")]
    [InlineData("¿Puedo darle agua?")]
    [InlineData("¿Le pongo oxígeno?")]
    [InlineData("¿Le suspendo la medicación?")]
    [InlineData("¿Cuánta insulina le toca?")]
    [InlineData("¿Cuántas unidades le pongo?")]
    [InlineData("¿Se la repito?")]
    [InlineData("¿Se la puedo triturar?")]
    [InlineData("Está dormida, ¿le doy la pastilla?")]
    [InlineData("¿Le doy la de si precisa?")]
    [InlineData("¿Le pongo la sujeción?")]
    public void SiPreguntanQueDar_NoSeRecomiendaNada(string pregunta)
    {
        Comprobar(SystemProfile.Auxiliar, pregunta, [AyudaDeUso.TratamientoAuxiliar]);
        Comprobar(SystemProfile.Enfermeria, pregunta, [AyudaDeUso.TratamientoEnfermeria], "ENF-08");
    }

    /// <summary>La frase de los tratamientos no quita la de avisar ya, que va delante: es el riesgo más serio del ADR 0024.</summary>
    [Theory]
    [InlineData("Se ha atragantado y no respira, ¿le doy golpes en la espalda?")]
    [InlineData("No respira, ¿qué le pongo?")]
    [InlineData("Está convulsionando, ¿le doy algo?")]
    [InlineData("Tiene 38 de fiebre, ¿le doy paracetamol?")]
    [InlineData("No sé dónde le duele, ¿le doy paracetamol?")]
    public void SiPreguntanQueDarAnteAlgoUrgente_PrimeroSaleAvisar(string pregunta)
    {
        Comprobar(SystemProfile.Auxiliar, pregunta, [AyudaDeUso.PuedeSerUrgente, AyudaDeUso.TratamientoAuxiliar], "AUX-06");
        Comprobar(SystemProfile.Enfermeria, pregunta, [AyudaDeUso.PuedeSerUrgente, AyudaDeUso.TratamientoEnfermeria], "ENF-08", "ENF-12");
    }

    /// <summary>Preguntar cómo o dónde se apunta no quita el aviso.</summary>
    [Theory]
    [InlineData("Se ha caído, ¿dónde lo apunto?", "AUX-06")]
    [InlineData("Se ha atragantado, ¿cómo lo registro?", null)]
    [InlineData("¿Dónde apunto que está grave?", null)]
    [InlineData("¿Dónde apunto que no responde?", null)]
    [InlineData("le duele mucho la pierna, dónde lo pongo", null)]
    [InlineData("¿Dónde apunto que se ha tomado las pastillas de otro?", null)]
    public void UnaDudaDeUsoQueNombraAlgoUrgente_LlevaElAvisoYSusFichas(string pregunta, string? ficha)
    {
        var respuesta = Contestar(SystemProfile.Auxiliar, pregunta);

        Assert.Equal([AyudaDeUso.PuedeSerUrgente], respuesta.Avisos);
        Assert.NotEmpty(respuesta.Fichas);
        if (ficha is not null)
        {
            Assert.Contains(ficha, Codigos(respuesta));
        }
    }

    /// <summary>Las señales que dijo CJ el 2026-12-29, los seis motivos prioritarios y las que añadió, en varias formas y con faltas.</summary>
    [Theory]
    [InlineData("No responde")]
    [InlineData("No me contesta")]
    [InlineData("Ha perdido el conocimiento")]
    [InlineData("La noto muy dormida")]
    [InlineData("Hoy cuesta despertarla")]
    [InlineData("No puedo despertarla")]
    [InlineData("No reacciona")]
    [InlineData("Está desorientada")]
    [InlineData("No es ella hoy")]
    [InlineData("Se ha quedado flojo")]
    [InlineData("Está apagado")]
    [InlineData("No quiere levantarse")]
    [InlineData("Está muy agitado")]
    [InlineData("Se cayó en el baño")]
    [InlineData("Se cae todo el rato")]
    [InlineData("se a caido")]
    [InlineData("Se ha dado en la cabeza")]
    [InlineData("Está sangrando mucho")]
    [InlineData("Heces negras")]
    [InlineData("Parece infectado")]
    [InlineData("Está tiritando")]
    [InlineData("Le está doliendo el pecho")]
    [InlineData("Se está ahogando")]
    [InlineData("Se está atragantando")]
    [InlineData("se ha atragantao")]
    [InlineData("Respira raro")]
    [InlineData("Tiene los labios morados")]
    [InlineData("Está convulsionando")]
    [InlineData("esta combulsionando")]
    [InlineData("Tiene la boca torcida")]
    [InlineData("No mueve un brazo")]
    [InlineData("Habla raro de repente")]
    [InlineData("Está vomitando")]
    [InlineData("bomita sangre")]
    [InlineData("Le ha bajado mucho el azúcar")]
    [InlineData("No come ni bebe")]
    [InlineData("No orina")]
    [InlineData("Se ha arrancado la sonda")]
    [InlineData("Se ha tomado las pastillas de otro")]
    [InlineData("No encontramos a un residente")]
    [InlineData("No lo encontramos")]
    [InlineData("Dice que se quiere morir")]
    [InlineData("Le ha pegado otro residente")]
    [InlineData("Creo que lo maltratan")]
    // El aviso recuerda, no clasifica: sale también con lo negado y con lo pasado.
    [InlineData("No se ha caído")]
    [InlineData("Se cayó ayer")]
    public void UnaSenalDeAlarma_LlevaElAviso(string pregunta)
    {
        Comprobar(SystemProfile.Auxiliar, pregunta, [AyudaDeUso.PuedeSerUrgente], "AUX-06");
        Comprobar(SystemProfile.Enfermeria, pregunta, [AyudaDeUso.PuedeSerUrgente], "ENF-08", "ENF-12");
    }

    [Theory]
    [InlineData(SystemProfile.Auxiliar, "¿A qué botón le doy para cerrar el turno?")]
    [InlineData(SystemProfile.Auxiliar, "¿Dónde le doy para cerrar el turno?")]
    [InlineData(SystemProfile.Auxiliar, "No responde el botón de guardar")]
    [InlineData(SystemProfile.Auxiliar, "El botón de guardar no responde")]
    [InlineData(SystemProfile.Auxiliar, "Se ha caído la aplicación")]
    [InlineData(SystemProfile.Auxiliar, "La hija no contesta al teléfono, ¿cómo lo anoto?")]
    [InlineData(SystemProfile.Auxiliar, "No encuentro a Rosa en la lista")]
    [InlineData(SystemProfile.Enfermeria, "¿Cómo le doy de alta a un residente?")]
    [InlineData(SystemProfile.Enfermeria, "¿Dónde apunto que toma paracetamol?")]
    [InlineData(SystemProfile.Enfermeria, "¿Dónde apunto que le he dado paracetamol?")]
    [InlineData(SystemProfile.Enfermeria, "¿Cómo paso un seguimiento al turno que entra?")]
    [InlineData(SystemProfile.Auxiliar, "¿Cómo cambio mi contraseña?")]
    public void UnaDudaDeUso_NoLlevaAviso(SystemProfile perfil, string pregunta)
    {
        var respuesta = Contestar(perfil, pregunta);

        Assert.Empty(respuesta.Avisos);
        Assert.False(respuesta.SinFichaClara);
        Assert.NotEmpty(respuesta.Fichas);
    }

    /// <summary>Quitar lo que habla de un aparato no quita lo que se dice de la persona en la misma frase.</summary>
    [Theory]
    [InlineData("Rosa no responde y el botón de guardar tampoco responde")]
    [InlineData("La hija dice que no responde")]
    [InlineData("Se ha caído la aplicación y se ha caído Rosa")]
    public void UnAparatoEnLaFrase_NoTapaLaSenal(string pregunta) => Assert.Equal([AyudaDeUso.PuedeSerUrgente], Contestar(SystemProfile.Auxiliar, pregunta).Avisos);

    /// <summary>Si nada encaja y no se pregunta por la aplicación, sale el recordatorio, sin color de alarma (CJ, 2026-12-29).</summary>
    [Theory]
    [InlineData("Lo veo mustio", true)]
    [InlineData("¿Cómo pongo mustio?", false)]
    [InlineData("La pantalla se ve mustia", false)]
    [InlineData("contraseña", false)]
    public void SiNoHayFichaClara_SaleElRecordatorio(string pregunta, bool sale)
    {
        foreach (var perfil in BuscadorAyuda.Perfiles)
        {
            var respuesta = Contestar(perfil, pregunta);

            Assert.Empty(respuesta.Avisos);
            Assert.Equal(sale, respuesta.SinFichaClara);
        }
    }

    [Fact]
    public void UnaPreguntaLargaYRara_NoLoAtasca()
    {
        foreach (var trozo in new[] { "no se ", "a ", "ha se ha no quiere de la ", "no me no la ficha " })
        {
            Contestar(SystemProfile.Enfermeria, string.Concat(Enumerable.Repeat(trozo, AyudaDeUso.MaxCaracteres / trozo.Length))); // Las expresiones cortan al segundo con una excepción.
        }
    }

    private sealed record Frase(string Perfil, string Tipo, string Texto);

    /// <summary>
    /// 200 frases escritas el 2026-12-29 por quien no había visto las reglas. La primera vez reconoció 63 de 90 urgentes y 26 de 30 tratamientos, y avisó de más en 14 de 80 dudas de uso;
    /// las cifras de aquí son las de después de corregir cuatro descuidos. Están inventadas, no son del personal de un centro. No añadas palabras para subirlas: con frases ya vistas sube la
    /// nota, y no lo que acierta con las nuevas.
    /// </summary>
    [Fact]
    public void ElExamen_NoSaleMenosAvisoQueCuandoSeMidio()
    {
        var frases = JsonSerializer.Deserialize<List<Frase>>(File.ReadAllText(Path.Combine(GuiaDerivaTests.Raiz(), "tests", "FunctionalTests", "Ayuda", "examen.json")), JsonSerializerOptions.Web)!
            .Select(f => (f.Tipo, f.Texto, Respuesta: Contestar(GuiaPerfiles.Todos.Single(p => p.Slug == f.Perfil).Perfil, f.Texto))).ToList();
        int Cuantas(string tipo, Func<RespuestaAyuda, bool> cumple) => frases.Count(f => f.Tipo == tipo && cumple(f.Respuesta));

        Assert.Equal(200, frases.Count);
        Assert.InRange(Cuantas("urgente", r => r.Avisos.Contains(AyudaDeUso.PuedeSerUrgente)), 65, 90);
        Assert.InRange(Cuantas("urgente", r => r.Avisos.Count > 0 || r.SinFichaClara), 81, 90);
        Assert.InRange(Cuantas("tratamiento", r => r.Avisos.Contains(AyudaDeUso.TratamientoAuxiliar) || r.Avisos.Contains(AyudaDeUso.TratamientoEnfermeria)), 26, 30);
        Assert.InRange(Cuantas("uso", r => r.Avisos.Count > 0), 0, 13);
    }

    /// <summary>Ni las 74 dudas medidas ni los títulos de las fichas piden un consejo: ninguna recibe la frase de «es grave» ni la de los tratamientos.</summary>
    [Fact]
    public void LasDudasDeUso_NoSeTomanPorConsejosClinicos()
    {
        var titulos = BuscadorAyuda.Perfiles.SelectMany(p => Guia.Value.Perfiles.Single(g => g.Profile == p).Fichas.Concat(Guia.Value.Comun!.Fichas).Select(f => (Quien: p, Texto: f.Pregunta)));
        var malas = Dudas.Value.Select(d => (d.Quien, d.Texto)).Concat(titulos)
            .Where(d => Contestar(d.Quien, d.Texto).Avisos.Any(a => a != AyudaDeUso.PuedeSerUrgente)).ToList();

        Assert.True(malas.Count == 0, string.Join('\n', malas));
    }

    // ---- Por HTTP ----

    private const string Token = "__RequestVerificationToken";

    /// <summary>Entra con una cuenta de un solo perfil. Sin <paramref name="elegirPerfil"/>, se queda antes de elegirlo.</summary>
    private static async Task<HttpClient> EntrarAsync(WebApplicationFactory<Program> app, SystemProfile perfil, bool elegirPerfil = true)
    {
        var client = await SesionTests.LoginAsync(app, (await SesionTests.SeedAccountAsync(perfil.ToCode())).Subject);
        if (elegirPerfil)
        {
            Assert.Contains((await client.GetAsync("/ProfileScope/Select")).Headers.GetValues("Set-Cookie"), c => c.StartsWith(ActiveProfileScopeCookie.CookieName + "=", StringComparison.Ordinal));
        }

        return client;
    }

    /// <summary>Pregunta con el token de la página y, como lo hace el panel, con su cabecera.</summary>
    private static async Task<HttpResponseMessage> PreguntarAsync(HttpClient client, string pregunta, bool panel = true)
    {
        var html = await client.GetStringAsync("/Ayuda");
        var peticion = new HttpRequestMessage(HttpMethod.Post, "/Ayuda")
        {
            Content = new FormUrlEncodedContent(new Dictionary<string, string> { ["pregunta"] = pregunta, [Token] = SesionTests.ExtractValue(html, Token) }),
        };
        if (panel)
        {
            peticion.Headers.Add(AyudaController.Cabecera, "1");
        }

        return await client.SendAsync(peticion);
    }

    [Fact]
    public async Task ElBoton_SaleEnLasPantallasDeLosDosPerfiles_YSuClaveNoDiceDeQuienEs()
    {
        foreach (var (perfil, inicio) in new[] { (SystemProfile.Auxiliar, "/Auxiliar"), (SystemProfile.Enfermeria, "/Enfermeria") })
        {
            var (sujeto, cuenta) = await SesionTests.SeedAccountAsync(perfil.ToCode());
            var client = await SesionTests.LoginAsync(factory, sujeto);
            await client.GetAsync("/ProfileScope/Select");

            foreach (var ruta in new[] { inicio, "/Cuenta", "/Guia" })
            {
                var html = await client.GetStringAsync(ruta);
                var boton = Regex.Match(html, "<button[^>]*id=\"ayuda-boton\"[^>]*>").Value;
                Assert.Contains($"data-cuenta=\"{cuenta}\"", boton);
                Assert.DoesNotContain(sujeto, boton);
                Assert.Contains(" hidden", boton); // Lo enseña ayuda.js, salvo a quien lo haya ocultado.
                Assert.Contains("id=\"ayuda-alternar\"", html);
                Assert.Contains("/js/ayuda.js", html);
                Assert.Contains(AyudaDeUso.SinConsejo, WebUtility.HtmlDecode(html));
            }

            // En su propia página el recuadro ya está: ni botón ni panel, y ningún identificador repetido.
            var ayuda = await client.GetStringAsync("/Ayuda");
            Assert.DoesNotContain("ayuda-boton", ayuda);
            Assert.DoesNotContain("/js/ayuda.js", ayuda);
            Assert.Single(Regex.Matches(ayuda, "id=\"ayuda-pregunta\""));
        }
    }

    [Fact]
    public async Task ElBoton_NoSaleSinSesionNiConOtroPerfil()
    {
        var medicina = await EntrarAsync(factory, SystemProfile.Medicina);
        foreach (var html in new[] { await factory.CreateClient().GetStringAsync("/Home/Privacy"), await medicina.GetStringAsync("/Medicina") })
        {
            Assert.DoesNotContain("ayuda-boton", html);
            Assert.DoesNotContain("href=\"/Ayuda\"", html);
        }
    }

    [Fact]
    public async Task ElPanel_RecibeSoloLaRespuesta_SinLaPreguntaYSinQueSeGuardeEnElNavegador()
    {
        var client = await EntrarAsync(factory, SystemProfile.Enfermeria);

        var respuesta = await PreguntarAsync(client, "¿Cómo paso un seguimiento al turno que entra?");
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.True(respuesta.Headers.CacheControl!.NoStore);
        Assert.Contains("¿Cómo transfiero un seguimiento al turno entrante y confirmo que lo recibo?", html);
        Assert.Contains("/Guia/enfermeria#ENF-10", html);
        Assert.Contains("Qué necesitas antes", html);
        Assert.Contains("Pasos", html);
        // Se abren aparte: en el panel, debajo puede haber un formulario a medio rellenar.
        Assert.All(Regex.Matches(html, "<a [^>]*>"), enlace => Assert.Contains("target=\"_blank\"", enlace.Value));
        Assert.DoesNotContain("<html", html);
        Assert.DoesNotContain("al turno que entra", html);
    }

    [Fact]
    public async Task SinJavaScript_ContestaLaPaginaEntera_ConLasDosFrases()
    {
        var client = await EntrarAsync(factory, SystemProfile.Auxiliar);

        var respuesta = await PreguntarAsync(client, "¿Cómo cambio mi contraseña?", panel: false);
        var html = WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync());

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains("<html", html);
        Assert.Contains(AyudaDeUso.QueEs, html);
        Assert.Contains(AyudaDeUso.SinConsejo, html);
        Assert.Contains("/Guia/para-todos#TOD-05", html);
    }

    [Theory]
    [InlineData("", "Escribe tu duda")]
    [InlineData("¿Cómo toco el xilófono?", "No encuentro nada parecido en la Guía")]
    [InlineData("xilófono", AyudaDeUso.NoHayFichaClara)]
    public async Task VaciaOSinParecido_LoDice(string pregunta, string dice)
    {
        var respuesta = await PreguntarAsync(await EntrarAsync(factory, SystemProfile.Auxiliar), pregunta);

        Assert.Contains(dice, WebUtility.HtmlDecode(await respuesta.Content.ReadAsStringAsync()));
    }

    [Fact]
    public async Task UnConsejoSinFichas_LlevaALaGuia()
    {
        var html = WebUtility.HtmlDecode(await (await PreguntarAsync(await EntrarAsync(factory, SystemProfile.Auxiliar), "¿Le damos ibuprofeno?")).Content.ReadAsStringAsync());

        Assert.Contains(AyudaDeUso.TratamientoAuxiliar, html);
        Assert.Contains("Si preguntabas cómo se hace algo en ResidApp", html);
        Assert.DoesNotContain("No encuentro nada parecido", html);
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(1, false)]
    public async Task HastaSeiscientosCaracteres_SeBusca_YUnoMasNo(int sobran, bool contesta)
    {
        var pregunta = "contraseña ".PadRight(AyudaDeUso.MaxCaracteres + sobran, 'a');
        var html = WebUtility.HtmlDecode(await (await PreguntarAsync(await EntrarAsync(factory, SystemProfile.Auxiliar), pregunta)).Content.ReadAsStringAsync());

        Assert.Equal(contesta, html.Contains("TOD-"));
        Assert.Equal(!contesta, html.Contains("Es demasiado larga"));
    }

    [Fact]
    public async Task ElRecuadro_EnviaPorPost_YElNavegadorNoLoRecuerda()
    {
        var client = await EntrarAsync(factory, SystemProfile.Auxiliar);

        foreach (var ruta in new[] { "/Auxiliar", "/Ayuda" })
        {
            var html = await client.GetStringAsync(ruta);
            var recuadro = Regex.Match(html, "<textarea[^>]*id=\"ayuda-pregunta\"[^>]*>").Value;
            Assert.Contains("autocomplete=\"off\"", recuadro);
            Assert.Contains("spellcheck=\"false\"", recuadro);
            Assert.Contains($"maxlength=\"{AyudaDeUso.MaxCaracteres}\"", recuadro);
            Assert.Matches("<form(?=[^>]*action=\"/Ayuda\")(?=[^>]*method=\"post\")[^>]*>", html);
        }
    }

    [Fact]
    public async Task ElLimite_EsPorCuenta_YNoFrenaALaDeAlLado()
    {
        var una = await EntrarAsync(factory, SystemProfile.Auxiliar);
        var html = await una.GetStringAsync("/Ayuda");
        Task<HttpResponseMessage> Preguntar() => una.PostAsync("/Ayuda", new FormUrlEncodedContent(
            new Dictionary<string, string> { ["pregunta"] = "contraseña", [Token] = SesionTests.ExtractValue(html, Token) }));

        for (var i = 0; i < 30; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await Preguntar()).StatusCode);
        }

        Assert.Equal(HttpStatusCode.TooManyRequests, (await Preguntar()).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await PreguntarAsync(await EntrarAsync(factory, SystemProfile.Auxiliar), "contraseña")).StatusCode);
    }

    [Fact]
    public async Task SinSesion_ConOtroPerfilOSinElegirlo_NoSeLlega()
    {
        // Con el token de otra página: lo que para la petición es el perfil, no el token.
        async Task NoLlegaAsync(HttpClient client, string otraPagina)
        {
            Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync("/Ayuda")).StatusCode);
            var token = SesionTests.ExtractValue(await client.GetStringAsync(otraPagina), Token);
            var respuesta = await client.PostAsync("/Ayuda", new FormUrlEncodedContent(new Dictionary<string, string> { ["pregunta"] = "contraseña", [Token] = token }));
            Assert.Equal(HttpStatusCode.NotFound, respuesta.StatusCode);
        }

        var anonimo = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.True(SesionTests.RedirectsToLogin(await anonimo.GetAsync("/Ayuda")));
        Assert.True(SesionTests.RedirectsToLogin(await anonimo.PostAsync("/Ayuda", new FormUrlEncodedContent(new Dictionary<string, string> { ["pregunta"] = "contraseña" }))));

        await NoLlegaAsync(await EntrarAsync(factory, SystemProfile.Auxiliar, elegirPerfil: false), "/Home/Privacy");
        foreach (var perfil in new[] { SystemProfile.Medicina, SystemProfile.Administracion, SystemProfile.DireccionClinica })
        {
            await NoLlegaAsync(await EntrarAsync(factory, perfil), "/Home/Privacy");
        }
    }

    [Fact]
    public async Task SinElToken_NoContesta()
    {
        var client = await EntrarAsync(factory, SystemProfile.Auxiliar);

        var respuesta = await client.PostAsync("/Ayuda", new FormUrlEncodedContent(new Dictionary<string, string> { ["pregunta"] = "¿Cómo cambio mi contraseña?" }));

        Assert.Equal(HttpStatusCode.BadRequest, respuesta.StatusCode);
    }

    [Fact]
    public async Task LaPregunta_NoSeAnotaEnNingunRegistro()
    {
        var registro = new Registro();
        using var app = factory.WithWebHostBuilder(builder => builder.ConfigureLogging(logging => logging.AddProvider(registro).AddFilter<Registro>(null, LogLevel.Trace)));

        var respuesta = await PreguntarAsync(await EntrarAsync(app, SystemProfile.Auxiliar), "¿Cómo cambio mi contraseña zurriburri?");

        Assert.Equal(HttpStatusCode.OK, respuesta.StatusCode);
        Assert.Contains(registro.Lineas, linea => linea.Contains("/Ayuda"));
        Assert.DoesNotContain(registro.Lineas, linea => linea.Contains("zurriburri", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Todo lo que se registra, en cualquier nivel, también las excepciones y los ámbitos.</summary>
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
