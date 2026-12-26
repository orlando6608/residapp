using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Baseline;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Pregunta anual del basal, «¿Sigue igual?» (CJ, 2026-12-19 y 2026-12-26; script 0145). La regla de cuándo se pregunta está solo en
/// <see cref="BaselineAnnualReview"/>: las dos operaciones leen las mismas fechas y la aplican aquí, no en SQL.</summary>
public sealed partial class SqlBaselineRepository
{
    // La última confirmación de la versión «v» y la última vez que su residente volvió de un ingreso. La baja de quien está ingresado termina la suspensión a su
    // misma hora, pero no es una vuelta: vuelve cuando se reactiva.
    private const string ReviewDatesSql = """
        (SELECT MAX(c.confirmado_en) FROM dbo.basales_confirmaciones c WHERE c.version_basal_id = v.id AND c.centro_id = v.centro_id) AS LastConfirmedAt,
        (SELECT MAX(COALESCE(b.reactivada_en, s.finalizada_en))
           FROM dbo.suspensiones_residente s
           LEFT JOIN dbo.bajas_residente b ON b.residente_id = s.residente_id AND b.centro_id = s.centro_id AND b.dada_en = s.finalizada_en
          WHERE s.residente_id = v.residente_id AND s.centro_id = v.centro_id) AS LastReturnedAt
        """;

    /// <summary>El ámbito, como en SqlEnfermeriaResidentDirectory.ListAsync; además, el permiso de reevaluar, sin suspensión y sin borrador de basal abiertos.</summary>
    public async Task<IReadOnlyList<BaselineReviewDue>> ListReviewsDueAsync(
        Guid profileScopeId, CenterId centerId, DateTimeOffset now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var rows = await connection.QueryAsync<ReviewRow>(new CommandDefinition($"""
            SELECT resident.id AS ResidentId, resident.nombre_visible AS ResidentDisplayName, unit.nombre_visible AS UnitName,
                   v.numero_version AS VersionNumber, v.firmado_en AS SignedAt, {ReviewDatesSql}
              FROM dbo.ambitos_perfil profile
              JOIN dbo.ambitos_perfil_unidad unit_scope ON unit_scope.ambito_perfil_id = profile.id
                   AND unit_scope.centro_id = profile.centro_id AND unit_scope.revocado_en IS NULL
              JOIN dbo.unidades unit ON unit.id = unit_scope.unidad_id AND unit.centro_id = profile.centro_id AND unit.estado = 'ACTIVE'
              JOIN dbo.residentes resident ON resident.centro_id = profile.centro_id AND resident.estado = 'ACTIVE'
              JOIN dbo.intervalos_ubicacion_residente location ON location.residente_id = resident.id
                   AND location.centro_id = profile.centro_id AND location.unidad_id = unit.id AND location.vigente_hasta IS NULL
              JOIN dbo.basales_vigentes_residente current_baseline ON current_baseline.residente_id = resident.id
                   AND current_baseline.centro_id = profile.centro_id
              JOIN dbo.basales_version v ON v.id = current_baseline.version_basal_id
             WHERE profile.id = @ProfileScopeId AND profile.centro_id = @CenterId
               AND profile.perfil_codigo = 'ENFERMERIA' AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
               AND EXISTS (SELECT 1 FROM dbo.permisos_perfil permission
                            WHERE permission.ambito_perfil_id = profile.id AND permission.centro_id = profile.centro_id
                              AND permission.permiso_codigo = 'BASELINE_REEVALUATE' AND permission.revocado_en IS NULL)
               AND (NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente restriction
                                 WHERE restriction.ambito_perfil_id = profile.id AND restriction.centro_id = profile.centro_id)
                    OR EXISTS (SELECT 1 FROM dbo.ambitos_perfil_residente resident_scope
                                WHERE resident_scope.ambito_perfil_id = profile.id AND resident_scope.centro_id = profile.centro_id
                                  AND resident_scope.residente_id = resident.id AND resident_scope.revocado_en IS NULL))
               AND NOT EXISTS (SELECT 1 FROM dbo.suspensiones_residente open_suspension
                                WHERE open_suspension.residente_id = resident.id AND open_suspension.centro_id = resident.centro_id
                                  AND open_suspension.finalizada_en IS NULL)
               AND NOT EXISTS (SELECT 1 FROM dbo.basales_borrador draft
                                WHERE draft.residente_id = resident.id AND draft.centro_id = resident.centro_id AND draft.estado = 'ACTIVE')
             ORDER BY resident.nombre_visible, resident.id
            """, new { ProfileScopeId = profileScopeId, CenterId = centerId.Value }, cancellationToken: ct));
        return rows
            .Where(r => r.DueAt <= now)
            .Select(r => new BaselineReviewDue(
                ResidentId.From(r.ResidentId), r.ResidentDisplayName, r.UnitName, r.VersionNumber,
                new DateTimeOffset(r.SignedAt, TimeSpan.Zero), Utc(r.LastConfirmedAt)))
            .ToList();
    }

