using System.Diagnostics;
using Dapper;
using Microsoft.Data.SqlClient;
using Microsoft.Data.SqlClient.Diagnostics;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Appointments;
using ResidApp.Domain.Families;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.AdministracionResidentesTests;
using static ResidApp.IntegrationTests.PortalFamiliarTests;

namespace ResidApp.IntegrationTests;

/// <summary>Quién se encarga de cada parte de una cita externa, tal como lo lee la familia: la pantalla pregunta a la función vigente vínculo a vínculo y en pasos
/// (docs/tareas/alta-prioridad/citas-externas-familia-rendimiento.md). Estas pruebas comparan lo que sale con la función llamada directamente, reproducen una suelta y una toma a mitad de la lectura y
/// comprueban el aislamiento con un usuario limitado. Los datos son inventados.</summary>
public class CitasExternasFamiliaEncargosTests
{
    private const string LimitedUser = "residapp_citas_familia_test";

    private static readonly ExternalArrangementScope[] BothScopes = [ExternalArrangementScope.Transporte, ExternalArrangementScope.Acompanante];

    private sealed record Relative(string Subject, Guid LinkId);

    private sealed class FixedTenant(TenantScope scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult<TenantScope?>(scope);
    }

    private static SqlProfileScopeDirectoryProvider Scopes => new(TestDatabase.ConnectionFactory);

    private static DateOnly Today => ResidApp.Domain.Modules.CenterModuleRules.TodayInMadrid(DateTimeOffset.UtcNow);

    private static FamilyExternalAppointmentsApplicationService Family(string subject, SqlConnectionFactory? connections = null) =>
        new(new SqlProfileScopeDirectoryProvider(connections ?? TestDatabase.ConnectionFactory), new FixedFamilySessionIdentityProvider(subject), new SqlFamilyExternalAppointments(connections ?? TestDatabase.ConnectionFactory), TimeProvider.System);

    private static ExternalAppointmentFamilySettingsApplicationService Settings(Setup setup) =>
        new(Scopes, new FixedFamilySessionIdentityProvider(setup.Admin.ExternalSubject), new SqlExternalAppointmentRepository(TestDatabase.ConnectionFactory), TimeProvider.System);

    private static async Task<Setup> OpenSetupAsync(string residentName)
    {
        var setup = await SetupAsync(residentName);
        await SwitchCenterAsync(setup, 0, true);
        return setup;
    }

