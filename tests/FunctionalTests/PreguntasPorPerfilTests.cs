using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using ResidApp.Web.Correo;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>La lista «Qué preguntaría cada perfil a ResidApp» está dos veces en docs/pendientes-cj: la de CJ y la de Orlando, que la contestan por separado para comparar. Las
/// preguntas tienen que ser las mismas, y la de Orlando no puede pasar por un documento de CJ (le llegaría un correo y le saldría como pendiente).</summary>
public class PreguntasPorPerfilTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private const string DeCj = "preguntas-por-perfil-cj";
    private const string DeOrlando = "preguntas-por-perfil-orlando";

    private static readonly string Carpeta = Path.Combine(AppContext.BaseDirectory, "pendientes-cj");

    private static string Leer(string documento) => File.ReadAllText(Path.Combine(Carpeta, documento + ".html"), Encoding.UTF8);

    /// <summary>De cada pregunta, su clave, el enunciado y la marca de dónde saldría la respuesta.</summary>
    private static List<string> Preguntas(string html) =>
        [.. Regex.Matches(html, "<article class=\"q[^\"]*\" data-q=\"([^\"]+)\">(.*?)</article>", RegexOptions.Singleline).Select(m =>
            m.Groups[1].Value
            + " | " + Regex.Match(m.Groups[2].Value, "class=\"q-title\"[^>]*>([^<]+)<").Groups[1].Value
            + " | " + Regex.Match(m.Groups[2].Value, "class=\"marca\">([^<]+)<").Groups[1].Value)];

    [Fact]
    public void LasDosPaginas_LlevanLasMismasPreguntas()
    {
        var deCj = Preguntas(Leer(DeCj));

        Assert.Equal(77, deCj.Count); // 70 numeradas y, en cada uno de los 7 perfiles, la de las que faltan
        Assert.Equal(deCj, Preguntas(Leer(DeOrlando)));
    }

    [Fact]
    public void LaDeOrlando_NoCuentaComoDocumentoDeCj_YNoTieneNotas()
    {
        var ilegibles = new HashSet<string>();

        var documentos = AvisoNotasCj.CurrentDocuments(Carpeta, ilegibles);

        Assert.Empty(ilegibles);
        Assert.Contains(DeCj, documentos);
        Assert.DoesNotContain(DeOrlando, documentos);
        Assert.DoesNotContain(AvisoNotasCj.CurrentFingerprints(Carpeta).Fingerprints.Keys, clave => clave.StartsWith(DeOrlando + "/", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(DeCj, false)]
    [InlineData(DeOrlando, true)]
    public void SoloLaDeOrlando_GuardaSinElCorreoDeQueCjHaRespondido(string documento, bool sinAviso) =>
        Assert.Equal(sinAviso, Leer(documento).Contains("\"X-Sin-Aviso\": \"1\"", StringComparison.Ordinal));

    [Theory]
    [InlineData(DeCj)]
    [InlineData(DeOrlando)]
    public async Task ElServidor_AceptaElNombreDeLosDosDocumentos(string documento)
    {
        Assert.True(RespuestasCjStore.IsValidName(documento));

        // Sin la clave, como el resto de documentos: no se leen.
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync($"/pendientes-cj/api/respuestas/{documento}")).StatusCode);
    }
}
