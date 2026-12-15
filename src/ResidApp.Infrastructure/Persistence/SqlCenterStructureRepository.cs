using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Structure;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// ADM-05 (0025): escrituras sobre las unidades del centro. Cada una va en una transacción que:
///   1. vuelve a comprobar que quien gestiona tiene su ámbito de Administración vigente (la misma comprobación que
///      SqlProfessionalAccountRepository);
///   2. bloquea la fila del centro (UPDLOCK), lo que ordena los cambios de estructura simultáneos y hace fiable la comprobación
///      de que el código y el nombre no se repiten;
///   3. escribe y deja su evento en dbo.eventos_auditoria, sin datos.
/// Renombrar e inactivar solo valen sobre unidades concedidas al ámbito de quien gestiona; una unidad ajena o inexistente da
/// acceso denegado, sin distinguirlas. TR_units_guard (0025) impide cambiar el código y TR_units_no_delete borrar.
/// </summary>
public sealed class SqlCenterStructureRepository(SqlConnectionFactory connections) : ICenterStructureRepository
{
    public async Task<UnitId> CreateUnitAsync(
        AccountAdministrationAccess access, Guid operationId, CenterUnitData data, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, transaction, access, ct);
        await LockCenterAsync(connection, transaction, access, ct);

        var previous = await connection.QuerySingleOrDefaultAsync<UnitRow>(new CommandDefinition("""
            SELECT centro_id AS CenterId, codigo AS Code, nombre_visible AS Name, estado AS StatusCode FROM dbo.unidades WHERE id = @Id
            """, new { Id = operationId }, transaction, cancellationToken: ct));
        if (previous is not null)
        {
            return previous.CenterId == access.CenterId.Value
                   && (data.CodeGenerated || string.Equals(previous.Code, data.Code, StringComparison.OrdinalIgnoreCase))
                   && string.Equals(previous.Name, data.Name, StringComparison.Ordinal)
                ? UnitId.From(operationId)
                : throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
        }

