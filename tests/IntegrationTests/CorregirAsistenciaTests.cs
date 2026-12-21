using System.Text.Json;
using Dapper;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Audit;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Domain.ReturnHome;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using Day = ResidApp.IntegrationTests.TestSupport.DayCenterFixture.Day;

namespace ResidApp.IntegrationTests;

/// <summary>
/// Administración corrige la asistencia ya anotada de quien está de baja, suspendido o en un centro que ya no ofrece Centro de Día (script 0141; Orlando, 2026-12-21). Los números entre paréntesis
/// son las condiciones de docs/privacidad/correccion-asistencia-baja-suspension-lectura-dpo.md.
/// </summary>
public class CorregirAsistenciaTests
{
    private const string Note = "Nota que Administración no lee";

    private const string ThirdParty = "Persona Restringida";

    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private sealed class FixedTenant(TenantScope scope) : ITenantContext
    {
        public Task<TenantScope?> GetAsync(CancellationToken ct = default) => Task.FromResult<TenantScope?>(scope);
    }

    /// <summary>El centro, su personal, su unidad de residencia y lo que había anotado de la persona antes de su situación actual.</summary>
    private sealed record Case(Day Day, SeededProfile Admin, SeededProfile Nurse, Guid ResidenceUnit, DateOnly Marked, Guid Absence, Guid Restriction)
    {
        public ResidentId Resident => ResidentId.From(Day.ResidentId);
    }

    private static DateOnly Today => CenterTime.TodayAt(DateTimeOffset.UtcNow);

