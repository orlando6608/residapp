using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Application.Sessions;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>dbo.sesiones (0061). Sin seguridad por filas, como dbo.cuentas: se lee en cada petición antes de que haya ámbito activo.
/// Tocar y cerrar solo actúan sobre sesiones abiertas, así que una sesión cerrada no cambia (el trigger de 0061 lo garantiza).</summary>
public sealed class SqlSessionStore(SqlConnectionFactory connections, SessionPolicy policy) : ISessionStore
{
    // La regla de CloseByActionAsync. Se completa con la condición de cada uso.
    private const string CloseByAction = """
        UPDATE session
           SET cerrada_en = CASE WHEN session.caduca_en <= @Now OR idle.ends_at < @Now THEN ended.ended_at
                                 WHEN session.creada_en > @Now THEN session.creada_en ELSE @Now END,
               motivo_cierre = CASE WHEN session.caduca_en <= @Now OR idle.ends_at < @Now THEN ended.ended_reason ELSE @Reason END
          FROM dbo.sesiones session WITH (FORCESEEK)
         CROSS APPLY (SELECT DATEADD(MINUTE, @IdleMinutes, session.ultima_actividad_en) AS ends_at) idle
         CROSS APPLY (SELECT CASE WHEN session.caduca_en <= idle.ends_at THEN session.caduca_en ELSE idle.ends_at END AS ended_at,
                             CASE WHEN session.caduca_en <= idle.ends_at THEN @Expired ELSE @Idle END AS ended_reason) ended
         WHERE session.cuenta_id = @AccountId AND session.cerrada_en IS NULL
        """;

