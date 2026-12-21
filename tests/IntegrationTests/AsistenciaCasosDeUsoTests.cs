using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Los casos de uso de la asistencia del Centro de Día (ADR 0019, script 0115): quién puede hacer cada cosa, el interruptor, la lectura con lo que cada perfil no debe ver, las ausencias
/// programadas, la pauta y la auditoría solo con identificadores.
/// </summary>
public class AsistenciaCasosDeUsoTests
{
    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed record Staff(SeededProfile Administracion, SeededProfile Auxiliar, SeededProfile Enfermeria, SeededProfile Medicina, SeededProfile Direccion);

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static AttendanceApplicationService Service(SeededProfile profile, TimeProvider? clock = null) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(profile.ExternalSubject), new SqlAttendanceRepository(TestDatabase.ConnectionFactory), clock ?? TimeProvider.System);

    private static DateOnly Today => CenterTime.TodayAt(DateTimeOffset.UtcNow);

    private static async Task<(Day Center, Staff Staff)> CreateAsync(CenterServiceType type = CenterServiceType.CentroDeDia, bool enable = true)
    {
        var center = await DayCenterFixture.CreateAsync(type);
        async Task<SeededProfile> Add(SystemProfile profile) => await SeedFixture.AddProfileToCenterAsync(profile, CenterId.From(center.CenterId), UnitId.From(center.UnitId));
        var staff = new Staff(await Add(SystemProfile.Administracion), await Add(SystemProfile.Auxiliar), await Add(SystemProfile.Enfermeria), await Add(SystemProfile.Medicina), await Add(SystemProfile.DireccionClinica));
        if (enable)
        {
            var on = await Service(staff.Administracion).SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 0, true, true, true));
            Assert.True(on.Ok, on.Error?.Message);
        }

        return (center, staff);
    }

    private static RecordAttendanceCommand Mark(SeededProfile who, Day d, AttendanceState state, AttendanceCause? cause = null, string? note = null, DateOnly? date = null) =>
        new(who.ProfileScopeId, who.CenterId, ResidentId.From(d.ResidentId), date ?? Today, state, cause, note);

    private static async Task<AttendanceDayEntry> EntryAsync(SeededProfile who, Day d, DateOnly? date = null)
    {
        var list = await Service(who).ListDayAsync(who.ProfileScopeId, who.CenterId, date ?? Today);
        Assert.True(list.Ok, list.Error?.Message);
        return list.Value!.Single(e => e.ResidentId.Value == d.ResidentId);
    }

    [Fact]
    public async Task El_interruptor_empieza_apagado_solo_lo_cambia_Administracion_y_cada_cambio_exige_la_version_vista()
    {
        var (_, staff) = await CreateAsync(enable: false);
        var admin = Service(staff.Administracion);

        var initial = (await admin.ReadCenterAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId)).Value!;
        Assert.Equal((true, false, 0), (initial.DayCenter, initial.Active, initial.Number));
        Assert.False((await Service(staff.Enfermeria).ReadCenterAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId)).Value!.Active);
        Assert.Equal(ApplicationFailureCode.AccessDenied,
            (await Service(staff.Enfermeria).SetCenterAsync(new SetAttendanceCenterCommand(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, 0, true, true, true))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput,
            (await admin.SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 0, true, true, false))).Error!.Code);

        var on = await admin.SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 0, true, true, true));
        var stale = await admin.SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 0, false, false, false));
        var off = await admin.SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 1, false, false, false));

        Assert.Equal(1, on.Value);
        Assert.Equal(ApplicationFailureCode.Conflict, stale.Error!.Code);
        Assert.Equal(2, off.Value);
    }

    [Fact]
    public async Task Una_residencia_no_ofrece_la_asistencia_y_un_centro_con_la_funcion_apagada_rechaza_toda_operacion()
    {
        var (residence, residenceStaff) = await CreateAsync(CenterServiceType.Residencia, enable: false);
        var state = (await Service(residenceStaff.Administracion).ReadCenterAsync(residenceStaff.Administracion.ProfileScopeId, residenceStaff.Administracion.CenterId)).Value!;
        var enabling = await Service(residenceStaff.Administracion).SetCenterAsync(
            new SetAttendanceCenterCommand(residenceStaff.Administracion.ProfileScopeId, residenceStaff.Administracion.CenterId, 0, true, true, true));
        var recording = await Service(residenceStaff.Auxiliar).RecordAsync(Mark(residenceStaff.Auxiliar, residence, AttendanceState.Asistio));

        Assert.False(state.DayCenter);
        Assert.False(enabling.Ok);
        Assert.Contains("no está activada", recording.Error!.Message);

        var (day, dayStaff) = await CreateAsync(enable: false);
        Assert.Contains("no está activada", (await Service(dayStaff.Auxiliar).RecordAsync(Mark(dayStaff.Auxiliar, day, AttendanceState.Asistio))).Error!.Message);
        // Leer sí se puede aunque esté apagada (apagarla no oculta lo anotado); lo que no se puede es anotar.
        Assert.True((await Service(dayStaff.Auxiliar).ListDayAsync(dayStaff.Auxiliar.ProfileScopeId, dayStaff.Auxiliar.CenterId, null)).Ok);
    }

    // ADR 0019, punto 3: quien tiene personas asignadas solo ve y anota a esas, aunque las demás sean de su misma unidad.
    [Fact]
    public async Task Con_personas_asignadas_solo_se_ve_y_se_anota_a_esas_en_la_lista_la_pauta_y_las_ausencias()
    {
        var (day, staff) = await CreateAsync();
        var (mine, other) = (ResidentId.From(day.ResidentId), ResidentId.From(await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, "Persona no asignada (ficticia)")));
        foreach (var resident in new[] { mine, other })
        {
            var (admin, scope, center) = (Service(staff.Administracion), staff.Administracion.ProfileScopeId, staff.Administracion.CenterId);
            Assert.True((await admin.SetPatternAsync(new SetAttendancePatternCommand(scope, center, resident, 0, AttendanceRules.AllDays))).Ok);
            Assert.True((await admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(scope, center, resident, Today.AddDays(1), Today.AddDays(2), AbsenceReason.Otro))).Ok);
        }

        foreach (var who in new[] { staff.Auxiliar, staff.Enfermeria })
        {
            var service = Service(who);
            async Task<IEnumerable<ResidentId>> ListedAsync() => (await service.ListDayAsync(who.ProfileScopeId, who.CenterId, null)).Value!.Select(e => e.ResidentId);
            Assert.Equal(2, (await ListedAsync()).Count()); // sin nadie asignado, toda la unidad

            using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
            {
                await db.ExecuteAsync("""
                    INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
                    VALUES (NEWID(), @ProfileScopeId, @CenterId, @ResidentId, SYSUTCDATETIME(), @AccountId)
                    """, new { who.ProfileScopeId, day.CenterId, day.ResidentId, day.AccountId });
            }

            Assert.Equal([mine], await ListedAsync());
            Assert.Equal([mine], (await service.ListAbsencesAsync(who.ProfileScopeId, who.CenterId, null)).Value!.Select(a => a.ResidentId));
            Assert.True((await service.ReadPatternAsync(who.ProfileScopeId, who.CenterId, mine)).Ok);
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await service.ReadPatternAsync(who.ProfileScopeId, who.CenterId, other)).Error!.Code);
            Assert.True((await service.RecordAsync(new RecordAttendanceCommand(who.ProfileScopeId, who.CenterId, mine, Today, AttendanceState.Asistio, null, null))).Ok);
            Assert.Equal(ApplicationFailureCode.AccessDenied,
                (await service.RecordAsync(new RecordAttendanceCommand(who.ProfileScopeId, who.CenterId, other, Today, AttendanceState.Asistio, null, null))).Error!.Code);
        }
    }

    // Condición del DPO (ADR 0019): toda operación comprueba el servicio del centro y toda escritura, además, el interruptor. Se llama al almacén, que es donde se comprueba, con un perfil que sí puede
    // hacer cada cosa. Una operación nueva hace fallar la prueba hasta que se añade aquí.
    [Fact]
    public async Task Cada_operacion_comprueba_que_el_centro_tiene_Centro_de_Dia_y_cada_escritura_que_la_asistencia_esta_encendida()
    {
        var store = new SqlAttendanceRepository(TestDatabase.ConnectionFactory);
        var (resident, absence) = (ResidentId.From(Guid.NewGuid()), Guid.NewGuid());
        var writes = new Dictionary<string, Func<AttendanceActor, Task>>
        {
            [nameof(IAttendanceStore.RecordAsync)] = actor => store.RecordAsync(actor, resident, Today, Today, AttendanceState.Asistio, null, null),
            [nameof(IAttendanceStore.SetPatternAsync)] = actor => store.SetPatternAsync(actor, resident, 0, 1, null, Today),
            [nameof(IAttendanceStore.RegisterAbsenceAsync)] = actor => store.RegisterAbsenceAsync(actor, resident, Today, Today, AbsenceReason.Otro),
            [nameof(IAttendanceStore.AnnulAbsenceAsync)] = actor => store.AnnulAbsenceAsync(actor, absence),
            [nameof(IAttendanceStore.ShortenAbsenceAsync)] = actor => store.ShortenAbsenceAsync(actor, absence, Today),
        };
        var reads = new Dictionary<string, Func<AttendanceActor, Task>>
        {
            [nameof(IAttendanceStore.ListDayAsync)] = actor => store.ListDayAsync(actor, Today),
            [nameof(IAttendanceStore.ReadPatternAsync)] = actor => store.ReadPatternAsync(actor, resident, Today),
            [nameof(IAttendanceStore.ListAbsencesAsync)] = actor => store.ListAbsencesAsync(actor, null, Today),
            [nameof(IAttendanceStore.ListEndedAbsencesAsync)] = actor => store.ListEndedAbsencesAsync(actor, null, Today),
            [nameof(IAttendanceStore.ListFollowUpAsync)] = actor => store.ListFollowUpAsync(actor, Today),
        };
        // El interruptor es lo que se comprueba: leerlo dice si el centro tiene el servicio, y cambiarlo lo cubre la prueba anterior.
        Assert.Equal(typeof(IAttendanceStore).GetMethods().Select(m => m.Name).Order(),
            writes.Keys.Concat(reads.Keys).Append(nameof(IAttendanceStore.ReadCenterAsync)).Append(nameof(IAttendanceStore.SetCenterAsync)).Order());

        static AttendanceActor Actor(SeededProfile who, SystemProfile profile) => new(who.AccountId, who.ProfileScopeId, profile, who.CenterId);
        static async Task RejectedAsync(string name, Func<AttendanceActor, Task> operation, Staff staff)
        {
            var actor = name == nameof(IAttendanceStore.ListFollowUpAsync) ? Actor(staff.Administracion, SystemProfile.Administracion) : Actor(staff.Enfermeria, SystemProfile.Enfermeria);
            var error = await Record.ExceptionAsync(() => operation(actor));
            Assert.True(error is DomainValidationException { Code: AttendanceRules.DisabledCode }, $"{name}: {error?.GetType().Name ?? "no se rechazó"} {error?.Message}");
        }

        var (_, residence) = await CreateAsync(CenterServiceType.Residencia, enable: false);
        foreach (var (name, operation) in writes.Concat(reads))
        {
            await RejectedAsync(name, operation, residence);
        }

        var (_, switchedOff) = await CreateAsync(enable: false);
        foreach (var (name, operation) in writes)
        {
            await RejectedAsync(name, operation, switchedOff);
        }
    }

    [Fact]
    public async Task Solo_Auxiliar_Enfermeria_y_Medicina_anotan_y_Direccion_no_lee()
    {
        var (day, staff) = await CreateAsync();

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Administracion).RecordAsync(Mark(staff.Administracion, day, AttendanceState.Asistio))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Direccion).RecordAsync(Mark(staff.Direccion, day, AttendanceState.Asistio))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Direccion).ListDayAsync(staff.Direccion.ProfileScopeId, staff.Direccion.CenterId, null)).Error!.Code);
        Assert.True((await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio))).Ok);
        Assert.True((await Service(staff.Medicina).RecordAsync(Mark(staff.Medicina, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso))).Ok);
    }

    [Fact]
    public async Task Anotar_dos_veces_lo_mismo_no_duplica_y_corregir_es_una_version_nueva_con_su_auditoria_sin_valores()
    {
        var (day, staff) = await CreateAsync();
        var aux = Service(staff.Auxiliar);

        var first = await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio));
        var repeated = await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio));
        var corrected = await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.NoAsistio, AttendanceCause.AvisoFamilia));

        Assert.Equal((1, 1, 2), (first.Value, repeated.Value, corrected.Value));
        var entry = await EntryAsync(staff.Auxiliar, day);
        Assert.Equal((AttendanceDayStatus.NoVino, 2, AttendanceCause.AvisoFamilia), (entry.Status, entry.Mark!.Number, entry.Mark.Cause));

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        var actions = (await db.QueryAsync<string>(
            "SELECT accion_codigo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE cuenta_id = @a AND tipo_recurso = 'ATTENDANCE' ORDER BY ocurrido_en", new { a = staff.Auxiliar.AccountId.Value })).ToList();
        Assert.Equal(["ATTENDANCE_MARK", "ATTENDANCE_CORRECT"], actions);
    }

    [Fact]
    public async Task Una_fecha_futura_se_rechaza_y_la_nota_de_otro_motivo_no_la_ve_Administracion()
    {
        var (day, staff) = await CreateAsync();
        var aux = Service(staff.Auxiliar);

        Assert.Equal(ApplicationFailureCode.InvalidInput, (await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio, date: Today.AddDays(1)))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso, "no cabe aquí"))).Error!.Code);
        Assert.True((await aux.RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.NoAsistio, AttendanceCause.Otro, "cambio de domicilio"))).Ok);

        Assert.Equal("cambio de domicilio", (await EntryAsync(staff.Auxiliar, day)).Mark!.Note);
        Assert.Equal("cambio de domicilio", (await EntryAsync(staff.Enfermeria, day)).Mark!.Note);
        var admin = await EntryAsync(staff.Administracion, day);
        Assert.Equal(AttendanceCause.Otro, admin.Mark!.Cause);
        Assert.Null(admin.Mark.Note);
    }

    [Fact]
    public async Task Un_dia_anterior_a_la_ficha_no_sale_en_la_lista_y_se_rechaza_diciendo_por_que()
    {
        var (day, staff) = await CreateAsync();
        var yesterday = Today.AddDays(-1);

        // Desde el 0127 la lista de un día es de quien ese día estaba en una unidad de Centro de Día (lectura del DPO, 6.2; Orlando, 2026-12-05).
        var before = await Service(staff.Auxiliar).ListDayAsync(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, yesterday);
        Assert.True(before.Ok, before.Error?.Message);
        Assert.DoesNotContain(before.Value!, e => e.ResidentId.Value == day.ResidentId);
        Assert.False((await EntryAsync(staff.Auxiliar, day)).BeforeRecord);

        var rejected = await Service(staff.Medicina).RecordAsync(Mark(staff.Medicina, day, AttendanceState.Asistio, date: yesterday));

        Assert.Equal(ApplicationFailureCode.InvalidInput, rejected.Error!.Code);
        Assert.Contains("todavía no tenía ficha en el centro", rejected.Error.Message);
    }

    [Fact]
    public async Task Quien_es_de_otro_centro_no_ve_ni_anota_y_un_residente_suspendido_no_sale_en_la_lista()
    {
        var (day, staff) = await CreateAsync();
        var (_, otherStaff) = await CreateAsync();

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(otherStaff.Auxiliar).RecordAsync(Mark(otherStaff.Auxiliar, day, AttendanceState.Asistio))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied,
            (await Service(otherStaff.Auxiliar).RecordAsync(new RecordAttendanceCommand(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, ResidentId.From(day.ResidentId), Today, AttendanceState.Asistio, null, null))).Error!.Code);
        Assert.DoesNotContain(
            (await Service(otherStaff.Auxiliar).ListDayAsync(otherStaff.Auxiliar.ProfileScopeId, otherStaff.Auxiliar.CenterId, null)).Value!, e => e.ResidentId.Value == day.ResidentId);

        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("""
                INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
                VALUES (NEWID(), @ResidentId, @CenterId, @UnitId, @AccountId, SYSUTCDATETIME())
                """, new { day.ResidentId, day.CenterId, day.UnitId, day.AccountId });
        }

        Assert.DoesNotContain((await Service(staff.Auxiliar).ListDayAsync(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, null)).Value!, e => e.ResidentId.Value == day.ResidentId);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio))).Error!.Code);
    }

    [Theory]
    [InlineData("Europe/Madrid", 0)]
    [InlineData("Atlantic/Canary", 1)]
    public async Task Hoy_y_el_dia_del_alta_de_la_asistencia_son_los_del_centro(string zone, int daysBehindMadrid)
    {
        var (day, staff) = await CreateAsync();
        var madrid = TimeZoneInfo.FindSystemTimeZoneById("Europe/Madrid");
        DateTimeOffset HalfPastMidnightInMadrid(DateOnly date) => CenterTime.FromLocal(date.ToDateTime(new TimeOnly(0, 30)), madrid);
        // A las 00:30 de Madrid, en Canarias (siempre una hora menos) todavía es el día anterior. El reloj de la aplicación se fija unos días atrás, para que la base (que usa el suyo) no lo vea futuro.
        var madridToday = Today.AddDays(-3);
        var today = madridToday.AddDays(-daysBehindMadrid);
        var created = madridToday.AddDays(-10);
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("""
                UPDATE dbo.residentes SET creado_en = @createdUtc WHERE id = @ResidentId;
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, @createdUtc, vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId ORDER BY vigente_desde;
                INSERT INTO dbo.zonas_centro (id, centro_id, numero, zona_codigo, motivo_codigo, franjas_afectadas, citas_afectadas, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), @CenterId, MAX(numero) + 1, @zone, 'CAMBIO_DE_UBICACION', 0, 0, @AccountId, 'PLATAFORMA', SYSUTCDATETIME() FROM dbo.zonas_centro WHERE centro_id = @CenterId
                HAVING @zone <> N'Europe/Madrid'
                """, new { createdUtc = HalfPastMidnightInMadrid(created).UtcDateTime, day.ResidentId, day.CenterId, day.AccountId, zone });
        }

        using var centerZone = CenterTime.Use(TimeZoneInfo.FindSystemTimeZoneById(zone));
        var clock = new FixedClock(HalfPastMidnightInMadrid(madridToday));
        var aux = Service(staff.Auxiliar, clock);
        var nurse = Service(staff.Enfermeria, clock);
        var createdAtCenter = created.AddDays(-daysBehindMadrid);

        // La lista de seguimiento cuenta desde el día del alta en el centro hasta ayer en el centro: los mismos 10 días en las dos zonas.
        var followUp = (await Service(staff.Administracion, clock).ListFollowUpAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId)).Value!;
        Assert.Equal(10, Assert.Single(followUp.Unmarked).Days);

        async Task<bool> Records(AttendanceApplicationService who, SeededProfile profile, DateOnly date)
        {
            var result = await who.RecordAsync(Mark(profile, day, AttendanceState.Asistio, date: date));
            Assert.True(result.Ok || result.Error!.Code == ApplicationFailureCode.InvalidInput, result.Error?.Message);
            return result.Ok;
        }

        // Ni mañana en el centro ni, para el Auxiliar, más de 7 días atrás.
        Assert.False(await Records(aux, staff.Auxiliar, today.AddDays(1)));
        Assert.True(await Records(aux, staff.Auxiliar, today));
        Assert.True(await Records(aux, staff.Auxiliar, today.AddDays(-7)));
        Assert.False(await Records(aux, staff.Auxiliar, today.AddDays(-8)));
        // Lo anterior al día del alta en el centro no sale en la lista (desde el 0127, solo quien ese día estaba en una unidad de Centro de Día; Orlando, 2026-12-05), y la base tampoco deja anotarlo.
        async Task<IReadOnlyList<AttendanceDayEntry>> ListOf(DateOnly date) =>
            (await nurse.ListDayAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, date)).Value!;
        Assert.False((await ListOf(createdAtCenter)).Single(e => e.ResidentId.Value == day.ResidentId).BeforeRecord);
        Assert.DoesNotContain(await ListOf(createdAtCenter.AddDays(-1)), e => e.ResidentId.Value == day.ResidentId);
        Assert.True(await Records(nurse, staff.Enfermeria, createdAtCenter));
        Assert.False(await Records(nurse, staff.Enfermeria, createdAtCenter.AddDays(-1)));

        // Un cambio de pauta puede empezar como muy tarde 90 días después de hoy en el centro (la primera pauta vale desde siempre).
        SetAttendancePatternCommand Pattern(int version, int days, DateOnly? from = null) =>
            new(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, ResidentId.From(day.ResidentId), version, days, from);
        Assert.True((await nurse.SetPatternAsync(Pattern(0, 21))).Ok);
        Assert.False((await nurse.SetPatternAsync(Pattern(1, 31, today.AddDays(91)))).Ok);
        Assert.True((await nurse.SetPatternAsync(Pattern(1, 31, today.AddDays(90)))).Ok);
    }

    [Theory]
    [InlineData(AttendanceState.Asistio, 1)]
    [InlineData(AttendanceState.NoAsistio, 2)]
    public async Task Dos_anotaciones_a_la_vez_de_la_misma_persona_y_dia_se_guardan_una_detras_de_otra(AttendanceState second, int versions)
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 5);

        for (var back = 0; back < 5; back++)
        {
            var date = Today.AddDays(-back);
            var results = await Task.WhenAll(
                Task.Run(() => Service(staff.Enfermeria).RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: date))),
                Task.Run(() => Service(staff.Medicina).RecordAsync(Mark(staff.Medicina, day, second, second == AttendanceState.NoAsistio ? AttendanceCause.SinAviso : null, date: date))));

            // Las dos se aceptan: si dicen lo mismo queda una sola versión; si no, quedan las dos y vale la última.
            Assert.All(results, result => Assert.True(result.Ok, result.Error?.Message));
            Assert.Equal([1, versions], results.Select(result => result.Value).Order());
            using var db = await TestDatabase.ConnectionFactory.OpenAsync();
            Assert.Equal(versions, await db.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM dbo.asistencia_dia WHERE centro_id = @CenterId AND residente_id = @ResidentId AND fecha = @date",
                new { day.CenterId, day.ResidentId, date = date.ToDateTime(TimeOnly.MinValue) }));
        }
    }

    [Fact]
    public async Task Anotar_y_corregir_a_varias_personas_a_la_vez_no_provoca_interbloqueos()
    {
        var (day, staff) = await CreateAsync();
        var residents = new List<Day> { day };
        for (var i = 0; i < 7; i++)
        {
            residents.Add(day with { ResidentId = await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, $"Persona simultánea {i} (ficticia)") });
        }

        foreach (var resident in residents)
        {
            await BackdateAsync(resident, 20);
        }

        var errors = await Task.WhenAll(residents.Select(resident => Task.Run(async () =>
        {
            for (var back = 0; back < 20; back++)
            {
                foreach (var (state, cause) in new[] { (AttendanceState.Asistio, (AttendanceCause?)null), (AttendanceState.NoAsistio, AttendanceCause.SinAviso) })
                {
                    var result = await Service(staff.Enfermeria).RecordAsync(Mark(staff.Enfermeria, resident, state, cause, date: Today.AddDays(-back)));
                    if (!result.Ok)
                    {
                        return result.Error!.Message;
                    }
                }
            }

            return null;
        })));

        Assert.All(errors, Assert.Null);
    }

    [Fact]
    public async Task Fijar_la_pauta_de_varias_personas_a_la_vez_no_provoca_interbloqueos()
    {
        var (day, staff) = await CreateAsync();
        var residents = new List<Guid> { day.ResidentId };
        for (var i = 0; i < 7; i++)
        {
            residents.Add(await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, $"Persona con pauta {i} (ficticia)"));
        }

        var errors = await Task.WhenAll(residents.Select(resident => Task.Run(async () =>
        {
            for (var version = 0; version < 25; version++)
            {
                var result = await Service(staff.Enfermeria).SetPatternAsync(new SetAttendancePatternCommand(
                    staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, ResidentId.From(resident), version, version % 2 == 0 ? 21 : 31));
                if (!result.Ok)
                {
                    return result.Error!.Message;
                }
            }

            return null;
        })));

        Assert.All(errors, Assert.Null);
    }

    [Fact]
    public async Task Dos_cambios_de_pauta_a_la_vez_sobre_la_misma_persona_solo_guardan_uno()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);

        for (var version = 0; version < 5; version++)
        {
            // Los dos vieron la misma versión y piden días distintos.
            var results = await Task.WhenAll(new[] { 1 + version, 64 + version }.Select(days => Task.Run(() => Service(staff.Enfermeria).SetPatternAsync(
                new SetAttendancePatternCommand(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident, version, days)))));

            Assert.Equal(version + 1, Assert.Single(results, result => result.Ok).Value);
            Assert.Equal(ApplicationFailureCode.Conflict, Assert.Single(results, result => !result.Ok).Error!.Code);
        }
    }

    [Fact]
    public async Task La_pauta_la_fijan_Administracion_y_Enfermeria_con_version_y_marca_los_dias_esperados()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var monday = Today.AddDays(-(((int)Today.DayOfWeek + 6) % 7));
        var mondayWednesdayFriday = AttendanceRules.Mask(DayOfWeek.Monday) | AttendanceRules.Mask(DayOfWeek.Wednesday) | AttendanceRules.Mask(DayOfWeek.Friday);
        SetAttendancePatternCommand Pattern(SeededProfile who, int version, int days) => new(who.ProfileScopeId, who.CenterId, resident, version, days);

        // Sin pauta, se espera a todos (no se sabe).
        var before = await EntryAsync(staff.Auxiliar, day);
        Assert.False(before.HasPattern);
        Assert.True(before.Expected);

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Auxiliar).SetPatternAsync(Pattern(staff.Auxiliar, 0, 21))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Medicina).SetPatternAsync(Pattern(staff.Medicina, 0, 21))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await Service(staff.Administracion).SetPatternAsync(Pattern(staff.Administracion, 0, 0))).Error!.Code);
        Assert.Equal(1, (await Service(staff.Administracion).SetPatternAsync(Pattern(staff.Administracion, 0, mondayWednesdayFriday))).Value);
        Assert.Equal(1, (await Service(staff.Enfermeria).SetPatternAsync(Pattern(staff.Enfermeria, 1, mondayWednesdayFriday))).Value);
        Assert.Equal(ApplicationFailureCode.Conflict, (await Service(staff.Enfermeria).SetPatternAsync(Pattern(staff.Enfermeria, 0, 31))).Error!.Code);
        Assert.Equal(2, (await Service(staff.Enfermeria).SetPatternAsync(Pattern(staff.Enfermeria, 1, 31))).Value);
        Assert.Equal(3, (await Service(staff.Enfermeria).SetPatternAsync(Pattern(staff.Enfermeria, 2, mondayWednesdayFriday))).Value);

        // El martes (de la semana pasada) no se espera con L-X-V.
        var tuesday = monday.AddDays(-6);
        var read = (await Service(staff.Auxiliar).ReadPatternAsync(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, resident)).Value!;
        Assert.Equal(mondayWednesdayFriday, read.DaysMask);
        Assert.False(AttendanceRules.Expects(read.DaysMask, tuesday));
    }

    [Fact]
    public async Task Una_ausencia_programada_la_registran_Administracion_y_Enfermeria_y_el_motivo_solo_lo_leen_Enfermeria_y_Medicina()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        RegisterAbsenceCommand Register(SeededProfile who, DateOnly from, DateOnly to) => new(who.ProfileScopeId, who.CenterId, resident, from, to, AbsenceReason.IngresoHospitalario);

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Auxiliar).RegisterAbsenceAsync(Register(staff.Auxiliar, Today, Today))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Medicina).RegisterAbsenceAsync(Register(staff.Medicina, Today, Today))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await Service(staff.Administracion).RegisterAbsenceAsync(Register(staff.Administracion, Today, Today.AddDays(90)))).Error!.Code);
        var registered = await Service(staff.Administracion).RegisterAbsenceAsync(Register(staff.Administracion, Today, Today.AddDays(10)));
        Assert.True(registered.Ok, registered.Error?.Message);
        Assert.Equal(ApplicationFailureCode.Conflict, (await Service(staff.Enfermeria).RegisterAbsenceAsync(Register(staff.Enfermeria, Today.AddDays(5), Today.AddDays(6)))).Error!.Code);

        async Task<ScheduledAbsence> Read(SeededProfile who) =>
            (await Service(who).ListAbsencesAsync(who.ProfileScopeId, who.CenterId, resident)).Value!.Single();
        Assert.Null((await Read(staff.Administracion)).Reason);
        Assert.Null((await Read(staff.Auxiliar)).Reason);
        Assert.Equal(AbsenceReason.IngresoHospitalario, (await Read(staff.Enfermeria)).Reason);
        Assert.Equal(AbsenceReason.IngresoHospitalario, (await Read(staff.Medicina)).Reason);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Direccion).ListAbsencesAsync(staff.Direccion.ProfileScopeId, staff.Direccion.CenterId, resident)).Error!.Code);

        // La lista del día la muestra como ausencia programada; lo anotado manda sobre ella.
        Assert.Equal(AttendanceDayStatus.AusenciaProgramada, (await EntryAsync(staff.Auxiliar, day)).Status);
        Assert.True((await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio))).Ok);
        Assert.Equal(AttendanceDayStatus.Vino, (await EntryAsync(staff.Auxiliar, day)).Status);
    }

    [Fact]
    public async Task Dos_ausencias_solapadas_a_la_vez_para_la_misma_persona_solo_guardan_una()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var admin = Service(staff.Administracion);

        for (var round = 0; round < 5; round++)
        {
            var from = Today.AddDays(1 + round * 20);
            var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(
                staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident, from, from.AddDays(3), AbsenceReason.Otro)))));

            Assert.Single(results, result => result.Ok);
            Assert.Equal(ApplicationFailureCode.Conflict, Assert.Single(results, result => !result.Ok).Error!.Code);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Dos_cambios_a_la_vez_sobre_la_misma_ausencia_solo_guardan_uno(bool shorten)
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var admin = Service(staff.Administracion);
        var (profile, center) = (staff.Administracion.ProfileScopeId, staff.Administracion.CenterId);

        for (var round = 0; round < 5; round++)
        {
            var from = Today.AddDays(1 + round * 20);
            var id = (await admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(profile, center, resident, from, from.AddDays(10), AbsenceReason.Otro))).Value;
            var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ => Task.Run(() => shorten
                ? admin.ShortenAbsenceAsync(new ShortenAbsenceCommand(profile, center, id, from.AddDays(3)))
                : admin.AnnulAbsenceAsync(new AbsenceChangeCommand(profile, center, id)))));

            Assert.Single(results, result => result.Ok);
            Assert.Equal(ApplicationFailureCode.InvalidInput, Assert.Single(results, result => !result.Ok).Error!.Code);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Cambiar_una_ausencia_espera_a_otro_cambio_en_curso_sobre_la_misma_persona(bool shorten)
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var admin = Service(staff.Administracion);
        var (profile, center) = (staff.Administracion.ProfileScopeId, staff.Administracion.CenterId);
        var id = (await admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(profile, center, resident, Today, Today.AddDays(10), AbsenceReason.Otro))).Value;

        // El otro cambio, a medias: tiene bloqueada la fila del residente, como la aplicación, y todavía no ha anulado.
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        using var other = db.BeginTransaction();
        await db.ExecuteAsync("SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId", new { day.ResidentId }, other);

        var change = Task.Run(() => shorten
            ? admin.ShortenAbsenceAsync(new ShortenAbsenceCommand(profile, center, id, Today.AddDays(3)))
            : admin.AnnulAbsenceAsync(new AbsenceChangeCommand(profile, center, id)));
        Assert.True(await Task.WhenAny(change, Task.Delay(TimeSpan.FromSeconds(3))) != change, "El cambio no ha esperado al que estaba en curso.");

        await db.ExecuteAsync("""
            INSERT INTO dbo.ausencias_programadas
                (id, centro_id, residente_id, tipo_codigo, ausencia_id, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, N'ANULADA', @id, N'ERROR', @account, N'ADMINISTRACION', SYSUTCDATETIME())
            """, new { day.CenterId, day.ResidentId, id, account = staff.Administracion.AccountId.Value }, other);
        other.Commit();

        // Al seguir, ya ve la anulación del otro y se rechaza.
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await change).Error!.Code);
    }

    [Fact]
    public async Task Acortar_y_anular_una_ausencia_siguen_sus_reglas_y_dejan_auditoria_sin_valores()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var admin = Service(staff.Administracion);
        var id = (await admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident, Today, Today.AddDays(20), AbsenceReason.Vacaciones))).Value;
        AbsenceChangeCommand Annul(SeededProfile who) => new(who.ProfileScopeId, who.CenterId, id);
        ShortenAbsenceCommand Shorten(SeededProfile who, DateOnly to) => new(who.ProfileScopeId, who.CenterId, id, to);

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(staff.Auxiliar).AnnulAbsenceAsync(Annul(staff.Auxiliar))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await admin.ShortenAbsenceAsync(Shorten(staff.Administracion, Today.AddDays(20)))).Error!.Code);
        Assert.True((await admin.ShortenAbsenceAsync(Shorten(staff.Administracion, Today.AddDays(5)))).Ok);
        Assert.Equal(Today.AddDays(5), (await admin.ListAbsencesAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident)).Value!.Single().To);
        Assert.True((await admin.AnnulAbsenceAsync(Annul(staff.Administracion))).Ok);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await admin.AnnulAbsenceAsync(Annul(staff.Administracion))).Error!.Code);
        Assert.Empty((await admin.ListAbsencesAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident)).Value!);
        Assert.Equal(AttendanceDayStatus.SinAnotar, (await EntryAsync(staff.Auxiliar, day)).Status);

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        var actions = (await db.QueryAsync<string>(
            "SELECT accion_codigo FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE cuenta_id = @a AND tipo_recurso = 'ATTENDANCE' ORDER BY ocurrido_en", new { a = staff.Administracion.AccountId.Value })).ToList();
        Assert.Equal(["ATTENDANCE_CENTER_ON", "ABSENCE_REGISTER", "ABSENCE_SHORTEN", "ABSENCE_ANNUL"], actions);
    }

    // Orlando, 2026-12-21, con consulta previa a dpo-residapp (ADR 0019): el día y el perfil, nunca la cuenta, y solo para quien gestiona las ausencias.
    [Fact]
    public async Task Quien_gestiona_las_ausencias_ve_que_dia_y_con_que_perfil_se_registro_cada_una_y_su_ultimo_acortamiento()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 30);
        var resident = ResidentId.From(day.ResidentId);
        async Task<Guid> RegisterAsync(SeededProfile who, int from, int to)
        {
            var result = await Service(who).RegisterAbsenceAsync(new RegisterAbsenceCommand(who.ProfileScopeId, who.CenterId, resident, Today.AddDays(from), Today.AddDays(to), AbsenceReason.Vacaciones));
            Assert.True(result.Ok, result.Error?.Message);
            return result.Value;
        }

        async Task ShortenAsync(SeededProfile who, Guid id, int to)
        {
            var result = await Service(who).ShortenAbsenceAsync(new ShortenAbsenceCommand(who.ProfileScopeId, who.CenterId, id, Today.AddDays(to)));
            Assert.True(result.Ok, result.Error?.Message);
        }

        // La próxima se acorta dos veces: cuenta la última. La terminada no se acorta.
        var next = await RegisterAsync(staff.Enfermeria, 1, 20);
        await ShortenAsync(staff.Enfermeria, next, 15);
        await ShortenAsync(staff.Administracion, next, 10);
        await RegisterAsync(staff.Administracion, -10, -5);

        foreach (var who in new[] { staff.Administracion, staff.Enfermeria })
        {
            var current = Assert.Single((await Service(who).ListAbsencesAsync(who.ProfileScopeId, who.CenterId, null)).Value!);
            Assert.Equal((Today.AddDays(10), new AbsenceEntry(Today, SystemProfile.Enfermeria), new AbsenceEntry(Today, SystemProfile.Administracion)), (current.To, current.Registered, current.Shortened));
            var ended = Assert.Single((await Service(who).ListEndedAbsencesAsync(who.ProfileScopeId, who.CenterId, null)).Value!);
            Assert.Equal((new AbsenceEntry(Today, SystemProfile.Administracion), null), (ended.Registered, ended.Shortened));
        }

        foreach (var who in new[] { staff.Auxiliar, staff.Medicina })
        {
            var current = Assert.Single((await Service(who).ListAbsencesAsync(who.ProfileScopeId, who.CenterId, null)).Value!);
            Assert.Equal((Today.AddDays(10), null, null), (current.To, current.Registered, current.Shortened));
        }
    }

    [Fact]
    public async Task Una_ausencia_terminada_la_ven_y_la_corrigen_Administracion_y_Enfermeria()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 30);
        var resident = ResidentId.From(day.ResidentId);
        var admin = Service(staff.Administracion);
        var (profile, center) = (staff.Administracion.ProfileScopeId, staff.Administracion.CenterId);
        async Task<Guid> Register(int from, int to)
        {
            var result = await admin.RegisterAbsenceAsync(new RegisterAbsenceCommand(profile, center, resident, Today.AddDays(from), Today.AddDays(to), AbsenceReason.IngresoHospitalario));
            Assert.True(result.Ok, result.Error?.Message);
            return result.Value;
        }

        async Task<IReadOnlyList<ScheduledAbsence>> Ended(SeededProfile who) => (await Service(who).ListEndedAbsencesAsync(who.ProfileScopeId, who.CenterId, null)).Value!;
        var older = await Register(-20, -15);
        var yesterday = await Register(-10, -1);
        var current = await Register(0, 0);

        // La que termina hoy sigue siendo vigente; las terminadas van aparte, la más reciente primero, y el motivo solo lo lee Enfermería.
        Assert.Equal(current, Assert.Single((await admin.ListAbsencesAsync(profile, center, null)).Value!).Id);
        Assert.Equal([yesterday, older], (await Ended(staff.Administracion)).Select(a => a.Id));
        Assert.All(await Ended(staff.Administracion), a => Assert.Null(a.Reason));
        Assert.All(await Ended(staff.Enfermeria), a => Assert.Equal(AbsenceReason.IngresoHospitalario, a.Reason));
        foreach (var other in new[] { staff.Auxiliar, staff.Medicina, staff.Direccion })
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(other).ListEndedAbsencesAsync(other.ProfileScopeId, other.CenterId, null)).Error!.Code);
        }

        // Anular una terminada: esos días dejan de leerse como ausencia y se puede registrar otra en las mismas fechas.
        async Task<AttendanceDayStatus> StatusAsync(int days) =>
            (await Service(staff.Enfermeria).ListDayAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, Today.AddDays(days))).Value!.Single().Status;
        Assert.Equal(AttendanceDayStatus.AusenciaProgramada, await StatusAsync(-5));
        Assert.True((await admin.AnnulAbsenceAsync(new AbsenceChangeCommand(profile, center, yesterday))).Ok);
        Assert.Equal(AttendanceDayStatus.SinAnotar, await StatusAsync(-5));
        Assert.Equal([older], (await Ended(staff.Administracion)).Select(a => a.Id));

        // Acortar una terminada.
        Assert.True((await admin.ShortenAbsenceAsync(new ShortenAbsenceCommand(profile, center, older, Today.AddDays(-18)))).Ok);
        Assert.Equal(Today.AddDays(-18), Assert.Single(await Ended(staff.Administracion)).To);

        // Una vigente acortada a un día pasado pasa a las terminadas.
        Assert.True((await admin.AnnulAbsenceAsync(new AbsenceChangeCommand(profile, center, current))).Ok);
        var shortened = await Register(-5, 3);
        Assert.True((await admin.ShortenAbsenceAsync(new ShortenAbsenceCommand(profile, center, shortened, Today.AddDays(-1)))).Ok);
        Assert.Empty((await admin.ListAbsencesAsync(profile, center, null)).Value!);
        Assert.Equal([shortened, older], (await Ended(staff.Administracion)).Select(a => a.Id));

        // Fuera del alcance (Enfermería sin esa unidad) y con la persona suspendida, no salen.
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        await db.ExecuteAsync("UPDATE dbo.ambitos_perfil_unidad SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @AccountId WHERE ambito_perfil_id = @scope",
            new { day.AccountId, scope = staff.Enfermeria.ProfileScopeId });
        Assert.Empty(await Ended(staff.Enfermeria));
        Assert.Equal(2, (await Ended(staff.Administracion)).Count);
        await db.ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            VALUES (NEWID(), @ResidentId, @CenterId, @UnitId, @AccountId, SYSUTCDATETIME())
            """, new { day.ResidentId, day.CenterId, day.UnitId, day.AccountId });
        Assert.Empty(await Ended(staff.Administracion));
    }

    private static async Task BackdateAsync(Day day, int days)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        // Desde el 0127 tampoco se anota antes de entrar en la unidad de Centro de Día: la persona estaba ya en su unidad esos días (un intervalo anterior, cerrado cuando empieza el actual).
        await db.ExecuteAsync("""
            UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -@days, creado_en) WHERE id = @id;
            INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
            SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -@days, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @id ORDER BY vigente_desde;
            """, new { days, id = day.ResidentId });
    }

    private static async Task<AttendanceFollowUp> FollowUpAsync(SeededProfile who)
    {
        var result = await Service(who).ListFollowUpAsync(who.ProfileScopeId, who.CenterId);
        Assert.True(result.Ok, result.Error?.Message);
        return result.Value!;
    }

    [Fact]
    public async Task La_lista_de_seguimiento_es_solo_de_Administracion_cuenta_las_faltas_seguidas_con_su_causa_y_deja_auditoria_sin_nombres()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 10);
        var nurse = Service(staff.Enfermeria);
        foreach (var back in new[] { 3, 2 })
        {
            Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.AvisoFamilia, date: Today.AddDays(-back)))).Ok);
        }

        // Con dos días no sale; los demás días de la ventana siguen sin anotar, pero la cadena de faltas no los cuenta.
        Assert.Empty((await FollowUpAsync(staff.Administracion)).Absences);

        Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso, date: Today.AddDays(-1)))).Ok);
        // Hoy no está cerrado: anotarlo no suma.
        Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.Otro, "una nota", Today))).Ok);

        var entry = Assert.Single((await FollowUpAsync(staff.Administracion)).Absences);
        Assert.Equal(day.ResidentId, entry.ResidentId.Value);
        Assert.Equal(3, entry.Days);
        Assert.Equal([AttendanceCause.AvisoFamilia, AttendanceCause.SinAviso], entry.Causes.OrderBy(c => c));
        Assert.Null(entry.LastCame);

        foreach (var other in new[] { staff.Auxiliar, staff.Enfermeria, staff.Medicina, staff.Direccion })
        {
            Assert.Equal(ApplicationFailureCode.AccessDenied, (await Service(other).ListFollowUpAsync(other.ProfileScopeId, other.CenterId)).Error!.Code);
        }

        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        var opened = (await db.QueryAsync<(string Action, Guid? ResidentId)>(
            "SELECT accion_codigo, residente_id FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE cuenta_id = @a AND accion_codigo = 'ATTENDANCE_FOLLOWUP_OPEN'", new { a = staff.Administracion.AccountId.Value })).ToList();
        Assert.NotEmpty(opened);
        Assert.All(opened, o => Assert.Null(o.ResidentId));
    }

    // Orlando, 2026-12-21: con un día sin anotar justo antes de las faltas, la lista decía «No consta» de quien había venido 16 días antes.
    [Fact]
    public async Task El_ultimo_dia_que_vino_sale_aunque_despues_haya_dias_sin_anotar_y_es_hoy_si_hoy_ya_ha_venido()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 20);
        var nurse = Service(staff.Enfermeria);
        foreach (var back in new[] { 3, 2, 1 })
        {
            Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso, date: Today.AddDays(-back)))).Ok);
        }

        var never = Assert.Single((await FollowUpAsync(staff.Administracion)).Absences);
        Assert.Equal((3, null, Today.AddDays(-20)), (never.Days, never.LastCame, never.Since));

        Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: Today.AddDays(-16)))).Ok);
        var earlier = Assert.Single((await FollowUpAsync(staff.Administracion)).Absences);
        Assert.Equal((3, Today.AddDays(-16)), (earlier.Days, earlier.LastCame));

        // Hoy ha venido: sigue en la lista, porque la cuenta llega hasta ayer, pero se ve que ya está en el centro.
        Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio))).Ok);
        var today = Assert.Single((await FollowUpAsync(staff.Administracion)).Absences);
        Assert.Equal((3, Today), (today.Days, today.LastCame));
    }

    [Fact]
    public async Task Un_dia_que_vino_o_una_ausencia_programada_sacan_a_la_persona_de_la_lista_y_un_dia_sin_anotar_va_aparte()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 10);
        var nurse = Service(staff.Enfermeria);
        foreach (var back in new[] { 4, 3, 2, 1 })
        {
            Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso, date: Today.AddDays(-back)))).Ok);
        }

        Assert.Equal(4, Assert.Single((await FollowUpAsync(staff.Administracion)).Absences).Days);

        // Ayer vino: la cuenta termina y la persona sale.
        Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: Today.AddDays(-1)))).Ok);
        Assert.Empty((await FollowUpAsync(staff.Administracion)).Absences);

        // Una persona sin nada anotado ayer sale aparte, con sus días sin anotar, y no como falta.
        var (other, otherStaff) = await CreateAsync();
        await BackdateAsync(other, 5);
        var followUp = await FollowUpAsync(otherStaff.Administracion);
        Assert.Empty(followUp.Absences);
        Assert.Equal(5, Assert.Single(followUp.Unmarked).Days);

        // Con una ausencia programada que cubre esos días, tampoco sale como días sin anotar: la ausencia es lo esperado.
        Assert.True((await Service(otherStaff.Administracion).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            otherStaff.Administracion.ProfileScopeId, otherStaff.Administracion.CenterId, ResidentId.From(other.ResidentId), Today.AddDays(-5), Today.AddDays(3), AbsenceReason.Vacaciones))).Ok);
        followUp = await FollowUpAsync(otherStaff.Administracion);
        Assert.Empty(followUp.Absences);
        Assert.Empty(followUp.Unmarked);
    }

    [Fact]
    public async Task La_lista_de_seguimiento_no_mira_otro_centro_ni_a_una_persona_con_pauta_que_no_toca()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 10);
        var nurse = Service(staff.Enfermeria);
        foreach (var back in new[] { 3, 2, 1 })
        {
            Assert.True((await nurse.RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.NoAsistio, AttendanceCause.SinAviso, date: Today.AddDays(-back)))).Ok);
        }

        var (_, otherStaff) = await CreateAsync();
        Assert.DoesNotContain((await FollowUpAsync(otherStaff.Administracion)).Absences, a => a.ResidentId.Value == day.ResidentId);

        // Con una pauta que no incluye ninguno de esos tres días, ya no suman: quedan los días que sí tocaban, sin anotar.
        var skipped = Enumerable.Range(1, 3).Select(back => Today.AddDays(-back).DayOfWeek).Distinct().ToHashSet();
        var mask = Enum.GetValues<DayOfWeek>().Where(d => !skipped.Contains(d)).Aggregate(0, (all, d) => all | AttendanceRules.Mask(d));
        Assert.True((await Service(staff.Enfermeria).SetPatternAsync(new SetAttendancePatternCommand(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, ResidentId.From(day.ResidentId), 0, mask))).Ok);
        var followUp = await FollowUpAsync(staff.Administracion);
        Assert.DoesNotContain(followUp.Absences, a => a.ResidentId.Value == day.ResidentId);
    }

    [Fact]
    public async Task Apagar_la_asistencia_impide_anotar_dias_nuevos_pero_no_oculta_lo_ya_anotado()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        Assert.True((await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.NoAsistio, AttendanceCause.Otro, "una nota"))).Ok);
        Assert.True((await Service(staff.Enfermeria).SetPatternAsync(new SetAttendancePatternCommand(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident, 0, 21))).Ok);
        Assert.True((await Service(staff.Administracion).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident, Today.AddDays(2), Today.AddDays(4), AbsenceReason.Vacaciones))).Ok);

        var off = await Service(staff.Administracion).SetCenterAsync(new SetAttendanceCenterCommand(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, 1, false, false, false));
        Assert.True(off.Ok, off.Error?.Message);

        // Se sigue leyendo todo, y cada perfil ve lo suyo (la nota, quien puede leerla).
        var entry = await EntryAsync(staff.Auxiliar, day);
        Assert.Equal((AttendanceDayStatus.NoVino, "una nota"), (entry.Status, entry.Mark!.Note));
        Assert.Null((await EntryAsync(staff.Administracion, day)).Mark!.Note);
        Assert.Equal(21, (await Service(staff.Enfermeria).ReadPatternAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident)).Value!.DaysMask);
        Assert.Single((await Service(staff.Enfermeria).ListAbsencesAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, null)).Value!);
        Assert.True((await Service(staff.Administracion).ListFollowUpAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId)).Ok);

        // Pero no se anota ni se cambia nada nuevo.
        Assert.Contains("no está activada", (await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio, date: Today))).Error!.Message);
        Assert.False((await Service(staff.Enfermeria).SetPatternAsync(new SetAttendancePatternCommand(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident, 1, 127))).Ok);
        Assert.False((await Service(staff.Administracion).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident, Today.AddDays(10), Today.AddDays(11), AbsenceReason.Otro))).Ok);
    }

    [Fact]
    public async Task La_lista_de_seguimiento_avisa_de_quien_no_tiene_pauta_y_cuenta_desde_que_existe_la_ficha()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 5);
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Ingreso mucho antes de crear la ficha (por ejemplo, importado de otro programa): la base no deja anotar esos días y la lista no los cuenta.
            await db.ExecuteAsync("UPDATE dbo.residentes SET fecha_ingreso = DATEADD(DAY, -30, CAST(SYSUTCDATETIME() AS DATE)) WHERE id = @id", new { id = day.ResidentId });
        }

        var followUp = await FollowUpAsync(staff.Administracion);
        Assert.Equal(day.ResidentId, Assert.Single(followUp.WithoutPattern).ResidentId.Value);
        Assert.Equal(5, Assert.Single(followUp.Unmarked).Days);

        Assert.True((await Service(staff.Enfermeria).SetPatternAsync(new SetAttendancePatternCommand(
            staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, ResidentId.From(day.ResidentId), 0, AttendanceRules.AllDays))).Ok);
        Assert.Empty((await FollowUpAsync(staff.Administracion)).WithoutPattern);
    }

    [Fact]
    public async Task Un_residente_suspendido_o_de_baja_no_sale_en_la_lista_de_seguimiento_ni_en_las_ausencias()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 5);
        var resident = ResidentId.From(day.ResidentId);
        Assert.True((await Service(staff.Administracion).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident, Today.AddDays(2), Today.AddDays(3), AbsenceReason.Vacaciones))).Ok);
        Assert.Single((await FollowUpAsync(staff.Administracion)).Unmarked);

        Guid suspension;
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            suspension = Guid.NewGuid();
            await db.ExecuteAsync("""
                INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
                VALUES (@suspension, @ResidentId, @CenterId, @UnitId, @AccountId, SYSUTCDATETIME())
                """, new { suspension, day.ResidentId, day.CenterId, day.UnitId, day.AccountId });
        }

        Assert.Empty((await FollowUpAsync(staff.Administracion)).Unmarked);
        Assert.Empty((await FollowUpAsync(staff.Administracion)).WithoutPattern);
        Assert.Empty((await Service(staff.Enfermeria).ListAbsencesAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, null)).Value!);

        // De baja: otra persona del mismo centro, con la ficha antigua y sin nada anotado.
        var discharged = await DayCenterFixture.AddResidentAsync(day.AccountId, day.CenterId, day.UnitId, "Persona de baja (ficticia)");
        await BackdateAsync(day with { ResidentId = discharged }, 5);
        Assert.Contains((await FollowUpAsync(staff.Administracion)).WithoutPattern, w => w.ResidentId.Value == discharged);
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await db.ExecuteAsync("UPDATE dbo.residentes SET estado = 'INACTIVE', motivo_inactivacion = N'baja de prueba', inactivado_en = SYSUTCDATETIME(), inactivado_por_cuenta_id = @account, inactivado_por_perfil = 'ADMINISTRACION' WHERE id = @id", new { id = discharged, account = day.AccountId });
        }

        var afterDischarge = await FollowUpAsync(staff.Administracion);
        Assert.DoesNotContain(afterDischarge.Unmarked, u => u.ResidentId.Value == discharged);
        Assert.DoesNotContain(afterDischarge.WithoutPattern, w => w.ResidentId.Value == discharged);
        Assert.DoesNotContain((await Service(staff.Enfermeria).ListDayAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, null)).Value!, e => e.ResidentId.Value == discharged);
    }

    [Fact]
    public async Task El_Auxiliar_corrige_hasta_7_dias_y_Enfermeria_y_Medicina_mas_atras_por_el_caso_de_uso()
    {
        var (day, staff) = await CreateAsync();
        await BackdateAsync(day, 40);

        Assert.True((await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio, date: Today.AddDays(-7)))).Ok);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await Service(staff.Auxiliar).RecordAsync(Mark(staff.Auxiliar, day, AttendanceState.Asistio, date: Today.AddDays(-8)))).Error!.Code);
        Assert.True((await Service(staff.Enfermeria).RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: Today.AddDays(-30)))).Ok);
        Assert.True((await Service(staff.Medicina).RecordAsync(Mark(staff.Medicina, day, AttendanceState.Asistio, date: Today.AddDays(-31)))).Ok);
        // Nunca anterior al alta (la ficha existe desde hace 40 días) ni futura.
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await Service(staff.Enfermeria).RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: Today.AddDays(-41)))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await Service(staff.Enfermeria).RecordAsync(Mark(staff.Enfermeria, day, AttendanceState.Asistio, date: Today.AddDays(1)))).Error!.Code);
    }

    [Fact]
    public async Task Un_cambio_de_pauta_no_reescribe_el_pasado_de_la_lista_pero_una_fecha_pasada_si_y_queda_a_la_vista()
    {
        var all = AttendanceRules.AllDays;
        var skipped = Enumerable.Range(1, 3).Select(back => Today.AddDays(-back).DayOfWeek).ToHashSet();
        var other = AttendanceRules.Mask(Enum.GetValues<DayOfWeek>().First(d => !skipped.Contains(d)));
        async Task<(Day Day, Staff Staff)> WithThreeAbsencesAsync()
        {
            var (d, s) = await CreateAsync();
            await BackdateAsync(d, 10);
            foreach (var back in new[] { 3, 2, 1 })
            {
                Assert.True((await Service(s.Enfermeria).RecordAsync(Mark(s.Enfermeria, d, AttendanceState.NoAsistio, AttendanceCause.SinAviso, date: Today.AddDays(-back)))).Ok);
            }

            return (d, s);
        }

        SetAttendancePatternCommand Pattern(SeededProfile who, Day d, int version, int days, DateOnly? from = null) => new(who.ProfileScopeId, who.CenterId, ResidentId.From(d.ResidentId), version, days, from);

        // Un cambio con efecto desde hoy no toca lo anterior: los tres días de falta siguen contando con la pauta de antes (todos los días).
        var (day, staff) = await WithThreeAbsencesAsync();
        var nurse = Service(staff.Enfermeria);
        Assert.True((await nurse.SetPatternAsync(Pattern(staff.Enfermeria, day, 0, all))).Ok);
        Assert.True((await nurse.SetPatternAsync(Pattern(staff.Enfermeria, day, 1, other))).Ok);
        Assert.Equal(3, Assert.Single((await FollowUpAsync(staff.Administracion)).Absences).Days);
        // Una fecha anterior a la pauta que está en vigor (la de hoy) se rechaza, y también una a más de 90 días.
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await nurse.SetPatternAsync(Pattern(staff.Enfermeria, day, 2, all, Today.AddDays(-1)))).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await nurse.SetPatternAsync(Pattern(staff.Enfermeria, day, 2, all, Today.AddDays(91)))).Error!.Code);

        // Con efecto desde hace tres días (la en vigor es la de «desde siempre»), esos días ya no tocaban y la persona sale de la lista.
        var (retroDay, retroStaff) = await WithThreeAbsencesAsync();
        var retroNurse = Service(retroStaff.Enfermeria);
        Assert.True((await retroNurse.SetPatternAsync(Pattern(retroStaff.Enfermeria, retroDay, 0, all))).Ok);
        var retro = await retroNurse.SetPatternAsync(Pattern(retroStaff.Enfermeria, retroDay, 1, other, Today.AddDays(-3)));
        Assert.True(retro.Ok, retro.Error?.Message);
        Assert.Empty((await FollowUpAsync(retroStaff.Administracion)).Absences);

        // El historial, completo para Administración, deja ver la fecha de efecto y cuándo se anotó (con efecto anterior al registro).
        var history = (await Service(retroStaff.Administracion).ReadPatternAsync(retroStaff.Administracion.ProfileScopeId, retroStaff.Administracion.CenterId, ResidentId.From(retroDay.ResidentId))).Value!;
        Assert.Equal([2, 1], history.Versions.Select(v => v.Number).ToArray());
        Assert.Equal(Today.AddDays(-3), history.Versions[0].From);
        Assert.True(history.Versions[0].From < history.Versions[0].RegisteredOn);
        Assert.Equal(AttendanceRules.FromTheBeginning, history.Versions[1].From);
    }

    [Fact]
    public async Task Una_pauta_futura_puesta_por_error_se_sustituye_con_otra_y_el_Auxiliar_solo_ve_la_en_vigor_y_las_futuras()
    {
        var (day, staff) = await CreateAsync();
        var resident = ResidentId.From(day.ResidentId);
        var nurse = Service(staff.Enfermeria);
        SetAttendancePatternCommand Pattern(int version, int days, DateOnly? from = null, bool replace = false) =>
            new(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident, version, days, from, replace);
        Assert.True((await nurse.SetPatternAsync(Pattern(0, 21))).Ok);
        // Por error, una pauta que empieza dentro de 80 días; se corrige con otra que empieza dentro de 5 (la versión en vigor sigue siendo la primera).
        Assert.True((await nurse.SetPatternAsync(Pattern(1, 31, Today.AddDays(80)))).Ok);
        // Sin confirmar no se sustituye: ni empezando antes, ni el mismo día, ni guardando sin tocar la fecha (hoy) los días que están en vigor.
        foreach (var attempt in new[] { Pattern(2, 63, Today.AddDays(5)), Pattern(2, 63, Today.AddDays(80)), Pattern(2, 21) })
        {
            Assert.Equal(ApplicationFailureCode.Conflict, (await nurse.SetPatternAsync(attempt)).Error!.Code);
        }

        Assert.Equal(2, (await nurse.ReadPatternAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident)).Value!.Number);
        Assert.True((await nurse.SetPatternAsync(Pattern(2, 63, Today.AddDays(5), replace: true))).Ok);

        Assert.Equal(21, (await nurse.ReadPatternAsync(staff.Enfermeria.ProfileScopeId, staff.Enfermeria.CenterId, resident)).Value!.DaysMask);
        var auxiliary = (await Service(staff.Auxiliar).ReadPatternAsync(staff.Auxiliar.ProfileScopeId, staff.Auxiliar.CenterId, resident)).Value!;
        Assert.Equal(3, auxiliary.Number);
        Assert.Equal(21, auxiliary.DaysMask);
        // La primera (en vigor) y la futura que sigue en pie: la que quedó sustituida (la de dentro de 80 días) ya no es un próximo cambio.
        Assert.Equal([3, 1], auxiliary.Versions.Select(v => v.Number).ToArray());
        var admin = (await Service(staff.Administracion).ReadPatternAsync(staff.Administracion.ProfileScopeId, staff.Administracion.CenterId, resident)).Value!;
        Assert.All(admin.Versions, v => Assert.True(v.RegisteredBy is SystemProfile.Enfermeria));
        // El historial completo conserva la sustituida.
        Assert.Equal([3, 2, 1], admin.Versions.Select(v => v.Number).ToArray());
    }
}
