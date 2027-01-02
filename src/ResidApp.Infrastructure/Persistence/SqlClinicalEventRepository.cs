using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Traduce el registro idempotente de un evento clínico propio de Enfermería (ENF-16) o de Medicina
/// (MED-18), mismo patrón que SqlDailyClosureRepository.RegisterAsync: hash de petición + fila
/// IN_PROGRESS/SUCCEEDED en dbo.operaciones_idempotencia dentro de la misma transacción.</summary>
public sealed class SqlClinicalEventRepository(SqlConnectionFactory connections) : IClinicalEventRepository
{
    private const string ActionCode = "CLINICAL_EVENT_REGISTER";

    public async Task<ClinicalEventResult> RegisterAsync(RegisterClinicalEventInput input, CancellationToken ct = default)
    {
        var requestHash = RequestHash.Of(input);
        using var connection = await connections.OpenAsync(ct);

        var previous = await FindIdempotencyAsync(connection, input.AccountId.Value, input.OperationId, requestHash, ct);
        if (previous is not null)
        {
            return previous;
        }

        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await ResidentRegistrationLock.AcquireAsync(
                connection, transaction, input.ResidentId.Value, input.CenterId.Value, input.UnitId.Value, ct);

            var occurredAt = DateTimeOffset.UtcNow;
            var eventId = Guid.NewGuid();
            var result = new ClinicalEventResult(eventId, occurredAt);
            var profileCode = input.Profile.ToCode();
            var isMedical = input.Profile == SystemProfile.Medicina;

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.operaciones_idempotencia (id, cuenta_id, centro_id, accion_codigo, operacion_id, hash_solicitud, estado, creado_en)
                VALUES (@Id, @AccountId, @CenterId, @ActionCode, @OperationId, @RequestHash, 'IN_PROGRESS', @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, CenterId = input.CenterId.Value, ActionCode, input.OperationId,
                RequestHash = requestHash, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.eventos_clinicos
                    (id, residente_id, centro_id, unidad_id, observacion, clasificacion_codigo, datos_clinicos_pertinentes,
                     registrado_por_cuenta_id, registrado_por_perfil, ocurrido_en)
                VALUES (@EventId, @ResidentId, @CenterId, @UnitId, @Observation, @ClassificationCode, @ClinicalData,
                        @AccountId, @ProfileCode, @OccurredAt)
                """, new
            {
                EventId = eventId, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, UnitId = input.UnitId.Value,
                input.Observation, ClassificationCode = input.Classification.ToCode(), input.ClinicalData,
                AccountId = input.AccountId.Value, ProfileCode = profileCode, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            // Mismo ciclo de valoración que un cambio de Auxiliar (ENF-16), conservando su propia autoría. El de
            // Medicina (MED-18) nace ya en valoración médica, iniciada por quien lo registra, sin simular un
            // escalado (0017).
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.eventos_asistenciales
                    (id, residente_id, centro_id, unidad_id, origen_codigo, evento_clinico_id, clasificacion_codigo, estado_codigo,
                     valoracion_medica_iniciada_por_cuenta_id, valoracion_medica_iniciada_en, recibido_en)
                VALUES (@EventId, @ResidentId, @CenterId, @UnitId, @OriginCode, @EventId, @ClassificationCode, @StatusCode,
                        @MedicalStartedBy, @MedicalStartedAt, @OccurredAt)
                """, new
            {
                EventId = eventId, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value, UnitId = input.UnitId.Value,
                OriginCode = isMedical ? "EVENTO_MEDICINA" : "EVENTO_ENFERMERIA",
                ClassificationCode = input.Classification.ToCode(),
                StatusCode = isMedical ? "EN_VALORACION_MEDICA" : "PENDIENTE",
                MedicalStartedBy = isMedical ? input.AccountId.Value : (Guid?)null,
                MedicalStartedAt = isMedical ? occurredAt : (DateTimeOffset?)null,
                OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
            await EventContextSnapshot.CaptureAsync(
                connection, transaction, eventId, input.ResidentId.Value, input.CenterId.Value, occurredAt, ct);
            if (input.PreviousEventId is { } previousEventId)
            {
                await LinkAsync(connection, transaction, input, previousEventId, eventId, occurredAt, ct);
            }

            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.eventos_auditoria
                    (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                VALUES (@Id, @AccountId, @ProfileCode, @CenterId, @UnitId, @ResidentId, 'CLINICAL_EVENT', @EventId, @ActionCode, @OccurredAt)
                """, new
            {
                Id = Guid.NewGuid(), AccountId = input.AccountId.Value, ProfileCode = profileCode, CenterId = input.CenterId.Value,
                UnitId = input.UnitId.Value, ResidentId = input.ResidentId.Value, EventId = eventId, ActionCode, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));

            var resultJson = JsonSerializer.Serialize(result, ResidAppJson.Options);
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.operaciones_idempotencia
                   SET estado = 'SUCCEEDED', recurso_resultado_id = @EventId, resultado_json = @ResultJson, completado_en = @OccurredAt
                 WHERE cuenta_id = @AccountId AND accion_codigo = @ActionCode
                   AND operacion_id = @OperationId AND hash_solicitud = @RequestHash AND estado = 'IN_PROGRESS'
                """, new
            {
                EventId = eventId, ResultJson = resultJson, OccurredAt = occurredAt,
                AccountId = input.AccountId.Value, ActionCode, input.OperationId, RequestHash = requestHash,
            }, transaction, cancellationToken: ct));

            transaction.Commit();
            return result;
        }
        catch
        {
            transaction.Rollback();
            var recovered = await FindIdempotencyAsync(connection, input.AccountId.Value, input.OperationId, requestHash, ct);
            if (recovered is not null)
            {
                return recovered;
            }
            throw;
        }
    }

