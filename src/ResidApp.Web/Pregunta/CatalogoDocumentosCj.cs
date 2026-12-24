using System.Globalization;
using System.Text.Json;
using ResidApp.Shared;
using ResidApp.Web.Correo;
using ResidApp.Web.Security;

namespace ResidApp.Web.Pregunta;

/// <summary>Una pregunta del catálogo cerrado: su código, cómo se pregunta y para quién es (<c>cj</c> u <c>orlando</c>; la etiqueta no es un permiso).</summary>
public sealed record PreguntaCatalogo(string Codigo, string Pregunta, string Para);

/// <summary>Una línea de la respuesta: el documento, su enlace y lo que se dice de él. <paramref name="Fallo"/>: no se ha podido leer.</summary>
public sealed record LineaCatalogo(string Titulo, string Enlace, string Texto, bool Fallo);

/// <summary>La respuesta a una pregunta del catálogo. <paramref name="Espera"/>: no se ha leído nada porque espera la aceptación de CJ.</summary>
public sealed record RespuestaCatalogo(string Codigo, string Pregunta, string Resumen, IReadOnlyList<LineaCatalogo> Lineas, bool Espera);

/// <summary>
/// El catálogo cerrado de «Pregunta a ResidApp» en Documentos de CJ (ADR 0022, apartado 1): preguntas fijas, sin datos libres dentro, cuyas respuestas son frases fijas
/// con huecos, escritas aquí (versionadas en git). Leen lo mismo que los avisos por correo (<see cref="AvisoNotasCj"/> y <see cref="AvisoRespuestasCj"/>) y nunca dicen más:
/// el documento, «N de M» y la fecha del último cambio, sin hora ni contenido. Las dos preguntas del avance de CJ («¿Qué me queda por contestar?» y «¿Qué ha contestado
/// CJ?») dan el mismo dato, y la etiqueta «Soy…» la elige cualquiera: por eso dependen las dos del mismo interruptor (decisión de Orlando, 2026-12-22) y, apagado, no se
/// lee ni una respuesta de CJ. Lo que no se ha podido leer se dice («No se ha podido…»), nunca se calla.
/// </summary>
public sealed class CatalogoDocumentosCj(RespuestasCjStore respuestas, string carpetaDocumentos)
{
    public const string Queda = "queda";
    public const string Notas = "notas";
    public const string Avance = "avance";

    public const string EsperaAceptacion = "Esta pregunta espera a que CJ acepte por escrito que su avance se pueda consultar aquí.";

    private static readonly CultureInfo Es = CultureInfo.GetCultureInfo("es-ES");

    public static readonly IReadOnlyList<PreguntaCatalogo> Preguntas =
    [
        new(Queda, "¿Qué me queda por contestar?", "cj"),
        new(Notas, "¿Dónde hay notas de ingeniería?", "cj"),
        new(Avance, "¿Qué ha contestado CJ?", "orlando"),
    ];

    /// <summary>Las palabras de las preguntas sobre los documentos y las que no dicen de qué se habla («hoy», «por favor»). Con cualquier otra dentro, la pregunta es de otra cosa:
    /// «¿dónde veo las solicitudes de cita pendientes de respuesta?» también lleva «respue» y «pendie».</summary>
    private static readonly HashSet<string> Propias =
        [.. new[]
        {
            "contestar", "responder", "respuestas", "queda", "faltan", "pendientes", "terminar", "preguntas", "documentos", "notas", "nuevas", "ingenieria",
            "hoy", "alguna", "algun", "favor", "dejado", "puesto", "escrito", "sigue", "ultimas",
        }.Select(Palabras.Raiz)];

    private sealed record AvanceDocumento(string Nombre, string Titulo, bool Ilegible, bool Empezado, int Respondidas, int Total, DateOnly? UltimoCambio);

    public static PreguntaCatalogo? Pregunta(string? codigo) => Preguntas.FirstOrDefault(p => p.Codigo == codigo);

