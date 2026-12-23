using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;

namespace ResidApp.Web.Correo;

/// <summary>
/// El cierre de las sesiones que dejaron de valer sin que nadie las cerrara (script 0144): cada 10 minutos las cierra con la hora y el motivo de cuando dejaron de valer, con el
/// procedimiento de la base de datos y la inactividad de la <see cref="SessionPolicy"/>. La cookie caduca a la vez que la inactividad y un navegador cerrado no avisa, así que sin
/// esta tarea quedarían abiertas para siempre. Usa la misma conexión propia que las otras tareas (<c>ConnectionStrings:ResidAppTareas</c>): con el usuario limitado de la
/// aplicación no tiene permiso, así que antes comprueba la identidad y, si no es del rol, lo registra UNA vez y no hace nada. Un fallo de una vuelta no la detiene. Solo registra
/// cuántas cerró, nunca datos de ninguna.
/// </summary>
public sealed class SessionCloseWorker(
    IServiceScopeFactory scopes, SessionPolicy policy, ChangeNoticeTaskIdentity identity, ILogger<SessionCloseWorker> logger, TimeSpan? interval = null,
    TimeSpan? startDelay = null, TaskHeartbeatRecorder? heartbeat = null) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromMinutes(10);

    /// <summary>Espera tras arrancar, para no competir con el arranque (migraciones, primeras peticiones).</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(startDelay ?? StartDelay, stoppingToken);
            var identityWarningLogged = false;
            var beats = heartbeat ?? TaskHeartbeatRecorder.None;
            using var timer = new PeriodicTimer(interval ?? Interval);
            do
            {
                var started = beats.Start();
                try
                {
                    using var scope = scopes.CreateScope();
                    var closer = scope.ServiceProvider.GetRequiredService<IEndedSessionCloser>();
                    if (!await closer.HasTaskIdentityAsync(stoppingToken))
                    {
                        if (!identityWarningLogged)
                        {
                            logger.LogWarning(
                                "Sesiones terminadas: no se cierran porque la conexión de la tarea no es del rol 'residapp_tareas' ({Cadena}). Seguirán abiertas hasta corregirlo.",
                                identity.HasOwnConnection ? "falta darle el rol al usuario" : "falta la cadena de conexión 'ResidAppTareas'");
                            identityWarningLogged = true;
                        }

                        await beats.NoIdentityAsync(BackgroundTask.SessionClose, started, stoppingToken);
                        continue;
                    }

                    identityWarningLogged = false;
                    var closed = await closer.CloseAsync(policy.IdleTimeout, stoppingToken);
                    if (closed > 0)
                    {
                        logger.LogInformation("Sesiones terminadas: {Cerradas} cerradas", closed);
                    }

                    await beats.SucceededAsync(BackgroundTask.SessionClose, started, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // Una cancelación que no viene del apagado (un tiempo de espera agotado) es una vuelta fallida más: si saliera de aquí, pararía la aplicación entera.
                    logger.LogWarning("Sesiones terminadas: el cierre falló ({Tipo})", ex.GetType().Name);
                    await beats.FailedAsync(BackgroundTask.SessionClose, started, ex, stoppingToken);
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // la aplicación se está parando
        }
    }
}
