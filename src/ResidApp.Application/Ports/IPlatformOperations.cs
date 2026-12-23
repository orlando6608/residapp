using System.Text.RegularExpressions;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Modules;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

// Plataforma «Operación técnica», fase 1 (docs/producto/Especificación de dashboards de ResidApp.md; lecturas de privacidad en
// docs/privacidad/operacion-tecnica-plataforma-lectura-dpo.md). El latido de una tarea no lleva centro, cuenta, persona, mensaje ni recuento de lo tratado: ningún tipo de
// aquí puede llevarlos.

/// <summary>Las tareas en segundo plano, en el orden fijo de la pantalla. El código es el de <c>latidos_tareas.tarea</c> (script 0143).</summary>
public enum BackgroundTask
{
    [Code("AVISO_CAMBIO_CITA")] ChangeNotice,
    [Code("RECORDATORIO_CITA")] Reminder,
    [Code("AVISO_CITA_EXTERNA")] ExternalNotice,
    [Code("CIERRE_AVISOS_SIN_RESOLVER")] UnresolvedNotice,
    [Code("PURGA_ENVIOS_CORREO")] EmailLogPurge,
    [Code("PURGA_CODIGOS_ACCESO")] AccessCodePurge,
    [Code("AVISO_RESPUESTAS_CJ")] CjAnswersNotice,
    [Code("AVISO_NOTAS_CJ")] CjNotesNotice,
    [Code("CIERRE_SESIONES")] SessionClose,
}

/// <summary>Cómo acabó la última vuelta de una tarea.</summary>
public enum TaskRunState
{
    [Code("CORRECTA")] Succeeded,
    [Code("ERROR")] Failed,
    /// <summary>Su función está apagada por configuración y no hace nada. Se anota una vez por arranque.</summary>
    [Code("APAGADA")] Off,
    /// <summary>Su conexión no es del rol <c>residapp_tareas</c> y no hizo nada.</summary>
    [Code("SIN_IDENTIDAD")] NoIdentity,
}

/// <summary>Una vuelta, que sobrescribe la fila de su tarea. <paramref name="InWindow"/>: terminó correcta dentro de la franja (<see cref="TaskRuns.InWindow"/>).</summary>
public sealed record TaskRun(BackgroundTask Task, TaskRunState State, DateTimeOffset At, int? DurationMs, string? ExceptionType, bool InWindow);

/// <summary>La fila de una tarea tal como está: la última vuelta y la última correcta (y, en las de franja, la última correcta dentro de ella).</summary>
public sealed record TaskHeartbeat(
    BackgroundTask Task, TaskRunState State, DateTimeOffset LastRunAt, DateTimeOffset? LastSuccessAt, int? DurationMs, string? ExceptionType,
    DateTimeOffset? LastSuccessInWindowAt);

/// <summary>Lo que el latido sabe de una vuelta, con los mismos filtros que la base (script 0143).</summary>
public static class TaskRuns
{
    /// <summary>Lo que se guarda si el nombre de la clase de la excepción no encaja con el patrón.</summary>
    public const string OmittedType = "(omitido)";

    private static readonly Regex TypePattern = new("^[A-Za-z0-9_.]{1,100}$", RegexOptions.CultureInvariant);

    /// <summary>Solo el nombre corto de la clase de la excepción, nunca su mensaje ni la interna: es lo único que ya escriben las tareas en el registro.</summary>
    public static string ExceptionType(Exception error) => TypePattern.IsMatch(error.GetType().Name) ? error.GetType().Name : OmittedType;

    /// <summary>Las dos tareas que solo reservan de 10:00 a 18:59: el recordatorio y los avisos de citas externas.</summary>
    public static bool HasWindow(BackgroundTask task) => task is BackgroundTask.Reminder or BackgroundTask.ExternalNotice;

    /// <summary>
    /// Si un instante cae en la franja de 10:00 a 18:59 en hora de Madrid, la de la regla R2 de la especificación. Las tareas reservan con la hora de cada centro: uno de Canarias
    /// tiene su franja una hora después, y esa hora de más no se vigila aquí.
    /// </summary>
    public static bool InWindow(BackgroundTask task, DateTimeOffset at)
    {
        var hour = TimeZoneInfo.ConvertTime(at, CenterTime.Madrid).Hour;
        return HasWindow(task) && hour >= ReminderService.WindowStartHour && hour < ReminderService.WindowEndHour;
    }
}

/// <summary>Escribe la fila de una tarea. Lo usa la aplicación con su conexión principal, sin ámbito: <c>residapp_tareas</c> no tiene permiso sobre la tabla.</summary>
public interface ITaskHeartbeatWriter
{
    Task WriteAsync(TaskRun run, CancellationToken ct = default);
}

/// <summary>Milisegundos de una consulta mínima a la base de datos. Es un registro para que un fallo no se confunda con «0 ms».</summary>
public sealed record DatabasePing(int Milliseconds);

/// <summary>El último cambio de un módulo en un centro activo que lo ha tenido alguna vez.</summary>
public sealed record PlatformCenterModuleChange(string CenterName, CenterModuleChange Last);

/// <summary>Lo que lee la pantalla «Operación técnica». Cada lectura vuelve a comprobar en la base que quien la pide es Plataforma.</summary>
public interface IPlatformOperationsReader
{
    Task<IReadOnlyList<TaskHeartbeat>> ReadHeartbeatsAsync(PlatformAccess access, CancellationToken ct = default);

    Task<DatabasePing> PingAsync(PlatformAccess access, CancellationToken ct = default);

    Task<IReadOnlyList<PlatformCenterModuleChange>> ListLastModuleChangesAsync(PlatformAccess access, string moduleCode, CancellationToken ct = default);
}