    /// <summary>La pregunta del catálogo que se reconoce en un texto escrito, o null. Por palabras fijas: «¿qué me falta por responder?» es la primera, y cualquier
    /// pregunta sobre lo que ha contestado o lleva «CJ» es la del avance. Las otras dos solo se reconocen si no hablan de nada más (<see cref="Propias"/>) ni preguntan cómo se hace
    /// algo: lo demás lo contesta la Guía.</summary>
    public static string? Reconocer(string texto)
    {
        var palabras = Palabras.Normalizadas(texto);
        var raices = palabras.Where(p => p.Length >= 3).Select(Palabras.Raiz).ToHashSet();
        bool Alguna(params string[] buscadas) => buscadas.Any(raices.Contains);

        var contestar = Alguna("contes", "respon", "respue");
        if (palabras.Contains("cj") && (contestar || Alguna("llev", "avanc", "avanz", "hech")))
        {
            return Avance;
        }

        // «Responsable» tiene la misma raíz que «responder», y no es de los documentos.
        if (!palabras.Contains("cj") && (palabras.Contains("como") || palabras.Any(p => p.StartsWith("responsab", StringComparison.Ordinal)) || !Palabras.Raices(texto).All(Propias.Contains)))
        {
            return null;
        }

        if (contestar && Alguna("qued", "falt", "pendie"))
        {
            return Queda;
        }

        // «Nota» sola no basta: la Guía tiene fichas sobre otras notas («¿Cómo leo la nota «al terminar» de una cita externa?»).
        var nota = palabras.Contains("nota") || palabras.Contains("notas");
        return Alguna("ingeni") || (nota && (palabras.Contains("cj") || Alguna("nuev", "docume"))) ? Notas : null;
    }

    /// <summary>La respuesta a la pregunta <paramref name="codigo"/>. Lanza <see cref="DirectoryNotFoundException"/> si no se puede ver la carpeta de los documentos:
    /// entonces no se puede contestar nada, y la página lo dice.</summary>
    public async Task<RespuestaCatalogo> ResponderAsync(string codigo, bool avanceActivo, CancellationToken ct)
    {
        var pregunta = Pregunta(codigo) ?? throw new ArgumentException("No es una pregunta del catálogo.", nameof(codigo));
        if (codigo != Notas && !avanceActivo)
        {
            return new RespuestaCatalogo(codigo, pregunta.Pregunta, EsperaAceptacion, [], Espera: true);
        }

        if (!Directory.Exists(carpetaDocumentos))
        {
            throw new DirectoryNotFoundException("No está la carpeta de los documentos de CJ.");
        }

        return codigo == Notas ? ConNotas(pregunta) : await DelAvanceAsync(pregunta, ct);
    }

    private RespuestaCatalogo ConNotas(PreguntaCatalogo pregunta)
    {
        var (huellas, ilegibles) = AvisoNotasCj.CurrentFingerprints(carpetaDocumentos);
        var conNotas = huellas.Keys.GroupBy(clave => clave[..clave.IndexOf('/')])
            .Select(g => new LineaCatalogo(Titulo(g.Key), Enlace(g.Key), g.Count() == 1 ? "1 nota." : $"{g.Count()} notas.", false))
            .ToList();
        var fallos = ilegibles.Select(n => new LineaCatalogo(Titulo(n), Enlace(n), "No se han podido leer sus notas. Vuelve a intentarlo.", true)).ToList();

        var resumen = new List<string>();
        if (conNotas.Count > 0)
        {
            resumen.Add($"Hay notas de ingeniería en {conNotas.Count} {Documentos(conNotas.Count)}.");
        }
        else if (fallos.Count == 0)
        {
            resumen.Add("Ahora no hay notas de ingeniería en ningún documento.");
        }

        if (fallos.Count > 0)
        {
            resumen.Add($"No se han podido leer las notas de {fallos.Count} {Documentos(fallos.Count)}. Vuelve a intentarlo.");
        }

        return new RespuestaCatalogo(Notas, pregunta.Pregunta, string.Join(" ", resumen), Ordenadas(conNotas.Concat(fallos)), Espera: false);
    }

