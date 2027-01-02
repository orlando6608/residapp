using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.Razor;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Los documentos de uso que la IA de «Pregunta a ResidApp» lee además de la Guía por perfil (ADR 0023; decisión de Orlando, 2026-12-24): el Manual, «Flujo de trabajo» y «Acceso y
/// sesión». Se leen de las páginas que ya se publican, sin una copia aparte, y se parten en apartados (cada <c>section</c> con su <c>id</c>) y en líneas, una por frase.
/// Solo salen los apartados de <see cref="Documento.SeEnvian"/>: uno nuevo no se manda a Mistral hasta que alguien lo revisa y lo añade aquí (lectura del DPO, 17.10; lo vigila
/// <c>DocumentosUsuarioTests</c>). Son textos sobre la aplicación: aquí no se lee nada de ningún centro, de CJ ni de quien pregunta.
/// </summary>
public sealed partial class DocumentosUsuario(IWebHostEnvironment entorno, IServiceScopeFactory ambitos, ILogger<DocumentosUsuario> logger)
{
    /// <summary>Un documento: su clave en los códigos de sus apartados, su título, su dirección y sus apartados, los que se pueden mandar y los que no.</summary>
    public sealed record Documento(string Clave, string Titulo, string Ruta, IReadOnlyList<string> SeEnvian, IReadOnlyList<string> NoSeEnvian);

    /// <summary>Una línea de un apartado. Un título no se numera ni se cita.</summary>
    public sealed record Trozo(string Texto, bool EsTitulo);

    /// <summary>Un apartado: su título, lo que hay que saber antes de leerlo (el perfil, o que es un ejemplo), de qué habla y sus líneas.</summary>
    public sealed record Apartado(Documento Documento, string Id, string Titulo, string Detalle, string Temas, IReadOnlyList<Trozo> Trozos)
    {
        public string Codigo => $"{Documento.Clave}/{Id}";

        public string Enlace => $"{Documento.Ruta}#{Id}";

        public int Largo => Trozos.Sum(t => t.Texto.Length);
    }

    private const string VistaDelManual = "~/Views/Home/Manual.cshtml";

    public static readonly IReadOnlyList<Documento> Todos =
    [
        new("manual", "Manual de usuario", "/Home/Manual",
            SeEnvian:
            [
                "entrar-ambito", "apariencia", "alta-residente", "residentes-administracion", "panel-administracion", "familiares-administracion", "citas-administracion", "citas-externas",
                "asistencia", "regreso-a-casa", "usuarios-administracion", "estructura-administracion", "intercambio-administracion", "auditoria-administracion",
                "turnos-equipos-administracion", "organigrama-cargos", "datos-centro-administracion", "plataforma-centros", "plataforma-panel", "plataforma-modulos", "plataforma-documentos",
                "firmar-basal", "consulta-direccion", "supervision-direccion", "indicadores-direccion", "calidad-direccion", "mis-residentes-auxiliar", "residentes-enfermeria",
                "ficha-antecedentes", "registrar-evento-enfermeria", "bandejas-enfermeria", "seguimientos-enfermeria", "escalado-medicina", "evento-propio-medicina", "valoracion-medica",
                "seguimientos-medicina", "protocolo-urgente", "derivacion-urgencias", "vuelta-urgencias", "historial", "correccion", "rangos-referencia", "portal-familiar", "proximamente",
            ],
            // Las cuentas de prueba no son de la aplicación, y el glosario que se manda siempre es el de la Guía, que es más completo. El de la ayuda
            // por escrito dice que no usa IA: aquí confundiría, porque se llama igual que esta herramienta. Cómo se usa lo cuentan las fichas AUX-12 y ENF-33.
            // «Mis turnos» queda fuera hasta que Orlando decida si entra en la ayuda (2026-12-30); cómo se usa lo cuentan las fichas AUX-13, ENF-34 y MED-21.
            NoSeEnvian: ["cuentas-prueba", "glosario", "ayuda-de-uso", "mis-turnos"]),
        new("flujo", "Flujo de trabajo", "/flujo-de-trabajo.html",
            SeEnvian: ["perfiles", "vistazo", "ejemplo", "centro", "llegada", "dia", "episodio", "urgencia", "familia", "direccion", "estancia", "asistencia", "registro"],
            // La leyenda de los colores de los diagramas, que la IA no ve.
            NoSeEnvian: ["leer"]),
        new("acceso", "Acceso y sesión", "/acceso-y-sesion.html",
            SeEnvian: ["esencial", "pedir", "soporte", "pantalla", "entrar", "passkeys", "duracion", "protege", "otro-centro"],
            // Las cuentas de prueba; el historial de cómo se construyó el acceso (lo pendiente está en «Próximamente» del Manual), y lo que es para quien mantiene el código.
            NoSeEnvian: ["cuentas", "falta", "mantener"]),
    ];

