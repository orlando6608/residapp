using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Los turnos del día de un centro (script 0148): una fila por cambio, y los turnos del catálogo marcados en cada uno. El cambio vigente es el de mayor número.</summary>
public sealed class SqlDayShiftRepository(SqlConnectionFactory connections) : IDayShiftStore
{
    public async Task<DayShiftsState> ReadAsync(CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await ReadAsync(connection, null, centerId.Value, lockRow: false, ct);
    }

    /// <summary>Para quien ya tiene una transacción abierta (guardar un cierre): los turnos del día tal como están en ese momento.</summary>
    internal static async Task<DayShiftsState> ReadAsync(SqlConnection connection, SqlTransaction? transaction, Guid centerId, bool lockRow, CancellationToken ct)
    {
        var rows = (await connection.QueryAsync<Row>(new CommandDefinition($"""
            SELECT latest.numero AS Number, sh.id AS ShiftId, sh.nombre_visible AS Name, sh.hora_inicio AS Start, sh.hora_fin AS [End]
              FROM (SELECT TOP (1) id, numero FROM dbo.turnos_del_dia_centro {(lockRow ? "WITH (UPDLOCK)" : "")} WHERE centro_id = @CenterId ORDER BY numero DESC) latest
              LEFT JOIN dbo.turnos_del_dia_centro_turnos marked ON marked.version_id = latest.id AND marked.centro_id = @CenterId
              LEFT JOIN dbo.turnos_catalogo sh ON sh.id = marked.turno_id AND sh.centro_id = marked.centro_id
             ORDER BY sh.hora_inicio
            """, new { CenterId = centerId }, transaction, cancellationToken: ct))).ToList();
        return rows.Count == 0
            ? new DayShiftsState(0, [])
            : new DayShiftsState(rows[0].Number, rows.Where(r => r.ShiftId is not null)
                .Select(r => new DayShift(r.ShiftId!.Value, r.Name!, TimeOnly.FromTimeSpan(r.Start!.Value), TimeOnly.FromTimeSpan(r.End!.Value))).ToList());
    }

    public async Task SetAsync(StaffScheduleActor actor, int expectedNumber, IReadOnlyCollection<Guid> shiftIds, CancellationToken ct = default)
    {
        if (actor.Profile != SystemProfile.Administracion)
        {
            throw new AccessDeniedException();
        }

        var ids = shiftIds.Distinct().ToList();
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        if (await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(SqlAttendanceRepository.ActorScopeSql, new
            {
                ProfileScopeId = actor.ProfileScopeId, CenterId = actor.CenterId.Value, AccountId = actor.AccountId.Value, Profile = actor.Profile.ToCode(),
            }, transaction, cancellationToken: ct)) is null)
        {
            throw new AccessDeniedException();
        }

        var latest = await ReadAsync(connection, transaction, actor.CenterId.Value, lockRow: true, ct);
        if (latest.Number != expectedNumber || latest.Shifts.Select(s => s.ShiftId).ToHashSet().SetEquals(ids))
        {
            throw new DomainValidationException(DayShifts.ConflictCode);
        }

        // Solo turnos activos de este centro; la base de datos repite la comprobación de que cubren el día.
        var chosen = ids.Count == 0 ? [] : (await connection.QueryAsync<Hours>(new CommandDefinition(
            "SELECT hora_inicio AS Start, hora_fin AS [End] FROM dbo.turnos_catalogo WHERE centro_id = @CenterId AND estado = 'ACTIVE' AND id IN @ids",
            new { CenterId = actor.CenterId.Value, ids }, transaction, cancellationToken: ct))).ToList();
        if (chosen.Count != ids.Count
            || (ids.Count > 0 && !DayShifts.Covers(chosen.Select(c => (TimeOnly.FromTimeSpan(c.Start), TimeOnly.FromTimeSpan(c.End))).ToList())))
        {
            throw new DomainValidationException(DayShifts.InvalidCode);
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.turnos_del_dia_centro (id, centro_id, numero, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                VALUES (@Id, @CenterId, @Number, @AccountId, @Profile, @Now);

                INSERT INTO dbo.turnos_del_dia_centro_turnos (version_id, centro_id, turno_id)
                SELECT @Id, sh.centro_id, sh.id FROM dbo.turnos_catalogo sh WHERE sh.centro_id = @CenterId AND sh.id IN @ids;

                INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                VALUES (NEWID(), @AccountId, @Profile, @CenterId, 'DAY_SHIFTS', @Id, 'DAY_SHIFTS_SET', @Now);
                """, new
            {
                Id = Guid.NewGuid(), CenterId = actor.CenterId.Value, Number = expectedNumber + 1, AccountId = actor.AccountId.Value,
                Profile = actor.Profile.ToCode(), Now = DateTimeOffset.UtcNow.UtcDateTime, ids = ids.Count == 0 ? [Guid.Empty] : ids,
            }, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627 or 51280)
        {
            // Dos personas a la vez: la segunda repite el número (índice único) o rompe la secuencia.
            throw new DomainValidationException(DayShifts.ConflictCode);
        }
        catch (SqlException error) when (error.Number == 51283)
        {
            // Entre la lectura y el guardado alguien inactivó uno de los turnos.
            throw new DomainValidationException(DayShifts.InvalidCode);
        }

        transaction.Commit();
    }

    private sealed record Row(int Number, Guid? ShiftId, string? Name, TimeSpan? Start, TimeSpan? End);

    private sealed record Hours(TimeSpan Start, TimeSpan End);
}
