using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Structure;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Alta de un centro por el operador de plataforma (script 0026). Una sola transacción que:
///   1. vuelve a comprobar que quien opera tiene su ámbito de Plataforma vigente en el centro reservado, con la cuenta activa;
///   2. bloquea la fila del centro reservado (UPDLOCK), lo que ordena las altas simultáneas y hace fiable la comprobación de que el
///      código del centro y el identificador del administrador no se repiten;
///   3. escribe el centro, su primera unidad, la cuenta del primer administrador, su ámbito de Administración y la concesión de la
///      unidad, y deja su auditoría en dbo.eventos_auditoria, sin datos. Si algo falla, no queda nada.
/// </summary>
public sealed class SqlPlatformCenterRepository(SqlConnectionFactory connections, SessionPolicy sessionPolicy) : IPlatformCenterRepository
{
    private const string InsertAudit = """
        INSERT INTO dbo.eventos_auditoria
            (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @ActorId, 'PLATAFORMA', @CenterId, @UnitId, NULL, @ResourceType, @ResourceId, @Action, @OccurredAt);
        """;

    public async Task<CenterId> CreateCenterAsync(PlatformAccess access, Guid operationId, NewCenterData data, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureOperatorAsync(connection, transaction, access, ct);
        await connection.ExecuteScalarAsync<Guid>(new CommandDefinition(
            "SELECT id FROM dbo.centros WITH (UPDLOCK, ROWLOCK) WHERE id = @PlatformCenterId",
            new { PlatformCenterId = PlatformCenter.Id }, transaction, cancellationToken: ct));

        var previous = await connection.QuerySingleOrDefaultAsync<PreviousRow>(new CommandDefinition($"""
            SELECT center.codigo AS Code, center.nombre_visible AS Name,
                   (SELECT TOP (1) unit.codigo FROM dbo.unidades unit WHERE unit.centro_id = center.id ORDER BY unit.creado_en) AS UnitCode,
                   (SELECT TOP (1) account.sujeto_externo
                      FROM dbo.ambitos_perfil profile JOIN dbo.cuentas account ON account.id = profile.cuenta_id
                     WHERE profile.centro_id = center.id AND profile.perfil_codigo = 'ADMINISTRACION' ORDER BY profile.concedido_en) AS AdminSubject,
                   ISNULL((SELECT TOP (1) zone.zona_codigo FROM dbo.zonas_centro zone WHERE zone.centro_id = center.id ORDER BY zone.numero DESC), @DefaultZone) AS ZoneCode,
                   {CenterServiceCodes.ListSql} AS ServiceTypeCode
              FROM dbo.centros center WHERE center.id = @Id
            """, new { Id = operationId, DefaultZone = CenterTimeZoneRules.DefaultZoneCode }, transaction, cancellationToken: ct));
        if (previous is not null)
        {
            // Un código generado no forma parte de lo que se compara: el primero libre puede haber cambiado desde el primer envío.
            return (data.CenterCodeGenerated || string.Equals(previous.Code, data.CenterCode, StringComparison.OrdinalIgnoreCase))
                   && string.Equals(previous.Name, data.CenterName, StringComparison.Ordinal)
                   && string.Equals(previous.UnitCode, data.Unit.Code, StringComparison.OrdinalIgnoreCase)
                   && string.Equals(previous.AdminSubject, data.Administrator.Subject, StringComparison.OrdinalIgnoreCase)
                   && string.Equals(previous.ZoneCode, data.ZoneCode, StringComparison.Ordinal)
                   && string.Equals(previous.ServiceTypeCode, data.ServiceType.ToCode(), StringComparison.Ordinal)
                ? CenterId.From(operationId)
                : throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
        }

        // Las altas van en fila (UPDLOCK sobre el centro reservado), así que el código libre que se elige aquí no se lo quita nadie.
        // Un código escrito que ya existe es un conflicto; uno derivado del nombre recibe -2, -3… (el reservado cuenta como ocupado).
        var taken = (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT codigo FROM dbo.centros WHERE codigo = @Code OR codigo LIKE @Code + N'-%'",
            new { Code = data.CenterCode }, transaction, cancellationToken: ct))).ToHashSet(StringComparer.OrdinalIgnoreCase);
        taken.Add(PlatformCenter.Code);
        var centerCode = data.CenterCodeGenerated
            ? CenterUnit.CodeCandidates(data.CenterCode).FirstOrDefault(candidate => !taken.Contains(candidate))
            : taken.Contains(data.CenterCode) ? null : data.CenterCode;
        if (centerCode is null)
        {
            throw new DomainValidationException("CENTER_CODE_TAKEN");
        }

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                "SELECT COUNT(*) FROM dbo.cuentas WHERE sujeto_externo = @Subject", new { data.Administrator.Subject }, transaction, cancellationToken: ct)) > 0)
        {
            throw new DomainValidationException("ACCOUNT_SUBJECT_TAKEN");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var unitId = Guid.NewGuid();
        var adminId = Guid.NewGuid();
        var profileScopeId = Guid.NewGuid();
        var parameters = new
        {
            CenterId = operationId, UnitId = unitId, AdminId = adminId, ProfileScopeId = profileScopeId, ActorId = access.AccountId.Value,
            CenterCode = centerCode, CenterName = data.CenterName, ServiceType = data.ServiceType.ToCode(), UnitCode = data.Unit.Code, UnitName = data.Unit.Name,
            data.Administrator.Subject, AdminName = data.Administrator.DisplayName, OccurredAt = occurredAt,
        };
        try
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.centros (id, codigo, nombre_visible, estado, creado_en) VALUES (@CenterId, @CenterCode, @CenterName, 'ACTIVE', @OccurredAt);
                -- El servicio elegido (script 0126, ADR 0020): la lista y su línea de constancia las escribe un procedimiento con permisos del dueño que comprueba que quien llama es Plataforma.
                EXEC dbo.fijar_servicio_inicial_centro @CenterId, @ServiceType, @ActorId;
                -- La primera unidad toma el servicio del centro, con su línea de alta en el mismo instante que la unidad.
                INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio) VALUES (@UnitId, @CenterId, @UnitCode, @UnitName, 'ACTIVE', @OccurredAt, @ServiceType);
                INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
                SELECT NEWID(), centro_id, id, 1, tipo_de_servicio, N'ALTA', @ActorId, N'PLATAFORMA', creado_en FROM dbo.unidades WHERE id = @UnitId;
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en) VALUES (@AdminId, @Subject, @AdminName, 'ACTIVE', @OccurredAt);
                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (@ProfileScopeId, @AdminId, @CenterId, 'ADMINISTRACION', 'ACTIVE', @OccurredAt, @ActorId);
                INSERT INTO dbo.ambitos_perfil_unidad (id, ambito_perfil_id, centro_id, unidad_id, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @ProfileScopeId, @CenterId, @UnitId, @OccurredAt, @ActorId);
                """, parameters, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            throw new DomainValidationException(error.Message.Contains("UX_centers_code", StringComparison.Ordinal)
                ? "CENTER_CODE_TAKEN"
                : "ACCOUNT_SUBJECT_TAKEN");
        }

        // La zona horaria elegida al crear el centro (script 0109): la fila 1 de su historia.
        await SqlCenterTimeZones.InsertCreationAsync(connection, transaction, CenterId.From(operationId), data.ZoneCode, access, occurredAt, ct);
        // El horario inicial de los comunicados (script 0114): todo centro tiene su fila desde que existe, según su servicio (ya en la lista). Lo hace un procedimiento con permisos del dueño que comprueba que quien llama es Plataforma.
        await connection.ExecuteAsync(new CommandDefinition("EXEC dbo.fijar_horario_inicial_centro @CenterId", new { CenterId = operationId }, transaction, cancellationToken: ct));
        // Los plazos de partida de los hitos del proceso (script 0119): igual que el horario, un centro tiene sus filas desde que existe y lo hace un procedimiento con permisos del dueño.
        await connection.ExecuteAsync(new CommandDefinition("EXEC dbo.fijar_plazos_iniciales_centro @CenterId", new { CenterId = operationId }, transaction, cancellationToken: ct));

        if (data.Logo is not null)
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.logos_centro (centro_id, tipo, contenido, actualizado_por_cuenta_id, actualizado_por_perfil, actualizado_en)
                VALUES (@CenterId, @Type, @Content, @ActorId, 'PLATAFORMA', @OccurredAt);
                """, new
            {
                CenterId = operationId, data.Logo.Type, data.Logo.Content, ActorId = access.AccountId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
        }

        await AuditAsync(connection, transaction, access, operationId, null, "CENTER", operationId, "CENTER_CREATE", occurredAt, ct);
        if (data.Logo is not null)
        {
            await AuditAsync(connection, transaction, access, operationId, null, "CENTER", operationId, "CENTER_LOGO_SET", occurredAt, ct);
        }
        await AuditAsync(connection, transaction, access, operationId, unitId, "UNIT", unitId, "UNIT_CREATE", occurredAt, ct);
        await AuditAsync(connection, transaction, access, operationId, null, "ACCOUNT", adminId, "ACCOUNT_CREATE", occurredAt, ct);
        await AuditAsync(connection, transaction, access, operationId, null, "PROFILE_SCOPE", profileScopeId, "PROFILE_SCOPE_GRANT", occurredAt, ct);
        await AuditAsync(connection, transaction, access, operationId, unitId, "PROFILE_SCOPE", profileScopeId, "PROFILE_UNIT_GRANT", occurredAt, ct);
        // El primer administrador de un centro es su Administración principal (script 0047).
        await SqlAdministrationScope.AppendPrincipalChangeAsync(
            connection, transaction, CenterId.From(operationId), profileScopeId, true, access.AccountId, "PLATAFORMA", occurredAt, ct);
        transaction.Commit();
        return CenterId.From(operationId);
    }

    public async Task SetAdministrationPrincipalAsync(
        PlatformAccess access, CenterId centerId, Guid profileScopeId, bool principal, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureOperatorAsync(connection, transaction, access, ct);
        await SqlAdministrationScope.EnsureAdministrationScopeAsync(connection, transaction, centerId, profileScopeId, ct);
        await SqlAdministrationScope.AppendPrincipalChangeAsync(
            connection, transaction, centerId, profileScopeId, principal, access.AccountId, "PLATAFORMA", DateTimeOffset.UtcNow, ct);
        transaction.Commit();
    }

    public async Task ChangeMultiCenterAccountStatusAsync(
        PlatformAccess access, AccountId accountId, AccountStatus status, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureOperatorAsync(connection, transaction, access, ct);
        if (accountId == access.AccountId)
        {
            throw new DomainValidationException("ACCOUNT_SELF_CHANGE");
        }

        var current = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition("""
            SELECT account.estado FROM dbo.cuentas account WITH (UPDLOCK, ROWLOCK)
             WHERE account.id = @AccountId
               AND (SELECT COUNT(DISTINCT profile.centro_id) FROM dbo.ambitos_perfil profile
                     WHERE profile.cuenta_id = account.id AND profile.estado = 'ACTIVE') >= 2
            """, new { AccountId = accountId.Value }, transaction, cancellationToken: ct))
            ?? throw new DomainValidationException("ACCOUNT_INVALID");
        if (EnumCode.ParseCode<AccountStatus>(current) == status)
        {
            throw new DomainValidationException("ACCOUNT_CHANGE_CONFLICT");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        await connection.ExecuteAsync(new CommandDefinition("UPDATE dbo.cuentas SET estado = @Status WHERE id = @AccountId",
            new { AccountId = accountId.Value, Status = status.ToCode() }, transaction, cancellationToken: ct));
        // Suspender cierra sus sesiones abiertas, para que reactivar la cuenta no las devuelva; al reactivarla se cierran también las que quedaran abiertas (script 0144).
        // Sin auditoría por sesión: ya consta la suspensión o la reactivación.
        await SqlSessionStore.CloseByActionAsync(
            connection, transaction, accountId, SessionCloseReason.Suspension, occurredAt.UtcDateTime, sessionPolicy.IdleTimeout, ct);
        await AuditInEveryCenterAsync(status == AccountStatus.Suspended ? "ACCOUNT_SUSPEND" : "ACCOUNT_ACTIVATE");
        if (await SqlProfessionalAccountRepository.CancelLiveInvitationAsync(connection, transaction, accountId.Value, occurredAt, ct))
        {
            await AuditInEveryCenterAsync("ACCOUNT_INVITATION_CANCEL");
        }
        transaction.Commit();

        // Cada centro en el que trabaja la cuenta lo ve en su auditoría.
        Task AuditInEveryCenterAsync(string action) => connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
            SELECT NEWID(), @ActorId, 'PLATAFORMA', scope.centro_id, 'ACCOUNT', @AccountId, @Action, @OccurredAt
              FROM (SELECT DISTINCT centro_id FROM dbo.ambitos_perfil WHERE cuenta_id = @AccountId AND estado = 'ACTIVE') scope;
            """, new { AccountId = accountId.Value, ActorId = access.AccountId.Value, Action = action, OccurredAt = occurredAt },
            transaction, cancellationToken: ct));
    }

    public async Task AddUnitToAdministrationAsync(
        PlatformAccess access, CenterId centerId, Guid profileScopeId, UnitId unitId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureOperatorAsync(connection, transaction, access, ct);
        await SqlAdministrationScope.AddUnitAsync(
            connection, transaction, centerId, profileScopeId, unitId, access.AccountId, "PLATAFORMA", DateTimeOffset.UtcNow, ct);
        transaction.Commit();
    }

    /// <summary>Quien opera sigue teniendo su ámbito de Plataforma vigente en el centro reservado, con la cuenta y el centro
    /// activos; si no, acceso denegado.</summary>
    internal static async Task EnsureOperatorAsync(SqlConnection connection, SqlTransaction? transaction, PlatformAccess access, CancellationToken ct)
    {
        var allowed = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*)
              FROM dbo.cuentas account
              JOIN dbo.ambitos_perfil profile ON profile.cuenta_id = account.id AND profile.id = @ProfileScopeId
                   AND profile.centro_id = @PlatformCenterId AND profile.perfil_codigo = 'PLATAFORMA'
                   AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
              JOIN dbo.centros center ON center.id = profile.centro_id AND center.estado = 'ACTIVE'
             WHERE account.id = @AccountId AND account.estado = 'ACTIVE'
            """, new { access.ProfileScopeId, PlatformCenterId = PlatformCenter.Id, AccountId = access.AccountId.Value },
            transaction, cancellationToken: ct));
        if (allowed == 0)
        {
            throw new AccessDeniedException();
        }
    }

    private static Task AuditAsync(
        SqlConnection connection, SqlTransaction transaction, PlatformAccess access, Guid centerId, Guid? unitId, string resourceType,
        Guid resourceId, string action, DateTimeOffset occurredAt, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(InsertAudit, new
        {
            ActorId = access.AccountId.Value, CenterId = centerId, UnitId = unitId, ResourceType = resourceType, ResourceId = resourceId,
            Action = action, OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));

    private sealed record PreviousRow(string Code, string Name, string? UnitCode, string? AdminSubject, string ZoneCode, string? ServiceTypeCode);
}
