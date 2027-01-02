using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Baja, reactivación y suspensión del residente (script 0041). Cada operación es una transacción que bloquea al residente (UPDLOCK),
/// comprueba que su estado es el que necesita y deja su fila de auditoría. El identificador de operación es el de la fila que crea
/// (baja, episodio nuevo o suspensión), así que un reenvío del formulario no repite nada.
/// </summary>
public sealed class SqlResidentStatusRepository(SqlConnectionFactory connections) : IResidentStatusRepository
{
    private const string InsertAudit = """
        INSERT INTO dbo.eventos_auditoria
            (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, @UnitId, @ResidentId, 'RESIDENT', @ResidentId, @Action, @OccurredAt);
        """;

    private const string AppointmentCancelledReason = "Cancelada por el sistema al dar de baja al residente.";

    private const string AppointmentRequestClosedReason = "Cerrada por el sistema al dar de baja al residente.";

    public async Task<DischargeOutcome> DischargeAsync(DischargeResidentInput input, CancellationToken ct = default)
    {
        var target = input.Target;
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var p = new { ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value, DischargeId = input.OperationId };
            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM dbo.bajas_residente WHERE id = @DischargeId AND residente_id = @ResidentId AND centro_id = @CenterId",
                    p, transaction, cancellationToken: ct)) > 0)
            {
                return new DischargeOutcome(0, 0, 0);
            }

            await LockResidentAsync(connection, transaction, p.ResidentId, p.CenterId, "ACTIVE", ct);
            // CJ (2026-12-08): salvo por fallecimiento, que los cierra solos, no se da la baja con episodios abiertos; antes los cierran Enfermería o Medicina.
            if (input.Reason != ResidentDischargeReason.Fallecimiento && await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM dbo.eventos_asistenciales WITH (FORCESEEK) WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado_codigo <> 'CERRADO'",
                    p, transaction, cancellationToken: ct)) > 0)
            {
                throw new DomainValidationException("RESIDENT_DISCHARGE_OPEN_EVENTS");
            }

            // Los episodios que cierra el fallecimiento (abajo) se bloquean ya, antes de escribir en la ficha, y por su clave, como en la suspensión y como
            // los bloquea quien guarda en un episodio: primero la fila y luego sus índices. Cerrados sin más, buscados por IX_ea_residente, se bloqueaban en
            // orden contrario y la baja podía interbloquearse con quien estuviera guardando en uno (Orlando, 2026-12-22). PK_ea va nombrado porque UX_ea_scope
            // también empieza por id y bloquearía solo su propia clave. Ningún episodio nuevo se cuela: registrarlo bloquea antes la ficha.
            if (input.Reason == ResidentDischargeReason.Fallecimiento)
            {
                var open = (await connection.QueryAsync<Guid>(new CommandDefinition(
                    "SELECT id FROM dbo.eventos_asistenciales WITH (FORCESEEK) WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado_codigo <> 'CERRADO'",
                    p, transaction, cancellationToken: ct))).ToList();
                if (open.Count > 0)
                {
                    await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                        "SELECT COUNT(*) FROM dbo.eventos_asistenciales WITH (UPDLOCK, ROWLOCK, FORCESEEK(PK_ea(id))) WHERE id IN @Open",
                        new { Open = open }, transaction, cancellationToken: ct));
                }
            }

            var current = await connection.QuerySingleOrDefaultAsync<CurrentLocationRow>(new CommandDefinition("""
                SELECT location.id AS IntervalId, location.episodio_id AS EpisodeId, location.unidad_id AS UnitId, location.vigente_desde AS Since
                  FROM dbo.intervalos_ubicacion_residente location WITH (UPDLOCK, ROWLOCK)
                 WHERE location.residente_id = @ResidentId AND location.centro_id = @CenterId AND location.vigente_hasta IS NULL
                """, p, transaction, cancellationToken: ct)) ?? throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
            var episodeSince = await connection.ExecuteScalarAsync<DateTime>(new CommandDefinition(
                "SELECT vigente_desde FROM dbo.episodios_residente_centro WHERE id = @EpisodeId", new { current.EpisodeId }, transaction, cancellationToken: ct));

            var occurredAt = AfterAll(DateTimeOffset.UtcNow, current.Since, episodeSince);
            await connection.ExecuteAsync(new CommandDefinition($"""
                UPDATE suspension
                   SET finalizada_en = @OccurredAt, finalizada_por_cuenta_id = @AccountId
                  FROM dbo.suspensiones_residente suspension WITH (FORCESEEK)
                 WHERE residente_id = @ResidentId AND centro_id = @CenterId AND finalizada_en IS NULL;

                UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @OccurredAt WHERE id = @IntervalId;
                UPDATE dbo.episodios_residente_centro SET vigente_hasta = @OccurredAt WHERE id = @EpisodeId;

                UPDATE dbo.residentes
                   SET estado = 'INACTIVE', motivo_inactivacion = @Description, inactivado_en = @OccurredAt,
                       inactivado_por_cuenta_id = @AccountId, inactivado_por_perfil = 'ADMINISTRACION'
                 WHERE id = @ResidentId AND centro_id = @CenterId;

                INSERT INTO dbo.bajas_residente
                    (id, residente_id, centro_id, episodio_id, unidad_id, motivo_codigo, motivo_texto, conservar_hasta, dada_por_cuenta_id, dada_en)
                VALUES (@DischargeId, @ResidentId, @CenterId, @EpisodeId, @UnitId, @ReasonCode, @ReasonText, @RetainUntil, @AccountId, @OccurredAt);

                -- El aviso de baja, si lo había (también caducado), termina con la baja (script 0139: TR_avb_guard lo admite solo con esta baja en la misma transacción).
                UPDATE dbo.avisos_baja SET terminado_por_baja_id = @DischargeId
                 WHERE residente_id = @ResidentId AND centro_id = @CenterId AND retirado_en IS NULL AND terminado_por_baja_id IS NULL;

                {InsertAudit}
                """, new
            {
                p.ResidentId, p.CenterId, p.DischargeId, current.IntervalId, current.EpisodeId, UnitId = current.UnitId,
                ReasonCode = input.Reason.ToCode(), input.ReasonText, Description = ResidentDischarge.Describe(input.Reason, input.ReasonText),
                RetainUntil = ResidentDischarge.RetainUntil(occurredAt).ToDateTime(TimeOnly.MinValue),
                AccountId = target.AccountId.Value, OccurredAt = occurredAt, Action = "RESIDENT_DISCHARGE",
            }, transaction, cancellationToken: ct));

            // CJ (foto 2.2): la foto se recogió para identificar a un residente que está en el centro; al darlo de baja se borra (con su evento). La
            // suspensión la conserva, y la marca «No quiere foto» se queda.
            await connection.ExecuteScalarAsync<int>(new CommandDefinition(SqlResidentPhotoRepository.DeletePhoto, new
            {
                p.ResidentId, p.CenterId, UnitId = current.UnitId, AccountId = target.AccountId.Value, Profile = "ADMINISTRACION",
                Action = "RESIDENT_PHOTO_REMOVE", OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            // CJ (2026-10-07): la baja por fallecimiento cierra sola los episodios abiertos, con una anotación de sistema (script 0042).
            // TR_ea_transition_guard lo admite solo con esta baja creada en la misma transacción. Como al suspender, una fila de auditoría sin texto por
            // episodio, con la cuenta que da la baja y la unidad del episodio (Orlando y dpo-residapp, 2026-12-22); las bajas anteriores no la tienen.
            var closed = input.Reason != ResidentDischargeReason.Fallecimiento ? 0 : await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                DECLARE @Closed TABLE (id UNIQUEIDENTIFIER NOT NULL, unidad_id UNIQUEIDENTIFIER NOT NULL);
                UPDATE episode
                   SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @AccountId, cerrado_en = @OccurredAt,
                       comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'FALLECIMIENTO'
                OUTPUT inserted.id, inserted.unidad_id INTO @Closed
                  FROM dbo.eventos_asistenciales episode WITH (FORCESEEK)
                 WHERE episode.residente_id = @ResidentId AND episode.centro_id = @CenterId AND episode.estado_codigo <> 'CERRADO';

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                SELECT NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, closed.unidad_id, @ResidentId, 'CLINICAL_EVENT', closed.id,
                       'CLINICAL_EVENT_CLOSE_DEATH', @OccurredAt
                  FROM @Closed closed;

                SELECT COUNT(*) FROM @Closed;
                """, new { p.ResidentId, p.CenterId, AccountId = target.AccountId.Value, OccurredAt = occurredAt }, transaction, cancellationToken: ct));

            // CJ (portal, cuarta tanda 1.1 B): la baja cancela las citas futuras y cierra las solicitudes de cita abiertas del residente, como hecho del sistema a causa
            // de la baja (script 0078; los triggers de causa lo admiten solo con esta baja en la misma transacción). La suspensión no las toca.
            var appointments = await connection.QuerySingleAsync<AppointmentCascadeRow>(new CommandDefinition("""
                DECLARE @Cancelled TABLE (id UNIQUEIDENTIFIER NOT NULL, inicio_en DATETIME2(3) NOT NULL);
                DECLARE @Closed TABLE (id UNIQUEIDENTIFIER NOT NULL);

                UPDATE appointment SET estado_codigo = 'CANCELADA'
                OUTPUT inserted.id, deleted.inicio_en INTO @Cancelled
                  FROM dbo.citas appointment WITH (FORCESEEK)
                 WHERE appointment.centro_id = @CenterId AND appointment.residente_id = @ResidentId
                   AND appointment.estado_codigo = 'CONFIRMADA' AND appointment.inicio_en > @OccurredAt;

                INSERT INTO dbo.citas_cambios
                    (id, centro_id, cita_id, numero, accion_codigo, actor_cuenta_id, actor_perfil_codigo, inicio_anterior_en, inicio_nuevo_en, motivo, ocurrido_en, causa_codigo)
                SELECT NEWID(), @CenterId, done.id,
                       (SELECT ISNULL(MAX(change.numero), 0) + 1 FROM dbo.citas_cambios change WITH (FORCESEEK) WHERE change.cita_id = done.id),
                       'CANCELADA', @AccountId, 'ADMINISTRACION', done.inicio_en, NULL, @AppointmentReason, @OccurredAt, 'BAJA_RESIDENTE'
                  FROM @Cancelled done;

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                SELECT NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, NULL, @ResidentId, 'APPOINTMENT', done.id, 'APPOINTMENT_CANCEL_DISCHARGE', @OccurredAt
                  FROM @Cancelled done;

                UPDATE request SET estado_codigo = 'CERRADA', propuesta_inicio_en = NULL, propuesta_fin_en = NULL, propuesta_en = NULL, profesional_interno = NULL
                OUTPUT inserted.id INTO @Closed
                  FROM dbo.citas_solicitudes request WITH (FORCESEEK)
                 WHERE request.centro_id = @CenterId AND request.residente_id = @ResidentId AND request.estado_codigo IN ('PENDIENTE', 'PROPUESTA');

                INSERT INTO dbo.citas_solicitudes_cambios
                    (id, centro_id, solicitud_id, numero, accion_codigo, actor_cuenta_id, actor_perfil_codigo, inicio_propuesto_en, detalle, ocurrido_en, causa_codigo)
                SELECT NEWID(), @CenterId, done.id,
                       (SELECT ISNULL(MAX(change.numero), 0) + 1 FROM dbo.citas_solicitudes_cambios change WITH (FORCESEEK) WHERE change.solicitud_id = done.id),
                       'CERRADA', @AccountId, 'ADMINISTRACION', NULL, @RequestReason, @OccurredAt, 'BAJA_RESIDENTE'
                  FROM @Closed done;

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                SELECT NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, NULL, @ResidentId, 'APPOINTMENT_REQUEST', done.id, 'APPOINTMENT_REQUEST_CLOSE_SYSTEM', @OccurredAt
                  FROM @Closed done;

                SELECT (SELECT COUNT(*) FROM @Cancelled) AS Cancelled, (SELECT COUNT(*) FROM @Closed) AS Closed;
                """, new
            {
                p.ResidentId, p.CenterId, AccountId = target.AccountId.Value, OccurredAt = occurredAt,
                AppointmentReason = AppointmentCancelledReason, RequestReason = AppointmentRequestClosedReason,
            }, transaction, cancellationToken: ct));

            // Citas externas (script 0101, DPO 6.3): las abiertas de hoy en adelante (día del centro) se cancelan solas con la causa BAJA_RESIDENTE y el texto fijo, en esta misma
            // transacción (TR_cext_cambios_causa lo admite solo con esta baja). Las pasadas y las ya cerradas no se tocan. La suspensión tampoco las toca.
            var externalCancelled = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                DECLARE @Cancelled TABLE (id UNIQUEIDENTIFIER NOT NULL, fecha DATE NOT NULL, hora TIME(0) NULL, estado_anterior NVARCHAR(24) NOT NULL);

                UPDATE appointment SET estado_codigo = 'CANCELADA', version = appointment.version + 1, modificada_en = @OccurredAt
                OUTPUT inserted.id, deleted.fecha, deleted.hora, deleted.estado_codigo INTO @Cancelled
                  FROM dbo.citas_externas appointment WITH (FORCESEEK)
                 WHERE appointment.centro_id = @CenterId AND appointment.residente_id = @ResidentId
                   AND appointment.estado_codigo IN ('PROGRAMADA', 'CONFIRMADA_HOSPITAL') AND appointment.fecha >= @Today;

                INSERT INTO dbo.citas_externas_cambios
                    (id, centro_id, cita_id, numero, accion_codigo, actor_cuenta_id, actor_perfil_codigo, fecha_anterior, hora_anterior,
                     estado_anterior_codigo, estado_nuevo_codigo, motivo, ocurrido_en, causa_codigo)
                SELECT NEWID(), @CenterId, done.id,
                       (SELECT ISNULL(MAX(change.numero), 0) + 1 FROM dbo.citas_externas_cambios change WITH (FORCESEEK) WHERE change.cita_id = done.id),
                       'CANCELADA', @AccountId, 'ADMINISTRACION', done.fecha, done.hora, done.estado_anterior, 'CANCELADA', @AppointmentReason, @OccurredAt, 'BAJA_RESIDENTE'
                  FROM @Cancelled done;

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                SELECT NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, NULL, @ResidentId, 'EXTERNAL_APPOINTMENT', done.id, 'EXT_APPOINTMENT_CANCEL_DISCHARGE', @OccurredAt
                  FROM @Cancelled done;

                SELECT COUNT(*) FROM @Cancelled;
                """, new
            {
                p.ResidentId, p.CenterId, AccountId = target.AccountId.Value, OccurredAt = occurredAt, AppointmentReason = AppointmentCancelledReason,
                Today = CenterTime.TodayAt(occurredAt),
            }, transaction, cancellationToken: ct));
            transaction.Commit();
            return new DischargeOutcome(closed, appointments.Cancelled, appointments.Closed, externalCancelled);
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            transaction.Rollback();
            throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    public async Task ReactivateAsync(ReactivateResidentInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var p = new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, EpisodeId = input.OperationId };
            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM dbo.episodios_residente_centro WHERE id = @EpisodeId AND residente_id = @ResidentId AND centro_id = @CenterId",
                    p, transaction, cancellationToken: ct)) > 0)
            {
                return;
            }

            await LockResidentAsync(connection, transaction, p.ResidentId, p.CenterId, "INACTIVE", ct);
            var discharge = await connection.QuerySingleOrDefaultAsync<OpenDischargeRow>(new CommandDefinition("""
                SELECT discharge.id AS DischargeId, discharge.dada_en AS DischargedAt, episode.referencia_interna AS InternalReference
                  FROM dbo.bajas_residente discharge
                  JOIN dbo.episodios_residente_centro episode ON episode.id = discharge.episodio_id
                 WHERE discharge.residente_id = @ResidentId AND discharge.centro_id = @CenterId AND discharge.reactivada_en IS NULL
                """, p, transaction, cancellationToken: ct)) ?? throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM dbo.unidades WHERE id = @UnitId AND centro_id = @CenterId AND estado = 'ACTIVE'",
                    new { UnitId = input.UnitId.Value, p.CenterId }, transaction, cancellationToken: ct)) == 0)
            {
                throw new DomainValidationException("UNIT_INVALID");
            }

            // La baja no cierra los episodios abiertos ni el basal a medias, y siguen en su unidad (Orlando, 2026-12-03): reactivado en otra, allí nadie
            // vería los episodios ni podría empezar un basal, y después no se podría trasladar. El traslado sí se los lleva o cancela el borrador.
            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT (SELECT COUNT(*) FROM dbo.eventos_asistenciales WITH (FORCESEEK)
                             WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado_codigo <> 'CERRADO' AND unidad_id <> @UnitId)
                         + (SELECT COUNT(*) FROM dbo.basales_borrador WITH (FORCESEEK)
                             WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado = 'ACTIVE' AND creado_en_unidad_id <> @UnitId)
                    """, new { p.ResidentId, p.CenterId, UnitId = input.UnitId.Value }, transaction, cancellationToken: ct)) > 0)
            {
                throw new DomainValidationException("RESIDENT_REACTIVATION_OTHER_UNIT");
            }

            var location = await SqlResidentRepository.ResolveLocationAsync(
                connection, transaction, input.CenterId, input.UnitId, input.RoomId, input.PlaceId, ct);
            var occurredAt = AfterAll(DateTimeOffset.UtcNow, discharge.DischargedAt);
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.episodios_residente_centro
                    (id, residente_id, centro_id, referencia_interna, vigente_desde, creado_en, creado_por_cuenta_id, creado_por_perfil)
                VALUES (@EpisodeId, @ResidentId, @CenterId, @InternalReference, @OccurredAt, @OccurredAt, @AccountId, 'ADMINISTRACION');

                INSERT INTO dbo.intervalos_ubicacion_residente
                    (id, residente_id, centro_id, episodio_id, unidad_id, edificio_id, planta_id, habitacion_id, plaza_id,
                     vigente_desde, modificado_en, modificado_por_cuenta_id, modificado_por_perfil)
                VALUES (NEWID(), @ResidentId, @CenterId, @EpisodeId, @UnitId, @BuildingId, @FloorId, @RoomId, @PlaceId,
                     @OccurredAt, @OccurredAt, @AccountId, 'ADMINISTRACION');

                UPDATE dbo.residentes
                   SET estado = 'ACTIVE', motivo_inactivacion = NULL, inactivado_en = NULL,
                       inactivado_por_cuenta_id = NULL, inactivado_por_perfil = NULL
                 WHERE id = @ResidentId AND centro_id = @CenterId;

                UPDATE dbo.bajas_residente SET reactivada_en = @OccurredAt, reactivada_por_cuenta_id = @AccountId WHERE id = @DischargeId;

                {InsertAudit}
                """, new
            {
                p.ResidentId, p.CenterId, p.EpisodeId, discharge.DischargeId, discharge.InternalReference, UnitId = input.UnitId.Value,
                location.BuildingId, location.FloorId, location.RoomId, location.PlaceId,
                AccountId = input.AccountId.Value, OccurredAt = occurredAt, Action = "RESIDENT_REACTIVATE",
            }, transaction, cancellationToken: ct));
            transaction.Commit();
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            transaction.Rollback();
            throw error.Message.Contains("UX_rli_place_active", StringComparison.Ordinal)
                ? new DomainValidationException("PLACE_OCCUPIED")
                : new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    public async Task<int> SuspendAsync(SuspendResidentInput input, CancellationToken ct = default)
    {
        var target = input.Target;
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var p = new { ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value };
            await LockResidentAsync(connection, transaction, p.ResidentId, p.CenterId, "ACTIVE", ct);
            // Un reenvío: los episodios que cerró esta suspensión son los suyos de sistema con su misma hora (TR_ea_transition_guard lo exige, script 0142).
            // Se mira con la ficha ya bloqueada: dos envíos a la vez se esperan, y el segundo encuentra la suspensión del primero en vez de chocar con ella
            // y decir que ya estaba suspendido (Orlando, 2026-12-22).
            var repeated = await connection.QuerySingleOrDefaultAsync<int?>(new CommandDefinition($"""
                SELECT (SELECT COUNT(*) FROM dbo.eventos_asistenciales closed WITH (FORCESEEK)
                         WHERE closed.residente_id = suspension.residente_id AND closed.centro_id = suspension.centro_id
                           AND closed.estado_codigo = 'CERRADO' AND {ClosedBySuspensionCondition("closed", "suspension")})
                  FROM dbo.suspensiones_residente suspension
                 WHERE suspension.id = @SuspensionId AND suspension.residente_id = @ResidentId AND suspension.centro_id = @CenterId
                """, new { SuspensionId = input.OperationId, p.ResidentId, p.CenterId }, transaction, cancellationToken: ct));
            if (repeated is { } closedBefore)
            {
                return closedBefore;
            }

            // CJ (2026-12-17): no se suspende con la derivación a Urgencias sin terminar, y esta nace siempre de un protocolo urgente, que solo termina
            // al cerrar el episodio. Tampoco después de la vuelta: ese episodio lo cierra una persona (Orlando, 2027-01-02; script 0147). Activarlo no bloquea la ficha del residente: UPDLOCK sobre todos los episodios abiertos hace esperar a una o a otro.
            // Se bloquean por su clave (PK_ea), como los bloquea cualquier escritura de un episodio: primero la fila y luego sus índices. Buscados y
            // bloqueados por IX_ea_residente, la suspensión, que además los cierra (0142), y la activación se bloqueaban en orden contrario y una de las dos
            // fallaba (interbloqueo). Ningún episodio nuevo se cuela entre las dos lecturas: registrarlo bloquea antes la ficha (ResidentRegistrationLock).
            var open = (await connection.QueryAsync<Guid>(new CommandDefinition(
                "SELECT id FROM dbo.eventos_asistenciales WITH (FORCESEEK) WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado_codigo <> 'CERRADO'",
                p, transaction, cancellationToken: ct))).ToList();
            if (open.Count > 0 && await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                    SELECT COUNT(CASE WHEN estado_codigo IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO') OR d.evento_id IS NOT NULL THEN 1 END)
                      FROM dbo.eventos_asistenciales ea WITH (UPDLOCK, ROWLOCK, FORCESEEK)
                      LEFT JOIN dbo.informes_derivacion d ON d.evento_id = ea.id
                     WHERE ea.id IN @Open
                    """, new { Open = open }, transaction, cancellationToken: ct)) > 0)
            {
                throw new DomainValidationException("RESIDENT_SUSPEND_UNFINISHED_REFERRAL");
            }

            // CJ (2026-12-19, 2.1) y Orlando (2026-12-20, opción C): la suspensión cierra sola los demás episodios abiertos, como el fallecimiento, sin
            // valoración y sin comunicado a la familia, a la hora de la suspensión y con la cuenta que suspende (script 0142: TR_ea_transition_guard solo lo
            // admite con esta suspensión guardada en la misma transacción). Una fila de auditoría sin texto por episodio; las indicaciones, los seguimientos y
            // la valoración a medias se quedan como estaban dentro del episodio. Sus filas ya están bloqueadas (arriba): quien escriba en uno espera sin tener nada
            // que esto necesite.
            var closed = await connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
                INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, nota, iniciada_por_cuenta_id, iniciada_en)
                VALUES (@SuspensionId, @ResidentId, @CenterId, @UnitId, @Note, @AccountId, @OccurredAt);

                {InsertAudit}

                DECLARE @Closed TABLE (id UNIQUEIDENTIFIER NOT NULL, unidad_id UNIQUEIDENTIFIER NOT NULL);
                UPDATE episode
                   SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @AccountId, cerrado_en = @OccurredAt,
                       comunicacion_familiar_codigo = 'NO_COMUNICAR', cierre_sistema_codigo = 'SUSPENSION'
                OUTPUT inserted.id, inserted.unidad_id INTO @Closed
                  FROM dbo.eventos_asistenciales episode WITH (FORCESEEK)
                 WHERE episode.residente_id = @ResidentId AND episode.centro_id = @CenterId AND episode.estado_codigo <> 'CERRADO';

                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                SELECT NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, closed.unidad_id, @ResidentId, 'CLINICAL_EVENT', closed.id,
                       'CLINICAL_EVENT_CLOSE_SUSPENSION', @OccurredAt
                  FROM @Closed closed;

                SELECT COUNT(*) FROM @Closed;
                """, new
            {
                SuspensionId = input.OperationId, p.ResidentId, p.CenterId, UnitId = target.UnitId.Value, input.Note,
                AccountId = target.AccountId.Value, OccurredAt = DateTimeOffset.UtcNow, Action = "RESIDENT_SUSPEND",
            }, transaction, cancellationToken: ct));
            transaction.Commit();
            return closed;
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            // UX_spr_open: ya tiene una suspensión abierta.
            transaction.Rollback();
            throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    public async Task<int> ResumeAsync(AdministrativeResidentTarget target, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var p = new { ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value };
        await LockResidentAsync(connection, transaction, p.ResidentId, p.CenterId, "ACTIVE", ct);
        var open = await connection.QuerySingleOrDefaultAsync<OpenSuspensionRow>(new CommandDefinition($"""
            SELECT suspension.iniciada_en AS Since,
                   (SELECT COUNT(*) FROM dbo.eventos_asistenciales closed WITH (FORCESEEK)
                     WHERE closed.residente_id = suspension.residente_id AND closed.centro_id = suspension.centro_id
                       AND closed.estado_codigo = 'CERRADO' AND {ClosedBySuspensionCondition("closed", "suspension")}) AS EventsClosed
              FROM dbo.suspensiones_residente suspension WITH (UPDLOCK, ROWLOCK, FORCESEEK)
             WHERE suspension.residente_id = @ResidentId AND suspension.centro_id = @CenterId AND suspension.finalizada_en IS NULL
            """, p, transaction, cancellationToken: ct)) ?? throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        var since = open.Since;
        await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE suspension SET finalizada_en = @OccurredAt, finalizada_por_cuenta_id = @AccountId
              FROM dbo.suspensiones_residente suspension WITH (FORCESEEK)
             WHERE residente_id = @ResidentId AND centro_id = @CenterId AND finalizada_en IS NULL;

            {InsertAudit}
            """, new
        {
            p.ResidentId, p.CenterId, UnitId = target.UnitId.Value, AccountId = target.AccountId.Value,
            OccurredAt = AfterAll(DateTimeOffset.UtcNow, since), Action = "RESIDENT_RESUME",
        }, transaction, cancellationToken: ct));
        transaction.Commit();
        return open.EventsClosed;
    }

    /// <summary>Los episodios que cerró una suspensión (script 0142): su cierre de sistema lleva la hora de la suspensión, porque TR_ea_transition_guard lo exige.
    /// Con los alias del episodio y de la suspensión.</summary>
    internal static string ClosedBySuspensionCondition(string episode, string suspension) =>
        $"{episode}.cierre_sistema_codigo = 'SUSPENSION' AND {episode}.cerrado_en = {suspension}.iniciada_en";

    private sealed record OpenSuspensionRow(DateTime Since, int EventsClosed);

    public async Task NotifyDischargeAsync(AdministrativeResidentTarget target, Guid operationId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var p = new { ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value, NoticeId = operationId };
            if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(*) FROM dbo.avisos_baja WHERE id = @NoticeId AND residente_id = @ResidentId AND centro_id = @CenterId",
                    p, transaction, cancellationToken: ct)) > 0)
            {
                return;
            }

            await LockResidentAsync(connection, transaction, p.ResidentId, p.CenterId, "ACTIVE", ct);
            var state = await connection.QuerySingleAsync<NoticePreconditionRow>(new CommandDefinition("""
                SELECT (SELECT COUNT(*) FROM dbo.eventos_asistenciales WITH (FORCESEEK)
                         WHERE residente_id = @ResidentId AND centro_id = @CenterId AND estado_codigo <> 'CERRADO') AS OpenEvents,
                       CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.suspensiones_residente WITH (FORCESEEK)
                                               WHERE residente_id = @ResidentId AND centro_id = @CenterId AND finalizada_en IS NULL)
                            THEN 1 ELSE 0 END AS BIT) AS Suspended
                """, p, transaction, cancellationToken: ct));
            if (state.OpenEvents == 0 || state.Suspended)
            {
                throw new DomainValidationException(DischargeNotice.NoticeNotApplicableCode);
            }

            var occurredAt = DateTimeOffset.UtcNow;
            var live = await connection.QuerySingleOrDefaultAsync<LiveNoticeRow>(new CommandDefinition("""
                SELECT id AS Id, avisado_en AS NotifiedAt FROM dbo.avisos_baja WITH (UPDLOCK, FORCESEEK)
                 WHERE residente_id = @ResidentId AND centro_id = @CenterId AND retirado_en IS NULL AND terminado_por_baja_id IS NULL
                """, p, transaction, cancellationToken: ct));
            if (live is not null && !DischargeNotice.IsExpired(Utc(live.NotifiedAt), occurredAt))
            {
                transaction.Commit();
                return;
            }

            await connection.ExecuteAsync(new CommandDefinition($"""
                IF @LiveId IS NOT NULL
                BEGIN
                    UPDATE dbo.avisos_baja SET retirado_por_cuenta_id = @AccountId, retirado_en = @OccurredAt WHERE id = @LiveId;
                    {InsertAudit.Replace("@Action", "'DISCHARGE_NOTICE_WITHDRAW'", StringComparison.Ordinal)}
                END;

                INSERT INTO dbo.avisos_baja (id, centro_id, residente_id, avisado_por_cuenta_id, avisado_en)
                VALUES (@NoticeId, @CenterId, @ResidentId, @AccountId, @OccurredAt);

                {InsertAudit.Replace("@Action", "'DISCHARGE_NOTICE'", StringComparison.Ordinal)}
                """, new
            {
                LiveId = live?.Id, p.NoticeId, p.ResidentId, p.CenterId, UnitId = target.UnitId.Value, AccountId = target.AccountId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
            transaction.Commit();
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            // UX_avb_vivo: otra pestaña o persona acaba de avisar.
            transaction.Rollback();
            throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    public async Task WithdrawDischargeNoticeAsync(AdministrativeResidentTarget target, Guid noticeId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        // La tabla tiene un disparador INSTEAD OF (TR_avb_guard): se comprueba antes, con bloqueo, que el aviso sigue vivo, en vez de fiarse de las filas afectadas.
        // Si el indicado ya no está vivo pero hay otro (otra pestaña volvió a avisar), es un conflicto: decir «retirado» sería falso.
        var otherLive = await connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            IF EXISTS (SELECT 1 FROM dbo.avisos_baja WITH (UPDLOCK, ROWLOCK)
                        WHERE id = @NoticeId AND residente_id = @ResidentId AND centro_id = @CenterId AND retirado_en IS NULL AND terminado_por_baja_id IS NULL)
            BEGIN
                UPDATE dbo.avisos_baja SET retirado_por_cuenta_id = @AccountId, retirado_en = @OccurredAt WHERE id = @NoticeId;
                {InsertAudit.Replace("@Action", "'DISCHARGE_NOTICE_WITHDRAW'", StringComparison.Ordinal)}
                SELECT CAST(0 AS BIT);
            END
            ELSE
                SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.avisos_baja WITH (FORCESEEK)
                                               WHERE residente_id = @ResidentId AND centro_id = @CenterId AND retirado_en IS NULL AND terminado_por_baja_id IS NULL)
                            THEN 1 ELSE 0 END AS BIT);
            """, new
        {
            NoticeId = noticeId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value, UnitId = target.UnitId.Value,
            AccountId = target.AccountId.Value, OccurredAt = DateTimeOffset.UtcNow,
        }, transaction, cancellationToken: ct));
        transaction.Commit();
        if (otherLive)
        {
            throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    /// <summary>Bloquea al residente y exige el estado esperado; si no, RESIDENT_STATUS_CONFLICT.</summary>
    private static async Task LockResidentAsync(
        SqlConnection connection, SqlTransaction transaction, Guid residentId, Guid centerId, string expectedState, CancellationToken ct)
    {
        var state = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT estado FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @residentId AND centro_id = @centerId",
            new { residentId, centerId }, transaction, cancellationToken: ct));
        if (state != expectedState)
        {
            throw new DomainValidationException("RESIDENT_STATUS_CONFLICT");
        }
    }

    /// <summary>Ahora, o un milisegundo después del más reciente de los instantes dados si el reloj va por detrás (las restricciones de
    /// las tablas exigen que un cierre sea posterior a su inicio).</summary>
    private static DateTimeOffset AfterAll(DateTimeOffset now, params DateTime[] earlier)
    {
        var latest = earlier.Select(d => new DateTimeOffset(DateTime.SpecifyKind(d, DateTimeKind.Utc))).Max();
        return now <= latest ? latest.AddMilliseconds(1) : now;
    }

    private sealed record CurrentLocationRow(Guid IntervalId, Guid EpisodeId, Guid UnitId, DateTime Since);

    private sealed record AppointmentCascadeRow(int Cancelled, int Closed);

    private sealed record NoticePreconditionRow(int OpenEvents, bool Suspended);

    private sealed record LiveNoticeRow(Guid Id, DateTime NotifiedAt);

    private sealed record OpenDischargeRow(Guid DischargeId, DateTime DischargedAt, string? InternalReference);
}