    /// <summary>Lo que hay que saber de un apartado antes de leerlo, para que no se cuente como hecho o como regla lo que no lo es.</summary>
    private static readonly Dictionary<string, string> Avisos = new()
    {
        ["manual/proximamente"] = "SIN CONSTRUIR: lo de este apartado no existe todavía en la aplicación",
        ["flujo/ejemplo"] = "EJEMPLO INVENTADO: sus personas, sus horas y sus cifras no son reglas de la aplicación",
    };

    // Marcas propias dentro del texto mientras se convierte: una línea que es un título y una que es una fila de una tabla (no se parte en frases).
    private const char MarcaTitulo = '\u0001';
    private const char MarcaFila = '\u0002';

    private IReadOnlyList<Apartado>? _leidos;

    /// <summary>
    /// Todos los apartados que se pueden mandar. Se leen una vez, porque las páginas van con la aplicación. Si alguno no se puede leer, <see cref="InvalidOperationException"/>: la
    /// página dice que no ha podido redactar la respuesta, en vez de contestar «no lo encuentro» sin haberlo leído todo. La vez siguiente se vuelve a intentar.
    /// </summary>
    public async Task<IReadOnlyList<Apartado>> ApartadosAsync()
    {
        if (_leidos is { } leidos)
        {
            return leidos;
        }

        try
        {
            var apartados = new List<Apartado>();
            foreach (var documento in Todos)
            {
                var secciones = Secciones(await HtmlAsync(documento));
                apartados.AddRange(documento.SeEnvian.Select(id => Leer(documento, id, secciones[id])));
            }

            return _leidos = apartados;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogError(ex, "No se han podido leer los documentos de uso para «Pregunta a ResidApp»");
            throw new InvalidOperationException("No se han podido leer los documentos de uso.", ex);
        }
    }

    /// <summary>La página tal como se publica: el Manual es una vista (sin el marco de la aplicación) y los otros dos, ficheros.</summary>
    public async Task<string> HtmlAsync(Documento documento)
    {
        if (documento.Ruta.EndsWith(".html", StringComparison.Ordinal))
        {
            using var lector = new StreamReader(entorno.WebRootFileProvider.GetFileInfo(documento.Ruta).CreateReadStream());
            return await lector.ReadToEndAsync();
        }

        await using var ambito = ambitos.CreateAsyncScope();
        var servicios = ambito.ServiceProvider;
        var peticion = new DefaultHttpContext { RequestServices = servicios };
        // Sin un destino en la petición, MVC no sabe componer los enlaces de la vista (asp-controller), y falla. No se usan: de los enlaces solo se lee el texto.
        peticion.SetEndpoint(new Endpoint(null, EndpointMetadataCollection.Empty, null));
        var contexto = new ActionContext(peticion, new RouteData(), new ActionDescriptor());
        var vista = servicios.GetRequiredService<IRazorViewEngine>().GetView(null, VistaDelManual, isMainPage: false).View
            ?? throw new InvalidOperationException("No se encuentra la vista del Manual.");
        await using var texto = new StringWriter();
        await vista.RenderAsync(new ViewContext(contexto, vista, new ViewDataDictionary(new EmptyModelMetadataProvider(), new ModelStateDictionary()),
            servicios.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(peticion), texto, new HtmlHelperOptions()));
        return texto.ToString();
    }

