using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Infrastructure.Authorization;
using ResidApp.Infrastructure.Persistence;
using ResidApp.IntegrationTests.TestSupport;
using ResidApp.Shared;
using static ResidApp.IntegrationTests.AdministracionResidentesTests;

namespace ResidApp.IntegrationTests;

/// <summary>«Mis turnos» (script 0146; propuesta docs/producto/turnos-visibles-al-personal-propuesta.md): quién ve qué turnos, qué no sale nunca y el interruptor del centro.</summary>
public class MisTurnosTests
{
    private static readonly DateOnly Today = CenterTime.Today;

    private sealed class FixedIdentity(string subject) : ISessionIdentityProvider
    {
        public Task<VerifiedIdentity?> GetVerifiedIdentityAsync(CancellationToken ct = default) => Task.FromResult<VerifiedIdentity?>(new VerifiedIdentity(subject));
    }

    private static StaffScheduleApplicationService Build(SeededProfile who) => new(
        new SqlProfileScopeDirectoryProvider(TestDatabase.ConnectionFactory), new FixedIdentity(who.ExternalSubject), new SqlStaffScheduleRepository(TestDatabase.ConnectionFactory));

    private static Task<ApplicationResult<StaffShifts>> MineAsync(SeededProfile who) => Build(who).ListMineAsync(who.ProfileScopeId, who.CenterId);

    private static Task<ApplicationResult<bool>> SwitchAsync(SeededProfile who, int version, bool on, bool informed = true) =>
        Build(who).SetStateAsync(new SetStaffScheduleCommand(who.ProfileScopeId, who.CenterId, version, on, informed));

