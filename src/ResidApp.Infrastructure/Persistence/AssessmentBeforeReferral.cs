using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Después de la vuelta de Urgencias, la valoración anterior a la derivación se sigue viendo y ya no se sobrescribe: lo de ahora va en la valoración de la
/// vuelta (CJ, 2026-12-30, 2.1). Cuenta el último guardado ordinario, no las correcciones (COR-01), que se pueden hacer después sin que la valoración sea nueva.</summary>
internal static class AssessmentBeforeReferral
{
    /// <summary>versionsTable es un valor fijo del código.</summary>
    public static async Task ForbidAsync(SqlConnection connection, SqlTransaction transaction, string versionsTable, Guid eventId, CancellationToken ct)
    {
        if (await connection.ExecuteScalarAsync<bool>(new CommandDefinition($"""
            SELECT CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.informes_derivacion d WITH (FORCESEEK)
                                           WHERE d.evento_id = @EventId
                                             AND d.firmado_en > (SELECT MAX(x.guardado_en) FROM {versionsTable} x WHERE x.evento_id = @EventId))
                        THEN 1 ELSE 0 END AS BIT)
            """, new { EventId = eventId }, transaction, cancellationToken: ct)))
        {
            throw new DomainValidationException("ASSESSMENT_BEFORE_REFERRAL");
        }
    }
}
