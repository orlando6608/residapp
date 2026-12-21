using System.Text.RegularExpressions;

namespace ResidApp.UnitTests;

/// <summary>
/// Dos botones seguidos van siempre en un contenedor que los separa (<c>gap-2</c>). Sin él, en el móvil el segundo baja de línea y queda pegado al primero (Orlando, 2026-12-21: los de
/// «Identidad» en la ficha del residente; había otras 18 pantallas). Lee el texto de las vistas, no la pantalla pintada: no ve los botones que trae una vista parcial
/// o el JavaScript, ni los que tienen otro elemento en medio.
/// </summary>
public class BotonesSeparadosTests
{
    // Los comentarios y las expresiones de Razor llevan comillas y «>» que estorban al buscar las etiquetas.
    private static readonly Regex Razor = new(@"@\*.*?\*@|@\((?>[^()]+|\((?<open>)|\)(?<-open>))*(?(open)(?!))\)", RegexOptions.Singleline | RegexOptions.Compiled);
    // «List<string>» no es una etiqueta: la de apertura no va pegada a una letra.
    private static readonly Regex Tag = new(@"(?:(?<close></)|(?<!\w)<)(?<name>[a-z][\w-]*)(?<attributes>(?:""[^""]*""|'[^']*'|[^<>""'])*)>", RegexOptions.Compiled);
    private static readonly Regex Button = new(@"\bclass=""(?:[^""]*\s)?btn[\s""]", RegexOptions.Compiled);
    private static readonly Regex Separated = new(@"\bgap-\d|\bbtn-group\b|\btext-nowrap\b", RegexOptions.Compiled);
    private static readonly string[] WithoutContent = ["input", "img", "br", "hr", "partial"];

    private sealed class Element(string name, string attributes)
    {
        public string Name { get; } = name;
        public string Attributes { get; } = attributes;

        /// <summary>Dónde terminó el último hijo, si era un botón.</summary>
        public int? ButtonEnd { get; set; }
    }

    /// <summary>Las líneas de los botones que van justo detrás de otro sin nada que los separe. Con un «else» en medio sale uno u otro, nunca los dos.</summary>
    private static IEnumerable<int> Stuck(string view)
    {
        var text = Razor.Replace(view, match => new string('\n', match.Value.Count(c => c == '\n')));
        var open = new Stack<Element>([new Element(string.Empty, string.Empty)]);
        foreach (var tag in Tag.Matches(text).Cast<Match>())
        {
            var name = tag.Groups["name"].Value;
            var attributes = tag.Groups["attributes"].Value;
            if (tag.Groups["close"].Length > 0)
            {
                if (open.Any(element => element.Name == name))
                {
                    Element closed;
                    do
                    {
                        closed = open.Pop();
                    }
                    while (closed.Name != name);
                    open.Peek().ButtonEnd = Button.IsMatch(closed.Attributes) ? tag.Index : null;
                }

                continue;
            }

            if (attributes.Contains("type=\"hidden\""))
            {
                continue;
            }

            var parent = open.Peek();
            if (Button.IsMatch(attributes) && parent.ButtonEnd is { } end && !Separated.IsMatch(parent.Attributes) && !Regex.IsMatch(text[end..tag.Index], @"\belse\b"))
            {
                yield return text.AsSpan(0, tag.Index).Count('\n') + 1;
            }

            parent.ButtonEnd = null;
            if (!attributes.EndsWith('/') && !WithoutContent.Contains(name))
            {
                open.Push(new Element(name, attributes));
            }
        }
    }

    [Fact]
    public void Dos_botones_seguidos_van_en_un_contenedor_que_los_separa()
    {
        var views = Path.Combine(CenterTimeTests.Raiz(), "src", "ResidApp.Web", "Views");
        var stuck = Directory.EnumerateFiles(views, "*.cshtml", SearchOption.AllDirectories)
            .SelectMany(file => Stuck(File.ReadAllText(file)).Select(line => $"{Path.GetRelativePath(views, file)}:{line}")).ToList();
        Assert.True(
            stuck.Count == 0,
            "Botones que en el móvil quedan pegados al anterior. Mételos en un contenedor que los separe, como «<div class=\"d-grid d-md-flex gap-2\">»:" +
            Environment.NewLine + string.Join(Environment.NewLine, stuck));
    }

    [Theory]
    [InlineData("<form>\n<button class=\"btn btn-primary\">Guardar</button>\n<a class=\"btn\" href=\"@(a > b ? \"x\" : \"y\")\">Volver</a>\n</form>", 3)]
    [InlineData("<p>@if (uno)\n{\n<a class=\"btn\">Uno</a>\n}\n@if (dos)\n{\n<a class=\"btn\">Dos</a>\n}</p>", 7)]
    [InlineData("<div class=\"d-flex gap-2\"><a class=\"btn\">Uno</a><a class=\"btn\">Dos</a></div>", null)]
    [InlineData("@if (uno)\n{\n<a class=\"btn\">Uno</a>\n}\nelse\n{\n<a class=\"btn\">Otro</a>\n}", null)]
    [InlineData("<a class=\"btn\">Uno</a><p>Entre los dos.</p><a class=\"btn\">Dos</a>", null)]
    public void Encuentra_el_boton_pegado_y_no_se_queja_de_los_que_estan_bien(string view, int? line) =>
        Assert.Equal(line is { } expected ? [expected] : [], Stuck(view));
}
