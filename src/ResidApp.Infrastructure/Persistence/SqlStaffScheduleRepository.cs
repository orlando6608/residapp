using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>«Mis turnos» (script 0146): el interruptor del centro y los turnos de los equipos de quien consulta. Cada operación repite que su ámbito está vigente. La consulta del personal no lee la
/// justificación de los solapamientos, lo retirado ni el identificador de acceso de nadie.</summary>
public sealed class SqlStaffScheduleRepository(SqlConnectionFactory connections) : IStaffScheduleStore
{
    /// <summary>La cuenta de «mine» trabaja ahora en la unidad del equipo «my_team»: perfil vigente y unidad activa y concedida. Se exige a quien consulta y a cada compañero que sale, porque quitar el perfil o
    /// la unidad a alguien no lo da de baja de sus equipos y seguiría saliendo su nombre (dpo-residapp, 2026-12-30).</summary>
    private const string UnitProfileSql = """
        SELECT 1 FROM dbo.ambitos_perfil profile
          JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id AND unit_scope.centro_id = profile.centro_id
               AND unit_scope.unidad_id = my_team.unidad_id AND unit_scope.revocado_en IS NULL
          JOIN dbo.unidades team_unit ON team_unit.id = my_team.unidad_id AND team_unit.centro_id = my_team.centro_id AND team_unit.estado = 'ACTIVE'
         WHERE profile.cuenta_id = mine.cuenta_id AND profile.centro_id = mine.centro_id AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
           AND profile.perfil_codigo IN ('AUXILIAR', 'ENFERMERIA', 'MEDICINA')
        """;

    /// <summary>Los equipos de los que la cuenta es miembro ahora, en una unidad que todavía tiene concedida con alguno de sus perfiles de equipo.</summary>
    private const string MyTeamsSql = $"""
        SELECT mine.equipo_id
          FROM dbo.equipos_miembros mine
          JOIN dbo.equipos my_team ON my_team.id = mine.equipo_id AND my_team.centro_id = mine.centro_id
         WHERE mine.cuenta_id = @AccountId AND mine.centro_id = @CenterId AND mine.revocado_en IS NULL
           AND EXISTS ({UnitProfileSql})
        """;

    public async Task<StaffScheduleState> ReadStateAsync(StaffScheduleActor actor, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        return await LatestAsync(connection, null, actor, lockRow: false, ct);
    }

