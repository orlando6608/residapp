using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Application.UseCases;
using ResidApp.Infrastructure.Correo;
using ResidApp.Web.Correo;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>
/// «Operación técnica» de Plataforma sin servidor: las reglas R1 a R6 (un test por regla, especificación de dashboards, decisión 7), la franja de 10:00 a 18:59 de Madrid y el latido
/// que anotan las tareas (script 0143). Las tareas dan una vuelta cada 10 ms en vez de cada minuto o cada día; sin base de datos ni envíos.
/// </summary>
public class PlataformaOperacionTests
{
    private static readonly TimeSpan Round = TimeSpan.FromMilliseconds(10);

    // Martes 22 de diciembre de 2026 a las 12:00 de Madrid (invierno, UTC+1): dentro de la franja de hoy.
    private static readonly DateTimeOffset Noon = new(2026, 12, 22, 11, 0, 0, TimeSpan.Zero);

    private static readonly RegisteredTask Reminder = new(BackgroundTask.Reminder, ReminderWorker.Interval, TimeSpan.Zero);
    private static readonly RegisteredTask External = new(BackgroundTask.ExternalNotice, ExternalNoticeWorker.Interval, TimeSpan.Zero);
    private static readonly RegisteredTask ChangeNotice = new(BackgroundTask.ChangeNotice, ChangeNoticeWorker.Interval, TimeSpan.Zero);
    private static readonly RegisteredTask Purge = new(BackgroundTask.EmailLogPurge, EmailLogPurgeWorker.Interval, EmailLogPurgeWorker.StartDelay);

    private static TaskHeartbeat Row(
        BackgroundTask task, TaskRunState state, DateTimeOffset at, DateTimeOffset? success = null, string? type = null, DateTimeOffset? inWindow = null) =>
        new(task, state, at, success, state == TaskRunState.Off ? null : 5, type, inWindow);

    /// <summary>Un panel en el que todo está en orden salvo lo que cambie cada prueba.</summary>
    private static PlatformOperationsViewModel Model(
        IReadOnlyList<RegisteredTask>? registered = null, IReadOnlyList<TaskHeartbeat>? heartbeats = null, DateTimeOffset? now = null, DateTimeOffset? start = null,
        int? ping = 3, bool key = true, DictationWithoutKey? dictation = null, bool ownConnection = true, bool unreadHeartbeats = false, bool unreadDictation = false) =>
        new(now ?? Noon, start ?? (now ?? Noon).AddHours(-1), "0.5.0", registered ?? [], unreadHeartbeats ? null : heartbeats ?? [], ping is { } ms ? new DatabasePing(ms) : null,
            new MailHealth(false, false, false), key, unreadDictation ? null : dictation ?? new DictationWithoutKey(false, []), ownConnection, null,
            PlatformOperationsViewModel.DefaultSlowDatabaseMs);

    private static List<string> Rules(PlatformOperationsViewModel model) => model.Findings.Select(f => f.Rule).ToList();

    private static string Text(PlatformOperationsViewModel model, string rule) => Assert.Single(model.Findings, f => f.Rule == rule).Text;

    // ---- La franja ----