    /// <summary>Enlaza el episodio nuevo con el anterior (script 0149). El anterior se bloquea en su propia consulta, para que quien esté anulando su vuelta termine antes de
    /// mirar si sigue vigente (con READ_COMMITTED_SNAPSHOT cada consulta ve lo confirmado al empezar ella).</summary>
    private static async Task LinkAsync(
        SqlConnection connection, SqlTransaction transaction, RegisterClinicalEventInput input, Guid previousEventId, Guid eventId, DateTimeOffset occurredAt, CancellationToken ct)
    {
        await connection.ExecuteScalarAsync<int?>(new CommandDefinition(
            "SELECT 1 FROM dbo.eventos_asistenciales WITH (UPDLOCK, HOLDLOCK) WHERE id = @PreviousEventId AND centro_id = @CenterId",
            new { PreviousEventId = previousEventId, CenterId = input.CenterId.Value }, transaction, cancellationToken: ct));
        var linked = await connection.ExecuteAsync(new CommandDefinition($"""
            INSERT INTO dbo.episodios_enlazados (evento_id, evento_anterior_id, residente_id, centro_id, perfil_codigo, registrado_por_cuenta_id, registrado_en)
            SELECT @EventId, ea.id, ea.residente_id, ea.centro_id, @ProfileCode, @AccountId, @OccurredAt
              FROM dbo.eventos_asistenciales ea
             WHERE ea.id = @PreviousEventId AND ea.residente_id = @ResidentId AND ea.centro_id = @CenterId AND {EmergencyReturnQuery.LiveReturnExists("ea.id")}
            """, new
        {
            EventId = eventId, PreviousEventId = previousEventId, ResidentId = input.ResidentId.Value, CenterId = input.CenterId.Value,
            ProfileCode = input.Profile.ToCode(), AccountId = input.AccountId.Value, OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));
        if (linked != 1)
        {
            throw new DomainValidationException("LINKED_EVENT_NOT_APPLICABLE");
        }
        await ClinicalEventAudit.RecordAsync(
            connection, transaction, input.AccountId, input.Profile.ToCode(), input.CenterId, eventId, "CLINICAL_EVENT", eventId, "CLINICAL_EVENT_LINK", occurredAt, ct);
    }

    // Sin hash: tras un traslado la unidad ya no es la del registro, y aquí solo se pregunta si esa pulsación llegó a guardar.
    public async Task<bool> WasRegisteredAsync(AccountId accountId, CenterId centerId, Guid operationId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.operaciones_idempotencia
             WHERE cuenta_id = @AccountId AND centro_id = @CenterId AND accion_codigo = @ActionCode
               AND operacion_id = @OperationId AND estado = 'SUCCEEDED'
            """, new { AccountId = accountId.Value, CenterId = centerId.Value, ActionCode, OperationId = operationId }, cancellationToken: ct)) > 0;
    }

    private static async Task<ClinicalEventResult?> FindIdempotencyAsync(
        IDbConnection connection, Guid accountId, Guid operationId, string requestHash, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<IdempotencyRow>(new CommandDefinition("""
            SELECT hash_solicitud AS RequestHash, estado AS Status, resultado_json AS ResultJson
              FROM dbo.operaciones_idempotencia
             WHERE cuenta_id = @AccountId AND accion_codigo = @ActionCode AND operacion_id = @OperationId
            """, new { AccountId = accountId, ActionCode, OperationId = operationId }, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }
        if (row.RequestHash != requestHash)
        {
            throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
        }
        if (row.Status == "SUCCEEDED" && row.ResultJson is not null)
        {
            return JsonSerializer.Deserialize<ClinicalEventResult>(row.ResultJson, ResidAppJson.Options);
        }
        throw new DomainValidationException("IDEMPOTENCY_OPERATION_IN_PROGRESS");
    }

    private sealed record IdempotencyRow(string RequestHash, string Status, string? ResultJson);
}

file static class RequestHash
{
    public static string Of(RegisterClinicalEventInput input)
    {
        object?[] fields =
        [
            input.AccountId.Value, input.CenterId.Value, input.UnitId.Value, input.ResidentId.Value,
            input.Observation, input.Classification.ToCode(), input.ClinicalData, input.OperationId, input.Profile.ToCode(),
        ];
        // Solo si lo hay: sin enlace, la huella es la misma que antes de que existiera.
        var canonical = JsonSerializer.Serialize(input.PreviousEventId is { } previousEventId ? [.. fields, previousEventId] : fields);
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }
}
