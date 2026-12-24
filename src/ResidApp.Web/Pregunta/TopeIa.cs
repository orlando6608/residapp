using System.Threading.RateLimiting;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// Los dos límites de las respuestas con IA de «Pregunta a ResidApp» (ADR 0023, apartado 7): <see cref="PorMinutoClave"/> (6 por minuto y por IP) y <see cref="AlDiaClave"/>
/// (50 al día para todo el servicio, ver <see cref="TopeDiario"/>). Se cuentan antes de enviar nada a Mistral. No es una política de Program.cs porque al llegar al límite la
/// página no deja de contestar: enseña las fichas del buscador, que no gastan. La IP solo vive en la memoria del limitador.
/// </summary>
public sealed class TopeIa(TimeProvider clock, IConfiguration configuration) : IDisposable
{
    public const string PorMinutoClave = "PendientesCj:Pregunta:IaPorMinuto";
    public const string AlDiaClave = "PendientesCj:Pregunta:IaAlDia";

    private readonly TopeDiario _alDia = new(clock, configuration, AlDiaClave, 50);

    private readonly PartitionedRateLimiter<string> _porMinuto = PartitionedRateLimiter.Create<string, string>(ip => RateLimitPartition.GetFixedWindowLimiter(
        // Con cero o menos, el limitador no se puede crear: como mucho baja a una (para apagar la IA está su interruptor).
        ip, _ => new FixedWindowRateLimiterOptions { PermitLimit = int.TryParse(configuration[PorMinutoClave], out var valor) ? Math.Max(1, valor) : 6, Window = TimeSpan.FromMinutes(1) }));

    /// <summary>Cuenta una pregunta a la IA. Si no se puede, lo que la página dice; si se puede, null.</summary>
    public string? Reservar(string ip)
    {
        using var turno = _porMinuto.AttemptAcquire(ip);
        if (!turno.IsAcquired)
        {
            return "Has hecho muchas preguntas seguidas a la IA. Espera un minuto para que vuelva a contestar.";
        }

        return _alDia.Reservar() ? null : "Hoy ya se han hecho todas las preguntas a la IA que admite el servicio. Mañana vuelve a contestar.";
    }

    public void Dispose() => _porMinuto.Dispose();
}