        // Un código escrito que ya existe en el centro es un conflicto; uno derivado del nombre recibe -2, -3… («Planta 1» y
        // «Planta-1» dan el mismo código con nombres distintos). El nombre repetido lo rechaza EnsureNameFreeAsync, no el sufijo.
        var taken = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT codigo FROM dbo.unidades WHERE centro_id = @CenterId AND (codigo = @Code OR codigo LIKE @Code + N'-%')",
            new { CenterId = access.CenterId.Value, data.Code }, transaction, cancellationToken: ct))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var code = data.CodeGenerated
            ? CenterUnit.CodeCandidates(data.Code).FirstOrDefault(candidate => !taken.Contains(candidate))
            : taken.Contains(data.Code) ? null : data.Code;
        if (code is null)
        {
            throw new DomainValidationException("UNIT_CODE_TAKEN");
        }

        await EnsureNameFreeAsync(connection, transaction, access, data.Name, null, ct);

        // En un centro con un solo servicio la unidad lo toma sola (ADR 0020, punto 4); con varios, la crea Plataforma, que elige el servicio (script 0127). El centro ya está bloqueado.
        var serviceType = CenterServiceCodes.Single(await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            $"SELECT {CenterServiceCodes.ListSql} FROM dbo.centros center WHERE center.id = @CenterId",
            new { CenterId = access.CenterId.Value }, transaction, cancellationToken: ct)))
            ?? throw new DomainValidationException("UNIT_CREATE_PLATFORM_ONLY");

        var occurredAt = DateTimeOffset.UtcNow;
        await connection.ExecuteAsync(new CommandDefinition("""
            -- La línea de alta de la unidad, en el mismo instante que la unidad.
            INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
            VALUES (@UnitId, @CenterId, @Code, @Name, 'ACTIVE', @OccurredAt, @ServiceType);
            INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
            SELECT NEWID(), centro_id, id, 1, tipo_de_servicio, N'ALTA', @ActorId, N'ADMINISTRACION', creado_en FROM dbo.unidades WHERE id = @UnitId;

            INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
            VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, @OccurredAt, @ActorId);
            """, new
        {
            UnitId = operationId, CenterId = access.CenterId.Value, Code = code, data.Name, OccurredAt = occurredAt,
            access.ProfileScopeId, ActorId = access.AccountId.Value, ServiceType = serviceType.ToCode(),
        }, transaction, cancellationToken: ct));
        await SqlProfessionalAccountRepository.AuditAsync(connection, transaction, access, "UNIT", operationId, "UNIT_CREATE", occurredAt, operationId, ct: ct);
        transaction.Commit();
        return UnitId.From(operationId);
    }

    public async Task RenameUnitAsync(AccountAdministrationAccess access, UnitId unitId, string name, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, transaction, access, ct);
        await LockCenterAsync(connection, transaction, access, ct);
        var unit = await LockUnitAsync(connection, transaction, access, unitId, ct);
        if (string.Equals(unit.Name, name, StringComparison.Ordinal))
        {
            throw new DomainValidationException(CenterUnit.InvalidCode);
        }

        await EnsureNameFreeAsync(connection, transaction, access, name, unitId, ct);
        var occurredAt = DateTimeOffset.UtcNow;
        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.unidades SET nombre_visible = @Name WHERE id = @UnitId AND centro_id = @CenterId",
            new { Name = name, UnitId = unitId.Value, CenterId = access.CenterId.Value }, transaction, cancellationToken: ct));
        await SqlProfessionalAccountRepository.AuditAsync(connection, transaction, access, "UNIT", unitId.Value, "UNIT_RENAME", occurredAt, unitId.Value, ct: ct);
        transaction.Commit();
    }

    public async Task ChangeUnitStatusAsync(AccountAdministrationAccess access, UnitId unitId, bool active, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, transaction, access, ct);
        await LockCenterAsync(connection, transaction, access, ct);
        var unit = await LockUnitAsync(connection, transaction, access, unitId, ct);
        if ((unit.StatusCode == "ACTIVE") == active)
        {
            throw new DomainValidationException("UNIT_CHANGE_CONFLICT");
        }

        if (!active && await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.intervalos_ubicacion_residente
                 WHERE centro_id = @CenterId AND unidad_id = @UnitId AND vigente_hasta IS NULL
                """, new { CenterId = access.CenterId.Value, UnitId = unitId.Value }, transaction, cancellationToken: ct)) > 0)
        {
            throw new DomainValidationException("UNIT_HAS_RESIDENTS");
        }

        // Reactivar una unidad de un servicio que el centro ya no ofrece no se puede (script 0127; la base lo vuelve a comprobar en TR_units_estado).
        if (active && !await connection.ExecuteScalarAsync<bool>(new CommandDefinition("""
                SELECT CASE WHEN EXISTS (SELECT 1 FROM dbo.unidades unit
                                           JOIN dbo.servicios_centro service WITH (READCOMMITTEDLOCK) ON service.centro_id = unit.centro_id AND service.servicio_codigo = unit.tipo_de_servicio
                                          WHERE unit.id = @UnitId AND unit.centro_id = @CenterId) THEN 1 ELSE 0 END
                """, new { CenterId = access.CenterId.Value, UnitId = unitId.Value }, transaction, cancellationToken: ct)))
        {
            throw new DomainValidationException("UNIT_SERVICE_NOT_OFFERED");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        if (!active)
        {
            // Desactivar la última unidad de Centro de Día activa apaga antes la asistencia, en la misma transacción (ADR 0020, punto 12; condiciones 6.5 del DPO): la fila de apagado la firma esta
            // Administración, sin confirmaciones, con su auditoría. El centro ya está bloqueado y el interruptor se lee con bloqueo; la base lo vuelve a exigir en TR_units_estado.
            await connection.ExecuteAsync(new CommandDefinition("""
                DECLARE @Number INT, @On BIT;
                SELECT TOP (1) @Number = numero, @On = activa FROM dbo.asistencia_centro WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @CenterId ORDER BY numero DESC;
                IF @On = 1
                   AND EXISTS (SELECT 1 FROM dbo.unidades WHERE id = @UnitId AND centro_id = @CenterId AND tipo_de_servicio = N'CENTRO_DE_DIA')
                   AND NOT EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                    WHERE centro_id = @CenterId AND id <> @UnitId AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA')
                BEGIN
                    INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                    VALUES (@SwitchId, @CenterId, @Number + 1, 0, 0, 0, @ActorId, N'ADMINISTRACION', @OccurredAt);
                    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                    VALUES (NEWID(), @ActorId, N'ADMINISTRACION', @CenterId, N'ATTENDANCE', @SwitchId, N'ATTENDANCE_CENTER_OFF', @OccurredAt);
                END;
                """, new { CenterId = access.CenterId.Value, UnitId = unitId.Value, SwitchId = Guid.NewGuid(), ActorId = access.AccountId.Value, OccurredAt = occurredAt.UtcDateTime },
                transaction, cancellationToken: ct));

            // Igual con las dos funciones de «Regreso a casa» (ADR 0021; script 0130, que lo vuelve a exigir en TR_units_estado): cada una encendida se apaga con su fila y su auditoría.
            foreach (var (function, resource, action) in new[]
                     {
                         ("COMO_VUELVE", "RETURN_HOME", "RETURN_MODE_OFF"),
                         ("RESTRICCION_ENTREGA", "DELIVERY_RESTRICTION", "DELIVERY_RESTRICTION_OFF"),
                     })
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    DECLARE @Number INT, @On BIT;
                    SELECT TOP (1) @Number = numero, @On = activa FROM dbo.regreso_funcion_centro WITH (UPDLOCK, HOLDLOCK)
                     WHERE centro_id = @CenterId AND funcion_codigo = @Function ORDER BY numero DESC;
                    IF @On = 1
                       AND EXISTS (SELECT 1 FROM dbo.unidades WHERE id = @UnitId AND centro_id = @CenterId AND tipo_de_servicio = N'CENTRO_DE_DIA')
                       AND NOT EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                        WHERE centro_id = @CenterId AND id <> @UnitId AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA')
                    BEGIN
                        INSERT INTO dbo.regreso_funcion_centro
                            (id, centro_id, funcion_codigo, numero, activa, confirma_informada, confirma_eipd, confirma_autoridad, confirma_personal, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                        VALUES (@SwitchId, @CenterId, @Function, @Number + 1, 0, 0, 0, 0, 0, @ActorId, N'ADMINISTRACION', @OccurredAt);
                        INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
                        VALUES (NEWID(), @ActorId, N'ADMINISTRACION', @CenterId, @Resource, @SwitchId, @Action, @OccurredAt);
                    END;
                    """, new
                    {
                        CenterId = access.CenterId.Value, UnitId = unitId.Value, Function = function, Resource = resource, Action = action,
                        SwitchId = Guid.NewGuid(), ActorId = access.AccountId.Value, OccurredAt = occurredAt.UtcDateTime,
                    }, transaction, cancellationToken: ct));
            }
        }

        await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE dbo.unidades SET estado = @StatusCode WHERE id = @UnitId AND centro_id = @CenterId",
            new { StatusCode = active ? "ACTIVE" : "INACTIVE", UnitId = unitId.Value, CenterId = access.CenterId.Value },
            transaction, cancellationToken: ct));
        await SqlProfessionalAccountRepository.AuditAsync(connection, transaction, access, "UNIT", unitId.Value,
            active ? "UNIT_ACTIVATE" : "UNIT_DEACTIVATE", occurredAt, unitId.Value, ct: ct);
        transaction.Commit();
    }

    internal static Task LockCenterAsync(SqlConnection connection, SqlTransaction transaction, AccountAdministrationAccess access, CancellationToken ct) =>
        LockCenterAsync(connection, transaction, access.CenterId, ct);

    internal static Task LockCenterAsync(SqlConnection connection, SqlTransaction transaction, CenterId centerId, CancellationToken ct) =>
        connection.ExecuteScalarAsync<Guid>(new CommandDefinition(
            "SELECT id FROM dbo.centros WITH (UPDLOCK, ROWLOCK) WHERE id = @CenterId",
            new { CenterId = centerId.Value }, transaction, cancellationToken: ct));

    /// <summary>Bloquea la unidad si está concedida, sin revocar, al ámbito de quien gestiona; si no, acceso denegado.</summary>
    private static async Task<UnitRow> LockUnitAsync(
        SqlConnection connection, SqlTransaction transaction, AccountAdministrationAccess access, UnitId unitId, CancellationToken ct) =>
        await connection.QuerySingleOrDefaultAsync<UnitRow>(new CommandDefinition("""
            SELECT unit.centro_id AS CenterId, unit.codigo AS Code, unit.nombre_visible AS Name, unit.estado AS StatusCode
              FROM dbo.unidades unit WITH (UPDLOCK, ROWLOCK)
             WHERE unit.id = @UnitId AND unit.centro_id = @CenterId
               AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil_unidad unit_scope
                            WHERE unit_scope.ambito_perfil_id = @ProfileScopeId AND unit_scope.centro_id = @CenterId
                              AND unit_scope.unidad_id = unit.id AND unit_scope.revocado_en IS NULL)
            """, new { UnitId = unitId.Value, CenterId = access.CenterId.Value, access.ProfileScopeId }, transaction, cancellationToken: ct))
        ?? throw new AccessDeniedException();

    /// <summary>Ninguna otra unidad del centro (Except es la propia, al renombrar) lleva ya ese nombre.</summary>
    private static async Task EnsureNameFreeAsync(
        SqlConnection connection, SqlTransaction transaction, AccountAdministrationAccess access, string name, UnitId? except, CancellationToken ct)
    {
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.unidades WHERE centro_id = @CenterId AND nombre_visible = @Name AND id <> @Except
                """, new { CenterId = access.CenterId.Value, Name = name, Except = except?.Value ?? Guid.Empty }, transaction, cancellationToken: ct)) > 0)
        {
            throw new DomainValidationException("UNIT_NAME_TAKEN");
        }
    }

    private sealed record UnitRow(Guid CenterId, string Code, string Name, string StatusCode);
}