    public async Task OpenAsync(Guid sessionId, AccountId accountId, DateTime now, DateTime expiresAt, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            INSERT INTO dbo.sesiones (id, cuenta_id, creada_en, caduca_en, ultima_actividad_en)
            VALUES (@Id, @AccountId, @Now, @ExpiresAt, @Now)
            """, new { Id = sessionId, AccountId = accountId.Value, Now = now, ExpiresAt = expiresAt }, cancellationToken: ct));
    }

    public async Task<StoredSession?> FindAsync(Guid sessionId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var row = await connection.QuerySingleOrDefaultAsync<Row>(new CommandDefinition("""
            SELECT session.id AS Id, account.id AS AccountId, account.sujeto_externo AS ExternalSubject, account.estado AS AccountStatus,
                   session.caduca_en AS ExpiresAt, session.ultima_actividad_en AS LastActivityAt, session.cerrada_en AS ClosedAt
              FROM dbo.sesiones session
              JOIN dbo.cuentas account ON account.id = session.cuenta_id
             WHERE session.id = @Id
            """, new { Id = sessionId }, cancellationToken: ct));
        return row is null
            ? null
            : new StoredSession(row.Id, row.ExternalSubject, row.AccountStatus == "ACTIVE", row.ExpiresAt, row.LastActivityAt, row.ClosedAt) { AccountId = row.AccountId };
    }

    public async Task TouchAsync(Guid sessionId, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.sesiones SET ultima_actividad_en = @Now
             WHERE id = @Id AND cerrada_en IS NULL AND ultima_actividad_en < @Now
            """, new { Id = sessionId, Now = now }, cancellationToken: ct));
    }

    public async Task CloseAsync(Guid sessionId, SessionCloseReason reason, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await connection.ExecuteAsync(new CommandDefinition("""
            UPDATE dbo.sesiones SET cerrada_en = @Now, motivo_cierre = @Reason
             WHERE id = @Id AND cerrada_en IS NULL
            """, new { Id = sessionId, Now = now, Reason = reason.ToCode() }, cancellationToken: ct));
    }

    public async Task CloseAllAsync(AccountId accountId, SessionCloseReason reason, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await CloseByActionAsync(connection, null, accountId, reason, now, policy.IdleTimeout, ct);
    }

    public async Task<IReadOnlyList<OpenSession>> ListOpenAsync(AccountId accountId, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return (await connection.QueryAsync<OpenSession>(new CommandDefinition("""
            SELECT session.id AS Id, session.creada_en AS CreatedAt, session.ultima_actividad_en AS LastActivityAt,
                   session.caduca_en AS ExpiresAt, entry.ip AS Ip
              FROM dbo.sesiones session
              OUTER APPLY (SELECT TOP 1 ip FROM dbo.eventos_acceso WITH (NOLOCK)
                            WHERE sesion_id = session.id AND tipo IN ('ENTRADA', 'ENTRADA_PASSKEY')
                            ORDER BY ocurrido_en) entry
             WHERE session.cuenta_id = @AccountId AND session.cerrada_en IS NULL AND session.caduca_en > @Now
             ORDER BY session.ultima_actividad_en DESC
            """, new { AccountId = accountId.Value, Now = now }, cancellationToken: ct))).ToList();
    }

    public async Task<bool> CloseOwnedAsync(
        AccountId accountId, Guid sessionId, SessionCloseReason reason, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await CloseByActionAsync(connection, null, accountId, reason, now, policy.IdleTimeout, ct, onlySessionId: sessionId) > 0;
    }

    public async Task CloseOthersAsync(
        AccountId accountId, Guid keepSessionId, SessionCloseReason reason, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await CloseByActionAsync(connection, null, accountId, reason, now, policy.IdleTimeout, ct, keepSessionId: keepSessionId);
    }

    /// <summary>
    /// Cierra por una acción (recuperar la cuenta, cerrar las demás, cambiar el correo, suspender) las sesiones abiertas de una cuenta, o solo una de ellas, o todas menos una. Las que
    /// ya habían dejado de valer por tiempo y nadie había cerrado se cierran con la hora y el motivo de cuando dejaron de valer, la regla de <see cref="SessionPolicy.EndOf"/> y de la
    /// tarea de cierre (script 0144); las demás, con la hora y el motivo de la acción, nunca antes de su apertura (CK_sesiones_cierre): un desfase de relojes entre copias de la
    /// aplicación no debe impedir la acción. FORCESEEK: buscar por la cuenta, sin bloquear las filas de otras. Devuelve cuántas cerró.
    /// </summary>
    internal static Task<int> CloseByActionAsync(
        SqlConnection connection, SqlTransaction? transaction, AccountId accountId, SessionCloseReason reason, DateTime now, TimeSpan idleTimeout, CancellationToken ct,
        Guid? onlySessionId = null, Guid? keepSessionId = null) =>
        connection.ExecuteAsync(new CommandDefinition(CloseByAction + """
             AND (@OnlyId IS NULL OR session.id = @OnlyId) AND (@KeepId IS NULL OR session.id <> @KeepId)
            """, new
            {
                AccountId = accountId.Value, Now = now, Reason = reason.ToCode(), IdleMinutes = (int)idleTimeout.TotalMinutes,
                Expired = SessionCloseReason.Caducidad.ToCode(), Idle = SessionCloseReason.Inactividad.ToCode(), OnlyId = onlySessionId, KeepId = keepSessionId,
            }, transaction, cancellationToken: ct));

    private sealed record Row(Guid Id, Guid AccountId, string ExternalSubject, string AccountStatus, DateTime ExpiresAt, DateTime LastActivityAt, DateTime? ClosedAt);
}

/// <summary>El cierre de las sesiones que dejaron de valer sin que nadie las cerrara (script 0144): llama al procedimiento con la inactividad de la aplicación. La conexión es la de
/// la tarea programada (rol residapp_tareas).</summary>
public sealed class SqlEndedSessionCloser(SqlConnectionFactory connections) : IEndedSessionCloser
{
    public async Task<bool> HasTaskIdentityAsync(CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(SqlChangeNoticeStore.IdentitySql, cancellationToken: ct)) == 1;
    }

    public async Task<int> CloseAsync(TimeSpan idleTimeout, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        return await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "EXEC dbo.cerrar_sesiones_terminadas @inactividad_minutos = @IdleMinutes", new { IdleMinutes = (int)idleTimeout.TotalMinutes },
            commandTimeout: 120, cancellationToken: ct));
    }
}
