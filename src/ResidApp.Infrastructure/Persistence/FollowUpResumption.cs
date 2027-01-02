using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Solo cabe un seguimiento por episodio. Si ya lo hubo antes de derivar a Urgencias, al iniciarlo de nuevo después de la vuelta se retoma el mismo: el
/// plan nuevo entra como una reprogramación.</summary>
internal static class FollowUpResumption
{
    public const string DefaultText = "Se retoma el seguimiento después de la vuelta de Urgencias.";

    /// <summary>Devuelve false, sin escribir, si el episodio no tenía seguimiento o no viene de una derivación. Las tablas son valores fijos del código.</summary>
    public static async Task<bool> TryAsync(
        SqlConnection connection, SqlTransaction transaction, string followUpsTable, string actionsTable, Guid eventId, FollowUpPlan plan, string text,
        AccountId accountId, DateTimeOffset occurredAt, CancellationToken ct) =>
        await connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO {actionsTable}
                (id, centro_id, seguimiento_id, tipo_codigo, texto, fecha_prevista, hora_prevista, criterio, registrado_por_cuenta_id, registrado_en)
            SELECT @Id, s.centro_id, s.id, 'REPROGRAMACION', @Text, @DueDate, @DueTime, @Criterion, @AccountId, @OccurredAt
              FROM {followUpsTable} s WITH (FORCESEEK)
             WHERE s.evento_id = @EventId AND EXISTS (SELECT 1 FROM dbo.informes_derivacion d WHERE d.evento_id = s.evento_id)
            """, new
        {
            Id = Guid.NewGuid(), Text = text, plan.DueDate, DueTime = plan.DueTime?.ToTimeSpan(), plan.Criterion, AccountId = accountId.Value,
            OccurredAt = occurredAt, EventId = eventId,
        }, transaction, cancellationToken: ct)) == 1;
}
