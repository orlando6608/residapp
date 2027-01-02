using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// ENF-03 a ENF-05: empezar y guardar la valoración de Enfermería; ENF-06/ENF-07A: cerrar el evento. La
/// concurrencia optimista vive en la revisión de dbo.eventos_asistenciales: cada operación la avanza en 1
/// solo si coincide con la esperada (TR_ea_transition_guard lo garantiza también en base de datos). Cada
/// operación deja una fila en dbo.eventos_auditoria, y cada guardado una versión inmutable del contenido
/// en dbo.valoraciones_enfermeria_versiones.
/// </summary>
public sealed class SqlNursingAssessmentRepository(SqlConnectionFactory connections) : INursingAssessmentRepository
{
    public async Task<int> StartAsync(StartNursingAssessmentInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var occurredAt = DateTimeOffset.UtcNow;

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.eventos_asistenciales
               SET estado_codigo = 'EN_VALORACION', revision = revision + 1,
                   valoracion_iniciada_por_cuenta_id = @AccountId, valoracion_iniciada_en = @OccurredAt
             WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision AND estado_codigo = 'PENDIENTE'
            """, new
        {
            AccountId = input.AccountId.Value, OccurredAt = occurredAt, input.EventId, CenterId = input.CenterId.Value, input.ExpectedRevision,
        }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
        }

        var revision = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId,
            "NURSING_ASSESSMENT_START", occurredAt, ct);
        transaction.Commit();
        return revision;
    }

    public async Task<int> SaveAsync(SaveNursingAssessmentInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var occurredAt = DateTimeOffset.UtcNow;

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.eventos_asistenciales SET revision = revision + 1
             WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision AND estado_codigo = 'EN_VALORACION'
            """, new { input.EventId, CenterId = input.CenterId.Value, input.ExpectedRevision }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
        }

        await AssessmentBeforeReferral.ForbidAsync(connection, transaction, "dbo.valoraciones_enfermeria_versiones", input.EventId, ct);

        var content = input.Content;
        var vitals = content.Vitals;
        await connection.ExecuteAsync(new CommandDefinition("""
            IF EXISTS (SELECT 1 FROM dbo.valoraciones_enfermeria WITH (FORCESEEK) WHERE evento_id = @EventId AND estado_codigo = 'BORRADOR')
                UPDATE v
                   SET hallazgos = @Findings, valoracion = @Assessment, actuaciones = @Actions, comunicaciones = @Communications,
                       resultado = @Outcome, temperatura_celsius = @TemperatureCelsius, tension_sistolica_mmhg = @SystolicMmHg,
                       tension_diastolica_mmhg = @DiastolicMmHg, frecuencia_cardiaca_lpm = @HeartRateBpm,
                       frecuencia_respiratoria_rpm = @RespiratoryRateRpm, saturacion_o2_pct = @OxygenSaturationPct,
                       soporte_respiratorio_codigo = @RespiratorySupportCode, flujo_o2_lpm = @OxygenFlowLpm, glucemia_mg_dl = @GlucoseMgDl,
                       otra_constante_nombre = @OtherName, otra_constante_valor = @OtherValue, otra_constante_unidad = @OtherUnit,
                       actualizado_por_cuenta_id = @AccountId, actualizado_en = @OccurredAt
                  FROM dbo.valoraciones_enfermeria v WITH (FORCESEEK)
                 WHERE v.evento_id = @EventId AND v.estado_codigo = 'BORRADOR';
            ELSE
                INSERT INTO dbo.valoraciones_enfermeria
                    (id, evento_id, residente_id, centro_id, hallazgos, valoracion, actuaciones, comunicaciones, resultado,
                     temperatura_celsius, tension_sistolica_mmhg, tension_diastolica_mmhg, frecuencia_cardiaca_lpm,
                     frecuencia_respiratoria_rpm, saturacion_o2_pct, soporte_respiratorio_codigo, flujo_o2_lpm, glucemia_mg_dl,
                     otra_constante_nombre, otra_constante_valor, otra_constante_unidad,
                     creado_por_cuenta_id, creado_en, actualizado_por_cuenta_id, actualizado_en)
                SELECT @Id, ea.id, ea.residente_id, ea.centro_id, @Findings, @Assessment, @Actions, @Communications, @Outcome,
                       @TemperatureCelsius, @SystolicMmHg, @DiastolicMmHg, @HeartRateBpm,
                       @RespiratoryRateRpm, @OxygenSaturationPct, @RespiratorySupportCode, @OxygenFlowLpm, @GlucoseMgDl,
                       @OtherName, @OtherValue, @OtherUnit, @AccountId, @OccurredAt, @AccountId, @OccurredAt
                  FROM dbo.eventos_asistenciales ea
                 WHERE ea.id = @EventId;
            """, new
        {
            Id = Guid.NewGuid(), input.EventId, AccountId = input.AccountId.Value, OccurredAt = occurredAt,
            content.Findings, content.Assessment, content.Actions, content.Communications, content.Outcome,
            vitals.TemperatureCelsius, vitals.SystolicMmHg, vitals.DiastolicMmHg, vitals.HeartRateBpm, vitals.RespiratoryRateRpm,
            vitals.OxygenSaturationPct, RespiratorySupportCode = vitals.RespiratorySupport?.ToCode(), vitals.OxygenFlowLpm,
            vitals.GlucoseMgDl, vitals.OtherName, vitals.OtherValue, vitals.OtherUnit,
        }, transaction, cancellationToken: ct));

