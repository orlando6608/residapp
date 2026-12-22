using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Lecturas del aviso de baja para Enfermería y Medicina (script 0139), con la regla de ámbito de sus bandejas. Un aviso caducado no sale.</summary>
public sealed class SqlDischargeClosureDirectory(SqlConnectionFactory connections) : IDischargeClosureDirectory
{
    /// <summary>Un aviso vivo y sin caducar del residente del episodio. Usa el alias <c>ea</c> y el parámetro @ExpiredBefore.</summary>
    private const string LiveNoticeCondition = """
        EXISTS (SELECT 1 FROM dbo.avisos_baja live_notice
                 WHERE live_notice.residente_id = ea.residente_id AND live_notice.centro_id = ea.centro_id
                   AND live_notice.retirado_en IS NULL AND live_notice.terminado_por_baja_id IS NULL AND live_notice.avisado_en > @ExpiredBefore)
        """;

    public async Task<IReadOnlyList<DischargeNoticeItem>> ListAsync(
        Guid profileScopeId, CenterId centerId, SystemProfile profile, DateTimeOffset now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var rows = await connection.QueryAsync<NoticeRow>(new CommandDefinition($"""
            SELECT waiting.ResidentId, waiting.ResidentDisplayName, waiting.UnitName, notice.avisado_en AS NotifiedAt, waiting.OpenEvents,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension WITH (FORCESEEK)
                                           WHERE suspension.residente_id = waiting.ResidentId AND suspension.centro_id = @CenterId
                                             AND suspension.finalizada_en IS NULL)
                        THEN 1 ELSE 0 END AS BIT) AS ResidentSuspended
              FROM (SELECT ea.residente_id AS ResidentId, MIN(resident.nombre_visible) AS ResidentDisplayName, MIN(unit.nombre_visible) AS UnitName,
                           COUNT(DISTINCT ea.id) AS OpenEvents
                    {SqlChangeInboxDirectory.ScopedEventsFrom}
                       AND ea.estado_codigo IN ({StatesSql(profile)})
                       AND {LiveNoticeCondition}
                     GROUP BY ea.residente_id) waiting
              JOIN dbo.avisos_baja notice ON notice.residente_id = waiting.ResidentId AND notice.centro_id = @CenterId
                   AND notice.retirado_en IS NULL AND notice.terminado_por_baja_id IS NULL
             ORDER BY notice.avisado_en, waiting.ResidentDisplayName
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ExpiredBefore = ExpiredBefore(now) }, cancellationToken: ct));
        return rows.Select(r => new DischargeNoticeItem(
            ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, Utc(r.NotifiedAt), r.OpenEvents, r.ResidentSuspended)).ToList();
    }

    public async Task<DischargeWaiting?> FindAsync(
        Guid profileScopeId, CenterId centerId, SystemProfile profile, ResidentId residentId, DateTimeOffset now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var parameters = new { ProfileScopeId = profileScopeId, CenterId = centerId.Value, ResidentId = residentId.Value, ExpiredBefore = ExpiredBefore(now) };
        // El residente, en una unidad del ámbito (y entre sus residentes, si los restringe), con un aviso vivo sin caducar: la misma regla de ámbito que las bandejas.
        var head = await connection.QuerySingleOrDefaultAsync<WaitingRow>(new CommandDefinition("""
            SELECT resident.nombre_visible AS ResidentDisplayName, notice.avisado_en AS NotifiedAt,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension WITH (FORCESEEK)
                                           WHERE suspension.residente_id = resident.id AND suspension.centro_id = resident.centro_id
                                             AND suspension.finalizada_en IS NULL)
                        THEN 1 ELSE 0 END AS BIT) AS ResidentSuspended
              FROM dbo.avisos_baja notice
              JOIN dbo.residentes resident ON resident.id = notice.residente_id AND resident.centro_id = notice.centro_id
              JOIN dbo.intervalos_ubicacion_residente location ON location.residente_id = resident.id AND location.centro_id = resident.centro_id
                   AND location.vigente_hasta IS NULL
              JOIN dbo.ambitos_perfil profile ON profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
                   AND profile.perfil_codigo IN ('ENFERMERIA', 'MEDICINA') AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
              JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id AND unit_scope.centro_id = profile.centro_id
                   AND unit_scope.unidad_id = location.unidad_id AND unit_scope.revocado_en IS NULL
             WHERE notice.centro_id = @CenterId AND notice.residente_id = @ResidentId
               AND notice.retirado_en IS NULL AND notice.terminado_por_baja_id IS NULL AND notice.avisado_en > @ExpiredBefore
               AND (EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente resident_scope
                             WHERE resident_scope.ambito_perfil_id = profile.id AND resident_scope.centro_id = profile.centro_id
                               AND resident_scope.residente_id = resident.id AND resident_scope.revocado_en IS NULL)
                    OR NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                                    WHERE restriction.ambito_perfil_id = profile.id AND restriction.centro_id = profile.centro_id))
            """, parameters, cancellationToken: ct));
        if (head is null)
        {
            return null;
        }

        var episodes = await connection.QueryAsync<EpisodeRow>(new CommandDefinition($"""
            SELECT DISTINCT ea.id AS EventId, ea.origen_codigo AS OriginCode, ea.clasificacion_codigo AS ClassificationCode, ea.estado_codigo AS StatusCode,
                   ea.recibido_en AS ReceivedAt,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.informes_derivacion referral WITH (FORCESEEK) WHERE referral.evento_id = ea.id)
                        THEN 1 ELSE 0 END AS BIT) AS HasReferral
            {SqlChangeInboxDirectory.ScopedEventsFrom}
               AND ea.residente_id = @ResidentId AND ea.estado_codigo IN ({StatesSql(profile)})
             ORDER BY ReceivedAt
            """, parameters, cancellationToken: ct));
        return new DischargeWaiting(
            residentId, head.ResidentDisplayName, Utc(head.NotifiedAt), head.ResidentSuspended,
            episodes.Select(e => new DischargeOpenEpisode(
                e.EventId, EnumCode.ParseCode<ClinicalEventOrigin>(e.OriginCode), EnumCode.ParseCode<DailyChangeClassification>(e.ClassificationCode),
                EnumCode.ParseCode<ClinicalEventStatus>(e.StatusCode), Utc(e.ReceivedAt), e.HasReferral)).ToList());
    }

    /// <summary>Los estados que cierra el perfil, como lista SQL. Son valores fijos del código, nunca entrada del usuario.</summary>
    internal static string StatesSql(SystemProfile profile) =>
        DischargeNotice.ClosableStates(profile) is { Count: > 0 } states
            ? string.Join(", ", states.Select(state => $"'{state.ToCode()}'"))
            : throw new ArgumentOutOfRangeException(nameof(profile));

    private static DateTime ExpiredBefore(DateTimeOffset now) => now.UtcDateTime.AddDays(-DischargeNotice.ExpiryDays);

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private sealed record NoticeRow(Guid ResidentId, string ResidentDisplayName, string UnitName, DateTime NotifiedAt, int OpenEvents, bool ResidentSuspended);

    private sealed record WaitingRow(string ResidentDisplayName, DateTime NotifiedAt, bool ResidentSuspended);

    private sealed record EpisodeRow(Guid EventId, string OriginCode, string ClassificationCode, string StatusCode, DateTime ReceivedAt, bool HasReferral);
}

/// <summary>
/// El cierre por baja de un episodio (CJ, 2026-12-17, 2.1 B; Orlando, 2026-12-20; script 0139). Una transacción, con el patrón de idempotencia del cierre normal
/// (ClinicalEventCloser): bloquea el episodio y comprueba revisión, que su estado lo cierre este perfil, que el aviso de baja del residente siga vivo y sin caducar
/// (bloqueado, para que no se retire a la vez) y que no haya informe de derivación. Guarda la fila inmutable con el motivo y cierra el episodio con
/// cierre_sistema_codigo POR_BAJA, que TR_ea_transition_guard solo admite con esa fila en la misma transacción. La valoración a medias y las indicaciones sin
/// cumplir se quedan como están dentro del episodio. La auditoría no lleva el motivo.
/// </summary>
public sealed class SqlDischargeClosureRepository(SqlConnectionFactory connections) : IDischargeClosureRepository
{
    private const string ActionCode = "CLINICAL_EVENT_CLOSE_DISCHARGE";

    public async Task<int> CloseAsync(CloseForDischargeInput input, CancellationToken ct = default)
    {
        var profileCode = input.Profile.ToCode();
        var requestHash = RequestHash(input);
        using var connection = await connections.OpenAsync(ct);
        var previous = await ClinicalEventCloser.FindIdempotencyAsync(connection, ActionCode, input.AccountId.Value, input.OperationId, requestHash, ct);
        if (previous is not null)
        {
            return previous.Revision;
        }

        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            var occurredAt = DateTimeOffset.UtcNow;
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
                VALUES (@Id, @AccountId, @CenterId, @ActionCode, @OperationId, @RequestHash, 'IN_PROGRESS', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, ActionCode, input.OperationId,
                RequestHash = requestHash, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var episode = await connection.QuerySingleOrDefaultAsync<EpisodeRow>(new CommandDefinition("""
                SELECT estado_codigo AS StatusCode, residente_id AS ResidentId, revision AS Revision
                  FROM dbo.eventos_asistenciales WITH (UPDLOCK, HOLDLOCK)
                 WHERE id = @EventId AND centro_id = @CenterId
                """, new { input.EventId, CenterId = input.CenterId.Value }, transaction, cancellationToken: ct))
                ?? throw new DomainValidationException(DischargeNotice.ClosureNotApplicableCode);
            if (episode.Revision != input.ExpectedRevision)
            {
                throw await ClinicalEventConflict.ExplainAsync(connection, transaction, input.EventId, ct);
            }
            if (!DischargeNotice.ClosableStates(input.Profile).Any(state => state.ToCode() == episode.StatusCode))
            {
                throw new DomainValidationException(DischargeNotice.ClosureNotApplicableCode);
            }

            var notice = await connection.QuerySingleOrDefaultAsync<NoticeRow>(new CommandDefinition("""
                SELECT id AS Id, avisado_en AS NotifiedAt FROM dbo.avisos_baja WITH (UPDLOCK, FORCESEEK)
                 WHERE centro_id = @CenterId AND residente_id = @ResidentId AND retirado_en IS NULL AND terminado_por_baja_id IS NULL
                """, new { CenterId = input.CenterId.Value, episode.ResidentId }, transaction, cancellationToken: ct));
            if (notice is null || DischargeNotice.IsExpired(new DateTimeOffset(DateTime.SpecifyKind(notice.NotifiedAt, DateTimeKind.Utc)), occurredAt))
            {
                throw new DomainValidationException(DischargeNotice.NoticeGoneCode);
            }
            if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                    SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.informes_derivacion WITH (FORCESEEK) WHERE evento_id = @EventId) THEN 1 ELSE 0 END AS BIT)
                    """, new { input.EventId }, transaction, cancellationToken: ct)))
            {
                throw new DomainValidationException(DischargeNotice.ClosureNotApplicableCode);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.cierres_por_baja (evento_id, centro_id, residente_id, aviso_baja_id, motivo, perfil_codigo, cerrado_por_cuenta_id, cerrado_en)
                VALUES (@EventId, @CenterId, @ResidentId, @NoticeId, @Reason, @ProfileCode, @AccountId, @OccurredAt);

                UPDATE dbo.eventos_asistenciales
                   SET estado_codigo = 'CERRADO', revision = revision + 1, cerrado_por_cuenta_id = @AccountId, cerrado_en = @OccurredAt,
                       comunicacion_familiar_codigo = @DecisionCode, cierre_sistema_codigo = 'POR_BAJA'
                 WHERE id = @EventId AND centro_id = @CenterId AND revision = @ExpectedRevision;
                """, new
            {
                input.EventId, CenterId = input.CenterId.Value, episode.ResidentId, NoticeId = notice.Id, input.Reason, ProfileCode = profileCode,
                AccountId = input.AccountId.Value, OccurredAt = occurredAt, DecisionCode = input.Communication.Decision.ToCode(), input.ExpectedRevision,
            }, transaction, cancellationToken: ct));

            var revision = await ClinicalEventAudit.RecordAsync(connection, transaction, input.AccountId, profileCode, input.CenterId,
                input.EventId, "CLINICAL_EVENT", input.EventId, ActionCode, occurredAt, ct);
            if (input.Communication.Decision == FamilyCommunicationDecision.Preparar)
            {
                await ClinicalEventCloser.PrepareFamilyCommunicationAsync(
                    connection, transaction, input.AccountId, profileCode, input.CenterId, input.EventId, input.Communication, occurredAt, ct);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.operaciones_idempotencia
                   SET estado = 'SUCCEEDED', recurso_resultado_id = @EventId, resultado_json = @ResultJson, completado_en = @OccurredAt
                 WHERE cuenta_id = @AccountId AND accion_codigo = @ActionCode
                   AND operacion_id = @OperationId AND hash_solicitud = @RequestHash AND estado = 'IN_PROGRESS'
                """, new
            {
                input.EventId, ResultJson = JsonSerializer.Serialize(new ClinicalEventCloser.CloseResult(revision), ResidAppJson.Options), OccurredAt = occurredAt,
                AccountId = input.AccountId.Value, ActionCode, input.OperationId, RequestHash = requestHash,
            }, transaction, cancellationToken: ct));

            transaction.Commit();
            return revision;
        }
        catch
        {
            transaction.Rollback();
            var recovered = await ClinicalEventCloser.FindIdempotencyAsync(connection, ActionCode, input.AccountId.Value, input.OperationId, requestHash, ct);
            if (recovered is not null)
            {
                return recovered.Revision;
            }
            throw;
        }
    }

    private static string RequestHash(CloseForDischargeInput input)
    {
        var canonical = JsonSerializer.Serialize(new object?[]
        {
            input.AccountId.Value, input.Profile.ToCode(), input.CenterId.Value, input.EventId, input.ExpectedRevision, input.OperationId, input.Reason,
            input.Communication.Decision.ToCode(), input.Communication.Type?.ToCode(), input.Communication.Text,
        });
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    private sealed record EpisodeRow(string StatusCode, Guid ResidentId, int Revision);

    private sealed record NoticeRow(Guid Id, DateTime NotifiedAt);
}
