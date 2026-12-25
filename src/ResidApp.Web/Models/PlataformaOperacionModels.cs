using System.Globalization;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Infrastructure.Correo;
using ResidApp.Shared;
using ResidApp.Web.Correo;

namespace ResidApp.Web.Models;

/// <summary>Cuándo arrancó la aplicación (se anota en Program.cs): la hora de arranque de «Operación técnica» y el punto de partida de R1 para una tarea sin ninguna vuelta.</summary>
public sealed record ServiceStart(DateTimeOffset At);

/// <summary>Una tarea que corre en este proceso, con su intervalo y su espera al arrancar.</summary>
public sealed record RegisteredTask(BackgroundTask Task, TimeSpan Interval, TimeSpan StartDelay)
{
    /// <summary>Las tareas registradas en este proceso. Las demás «no se ejecutan en este entorno» (las pruebas quitan algunas). Las dos de CJ se registran siempre: donde no tienen
    /// dirección a la que avisar, como en producción, salen «Apagada por configuración».</summary>
    public static IReadOnlyList<RegisteredTask> In(IEnumerable<IHostedService> hosted) => hosted.Select(Of).OfType<RegisteredTask>().OrderBy(t => t.Task).ToList();

    private static RegisteredTask? Of(IHostedService service) => service switch
    {
        ChangeNoticeWorker => new(BackgroundTask.ChangeNotice, ChangeNoticeWorker.Interval, TimeSpan.Zero),
        ReminderWorker => new(BackgroundTask.Reminder, ReminderWorker.Interval, TimeSpan.Zero),
        ExternalNoticeWorker => new(BackgroundTask.ExternalNotice, ExternalNoticeWorker.Interval, TimeSpan.Zero),
        UnresolvedNoticeWorker => new(BackgroundTask.UnresolvedNotice, UnresolvedNoticeWorker.Interval, UnresolvedNoticeWorker.StartDelay),
        EmailLogPurgeWorker => new(BackgroundTask.EmailLogPurge, EmailLogPurgeWorker.Interval, EmailLogPurgeWorker.StartDelay),
        AccessCodePurgeWorker => new(BackgroundTask.AccessCodePurge, EmailLogPurgeWorker.Interval, EmailLogPurgeWorker.StartDelay),
        AvisoRespuestasCjWorker => new(BackgroundTask.CjAnswersNotice, AvisoRespuestasCjWorker.Interval, TimeSpan.Zero),
        AvisoNotasCjWorker => new(BackgroundTask.CjNotesNotice, AvisoRespuestasCjWorker.Interval, TimeSpan.Zero),
        SessionCloseWorker => new(BackgroundTask.SessionClose, SessionCloseWorker.Interval, SessionCloseWorker.StartDelay),
        _ => null,
    };
}

/// <summary>El correo según la configuración, sin llamar al proveedor (lectura del DPO, apartado 6) y sin enseñar ningún valor. <paramref name="Switched"/>: <c>Correo:Activo</c>;
/// <paramref name="Operative"/>: además están todos los ajustes obligatorios y sale correo; <paramref name="ConnectionString"/>: hay cadena de conexión.</summary>
public sealed record MailHealth(bool Switched, bool Operative, bool ConnectionString)
{
    public static MailHealth Of(CorreoOptions options) => new(options.Activo, options.Operativo, !string.IsNullOrWhiteSpace(options.CadenaConexion));
}

/// <summary>Adónde lleva una recomendación: al panel de Azure (si está su ajuste) o a «Centros», donde se cambian los módulos.</summary>
public enum FindingLink
{
    Azure,
    Centers,
}

/// <summary>Una recomendación: el código de su regla, un texto fijo en español y adónde ir.</summary>
public sealed record OperationFinding(string Rule, string Text, FindingLink Link);

