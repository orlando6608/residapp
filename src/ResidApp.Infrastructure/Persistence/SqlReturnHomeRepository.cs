using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Regreso a casa del Centro de Día (script 0130, ADR 0021). El alcance es el de la asistencia (<see cref="SqlAttendanceRepository"/>): quien actúa ve a las personas que están ahora en una unidad de
/// Centro de Día de su ámbito, y «cómo vuelve» solo vale si se guardó en la etapa de día actual. Cada escritura bloquea antes la fila del residente y vuelve a comprobar el interruptor en la base. La
/// auditoría lleva solo identificadores: nunca el nombre, el medio ni el número de entradas.
/// </summary>
public sealed class SqlReturnHomeRepository(SqlConnectionFactory connections) : IReturnHomeStore
{
    private const string ModeResource = "RETURN_HOME";

    private const string RestrictionResource = "DELIVERY_RESTRICTION";

    /// <summary>El residente está activo, no suspendido, ahora en una unidad de Centro de Día y en el alcance de quien actúa. Sirve sobre <c>dbo.residentes resident</c>.</summary>
    private static readonly string ResidentInScopeSql = $"""
        resident.centro_id = @CenterId AND resident.estado = 'ACTIVE'
        AND {SqlAttendanceRepository.NotSuspendedSql.Replace("{R}", "resident.id")}
        AND EXISTS ({SqlAttendanceRepository.DayUnitsNowSql.Replace("{R}", "resident.id")})
        AND {SqlAttendanceRepository.Scope(SqlAttendanceRepository.DayUnitsNowSql, "resident.id")}
        """;

    /// <summary>La restricción {A} no está retirada.</summary>
    private const string NotRemovedSql = "NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega removed WHERE removed.restriccion_id = {A}.id AND removed.tipo_codigo = N'BAJA')";

    // ---- Los interruptores ----

    public async Task<ReturnHomeCenterState> ReadCenterAsync(ReturnHomeActor actor, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        return await CenterStateAsync(connection, null, actor, ct);
    }

