using System.Collections.Concurrent;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.Web.Correo;

/// <summary>
/// El latido de las tareas en segundo plano (Plataforma «Operación técnica», script 0143): cada vuelta sobrescribe la fila de su tarea con cómo acabó, cuándo y cuánto duró y, si
/// falló, solo el nombre corto de la clase de la excepción. «Apagada por configuración» se anota una vez por arranque, para no tocar la base cada minuto con el correo apagado.
/// Si no se puede anotar, la tarea sigue igual y solo se registra el tipo de la excepción.
/// </summary>
public sealed class TaskHeartbeatRecorder(ITaskHeartbeatWriter? writer, TimeProvider clock, ILogger<TaskHeartbeatRecorder>? logger)
{
    /// <summary>Sin latido: el de una tarea creada a mano en una prueba.</summary>
    public static TaskHeartbeatRecorder None { get; } = new(null, TimeProvider.System, null);

    private readonly ConcurrentDictionary<BackgroundTask, bool> offWritten = new();

    /// <summary>El comienzo de una vuelta, para medir su duración.</summary>
    public long Start() => clock.GetTimestamp();

    public Task SucceededAsync(BackgroundTask task, long started, CancellationToken ct) => WriteAsync(task, TaskRunState.Succeeded, started, null, ct);

    public Task FailedAsync(BackgroundTask task, long started, Exception error, CancellationToken ct) =>
        WriteAsync(task, TaskRunState.Failed, started, TaskRuns.ExceptionType(error), ct);

    public Task NoIdentityAsync(BackgroundTask task, long started, CancellationToken ct) => WriteAsync(task, TaskRunState.NoIdentity, started, null, ct);

    /// <summary>Apagada por configuración: solo si no está ya anotado desde este arranque (si falla, se vuelve a intentar en la vuelta siguiente).</summary>
    public Task OffAsync(BackgroundTask task, CancellationToken ct) => offWritten.ContainsKey(task) ? Task.CompletedTask : WriteAsync(task, TaskRunState.Off, null, null, ct);

    private async Task WriteAsync(BackgroundTask task, TaskRunState state, long? started, string? exceptionType, CancellationToken ct)
    {
        if (writer is null)
        {
            return;
        }

        var at = clock.GetUtcNow();
        TimeSpan? elapsed = started is { } from ? clock.GetElapsedTime(from) : null;
        int? duration = elapsed is { } length ? (int)Math.Min(int.MaxValue, Math.Round(length.TotalMilliseconds)) : null;

        // La franja se mira con el comienzo de la vuelta, que es cuando la tarea decide si envía: la que empieza a las 18:59:59 y acaba a las 19:00:01 envió y cuenta;
        // la que empieza a las 9:59:59 y acaba a las 10:00:01 no envió nada y no cuenta.
        var inWindow = state == TaskRunState.Succeeded && TaskRuns.InWindow(task, at - (elapsed ?? TimeSpan.Zero));
        try
        {
            await writer.WriteAsync(new TaskRun(task, state, at, duration, exceptionType, inWindow), ct);
            if (state == TaskRunState.Off)
            {
                offWritten[task] = true;
            }
            else
            {
                offWritten.TryRemove(task, out _);
            }
        }
        catch (Exception error)
        {
            // Al parar la aplicación no se registra nada: la vuelta se cortó, no falló.
            if (!ct.IsCancellationRequested)
            {
                logger?.LogWarning("Latido de las tareas: no se ha podido anotar la vuelta de {Tarea} ({Tipo})", task.ToCode(), error.GetType().Name);
            }
        }
    }
}
