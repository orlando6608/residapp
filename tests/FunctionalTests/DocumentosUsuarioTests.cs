using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Web.Pregunta;
using Xunit;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Lo que la IA de «Pregunta a ResidApp» puede leer del Manual, de «Flujo de trabajo» y de «Acceso y sesión» (ADR 0023; lectura del DPO, 17.10). Se leen las páginas de verdad: que
/// cada apartado está revisado y clasificado, que no se pierde texto al leerlos y que lo que puede salir hacia Mistral no nombra a nadie ni lleva restos de la página.
/// </summary>
public sealed class DocumentosUsuarioTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private const string CorreoDelSistema = "no-responder@avisos.residapp.es";

    private DocumentosUsuario Documentos => factory.Services.GetRequiredService<DocumentosUsuario>();

    [Fact]
    public void LosDocumentosDeUsuario_EstanTodos()
    {
        // El registro de la documentación que hay que mantener al día, sin la Guía (tiene su propio lector) ni las guías de pruebas de CJ (no son de uso).
        using var registro = JsonDocument.Parse(File.ReadAllText(Path.Combine(Raiz(), ".claude", "documentacion-usuario.json")));
        var rutas = registro.RootElement.GetProperty("documentos").EnumerateArray().Select(d => d.GetProperty("ruta").GetString()!)
            .Where(r => !r.Contains("/Guia/", StringComparison.Ordinal) && !r.StartsWith("docs/pendientes-cj/", StringComparison.Ordinal))
            .Select(r => r.Replace("src/ResidApp.Web/wwwroot/", "/").Replace("src/ResidApp.Web/Views/", "/").Replace(".cshtml", ""));

        Assert.Equal(rutas.Order(), DocumentosUsuario.Todos.Select(d => d.Ruta).Order());
    }

    [Fact]
    public async Task CadaApartadoDeCadaDocumento_EstaClasificado()
    {
        foreach (var documento in DocumentosUsuario.Todos)
        {
            var html = await Documentos.HtmlAsync(documento);
            var secciones = DocumentosUsuario.Secciones(html);

            // Uno sin «id», o dentro de otro, no se leería y nadie lo sabría.
            Assert.Equal(Regex.Count(html, "<section\\b"), secciones.Count);
            var clasificados = documento.SeEnvian.Concat(documento.NoSeEnvian).ToList();
            var sinClasificar = secciones.Keys.Except(clasificados).ToList();
            var desaparecidos = clasificados.Except(secciones.Keys).ToList();
            Assert.True(sinClasificar.Count == 0,
                $"{documento.Titulo}: apartados nuevos sin clasificar ({string.Join(", ", sinClasificar)}). Léelos y ponlos en SeEnvian o NoSeEnvian de DocumentosUsuario.");
            Assert.True(desaparecidos.Count == 0, $"{documento.Titulo}: ya no están ({string.Join(", ", desaparecidos)}). Quítalos de DocumentosUsuario.");
            Assert.Equal(clasificados.Count, clasificados.Distinct().Count());
        }
    }

    [Fact]
    public async Task CadaApartado_TieneTituloTemasYTexto_YCabeEnElLimite()
    {
        var apartados = await Documentos.ApartadosAsync();

        Assert.Equal(DocumentosUsuario.Todos.Sum(d => d.SeEnvian.Count), apartados.Count);
        Assert.All(apartados, a =>
        {
            Assert.NotEmpty(a.Titulo);
            Assert.True(a.Temas.Length > 20, $"{a.Codigo} casi no dice de qué habla («{a.Temas}»): no se elegiría nunca.");
            Assert.Contains(a.Trozos, t => !t.EsTitulo);
            Assert.True(a.Largo <= RespondedorIa.MaximoCaracteres, $"{a.Codigo} tiene {a.Largo} caracteres y nunca se leería: pártelo en dos o sube el límite.");
        });
    }

    [Fact]
    public async Task LosApartadosQueNombranLasInstrucciones_Existen()
    {
        var instrucciones = File.ReadAllText(Path.Combine(Raiz(), "src", "ResidApp.IA", "Prompts", "pregunta-elegir.md"));
        var nombrados = Regex.Matches(instrucciones, $@"\b(?:{string.Join('|', DocumentosUsuario.Todos.Select(d => d.Clave))})/[a-z-]+").Select(m => m.Value).ToList();

        Assert.NotEmpty(nombrados);
        Assert.Subset((await Documentos.ApartadosAsync()).Select(a => a.Codigo).ToHashSet(), nombrados.ToHashSet());
    }

    [Fact]
    public async Task AlLeerlos_NoSePierdeNingunaPalabra_NiNingunaCifra()
    {
        var apartados = await Documentos.ApartadosAsync();
        foreach (var documento in DocumentosUsuario.Todos)
        {
            var html = await Documentos.HtmlAsync(documento);
            // De un diagrama se lee su descripción: uno sin ella se llevaría el texto que hay hasta la del siguiente.
            Assert.Equal(Regex.Count(html, "<svg\\b"), Regex.Count(html, "<desc\\b"));
            var secciones = DocumentosUsuario.Secciones(html);
            foreach (var apartado in apartados.Where(a => a.Documento == documento))
            {
                // Lo que se ve en la página: sin comentarios ni guiones, sin los números de orden de las líneas de tiempo y, de cada diagrama, su descripción.
                var visible = Regex.Replace(secciones[apartado.Id], @"<!--.*?-->|<span class=""num"">\d+</span>|<(script|style)\b.*?</\1>|<svg\b.*?<desc\b[^>]*>(?<desc>.*?)</desc>.*?</svg>", " ${desc} ", RegexOptions.Singleline);
                visible = Regex.Replace(Regex.Replace(visible, @"</?(?:a|strong|b|em|i|code|kbd)\b[^>]*>", ""), "<[^>]+>", " ");
                var leidas = Palabras($"{apartado.Titulo} {apartado.Detalle} {string.Join(' ', apartado.Trozos.Select(t => t.Texto))}");

                Assert.Empty(Palabras(WebUtility.HtmlDecode(visible)).Where(p => leidas.GetValueOrDefault(p.Key) < p.Value).Select(p => $"{apartado.Codigo}: {p.Key}"));
            }
        }

        // Cada una, con las veces que sale: así tampoco se pierde una frase que repite palabras de otra.
        static Dictionary<string, int> Palabras(string texto) => Regex.Matches(texto, @"\p{L}+|\p{N}+").GroupBy(m => m.Value).ToDictionary(g => g.Key, g => g.Count());
    }

    [Fact]
    public async Task LoQuePuedeSalir_NoNombraANadie_NiLlevaRestosDeLaPagina()
    {
        var problemas = new List<string>();
        foreach (var apartado in await Documentos.ApartadosAsync())
        {
            foreach (var texto in apartado.Trozos.Select(t => t.Texto).Append(apartado.Titulo).Append(apartado.Detalle).Append(apartado.Temas))
            {
                // La misma comprobación que se hace a lo que alguien pregunta: DNI, NIE, teléfonos, correos y números largos.
                var mal = DatosQueIdentifican.Contiene(texto.Replace(CorreoDelSistema, "", StringComparison.Ordinal)) ? "un dato que identifica"
                    : Regex.IsMatch(texto, @"\bCJ\b|(?i:orlando)") ? "un nombre"
                    : Regex.IsMatch(texto, @"</?[a-z!]|&#?\w+;|@\*|\*@|\p{Cc}|\s{2}") ? "restos de la página"
                    : Regex.Count(texto, @"\*\*") % 2 != 0 || texto.Count(c => c == '«') != texto.Count(c => c == '»') ? "una marca sin su pareja" : null;
                if (mal is not null)
                {
                    problemas.Add($"{apartado.Codigo}: {mal} en «{texto}»");
                }
            }
        }

        Assert.True(problemas.Count == 0, string.Join(Environment.NewLine, problemas));
    }

    [Fact]
    public void LeeTitulosDiagramasTablasYFrases_SinLoQueNoSeVe()
    {
        var apartado = DocumentosUsuario.Leer(DocumentosUsuario.Todos[0], "uno", """
            <h2>1. Título <em>del</em>
              apartado <span class="badge">Perfil: Auxiliar</span></h2>
            <!-- Nota interna. -->
            <script>var interno = 1;</script>
            <svg role="img"><title>No</title><desc>Una caja lleva a otra.</desc><text>No</text></svg>
            <h3>Un <strong>subtítulo</strong></h3>
            <p><strong>Entradilla.</strong> Primera frase, con «una cita. Con punto» y (un paréntesis. Con punto). Pulsa <strong>Guardar. Y seguir</strong> &amp; espera.</p>
            <table>
              <thead><tr><th>Hito</th><th>Normal</th></tr></thead>
              <tbody><tr><th scope="row">Valoración</th><td>8 h. La fila va entera.</td></tr></tbody>
            </table>
            <ul><li>Un punto<br>con dos líneas</li><li>2</li></ul>
            """);

        Assert.Equal("manual/uno", apartado.Codigo);
        Assert.Equal("/Home/Manual#uno", apartado.Enlace);
        Assert.Equal("1. Título del apartado", apartado.Titulo);
        Assert.Equal("Perfil: Auxiliar", apartado.Detalle);
        // Con tan pocos títulos y negritas, también el principio de sus líneas.
        Assert.Equal("Un subtítulo; Entradilla; Hito: Valoración; Diagrama: Una caja lleva a otra.; Entradilla. Primera frase, con una cita. Con punto y (un; "
            + "Pulsa Guardar. Y seguir & espera.; Hito: Valoración; Normal: 8 h. La fila va entera.; Un punto con dos líneas", apartado.Temas);
        Assert.Equal(
        [
            new("Diagrama: Una caja lleva a otra.", false),
            new("Un subtítulo", true),
            new("**Entradilla.** Primera frase, con «una cita. Con punto» y (un paréntesis. Con punto).", false),
            new("Pulsa **Guardar. Y seguir** & espera.", false),
            new("Hito: Valoración; Normal: 8 h. La fila va entera.", false),
            new("Un punto con dos líneas", false),
        ], apartado.Trozos);
    }

    private static string Raiz()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "ResidApp.Web", "Guia")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }
}