    public async Task<int> SetFunctionAsync(
        ReturnHomeActor actor, ReturnHomeFunction function, int expectedNumber, bool enable, ReturnHomeConfirmations confirmations, CancellationToken ct = default)
    {
        if (!ReturnHomeRules.CanRemove(actor.Profile))
        {
            throw new AccessDeniedException();
        }

        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await RequireScopeAsync(connection, transaction, actor, ct);
        var latest = await LatestSwitchAsync(connection, transaction, actor, function, "WITH (UPDLOCK, HOLDLOCK)", ct);
        if ((latest?.Number ?? 0) != expectedNumber || (latest?.Active ?? false) == enable)
        {
            throw new DomainValidationException(ReturnHomeRules.ConflictCode);
        }

        if (enable && !await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.unidades WHERE centro_id = @CenterId AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA') THEN 1 ELSE 0 END
                """, Params(actor), transaction, cancellationToken: ct)))
        {
            throw new DomainValidationException(ReturnHomeRules.NeedsDayUnitCode);
        }

        // Las dos últimas confirmaciones son solo de la restricción de entrega; apagar no pide ninguna.
        var restriction = enable && function == ReturnHomeFunction.RestriccionEntrega;
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await InsertAsync(connection, transaction, """
            INSERT INTO dbo.regreso_funcion_centro
                (id, centro_id, funcion_codigo, numero, activa, confirma_informada, confirma_eipd, confirma_autoridad, confirma_personal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (@Id, @CenterId, @Function, @Number, @Enable, @Informed, @Impact, @Authority, @Staff, @AccountId, @Profile, @Now);
            """, Params(actor, new
        {
            Id = id, Function = function.ToCode(), Number = expectedNumber + 1, Enable = enable, Informed = enable && confirmations.Informed, Impact = enable && confirmations.ImpactAssessment,
            Authority = restriction && confirmations.Authority, Staff = restriction && confirmations.Staff, Now = now.UtcDateTime,
        }), ct);
        var action = (function == ReturnHomeFunction.ComoVuelve ? "RETURN_MODE" : "DELIVERY_RESTRICTION") + (enable ? "_ON" : "_OFF");
        await AuditAsync(connection, transaction, actor, null, null, function == ReturnHomeFunction.ComoVuelve ? ModeResource : RestrictionResource, id, action, now, ct);
        transaction.Commit();
        return expectedNumber + 1;
    }

    // ---- Leer ----

    public async Task<ReturnHomeDay> ListDayAsync(ReturnHomeActor actor, CancellationToken ct = default)
    {
        RequireReader(actor);
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        var state = await CenterStateAsync(connection, null, actor, ct);
        var showsHow = state.DayCenter && state.HowReturns.EverOn;
        var showsRestriction = state.DayCenter && state.Restriction.EverOn && ReturnHomeRules.CanSeeRestriction(actor.Profile, state.Restriction.Active);
        if (!showsHow && !showsRestriction)
        {
            return new ReturnHomeDay(false, false, []);
        }

        var rows = await connection.QueryAsync<DayRow>(new CommandDefinition($"""
            SELECT resident.id AS ResidentId,
                   CASE WHEN @ShowsHow = 1 THEN mode.medio_codigo END AS ModeCode,
                   CAST(CASE WHEN @ShowsRestriction = 1 AND EXISTS (
                            SELECT 1 FROM dbo.restriccion_entrega entry
                             WHERE entry.centro_id = @CenterId AND entry.residente_id = resident.id AND entry.tipo_codigo = N'ALTA'
                               AND {NotRemovedSql.Replace("{A}", "entry")}) THEN 1 ELSE 0 END AS BIT) AS HasRestriction
              FROM dbo.residentes resident
              {SqlAttendanceRepository.ZoneJoinSql}
              CROSS APPLY ({SqlAttendanceRepository.StageStartSql.Replace("{R}", "resident.id")}) stage
              OUTER APPLY (SELECT TOP (1) saved.medio_codigo FROM dbo.regreso_como_vuelve saved
                            WHERE saved.centro_id = @CenterId AND saved.residente_id = resident.id
                              AND {SqlAttendanceRepository.LocalDateSql.Replace("{T}", "saved.cambiado_en")} >= stage.inicio
                            ORDER BY saved.numero DESC) mode
             WHERE {ResidentInScopeSql}
            """, Params(actor, new { ShowsHow = showsHow, ShowsRestriction = showsRestriction }), cancellationToken: ct));
        return new ReturnHomeDay(showsHow, showsRestriction,
            rows.Select(row => new ReturnHomeDayEntry(ResidentId.From(row.ResidentId), Mode(row.ModeCode), row.HasRestriction)).ToList());
    }

    public async Task<ReturnHomePerson> OpenPersonAsync(ReturnHomeActor actor, ResidentId residentId, CancellationToken ct = default)
    {
        RequireReader(actor);
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        var state = await CenterStateAsync(connection, null, actor, ct);
        var showsHow = state.HowReturns.EverOn;
        var showsRestriction = state.Restriction.EverOn && ReturnHomeRules.CanSeeRestriction(actor.Profile, state.Restriction.Active);
        if (!state.DayCenter || (!showsHow && !showsRestriction))
        {
            throw new DomainValidationException(ReturnHomeRules.DisabledCode);
        }

        var resident = await connection.QuerySingleOrDefaultAsync<PersonRow?>(new CommandDefinition($"""
            SELECT resident.nombre_visible AS Name, unit.nombre_visible AS UnitName, location.unidad_id AS UnitId
              FROM dbo.residentes resident
              CROSS APPLY ({SqlAttendanceRepository.DayUnitsNowSql.Replace("{R}", "resident.id")}) location
              JOIN dbo.unidades unit ON unit.id = location.unidad_id AND unit.centro_id = resident.centro_id
             WHERE resident.id = @ResidentId AND {ResidentInScopeSql}
            """, Params(actor, new { ResidentId = residentId.Value }), cancellationToken: ct)) ?? throw new AccessDeniedException();

        var modes = showsHow ? await ModeVersionsAsync(connection, null, actor, residentId, ct) : [];
        var current = modes.Where(row => row.InStage).MaxBy(row => row.Number);

        var restrictions = showsRestriction
            ? (await connection.QueryAsync<RestrictionRow>(new CommandDefinition($"""
                SELECT entry.id AS Id, third.nombre AS Name, entry.registrado_en AS RegisteredAt, entry.registrado_por_perfil AS Profile
                  FROM dbo.restriccion_entrega entry
                  LEFT JOIN dbo.restriccion_entrega_nombre third ON third.restriccion_id = entry.id AND third.centro_id = entry.centro_id
                 WHERE entry.centro_id = @CenterId AND entry.residente_id = @ResidentId AND entry.tipo_codigo = N'ALTA'
                   AND {NotRemovedSql.Replace("{A}", "entry")}
                 ORDER BY entry.registrado_en, entry.id
                """, Params(actor, new { ResidentId = residentId.Value }), cancellationToken: ct)))
                .Select(row => new ReturnHomeRestriction(
                    row.Id, row.Name, DateOnly.FromDateTime(CenterTime.Local(row.RegisteredAt)), EnumCode.ParseCode<SystemProfile>(row.Profile)))
                .ToList()
            : [];

        // Abrir los nombres queda registrado antes de devolverlos: si no se puede registrar, no se enseñan. Solo identificadores, ni siquiera cuántos hay.
        if (showsRestriction)
        {
            await AuditAsync(connection, null, actor, residentId.Value, resident.UnitId, RestrictionResource, residentId.Value, "DELIVERY_RESTRICTION_OPEN", DateTimeOffset.UtcNow, ct);
        }

        return new ReturnHomePerson(
            residentId, resident.Name, resident.UnitName,
            showsHow, state.HowReturns.Active, Mode(current?.Code), current is null ? null : DateOnly.FromDateTime(CenterTime.Local(current.ChangedAt)),
            modes.Count == 0 ? 0 : modes.Max(row => row.Number),
            showsRestriction, state.Restriction.Active, restrictions);
    }

    public async Task<bool> HasRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, CancellationToken ct = default)
    {
        RequireReader(actor);
        using var connection = await connections.OpenAsync(ct);
        await RequireScopeAsync(connection, null, actor, ct);
        var state = await CenterStateAsync(connection, null, actor, ct);
        // Con la función apagada también lo dice a quien traslada: solo el hecho, sin nombres (ADR 0021, punto 7).
        if (!state.Restriction.EverOn)
        {
            return false;
        }

        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            SELECT CASE WHEN EXISTS (
                SELECT 1 FROM dbo.residentes resident
                  JOIN dbo.restriccion_entrega entry ON entry.centro_id = resident.centro_id AND entry.residente_id = resident.id AND entry.tipo_codigo = N'ALTA'
                 WHERE resident.id = @ResidentId AND {ResidentInScopeSql} AND {NotRemovedSql.Replace("{A}", "entry")}) THEN 1 ELSE 0 END
            """, Params(actor, new { ResidentId = residentId.Value }), cancellationToken: ct));
    }

