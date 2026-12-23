using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Las sesiones que terminan sin que nadie las cierre (script 0144). La tarea programada las cierra con la hora y el motivo de cuando dejaron de valer: la última actividad más
/// la inactividad, o la caducidad absoluta si llegó antes o a la vez. Los cierres por una acción que alcanzan a varias sesiones aplican la misma regla a las que ya estaban
/// muertas, y las vivas se cierran con la hora y el motivo de la acción. El procedimiento recorre todas las sesiones de la base: sus pruebas son de la categoría «Concurrencia»,
/// que el CI pasa aparte, porque otras pruebas abren sesiones con horas fijas del pasado que cerraría. Por lo mismo, solo miran las filas que crean.
/// </summary>
public sealed class CierreSesionesTerminadasTests
{
    private const string TaskUser = "residapp_tareas_sesiones_test";
    private const string NoRoleUser = "residapp_sinrol_sesiones_test";
    private const string TaskReaderUser = "residapp_tareas_lector_test";
    private const string CloseInBatchesOfTwo = "EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = 30, @lote = 2";

    private static readonly (DateTime? ClosedAt, string? Reason) Open = (null, null);

    private sealed class NoTenant : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult<TenantScope?>(null);
    }

    // Una sola vez por proceso, como en TareaCorreoRlsTests, con nombres propios: cambiar la pertenencia a roles mientras otras pruebas consultan puede bloquearlas. El tercero es
    // de la tarea y además lo lee todo, para ver que el DENY sobre las sesiones pesa más que la lectura general.
    private static readonly Lazy<Task> UsersCreated = new(async () =>
    {
        using var admin = await TestDatabase.ConnectionFactory.OpenAsync();
        await admin.ExecuteAsync($"""
            IF DATABASE_PRINCIPAL_ID(N'{TaskUser}') IS NULL CREATE USER {TaskUser} WITHOUT LOGIN;
            IF IS_ROLEMEMBER(N'residapp_tareas', N'{TaskUser}') = 0 ALTER ROLE residapp_tareas ADD MEMBER {TaskUser};
            IF DATABASE_PRINCIPAL_ID(N'{NoRoleUser}') IS NULL CREATE USER {NoRoleUser} WITHOUT LOGIN;
            IF IS_ROLEMEMBER(N'db_datareader', N'{NoRoleUser}') = 0 ALTER ROLE db_datareader ADD MEMBER {NoRoleUser};
            IF DATABASE_PRINCIPAL_ID(N'{TaskReaderUser}') IS NULL CREATE USER {TaskReaderUser} WITHOUT LOGIN;
            IF IS_ROLEMEMBER(N'residapp_tareas', N'{TaskReaderUser}') = 0 ALTER ROLE residapp_tareas ADD MEMBER {TaskReaderUser};
            IF IS_ROLEMEMBER(N'db_datareader', N'{TaskReaderUser}') = 0 ALTER ROLE db_datareader ADD MEMBER {TaskReaderUser};
            """);
    });

    private static async Task<SqlConnection> OpenAsAsync(string user)
    {
        await UsersCreated.Value;
        // Sin pool ni MARS: ver RlsCentroTests.
        var impersonable = new SqlConnectionStringBuilder(TestDatabase.ConnectionString) { Pooling = false, MultipleActiveResultSets = false }.ConnectionString;
        var connection = await new SqlConnectionFactory(impersonable, new NoTenant()).OpenAsync();
        await connection.ExecuteAsync($"EXECUTE AS USER = N'{user}'");
        return connection;
    }

    private static async Task<int> CloseAsTaskAsync()
    {
        using var task = await OpenAsAsync(TaskUser);
        return await task.ExecuteScalarAsync<int>(CloseInBatchesOfTwo);
    }

    /// <summary>La hora actual en segundos enteros: Dapper manda las fechas como datetime, que redondea los milisegundos, y así las horas se comparan exactas.</summary>
    private static DateTime Now()
    {
        var now = DateTime.UtcNow;
        return new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerSecond, DateTimeKind.Utc);
    }

    private static async Task<AccountId> SeedAccountAsync()
    {
        var accountId = Guid.NewGuid();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(
            "INSERT INTO dbo.cuentas (id, sujeto_externo, estado, creado_en) VALUES (@accountId, @subject, 'ACTIVE', SYSUTCDATETIME())",
            new { accountId, subject = $"sesion-{Guid.NewGuid():N}" });
        return AccountId.From(accountId);
    }

    /// <summary>Una sesión con sus horas. Se inserta tal cual porque la base no deja cambiarlas después (TR_sesiones_update_guard).</summary>
    private static async Task<Guid> SessionAsync(AccountId account, DateTime createdAt, DateTime expiresAt, DateTime lastActivityAt)
    {
        var id = Guid.NewGuid();
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.sesiones (id, cuenta_id, creada_en, caduca_en, ultima_actividad_en)
            VALUES (@id, @AccountId, @createdAt, @expiresAt, @lastActivityAt)
            """, new { id, AccountId = account.Value, createdAt, expiresAt, lastActivityAt });
        return id;
    }

    private static async Task<(DateTime? ClosedAt, string? Reason)> ClosureAsync(Guid id)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.QuerySingleAsync<(DateTime? ClosedAt, string? Reason)>(
            "SELECT cerrada_en AS ClosedAt, motivo_cierre AS Reason FROM dbo.sesiones WHERE id = @id", new { id });
    }

    private static async Task<List<(DateTime? ClosedAt, string? Reason)>> ClosuresAsync(IEnumerable<Guid> ids)
    {
        var closures = new List<(DateTime? ClosedAt, string? Reason)>();
        foreach (var id in ids)
        {
            closures.Add(await ClosureAsync(id));
        }

        return closures;
    }

    private static (DateTime? ClosedAt, string? Reason) Closed(DateTime at, string reason) => (at, reason);

    private static SqlSessionStore Store() => new(TestDatabase.ConnectionFactory, TestDatabase.SessionPolicy);

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task LaTarea_CierraLasTerminadasConLaHoraYElMotivoDeCuandoDejaronDeValer_YNoTocaLasDemas()
    {
        var account = await SeedAccountAsync();
        var now = Now();
        var idle = await SessionAsync(account, now.AddHours(-2), now.AddHours(10), now.AddMinutes(-40));
        var expiredFirst = await SessionAsync(account, now.AddHours(-13), now.AddMinutes(-60), now.AddMinutes(-70));
        var tie = await SessionAsync(account, now.AddHours(-3), now.AddMinutes(-60), now.AddMinutes(-90));
        // Dentro de los 5 minutos de margen: la aplicación aún las aceptaría con un reloj algo atrasado.
        var idleInMargin = await SessionAsync(account, now.AddHours(-1), now.AddHours(11), now.AddMinutes(-33));
        var expiredInMargin = await SessionAsync(account, now.AddHours(-12), now.AddMinutes(-3), now.AddMinutes(-10));
        var alive = await SessionAsync(account, now.AddHours(-1), now.AddHours(11), now.AddMinutes(-2));
        var loggedOut = await SessionAsync(account, now.AddHours(-5), now.AddHours(7), now.AddHours(-5));
        await Store().CloseAsync(loggedOut, SessionCloseReason.Logout, now.AddHours(-4));
        Guid[] mine = [idle, expiredFirst, tie, idleInMargin, expiredInMargin, alive, loggedOut];

        var closed = await CloseAsTaskAsync();
        var first = await ClosuresAsync(mine);
        await CloseAsTaskAsync();
        var second = await ClosuresAsync(mine);

        // Cuenta también las de otras pruebas que encuentre: solo se sabe que están las tres de esta.
        Assert.True(closed >= 3, $"Cerró {closed}");
        Assert.Equal(
            [
                Closed(now.AddMinutes(-10), "INACTIVIDAD"),
                Closed(now.AddMinutes(-60), "CADUCIDAD"),
                Closed(now.AddMinutes(-60), "CADUCIDAD"),
                Open,
                Open,
                Open,
                Closed(now.AddHours(-4), "LOGOUT"),
            ],
            first);
        Assert.Equal(first, second);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task ElCierre_SinElRolNoSeEjecuta_YSusParametrosTienenLimites()
    {
        using (var noRole = await OpenAsAsync(NoRoleUser))
        {
            var denied = await Assert.ThrowsAsync<SqlException>(() => noRole.ExecuteScalarAsync<int>(CloseInBatchesOfTwo));
            Assert.Equal(229, denied.Number);
        }

        using var admin = await TestDatabase.ConnectionFactory.OpenAsync();
        foreach (var idle in new[] { "4", "721", "NULL" })
        {
            var error = await Assert.ThrowsAsync<SqlException>(
                () => admin.ExecuteScalarAsync<int>($"EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = {idle}"));
            Assert.Equal(51240, error.Number);
        }

        foreach (var batch in new[] { "0", "2001", "NULL" })
        {
            var error = await Assert.ThrowsAsync<SqlException>(
                () => admin.ExecuteScalarAsync<int>($"EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = 30, @lote = {batch}"));
            Assert.Equal(51241, error.Number);
        }

        // Los extremos sí valen. Antes se cierran las ya terminadas, como haría la tarea, para que el lote de 1 no recorra la base fila a fila; y lo de 5 minutos se deshace,
        // para no dejar cerradas sesiones de otras pruebas que aún se usan.
        await admin.ExecuteScalarAsync<int>("EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = 30");
        using var transaction = admin.BeginTransaction();
        Assert.True(await admin.ExecuteScalarAsync<int>("EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = 5, @lote = 2000", transaction: transaction) >= 0);
        Assert.True(await admin.ExecuteScalarAsync<int>("EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = 720, @lote = 1", transaction: transaction) >= 0);
        transaction.Rollback();
    }

    /// <summary>La clase que usa la tarea, contra la base de verdad: el nombre del parámetro, la inactividad en minutos y el lote por defecto. Con 45 minutos, la que lleva 40
    /// sin uso sigue abierta, y con 30 se habría cerrado.</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task ElCierreDeLaTarea_EjecutaElProcedimientoConLaInactividadQueRecibe_YDevuelveCuantasCerro()
    {
        var account = await SeedAccountAsync();
        var now = Now();
        var idle = await SessionAsync(account, now.AddHours(-2), now.AddHours(10), now.AddMinutes(-52));
        var idleFor40 = await SessionAsync(account, now.AddHours(-2), now.AddHours(10), now.AddMinutes(-40));

        var closed = await new SqlEndedSessionCloser(TestDatabase.ConnectionFactory).CloseAsync(TimeSpan.FromMinutes(45));

        Assert.True(closed >= 1, $"Cerró {closed}");
        Assert.Equal([Closed(now.AddMinutes(-7), "INACTIVIDAD"), Open], await ClosuresAsync([idle, idleFor40]));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task LaTarea_NoLeeNiTocaLasSesiones_AunqueTengaLecturaGeneral()
    {
        using var reader = await OpenAsAsync(TaskReaderUser);
        foreach (var statement in new[]
        {
            "SELECT TOP (1) id FROM dbo.sesiones",
            "UPDATE dbo.sesiones SET motivo_cierre = motivo_cierre WHERE 1 = 0",
            "DELETE FROM dbo.sesiones WHERE 1 = 0",
            "INSERT INTO dbo.sesiones (id, cuenta_id, creada_en, caduca_en, ultima_actividad_en) SELECT NEWID(), id, creado_en, creado_en, creado_en FROM dbo.cuentas WHERE 1 = 0",
        })
        {
            var error = await Assert.ThrowsAsync<SqlException>(() => reader.ExecuteAsync(statement));
            Assert.Contains(error.Number, new[] { 229, 230 }); // permiso denegado sobre la tabla o sobre una columna
        }

        // La lectura general sí le llega al resto: lo que la frena es el DENY sobre las sesiones.
        Assert.True(await reader.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM (SELECT TOP (1) id FROM dbo.cuentas) account") >= 0);
    }

    /// <summary>La misma regla en los tres sitios (lectura de dpo-residapp, 2026-12-23): la aplicación al ver la sesión (<see cref="SessionPolicy.EndOf"/>), la tarea y un
    /// cierre por una acción que alcanza a varias.</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task LaHoraYElMotivo_SonLosMismosEnLaAplicacionEnLaTareaYEnUnCierreDeVarias()
    {
        var now = Now();
        (DateTime Created, DateTime Expires, DateTime LastActivity)[] cases =
        [
            (now.AddHours(-3), now.AddMinutes(-60), now.AddMinutes(-90)), // caduca a la vez que acaba la inactividad
            (now.AddHours(-2), now.AddHours(10), now.AddMinutes(-40)), // la inactividad, antes
            (now.AddHours(-13), now.AddMinutes(-60), now.AddMinutes(-70)), // la caducidad, antes
            (now.AddHours(-2), now.AddHours(10), now.AddHours(-2)), // abierta y nunca usada
            (now.AddDays(-3), now.AddDays(-3).AddHours(12), now.AddDays(-3).AddHours(1)), // abandonada hace días: ya caducó también, pero la inactividad llegó antes
        ];
        var byAction = await SeedAccountAsync();
        var byTask = await SeedAccountAsync();
        var actionIds = new List<Guid>();
        var taskIds = new List<Guid>();
        foreach (var (created, expires, lastActivity) in cases)
        {
            actionIds.Add(await SessionAsync(byAction, created, expires, lastActivity));
            taskIds.Add(await SessionAsync(byTask, created, expires, lastActivity));
        }

        // Primero la acción: la tarea recorre toda la base y, si fuera antes, cerraría también estas.
        await Store().CloseAllAsync(byAction, SessionCloseReason.Recuperacion, now);
        await CloseAsTaskAsync();

        var expected = cases
            .Select(c => TestDatabase.SessionPolicy.EndOf(new StoredSession(Guid.Empty, "", true, c.Expires, c.LastActivity, null)))
            .Select(end => Closed(end.At, end.Reason.ToCode()))
            .ToList();
        Assert.Equal(
            [
                Closed(now.AddMinutes(-60), "CADUCIDAD"),
                Closed(now.AddMinutes(-10), "INACTIVIDAD"),
                Closed(now.AddMinutes(-60), "CADUCIDAD"),
                Closed(now.AddMinutes(-90), "INACTIVIDAD"),
                Closed(now.AddDays(-3).AddHours(1).AddMinutes(30), "INACTIVIDAD"),
            ],
            expected);
        Assert.Equal(expected, await ClosuresAsync(actionIds));
        Assert.Equal(expected, await ClosuresAsync(taskIds));
    }

    [Fact]
    public async Task CerrarTodas_DejaALasYaTerminadasSuHoraYSuMotivo_YALasVivasLosDeLaAccion()
    {
        var account = await SeedAccountAsync();
        var now = Now();
        var alive = await SessionAsync(account, now.AddHours(-1), now.AddHours(11), now.AddMinutes(-5));
        var idle = await SessionAsync(account, now.AddHours(-2), now.AddHours(10), now.AddMinutes(-50));
        var expired = await SessionAsync(account, now.AddHours(-13), now.AddMinutes(-30), now.AddMinutes(-40));
        // Abierta por otra copia de la aplicación con el reloj algo adelantado: el cierre no queda antes de la apertura (CK_sesiones_cierre).
        var ahead = await SessionAsync(account, now.AddMinutes(2), now.AddHours(12), now.AddMinutes(2));

        await Store().CloseAllAsync(account, SessionCloseReason.Recuperacion, now);

        Assert.Equal(
            [
                Closed(now, "RECUPERACION"),
                Closed(now.AddMinutes(-20), "INACTIVIDAD"),
                Closed(now.AddMinutes(-30), "CADUCIDAD"),
                Closed(now.AddMinutes(2), "RECUPERACION"),
            ],
            await ClosuresAsync([alive, idle, expired, ahead]));
    }

    /// <summary>El corte es el mismo que el de la aplicación (<see cref="SessionPolicy.Check"/>): con 30 minutos justos sin uso la sesión aún vale, y a la hora justa
    /// de su caducidad ya no.</summary>
    [Fact]
    public async Task CerrarTodas_EnElLimiteExactoDelPlazo_CortaComoLaAplicacion()
    {
        var account = await SeedAccountAsync();
        var now = Now();
        (DateTime Created, DateTime Expires, DateTime LastActivity)[] cases =
        [
            (now.AddHours(-1), now.AddHours(11), now.AddMinutes(-30)), // 30 minutos justos sin uso
            (now.AddHours(-1), now.AddHours(11), now.AddMinutes(-30).AddSeconds(-1)), // un segundo más
            (now.AddHours(-12), now, now.AddMinutes(-1)), // caduca justo ahora
            (now.AddHours(-12).AddSeconds(1), now.AddSeconds(1), now.AddMinutes(-1)), // caduca dentro de un segundo
        ];
        var ids = new List<Guid>();
        foreach (var (created, expires, lastActivity) in cases)
        {
            ids.Add(await SessionAsync(account, created, expires, lastActivity));
        }

        await Store().CloseAllAsync(account, SessionCloseReason.Recuperacion, now);

        Assert.Equal(
            [SessionCheck.Valid, SessionCheck.Idle, SessionCheck.Expired, SessionCheck.Valid],
            cases.Select(c => TestDatabase.SessionPolicy.Check(new StoredSession(Guid.Empty, "", true, c.Expires, c.LastActivity, null), "", now)));
        Assert.Equal(
            [
                Closed(now, "RECUPERACION"),
                Closed(now.AddSeconds(-1), "INACTIVIDAD"),
                Closed(now, "CADUCIDAD"),
                Closed(now, "RECUPERACION"),
            ],
            await ClosuresAsync(ids));
    }

    [Fact]
    public async Task CerrarLasDemasYCerrarUna_UsanLaMismaRegla()
    {
        var account = await SeedAccountAsync();
        var now = Now();
        var current = await SessionAsync(account, now.AddHours(-1), now.AddHours(11), now.AddMinutes(-1));
        var otherAlive = await SessionAsync(account, now.AddHours(-1), now.AddHours(11), now.AddMinutes(-3));
        var otherIdle = await SessionAsync(account, now.AddHours(-3), now.AddHours(9), now.AddHours(-2));
        var chosenIdle = await SessionAsync(account, now.AddHours(-3), now.AddHours(9), now.AddMinutes(-45));
        var store = Store();

        var closedChosen = await store.CloseOwnedAsync(account, chosenIdle, SessionCloseReason.CierrePropio, now);
        await store.CloseOthersAsync(account, current, SessionCloseReason.CierrePropio, now);

        Assert.True(closedChosen);
        Assert.Equal(
            [
                Open,
                Closed(now, "CIERRE_PROPIO"),
                Closed(now.AddMinutes(-90), "INACTIVIDAD"),
                Closed(now.AddMinutes(-15), "INACTIVIDAD"),
            ],
            await ClosuresAsync([current, otherAlive, otherIdle, chosenIdle]));
    }
}