    public async Task SetStateAsync(StaffScheduleActor actor, int expectedNumber, bool enable, bool informed, CancellationToken ct = default)
    {
        if (actor.Profile != SystemProfile.Administracion)
        {
            throw new AccessDeniedException();
        }

        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await RequireScopeAsync(connection, transaction, actor, ct);
        var latest = await LatestAsync(connection, transaction, actor, lockRow: true, ct);
        if (latest.Number != expectedNumber || latest.Active == enable)
        {
            throw new DomainValidationException(StaffSchedule.ConflictCode);
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.turnos_personal_centro (id, centro_id, numero, activa, confirma_informado, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (@Id, @CenterId, @Number, @Enable, @Informed, @AccountId, @Profile, @Now);

                INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                VALUES (NEWID(), @AccountId, @Profile, @CenterId, 'STAFF_SCHEDULE', @Id, @Action, @Now);
                """, new
            {
                Id = Guid.NewGuid(), CenterId = actor.CenterId.Value, Number = expectedNumber + 1, Enable = enable, Informed = enable && informed,
                AccountId = actor.AccountId.Value, Profile = actor.Profile.ToCode(), Now = DateTimeOffset.UtcNow.UtcDateTime,
                Action = enable ? "STAFF_SCHEDULE_ON" : "STAFF_SCHEDULE_OFF",
            }, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627 or 51260)
        {
            // Dos personas a la vez: la segunda repite el número (índice único) o rompe la secuencia.
            throw new DomainValidationException(StaffSchedule.ConflictCode);
        }

        transaction.Commit();
    }

    public async Task<StaffShifts> ListMineAsync(StaffScheduleActor actor, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        if (!(await LatestAsync(connection, null, actor, lockRow: false, ct)).Active)
        {
            throw new DomainValidationException(StaffSchedule.DisabledCode);
        }

        var teams = (await connection.QueryAsync<Guid>(new CommandDefinition(MyTeamsSql, new { CenterId = actor.CenterId.Value, AccountId = actor.AccountId.Value }, cancellationToken: ct))).ToList();
        if (teams.Count == 0)
        {
            return new StaffShifts(false, []);
        }

        var rows = (await connection.QueryAsync<Row>(new CommandDefinition("""
            SELECT sch.equipo_id AS TeamId, sch.fecha AS Date, sh.nombre_visible AS ShiftName, sh.hora_inicio AS Start, sh.hora_fin AS [End],
                   unit.nombre_visible AS UnitName, team.nombre_visible AS TeamName
              FROM dbo.planificacion_turnos sch
              JOIN dbo.equipos team ON team.id = sch.equipo_id
              JOIN dbo.unidades unit ON unit.centro_id = sch.centro_id AND unit.id = sch.unidad_id
              JOIN dbo.turnos_catalogo sh ON sh.id = sch.turno_id
             WHERE sch.centro_id = @CenterId AND sch.retirado_en IS NULL AND sch.fecha >= @From AND sch.fecha <= @To AND sch.equipo_id IN @teams
             ORDER BY sch.fecha, sh.hora_inicio, team.nombre_visible
            """, new { CenterId = actor.CenterId.Value, teams, From = from.ToDateTime(TimeOnly.MinValue), To = to.ToDateTime(TimeOnly.MinValue) }, cancellationToken: ct))).ToList();
        var members = (await connection.QueryAsync<MemberRow>(new CommandDefinition($"""
            SELECT mine.equipo_id AS TeamId, NULLIF(LTRIM(RTRIM(account.nombre_visible)), '') AS Name
              FROM dbo.equipos_miembros mine
              JOIN dbo.equipos my_team ON my_team.id = mine.equipo_id AND my_team.centro_id = mine.centro_id
              JOIN dbo.cuentas account ON account.id = mine.cuenta_id AND account.estado = 'ACTIVE'
             WHERE mine.centro_id = @CenterId AND mine.revocado_en IS NULL AND EXISTS ({UnitProfileSql}) AND mine.equipo_id IN @teams
             ORDER BY CASE WHEN account.nombre_visible IS NULL THEN 1 ELSE 0 END, account.nombre_visible
            """, new { CenterId = actor.CenterId.Value, teams }, cancellationToken: ct))).ToLookup(m => m.TeamId, m => m.Name);
        return new StaffShifts(true, rows.Select(r => new StaffShift(
            DateOnly.FromDateTime(r.Date), r.ShiftName, TimeOnly.FromTimeSpan(r.Start), TimeOnly.FromTimeSpan(r.End), r.UnitName, r.TeamName, members[r.TeamId].ToList())).ToList());
    }

    private static async Task RequireScopeAsync(SqlConnection connection, SqlTransaction? transaction, StaffScheduleActor actor, CancellationToken ct)
    {
        if (await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(SqlAttendanceRepository.ActorScopeSql, new
            {
                ProfileScopeId = actor.ProfileScopeId, CenterId = actor.CenterId.Value, AccountId = actor.AccountId.Value, Profile = actor.Profile.ToCode(),
            }, transaction, cancellationToken: ct)) is null)
        {
            throw new AccessDeniedException();
        }
    }

    private static async Task<StaffScheduleState> LatestAsync(SqlConnection connection, SqlTransaction? transaction, StaffScheduleActor actor, bool lockRow, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<StaffScheduleState>(new CommandDefinition($"""
            SELECT TOP (1) activa AS Active, numero AS Number FROM dbo.turnos_personal_centro {(lockRow ? "WITH (UPDLOCK)" : "")} WHERE centro_id = @CenterId ORDER BY numero DESC
            """, new { CenterId = actor.CenterId.Value }, transaction, cancellationToken: ct)) ?? new StaffScheduleState(false, 0);

    private sealed record MemberRow(Guid TeamId, string? Name);

    private sealed record Row(Guid TeamId, DateTime Date, string ShiftName, TimeSpan Start, TimeSpan End, string UnitName, string TeamName);
}