    [Theory]
    [InlineData("2026-12-22T08:59:59Z", false)] // 09:59:59 de Madrid en invierno
    [InlineData("2026-12-22T09:00:00Z", true)]
    [InlineData("2026-12-22T17:59:59Z", true)] // 18:59:59
    [InlineData("2026-12-22T18:00:00Z", false)] // 19:00
    [InlineData("2026-07-01T08:00:00Z", true)] // 10:00 de Madrid en verano (UTC+2)
    [InlineData("2026-07-01T17:00:00Z", false)] // 19:00 en verano
    public void LaFranja_EsDe10A1859_HoraDeMadrid(string instant, bool inside)
    {
        var at = DateTimeOffset.Parse(instant, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(inside, TaskRuns.InWindow(BackgroundTask.Reminder, at));
        Assert.Equal(inside, TaskRuns.InWindow(BackgroundTask.ExternalNotice, at));
        Assert.False(TaskRuns.InWindow(BackgroundTask.ChangeNotice, at));
        Assert.False(TaskRuns.InWindow(BackgroundTask.EmailLogPurge, at));
    }

    // ---- R1 ----

    [Fact]
    public void R1_SaltaConMasDeTresIntervalosSinVuelta_YNoConMenos()
    {
        var late = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Succeeded, Noon.AddMinutes(-3).AddSeconds(-1), Noon.AddMinutes(-3))]);
        var fine = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Succeeded, Noon.AddMinutes(-3), Noon.AddMinutes(-3))]);

        Assert.Equal(["R1"], Rules(late));
        Assert.Equal(
            "«Aviso de cambio de cita» no da ninguna vuelta desde el 22/12/2026 a las 11:56; tendría que dar una cada minuto. Comprueba que «Siempre activo» está encendido en la Web App.",
            Text(late, "R1"));
        Assert.Empty(fine.Findings);
    }

    [Fact]
    public void R1_NoCuentaLaTareaApagadaDesdeEsteArranque_PeroSiUnaApagadaDeAntes()
    {
        // La base guarda segundos enteros: lo anotado medio segundo después de arrancar se lee como anterior al arranque.
        var start = Noon.AddHours(-2).AddMilliseconds(700);
        var thisStart = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Off, Noon.AddHours(-2))], start: start);
        var before = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Off, Noon.AddDays(-1))], start: start);

        Assert.Empty(thisStart.Findings);
        Assert.Equal(["R1"], Rules(before));
    }

    [Fact]
    public void R1_SinNingunaVuelta_CuentaDesdeElArranqueMasSuEspera_YNoMiraLasTareasDeOtroEntorno()
    {
        var limit = EmailLogPurgeWorker.Interval * 3 + EmailLogPurgeWorker.StartDelay;
        Assert.Empty(Model([Purge], [], start: Noon - limit).Findings);
        var late = Model([Purge], [], start: Noon - limit - TimeSpan.FromSeconds(1));
        Assert.Equal(["R1"], Rules(late));
        Assert.Equal(
            "«Purga del registro de correos» no ha dado ninguna vuelta desde que arrancó la aplicación; tendría que dar una cada 24 horas. Comprueba que «Siempre activo» está encendido en la Web App.",
            Text(late, "R1"));

        // Una tarea que no corre en este proceso no salta aunque su fila (de otro despliegue) sea vieja.
        Assert.Empty(Model([], [Row(BackgroundTask.EmailLogPurge, TaskRunState.Succeeded, Noon.AddDays(-30), Noon.AddDays(-30))]).Findings);
    }

    [Fact]
    public void R1_ElCierreDeAvisosSinResolver_SaltaPasadosTresIntervalosDe10Minutos()
    {
        var unresolved = new RegisteredTask(BackgroundTask.UnresolvedNotice, UnresolvedNoticeWorker.Interval, UnresolvedNoticeWorker.StartDelay);
        Assert.Empty(Model([unresolved], [Row(BackgroundTask.UnresolvedNotice, TaskRunState.Succeeded, Noon.AddMinutes(-30), Noon.AddMinutes(-30))]).Findings);

        var late = Model([unresolved], [Row(BackgroundTask.UnresolvedNotice, TaskRunState.Succeeded, Noon.AddMinutes(-31), Noon.AddMinutes(-31))]);
        Assert.Equal(
            "«Cierre de avisos sin resolver» no da ninguna vuelta desde el 22/12/2026 a las 11:29; tendría que dar una cada 10 minutos. Comprueba que «Siempre activo» está encendido en la Web App.",
            Text(late, "R1"));
    }

    // ---- R2 ----

    [Fact]
    public void R2_SaltaSiNoConstaVueltaCorrectaEnLaFranjaDeHoy_UnaVezAbiertaTresIntervalos()
    {
        var yesterday = new DateTimeOffset(2026, 12, 21, 17, 0, 0, TimeSpan.Zero); // las 18:00 de ayer
        TaskHeartbeat Beat(DateTimeOffset now) => Row(BackgroundTask.Reminder, TaskRunState.Succeeded, now.AddSeconds(-20), now.AddSeconds(-20), inWindow: yesterday);

        var today = Model([Reminder], [Beat(Noon)]);
        Assert.Equal(["R2"], Rules(today));
        Assert.Equal(
            "No consta ninguna vuelta correcta del recordatorio de cita en la franja de hoy (de 10:00 a 18:59, hora de Madrid). Sin ella no salen los recordatorios de las citas del día siguiente, y no queda ningún error a la vista. Comprueba que «Siempre activo» está encendido en la Web App.",
            Text(today, "R2"));

        // A las 10:02 la franja de hoy aún no cuenta: manda la de ayer, que sí tuvo vuelta.
        var opening = new DateTimeOffset(2026, 12, 22, 9, 2, 0, TimeSpan.Zero);
        Assert.Empty(Model([Reminder], [Beat(opening)], now: opening).Findings);
        var counted = opening.AddMinutes(1);
        Assert.Equal(["R2"], Rules(Model([Reminder], [Beat(counted)], now: counted)));
    }

    [Fact]
    public void R2_AntesDeLaFranja_MiraLaDeAyer_YTambienVigilaLosAvisosExternos()
    {
        var morning = new DateTimeOffset(2026, 12, 22, 7, 0, 0, TimeSpan.Zero); // las 08:00
        var twoDaysAgo = new DateTimeOffset(2026, 12, 20, 12, 0, 0, TimeSpan.Zero);
        var model = Model([Reminder, External], [
            Row(BackgroundTask.Reminder, TaskRunState.Succeeded, morning.AddSeconds(-20), morning.AddSeconds(-20), inWindow: twoDaysAgo),
            Row(BackgroundTask.ExternalNotice, TaskRunState.Succeeded, morning.AddSeconds(-20), morning.AddSeconds(-20)),
        ], now: morning);

        Assert.Equal(["R2", "R2"], Rules(model));
        Assert.StartsWith("No consta ninguna vuelta correcta del recordatorio de cita en la franja de ayer", model.Findings[0].Text);
        Assert.StartsWith("No consta ninguna vuelta correcta de los avisos de citas externas en la franja de ayer", model.Findings[1].Text);
        Assert.Contains("Sin ella no salen los avisos de ese día", model.Findings[1].Text);
    }

    [Fact]
    public void R2_NoCuentaConLaTareaApagadaDesdeEsteArranque_NiEnLasTareasSinFranja()
    {
        Assert.Empty(Model([Reminder], [Row(BackgroundTask.Reminder, TaskRunState.Off, Noon.AddMinutes(-30))]).Findings);
        Assert.Empty(Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Succeeded, Noon.AddSeconds(-20), Noon.AddSeconds(-20))]).Findings);
    }

    [Theory]
    [InlineData("2026-12-22T18:30:00Z", "2026-12-22T14:00:00Z", null)] // las 19:30, ya cerrada la franja de hoy, que tuvo vuelta
    [InlineData("2026-12-22T18:30:00Z", "2026-12-21T14:00:00Z", "hoy")] // las 19:30, sin vuelta hoy
    [InlineData("2026-12-22T09:30:00Z", "2026-12-21T14:00:00Z", "hoy")] // las 10:30 de Madrid aunque en UTC sean las 9:30: la de hoy ya cuenta
    [InlineData("2026-07-01T08:05:00Z", "2026-06-30T12:00:00Z", "hoy")] // las 10:05 en verano (UTC+2)
    [InlineData("2026-12-22T23:30:00Z", "2026-12-21T14:00:00Z", "ayer")] // las 0:30 del 23 en Madrid, aún día 22 en UTC: «ayer» es el 22
    [InlineData("2026-12-22T23:30:00Z", "2026-12-22T14:00:00Z", null)]
    public void R2_MiraElDiaYLaHoraDeMadrid_NoLosDeUtc(string now, string lastInWindow, string? when)
    {
        var at = DateTimeOffset.Parse(now, System.Globalization.CultureInfo.InvariantCulture);
        var model = Model([Reminder], [
            Row(BackgroundTask.Reminder, TaskRunState.Succeeded, at.AddSeconds(-20), at.AddSeconds(-20),
                inWindow: DateTimeOffset.Parse(lastInWindow, System.Globalization.CultureInfo.InvariantCulture)),
        ], now: at);

        if (when is null)
        {
            Assert.Empty(model.Findings);
        }
        else
        {
            Assert.StartsWith($"No consta ninguna vuelta correcta del recordatorio de cita en la franja de {when} (", Text(model, "R2"));
        }
    }

    [Fact]
    public void R2_SinNingunaFilaDelRecordatorio_NoConstaNingunaVuelta_TambienRecienArrancada()
    {
        // Sin fila no hay nada anotado: salta aunque la aplicación lleve un minuto (la falsa alarma del primer despliegue que explica la especificación).
        Assert.Equal(["R2"], Rules(Model([Reminder], [], start: Noon.AddMinutes(-1))));
        Assert.Equal(["R1", "R2"], Rules(Model([Reminder], [])));
    }

    // ---- R3 ----

    [Theory]
    [InlineData(true, "Dale ese rol a su usuario de la base (database/seguridad/crear_usuario_tarea_azure.sql).")]
    [InlineData(false, "Falta la cadena de conexión «ResidAppTareas» en la Web App.")]
    public void R3_UnaTareaSinIdentidadPropia_DiceQueFalta(bool ownConnection, string advice)
    {
        var model = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.NoIdentity, Noon.AddSeconds(-20))], ownConnection: ownConnection);

        Assert.Equal(["R3"], Rules(model));
        Assert.Equal($"«Aviso de cambio de cita» no hace nada: su conexión a la base de datos no es del rol «residapp_tareas». {advice}", Text(model, "R3"));
    }

    // ---- R4 ----

    [Theory]
    [InlineData("SqlException", "Es un error de la base de datos: mira su estado en el panel de Azure.")]
    [InlineData("TimeoutException", "Se agotó el tiempo de espera: mira en el panel de Azure si la base de datos o el correo van lentos.")]
    [InlineData("HttpRequestException", "Falló la conexión con el servicio de correo: mira Azure Communication Services en el panel de Azure.")]
    [InlineData("RequestFailedException", "El servicio de correo de Azure rechazó la petición: mira Azure Communication Services en el panel de Azure.")]
    [InlineData("IOException", "No se ha podido leer o escribir en el disco del servidor, donde están los documentos de CJ: mira el almacenamiento de la Web App.")]
    [InlineData("UnauthorizedAccessException", "No se ha podido leer o escribir en el disco del servidor, donde están los documentos de CJ: mira el almacenamiento de la Web App.")]
    [InlineData("DirectoryNotFoundException", "No se ha podido leer o escribir en el disco del servidor, donde están los documentos de CJ: mira el almacenamiento de la Web App.")]
    [InlineData("FileNotFoundException", "No se ha podido leer o escribir en el disco del servidor, donde están los documentos de CJ: mira el almacenamiento de la Web App.")]
    [InlineData("NullReferenceException", "Busca ese tipo de error en el registro técnico de la Web App, a la hora de la última vuelta.")]
    [InlineData(TaskRuns.OmittedType, "Busca ese tipo de error en el registro técnico de la Web App, a la hora de la última vuelta.")]
    public void R4_LaUltimaVueltaConError_DaUnaExplicacionFijaPorTipo(string type, string explanation)
    {
        var model = Model([ChangeNotice], [Row(BackgroundTask.ChangeNotice, TaskRunState.Failed, Noon.AddSeconds(-20), type: type)]);

        Assert.Equal(["R4"], Rules(model));
        Assert.Equal($"La última vuelta de «Aviso de cambio de cita» terminó con un error ({type}). {explanation}", Text(model, "R4"));
    }

    // ---- R5 ----

    [Fact]
    public void R5_SinClave_DiceEnQueCentrosEstaActivoElDictado_ONadaSiEstaLaClave()
    {
        var centers = Model(key: false, dictation: new DictationWithoutKey(false, ["Residencia Alba", "Residencia Brisa"]));
        Assert.Equal(["R5"], Rules(centers));
        Assert.Equal(
            "Falta la clave global del dictado (ajuste «IA__Mistral__ApiKey») y el módulo está activo en «Residencia Alba», «Residencia Brisa». Pon la clave o apaga el módulo en esos centros.",
            Text(centers, "R5"));
        Assert.Equal(FindingLink.Centers, centers.Findings[0].Link);

        var all = Model(key: false, dictation: new DictationWithoutKey(true, []));
        Assert.Contains("«Modulos__ActivarTodos» da el dictado por activo en todos los centros de esta base", Text(all, "R5"));

        Assert.Empty(Model(key: false, dictation: new DictationWithoutKey(false, [])).Findings);
        Assert.Empty(Model(key: true, unreadDictation: true).Findings);
        Assert.Empty(Model(key: true, unreadDictation: true).Unchecked);
    }

    // ---- R6 ----

    [Fact]
    public void R6_SaltaPorEncimaDelUmbral_OSiLaBaseNoResponde()
    {
        Assert.Empty(Model(ping: PlatformOperationsViewModel.DefaultSlowDatabaseMs).Findings);
        var slow = Model(ping: PlatformOperationsViewModel.DefaultSlowDatabaseMs + 1);
        Assert.Equal(
            "La base de datos ha tardado 1001 ms en una consulta mínima (el umbral provisional es de 1000 ms). Mira su rendimiento en el panel de Azure.", Text(slow, "R6"));
        Assert.Equal("La base de datos no ha respondido a una consulta mínima. Mira su estado en el panel de Azure.", Text(Model(ping: null), "R6"));
    }

    // ---- Correo ----

    [Theory]
    [InlineData(true, true, true, "Activo, con cadena de conexión.")]
    [InlineData(false, false, true, "Apagado (ajuste «Correo__Activo»), con cadena de conexión.")]
    [InlineData(false, false, false, "Apagado (ajuste «Correo__Activo»), sin cadena de conexión.")]
    [InlineData(true, false, false, "Encendido, pero no sale ningún correo: falta la cadena de conexión.")]
    [InlineData(true, false, true, "Encendido, pero no sale ningún correo: falta algún ajuste obligatorio (remitente, dirección de la aplicación, idioma o direcciones permitidas).")]
    public void ElCorreo_DiceSiEstaEncendidoYSiSale_SinEnsenarNingunValor(bool switched, bool operative, bool connectionString, string text)
    {
        Assert.Equal(text, OperationRules.Mail(new MailHealth(switched, operative, connectionString)));
    }

    [Fact]
    public void ElEstadoDelCorreo_SaleDeLaConfiguracion()
    {
        Assert.Equal(new MailHealth(false, false, false), MailHealth.Of(new CorreoOptions()));
        var operative = new CorreoOptions { Activo = true, CadenaConexion = "endpoint=x", UrlBase = "https://dev.example.test", DireccionesPermitidas = ["permitida@example.test"] };
        Assert.Equal(new MailHealth(true, true, true), MailHealth.Of(operative));
        operative.DireccionesPermitidas = [];
        Assert.Equal(new MailHealth(true, false, true), MailHealth.Of(operative));
    }

    // ---- Orden y lecturas que fallan ----

    [Fact]
    public void LasReglas_VanEnOrdenFijo_NoPorGravedad()
    {
        var model = Model([ChangeNotice, Reminder, External, Purge], [
            Row(BackgroundTask.ExternalNotice, TaskRunState.Failed, Noon.AddSeconds(-20), type: "SqlException", inWindow: Noon.AddMinutes(-5)),
            Row(BackgroundTask.Reminder, TaskRunState.NoIdentity, Noon.AddSeconds(-20)),
            Row(BackgroundTask.ChangeNotice, TaskRunState.Succeeded, Noon.AddHours(-1), Noon.AddHours(-1)),
        ], start: Noon.AddDays(-5), ping: null, key: false, dictation: new DictationWithoutKey(true, []));

        Assert.Equal(["R1", "R1", "R2", "R3", "R4", "R5", "R6"], Rules(model));
        Assert.Contains("«Aviso de cambio de cita»", model.Findings[0].Text);
        Assert.Contains("«Purga del registro de correos»", model.Findings[1].Text);
    }

    [Fact]
    public void SiNoSePuedeLeerElLatido_R1aR4NoSeDanPorCumplidas_YLoDemasSigue()
    {
        var model = Model([ChangeNotice], unreadHeartbeats: true, ping: null, key: false, unreadDictation: true, start: Noon.AddDays(-5));

        Assert.Equal(["R6"], Rules(model));
        Assert.Equal(
            [
                "No se han podido comprobar las reglas R1 a R4 (tareas sin latido, sin vuelta en su franja, sin identidad propia o con error): no se ha podido cargar el latido de las tareas. Vuelve a intentarlo.",
                "No se ha podido comprobar la regla R5 (dictado sin clave): no se han podido cargar los módulos de los centros. Vuelve a intentarlo.",
            ],
            model.Unchecked);
    }

    // ---- El latido que anotan las tareas ----

    [Fact]
    public async Task ElLatido_SoloGuardaElNombreDeLaClase_YLaFranjaSoloEnSusDosTareas()
    {
        var writer = new CapturingWriter();
        var recorder = new TaskHeartbeatRecorder(writer, new ManualClock(Noon), NullLogger<TaskHeartbeatRecorder>.Instance);

        await recorder.SucceededAsync(BackgroundTask.Reminder, recorder.Start(), default);
        await recorder.SucceededAsync(BackgroundTask.EmailLogPurge, recorder.Start(), default);
        await recorder.FailedAsync(BackgroundTask.Reminder, recorder.Start(), new InvalidOperationException("persona.ficticia@example.test"), default);

        Assert.Equal(
            [
                (BackgroundTask.Reminder, TaskRunState.Succeeded, Noon, (string?)null, true),
                (BackgroundTask.EmailLogPurge, TaskRunState.Succeeded, Noon, null, false),
                (BackgroundTask.Reminder, TaskRunState.Failed, Noon, "InvalidOperationException", false),
            ],
            writer.Runs.Select(r => (r.Task, r.State, r.At, r.ExceptionType, r.InWindow)));
        Assert.All(writer.Runs, r => Assert.True(r.DurationMs >= 0));
    }

    [Theory]
    [InlineData("2026-12-22T08:59:59.5Z", false)] // empieza a las 9:59:59.5 de Madrid y acaba a las 10:00:00.5: aún no enviaba
    [InlineData("2026-12-22T17:59:59.5Z", true)] // empieza a las 18:59:59.5 y acaba a las 19:00:00.5: envió
    public async Task LaFranja_SeMiraConElComienzoDeLaVuelta_NoConSuFinal(string begin, bool inWindow)
    {
        var clock = new ManualClock(DateTimeOffset.Parse(begin, System.Globalization.CultureInfo.InvariantCulture));
        var writer = new CapturingWriter();
        var recorder = new TaskHeartbeatRecorder(writer, clock, NullLogger<TaskHeartbeatRecorder>.Instance);

        var started = recorder.Start();
        clock.Now += TimeSpan.FromSeconds(1);
        await recorder.SucceededAsync(BackgroundTask.Reminder, started, default);

        var run = Assert.Single(writer.Runs);
        Assert.Equal((clock.Now, (int?)1000, inWindow), (run.At, run.DurationMs, run.InWindow));
    }

    public static TheoryData<BackgroundTask, TaskRunState> EveryTask => new()
    {
        // Con el correo apagado (lo que trae la configuración por defecto), las cinco de correo; sin el rol de las tareas, las cuatro de la base.
        { BackgroundTask.ChangeNotice, TaskRunState.Off },
        { BackgroundTask.Reminder, TaskRunState.Off },
        { BackgroundTask.ExternalNotice, TaskRunState.Off },
        { BackgroundTask.UnresolvedNotice, TaskRunState.NoIdentity },
        { BackgroundTask.EmailLogPurge, TaskRunState.NoIdentity },
        { BackgroundTask.AccessCodePurge, TaskRunState.NoIdentity },
        { BackgroundTask.CjAnswersNotice, TaskRunState.Off },
        { BackgroundTask.CjNotesNotice, TaskRunState.Off },
        { BackgroundTask.SessionClose, TaskRunState.NoIdentity },
    };

    [Theory]
    [MemberData(nameof(EveryTask))]
    public async Task CadaTarea_AnotaSuLatidoConSuPropioCodigo(BackgroundTask task, TaskRunState state)
    {
        var writer = new CapturingWriter();
        await using (var run = await StartAsync(task, writer, new CorreoOptions(), new ConfigurationBuilder().Build()))
        {
            await WaitUntilAsync(() => writer.Runs.Count >= 1, "su primera vuelta");
        }

        Assert.Equal((task, state), (writer.Runs[0].Task, writer.Runs[0].State));
        Assert.All(writer.Runs, r => Assert.Equal(task, r.Task));
    }

    [Theory]
    [InlineData("ChangeNoticeWorker.cs", BackgroundTask.ChangeNotice)]
    [InlineData("ReminderWorker.cs", BackgroundTask.Reminder)]
    [InlineData("ExternalNoticeWorker.cs", BackgroundTask.ExternalNotice)]
    [InlineData("UnresolvedNoticeWorker.cs", BackgroundTask.UnresolvedNotice)]
    [InlineData("EmailLogPurgeWorker.cs", BackgroundTask.EmailLogPurge)]
    [InlineData("AccessCodePurgeWorker.cs", BackgroundTask.AccessCodePurge)]
    [InlineData("AvisoRespuestasCjWorker.cs", BackgroundTask.CjAnswersNotice)]
    [InlineData("AvisoNotasCjWorker.cs", BackgroundTask.CjNotesNotice)]
    [InlineData("SessionCloseWorker.cs", BackgroundTask.SessionClose)]
    public void CadaTarea_AnotaCorrectaYErrorConSuPropioCodigo(string file, BackgroundTask task)
    {
        // La vuelta correcta y la que falla no se pueden provocar aquí en todas sin base ni correo: se lee el código de la tarea.
        var source = File.ReadAllText(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Correo", file));
        var calls = Regex.Matches(source, @"beats\.(\w+)Async\(BackgroundTask\.(\w+)").Select(m => (Call: m.Groups[1].Value, Task: m.Groups[2].Value)).ToList();

        Assert.Contains(calls, c => c.Call == "Succeeded");
        Assert.Contains(calls, c => c.Call == "Failed");
        Assert.All(calls, c => Assert.Equal(task.ToString(), c.Task));
        Assert.Equal(calls.Count, Regex.Matches(source, @"BackgroundTask\.").Count);
    }

    [Theory]
    [InlineData(BackgroundTask.CjAnswersNotice, "PendientesCj:AvisarA")]
    [InlineData(BackgroundTask.CjNotesNotice, "PendientesCj:AvisarACj")]
    public async Task UnAvisoDeCj_ConLaDireccionFueraDeLasPermitidas_AnotaApagadaUnaSolaVez(BackgroundTask task, string setting)
    {
        var writer = new CapturingWriter();
        var mail = new CorreoOptions { Activo = true, CadenaConexion = "endpoint=x", UrlBase = "https://dev.example.test", DireccionesPermitidas = ["permitida@example.test"] };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { [setting] = "cj.ficticio@example.test" }).Build();
        await using (var run = await StartAsync(task, writer, mail, configuration))
        {
            await WaitUntilAsync(() => writer.Runs.Count == 1, "la tarea apagada anotada");
            await Task.Delay(200); // unas veinte vueltas más
        }

        Assert.Equal([(task, TaskRunState.Off)], writer.Runs.Select(r => (r.Task, r.State)));
        Assert.Equal(1, writer.Attempts);
    }

    public static TheoryData<BackgroundTask> AllTasks
    {
        get
        {
            var data = new TheoryData<BackgroundTask>();
            foreach (var task in Enum.GetValues<BackgroundTask>())
            {
                data.Add(task);
            }

            return data;
        }
    }

    /// <summary>
    /// Una cancelación que no viene del apagado (un tiempo de espera agotado; el SDK de correo de Azure la lanza así si el proveedor responde con error y el último intento se
    /// cuelga) es una vuelta fallida: la tarea la anota como error y sigue. Antes salía de la tarea y paraba la aplicación entera. Aquí la lanza la primera dependencia que pide
    /// cada vuelta, con el correo encendido y las direcciones de CJ permitidas.
    /// </summary>
    [Theory]
    [MemberData(nameof(AllTasks))]
    public async Task UnaCancelacionQueNoEsDelApagado_EsUnaVueltaFallida_YLaTareaSigue(BackgroundTask task)
    {
        var writer = new CapturingWriter();
        var mail = new CorreoOptions
        {
            Activo = true, CadenaConexion = "endpoint=x", UrlBase = "https://dev.example.test", AvisoCambioCita = true, RecordatorioCita = true, AvisoCitaExterna = true,
            DireccionesPermitidas = ["cj.ficticio@example.test"],
        };
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["PendientesCj:AvisarA"] = "cj.ficticio@example.test",
            ["PendientesCj:AvisarACj"] = "cj.ficticio@example.test",
        }).Build();
        await using (var run = await StartAsync(task, writer, mail, configuration, TimedOut()))
        {
            await WaitUntilAsync(() => writer.Runs.Count >= 3, "tres vueltas fallidas seguidas");
        }

        Assert.All(writer.Runs, r => Assert.Equal((task, TaskRunState.Failed, "TaskCanceledException"), (r.Task, r.State, r.ExceptionType)));
    }

    /// <summary>Con el comportamiento por defecto de .NET (StopHost), una excepción que sale de una tarea en segundo plano para la aplicación entera: la cancelación ya no sale.</summary>
    [Fact]
    public async Task UnaCancelacionQueNoEsDelApagado_NoParaLaAplicacion()
    {
        var writer = new CapturingWriter();
        var builder = Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Services.AddScoped<IAccessCodePurge>(_ => new TimedOutPurge());
        builder.Services.AddHostedService(services => new AccessCodePurgeWorker(
            services.GetRequiredService<IServiceScopeFactory>(), NullLogger<AccessCodePurgeWorker>.Instance, Round, TimeSpan.Zero, Recorder(writer)));
        using var host = builder.Build();

        await host.StartAsync();
        await WaitUntilAsync(() => writer.Runs.Count >= 3, "tres vueltas fallidas seguidas");
        Assert.False(host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.IsCancellationRequested);
        await host.StopAsync();

        Assert.All(writer.Runs, r => Assert.Equal((TaskRunState.Failed, "TaskCanceledException"), (r.State, r.ExceptionType)));
    }

    /// <summary>El caso que podía darse en Azure dev: el envío del aviso de respuestas de CJ se cancela por tiempo. El aviso no se pierde: la tarea anota el error, lo vuelve a
    /// intentar en la vuelta siguiente y lo envía una sola vez cuando el correo responde.</summary>
    [Fact]
    public async Task UnAvisoDeCj_CuyoEnvioSeCancelaPorTiempo_SeEnviaCuandoElCorreoResponde()
    {
        var folder = Path.Combine(Path.GetTempPath(), "residapp-cancelacion-cj-" + Guid.NewGuid().ToString("N"));
        try
        {
            var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["PendientesCj:CarpetaRespuestas"] = folder,
                ["PendientesCj:AvisarA"] = "orlando.ficticio@example.test",
                ["PendientesCj:SilencioAvisoMinutos"] = "0",
            }).Build();
            var store = new RespuestasCjStore(configuration);
            await store.SaveAsync(
                "pruebas-2-medicina-indicaciones", "{\"documento\":\"pruebas-2-medicina-indicaciones\",\"comentario\":\"x\"}", new CambioCj(1, 13), DateTimeOffset.UtcNow, true, default);
            var sender = new SwitchableSender { Error = TimedOut() };
            var services = new ServiceCollection().AddSingleton<IEmailSender>(sender).BuildServiceProvider();
            var mail = new CorreoOptions { Activo = true, CadenaConexion = "endpoint=x", UrlBase = "https://dev.example.test", DireccionesPermitidas = ["orlando.ficticio@example.test"] };
            var writer = new CapturingWriter();
            var worker = new AvisoRespuestasCjWorker(
                store, services.GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Options.Options.Create(mail), configuration,
                NullLogger<AvisoRespuestasCjWorker>.Instance, TimeProvider.System, Round, Recorder(writer));
            await worker.StartAsync(default);
            await using (var run = new WorkerRun(worker, services))
            {
                await WaitUntilAsync(() => writer.Runs.Count >= 2, "dos vueltas con el envío cancelado");
                sender.Error = null;
                await WaitUntilAsync(() => writer.Runs[^1].State == TaskRunState.Succeeded && sender.Sent >= 1, "el aviso enviado cuando el correo responde");
                await Task.Delay(100); // unas diez vueltas más: no se reenvía
            }

            Assert.Equal((TaskRunState.Failed, "TaskCanceledException"), (writer.Runs[0].State, writer.Runs[0].ExceptionType));
            Assert.Equal(1, sender.Sent);
        }
        finally
        {
            if (Directory.Exists(folder))
            {
                Directory.Delete(folder, recursive: true);
            }
        }
    }

    private static TaskCanceledException TimedOut() => new("Tiempo de espera agotado", new TimeoutException());

    [Fact]
    public async Task ConElCorreoApagado_LaTareaAnotaApagadaUnaSolaVez_YLoReintentaSiNoPudo()
    {
        var writer = new CapturingWriter { FailuresLeft = 1 };
        using var services = new ServiceCollection().BuildServiceProvider();
        var worker = new ChangeNoticeWorker(
            services.GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Options.Options.Create(new CorreoOptions()), new ChangeNoticeTaskIdentity(true),
            NullLogger<ChangeNoticeWorker>.Instance, Round, Recorder(writer));
        await worker.StartAsync(default);
        await WaitUntilAsync(() => writer.Runs.Count == 1, "la tarea apagada anotada");
        await Task.Delay(200); // unas veinte vueltas más
        await worker.StopAsync(default);
        worker.Dispose();

        Assert.Equal([(BackgroundTask.ChangeNotice, TaskRunState.Off)], writer.Runs.Select(r => (r.Task, r.State)));
        Assert.Equal(2, writer.Attempts);
    }

    [Fact]
    public async Task LaPurga_AnotaCorrecta_SinIdentidad_YError_ConSoloElTipo()
    {
        var purge = new FakePurge();
        var writer = new CapturingWriter();
        await using (var worker = await StartPurgeAsync(purge, writer))
        {
            await WaitUntilAsync(() => writer.Runs.Count >= 2, "dos vueltas correctas");
            purge.HasRole = false;
            await WaitUntilAsync(() => writer.Runs.Any(r => r.State == TaskRunState.NoIdentity), "una vuelta sin el rol");
            purge.HasRole = true;
            purge.Explode = true;
            await WaitUntilAsync(() => writer.Runs.Any(r => r.State == TaskRunState.Failed), "una vuelta con error");
        }

        Assert.All(writer.Runs, r => Assert.Equal(BackgroundTask.EmailLogPurge, r.Task));
        Assert.Equal(TaskRunState.Succeeded, writer.Runs[0].State);
        Assert.Equal("InvalidOperationException", writer.Runs.First(r => r.State == TaskRunState.Failed).ExceptionType);
        Assert.All(writer.Runs.Where(r => r.State != TaskRunState.Failed), r => Assert.Null(r.ExceptionType));
    }

    [Fact]
    public async Task SiNoSePuedeAnotarElLatido_LaTareaSigue_YSoloSeRegistraElTipo()
    {
        var purge = new FakePurge();
        var writer = new CapturingWriter { FailuresLeft = int.MaxValue };
        var log = new CapturingLogger();
        await using (var worker = await StartPurgeAsync(purge, writer, log))
        {
            await WaitUntilAsync(() => purge.PurgeCalls >= 3, "tres vueltas pese al latido");
        }

        Assert.Empty(writer.Runs);
        Assert.NotEmpty(log.Messages);
        Assert.All(log.Messages, message =>
        {
            Assert.Equal("Latido de las tareas: no se ha podido anotar la vuelta de PURGA_ENVIOS_CORREO (InvalidOperationException)", message);
        });
    }

    // ---- Dobles ----

    private static TaskHeartbeatRecorder Recorder(ITaskHeartbeatWriter writer, ILogger<TaskHeartbeatRecorder>? log = null) =>
        new(writer, TimeProvider.System, log ?? NullLogger<TaskHeartbeatRecorder>.Instance);

    private static async Task<WorkerRun> StartPurgeAsync(FakePurge purge, CapturingWriter writer, ILogger<TaskHeartbeatRecorder>? log = null)
    {
        var services = new ServiceCollection().AddScoped<IEmailLogPurge>(_ => purge).BuildServiceProvider();
        var worker = new EmailLogPurgeWorker(
            services.GetRequiredService<IServiceScopeFactory>(), new ChangeNoticeTaskIdentity(true), NullLogger<EmailLogPurgeWorker>.Instance, Round, TimeSpan.Zero,
            Recorder(writer, log));
        await worker.StartAsync(default);
        return new WorkerRun(worker, services);
    }

    /// <summary>Arranca la tarea con una vuelta cada 10 ms y sin espera inicial, con ese correo y esa configuración. Las cuatro de la base no tienen el rol de las tareas. Con
    /// <paramref name="roundError"/>, la primera dependencia que pide cada vuelta lo lanza.</summary>
    private static async Task<WorkerRun> StartAsync(BackgroundTask task, CapturingWriter writer, CorreoOptions mail, IConfiguration configuration, Exception? roundError = null)
    {
        var noRole = new NoRole();
        var registrations = new ServiceCollection()
            .AddScoped<IUnresolvedNoticeCloser>(_ => noRole).AddScoped<IEmailLogPurge>(_ => noRole).AddScoped<IAccessCodePurge>(_ => noRole)
            .AddScoped<IEndedSessionCloser>(_ => noRole);
        if (roundError is not null)
        {
            Exception error = roundError;
            registrations // la última inscripción es la que se usa
                .AddScoped<IUnresolvedNoticeCloser>(_ => throw error).AddScoped<IEmailLogPurge>(_ => throw error).AddScoped<IAccessCodePurge>(_ => throw error)
                .AddScoped<IEndedSessionCloser>(_ => throw error)
                .AddScoped<IEmailSender>(_ => throw error)
                .AddKeyedScoped<IChangeNoticeStore>(ChangeNoticeWorker.ServiceKey, (_, _) => throw error)
                .AddKeyedScoped<IReminderStore>(ChangeNoticeWorker.ServiceKey, (_, _) => throw error)
                .AddKeyedScoped<IExternalNoticeStore>(ChangeNoticeWorker.ServiceKey, (_, _) => throw error);
        }

        var services = registrations.BuildServiceProvider();
        var scopes = services.GetRequiredService<IServiceScopeFactory>();
        var options = Microsoft.Extensions.Options.Options.Create(mail);
        var identity = new ChangeNoticeTaskIdentity(true);
        var beats = Recorder(writer);
        BackgroundService worker = task switch
        {
            BackgroundTask.ChangeNotice => new ChangeNoticeWorker(scopes, options, identity, NullLogger<ChangeNoticeWorker>.Instance, Round, beats),
            BackgroundTask.Reminder => new ReminderWorker(scopes, options, identity, NullLogger<ReminderWorker>.Instance, Round, beats),
            BackgroundTask.ExternalNotice => new ExternalNoticeWorker(scopes, options, identity, NullLogger<ExternalNoticeWorker>.Instance, Round, beats),
            BackgroundTask.UnresolvedNotice => new UnresolvedNoticeWorker(scopes, identity, NullLogger<UnresolvedNoticeWorker>.Instance, Round, TimeSpan.Zero, beats),
            BackgroundTask.EmailLogPurge => new EmailLogPurgeWorker(scopes, identity, NullLogger<EmailLogPurgeWorker>.Instance, Round, TimeSpan.Zero, beats),
            BackgroundTask.AccessCodePurge => new AccessCodePurgeWorker(scopes, NullLogger<AccessCodePurgeWorker>.Instance, Round, TimeSpan.Zero, beats),
            BackgroundTask.CjAnswersNotice => new AvisoRespuestasCjWorker(
                new RespuestasCjStore(configuration), scopes, options, configuration, NullLogger<AvisoRespuestasCjWorker>.Instance, TimeProvider.System, Round, beats),
            BackgroundTask.CjNotesNotice => new AvisoNotasCjWorker(
                new RespuestasCjStore(configuration), scopes, options, configuration, NullLogger<AvisoNotasCjWorker>.Instance, TimeProvider.System, Round, null, beats),
            BackgroundTask.SessionClose => new SessionCloseWorker(
                scopes, new SessionPolicy(TimeSpan.FromMinutes(30), TimeSpan.FromHours(12)), identity, NullLogger<SessionCloseWorker>.Instance, Round, TimeSpan.Zero, beats),
            _ => throw new ArgumentOutOfRangeException(nameof(task)),
        };
        await worker.StartAsync(default);
        return new WorkerRun(worker, services);
    }

    private sealed class WorkerRun(BackgroundService worker, ServiceProvider services) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await worker.StopAsync(default);
            worker.Dispose();
            await services.DisposeAsync();
        }
    }

    private static async Task WaitUntilAsync(Func<bool> condition, string expected)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "No ocurrió a tiempo: " + expected);
            await Task.Delay(5);
        }
    }

    /// <summary>Un reloj que solo avanza cuando lo dice la prueba; la hora y el cronómetro de la duración avanzan juntos.</summary>
    private sealed class ManualClock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;

        public override DateTimeOffset GetUtcNow() => Now;

        public override long GetTimestamp() => Now.UtcTicks;

        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
    }

    /// <summary>Una conexión sin el rol de las tareas: no llega a purgar ni a cerrar nada.</summary>
    private sealed class NoRole : IEmailLogPurge, IAccessCodePurge, IUnresolvedNoticeCloser, IEndedSessionCloser
    {
        public Task<bool> HasTaskIdentityAsync(CancellationToken ct = default) => Task.FromResult(false);

        public Task<int> PurgeAsync(CancellationToken ct = default) => throw new InvalidOperationException("sin el rol no se purga");

        public Task<int> CloseAsync(CancellationToken ct = default) => throw new InvalidOperationException("sin el rol no se cierra nada");

        public Task<int> CloseAsync(TimeSpan idleTimeout, CancellationToken ct = default) => throw new InvalidOperationException("sin el rol no se cierra nada");
    }

    private sealed class CapturingWriter : ITaskHeartbeatWriter
    {
        private readonly ConcurrentQueue<TaskRun> _runs = new();
        private int _attempts;
        public int FailuresLeft;

        public IReadOnlyList<TaskRun> Runs => [.. _runs];

        public int Attempts => Volatile.Read(ref _attempts);

        public Task WriteAsync(TaskRun run, CancellationToken ct = default)
        {
            Interlocked.Increment(ref _attempts);
            if (Interlocked.Decrement(ref FailuresLeft) >= 0)
            {
                throw new InvalidOperationException("fallo con persona.ficticia@example.test");
            }

            _runs.Enqueue(run);
            return Task.CompletedTask;
        }
    }

    private sealed class FakePurge : IEmailLogPurge
    {
        private int _purgeCalls;
        public volatile bool HasRole = true;
        public volatile bool Explode;

        public int PurgeCalls => Volatile.Read(ref _purgeCalls);

        public Task<bool> HasTaskIdentityAsync(CancellationToken ct = default) => Task.FromResult(HasRole);

        public Task<int> PurgeAsync(CancellationToken ct = default)
        {
            Interlocked.Increment(ref _purgeCalls);
            return Explode ? throw new InvalidOperationException("fallo con persona.ficticia@example.test") : Task.FromResult(0);
        }
    }

    /// <summary>Una purga que se cancela por tiempo, como un servicio cuyo tiempo de espera se agota.</summary>
    private sealed class TimedOutPurge : IAccessCodePurge
    {
        public Task<bool> HasTaskIdentityAsync(CancellationToken ct = default) => Task.FromResult(true);

        public async Task<int> PurgeAsync(CancellationToken ct = default)
        {
            await Task.Yield();
            throw TimedOut();
        }
    }

    /// <summary>Un correo que lanza <see cref="Error"/> mientras lo tenga y, si no, acepta y cuenta.</summary>
    private sealed class SwitchableSender : IEmailSender
    {
        private int _sent;
        public volatile Exception? Error;

        public int Sent => Volatile.Read(ref _sent);

        public async Task<EmailSendResult> SendAsync(EmailMessage message, CancellationToken ct = default)
        {
            await Task.Yield();
            if (Error is { } error)
            {
                throw error;
            }

            Interlocked.Increment(ref _sent);
            return EmailSendResult.Ok("op-ficticia");
        }
    }

    private sealed class CapturingLogger : ILogger<TaskHeartbeatRecorder>
    {
        private readonly ConcurrentQueue<string> _messages = new();

        public IReadOnlyList<string> Messages => [.. _messages];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            _messages.Enqueue(formatter(state, exception) + (exception is null ? "" : " + excepción"));
    }
}
