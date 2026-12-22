using System.Data;
using Dapper;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Un paso de un episodio que no se ha guardado porque el episodio ya no está como lo vio quien guarda. Si su residente está suspendido, se dice eso, como
/// antes: desde el script 0142 la suspensión cierra sus episodios abiertos, así que la escritura ya no encuentra el episodio y no llega a
/// TR_ea_suspension_guard, que era quien lo decía.
/// </summary>
internal static class ClinicalEventConflict
{
    public static async Task<DomainValidationException> ExplainAsync(
        IDbConnection connection, IDbTransaction transaction, Guid eventId, CancellationToken ct) =>
        new(await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
            SELECT CAST(CASE WHEN EXISTS (
                SELECT 1 FROM dbo.eventos_asistenciales ea
                  JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                    ON s.residente_id = ea.residente_id AND s.centro_id = ea.centro_id AND s.finalizada_en IS NULL
                 WHERE ea.id = @EventId) THEN 1 ELSE 0 END AS BIT)
            """, new { EventId = eventId }, transaction, cancellationToken: ct))
            ? "RESIDENT_SUSPENDED"
            : "CLINICAL_EVENT_REVISION_CONFLICT");
}