    private static async Task ExecuteAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        await connection.ExecuteAsync(sql, parameters);
    }

    private static async Task<int> CountAsync(string sql, object parameters)
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        return await connection.ExecuteScalarAsync<int>(sql, parameters);
    }

    private static async Task<Guid> TeamAsync(SeededProfile admin, UnitId unit, string name, params SeededProfile[] members)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.equipos (id, centro_id, unidad_id, nombre_visible, estado, creado_en, creado_por_cuenta_id)
            VALUES (@id, @center, @unit, @name, 'ACTIVE', SYSUTCDATETIME(), @actor);
            """, new { id, center = admin.CenterId.Value, unit = unit.Value, name, actor = admin.AccountId.Value });
        foreach (var member in members)
        {
            await ExecuteAsync("""
                INSERT INTO dbo.equipos_miembros (id, centro_id, equipo_id, cuenta_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @center, @id, @account, SYSUTCDATETIME(), @actor);
                """, new { id, center = admin.CenterId.Value, account = member.AccountId.Value, actor = admin.AccountId.Value });
        }

        return id;
    }

    private static async Task<Guid> ShiftAsync(SeededProfile admin, string name, string start, string end)
    {
        var id = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.turnos_catalogo (id, centro_id, nombre_visible, hora_inicio, hora_fin, estado, creado_en, creado_por_cuenta_id)
            VALUES (@id, @center, @name, @start, @end, 'ACTIVE', SYSUTCDATETIME(), @actor);
            """, new { id, center = admin.CenterId.Value, name, start, end, actor = admin.AccountId.Value });
        return id;
    }

    private static Task PlanAsync(SeededProfile admin, Guid team, Guid shift, DateOnly date, string? justification = null) => ExecuteAsync("""
        INSERT INTO dbo.planificacion_turnos (id, centro_id, unidad_id, equipo_id, turno_id, fecha, lote_id, conflicto_justificacion, creado_en, creado_por_cuenta_id)
        SELECT NEWID(), centro_id, unidad_id, id, @shift, @date, NEWID(), @justification, SYSUTCDATETIME(), @actor FROM dbo.equipos WHERE id = @team;
        """, new { team, shift, date = date.ToDateTime(TimeOnly.MinValue), justification, actor = admin.AccountId.Value });

    private static Task NameAsync(SeededProfile who, string? name) =>
        ExecuteAsync("UPDATE dbo.cuentas SET nombre_visible = @name WHERE id = @id", new { id = who.AccountId.Value, name });

    [Theory]
    [InlineData(SystemProfile.Auxiliar)]
    [InlineData(SystemProfile.Enfermeria)]
    [InlineData(SystemProfile.Medicina)]
    public async Task CadaPersona_VeSoloLosTurnosDeSusEquipos_DeHoyACuatroSemanas_ConSusCompaneros(SystemProfile profile)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var me = await SeedFixture.AddProfileToCenterAsync(profile, admin.CenterId, admin.UnitId);
        var mate = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        var stranger = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        await NameAsync(me, "Berta Ficticia");
        await NameAsync(mate, null);
        await NameAsync(stranger, "Persona de otro equipo");
        var morning = await ShiftAsync(admin, "Mañana", "07:00", "15:00");
        var night = await ShiftAsync(admin, "Noche", "22:00", "06:00");
        var mine = await TeamAsync(admin, admin.UnitId, "Equipo A", me, mate);
        var second = await TeamAsync(admin, admin.UnitId, "Equipo B", me);
        var other = await TeamAsync(admin, admin.UnitId, "Equipo ajeno", stranger, mate);
        await PlanAsync(admin, mine, morning, Today);
        await PlanAsync(admin, second, night, Today, "Baja médica de una compañera");
        await PlanAsync(admin, mine, morning, Today.AddDays(27));
        await PlanAsync(admin, mine, morning, Today.AddDays(28));
        await PlanAsync(admin, mine, morning, Today.AddDays(-1));
        await PlanAsync(admin, other, morning, Today.AddDays(1));
        await PlanAsync(admin, mine, night, Today.AddDays(2));
        await ExecuteAsync("""
            UPDATE dbo.planificacion_turnos SET retirado_en = SYSUTCDATETIME(), retirado_por_cuenta_id = @actor WHERE equipo_id = @mine AND turno_id = @night
            """, new { mine, night, actor = admin.AccountId.Value });
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);

        var result = await MineAsync(me);

        Assert.True(result.Ok, result.Error?.Message);
        Assert.True(result.Value!.InAnyTeam);
        Assert.Equal(
            [(Today, "Equipo A", "Mañana"), (Today, "Equipo B", "Noche"), (Today.AddDays(27), "Equipo A", "Mañana")],
            result.Value.Shifts.Select(s => (s.Date, s.TeamName, s.ShiftName)));
        Assert.Equal(["Berta Ficticia", null], result.Value.Shifts[0].MemberNames);
        Assert.Equal((new TimeOnly(22, 0), new TimeOnly(6, 0), true), (result.Value.Shifts[1].Start, result.Value.Shifts[1].End, result.Value.Shifts[1].CrossesMidnight));
        // Ni la justificación ni el identificador de acceso salen por ningún campo.
        var everything = System.Text.Json.JsonSerializer.Serialize(result.Value);
        Assert.DoesNotContain("Baja", everything);
        Assert.DoesNotContain(mate.ExternalSubject, everything);
    }

    [Fact]
    public async Task AlSalirDelEquipo_OAlPerderLaUnidad_DejaDeVerlo_YOtroCentroNoVeNada()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var leaves = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        var losesUnit = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var stays = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        await NameAsync(leaves, "Quien se va");
        await NameAsync(losesUnit, "Quien pierde la unidad");
        var foreignAdmin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var foreign = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, foreignAdmin.CenterId, foreignAdmin.UnitId);
        var team = await TeamAsync(admin, admin.UnitId, "Equipo A", leaves, losesUnit, stays);
        await PlanAsync(admin, team, await ShiftAsync(admin, "Mañana", "07:00", "15:00"), Today.AddDays(1));
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);
        Assert.True((await SwitchAsync(foreignAdmin, 0, on: true)).Ok);
        Assert.Single((await MineAsync(leaves)).Value!.Shifts);
        Assert.Single((await MineAsync(losesUnit)).Value!.Shifts);

        await ExecuteAsync("UPDATE dbo.equipos_miembros SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @actor WHERE cuenta_id = @account",
            new { account = leaves.AccountId.Value, actor = admin.AccountId.Value });
        await ExecuteAsync("UPDATE dbo.ambitos_perfil_unidad SET revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @actor WHERE ambito_perfil_id = @scope",
            new { scope = losesUnit.ProfileScopeId, actor = admin.AccountId.Value });

        foreach (var gone in new[] { leaves, losesUnit, foreign })
        {
            var seen = (await MineAsync(gone)).Value!;
            Assert.False(seen.InAnyTeam);
            Assert.Empty(seen.Shifts);
        }

        // Quien se queda ya no ve a quien salió del equipo ni a quien sigue apuntado pero ya no trabaja en la unidad.
        Assert.Equal([null], Assert.Single((await MineAsync(stays)).Value!.Shifts).MemberNames);
        // Con el ámbito de una compañera, o en un centro que no es el suyo, no hay acceso.
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Build(foreign).ListMineAsync(stays.ProfileScopeId, admin.CenterId)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await Build(foreign).ListMineAsync(foreign.ProfileScopeId, admin.CenterId)).Error!.Code);
    }

    [Theory]
    [InlineData("UPDATE dbo.cuentas SET estado = 'SUSPENDED' WHERE id = @account")]
    [InlineData("UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = SYSUTCDATETIME(), revocado_por_cuenta_id = @actor WHERE id = @scope")]
    public async Task ConLaCuentaOElPerfilSuspendidos_NiEntra_NiSaleSuNombreEntreLosCompaneros(string suspend)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var gone = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Enfermeria, admin.CenterId, admin.UnitId);
        var stays = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        await NameAsync(gone, "Persona suspendida");
        await NameAsync(stays, "Persona que sigue");
        var team = await TeamAsync(admin, admin.UnitId, "Equipo A", gone, stays);
        await PlanAsync(admin, team, await ShiftAsync(admin, "Mañana", "07:00", "15:00"), Today);
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);
        Assert.Equal(["Persona que sigue", "Persona suspendida"], Assert.Single((await MineAsync(stays)).Value!.Shifts).MemberNames);

        await ExecuteAsync(suspend, new { account = gone.AccountId.Value, scope = gone.ProfileScopeId, actor = admin.AccountId.Value });

        Assert.Equal(["Persona que sigue"], Assert.Single((await MineAsync(stays)).Value!.Shifts).MemberNames);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await MineAsync(gone)).Error!.Code);
    }

    [Fact]
    public async Task ElTurnoQueEmpezoAyer_SaleSoloSiSigueEnCurso()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var me = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        var team = await TeamAsync(admin, admin.UnitId, "Equipo A", me);
        // 24 horas: uno termina hoy a las 23:59; el otro terminó hoy a las 00:00.
        await PlanAsync(admin, team, await ShiftAsync(admin, "En curso", "23:59", "23:59"), Today.AddDays(-1));
        await PlanAsync(admin, team, await ShiftAsync(admin, "Terminado", "00:00", "00:00"), Today.AddDays(-1));
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);

        Assert.Equal((Today.AddDays(-1), "En curso"), Assert.Single((await MineAsync(me)).Value!.Shifts.Select(s => (s.Date, s.ShiftName))));
    }

    /// <summary>Decisión de Orlando (2026-12-30): el personal ve lo mismo que la planificación de Administración, que enseña los turnos de un equipo inactivado hasta que se retiran.</summary>
    [Fact]
    public async Task ConElEquipoInactivado_SusTurnosSeVenHastaQueSeRetiran()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var me = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        var team = await TeamAsync(admin, admin.UnitId, "Equipo A", me);
        await PlanAsync(admin, team, await ShiftAsync(admin, "Mañana", "07:00", "15:00"), Today);
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);

        await ExecuteAsync("UPDATE dbo.equipos SET estado = 'INACTIVE' WHERE id = @team", new { team });
        Assert.Single((await MineAsync(me)).Value!.Shifts);

        await ExecuteAsync("UPDATE dbo.planificacion_turnos SET retirado_en = SYSUTCDATETIME(), retirado_por_cuenta_id = @actor WHERE equipo_id = @team",
            new { team, actor = admin.AccountId.Value });
        Assert.Empty((await MineAsync(me)).Value!.Shifts);
    }

    [Fact]
    public async Task ConLaUnidadInactivada_SusTurnosDejanDeVerse()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var me = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);
        await PlanAsync(admin, await TeamAsync(admin, admin.UnitId, "Equipo A", me), await ShiftAsync(admin, "Mañana", "07:00", "15:00"), Today);
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);
        Assert.Single((await MineAsync(me)).Value!.Shifts);

        await ExecuteAsync("UPDATE dbo.unidades SET estado = 'INACTIVE' WHERE id = @unit", new { unit = admin.UnitId.Value });

        var after = await MineAsync(me);
        Assert.Empty(after.Value?.Shifts ?? new List<StaffShift>());
    }

    [Fact]
    public async Task LaMismaPersonaEnDosCentros_VeEnCadaUnoSoloLoDeEse()
    {
        var here = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var there = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var me = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, here.CenterId, here.UnitId);
        var otherScope = Guid.NewGuid();
        await ExecuteAsync("""
            INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
            VALUES (@otherScope, @account, @center, 'AUXILIAR', 'ACTIVE', SYSUTCDATETIME(), @actor);
            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @otherScope, @center, @unit, SYSUTCDATETIME(), @actor);
            """, new { otherScope, account = me.AccountId.Value, center = there.CenterId.Value, unit = there.UnitId.Value, actor = there.AccountId.Value });
        await PlanAsync(here, await TeamAsync(here, here.UnitId, "Equipo de aquí", me), await ShiftAsync(here, "Mañana", "07:00", "15:00"), Today);
        await PlanAsync(there, await TeamAsync(there, there.UnitId, "Equipo de allí", me), await ShiftAsync(there, "Tarde", "15:00", "22:00"), Today);
        Assert.True((await SwitchAsync(here, 0, on: true)).Ok);

        Assert.Equal("Equipo de aquí", Assert.Single((await MineAsync(me)).Value!.Shifts).TeamName);
        // El interruptor es de cada centro: en el otro sigue apagado.
        Assert.Equal(ApplicationFailureCode.Conflict, (await Build(me).ListMineAsync(otherScope, there.CenterId)).Error!.Code);
        Assert.True((await SwitchAsync(there, 0, on: true)).Ok);
        Assert.Equal("Equipo de allí", Assert.Single((await Build(me).ListMineAsync(otherScope, there.CenterId)).Value!.Shifts).TeamName);
    }

    [Fact]
    public async Task DosPersonasALaVez_UnaLoEnciendeYLaOtraRecibeElConflicto()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);

        var results = await Task.WhenAll(SwitchAsync(admin, 0, on: true), SwitchAsync(admin, 0, on: true));

        Assert.Single(results, r => r.Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, Assert.Single(results, r => !r.Ok).Error!.Code);
    }

    [Theory]
    [InlineData(SystemProfile.DireccionClinica)]
    [InlineData(SystemProfile.Familiar)]
    public async Task LosDemasPerfiles_NoTienenMisTurnos(SystemProfile profile)
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var other = await SeedFixture.AddProfileToCenterAsync(profile, admin.CenterId, admin.UnitId);
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);

        Assert.Equal(ApplicationFailureCode.AccessDenied, (await MineAsync(other)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await SwitchAsync(other, 1, on: false)).Error!.Code);
    }

    [Fact]
    public async Task ElInterruptor_EmpiezaApagado_SoloLoCambiaAdministracion_ConConfirmacion_YQuedaEnLaAuditoria()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        var aide = await SeedFixture.AddProfileToCenterAsync(SystemProfile.Auxiliar, admin.CenterId, admin.UnitId);

        Assert.Equal(new StaffScheduleState(false, 0), (await Build(admin).ReadStateAsync(admin.ProfileScopeId, admin.CenterId)).Value);
        Assert.Equal("Tu centro no tiene activado «Mis turnos».", (await MineAsync(aide)).Error!.Message);
        Assert.Equal(ApplicationFailureCode.InvalidInput, (await SwitchAsync(admin, 0, on: true, informed: false)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await SwitchAsync(aide, 0, on: true)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, (await SwitchAsync(admin, 0, on: false)).Error!.Code);
        Assert.True((await SwitchAsync(admin, 0, on: true)).Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, (await SwitchAsync(admin, 0, on: true)).Error!.Code);
        Assert.Equal(ApplicationFailureCode.Conflict, (await SwitchAsync(admin, 0, on: false)).Error!.Code);
        Assert.True((await MineAsync(aide)).Ok);
        // Administración gestiona la planificación en su pantalla: esta es solo para el personal.
        Assert.Equal(ApplicationFailureCode.AccessDenied, (await MineAsync(admin)).Error!.Code);
        Assert.True((await SwitchAsync(admin, 1, on: false, informed: false)).Ok);
        Assert.Equal(ApplicationFailureCode.Conflict, (await MineAsync(aide)).Error!.Code);

        foreach (var action in new[] { "STAFF_SCHEDULE_ON", "STAFF_SCHEDULE_OFF" })
        {
            Assert.Equal(1, await CountAsync("SELECT COUNT(*) FROM dbo.eventos_auditoria WHERE centro_id = @c AND accion_codigo = @action AND cuenta_id = @a",
                new { c = admin.CenterId.Value, action, a = admin.AccountId.Value }));
        }
    }

    [Fact]
    public async Task BaseDeDatos_ElInterruptorSoloSeAnade_CadaFilaCambiaElValor_YEncenderExigeLaConfirmacion()
    {
        var admin = await SeedFixture.CreateProfileAsync(SystemProfile.Administracion);
        async Task<string> TryAsync(string sql, object parameters)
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

        Task<string> Row(int number, bool on, bool informed = true, string profile = "ADMINISTRACION") => TryAsync("""
            INSERT INTO dbo.turnos_personal_centro (id, centro_id, numero, activa, confirma_informado, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (NEWID(), @c, @number, @on, @informed, @a, @profile, SYSUTCDATETIME())
            """, new { c = admin.CenterId.Value, a = admin.AccountId.Value, number, on, informed, profile });

        Assert.Contains("STAFF_SCHEDULE_SEQUENCE_INVALID", await Row(1, on: false));
        Assert.Contains("CK_tpc_confirmacion", await Row(1, on: true, informed: false));
        Assert.Contains("CK_tpc_perfil", await Row(1, on: true, profile: "ENFERMERIA"));
        Assert.Equal("", await Row(1, on: true));
        Assert.Contains("STAFF_SCHEDULE_SEQUENCE_INVALID", await Row(2, on: true));
        Assert.Contains("STAFF_SCHEDULE_SEQUENCE_INVALID", await Row(3, on: false));
        Assert.Contains("STAFF_SCHEDULE_IMMUTABLE", await TryAsync("UPDATE dbo.turnos_personal_centro SET activa = 0 WHERE centro_id = @c", new { c = admin.CenterId.Value }));
        Assert.Contains("STAFF_SCHEDULE_IMMUTABLE", await TryAsync("DELETE FROM dbo.turnos_personal_centro WHERE centro_id = @c", new { c = admin.CenterId.Value }));
    }
}
