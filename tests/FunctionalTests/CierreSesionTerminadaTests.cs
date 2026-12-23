using Dapper;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Web.Correo;

namespace ResidApp.FunctionalTests;

/// <summary>
/// Las sesiones que dejan de valer se anotan con la hora en que dejaron de valer (script 0144). En una petición, lo que llega es la caducidad absoluta: la cookie se renueva a
/// la vez que se anota el uso, así que una sesión inactiva casi nunca llega a validarse. Las demás las cierra la tarea, que recibe la inactividad de la misma política.
/// </summary>
public class CierreSesionTerminadaTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    /// <summary>Empieza en un segundo entero: Dapper manda las fechas como datetime, que redondea los milisegundos, y así la hora de cierre se compara exacta.</summary>
    private sealed class TestClock : TimeProvider
    {
        private DateTimeOffset _now = DateTimeOffset.FromUnixTimeSeconds(DateTimeOffset.UtcNow.ToUnixTimeSeconds());

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan time) => _now += time;
    }

    [Fact]
    public async Task LaSesionCaducadaQueLlegaAUnaPeticion_SeAnotaConLaHoraDeSuCaducidad_NoConLaDeLaPeticion()
    {
        var clock = new TestClock();
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services => services.AddSingleton<TimeProvider>(clock)));
        var (subject, accountId) = await SesionTests.SeedAccountAsync();
        var client = await SesionTests.LoginAsync(app, subject);

        // Con uso cada 20 minutos la cookie sigue viva hasta pasada la caducidad absoluta de las 12 horas.
        var toLogin = new List<bool>();
        for (var elapsed = TimeSpan.FromMinutes(20); elapsed < TimeSpan.FromHours(12); elapsed += TimeSpan.FromMinutes(20))
        {
            clock.Advance(TimeSpan.FromMinutes(20));
            toLogin.Add(SesionTests.RedirectsToLogin(await client.GetAsync("/ProfileScope/Select")));
        }

        clock.Advance(TimeSpan.FromMinutes(21));
        var expired = await client.GetAsync("/ProfileScope/Select");

        using var connection = await new SqlConnectionFactory(ResidentsFlowTests.WebAppFactory.TestConnectionString).OpenAsync();
        var row = await connection.QuerySingleAsync<(DateTime ExpiresAt, DateTime? ClosedAt, string? Reason)>(
            "SELECT caduca_en AS ExpiresAt, cerrada_en AS ClosedAt, motivo_cierre AS Reason FROM dbo.sesiones WHERE cuenta_id = @accountId", new { accountId });
        Assert.DoesNotContain(true, toLogin);
        Assert.True(SesionTests.RedirectsToLogin(expired));
        Assert.Equal(((DateTime?)row.ExpiresAt, (string?)"CADUCIDAD"), (row.ClosedAt, row.Reason));
    }

    [Fact]
    public async Task LaTarea_PasaLaInactividadDeLaPolitica_YAnotaLaVueltaCorrecta()
    {
        var closer = new CapturingCloser();
        var writer = new CapturingWriter();
        using var services = new ServiceCollection().AddScoped<IEndedSessionCloser>(_ => closer).BuildServiceProvider();
        using var worker = new SessionCloseWorker(
            services.GetRequiredService<IServiceScopeFactory>(), new SessionPolicy(TimeSpan.FromMinutes(45), TimeSpan.FromHours(12)), new ChangeNoticeTaskIdentity(true),
            NullLogger<SessionCloseWorker>.Instance, TimeSpan.FromHours(1), TimeSpan.Zero, new TaskHeartbeatRecorder(writer, TimeProvider.System, null));

        await worker.StartAsync(default);
        var idleTimeout = await closer.Received.Task.WaitAsync(TimeSpan.FromSeconds(10));
        var run = await writer.Written.Task.WaitAsync(TimeSpan.FromSeconds(10));
        await worker.StopAsync(default);

        Assert.Equal(TimeSpan.FromMinutes(45), idleTimeout);
        Assert.Equal((BackgroundTask.SessionClose, TaskRunState.Succeeded), (run.Task, run.State));
    }

    private sealed class CapturingCloser : IEndedSessionCloser
    {
        public TaskCompletionSource<TimeSpan> Received { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task<bool> HasTaskIdentityAsync(CancellationToken ct = default) => Task.FromResult(true);

        public Task<int> CloseAsync(TimeSpan idleTimeout, CancellationToken ct = default)
        {
            Received.TrySetResult(idleTimeout);
            return Task.FromResult(3);
        }
    }

    private sealed class CapturingWriter : ITaskHeartbeatWriter
    {
        public TaskCompletionSource<TaskRun> Written { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public Task WriteAsync(TaskRun run, CancellationToken ct = default)
        {
            Written.TrySetResult(run);
            return Task.CompletedTask;
        }
    }
}