    public async Task ConfirmCurrentAsync(ConfirmBaselineInput input, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);

        // Con la ficha bloqueada, la segunda de dos respuestas a la vez ya ve la primera, y un borrador, una firma, una baja o un ingreso esperan o ya se ven.
        await ResidentRegistrationLock.AcquireAsync(
            connection, transaction, input.ResidentId.Value, input.CenterId.Value, input.UnitId.Value, ct);
        var current = await connection.QuerySingleOrDefaultAsync<CurrentReviewRow>(new CommandDefinition($"""
            SELECT v.id AS VersionId, v.numero_version AS VersionNumber, v.firmado_en AS SignedAt, {ReviewDatesSql}
              FROM dbo.basales_vigentes_residente current_baseline
              JOIN dbo.basales_version v ON v.id = current_baseline.version_basal_id
             WHERE current_baseline.residente_id = @ResidentId AND current_baseline.centro_id = @CenterId
            """, new { ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value }, transaction, cancellationToken: ct));
        if (current is null || current.VersionNumber != input.VersionNumber
            || BaselineAnnualReview.DueAt(new DateTimeOffset(current.SignedAt, TimeSpan.Zero), Utc(current.LastConfirmedAt), Utc(current.LastReturnedAt)) > input.At)
        {
            throw new DomainValidationException("BASELINE_CONFIRMATION_NOT_APPLICABLE");
        }

        // Suspendido, de baja o con un borrador de basal abierto: lo para TR_bcf_guard.
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.basales_confirmaciones
                (id, version_basal_id, residente_id, centro_id, confirmado_por_cuenta_id, confirmado_por_perfil, confirmado_en)
            VALUES (@Id, @VersionId, @ResidentId, @CenterId, @AccountId, 'ENFERMERIA', @At);
            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
            VALUES (@AuditId, @AccountId, 'ENFERMERIA', @CenterId, @UnitId, @ResidentId, 'BASELINE_VERSION', @VersionId, 'BASELINE_CONFIRM', @At);
            """, new
        {
            Id = Guid.NewGuid(), AuditId = Guid.NewGuid(), current.VersionId, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value,
            UnitId = input.UnitId.Value, AccountId = input.AccountId.Value, At = input.At.UtcDateTime,
        }, transaction, cancellationToken: ct));
        transaction.Commit();
    }

    private static DateTimeOffset? Utc(DateTime? value) => value is { } at ? new(at, TimeSpan.Zero) : null;

    private sealed record ReviewRow(
        Guid ResidentId, string ResidentDisplayName, string UnitName, int VersionNumber, DateTime SignedAt, DateTime? LastConfirmedAt, DateTime? LastReturnedAt)
    {
        public DateTimeOffset DueAt => BaselineAnnualReview.DueAt(new DateTimeOffset(SignedAt, TimeSpan.Zero), Utc(LastConfirmedAt), Utc(LastReturnedAt));
    }

    private sealed record CurrentReviewRow(Guid VersionId, int VersionNumber, DateTime SignedAt, DateTime? LastConfirmedAt, DateTime? LastReturnedAt);
}
