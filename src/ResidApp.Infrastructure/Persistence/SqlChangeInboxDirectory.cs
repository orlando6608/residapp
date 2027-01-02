using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Traduce las bandejas ENF-02/ENF-03 y el detalle ENF-04 sobre dbo.eventos_asistenciales, que
/// reúne los cambios de Auxiliar y los eventos propios de Enfermería. Mismo predicado de ámbito "por
/// defecto o restringido" que SqlEnfermeriaResidentDirectory: solo eventos de unidades concedidas y de
/// residentes visibles para este ámbito. La observación original se lee siempre de su tabla de origen.
/// Un ámbito de Medicina ve con el mismo predicado solo los eventos escalados a Medicina (MED-02/MED-03) y
/// los eventos propios de Medicina (MED-18);
/// cada caso de uso comprueba antes el perfil del ámbito, así que ninguno de Enfermería llega aquí con uno
/// de Medicina ni al revés.</summary>
public sealed partial class SqlChangeInboxDirectory(SqlConnectionFactory connections) : IChangeInboxDirectory
{
    /// <summary>El perfil que cerró el evento, tal como consta en la auditoría del cierre (CJ, 4.2: un evento escalado puede cerrarlo
    /// Medicina o Enfermería), también por baja (script 0139) y el cierre excepcional de Dirección Clínica (script 0075). Null en un cierre del sistema
    /// (fallecimiento o suspensión, <see cref="SystemClosure"/>), que no pasa por el cierre normal: su auditoría es de Administración y no se atribuye a ningún
    /// perfil sanitario (dpo-residapp, 2026-12-22). Usa el alias <c>ea</c>.</summary>
    internal const string ClosedByProfileSql = """
        (SELECT TOP (1) cierre_auditoria.perfil_activo FROM dbo.eventos_auditoria cierre_auditoria
          WHERE cierre_auditoria.recurso_id = ea.id
            AND cierre_auditoria.accion_codigo IN ('CLINICAL_EVENT_CLOSE', 'CLINICAL_EVENT_CLOSE_DISCHARGE', 'CLINICAL_EVENT_CLOSE_EXCEPTIONAL'))
        """;

    /// <summary>Por qué cerró el sistema el evento (eventos_asistenciales.cierre_sistema_codigo, scripts 0042 y 0142); null si lo cerró una persona.</summary>
    internal static SystemClosureReason? SystemClosure(string? code) => code switch
    {
        "FALLECIMIENTO" => SystemClosureReason.Fallecimiento,
        "SUSPENSION" => SystemClosureReason.Suspension,
        _ => null,
    };

    /// <summary>Si el residente está ahora suspendido por un ingreso hospitalario. Usa el alias <c>ea</c>.</summary>
    private const string ResidentSuspendedSql = """
        CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension
                                WHERE suspension.residente_id = ea.residente_id AND suspension.centro_id = ea.centro_id
                                  AND suspension.finalizada_en IS NULL)
             THEN 1 ELSE 0 END AS BIT)
        """;

    /// <summary>Si consta la baja del residente por fallecimiento, sin reactivar. Usa el alias <c>ea</c>.</summary>
    private const string ResidentDeceasedCondition = """
        EXISTS (SELECT 1 FROM dbo.bajas_residente discharge
                 WHERE discharge.residente_id = ea.residente_id AND discharge.centro_id = ea.centro_id
                   AND discharge.motivo_codigo = 'FALLECIMIENTO' AND discharge.reactivada_en IS NULL)
        """;

    /// <summary>Si alguna cuenta activa de Medicina vería el evento escalado en su bandeja: la misma regla de ámbito que <see cref="ScopedEventsFrom"/> (la unidad del
    /// evento concedida y, si el ámbito restringe residentes, este entre ellos). Usa el alias <c>ea</c>.</summary>
    private const string MedicineCanReceiveEscalationCondition = """
        EXISTS (SELECT 1 FROM dbo.ambitos_perfil medicine
                  JOIN dbo.cuentas medicine_account ON medicine_account.id = medicine.cuenta_id AND medicine_account.estado = 'ACTIVE'
                  JOIN dbo.ambitos_perfil_unidad medicine_unit ON medicine_unit.ambito_perfil_id = medicine.id AND medicine_unit.centro_id = medicine.centro_id
                       AND medicine_unit.unidad_id = ea.unidad_id AND medicine_unit.revocado_en IS NULL
                 WHERE medicine.centro_id = ea.centro_id AND medicine.perfil_codigo = 'MEDICINA' AND medicine.estado = 'ACTIVE' AND medicine.revocado_en IS NULL
                   AND (EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente medicine_resident
                                 WHERE medicine_resident.ambito_perfil_id = medicine.id AND medicine_resident.centro_id = medicine.centro_id
                                   AND medicine_resident.residente_id = ea.residente_id AND medicine_resident.revocado_en IS NULL)
                        OR NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente medicine_restriction
                                        WHERE medicine_restriction.ambito_perfil_id = medicine.id AND medicine_restriction.centro_id = medicine.centro_id)))
        """;

    internal const string ScopedEventsFrom = """
          FROM dbo.eventos_asistenciales ea
          JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
               AND profile.perfil_codigo IN ('ENFERMERIA', 'MEDICINA') AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
          JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
               AND unit_scope.centro_id = profile.centro_id AND unit_scope.unidad_id = ea.unidad_id AND unit_scope.revocado_en IS NULL
          JOIN dbo.unidades unit ON unit.id = ea.unidad_id AND unit.centro_id = profile.centro_id
          JOIN dbo.residentes resident ON resident.id = ea.residente_id AND resident.centro_id = profile.centro_id
          LEFT JOIN dbo.ambitos_perfil_residente resident_scope ON resident_scope.ambito_perfil_id = profile.id
               AND resident_scope.centro_id = profile.centro_id AND resident_scope.residente_id = ea.residente_id
               AND resident_scope.revocado_en IS NULL
          LEFT JOIN dbo.cierres_cotidianos_residente closure ON closure.id = ea.cierre_id
          LEFT JOIN dbo.eventos_clinicos clinical ON clinical.id = ea.evento_clinico_id
          LEFT JOIN dbo.comunicaciones_familiares family ON family.evento_id = ea.id
          LEFT JOIN dbo.escalados_medicina escalation ON escalation.evento_id = ea.id
         WHERE ea.centro_id = @CenterId
           AND (profile.perfil_codigo = 'ENFERMERIA' OR escalation.id IS NOT NULL OR ea.origen_codigo = 'EVENTO_MEDICINA')
           AND (resident_scope.id IS NOT NULL OR NOT EXISTS (
               SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                WHERE restriction.ambito_perfil_id = profile.id AND restriction.centro_id = profile.centro_id))
        """;

    /// <summary>DIR-06/DIR-07: la misma forma que ScopedEventsFrom (mismos alias) para un ámbito de Dirección Clínica, que ve todos los
    /// eventos de sus unidades y residentes, sin la regla de Medicina. Solo la usan las lecturas auditadas de Dirección
    /// (ListDirection*): el resto de métodos siguen con ScopedEventsFrom y su ámbito de Enfermería o Medicina.</summary>
    internal const string DirectionScopedEventsFrom = """
          FROM dbo.eventos_asistenciales ea
          JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
               AND profile.perfil_codigo = 'DIRECCION_CLINICA' AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
          JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
               AND unit_scope.centro_id = profile.centro_id AND unit_scope.unidad_id = ea.unidad_id AND unit_scope.revocado_en IS NULL
          JOIN dbo.unidades unit ON unit.id = ea.unidad_id AND unit.centro_id = profile.centro_id
          JOIN dbo.residentes resident ON resident.id = ea.residente_id AND resident.centro_id = profile.centro_id
          LEFT JOIN dbo.ambitos_perfil_residente resident_scope ON resident_scope.ambito_perfil_id = profile.id
               AND resident_scope.centro_id = profile.centro_id AND resident_scope.residente_id = ea.residente_id
               AND resident_scope.revocado_en IS NULL
          LEFT JOIN dbo.cierres_cotidianos_residente closure ON closure.id = ea.cierre_id
          LEFT JOIN dbo.eventos_clinicos clinical ON clinical.id = ea.evento_clinico_id
          LEFT JOIN dbo.comunicaciones_familiares family ON family.evento_id = ea.id
          LEFT JOIN dbo.escalados_medicina escalation ON escalation.evento_id = ea.id
         WHERE ea.centro_id = @CenterId
           AND (resident_scope.id IS NOT NULL OR NOT EXISTS (
               SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                WHERE restriction.ambito_perfil_id = profile.id AND restriction.centro_id = profile.centro_id))
        """;

    /// <summary>Historial de un residente trasladado (0077): la misma forma que ScopedEventsFrom (mismos alias y la misma regla de Medicina y de residentes
    /// restringidos) para los episodios CERRADOS en una unidad anterior del residente, que el ámbito ya no tiene. La unión de unidad sale de dónde está el
    /// residente ahora (una unidad del ámbito) y de que haya un traslado suyo desde la unidad del episodio hecho después de cerrarse. Con requireDeclaration
    /// exige además la petición vigente (@DeclarationId: de esta cuenta, ámbito y residente, sin terminar ni caducada); sin ella solo sirve para contar lo que se
    /// podría pedir. Acaba en WHERE, así que se le pueden añadir condiciones con AND.</summary>
    internal static string TransferHistoryScopedEventsFrom(bool requireDeclaration) => $"""
          FROM dbo.eventos_asistenciales ea
          JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
               AND profile.perfil_codigo IN ('ENFERMERIA', 'MEDICINA') AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
          {(requireDeclaration ? """
          JOIN dbo.declaraciones_historial_traslado declaration ON declaration.id = @DeclarationId AND declaration.cuenta_id = profile.cuenta_id
               AND declaration.ambito_perfil_id = profile.id AND declaration.centro_id = profile.centro_id AND declaration.residente_id = ea.residente_id
               AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()
          """ : "")}
          JOIN dbo.intervalos_ubicacion_residente current_location ON current_location.residente_id = ea.residente_id
               AND current_location.centro_id = profile.centro_id AND current_location.vigente_hasta IS NULL
          JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
               AND unit_scope.centro_id = profile.centro_id AND unit_scope.unidad_id = current_location.unidad_id AND unit_scope.revocado_en IS NULL
          JOIN dbo.unidades unit ON unit.id = ea.unidad_id AND unit.centro_id = profile.centro_id
          JOIN dbo.residentes resident ON resident.id = ea.residente_id AND resident.centro_id = profile.centro_id
          LEFT JOIN dbo.ambitos_perfil_residente resident_scope ON resident_scope.ambito_perfil_id = profile.id
               AND resident_scope.centro_id = profile.centro_id AND resident_scope.residente_id = ea.residente_id
               AND resident_scope.revocado_en IS NULL
          LEFT JOIN dbo.cierres_cotidianos_residente closure ON closure.id = ea.cierre_id
          LEFT JOIN dbo.eventos_clinicos clinical ON clinical.id = ea.evento_clinico_id
          LEFT JOIN dbo.comunicaciones_familiares family ON family.evento_id = ea.id
          LEFT JOIN dbo.escalados_medicina escalation ON escalation.evento_id = ea.id
         WHERE ea.centro_id = @CenterId AND ea.estado_codigo = 'CERRADO'
           AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad own_unit
                            WHERE own_unit.ambito_perfil_id = profile.id AND own_unit.centro_id = profile.centro_id
                              AND own_unit.unidad_id = ea.unidad_id AND own_unit.revocado_en IS NULL)
           AND EXISTS (SELECT 1 FROM dbo.traslados_residente transfer
                        WHERE transfer.residente_id = ea.residente_id AND transfer.centro_id = ea.centro_id
                          AND transfer.unidad_origen_id = ea.unidad_id AND transfer.trasladado_en >= ea.cerrado_en)
           AND (profile.perfil_codigo = 'ENFERMERIA' OR escalation.id IS NOT NULL OR ea.origen_codigo = 'EVENTO_MEDICINA')
           AND (resident_scope.id IS NOT NULL OR NOT EXISTS (
               SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                WHERE restriction.ambito_perfil_id = profile.id AND restriction.centro_id = profile.centro_id))
        """;

