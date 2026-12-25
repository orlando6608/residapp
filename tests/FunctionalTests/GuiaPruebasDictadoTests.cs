using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using ResidApp.Web.Correo;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>La guía con la que Orlando prueba el dictado guarda en el servidor lo que apunta, como los documentos de CJ, pero no es de CJ: no puede llegarle un correo ni salirle como
/// pendiente, ni mandar a Orlando el de «CJ ha respondido».</summary>
public class GuiaPruebasDictadoTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private const string Documento = "guia-pruebas-dictado-orlando";

    private static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "pendientes-cj");

    private static string Leer() => File.ReadAllText(Path.Combine(Carpeta, Documento + ".html"), Encoding.UTF8);

    [Fact]
    public async Task GuardaEnElServidor_DetrasDeLaClave_YSinElCorreoDeQueCjHaRespondido()
    {
        var html = Leer();
        Assert.True(RespuestasCjStore.IsValidName(Documento));
        Assert.Contains($"document.body.dataset.doc = \"{Documento}\";", html);
        Assert.Contains("\"X-Sin-Aviso\": \"1\"", html);

        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/pendientes-cj/api/respuestas/{Documento}")).StatusCode);
    }

    [Fact]
    public void NoCuentaComoDocumentoDeCj_YNoTieneNotas()
    {
        var ilegibles = new HashSet<string>();

        Assert.DoesNotContain(Documento, AvisoNotasCj.CurrentDocuments(Carpeta, ilegibles));
        Assert.Empty(ilegibles);
        Assert.DoesNotContain(AvisoNotasCj.CurrentFingerprints(Carpeta).Fingerprints.Keys, clave => clave.StartsWith(Documento + "/", StringComparison.Ordinal));
    }

    [Fact]
    public void CadaPrueba_TieneSuClaveUnica_YDondeApuntar()
    {
        var pruebas = Regex.Matches(Leer(), "<article class=\"q\" data-q=\"([^\"]+)\"[^>]*>(.*?)</article>", RegexOptions.Singleline);

        Assert.Equal(19, pruebas.Count); // 5 frases, 8 cosas que salen mal y 6 sueltas
        Assert.Equal(pruebas.Count, pruebas.Select(p => p.Groups[1].Value).Distinct().Count());
        Assert.All(pruebas, p => Assert.Contains("data-field=", p.Groups[2].Value));
    }
}
