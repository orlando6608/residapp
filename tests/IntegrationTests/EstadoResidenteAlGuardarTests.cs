using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Residents;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Un registro que coincide con la baja o el traslado del residente. La autorización se comprueba al empezar la petición; estas pruebas miran
/// qué se guarda si el residente cambia antes de escribir: se escribe con los datos que la autorización dejó antes del cambio. En las pruebas «a medias»
/// la baja o el traslado son los reales de la aplicación y siguen sin terminar cuando llega la escritura. El registro se rechaza y no queda nada escrito.
/// </summary>
public class EstadoResidenteAlGuardarTests
{
    private sealed record Seed(SeededProfile Admin, SeededProfile Nurse, ResidentId Resident);

    private static async Task<Seed> SeedAsync()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Residente Estado Al Guardar");
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        return new Seed(admin, nurse, resident);
    }

    /// <summary>Otra unidad del centro, concedida a la Administración para que pueda trasladar a ella.</summary>
    private static async Task<UnitId> AddDestinationAsync(Seed seed)
    {
        var destination = await AdministracionResidentesTests.AddUnitAsync(seed.Admin.CenterId);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, SYSUTCDATETIME(), @AccountId)
            """, new { seed.Admin.ProfileScopeId, CenterId = seed.Admin.CenterId.Value, UnitId = destination.Value, AccountId = seed.Admin.AccountId.Value });
        return destination;
    }

    private static async Task TransferAsync(Seed seed, UnitId destination)
    {
        var transfer = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new AdminSession(seed.Admin.ExternalSubject),
            new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));
        var moved = await transfer.TransferAsync(new TransferResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, seed.Admin.UnitId, destination, null, null, Guid.NewGuid()));
        Assert.True(moved.Ok, moved.Error?.Message);
    }

    private static async Task DischargeAsync(Seed seed)
    {
        var result = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia."));
        Assert.True(result.Ok, result.Error?.Message);
    }

    /// <summary>Lo que el caso de uso pasa al repositorio tras autorizar, con la unidad que el residente tenía en ese momento.</summary>
    private static RegisterClinicalEventInput EventInput(Seed seed) => new(
        seed.Nurse.AccountId, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident,
        "Tos productiva desde la mañana.", DailyChangeClassification.Ordinario, null, Guid.NewGuid());

    /// <summary>La escritura que sigue a la autorización, con el rechazo ya traducido a lo que ve la persona.</summary>
    private static Task<ApplicationResult<ClinicalEventResult>> RegisterAsync(RegisterClinicalEventInput input) =>
        ApplicationResultRunner.RunAsync(() => new SqlClinicalEventRepository(TestDatabase.ConnectionFactory).RegisterAsync(input));

    private static async Task AssertRejectedAsync(Func<Task> write) =>
        Assert.Equal("RESIDENT_CHANGED_WHILE_REGISTERING", (await Assert.ThrowsAsync<DomainValidationException>(write)).Message);

    /// <summary>Espera a que otra transacción tenga bloqueada la ficha del residente: la misma consulta que ella, saltándose lo bloqueado.</summary>
    private static async Task WaitUntilResidentLockedAsync(Seed seed)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var limit = DateTime.UtcNow.AddSeconds(30);
        while (await connection.QuerySingleOrDefaultAsync<string>(
            "SELECT estado FROM dbo.residentes WITH (UPDLOCK, ROWLOCK, READPAST) WHERE id = @ResidentId AND centro_id = @CenterId",
            new { ResidentId = seed.Resident.Value, CenterId = seed.Admin.CenterId.Value }) is not null)
        {
            Assert.True(DateTime.UtcNow < limit, "La ficha del residente no ha llegado a quedar bloqueada");
            await Task.Delay(100);
        }
    }

    private static async Task<T> ScalarAsync<T>(string sql, Seed seed)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<T>(sql, new { ResidentId = seed.Resident.Value }) ?? throw new InvalidOperationException("Sin resultado.");
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_registrado_con_la_baja_a_medias_no_deja_un_episodio_abierto_en_un_residente_de_baja()
    {
        var seed = await SeedAsync();

        // Retiene la fila de ubicación: la baja la pide justo después de comprobar que no hay episodios abiertos, y ahí se queda esperando.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.intervalos_ubicacion_residente WITH (UPDLOCK, ROWLOCK) WHERE residente_id = @ResidentId AND vigente_hasta IS NULL",
            new { ResidentId = seed.Resident.Value }, holding);

        var input = EventInput(seed);
        var discharge = Task.Run(() => DischargeAsync(seed));
        await WaitUntilResidentLockedAsync(seed);

        var register = Task.Run(() => RegisterAsync(input));
        await Task.WhenAny(register, Task.Delay(1500));
        Assert.False(register.IsCompleted, "El registro tiene que esperar a la baja que está a medias");
        holding.Commit();

        await discharge.WaitAsync(TimeSpan.FromSeconds(30));
        var registered = await register.WaitAsync(TimeSpan.FromSeconds(30));

        // La baja va primero: el registro la espera y, al ver al residente de baja, se rechaza con su motivo.
        Assert.False(registered.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, registered.Error!.Code);
        Assert.StartsWith("No se ha guardado", registered.Error.Message);
        var state = await ScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @ResidentId", seed);
        var open = await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId AND estado_codigo <> 'CERRADO'", seed);
        Assert.False(state == "INACTIVE" && open > 0, $"Residente de baja con {open} episodio(s) abierto(s)");
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_registrado_con_el_traslado_a_medias_lo_espera_y_se_rechaza()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);

        // Retiene la fila de ubicación: el traslado la pide después de bloquear la ficha del residente, y ahí se queda esperando.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.intervalos_ubicacion_residente WITH (UPDLOCK, ROWLOCK) WHERE residente_id = @ResidentId AND vigente_hasta IS NULL",
            new { ResidentId = seed.Resident.Value }, holding);

        var input = EventInput(seed);
        var transfer = Task.Run(() => TransferAsync(seed, destination));
        await WaitUntilResidentLockedAsync(seed);

        var register = Task.Run(() => RegisterAsync(input));
        await Task.WhenAny(register, Task.Delay(1500));
        Assert.False(register.IsCompleted, "El registro tiene que esperar al traslado que está a medias");
        holding.Commit();

        await transfer.WaitAsync(TimeSpan.FromSeconds(30));
        var registered = await register.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(registered.Ok);
        Assert.StartsWith("No se ha guardado", registered.Error!.Message);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cambio_autorizado_antes_de_la_baja_no_se_guarda_despues()
    {
        var seed = await SeedAsync();
        var input = EventInput(seed);
        await DischargeAsync(seed);

        await AssertRejectedAsync(() => new SqlClinicalEventRepository(TestDatabase.ConnectionFactory).RegisterAsync(input));

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cierre_diario_autorizado_antes_de_la_baja_no_se_guarda_despues()
    {
        var seed = await SeedAsync();
        var input = new RegisterDailyClosureInput(
            seed.Nurse.AccountId, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident, DailyClosureType.SinCambios, null, Guid.NewGuid());
        await DischargeAsync(seed);

        await AssertRejectedAsync(() => new SqlDailyClosureRepository(TestDatabase.ConnectionFactory).RegisterAsync(input));

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cambio_de_auxiliar_autorizado_antes_de_la_baja_no_se_guarda_despues()
    {
        var seed = await SeedAsync();
        var input = new RegisterDailyChangeInput(
            seed.Nurse.AccountId, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident,
            [new DailyChangeAreaInput(DailyChangeAreaCode.DolorMalestar, [], "Se queja de dolor en la rodilla derecha")],
            null, DailyChangeClassification.Ordinario, null, null, Guid.NewGuid());
        await DischargeAsync(seed);

        await AssertRejectedAsync(() => new SqlDailyClosureRepository(TestDatabase.ConnectionFactory).RegisterChangeAsync(input));

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cambio_autorizado_antes_del_traslado_no_deja_un_episodio_en_la_unidad_antigua()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);
        var input = EventInput(seed);
        await TransferAsync(seed, destination);

        await AssertRejectedAsync(() => new SqlClinicalEventRepository(TestDatabase.ConnectionFactory).RegisterAsync(input));

        Assert.Equal(0, await ScalarAsync<int>($"""
            SELECT COUNT(*) FROM dbo.eventos_asistenciales
             WHERE residente_id = @ResidentId AND estado_codigo <> 'CERRADO' AND unidad_id <> '{destination.Value}'
            """, seed));
    }

    // ---- Lo que quedaba por probar: el orden inverso, la doble pulsación, la suspensión a medias y los cierres de Auxiliar. ----

    /// <summary>Retiene la ficha del residente: lo que se pida después se pone en cola detrás, y al soltarla pasa por orden de llegada.</summary>
    private static async Task<(System.Data.IDbConnection Connection, System.Data.IDbTransaction Transaction)> HoldResidentAsync(Seed seed)
    {
        var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var transaction = connection.BeginTransaction();
        await connection.ExecuteScalarAsync<string>(
            "SELECT estado FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId AND centro_id = @CenterId",
            new { ResidentId = seed.Resident.Value, CenterId = seed.Admin.CenterId.Value }, transaction);
        return (connection, transaction);
    }

    private static async Task<int> OpenEventsOutsideCurrentUnitAsync(Seed seed) => await ScalarAsync<int>("""
        SELECT COUNT(*) FROM dbo.eventos_asistenciales e
         WHERE e.residente_id = @ResidentId AND e.estado_codigo <> 'CERRADO'
           AND e.unidad_id <> (SELECT unidad_id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId AND vigente_hasta IS NULL)
        """, seed);

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_que_llega_antes_que_el_traslado_se_traslada_con_el_residente()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);
        var input = EventInput(seed);
        var (holder, holding) = await HoldResidentAsync(seed);
        using var _ = holder;

        var register = Task.Run(() => RegisterAsync(input));
        await Task.Delay(1500);
        var transfer = Task.Run(() => TransferAsync(seed, destination));
        await Task.Delay(1500);
        holding.Commit();

        await transfer.WaitAsync(TimeSpan.FromSeconds(30));
        var registered = await register.WaitAsync(TimeSpan.FromSeconds(30));

        // Sea cual sea el orden en que se resolvió, no queda un episodio abierto en la unidad anterior.
        Assert.Equal(0, await OpenEventsOutsideCurrentUnitAsync(seed));
        Assert.Equal(registered.Ok ? 1 : 0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_que_llega_antes_que_la_baja_no_deja_un_episodio_abierto_en_un_residente_de_baja()
    {
        var seed = await SeedAsync();
        var input = EventInput(seed);
        var (holder, holding) = await HoldResidentAsync(seed);
        using var _ = holder;

        var register = Task.Run(() => RegisterAsync(input));
        await Task.Delay(1500);
        var discharge = Task.Run(() => EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.AltaVoluntaria, "Vuelve con su familia.")));
        await Task.Delay(1500);
        holding.Commit();

        var discharged = await discharge.WaitAsync(TimeSpan.FromSeconds(30));
        var registered = await register.WaitAsync(TimeSpan.FromSeconds(30));

        // O el registro entró primero y la baja se rechazó por el episodio abierto, o la baja entró primero y el registro se rechazó: nunca las dos cosas.
        Assert.True(registered.Ok != discharged.Ok, $"Registro: {registered.Ok}; baja: {discharged.Ok}");
        var state = await ScalarAsync<string>("SELECT estado FROM dbo.residentes WHERE id = @ResidentId", seed);
        var open = await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId AND estado_codigo <> 'CERRADO'", seed);
        Assert.False(state == "INACTIVE" && open > 0, $"Residente de baja con {open} episodio(s) abierto(s)");
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_cambio_registrado_con_la_suspension_a_medias_nunca_queda_despues_de_ella()
    {
        var seed = await SeedAsync();
        var input = EventInput(seed);
        var (holder, holding) = await HoldResidentAsync(seed);
        using var _ = holder;

        var register = Task.Run(() => RegisterAsync(input));
        var suspend = Task.Run(() => EstadoResidenteTests.Build(seed.Admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), "Hospital de referencia.")));
        await Task.Delay(1500);
        holding.Commit();

        var suspended = await suspend.WaitAsync(TimeSpan.FromSeconds(30));
        var registered = await register.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(suspended.Ok, suspended.Error?.Message);
        if (!registered.Ok)
        {
            Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
            return;
        }
        // Si el registro pasó, fue antes de la suspensión: ningún evento nace con el residente ya suspendido.
        Assert.Equal(0, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.eventos_clinicos ec JOIN dbo.suspensiones_residente s ON s.residente_id = ec.residente_id
             WHERE ec.residente_id = @ResidentId AND ec.ocurrido_en > s.iniciada_en
            """, seed));
    }

    /// <summary>Activar el protocolo no bloquea la ficha del residente: la suspensión tiene que esperar a la activación que está a medias, no leer el episodio como estaba antes.</summary>
    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task La_suspension_espera_a_un_protocolo_urgente_a_medio_activar_y_se_rechaza()
    {
        var seed = await SeedAsync();
        var eventId = (await RegisterAsync(EventInput(seed))).Value!.EventId;
        await EnfermeriaApplicationServiceTests.StartAndSaveAsync(seed.Nurse, eventId);
        using var activating = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = activating.BeginTransaction();
        await activating.ExecuteAsync("UPDATE dbo.eventos_asistenciales SET estado_codigo = 'PROTOCOLO_URGENTE', revision = revision + 1 WHERE id = @eventId",
            new { eventId }, transaction);

        var suspend = Task.Run(() => SuspendAsync(seed));
        await Task.Delay(1500);
        var waited = !suspend.IsCompleted;
        transaction.Commit();
        var suspended = await suspend.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.True(waited, "La suspensión no esperó a la activación.");
        Assert.Equal(ApplicationResultRunner.SuspendUnfinishedReferralMessage, suspended.Error?.Message);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Activar_el_protocolo_y_suspender_a_la_vez_nunca_dejan_las_dos_cosas()
    {
        var all = new List<(Seed Seed, Guid EventId, int Revision)>();
        for (var i = 0; i < 12; i++)
        {
            var seed = await SeedAsync();
            var eventId = (await RegisterAsync(EventInput(seed))).Value!.EventId;
            all.Add((seed, eventId, await EnfermeriaApplicationServiceTests.StartAndSaveAsync(seed.Nurse, eventId)));
        }

        var results = await Task.WhenAll(all.Select(async x =>
        {
            var activate = Task.Run(() => EnfermeriaApplicationServiceTests.BuildService(x.Seed.Nurse.ExternalSubject)
                .ActivateUrgentProtocolAsync(EnfermeriaApplicationServiceTests.ActivateCommand(x.Seed.Nurse, x.EventId, x.Revision)));
            var suspend = Task.Run(() => SuspendAsync(x.Seed));
            return (Activated: await activate, Suspended: await suspend);
        })).WaitAsync(TimeSpan.FromSeconds(60));

        Assert.All(results, r =>
        {
            Assert.True(r.Activated.Ok != r.Suspended.Ok, $"Protocolo: {r.Activated.Error?.Message ?? "activado"}; suspensión: {r.Suspended.Error?.Message ?? "hecha"}");
            Assert.Equal(r.Activated.Ok ? ApplicationResultRunner.SuspendUnfinishedReferralMessage : ApplicationResultRunner.ResidentSuspendedMessage,
                (r.Activated.Ok ? r.Suspended.Error : r.Activated.Error)!.Message);
        });
    }

    private static Task<ApplicationResult<bool>> SuspendAsync(Seed seed) =>
        EstadoResidenteTests.Build(seed.Admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), "Hospital de referencia."));

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_pulsaciones_a_la_vez_del_mismo_registro_guardan_un_solo_evento()
    {
        var seed = await SeedAsync();
        var input = EventInput(seed);
        var (holder, holding) = await HoldResidentAsync(seed);
        using var _ = holder;

        var first = Task.Run(() => RegisterAsync(input));
        var second = Task.Run(() => RegisterAsync(input));
        await Task.Delay(1500);
        holding.Commit();

        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
        Assert.Contains(results, r => r.Ok);
    }

    [Fact]
    public async Task Reintentar_un_registro_ya_guardado_tras_la_baja_no_lo_duplica_y_devuelve_el_mismo_evento()
    {
        var seed = await SeedAsync();
        var input = EventInput(seed);
        var saved = await RegisterAsync(input);
        Assert.True(saved.Ok, saved.Error?.Message);
        var died = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
        Assert.True(died.Ok, died.Error?.Message);

        var retried = await RegisterAsync(input);

        Assert.True(retried.Ok, retried.Error?.Message);
        Assert.Equal(saved.Value!.EventId, retried.Value!.EventId);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cambio_de_habitacion_en_la_misma_unidad_no_impide_guardar_un_registro_ya_autorizado()
    {
        var seed = await SeedAsync();
        var estructura = AdministracionResidentesTests.BuildEstructura(seed.Admin.ExternalSubject);
        var roomId = (await estructura.CreateRoomAsync(new CreateRoomCommand(seed.Admin.ProfileScopeId, seed.Admin.CenterId, Guid.NewGuid(), seed.Admin.UnitId, "Habitación 11"))).Value;
        var placeId = (await estructura.CreatePlaceAsync(new CreatePlaceCommand(seed.Admin.ProfileScopeId, seed.Admin.CenterId, Guid.NewGuid(), roomId, "Cama A"))).Value;
        var input = EventInput(seed);
        var transfer = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new AdminSession(seed.Admin.ExternalSubject),
            new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));
        var moved = await transfer.TransferAsync(new TransferResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, seed.Admin.UnitId, seed.Admin.UnitId, roomId, placeId, Guid.NewGuid()));
        Assert.True(moved.Ok, moved.Error?.Message);

        var registered = await RegisterAsync(input);

        Assert.True(registered.Ok, registered.Error?.Message);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.eventos_asistenciales WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cierre_diario_autorizado_antes_del_traslado_no_se_guarda_despues()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);
        var input = new RegisterDailyClosureInput(
            seed.Nurse.AccountId, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident, DailyClosureType.SinCambios, null, Guid.NewGuid());
        await TransferAsync(seed, destination);

        await AssertRejectedAsync(() => new SqlDailyClosureRepository(TestDatabase.ConnectionFactory).RegisterAsync(input));

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @ResidentId", seed));
    }

    [Fact]
    public async Task Un_cambio_de_auxiliar_autorizado_antes_del_traslado_no_se_guarda_despues()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);
        var input = new RegisterDailyChangeInput(
            seed.Nurse.AccountId, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident,
            [new DailyChangeAreaInput(DailyChangeAreaCode.DolorMalestar, [], "Se queja de dolor en la rodilla derecha")],
            null, DailyChangeClassification.Ordinario, null, null, Guid.NewGuid());
        await TransferAsync(seed, destination);

        await AssertRejectedAsync(() => new SqlDailyClosureRepository(TestDatabase.ConnectionFactory).RegisterChangeAsync(input));

        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @ResidentId", seed));
    }

    [Theory]
    // Se deja así por decisión de Orlando (2026-12-12): la valoración es de quien la firmó. Falta que CJ lo confirme (confirmaciones-rapidas-cj, 1.3).
    [InlineData(SystemProfile.Enfermeria, "traslado", false)]
    [InlineData(SystemProfile.Enfermeria, "traslado", true)]
    [InlineData(SystemProfile.Enfermeria, "baja", false)]
    [InlineData(SystemProfile.Enfermeria, "baja", true)]
    [InlineData(SystemProfile.Medicina, "traslado", false)]
    [InlineData(SystemProfile.Medicina, "traslado", true)]
    [InlineData(SystemProfile.Medicina, "baja", false)]
    [InlineData(SystemProfile.Medicina, "baja", true)]
    public async Task Una_valoracion_de_antes_del_traslado_o_de_la_baja_la_corrige_o_rectifica_quien_la_firmo(SystemProfile profile, string change, bool rectify)
    {
        var seed = await SeedAsync();
        var nurse = seed.Nurse;
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var registered = await RegisterAsync(EventInput(seed));
        Assert.True(registered.Ok, registered.Error?.Message);
        var eventId = registered.Value!.EventId;
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        ApplicationResult<int> closed;
        if (profile == SystemProfile.Medicina)
        {
            Assert.True((await nursing.EscalateClinicalEventAsync(EnfermeriaApplicationServiceTests.EscalateCommand(nurse, eventId, revision))).Ok);
            closed = await MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject).CloseMedicalEventAsync(new CloseMedicalEventCommand(
                doctor.ProfileScopeId, doctor.CenterId, eventId, await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(doctor, eventId), Guid.NewGuid(),
                FamilyCommunicationDecision.NoComunicar, null, null));
        }
        else
        {
            closed = await nursing.CloseClinicalEventAsync(EnfermeriaApplicationServiceTests.CloseCommand(nurse, eventId, revision, Guid.NewGuid()));
        }

        Assert.True(closed.Ok, closed.Error?.Message);
        if (change == "traslado")
        {
            await TransferAsync(seed, await AddDestinationAsync(seed));
        }
        else
        {
            await DischargeAsync(seed);
        }

        var author = profile == SystemProfile.Medicina ? doctor : nurse;
        // Sin ventana de corrección, la misma valoración se rectifica.
        var window = rectify ? TimeSpan.Zero : (TimeSpan?)null;
        var rectification = new RectifyAssessmentCommand(
            author.ProfileScopeId, author.CenterId, eventId, 0, "La crepitación era en la base izquierda.", "Lado equivocado.", profile);
        var medicine = MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject, window);
        nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject, window);
        var result = (profile, rectify) switch
        {
            (SystemProfile.Medicina, true) => await medicine.RectifyAssessmentAsync(rectification),
            (SystemProfile.Medicina, false) => await medicine.CorrectMedicalAssessmentAsync(new CorrectMedicalAssessmentCommand(
                author.ProfileScopeId, author.CenterId, eventId, 0, "Lado equivocado.", "Crepitantes en base izquierda.", "Posible infección respiratoria.",
                "Se solicita radiografía.", null, null, null, 96, null, 91, null, null, null, null, null, null)),
            (_, true) => await nursing.RectifyAssessmentAsync(rectification),
            _ => await nursing.CorrectNursingAssessmentAsync(new CorrectNursingAssessmentCommand(
                author.ProfileScopeId, author.CenterId, eventId, 0, "Lado equivocado.", "Crepitantes en base izquierda.",
                null, null, null, null, 37.8m, 130, 80, 92, 22, 93, null, null, null, null, null, null)),
        };

        Assert.True(result.Ok, result.Error?.Message);
        Assert.Equal(1, await EnfermeriaApplicationServiceTests.CountAuditAsync(eventId, (profile, rectify) switch
        {
            (_, true) => "ASSESSMENT_RECTIFY",
            (SystemProfile.Medicina, _) => "MEDICAL_ASSESSMENT_CORRECT",
            _ => "NURSING_ASSESSMENT_CORRECT",
        }));
    }

    [Theory]
    [InlineData("traslado")]
    [InlineData("fallecimiento")]
    public async Task Una_valoracion_en_curso_autorizada_antes_del_traslado_o_del_fallecimiento_no_se_guarda_despues(string change)
    {
        var seed = await SeedAsync();
        var registered = await RegisterAsync(EventInput(seed));
        Assert.True(registered.Ok, registered.Error?.Message);
        var eventId = registered.Value!.EventId;
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(seed.Nurse, eventId);
        var input = new SaveNursingAssessmentInput(seed.Nurse.AccountId, seed.Nurse.CenterId, eventId, revision, new NursingAssessmentContent(
            "Escrito después del cambio.", null, null, null, null, new VitalSigns(null, null, null, null, null, null, null, null, null, null, null, null)));
        if (change == "traslado")
        {
            await TransferAsync(seed, await AddDestinationAsync(seed));
        }
        else
        {
            var died = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
                seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
            Assert.True(died.Ok, died.Error?.Message);
        }

        var saved = await ApplicationResultRunner.RunAsync(() => new SqlNursingAssessmentRepository(TestDatabase.ConnectionFactory).SaveAsync(input));

        Assert.False(saved.Ok, $"Se ha guardado la valoración después del cambio ({change}).");
        Assert.Equal(ApplicationFailureCode.Conflict, saved.Error!.Code);
        Assert.Equal("Crepitantes en base derecha.", await ScalarAsync<string>(
            "SELECT hallazgos FROM dbo.valoraciones_enfermeria WHERE residente_id = @ResidentId", seed));
        Assert.Equal(1, await EnfermeriaApplicationServiceTests.CountAuditAsync(eventId, "NURSING_ASSESSMENT_SAVE"));
    }

    // ---- Las indicaciones de Medicina: si el episodio ha cambiado de unidad, quien lo tenía autorizado ya no confirma ni registra nada en él. ----

    private static async Task<(Seed Seed, MedicalIndicationSummary Indication)> SeedIndicationAsync(bool read)
    {
        var seed = await SeedAsync();
        var nurse = seed.Nurse;
        var doctor = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Medicina, nurse.CenterId, nurse.UnitId);
        var registered = await RegisterAsync(EventInput(seed));
        Assert.True(registered.Ok, registered.Error?.Message);
        var eventId = registered.Value!.EventId;
        var nursing = EnfermeriaApplicationServiceTests.BuildService(nurse.ExternalSubject);
        var revision = await EnfermeriaApplicationServiceTests.StartAndSaveAsync(nurse, eventId);
        Assert.True((await nursing.EscalateClinicalEventAsync(EnfermeriaApplicationServiceTests.EscalateCommand(nurse, eventId, revision))).Ok);
        Assert.True((await MedicinaApplicationServiceTests.BuildMedicina(doctor.ExternalSubject).RegisterMedicalIndicationAsync(
            MedicinaApplicationServiceTests.Indication(doctor, eventId, await MedicinaApplicationServiceTests.StartAndSaveMedicalAsync(doctor, eventId)))).Ok);
        async Task<MedicalIndicationSummary> IndicationAsync() =>
            Assert.Single((await EnfermeriaApplicationServiceTests.DetailAsync(nurse, eventId)).Medical.Indications);
        var indication = await IndicationAsync();
        if (read)
        {
            Assert.True((await nursing.RecordIndicationProgressAsync(new RecordIndicationProgressCommand(
                nurse.ProfileScopeId, nurse.CenterId, eventId, indication.Id, indication.Revision))).Ok);
            indication = await IndicationAsync();
        }
        return (seed, indication);
    }

    /// <summary>Lo que sigue a la autorización, con la unidad que el episodio tenía en ese momento. Sin resultado (null), confirma la lectura.</summary>
    private static Task<ApplicationResult<int>> RecordIndicationAsync(Seed seed, MedicalIndicationSummary indication, bool? done)
    {
        var repository = new SqlMedicalIndicationRepository(TestDatabase.ConnectionFactory);
        var nurse = seed.Nurse;
        return ApplicationResultRunner.RunAsync(() => done is { } value
            ? repository.ResolveAsync(new ResolveMedicalIndicationInput(nurse.AccountId, nurse.CenterId, seed.Resident, nurse.UnitId, indication.Id,
                indication.Revision, new MedicalIndicationOutcome(value, value ? null : "La residente lo rechaza.")))
            : repository.AcknowledgeAsync(new AcknowledgeMedicalIndicationInput(
                nurse.AccountId, nurse.CenterId, seed.Resident, nurse.UnitId, indication.Id, indication.Revision)));
    }

    private static async Task AssertIndicationUntouchedAsync(Seed seed, MedicalIndicationSummary indication, bool? done)
    {
        Assert.Equal($"{(done is null ? "PENDIENTE_LECTURA" : "LEIDA")} {indication.Revision}", await ScalarAsync<string>(
            "SELECT CONCAT(estado_codigo, ' ', revision) FROM dbo.indicaciones_medicas WHERE residente_id = @ResidentId", seed));
        Assert.Equal(0, await EnfermeriaApplicationServiceTests.CountAuditAsync(indication.Id, done switch
        {
            null => "MEDICAL_INDICATION_READ",
            true => "MEDICAL_INDICATION_DONE",
            false => "MEDICAL_INDICATION_NOT_DONE",
        }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Una_indicacion_autorizada_antes_del_traslado_no_se_confirma_ni_se_registra_despues(bool? done)
    {
        var (seed, indication) = await SeedIndicationAsync(read: done is not null);
        await TransferAsync(seed, await AddDestinationAsync(seed));

        var recorded = await RecordIndicationAsync(seed, indication, done);

        Assert.False(recorded.Ok, "Se ha guardado después del traslado.");
        Assert.Equal(ApplicationFailureCode.Conflict, recorded.Error!.Code);
        Assert.Equal(ApplicationResultRunner.ResidentChangedMessage, recorded.Error.Message);
        await AssertIndicationUntouchedAsync(seed, indication, done);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_indicacion_con_el_traslado_a_medias_lo_espera_y_se_rechaza(bool? done)
    {
        var (seed, indication) = await SeedIndicationAsync(read: done is not null);
        var destination = await AddDestinationAsync(seed);

        // Retiene la fila de ubicación: el traslado la pide después de bloquear la ficha del residente, y ahí se queda esperando.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.intervalos_ubicacion_residente WITH (UPDLOCK, ROWLOCK) WHERE residente_id = @ResidentId AND vigente_hasta IS NULL",
            new { ResidentId = seed.Resident.Value }, holding);
        var transfer = Task.Run(() => TransferAsync(seed, destination));
        await WaitUntilResidentLockedAsync(seed);

        var record = Task.Run(() => RecordIndicationAsync(seed, indication, done));
        await Task.WhenAny(record, Task.Delay(1500));
        Assert.False(record.IsCompleted, "La indicación tiene que esperar al traslado que está a medias");
        holding.Commit();

        await transfer.WaitAsync(TimeSpan.FromSeconds(30));
        var recorded = await record.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(recorded.Ok);
        Assert.Equal(ApplicationResultRunner.ResidentChangedMessage, recorded.Error!.Message);
        await AssertIndicationUntouchedAsync(seed, indication, done);
    }

    [Fact]
    // Tras un fallecimiento las indicaciones se siguen confirmando (IndicacionesDeFallecidosTests): tampoco se rechaza si coincide con él.
    public async Task Una_indicacion_autorizada_antes_del_fallecimiento_se_confirma_despues()
    {
        var (seed, indication) = await SeedIndicationAsync(read: false);
        var died = await EstadoResidenteTests.Build(seed.Admin.ExternalSubject).DischargeAsync(new DischargeResidentCommand(
            seed.Admin.ProfileScopeId, seed.Admin.CenterId, seed.Resident, Guid.NewGuid(), ResidentDischargeReason.Fallecimiento, null));
        Assert.True(died.Ok, died.Error?.Message);

        var recorded = await RecordIndicationAsync(seed, indication, null);

        Assert.True(recorded.Ok, recorded.Error?.Message);
    }

    // ---- El borrador de basal. Si se quedaba en la unidad anterior no se podía firmar ni empezar otro para el residente. ----

    private static CreateBaselineDraftInput DraftInput(Seed seed) => new(
        seed.Nurse.AccountId, SystemProfile.Enfermeria, seed.Nurse.CenterId, seed.Nurse.UnitId, seed.Resident, BaselineReason.Alta,
        InformationSourceCode.ValoracionDirecta, null, new DateOnly(2026, 9, 28), Guid.NewGuid());

    private static Task<ApplicationResult<CreateBaselineDraftResult>> CreateDraftAsync(CreateBaselineDraftInput input) =>
        ApplicationResultRunner.RunAsync(() => new SqlBaselineRepository(TestDatabase.ConnectionFactory).CreateDraftAsync(input));

    private static Task<int> ActiveDraftsAsync(Seed seed) =>
        ScalarAsync<int>("SELECT COUNT(*) FROM dbo.basales_borrador WHERE residente_id = @ResidentId AND estado = 'ACTIVE'", seed);

    [Fact]
    public async Task Un_borrador_de_basal_autorizado_antes_del_traslado_no_se_crea_en_la_unidad_antigua()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);
        var input = DraftInput(seed);
        await TransferAsync(seed, destination);

        await AssertRejectedAsync(() => new SqlBaselineRepository(TestDatabase.ConnectionFactory).CreateDraftAsync(input));

        Assert.Equal(0, await ActiveDraftsAsync(seed));
    }

    [Fact]
    public async Task Un_borrador_de_basal_autorizado_antes_de_la_baja_no_se_crea_despues()
    {
        var seed = await SeedAsync();
        var input = DraftInput(seed);
        await DischargeAsync(seed);

        await AssertRejectedAsync(() => new SqlBaselineRepository(TestDatabase.ConnectionFactory).CreateDraftAsync(input));

        Assert.Equal(0, await ActiveDraftsAsync(seed));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_borrador_de_basal_pedido_con_el_traslado_a_medias_lo_espera_y_se_rechaza()
    {
        var seed = await SeedAsync();
        var destination = await AddDestinationAsync(seed);

        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.intervalos_ubicacion_residente WITH (UPDLOCK, ROWLOCK) WHERE residente_id = @ResidentId AND vigente_hasta IS NULL",
            new { ResidentId = seed.Resident.Value }, holding);

        var input = DraftInput(seed);
        var transfer = Task.Run(() => TransferAsync(seed, destination));
        await WaitUntilResidentLockedAsync(seed);

        var create = Task.Run(() => CreateDraftAsync(input));
        await Task.WhenAny(create, Task.Delay(1500));
        Assert.False(create.IsCompleted, "El borrador tiene que esperar al traslado que está a medias");
        holding.Commit();

        await transfer.WaitAsync(TimeSpan.FromSeconds(30));
        var created = await create.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.False(created.Ok);
        Assert.StartsWith("No se ha guardado", created.Error!.Message);
        Assert.Equal(0, await ActiveDraftsAsync(seed));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_pulsaciones_a_la_vez_de_crear_el_borrador_dejan_uno_y_las_dos_responden_bien()
    {
        var seed = await SeedAsync();
        var input = DraftInput(seed);
        var (holder, holding) = await HoldResidentAsync(seed);
        using var _ = holder;

        var first = Task.Run(() => CreateDraftAsync(input));
        var second = Task.Run(() => CreateDraftAsync(input));
        await Task.Delay(1500);
        holding.Commit();

        var results = await Task.WhenAll(first, second).WaitAsync(TimeSpan.FromSeconds(30));

        Assert.All(results, r => Assert.True(r.Ok, r.Error?.Message));
        Assert.Equal(results[0].Value!.DraftId, results[1].Value!.DraftId);
        Assert.Equal(1, await ActiveDraftsAsync(seed));
    }

    // ---- Guardar, cancelar y firmar un borrador ya creado. La baja no toca los borradores, así que solo lo para el bloqueo de cada escritura. ----

    private sealed record Draft(Seed Seed, CreateBaselineDraftResult Created, OwnedActiveDraftInput Owner);

    private static async Task<Draft> DraftAsync()
    {
        var seed = await SeedAsync();
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, seed.Admin.CenterId, seed.Admin.UnitId,
            ["BASELINE_INITIAL_COMPLETE", "BASELINE_REEVALUATE"]);
        seed = seed with { Nurse = nurse };
        var created = await CreateDraftAsync(DraftInput(seed));
        Assert.True(created.Ok, created.Error?.Message);
        var draft = new Draft(seed, created.Value!, new OwnedActiveDraftInput(nurse.AccountId, SystemProfile.Enfermeria, nurse.CenterId, seed.Resident));
        var repository = new SqlBaselineRepository(TestDatabase.ConnectionFactory);
        foreach (var (area, answer) in BaselineTestData.NineAreas())
        {
            await repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(draft.Owner, area, answer, "Antes de la baja"));
        }
        await repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(draft.Owner, new DateOnly(2026, 9, 28), BaselineTestData.FullBarthelItems()));
        return draft with { Created = draft.Created with { DraftRevision = (await repository.LoadOwnedDraftAsync(draft.Owner))!.DraftRevision } };
    }

    private static Task WriteDraftAsync(Draft draft, string action)
    {
        var repository = new SqlBaselineRepository(TestDatabase.ConnectionFactory);
        var (area, answer) = BaselineTestData.NineAreas().First();
        return action switch
        {
            "Area" => repository.SaveAreaAsync(new SaveBaselineDraftAreaInput(draft.Owner, area, answer, "Después de la baja")),
            "Barthel" => repository.SaveBarthelAsync(new SaveBaselineDraftBarthelInput(draft.Owner, new DateOnly(2026, 9, 29), BaselineTestData.FullBarthelItems())),
            "Cancelar" => repository.CancelDraftAsync(new CancelBaselineDraftInput(draft.Owner, "Cancelado después de la baja")),
            _ => repository.SignDraftAsync(SignInput(draft)),
        };
    }

    private static SignBaselineDraftInput SignInput(Draft draft) => new(
        draft.Seed.Nurse.AccountId, SystemProfile.Enfermeria, draft.Seed.Nurse.CenterId, draft.Seed.Nurse.UnitId, draft.Seed.Resident,
        draft.Created.DraftId, draft.Created.DraftRevision, Guid.NewGuid());

    /// <summary>El borrador sigue como se dejó antes de la baja: activo, con lo escrito entonces y sin versión firmada.</summary>
    private static async Task AssertDraftUntouchedAsync(Draft draft) => Assert.Equal("ACTIVE 9 0 1 0", await ScalarAsync<string>("""
        SELECT CONCAT(d.estado, ' ',
                      (SELECT COUNT(*) FROM dbo.basales_borrador_areas WHERE borrador_id = d.id AND observacion = 'Antes de la baja'), ' ',
                      (SELECT COUNT(*) FROM dbo.basales_borrador_areas WHERE borrador_id = d.id AND observacion <> 'Antes de la baja'), ' ',
                      (SELECT COUNT(*) FROM dbo.basales_borrador_barthel WHERE borrador_id = d.id AND fecha_valoracion = '2026-09-28'), ' ',
                      (SELECT COUNT(*) FROM dbo.basales_version WHERE residente_id = d.residente_id))
          FROM dbo.basales_borrador d WHERE d.residente_id = @ResidentId
        """, draft.Seed));

    [Theory]
    [InlineData("Area")]
    [InlineData("Barthel")]
    [InlineData("Cancelar")]
    [InlineData("Firmar")]
    public async Task Un_borrador_de_basal_autorizado_antes_de_la_baja_no_se_escribe_despues(string action)
    {
        var draft = await DraftAsync();
        await DischargeAsync(draft.Seed);

        await AssertRejectedAsync(() => WriteDraftAsync(draft, action));

        await AssertDraftUntouchedAsync(draft);
    }

    [Theory]
    [InlineData("Area")]
    [InlineData("Barthel")]
    [InlineData("Cancelar")]
    [InlineData("Firmar")]
    [Trait("Categoria", "Concurrencia")]
    public async Task Un_borrador_de_basal_escrito_con_la_baja_a_medias_la_espera_y_se_rechaza(string action)
    {
        var draft = await DraftAsync();
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>(
            "SELECT id FROM dbo.intervalos_ubicacion_residente WITH (UPDLOCK, ROWLOCK) WHERE residente_id = @ResidentId AND vigente_hasta IS NULL",
            new { ResidentId = draft.Seed.Resident.Value }, holding);
        var discharge = Task.Run(() => DischargeAsync(draft.Seed));
        await WaitUntilResidentLockedAsync(draft.Seed);

        var write = Task.Run(() => WriteDraftAsync(draft, action));
        await Task.WhenAny(write, Task.Delay(1500));
        Assert.False(write.IsCompleted, "La escritura tiene que esperar a la baja que está a medias");
        holding.Commit();

        await discharge.WaitAsync(TimeSpan.FromSeconds(30));
        await AssertRejectedAsync(() => write.WaitAsync(TimeSpan.FromSeconds(30)));
        await AssertDraftUntouchedAsync(draft);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task La_firma_del_basal_que_llega_antes_que_la_baja_la_hace_esperar()
    {
        var draft = await DraftAsync();
        // Retiene el borrador: la firma, ya comprobada, se queda al ir a marcarlo como firmado.
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteScalarAsync<Guid>("SELECT id FROM dbo.basales_borrador WITH (UPDLOCK, ROWLOCK) WHERE id = @DraftId",
            new { DraftId = draft.Created.DraftId.Value }, holding);
        var sign = Task.Run(() => WriteDraftAsync(draft, "Firmar"));
        await WaitUntilResidentLockedAsync(draft.Seed);

        var discharge = Task.Run(() => DischargeAsync(draft.Seed));
        await Task.WhenAny(discharge, Task.Delay(1500));
        Assert.False(discharge.IsCompleted, "La baja tiene que esperar a la firma que está a medias");
        holding.Commit();

        await sign.WaitAsync(TimeSpan.FromSeconds(30));
        await discharge.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(1, await ScalarAsync<int>("""
            SELECT COUNT(*) FROM dbo.basales_version v JOIN dbo.residentes r ON r.id = v.residente_id
             WHERE r.id = @ResidentId AND r.estado = 'INACTIVE' AND v.firmado_en <= r.inactivado_en
            """, draft.Seed));
    }
}

file sealed class AdminSession(string externalSubject) : ISessionIdentityProvider
{
    public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) =>
        Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(externalSubject));
}