    /// <summary>Escribe la fila de auditoría TRANSFER_HISTORY_READ de una lectura con la petición del historial tras un traslado (con su motivo), antes de que
    /// se entregue nada. Devuelve false, sin escribir, si la petición ya no vale (otra cuenta, ámbito o residente, terminada o caducada): entonces no se
    /// entrega nada de la unidad anterior. resourceId es el episodio (null: el residente entero, para el historial y la línea temporal).</summary>
    private static async Task<bool> AuditTransferHistoryReadAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, CenterId centerId, ResidentId residentId, Guid declarationId,
        string resourceType, Guid? resourceId, CancellationToken ct)
    {
        var written = await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria
                (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, justificacion, ocurrido_en, declaracion_id)
            SELECT NEWID(), declaration.cuenta_id, profile.perfil_codigo, declaration.centro_id,
                   (SELECT TOP (1) location.unidad_id FROM dbo.intervalos_ubicacion_residente location
                     WHERE location.residente_id = declaration.residente_id AND location.centro_id = declaration.centro_id AND location.vigente_hasta IS NULL),
                   declaration.residente_id, @ResourceType, ISNULL(@ResourceId, declaration.residente_id), 'TRANSFER_HISTORY_READ',
                   declaration.motivo, SYSUTCDATETIME(), declaration.id
              FROM dbo.declaraciones_historial_traslado declaration
              JOIN dbo.ambitos_perfil profile ON profile.id = declaration.ambito_perfil_id AND profile.centro_id = declaration.centro_id
                   AND profile.id = @ProfileScopeId AND profile.cuenta_id = declaration.cuenta_id AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
             WHERE declaration.id = @DeclarationId AND declaration.centro_id = @CenterId AND declaration.residente_id = @ResidentId
               AND declaration.terminada_en IS NULL AND declaration.caduca_en > SYSUTCDATETIME()
            """, new
        {
            ProfileScopeId = profileScopeId, CenterId = centerId.Value, ResidentId = residentId.Value, DeclarationId = declarationId,
            ResourceType = resourceType, ResourceId = resourceId,
        }, cancellationToken: ct));
        return written == 1;
    }

    public async Task<int> CountPreviousUnitClosedEventsAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition($"""
            SELECT COUNT(*)
            {TransferHistoryScopedEventsFrom(requireDeclaration: false)}
               AND ea.residente_id = @ResidentId
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ResidentId = residentId.Value }, cancellationToken: ct));
    }

    /// <summary>El servicio de la unidad que muestra cada fila (ADR 0020, punto 21), no el de la unidad actual de la persona.</summary>
    private static CenterServiceType? ServiceOf(string? code) => code is null ? null : EnumCode.ParseCode<CenterServiceType>(code);

    public async Task<IReadOnlyList<PendingChangeSummary>> ListAsync(
        Guid profileScopeId, CenterId centerId, DailyChangeClassification classification, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var events = (await connection.QueryAsync<EventRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.origen_codigo AS OriginCode, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                   ea.unidad_id AS UnitId, unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode,
                   COALESCE(closure.registrado_por_perfil, clinical.registrado_por_perfil) AS AuthorProfileCode,
                   ea.recibido_en AS OccurredAt, closure.motivo_prioritario_codigo AS PriorityReasonCode,
                   closure.aviso_directo_documentado AS DirectNoticeNotes, clinical.observacion AS Observation,
                   ea.estado_codigo AS StatusCode, {ReturnedFromEmergencySql} AS ReturnedFromEmergency
            {ScopedEventsFrom}
               AND ea.clasificacion_codigo = @ClassificationCode
               AND ea.estado_codigo IN ('PENDIENTE', 'EN_VALORACION')
             ORDER BY ea.recibido_en ASC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ClassificationCode = classification.ToCode() },
            cancellationToken: ct))).ToList();
        if (events.Count == 0)
        {
            return [];
        }

        // Solo los cambios de Auxiliar tienen áreas; su id de evento es el mismo que el del cierre.
        var closureIds = events.Where(e => e.OriginCode == "CAMBIO_AUXILIAR").Select(e => e.EventId).ToList();
        IEnumerable<AreaCodeRow> areaRows = closureIds.Count == 0 ? [] : await connection.QueryAsync<AreaCodeRow>(new CommandDefinition("""
            SELECT cierre_id AS ClosureId, area_codigo AS AreaCode FROM dbo.cierres_cotidianos_cambio_areas WHERE cierre_id IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@ClosureIds))
            """, new { ClosureIds = SqlIdList.Json(closureIds) }, cancellationToken: ct));
        var areasByClosureId = areaRows
            .GroupBy(a => a.ClosureId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DailyChangeAreaCode>)g.Select(a => EnumCode.ParseCode<DailyChangeAreaCode>(a.AreaCode)).ToList());

        return events.Select(e => new PendingChangeSummary(
            e.EventId, EnumCode.ParseCode<ClinicalEventOrigin>(e.OriginCode), ResidentId.From(e.ResidentId), e.ResidentDisplayName,
            UnitId.From(e.UnitId), e.UnitName, areasByClosureId.GetValueOrDefault(e.EventId, []), e.Observation,
            EnumCode.ParseCode<SystemProfile>(e.AuthorProfileCode), new DateTimeOffset(e.OccurredAt, TimeSpan.Zero),
            e.PriorityReasonCode is null ? null : EnumCode.ParseCode<DailyChangePriorityReason>(e.PriorityReasonCode),
            e.DirectNoticeNotes, EnumCode.ParseCode<ClinicalEventStatus>(e.StatusCode), ServiceOf(e.UnitServiceCode), e.ReturnedFromEmergency)).ToList();
    }

    /// <summary>«Ha vuelto de Urgencias» en las bandejas: el episodio tiene una vuelta vigente (script 0147).</summary>
    private static readonly string ReturnedFromEmergencySql = $"CAST(CASE WHEN {EmergencyReturnQuery.LiveReturnExists("ea.id")} THEN 1 ELSE 0 END AS BIT)";

    public async Task<PendingChangeDetail?> FindAsync(
        Guid profileScopeId, CenterId centerId, Guid eventId, CancellationToken ct = default, Guid? transferDeclarationId = null)
    {
        using var connection = await connections.OpenAsync(ct);

        async Task<EventDetailRow?> QueryRowAsync(string scopedEventsFrom) => await connection.QuerySingleOrDefaultAsync<EventDetailRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.origen_codigo AS OriginCode, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                   ea.unidad_id AS UnitId, unit.nombre_visible AS UnitName, ea.clasificacion_codigo AS ClassificationCode,
                   closure.temperatura_celsius AS TemperatureCelsius, clinical.observacion AS Observation,
                   clinical.datos_clinicos_pertinentes AS ClinicalData,
                   COALESCE(closure.registrado_por_perfil, clinical.registrado_por_perfil) AS AuthorProfileCode,
                   closure.motivo_prioritario_codigo AS PriorityReasonCode, closure.aviso_directo_documentado AS DirectNoticeNotes,
                   ea.recibido_en AS OccurredAt, ea.estado_codigo AS StatusCode, ea.revision AS Revision,
                   CASE WHEN ea.valoracion_iniciada_por_cuenta_id IS NULL THEN NULL
                        WHEN ea.valoracion_iniciada_por_cuenta_id = profile.cuenta_id THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END
                       AS AssessmentStartedByCurrentAccount,
                   ea.valoracion_iniciada_en AS AssessmentStartedAt,
                   CAST(CASE WHEN ea.cerrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ClosedByCurrentAccount,
                   ea.cerrado_en AS ClosedAt, ea.cierre_sistema_codigo AS SystemClosureCode, ea.comunicacion_familiar_codigo AS FamilyCommunicationDecisionCode,
                   {ClosedByProfileSql} AS ClosedByProfileCode,
                   {FamilyCommunicationSql.CurrentType} AS FamilyCommunicationTypeCode, {FamilyCommunicationSql.CurrentText} AS FamilyCommunicationText,
                   family.preparado_en AS FamilyCommunicationPreparedAt, family.publicacion_programada_en AS FamilyCommunicationScheduledAt,
                   (SELECT early.publicada_en FROM dbo.comunicaciones_familiares_publicacion_anticipada early
                     WHERE early.comunicacion_id = family.id) AS FamilyCommunicationPublishedEarlyAt, escalation.motivo AS EscalationReason,
                   CAST(CASE WHEN escalation.escalado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS EscalatedByCurrentAccount,
                   escalation.escalado_en AS EscalatedAt,
                   CASE WHEN ea.valoracion_medica_iniciada_por_cuenta_id IS NULL THEN NULL
                        WHEN ea.valoracion_medica_iniciada_por_cuenta_id = profile.cuenta_id THEN CAST(1 AS BIT) ELSE CAST(0 AS BIT) END
                       AS MedicalStartedByCurrentAccount,
                   ea.valoracion_medica_iniciada_en AS MedicalStartedAt,
                   {ResidentSuspendedSql} AS ResidentSuspended,
                   CAST(CASE WHEN {ResidentDeceasedCondition} THEN 1 ELSE 0 END AS BIT) AS ResidentDeceased,
                   (SELECT discharge_closure.motivo FROM dbo.cierres_por_baja discharge_closure WHERE discharge_closure.evento_id = ea.id) AS DischargeClosureReason,
                   CAST(CASE WHEN {MedicineCanReceiveEscalationCondition} THEN 1 ELSE 0 END AS BIT) AS MedicineCanReceiveEscalation
            {scopedEventsFrom}
               AND ea.id = @EventId
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, EventId = eventId, DeclarationId = transferDeclarationId }, cancellationToken: ct));

        var row = await QueryRowAsync(ScopedEventsFrom);
        var fromPreviousUnit = false;
        if (row is null && transferDeclarationId is { } declarationId)
        {
            // Un cerrado de la unidad anterior: solo con la petición vigente, y se audita antes de entregarlo.
            row = await QueryRowAsync(TransferHistoryScopedEventsFrom(requireDeclaration: true));
            if (row is null || !await AuditTransferHistoryReadAsync(
                    connection, profileScopeId, centerId, ResidentId.From(row.ResidentId), declarationId, "CLINICAL_EVENT", row.EventId, ct))
            {
                return null;
            }

            fromPreviousUnit = true;
        }

        if (row is null)
        {
            return null;
        }

        var areaOptionRows = await connection.QueryAsync<AreaOptionRow>(new CommandDefinition("""
            SELECT area.id AS AreaId, area.area_codigo AS AreaCode, area.texto_libre AS [FreeText], opt.opcion_codigo AS OptionCode
              FROM dbo.cierres_cotidianos_cambio_areas area
              LEFT JOIN dbo.cierres_cotidianos_cambio_area_opciones opt ON opt.area_id = area.id
             WHERE area.cierre_id = @EventId
             ORDER BY area.area_codigo, opt.opcion_codigo
            """, new { EventId = eventId }, cancellationToken: ct));
        var areas = areaOptionRows
            .GroupBy(r => (r.AreaId, r.AreaCode, r.FreeText))
            .Select(g => new PendingChangeAreaSummary(
                EnumCode.ParseCode<DailyChangeAreaCode>(g.Key.AreaCode),
                g.Where(r => r.OptionCode is not null).Select(r => EnumCode.ParseCode<DailyChangeAreaOptionCode>(r.OptionCode!)).ToList(),
                g.Key.FreeText))
            .ToList();

        var assessment = await connection.QuerySingleOrDefaultAsync<AssessmentRow>(new CommandDefinition("""
            SELECT v.hallazgos AS Findings, v.valoracion AS Assessment, v.actuaciones AS Actions, v.comunicaciones AS Communications,
                   v.resultado AS Outcome, v.temperatura_celsius AS TemperatureCelsius, v.tension_sistolica_mmhg AS SystolicMmHg,
                   v.tension_diastolica_mmhg AS DiastolicMmHg, v.frecuencia_cardiaca_lpm AS HeartRateBpm,
                   v.frecuencia_respiratoria_rpm AS RespiratoryRateRpm, v.saturacion_o2_pct AS OxygenSaturationPct,
                   v.soporte_respiratorio_codigo AS RespiratorySupportCode, v.flujo_o2_lpm AS OxygenFlowLpm, v.glucemia_mg_dl AS GlucoseMgDl,
                   v.otra_constante_nombre AS OtherName, v.otra_constante_valor AS OtherValue, v.otra_constante_unidad AS OtherUnit,
                   CAST(CASE WHEN v.actualizado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS LastUpdatedByCurrentAccount,
                   v.actualizado_en AS LastUpdatedAt
              FROM dbo.valoraciones_enfermeria v
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE v.evento_id = @EventId AND v.estado_codigo IN ('BORRADOR', 'CERRADA')
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));

        var ranges = (await connection.QueryAsync<RangeRow>(new CommandDefinition("""
            SELECT constante_codigo AS Code, minimo AS Min, maximo AS Max
              FROM dbo.rangos_referencia_constantes WHERE centro_id = @CenterId
            """, new { CenterId = centerId.Value }, cancellationToken: ct)))
            .Select(r => new VitalSignRange(EnumCode.ParseCode<VitalSignCode>(r.Code), r.Min, r.Max))
            .ToList();

        var followUp = await connection.QuerySingleOrDefaultAsync<FollowUpRow>(new CommandDefinition("""
            SELECT s.id AS Id, s.fecha_prevista AS DueDate, s.hora_prevista AS DueTime, s.criterio AS Criterion, s.indicaciones_continuidad AS ContinuityNotes,
                   CAST(CASE WHEN s.iniciado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS StartedByCurrentAccount,
                   s.iniciado_en AS StartedAt
              FROM dbo.seguimientos s
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE s.evento_id = @EventId
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));
        var followUpActions = followUp is null ? [] : (await connection.QueryAsync<FollowUpActionRow>(new CommandDefinition($"""
            SELECT a.id AS Id, a.tipo_codigo AS TypeCode, a.texto AS [Text], a.fecha_prevista AS DueDate, a.hora_prevista AS DueTime, a.criterio AS Criterion,
                   a.equipo_entrante AS IncomingTeam, a.transferencia_id AS TransferId,
                   CAST(CASE WHEN a.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount,
                   a.registrado_en AS RecordedAt
              FROM dbo.seguimiento_acciones a
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE a.seguimiento_id = @FollowUpId
             ORDER BY a.registrado_en ASC
            """, new { ProfileScopeId = profileScopeId, FollowUpId = followUp.Id }, cancellationToken: ct)))
            .Select(ToSummary)
            .ToList();

        return new PendingChangeDetail(
            row.EventId, EnumCode.ParseCode<ClinicalEventOrigin>(row.OriginCode), ResidentId.From(row.ResidentId), row.ResidentDisplayName,
            UnitId.From(row.UnitId), row.UnitName, EnumCode.ParseCode<DailyChangeClassification>(row.ClassificationCode), areas,
            row.TemperatureCelsius, row.Observation, row.ClinicalData, EnumCode.ParseCode<SystemProfile>(row.AuthorProfileCode),
            row.PriorityReasonCode is null ? null : EnumCode.ParseCode<DailyChangePriorityReason>(row.PriorityReasonCode),
            row.DirectNoticeNotes, new DateTimeOffset(row.OccurredAt, TimeSpan.Zero), EnumCode.ParseCode<ClinicalEventStatus>(row.StatusCode),
            row.Revision, row.AssessmentStartedByCurrentAccount,
            row.AssessmentStartedAt is null ? null : new DateTimeOffset(row.AssessmentStartedAt.Value, TimeSpan.Zero),
            assessment is null ? null : new NursingAssessmentDraft(
                new NursingAssessmentContent(
                    assessment.Findings, assessment.Assessment, assessment.Actions, assessment.Communications, assessment.Outcome,
                    new VitalSigns(
                        assessment.TemperatureCelsius, assessment.SystolicMmHg, assessment.DiastolicMmHg, assessment.HeartRateBpm,
                        assessment.RespiratoryRateRpm, assessment.OxygenSaturationPct,
                        assessment.RespiratorySupportCode is null ? null : EnumCode.ParseCode<RespiratorySupportCode>(assessment.RespiratorySupportCode),
                        assessment.OxygenFlowLpm, assessment.GlucoseMgDl, assessment.OtherName, assessment.OtherValue, assessment.OtherUnit)),
                assessment.LastUpdatedByCurrentAccount, new DateTimeOffset(assessment.LastUpdatedAt, TimeSpan.Zero),
                await FindAmendmentsAsync(connection, profileScopeId, eventId, medical: false, ct)),
            ranges,
            row.ClosedAt is null ? null : new ClinicalEventClosure(
                row.ClosedByCurrentAccount, new DateTimeOffset(row.ClosedAt.Value, TimeSpan.Zero),
                EnumCode.ParseCode<FamilyCommunicationDecision>(row.FamilyCommunicationDecisionCode!),
                row.FamilyCommunicationTypeCode is null ? null : new PreparedFamilyCommunication(
                    EnumCode.ParseCode<FamilyCommunicationType>(row.FamilyCommunicationTypeCode), row.FamilyCommunicationText!,
                    new DateTimeOffset(row.FamilyCommunicationPreparedAt!.Value, TimeSpan.Zero),
                    FamilyCommunicationSql.ScheduledAt(row.FamilyCommunicationPreparedAt.Value, row.FamilyCommunicationScheduledAt),
                    row.FamilyCommunicationPublishedEarlyAt is { } early ? new DateTimeOffset(early, TimeSpan.Zero) : null),
                SystemClosure(row.SystemClosureCode),
                row.ClosedByProfileCode is null ? null : EnumCode.ParseCode<SystemProfile>(row.ClosedByProfileCode),
                row.DischargeClosureReason),
            followUp is null ? null : new FollowUpDetail(
                followUp.DueDate is null ? null : DateOnly.FromDateTime(followUp.DueDate.Value), followUp.Criterion,
                followUp.ContinuityNotes, followUp.StartedByCurrentAccount, new DateTimeOffset(followUp.StartedAt, TimeSpan.Zero),
                followUpActions, TimeOf(followUp.DueTime)),
            row.EscalatedAt is null ? null : new ClinicalEventEscalation(
                row.EscalationReason!, row.EscalatedByCurrentAccount, new DateTimeOffset(row.EscalatedAt.Value, TimeSpan.Zero)),
            new MedicalDetail(
                row.MedicalStartedByCurrentAccount,
                row.MedicalStartedAt is null ? null : new DateTimeOffset(row.MedicalStartedAt.Value, TimeSpan.Zero),
                await FindMedicalAssessmentAsync(connection, profileScopeId, eventId, ct),
                (await QueryIndicationsAsync(connection, profileScopeId, "WHERE i.evento_id = @EventId", new { ProfileScopeId = profileScopeId, EventId = eventId }, ct))
                    .Select(r => r.Summary).ToList(),
                await FindMedicalFollowUpAsync(connection, profileScopeId, eventId, ct)),
            await FindUrgentProtocolAsync(connection, profileScopeId, eventId, ct),
            await FindReferralAsync(connection, profileScopeId, centerId.Value, row.ResidentId, eventId, ct),
            (await FindContextsAsync(connection, [eventId], ct)).GetValueOrDefault(eventId), fromPreviousUnit, row.ResidentSuspended, row.ResidentDeceased,
            row.MedicineCanReceiveEscalation);
    }

    public async Task<LinkedEvents> FindLinkedEventsAsync(
        Guid profileScopeId, CenterId centerId, Guid eventId, CancellationToken ct = default, Guid? transferDeclarationId = null)
    {
        using var connection = await connections.OpenAsync(ct);

        var links = (await connection.QueryAsync<LinkRow>(new CommandDefinition($"""
            WITH asked AS (
                SELECT ea.id AS EventId {ScopedEventsFrom} AND ea.id = @EventId
                UNION
                SELECT ea.id AS EventId {TransferHistoryScopedEventsFrom(requireDeclaration: true)} AND ea.id = @EventId
            )
            SELECT link.evento_anterior_id AS OtherEventId, CAST(0 AS BIT) AS Later, link.registrado_en AS LinkedAt
              FROM dbo.episodios_enlazados link JOIN asked ON asked.EventId = link.evento_id
            UNION ALL
            SELECT link.evento_id, CAST(1 AS BIT), link.registrado_en
              FROM dbo.episodios_enlazados link JOIN asked ON asked.EventId = link.evento_anterior_id
             ORDER BY LinkedAt
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, EventId = eventId, DeclarationId = transferDeclarationId }, cancellationToken: ct))).ToList();
        if (links.Count == 0)
        {
            return new LinkedEvents(null, []);
        }

        var visible = (await connection.QueryAsync<LinkedEventRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.recibido_en AS RegisteredAt, ea.estado_codigo AS StatusCode,
                   (SELECT d.firmado_en FROM dbo.informes_derivacion d WHERE d.evento_id = ea.id) AS ReferredAt,
                   (SELECT d.motivo FROM dbo.informes_derivacion d WHERE d.evento_id = ea.id) AS ReferralReason
            {ScopedEventsFrom}
               AND ea.id IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@EventIds))
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, EventIds = SqlIdList.Json([.. links.Select(l => l.OtherEventId)]) },
            cancellationToken: ct))).ToDictionary(e => e.EventId);

        // Lo que queda por hacer, solo del anterior: del nuevo se ve entrando en él.
        EmergencyReturnDetail? previousReturn = null;
        IReadOnlyList<MedicalIndicationSummary> unresolved = [];
        if (links.SingleOrDefault(l => !l.Later) is { } previous && visible.ContainsKey(previous.OtherEventId))
        {
            previousReturn = (await EmergencyReturnQuery.FindAsync(connection, profileScopeId, [previous.OtherEventId], ct)).GetValueOrDefault(previous.OtherEventId);
            unresolved = [.. (await QueryIndicationsAsync(connection, profileScopeId,
                "WHERE i.evento_id = @EventId AND i.estado_codigo IN ('PENDIENTE_LECTURA', 'LEIDA')",
                new { ProfileScopeId = profileScopeId, EventId = previous.OtherEventId }, ct)).Select(i => i.Summary)];
        }

        LinkedEvent Link(LinkRow link) => new(!visible.TryGetValue(link.OtherEventId, out var e) ? null : new LinkedEventSummary(
            e.EventId, new DateTimeOffset(e.RegisteredAt, TimeSpan.Zero), EnumCode.ParseCode<ClinicalEventStatus>(e.StatusCode),
            e.ReferredAt is { } referredAt ? new DateTimeOffset(referredAt, TimeSpan.Zero) : null, e.ReferralReason,
            link.Later ? null : previousReturn?.Current?.Current?.Content?.ArrivedAt, link.Later ? [] : unresolved,
            link.Later ? [] : [.. (previousReturn?.OpenPendings ?? []).Select(p => p.Item).OfType<ReturnPendingItem>()]));

        return new LinkedEvents(links.Where(l => !l.Later).Select(Link).SingleOrDefault(), [.. links.Where(l => l.Later).Select(Link)]);
    }

    private sealed record LinkRow(Guid OtherEventId, bool Later, DateTime LinkedAt);

    private sealed record LinkedEventRow(Guid EventId, DateTime RegisteredAt, string StatusCode, DateTime? ReferredAt, string? ReferralReason);

    public Task<IReadOnlyList<ClosedEventSummary>> ListClosedEventsAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default, Guid? transferDeclarationId = null) =>
        ListClosedEventsAsync(ScopedEventsFrom, profileScopeId, centerId, residentId, ct, transferDeclarationId);

    public Task<IReadOnlyList<ClosedEventSummary>> ListDirectionClosedEventsAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ListClosedEventsAsync(DirectionScopedEventsFrom, profileScopeId, centerId, residentId, ct);

    private async Task<IReadOnlyList<ClosedEventSummary>> ListClosedEventsAsync(
        string scopedEventsFrom, Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct,
        Guid? transferDeclarationId = null)
    {
        using var connection = await connections.OpenAsync(ct);

        async Task<List<ClosedEventRow>> QueryEventsAsync(string from) => (await connection.QueryAsync<ClosedEventRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.origen_codigo AS OriginCode, ea.clasificacion_codigo AS ClassificationCode,
                   clinical.observacion AS Observation,
                   COALESCE(closure.registrado_por_perfil, clinical.registrado_por_perfil) AS AuthorProfileCode,
                   ea.recibido_en AS OccurredAt, ea.cerrado_en AS ClosedAt,
                   CAST(CASE WHEN escalation.id IS NULL THEN 0 ELSE 1 END AS BIT) AS Escalated,
                   {ClosedByProfileSql} AS ClosedByProfileCode, ea.cierre_sistema_codigo AS SystemClosureCode
            {from}
               AND ea.residente_id = @ResidentId
               AND ea.estado_codigo = 'CERRADO'
             ORDER BY ea.cerrado_en DESC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ResidentId = residentId.Value, DeclarationId = transferDeclarationId },
            cancellationToken: ct))).ToList();

        var events = await QueryEventsAsync(scopedEventsFrom);
        var previousUnitIds = new HashSet<Guid>();
        if (transferDeclarationId is { } declarationId && await AuditTransferHistoryReadAsync(
                connection, profileScopeId, centerId, residentId, declarationId, "CLOSED_EVENTS_HISTORY", null, ct))
        {
            var previous = await QueryEventsAsync(TransferHistoryScopedEventsFrom(requireDeclaration: true));
            previousUnitIds.UnionWith(previous.Select(e => e.EventId));
            events = events.Concat(previous).OrderByDescending(e => e.ClosedAt).ToList();
        }

        if (events.Count == 0)
        {
            return [];
        }

        var areasByClosureId = await FindAuxiliarAreasAsync(
            connection, events.Where(e => e.OriginCode == "CAMBIO_AUXILIAR").Select(e => e.EventId).ToList(), ct);

        var contexts = await FindContextsAsync(connection, events.Select(e => e.EventId).ToList(), ct);

        return events.Select(e => new ClosedEventSummary(
            e.EventId, EnumCode.ParseCode<ClinicalEventOrigin>(e.OriginCode), EnumCode.ParseCode<DailyChangeClassification>(e.ClassificationCode),
            areasByClosureId.GetValueOrDefault(e.EventId, []), e.Observation, EnumCode.ParseCode<SystemProfile>(e.AuthorProfileCode),
            new DateTimeOffset(e.OccurredAt, TimeSpan.Zero), new DateTimeOffset(e.ClosedAt, TimeSpan.Zero), e.Escalated,
            contexts.GetValueOrDefault(e.EventId),
            e.ClosedByProfileCode is null ? null : EnumCode.ParseCode<SystemProfile>(e.ClosedByProfileCode),
            previousUnitIds.Contains(e.EventId), SystemClosure(e.SystemClosureCode))).ToList();
    }

    /// <summary>ENF-18/MED-20: eventos abiertos de un residente visibles para el ámbito (ScopedEventsFrom: Medicina solo
    /// ve los escalados y sus eventos propios), del más reciente al más antiguo, con su estado actual.</summary>
    public async Task<IReadOnlyList<OpenEventSummary>> ListOpenEventsAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var events = (await connection.QueryAsync<OpenEventRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.origen_codigo AS OriginCode, ea.clasificacion_codigo AS ClassificationCode,
                   clinical.observacion AS Observation,
                   COALESCE(closure.registrado_por_perfil, clinical.registrado_por_perfil) AS AuthorProfileCode,
                   ea.recibido_en AS OccurredAt, ea.estado_codigo AS StatusCode,
                   CAST(CASE WHEN escalation.id IS NULL THEN 0 ELSE 1 END AS BIT) AS Escalated
            {ScopedEventsFrom}
               AND ea.residente_id = @ResidentId
               AND ea.estado_codigo <> 'CERRADO'
             ORDER BY ea.recibido_en DESC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ResidentId = residentId.Value },
            cancellationToken: ct))).ToList();
        if (events.Count == 0)
        {
            return [];
        }

        var areasByClosureId = await FindAuxiliarAreasAsync(
            connection, events.Where(e => e.OriginCode == "CAMBIO_AUXILIAR").Select(e => e.EventId).ToList(), ct);

        return events.Select(e => new OpenEventSummary(
            e.EventId, EnumCode.ParseCode<ClinicalEventOrigin>(e.OriginCode), EnumCode.ParseCode<DailyChangeClassification>(e.ClassificationCode),
            areasByClosureId.GetValueOrDefault(e.EventId, []), e.Observation, EnumCode.ParseCode<SystemProfile>(e.AuthorProfileCode),
            new DateTimeOffset(e.OccurredAt, TimeSpan.Zero), EnumCode.ParseCode<ClinicalEventStatus>(e.StatusCode), e.Escalated)).ToList();
    }

    /// <summary>Las áreas marcadas por Auxiliar en los eventos de un cambio suyo (el evento comparte id con su cierre
    /// cotidiano).</summary>
    private static async Task<Dictionary<Guid, IReadOnlyList<DailyChangeAreaCode>>> FindAuxiliarAreasAsync(
        System.Data.IDbConnection connection, IReadOnlyList<Guid> closureIds, CancellationToken ct)
    {
        IEnumerable<AreaCodeRow> areaRows = closureIds.Count == 0 ? [] : await connection.QueryAsync<AreaCodeRow>(new CommandDefinition("""
            SELECT cierre_id AS ClosureId, area_codigo AS AreaCode FROM dbo.cierres_cotidianos_cambio_areas WHERE cierre_id IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@ClosureIds))
            """, new { ClosureIds = SqlIdList.Json(closureIds) }, cancellationToken: ct));
        return areaRows
            .GroupBy(a => a.ClosureId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<DailyChangeAreaCode>)g.Select(a => EnumCode.ParseCode<DailyChangeAreaCode>(a.AreaCode)).ToList());
    }

    private sealed record OpenEventRow(
        Guid EventId, string OriginCode, string ClassificationCode, string? Observation, string AuthorProfileCode,
        DateTime OccurredAt, string StatusCode, bool Escalated);

    /// <summary>HIS-03: la instantánea de cada evento (dbo.eventos_contexto); un evento sin fila no aparece.</summary>
    private static async Task<Dictionary<Guid, ClinicalEventContext>> FindContextsAsync(
        System.Data.IDbConnection connection, IReadOnlyList<Guid> eventIds, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<ContextRow>(new CommandDefinition("""
            SELECT ctx.evento_id AS EventId, baseline.numero_version AS BaselineVersionNumber, baseline.firmado_en AS BaselineSignedAt,
                   unit.nombre_visible AS UnitName
              FROM dbo.eventos_contexto ctx
              LEFT JOIN dbo.basales_version baseline ON baseline.id = ctx.version_basal_id
              LEFT JOIN dbo.intervalos_ubicacion_residente location ON location.id = ctx.intervalo_ubicacion_id
              LEFT JOIN dbo.unidades unit ON unit.id = location.unidad_id
             WHERE ctx.evento_id IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@EventIds))
            """, new { EventIds = SqlIdList.Json(eventIds) }, cancellationToken: ct));
        return rows.ToDictionary(r => r.EventId, r => new ClinicalEventContext(
            r.BaselineVersionNumber, r.BaselineSignedAt is null ? null : new DateTimeOffset(r.BaselineSignedAt.Value, TimeSpan.Zero),
            r.UnitName));
    }

    /// <summary>ENF-12/MED-14: el informe de derivación firmado y los intentos de llamada, de cualquiera de los
    /// dos perfiles (el PDF no se lee aquí: se descarga aparte, auditado), con el contacto urgente vigente del residente.</summary>
    private static async Task<ReferralDetail?> FindReferralAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, Guid centerId, Guid residentId, Guid eventId, CancellationToken ct)
    {
        var report = await connection.QuerySingleOrDefaultAsync<ReferralRow>(new CommandDefinition("""
            SELECT d.perfil_codigo AS ProfileCode, d.motivo AS Reason,
                   CAST(CASE WHEN d.firmado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS SignedByCurrentAccount,
                   d.firmado_en AS SignedAt, d.huella_contenido AS ContentHash, d.comunicaciones AS Communications
              FROM dbo.informes_derivacion d
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE d.evento_id = @EventId
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));
        if (report is null)
        {
            return null;
        }

        var attempts = (await connection.QueryAsync<FamilyCallAttemptRow>(new CommandDefinition("""
            SELECT c.contacto AS Contact, c.llamado_en AS CalledAt, c.resultado_codigo AS ResultCode, c.nota AS Note,
                   CAST(CASE WHEN c.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount,
                   c.registrado_en AS RecordedAt
              FROM dbo.intentos_llamada_familia c
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE c.evento_id = @EventId
             ORDER BY c.registrado_en ASC
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct)))
            .Select(r => new FamilyCallAttemptSummary(
                r.Contact, new DateTimeOffset(r.CalledAt, TimeSpan.Zero), EnumCode.ParseCode<FamilyCallResult>(r.ResultCode), r.Note,
                r.ByCurrentAccount, new DateTimeOffset(r.RecordedAt, TimeSpan.Zero)))
            .ToList();

        var emergencyContacts = await EmergencyContactQuery.FindAsync(connection, centerId, residentId, ct);
        return new ReferralDetail(
            EnumCode.ParseCode<SystemProfile>(report.ProfileCode), report.Reason, report.SignedByCurrentAccount,
            new DateTimeOffset(report.SignedAt, TimeSpan.Zero), report.ContentHash, attempts,
            emergencyContacts.Contacts, report.Communications, emergencyContacts.NoContactReason,
            (await EmergencyReturnQuery.FindAsync(connection, profileScopeId, [eventId], ct)).GetValueOrDefault(eventId, EmergencyReturnDetail.None));
    }

    private sealed record ReferralRow(
        string ProfileCode, string Reason, bool SignedByCurrentAccount, DateTime SignedAt, string ContentHash, string? Communications);

    private sealed record FamilyCallAttemptRow(
        string Contact, DateTime CalledAt, string ResultCode, string? Note, bool ByCurrentAccount, DateTime RecordedAt);

    public async Task<ResidentIdentification?> FindResidentIdentificationAsync(
        Guid profileScopeId, CenterId centerId, Guid eventId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var row = await connection.QuerySingleOrDefaultAsync<ResidentIdentificationRow>(new CommandDefinition($"""
            SELECT resident.nombre_visible AS DisplayName, resident.fecha_nacimiento AS BirthDate,
                   resident.sexo_documentado_codigo AS DocumentedSexCode,
                   (SELECT c.nombre_visible FROM dbo.centros c WHERE c.id = ea.centro_id) AS CenterName, unit.nombre_visible AS UnitName
            {ScopedEventsFrom}
               AND ea.id = @EventId
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, EventId = eventId }, cancellationToken: ct));
        return row is null ? null : new ResidentIdentification(
            row.DisplayName, DateOnly.FromDateTime(row.BirthDate), EnumCode.ParseCode<DocumentedSexCode>(row.DocumentedSexCode),
            row.CenterName, row.UnitName);
    }

    private sealed record ResidentIdentificationRow(
        string DisplayName, DateTime BirthDate, string DocumentedSexCode, string CenterName, string? UnitName);

    /// <summary>ENF-11/MED-13: el protocolo urgente del evento con sus registros, de cualquiera de los dos
    /// perfiles (el otro perfil lo ve en solo lectura).</summary>
    private static async Task<UrgentProtocolDetail?> FindUrgentProtocolAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, Guid eventId, CancellationToken ct)
    {
        var protocol = await connection.QuerySingleOrDefaultAsync<UrgentProtocolRow>(new CommandDefinition("""
            SELECT p.id AS Id, p.perfil_codigo AS ProfileCode, p.nota_activacion AS ActivationNote,
                   CAST(CASE WHEN p.activado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ActivatedByCurrentAccount,
                   p.activado_en AS ActivatedAt
              FROM dbo.protocolos_urgentes p
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE p.evento_id = @EventId
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));
        if (protocol is null)
        {
            return null;
        }

        var entries = (await connection.QueryAsync<UrgentProtocolEntryRow>(new CommandDefinition("""
            SELECT r.tipo_codigo AS TypeCode, r.texto AS [Text], r.servicio_contactado AS Service, r.contactado_en AS ContactedAt,
                   CAST(CASE WHEN r.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount,
                   r.registrado_en AS RecordedAt
              FROM dbo.protocolo_urgente_registros r
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE r.protocolo_id = @ProtocolId
             ORDER BY r.registrado_en ASC
            """, new { ProfileScopeId = profileScopeId, ProtocolId = protocol.Id }, cancellationToken: ct)))
            .Select(r => new UrgentProtocolEntrySummary(
                EnumCode.ParseCode<UrgentProtocolEntryType>(r.TypeCode), r.Text, r.Service,
                r.ContactedAt is null ? null : new DateTimeOffset(r.ContactedAt.Value, TimeSpan.Zero),
                r.ByCurrentAccount, new DateTimeOffset(r.RecordedAt, TimeSpan.Zero)))
            .ToList();

        return new UrgentProtocolDetail(
            EnumCode.ParseCode<SystemProfile>(protocol.ProfileCode), protocol.ActivationNote, protocol.ActivatedByCurrentAccount,
            new DateTimeOffset(protocol.ActivatedAt, TimeSpan.Zero), entries);
    }

    /// <summary>ENF-11/MED-13: protocolos urgentes activos del ámbito, del más antiguo al más reciente, con su
    /// último registro y, si se derivó, cuándo se firmó el informe (uno por evento, UX_id_evento). Con un ámbito de Medicina, solo los de eventos
    /// escalados (ScopedEventsFrom).</summary>
    public async Task<IReadOnlyList<UrgentProtocolSummary>> ListUrgentProtocolsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<UrgentProtocolSummaryRow>(new CommandDefinition($"""
            SELECT scoped.EventId, scoped.ResidentId, scoped.ResidentDisplayName, scoped.UnitName, scoped.UnitServiceCode, scoped.StatusCode,
                   p.activado_en AS ActivatedAt, last_entry.tipo_codigo AS LastEntryTypeCode, last_entry.registrado_en AS LastEntryAt,
                   referral.firmado_en AS ReferralSignedAt
              FROM (SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                           unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode, ea.estado_codigo AS StatusCode
                    {ScopedEventsFrom}
                       AND ea.estado_codigo IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO')) scoped
              JOIN dbo.protocolos_urgentes p ON p.evento_id = scoped.EventId
              LEFT JOIN dbo.informes_derivacion referral ON referral.evento_id = scoped.EventId
              OUTER APPLY (SELECT TOP 1 r.tipo_codigo, r.registrado_en FROM dbo.protocolo_urgente_registros r
                            WHERE r.protocolo_id = p.id ORDER BY r.registrado_en DESC) last_entry
             ORDER BY p.activado_en ASC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));

        return rows.Select(r => new UrgentProtocolSummary(
            r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, EnumCode.ParseCode<ClinicalEventStatus>(r.StatusCode),
            new DateTimeOffset(r.ActivatedAt, TimeSpan.Zero),
            r.LastEntryTypeCode is null ? null : EnumCode.ParseCode<UrgentProtocolEntryType>(r.LastEntryTypeCode),
            r.LastEntryAt is null ? null : new DateTimeOffset(r.LastEntryAt.Value, TimeSpan.Zero), ServiceOf(r.UnitServiceCode),
            r.ReferralSignedAt is null ? null : new DateTimeOffset(r.ReferralSignedAt.Value, TimeSpan.Zero))).ToList();
    }

    private sealed record UrgentProtocolRow(Guid Id, string ProfileCode, string? ActivationNote, bool ActivatedByCurrentAccount, DateTime ActivatedAt);

    private sealed record UrgentProtocolEntryRow(
        string TypeCode, string? Text, string? Service, DateTime? ContactedAt, bool ByCurrentAccount, DateTime RecordedAt);

    private sealed record UrgentProtocolSummaryRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, string StatusCode, DateTime ActivatedAt,
        string? LastEntryTypeCode, DateTime? LastEntryAt, DateTime? ReferralSignedAt);

    /// <summary>MED-10 a MED-12: el seguimiento médico del evento con todas sus acciones, igual que el de
    /// Enfermería pero con su objetivo y sin indicaciones de continuidad.</summary>
    private static async Task<MedicalFollowUpDetail?> FindMedicalFollowUpAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, Guid eventId, CancellationToken ct)
    {
        var followUp = await connection.QuerySingleOrDefaultAsync<MedicalFollowUpRow>(new CommandDefinition("""
            SELECT s.id AS Id, s.fecha_prevista AS DueDate, s.hora_prevista AS DueTime, s.criterio AS Criterion, s.objetivo AS Objective,
                   CAST(CASE WHEN s.iniciado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS StartedByCurrentAccount,
                   s.iniciado_en AS StartedAt
              FROM dbo.seguimientos_medicos s
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE s.evento_id = @EventId
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));
        if (followUp is null)
        {
            return null;
        }

        var actions = (await connection.QueryAsync<FollowUpActionRow>(new CommandDefinition($"""
            SELECT a.id AS Id, a.tipo_codigo AS TypeCode, a.texto AS [Text], a.fecha_prevista AS DueDate, a.hora_prevista AS DueTime, a.criterio AS Criterion,
                   a.equipo_entrante AS IncomingTeam, a.transferencia_id AS TransferId,
                   CAST(CASE WHEN a.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS ByCurrentAccount,
                   a.registrado_en AS RecordedAt
              FROM dbo.seguimiento_medico_acciones a
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE a.seguimiento_id = @FollowUpId
             ORDER BY a.registrado_en ASC
            """, new { ProfileScopeId = profileScopeId, FollowUpId = followUp.Id }, cancellationToken: ct)))
            .Select(ToSummary)
            .ToList();

        return new MedicalFollowUpDetail(followUp.Objective, new FollowUpDetail(
            followUp.DueDate is null ? null : DateOnly.FromDateTime(followUp.DueDate.Value), followUp.Criterion, null,
            followUp.StartedByCurrentAccount, new DateTimeOffset(followUp.StartedAt, TimeSpan.Zero), actions, TimeOf(followUp.DueTime)));
    }

    private static FollowUpActionSummary ToSummary(FollowUpActionRow a) => new(
        a.Id, EnumCode.ParseCode<FollowUpActionType>(a.TypeCode), a.Text,
        a.DueDate is null ? null : DateOnly.FromDateTime(a.DueDate.Value), a.Criterion, a.IncomingTeam, a.TransferId,
        a.ByCurrentAccount, new DateTimeOffset(a.RecordedAt, TimeSpan.Zero), TimeOf(a.DueTime));

    private static TimeOnly? TimeOf(TimeSpan? time) => time is { } value ? TimeOnly.FromTimeSpan(value) : null;

    private static async Task<MedicalAssessmentDraft?> FindMedicalAssessmentAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, Guid eventId, CancellationToken ct)
    {
        var assessment = await connection.QuerySingleOrDefaultAsync<MedicalAssessmentRow>(new CommandDefinition("""
            SELECT v.hallazgos_exploracion AS Findings, v.valoracion AS Assessment, v.actuaciones AS Actions,
                   v.temperatura_celsius AS TemperatureCelsius, v.tension_sistolica_mmhg AS SystolicMmHg,
                   v.tension_diastolica_mmhg AS DiastolicMmHg, v.frecuencia_cardiaca_lpm AS HeartRateBpm,
                   v.frecuencia_respiratoria_rpm AS RespiratoryRateRpm, v.saturacion_o2_pct AS OxygenSaturationPct,
                   v.soporte_respiratorio_codigo AS RespiratorySupportCode, v.flujo_o2_lpm AS OxygenFlowLpm, v.glucemia_mg_dl AS GlucoseMgDl,
                   v.otra_constante_nombre AS OtherName, v.otra_constante_valor AS OtherValue, v.otra_constante_unidad AS OtherUnit,
                   CAST(CASE WHEN v.actualizado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS LastUpdatedByCurrentAccount,
                   v.actualizado_en AS LastUpdatedAt
              FROM dbo.valoraciones_medicas v
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
             WHERE v.evento_id = @EventId
            """, new { ProfileScopeId = profileScopeId, EventId = eventId }, cancellationToken: ct));
        return assessment is null ? null : new MedicalAssessmentDraft(
            new MedicalAssessmentContent(
                assessment.Findings, assessment.Assessment, assessment.Actions,
                new VitalSigns(
                    assessment.TemperatureCelsius, assessment.SystolicMmHg, assessment.DiastolicMmHg, assessment.HeartRateBpm,
                    assessment.RespiratoryRateRpm, assessment.OxygenSaturationPct,
                    assessment.RespiratorySupportCode is null ? null : EnumCode.ParseCode<RespiratorySupportCode>(assessment.RespiratorySupportCode),
                    assessment.OxygenFlowLpm, assessment.GlucoseMgDl, assessment.OtherName, assessment.OtherValue, assessment.OtherUnit)),
            assessment.LastUpdatedByCurrentAccount, new DateTimeOffset(assessment.LastUpdatedAt, TimeSpan.Zero),
            await FindAmendmentsAsync(connection, profileScopeId, eventId, medical: true, ct));
    }

    public async Task<IReadOnlyList<SuspensionClosureNotice>> ListSuspensionClosuresAsync(
        Guid profileScopeId, CenterId centerId, DateTimeOffset since, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        // Sin valorar, según quien lo lee (el aviso dice «no se había llegado a valorar», y tiene que ser cierto para él): para Enfermería, lo que no había
        // empezado a valorar (un evento propio de Medicina no pasa por ella); para Medicina, un escalado que no había empezado (el suyo propio nace ya en su
        // valoración). Una suspensión que terminó con la baja no es una vuelta: su fin coincide con la hora de la baja.
        var rows = await connection.QueryAsync<SuspensionClosureRow>(new CommandDefinition($"""
            SELECT closed.ResidentId, MIN(closed.ResidentDisplayName) AS ResidentDisplayName, MIN(closed.UnitName) AS UnitName,
                   suspension.iniciada_en AS SuspendedAt, suspension.finalizada_en AS ResumedAt,
                   COUNT(DISTINCT closed.EventId) AS EventsClosed, COUNT(DISTINCT CASE WHEN closed.NeverAssessed = 1 THEN closed.EventId END) AS NeverAssessed
              FROM (SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName, unit.nombre_visible AS UnitName,
                           ea.cerrado_en AS ClosedAt,
                           CASE WHEN profile.perfil_codigo = 'ENFERMERIA' AND ea.origen_codigo <> 'EVENTO_MEDICINA' AND ea.valoracion_iniciada_en IS NULL THEN 1
                                WHEN profile.perfil_codigo = 'MEDICINA' AND escalation.id IS NOT NULL AND ea.valoracion_medica_iniciada_en IS NULL THEN 1
                                ELSE 0 END AS NeverAssessed
                    {ScopedEventsFrom}
                       AND ea.cierre_sistema_codigo = 'SUSPENSION' AND resident.estado = 'ACTIVE') closed
              JOIN dbo.suspensiones_residente suspension
                ON suspension.residente_id = closed.ResidentId AND suspension.centro_id = @CenterId AND suspension.iniciada_en = closed.ClosedAt
             WHERE (suspension.finalizada_en IS NULL AND suspension.iniciada_en > @Since)
                OR (suspension.finalizada_en > @Since
                    AND NOT EXISTS (SELECT 1 FROM dbo.bajas_residente discharge
                                     WHERE discharge.residente_id = suspension.residente_id AND discharge.centro_id = suspension.centro_id
                                       AND discharge.dada_en = suspension.finalizada_en))
             GROUP BY suspension.id, closed.ResidentId, suspension.iniciada_en, suspension.finalizada_en
             ORDER BY suspension.iniciada_en DESC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, Since = since.UtcDateTime }, cancellationToken: ct));
        return rows.Select(r => new SuspensionClosureNotice(
            ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, new DateTimeOffset(r.SuspendedAt, TimeSpan.Zero),
            r.ResumedAt is { } resumedAt ? new DateTimeOffset(resumedAt, TimeSpan.Zero) : null, r.EventsClosed, r.NeverAssessed)).ToList();
    }

    private sealed record SuspensionClosureRow(
        Guid ResidentId, string ResidentDisplayName, string UnitName, DateTime SuspendedAt, DateTime? ResumedAt, int EventsClosed, int NeverAssessed);

    /// <summary>ENF-10/MED-08: indicaciones de los eventos visibles para el ámbito (mismo predicado que las
    /// bandejas), de la más antigua a la más reciente. Las de un fallecido no salen: quedan solo dentro del episodio (CJ, 2026-12-17); tampoco las de un episodio
    /// cerrado por baja (Orlando, 2026-12-20; script 0139), ni las de uno cerrado tras derivar a Urgencias (CJ, 2026-12-19), ni las de uno que cerró la suspensión
    /// por un ingreso hospitalario (CJ, 2026-12-19, 2.1 y 2.2; Orlando, 2026-12-20; script 0142).</summary>
    public async Task<IReadOnlyList<MedicalIndicationListItem>> ListIndicationsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var scoped = (await connection.QueryAsync<IndicationEventRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                   unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode, ea.estado_codigo AS StatusCode, ea.cerrado_en AS ClosedAt,
                   {ClosedByProfileSql} AS ClosedByProfileCode,
                   {ResidentSuspendedSql} AS ResidentSuspended
            {ScopedEventsFrom}
               AND EXISTS (SELECT 1 FROM dbo.indicaciones_medicas i WHERE i.evento_id = ea.id)
               AND NOT {ResidentDeceasedCondition}
               AND ISNULL(ea.cierre_sistema_codigo, '') NOT IN ('POR_BAJA', 'SUSPENSION')
               AND NOT (ea.estado_codigo = 'CERRADO' AND EXISTS (SELECT 1 FROM dbo.informes_derivacion d WHERE d.evento_id = ea.id)
                        AND NOT {EmergencyReturnQuery.LiveReturnExists("ea.id")})
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct))).ToDictionary(e => e.EventId);
        if (scoped.Count == 0)
        {
            return [];
        }

        var indications = await QueryIndicationsAsync(connection, profileScopeId, "WHERE i.evento_id IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@EventIds))",
            new { ProfileScopeId = profileScopeId, EventIds = SqlIdList.Json(scoped.Keys) }, ct);
        return indications.Select(i =>
        {
            var e = scoped[i.EventId];
            return new MedicalIndicationListItem(
                e.EventId, ResidentId.From(e.ResidentId), e.ResidentDisplayName, e.UnitName,
                EnumCode.ParseCode<ClinicalEventStatus>(e.StatusCode),
                e.ClosedAt is null ? null : new DateTimeOffset(e.ClosedAt.Value, TimeSpan.Zero), i.Summary,
                e.ClosedByProfileCode is null ? null : EnumCode.ParseCode<SystemProfile>(e.ClosedByProfileCode), ServiceOf(e.UnitServiceCode),
                e.ResidentSuspended);
        }).ToList();
    }

    private static async Task<IReadOnlyList<(Guid EventId, MedicalIndicationSummary Summary)>> QueryIndicationsAsync(
        System.Data.IDbConnection connection, Guid profileScopeId, string where, object parameters, CancellationToken ct)
    {
        var rows = await connection.QueryAsync<IndicationRow>(new CommandDefinition($"""
            SELECT i.id AS Id, i.evento_id AS EventId, i.texto AS [Text], i.fecha_prevista AS DueDate, i.hora_prevista AS DueTime, i.criterio AS Criterion,
                   i.informacion_adicional AS AdditionalInformation,
                   CAST(CASE WHEN i.emitida_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS IssuedByCurrentAccount,
                   i.emitida_en AS IssuedAt, i.estado_codigo AS StatusCode, i.revision AS Revision, i.leida_en AS ReadAt,
                   i.resuelta_en AS ResolvedAt, i.incidencia AS Incident,
                   mark.fuente_codigo AS MarkSourceCode, mark.fecha_prueba AS MarkTestDate, mark.perfil_codigo AS MarkProfileCode, mark.registrado_en AS MarkedAt,
                   CAST(CASE WHEN mark.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS MarkedByCurrentAccount,
                   void_mark.perfil_codigo AS VoidProfileCode, void_mark.registrado_en AS VoidedAt,
                   CAST(CASE WHEN void_mark.registrado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS VoidedByCurrentAccount,
                   CAST(CASE WHEN i.estado_codigo = 'LEIDA' AND {EmergencyReturnQuery.LiveReturnExists("i.evento_id")}
                              AND EXISTS (SELECT 1 FROM dbo.informes_derivacion d WHERE d.evento_id = i.evento_id AND i.emitida_en < d.firmado_en)
                              AND EXISTS (SELECT 1 FROM dbo.eventos_asistenciales open_event WHERE open_event.id = i.evento_id AND open_event.estado_codigo <> 'CERRADO')
                        THEN 1 ELSE 0 END AS BIT) AS CanMarkDoneInHospital
              FROM dbo.indicaciones_medicas i
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId
              -- Solo la marca que dio por hecha la indicación; si se resolvió de otra forma, manda esa resolución (script 0149).
              LEFT JOIN dbo.indicaciones_hospital mark ON mark.indicacion_id = i.id AND mark.accion_codigo = 'REGISTRO' AND mark.registrado_en = i.resuelta_en
              LEFT JOIN dbo.indicaciones_hospital void_mark ON void_mark.indicacion_id = mark.indicacion_id AND void_mark.numero = mark.numero + 1
             {where}
             ORDER BY i.emitida_en ASC
            """, parameters, cancellationToken: ct));
        return rows.Select(r => (r.EventId, new MedicalIndicationSummary(
            r.Id, r.Text, r.DueDate is null ? null : DateOnly.FromDateTime(r.DueDate.Value), r.Criterion, r.AdditionalInformation,
            r.IssuedByCurrentAccount, new DateTimeOffset(r.IssuedAt, TimeSpan.Zero), EnumCode.ParseCode<MedicalIndicationStatus>(r.StatusCode),
            r.Revision, r.ReadAt is null ? null : new DateTimeOffset(r.ReadAt.Value, TimeSpan.Zero),
            r.ResolvedAt is null ? null : new DateTimeOffset(r.ResolvedAt.Value, TimeSpan.Zero), r.Incident, TimeOf(r.DueTime),
            r.MarkedAt is not { } markedAt ? null : new HospitalMark(
                new HospitalTest(EnumCode.ParseCode<HospitalTestSource>(r.MarkSourceCode!), ToDate(r.MarkTestDate)), EnumCode.ParseCode<SystemProfile>(r.MarkProfileCode!),
                r.MarkedByCurrentAccount, Utc(markedAt),
                r.VoidedAt is { } voidedAt ? new HospitalMarkVoid(EnumCode.ParseCode<SystemProfile>(r.VoidProfileCode!), r.VoidedByCurrentAccount, Utc(voidedAt)) : null),
            r.CanMarkDoneInHospital))).ToList();
    }

    private sealed record IndicationEventRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, string StatusCode, DateTime? ClosedAt,
        string? ClosedByProfileCode, bool ResidentSuspended);

    private sealed record IndicationRow(
        Guid Id, Guid EventId, string Text, DateTime? DueDate, TimeSpan? DueTime, string? Criterion, string? AdditionalInformation,
        bool IssuedByCurrentAccount, DateTime IssuedAt, string StatusCode, int Revision, DateTime? ReadAt, DateTime? ResolvedAt,
        string? Incident, string? MarkSourceCode, DateTime? MarkTestDate, string? MarkProfileCode, DateTime? MarkedAt, bool MarkedByCurrentAccount,
        string? VoidProfileCode, DateTime? VoidedAt, bool VoidedByCurrentAccount, bool CanMarkDoneInHospital);

    private sealed record MedicalAssessmentRow(
        string? Findings, string? Assessment, string? Actions,
        decimal? TemperatureCelsius, short? SystolicMmHg, short? DiastolicMmHg, short? HeartRateBpm, short? RespiratoryRateRpm,
        short? OxygenSaturationPct, string? RespiratorySupportCode, decimal? OxygenFlowLpm, short? GlucoseMgDl,
        string? OtherName, string? OtherValue, string? OtherUnit, bool LastUpdatedByCurrentAccount, DateTime LastUpdatedAt);

    /// <summary>MED-02: escalados del ámbito de Medicina, del más antiguo al más reciente, con las constantes
    /// y las actuaciones de la valoración de Enfermería (cerrada al escalar). Incluye los eventos propios de
    /// Medicina en valoración (MED-18), con su observación y la hora de su registro.</summary>
    public async Task<IReadOnlyList<EscalationSummary>> ListEscalationsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<EscalationSummaryRow>(new CommandDefinition($"""
            SELECT scoped.EventId, scoped.ResidentId, scoped.ResidentDisplayName, scoped.UnitName, scoped.UnitServiceCode, scoped.Reason, scoped.Observation,
                   scoped.ReceivedAt,
                   v.actuaciones AS Actions, v.temperatura_celsius AS TemperatureCelsius, v.tension_sistolica_mmhg AS SystolicMmHg,
                   v.tension_diastolica_mmhg AS DiastolicMmHg, v.frecuencia_cardiaca_lpm AS HeartRateBpm,
                   v.frecuencia_respiratoria_rpm AS RespiratoryRateRpm, v.saturacion_o2_pct AS OxygenSaturationPct,
                   v.soporte_respiratorio_codigo AS RespiratorySupportCode, v.flujo_o2_lpm AS OxygenFlowLpm, v.glucemia_mg_dl AS GlucoseMgDl,
                   v.otra_constante_nombre AS OtherName, v.otra_constante_valor AS OtherValue, v.otra_constante_unidad AS OtherUnit,
                   scoped.StatusCode, scoped.ReturnedFromEmergency
              FROM (SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                           unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode, escalation.motivo AS Reason,
                           CASE WHEN ea.origen_codigo = 'EVENTO_MEDICINA' THEN clinical.observacion END AS Observation,
                           COALESCE(escalation.escalado_en, ea.recibido_en) AS ReceivedAt, ea.estado_codigo AS StatusCode,
                           {ReturnedFromEmergencySql} AS ReturnedFromEmergency
                    {ScopedEventsFrom}
                       AND ea.estado_codigo IN ('ESCALADO_MEDICINA', 'EN_VALORACION_MEDICA')) scoped
              LEFT JOIN dbo.valoraciones_enfermeria v ON v.evento_id = scoped.EventId AND v.estado_codigo = 'CERRADA'
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));

        return rows.Select(r => new EscalationSummary(
            r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, r.Reason, r.Observation,
            new DateTimeOffset(r.ReceivedAt, TimeSpan.Zero),
            new VitalSigns(
                r.TemperatureCelsius, r.SystolicMmHg, r.DiastolicMmHg, r.HeartRateBpm, r.RespiratoryRateRpm, r.OxygenSaturationPct,
                r.RespiratorySupportCode is null ? null : EnumCode.ParseCode<RespiratorySupportCode>(r.RespiratorySupportCode),
                r.OxygenFlowLpm, r.GlucoseMgDl, r.OtherName, r.OtherValue, r.OtherUnit),
            r.Actions, EnumCode.ParseCode<ClinicalEventStatus>(r.StatusCode), ServiceOf(r.UnitServiceCode), r.ReturnedFromEmergency))
            .OrderBy(e => e.ReceivedAt)
            .ToList();
    }

    /// <summary>Escalados abiertos del ámbito de Enfermería (la misma regla de unidades y residentes que sus bandejas):
    /// eventos con escalado a Medicina que todavía no están cerrados, del escalado más antiguo al más reciente.</summary>
    public async Task<IReadOnlyList<OpenEscalationSummary>> ListOpenEscalationsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<OpenEscalationRow>(new CommandDefinition($"""
            SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                   unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode, escalation.motivo AS Reason, escalation.escalado_en AS EscalatedAt,
                   CAST(CASE WHEN escalation.escalado_por_cuenta_id = profile.cuenta_id THEN 1 ELSE 0 END AS BIT) AS EscalatedByCurrentAccount,
                   ea.estado_codigo AS StatusCode
            {ScopedEventsFrom}
               AND escalation.id IS NOT NULL AND ea.estado_codigo <> 'CERRADO'
             ORDER BY escalation.escalado_en
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));

        return rows.Select(r => new OpenEscalationSummary(
            r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, r.Reason,
            new DateTimeOffset(r.EscalatedAt, TimeSpan.Zero), r.EscalatedByCurrentAccount,
            EnumCode.ParseCode<ClinicalEventStatus>(r.StatusCode), ServiceOf(r.UnitServiceCode))).ToList();
    }

    private sealed record OpenEscalationRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, string Reason, DateTime EscalatedAt,
        bool EscalatedByCurrentAccount, string StatusCode);

    private sealed record EscalationSummaryRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, string? Reason, string? Observation, DateTime ReceivedAt,
        string? Actions, decimal? TemperatureCelsius, short? SystolicMmHg, short? DiastolicMmHg, short? HeartRateBpm,
        short? RespiratoryRateRpm, short? OxygenSaturationPct, string? RespiratorySupportCode, decimal? OxygenFlowLpm,
        short? GlucoseMgDl, string? OtherName, string? OtherValue, string? OtherUnit, string StatusCode, bool ReturnedFromEmergency);

    /// <summary>ENF-08: seguimientos abiertos del ámbito. El plan vigente es el de la última reprogramación,
    /// si la hay; primero los que tienen fecha (de la más próxima o vencida a la más lejana), después los que
    /// solo tienen criterio.</summary>
    public async Task<IReadOnlyList<FollowUpSummary>> ListFollowUpsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<FollowUpSummaryRow>(new CommandDefinition($"""
            SELECT scoped.EventId, scoped.ResidentId, scoped.ResidentDisplayName, scoped.UnitName, scoped.UnitServiceCode,
                   CASE WHEN reschedule.id IS NULL THEN seg.fecha_prevista ELSE reschedule.fecha_prevista END AS DueDate,
                   CASE WHEN reschedule.id IS NULL THEN seg.hora_prevista ELSE reschedule.hora_prevista END AS DueTime,
                   CASE WHEN reschedule.id IS NULL THEN seg.criterio ELSE reschedule.criterio END AS Criterion,
                   seg.iniciado_en AS StartedAt, last_action.tipo_codigo AS LastActionTypeCode, last_action.registrado_en AS LastActionAt,
                   CAST(CASE WHEN last_transfer.id IS NOT NULL AND NOT EXISTS (
                        SELECT 1 FROM dbo.seguimiento_acciones r WHERE r.transferencia_id = last_transfer.id) THEN 1 ELSE 0 END AS BIT)
                       AS TransferPending
              FROM (SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                           unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode
                    {ScopedEventsFrom}
                       AND ea.estado_codigo = 'EN_SEGUIMIENTO') scoped
              JOIN dbo.seguimientos seg ON seg.evento_id = scoped.EventId
              OUTER APPLY (SELECT TOP 1 a.id, a.fecha_prevista, a.hora_prevista, a.criterio FROM dbo.seguimiento_acciones a
                            WHERE a.seguimiento_id = seg.id AND a.tipo_codigo = 'REPROGRAMACION' ORDER BY a.registrado_en DESC) reschedule
              OUTER APPLY (SELECT TOP 1 a.tipo_codigo, a.registrado_en FROM dbo.seguimiento_acciones a
                            WHERE a.seguimiento_id = seg.id ORDER BY a.registrado_en DESC) last_action
              OUTER APPLY (SELECT TOP 1 a.id FROM dbo.seguimiento_acciones a
                            WHERE a.seguimiento_id = seg.id AND a.tipo_codigo = 'TRANSFERENCIA' ORDER BY a.registrado_en DESC) last_transfer
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));

        return rows
            .Select(r => new FollowUpSummary(
                r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName,
                r.DueDate is null ? null : DateOnly.FromDateTime(r.DueDate.Value), r.Criterion,
                new DateTimeOffset(r.StartedAt, TimeSpan.Zero),
                r.LastActionTypeCode is null ? null : EnumCode.ParseCode<FollowUpActionType>(r.LastActionTypeCode),
                r.LastActionAt is null ? null : new DateTimeOffset(r.LastActionAt.Value, TimeSpan.Zero), r.TransferPending, TimeOf(r.DueTime), ServiceOf(r.UnitServiceCode)))
            .OrderBy(f => f.DueDate is null)
            .ThenBy(f => f.DueDate)
            .ThenBy(f => f.DueTime)
            .ThenBy(f => f.StartedAt)
            .ToList();
    }

    /// <summary>DIR-11: los hitos del proceso de los eventos del ámbito de Enfermería o de Medicina (ver ProcessMilestoneQueries).</summary>
    public async Task<IReadOnlyList<MilestoneFact>> ListMilestoneFactsAsync(
        Guid profileScopeId, CenterId centerId, DateTime from, DateTime toExclusive, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await ProcessMilestoneQueries.ListAsync(
            connection, ScopedEventsFrom, profileScopeId, centerId, from, toExclusive, includeResidentName: true, ct);
    }

    /// <summary>MED-11: seguimientos médicos abiertos del ámbito, con el mismo plan vigente y el mismo orden que
    /// ListFollowUpsAsync, más el objetivo y la última decisión de continuidad (transferir o conservar).</summary>
    public async Task<IReadOnlyList<MedicalFollowUpSummary>> ListMedicalFollowUpsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<MedicalFollowUpSummaryRow>(new CommandDefinition($"""
            SELECT scoped.EventId, scoped.ResidentId, scoped.ResidentDisplayName, scoped.UnitName, scoped.UnitServiceCode, seg.objetivo AS Objective,
                   CASE WHEN reschedule.id IS NULL THEN seg.fecha_prevista ELSE reschedule.fecha_prevista END AS DueDate,
                   CASE WHEN reschedule.id IS NULL THEN seg.hora_prevista ELSE reschedule.hora_prevista END AS DueTime,
                   CASE WHEN reschedule.id IS NULL THEN seg.criterio ELSE reschedule.criterio END AS Criterion,
                   seg.iniciado_en AS StartedAt, last_action.tipo_codigo AS LastActionTypeCode, last_action.registrado_en AS LastActionAt,
                   continuity.tipo_codigo AS LastContinuityCode, continuity.equipo_entrante AS LastContinuityTeam,
                   CAST(CASE WHEN continuity.registrado_por_cuenta_id = scoped.AccountId THEN 1 ELSE 0 END AS BIT)
                       AS LastContinuityByCurrentAccount,
                   CAST(CASE WHEN last_transfer.id IS NOT NULL AND NOT EXISTS (
                        SELECT 1 FROM dbo.seguimiento_medico_acciones r WHERE r.transferencia_id = last_transfer.id) THEN 1 ELSE 0 END AS BIT)
                       AS TransferPending
              FROM (SELECT ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                           unit.nombre_visible AS UnitName, unit.tipo_de_servicio AS UnitServiceCode, profile.cuenta_id AS AccountId
                    {ScopedEventsFrom}
                       AND ea.estado_codigo = 'EN_SEGUIMIENTO_MEDICO') scoped
              JOIN dbo.seguimientos_medicos seg ON seg.evento_id = scoped.EventId
              OUTER APPLY (SELECT TOP 1 a.id, a.fecha_prevista, a.hora_prevista, a.criterio FROM dbo.seguimiento_medico_acciones a
                            WHERE a.seguimiento_id = seg.id AND a.tipo_codigo = 'REPROGRAMACION' ORDER BY a.registrado_en DESC) reschedule
              OUTER APPLY (SELECT TOP 1 a.tipo_codigo, a.registrado_en FROM dbo.seguimiento_medico_acciones a
                            WHERE a.seguimiento_id = seg.id ORDER BY a.registrado_en DESC) last_action
              OUTER APPLY (SELECT TOP 1 a.tipo_codigo, a.equipo_entrante, a.registrado_por_cuenta_id FROM dbo.seguimiento_medico_acciones a
                            WHERE a.seguimiento_id = seg.id AND a.tipo_codigo IN ('TRANSFERENCIA', 'CONSERVACION')
                            ORDER BY a.registrado_en DESC) continuity
              OUTER APPLY (SELECT TOP 1 a.id FROM dbo.seguimiento_medico_acciones a
                            WHERE a.seguimiento_id = seg.id AND a.tipo_codigo = 'TRANSFERENCIA' ORDER BY a.registrado_en DESC) last_transfer
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));

        return rows
            .Select(r => new MedicalFollowUpSummary(
                r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, r.Objective,
                r.DueDate is null ? null : DateOnly.FromDateTime(r.DueDate.Value), r.Criterion,
                new DateTimeOffset(r.StartedAt, TimeSpan.Zero),
                r.LastActionTypeCode is null ? null : EnumCode.ParseCode<FollowUpActionType>(r.LastActionTypeCode),
                r.LastActionAt is null ? null : new DateTimeOffset(r.LastActionAt.Value, TimeSpan.Zero),
                r.LastContinuityCode is null ? null : EnumCode.ParseCode<FollowUpActionType>(r.LastContinuityCode),
                r.LastContinuityTeam, r.LastContinuityByCurrentAccount, r.TransferPending, TimeOf(r.DueTime), ServiceOf(r.UnitServiceCode)))
            .OrderBy(f => f.DueDate is null)
            .ThenBy(f => f.DueDate)
            .ThenBy(f => f.DueTime)
            .ThenBy(f => f.StartedAt)
            .ToList();
    }

    private sealed record FollowUpRow(
        Guid Id, DateTime? DueDate, TimeSpan? DueTime, string? Criterion, string? ContinuityNotes, bool StartedByCurrentAccount, DateTime StartedAt);

    private sealed record MedicalFollowUpRow(
        Guid Id, DateTime? DueDate, TimeSpan? DueTime, string? Criterion, string Objective, bool StartedByCurrentAccount, DateTime StartedAt);

    private sealed record MedicalFollowUpSummaryRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, string Objective, DateTime? DueDate, TimeSpan? DueTime,
        string? Criterion, DateTime StartedAt, string? LastActionTypeCode, DateTime? LastActionAt, string? LastContinuityCode,
        string? LastContinuityTeam, bool LastContinuityByCurrentAccount, bool TransferPending);

    private sealed record FollowUpActionRow(
        Guid Id, string TypeCode, string? Text, DateTime? DueDate, TimeSpan? DueTime, string? Criterion, string? IncomingTeam, Guid? TransferId,
        bool ByCurrentAccount, DateTime RecordedAt);

    private sealed record FollowUpSummaryRow(
        Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string? UnitServiceCode, DateTime? DueDate, TimeSpan? DueTime, string? Criterion,
        DateTime StartedAt, string? LastActionTypeCode, DateTime? LastActionAt, bool TransferPending);

    public async Task<IReadOnlyList<PendingFamilyCommunicationSummary>> ListPendingFamilyCommunicationsAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);

        var rows = await connection.QueryAsync<FamilyCommunicationRow>(new CommandDefinition($"""
            SELECT family.id AS CommunicationId, ea.id AS EventId, ea.residente_id AS ResidentId, resident.nombre_visible AS ResidentDisplayName,
                   unit.nombre_visible AS UnitName, {FamilyCommunicationSql.CurrentType} AS TypeCode, {FamilyCommunicationSql.CurrentText} AS Text, family.preparado_en AS PreparedAt,
                   {FamilyCommunicationSql.Version} AS Version, family.publicacion_programada_en AS ScheduledAt,
                   (SELECT early.publicada_en FROM dbo.comunicaciones_familiares_publicacion_anticipada early
                     WHERE early.comunicacion_id = family.id) AS PublishedEarlyAt,
                   CAST(CASE WHEN resident.estado = 'ACTIVE' THEN 0 ELSE 1 END AS BIT) AS ResidentDischarged
            {ScopedEventsFrom}
               AND family.id IS NOT NULL AND family.preparado_en >= @Since
             ORDER BY family.preparado_en DESC
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, Since = DateTime.UtcNow.AddDays(-30) }, cancellationToken: ct));

        return rows.Select(r => new PendingFamilyCommunicationSummary(
            r.CommunicationId, r.EventId, ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName,
            new PreparedFamilyCommunication(
                EnumCode.ParseCode<FamilyCommunicationType>(r.TypeCode), r.Text, new DateTimeOffset(r.PreparedAt, TimeSpan.Zero),
                FamilyCommunicationSql.ScheduledAt(r.PreparedAt, r.ScheduledAt), r.PublishedEarlyAt is { } early ? new DateTimeOffset(early, TimeSpan.Zero) : null),
            r.Version, r.ResidentDischarged)).ToList();
    }

    private sealed record FamilyCommunicationRow(
        Guid CommunicationId, Guid EventId, Guid ResidentId, string ResidentDisplayName, string? UnitName, string TypeCode, string Text, DateTime PreparedAt, int Version,
        DateTime? ScheduledAt, DateTime? PublishedEarlyAt, bool ResidentDischarged);

    private sealed record RangeRow(string Code, decimal? Min, decimal? Max);

    /// <summary>OccurredAt es DateTime, no DateTimeOffset: Dapper 2.1.79 no materializa DateTimeOffset en
    /// constructores de record leídos de DATETIME2 (ver SqlBaselineRepository, mismo hallazgo). Se
    /// convierte explícitamente al construir el record de puerto.</summary>
    private sealed record EventRow(
        Guid EventId, string OriginCode, Guid ResidentId, string ResidentDisplayName, Guid UnitId, string? UnitName, string? UnitServiceCode,
        string AuthorProfileCode, DateTime OccurredAt, string? PriorityReasonCode, string? DirectNoticeNotes, string? Observation,
        string StatusCode, bool ReturnedFromEmergency);

    private sealed record EventDetailRow(
        Guid EventId, string OriginCode, Guid ResidentId, string ResidentDisplayName, Guid UnitId, string? UnitName, string ClassificationCode,
        decimal? TemperatureCelsius, string? Observation, string? ClinicalData, string AuthorProfileCode, string? PriorityReasonCode,
        string? DirectNoticeNotes, DateTime OccurredAt, string StatusCode, int Revision, bool? AssessmentStartedByCurrentAccount,
        DateTime? AssessmentStartedAt, bool ClosedByCurrentAccount, DateTime? ClosedAt, string? SystemClosureCode, string? FamilyCommunicationDecisionCode,
        string? ClosedByProfileCode, string? FamilyCommunicationTypeCode, string? FamilyCommunicationText, DateTime? FamilyCommunicationPreparedAt,
        DateTime? FamilyCommunicationScheduledAt, DateTime? FamilyCommunicationPublishedEarlyAt,
        string? EscalationReason, bool EscalatedByCurrentAccount, DateTime? EscalatedAt, bool? MedicalStartedByCurrentAccount,
        DateTime? MedicalStartedAt, bool ResidentSuspended, bool ResidentDeceased, string? DischargeClosureReason, bool MedicineCanReceiveEscalation);

    private sealed record AssessmentRow(
        string? Findings, string? Assessment, string? Actions, string? Communications, string? Outcome,
        decimal? TemperatureCelsius, short? SystolicMmHg, short? DiastolicMmHg, short? HeartRateBpm, short? RespiratoryRateRpm,
        short? OxygenSaturationPct, string? RespiratorySupportCode, decimal? OxygenFlowLpm, short? GlucoseMgDl,
        string? OtherName, string? OtherValue, string? OtherUnit, bool LastUpdatedByCurrentAccount, DateTime LastUpdatedAt);

    private sealed record AreaCodeRow(Guid ClosureId, string AreaCode);

    private sealed record ClosedEventRow(
        Guid EventId, string OriginCode, string ClassificationCode, string? Observation, string AuthorProfileCode,
        DateTime OccurredAt, DateTime ClosedAt, bool Escalated, string? ClosedByProfileCode, string? SystemClosureCode);

    private sealed record ContextRow(Guid EventId, int? BaselineVersionNumber, DateTime? BaselineSignedAt, string? UnitName);

    private sealed record AreaOptionRow(Guid AreaId, string AreaCode, string? FreeText, string? OptionCode);
}
