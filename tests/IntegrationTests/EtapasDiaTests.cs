using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Platform;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;

namespace ResidApp.IntegrationTests;

/// <summary>
/// El día y la etapa de día (script 0127, <c>fn_intervalos_dia</c> y <c>fn_etapas_dia</c>; CJ, 2.1; Orlando, 2026-12-05): un intervalo cuenta para un día del centro si lo toca, así que el día de
/// un traslado cuenta para las dos unidades; uno que se cierra justo a las 00:00 no cuenta para ese día; y la etapa la corta cualquier día completo fuera de una unidad de día. Se comprueba en la
/// zona del centro (Madrid y Canarias) y en pareja: lo que la base deja anotar es lo que la lista del día enseña.
/// </summary>
public class EtapasDiaTests
{
    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed record Center(DayCenterFixture.Day Day, Guid SecondDayUnit, Guid ResidenceUnit, TimeZoneInfo Zone);

    /// <summary>Un paso por una unidad, en hora local del centro; sin final, hasta que empieza el intervalo actual.</summary>
    private sealed record Stay(Guid Unit, DateTime From, DateTime? To = null);

    private static AttendanceApplicationService Attendance(SeededProfile profile) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(profile.ExternalSubject), new SqlAttendanceRepository(TestDatabase.ConnectionFactory), TimeProvider.System);

    /// <summary>Un centro de día con otra unidad de día y una de residencia (creadas por Plataforma), en la zona indicada.</summary>
    private static async Task<Center> CreateCenterAsync(string zone)
    {
        var day = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var accountId = Guid.NewGuid();
        var scopeId = Guid.NewGuid();
        var subject = $"test-etapa-{Guid.NewGuid():N}"[..28];
        var secondDayUnit = Guid.NewGuid();
        var residenceUnit = Guid.NewGuid();
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Operador de etapas', 'ACTIVE', SYSUTCDATETIME());
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@scopeId, @accountId, @platform, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId);
                INSERT INTO dbo.zonas_centro (id, centro_id, numero, zona_codigo, motivo_codigo, franjas_afectadas, citas_afectadas, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), @CenterId, MAX(numero) + 1, @zone, 'CAMBIO_DE_UBICACION', 0, 0, @accountId, 'PLATAFORMA', SYSUTCDATETIME() FROM dbo.zonas_centro WHERE centro_id = @CenterId
                HAVING @zone <> N'Europe/Madrid';
                """, new { accountId, subject, scopeId, platform = PlatformCenter.Id, day.CenterId, zone });
        }

        using var asPlatform = await new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(subject, scopeId))).OpenAsync();
        await asPlatform.ExecuteAsync("""
            DECLARE @referencia NVARCHAR(40), @ahora DATETIME2(3) = DATEADD(MINUTE, -5, SYSUTCDATETIME());
            EXEC dbo.anadir_servicio_centro @CenterId, N'RESIDENCIA', N'CORREO', @ahora, @accountId, @referencia OUTPUT;
            EXEC dbo.crear_unidad_plataforma @CenterId, @secondDayUnit, @secondCode, N'Segunda unidad de día (ficticia)', N'CENTRO_DE_DIA', N'CORREO', @ahora, @accountId, @referencia OUTPUT;
            EXEC dbo.crear_unidad_plataforma @CenterId, @residenceUnit, @residenceCode, N'Planta de residencia (ficticia)', N'RESIDENCIA', N'CORREO', @ahora, @accountId, @referencia OUTPUT;
            """, new
        {
            day.CenterId, accountId, secondDayUnit, residenceUnit, secondCode = $"eta-{Guid.NewGuid():N}"[..20], residenceCode = $"eta-{Guid.NewGuid():N}"[..20],
        });
        return new Center(day, secondDayUnit, residenceUnit, TimeZoneInfo.FindSystemTimeZoneById(zone));
    }

    private sealed class FixedTenant(TenantScope? scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult(scope);
    }

    private static DateOnly LocalToday(Center center) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(DateTimeOffset.UtcNow, center.Zone).DateTime);

    /// <summary>El día <paramref name="days"/> antes de hoy en el centro, a la hora local indicada.</summary>
    private static DateTime At(Center center, int days, int hour, int minute = 0) => LocalToday(center).AddDays(-days).ToDateTime(new TimeOnly(hour, minute));

    /// <summary>Una persona con ficha de hace un mes, su intervalo actual (abierto, desde ahora) en <paramref name="currentUnit"/> y los pasos anteriores indicados, cerrados.</summary>
    private static async Task<Guid> PersonAsync(Center center, Guid currentUnit, params Stay[] past)
    {
        var resident = await DayCenterFixture.AddResidentAsync(center.Day.AccountId, center.Day.CenterId, currentUnit, $"Persona de etapas {Guid.NewGuid():N} (ficticia)"[..40]);
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        var current = await owner.ExecuteScalarAsync<DateTime>("SELECT vigente_desde FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident", new { resident });
        await owner.ExecuteAsync("UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -30, creado_en) WHERE id = @resident", new { resident });
        foreach (var stay in past)
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT NEWID(), residente_id, centro_id, episodio_id, @Unit, @From, @To, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident
                """, new
            {
                resident, stay.Unit, From = CenterTime.FromLocal(stay.From, center.Zone).UtcDateTime,
                To = stay.To is { } to ? CenterTime.FromLocal(to, center.Zone).UtcDateTime : current,
            });
        }

        return resident;
    }

    /// <summary>Las etapas como «inicio|fin» (fin vacío si sigue), en días antes de hoy en el centro.</summary>
    private static async Task<string> StagesAsync(Center center, Guid resident)
    {
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        var today = LocalToday(center).ToDateTime(TimeOnly.MinValue);
        return await owner.ExecuteScalarAsync<string>("""
            SELECT ISNULL(STRING_AGG(CONCAT(DATEDIFF(DAY, inicio, @today), '|', CASE WHEN fin IS NULL THEN '' ELSE CAST(DATEDIFF(DAY, fin, @today) AS VARCHAR(5)) END), ';')
                          WITHIN GROUP (ORDER BY inicio), N'')
              FROM dbo.fn_etapas_dia(@CenterId, @resident)
            """, new { center.Day.CenterId, resident, today }) ?? "";
    }

    [Theory]
    [InlineData("Europe/Madrid")]
    [InlineData("Atlantic/Canary")]
    public async Task La_etapa_de_dia_la_corta_un_dia_completo_fuera_y_no_un_traslado_ni_una_noche_ni_una_ida_y_vuelta_en_el_dia(string zone)
    {
        var center = await CreateCenterAsync(zone);
        var dayUnit = center.Day.UnitId;

        // Un traslado entre dos unidades de día no la corta.
        Assert.Equal("10|", await StagesAsync(center, await PersonAsync(center, dayUnit, new Stay(center.SecondDayUnit, At(center, 10, 12)))));
        // Una baja por la tarde y la reactivación a la mañana siguiente, tampoco: no falta ningún día.
        Assert.Equal("10|", await StagesAsync(center, await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 10, 12), At(center, 5, 18)), new Stay(dayUnit, At(center, 4, 9)))));
        // Un día entero sin estar en ninguna parte, sí.
        Assert.Equal("10|6;4|", await StagesAsync(center, await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 10, 12), At(center, 6, 18)), new Stay(dayUnit, At(center, 4, 9)))));
        // Un día entero en la residencia, también; los dos días de traslado cuentan en las dos etapas.
        Assert.Equal("10|6;4|", await StagesAsync(center, await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 10, 12), At(center, 6, 12)), new Stay(center.ResidenceUnit, At(center, 6, 12), At(center, 4, 12)), new Stay(dayUnit, At(center, 4, 12)))));
        // Ida y vuelta a la residencia el mismo día: no la corta.
        Assert.Equal("10|", await StagesAsync(center, await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 10, 12), At(center, 5, 10)), new Stay(center.ResidenceUnit, At(center, 5, 10), At(center, 5, 16)), new Stay(dayUnit, At(center, 5, 16)))));
        // Quien está ahora en la residencia tiene su última etapa cerrada.
        Assert.Equal("10|3", await StagesAsync(center, await PersonAsync(center, center.ResidenceUnit, new Stay(dayUnit, At(center, 10, 12), At(center, 3, 12)))));
    }

    /// <summary>Las etapas como «primer día|último día», con sus fechas.</summary>
    private static async Task<string> StageDatesAsync(Center center, Guid resident)
    {
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        return await owner.ExecuteScalarAsync<string>("""
            SELECT STRING_AGG(CONCAT(CONVERT(CHAR(10), inicio, 23), '|', CONVERT(CHAR(10), fin, 23)), ';') WITHIN GROUP (ORDER BY inicio)
              FROM dbo.fn_etapas_dia(@CenterId, @resident)
            """, new { center.Day.CenterId, resident }) ?? "";
    }

    /// <summary>Con fechas fijas a los dos lados de un cambio de hora (29 de marzo y 25 de octubre de 2026): cada instante se pasa al día del centro con el horario de entonces, no con el de hoy.
    /// Se sale de la unidad de día a las 12:00 y se vuelve media hora antes o después de una medianoche, que es donde una hora de diferencia cambia de día.</summary>
    [Theory]
    [InlineData("Europe/Madrid")]
    [InlineData("Atlantic/Canary")]
    public async Task Alrededor_del_cambio_de_hora_los_dias_se_cuentan_con_el_horario_de_ese_momento(string zone)
    {
        var center = await CreateCenterAsync(zone);
        var dayUnit = center.Day.UnitId;
        static DateTime Of(int month, int day, int hour, int minute = 0) => new(2026, month, day, hour, minute, 0);
        async Task<string> AwayAsync(DateTime left, DateTime back) => await StageDatesAsync(center, await PersonAsync(center, center.ResidenceUnit,
            new Stay(dayUnit, left.AddDays(-8), left), new Stay(dayUnit, back, back.Date.AddDays(3).AddHours(12))));

        // Primavera: el día del cambio entero fuera corta la etapa; volver antes de que acabe, no.
        Assert.Equal("2026-03-20|2026-03-28;2026-03-30|2026-04-02", await AwayAsync(Of(3, 28, 12), Of(3, 30, 0, 30)));
        Assert.Equal("2026-03-20|2026-04-01", await AwayAsync(Of(3, 28, 12), Of(3, 29, 23, 30)));
        // Otoño: lo mismo con el día anterior al cambio (aún en horario de verano) y con el del cambio.
        Assert.Equal("2026-10-15|2026-10-23;2026-10-25|2026-10-28", await AwayAsync(Of(10, 23, 12), Of(10, 25, 0, 30)));
        Assert.Equal("2026-10-15|2026-10-27", await AwayAsync(Of(10, 23, 12), Of(10, 24, 23, 30)));
        Assert.Equal("2026-10-16|2026-10-24;2026-10-26|2026-10-29", await AwayAsync(Of(10, 24, 12), Of(10, 26, 0, 30)));
    }

    [Theory]
    [InlineData("Europe/Madrid")]
    [InlineData("Atlantic/Canary")]
    public async Task Un_intervalo_cerrado_a_medianoche_no_cuenta_ese_dia_y_lo_que_la_base_deja_anotar_es_lo_que_la_lista_ensena(string zone)
    {
        var center = await CreateCenterAsync(zone);
        var dayUnit = center.Day.UnitId;
        // En la unidad de día hasta las 00:00 del día 5 (hora del centro), dos días enteros en la residencia, y de vuelta el día 3 a las 23:59.
        var resident = await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 10, 12), At(center, 5, 0)), new Stay(center.ResidenceUnit, At(center, 5, 0), At(center, 3, 23, 59)), new Stay(dayUnit, At(center, 3, 23, 59)));
        Assert.Equal("10|6;3|", await StagesAsync(center, resident));

        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                SELECT NEWID(), scope.id, @CenterId, @ResidenceUnit, SYSUTCDATETIME(), @AccountId FROM (VALUES (@admin), (@nurse)) scope (id)
                """, new { center.Day.CenterId, center.ResidenceUnit, center.Day.AccountId, admin = admin.ProfileScopeId, nurse = nurse.ProfileScopeId });
        }

        using var centerZone = CenterTime.Use(center.Zone);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        foreach (var (days, inDayUnit) in new[] { (6, true), (5, false), (4, false), (3, true) })
        {
            var date = LocalToday(center).AddDays(-days);
            var list = await Attendance(nurse).ListDayAsync(nurse.ProfileScopeId, nurse.CenterId, date);
            Assert.True(list.Ok, list.Error?.Message);
            var mark = await Attendance(nurse).RecordAsync(new RecordAttendanceCommand(
                nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(resident), date, AttendanceState.Asistio, null, null));

            Assert.Equal(inDayUnit, list.Value!.Any(entry => entry.ResidentId.Value == resident));
            Assert.Equal(inDayUnit, mark.Ok);
            if (!inDayUnit)
            {
                Assert.Equal(ApplicationFailureCode.InvalidInput, mark.Error!.Code);
                Assert.Contains("solo se anota de quien está en una unidad de Centro de Día", mark.Error.Message);
            }
        }
    }

    [Fact]
    public async Task Una_ausencia_solo_vale_en_la_etapa_en_que_se_registro_y_una_nueva_no_empieza_antes_de_la_etapa_actual()
    {
        // Como la pauta (Orlando, 2026-12-05): en la unidad de día del día 20 al 10, en la residencia hasta el día 5 y de vuelta desde entonces.
        var center = await CreateCenterAsync("Europe/Madrid");
        var dayUnit = center.Day.UnitId;
        var resident = await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 20, 12), At(center, 10, 12)), new Stay(center.ResidenceUnit, At(center, 10, 12), At(center, 5, 12)), new Stay(dayUnit, At(center, 5, 12)));
        Assert.Equal("20|10;5|", await StagesAsync(center, resident));
        var today = LocalToday(center);
        var oldAbsence = Guid.NewGuid();
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            // Registrada en la etapa anterior (el día 15) y con días de la actual: la base solo la deja entrar con fechas de la etapa actual, así que se atrasa su registro.
            await owner.ExecuteAsync("""
                INSERT INTO dbo.ausencias_programadas
                    (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@oldAbsence, @CenterId, @resident, N'REGISTRADA', @oldAbsence, @from, @to, N'VACACIONES', NULL, @AccountId, N'ADMINISTRACION', @registeredAt)
                """, new
            {
                oldAbsence, center.Day.CenterId, resident, center.Day.AccountId,
                from = today.AddDays(-5).ToDateTime(TimeOnly.MinValue), to = today.AddDays(5).ToDateTime(TimeOnly.MinValue),
                registeredAt = CenterTime.FromLocal(At(center, 15, 10), center.Zone).UtcDateTime,
            });
            // La base no deja empezar una ausencia nueva antes de la etapa actual, ni siquiera a quien escribe directamente.
            var error = await Assert.ThrowsAsync<Microsoft.Data.SqlClient.SqlException>(() => owner.ExecuteAsync("""
                DECLARE @id UNIQUEIDENTIFIER = NEWID();
                INSERT INTO dbo.ausencias_programadas
                    (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@id, @CenterId, @resident, N'REGISTRADA', @id, @from, @from, N'OTRO', NULL, @AccountId, N'ADMINISTRACION', SYSUTCDATETIME())
                """, new { center.Day.CenterId, resident, center.Day.AccountId, from = today.AddDays(-7).ToDateTime(TimeOnly.MinValue) }));
            Assert.Equal(51215, error.Number);
        }

        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        using var centerZone = CenterTime.Use(center.Zone);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        async Task<AttendanceDayStatus> StatusAsync(int days)
        {
            var list = await Attendance(nurse).ListDayAsync(nurse.ProfileScopeId, nurse.CenterId, today.AddDays(-days));
            Assert.True(list.Ok, list.Error?.Message);
            return list.Value!.Single(entry => entry.ResidentId.Value == resident).Status;
        }

        async Task<IReadOnlyList<Guid>> AbsencesAsync()
        {
            var active = await Attendance(nurse).ListAbsencesAsync(nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(resident));
            var ended = await Attendance(nurse).ListEndedAbsencesAsync(nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(resident));
            Assert.True(active.Ok && ended.Ok);
            return [.. active.Value!.Select(a => a.Id), .. ended.Value!.Select(a => a.Id)];
        }

        // La de la etapa anterior no cubre ningún día de la actual, no sale en las listas y no choca con una nueva.
        Assert.Equal(AttendanceDayStatus.SinAnotar, await StatusAsync(3));
        Assert.DoesNotContain(oldAbsence, await AbsencesAsync());
        var before = await Attendance(nurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(resident), today.AddDays(-7), today.AddDays(-4), AbsenceReason.Otro));
        Assert.Equal(ApplicationFailureCode.InvalidInput, before.Error!.Code);
        Assert.Contains("no puede empezar antes del día en que la persona entró en su unidad de Centro de Día", before.Error.Message);
        var registered = await Attendance(nurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            nurse.ProfileScopeId, nurse.CenterId, ResidentId.From(resident), today.AddDays(-5), today.AddDays(-2), AbsenceReason.Otro));
        Assert.True(registered.Ok, registered.Error?.Message);

        Assert.Equal(AttendanceDayStatus.AusenciaProgramada, await StatusAsync(3));
        Assert.Equal(AttendanceDayStatus.SinAnotar, await StatusAsync(1));
        Assert.Equal([registered.Value], await AbsencesAsync());
    }

    /// <summary>Administración y una Enfermería por cada unidad indicada, con la asistencia encendida.</summary>
    private static async Task<(SeededProfile Admin, SeededProfile[] Nurses)> StaffAsync(Center center, params Guid[] nurseUnits)
    {
        var centerId = CenterId.From(center.Day.CenterId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, centerId, UnitId.From(center.Day.UnitId));
        var nurses = new List<SeededProfile>();
        foreach (var unit in nurseUnits)
        {
            nurses.Add(await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, centerId, UnitId.From(unit)));
        }

        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);
        return (admin, [.. nurses]);
    }

    private static RecordAttendanceCommand Absent(SeededProfile actor, Guid resident, DateOnly date) =>
        new(actor.ProfileScopeId, actor.CenterId, ResidentId.From(resident), date, AttendanceState.NoAsistio, AttendanceCause.SinAviso, null);

    [Fact]
    public async Task Tras_pasar_a_la_residencia_rectifica_quien_tiene_la_unidad_de_dia_y_no_quien_solo_tiene_la_de_residencia()
    {
        // ADR 0020, puntos 14 y 15; lectura del DPO, 6.3.
        var center = await CreateCenterAsync("Europe/Madrid");
        var dayUnit = center.Day.UnitId;
        var resident = await PersonAsync(center, dayUnit, new Stay(dayUnit, At(center, 10, 12)));
        using var centerZone = CenterTime.Use(center.Zone);
        var (_, nurses) = await StaffAsync(center, dayUnit, center.ResidenceUnit);
        var (dayNurse, residenceNurse) = (nurses[0], nurses[1]);
        var today = LocalToday(center);
        var id = ResidentId.From(resident);
        var marked = await Attendance(dayNurse).RecordAsync(new RecordAttendanceCommand(dayNurse.ProfileScopeId, dayNurse.CenterId, id, today.AddDays(-2), AttendanceState.Asistio, null, null));
        var absence = await Attendance(dayNurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(dayNurse.ProfileScopeId, dayNurse.CenterId, id, today.AddDays(1), today.AddDays(10), AbsenceReason.Vacaciones));
        Assert.True(marked.Ok && absence.Ok);

        // Pasa hoy a la residencia.
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @current UNIQUEIDENTIFIER =
                    (SELECT id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @resident AND vigente_hasta IS NULL);
                UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE id = @current;
                INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                SELECT NEWID(), residente_id, centro_id, episodio_id, @ResidenceUnit, @now, NULL, @now, modificado_por_cuenta_id, modificado_por_perfil
                  FROM dbo.intervalos_ubicacion_residente WHERE id = @current;
                """, new { resident, center.ResidenceUnit });
        }

        // Quien solo tiene la unidad de residencia recibe lo mismo que con una persona que no existe.
        var unknown = await Attendance(residenceNurse).RecordAsync(Absent(residenceNurse, Guid.NewGuid(), today.AddDays(-2)));
        var byResidence = await Attendance(residenceNurse).RecordAsync(Absent(residenceNurse, resident, today.AddDays(-2)));
        Assert.Equal(unknown.Error!.Code, byResidence.Error!.Code);
        Assert.Equal(unknown.Error.Code, (await Attendance(residenceNurse).ShortenAbsenceAsync(
            new ShortenAbsenceCommand(residenceNurse.ProfileScopeId, residenceNurse.CenterId, absence.Value, today.AddDays(5)))).Error!.Code);
        Assert.Equal(unknown.Error.Code, (await Attendance(residenceNurse).AnnulAbsenceAsync(
            new AbsenceChangeCommand(residenceNurse.ProfileScopeId, residenceNurse.CenterId, absence.Value))).Error!.Code);

        // Quien tiene la unidad de día rectifica la marca y la ausencia, pero ya no fija una pauta ni registra una ausencia nueva.
        var rectified = await Attendance(dayNurse).RecordAsync(Absent(dayNurse, resident, today.AddDays(-2)));
        Assert.True(rectified.Ok, rectified.Error?.Message);
        var shortened = await Attendance(dayNurse).ShortenAbsenceAsync(new ShortenAbsenceCommand(dayNurse.ProfileScopeId, dayNurse.CenterId, absence.Value, today.AddDays(5)));
        Assert.True(shortened.Ok, shortened.Error?.Message);
        var annulled = await Attendance(dayNurse).AnnulAbsenceAsync(new AbsenceChangeCommand(dayNurse.ProfileScopeId, dayNurse.CenterId, absence.Value));
        Assert.True(annulled.Ok, annulled.Error?.Message);
        Assert.False((await Attendance(dayNurse).SetPatternAsync(new SetAttendancePatternCommand(
            dayNurse.ProfileScopeId, dayNurse.CenterId, id, 0, AttendanceRules.Mask(DayOfWeek.Monday)))).Ok);
        Assert.False((await Attendance(dayNurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            dayNurse.ProfileScopeId, dayNurse.CenterId, id, today.AddDays(20), today.AddDays(21), AbsenceReason.Otro))).Ok);
    }

    [Fact]
    public async Task La_pauta_de_quien_vuelve_a_la_unidad_de_dia_no_vuelve_a_valer_y_la_nueva_vale_desde_el_inicio_de_su_etapa()
    {
        // ADR 0020, punto 17; CJ, 1.3. En la unidad de día del día 20 al 10, en la residencia hasta el día 5 y de vuelta desde entonces.
        var center = await CreateCenterAsync("Europe/Madrid");
        var dayUnit = center.Day.UnitId;
        var resident = await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 20, 12), At(center, 10, 12)), new Stay(center.ResidenceUnit, At(center, 10, 12), At(center, 5, 12)), new Stay(dayUnit, At(center, 5, 12)));
        var monday = AttendanceRules.Mask(DayOfWeek.Monday);
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            await owner.ExecuteAsync("""
                INSERT INTO dbo.asistencia_pauta (id, centro_id, residente_id, numero, dias_esperados, vigente_desde, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @CenterId, @resident, 1, @monday, '00010101', @AccountId, N'ENFERMERIA', @changedAt)
                """, new { center.Day.CenterId, resident, monday, center.Day.AccountId, changedAt = CenterTime.FromLocal(At(center, 15, 10), center.Zone).UtcDateTime });
        }

        using var centerZone = CenterTime.Use(center.Zone);
        var (_, nurses) = await StaffAsync(center, dayUnit);
        var nurse = nurses[0];
        var today = LocalToday(center);
        var id = ResidentId.From(resident);
        async Task<bool> HasPatternAsync(int days)
        {
            var list = await Attendance(nurse).ListDayAsync(nurse.ProfileScopeId, nurse.CenterId, today.AddDays(-days));
            Assert.True(list.Ok, list.Error?.Message);
            return list.Value!.Single(entry => entry.ResidentId.Value == resident).HasPattern;
        }

        // La de la etapa anterior vale en sus días, pero no en los de la actual, ni en la pantalla de la pauta.
        Assert.True(await HasPatternAsync(15));
        Assert.False(await HasPatternAsync(3));
        var read = await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, id);
        Assert.True(read.Ok, read.Error?.Message);
        Assert.Equal((1, 0), (read.Value!.Number, read.Value.DaysMask));
        Assert.Empty(read.Value.Versions);

        // Los mismos días que la antigua son una pauta nueva, que vale desde el primer día de la etapa.
        var saved = await Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(nurse.ProfileScopeId, nurse.CenterId, id, 1, monday));
        Assert.True(saved.Ok, saved.Error?.Message);
        Assert.Equal(2, saved.Value);
        Assert.True(await HasPatternAsync(3));
        using var check = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal(today.AddDays(-5).ToDateTime(TimeOnly.MinValue), await check.ExecuteScalarAsync<DateTime>(
            "SELECT vigente_desde FROM dbo.asistencia_pauta WHERE residente_id = @resident AND numero = 2", new { resident }));
    }

    private static async Task GrantUnitAsync(Center center, SeededProfile who, Guid unit)
    {
        using var owner = await TestDatabase.ConnectionFactory.OpenAsync();
        await owner.ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @unit, SYSUTCDATETIME(), @AccountId)
            """, new { who.ProfileScopeId, center.Day.CenterId, unit, center.Day.AccountId });
    }

    /// <summary>El traslado de verdad, con el caso de uso que usan las pantallas, sin habitación ni plaza.</summary>
    private static async Task TransferAsync(SeededProfile admin, ResidentId resident, Guid from, Guid to)
    {
        var service = new ResidentTransferApplicationService(
            new SqlAuthorizationEvidenceProvider(TestDatabase.ConnectionFactory), new FixedIdentity(admin.ExternalSubject), new SqlResidentTransferRepository(TestDatabase.ConnectionFactory));
        var result = await service.TransferAsync(new TransferResidentCommand(
            admin.ProfileScopeId, admin.CenterId, resident, UnitId.From(from), UnitId.From(to), null, null, Guid.NewGuid()));
        Assert.True(result.Ok, result.Error?.Message);
    }

    [Theory]
    [InlineData("Europe/Madrid")]
    [InlineData("Atlantic/Canary")]
    public async Task El_aviso_del_traslado_dice_que_lo_anotado_sigue_valiendo_solo_sin_un_dia_completo_fuera(string zone)
    {
        // La lectura del formulario de traslado, con las mismas fronteras que la etapa de día; «hoy» es el del centro.
        var center = await CreateCenterAsync(zone);
        var repository = new SqlResidentTransferRepository(TestDatabase.ConnectionFactory);
        async Task<bool> KeepsAsync(params Stay[] past)
        {
            var resident = await PersonAsync(center, center.ResidenceUnit, past);
            return await repository.KeepsDayRecordsAsync(new AdministrativeResidentTarget(
                AccountId.From(center.Day.AccountId), CenterId.From(center.Day.CenterId), UnitId.From(center.ResidenceUnit), ResidentId.From(resident)), LocalToday(center));
        }

        Stay Until(int daysAgo, int hour) => new(center.Day.UnitId, At(center, 10, 12), At(center, daysAgo, hour));

        Assert.True(await KeepsAsync(new Stay(center.Day.UnitId, At(center, 10, 12))));
        Assert.True(await KeepsAsync(Until(1, 12)));
        // Cerrado hoy a las 00:00: su último día fue ayer y no falta ninguno.
        Assert.True(await KeepsAsync(Until(0, 0)));
        // Cerrado ayer a las 00:00: ayer entero estuvo fuera.
        Assert.False(await KeepsAsync(Until(1, 0)));
        Assert.False(await KeepsAsync(Until(2, 12)));
        Assert.False(await KeepsAsync());
    }

    [Fact]
    public async Task Entre_dos_unidades_de_dia_cada_una_ve_los_dias_que_la_persona_estuvo_en_ella_y_la_pauta_y_las_ausencias_van_con_la_persona()
    {
        // ADR 0019 (cambio de unidad dentro del Centro de Día) y ADR 0020, puntos 15 y 16: el traslado entre dos unidades de día no corta la etapa.
        var center = await CreateCenterAsync("Europe/Madrid");
        var (oldUnit, newUnit) = (center.Day.UnitId, center.SecondDayUnit);
        using var centerZone = CenterTime.Use(center.Zone);
        var today = LocalToday(center);
        var id = ResidentId.From(await PersonAsync(center, oldUnit, new Stay(oldUnit, At(center, 20, 12))));
        var (admin, nurses) = await StaffAsync(center, oldUnit, newUnit);
        var (oldNurse, newNurse) = (nurses[0], nurses[1]);
        await GrantUnitAsync(center, admin, newUnit);

        // Lo anota Enfermería de la primera unidad: un día con nota, la pauta y una ausencia ya terminada.
        var marked = await Attendance(oldNurse).RecordAsync(new RecordAttendanceCommand(
            oldNurse.ProfileScopeId, oldNurse.CenterId, id, today.AddDays(-7), AttendanceState.NoAsistio, AttendanceCause.Otro, "Cambio de domicilio"));
        Assert.True(marked.Ok, marked.Error?.Message);
        var pattern = await Attendance(oldNurse).SetPatternAsync(new SetAttendancePatternCommand(oldNurse.ProfileScopeId, oldNurse.CenterId, id, 0, AttendanceRules.Mask(DayOfWeek.Monday)));
        Assert.True(pattern.Ok, pattern.Error?.Message);
        var absence = await Attendance(oldNurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            oldNurse.ProfileScopeId, oldNurse.CenterId, id, today.AddDays(-12), today.AddDays(-10), AbsenceReason.Vacaciones));
        Assert.True(absence.Ok, absence.Error?.Message);
        var next = await Attendance(oldNurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            oldNurse.ProfileScopeId, oldNurse.CenterId, id, today.AddDays(3), today.AddDays(5), AbsenceReason.Otro));
        Assert.True(next.Ok, next.Error?.Message);
        await TransferAsync(admin, id, oldUnit, newUnit);

        // Otra persona, trasladada hace 5 días, para mirar los días de después.
        var earlier = ResidentId.From(await PersonAsync(center, newUnit, new Stay(oldUnit, At(center, 20, 12), At(center, 5, 12)), new Stay(newUnit, At(center, 5, 12))));

        async Task<AttendanceDayEntry?> OnDayAsync(SeededProfile actor, ResidentId resident, int daysAgo)
        {
            var list = await Attendance(actor).ListDayAsync(actor.ProfileScopeId, actor.CenterId, today.AddDays(-daysAgo));
            Assert.True(list.Ok, list.Error?.Message);
            return list.Value!.SingleOrDefault(entry => entry.ResidentId == resident);
        }

        async Task<ScheduledAbsence?> EndedAsync(SeededProfile actor)
        {
            var list = await Attendance(actor).ListEndedAbsencesAsync(actor.ProfileScopeId, actor.CenterId, null);
            Assert.True(list.Ok, list.Error?.Message);
            return list.Value!.SingleOrDefault(a => a.Id == absence.Value);
        }

        // Cada día, quien tenía a la persona: la nota de antes del traslado no pasa a la unidad nueva. El día del traslado cuenta para las dos.
        Assert.Equal("Cambio de domicilio", (await OnDayAsync(oldNurse, id, 7))!.Mark!.Note);
        Assert.Null(await OnDayAsync(newNurse, id, 7));
        Assert.NotNull(await OnDayAsync(oldNurse, id, 0));
        Assert.NotNull(await OnDayAsync(newNurse, id, 0));
        Assert.NotNull(await OnDayAsync(oldNurse, earlier, 5));
        Assert.NotNull(await OnDayAsync(newNurse, earlier, 5));
        Assert.Null(await OnDayAsync(oldNurse, earlier, 3));
        Assert.NotNull(await OnDayAsync(newNurse, earlier, 3));

        // La pauta y las ausencias, también las terminadas, van con la persona: las ve su unidad de ahora y dejan de verlas en la anterior.
        Assert.True((await Attendance(newNurse).ReadPatternAsync(newNurse.ProfileScopeId, newNurse.CenterId, id)).Ok);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Attendance(oldNurse).ReadPatternAsync(oldNurse.ProfileScopeId, oldNurse.CenterId, id)).Error!.Code);
        Assert.Equal(AbsenceReason.Vacaciones, (await EndedAsync(newNurse))!.Reason);
        Assert.Null(await EndedAsync(oldNurse));
        Assert.Equal(next.Value, Assert.Single((await Attendance(newNurse).ListAbsencesAsync(newNurse.ProfileScopeId, newNurse.CenterId, id)).Value!).Id);
        Assert.Empty((await Attendance(oldNurse).ListAbsencesAsync(oldNurse.ProfileScopeId, oldNurse.CenterId, id)).Value!);
    }

    [Fact]
    public async Task Con_el_traslado_real_ir_a_la_residencia_deja_de_contar_la_asistencia_y_volver_el_mismo_dia_conserva_la_pauta_el_basal_y_la_familia()
    {
        // ADR 0020, puntos 4, 16 y 17. Sin un día completo fuera, la etapa de día no se corta: es también como se deshace un traslado equivocado.
        var center = await CreateCenterAsync("Europe/Madrid");
        var (dayUnit, residenceUnit) = (center.Day.UnitId, center.ResidenceUnit);
        var centerId = CenterId.From(center.Day.CenterId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, centerId, UnitId.From(dayUnit));
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, centerId, UnitId.From(dayUnit), ["BASELINE_INITIAL_COMPLETE"]);
        await GrantUnitAsync(center, admin, residenceUnit);
        await GrantUnitAsync(center, nurse, residenceUnit);
        using var centerZone = CenterTime.Use(center.Zone);

        // Lo que es de la persona: basal firmado, familiar, pauta y una ausencia por venir.
        var resident = await AdministracionResidentesTests.CreateResidentAsync(admin, "Persona que va y vuelve (ficticia)");
        await DatabaseTriggerTests.SignFullDraftAsync(new SqlBaselineRepository(TestDatabase.ConnectionFactory), nurse, resident, BaselineReason.Alta);
        await PortalFamiliarTests.AddFamilyAsync(admin, resident);
        var today = LocalToday(center);
        var monday = AttendanceRules.Mask(DayOfWeek.Monday);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);
        var pattern = await Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(nurse.ProfileScopeId, nurse.CenterId, resident, 0, monday));
        Assert.True(pattern.Ok, pattern.Error?.Message);
        var absence = await Attendance(nurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, today.AddDays(3), today.AddDays(6), AbsenceReason.Vacaciones));
        Assert.True(absence.Ok, absence.Error?.Message);

        async Task<int> LocationPendingAsync() =>
            (await new SqlAdministrationOverview(TestDatabase.ConnectionFactory).ReadAsync(
                new AccountAdministrationAccess(admin.ProfileScopeId, admin.AccountId, admin.CenterId), AdministrationOverviewApplicationService.PeriodAt(DateTimeOffset.UtcNow, center.Zone))).ResidentsLocationPending;
        async Task<IReadOnlyList<Guid>> AbsencesAsync()
        {
            var list = await Attendance(nurse).ListAbsencesAsync(nurse.ProfileScopeId, nurse.CenterId, null);
            Assert.True(list.Ok, list.Error?.Message);
            return [.. list.Value!.Select(a => a.Id)];
        }

        Assert.Equal(0, await LocationPendingAsync());
        await TransferAsync(admin, resident, dayUnit, residenceUnit);

        // En la residencia sin habitación: ubicación pendiente, y la asistencia ya no admite ni enseña nada nuevo suyo.
        Assert.Equal(1, await LocationPendingAsync());
        Assert.False((await Attendance(nurse).SetPatternAsync(new SetAttendancePatternCommand(nurse.ProfileScopeId, nurse.CenterId, resident, 1, 0))).Ok);
        Assert.False((await Attendance(nurse).RegisterAbsenceAsync(new RegisterAbsenceCommand(
            nurse.ProfileScopeId, nurse.CenterId, resident, today.AddDays(20), today.AddDays(21), AbsenceReason.Otro))).Ok);
        Assert.DoesNotContain(absence.Value, await AbsencesAsync());
        Assert.False((await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, resident)).Ok);

        await TransferAsync(admin, resident, residenceUnit, dayUnit);

        Assert.Equal(0, await LocationPendingAsync());
        Assert.Equal("0|", await StagesAsync(center, resident.Value));
        var read = await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, resident);
        Assert.True(read.Ok, read.Error?.Message);
        Assert.Equal((1, monday), (read.Value!.Number, read.Value.DaysMask));
        Assert.Contains(absence.Value, await AbsencesAsync());
        using var check = await TestDatabase.ConnectionFactory.OpenAsync();
        Assert.Equal("1|1|0", await check.ExecuteScalarAsync<string>("""
            SELECT CONCAT((SELECT COUNT(*) FROM dbo.basales_version WHERE residente_id = @id), '|',
                          (SELECT COUNT(*) FROM dbo.residentes_familiares WHERE residente_id = @id), '|',
                          (SELECT COUNT(*) FROM dbo.asistencia_dia WHERE residente_id = @id))
            """, new { id = resident.Value }));
    }

    [Fact]
    public async Task Al_volver_con_el_traslado_real_tras_dias_en_la_residencia_sale_sin_pauta_y_la_ausencia_antigua_no_vale()
    {
        // ADR 0020, punto 17; CJ, 1.3. La ida se siembra con fechas pasadas (la base no deja cambiarlas después); la vuelta es el traslado de verdad.
        var center = await CreateCenterAsync("Europe/Madrid");
        var (dayUnit, residenceUnit) = (center.Day.UnitId, center.ResidenceUnit);
        var resident = await PersonAsync(center, residenceUnit,
            new Stay(dayUnit, At(center, 20, 12), At(center, 6, 12)), new Stay(residenceUnit, At(center, 6, 12)));
        var id = ResidentId.From(resident);
        var today = LocalToday(center);
        var monday = AttendanceRules.Mask(DayOfWeek.Monday);
        var oldAbsence = Guid.NewGuid();
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, CenterId.From(center.Day.CenterId), UnitId.From(dayUnit));
        await GrantUnitAsync(center, admin, residenceUnit);
        using var centerZone = CenterTime.Use(center.Zone);
        var on = await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, admin.CenterId, 0, true, true, true));
        Assert.True(on.Ok, on.Error?.Message);

        await TransferAsync(admin, id, residenceUnit, dayUnit);
        Assert.Equal("20|6;0|", await StagesAsync(center, resident));

        // La pauta y la ausencia de la etapa anterior, con la fecha en que se anotaron entonces (el día 15).
        using (var owner = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            var registeredAt = CenterTime.FromLocal(At(center, 15, 10), center.Zone).UtcDateTime;
            await owner.ExecuteAsync("""
                INSERT INTO dbo.asistencia_pauta (id, centro_id, residente_id, numero, dias_esperados, vigente_desde, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (NEWID(), @CenterId, @resident, 1, @monday, '00010101', @AccountId, N'ENFERMERIA', @registeredAt);
                INSERT INTO dbo.ausencias_programadas
                    (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                VALUES (@oldAbsence, @CenterId, @resident, N'REGISTRADA', @oldAbsence, @from, @to, N'VACACIONES', NULL, @AccountId, N'ADMINISTRACION', @registeredAt)
                """, new
            {
                oldAbsence, center.Day.CenterId, resident, monday, center.Day.AccountId, registeredAt,
                from = today.ToDateTime(TimeOnly.MinValue), to = today.AddDays(5).ToDateTime(TimeOnly.MinValue),
            });
        }

        var list = await Attendance(nurse).ListDayAsync(nurse.ProfileScopeId, nurse.CenterId, today);
        Assert.True(list.Ok, list.Error?.Message);
        var entry = list.Value!.Single(e => e.ResidentId == id);
        Assert.False(entry.HasPattern);
        Assert.NotEqual(AttendanceDayStatus.AusenciaProgramada, entry.Status);
        var read = await Attendance(nurse).ReadPatternAsync(nurse.ProfileScopeId, nurse.CenterId, id);
        Assert.True(read.Ok, read.Error?.Message);
        Assert.Equal((1, 0), (read.Value!.Number, read.Value.DaysMask));
        var absences = await Attendance(nurse).ListAbsencesAsync(nurse.ProfileScopeId, nurse.CenterId, id);
        Assert.True(absences.Ok, absences.Error?.Message);
        Assert.Empty(absences.Value!);
        var followUp = await Attendance(admin).ListFollowUpAsync(admin.ProfileScopeId, admin.CenterId);
        Assert.True(followUp.Ok, followUp.Error?.Message);
        Assert.Contains(followUp.Value!.WithoutPattern, w => w.ResidentId == id);
    }

    [Fact]
    public async Task El_seguimiento_no_cuenta_las_faltas_de_antes_de_la_ultima_etapa_de_dia()
    {
        // ADR 0020, punto 16; CJ, 2.3. En la unidad de día del día 20 al 6, tres días enteros en la residencia y de vuelta desde el día 2.
        var center = await CreateCenterAsync("Europe/Madrid");
        var dayUnit = center.Day.UnitId;
        var resident = await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 20, 12), At(center, 6, 12)), new Stay(center.ResidenceUnit, At(center, 6, 12), At(center, 2, 12)), new Stay(dayUnit, At(center, 2, 12)));
        Assert.Equal("20|6;2|", await StagesAsync(center, resident));
        using var centerZone = CenterTime.Use(center.Zone);
        var (admin, nurses) = await StaffAsync(center, dayUnit);
        var today = LocalToday(center);
        // Vino el día 10 y faltó del 9 al 6 (etapa anterior) y el 2 y el 1 (etapa actual): dos días seguidos, no seis.
        var came = await Attendance(nurses[0]).RecordAsync(new RecordAttendanceCommand(
            nurses[0].ProfileScopeId, nurses[0].CenterId, ResidentId.From(resident), today.AddDays(-10), AttendanceState.Asistio, null, null));
        Assert.True(came.Ok, came.Error?.Message);
        foreach (var days in new[] { 9, 8, 7, 6, 2, 1 })
        {
            var mark = await Attendance(nurses[0]).RecordAsync(Absent(nurses[0], resident, today.AddDays(-days)));
            Assert.True(mark.Ok, mark.Error?.Message);
        }

        var followUp = await Attendance(admin).ListFollowUpAsync(admin.ProfileScopeId, admin.CenterId);

        Assert.True(followUp.Ok, followUp.Error?.Message);
        Assert.DoesNotContain(followUp.Value!.Absences, a => a.ResidentId.Value == resident);
        Assert.DoesNotContain(followUp.Value.Unmarked, u => u.ResidentId.Value == resident);
        Assert.Contains(followUp.Value.WithoutPattern, w => w.ResidentId.Value == resident);
    }

    [Fact]
    public async Task El_ultimo_dia_que_vino_no_salta_a_una_etapa_anterior_y_la_lista_dice_desde_cuando_ha_mirado()
    {
        // ADR 0020, punto 16. Vino el día 10, pasó tres días enteros en la residencia y desde que volvió, el día 4, no ha venido.
        var center = await CreateCenterAsync("Europe/Madrid");
        var dayUnit = center.Day.UnitId;
        var resident = await PersonAsync(center, dayUnit,
            new Stay(dayUnit, At(center, 20, 12), At(center, 8, 12)), new Stay(center.ResidenceUnit, At(center, 8, 12), At(center, 4, 12)), new Stay(dayUnit, At(center, 4, 12)));
        using var centerZone = CenterTime.Use(center.Zone);
        var (admin, nurses) = await StaffAsync(center, dayUnit);
        var today = LocalToday(center);
        var came = await Attendance(nurses[0]).RecordAsync(new RecordAttendanceCommand(
            nurses[0].ProfileScopeId, nurses[0].CenterId, ResidentId.From(resident), today.AddDays(-10), AttendanceState.Asistio, null, null));
        Assert.True(came.Ok, came.Error?.Message);
        foreach (var days in new[] { 3, 2, 1 })
        {
            var mark = await Attendance(nurses[0]).RecordAsync(Absent(nurses[0], resident, today.AddDays(-days)));
            Assert.True(mark.Ok, mark.Error?.Message);
        }

        var followUp = await Attendance(admin).ListFollowUpAsync(admin.ProfileScopeId, admin.CenterId);

        Assert.True(followUp.Ok, followUp.Error?.Message);
        var entry = Assert.Single(followUp.Value!.Absences, a => a.ResidentId.Value == resident);
        Assert.Equal((3, null, today.AddDays(-4)), (entry.Days, entry.LastCame, entry.Since));
    }
}
