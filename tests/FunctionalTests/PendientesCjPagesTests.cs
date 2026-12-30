using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;

namespace ResidApp.FunctionalTests;

/// <summary>Los documentos de docs/pendientes-cj se publican con la aplicación en /pendientes-cj, detrás de una clave
/// (PendientesCj:Clave; es un freno para el desarrollo, no autenticación real), para que CJ los responda desde la web. Tres secciones:
/// Preguntas y Pruebas (lo ya implementado se quita del documento; no hay archivo).</summary>
public class PendientesCjPagesTests : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private readonly ResidentsFlowTests.WebAppFactory _factory;

    public PendientesCjPagesTests(ResidentsFlowTests.WebAppFactory factory) => _factory = factory;

    private const string Key = "CJ123";

    // Sin seguir redirecciones: se comprueba a dónde manda cada respuesta.
    private static readonly WebApplicationFactoryClientOptions NoRedirect = new() { AllowAutoRedirect = false };

    private HttpClient NewClient() => _factory.CreateClient(NoRedirect);

    private static string Token(string html) =>
        Regex.Match(html, "name=\"__RequestVerificationToken\"[^>]*value=\"([^\"]*)\"").Groups[1].Value;

    private static async Task<HttpResponseMessage> PostKeyAsync(HttpClient client, string key, string? returnUrl = null)
    {
        var form = await client.GetStringAsync("/AccesoCj");
        var fields = new Dictionary<string, string> { ["__RequestVerificationToken"] = Token(form), ["clave"] = key };
        if (returnUrl is not null) fields["returnUrl"] = returnUrl;
        return await client.PostAsync("/AccesoCj", new FormUrlEncodedContent(fields));
    }

    private async Task<HttpClient> LoggedInAsync()
    {
        var client = NewClient();
        Assert.Equal(HttpStatusCode.Redirect, (await PostKeyAsync(client, Key)).StatusCode);
        return client;
    }

    public static readonly TheoryData<string> Pages =
    [
        "index", "preguntas", "pruebas",

        "pruebas-1-auxiliar-enfermeria", "pruebas-2-medicina-indicaciones", "pruebas-3-basal-barthel", "pruebas-4-direccion",
        "pruebas-5-administracion", "pruebas-6-comunicados-portal", "pruebas-7-citas", "pruebas-8-aislamiento", "pruebas-9-citas-externas",
        "pruebas-1-auxiliar-enfermeria-flujo", "pruebas-2-medicina-indicaciones-flujo", "pruebas-3-basal-barthel-flujo",
        "pruebas-4-direccion-flujo", "pruebas-5-administracion-flujo", "pruebas-6-comunicados-portal-flujo", "pruebas-7-citas-flujo",
        "pruebas-8-aislamiento-flujo", "pruebas-9-citas-externas-flujo",
        "portal-familiar-dos-idiomas-cj",
        "guia-cumplimiento-datos-cj", "app-catalan-castellano-cj", "centro-de-dia-pendiente-cj", "medicacion-modulo-propuesta-cj", "vuelta-de-urgencias-cj", "avisos-direccion-clinica-cj", "dictado-caidas-y-bebidas-cj", "linea-temporal-semana-cj", "preguntar-hablando-cj", "residente-ingresado-auxiliar-cj", "sad-ayuda-a-domicilio-cj", "preguntas-por-perfil-cj", "preguntas-por-perfil-orlando", "orlando","orlando/dominio-y-correo", "orlando/aviso-correo-decisiones", "guia-pruebas-dictado-orlando", "orlando/repositorio-y-actions", "orlando/alta-juego-demo", "orlando/traslado-organizacion-github",
    ];

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task SinClave_LasPaginasRedirigenAlFormulario(string name)
    {
        var response = await NewClient().GetAsync($"/pendientes-cj/{name}.html");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/AccesoCj?returnUrl={Uri.EscapeDataString($"/pendientes-cj/{name}.html")}", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("/pendientes-cj/otro-documento.respuestas.json")]
    public async Task SinClave_LasRespuestasDan401(string path)
    {
        var response = await NewClient().GetAsync(path);

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task ElFormulario_PideLaClave_YNoMuestraNingunDocumento()
    {
        var html = await NewClient().GetStringAsync("/AccesoCj?returnUrl=%2Fpendientes-cj%2Fpreguntas.html");

        Assert.Contains("<label for=\"clave\"", html);
        Assert.Contains("type=\"password\"", html);
        Assert.Contains("value=\"/pendientes-cj/preguntas.html\"", html);
        Assert.DoesNotContain("Aclaraciones", html);
    }

    [Fact]
    public async Task ClaveIncorrecta_MuestraElError_SinCookie_YLaCarpetaSigueCerrada()
    {
        var client = NewClient();

        var response = await PostKeyAsync(client, "CJ124");
        var html = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("Clave incorrecta.", html);
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/pendientes-cj/index.html")).StatusCode);
    }

    [Fact]
    public async Task ClaveCorrecta_VuelveALaPaginaPedida_YAbreLaCarpeta()
    {
        var client = NewClient();

        var response = await PostKeyAsync(client, Key, "/pendientes-cj/preguntas.html");

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("/pendientes-cj/preguntas.html", response.Headers.Location!.OriginalString);
        Assert.Contains(response.Headers.GetValues("Set-Cookie"), c => c.StartsWith("residapp_cj_acceso=") && c.Contains("httponly", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/pendientes-cj/preguntas.html")).StatusCode);
    }

    [Theory]
    [InlineData("https://sitio-ajeno.example/pendientes-cj/index.html")]
    [InlineData("//sitio-ajeno.example/pendientes-cj/index.html")]
    [InlineData("/Home/Manual")]
    [InlineData(null)]
    public async Task ClaveCorrecta_SoloVuelveARutasLocalesDeLosDocumentos(string? returnUrl)
    {
        var response = await PostKeyAsync(NewClient(), Key, returnUrl);

        Assert.Equal("/pendientes-cj/index.html", response.Headers.Location!.OriginalString);
    }

    [Theory]
    [InlineData("residapp_cj_acceso=1")]
    [InlineData("residapp_cj_acceso=zz")]
    [InlineData("residapp_cj_acceso=")]
    [InlineData("residapp_cj_acceso=0000000000000000000000000000000000000000000000000000000000000000")]
    public async Task UnaCookieInventada_NoDaAcceso(string cookie)
    {
        var client = NewClient();
        client.DefaultRequestHeaders.Add("Cookie", cookie);

        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/pendientes-cj/index.html")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/pendientes-cj/pruebas-2-medicina-indicaciones.notas.json")).StatusCode);
    }

    [Fact]
    public async Task SinClaveConfigurada_NoEntraNadie_NiConLaClaveDeSiempre()
    {
        var factory = _factory.WithWebHostBuilder(builder => builder.UseSetting("PendientesCj:Clave", ""));
        var client = factory.CreateClient(NoRedirect);

        var response = await PostKeyAsync(client, Key);

        Assert.Contains("Clave incorrecta.", await response.Content.ReadAsStringAsync());
        Assert.False(response.Headers.Contains("Set-Cookie"));
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/pendientes-cj/index.html")).StatusCode);
    }

    [Theory]
    [MemberData(nameof(Pages))]
    public async Task ConClave_LasPaginasSeSirvenComoHtml(string name)
    {
        var response = await (await LoggedInAsync()).GetAsync($"/pendientes-cj/{name}.html");

        response.EnsureSuccessStatusCode();
        Assert.Equal("text/html", response.Content.Headers.ContentType?.MediaType);
    }

    [Fact]
    public async Task ElIndice_ExplicaLasSeccionesYEnlazaCadaUna()
    {
        var html = await (await LoggedInAsync()).GetStringAsync("/pendientes-cj/index.html");

        Assert.Contains("dos secciones para ti", html);
        Assert.DoesNotContain("archivo.html", html);
        Assert.Contains("href=\"preguntas.html\"", html);
        Assert.Contains("href=\"pruebas.html\"", html);
        Assert.Contains("href=\"orlando.html\"", html);
        Assert.Contains("<h2>Preguntas</h2>", html);
        Assert.Contains("<h2>Pruebas</h2>", html);
        Assert.Contains("<h2>Para Orlando</h2>", html);
    }

    [Fact]
    public async Task ParaOrlando_TieneSuTitulo_YTodosSusDocumentosSeAbrenConSuNavegacion()
    {
        var client = await LoggedInAsync();

        var html = await client.GetStringAsync("/pendientes-cj/orlando.html");
        var links = Regex.Matches(html, "<li>\\s*<a href=\"([^\"#]+\\.html)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Contains("<h1>Para Orlando</h1>", html);
        Assert.NotEmpty(links);
        foreach (var link in links)
        {
            var page = await client.GetAsync($"/pendientes-cj/{link}");
            Assert.True(page.IsSuccessStatusCode, $"orlando.html enlaza {link}: {(int)page.StatusCode}");
            Assert.Contains("href=\"../orlando.html\"", await page.Content.ReadAsStringAsync());
        }
    }


    // Cada formulario de Para Orlando pide «<documento>.respuestas.json» junto a sí mismo: tiene que publicarse en orlando/, no en la raíz.
    [Theory]
    [InlineData("dominio-y-correo")]
    [InlineData("aviso-correo-decisiones")]
    public async Task ParaOrlando_LasRespuestasSeSirvenJuntoASuFormulario(string name)
    {
        var response = await (await LoggedInAsync()).GetAsync($"/pendientes-cj/orlando/{name}.respuestas.json");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        Assert.Contains($"\"documento\": \"{name}\"", await response.Content.ReadAsStringAsync());
    }

    [Theory]
    [InlineData("preguntas")]
    [InlineData("pruebas")]
    public async Task CadaSeccion_TieneSuTitulo_YTodosSusEnlacesExisten(string section)
    {
        var client = await LoggedInAsync();

        var html = await client.GetStringAsync($"/pendientes-cj/{section}.html");
        var links = Regex.Matches(html, "<li>\\s*<a href=\"([^\"#]+\\.html)\"").Select(m => m.Groups[1].Value).ToList();

        Assert.Contains($"<h1>{char.ToUpper(section[0])}{section[1..]}</h1>", html);
        if (section != "preguntas")
        {
            // Preguntas puede estar vacía cuando CJ lo ha contestado todo y ya está hecho (se quita del documento).
            Assert.NotEmpty(links);
        }
        foreach (var link in links)
        {
            var response = await client.GetAsync($"/pendientes-cj/{link}");
            Assert.True(response.IsSuccessStatusCode, $"{section}.html enlaza {link}: {(int)response.StatusCode}");
        }
    }

    [Theory]
    [InlineData("pruebas-1-auxiliar-enfermeria")]
    [InlineData("pruebas-2-medicina-indicaciones")]
    [InlineData("pruebas-3-basal-barthel")]
    [InlineData("pruebas-4-direccion")]
    [InlineData("pruebas-5-administracion")]
    [InlineData("pruebas-6-comunicados-portal")]
    [InlineData("pruebas-7-citas")]
    [InlineData("pruebas-8-aislamiento")]
    [InlineData("pruebas-9-citas-externas")]
    public async Task LasGuiasDePruebas_LlevanArribaLosEnlacesAPruebasYALaAplicacion(string document)
    {
        var page = await (await LoggedInAsync()).GetStringAsync($"/pendientes-cj/{document}.html");

        var nav = Regex.Match(page, "<nav class=\"back\"[^>]*>(.*?)</nav>", RegexOptions.Singleline);
        Assert.True(nav.Success, "Falta el bloque de enlaces.");
        Assert.Contains("<a href=\"pruebas.html\">← Pruebas</a>", nav.Groups[1].Value);
        Assert.Contains("<a href=\"/\">Volver a ResidApp</a>", nav.Groups[1].Value);
        Assert.True(nav.Index < page.IndexOf("<h1>", StringComparison.Ordinal), "Los enlaces van arriba, antes del título.");
        Assert.Contains($"data-doc=\"{document}\"", page);
    }

    [Theory]
    [InlineData("/pendientes-cj/guia-de-pruebas-cj.html")]
    [InlineData("/pendientes-cj/rangos-referencia-constantes.html")]
    [InlineData("/pendientes-cj/decisiones-direccion-basal-derivacion.html")]
    [InlineData("/pendientes-cj/aclaraciones-respuestas-cj.html")]
    [InlineData("/pendientes-cj/traslado-y-baja-residente.respuestas.json")]
    [InlineData("/pendientes-cj/rangos-referencia-constantes.respuestas.json")]
    [InlineData("/pendientes-cj/confirmaciones-segunda-tanda-cj.html")]
    [InlineData("/pendientes-cj/foto-residente-confirmaciones-cj.html")]
    [InlineData("/pendientes-cj/dictado-por-voz-confirmaciones-cj.html")]
    [InlineData("/pendientes-cj/importacion-exportacion-confirmaciones-cj.html")]
    [InlineData("/pendientes-cj/organigrama-y-cargos-cj.html")]
    [InlineData("/pendientes-cj/portal-familiar-cuarta-tanda-cj.html")]
    [InlineData("/pendientes-cj/direccion-y-traslados-confirmaciones-cj.html")]
    [InlineData("/pendientes-cj/direccion-y-traslados-confirmaciones-cj.respuestas.json")]
    [InlineData("/pendientes-cj/bajas-firma-basal-y-colores-cj.html")]
    [InlineData("/pendientes-cj/citas-externas-modulo-cj.html")]
    [InlineData("/pendientes-cj/confirmaciones-tercera-tanda-cj.html")]
    [InlineData("/pendientes-cj/estancia-temporal-residencia-cj.html")]
    [InlineData("/pendientes-cj/medicina-alergias-y-plazos-cj.html")]
    [InlineData("/pendientes-cj/modulos-base-y-opcionales-cj.html")]
    [InlineData("/pendientes-cj/orlando/guia-pruebas-dictado.html")]
    public async Task LasRutasAntiguasDeLosArchivados_YaNoExisten(string path)
    {
        var response = await (await LoggedInAsync()).GetAsync(path);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Salir_CierraLaCarpetaDeNuevo()
    {
        var client = await LoggedInAsync();
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/pendientes-cj/index.html")).StatusCode);

        var exit = await client.GetAsync("/AccesoCj/Salir");

        Assert.Equal(HttpStatusCode.Redirect, exit.StatusCode);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/pendientes-cj/index.html")).StatusCode);
    }

    [Fact]
    public async Task Footer_LinksToTheIndex()
    {
        var html = await _factory.CreateClient().GetStringAsync("/Acceso/Entrar");

        Assert.Contains("href=\"/pendientes-cj/index.html\"", html);
    }
}
