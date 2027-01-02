using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149). Cada escritura bloquea el episodio, comprueba su revisión, añade sus filas y avanza la revisión en 1, en ese
/// orden: TR_ea_transition_guard solo deja salir del protocolo urgente, o volver a él, si la fila que lo explica ya está guardada en la misma transacción.
/// </summary>
public sealed class SqlEmergencyReturnRepository(SqlConnectionFactory connections) : IEmergencyReturnRepository
{
    private const string Closed = "CERRADO";
    private const string WrongResident = "RESIDENTE_EQUIVOCADO";

    public Task<int> RegisterAsync(EmergencyReturnWrite write, EmergencyReturn content, ReturnAssessment? assessment, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            content.RequireArrivalWithin(w.SignedAt, w.OccurredAt);
            await w.RequireMarkedTestsNotAfterAsync(content.ArrivedAt);
            if (await w.HasLiveReturnAsync())
            {
                throw NotApplicable();
            }
            await w.InsertReturnAsync(content);
            if (assessment is not null)
            {
                await w.InsertAssessmentAsync(assessment);
            }
            return w.Status switch
            {
                "PROTOCOLO_URGENTE" => "EN_VALORACION",
                "PROTOCOLO_URGENTE_MEDICO" => "EN_VALORACION_MEDICA",
                var status => status,
            };
        }, ct);

    public Task<int> CorrectAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturn content, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            content.RequireArrivalWithin(w.SignedAt, w.OccurredAt);
            await w.RequireMarkedTestsNotAfterAsync(content.ArrivedAt);
            await w.InsertReturnAsync(content, recordId, (await w.LastAsync("dbo.vueltas_urgencias", recordId)).Number + 1);
            return w.Status;
        }, ct);

    public Task<int> VoidAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturnAmendmentReason reason, bool includeRest, CancellationToken ct = default) =>
        WriteAsync(write, reason, async w =>
        {
            if (await w.VoidChainAsync("dbo.vueltas_urgencias", "EMERGENCY_RETURN", "EMERGENCY_RETURN_VOID", recordId, reason))
            {
                // Ya estaba anulada por otro motivo: solo deja de verse su texto. El episodio siguió su curso entonces, y puede tener ya otra vuelta.
                return w.Status;
            }
            // Por residente equivocado se anulan también los que ya lo estaban por otro motivo: su texto todavía se veía.
            var withVoided = includeRest && reason == EmergencyReturnAmendmentReason.ResidenteEquivocado;
            var assessments = await w.AssessmentsAsync(withVoided);
            var pendings = await w.PendingsAsync(withVoided);
            var marks = await w.LiveHospitalMarksAsync();
            if (includeRest)
            {
                foreach (var indication in marks)
                {
                    await w.VoidHospitalMarkAsync(indication);
                }
                foreach (var assessment in assessments)
                {
                    await w.VoidChainAsync("dbo.vueltas_urgencias_valoraciones", "RETURN_ASSESSMENT", "RETURN_ASSESSMENT_VOID", assessment, reason);
                }
                foreach (var pending in pendings)
                {
                    await w.ClosePendingAsync(pending, ReturnPendingOutcome.Anulado, reason, null);
                }
            }
            // Nadie ha hecho nada después: el episodio sigue donde lo dejó el registro de la vuelta y no queda nada anotado. Entonces regresa al protocolo urgente, con
            // su aviso de la derivación sin cerrar. Si no, se queda donde está y se puede volver a registrar la vuelta. Una llamada a la familia o una indicación
            // cumplida aquí no cuentan: no dependen de que haya vuelto y siguen valiendo en el protocolo. Una dada por hecha en el hospital, sí, y un episodio nuevo
            // registrado desde este, siempre: ese no se anula.
            return !await w.HasLinkedEventAsync() && (includeRest || (assessments.Count == 0 && pendings.Count == 0 && marks.Count == 0))
                ? (w.ProtocolProfile, w.Status) switch
                {
                    ("ENFERMERIA", "EN_VALORACION") => "PROTOCOLO_URGENTE",
                    ("MEDICINA", "EN_VALORACION_MEDICA") => "PROTOCOLO_URGENTE_MEDICO",
                    _ => w.Status,
                }
                : w.Status;
        }, ct);

    public Task<int> AddAssessmentAsync(EmergencyReturnWrite write, ReturnAssessment content, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            await w.RequireLiveReturnAsync();
            await w.InsertAssessmentAsync(content);
            return w.Status;
        }, ct);

    public Task<int> CorrectAssessmentAsync(EmergencyReturnWrite write, Guid recordId, ReturnAssessment content, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            var last = await w.LastAsync("dbo.vueltas_urgencias_valoraciones", recordId);
            if (last.AccountId != write.AccountId.Value)
            {
                throw new DomainValidationException("RETURN_ASSESSMENT_ONLY_AUTHOR");
            }
            await w.InsertAssessmentAsync(content, recordId, last.Number + 1);
            return w.Status;
        }, ct);

    public Task<int> VoidAssessmentAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturnAmendmentReason reason, CancellationToken ct = default) =>
        WriteAsync(write, reason, async w =>
        {
            await w.VoidChainAsync("dbo.vueltas_urgencias_valoraciones", "RETURN_ASSESSMENT", "RETURN_ASSESSMENT_VOID", recordId, reason);
            return w.Status;
        }, ct);

    public Task<int> AddPendingAsync(EmergencyReturnWrite write, ReturnPendingItem item, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            await w.RequireLiveReturnAsync();
            if (item.Responsible == SystemProfile.Medicina && !w.MedicineSeesEvent)
            {
                throw new DomainValidationException("RETURN_PENDING_NEEDS_ESCALATION");
            }
            await w.InsertPendingAsync(item);
            return w.Status;
        }, ct);

    public Task<int> ResolvePendingAsync(EmergencyReturnWrite write, Guid pendingId, ReturnPendingResult result, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            await w.ClosePendingAsync(pendingId, result.Outcome, null, result.Note);
            return w.Status;
        }, ct);

    public Task<int> VoidPendingAsync(EmergencyReturnWrite write, Guid pendingId, EmergencyReturnAmendmentReason reason, CancellationToken ct = default) =>
        WriteAsync(write, reason, async w =>
        {
            await w.ClosePendingAsync(pendingId, ReturnPendingOutcome.Anulado, reason, null);
            return w.Status;
        }, ct);

    public Task<int> MarkDoneInHospitalAsync(EmergencyReturnWrite write, Guid indicationId, HospitalTest content, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            content.RequireDateWithin(w.SignedAt, await w.LiveArrivalAsync() ?? throw NotApplicable());
            await w.MarkDoneInHospitalAsync(indicationId, content);
            return w.Status;
        }, ct);

    public Task<int> VoidHospitalMarkAsync(EmergencyReturnWrite write, Guid indicationId, CancellationToken ct = default) =>
        WriteAsync(write, null, async w =>
        {
            await w.VoidHospitalMarkAsync(indicationId);
            return w.Status;
        }, ct, alsoClosed: true);

    public async Task<EmergencyReturnNotices> ListNoticesAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var parameters = new { ProfileScopeId = profileScopeId, CenterId = centerId.Value };

        // La última anotación de la vuelta vigente es de Enfermería (una corrección suya vuelve a encender el aviso) y Medicina, que lleva el episodio, no ha escrito
        // nada después. Las vueltas anuladas no cuentan: una se puede marcar como de otro residente cuando ya hay otra vigente.
        var unreviewed = await connection.QueryAsync<UnreviewedRow>(new CommandDefinition($"""
            WITH scoped AS (
                SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName, unit.nombre_visible AS UnitName
                {SqlChangeInboxDirectory.ScopedEventsFrom}
                   AND ea.estado_codigo IN ('EN_VALORACION_MEDICA', 'CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO')
                   AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu WHERE vu.evento_id = ea.id)
            )
            SELECT s.EventId, s.ResidentId, s.ResidentDisplayName, s.UnitName, v.llegada_en AS ArrivedAt
              FROM scoped s
             CROSS APPLY (SELECT TOP (1) vu.perfil_codigo, vu.llegada_en, vu.registrado_en
                            FROM dbo.vueltas_urgencias vu
                           WHERE vu.evento_id = s.EventId
                             AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = vu.registro_id AND x.accion_codigo = 'ANULACION')
                           ORDER BY vu.numero DESC) v
             WHERE v.perfil_codigo = 'ENFERMERIA'
               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_valoraciones a
                                WHERE a.evento_id = s.EventId AND a.perfil_codigo = 'MEDICINA' AND a.accion_codigo <> 'ANULACION' AND a.registrado_en > v.registrado_en
                                  AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_valoraciones x WHERE x.registro_id = a.registro_id AND x.accion_codigo = 'ANULACION'))
               AND NOT EXISTS (SELECT 1 FROM dbo.valoraciones_medicas_versiones m WHERE m.evento_id = s.EventId AND m.guardado_en > v.registrado_en)
               AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_medicas i WHERE i.evento_id = s.EventId AND i.emitida_en > v.registrado_en)
               AND NOT EXISTS (SELECT 1 FROM dbo.seguimientos_medicos f
                                WHERE f.evento_id = s.EventId
                                  AND (f.iniciado_en > v.registrado_en
                                       OR EXISTS (SELECT 1 FROM dbo.seguimiento_medico_acciones fa WHERE fa.seguimiento_id = f.id AND fa.registrado_en > v.registrado_en)))
             ORDER BY v.llegada_en ASC
            """, parameters, cancellationToken: ct));

        var pendings = await connection.QueryAsync<PendingRow>(new CommandDefinition($"""
            WITH scoped AS (
                SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName, unit.nombre_visible AS UnitName,
                       profile.perfil_codigo AS ProfileCode
                {SqlChangeInboxDirectory.ScopedEventsFrom}
                   AND ea.estado_codigo <> 'CERRADO'
                   AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes p WHERE p.evento_id = ea.id)
            )
            SELECT s.EventId, s.ResidentId, s.ResidentDisplayName, s.UnitName, p.fecha_prevista AS DueDate, p.hora_prevista AS DueTime
              FROM scoped s
              JOIN dbo.vueltas_urgencias_pendientes p ON p.evento_id = s.EventId AND p.perfil_responsable_codigo = s.ProfileCode
             WHERE NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos r WHERE r.pendiente_id = p.id)
             ORDER BY p.fecha_prevista ASC, ISNULL(p.hora_prevista, '23:59:59') ASC, p.registrado_en ASC
            """, parameters, cancellationToken: ct));

        return new EmergencyReturnNotices(
            [.. unreviewed.Select(r => new UnreviewedReturn(
                r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, new DateTimeOffset(r.ArrivedAt, TimeSpan.Zero)))],
            [.. pendings.Select(r => new OpenReturnPending(
                r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, DateOnly.FromDateTime(r.DueDate),
                r.DueTime is { } time ? TimeOnly.FromTimeSpan(time) : null))]);
    }

    private static DomainValidationException NotApplicable() => new("EMERGENCY_RETURN_NOT_APPLICABLE");

    private static DomainValidationException MarkNotApplicable() => new("HOSPITAL_MARK_NOT_APPLICABLE");

    /// <summary>voidReason es el motivo si se está anulando: por residente equivocado se puede también con el episodio cerrado (alsoClosed, lo mismo sin motivo), y entonces el
    /// episodio no cambia. apply escribe y devuelve el estado en que queda el episodio.</summary>
    private async Task<int> WriteAsync(
        EmergencyReturnWrite write, EmergencyReturnAmendmentReason? voidReason, Func<Writing, Task<string>> apply, CancellationToken ct, bool alsoClosed = false)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);

        var row = await connection.QuerySingleOrDefaultAsync<EventRow>(new CommandDefinition("""
            SELECT ea.estado_codigo AS StatusCode, ea.revision AS Revision,
                   (SELECT d.firmado_en FROM dbo.informes_derivacion d WITH (FORCESEEK) WHERE d.evento_id = ea.id) AS SignedAt,
                   (SELECT p.perfil_codigo FROM dbo.protocolos_urgentes p WITH (FORCESEEK) WHERE p.evento_id = ea.id) AS ProtocolProfileCode,
                   CAST(CASE WHEN ea.origen_codigo = 'EVENTO_MEDICINA' OR EXISTS (SELECT 1 FROM dbo.escalados_medicina e WHERE e.evento_id = ea.id)
                        THEN 1 ELSE 0 END AS BIT) AS MedicineSeesEvent
              FROM dbo.eventos_asistenciales ea WITH (UPDLOCK, HOLDLOCK)
             WHERE ea.id = @EventId AND ea.centro_id = @CenterId
            """, new { write.EventId, CenterId = write.CenterId.Value }, transaction, cancellationToken: ct));
        if (row is null || row.Revision != write.ExpectedRevision
            || (row.StatusCode == Closed && !alsoClosed && voidReason != EmergencyReturnAmendmentReason.ResidenteEquivocado))
        {
            throw await ClinicalEventConflict.ExplainAsync(connection, transaction, write.EventId, ct);
        }
        if (row.SignedAt is not { } signedAt)
        {
            throw new DomainValidationException("REFERRAL_REPORT_REQUIRED");
        }

        var writing = new Writing(connection, transaction, write, row, new DateTimeOffset(signedAt, TimeSpan.Zero), DateTimeOffset.UtcNow, ct);
        var status = await apply(writing);
        if (row.StatusCode != Closed)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.eventos_asistenciales SET estado_codigo = @Status, revision = revision + 1
                 WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision
                """, new { Status = status, write.EventId, CenterId = write.CenterId.Value, write.ExpectedRevision }, transaction, cancellationToken: ct));
        }

        var revision = row.Revision;
        foreach (var (resourceType, resourceId, actionCode) in writing.Audits)
        {
            revision = await ClinicalEventAudit.RecordAsync(connection, transaction, write.AccountId, write.Profile.ToCode(), write.CenterId,
                write.EventId, resourceType, resourceId, actionCode, writing.OccurredAt, ct);
        }
        transaction.Commit();
        return revision;
    }

    /// <summary>Una escritura en curso, con el episodio ya bloqueado. Los nombres de tabla son valores fijos del código, nunca entrada del usuario.</summary>
    private sealed class Writing(
        SqlConnection connection, SqlTransaction transaction, EmergencyReturnWrite write, EventRow row, DateTimeOffset signedAt, DateTimeOffset occurredAt, CancellationToken ct)
    {
        public string Status => row.StatusCode;
        public string? ProtocolProfile => row.ProtocolProfileCode;
        public bool MedicineSeesEvent => row.MedicineSeesEvent;
        public DateTimeOffset SignedAt => signedAt;
        public DateTimeOffset OccurredAt => occurredAt;
        public List<(string ResourceType, Guid ResourceId, string ActionCode)> Audits { get; } = [];

        public Task<bool> HasLiveReturnAsync() => connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            $"SELECT CAST(CASE WHEN {EmergencyReturnQuery.LiveReturnExists("@EventId")} THEN 1 ELSE 0 END AS BIT)",
            new { write.EventId }, transaction, cancellationToken: ct));

        /// <summary>La hora de llegada de la vuelta vigente, con su última corrección; null si no hay ninguna.</summary>
        public async Task<DateTimeOffset?> LiveArrivalAsync()
        {
            var arrivedAt = await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition("""
                SELECT TOP (1) v.llegada_en FROM dbo.vueltas_urgencias v
                 WHERE v.evento_id = @EventId
                   AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = v.registro_id AND x.accion_codigo = 'ANULACION')
                 ORDER BY v.numero DESC
                """, new { write.EventId }, transaction, cancellationToken: ct));
            return arrivedAt is { } at ? new DateTimeOffset(at, TimeSpan.Zero) : null;
        }

        /// <summary>Al registrar o corregir la llegada: ninguna indicación puede seguir marcada como hecha en el hospital un día posterior (script 0149).</summary>
        public async Task RequireMarkedTestsNotAfterAsync(DateTimeOffset arrivedAt)
        {
            var lastDay = await connection.ExecuteScalarAsync<DateTime?>(new CommandDefinition("""
                SELECT MAX(m.fecha_prueba) FROM dbo.indicaciones_hospital m
                 WHERE m.evento_id = @EventId AND m.accion_codigo = 'REGISTRO'
                   AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital x WHERE x.indicacion_id = m.indicacion_id AND x.numero > m.numero)
                """, new { write.EventId }, transaction, cancellationToken: ct));
            if (lastDay > CenterTime.Local(arrivedAt).Date)
            {
                throw new DomainValidationException("EMERGENCY_RETURN_ARRIVAL_BEFORE_TEST");
            }
        }

        /// <summary>Si ya se ha registrado otro episodio desde este (script 0149).</summary>
        public Task<bool> HasLinkedEventAsync() => connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.episodios_enlazados WHERE evento_anterior_id = @EventId) THEN 1 ELSE 0 END AS BIT)",
            new { write.EventId }, transaction, cancellationToken: ct));

        /// <summary>Las indicaciones de este episodio cuya última anotación del hospital es una marca sin anular.</summary>
        public async Task<IReadOnlyList<Guid>> LiveHospitalMarksAsync() => [.. await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT m.indicacion_id FROM dbo.indicaciones_hospital m
             WHERE m.evento_id = @EventId AND m.accion_codigo = 'REGISTRO'
               AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital x WHERE x.indicacion_id = m.indicacion_id AND x.numero > m.numero)
            """, new { write.EventId }, transaction, cancellationToken: ct))];

        /// <summary>Primero la indicación y después la marca: TR_ih_guard exige que sea esta marca la que la dio por hecha, con la misma cuenta y hora.</summary>
        public async Task MarkDoneInHospitalAsync(Guid indicationId, HospitalTest content)
        {
            var updated = await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.indicaciones_medicas
                   SET estado_codigo = 'REALIZADA', revision = revision + 1, resuelta_por_cuenta_id = @AccountId, resuelta_en = @OccurredAt
                 WHERE id = @IndicationId AND evento_id = @EventId AND estado_codigo = 'LEIDA' AND emitida_en < @SignedAt
                """, new { AccountId = write.AccountId.Value, OccurredAt = occurredAt, IndicationId = indicationId, write.EventId, SignedAt = signedAt.UtcDateTime },
                transaction, cancellationToken: ct));
            if (updated != 1)
            {
                throw MarkNotApplicable();
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.indicaciones_hospital
                    (id, indicacion_id, numero, accion_codigo, fuente_codigo, fecha_prueba, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, i.id, (SELECT ISNULL(MAX(m.numero), 0) + 1 FROM dbo.indicaciones_hospital m WHERE m.indicacion_id = i.id), 'REGISTRO', @SourceCode, @TestDate,
                       i.evento_id, i.residente_id, i.centro_id, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.indicaciones_medicas i
                 WHERE i.id = @IndicationId
                """, new
            {
                Id = Guid.NewGuid(), SourceCode = content.Source.ToCode(), TestDate = content.Date, ProfileCode = write.Profile.ToCode(),
                AccountId = write.AccountId.Value, OccurredAt = occurredAt, IndicationId = indicationId,
            }, transaction, cancellationToken: ct));
            Audits.Add(("MEDICAL_INDICATION", indicationId, "HOSPITAL_MARK_REGISTER"));
        }

        /// <summary>Anula la marca que dio por hecha la indicación. Con el episodio abierto la devuelve a «Leída», después de guardar la anulación: TR_im_guard solo lo admite
        /// así. Cerrado, se queda como está: no se reabre nada ni queda una indicación sin cumplir (dpo-residapp, 2027-01-02, condiciones 20 y 21).</summary>
        public async Task VoidHospitalMarkAsync(Guid indicationId)
        {
            var inserted = await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.indicaciones_hospital
                    (id, indicacion_id, numero, accion_codigo, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, i.id, m.numero + 1, 'ANULACION', i.evento_id, i.residente_id, i.centro_id, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.indicaciones_medicas i
                  JOIN dbo.indicaciones_hospital m ON m.indicacion_id = i.id AND m.accion_codigo = 'REGISTRO' AND m.registrado_en = i.resuelta_en
                 WHERE i.id = @IndicationId AND i.evento_id = @EventId
                   AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital x WHERE x.indicacion_id = i.id AND x.numero > m.numero)
                """, new
            {
                Id = Guid.NewGuid(), ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, IndicationId = indicationId, write.EventId,
            }, transaction, cancellationToken: ct));
            if (inserted != 1)
            {
                throw MarkNotApplicable();
            }

            if (Status != Closed)
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.indicaciones_medicas
                       SET estado_codigo = 'LEIDA', revision = revision + 1, resuelta_por_cuenta_id = NULL, resuelta_en = NULL
                     WHERE id = @IndicationId AND estado_codigo = 'REALIZADA'
                    """, new { IndicationId = indicationId }, transaction, cancellationToken: ct));
            }
            Audits.Add(("MEDICAL_INDICATION", indicationId, "HOSPITAL_MARK_VOID"));
        }

        public async Task RequireLiveReturnAsync()
        {
            if (!await HasLiveReturnAsync())
            {
                throw NotApplicable();
            }
        }

        /// <summary>La última fila de la cadena de este episodio. Si no es suya o ya se anuló, no hay nada que cambiar, salvo que fuera por otro motivo y ahora se anule
        /// por residente equivocado (voidReason): entonces su texto tiene que dejar de verse.</summary>
        public async Task<LastRow> LastAsync(string table, Guid recordId, EmergencyReturnAmendmentReason? voidReason = null)
        {
            var last = await connection.QuerySingleOrDefaultAsync<LastRow>(new CommandDefinition($"""
                SELECT TOP (1) numero AS Number, CAST(CASE WHEN accion_codigo = 'ANULACION' THEN 1 ELSE 0 END AS BIT) AS Voided, motivo_codigo AS ReasonCode,
                       registrado_por_cuenta_id AS AccountId
                  FROM {table} WHERE registro_id = @RecordId AND evento_id = @EventId ORDER BY numero DESC
                """, new { RecordId = recordId, write.EventId }, transaction, cancellationToken: ct));
            return last is not null
                && (!last.Voided || (voidReason == EmergencyReturnAmendmentReason.ResidenteEquivocado && last.ReasonCode != WrongResident))
                ? last
                : throw NotApplicable();
        }

        public async Task InsertReturnAsync(EmergencyReturn content, Guid? recordId = null, int number = 1)
        {
            var id = Guid.NewGuid();
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.vueltas_urgencias
                    (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, llegada_en, informe_codigo, que_hacer,
                     cambios_tratamiento, controles_citas, volver_a_consultar, ubicacion_informe, perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, @RecordId, @Number, @ActionCode, @ReasonCode, ea.id, ea.residente_id, ea.centro_id, @ArrivedAt, @ReportCode, @WhatToDo,
                       @TreatmentChanges, @Checkups, @WhenToConsult, @ReportLocation, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.eventos_asistenciales ea
                 WHERE ea.id = @EventId
                """, new
            {
                Id = id, RecordId = recordId ?? id, Number = number, ActionCode = recordId is null ? "REGISTRO" : "CORRECCION",
                ReasonCode = recordId is null ? null : EmergencyReturnAmendmentReason.DatoMalAnotado.ToCode(), ArrivedAt = content.ArrivedAt.UtcDateTime,
                ReportCode = content.Report.ToCode(), content.WhatToDo, content.TreatmentChanges, content.Checkups, content.WhenToConsult, content.ReportLocation,
                ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, write.EventId,
            }, transaction, cancellationToken: ct));
            Audits.Add(("EMERGENCY_RETURN", recordId ?? id, recordId is null ? "EMERGENCY_RETURN_REGISTER" : "EMERGENCY_RETURN_CORRECT"));
        }

        public async Task InsertAssessmentAsync(ReturnAssessment content, Guid? recordId = null, int number = 1)
        {
            var id = Guid.NewGuid();
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.vueltas_urgencias_valoraciones
                    (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, estado_habitual, cambios, vigilancia,
                     perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, @RecordId, @Number, @ActionCode, @ReasonCode, ea.id, ea.residente_id, ea.centro_id, @UsualState, @Changes, @Watch,
                       @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.eventos_asistenciales ea
                 WHERE ea.id = @EventId
                """, new
            {
                Id = id, RecordId = recordId ?? id, Number = number, ActionCode = recordId is null ? "REGISTRO" : "CORRECCION",
                ReasonCode = recordId is null ? null : EmergencyReturnAmendmentReason.DatoMalAnotado.ToCode(), content.UsualState, content.Changes, content.Watch,
                ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, write.EventId,
            }, transaction, cancellationToken: ct));
            Audits.Add(("RETURN_ASSESSMENT", recordId ?? id, recordId is null ? "RETURN_ASSESSMENT_REGISTER" : "RETURN_ASSESSMENT_CORRECT"));
        }

        /// <summary>Devuelve si ya estaba anulada por otro motivo.</summary>
        public async Task<bool> VoidChainAsync(string table, string resourceType, string actionCode, Guid recordId, EmergencyReturnAmendmentReason reason)
        {
            var last = await LastAsync(table, recordId, reason);
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO {table}
                    (id, registro_id, numero, accion_codigo, motivo_codigo, evento_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, @RecordId, @Number, 'ANULACION', @ReasonCode, ea.id, ea.residente_id, ea.centro_id, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.eventos_asistenciales ea
                 WHERE ea.id = @EventId
                """, new
            {
                Id = Guid.NewGuid(), RecordId = recordId, Number = last.Number + 1, ReasonCode = reason.ToCode(),
                ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, write.EventId,
            }, transaction, cancellationToken: ct));
            Audits.Add((resourceType, recordId, actionCode));
            return last.Voided;
        }

        /// <summary>Las valoraciones sin anular; con withVoided, también las anuladas por un motivo que no es residente equivocado.</summary>
        public async Task<IReadOnlyList<Guid>> AssessmentsAsync(bool withVoided) => [.. await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT a.id FROM dbo.vueltas_urgencias_valoraciones a
             WHERE a.evento_id = @EventId AND a.accion_codigo = 'REGISTRO'
               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_valoraciones x
                                WHERE x.registro_id = a.id AND x.accion_codigo = 'ANULACION' AND (@WithVoided = 0 OR x.motivo_codigo = 'RESIDENTE_EQUIVOCADO'))
            """, new { write.EventId, WithVoided = withVoided }, transaction, cancellationToken: ct))];

        /// <summary>Los pendientes sin anular, abiertos o resueltos; withVoided, como en las valoraciones.</summary>
        public async Task<IReadOnlyList<Guid>> PendingsAsync(bool withVoided) => [.. await connection.QueryAsync<Guid>(new CommandDefinition("""
            SELECT p.id FROM dbo.vueltas_urgencias_pendientes p
             WHERE p.evento_id = @EventId
               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos r
                                WHERE r.pendiente_id = p.id AND r.resultado_codigo = 'ANULADO' AND (@WithVoided = 0 OR r.motivo_codigo = 'RESIDENTE_EQUIVOCADO'))
            """, new { write.EventId, WithVoided = withVoided }, transaction, cancellationToken: ct))];

        public async Task InsertPendingAsync(ReturnPendingItem item)
        {
            var id = Guid.NewGuid();
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.vueltas_urgencias_pendientes
                    (id, evento_id, residente_id, centro_id, que_falta, perfil_responsable_codigo, fecha_prevista, hora_prevista, perfil_codigo,
                     registrado_por_cuenta_id, registrado_en)
                SELECT @Id, ea.id, ea.residente_id, ea.centro_id, @What, @ResponsibleCode, @DueDate, @DueTime, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.eventos_asistenciales ea
                 WHERE ea.id = @EventId
                """, new
            {
                Id = id, item.What, ResponsibleCode = item.Responsible.ToCode(), item.DueDate, DueTime = item.DueTime?.ToTimeSpan(),
                ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, write.EventId,
            }, transaction, cancellationToken: ct));
            Audits.Add(("RETURN_PENDING", id, "RETURN_PENDING_OPEN"));
        }

        /// <summary>Resuelve o anula un pendiente de este episodio. Uno resuelto todavía se puede anular; uno anulado ya solo admite la de residente equivocado.</summary>
        public async Task ClosePendingAsync(Guid pendingId, ReturnPendingOutcome outcome, EmergencyReturnAmendmentReason? reason, string? note)
        {
            var voiding = outcome == ReturnPendingOutcome.Anulado;
            var blockedBy = (voiding, reason) switch
            {
                (false, _) => "",
                (true, EmergencyReturnAmendmentReason.ResidenteEquivocado) => " AND r.motivo_codigo = 'RESIDENTE_EQUIVOCADO'",
                _ => " AND r.resultado_codigo = 'ANULADO'",
            };
            var inserted = await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.vueltas_urgencias_pendientes_resueltos
                    (id, pendiente_id, evento_id, residente_id, centro_id, resultado_codigo, motivo_codigo, nota, perfil_codigo, registrado_por_cuenta_id, registrado_en)
                SELECT @Id, p.id, p.evento_id, p.residente_id, p.centro_id, @OutcomeCode, @ReasonCode, @Note, @ProfileCode, @AccountId, @OccurredAt
                  FROM dbo.vueltas_urgencias_pendientes p
                 WHERE p.id = @PendingId AND p.evento_id = @EventId
                   AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos r
                                    WHERE r.pendiente_id = p.id{blockedBy})
                """, new
            {
                Id = Guid.NewGuid(), PendingId = pendingId, OutcomeCode = outcome.ToCode(), ReasonCode = reason?.ToCode(), Note = note,
                ProfileCode = write.Profile.ToCode(), AccountId = write.AccountId.Value, OccurredAt = occurredAt, write.EventId,
            }, transaction, cancellationToken: ct));
            if (inserted != 1)
            {
                throw NotApplicable();
            }
            Audits.Add(("RETURN_PENDING", pendingId, voiding ? "RETURN_PENDING_VOID" : "RETURN_PENDING_RESOLVE"));
        }
    }

    private sealed record EventRow(string StatusCode, int Revision, DateTime? SignedAt, string? ProtocolProfileCode, bool MedicineSeesEvent);

    private sealed record LastRow(int Number, bool Voided, string? ReasonCode, Guid AccountId);

    private sealed record UnreviewedRow(Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, DateTime ArrivedAt);

    private sealed record PendingRow(Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, DateTime DueDate, TimeSpan? DueTime);
}