    private async Task<RespuestaCatalogo> DelAvanceAsync(PreguntaCatalogo pregunta, CancellationToken ct)
    {
        var ilegibles = new HashSet<string>();
        var nombres = AvisoNotasCj.CurrentDocuments(carpetaDocumentos, ilegibles);
        var documentos = ilegibles.Select(n => new AvanceDocumento(n, Titulo(n), true, false, 0, 0, null)).ToList();
        foreach (var nombre in nombres)
        {
            documentos.Add(await LeerAsync(nombre, ct));
        }

        var fallos = documentos.Count(d => d.Ilegible);
        var resumen = new List<string>();
        List<LineaCatalogo> lineas;
        if (pregunta.Codigo == Queda)
        {
            var porTerminar = documentos.Where(d => !d.Ilegible && (!d.Empezado || d.Total == 0 || d.Respondidas < d.Total)).ToList();
            lineas = [.. porTerminar.Concat(documentos.Where(d => d.Ilegible)).Select(d => Linea(d, conFecha: false))];
            if (porTerminar.Count > 0)
            {
                resumen.Add(porTerminar.Count == 1 ? "Te queda 1 documento por terminar." : $"Te quedan {porTerminar.Count} documentos por terminar.");
            }
            else if (fallos == 0)
            {
                resumen.Add("No te queda ningún documento por terminar.");
            }
        }
        else
        {
            lineas = [.. documentos.Select(d => Linea(d, conFecha: true))];
            var respondidos = documentos.Count(d => !d.Ilegible && d.Empezado && d.Respondidas > 0);
            resumen.Add(fallos == 0
                ? $"CJ ha respondido en {respondidos} de {documentos.Count} documentos con preguntas."
                : $"CJ ha respondido en {respondidos} de los {documentos.Count - fallos} documentos que se han podido leer.");
        }

        if (fallos > 0)
        {
            resumen.Add($"No se ha podido leer el avance de {fallos} {Documentos(fallos)}. Vuelve a intentarlo.");
        }

        return new RespuestaCatalogo(pregunta.Codigo, pregunta.Pregunta, string.Join(" ", resumen), Ordenadas(lineas), Espera: false);
    }

    private LineaCatalogo Linea(AvanceDocumento d, bool conFecha)
    {
        if (d.Ilegible)
        {
            return new LineaCatalogo(d.Titulo, Enlace(d.Nombre), "No se ha podido leer su avance. Vuelve a intentarlo.", true);
        }

        if (!d.Empezado)
        {
            return new LineaCatalogo(d.Titulo, Enlace(d.Nombre), "Sin empezar.", false);
        }

        var texto = d.Total > 0 ? $"{d.Respondidas} de {d.Total} contestadas." : $"{d.Respondidas} contestadas.";
        if (conFecha)
        {
            texto += d.UltimoCambio is { } dia ? $" Último cambio: {dia.ToString("d 'de' MMMM 'de' yyyy", Es)}." : " Sin fecha del último cambio.";
        }

        return new LineaCatalogo(d.Titulo, Enlace(d.Nombre), texto, false);
    }

    /// <summary>Lo que dice el fichero de respuestas de un documento: lo mismo que cuenta el aviso por correo («respondidas» y «total») y el día de «guardado» en Madrid.</summary>
    private async Task<AvanceDocumento> LeerAsync(string nombre, CancellationToken ct)
    {
        var titulo = Titulo(nombre);
        try
        {
            var json = await respuestas.ReadAsync(nombre, ct);
            if (json is null)
            {
                return new AvanceDocumento(nombre, titulo, false, false, 0, 0, null);
            }

            using var leido = JsonDocument.Parse(json);
            var raiz = leido.RootElement;
            return raiz.ValueKind == JsonValueKind.Object
                ? new AvanceDocumento(nombre, titulo, false, true, Cifra(raiz, "respondidas"), Cifra(raiz, "total"), Dia(raiz))
                : new AvanceDocumento(nombre, titulo, true, false, 0, 0, null);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            return new AvanceDocumento(nombre, titulo, true, false, 0, 0, null);
        }
    }

    private static int Cifra(JsonElement raiz, string propiedad) =>
        raiz.TryGetProperty(propiedad, out var valor) && valor.ValueKind == JsonValueKind.Number && valor.TryGetInt32(out var n) && n >= 0 ? n : 0;

    private static DateOnly? Dia(JsonElement raiz) =>
        raiz.TryGetProperty("guardado", out var valor) && valor.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(valor.GetString(), CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var guardado)
            ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(guardado, CenterTime.Madrid).DateTime)
            : null;

    private string Titulo(string nombre) => AvisoNotasCj.Title(carpetaDocumentos, nombre);

    private static string Enlace(string nombre) => $"/pendientes-cj/{nombre}.html";

    private static string Documentos(int n) => n == 1 ? "documento" : "documentos";

    private static List<LineaCatalogo> Ordenadas(IEnumerable<LineaCatalogo> lineas) => [.. lineas.OrderBy(l => l.Titulo, StringComparer.Create(Es, true))];
}
