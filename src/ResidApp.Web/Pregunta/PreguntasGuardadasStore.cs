using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using ResidApp.Shared;
using ResidApp.Web.Security;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Una pregunta guardada al dar la opinión: la pregunta escrita (null si se pulsó una del catálogo), la etiqueta «Soy…» (<c>cj</c> u <c>orlando</c>, que no identifica a
/// nadie), la pregunta del catálogo o las fichas enseñadas, la opinión (<c>sirve</c> o <c>no-sirve</c>), el comentario si lo hay y el día. Sin hora, IP, sesión ni respuesta.
/// </summary>
public sealed record PreguntaGuardada(string Id, DateOnly Fecha, string Soy, string? Texto, string? Catalogo, IReadOnlyList<string> Fichas, string Opinion, string? Comentario);

/// <summary>
/// Lo que guarda «Pregunta a ResidApp» (ADR 0022, apartado 5): un fichero por pregunta en la subcarpeta <see cref="Subcarpeta"/> de la carpeta de las respuestas de CJ, con
/// el nombre <c>&lt;día&gt;_&lt;etiqueta&gt;_&lt;id&gt;.json</c> (id aleatorio de 128 bits). No es <c>&lt;documento&gt;.respuestas.json</c> ni está en la raíz, así que ni la API
/// de respuestas ni <c>tools/respuestas-cj.ps1</c> lo alcanzan, y no tiene copia «anterior». Quitar, «Quitar todas» y la purga borran por el nombre, sin leer el fichero:
/// también se borra uno ilegible. La purga se lleva lo que tiene más de <see cref="MesesDeConservacion"/> meses (por el día del nombre, no por la fecha del fichero) y todo lo
/// que no tiene el nombre de una pregunta guardada (un temporal que quedó a medias); se hace antes de guardar y de listar, y una vez al día (<see cref="PreguntasGuardadasPurgaWorker"/>).
/// </summary>
public sealed partial class PreguntasGuardadasStore(RespuestasCjStore respuestas, TimeProvider clock)
{
    public const string Subcarpeta = "pregunta-a-residapp";

    public const int MesesDeConservacion = 6;

    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly SemaphoreSlim _lock = new(1, 1);

    [GeneratedRegex("^[0-9a-f]{32}$")]
    private static partial Regex IdRegex();

    [GeneratedRegex(@"^([0-9]{4}-[0-9]{2}-[0-9]{2})_(cj|orlando)_([0-9a-f]{32})\.json$")]
    private static partial Regex NombreRegex();

    public static bool EsEtiqueta(string? soy) => soy is "cj" or "orlando";

    public static bool EsId(string? id) => id is not null && IdRegex().IsMatch(id);

    private string Carpeta => Path.Combine(respuestas.Folder, Subcarpeta);

    private DateOnly Hoy => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(clock.GetUtcNow(), CenterTime.Madrid).DateTime);

    public async Task<PreguntaGuardada> GuardarAsync(
        string soy, string? texto, string? catalogo, IReadOnlyList<string> fichas, string opinion, string? comentario, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            Purgar();
            Directory.CreateDirectory(Carpeta);
            var pregunta = new PreguntaGuardada(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16)), Hoy, soy, texto, catalogo, fichas, opinion, comentario);
            var ruta = Path.Combine(Carpeta, $"{pregunta.Fecha:yyyy-MM-dd}_{soy}_{pregunta.Id}.json");
            var temporal = ruta + ".tmp";
            await File.WriteAllTextAsync(temporal, JsonSerializer.Serialize(pregunta, Json), Utf8, ct);
            File.Move(temporal, ruta);
            // Sin hora también en lo que anota el sistema de ficheros: el fichero se queda con el comienzo de su día.
            var dia = pregunta.Fecha.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(ruta, dia);
            File.SetLastAccessTimeUtc(ruta, dia);
            return pregunta;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Las preguntas guardadas con esa etiqueta, de la más reciente a la más antigua. Sin la subcarpeta no hay ninguna (se crea al guardar la primera); un fichero
    /// que no se puede leer lanza la excepción, y la página dice que no se han podido cargar.</summary>
    public async Task<IReadOnlyList<PreguntaGuardada>> ListarAsync(string soy, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            Purgar();
            var lista = new List<PreguntaGuardada>();
            foreach (var ruta in Ficheros(m => m.Success && m.Groups[2].Value == soy))
            {
                lista.Add(JsonSerializer.Deserialize<PreguntaGuardada>(await File.ReadAllTextAsync(ruta, Utf8, ct), Json)
                    ?? throw new JsonException("Una pregunta guardada vacía."));
            }

            return [.. lista.OrderByDescending(p => p.Fecha).ThenBy(p => p.Id, StringComparer.Ordinal)];
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Borra la pregunta <paramref name="id"/> si es de esa etiqueta. False si no está.</summary>
    public async Task<bool> QuitarAsync(string soy, string id, CancellationToken ct) =>
        await BorrarAsync(m => m.Success && m.Groups[2].Value == soy && m.Groups[3].Value == id, ct) > 0;

    /// <summary>Borra todas las preguntas de esa etiqueta, sin leerlas.</summary>
    public Task<int> QuitarTodasAsync(string soy, CancellationToken ct) => BorrarAsync(m => m.Success && m.Groups[2].Value == soy, ct);

    /// <summary>La purga sola, para la tarea diaria: cuántos ficheros ha borrado.</summary>
    public async Task<int> PurgarAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return Purgar();
        }
        finally
        {
            _lock.Release();
        }
    }

    // Quitar no pasa por la purga (la hacen guardar, listar y la tarea diaria): un fichero ajeno que no se pudiera borrar no debe impedir quitar lo propio.
    private async Task<int> BorrarAsync(Func<Match, bool> cual, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return Borrar(cual);
        }
        finally
        {
            _lock.Release();
        }
    }

    private int Purgar()
    {
        var limite = Hoy.AddMonths(-MesesDeConservacion);
        return Borrar(m => !m.Success
            || !DateOnly.TryParseExact(m.Groups[1].Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia)
            || dia < limite);
    }

    private int Borrar(Func<Match, bool> cual)
    {
        var borrados = 0;
        foreach (var ruta in Ficheros(cual))
        {
            File.Delete(ruta);
            borrados++;
        }

        return borrados;
    }

    private List<string> Ficheros(Func<Match, bool> cual) =>
        Directory.Exists(Carpeta) ? [.. Directory.EnumerateFiles(Carpeta).Where(ruta => cual(NombreRegex().Match(Path.GetFileName(ruta))))] : [];
}