    // ---- Escribir ----

    public async Task<int> SetModeAsync(ReturnHomeActor actor, ResidentId residentId, int expectedNumber, ReturnMode mode, CancellationToken ct = default)
    {
        RequireWriter(actor);
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await RequireFeatureAsync(connection, transaction, actor, ReturnHomeFunction.ComoVuelve, ct);
        var unitId = await LockResidentAsync(connection, transaction, actor, residentId, ct);
        var all = await ModeVersionsAsync(connection, transaction, actor, residentId, ct);
        if ((all.Count == 0 ? 0 : all.Max(row => row.Number)) != expectedNumber)
        {
            throw new DomainValidationException(ReturnHomeRules.ConflictCode);
        }

        if (all.Where(row => row.InStage).MaxBy(row => row.Number)?.Code == mode.ToCode())
        {
            return expectedNumber;
        }

        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await InsertAsync(connection, transaction, """
            INSERT INTO dbo.regreso_como_vuelve (id, centro_id, residente_id, numero, medio_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            VALUES (@Id, @CenterId, @ResidentId, @Number, @Mode, @AccountId, @Profile, @Now);
            """, Params(actor, new { Id = id, ResidentId = residentId.Value, Number = expectedNumber + 1, Mode = mode.ToCode(), Now = now.UtcDateTime }), ct);
        await AuditAsync(connection, transaction, actor, residentId.Value, unitId, ModeResource, id, "RETURN_MODE_SET", now, ct);
        transaction.Commit();
        return expectedNumber + 1;
    }