    /// <summary>El HTML de cada apartado, por su <c>id</c>.</summary>
    public static Dictionary<string, string> Secciones(string html) => Seccion().Matches(html).ToDictionary(m => m.Groups[1].Value, m => m.Groups[2].Value);

    /// <summary>Un apartado, a partir de su HTML.</summary>
    public static Apartado Leer(Documento documento, string id, string html)
    {
        html = NoSeLee().Replace(Espacios().Replace(html, " "), "");
        var cabecera = Cabecera().Match(html);
        html = Diagrama().Replace(html[(cabecera.Index + cabecera.Length)..], "<p>Diagrama: $1</p>");
        html = Subtitulo().Replace(html, $"\n{MarcaTitulo}$1\n");
        html = Tabla().Replace(html, tabla => Filas(tabla.Value));
        html = Bloque().Replace(html, "\n");

        var trozos = new List<Trozo>();
        var temas = new List<string>();
        foreach (var linea in html.Split('\n').Select(Texto).Where(l => l.Any(char.IsLetter)))
        {
            if (linea[0] == MarcaTitulo)
            {
                var subtitulo = linea[1..].Replace("**", "").Trim();
                trozos.Add(new Trozo(subtitulo, true));
                temas.Add(subtitulo);
                continue;
            }

            if (linea[0] == MarcaFila)
            {
                var fila = linea[1..].Trim();
                trozos.Add(new Trozo(fila, false));
                temas.Add(fila.Split(';')[0].Replace("**", ""));
                continue;
            }

            trozos.AddRange(Frases(linea).Select(f => new Trozo(f, false)));
            temas.Add(Negrita().Match(linea).Groups[1].Value.Trim(' ', '.', ':'));
        }

        // Un apartado casi sin títulos ni negritas no diría de qué habla (y no se elegiría nunca): se añade el principio de sus primeras líneas.
        temas = [.. temas.Where(t => t.Length is > 3 and <= 60).Distinct(StringComparer.OrdinalIgnoreCase)];
        if (temas.Count < 4)
        {
            temas.AddRange(trozos.Where(t => !t.EsTitulo).Take(8).Select(t => Principio().Match(SinMarcas().Replace(t.Texto, "")).Value));
        }

        var detalle = Avisos.GetValueOrDefault($"{documento.Clave}/{id}") ?? Texto(cabecera.Groups[2].Value);
        return new Apartado(documento, id, Texto(cabecera.Groups[1].Value), detalle, string.Join("; ", temas), trozos);
    }

    /// <summary>Una tabla, en una línea por fila con el nombre de cada columna: «Hito: Valoración médica; Normal: 24 h». Sola, una fila no diría qué es cada cosa.</summary>
    private static string Filas(string tabla)
    {
        var columnas = new List<string>();
        var filas = new List<string>();
        foreach (var fila in FilaDeTabla().Matches(tabla).Select(m => m.Value))
        {
            var celdas = Celda().Matches(fila).Select(m => m.Groups[1].Value.Trim()).ToList();
            if (!fila.Contains("<td", StringComparison.Ordinal))
            {
                columnas = celdas;
                continue;
            }

            filas.Add($"\n{MarcaFila}" + string.Join("; ", celdas.Select((c, i) => i < columnas.Count ? $"{columnas[i]}: {c}" : c)) + "\n");
        }

        return string.Concat(filas);
    }

    /// <summary>El texto de un trozo de HTML, con la **negrita** de la página y sin ninguna otra marca.</summary>
    private static string Texto(string html)
    {
        var texto = WebUtility.HtmlDecode(OtraEtiqueta().Replace(Hueco().Replace(Fuerte().Replace(html, "**"), " "), ""));
        return AntesDeSigno().Replace(Espacios().Replace(texto, " "), "$1").Trim(' ');
    }

