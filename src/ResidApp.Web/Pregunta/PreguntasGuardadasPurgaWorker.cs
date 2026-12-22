namespace ResidApp.Web.Pregunta;

/// <summary>
/// La purga diaria de «Pregunta a ResidApp» (ADR 0022, apartado 5): borra las preguntas guardadas con más de seis meses aunque nadie abra la página. Se hace también antes de
/// guardar y de listar; esta tarea cubre los meses sin uso. Registra solo cuántos ficheros borró, nunca nada de lo que contenían, y un fallo de una vuelta no la detiene.
/// </summary>
public sealed class PreguntasGuardadasPurgaWorker(
    PreguntasGuardadasStore store, ILogger<PreguntasGuardadasPurgaWorker> logger, TimeSpan? interval = null, TimeSpan? startDelay = null) : BackgroundService
{
    public static readonly TimeSpan Interval = TimeSpan.FromHours(24);

    /// <summary>Espera tras arrancar, para no competir con el arranque.</summary>
    public static readonly TimeSpan StartDelay = TimeSpan.FromMinutes(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(startDelay ?? StartDelay, stoppingToken);
            using var timer = new PeriodicTimer(interval ?? Interval);
            do
            {
                try
                {
                    var borrados = await store.PurgarAsync(stoppingToken);
                    if (borrados > 0)
                    {
                        logger.LogInformation("Pregunta a ResidApp: {Borrados} ficheros caducados o sobrantes borrados", borrados);
                    }
                }
                catch (Exception ex) when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)
                {
                    // Una cancelación que no viene del apagado (un tiempo de espera agotado) es una vuelta fallida más: si saliera de aquí, pararía la aplicación entera.
                    logger.LogWarning("Pregunta a ResidApp: la purga de las preguntas guardadas falló ({Tipo})", ex.GetType().Name);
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