    private static async Task SwitchCenterAsync(Setup setup, int seen, bool on)
    {
        var result = await Settings(setup).SetCenterAsync(new SetExternalFamilyCenterCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, seen, on, on, on, on));
        Assert.True(result.Ok, result.Error?.Message);
    }

    private static async Task<Guid> RegisterAsync(Setup setup, int days)
    {
        var staff = new ExternalAppointmentsApplicationService(
            Scopes, new FixedFamilySessionIdentityProvider(setup.Admin.ExternalSubject), new SqlExternalAppointmentRepository(TestDatabase.ConnectionFactory), TimeProvider.System);
        var registered = await staff.RegisterAsync(new RegisterExternalAppointmentCommand(
            setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId,
            new ExternalAppointment(Today.AddDays(days), new TimeOnly(10, 30), ExternalAppointmentType.Consulta, ExternalAppointmentSpecialty.Cardiologia, "Hospital Ficticio Norte",
                ExternalTransportMode.Familia, ExternalArrangementState.Pendiente, ExternalCompanionMode.Familiar, ExternalArrangementState.Pendiente, null, ExternalFamilyVisibility.Visible)));
        Assert.True(registered.Ok, registered.Error?.Message);
        return registered.Value;
    }

    private static async Task<Relative> AddRelativeAsync(Setup setup, string name)
    {
        var linkId = await AddFamilyAsync(setup.Admin, setup.ResidentId, name);
        var subject = $"portal-{Guid.NewGuid():N}"[..20];
        var grant = await Build(setup.Admin.ExternalSubject).GrantFamilyPortalAccessAsync(
            new GrantFamilyPortalAccessCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, linkId, subject));
        Assert.True(grant.Ok, grant.Error?.Message);
        await ChangeAsync(setup.Admin, setup.ResidentId, linkId, FamilyAuthorizationChange.Abrir, 0);
        await ChangeAsync(setup.Admin, setup.ResidentId, linkId, FamilyAuthorizationChange.Activar, 1);
        return new Relative(subject, linkId);
    }

    private static async Task ActAsync(Relative who, Guid appointmentId, ExternalArrangementScope scope, FamilyArrangementAction action = FamilyArrangementAction.Take)
    {
        var result = await Family(who.Subject).ArrangeAsync(await QueryAsync(who.Subject), who.LinkId, appointmentId, scope, action);
        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(FamilyArrangementOutcome.Done, result.Value);
    }

    private static async Task<IReadOnlyDictionary<Guid, ExternalAppointmentForFamily>> ListAsync(Relative who)
    {
        var list = await Family(who.Subject).ListAsync(await QueryAsync(who.Subject), who.LinkId);
        Assert.True(list.Ok, list.Error?.Message);
        return list.Value!.Appointments.ToDictionary(a => a.Id);
    }

    private static ExternalFamilyHolder HolderOf(ExternalAppointmentForFamily appointment, ExternalArrangementScope scope) =>
        scope == ExternalArrangementScope.Transporte ? appointment.TransportHolder : appointment.CompanionHolder;

    private static async Task ExecuteAsync(string sql, object? parameters = null)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private static Task MutateAsync(Guid id, string assignments) =>
        ExecuteAsync($"UPDATE dbo.citas_externas SET {assignments}, version = version + 1, modificada_en = SYSUTCDATETIME() WHERE id = @id", new { id });

    /// <summary>Lo que ve cada persona (en la lista y en la ficha) es lo que dice la función vigente llamada directamente, cita a cita y parte a parte.</summary>
    private static async Task AssertMatchesFunctionAsync(IReadOnlyCollection<Guid> appointmentIds, params Relative[] viewers)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        foreach (var viewer in viewers)
        {
            var list = await ListAsync(viewer);
            foreach (var id in appointmentIds)
            {
                var found = await Family(viewer.Subject).FindAsync(await QueryAsync(viewer.Subject), viewer.LinkId, id);
                Assert.True(found.Ok, found.Error?.Message);
                foreach (var scope in BothScopes)
                {
                    var holder = await connection.QuerySingleOrDefaultAsync<Guid?>(
                        "SELECT vinculo_id FROM dbo.fn_citas_externas_encargos_vigentes(@today) WHERE cita_id = @id AND ambito_codigo = @scope",
                        new { today = Today.ToDateTime(TimeOnly.MinValue), id, scope = scope.ToCode() });
                    var expected = holder is null ? ExternalFamilyHolder.Nobody : holder == viewer.LinkId ? ExternalFamilyHolder.You : ExternalFamilyHolder.Another;
                    Assert.Equal(expected, HolderOf(list[id], scope));
                    Assert.Equal(expected, HolderOf(found.Value.Appointment, scope));
                    Assert.Equal(list[id].LapsedOf(scope), found.Value.Appointment.LapsedOf(scope));
                }
            }
        }
    }

    [Fact]
    public async Task ConVariasPersonasEncargadas_CadaUnaVeLoSuyoComoTu_YLoDeLasDemasComoOtraPersona()
    {
        var setup = await OpenSetupAsync("Residente Encargos Varias");
        var ana = new Relative(setup.Subject, setup.LinkId);
        var blas = await AddRelativeAsync(setup, "Blas Encargo");
        var carla = await AddRelativeAsync(setup, "Carla Encargo");
        Guid[] ids = [await RegisterAsync(setup, 5), await RegisterAsync(setup, 6), await RegisterAsync(setup, 7), await RegisterAsync(setup, 90)];
        await ActAsync(ana, ids[0], ExternalArrangementScope.Transporte);
        await ActAsync(blas, ids[0], ExternalArrangementScope.Acompanante);
        await ActAsync(blas, ids[1], ExternalArrangementScope.Transporte);
        await ActAsync(carla, ids[3], ExternalArrangementScope.Transporte);

        var (you, another, nobody) = (ExternalFamilyHolder.You, ExternalFamilyHolder.Another, ExternalFamilyHolder.Nobody);
        async Task<(ExternalFamilyHolder, ExternalFamilyHolder)[]> SeenByAsync(Relative who)
        {
            var list = await ListAsync(who);
            return [.. ids.Select(id => (list[id].TransportHolder, list[id].CompanionHolder))];
        }

        Assert.Equal([(you, another), (another, nobody), (nobody, nobody), (another, nobody)], await SeenByAsync(ana));
        Assert.Equal([(another, you), (you, nobody), (nobody, nobody), (another, nobody)], await SeenByAsync(blas));
        Assert.Equal([(another, another), (another, nobody), (nobody, nobody), (you, nobody)], await SeenByAsync(carla));
        await AssertMatchesFunctionAsync(ids, ana, blas, carla);
    }

    [Fact]
    public async Task LoQueVeLaFamilia_CoincideConLaFuncion_AlReprogramar_Confirmar_Cancelar_Soltar_YPerderElAccesoDeCadaManera()
    {
        var setup = await OpenSetupAsync("Residente Encargos Oraculo");
        var viewer = new Relative(setup.Subject, setup.LinkId);
        string[] reasons = ["desvinculada", "revocada", "caducada", "suspendida"];
        var relatives = new List<Relative>();
        var ids = new List<Guid>();
        foreach (var reason in reasons)
        {
            relatives.Add(await AddRelativeAsync(setup, $"Persona {reason}"));
            ids.Add(await RegisterAsync(setup, 5 + ids.Count));
            await ActAsync(relatives[^1], ids[^1], ExternalArrangementScope.Transporte);
            await ActAsync(viewer, ids[^1], ExternalArrangementScope.Acompanante);
        }

        foreach (var id in ids)
        {
            Assert.Equal(ExternalFamilyHolder.Another, (await ListAsync(viewer))[id].TransportHolder);
        }

        await AssertMatchesFunctionAsync(ids, [viewer, .. relatives]);

        // Reprogramada, confirmada por el personal, con otro transporte, cancelada y soltada: cada una en su cita, con la persona todavía con acceso.
        var moved = await RegisterAsync(setup, 20);
        var confirmed = await RegisterAsync(setup, 21);
        var released = await RegisterAsync(setup, 22);
        var ambulance = await RegisterAsync(setup, 23);
        var cancelled = await RegisterAsync(setup, 24);
        Guid[] changed = [moved, confirmed, released, ambulance, cancelled];
        foreach (var id in changed)
        {
            await ActAsync(relatives[0], id, ExternalArrangementScope.Transporte);
        }

        await MutateAsync(moved, "fecha = DATEADD(DAY, 1, fecha)");
        await MutateAsync(confirmed, "transporte_estado_codigo = 'CONFIRMADO'");
        await ActAsync(relatives[0], released, ExternalArrangementScope.Transporte, FamilyArrangementAction.Release);
        await MutateAsync(ambulance, "transporte_modo_codigo = 'AMBULANCIA'");
        await MutateAsync(cancelled, "estado_codigo = 'CANCELADA'");
        await AssertMatchesFunctionAsync(changed, viewer, relatives[0]);
        var own = await ListAsync(relatives[0]);
        Assert.All([moved, confirmed, ambulance, cancelled], id => Assert.True(own[id].LapsedOf(ExternalArrangementScope.Transporte)));
        Assert.False(own[released].LapsedOf(ExternalArrangementScope.Transporte));
        Assert.False((await ListAsync(viewer))[moved].LapsedOf(ExternalArrangementScope.Transporte));

        // Cada persona pierde el acceso de una manera: su encargo deja de contar para el resto, y lo de quien sigue no cambia.
        var unlinked = await Build(setup.Admin.ExternalSubject).UnlinkFamilyMemberAsync(
            new UnlinkFamilyMemberCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, relatives[0].LinkId, "Prueba"));
        Assert.True(unlinked.Ok, unlinked.Error?.Message);
        await ChangeAsync(setup.Admin, setup.ResidentId, relatives[1].LinkId, FamilyAuthorizationChange.Revocar, 2, "Prueba");
        // Una autorización que ya venció solo puede venir del paso del tiempo: se inserta directamente tras suspenderla.
        await ChangeAsync(setup.Admin, setup.ResidentId, relatives[2].LinkId, FamilyAuthorizationChange.Suspender, 2, "Prueba");
        await ExecuteAsync("""
            INSERT INTO dbo.familiares_autorizaciones_cambios (id, centro_id, vinculo_id, numero, estado_codigo, valida_hasta, motivo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (NEWID(), @centerId, @linkId, 4, 'ACTIVA', @yesterday, NULL, @accountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { centerId = setup.Admin.CenterId.Value, linkId = relatives[2].LinkId, yesterday = Today.AddDays(-1).ToDateTime(TimeOnly.MinValue), accountId = setup.Admin.AccountId.Value });
        await ExecuteAsync("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE sujeto_externo = @subject", new { subject = relatives[3].Subject });

        await AssertMatchesFunctionAsync(ids, viewer);
        var after = await ListAsync(viewer);
        for (var i = 0; i < ids.Count; i++)
        {
            Assert.True(after[ids[i]].TransportHolder == ExternalFamilyHolder.Nobody, $"{reasons[i]}: {after[ids[i]].TransportHolder}");
            Assert.Equal(ExternalFamilyHolder.You, after[ids[i]].CompanionHolder);
        }
    }

    [Fact]
    public async Task UnaCitaConEncargo_OcultaConElResidenteRestringidoSuspendidoOElCentroApagado_NoSale()
    {
        var setup = await OpenSetupAsync("Residente Encargos Oculta");
        var ana = new Relative(setup.Subject, setup.LinkId);
        var hidden = await RegisterAsync(setup, 5);
        var visible = await RegisterAsync(setup, 6);
        await ActAsync(ana, hidden, ExternalArrangementScope.Transporte);
        await ActAsync(ana, visible, ExternalArrangementScope.Transporte);

        async Task AssertDeniedAsync(Guid id) =>
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Family(ana.Subject).FindAsync(await QueryAsync(ana.Subject), ana.LinkId, id)).Error!.Code);
        async Task AssertNothingAsync()
        {
            await AssertDeniedAsync(visible);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Family(ana.Subject).ListAsync(await QueryAsync(ana.Subject), ana.LinkId)).Error!.Code);
        }

        await MutateAsync(hidden, "visibilidad_familia_codigo = 'OCULTA'");
        Assert.Equal([visible], (await ListAsync(ana)).Keys);
        await AssertDeniedAsync(hidden);

        var status = EstadoResidenteTests.Build(setup.Admin.ExternalSubject);
        Assert.True((await status.SuspendAsync(new SuspendResidentCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, Guid.NewGuid(), null))).Ok);
        await AssertNothingAsync();
        Assert.True((await status.ResumeAsync(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId)).Ok);
        Assert.Equal(ExternalFamilyHolder.You, (await ListAsync(ana))[visible].TransportHolder);

        Assert.True((await Settings(setup).SetResidentAsync(new SetExternalFamilyResidentCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, 0, true))).Ok);
        await AssertNothingAsync();
        Assert.True((await Settings(setup).SetResidentAsync(new SetExternalFamilyResidentCommand(setup.Admin.ProfileScopeId, setup.Admin.CenterId, setup.ResidentId, 1, false))).Ok);
        Assert.Equal([visible], (await ListAsync(ana)).Keys);

        await SwitchCenterAsync(setup, 1, false);
        await AssertNothingAsync();
    }

    // ---- La consulta, directamente: carreras reproducidas paso a paso y usuario limitado ----

    // Con propiedades y no posicional: la consulta devuelve más columnas y Dapper solo rellena estas.
    private sealed record HolderRow
    {
        public Guid Id { get; init; }

        public string TransportHolder { get; init; } = "";

        public string CompanionHolder { get; init; } = "";
    }

    private static async Task<List<HolderRow>> RunAsync(SqlConnection connection, string sql, Setup setup, Guid linkId) =>
        [.. await connection.QueryAsync<HolderRow>(sql, new
        {
            CenterId = setup.Admin.CenterId.Value, ResidentId = setup.ResidentId.Value, LinkId = linkId, From = Today, To = Today.AddDays(ExternalFamilyRules.WindowDays),
            Today = Today.ToDateTime(TimeOnly.MinValue),
        })];

    private static string Insert(string at, string extra)
    {
        Assert.Equal(2, SqlFamilyExternalAppointments.SelectSql.Split(at).Length);
        return SqlFamilyExternalAppointments.SelectSql.Replace(at, extra + at);
    }

    private static string ArrangementSql(Guid appointmentId, Guid linkId, int number, string action) => $"""
        INSERT INTO dbo.citas_externas_encargos (id, centro_id, cita_id, ambito_codigo, numero, accion_codigo, vinculo_id, actor_perfil_codigo, fecha_cita, cambiado_en)
        SELECT NEWID(), e.centro_id, e.id, 'TRANSPORTE', {number}, '{action}', '{linkId}', 'FAMILIAR', e.fecha, SYSUTCDATETIME() FROM dbo.citas_externas e WHERE e.id = '{appointmentId}';

        """;

    [Fact]
    public async Task SiUnaPersonaSueltaYOtraToma_AMitadDeLaLectura_LaPantallaNoFalla_YALaSiguienteSaleLoNuevo()
    {
        var setup = await OpenSetupAsync("Residente Encargos Carrera");
        var viewer = new Relative(setup.Subject, setup.LinkId);
        Relative[] pair = [await AddRelativeAsync(setup, "Primera Carrera"), await AddRelativeAsync(setup, "Segunda Carrera")];
        var id = await RegisterAsync(setup, 5);
        var other = await RegisterAsync(setup, 6);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        // La consulta recorre los vínculos en el orden de SQL Server, que no es el de .NET.
        var firstLink = await connection.ExecuteScalarAsync<Guid>("SELECT MIN(id) FROM dbo.residentes_familiares WHERE id IN @links", new { links = pair.Select(p => p.LinkId) });
        var first = pair.Single(p => p.LinkId == firstLink);
        var second = pair.Single(p => p.LinkId != firstLink);
        await ActAsync(first, id, ExternalArrangementScope.Transporte);
        await ActAsync(second, other, ExternalArrangementScope.Transporte);

        // Leído el encargo de la primera persona, lo suelta y lo toma la segunda, a la que aún no se ha preguntado: los dos quedan apuntados.
        var racing = Insert("SET @holder = (SELECT MIN(LinkId) FROM @seen WHERE LinkId > @holder);",
            $"IF @holder = '{first.LinkId}' BEGIN {ArrangementSql(id, first.LinkId, 2, "SOLTAR")}{ArrangementSql(id, second.LinkId, 3, "ME_ENCARGO")} END;\n");
        var during = (await RunAsync(connection, racing, setup, viewer.LinkId)).ToDictionary(r => r.Id);
        Assert.Equal(2, during.Count);
        Assert.Equal("ANOTHER", during[id].TransportHolder);
        Assert.Equal("ANOTHER", during[other].TransportHolder);

        Assert.Equal(ExternalFamilyHolder.Another, (await ListAsync(first))[id].TransportHolder);
        Assert.Equal(ExternalFamilyHolder.You, (await ListAsync(second))[id].TransportHolder);
    }

    [Fact]
    public async Task QuienSeEncargaMientrasLee_NoRecibeQueSuEncargoYaNoCuenta()
    {
        var setup = await OpenSetupAsync("Residente Encargos Otra Pestana");
        var id = await RegisterAsync(setup, 5);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();

        // Se encarga desde otra pestaña cuando ya se ha leído quién se encarga: sale lo anterior (nadie), no «ya no cuenta».
        var racing = Insert("SELECT e.id AS Id,", ArrangementSql(id, setup.LinkId, 1, "ME_ENCARGO"));
        Assert.Equal("NOBODY", Assert.Single(await RunAsync(connection, racing, setup, setup.LinkId)).TransportHolder);
        Assert.Equal("YOU", Assert.Single(await RunAsync(connection, SqlFamilyExternalAppointments.SelectSql, setup, setup.LinkId)).TransportHolder);
    }

    [Fact]
    public async Task ConElUsuarioLimitado_CadaFamiliaLeeLoSuyo_YNadaDeOtroCentro()
    {
        var mine = await OpenSetupAsync("Residente Encargos Limitado Uno");
        var theirs = await OpenSetupAsync("Residente Encargos Limitado Dos");
        var sibling = await AddRelativeAsync(mine, "Hermana Limitada");
        var id = await RegisterAsync(mine, 5);
        var foreign = await RegisterAsync(theirs, 5);
        await ActAsync(new Relative(mine.Subject, mine.LinkId), id, ExternalArrangementScope.Transporte);
        await ActAsync(sibling, id, ExternalArrangementScope.Acompanante);
        await ActAsync(new Relative(theirs.Subject, theirs.LinkId), foreign, ExternalArrangementScope.Transporte);

        using (var admin = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await admin.ExecuteAsync($"""
                IF DATABASE_PRINCIPAL_ID(N'{LimitedUser}') IS NULL CREATE USER {LimitedUser} WITHOUT LOGIN;
                IF IS_ROLEMEMBER(N'residapp_aplicacion', N'{LimitedUser}') = 0 ALTER ROLE residapp_aplicacion ADD MEMBER {LimitedUser};
                IF IS_ROLEMEMBER(N'db_datareader', N'{LimitedUser}') = 0 ALTER ROLE db_datareader ADD MEMBER {LimitedUser};
                """);
        }

        // Sin pool ni MARS: ver RlsCentroTests (EXECUTE AS no se lleva bien con conexiones reutilizadas).
        var impersonable = new SqlConnectionStringBuilder(TestDatabase.ConnectionString) { Pooling = false, MultipleActiveResultSets = false }.ConnectionString;
        var query = await QueryAsync(mine.Subject);
        using var connection = await new SqlConnectionFactory(impersonable, new FixedTenant(new TenantScope(mine.Subject, query.AmbitoPerfilId))).OpenAsync();
        await connection.ExecuteAsync($"EXECUTE AS USER = N'{LimitedUser}'");
        Assert.Equal(0, await connection.ExecuteScalarAsync<int>("SELECT IS_MEMBER(N'db_owner')"));

        Assert.Equal(new HolderRow { Id = id, TransportHolder = "YOU", CompanionHolder = "ANOTHER" }, Assert.Single(await RunAsync(connection, SqlFamilyExternalAppointments.SelectSql, mine, mine.LinkId)));
        Assert.Empty(await RunAsync(connection, SqlFamilyExternalAppointments.SelectSql, theirs, theirs.LinkId));
    }

    /// <summary>La base lee por versiones (READ_COMMITTED_SNAPSHOT, como Azure) y una lectura normal no espera a una fila bloqueada. Mientras exista, en las conexiones con su nombre espera
    /// solo la lectura de los encargos, que va directa a los de su centro; todo lo demás sigue leyendo por versiones. Con REPEATABLE READ esperaba la lectura entera y retenía filas de otras
    /// familias (con la base recién creada recorre las tablas enteras): se interbloqueaba con otras pruebas.
    /// Lo que se limita es la espera por un bloqueo (error 1222) y no el tiempo total: en una base recién creada, preparar la consulta tarda hasta 2 segundos sin que nada la bloquee.</summary>
    private sealed class WaitingForArrangementLocks : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
    {
        private static readonly string LockingSql = "SET LOCK_TIMEOUT 1000;\n" + Insert(" ON taken.centro_id", " WITH (READCOMMITTEDLOCK, FORCESEEK)");

        private readonly string name = $"encargos-{Guid.NewGuid():N}";
        private readonly List<IDisposable> subscriptions = [];

        public WaitingForArrangementLocks() => subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));

        public SqlConnectionFactory Connections => new(new SqlConnectionStringBuilder(TestDatabase.ConnectionString) { ApplicationName = name }.ConnectionString);

        /// <summary>Lecturas que han fallado por esperar a la fila, y no por otra causa.</summary>
        public int LockTimeouts { get; private set; }

        public void OnNext(DiagnosticListener listener)
        {
            if (listener.Name == "SqlClientDiagnosticListener")
            {
                subscriptions.Add(listener.Subscribe(this));
            }
        }

        public void OnNext(KeyValuePair<string, object?> item)
        {
            if (item.Value is SqlClientCommandBefore { Command: { } command } && IsMine(command))
            {
                command.CommandText = command.CommandText.Replace(SqlFamilyExternalAppointments.SelectSql, LockingSql, StringComparison.Ordinal);
            }
            else if (item.Value is SqlClientCommandError { Exception: SqlException { Number: 1222 }, Command: { } failed } && IsMine(failed))
            {
                LockTimeouts++;
            }
        }

        private bool IsMine(SqlCommand command) => command.Connection.ConnectionString.Contains(name, StringComparison.Ordinal);

        public void OnCompleted()
        {
        }

        public void OnError(Exception error)
        {
        }

        public void Dispose() => subscriptions.ForEach(s => s.Dispose());
    }

    [Fact]
    public async Task SiNoSePuedeLeerQuienSeEncarga_LaLecturaFalla_YNoDiceQueNoSeEncargaNadie()
    {
        var setup = await OpenSetupAsync("Residente Encargos Ilegible");
        var ana = new Relative(setup.Subject, setup.LinkId);
        var id = await RegisterAsync(setup, 5);
        await ActAsync(ana, id, ExternalArrangementScope.Transporte);
        using var waiting = new WaitingForArrangementLocks();
        var query = await QueryAsync(ana.Subject);

        // Sin nada bloqueado, la misma lectura funciona: lo que falla después es por la fila.
        Assert.True((await Family(ana.Subject, waiting.Connections).ListAsync(query, ana.LinkId)).Ok);
        Assert.True((await Family(ana.Subject, waiting.Connections).FindAsync(query, ana.LinkId, id)).Ok);

        // La fila del encargo, bloqueada por una escritura sin confirmar: el paso que lee quién se encarga se cansa de esperarla.
        using (var blocker = await TestDatabase.ConnectionFactory.OpenAsync())
        using (var transaction = blocker.BeginTransaction())
        {
            await blocker.ExecuteAsync(ArrangementSql(id, ana.LinkId, 2, "SOLTAR"), transaction: transaction);
            Assert.Equal(ApplicationFailureCode.Unavailable, (await Family(ana.Subject, waiting.Connections).ListAsync(query, ana.LinkId)).Error?.Code);
            Assert.Equal(ApplicationFailureCode.Unavailable, (await Family(ana.Subject, waiting.Connections).FindAsync(query, ana.LinkId, id)).Error?.Code);
        }

        Assert.Equal(2, waiting.LockTimeouts);
        Assert.Equal(ExternalFamilyHolder.You, (await ListAsync(ana))[id].TransportHolder);
    }

    [Fact]
    public async Task SiFallaLaPreguntaPorUnaPersona_LaConsultaFalla_YNoSigueConLasDemas()
    {
        var setup = await OpenSetupAsync("Residente Encargos Pregunta Ilegible");
        var sibling = await AddRelativeAsync(setup, "Hermana Ilegible");
        var id = await RegisterAsync(setup, 5);
        await ActAsync(sibling, id, ExternalArrangementScope.Transporte);

        // Aquí los encargos sí se leen; lo bloqueado es la autorización de quien se encarga, que solo mira la función. Con LOCK_TIMEOUT el error llega a la consulta, que podría capturarlo. REPEATABLE READ, para que espere (la base lee por versiones); sin transacción, cada paso suelta lo suyo al acabar.
        using (var blocker = await TestDatabase.ConnectionFactory.OpenAsync())
        using (var transaction = blocker.BeginTransaction())
        {
            await blocker.ExecuteAsync("""
                INSERT INTO dbo.familiares_autorizaciones_cambios (id, centro_id, vinculo_id, numero, estado_codigo, valida_hasta, motivo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (NEWID(), @centerId, @linkId, 3, 'SUSPENDIDA', NULL, N'Prueba', @accountId, 'ADMINISTRACION', SYSUTCDATETIME())
                """, new { centerId = setup.Admin.CenterId.Value, linkId = sibling.LinkId, accountId = setup.Admin.AccountId.Value }, transaction);
            using var reader = await TestDatabase.ConnectionFactory.OpenAsync();
            var error = await Assert.ThrowsAsync<SqlException>(() => RunAsync(reader, "SET TRANSACTION ISOLATION LEVEL REPEATABLE READ;\nSET LOCK_TIMEOUT 1000;\n" + SqlFamilyExternalAppointments.SelectSql, setup, setup.LinkId));
            Assert.Equal(1222, error.Number);
        }

        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal("ANOTHER", Assert.Single(await RunAsync(connection, SqlFamilyExternalAppointments.SelectSql, setup, setup.LinkId)).TransportHolder);
    }
}

file sealed class FixedFamilySessionIdentityProvider(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
