using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Domain.Families;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// ADM-08 a ADM-11 (script 0022): familiares, autorizaciones y contacto urgente de un residente ya autorizado. Cada
/// escritura va en una transacción con su evento en dbo.eventos_auditoria, sin los datos. Las autorizaciones y las
/// designaciones de contacto se cuentan por número (UX_fac_numero, UX_rcu_numero): si el número no es el que tenía la
/// pantalla, otro cambio se ha adelantado (conflicto).
/// </summary>
public sealed class SqlResidentFamilyRepository(SqlConnectionFactory connections, SessionPolicy sessionPolicy) : IResidentFamilyRepository
{
    private const string InsertAudit = """
        INSERT INTO dbo.eventos_auditoria
            (id, cuenta_id, perfil_activo, centro_id, unidad_id, residente_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @AccountId, 'ADMINISTRACION', @CenterId, @UnitId, @ResidentId, @ResourceType, @ResourceId, @Action, @OccurredAt);
        """;

    private const string MemberForUpdateSql = """
        SELECT f.id AS FamilyId, f.nombre_visible AS DisplayName, link.relacion AS Relationship, f.telefono AS Phone, f.correo AS Email,
               link.es_referente AS IsReferent, link.es_tutor_legal AS IsLegalGuardian,
               f.correo_confirmado_en AS EmailConfirmedAt, f.correo_confirmado_por_cuenta_id AS EmailConfirmedBy
          FROM dbo.residentes_familiares link WITH (UPDLOCK, ROWLOCK)
          JOIN dbo.familiares f WITH (UPDLOCK, ROWLOCK) ON f.id = link.familiar_id AND f.centro_id = link.centro_id
         WHERE link.id = @LinkId AND link.residente_id = @ResidentId AND link.centro_id = @CenterId AND link.desvinculado_en IS NULL
        """;

