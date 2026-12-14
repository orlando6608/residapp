using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace ResidApp.Web.Security;

/// <summary>Qué versión del texto de información aceptó la persona y cuándo (hora del servidor).</summary>
public sealed record EntrevistaAceptacion(string Version, DateTimeOffset Fecha);

/// <summary>
/// El documento de la entrevista: la aceptación, cuándo se marcó por primera vez «Listo para Orlando» (null mientras es un borrador), el último cambio y lo que se ha
/// escrito (<see cref="Contenido"/>, el JSON que manda la página, tal cual). Las fechas las pone el servidor.
/// </summary>
public sealed record EntrevistaTurnoDocumento(EntrevistaAceptacion? Aceptacion, DateTimeOffset? Listo, DateTimeOffset? UltimoCambio, JsonElement? Contenido);

/// <summary>Una anotación sin contenido (aceptación, retirada o borrado), que queda aunque se borren las respuestas.</summary>
public sealed record EntrevistaRegistro(string Evento, string? Version, DateTimeOffset Fecha);

/// <summary>
/// Las respuestas de la entrevista «Cuéntanos cómo es tu turno» en el disco del servidor: un solo documento (una sola persona), <c>turno.json</c>, que cada guardado sustituye
/// (se conserva solo <c>turno.anterior.json</c>), y <c>registro.json</c> con las anotaciones sin contenido. No son datos de la aplicación ni pasan por la base de datos.
/// La carpeta (<c>EntrevistaTurno:Carpeta</c>) está fuera del paquete desplegado; por defecto, /home/data/entrevista-turno en Linux (App Service conserva /home entre despliegues)
/// y la carpeta de datos locales del usuario en el resto. Un solo bloqueo: dev tiene una sola instancia (ADR 0014). Ver docs/entrevista-turno/README.md.
/// </summary>
public sealed class EntrevistaTurnoStore(IConfiguration configuration)
{
    public const int MaxBytes = 256 * 1024;

    private const string DocumentFile = "turno.json";
    private const string PreviousFile = "turno.anterior.json";
    private const string LogFile = "registro.json";

    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    private readonly SemaphoreSlim _lock = new(1, 1);

    private string Folder
    {
        get
        {
            var configured = configuration["EntrevistaTurno:Carpeta"];
            if (!string.IsNullOrWhiteSpace(configured))
            {
                return configured;
            }

            return RuntimeInformation.IsOSPlatform(OSPlatform.Linux) && Directory.Exists("/home")
                ? "/home/data/entrevista-turno"
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ResidApp", "entrevista-turno");
        }
    }

    private string PathOf(string file) => Path.Combine(Folder, file);

    public async Task<EntrevistaTurnoDocumento?> ReadAsync(CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            return await ReadDocumentAsync(ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Anota la aceptación del texto de información (versión y hora del servidor). Conserva lo ya escrito, si lo hay. Sin nada escrito, el último cambio es la
    /// aceptación: el plazo del borrador sin marcar cuenta desde ahí.</summary>
    public async Task AcceptAsync(string version, DateTimeOffset now, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var current = await ReadDocumentAsync(ct);
            var accepted = new EntrevistaAceptacion(version, now);
            var document = current ?? new EntrevistaTurnoDocumento(null, null, null, null);
            await WriteDocumentAsync(document with { Aceptacion = accepted, UltimoCambio = document.UltimoCambio ?? now }, ct);
            await AppendLogAsync(new EntrevistaRegistro("aceptacion", version, now), ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Sustituye lo escrito. False, sin guardar nada, si no hay aceptación.</summary>
    public async Task<bool> SaveAsync(JsonElement content, DateTimeOffset now, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var current = await ReadDocumentAsync(ct);
            if (current?.Aceptacion is null)
            {
                return false;
            }

            await WriteDocumentAsync(current with { Contenido = content, UltimoCambio = now }, ct);
            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Marca «Listo para Orlando». Se queda la primera fecha: el plazo de conservación cuenta desde ella. False si no hay aceptación.</summary>
    public async Task<bool> MarkReadyAsync(DateTimeOffset now, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            var current = await ReadDocumentAsync(ct);
            if (current?.Aceptacion is null)
            {
                return false;
            }

            if (current.Listo is null)
            {
                await WriteDocumentAsync(current with { Listo = now }, ct);
            }

            return true;
        }
        finally
        {
            _lock.Release();
        }
    }

    /// <summary>Borra lo escrito (documento, copia anterior y temporal) y deja solo la anotación sin contenido: <paramref name="evento"/> es «retirada» (la persona)
    /// o «borrado» (Orlando, al cerrar). Borra también si el documento no se puede leer: retirarse y borrar no pueden depender de que se pueda leer lo que se borra.</summary>
    public async Task DeleteAsync(string evento, DateTimeOffset now, CancellationToken ct)
    {
        await _lock.WaitAsync(ct);
        try
        {
            string? version;
            try
            {
                version = (await ReadDocumentAsync(ct))?.Aceptacion?.Version;
            }
            catch (JsonException)
            {
                version = null; // la anotación queda sin versión
            }

            foreach (var file in new[] { DocumentFile, PreviousFile, DocumentFile + ".tmp" })
            {
                File.Delete(PathOf(file));
            }

            await AppendLogAsync(new EntrevistaRegistro(evento, version, now), ct);
        }
        finally
        {
            _lock.Release();
        }
    }

    private async Task<EntrevistaTurnoDocumento?> ReadDocumentAsync(CancellationToken ct)
    {
        var path = PathOf(DocumentFile);
        return File.Exists(path) ? JsonSerializer.Deserialize<EntrevistaTurnoDocumento>(await File.ReadAllTextAsync(path, Utf8, ct), Json) : null;
    }

    /// <summary>Se escribe aparte y se mueve encima, para no dejar nunca un JSON a medias; el anterior queda como copia (una sola).</summary>
    private async Task WriteDocumentAsync(EntrevistaTurnoDocumento document, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        var path = PathOf(DocumentFile);
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(document, Json), Utf8, ct);
        if (File.Exists(path))
        {
            File.Copy(path, PathOf(PreviousFile), overwrite: true);
        }

        File.Move(temp, path, overwrite: true);
    }

    private async Task AppendLogAsync(EntrevistaRegistro entry, CancellationToken ct)
    {
        Directory.CreateDirectory(Folder);
        var path = PathOf(LogFile);
        List<EntrevistaRegistro> entries = [];
        if (File.Exists(path))
        {
            try
            {
                entries = JsonSerializer.Deserialize<List<EntrevistaRegistro>>(await File.ReadAllTextAsync(path, Utf8, ct), Json) ?? [];
            }
            catch (JsonException)
            {
                // Un registro ilegible no impide anotar ni borrar: se aparta, sin tocarlo, y se empieza otro.
                File.Move(path, PathOf($"registro.ilegible-{DateTime.UtcNow:yyyyMMddHHmmssfff}.json"));
            }
        }
        entries.Add(entry);
        var temp = path + ".tmp";
        await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(entries, Json), Utf8, ct);
        File.Move(temp, path, overwrite: true);
    }
}
