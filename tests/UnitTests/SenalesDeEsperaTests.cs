using System.Text.RegularExpressions;

namespace ResidApp.UnitTests;

/// <summary>
/// Lo que puede tardar unos segundos dice en pantalla qué está haciendo (Orlando, 2026-12-25; guía de diseño, «Señales de lo que está pasando»). Lee los guiones y las vistas, no la
/// pantalla: comprueba que quien espera al servidor, al micrófono o al dispositivo pide la señal, no que se vea ni que diga lo que debe (eso, los recorridos en Chrome).
/// «Pregunta a ResidApp» lleva su JavaScript en la vista y tiene sus propias pruebas.
/// </summary>
public class SenalesDeEsperaTests
{
    private static readonly string Web = Path.Combine(CenterTimeTests.Raiz(), "src", "ResidApp.Web");
    private static readonly Regex Waits = new(@"\bfetch\(|\bgetUserMedia\(|\bnavigator\.credentials\.", RegexOptions.Compiled);
    // Las descargas que prepara el servidor con datos. La plantilla vacía de importación no lleva ninguno y sale al momento.
    private static readonly Regex Downloads = new(@"<a\b[^>]*\basp-action=""InformeDerivacion""[^>]*>|<form\b[^>]*\basp-action=""Exportar""[^>]*>", RegexOptions.Compiled);

    [Fact]
    public void Los_guiones_que_esperan_algo_lo_dicen_en_el_boton()
    {
        var waiting = Directory.EnumerateFiles(Path.Combine(Web, "wwwroot", "js"), "*.js").Where(file => Waits.IsMatch(File.ReadAllText(file))).ToList();

        Assert.Equal(["ayuda-hablada.js", "ayuda.js", "dictado.js", "intercambio.js", "passkeys.js", "site.js"], waiting.Select(Path.GetFileName).Order());
        Assert.All(waiting, file => Assert.Contains("indicarEspera(", File.ReadAllText(file)));
    }

    [Fact]
    public void Las_descargas_que_prepara_el_servidor_avisan_mientras_tanto()
    {
        var downloads = Directory.EnumerateFiles(Path.Combine(Web, "Views"), "*.cshtml", SearchOption.AllDirectories)
            .SelectMany(file => Downloads.Matches(File.ReadAllText(file)).Select(match => $"{Path.GetFileName(file)}: {match.Value}")).ToList();

        Assert.Equal(5, downloads.Count);
        Assert.All(downloads, tag => Assert.Contains("data-descarga", tag));
    }
}