    /// <summary>
    /// Las frases de un párrafo, para que cada una se pueda citar sola (en el Manual hay párrafos de 6.000 caracteres). No se corta dentro de una negrita, unas comillas o un
    /// paréntesis, y la entradilla en negrita («**La primera vez.**») va con la frase que presenta.
    /// </summary>
    private static IEnumerable<string> Frases(string parrafo)
    {
        var frase = "";
        foreach (var parte in FinDeFrase().Split(parrafo))
        {
            frase = frase.Length == 0 ? parte : $"{frase} {parte}";
            if (Marcas(frase) % 2 == 0 && frase.Count(c => c == '«') == frase.Count(c => c == '»') && frase.Count(c => c == '(') == frase.Count(c => c == ')') && !Entradilla().IsMatch(frase))
            {
                yield return frase;
                frase = "";
            }
        }

        if (frase.Length > 0)
        {
            yield return Marcas(frase) % 2 == 0 ? frase : frase.Replace("**", "");
        }
    }

    private static int Marcas(string texto) => Regex.Count(texto, @"\*\*");

    [GeneratedRegex(@"<section\b[^>]*\bid=""([^""]+)""[^>]*>(.*?)</section>", RegexOptions.Singleline)]
    private static partial Regex Seccion();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Espacios();

    [GeneratedRegex(@"<!--.*?-->|<(script|style)\b.*?</\1>")]
    private static partial Regex NoSeLee();

    /// <summary>El título del apartado y, en el Manual, la etiqueta con su perfil.</summary>
    [GeneratedRegex(@"<h2\b[^>]*>(.*?)(<span\b.*?)?</h2>")]
    private static partial Regex Cabecera();

    /// <summary>Un diagrama: de él solo se lee su descripción, la misma que oye quien usa un lector de pantalla.</summary>
    [GeneratedRegex(@"<svg\b.*?<desc\b[^>]*>(.*?)</desc>.*?</svg>")]
    private static partial Regex Diagrama();

    [GeneratedRegex(@"<h[3-6]\b[^>]*>(.*?)</h[3-6]>")]
    private static partial Regex Subtitulo();

    [GeneratedRegex(@"<table\b.*?</table>")]
    private static partial Regex Tabla();

    [GeneratedRegex(@"<tr\b.*?</tr>")]
    private static partial Regex FilaDeTabla();

    [GeneratedRegex(@"<t[dh]\b[^>]*>(.*?)</t[dh]>")]
    private static partial Regex Celda();

    [GeneratedRegex(@"</?(?:p|li|ul|ol|div|dl|dt|dd|details|summary|figure|figcaption)\b[^>]*>")]
    private static partial Regex Bloque();

    [GeneratedRegex(@"</?(?:strong|b)\b[^>]*>")]
    private static partial Regex Fuerte();

    [GeneratedRegex(@"<(?:/?span|br)\b[^>]*>")]
    private static partial Regex Hueco();

    [GeneratedRegex(@"<[^>]+>")]
    private static partial Regex OtraEtiqueta();

    [GeneratedRegex(@"\s+([,.;:)»])")]
    private static partial Regex AntesDeSigno();

    [GeneratedRegex(@"\*\*(.+?)\*\*")]
    private static partial Regex Negrita();

    [GeneratedRegex(@"(?<=[.!?…](?:\*\*|[»)])*)\s+(?=(?:\*\*|[«(¿¡])*[\p{Lu}\p{N}])")]
    private static partial Regex FinDeFrase();

    [GeneratedRegex(@"\*\*|[«»]")]
    private static partial Regex SinMarcas();

    [GeneratedRegex(@"^.{1,60}(?!\S)")]
    private static partial Regex Principio();

    [GeneratedRegex(@"^\*\*[^*]{1,80}\.\*\*$")]
    private static partial Regex Entradilla();
}