    private static SqlConnectionFactory As(SeededProfile who) => new(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(who.ExternalSubject, who.ProfileScopeId)));

    private static AttendanceApplicationService Attendance(SeededProfile who) =>
        new(new SqlProfileScopeDirectoryProvider(As(who)), new FixedIdentity(who.ExternalSubject), new SqlAttendanceRepository(As(who)), TimeProvider.System);

    private static ReturnHomeApplicationService ReturnHome(SeededProfile who) =>
        new(new SqlProfileScopeDirectoryProvider(As(who)), new FixedIdentity(who.ExternalSubject), new SqlReturnHomeRepository(As(who)));

    private static AttendanceRectificationApplicationService Rectification(SeededProfile who) =>
        new(new SqlProfileScopeDirectoryProvider(As(who)), new FixedIdentity(who.ExternalSubject), new SqlAttendanceRectificationRepository(As(who)));

    private static T Ok<T>(ApplicationResult<T> result)
    {
        Assert.True(result.Ok, result.Error?.Message);
        return result.Value!;
    }

    private static async Task<int> CountAsync(string sql, object parameters)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        return await db.ExecuteScalarAsync<int>(sql, parameters);
    }

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        await db.ExecuteAsync(sql, parameters);
    }

    /// <summary>El mensaje de la base, o nulo si lo admite.</summary>
    private static async Task<string?> TryAsync(string sql, object parameters)
    {
        try
        {
            await ExecuteAsync(sql, parameters);
            return null;
        }
        catch (Microsoft.Data.SqlClient.SqlException error)
        {
            return error.Message;
        }
    }

    /// <summary>Un día anotado «No vino · Otro motivo» con nota, una ausencia de cinco días y una restricción de entrega, anotados como siempre, y la persona aún activa en su unidad de día.</summary>
    private static async Task<Case> CreateAsync()
    {
        var day = await DayCenterFixture.CreateAsync(CenterServiceType.CentroDeDia);
        var residence = await DayCenterFixture.AddOtherServiceWithUnitAsync(day.CenterId, CenterServiceType.Residencia);
        var center = CenterId.From(day.CenterId);
        var admin = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, center, UnitId.From(day.UnitId));
        var nurse = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, center, UnitId.From(day.UnitId));
        await ExecuteAsync("""
            UPDATE dbo.residentes SET creado_en = DATEADD(DAY, -5, creado_en) WHERE id = @ResidentId;
            INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
            SELECT TOP (1) NEWID(), residente_id, centro_id, episodio_id, unidad_id, DATEADD(DAY, -5, vigente_desde), vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId ORDER BY vigente_desde;
            """, new { day.ResidentId });
        Ok(await Attendance(admin).SetCenterAsync(new SetAttendanceCenterCommand(admin.ProfileScopeId, center, 0, true, true, true)));
        Ok(await ReturnHome(admin).SetFunctionAsync(new SetReturnHomeFunctionCommand(admin.ProfileScopeId, center, ReturnHomeFunction.RestriccionEntrega, 0, true, new(true, true, true, true))));
        var resident = ResidentId.From(day.ResidentId);
        var marked = Today.AddDays(-2);
        Ok(await Attendance(nurse).RecordAsync(new RecordAttendanceCommand(nurse.ProfileScopeId, center, resident, marked, AttendanceState.NoAsistio, AttendanceCause.Otro, Note)));
        var absence = Ok(await Attendance(nurse).RegisterAbsenceAsync(
            new RegisterAbsenceCommand(nurse.ProfileScopeId, center, resident, Today.AddDays(2), Today.AddDays(6), AbsenceReason.IngresoHospitalario)));
        var restriction = Ok(await ReturnHome(admin).AddRestrictionAsync(new AddDeliveryRestrictionCommand(admin.ProfileScopeId, center, resident, ThirdParty, true)));
        return new Case(day, admin, nurse, residence, marked, absence, restriction);
    }

    /// <summary>La baja se da a mano, con el plazo de conservación ya vencido: no hay un plazo nuevo para corregir (14).</summary>
    private static Task DischargeAsync(Case c) => ExecuteAsync("""
        DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @episode UNIQUEIDENTIFIER, @unit UNIQUEIDENTIFIER;
        SELECT @episode = episodio_id, @unit = unidad_id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId AND vigente_hasta IS NULL;
        INSERT INTO dbo.bajas_residente (id, residente_id, centro_id, episodio_id, unidad_id, motivo_codigo, conservar_hasta, dada_por_cuenta_id, dada_en)
        VALUES (NEWID(), @ResidentId, @CenterId, @episode, @unit, 'ALTA_VOLUNTARIA', DATEADD(DAY, -1, CAST(@now AS DATE)), @AccountId, @now);
        UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE residente_id = @ResidentId AND vigente_hasta IS NULL;
        UPDATE dbo.residentes SET estado = 'INACTIVE', motivo_inactivacion = N'baja de prueba', inactivado_en = @now, inactivado_por_cuenta_id = @AccountId,
               inactivado_por_perfil = 'ADMINISTRACION' WHERE id = @ResidentId;
        """, new { c.Day.ResidentId, c.Day.CenterId, c.Day.AccountId });

    private static Task MoveToResidenceAsync(Case c) => ExecuteAsync("""
        SET XACT_ABORT ON;
        BEGIN TRANSACTION;
        DECLARE @now DATETIME2(3) = SYSUTCDATETIME(), @current UNIQUEIDENTIFIER =
            (SELECT id FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @ResidentId AND vigente_hasta IS NULL);
        UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @now WHERE id = @current;
        INSERT INTO dbo.intervalos_ubicacion_residente (id, residente_id, centro_id, episodio_id, unidad_id, vigente_desde, vigente_hasta, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
        SELECT NEWID(), residente_id, centro_id, episodio_id, @ResidenceUnit, @now, NULL, @now, modificado_por_cuenta_id, modificado_por_perfil
          FROM dbo.intervalos_ubicacion_residente WHERE id = @current;
        COMMIT TRANSACTION;
        """, new { c.Day.ResidentId, c.ResidenceUnit });

    /// <summary>El centro deja el servicio como en la realidad: la persona pasa a la residencia, la unidad de día se desactiva y Plataforma da de baja el servicio.</summary>
    private static async Task DropDayServiceAsync(Case c)
    {
        await MoveToResidenceAsync(c);
        // Al desactivar la última unidad de día, la aplicación apaga sola la asistencia y el regreso a casa.
        Ok(await AdministracionResidentesTests.BuildEstructura(c.Admin.ExternalSubject).ChangeUnitStatusAsync(
            new ChangeUnitStatusCommand(c.Admin.ProfileScopeId, c.Admin.CenterId, UnitId.From(c.Day.UnitId), false)));
        var (accountId, scopeId, subject) = (Guid.NewGuid(), Guid.NewGuid(), $"test-corr-{Guid.NewGuid():N}"[..28]);
        await ExecuteAsync("""
            INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@accountId, @subject, N'Operador de correcciones', 'ACTIVE', SYSUTCDATETIME());
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@scopeId, @accountId, @platform, 'PLATAFORMA', 'ACTIVE', SYSUTCDATETIME(), @accountId)
            """, new { accountId, scopeId, subject, platform = PlatformCenter.Id });
        using var asPlatform = await new SqlConnectionFactory(TestDatabase.ConnectionString, new FixedTenant(new TenantScope(subject, scopeId))).OpenAsync();
        await asPlatform.ExecuteAsync("""
            DECLARE @referencia NVARCHAR(40), @ahora DATETIME2(3) = DATEADD(MINUTE, -5, SYSUTCDATETIME());
            EXEC dbo.quitar_servicio_centro @CenterId, N'CENTRO_DE_DIA', N'CORREO', @ahora, @accountId, @referencia OUTPUT;
            """, new { c.Day.CenterId, accountId });
    }

    private static async Task PutInAsync(Case c, RectificationSituation situation)
    {
        switch (situation)
        {
            case RectificationSituation.DeBaja:
                await DischargeAsync(c);
                break;
            case RectificationSituation.Suspendida:
                Ok(await EstadoResidenteTests.Build(c.Admin.ExternalSubject).SuspendAsync(new SuspendResidentCommand(c.Admin.ProfileScopeId, c.Admin.CenterId, c.Resident, Guid.NewGuid(), null)));
                break;
            case RectificationSituation.SinServicio:
                await DropDayServiceAsync(c);
                break;
            default:
                await MoveToResidenceAsync(c);
                break;
        }
    }

    private static async Task<AttendanceRectification> OpenAsync(Case c, bool restrictions = false) =>
        Ok(await Rectification(c.Admin).OpenAsync(c.Admin.ProfileScopeId, c.Admin.CenterId, c.Resident, null, restrictions));

    private static Task<ApplicationResult<bool>> MarkAsync(
        SeededProfile who, Case c, AttendanceState? state, AttendanceCause? cause = null, int seen = 1, DateOnly? date = null, RectificationReason? reason = RectificationReason.ErrorDelCentro) =>
        Rectification(who).RectifyMarkAsync(new RectifyMarkCommand(who.ProfileScopeId, who.CenterId, c.Resident, date ?? c.Marked, seen, state, cause, reason));

    private static Task<ApplicationResult<bool>> AbsenceAsync(SeededProfile who, Case c, DateOnly? newTo, RectificationReason? reason = RectificationReason.PeticionDeLaPersona) =>
        Rectification(who).RectifyAbsenceAsync(new RectifyAbsenceCommand(who.ProfileScopeId, who.CenterId, c.Resident, c.Absence, newTo, reason));

    private static Task<ApplicationResult<bool>> RestrictionAsync(SeededProfile who, Case c, bool erase = false, RectificationReason? reason = RectificationReason.PeticionDeLaPersona) =>
        Rectification(who).RemoveRestrictionAsync(new RectifyRestrictionCommand(who.ProfileScopeId, who.CenterId, c.Resident, c.Restriction, erase, reason));

    private static Task<int> MarksAsync(Case c) => CountAsync("SELECT COUNT(*) FROM dbo.asistencia_dia WHERE residente_id = @ResidentId", new { c.Day.ResidentId });

    private static Task<int> AbsenceRowsAsync(Case c) => CountAsync("SELECT COUNT(*) FROM dbo.ausencias_programadas WHERE residente_id = @ResidentId", new { c.Day.ResidentId });

    private static Task<int> RestrictionRowsAsync(Case c) => CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega WHERE residente_id = @ResidentId", new { c.Day.ResidentId });

    private static async Task AssertUntouchedAsync(Case c) =>
        Assert.Equal((1, 1, 1), (await MarksAsync(c), await AbsenceRowsAsync(c), await RestrictionRowsAsync(c)));

    /// <summary>La acción y el porqué de cada línea de auditoría de Administración sobre la persona desde <paramref name="since"/>, en orden.</summary>
    private static async Task<IReadOnlyList<(string Action, string? Reason)>> AuditAsync(Case c, DateTime since)
    {
        using var db = await TestDatabase.ConnectionFactory.OpenAsync();
        return (await db.QueryAsync<(string, string?)>("""
            SELECT accion_codigo, proposito_codigo FROM dbo.eventos_auditoria WITH (NOLOCK)
             WHERE residente_id = @ResidentId AND cuenta_id = @Account AND ocurrido_en >= @since ORDER BY ocurrido_en, accion_codigo
            """, new { c.Day.ResidentId, Account = c.Admin.AccountId.Value, since })).ToList();
    }

    [Theory]
    [InlineData(RectificationSituation.DeBaja)]
    [InlineData(RectificationSituation.Suspendida)]
    [InlineData(RectificationSituation.SinServicio)]
    public async Task Administracion_corrige_lo_que_ya_estaba_anotado_y_lo_anterior_queda(RectificationSituation situation)
    {
        var c = await CreateAsync();
        await PutInAsync(c, situation);

        // Como hasta ahora, nadie lo corrige por el camino de siempre (4).
        Assert.False((await Attendance(c.Nurse).RecordAsync(new RecordAttendanceCommand(c.Nurse.ProfileScopeId, c.Nurse.CenterId, c.Resident, c.Marked, AttendanceState.Asistio, null, null))).Ok);
        Assert.False((await Attendance(c.Admin).AnnulAbsenceAsync(new AbsenceChangeCommand(c.Admin.ProfileScopeId, c.Admin.CenterId, c.Absence))).Ok);
        await AssertUntouchedAsync(c);

        var since = DateTime.UtcNow.AddMilliseconds(-1);
        var open = await OpenAsync(c);

        Assert.Equal(situation, open.Situation);
        Assert.Equal(situation == RectificationSituation.SinServicio ? null : Today, open.Since);
        var mark = Assert.Single(open.Marks);
        Assert.Equal((c.Marked, 1, AttendanceState.NoAsistio, AttendanceCause.Otro, SystemProfile.Enfermeria), (mark.Date, mark.Number, mark.State, mark.Cause!.Value, mark.Entry.By));
        Assert.Equal((new DateOnly(c.Marked.Year, c.Marked.Month, 1), true), (open.Month!.Value, open.Months.Contains(open.Month.Value)));
        var absence = Assert.Single(open.Absences);
        Assert.Equal((c.Absence, Today.AddDays(2), Today.AddDays(6), SystemProfile.Enfermeria), (absence.Id, absence.From, absence.To, absence.Registered.By));

        // Ni la nota, ni el motivo de la ausencia, ni el nombre de la restricción, ni quién anotó (9 y 10).
        Assert.True(open.HasRestrictions);
        Assert.Null(open.Restrictions);
        var sent = JsonSerializer.Serialize(open, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.DoesNotContain(Note, sent);
        Assert.DoesNotContain(ThirdParty, sent);
        Assert.DoesNotContain("IngresoHospitalario", sent);
        Assert.DoesNotContain(c.Nurse.AccountId.Value.ToString(), sent);

        Ok(await MarkAsync(c.Admin, c, AttendanceState.Asistio));
        Ok(await AbsenceAsync(c.Admin, c, Today.AddDays(4)));
        Assert.Equal(Today.AddDays(4), Assert.Single((await OpenAsync(c)).Absences).To);
        Ok(await AbsenceAsync(c.Admin, c, null));
        var named = await OpenAsync(c, restrictions: true);
        Assert.Equal((c.Restriction, ThirdParty), (named.Restrictions!.Single().Id, named.Restrictions!.Single().Name));
        Ok(await RestrictionAsync(c.Admin, c, erase: true));

        // La primera anotación sigue igual, con su nota; la nueva la firma Administración, sin nota (7).
        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            var rows = (await db.QueryAsync<(int, string, string?, string?, string)>(
                "SELECT numero, estado_codigo, causa_codigo, nota, anotado_por_perfil FROM dbo.asistencia_dia WHERE residente_id = @ResidentId ORDER BY numero", new { c.Day.ResidentId })).ToList();
            Assert.Equal([(1, "NO_ASISTIO", "OTRO", Note, "ENFERMERIA"), (2, "ASISTIO", null, null, "ADMINISTRACION")], rows);
        }

        Assert.Equal((3, 2), (await AbsenceRowsAsync(c), await RestrictionRowsAsync(c)));
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE residente_id = @ResidentId", new { c.Day.ResidentId }));
        var after = await OpenAsync(c);
        Assert.Equal((AttendanceState.Asistio, null, SystemProfile.Administracion), (after.Marks.Single().State, after.Marks.Single().Cause, after.Marks.Single().Entry.By));
        Assert.Empty(after.Absences);
        Assert.False(after.HasRestrictions);

        // Quién abre, quién ve los nombres y por qué se corrige; nunca lo que había ni lo que queda (8, 11 y 12).
        Assert.Equal(
            [
                ("ATTENDANCE_RECTIFY_OPEN", null), ("ATTENDANCE_RECTIFY", "ERROR_CENTRO"), ("ABSENCE_RECTIFY_SHORTEN", "PETICION_PERSONA"), ("ATTENDANCE_RECTIFY_OPEN", null),
                ("ABSENCE_RECTIFY_ANNUL", "PETICION_PERSONA"), ("ATTENDANCE_RECTIFY_OPEN", null), ("DELIVERY_RESTRICTION_OPEN", null), ("DELIVERY_RESTRICTION_RECTIFY", "PETICION_PERSONA"),
                ("DELIVERY_RESTRICTION_ERASE", null), ("ATTENDANCE_RECTIFY_OPEN", null),
            ],
            await AuditAsync(c, since));
        Assert.Equal(0, await CountAsync(
            "SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @ResidentId AND accion_codigo LIKE N'%RECTIFY%' AND justificacion IS NOT NULL", new { c.Day.ResidentId }));

        // Corregir no reactiva nada (3).
        Assert.Equal(situation == RectificationSituation.DeBaja ? 1 : 0, await CountAsync("SELECT COUNT(*) FROM dbo.residentes WHERE id = @ResidentId AND estado = 'INACTIVE'", new { c.Day.ResidentId }));
        Assert.Equal(situation == RectificationSituation.Suspendida ? 1 : 0,
            await CountAsync("SELECT COUNT(*) FROM dbo.suspensiones_residente WHERE residente_id = @ResidentId AND finalizada_en IS NULL", new { c.Day.ResidentId }));
        Assert.Equal(situation == RectificationSituation.SinServicio ? 0 : 1,
            await CountAsync("SELECT COUNT(*) FROM dbo.servicios_centro WHERE centro_id = @CenterId AND servicio_codigo = N'CENTRO_DE_DIA'", new { c.Day.CenterId }));
    }

    [Theory]
    [InlineData(RectificationSituation.DeBaja, "ASSISTANCE_RESIDENT_INVALID", "REGRESO_RESIDENT_INVALID")]
    [InlineData(RectificationSituation.Suspendida, "ASSISTANCE_RESIDENT_INVALID", "REGRESO_RESIDENT_INVALID")]
    [InlineData(RectificationSituation.SinServicio, "ASSISTANCE_CENTER_INVALID", "REGRESO_CENTER_INVALID")]
    public async Task Nada_nuevo_se_anota_de_esa_persona_ni_lo_corrige_otro_perfil(RectificationSituation situation, string attendanceError, string returnError)
    {
        var c = await CreateAsync();
        await PutInAsync(c, situation);
        var key = new { c.Day.CenterId, c.Day.ResidentId, c.Day.AccountId, Date = c.Marked.ToDateTime(TimeOnly.MinValue), Other = c.Marked.AddDays(1).ToDateTime(TimeOnly.MinValue) };
        Task<string?> Mark(string date, int number, string profile, string? note = null) => TryAsync($"""
            INSERT INTO dbo.asistencia_dia (id, centro_id, residente_id, fecha, numero, estado_codigo, causa_codigo, nota, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, {date}, {number}, {(note is null ? "'ASISTIO', NULL, NULL" : $"'NO_ASISTIO', 'OTRO', N'{note}'")}, @AccountId, '{profile}', SYSUTCDATETIME())
            """, key);

        // Un día sin anotar: ni por la pantalla ni en la base (4).
        Assert.Contains("ese día no tiene nada anotado", (await MarkAsync(c.Admin, c, AttendanceState.Asistio, date: c.Marked.AddDays(1))).Error!.Message);
        Assert.Contains("CK_asd_perfil", await Mark("@Other", 1, "ADMINISTRACION") ?? "");
        // Administración nunca firma una nota, y los demás perfiles siguen sin poder (2 y 5).
        Assert.Contains("CK_asd_perfil", await Mark("@Date", 2, "ADMINISTRACION", "otra nota") ?? "");
        foreach (var profile in new[] { "AUXILIAR", "ENFERMERIA", "MEDICINA" })
        {
            Assert.Contains(attendanceError, await Mark("@Date", 2, profile) ?? "");
        }

        foreach (var profile in new[] { "FAMILIAR", "PLATAFORMA" })
        {
            Assert.Contains("CK_asd_perfil", await Mark("@Date", 2, profile) ?? "");
        }

        Assert.Contains(attendanceError, await TryAsync("""
            INSERT INTO dbo.asistencia_pauta (id, centro_id, residente_id, numero, dias_esperados, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, 1, 31, @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, key) ?? "");
        Assert.Contains(attendanceError, await TryAsync("""
            DECLARE @id UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.ausencias_programadas (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@id, @CenterId, @ResidentId, 'REGISTRADA', @id, DATEADD(DAY, 20, @Date), DATEADD(DAY, 21, @Date), 'VACACIONES', @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, key) ?? "");
        Assert.Contains(attendanceError, await TryAsync("""
            INSERT INTO dbo.ausencias_programadas (id, centro_id, residente_id, tipo_codigo, ausencia_id, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, 'ANULADA', @absence, 'ERROR', @AccountId, 'ENFERMERIA', SYSUTCDATETIME())
            """, new { c.Day.CenterId, c.Day.ResidentId, c.Day.AccountId, absence = c.Absence }) ?? "");
        Assert.Contains(returnError, await TryAsync("""
            DECLARE @id UNIQUEIDENTIFIER = NEWID();
            INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@id, @CenterId, @ResidentId, N'ALTA', @id, @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, key) ?? "");
        Assert.Contains(returnError, await TryAsync("""
            INSERT INTO dbo.regreso_como_vuelve (id, centro_id, residente_id, numero, medio_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, 1, N'FAMILIA', @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, key) ?? "");
        await AssertUntouchedAsync(c);
    }

    [Fact]
    public async Task Con_la_persona_activa_y_el_servicio_en_marcha_Administracion_sigue_sin_poder_tocar_una_marca()
    {
        var c = await CreateAsync();

        // Aquí no sale nada de su etapa actual: se corrige donde siempre (2).
        var open = await OpenAsync(c);
        Assert.Equal(RectificationSituation.EtapaAnterior, open.Situation);
        Assert.Empty(open.Marks);
        Assert.Empty(open.Months);
        Assert.Empty(open.Absences);
        Assert.False(open.HasRestrictions);
        Assert.Null((await OpenAsync(c, restrictions: true)).Restrictions);

        Assert.Contains("se corrige ahora en «Asistencia»", (await MarkAsync(c.Admin, c, AttendanceState.Asistio)).Error!.Message);
        Assert.False((await AbsenceAsync(c.Admin, c, null)).Ok);
        Assert.False((await RestrictionAsync(c.Admin, c)).Ok);
        Assert.Contains("ASSISTANCE_RECTIFICATION_INVALID", await TryAsync("""
            INSERT INTO dbo.asistencia_dia (id, centro_id, residente_id, fecha, numero, estado_codigo, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
            VALUES (NEWID(), @CenterId, @ResidentId, @Date, 2, 'ASISTIO', @AccountId, 'ADMINISTRACION', SYSUTCDATETIME())
            """, new { c.Day.CenterId, c.Day.ResidentId, c.Day.AccountId, Date = c.Marked.ToDateTime(TimeOnly.MinValue) }) ?? "");
        await AssertUntouchedAsync(c);
    }

    [Fact]
    public async Task Tras_pasar_a_la_residencia_se_corrigen_aqui_la_ausencia_y_la_restriccion_pero_no_las_marcas()
    {
        var c = await CreateAsync();
        await MoveToResidenceAsync(c);

        var open = await OpenAsync(c, restrictions: true);

        Assert.Equal(RectificationSituation.EtapaAnterior, open.Situation);
        Assert.Empty(open.Marks);
        Assert.Equal(c.Absence, Assert.Single(open.Absences).Id);
        Assert.Equal(ThirdParty, Assert.Single(open.Restrictions!).Name);
        Assert.Contains("se corrige ahora en «Asistencia»", (await MarkAsync(c.Admin, c, AttendanceState.Asistio)).Error!.Message);
        Ok(await AbsenceAsync(c.Admin, c, null));
        Ok(await RestrictionAsync(c.Admin, c));
        // Sin pedir que se borre, el nombre se conserva, sin verse.
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE residente_id = @ResidentId", new { c.Day.ResidentId }));
        Assert.Equal((1, 2, 2), (await MarksAsync(c), await AbsenceRowsAsync(c), await RestrictionRowsAsync(c)));
    }

    [Fact]
    public async Task Solo_Administracion_con_la_unidad_de_dia_y_todos_los_demas_reciben_lo_mismo_que_con_quien_no_existe()
    {
        var c = await CreateAsync();
        await DischargeAsync(c);
        var center = CenterId.From(c.Day.CenterId);
        var unit = UnitId.From(c.Day.UnitId);

        async Task DeniedAsync(SeededProfile who, ResidentId resident)
        {
            var read = await Rectification(who).OpenAsync(who.ProfileScopeId, who.CenterId, resident, null, true);
            var results = new[]
            {
                read.Error,
                (await Rectification(who).RectifyMarkAsync(new RectifyMarkCommand(who.ProfileScopeId, who.CenterId, resident, c.Marked, 1, AttendanceState.Asistio, null, RectificationReason.ErrorDelCentro))).Error,
                (await Rectification(who).RectifyAbsenceAsync(new RectifyAbsenceCommand(who.ProfileScopeId, who.CenterId, resident, c.Absence, null, RectificationReason.ErrorDelCentro))).Error,
                (await Rectification(who).RemoveRestrictionAsync(new RectifyRestrictionCommand(who.ProfileScopeId, who.CenterId, resident, c.Restriction, true, RectificationReason.ErrorDelCentro))).Error,
            };
            Assert.All(results, error => Assert.Equal(ApplicationFailureCode.AccessDenied, error?.Code));
            Assert.Single(results.Select(error => error!.Message).Distinct());
        }

        // Los demás perfiles del mismo centro y la misma unidad (1).
        foreach (var profile in new[] { SystemProfile.Auxiliar, SystemProfile.Enfermeria, SystemProfile.Medicina, SystemProfile.DireccionClinica })
        {
            await DeniedAsync(await SeedFixture.AddProfileToCenterAsync(profile, center, unit), c.Resident);
        }

        // Administración: sin la unidad de día, de otro centro, y con el ámbito limitado a otra persona.
        await DeniedAsync(await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, center, UnitId.From(c.ResidenceUnit)), c.Resident);
        await DeniedAsync(await SeedFixture.CreateProfileAsync(SystemProfile.Administracion), c.Resident);
        var other = await DayCenterFixture.AddResidentAsync(c.Day.AccountId, c.Day.CenterId, c.Day.UnitId, "Otra persona (ficticia)");
        var limited = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, center, unit);
        await ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_residente (id, ambito_perfil_id, centro_id, residente_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @other, SYSUTCDATETIME(), @AccountId)
            """, new { limited.ProfileScopeId, c.Day.CenterId, other, c.Day.AccountId });
        await DeniedAsync(limited, c.Resident);

        // Quien no existe y quien nunca estuvo en una unidad de día, para la Administración que sí tiene las dos unidades: no se distingue si asistió.
        await ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @ResidenceUnit, SYSUTCDATETIME(), @AccountId)
            """, new { c.Admin.ProfileScopeId, c.Day.CenterId, c.ResidenceUnit, c.Day.AccountId });
        await DeniedAsync(c.Admin, ResidentId.From(Guid.NewGuid()));
        await DeniedAsync(c.Admin, ResidentId.From(await DayCenterFixture.AddResidentAsync(c.Day.AccountId, c.Day.CenterId, c.ResidenceUnit, "Persona de la residencia (ficticia)")));

        await AssertUntouchedAsync(c);
        Assert.Equal(0, await CountAsync("SELECT COUNT(*) FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE centro_id = @CenterId AND accion_codigo LIKE N'%RECTIFY%'", new { c.Day.CenterId }));
        Assert.Single((await OpenAsync(c)).Marks);
    }

    [Fact]
    public async Task Una_ausencia_o_una_restriccion_de_otra_persona_no_se_corrige_con_su_identificador()
    {
        var c = await CreateAsync();
        var theirs = await CreateAsync();
        await DischargeAsync(c);
        await DischargeAsync(theirs);

        Assert.Equal(ApplicationFailureCode.Conflict, (await AbsenceAsync(c.Admin, c with { Absence = theirs.Absence }, null)).Error!.Code);
        Assert.False((await RestrictionAsync(c.Admin, c with { Restriction = theirs.Restriction }, erase: true)).Ok);

        await AssertUntouchedAsync(c);
        await AssertUntouchedAsync(theirs);
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.restriccion_entrega_nombre WHERE residente_id = @ResidentId", new { theirs.Day.ResidentId }));
    }

    [Theory]
    [InlineData(null)]
    [InlineData((RectificationReason)99)]
    public async Task Sin_decir_por_que_o_como_queda_no_se_corrige_nada(RectificationReason? reason)
    {
        var c = await CreateAsync();
        await DischargeAsync(c);

        Assert.Equal(ApplicationFailureCode.InvalidInput, (await MarkAsync(c.Admin, c, AttendanceState.Asistio, reason: reason)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await AbsenceAsync(c.Admin, c, null, reason)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await RestrictionAsync(c.Admin, c, reason: reason)).Error!.Code);
        // Con motivo, pero sin decir cómo queda o diciéndolo a medias.
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await MarkAsync(c.Admin, c, null)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await MarkAsync(c.Admin, c, AttendanceState.NoAsistio)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await MarkAsync(c.Admin, c, AttendanceState.Asistio, AttendanceCause.SinAviso)).Error!.Code);

        await AssertUntouchedAsync(c);
    }

    [Fact]
    public async Task Otro_motivo_quita_la_nota_y_repetirlo_responde_lo_mismo_sin_escribir_otra_fila()
    {
        var c = await CreateAsync();
        await DischargeAsync(c);

        // El día ya constaba como «Otro motivo»: lo que cambia es que deja de llevar la nota (5).
        var removed = await MarkAsync(c.Admin, c, AttendanceState.NoAsistio, AttendanceCause.Otro);
        var repeated = await MarkAsync(c.Admin, c, AttendanceState.NoAsistio, AttendanceCause.Otro, seen: 2);

        Assert.True(removed.Ok && repeated.Ok);
        Assert.Equal(2, await MarksAsync(c));
        Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.asistencia_dia WHERE residente_id = @ResidentId AND numero = 2 AND nota IS NULL AND causa_codigo = 'OTRO'", new { c.Day.ResidentId }));
    }

    [Fact]
    public async Task Con_una_version_vieja_o_un_ultimo_dia_que_no_acorta_no_se_guarda()
    {
        var c = await CreateAsync();
        await DischargeAsync(c);
        Ok(await MarkAsync(c.Admin, c, AttendanceState.Asistio));

        Assert.Equal(ApplicationFailureCode.Conflict, (await MarkAsync(c.Admin, c, AttendanceState.NoAsistio, AttendanceCause.SinAviso)).Error!.Code);
        Assert.Equal(2, await MarksAsync(c));

        // Antes de empezar, el mismo último día y uno posterior (6).
        foreach (var to in new[] { Today.AddDays(1), Today.AddDays(6), Today.AddDays(9) })
        {
            Assert.Equal(ApplicationFailureCode.InvalidInput, (await AbsenceAsync(c.Admin, c, to)).Error!.Code);
        }

        Assert.Equal(1, await AbsenceRowsAsync(c));
        Ok(await AbsenceAsync(c.Admin, c, null));
        Assert.Equal(ApplicationFailureCode.Conflict, (await AbsenceAsync(c.Admin, c, null)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, (await AbsenceAsync(c.Admin, c, Today.AddDays(3))).Error!.Code);
        Assert.Equal(2, await AbsenceRowsAsync(c));
    }

    [Fact]
    public async Task Si_la_suspension_termina_con_la_pantalla_abierta_la_marca_ya_no_se_corrige_aqui()
    {
        var c = await CreateAsync();
        await PutInAsync(c, RectificationSituation.Suspendida);
        var seen = Assert.Single((await OpenAsync(c)).Marks).Number;
        await ExecuteAsync("UPDATE dbo.suspensiones_residente SET finalizada_en = SYSUTCDATETIME(), finalizada_por_cuenta_id = @AccountId WHERE residente_id = @ResidentId AND finalizada_en IS NULL",
            new { c.Day.AccountId, c.Day.ResidentId });

        var result = await MarkAsync(c.Admin, c, AttendanceState.Asistio, seen: seen);

        Assert.Contains("la situación de la persona ha cambiado", result.Error!.Message);
        await AssertUntouchedAsync(c);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Una_correccion_espera_a_quien_cambia_la_situacion_de_la_persona_y_decide_con_lo_que_queda()
    {
        // 15: la reactivación (aquí, el final de la suspensión) está a medias cuando se pulsa «Guardar la corrección».
        var c = await CreateAsync();
        await PutInAsync(c, RectificationSituation.Suspendida);
        using var holder = await TestDatabase.ConnectionFactory.OpenAsync();
        using var holding = holder.BeginTransaction();
        await holder.ExecuteAsync("SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId", new { c.Day.ResidentId }, holding);
        await holder.ExecuteAsync("UPDATE dbo.suspensiones_residente SET finalizada_en = SYSUTCDATETIME(), finalizada_por_cuenta_id = @AccountId WHERE residente_id = @ResidentId AND finalizada_en IS NULL",
            new { c.Day.AccountId, c.Day.ResidentId }, holding);

        var correction = Task.Run(() => MarkAsync(c.Admin, c, AttendanceState.Asistio));
        await Task.WhenAny(correction, Task.Delay(1500));
        Assert.False(correction.IsCompleted, "La corrección tiene que esperar a quien está cambiando la situación de la persona");
        holding.Commit();

        Assert.Contains("la situación de la persona ha cambiado", (await correction.WaitAsync(TimeSpan.FromSeconds(30))).Error!.Message);
        await AssertUntouchedAsync(c);
    }

    [Fact]
    [Trait("Categoria", "Concurrencia")]
    public async Task Dos_correcciones_a_la_vez_del_mismo_dia_no_se_pisan()
    {
        var c = await CreateAsync();
        await DischargeAsync(c);
        var second = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Administracion, CenterId.From(c.Day.CenterId), UnitId.From(c.Day.UnitId));

        var results = await Task.WhenAll(
            Task.Run(() => MarkAsync(c.Admin, c, AttendanceState.Asistio)),
            Task.Run(() => MarkAsync(second, c, AttendanceState.NoAsistio, AttendanceCause.SinAviso)));

        Assert.Single(results, result => result.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, results.Single(result => !result.Ok).Error!.Code);
        Assert.Equal(2, await MarksAsync(c));
    }

    [Fact]
    public async Task La_auditoria_del_centro_dice_quien_corrigio_y_por_que_sin_lo_que_habia_ni_lo_que_queda()
    {
        var c = await CreateAsync();
        await DischargeAsync(c);
        Ok(await MarkAsync(c.Admin, c, AttendanceState.Asistio));
        Ok(await RestrictionAsync(c.Admin, c));

        using (var db = await TestDatabase.ConnectionFactory.OpenAsync())
        {
            var lines = (await db.QueryAsync<(string Action, string Resource, Guid Row)>("""
                SELECT accion_codigo, tipo_recurso, recurso_id FROM dbo.eventos_auditoria WITH (NOLOCK) WHERE residente_id = @ResidentId AND accion_codigo LIKE N'%[_]RECTIFY' ORDER BY ocurrido_en
                """, new { c.Day.ResidentId })).ToList();
            Assert.Equal([("ATTENDANCE_RECTIFY", "ATTENDANCE"), ("DELIVERY_RESTRICTION_RECTIFY", "DELIVERY_RESTRICTION")], lines.Select(line => (line.Action, line.Resource)));
            Assert.Equal(1, await db.ExecuteScalarAsync<int>("SELECT COUNT(*) FROM dbo.asistencia_dia WHERE id = @Row AND numero = 2", new { lines[0].Row }));
        }

        var page = Ok(await AdministracionResidentesTests.BuildEstructura(c.Admin.ExternalSubject).ListAuditAsync(
            new ListAdministrativeAuditQuery(c.Admin.ProfileScopeId, c.Admin.CenterId, CenterTime.Today.AddDays(-1), CenterTime.Today.AddDays(1), null, null)));
        Assert.Equal(RectificationReason.ErrorDelCentro, Assert.Single(page.Entries, entry => entry.Action == "ATTENDANCE_RECTIFY").Rectification);
        Assert.Equal(RectificationReason.PeticionDeLaPersona, Assert.Single(page.Entries, entry => entry.Action == "DELIVERY_RESTRICTION_RECTIFY").Rectification);
        // Las demás líneas no llevan motivo, y todas las de corregir están entre las que ve el centro.
        Assert.Null(Assert.Single(page.Entries, entry => entry.Action == "DELIVERY_RESTRICTION_ADD").Rectification);
        Assert.All(["ATTENDANCE_RECTIFY_OPEN", "ABSENCE_RECTIFY_ANNUL", "ABSENCE_RECTIFY_SHORTEN"], action => Assert.True(AdministrativeAudit.IsAdministrative(action), action));
    }
}