        var revision = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId,
            "NURSING_ASSESSMENT_SAVE", occurredAt, ct);

        // Histórico: el borrador se sobrescribe, pero cada guardado deja su copia inmutable.
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.valoraciones_enfermeria_versiones
                (id, centro_id, valoracion_id, evento_id, revision_evento, hallazgos, valoracion, actuaciones, comunicaciones, resultado,
                 temperatura_celsius, tension_sistolica_mmhg, tension_diastolica_mmhg, frecuencia_cardiaca_lpm, frecuencia_respiratoria_rpm,
                 saturacion_o2_pct, soporte_respiratorio_codigo, flujo_o2_lpm, glucemia_mg_dl,
                 otra_constante_nombre, otra_constante_valor, otra_constante_unidad, guardado_por_cuenta_id, guardado_en)
            SELECT @Id, v.centro_id, v.id, v.evento_id, @Revision, v.hallazgos, v.valoracion, v.actuaciones, v.comunicaciones, v.resultado,
                   v.temperatura_celsius, v.tension_sistolica_mmhg, v.tension_diastolica_mmhg, v.frecuencia_cardiaca_lpm, v.frecuencia_respiratoria_rpm,
                   v.saturacion_o2_pct, v.soporte_respiratorio_codigo, v.flujo_o2_lpm, v.glucemia_mg_dl,
                   v.otra_constante_nombre, v.otra_constante_valor, v.otra_constante_unidad, v.actualizado_por_cuenta_id, v.actualizado_en
              FROM dbo.valoraciones_enfermeria v WITH (FORCESEEK)
             WHERE v.evento_id = @EventId AND v.estado_codigo = 'BORRADOR'
            """, new { Id = Guid.NewGuid(), Revision = revision, input.EventId }, transaction, cancellationToken: ct));

        transaction.Commit();
        return revision;
    }

    /// <summary>ENF-07B: pasa el evento de EN_VALORACION a EN_SEGUIMIENTO con su plan. La valoración sigue en
    /// borrador (se cierra al cerrar el evento), pero tiene que estar guardada. Solo cabe un seguimiento por evento: si ya lo hubo antes de
    /// derivar a Urgencias, se retoma con el plan nuevo como una reprogramación.</summary>
    public async Task<int> StartFollowUpAsync(StartFollowUpInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var occurredAt = DateTimeOffset.UtcNow;

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.eventos_asistenciales SET estado_codigo = 'EN_SEGUIMIENTO', revision = revision + 1
             WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision AND estado_codigo = 'EN_VALORACION'
            """, new { input.EventId, CenterId = input.CenterId.Value, input.ExpectedRevision }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
        }

        if (await FollowUpResumption.TryAsync(connection, transaction, "dbo.seguimientos", "dbo.seguimiento_acciones", input.EventId, input.Plan,
            input.ContinuityNotes ?? FollowUpResumption.DefaultText, input.AccountId, occurredAt, ct))
        {
            var resumed = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId, "FOLLOW_UP_RESCHEDULE", occurredAt, ct);
            transaction.Commit();
            return resumed;
        }

        var inserted = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.seguimientos
                (id, evento_id, residente_id, centro_id, fecha_prevista, hora_prevista, criterio, indicaciones_continuidad, iniciado_por_cuenta_id, iniciado_en)
            SELECT @Id, ea.id, ea.residente_id, ea.centro_id, @DueDate, @DueTime, @Criterion, @ContinuityNotes, @AccountId, @OccurredAt
              FROM dbo.eventos_asistenciales ea
             WHERE ea.id = @EventId
               AND EXISTS (SELECT 1 FROM dbo.valoraciones_enfermeria v WITH (FORCESEEK) WHERE v.evento_id = ea.id AND v.estado_codigo = 'BORRADOR')
            """, new
        {
            Id = Guid.NewGuid(), input.Plan.DueDate, DueTime = input.Plan.DueTime?.ToTimeSpan(), input.Plan.Criterion, input.ContinuityNotes,
            AccountId = input.AccountId.Value, OccurredAt = occurredAt, input.EventId,
        }, transaction, cancellationToken: ct));
        if (inserted != 1)
        {
            throw new DomainValidationException("NURSING_ASSESSMENT_REQUIRED");
        }

        var revision = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId,
            "FOLLOW_UP_START", occurredAt, ct);
        transaction.Commit();
        return revision;
    }

    /// <summary>ENF-09/ENF-10: pasa el evento a ESCALADO_MEDICINA con el motivo de Enfermería y cierra su
    /// valoración, que Medicina recibe tal como se escaló. Escalar no cierra el evento.</summary>
    public async Task<int> EscalateAsync(EscalateClinicalEventInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var occurredAt = DateTimeOffset.UtcNow;

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.eventos_asistenciales SET estado_codigo = 'ESCALADO_MEDICINA', revision = revision + 1
             WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision
               AND estado_codigo IN ('EN_VALORACION', 'EN_SEGUIMIENTO')
            """, new { input.EventId, CenterId = input.CenterId.Value, input.ExpectedRevision }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
        }

        var closedAssessments = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE v
               SET estado_codigo = 'CERRADA', actualizado_por_cuenta_id = @AccountId, actualizado_en = @OccurredAt
              FROM dbo.valoraciones_enfermeria v WITH (FORCESEEK)
             WHERE v.evento_id = @EventId AND v.estado_codigo = 'BORRADOR'
            """, new { AccountId = input.AccountId.Value, OccurredAt = occurredAt, input.EventId }, transaction, cancellationToken: ct));
        if (closedAssessments != 1)
        {
            throw new DomainValidationException("NURSING_ASSESSMENT_REQUIRED");
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.escalados_medicina (id, evento_id, residente_id, centro_id, motivo, escalado_por_cuenta_id, escalado_en)
            SELECT @Id, ea.id, ea.residente_id, ea.centro_id, @Reason, @AccountId, @OccurredAt
              FROM dbo.eventos_asistenciales ea
             WHERE ea.id = @EventId
            """, new
        {
            Id = Guid.NewGuid(), Reason = input.Reason.Text, AccountId = input.AccountId.Value, OccurredAt = occurredAt, input.EventId,
        }, transaction, cancellationToken: ct));

        var revision = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId,
            "CLINICAL_EVENT_ESCALATE", occurredAt, ct);
        transaction.Commit();
        return revision;
    }

    /// <summary>ENF-08/ENF-09: una acción sobre el seguimiento abierto, con su autoría. Una recepción solo
    /// se registra sobre una transferencia de este seguimiento que nadie haya confirmado todavía.</summary>
    public async Task<int> RecordFollowUpActionAsync(RecordFollowUpActionInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var occurredAt = DateTimeOffset.UtcNow;
        var action = input.Action;

        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.eventos_asistenciales SET revision = revision + 1
             WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision AND estado_codigo = 'EN_SEGUIMIENTO'
            """, new { input.EventId, CenterId = input.CenterId.Value, input.ExpectedRevision }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
        }

        var inserted = await connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO dbo.seguimiento_acciones
                (id, centro_id, seguimiento_id, tipo_codigo, texto, fecha_prevista, hora_prevista, criterio, equipo_entrante, equipo_entrante_id, transferencia_id,
                 registrado_por_cuenta_id, registrado_en)
            SELECT @Id, s.centro_id, s.id, @TypeCode, @Text, @DueDate, @DueTime, @Criterion, q.nombre_visible, q.id, @TransferId, @AccountId, @OccurredAt
              FROM dbo.seguimientos s
              JOIN dbo.eventos_asistenciales ea ON ea.id = s.evento_id
              LEFT JOIN dbo.equipos q ON q.id = @IncomingTeamId AND q.centro_id = ea.centro_id AND q.unidad_id = ea.unidad_id AND q.estado = 'ACTIVE'
             WHERE s.evento_id = @EventId AND (@IncomingTeamId IS NULL OR q.id IS NOT NULL)
               AND (@TransferId IS NULL OR EXISTS (
                   SELECT 1 FROM dbo.seguimiento_acciones t
                    WHERE t.id = @TransferId AND t.seguimiento_id = s.id AND t.tipo_codigo = 'TRANSFERENCIA'
                      AND NOT EXISTS (SELECT 1 FROM dbo.seguimiento_acciones r WHERE r.transferencia_id = t.id)))
            """, new
        {
            Id = Guid.NewGuid(), TypeCode = action.Type.ToCode(), action.Text, action.Plan?.DueDate, DueTime = action.Plan?.DueTime?.ToTimeSpan(), action.Plan?.Criterion,
            action.IncomingTeamId, action.TransferId, AccountId = input.AccountId.Value, OccurredAt = occurredAt, input.EventId,
        }, transaction, cancellationToken: ct));
        if (inserted != 1)
        {
            // Una transferencia nueva no lleva TransferId: si no se inserta, el equipo no es activo ni de la unidad del evento.
            throw new DomainValidationException(action.Type == FollowUpActionType.Transferencia ? "FOLLOW_UP_TEAM_INVALID" : "FOLLOW_UP_TRANSFER_NOT_PENDING");
        }

        var actionCode = action.Type switch
        {
            FollowUpActionType.Actuacion => "FOLLOW_UP_NOTE",
            FollowUpActionType.Reprogramacion => "FOLLOW_UP_RESCHEDULE",
            FollowUpActionType.Transferencia => "FOLLOW_UP_TRANSFER",
            _ => "FOLLOW_UP_RECEIVE",
        };
        var revision = await AuditAsync(connection, transaction, input.AccountId, input.CenterId, input.EventId, actionCode, occurredAt, ct);
        transaction.Commit();
        return revision;
    }

    public Task<int> CloseAsync(CloseClinicalEventInput input, CancellationToken ct = default) =>
        ClinicalEventCloser.CloseAsync(connections, ClinicalEventCloseRule.Enfermeria, input, ct);

    /// <summary>ENF-11: desde EN_VALORACION o EN_SEGUIMIENTO a PROTOCOLO_URGENTE; la valoración sigue en
    /// borrador y se cierra al cerrar el evento.</summary>
    public Task<int> ActivateUrgentProtocolAsync(ActivateUrgentProtocolInput input, CancellationToken ct = default) =>
        UrgentProtocolWriter.ActivateAsync(connections, UrgentProtocolRule.Enfermeria, input, ct);

    public Task<int> RecordUrgentProtocolEntryAsync(RecordUrgentProtocolEntryInput input, CancellationToken ct = default) =>
        UrgentProtocolWriter.RecordAsync(connections, UrgentProtocolRule.Enfermeria, input, ct);

    public Task<int> SignReferralReportAsync(SignReferralReportInput input, CancellationToken ct = default) =>
        ReferralWriter.SignAsync(connections, UrgentProtocolRule.Enfermeria, input, ct);

    public Task<int> RecordFamilyCallAttemptAsync(RecordFamilyCallAttemptInput input, CancellationToken ct = default) =>
        ReferralWriter.RecordCallAttemptAsync(connections, UrgentProtocolRule.Enfermeria, input, ct);

    /// <summary>Registra la acción en dbo.eventos_auditoria y devuelve la revisión ya avanzada del evento.</summary>
    private static async Task<int> AuditAsync(
        SqlConnection connection, SqlTransaction transaction, AccountId accountId, CenterId centerId, Guid eventId,
        string actionCode, DateTimeOffset occurredAt, CancellationToken ct)
    {
        var current = await connection.QuerySingleAsync<EventRow>(new CommandDefinition("""
            SELECT residente_id AS ResidentId, unidad_id AS UnitId, revision AS Revision FROM dbo.eventos_asistenciales WHERE id = @EventId
            """, new { EventId = eventId }, transaction, cancellationToken: ct));

        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria
                (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
            VALUES (@Id, @AccountId, 'ENFERMERIA', @CenterId, @UnitId, @ResidentId, 'CLINICAL_EVENT', @EventId, @ActionCode, @OccurredAt)
            """, new
        {
            Id = Guid.NewGuid(), AccountId = accountId.Value, CenterId = centerId.Value, current.UnitId, current.ResidentId,
            EventId = eventId, ActionCode = actionCode, OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));
        return current.Revision;
    }

    private sealed record EventRow(Guid ResidentId, Guid UnitId, int Revision);
}