    public async Task<Guid> AddRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, string name, CancellationToken ct = default)
    {
        RequireWriter(actor);
        var checkedName = ReturnHomeRules.ValidateName(name);
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await RequireFeatureAsync(connection, transaction, actor, ReturnHomeFunction.RestriccionEntrega, ct);
        var unitId = await LockResidentAsync(connection, transaction, actor, residentId, ct);
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await InsertAsync(connection, transaction, """
            INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@Id, @CenterId, @ResidentId, N'ALTA', @Id, @AccountId, @Profile, @Now);
            INSERT INTO dbo.restriccion_entrega_nombre (restriccion_id, centro_id, residente_id, nombre) VALUES (@Id, @CenterId, @ResidentId, @Name);
            """, Params(actor, new { Id = id, ResidentId = residentId.Value, Name = checkedName, Now = now.UtcDateTime }), ct);
        await AuditAsync(connection, transaction, actor, residentId.Value, unitId, RestrictionResource, id, "DELIVERY_RESTRICTION_ADD", now, ct);
        transaction.Commit();
        return id;
    }

    public async Task RemoveRestrictionAsync(ReturnHomeActor actor, ResidentId residentId, Guid restrictionId, bool eraseName, CancellationToken ct = default)
    {
        if (!ReturnHomeRules.CanRemove(actor.Profile))
        {
            throw new AccessDeniedException();
        }

        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        // Sin mirar el interruptor: retirar es reducir datos y sigue siendo posible con la función apagada.
        await RequireScopeAsync(connection, transaction, actor, ct);
        var unitId = await LockResidentAsync(connection, transaction, actor, residentId, ct);
        var hasName = await RequireActiveRestrictionAsync(connection, transaction, actor, residentId, restrictionId, ct);
        var id = Guid.NewGuid();
        var now = DateTimeOffset.UtcNow;
        await InsertAsync(connection, transaction, """
            INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@Id, @CenterId, @ResidentId, N'BAJA', @RestrictionId, @AccountId, @Profile, @Now);
            """, Params(actor, new { Id = id, ResidentId = residentId.Value, RestrictionId = restrictionId, Now = now.UtcDateTime }), ct);
        await AuditAsync(connection, transaction, actor, residentId.Value, unitId, RestrictionResource, id, "DELIVERY_RESTRICTION_REMOVE", now, ct);
        if (eraseName && hasName)
        {
            await EraseAsync(connection, transaction, actor, restrictionId, ct);
        }

        transaction.Commit();
    }

    public async Task EraseNameAsync(ReturnHomeActor actor, ResidentId residentId, Guid restrictionId, CancellationToken ct = default)
    {
        if (!ReturnHomeRules.CanRemove(actor.Profile))
        {
            throw new AccessDeniedException();
        }

        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await RequireScopeAsync(connection, transaction, actor, ct);
        await LockResidentAsync(connection, transaction, actor, residentId, ct);
        if (!await RequireActiveRestrictionAsync(connection, transaction, actor, residentId, restrictionId, ct))
        {
            throw new DomainValidationException(ReturnHomeRules.RestrictionGoneCode);
        }

        await EraseAsync(connection, transaction, actor, restrictionId, ct);
        transaction.Commit();
    }

    // ---- Comprobaciones y ayudantes ----

    /// <summary>La restricción es de esa persona y sigue vigente. Devuelve si todavía tiene nombre.</summary>
    private static async Task<bool> RequireActiveRestrictionAsync(
        SqlConnection connection, SqlTransaction transaction, ReturnHomeActor actor, ResidentId residentId, Guid restrictionId, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<bool?>(new CommandDefinition($"""
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.restriccion_entrega_nombre third WHERE third.restriccion_id = entry.id) THEN 1 ELSE 0 END AS BIT)
              FROM dbo.restriccion_entrega entry
             WHERE entry.id = @RestrictionId AND entry.centro_id = @CenterId AND entry.residente_id = @ResidentId AND entry.tipo_codigo = N'ALTA'
               AND {NotRemovedSql.Replace("{A}", "entry")}
            """, Params(actor, new { RestrictionId = restrictionId, ResidentId = residentId.Value }), transaction, cancellationToken: ct))
        ?? throw new DomainValidationException(ReturnHomeRules.RestrictionGoneCode);

    /// <summary>El procedimiento del script 0130: lo único que puede borrar un nombre; comprueba él quién llama y escribe su auditoría.</summary>
    private static Task EraseAsync(SqlConnection connection, SqlTransaction transaction, ReturnHomeActor actor, Guid restrictionId, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(
            "EXEC dbo.suprimir_nombre_restriccion @CenterId, @RestrictionId, @AccountId;", Params(actor, new { RestrictionId = restrictionId }), transaction, cancellationToken: ct));

    private static void RequireReader(ReturnHomeActor actor)
    {
        if (!ReturnHomeRules.CanRead(actor.Profile))
        {
            throw new AccessDeniedException();
        }
    }

    private static void RequireWriter(ReturnHomeActor actor)
    {
        if (!ReturnHomeRules.CanWrite(actor.Profile))
        {
            throw new AccessDeniedException();
        }
    }

    private static DynamicParameters Params(ReturnHomeActor actor, object? extra = null)
    {
        var parameters = new DynamicParameters(extra ?? new { });
        parameters.Add("AccountId", actor.AccountId.Value);
        parameters.Add("ProfileScopeId", actor.ProfileScopeId);
        parameters.Add("CenterId", actor.CenterId.Value);
        parameters.Add("Profile", actor.Profile.ToCode());
        return parameters;
    }

    private static async Task RequireScopeAsync(SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, CancellationToken ct)
    {
        if (await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition(SqlAttendanceRepository.ActorScopeSql, Params(actor), transaction, cancellationToken: ct)) is null)
        {
            throw new AccessDeniedException();
        }
    }

    /// <summary>El ámbito vigente, el servicio de Centro de Día y la función encendida, leídos de la base. El interruptor queda bloqueado hasta guardar: quien lo apaga a la vez espera, y así no se
    /// guarda nada con la función ya apagada (la base no lo comprueba).</summary>
    private static async Task RequireFeatureAsync(SqlConnection connection, SqlTransaction transaction, ReturnHomeActor actor, ReturnHomeFunction function, CancellationToken ct)
    {
        await RequireScopeAsync(connection, transaction, actor, ct);
        if (!await OffersDayCenterAsync(connection, transaction, actor, ct)
            || await LatestSwitchAsync(connection, transaction, actor, function, "WITH (HOLDLOCK)", ct) is not { Active: true })
        {
            throw new DomainValidationException(ReturnHomeRules.DisabledCode);
        }
    }

    private static Task<bool> OffersDayCenterAsync(SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, CancellationToken ct) =>
        connection.ExecuteScalarAsync<bool>(new CommandDefinition(SqlAttendanceRepository.OffersDayCenterSql, Params(actor), transaction, cancellationToken: ct));

    private static async Task<ReturnHomeCenterState> CenterStateAsync(SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, CancellationToken ct)
    {
        var dayCenter = await OffersDayCenterAsync(connection, transaction, actor, ct);
        var how = await LatestSwitchAsync(connection, transaction, actor, ReturnHomeFunction.ComoVuelve, "", ct);
        var restriction = await LatestSwitchAsync(connection, transaction, actor, ReturnHomeFunction.RestriccionEntrega, "", ct);
        var dayUnits = await connection.QueryAsync<Guid>(new CommandDefinition(
            "SELECT id FROM dbo.unidades WHERE centro_id = @CenterId AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA'", Params(actor), transaction, cancellationToken: ct));
        return new ReturnHomeCenterState(
            dayCenter, new ReturnHomeSwitch(how?.Active ?? false, how?.Number ?? 0), new ReturnHomeSwitch(restriction?.Active ?? false, restriction?.Number ?? 0),
            [.. dayUnits.Select(UnitId.From)]);
    }

    private static Task<SwitchRow?> LatestSwitchAsync(
        SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, ReturnHomeFunction function, string lockHint, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<SwitchRow?>(new CommandDefinition($"""
            SELECT TOP (1) numero AS Number, activa AS Active FROM dbo.regreso_funcion_centro {lockHint}
             WHERE centro_id = @CenterId AND funcion_codigo = @Function ORDER BY numero DESC
            """, Params(actor, new { Function = function.ToCode() }), transaction, cancellationToken: ct));

    /// <summary>Bloquea la fila del residente: dos cambios sobre la misma persona (o uno a la vez que su traslado) van uno detrás de otro. Si no está en el alcance, el mismo «acceso denegado» que una
    /// persona que no existe. Devuelve su unidad de día (para la auditoría).</summary>
    private static async Task<Guid> LockResidentAsync(SqlConnection connection, SqlTransaction transaction, ReturnHomeActor actor, ResidentId residentId, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition($"""
            SELECT (SELECT TOP (1) resident_unit.unidad_id FROM ({SqlAttendanceRepository.DayUnitsNowSql.Replace("{R}", "resident.id")}) resident_unit)
              FROM dbo.residentes resident WITH (UPDLOCK, ROWLOCK)
             WHERE resident.id = @ResidentId AND {ResidentInScopeSql}
            """, Params(actor, new { ResidentId = residentId.Value }), transaction, cancellationToken: ct)) ?? throw new AccessDeniedException();

    /// <summary>Las versiones de «cómo vuelve» de una persona, marcando las de su etapa de día actual.</summary>
    private static async Task<List<ModeRow>> ModeVersionsAsync(
        SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, ResidentId residentId, CancellationToken ct) =>
        (await connection.QueryAsync<ModeRow>(new CommandDefinition($"""
            SELECT saved.numero AS Number, saved.medio_codigo AS Code, saved.cambiado_en AS ChangedAt,
                   CAST(CASE WHEN {SqlAttendanceRepository.LocalDateSql.Replace("{T}", "saved.cambiado_en")} >= (SELECT stage.inicio FROM dbo.fn_etapas_dia(@CenterId, @ResidentId) stage WHERE stage.fin IS NULL)
                             THEN 1 ELSE 0 END AS BIT) AS InStage
              FROM dbo.regreso_como_vuelve saved
              {SqlAttendanceRepository.ZoneJoinSql}
             WHERE saved.centro_id = @CenterId AND saved.residente_id = @ResidentId
            """, Params(actor, new { ResidentId = residentId.Value }), transaction, cancellationToken: ct))).ToList();

    private static ReturnMode? Mode(string? code) => code is null ? null : EnumCode.ParseCode<ReturnMode>(code);

    /// <summary>Inserta. Las reglas de la base que solo pueden saltar si algo cambió entre la comprobación y el guardado se traducen a su código de aplicación.</summary>
    private static async Task InsertAsync(SqlConnection connection, SqlTransaction transaction, string sql, DynamicParameters parameters, CancellationToken ct)
    {
        try
        {
            await connection.ExecuteAsync(new CommandDefinition(sql, parameters, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627 or (>= 51217 and <= 51223))
        {
            throw new DomainValidationException(error.Number switch
            {
                51217 => ReturnHomeRules.DisabledCode,
                51219 => ReturnHomeRules.NotInDayUnitCode,
                51221 => ReturnHomeRules.RestrictionGoneCode,
                51222 => ReturnHomeRules.LimitCode,
                51223 => ReturnHomeRules.DuplicateNameCode,
                _ => ReturnHomeRules.ConflictCode,
            });
        }
    }

    private static Task AuditAsync(
        SqlConnection connection, SqlTransaction? transaction, ReturnHomeActor actor, Guid? residentId, Guid? unitId, string resource, Guid rowId, string action, DateTimeOffset now, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
            VALUES (NEWID(), @AccountId, @Profile, @CenterId, @UnitId, @ResidentId, @ResourceType, @RowId, @Action, @Now);
            """, new
        {
            AccountId = actor.AccountId.Value, Profile = actor.Profile.ToCode(), CenterId = actor.CenterId.Value, UnitId = unitId, ResidentId = residentId,
            ResourceType = resource, RowId = rowId, Action = action, Now = now.UtcDateTime,
        }, transaction, cancellationToken: ct));

    private sealed record SwitchRow(int Number, bool Active);

    private sealed record DayRow(Guid ResidentId, string? ModeCode, bool HasRestriction);

    private sealed record PersonRow(string Name, string? UnitName, Guid UnitId);

    private sealed record ModeRow(int Number, string Code, DateTime ChangedAt, bool InStage);

    private sealed record RestrictionRow(Guid Id, string? Name, DateTime RegisteredAt, string Profile);
}