    /// <summary>Una fila más de auditoría sobre el familiar (solo identificadores; nunca la dirección), en la misma transacción que el cambio.</summary>
    private static Task AuditFamilyAsync(
        SqlConnection connection, SqlTransaction transaction, AdministrativeResidentTarget target, Guid familyId, string action,
        DateTimeOffset occurredAt, CancellationToken ct) =>
        connection.ExecuteAsync(new CommandDefinition(InsertAudit, new
        {
            AccountId = target.AccountId.Value, CenterId = target.CenterId.Value, UnitId = target.UnitId.Value, ResidentId = target.ResidentId.Value,
            ResourceType = "FAMILY_MEMBER", ResourceId = familyId, Action = action, OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));

    public async Task<Guid> AddAsync(
        AdministrativeResidentTarget target, Guid operationId, FamilyMemberData data, bool confirmEmail = false, CancellationToken ct = default)
    {
        if (confirmEmail && data.Email is null)
        {
            throw new DomainValidationException(FamilyMember.InvalidCode);
        }

        using var connection = await connections.OpenAsync(ct);
        var previous = await FindAddedLinkAsync(connection, null, target, operationId, ct);
        if (previous is not null)
        {
            return previous.Value;
        }

        var linkId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.familiares (id, centro_id, nombre_visible, telefono, correo, creado_por_cuenta_id, creado_en, correo_confirmado_en, correo_confirmado_por_cuenta_id)
                VALUES (@FamilyId, @CenterId, @DisplayName, @Phone, @Email, @AccountId, @OccurredAt, @ConfirmedAt, @ConfirmedBy);

                INSERT INTO dbo.residentes_familiares
                    (id, centro_id, residente_id, familiar_id, relacion, es_referente, es_tutor_legal, vinculado_por_cuenta_id, vinculado_en)
                VALUES (@LinkId, @CenterId, @ResidentId, @FamilyId, @Relationship, @IsReferent, @IsLegalGuardian, @AccountId, @OccurredAt);

                {InsertAudit}
                """, new
            {
                FamilyId = operationId, LinkId = linkId, data.DisplayName, data.Phone, data.Email, data.Relationship, data.IsReferent, data.IsLegalGuardian,
                AccountId = target.AccountId.Value, CenterId = target.CenterId.Value, UnitId = target.UnitId.Value,
                ResidentId = target.ResidentId.Value, ResourceType = "FAMILY_MEMBER", ResourceId = operationId,
                Action = "FAMILY_MEMBER_CREATE", OccurredAt = occurredAt,
                ConfirmedAt = confirmEmail ? occurredAt.UtcDateTime : (DateTime?)null, ConfirmedBy = confirmEmail ? target.AccountId.Value : (Guid?)null,
            }, transaction, cancellationToken: ct));
            if (confirmEmail)
            {
                await AuditFamilyAsync(connection, transaction, target, operationId, "FAMILY_EMAIL_CONFIRM", occurredAt, ct);
            }

            transaction.Commit();
            return linkId;
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            // PK_familiares: un reenvío simultáneo del mismo formulario ya lo creó.
            transaction.Rollback();
            return await FindAddedLinkAsync(connection, null, target, operationId, ct)
                ?? throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
        }
    }

    public async Task<Guid> LinkExistingAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid operationId, Guid familyId, string relationship,
        CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var parameters = new
        {
            ProfileScopeId = profileScopeId, CenterId = target.CenterId.Value, ResidentId = target.ResidentId.Value, FamilyId = familyId,
            LinkId = operationId, Relationship = relationship, AccountId = target.AccountId.Value, UnitId = target.UnitId.Value,
            ResourceType = "FAMILY_MEMBER", ResourceId = familyId, Action = "FAMILY_MEMBER_LINK", OccurredAt = DateTimeOffset.UtcNow,
        };
        var previous = await connection.QuerySingleOrDefaultAsync<LinkRow>(new CommandDefinition("""
            SELECT residente_id AS ResidentId, familiar_id AS FamilyId, relacion AS Relationship
              FROM dbo.residentes_familiares WHERE id = @LinkId AND centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct));
        if (previous is not null)
        {
            // Un reenvío del mismo formulario no duplica el vínculo; el mismo identificador con otros datos es otra petición.
            return previous.ResidentId == target.ResidentId.Value && previous.FamilyId == familyId
                && string.Equals(previous.Relationship, relationship, StringComparison.Ordinal)
                ? operationId
                : throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
        }

        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                $"SELECT COUNT(*) FROM ({SqlAdministracionResidentDirectory.LinkableFamilySelect}) linkable WHERE linkable.FamilyId = @FamilyId",
                parameters, transaction, cancellationToken: ct)) == 0)
        {
            // Ya vinculado a este residente es un conflicto (la ficha lo enseña); cualquier otro motivo, acceso denegado sin distinguir.
            throw await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.residentes_familiares
                 WHERE residente_id = @ResidentId AND familiar_id = @FamilyId AND centro_id = @CenterId AND desvinculado_en IS NULL
                """, parameters, transaction, cancellationToken: ct)) > 0
                ? (Exception)new DomainValidationException("FAMILY_MEMBER_CONFLICT")
                : new AccessDeniedException();
        }

        try
        {
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.residentes_familiares
                    (id, centro_id, residente_id, familiar_id, relacion, vinculado_por_cuenta_id, vinculado_en)
                VALUES (@LinkId, @CenterId, @ResidentId, @FamilyId, @Relationship, @AccountId, @OccurredAt);

                {InsertAudit}
                """, parameters, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            // UX_rfa_par: otro vínculo del mismo par se adelantó.
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        transaction.Commit();
        return operationId;
    }

    /// <summary>confirmEmail es la casilla «Dirección confirmada con la familia» (CJ, 2026-11-02): solo cuenta si hay correo y lo confirma como está en este guardado. Si el
    /// correo cambia o se quita, la confirmación anterior se pierde (la base de datos lo garantiza aunque este código no lo hiciera, script 0084); si no cambia, se conserva.</summary>
    public async Task<FamilyEmailChanged?> UpdateAsync(
        AdministrativeResidentTarget target, Guid linkId, FamilyMemberData data, string expectedVersion, bool confirmEmail = false,
        bool emailGivesAccess = false, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureNotAnonymizedAsync(connection, transaction, linkId, target.CenterId.Value, ct);
        var current = await connection.QuerySingleOrDefaultAsync<MemberRow>(new CommandDefinition(MemberForUpdateSql,
            new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct))
            ?? throw new AccessDeniedException();
        var currentData = new FamilyMemberData(current.DisplayName, current.Relationship, current.Phone, current.Email, current.IsReferent, current.IsLegalGuardian);
        if (!string.Equals(currentData.Version, expectedVersion, StringComparison.Ordinal))
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        var emailChanged = !string.Equals(current.Email, data.Email, StringComparison.Ordinal);
        var wasConfirmed = current.EmailConfirmedAt is not null;
        if (confirmEmail && data.Email is null)
        {
            throw new DomainValidationException(FamilyMember.InvalidCode);
        }

        // Confirmar ahora: la casilla marcada sobre una dirección nueva o que aún no estaba confirmada. Con la misma ya confirmada no hay nada que hacer.
        var confirmNow = confirmEmail && (emailChanged || !wasConfirmed);
        var sameData = currentData.SameAs(data);
        if (sameData && !confirmNow)
        {
            throw new DomainValidationException(FamilyMember.InvalidCode);
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var keepConfirmation = !confirmNow && wasConfirmed && !emailChanged;
        await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE dbo.familiares SET nombre_visible = @DisplayName, telefono = @Phone, correo = @Email,
                   correo_confirmado_en = @ConfirmedAt, correo_confirmado_por_cuenta_id = @ConfirmedBy
             WHERE id = @FamilyId AND centro_id = @CenterId;

            UPDATE dbo.residentes_familiares SET relacion = @Relationship, es_referente = @IsReferent, es_tutor_legal = @IsLegalGuardian
             WHERE id = @LinkId AND centro_id = @CenterId;
            """, new
        {
            current.FamilyId, LinkId = linkId, data.DisplayName, data.Phone, data.Email, data.Relationship, data.IsReferent, data.IsLegalGuardian,
            CenterId = target.CenterId.Value,
            ConfirmedAt = confirmNow ? occurredAt.UtcDateTime : keepConfirmation ? current.EmailConfirmedAt : null,
            ConfirmedBy = confirmNow ? target.AccountId.Value : keepConfirmation ? current.EmailConfirmedBy : null,
        }, transaction, cancellationToken: ct));
        if (!sameData)
        {
            await AuditFamilyAsync(connection, transaction, target, current.FamilyId, "FAMILY_MEMBER_UPDATE", occurredAt, ct);
        }

        if (emailChanged)
        {
            await AuditFamilyAsync(connection, transaction, target, current.FamilyId, "FAMILY_EMAIL_CHANGE", occurredAt, ct);
        }

        if (confirmNow)
        {
            await AuditFamilyAsync(connection, transaction, target, current.FamilyId, "FAMILY_EMAIL_CONFIRM", occurredAt, ct);
        }
        else if (wasConfirmed && !keepConfirmation)
        {
            await AuditFamilyAsync(connection, transaction, target, current.FamilyId, "FAMILY_EMAIL_UNCONFIRM", occurredAt, ct);
        }

        // Cambiar solo las mayúsculas no cambia el buzón: el código se resume con la dirección en minúsculas.
        var previous = current.Email?.Trim();
        var accessEnded = emailGivesAccess && !string.IsNullOrEmpty(previous)
            && !string.Equals(previous, data.Email?.Trim(), StringComparison.OrdinalIgnoreCase)
            && await EndFamilyAccessAsync(connection, transaction, current.FamilyId, target.CenterId.Value, occurredAt.UtcDateTime, sessionPolicy.IdleTimeout, ct);

        transaction.Commit();
        return accessEnded ? new FamilyEmailChanged(current.FamilyId, previous!) : null;
    }

    /// <summary>Si el familiar tiene una cuenta que solo es de familia (la que entra con el código), cierra sus sesiones y anula su código sin usar, en la
    /// transacción del cambio de dirección. Devuelve si la tenía. FORCESEEK: buscar por la cuenta, sin bloquear las filas de otras. Las sesiones se cierran con la
    /// regla de <see cref="SqlSessionStore.CloseByActionAsync"/>, que tampoco deja el cierre antes de la apertura.</summary>
    private static async Task<bool> EndFamilyAccessAsync(
        SqlConnection connection, SqlTransaction transaction, Guid familyId, Guid centerId, DateTime now, TimeSpan idleTimeout, CancellationToken ct)
    {
        var accountId = await connection.ExecuteScalarAsync<Guid?>(new CommandDefinition("""
            SELECT f.cuenta_id
              FROM dbo.familiares f
             WHERE f.id = @FamilyId AND f.centro_id = @CenterId
               AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil p WHERE p.cuenta_id = f.cuenta_id AND p.estado = 'ACTIVE' AND p.perfil_codigo = 'FAMILIAR')
               AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil p WHERE p.cuenta_id = f.cuenta_id AND p.estado = 'ACTIVE' AND p.perfil_codigo <> 'FAMILIAR')
            """, new { FamilyId = familyId, CenterId = centerId }, transaction, cancellationToken: ct));
        if (accountId is null)
        {
            return false;
        }

        await SqlSessionStore.CloseByActionAsync(connection, transaction, AccountId.From(accountId.Value), SessionCloseReason.CambioCorreo, now, idleTimeout, ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE code SET resumen = NULL, cerrado_en = @Now, motivo_cierre = N'ANULADO'
              FROM dbo.codigos_acceso_correo code WITH (FORCESEEK)
             WHERE code.cuenta_id = @AccountId AND code.cerrado_en IS NULL;
            """, new { AccountId = accountId, Now = now }, transaction, cancellationToken: ct));
        return true;
    }

    /// <summary>La baja es de la persona en el centro (script 0123): una sola fila, con su auditoría y sin tocar el correo ni su confirmación. Se bloquea la ficha antes de
    /// comparar, así que de dos pulsaciones a la vez gana una y la otra recibe FAMILY_MEMBER_CONFLICT.</summary>
    public async Task SetNoticesOptOutAsync(
        AdministrativeResidentTarget target, Guid linkId, bool optOut, DateTimeOffset? seenOptOutAt, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureNotAnonymizedAsync(connection, transaction, linkId, target.CenterId.Value, ct);
        var current = await connection.QuerySingleOrDefaultAsync<NoticesRow>(new CommandDefinition("""
            SELECT f.id AS FamilyId, f.avisos_baja_en AS OptedOutAt
              FROM dbo.residentes_familiares link WITH (UPDLOCK, ROWLOCK)
              JOIN dbo.familiares f WITH (UPDLOCK, ROWLOCK) ON f.id = link.familiar_id AND f.centro_id = link.centro_id
             WHERE link.id = @LinkId AND link.residente_id = @ResidentId AND link.centro_id = @CenterId AND link.desvinculado_en IS NULL
            """, new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct))
            ?? throw new AccessDeniedException();
        if (current.OptedOutAt != seenOptOutAt?.UtcDateTime || (current.OptedOutAt is not null) == optOut)
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.familiares SET avisos_baja_en = @OptedOutAt, avisos_baja_por_cuenta_id = @OptedOutBy
             WHERE id = @FamilyId AND centro_id = @CenterId
            """, new
        {
            current.FamilyId, CenterId = target.CenterId.Value, OptedOutAt = optOut ? occurredAt.UtcDateTime : (DateTime?)null,
            OptedOutBy = optOut ? target.AccountId.Value : (Guid?)null,
        }, transaction, cancellationToken: ct));
        await AuditFamilyAsync(connection, transaction, target, current.FamilyId, optOut ? "FAMILY_NOTICES_OPT_OUT" : "FAMILY_NOTICES_OPT_IN", occurredAt, ct);
        transaction.Commit();
    }

    /// <summary>Quita la confirmación de la dirección (dirección dudosa, un aviso que llegó a quien no debía) sin tocar nada más. Con la versión que vio quien la quita; si
    /// la dirección ya no estaba confirmada, FAMILY_MEMBER_CONFLICT. No es la forma de dejar de recibir avisos: para eso está la baja (SetNoticesOptOutAsync).</summary>
    public async Task RemoveEmailConfirmationAsync(
        AdministrativeResidentTarget target, Guid linkId, string expectedVersion, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureNotAnonymizedAsync(connection, transaction, linkId, target.CenterId.Value, ct);
        var current = await connection.QuerySingleOrDefaultAsync<MemberRow>(new CommandDefinition(MemberForUpdateSql,
            new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct))
            ?? throw new AccessDeniedException();
        var currentData = new FamilyMemberData(current.DisplayName, current.Relationship, current.Phone, current.Email, current.IsReferent, current.IsLegalGuardian);
        if (!string.Equals(currentData.Version, expectedVersion, StringComparison.Ordinal) || current.EmailConfirmedAt is null)
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.familiares SET correo_confirmado_en = NULL, correo_confirmado_por_cuenta_id = NULL
             WHERE id = @FamilyId AND centro_id = @CenterId
            """, new { current.FamilyId, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct));
        await AuditFamilyAsync(connection, transaction, target, current.FamilyId, "FAMILY_EMAIL_UNCONFIRM", DateTimeOffset.UtcNow, ct);
        transaction.Commit();
    }

    public async Task<int> ChangeAuthorizationAsync(
        AdministrativeResidentTarget target, Guid linkId, FamilyAuthorizationChange change, DateOnly? validUntil, string? reason,
        int expectedChanges, DateOnly today, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureNotAnonymizedAsync(connection, transaction, linkId, target.CenterId.Value, ct);
        var parameters = new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value };
        var linked = await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.residentes_familiares WITH (UPDLOCK, ROWLOCK)
             WHERE id = @LinkId AND residente_id = @ResidentId AND centro_id = @CenterId AND desvinculado_en IS NULL
            """, parameters, transaction, cancellationToken: ct));
        if (linked == 0)
        {
            throw new AccessDeniedException();
        }

        var latest = await connection.QuerySingleOrDefaultAsync<AuthorizationRow>(new CommandDefinition("""
            SELECT TOP 1 numero AS Number, estado_codigo AS StatusCode, valida_hasta AS ValidUntil
              FROM dbo.familiares_autorizaciones_cambios
             WHERE vinculo_id = @LinkId AND centro_id = @CenterId
             ORDER BY numero DESC
            """, parameters, transaction, cancellationToken: ct));
        var changes = latest?.Number ?? 0;
        if (changes != expectedChanges)
        {
            throw new DomainValidationException("FAMILY_AUTHORIZATION_CONFLICT");
        }

        FamilyAuthorizationStatus? effective = latest is null
            ? null
            : FamilyAuthorizationRules.Effective(
                EnumCode.ParseCode<FamilyAuthorizationStatus>(latest.StatusCode),
                latest.ValidUntil is { } until ? DateOnly.FromDateTime(until) : null, today);
        var (status, newValidUntil, newReason) = FamilyAuthorizationRules.Validate(effective, change, validUntil, reason, today);
        var number = changes + 1;
        try
        {
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.familiares_autorizaciones_cambios
                    (id, centro_id, vinculo_id, numero, estado_codigo, valida_hasta, motivo, registrado_por_cuenta_id,
                     registrado_por_perfil, registrado_en)
                VALUES (NEWID(), @CenterId, @LinkId, @Number, @StatusCode, @ValidUntil, @Reason, @AccountId, 'ADMINISTRACION', @OccurredAt);

                {InsertAudit}
                """, new
            {
                LinkId = linkId, Number = number, StatusCode = status.ToCode(), ValidUntil = newValidUntil, Reason = newReason,
                AccountId = target.AccountId.Value, CenterId = target.CenterId.Value, UnitId = target.UnitId.Value,
                ResidentId = target.ResidentId.Value, ResourceType = "FAMILY_AUTHORIZATION", ResourceId = linkId,
                Action = "FAMILY_AUTHORIZATION_CHANGE", OccurredAt = DateTimeOffset.UtcNow,
            }, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            throw new DomainValidationException("FAMILY_AUTHORIZATION_CONFLICT");
        }

        transaction.Commit();
        return number;
    }

    public async Task GrantPortalAccessAsync(
        AdministrativeResidentTarget target, Guid linkId, string subject, bool requireEmail = false, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await EnsureNotAnonymizedAsync(connection, transaction, linkId, target.CenterId.Value, ct);
        // El bloqueo del familiar ordena dos altas simultáneas de su acceso: la segunda ya lo ve con cuenta.
        var family = await connection.QuerySingleOrDefaultAsync<PortalFamilyRow>(new CommandDefinition("""
            SELECT f.id AS FamilyId, f.nombre_visible AS DisplayName, f.cuenta_id AS AccountId, f.correo AS Email
              FROM dbo.residentes_familiares link
              JOIN dbo.familiares f WITH (UPDLOCK, ROWLOCK) ON f.id = link.familiar_id AND f.centro_id = link.centro_id
             WHERE link.id = @LinkId AND link.residente_id = @ResidentId AND link.centro_id = @CenterId AND link.desvinculado_en IS NULL
            """, new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct))
            ?? throw new AccessDeniedException();
        if (family.AccountId is not null)
        {
            throw new DomainValidationException("FAMILY_PORTAL_ACCESS_CONFLICT");
        }

        if (requireEmail && string.IsNullOrWhiteSpace(family.Email))
        {
            throw new DomainValidationException(FamilyAccessCodes.EmailRequired);
        }

        var accountId = Guid.NewGuid();
        var occurredAt = DateTimeOffset.UtcNow;
        try
        {
            await connection.ExecuteAsync(new CommandDefinition($"""
                INSERT INTO dbo.cuentas (id, sujeto_externo, nombre_visible, estado, creado_en)
                VALUES (@NewAccountId, @Subject, @DisplayName, 'ACTIVE', @OccurredAt);

                INSERT INTO dbo.ambitos_perfil (id, cuenta_id, centro_id, perfil_codigo, estado, concedido_en, concedido_por_cuenta_id)
                VALUES (NEWID(), @NewAccountId, @CenterId, 'FAMILIAR', 'ACTIVE', @OccurredAt, @AccountId);

                UPDATE dbo.familiares SET cuenta_id = @NewAccountId WHERE id = @FamilyId AND centro_id = @CenterId;

                {InsertAudit}
                """, new
            {
                NewAccountId = accountId, Subject = subject, family.DisplayName, family.FamilyId, AccountId = target.AccountId.Value,
                CenterId = target.CenterId.Value, UnitId = target.UnitId.Value, ResidentId = target.ResidentId.Value,
                ResourceType = "FAMILY_MEMBER", ResourceId = family.FamilyId, Action = "FAMILY_PORTAL_ACCESS_GRANT", OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            // Otra cuenta se ha llevado el usuario (el índice único de sujeto_externo).
            throw new DomainValidationException("ACCOUNT_SUBJECT_TAKEN");
        }

        transaction.Commit();
    }

    public async Task<int> DesignateEmergencyContactAsync(
        AdministrativeResidentTarget target, IReadOnlyList<Guid> linkIds, int expectedDesignations, string? noContactReason = null,
        CancellationToken ct = default)
    {
        var wanted = linkIds.Distinct().ToList();
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var parameters = new { ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value };
        // El bloqueo del residente ordena las designaciones simultáneas.
        await connection.ExecuteAsync(new CommandDefinition("""
            SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId AND centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct));
        foreach (var wantedLink in wanted)
        {
            // Tras el bloqueo del residente: si una anonimización simultánea terminó antes, se ve aquí.
            await EnsureNotAnonymizedAsync(connection, transaction, wantedLink, target.CenterId.Value, ct);
        }

        var designations = (await connection.QueryAsync<DesignationRow>(new CommandDefinition("""
            SELECT numero AS Number, accion_codigo AS Action, vinculo_id AS LinkId
              FROM dbo.residentes_contacto_urgente
             WHERE residente_id = @ResidentId AND centro_id = @CenterId
             ORDER BY numero
            """, parameters, transaction, cancellationToken: ct))).ToList();
        var number = designations.Count == 0 ? 0 : designations[^1].Number;
        if (number != expectedDesignations)
        {
            throw new DomainValidationException("EMERGENCY_CONTACT_CONFLICT");
        }

        if (wanted.Count > 0 && await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*) FROM dbo.residentes_familiares
                 WHERE id IN @LinkIds AND residente_id = @ResidentId AND centro_id = @CenterId AND desvinculado_en IS NULL
                """, new { LinkIds = wanted, parameters.ResidentId, parameters.CenterId }, transaction, cancellationToken: ct)) != wanted.Count)
        {
            throw new AccessDeniedException();
        }

        var current = EmergencyContactSet.Current(designations.Select(d => (d.Action, d.LinkId)));
        // Quitar a todos deja al residente sin contacto urgente, con su motivo (CJ, 2026-10-10): una sola designación SIN_CONTACTO. También se
        // puede anotar el motivo en un residente que nunca tuvo ninguno. Repetirlo, o sin motivo, no es un cambio válido.
        var alreadyWithoutContact = designations.Count > 0 && designations[^1].Action == EmergencyContactSet.NoContact;
        List<(string Action, Guid? LinkId)> changes = wanted.Count == 0
            ? (!alreadyWithoutContact && !string.IsNullOrWhiteSpace(noContactReason) ? [(EmergencyContactSet.NoContact, null)] : [])
            : current.Where(c => !wanted.Contains(c)).Select(c => (EmergencyContactSet.Remove, (Guid?)c))
                .Concat(wanted.Where(w => !current.Contains(w)).Select(w => (EmergencyContactSet.Add, (Guid?)w))).ToList();
        if (changes.Count == 0)
        {
            // Designar los que ya están, o quitar cuando no hay ninguno o sin motivo.
            throw new DomainValidationException("EMERGENCY_CONTACT_INVALID");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        try
        {
            foreach (var (action, linkId) in changes)
            {
                await connection.ExecuteAsync(new CommandDefinition($"""
                    INSERT INTO dbo.residentes_contacto_urgente
                        (id, centro_id, residente_id, numero, vinculo_id, accion_codigo, motivo, designado_por_cuenta_id, designado_por_perfil, designado_en)
                    VALUES (NEWID(), @CenterId, @ResidentId, @Number, @LinkId, @ContactAction, @Reason, @AccountId, 'ADMINISTRACION', @OccurredAt);

                    {InsertAudit}
                    """, new
                {
                    LinkId = linkId, Number = ++number, ContactAction = action, Reason = action == EmergencyContactSet.NoContact ? noContactReason : null,
                    AccountId = target.AccountId.Value, CenterId = target.CenterId.Value,
                    UnitId = target.UnitId.Value, ResidentId = target.ResidentId.Value, ResourceType = "RESIDENT",
                    ResourceId = target.ResidentId.Value, Action = "EMERGENCY_CONTACT_DESIGNATE", OccurredAt = occurredAt,
                }, transaction, cancellationToken: ct));
            }
        }
        catch (SqlException error) when (error.Number is 2601 or 2627)
        {
            throw new DomainValidationException("EMERGENCY_CONTACT_CONFLICT");
        }

        transaction.Commit();
        return number;
    }

    public async Task UnlinkAsync(AdministrativeResidentTarget target, Guid linkId, string reason, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        var parameters = new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value };
        // El bloqueo del residente ordena este cambio con los de contactos urgentes y otras escrituras sobre sus familiares.
        await connection.ExecuteAsync(new CommandDefinition("""
            SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId AND centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct));
        var link = await connection.QuerySingleOrDefaultAsync<UnlinkRow>(new CommandDefinition("""
            SELECT familiar_id AS FamilyId, CAST(CASE WHEN desvinculado_en IS NULL THEN 0 ELSE 1 END AS BIT) AS Unlinked
              FROM dbo.residentes_familiares WITH (UPDLOCK, ROWLOCK)
             WHERE id = @LinkId AND residente_id = @ResidentId AND centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct)) ?? throw new AccessDeniedException();
        if (link.Unlinked)
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var designations = (await connection.QueryAsync<DesignationRow>(new CommandDefinition("""
            SELECT numero AS Number, accion_codigo AS Action, vinculo_id AS LinkId
              FROM dbo.residentes_contacto_urgente WHERE residente_id = @ResidentId AND centro_id = @CenterId ORDER BY numero
            """, parameters, transaction, cancellationToken: ct))).ToList();
        var contacts = EmergencyContactSet.Current(designations.Select(d => (d.Action, d.LinkId)));
        if (contacts.Contains(linkId))
        {
            // Si era el único contacto urgente, el residente se queda sin él (CJ, 2026-10-10) y el motivo del desvínculo consta también como
            // motivo de no tener contacto; si no, solo se quita a este.
            var onlyContact = contacts.Count == 1;
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.residentes_contacto_urgente
                    (id, centro_id, residente_id, numero, vinculo_id, accion_codigo, motivo, designado_por_cuenta_id, designado_por_perfil, designado_en)
                VALUES (NEWID(), @CenterId, @ResidentId, @Number, @ContactLinkId, @ContactAction, @NoContactReason, @AccountId, 'ADMINISTRACION', @OccurredAt)
                """, new
            {
                parameters.CenterId, parameters.ResidentId, ContactLinkId = onlyContact ? (Guid?)null : linkId, Number = designations[^1].Number + 1,
                ContactAction = onlyContact ? EmergencyContactSet.NoContact : EmergencyContactSet.Remove,
                NoContactReason = onlyContact ? NoContactReasonAfterUnlink(reason) : null,
                AccountId = target.AccountId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
        }

        // Sin vínculo no hay acceso: una autorización abierta (pendiente, activa o suspendida) se revoca con el mismo motivo.
        var latest = await connection.QuerySingleOrDefaultAsync<AuthorizationRow>(new CommandDefinition("""
            SELECT TOP 1 numero AS Number, estado_codigo AS StatusCode, valida_hasta AS ValidUntil
              FROM dbo.familiares_autorizaciones_cambios WHERE vinculo_id = @LinkId AND centro_id = @CenterId ORDER BY numero DESC
            """, parameters, transaction, cancellationToken: ct));
        if (latest is not null && latest.StatusCode != "REVOCADA")
        {
            await connection.ExecuteAsync(new CommandDefinition("""
                INSERT INTO dbo.familiares_autorizaciones_cambios
                    (id, centro_id, vinculo_id, numero, estado_codigo, valida_hasta, motivo, registrado_por_cuenta_id,
                     registrado_por_perfil, registrado_en)
                VALUES (NEWID(), @CenterId, @LinkId, @Number, 'REVOCADA', NULL, @Reason, @AccountId, 'ADMINISTRACION', @OccurredAt)
                """, new
            {
                parameters.CenterId, parameters.LinkId, Number = latest.Number + 1, Reason = "Familiar desvinculado: " + reason,
                AccountId = target.AccountId.Value, OccurredAt = occurredAt,
            }, transaction, cancellationToken: ct));
        }

        await connection.ExecuteAsync(new CommandDefinition($"""
            UPDATE dbo.residentes_familiares
               SET desvinculado_en = @OccurredAt, desvinculado_por_cuenta_id = @AccountId, desvinculado_motivo = @Reason
             WHERE id = @LinkId AND centro_id = @CenterId;

            {InsertAudit}
            """, new
        {
            parameters.LinkId, parameters.CenterId, Reason = reason, AccountId = target.AccountId.Value, UnitId = target.UnitId.Value,
            ResidentId = target.ResidentId.Value, ResourceType = "FAMILY_MEMBER", ResourceId = link.FamilyId,
            Action = "FAMILY_MEMBER_UNLINK", OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));
        transaction.Commit();
    }

    /// <summary>Un familiar anonimizado (script 0087) ya no se edita, ni recibe acceso o autorizaciones, ni se designa contacto urgente: FAMILY_ANONYMIZATION_ALREADY.</summary>
    private static async Task EnsureNotAnonymizedAsync(SqlConnection connection, SqlTransaction transaction, Guid linkId, Guid centerId, CancellationToken ct)
    {
        if (await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
                SELECT COUNT(*)
                  FROM dbo.residentes_familiares link
                  JOIN dbo.familiares f ON f.id = link.familiar_id AND f.centro_id = link.centro_id
                 WHERE link.id = @LinkId AND link.centro_id = @CenterId AND f.anonimizado_en IS NOT NULL
                """, new { LinkId = linkId, CenterId = centerId }, transaction, cancellationToken: ct)) > 0)
        {
            throw new DomainValidationException(FamilyAnonymization.AlreadyCode);
        }
    }

    public async Task<FamilyAnonymizationPreview> PreviewAnonymizationAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid linkId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var context = await ReadAnonymizationContextAsync(connection, null, target, linkId, ct);
        var principal = await SqlAdministrationScope.IsPrincipalAsync(connection, null, profileScopeId, ct);
        return new FamilyAnonymizationPreview(
            context.DisplayName, principal, context.AlreadyAnonymized, context.Links.Count, context.UrgentContactOf, context.LegalGuardianOf,
            context.AccountId is not null, context.AccountInOtherCenters, context.Version);
    }

    /// <summary>El familiar del vínculo con todos sus vínculos vigentes del centro, de quién es contacto urgente o representante y qué cuenta tiene. Dentro de la transacción de
    /// la escritura bloquea las filas del vínculo y del familiar (MemberForUpdateSql).</summary>
    private static async Task<AnonymizationContext> ReadAnonymizationContextAsync(
        SqlConnection connection, SqlTransaction? transaction, AdministrativeResidentTarget target, Guid linkId, CancellationToken ct)
    {
        var member = await connection.QuerySingleOrDefaultAsync<MemberRow>(new CommandDefinition(MemberForUpdateSql,
            new { LinkId = linkId, ResidentId = target.ResidentId.Value, CenterId = target.CenterId.Value }, transaction, cancellationToken: ct))
            ?? throw new AccessDeniedException();
        var parameters = new { member.FamilyId, CenterId = target.CenterId.Value };
        var account = await connection.QuerySingleAsync<AnonymizationRow>(new CommandDefinition("""
            SELECT cuenta_id AS AccountId, anonimizado_en AS AnonymizedAt FROM dbo.familiares WHERE id = @FamilyId AND centro_id = @CenterId
            """, parameters, transaction, cancellationToken: ct));
        var links = (await connection.QueryAsync<AnonymizationLinkRow>(new CommandDefinition("""
            SELECT link.id AS LinkId, link.residente_id AS ResidentId, resident.nombre_visible AS ResidentName, link.es_tutor_legal AS IsLegalGuardian,
                   CAST(CASE WHEN resident.estado = 'ACTIVE' THEN 1 ELSE 0 END AS BIT) AS ResidentActive
              FROM dbo.residentes_familiares link
              JOIN dbo.residentes resident ON resident.id = link.residente_id AND resident.centro_id = link.centro_id
             WHERE link.familiar_id = @FamilyId AND link.centro_id = @CenterId AND link.desvinculado_en IS NULL
             ORDER BY resident.nombre_visible
            """, parameters, transaction, cancellationToken: ct))).ToList();
        if (transaction is not null)
        {
            // Ordena esta lectura con una designación de contacto urgente simultánea (DesignateEmergencyContactAsync bloquea al residente).
            await connection.ExecuteAsync(new CommandDefinition(
                "SELECT id FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE centro_id = @CenterId AND id IN @ResidentIds ORDER BY id",
                new { parameters.CenterId, ResidentIds = links.Select(l => l.ResidentId).ToArray() }, transaction, cancellationToken: ct));
        }

        var designations = (await connection.QueryAsync<AnonymizationDesignationRow>(new CommandDefinition("""
            SELECT residente_id AS ResidentId, numero AS Number, accion_codigo AS Action, vinculo_id AS LinkId
              FROM dbo.residentes_contacto_urgente
             WHERE centro_id = @CenterId AND residente_id IN @ResidentIds
             ORDER BY residente_id, numero
            """, new { parameters.CenterId, ResidentIds = links.Select(l => l.ResidentId).ToArray() }, transaction, cancellationToken: ct)))
            .ToLookup(d => d.ResidentId);
        // Solo impiden anonimizar los residentes activos: de uno de baja no se puede cambiar el contacto ni el tutor, y no debe quedar el familiar bloqueado para siempre.
        var urgentContactOf = links
            .Where(l => l.ResidentActive && EmergencyContactSet.Current(designations[l.ResidentId].OrderBy(d => d.Number).Select(d => (d.Action, d.LinkId))).Contains(l.LinkId))
            .Select(l => l.ResidentName).ToList();
        var guardianOf = links.Where(l => l.ResidentActive && l.IsLegalGuardian).Select(l => l.ResidentName).ToList();
        var inOtherCenters = account.AccountId is { } accountId && await connection.ExecuteScalarAsync<int>(new CommandDefinition("""
            SELECT COUNT(*) FROM dbo.ambitos_perfil WHERE cuenta_id = @AccountId AND centro_id <> @CenterId AND estado = 'ACTIVE'
            """, new { AccountId = accountId, parameters.CenterId }, transaction, cancellationToken: ct)) > 0;
        var version = new FamilyMemberData(member.DisplayName, member.Relationship, member.Phone, member.Email, member.IsReferent, member.IsLegalGuardian).Version;
        return new AnonymizationContext(
            member.FamilyId, member.DisplayName, version, account.AccountId, account.AnonymizedAt is not null, inOtherCenters, links, urgentContactOf, guardianOf);
    }

    public async Task AnonymizeAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid linkId, FamilyAnonymizationReason reason, string expectedVersion,
        CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        if (!await SqlAdministrationScope.IsPrincipalAsync(connection, transaction, profileScopeId, ct))
        {
            throw new DomainValidationException(FamilyAnonymization.NotPrincipalCode);
        }

        var context = await ReadAnonymizationContextAsync(connection, transaction, target, linkId, ct);
        if (context.AlreadyAnonymized)
        {
            throw new DomainValidationException(FamilyAnonymization.AlreadyCode);
        }

        if (!string.Equals(context.Version, expectedVersion, StringComparison.Ordinal))
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        if (context.IsBlocked)
        {
            throw new DomainValidationException(FamilyAnonymization.BlockedCode);
        }

        var occurredAt = DateTimeOffset.UtcNow;
        var centerId = target.CenterId.Value;
        // Se sobrescribe y no se borra la fila: citas, autorizaciones y auditoría apuntan a ella. La base de datos exige que el estado anonimizado tenga estos valores (CK_fam_anonimizado).
        var updated = await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.familiares
               SET nombre_visible = @Name, telefono = @Phone, correo = NULL, correo_confirmado_en = NULL, correo_confirmado_por_cuenta_id = NULL,
                   avisos_baja_en = NULL, avisos_baja_por_cuenta_id = NULL,
                   anonimizado_en = @OccurredAt, anonimizado_por_cuenta_id = @ActorId, anonimizado_motivo_codigo = @ReasonCode
             WHERE id = @FamilyId AND centro_id = @CenterId AND anonimizado_en IS NULL
            """, new
        {
            Name = FamilyAnonymization.Name, Phone = FamilyAnonymization.Phone, OccurredAt = occurredAt.UtcDateTime, ActorId = target.AccountId.Value,
            ReasonCode = reason.ToCode(), context.FamilyId, CenterId = centerId,
        }, transaction, cancellationToken: ct));
        if (updated != 1)
        {
            throw new DomainValidationException("FAMILY_MEMBER_CONFLICT");
        }

        // Sin vínculo con acceso no hay portal: se revoca toda autorización abierta, con un motivo fijo (la fila queda inmutable y no debe llevar lo que escriba quien anonimiza).
        foreach (var link in context.Links)
        {
            var latest = await connection.QuerySingleOrDefaultAsync<AuthorizationRow>(new CommandDefinition("""
                SELECT TOP 1 numero AS Number, estado_codigo AS StatusCode, valida_hasta AS ValidUntil
                  FROM dbo.familiares_autorizaciones_cambios WHERE vinculo_id = @LinkId AND centro_id = @CenterId ORDER BY numero DESC
                """, new { link.LinkId, CenterId = centerId }, transaction, cancellationToken: ct));
            if (latest is not null && latest.StatusCode != "REVOCADA")
            {
                await connection.ExecuteAsync(new CommandDefinition("""
                    INSERT INTO dbo.familiares_autorizaciones_cambios
                        (id, centro_id, vinculo_id, numero, estado_codigo, valida_hasta, motivo, registrado_por_cuenta_id, registrado_por_perfil, registrado_en)
                    VALUES (NEWID(), @CenterId, @LinkId, @Number, 'REVOCADA', NULL, @Reason, @ActorId, 'ADMINISTRACION', @OccurredAt)
                    """, new
                {
                    CenterId = centerId, link.LinkId, Number = latest.Number + 1, Reason = FamilyAnonymization.AuthorizationRevocationReason,
                    ActorId = target.AccountId.Value, OccurredAt = occurredAt,
                }, transaction, cancellationToken: ct));
            }
        }

        if (context.AccountId is { } accountId)
        {
            // El perfil de familiar de este centro siempre se revoca. La cuenta global solo se toca si no tiene perfiles en otros centros (ADR 0005: otra residencia es también responsable de ella).
            await connection.ExecuteAsync(new CommandDefinition("""
                UPDATE dbo.ambitos_perfil SET estado = 'REVOKED', revocado_en = @OccurredAt, revocado_por_cuenta_id = @ActorId
                 WHERE cuenta_id = @AccountId AND centro_id = @CenterId AND perfil_codigo = 'FAMILIAR' AND estado = 'ACTIVE'
                """, new { AccountId = accountId, CenterId = centerId, OccurredAt = occurredAt, ActorId = target.AccountId.Value }, transaction, cancellationToken: ct));
            if (!context.AccountInOtherCenters)
            {
                // Se suspende la cuenta y se cierran en la misma transacción sus sesiones abiertas, como al suspenderla desde Administración o Plataforma (script 0144); esta
                // cuenta ya no se puede reactivar. El identificador de acceso (sujeto_externo) es inmutable y se queda.
                await connection.ExecuteAsync(new CommandDefinition("""
                    UPDATE dbo.cuentas SET estado = 'SUSPENDED', nombre_visible = NULL WHERE id = @AccountId;
                    DELETE FROM dbo.passkeys WHERE cuenta_id = @AccountId;
                    DELETE FROM dbo.credenciales WHERE cuenta_id = @AccountId;
                    UPDATE invitation SET anulada_en = @OccurredAt
                      FROM dbo.invitaciones_acceso invitation WITH (FORCESEEK)
                     WHERE invitation.cuenta_id = @AccountId AND invitation.usada_en IS NULL AND invitation.anulada_en IS NULL;
                    """, new { AccountId = accountId, OccurredAt = occurredAt.UtcDateTime }, transaction, cancellationToken: ct));
                await SqlSessionStore.CloseByActionAsync(
                    connection, transaction, AccountId.From(accountId), SessionCloseReason.Suspension, occurredAt.UtcDateTime, sessionPolicy.IdleTimeout, ct);
            }
        }

        // Una sola fila de auditoría, sin residente ni unidad (afecta a todos sus residentes) y sin ningún dato de la persona.
        await connection.ExecuteAsync(new CommandDefinition(InsertAudit, new
        {
            AccountId = target.AccountId.Value, CenterId = centerId, UnitId = (Guid?)null, ResidentId = (Guid?)null, ResourceType = "FAMILY_MEMBER",
            ResourceId = context.FamilyId, Action = "FAMILY_MEMBER_ANONYMIZE", OccurredAt = occurredAt,
        }, transaction, cancellationToken: ct));
        transaction.Commit();
    }

    /// <summary>El motivo de quedarse sin contacto urgente cuando se desvincula al único: el del desvínculo, con su origen, sin pasar de lo que cabe.</summary>
    private static string NoContactReasonAfterUnlink(string unlinkReason)
    {
        var text = "Único contacto urgente desvinculado: " + unlinkReason;
        return text.Length <= NoContact.MaxReasonLength ? text : text[..NoContact.MaxReasonLength];
    }

    /// <summary>El vínculo de un familiar ya creado con este identificador de operación; null si no existe. Si existe pero
    /// es de otro residente u otro centro, el identificador se ha reutilizado para otra petición.</summary>
    private static async Task<Guid?> FindAddedLinkAsync(
        SqlConnection connection, SqlTransaction? transaction, AdministrativeResidentTarget target, Guid operationId, CancellationToken ct)
    {
        var row = await connection.QuerySingleOrDefaultAsync<AddedRow>(new CommandDefinition("""
            SELECT f.centro_id AS CenterId, link.id AS LinkId
              FROM dbo.familiares f
              LEFT JOIN dbo.residentes_familiares link
                     ON link.familiar_id = f.id AND link.centro_id = f.centro_id AND link.residente_id = @ResidentId
             WHERE f.id = @FamilyId
            """, new { FamilyId = operationId, ResidentId = target.ResidentId.Value }, transaction, cancellationToken: ct));
        if (row is null)
        {
            return null;
        }

        return row.CenterId == target.CenterId.Value && row.LinkId is { } link
            ? link
            : throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
    }

    private sealed record LinkRow(Guid ResidentId, Guid FamilyId, string Relationship);

    private sealed record MemberRow(
        Guid FamilyId, string DisplayName, string Relationship, string Phone, string? Email, bool IsReferent, bool IsLegalGuardian,
        DateTime? EmailConfirmedAt, Guid? EmailConfirmedBy);

    private sealed record AuthorizationRow(int Number, string StatusCode, DateTime? ValidUntil);

    private sealed record NoticesRow(Guid FamilyId, DateTime? OptedOutAt);

    private sealed record PortalFamilyRow(Guid FamilyId, string DisplayName, Guid? AccountId, string? Email);

    private sealed record DesignationRow(int Number, string Action, Guid? LinkId);

    private sealed record UnlinkRow(Guid FamilyId, bool Unlinked);

    private sealed record AnonymizationRow(Guid? AccountId, DateTime? AnonymizedAt);

    private sealed record AnonymizationLinkRow(Guid LinkId, Guid ResidentId, string ResidentName, bool IsLegalGuardian, bool ResidentActive);

    private sealed record AnonymizationDesignationRow(Guid ResidentId, int Number, string Action, Guid? LinkId);

    private sealed record AnonymizationContext(
        Guid FamilyId, string DisplayName, string Version, Guid? AccountId, bool AlreadyAnonymized, bool AccountInOtherCenters,
        IReadOnlyList<AnonymizationLinkRow> Links, IReadOnlyList<string> UrgentContactOf, IReadOnlyList<string> LegalGuardianOf)
    {
        public bool IsBlocked => UrgentContactOf.Count > 0 || LegalGuardianOf.Count > 0;
    }

    private sealed record AddedRow(Guid CenterId, Guid? LinkId);
}
