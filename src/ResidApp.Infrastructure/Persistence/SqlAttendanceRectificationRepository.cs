using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Corregir lo ya anotado del Centro de Día donde ninguna otra pantalla puede (script 0141). Cada escritura va en una transacción que bloquea la fila de la persona (como la baja, la reactivación y la
/// suspensión: van una detrás de otra) y vuelve a leer su situación; la base lo comprueba otra vez. La auditoría lleva solo identificadores y por qué se corrige (<c>proposito_codigo</c>), nunca lo que
/// había ni lo que queda. La nota de una marca no se lee, ni si la hay.
/// </summary>
public sealed class SqlAttendanceRectificationRepository(SqlConnectionFactory connections) : IAttendanceRectificationStore
{
    private const string AttendanceResource = "ATTENDANCE";

    private const string RestrictionResource = "DELIVERY_RESTRICTION";

    /// <summary>Las unidades que tiene el ámbito de quien actúa (con esa persona, si el ámbito limita residentes). Más estricto que la asistencia de cada día, donde Administración ve todo el centro:
    /// son datos de quien ya no se atiende (lectura del DPO, condición 1).</summary>
    private const string ScopedUnitsSql = """
        SELECT scope_unit.unidad_id
          FROM dbo.ambitos_perfil scope_profile
          JOIN dbo.ambitos_perfil_unidad scope_unit ON scope_unit.ambito_perfil_id = scope_profile.id AND scope_unit.centro_id = scope_profile.centro_id AND scope_unit.revocado_en IS NULL
         WHERE scope_profile.id = @ProfileScopeId AND scope_profile.centro_id = @CenterId AND scope_profile.cuenta_id = @AccountId
           AND scope_profile.perfil_codigo = 'ADMINISTRACION' AND scope_profile.estado = 'ACTIVE' AND scope_profile.revocado_en IS NULL
           AND (EXISTS (
                    SELECT 1 FROM dbo.ambitos_perfil_residente scope_resident
                     WHERE scope_resident.ambito_perfil_id = scope_profile.id AND scope_resident.centro_id = scope_profile.centro_id
                       AND scope_resident.residente_id = resident.id AND scope_resident.revocado_en IS NULL)
                OR NOT EXISTS (
                    SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                     WHERE restriction.ambito_perfil_id = scope_profile.id AND restriction.centro_id = scope_profile.centro_id))
        """;

    /// <summary>La <c>absence</c> sigue en pie y se corrige aquí: la persona está en una situación especial (@Special) o se registró antes de su etapa de día actual (o ya no está en ninguna).
    /// Necesita <c>zone</c>.</summary>
    private static readonly string AbsenceHereSql = $"""
        absence.centro_id = @CenterId AND absence.residente_id = @ResidentId AND absence.tipo_codigo = N'REGISTRADA'
        AND NOT EXISTS (SELECT 1 FROM dbo.ausencias_programadas annulled WHERE annulled.ausencia_id = absence.id AND annulled.tipo_codigo = N'ANULADA')
        AND (@Special = 1 OR @StageStart IS NULL OR {SqlAttendanceRepository.LocalDateSql.Replace("{T}", "absence.registrado_en")} < CAST(@StageStart AS DATE))
        """;

    private const string ActiveRestrictionSql = """
        entry.centro_id = @CenterId AND entry.residente_id = @ResidentId AND entry.tipo_codigo = N'ALTA'
        AND NOT EXISTS (SELECT 1 FROM dbo.restriccion_entrega removed WHERE removed.restriccion_id = entry.id AND removed.tipo_codigo = N'BAJA')
        """;

    public async Task<bool> CenterHadDayUnitsAsync(AttendanceActor actor, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlAttendanceRepository.RequireScopeAsync(connection, null, actor, ct);
        return await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.unidades WHERE centro_id = @CenterId AND tipo_de_servicio = N'CENTRO_DE_DIA') THEN 1 ELSE 0 END",
            SqlAttendanceRepository.Params(actor), cancellationToken: ct));
    }

    public async Task<AttendanceRectification> OpenAsync(AttendanceActor actor, ResidentId residentId, DateOnly? month, bool withRestrictions, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var person = await PersonAsync(connection, null, actor, residentId, ct);
        // Abrir queda registrado antes de devolver nada: si no se puede registrar, no se enseña. Solo identificadores.
        await AuditAsync(connection, null, actor, person, AttendanceResource, person.ResidentId, "ATTENDANCE_RECTIFY_OPEN", null, ct);

        var parameters = Params(actor, person);
        List<DateOnly> months = [];
        List<RectifiableMark> marks = [];
        DateOnly? shown = null;
        if (person.Special)
        {
            months = (await connection.QueryAsync<DateTime>(new CommandDefinition("""
                SELECT DISTINCT DATEFROMPARTS(YEAR(fecha), MONTH(fecha), 1) AS mes FROM dbo.asistencia_dia
                 WHERE centro_id = @CenterId AND residente_id = @ResidentId ORDER BY mes DESC
                """, parameters, cancellationToken: ct))).Select(DateOnly.FromDateTime).ToList();
            shown = month is { } asked && months.Contains(asked) ? asked : months.Count == 0 ? null : months[0];
            if (shown is { } first)
            {
                marks = (await connection.QueryAsync<MarkRow>(new CommandDefinition("""
                    SELECT fecha AS Date, numero AS Number, estado_codigo AS State, causa_codigo AS Cause, anotado_en AS At, anotado_por_perfil AS Profile
                      FROM (SELECT fecha, numero, estado_codigo, causa_codigo, anotado_en, anotado_por_perfil, ROW_NUMBER() OVER (PARTITION BY fecha ORDER BY numero DESC) AS rank
                              FROM dbo.asistencia_dia WHERE centro_id = @CenterId AND residente_id = @ResidentId AND fecha >= @First AND fecha < DATEADD(MONTH, 1, @First)) latest
                     WHERE rank = 1 ORDER BY fecha
                    """, Params(actor, person, new { First = first.ToDateTime(TimeOnly.MinValue) }), cancellationToken: ct)))
                    .Select(row => new RectifiableMark(
                        DateOnly.FromDateTime(row.Date), row.Number, EnumCode.ParseCode<AttendanceState>(row.State),
                        row.Cause is null ? null : EnumCode.ParseCode<AttendanceCause>(row.Cause), Entry(row.At, row.Profile)))
                    .ToList();
            }
        }

        var absences = (await connection.QueryAsync<AbsenceRow>(new CommandDefinition($"""
            SELECT absence.id AS Id, absence.desde AS FromDate,
                   (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WHERE x.ausencia_id = absence.id AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA')) AS ToDate,
                   absence.registrado_en AS RegisteredAt, absence.registrado_por_perfil AS RegisteredBy, shortened.registrado_en AS ShortenedAt, shortened.registrado_por_perfil AS ShortenedBy
              FROM dbo.ausencias_programadas absence
              {SqlAttendanceRepository.ZoneJoinSql}
              OUTER APPLY (SELECT TOP (1) s.registrado_en, s.registrado_por_perfil FROM dbo.ausencias_programadas s
                            WHERE s.ausencia_id = absence.id AND s.tipo_codigo = N'ACORTADA' ORDER BY s.hasta) shortened
             WHERE {AbsenceHereSql}
             ORDER BY absence.desde DESC
            """, parameters, cancellationToken: ct)))
            .Select(row => new RectifiableAbsence(
                row.Id, DateOnly.FromDateTime(row.FromDate), DateOnly.FromDateTime(row.ToDate), Entry(row.RegisteredAt, row.RegisteredBy),
                row.ShortenedAt is { } at && row.ShortenedBy is { } by ? Entry(at, by) : null))
            .ToList();

        var hasRestrictions = person.RestrictionsHere && await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.restriccion_entrega entry WHERE {ActiveRestrictionSql}) THEN 1 ELSE 0 END", parameters, cancellationToken: ct));
        List<ReturnHomeRestriction>? restrictions = null;
        if (hasRestrictions && withRestrictions)
        {
            await AuditAsync(connection, null, actor, person, RestrictionResource, person.ResidentId, "DELIVERY_RESTRICTION_OPEN", null, ct);
            restrictions = (await connection.QueryAsync<RestrictionRow>(new CommandDefinition($"""
                SELECT entry.id AS Id, third.nombre AS Name, entry.registrado_en AS RegisteredAt, entry.registrado_por_perfil AS Profile
                  FROM dbo.restriccion_entrega entry
                  LEFT JOIN dbo.restriccion_entrega_nombre third ON third.restriccion_id = entry.id AND third.centro_id = entry.centro_id
                 WHERE {ActiveRestrictionSql}
                 ORDER BY entry.registrado_en, entry.id
                """, parameters, cancellationToken: ct)))
                .Select(row => new ReturnHomeRestriction(row.Id, row.Name, DateOnly.FromDateTime(CenterTime.Local(row.RegisteredAt)), EnumCode.ParseCode<SystemProfile>(row.Profile)))
                .ToList();
        }

        return new AttendanceRectification(
            residentId, person.Name, person.Situation, person.Since is { } since ? DateOnly.FromDateTime(CenterTime.Local(since)) : null,
            months, shown, marks, absences, hasRestrictions, restrictions);

        static AbsenceEntry Entry(DateTime at, string profile) => new(DateOnly.FromDateTime(CenterTime.Local(at)), EnumCode.ParseCode<SystemProfile>(profile));
    }

    public async Task RectifyMarkAsync(
        AttendanceActor actor, ResidentId residentId, DateOnly date, int expectedNumber, AttendanceState state, AttendanceCause? cause, RectificationReason reason, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var person = await PersonAsync(connection, transaction, actor, residentId, ct);
        if (!person.Special)
        {
            throw new DomainValidationException(AttendanceRules.RectificationNotAllowedCode);
        }

        var latest = await connection.QuerySingleOrDefaultAsync<LatestRow?>(new CommandDefinition("""
            SELECT TOP (1) numero AS Number, estado_codigo AS State, causa_codigo AS Cause, anotado_por_perfil AS Profile
              FROM dbo.asistencia_dia WITH (FORCESEEK (UX_asd_numero (centro_id, residente_id, fecha)))
             WHERE centro_id = @CenterId AND residente_id = @ResidentId AND fecha = CAST(@Date AS DATE) ORDER BY numero DESC
            """, Params(actor, person, new { Date = date.ToDateTime(TimeOnly.MinValue) }), transaction, cancellationToken: ct))
            ?? throw new DomainValidationException(AttendanceRules.RectificationNothingCode);
        if (latest.Number != expectedNumber)
        {
            throw new DomainValidationException(AttendanceRules.ConflictCode);
        }

        // Lo mismo no se repite, salvo «Otro motivo» de los demás perfiles, que pudo llevar nota: se anota siempre, o la pantalla y la auditoría dirían qué días la tenían (condición 5).
        if (latest.State == state.ToCode() && latest.Cause == cause?.ToCode() && (cause != AttendanceCause.Otro || latest.Profile == SystemProfile.Administracion.ToCode()))
        {
            return;
        }

        var id = Guid.NewGuid();
        await SqlAttendanceRepository.InsertAsync(connection, transaction, """
            INSERT INTO dbo.asistencia_dia
                (id, centro_id, residente_id, fecha, numero, estado_codigo, causa_codigo, nota, anotado_por_cuenta_id, anotado_por_perfil, anotado_en)
            VALUES (@Id, @CenterId, @ResidentId, @Date, @Number, @State, @Cause, NULL, @AccountId, @Profile, @Now);
            """, Params(actor, person, new
        {
            Id = id, Date = date.ToDateTime(TimeOnly.MinValue), Number = latest.Number + 1, State = state.ToCode(), Cause = cause?.ToCode(), Now = DateTime.UtcNow,
        }), ct);
        await AuditAsync(connection, transaction, actor, person, AttendanceResource, id, "ATTENDANCE_RECTIFY", reason, ct);
        transaction.Commit();
    }

    public async Task RectifyAbsenceAsync(AttendanceActor actor, ResidentId residentId, Guid absenceId, DateOnly? newTo, RectificationReason reason, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var person = await PersonAsync(connection, transaction, actor, residentId, ct);
        if (!await connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
                SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.ausencias_programadas absence {SqlAttendanceRepository.ZoneJoinSql}
                                          WHERE absence.id = @AbsenceId AND {AbsenceHereSql}) THEN 1 ELSE 0 END
                """, Params(actor, person, new { AbsenceId = absenceId }), transaction, cancellationToken: ct)))
        {
            // Ya anulada, de otra persona o de las que se corrigen en «Ausencias programadas»: la lista que se veía ya no es esa.
            throw new DomainValidationException(AttendanceRules.ConflictCode);
        }

        var id = Guid.NewGuid();
        await SqlAttendanceRepository.InsertAsync(connection, transaction, """
            INSERT INTO dbo.ausencias_programadas
                (id, centro_id, residente_id, tipo_codigo, ausencia_id, desde, hasta, motivo_codigo, causa_codigo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@Id, @CenterId, @ResidentId, @Type, @AbsenceId, NULL, @To, NULL, @Cause, @AccountId, @Profile, @Now);
            """, Params(actor, person, new
        {
            Id = id, AbsenceId = absenceId, Type = newTo is null ? "ANULADA" : "ACORTADA", Cause = newTo is null ? "ERROR" : "REGRESO_ANTES",
            To = newTo?.ToDateTime(TimeOnly.MinValue), Now = DateTime.UtcNow,
        }), ct);
        await AuditAsync(connection, transaction, actor, person, AttendanceResource, id, newTo is null ? "ABSENCE_RECTIFY_ANNUL" : "ABSENCE_RECTIFY_SHORTEN", reason, ct);
        transaction.Commit();
    }

    public async Task RemoveRestrictionAsync(AttendanceActor actor, ResidentId residentId, Guid restrictionId, bool eraseName, RectificationReason reason, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var person = await PersonAsync(connection, transaction, actor, residentId, ct);
        if (!person.RestrictionsHere)
        {
            throw new DomainValidationException(AttendanceRules.RectificationNotAllowedCode);
        }

        var id = Guid.NewGuid();
        var parameters = Params(actor, person, new { Id = id, RestrictionId = restrictionId, Now = DateTime.UtcNow });
        var hasName = await connection.QuerySingleOrDefaultAsync<bool?>(new CommandDefinition($"""
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.restriccion_entrega_nombre third WHERE third.restriccion_id = entry.id) THEN 1 ELSE 0 END AS BIT)
              FROM dbo.restriccion_entrega entry WHERE entry.id = @RestrictionId AND {ActiveRestrictionSql}
            """, parameters, transaction, cancellationToken: ct)) ?? throw new DomainValidationException(ReturnHomeRules.RestrictionGoneCode);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.restriccion_entrega (id, centro_id, residente_id, tipo_codigo, restriccion_id, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
            VALUES (@Id, @CenterId, @ResidentId, N'BAJA', @RestrictionId, @AccountId, @Profile, @Now);
            """, parameters, transaction, cancellationToken: ct));
        await AuditAsync(connection, transaction, actor, person, RestrictionResource, id, "DELIVERY_RESTRICTION_RECTIFY", reason, ct);
        if (eraseName && hasName)
        {
            // Lo único que puede borrar un nombre (script 0130): comprueba él quién llama y escribe su propia línea de auditoría.
            await connection.ExecuteAsync(new CommandDefinition(
                "EXEC dbo.suprimir_nombre_restriccion @CenterId, @RestrictionId, @AccountId;", parameters, transaction, cancellationToken: ct));
        }

        transaction.Commit();
    }

    /// <summary>La persona, si quien actúa puede corregir lo suyo, con su situación leída de la base y la última unidad de día donde estuvo de las de quien actúa, que es la que lleva la auditoría.
    /// Con transacción, bloquea su fila hasta confirmar.</summary>
    private static async Task<PersonRow> PersonAsync(SqlConnection connection, SqlTransaction? transaction, AttendanceActor actor, ResidentId residentId, CancellationToken ct)
    {
        await SqlAttendanceRepository.RequireScopeAsync(connection, transaction, actor, ct);
        var parameters = SqlAttendanceRepository.Params(actor, new { ResidentId = residentId.Value });
        if (transaction is not null)
        {
            // En su propia sentencia: lo que se lee después ya ve lo que confirmó quien tenía la fila.
            await connection.ExecuteAsync(new CommandDefinition(
                "SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId AND centro_id = @CenterId", parameters, transaction, cancellationToken: ct));
        }

        return await connection.QuerySingleOrDefaultAsync<PersonRow?>(new CommandDefinition($"""
            SELECT resident.id AS ResidentId, resident.nombre_visible AS Name, scoped.unidad_id AS UnitId,
                   CAST(CASE WHEN resident.estado <> 'ACTIVE' THEN 1 ELSE 0 END AS BIT) AS Discharged,
                   (SELECT MAX(discharge.dada_en) FROM dbo.bajas_residente discharge
                     WHERE discharge.residente_id = resident.id AND discharge.centro_id = @CenterId AND discharge.reactivada_en IS NULL) AS DischargedAt,
                   (SELECT MAX(suspension.iniciada_en) FROM dbo.suspensiones_residente suspension
                     WHERE suspension.residente_id = resident.id AND suspension.centro_id = @CenterId AND suspension.finalizada_en IS NULL) AS SuspendedAt,
                   CAST(({SqlAttendanceRepository.OffersDayCenterSql}) AS BIT) AS OffersDayCenter,
                   ({SqlAttendanceRepository.StageStartSql.Replace("{R}", "resident.id")}) AS StageStart
              FROM dbo.residentes resident
              CROSS APPLY (SELECT TOP (1) stay.unidad_id FROM dbo.fn_intervalos_dia(@CenterId, resident.id) stay WHERE stay.unidad_id IN ({ScopedUnitsSql}) ORDER BY stay.vigente_desde DESC) scoped
             WHERE resident.id = @ResidentId AND resident.centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct)) ?? throw new AccessDeniedException();
    }

    private static DynamicParameters Params(AttendanceActor actor, PersonRow person, object? extra = null)
    {
        var parameters = SqlAttendanceRepository.Params(actor, extra);
        parameters.Add("ResidentId", person.ResidentId);
        parameters.Add("Special", person.Special);
        parameters.Add("StageStart", person.StageStart, DbType.DateTime2);
        return parameters;
    }

    private static Task AuditAsync(
        SqlConnection connection, SqlTransaction? transaction, AttendanceActor actor, PersonRow person, string resource, Guid rowId, string action, RectificationReason? reason, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, proposito_codigo, ocurrido_en)
            VALUES (NEWID(), @AccountId, @Profile, @CenterId, @UnitId, @ResidentId, @ResourceType, @RowId, @Action, @Reason, @Now);
            """, new
        {
            AccountId = actor.AccountId.Value, Profile = actor.Profile.ToCode(), CenterId = actor.CenterId.Value, person.UnitId, person.ResidentId,
            ResourceType = resource, RowId = rowId, Action = action, Reason = reason?.ToCode(), Now = DateTime.UtcNow,
        }, transaction, cancellationToken: ct));

    private sealed record PersonRow(
        Guid ResidentId, string Name, Guid UnitId, bool Discharged, DateTime? DischargedAt, DateTime? SuspendedAt, bool OffersDayCenter, DateTime? StageStart)
    {
        public RectificationSituation Situation =>
            Discharged ? RectificationSituation.DeBaja
            : SuspendedAt is not null ? RectificationSituation.Suspendida
            : !OffersDayCenter ? RectificationSituation.SinServicio
            : RectificationSituation.EtapaAnterior;

        /// <summary>Nadie más puede corregir sus marcas: la misma condición que <c>TR_asd_reglas</c>.</summary>
        public bool Special => Situation != RectificationSituation.EtapaAnterior;

        /// <summary>«Regreso a casa» solo abre a quien está ahora en una unidad de día: las demás restricciones se retiran aquí.</summary>
        public bool RestrictionsHere => Special || StageStart is null;

        public DateTime? Since => Situation switch { RectificationSituation.DeBaja => DischargedAt, RectificationSituation.Suspendida => SuspendedAt, _ => null };
    }

    private sealed record MarkRow(DateTime Date, int Number, string State, string? Cause, DateTime At, string Profile);

    private sealed record LatestRow(int Number, string State, string? Cause, string Profile);

    private sealed record AbsenceRow(Guid Id, DateTime FromDate, DateTime ToDate, DateTime RegisteredAt, string RegisteredBy, DateTime? ShortenedAt, string? ShortenedBy);

    private sealed record RestrictionRow(Guid Id, string? Name, DateTime RegisteredAt, string Profile);
}
