using System.Security.Cryptography;
using System.Text;

namespace ResidApp.Web.Security;

/// <summary>
/// Las dos claves de la entrevista «Cuéntanos cómo es tu turno» (/entrevista-turno; docs/entrevista-turno/README.md). Como <see cref="PendientesCjAccess"/>, un freno para una
/// colaboración puntual en desarrollo, no autenticación real, pero con dos claves separadas y ninguna en el repositorio (público):
/// <c>EntrevistaTurno:Clave</c>, la de la persona que contesta (cookie de sesión, solo para su formulario), y <c>EntrevistaTurno:ClaveOrlando</c>, la de lectura de Orlando
/// (cabecera <see cref="OrlandoHeader"/> del script tools/entrevista-turno.ps1; no da cookie ni abre el formulario). Sin clave configurada, nadie entra.
/// La cookie vale SHA-256("residapp-entrevista|" + clave), distinta de la de CJ aunque las claves coincidieran.
/// </summary>
public sealed class EntrevistaTurnoAccess(IConfiguration configuration)
{
    public const string CookieName = "residapp_entrevista_acceso";
    public const string Prefix = "/entrevista-turno";
    public const string Home = "/entrevista-turno/turno.html";
    public const string OrlandoHeader = "X-Clave-Orlando";

    private string? Key => configuration["EntrevistaTurno:Clave"];
    private string? OrlandoKey => configuration["EntrevistaTurno:ClaveOrlando"];

    /// <summary>¿Es la clave de la persona que contesta? Vacía o sin clave configurada, nunca.</summary>
    public bool KeyMatches(string? attempt) => Matches(attempt, Key);

    /// <summary>¿Trae la petición la clave de lectura de Orlando? Vacía o sin clave configurada, nunca.</summary>
    public bool IsOrlando(HttpRequest request) => Matches(request.Headers[OrlandoHeader].ToString(), OrlandoKey);

    public bool HasAccess(HttpRequest request)
    {
        var key = Key;
        if (string.IsNullOrEmpty(key) || string.IsNullOrEmpty(request.Cookies[CookieName]))
        {
            return false;
        }
        try
        {
            return CryptographicOperations.FixedTimeEquals(Convert.FromHexString(request.Cookies[CookieName]!), Token(key));
        }
        catch (FormatException)
        {
            return false;
        }
    }

    public void Grant(HttpContext context)
    {
        var key = Key;
        if (string.IsNullOrEmpty(key))
        {
            return;
        }
        context.Response.Cookies.Append(CookieName, Convert.ToHexStringLower(Token(key)), new CookieOptions
        {
            HttpOnly = true,
            SameSite = SameSiteMode.Lax,
            Secure = context.Request.IsHttps,
            IsEssential = true,
            Path = "/",
        });
    }

    public void Revoke(HttpResponse response) => response.Cookies.Delete(CookieName);

    /// <summary>Comparación en tiempo constante sobre los hashes.</summary>
    private static bool Matches(string? attempt, string? key) =>
        !string.IsNullOrEmpty(key) && !string.IsNullOrEmpty(attempt)
        && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(attempt)), SHA256.HashData(Encoding.UTF8.GetBytes(key)));

    private static byte[] Token(string key) => SHA256.HashData(Encoding.UTF8.GetBytes("residapp-entrevista|" + key));
}
