using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Scheduling;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.AdministracionResidentesTests;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Los turnos del día y el cierre del Auxiliar por turno (script 0148; docs/producto/turnos-analisis-y-propuesta.md, fase 1): Administración marca qué turnos parten el día,
/// cada cierre se apunta al turno que está en curso o al inmediatamente anterior, y cada turno solo ve cerrado lo suyo. Un centro sin turnos del día y una unidad de
/// Centro de Día siguen cerrando por día. Los turnos se colocan según la hora a la que corre la prueba, para que valga a cualquier hora.
/// </summary>
public class CierrePorTurnoTests
{
    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private static DayShiftsApplicationService Shifts(SeededProfile who) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(who.ExternalSubject), new SqlDayShiftRepository(TestDatabase.ConnectionFactory));

    private static Task<ApplicationResult<bool>> MarkAsync(SeededProfile admin, int version, params Guid[] shifts) =>
        Shifts(admin).SetAsync(new SetDayShiftsCommand(admin.ProfileScopeId, admin.CenterId, version, shifts));

    private static async Task<DayShiftContext> ContextAsync(SeededProfile aide)
    {
        var context = await Shifts(aide).ContextAsync(aide.ProfileScopeId, aide.CenterId);
        Assert.True(context.Ok, context.Error?.Message);
        return context.Value!;
    }

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private static async Task<T> ScalarAsync<T>(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await connection.ExecuteScalarAsync<T>(sql, parameters))!;
    }

    private static async Task<string> TryAsync(string sql, object parameters)
    {
        try
        {
            await ExecuteAsync(sql, parameters);
            return "";
        }
        catch (SqlException error)
        {
            return error.Message;
        }
    }

    private static async Task<Guid> ShiftAsync(SeededProfile admin, string name, TimeOnly start, TimeOnly end, bool active = true)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
            VALUES (@id, @center, @name, @start, @end, @status, SYSUTCDATETIME(), @actor);
            """, new { id, center = admin.CenterId.Value, name, start = start.ToTimeSpan(), end = end.ToTimeSpan(), status = active ? "ACTIVE" : "INACTIVE", actor = admin.AccountId.Value });
        return id;
    }

    /// <summary>Horas en punto contadas desde la hora en punto de ahora en el centro. Se mira el reloj una sola vez por prueba, para que todos sus turnos encajen
    /// aunque la hora cambie mientras corre.</summary>
    private static Func<int, TimeOnly> HoursFromNow()
    {
        var hour = CenterTime.Now.Hour;
        return offset => new TimeOnly((hour + offset) % 24, 0);
    }

    /// <summary>Tres turnos de ocho horas que cubren el día: el que está en curso (empezó a la hora en punto de ahora), el siguiente y el anterior.</summary>
    private static async Task<(Guid Current, Guid Next, Guid Previous)> ThreeShiftsAsync(SeededProfile admin, Func<int, TimeOnly> at) => (
        await ShiftAsync(admin, "Mañana", at(0), at(8)), await ShiftAsync(admin, "Tarde", at(8), at(16)), await ShiftAsync(admin, "Noche", at(16), at(0)));

    private static async Task AssignAsync(SeededProfile admin, SeededProfile aide, ResidentId resident) => await ExecuteAsync("""
        INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
        VALUES (NEWID(), @scope, @center, @resident, SYSUTCDATETIME(), @actor)
        """, new { scope = aide.ProfileScopeId, center = admin.CenterId.Value, resident = resident.Value, actor = admin.AccountId.Value });

    private static async Task<ResidentId> ResidentAsync(SeededProfile admin, SeededProfile aide, string name)
    {
        var resident = await new SqlResidentRepository(TestDatabase.ConnectionFactory).CreateWithInitialLocationAsync(new CreateResidentInput(
            admin.AccountId, SystemProfile.Administracion, admin.CenterId, admin.UnitId, name, new DateOnly(1944, 4, 4), DocumentedSexCode.Mujer, null, null, null, null, null, Guid.NewGuid()));
        await AssignAsync(admin, aide, resident.ResidentId);
        return resident.ResidentId;
    }

    private static async Task<(SeededProfile Admin, SeededProfile Aide, AuxiliarApplicationService Service)> CenterAsync()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var aide = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        return (admin, aide, AuxiliarApplicationServiceTests.BuildService(aide.ExternalSubject));
    }

    private static Task<ApplicationResult<DailyClosureResult>> CloseAsync(AuxiliarApplicationService service, SeededProfile aide, ResidentId resident, DayShiftOccurrence? shift = null) =>
        service.RegisterDailyClosureAsync(new RegisterDailyClosureCommand(aide.ProfileScopeId, aide.CenterId, resident, DailyClosureType.SinCambios, null, Guid.NewGuid(), shift));

    /// <summary>El turno al que quedó apuntado un cierre, tal como está en la base de datos.</summary>
    private static async Task<DayShiftOccurrence?> ShiftOfAsync(ApplicationResult<DailyClosureResult> closure)
    {
        Assert.True(closure.Ok, closure.Error?.Message);
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var (shift, date) = await connection.QuerySingleAsync<(Guid?, DateTime?)>(
            "SELECT turno_id, turno_fecha FROM dbo.cierres_cotidianos_residente WHERE id = @id", new { id = closure.Value!.ClosureId });
        return shift is null ? null : new DayShiftOccurrence(shift.Value, DateOnly.FromDateTime(date!.Value));
    }

    /// <summary>Lo que dice la lista del Auxiliar de ese residente, mirando ese turno (o el día, sin turno).</summary>
    private static async Task<bool> ClosedAsync(AuxiliarApplicationService service, SeededProfile aide, ResidentId resident, DayShiftOccurrence? shift)
    {
        var found = await service.FindAssignedResidentAsync(new FindAssignedResidentCommand(aide.ProfileScopeId, aide.CenterId, resident, shift));
        Assert.True(found.Ok, found.Error?.Message);
        return found.Value!.CerradoHoy;
    }

    [Fact]
    public async Task LosTurnosDelDia_SoloLosMarcaAdministracion_ConLaVersionQueVio_YTienenQueCubrirElDia()
    {
        var (admin, aide, _) = await CenterAsync();
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var other = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var at = HoursFromNow();
        var (current, next, previous) = await ThreeShiftsAsync(admin, at);
        var inactive = await ShiftAsync(admin, "Noche antigua", at(16), at(0), active: false);
        var foreign = await ShiftAsync(other, "Día entero", at(0), at(0));

        var initial = await Shifts(admin).ReadAsync(admin.ProfileScopeId, admin.CenterId);
        Assert.Equal(0, initial.Value!.Number);
        Assert.Empty(initial.Value.Shifts);
        Assert.Equal(DayShiftContext.ByDay, await ContextAsync(aide));

        // Solo Administración los marca y los lee para marcarlos; el turno en curso solo lo pregunta el Auxiliar.
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await MarkAsync(aide, 0, current, next, previous)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await MarkAsync(nurse, 0, current, next, previous)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Shifts(aide).ReadAsync(aide.ProfileScopeId, aide.CenterId)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Shifts(nurse).ContextAsync(nurse.ProfileScopeId, nurse.CenterId)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Shifts(other).SetAsync(new SetDayShiftsCommand(other.ProfileScopeId, admin.CenterId, 0, [current, next, previous]))).Error!.Code);

        // Dejan un hueco, llevan un turno inactivo o uno de otro centro: no se guardan.
        foreach (var invalid in new[] { new[] { current, next }, [current, next, inactive], [current, next, previous, foreign], [foreign] })
        {
            var rejected = await MarkAsync(admin, 0, invalid);
            Assert.Equal(ApplicationFailureCode.InvalidInput, rejected.Error!.Code);
            Assert.Contains("cubrir las 24 horas", rejected.Error.Message);
        }

        // Sin cambio que guardar (ya cierra por día) o con una versión que no es la que hay: conflicto.
        Assert.Equal(ApplicationFailureCode.Conflict, (await MarkAsync(admin, 0)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, (await MarkAsync(admin, 1, current, next, previous)).Error!.Code);

        Assert.True((await MarkAsync(admin, 0, current, next, previous)).Ok);
        var marked = (await Shifts(admin).ReadAsync(admin.ProfileScopeId, admin.CenterId)).Value!;
        Assert.Equal(1, marked.Number);
        Assert.Equal(new[] { current, next, previous }.Order(), marked.Shifts.Select(s => s.ShiftId).Order());
        Assert.Equal(marked.Shifts.OrderBy(s => s.Start), marked.Shifts);

        Assert.Equal(ApplicationFailureCode.Conflict, (await MarkAsync(admin, 0, current, next, previous)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, (await MarkAsync(admin, 1, previous, current, next)).Error!.Code);

        // Quitarlos todos devuelve el centro al cierre por día, y queda constancia de cada cambio.
        Assert.True((await MarkAsync(admin, 1)).Ok);
        Assert.Equal(DayShiftContext.ByDay, await ContextAsync(aide));
        Assert.Equal(2, await ScalarAsync<int>(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @c AND accion_codigo = 'DAY_SHIFTS_SET' AND cuenta_id = @a AND tipo_recurso = 'DAY_SHIFTS'",
            new { c = admin.CenterId.Value, a = admin.AccountId.Value }));
    }

    [Fact]
    public async Task ElCierre_SeApuntaAlTurnoEnCursoOAlAnterior_YCadaTurnoSoloVeCerradoLoSuyo()
    {
        var (admin, aide, service) = await CenterAsync();
        var before = await ResidentAsync(admin, aide, "Cerrada antes de haber turnos");
        var late = await ResidentAsync(admin, aide, "Cerrada al acabar el turno");

        // Sin turnos del día el centro cierra por día: el cierre no lleva turno.
        Assert.Null(await ShiftOfAsync(await CloseAsync(service, aide, before)));
        Assert.True(await ClosedAsync(service, aide, before, null));

        var (current, next, previous) = await ThreeShiftsAsync(admin, HoursFromNow());
        Assert.True((await MarkAsync(admin, 0, current, next, previous)).Ok);
        var context = await ContextAsync(aide);
        Assert.Equal((current, "Mañana", previous, "Noche"), (context.Current!.ShiftId, context.CurrentName, context.Previous!.ShiftId, context.PreviousName));

        // Lo cerrado por día antes de marcar los turnos no cuenta para el turno en curso (la pantalla de Administración lo avisa).
        Assert.False(await ClosedAsync(service, aide, before, context.Current));

        // Quien termina de anotar con su turno ya acabado lo apunta al anterior: el turno en curso lo sigue viendo pendiente.
        Assert.Equal(context.Previous, await ShiftOfAsync(await CloseAsync(service, aide, late, context.Previous)));
        Assert.True(await ClosedAsync(service, aide, late, context.Previous));
        Assert.False(await ClosedAsync(service, aide, late, context.Current));

        // Sin decir el turno, va al que está en curso; y un cambio enviado a Enfermería también lleva su turno.
        Assert.Equal(context.Current, await ShiftOfAsync(await CloseAsync(service, aide, late)));
        Assert.True(await ClosedAsync(service, aide, late, context.Current));
        var change = await service.RegisterDailyChangeAsync(new RegisterDailyChangeCommand(
            aide.ProfileScopeId, aide.CenterId, before, [new RegisterDailyChangeAreaCommand(DailyChangeAreaCode.HecesDiuresis, [], "Diuresis escasa esta tarde")],
            null, DailyChangeClassification.Ordinario, null, null, Guid.NewGuid(), context.Previous));
        Assert.Equal(context.Previous, await ShiftOfAsync(change));

        // Un turno que no es ni el que está en curso ni el inmediatamente anterior se rechaza y no escribe nada.
        var closures = await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE centro_id = @c", new { c = admin.CenterId.Value });
        foreach (var stale in new[] { context.Previous with { Date = context.Previous.Date.AddDays(-1) }, new DayShiftOccurrence(next, context.Current.Date), new DayShiftOccurrence(Guid.NewGuid(), context.Current.Date) })
        {
            var rejected = await CloseAsync(service, aide, before, stale);
            Assert.Equal(ApplicationFailureCode.InvalidInput, rejected.Error!.Code);
            Assert.Contains("el turno ha cambiado", rejected.Error.Message);
        }

        Assert.Equal(closures, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE centro_id = @c", new { c = admin.CenterId.Value }));
    }

    [Fact]
    public async Task ElTurnoDeNoche_NoVuelveAEmpezarAMedianoche()
    {
        var (admin, aide, _) = await CenterAsync();
        var resident = await ResidentAsync(admin, aide, "Cerrada anoche");
        var night = await ShiftAsync(admin, "Noche", new TimeOnly(22, 0), new TimeOnly(8, 0));
        var today = CenterTime.Today;
        var yesterday = today.AddDays(-1);
        // Cerrada a las 23:30 de ayer, en el turno de noche que empezó ayer.
        await ExecuteAsync("""
            INSERT INTO dbo.cierres_cotidianos_residente (id, residente_id, centro_id, unidad_id, tipo_codigo, registrado_por_cuenta_id, registrado_por_perfil, ocurrido_en, turno_id, turno_fecha)
            VALUES (NEWID(), @resident, @center, @unit, 'SIN_CAMBIOS', @account, 'AUXILIAR', @at, @shift, @date)
            """, new
        {
            resident = resident.Value, center = admin.CenterId.Value, unit = admin.UnitId.Value, account = aide.AccountId.Value,
            at = CenterTime.FromLocal(yesterday.ToDateTime(new TimeOnly(23, 30))).UtcDateTime, shift = night, date = yesterday.ToDateTime(TimeOnly.MinValue),
        });
        var directory = new SqlAssignedResidentDirectory(TestDatabase.ConnectionFactory);
        async Task<bool> ClosedInAsync(DayShiftOccurrence? shift) => (await directory.ListAsync(aide.ProfileScopeId, admin.CenterId, shift)).Single().CerradoHoy;

        // Pasada la medianoche sigue siendo el mismo turno de noche, y sigue cerrado; mirando por día ya no lo estaría.
        Assert.True(await ClosedInAsync(new DayShiftOccurrence(night, yesterday)));
        Assert.False(await ClosedInAsync(null));
        // El turno de noche de hoy es otro.
        Assert.False(await ClosedInAsync(new DayShiftOccurrence(night, today)));
    }

    [Fact]
    public async Task UnaUnidadDeCentroDeDia_SigueCerrandoPorDia_AunqueElCentroTengaTurnosDelDia()
    {
        var day = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(day.CenterId), UnitId.From(day.UnitId));
        var aide = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        var resident = ResidentId.From(day.ResidentId);
        await AssignAsync(admin, aide, resident);
        var service = AuxiliarApplicationServiceTests.BuildService(aide.ExternalSubject);
        var (current, next, previous) = await ThreeShiftsAsync(admin, HoursFromNow());
        Assert.True((await MarkAsync(admin, 0, current, next, previous)).Ok);
        var context = await ContextAsync(aide);

        // El cierre no lleva turno aunque la pantalla lo mande, y la lista lo da por cerrado hoy mire el turno que mire.
        Assert.Null(await ShiftOfAsync(await CloseAsync(service, aide, resident, context.Previous)));
        Assert.True(await ClosedAsync(service, aide, resident, context.Current));
        Assert.True(await ClosedAsync(service, aide, resident, context.Previous));
    }

    [Fact]
    public async Task CambiarLosTurnosDelDia_NoTocaLoYaCerrado_YUnTurnoDelDiaNoSePuedeInactivar()
    {
        var (admin, aide, service) = await CenterAsync();
        var resident = await ResidentAsync(admin, aide, "Cerrada antes del cambio de turnos");
        var at = HoursFromNow();
        var (current, next, previous) = await ThreeShiftsAsync(admin, at);
        Assert.True((await MarkAsync(admin, 0, current, next, previous)).Ok);
        var context = await ContextAsync(aide);
        var closure = await CloseAsync(service, aide, resident);
        Assert.Equal(context.Current, await ShiftOfAsync(closure));

        // Mientras sea uno de los turnos del día, no se puede inactivar.
        var turnos = BuildTurnos(admin.ExternalSubject);
        var blocked = await turnos.ChangeShiftStatusAsync(new ChangeShiftStatusCommand(admin.ProfileScopeId, admin.CenterId, current, false));
        Assert.Equal(ApplicationFailureCode.InvalidInput, blocked.Error!.Code);
        Assert.Contains("turnos del día", blocked.Error.Message);

        // Administración pasa a dos turnos de doce horas: el cierre conserva el turno que tenía, que ya no cuenta para el turno en curso.
        var day = await ShiftAsync(admin, "Día", at(0), at(12));
        var night = await ShiftAsync(admin, "Noche larga", at(12), at(0));
        Assert.True((await MarkAsync(admin, 1, day, night)).Ok);
        Assert.Equal(context.Current, await ShiftOfAsync(closure));
        var changed = await ContextAsync(aide);
        Assert.Equal((day, night), (changed.Current!.ShiftId, changed.Previous!.ShiftId));
        Assert.False(await ClosedAsync(service, aide, resident, changed.Current));
        Assert.True((await turnos.ChangeShiftStatusAsync(new ChangeShiftStatusCommand(admin.ProfileScopeId, admin.CenterId, current, false))).Ok);

        // Sin turnos del día vuelve a contar el día: lo cerrado hoy está cerrado, fuera del turno que fuera.
        Assert.True((await MarkAsync(admin, 2)).Ok);
        Assert.True(await ClosedAsync(service, aide, resident, null));
        Assert.Null(await ShiftOfAsync(await CloseAsync(service, aide, resident, changed.Current)));
    }

    [Fact]
    public async Task UnSoloTurnoDeTodoElDia_ElAnteriorEsEseMismoTurnoElDiaDeAntes()
    {
        var (admin, aide, service) = await CenterAsync();
        var resident = await ResidentAsync(admin, aide, "Cerrada con un solo turno");
        var at = HoursFromNow();
        var whole = await ShiftAsync(admin, "Día entero", at(0), at(0));
        Assert.True((await MarkAsync(admin, 0, whole)).Ok);
        var context = await ContextAsync(aide);
        Assert.Equal(whole, context.Current!.ShiftId);
        Assert.Equal(context.Current with { Date = context.Current.Date.AddDays(-1) }, context.Previous);

        // Cerrar el de ayer no cierra el de hoy, y cada uno guarda su fecha.
        Assert.Equal(context.Previous, await ShiftOfAsync(await CloseAsync(service, aide, resident, context.Previous)));
        Assert.True(await ClosedAsync(service, aide, resident, context.Previous));
        Assert.False(await ClosedAsync(service, aide, resident, context.Current));
        Assert.Equal(context.Current, await ShiftOfAsync(await CloseAsync(service, aide, resident)));
        Assert.True(await ClosedAsync(service, aide, resident, context.Current));
    }

    [Fact]
    public async Task ElReenvioDeUnCierreYaGuardado_DevuelveElGuardado_AunqueSuTurnoYaNoSePuedaCerrar()
    {
        var (admin, aide, service) = await CenterAsync();
        var resident = await ResidentAsync(admin, aide, "Cerrada y reenviada");
        var at = HoursFromNow();
        var (current, next, previous) = await ThreeShiftsAsync(admin, at);
        Assert.True((await MarkAsync(admin, 0, current, next, previous)).Ok);
        var context = await ContextAsync(aide);
        var operation = Guid.NewGuid();
        Task<ApplicationResult<DailyClosureResult>> SendAsync() => service.RegisterDailyClosureAsync(
            new RegisterDailyClosureCommand(aide.ProfileScopeId, aide.CenterId, resident, DailyClosureType.SinCambios, null, operation, context.Previous));
        var saved = await SendAsync();
        Assert.Equal(context.Previous, await ShiftOfAsync(saved));

        // Administración cambia los turnos del día: el de aquel cierre ya no es ni el que está en curso ni el anterior, y un cierre nuevo con él se rechaza.
        Assert.True((await MarkAsync(admin, 1, await ShiftAsync(admin, "Día", at(0), at(12)), await ShiftAsync(admin, "Noche larga", at(12), at(0)))).Ok);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await CloseAsync(service, aide, resident, context.Previous)).Error!.Code);

        // La misma pulsación, repetida, no se rechaza ni se duplica: ya estaba guardada.
        var again = await SendAsync();
        Assert.True(again.Ok, again.Error?.Message);
        Assert.Equal(saved.Value!.ClosureId, again.Value!.ClosureId);
        Assert.Equal(1, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.cierres_cotidianos_residente WHERE residente_id = @r", new { r = resident.Value }));
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task DosCambiosDeLosTurnosDelDiaALaVez_UnoSeGuardaYElOtroSaleComoConflicto()
    {
        var (admin, _, _) = await CenterAsync();
        var colleague = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, admin.CenterId, admin.UnitId);
        var at = HoursFromNow();
        var (current, next, previous) = await ThreeShiftsAsync(admin, at);
        var day = await ShiftAsync(admin, "Día", at(0), at(12));
        var night = await ShiftAsync(admin, "Noche larga", at(12), at(0));

        async Task RaceAsync(int version, Guid[] mine, Guid[] theirs)
        {
            var results = await Task.WhenAll(Task.Run(() => MarkAsync(admin, version, mine)), Task.Run(() => MarkAsync(colleague, version, theirs)));
            Assert.Single(results, result => result.Ok);
            Assert.Equal(ApplicationFailureCode.Conflict, results.Single(result => !result.Ok).Error!.Code);
            Assert.Equal(version + 1, await ScalarAsync<int>("SELECT MAX(numero) FROM dbo.turnos_del_dia_centro WHERE centro_id = @c", new { c = admin.CenterId.Value }));
        }

        // La primera vez no hay ningún cambio guardado que bloquear; la segunda, sí.
        await RaceAsync(0, [current, next, previous], [current, next, previous]);
        await RaceAsync(1, [day, night], []);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task MarcarMientrasSeInactivaUnoDeEsosTurnos_EsperaAQueTermine_YNoDejaMarcadoUnTurnoInactivo()
    {
        var (admin, _, _) = await CenterAsync();
        var (current, next, previous) = await ThreeShiftsAsync(admin, HoursFromNow());

        // Alguien está inactivando «Noche» y todavía no ha terminado.
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var transaction = connection.BeginTransaction();
        await connection.ExecuteAsync("UPDATE dbo.turnos_catalogo SET estado = 'INACTIVE' WHERE id = @previous", new { previous }, transaction);

        // Marcar los tres espera a ver en qué queda: la base lee por versiones y, sin esperar, lo vería todavía activo y lo dejaría marcado.
        var marking = Task.Run(() => MarkAsync(admin, 0, current, next, previous));
        Assert.NotSame(marking, await Task.WhenAny(marking, Task.Delay(TimeSpan.FromSeconds(2))));
        transaction.Commit();
        var rejected = await marking;
        Assert.Equal(ApplicationFailureCode.InvalidInput, rejected.Error!.Code);
        Assert.Contains("cubrir las 24 horas", rejected.Error.Message);
        Assert.Equal(0, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.turnos_del_dia_centro WHERE centro_id = @c", new { c = admin.CenterId.Value }));
    }

    [Fact]
    public async Task BaseDeDatos_LosTurnosDelDiaSoloSeAnaden_CubrenElDia_YNoSeTocaUnCambioAnterior()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var other = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        static TimeOnly T(int hour) => new(hour, 0);
        var morning = await ShiftAsync(admin, "Mañana", T(8), T(15));
        var afternoon = await ShiftAsync(admin, "Tarde", T(15), T(22));
        var night = await ShiftAsync(admin, "Noche", T(22), T(8));
        var split = await ShiftAsync(admin, "Partido", T(10), T(14));
        var oldNight = await ShiftAsync(admin, "Noche antigua", T(22), T(8), active: false);
        var foreign = await ShiftAsync(other, "Día entero", T(8), T(8));
        var center = new { c = admin.CenterId.Value };

        Task<string> Version(Guid id, int number, string profile = "ADMINISTRACION") => TryAsync("""
            INSERT INTO dbo.turnos_del_dia_centro (id, centro_id, numero, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (@id, @c, @number, @a, @profile, SYSUTCDATETIME())
            """, new { id, c = admin.CenterId.Value, a = admin.AccountId.Value, number, profile });
        Task<string> Mark(Guid version, params Guid[] shifts) => TryAsync(
            "INSERT INTO dbo.turnos_del_dia_centro_turnos (version_id, centro_id, turno_id) SELECT @version, centro_id, id FROM dbo.turnos_catalogo WHERE id IN @shifts",
            new { version, shifts });
        var (first, second, third) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        Assert.Contains("DAY_SHIFTS_SEQUENCE_INVALID", await Version(first, 2));
        Assert.Contains("CK_tdc_perfil", await Version(first, 1, "ENFERMERIA"));
        Assert.Equal("", await Version(first, 1));

        // Falta la noche, un turno pisa a otros dos, uno está inactivo, o el turno es de otro centro.
        Assert.Contains("DAY_SHIFTS_INVALID", await Mark(first, morning, afternoon));
        Assert.Contains("DAY_SHIFTS_INVALID", await Mark(first, morning, afternoon, night, split));
        Assert.Contains("DAY_SHIFTS_INVALID", await Mark(first, morning, afternoon, oldNight));
        Assert.Contains("FK_tddt_version", await Mark(first, foreign));
        Assert.Equal("", await Mark(first, morning, afternoon, night));

        // Un turno del día vigente no se inactiva; cambiarle el nombre sí se puede.
        Assert.Contains("SHIFT_IS_DAY_SHIFT", await TryAsync("UPDATE dbo.turnos_catalogo SET estado = 'INACTIVE' WHERE id = @id", new { id = night }));
        Assert.Equal("", await TryAsync("UPDATE dbo.turnos_catalogo SET nombre_visible = N'Noche (22 a 8)' WHERE id = @id", new { id = night }));

        // Un cambio que ya tiene sus turnos no admite más, y a uno anterior no se le añade nada.
        Assert.Contains("DAY_SHIFTS_VERSION_CLOSED", await Mark(first, split));
        Assert.Equal("", await Version(second, 2));
        Assert.Equal("", await Version(third, 3));
        Assert.Contains("DAY_SHIFTS_VERSION_CLOSED", await Mark(second, morning, afternoon, night));
        Assert.Equal("", await TryAsync("UPDATE dbo.turnos_catalogo SET estado = 'INACTIVE' WHERE id = @id", new { id = night }));

        Assert.Contains("DAY_SHIFTS_IMMUTABLE", await TryAsync("UPDATE dbo.turnos_del_dia_centro SET numero = 9 WHERE centro_id = @c", center));
        Assert.Contains("DAY_SHIFTS_IMMUTABLE", await TryAsync("DELETE FROM dbo.turnos_del_dia_centro WHERE centro_id = @c", center));
        Assert.Contains("DAY_SHIFTS_IMMUTABLE", await TryAsync("UPDATE dbo.turnos_del_dia_centro_turnos SET turno_id = @split WHERE centro_id = @c", new { center.c, split }));
        Assert.Contains("DAY_SHIFTS_IMMUTABLE", await TryAsync("DELETE FROM dbo.turnos_del_dia_centro_turnos WHERE centro_id = @c", center));
        Assert.Equal(3, await ScalarAsync<int>("SELECT COUNT(*) FROM dbo.turnos_del_dia_centro_turnos WHERE centro_id = @c", center));
    }

    [Fact]
    public async Task BaseDeDatos_ElTurnoDeUnCierre_VaConSuFecha_YEsDelMismoCentro()
    {
        var (admin, aide, _) = await CenterAsync();
        var other = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var resident = await ResidentAsync(admin, aide, "Cierre con turno");
        var own = await ShiftAsync(admin, "Mañana", new TimeOnly(8, 0), new TimeOnly(15, 0));
        var foreign = await ShiftAsync(other, "Mañana", new TimeOnly(8, 0), new TimeOnly(15, 0));
        Task<string> Closure(Guid? shift, DateOnly? date) => TryAsync("""
            INSERT INTO dbo.cierres_cotidianos_residente (id, residente_id, centro_id, unidad_id, tipo_codigo, registrado_por_cuenta_id, registrado_por_perfil, ocurrido_en, turno_id, turno_fecha)
            VALUES (NEWID(), @resident, @center, @unit, 'SIN_CAMBIOS', @account, 'AUXILIAR', SYSUTCDATETIME(), @shift, @date)
            """, new { resident = resident.Value, center = admin.CenterId.Value, unit = admin.UnitId.Value, account = aide.AccountId.Value, shift, date = date?.ToDateTime(TimeOnly.MinValue) });

        Assert.Contains("CK_ccr_turno", await Closure(own, null));
        Assert.Contains("CK_ccr_turno", await Closure(null, CenterTime.Today));
        Assert.Contains("FK_ccr_turno", await Closure(foreign, CenterTime.Today));
        Assert.Equal("", await Closure(own, CenterTime.Today));
        Assert.Equal("", await Closure(null, null));
    }
}