/// <summary>
/// «Operación técnica» de Plataforma. Con <see cref="Heartbeats"/> o <see cref="Dictation"/> null no se han podido leer: sus reglas no se dan por cumplidas (<see cref="Unchecked"/>).
/// <see cref="Ping"/> null: la base no respondió a la consulta mínima.
/// </summary>
public sealed record PlatformOperationsViewModel(
    DateTimeOffset Now, DateTimeOffset StartedAt, string? Version, IReadOnlyList<RegisteredTask> Registered, IReadOnlyList<TaskHeartbeat>? Heartbeats, DatabasePing? Ping,
    MailHealth Mail, bool DictationKey, DictationWithoutKey? Dictation, bool TaskHasOwnConnection, string? AzureLink, int SlowDatabaseMs)
{
    /// <summary>Umbral provisional de R6 si falta el ajuste <c>Plataforma:UmbralBaseLentaMs</c>: se ajusta tras una semana de datos reales.</summary>
    public const int DefaultSlowDatabaseMs = 1000;

    /// <summary>Las nueve tareas en su orden fijo, con su fila si la tiene y si corre en este proceso.</summary>
    public IReadOnlyList<(BackgroundTask Task, bool Registered, TaskHeartbeat? Row)> Lines =>
        Enum.GetValues<BackgroundTask>().Select(task => (task, Registered.Any(r => r.Task == task), Heartbeats?.FirstOrDefault(b => b.Task == task))).ToList();

    /// <summary>Lo que no se ha podido comprobar porque falló su lectura: nunca se da por cumplido.</summary>
    public IReadOnlyList<string> Unchecked
    {
        get
        {
            var list = new List<string>();
            if (Heartbeats is null)
            {
                list.Add("No se han podido comprobar las reglas R1 a R4 (tareas sin latido, sin vuelta en su franja, sin identidad propia o con error): no se ha podido cargar el latido de las tareas. Vuelve a intentarlo.");
            }

            if (!DictationKey && Dictation is null)
            {
                list.Add("No se ha podido comprobar la regla R5 (dictado sin clave): no se han podido cargar los módulos de los centros. Vuelve a intentarlo.");
            }

            return list;
        }
    }

    /// <summary>Las recomendaciones que saltan, en el orden fijo de las reglas (R1 a R6) y, dentro de cada una, en el de las tareas.</summary>
    public IReadOnlyList<OperationFinding> Findings
    {
        get
        {
            var findings = new List<OperationFinding>();
            if (Heartbeats is { } heartbeats)
            {
                var rows = Registered.Select(task => (Task: task, Row: heartbeats.FirstOrDefault(b => b.Task == task.Task))).ToList();
                foreach (var (task, row) in rows.Where(r => OperationRules.WithoutHeartbeat(r.Task, r.Row, StartedAt, Now)))
                {
                    findings.Add(new("R1", (row is null
                        ? $"«{OperationRules.Name(task.Task)}» no ha dado ninguna vuelta desde que arrancó la aplicación; tendría que dar una {OperationRules.Every(task.Interval)}."
                        : $"«{OperationRules.Name(task.Task)}» no da ninguna vuelta desde el {OperationRules.Moment(row.LastRunAt)}; tendría que dar una {OperationRules.Every(task.Interval)}.")
                        + " Comprueba que «Siempre activo» está encendido en la Web App.", FindingLink.Azure));
                }

                foreach (var (task, row) in rows)
                {
                    if (OperationRules.MissedWindow(task, row, StartedAt, Now) is { } day)
                    {
                        var when = day == DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(Now, CenterTime.Madrid).DateTime) ? "hoy" : "ayer";
                        findings.Add(new("R2", task.Task == BackgroundTask.Reminder
                            ? $"No consta ninguna vuelta correcta del recordatorio de cita en la franja de {when} (de 10:00 a 18:59, hora de Madrid). Sin ella no salen los recordatorios de las citas del día siguiente, y no queda ningún error a la vista. Comprueba que «Siempre activo» está encendido en la Web App."
                            : $"No consta ninguna vuelta correcta de los avisos de citas externas en la franja de {when} (de 10:00 a 18:59, hora de Madrid). Sin ella no salen los avisos de ese día, y no queda ningún error a la vista. Comprueba que «Siempre activo» está encendido en la Web App.",
                            FindingLink.Azure));
                    }
                }

                foreach (var (task, _) in rows.Where(r => r.Row?.State == TaskRunState.NoIdentity))
                {
                    findings.Add(new("R3", $"«{OperationRules.Name(task.Task)}» no hace nada: su conexión a la base de datos no es del rol «residapp_tareas». " + (TaskHasOwnConnection
                        ? "Dale ese rol a su usuario de la base (database/seguridad/crear_usuario_tarea_azure.sql)."
                        : "Falta la cadena de conexión «ResidAppTareas» en la Web App."), FindingLink.Azure));
                }

                foreach (var (task, row) in rows.Where(r => r.Row?.State == TaskRunState.Failed))
                {
                    findings.Add(new("R4", $"La última vuelta de «{OperationRules.Name(task.Task)}» terminó con un error ({row!.ExceptionType}). {OperationRules.Explanation(row.ExceptionType)}",
                        FindingLink.Azure));
                }
            }

            if (!DictationKey && Dictation is { } dictation && (dictation.ByDevelopmentSetting || dictation.Centers.Count > 0))
            {
                findings.Add(dictation.ByDevelopmentSetting
                    ? new("R5", "Falta la clave global del dictado (ajuste «IA__Mistral__ApiKey») y el ajuste de desarrollo «Modulos__ActivarTodos» da el dictado por activo en todos los centros de esta base que no tienen ningún cambio registrado en Plataforma. Pon la clave o quita ese ajuste.", FindingLink.Azure)
                    : new("R5", $"Falta la clave global del dictado (ajuste «IA__Mistral__ApiKey») y el módulo está activo en {string.Join(", ", dictation.Centers.Select(c => $"«{c}»"))}. Pon la clave o apaga el módulo en esos centros.", FindingLink.Centers));
            }

            if (Ping is null)
            {
                findings.Add(new("R6", "La base de datos no ha respondido a una consulta mínima. Mira su estado en el panel de Azure.", FindingLink.Azure));
            }
            else if (Ping.Milliseconds > SlowDatabaseMs)
            {
                findings.Add(new("R6", $"La base de datos ha tardado {Ping.Milliseconds} ms en una consulta mínima (el umbral provisional es de {SlowDatabaseMs} ms). Mira su rendimiento en el panel de Azure.", FindingLink.Azure));
            }

            return findings;
        }
    }
}

/// <summary>Las reglas deterministas de «Operación técnica» (especificación de dashboards, decisión 7) y sus textos fijos. Sin IA. Un test por regla.</summary>
public static class OperationRules
{
    /// <summary>Cuántos intervalos sin vuelta hacen saltar R1 («más de 3 veces su intervalo»); también lo que la franja de hoy tarda en contar para R2.</summary>
    public const int MissedIntervals = 3;

    /// <summary>
    /// R1. Pasan más de 3 intervalos desde la última vuelta. Una tarea apagada por configuración desde este arranque no cuenta; sin ninguna vuelta anotada, se cuenta desde el
    /// arranque, más su espera inicial.
    /// </summary>
    public static bool WithoutHeartbeat(RegisteredTask task, TaskHeartbeat? row, DateTimeOffset start, DateTimeOffset now)
    {
        if (OffSinceStart(row, start))
        {
            return false;
        }

        var limit = task.Interval * MissedIntervals;
        return row is null ? now - start > limit + task.StartDelay : now - row.LastRunAt > limit;
    }

    /// <summary>
    /// R2. La franja que ya tendría que tener alguna vuelta correcta: la de hoy, cuando lleva abierta 3 intervalos, y si no, la de ayer (hora de Madrid). Devuelve su día si no consta
    /// ninguna vuelta correcta dentro de ella. Solo el recordatorio y los avisos externos; apagados desde este arranque, no cuentan. Tras el primer despliegue con latido avisa hasta
    /// la primera franja completa, porque antes no había nada anotado («no consta»).
    /// </summary>
    public static DateOnly? MissedWindow(RegisteredTask task, TaskHeartbeat? row, DateTimeOffset start, DateTimeOffset now)
    {
        if (!TaskRuns.HasWindow(task.Task) || OffSinceStart(row, start))
        {
            return null;
        }

        var madrid = TimeZoneInfo.ConvertTime(now, CenterTime.Madrid);
        var today = DateOnly.FromDateTime(madrid.DateTime);
        var day = madrid.TimeOfDay >= TimeSpan.FromHours(ReminderService.WindowStartHour) + task.Interval * MissedIntervals ? today : today.AddDays(-1);
        DateOnly? last = row?.LastSuccessInWindowAt is { } at ? DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, CenterTime.Madrid).DateTime) : null;
        return last >= day ? null : day;
    }

    /// <summary>La fila dice «apagada» y se anotó en este arranque (la base guarda segundos enteros, así que se compara con el arranque sin fracción de segundo).</summary>
    public static bool OffSinceStart(TaskHeartbeat? row, DateTimeOffset start) =>
        row is { State: TaskRunState.Off } && row.LastRunAt >= start.AddTicks(-(start.UtcTicks % TimeSpan.TicksPerSecond));

    /// <summary>R4: qué hacer según el tipo de la excepción, que ya llega filtrado. Texto fijo.</summary>
    public static string Explanation(string? type) => type switch
    {
        "SqlException" => "Es un error de la base de datos: mira su estado en el panel de Azure.",
        "TimeoutException" => "Se agotó el tiempo de espera: mira en el panel de Azure si la base de datos o el correo van lentos.",
        "HttpRequestException" => "Falló la conexión con el servicio de correo: mira Azure Communication Services en el panel de Azure.",
        "RequestFailedException" => "El servicio de correo de Azure rechazó la petición: mira Azure Communication Services en el panel de Azure.",
        "IOException" or "UnauthorizedAccessException" or "DirectoryNotFoundException" or "FileNotFoundException" =>
            "No se ha podido leer o escribir en el disco del servidor, donde están los documentos de CJ: mira el almacenamiento de la Web App.",
        _ => "Busca ese tipo de error en el registro técnico de la Web App, a la hora de la última vuelta.",
    };

    public static string Name(BackgroundTask task) => task switch
    {
        BackgroundTask.ChangeNotice => "Aviso de cambio de cita",
        BackgroundTask.Reminder => "Recordatorio de cita",
        BackgroundTask.ExternalNotice => "Avisos de citas externas",
        BackgroundTask.UnresolvedNotice => "Cierre de avisos sin resolver",
        BackgroundTask.EmailLogPurge => "Purga del registro de correos",
        BackgroundTask.AccessCodePurge => "Purga de códigos de acceso",
        BackgroundTask.CjAnswersNotice => "Aviso de respuestas de CJ",
        BackgroundTask.CjNotesNotice => "Aviso de notas a CJ",
        BackgroundTask.SessionClose => "Cierre de sesiones terminadas",
        _ => throw new ArgumentOutOfRangeException(nameof(task)),
    };

    public static string State(TaskRunState state) => state switch
    {
        TaskRunState.Succeeded => "Correcta",
        TaskRunState.Failed => "Error",
        TaskRunState.Off => "Apagada por configuración",
        TaskRunState.NoIdentity => "Sin identidad propia",
        _ => throw new ArgumentOutOfRangeException(nameof(state)),
    };

    /// <summary>El correo, sin ningún valor. Apagado no es una alarma (lectura del DPO, apartado 6).</summary>
    public static string Mail(MailHealth mail) => mail switch
    {
        { Operative: true } => "Activo, con cadena de conexión.",
        { Switched: false, ConnectionString: true } => "Apagado (ajuste «Correo__Activo»), con cadena de conexión.",
        { Switched: false } => "Apagado (ajuste «Correo__Activo»), sin cadena de conexión.",
        { ConnectionString: false } => "Encendido, pero no sale ningún correo: falta la cadena de conexión.",
        _ => "Encendido, pero no sale ningún correo: falta algún ajuste obligatorio (remitente, dirección de la aplicación, idioma o direcciones permitidas).",
    };

    /// <summary>«cada minuto», «cada 10 minutos», «cada 24 horas».</summary>
    public static string Every(TimeSpan interval) => interval.TotalMinutes switch
    {
        1 => "cada minuto",
        < 60 => $"cada {interval.TotalMinutes.ToString("0", CultureInfo.InvariantCulture)} minutos",
        60 => "cada hora",
        _ => $"cada {interval.TotalHours.ToString("0", CultureInfo.InvariantCulture)} horas",
    };

    /// <summary>Un instante con la hora del centro de la petición (Plataforma: la de Madrid), como «22/12/2026 a las 10:15».</summary>
    public static string Moment(DateTimeOffset at) => CenterTime.Local(at).ToString("dd/MM/yyyy 'a las' HH:mm", CultureInfo.InvariantCulture);
}
