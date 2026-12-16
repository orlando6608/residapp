using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>Las cifras del panel de Plataforma «Servicio». Solo recuentos y nombres de centros y de unidades: ninguna consulta devuelve cuentas ni nada de residentes.</summary>
public sealed class SqlPlatformDashboard(SqlConnectionFactory connections) : IPlatformDashboardReader
{
    /// <summary>Los perfiles vigentes del personal: ni Familia (su base jurídica sigue abierta) ni Plataforma.</summary>
    private const string Staff = """
        WITH staff AS (
            SELECT profile.id, profile.cuenta_id, profile.centro_id, profile.perfil_codigo
              FROM dbo.ambitos_perfil profile
             WHERE profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
               AND profile.perfil_codigo NOT IN ('FAMILIAR', 'PLATAFORMA') AND profile.centro_id <> @PlatformCenterId)

        """;

    /// <summary>La cuenta puede entrar: tiene contraseña y, si no es solo de familia, también el código del móvil (como exige AccesoController).
    /// De «credenciales» no se mira nada más.</summary>
    private static string CanEnter(string account) => $"""
        EXISTS (SELECT 1 FROM dbo.credenciales credential WITH (FORCESEEK)
                 WHERE credential.cuenta_id = {account} AND credential.hash_contrasena IS NOT NULL
                   AND (credential.segundo_factor_activo = 1
                        OR NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil staffed WITH (FORCESEEK)
                                        WHERE staffed.cuenta_id = {account} AND staffed.estado = 'ACTIVE' AND staffed.perfil_codigo <> 'FAMILIAR')))
        """;

    public async Task<IReadOnlyList<PlatformCenterFigures>> ReadCentersAsync(PlatformAccess access, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        using var results = await connection.QueryMultipleAsync(new CommandDefinition($"""
            -- FORCESEEK (también en CanEnter): con un plan calculado cuando había pocos centros, recorría las tablas enteras por cada centro (23 s con 200 centros).
            SELECT center.id AS CenterId, center.nombre_visible AS Name,
                   CAST(CASE WHEN center.estado = 'ACTIVE' THEN 1 ELSE 0 END AS BIT) AS Active,
                   center.creado_en AS CreatedAt, {CenterServiceCodes.ListSql} AS ServiceTypeCode,
                   CAST(CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.ambitos_perfil profile WITH (FORCESEEK)
                              JOIN dbo.cuentas account WITH (FORCESEEK) ON account.id = profile.cuenta_id AND account.estado = 'ACTIVE'
                             WHERE profile.centro_id = center.id AND profile.perfil_codigo = 'ADMINISTRACION'
                               AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL AND {CanEnter("account.id")})
                        THEN 1 ELSE 0 END AS BIT) AS AdministrationCanEnter,
                   -- Todas sus Administraciones trabajan además en otro centro: se les devuelve el acceso desde «Cuentas de varios centros», no desde la ficha.
                   CAST(CASE WHEN EXISTS (
                            SELECT 1 FROM dbo.ambitos_perfil profile WITH (FORCESEEK)
                             WHERE profile.centro_id = center.id AND profile.perfil_codigo = 'ADMINISTRACION'
                               AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL)
                         AND NOT EXISTS (
                            SELECT 1 FROM dbo.ambitos_perfil profile WITH (FORCESEEK)
                             WHERE profile.centro_id = center.id AND profile.perfil_codigo = 'ADMINISTRACION'
                               AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
                               AND NOT EXISTS (SELECT 1 FROM dbo.ambitos_perfil other WITH (FORCESEEK)
                                                WHERE other.cuenta_id = profile.cuenta_id AND other.centro_id <> center.id AND other.estado = 'ACTIVE'))
                        THEN 1 ELSE 0 END AS BIT) AS AdministrationOnlyShared
              FROM dbo.centros center
             WHERE center.id <> @PlatformCenterId
             ORDER BY center.nombre_visible, center.codigo;

            SELECT centro_id AS CenterId, tipo_de_servicio AS ServiceTypeCode,
                   CAST(CASE WHEN estado = 'ACTIVE' THEN 1 ELSE 0 END AS BIT) AS Active, COUNT(*) AS Units
              FROM dbo.unidades
             GROUP BY centro_id, tipo_de_servicio, estado;

            SELECT unit.centro_id AS CenterId, unit.nombre_visible AS Name
              FROM dbo.unidades unit
             WHERE unit.estado = 'ACTIVE'
               -- FORCESEEK: con un plan calculado cuando había pocos centros, recorría la tabla entera por cada Administración (27 s con 4.000 centros).
               AND NOT EXISTS (
                       SELECT 1 FROM dbo.ambitos_perfil_unidad granted WITH (FORCESEEK)
                         JOIN dbo.ambitos_perfil profile ON profile.id = granted.ambito_perfil_id
                        WHERE granted.centro_id = unit.centro_id AND granted.unidad_id = unit.id AND granted.revocado_en IS NULL
                          AND profile.perfil_codigo = 'ADMINISTRACION' AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL)
             ORDER BY unit.nombre_visible;
            """, new { PlatformCenterId = PlatformCenter.Id }, cancellationToken: ct));

        var centers = (await results.ReadAsync<CenterRow>()).ToList();
        var units = (await results.ReadAsync<UnitRow>()).ToLookup(row => row.CenterId);
        var orphans = (await results.ReadAsync<OrphanRow>()).ToLookup(row => row.CenterId, row => row.Name);
        return centers.Select(center => new PlatformCenterFigures(
            CenterId.From(center.CenterId), center.Name, center.Active,
            new DateTimeOffset(DateTime.SpecifyKind(center.CreatedAt, DateTimeKind.Utc)), CenterServiceCodes.Parse(center.ServiceTypeCode),
            units[center.CenterId].Select(row => new PlatformUnitCount(EnumCode.ParseCode<CenterServiceType>(row.ServiceTypeCode), row.Active, row.Units)).ToList(),
            center.AdministrationCanEnter, orphans[center.CenterId].ToList(), center.AdministrationOnlyShared)).ToList();
    }

    /// <summary>La cuenta tiene alguna passkey registrada. De «passkeys» no se mira nada más.</summary>
    private static string HasPasskey(string account) => $"CASE WHEN EXISTS (SELECT 1 FROM dbo.passkeys passkey WHERE passkey.cuenta_id = {account}) THEN 1 ELSE 0 END";

    public async Task<PlatformAccounts> ReadAccountsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        // «Sin unidades»: algún perfil de la cuenta en el centro no tiene ninguna unidad activa.
        using var results = await connection.QueryMultipleAsync(new CommandDefinition($"""
            {Staff}
            SELECT account.estado AS Status, per.centro_id AS CenterId, per.sin_unidades AS WithoutUnits, COUNT(*) AS Accounts, SUM(per.con_passkey) AS WithPasskey
              FROM (SELECT scope.centro_id, scope.cuenta_id, MAX(scope.sin_unidades) AS sin_unidades, {HasPasskey("scope.cuenta_id")} AS con_passkey
                      FROM (SELECT staff.centro_id, staff.cuenta_id,
                                   CASE WHEN EXISTS (
                                            SELECT 1 FROM dbo.ambitos_perfil_unidad granted
                                              JOIN dbo.unidades unit ON unit.id = granted.unidad_id AND unit.estado = 'ACTIVE'
                                             WHERE granted.centro_id = staff.centro_id AND granted.ambito_perfil_id = staff.id AND granted.revocado_en IS NULL)
                                        THEN 0 ELSE 1 END AS sin_unidades
                              FROM staff) scope
                     GROUP BY scope.centro_id, scope.cuenta_id) per
              JOIN dbo.cuentas account ON account.id = per.cuenta_id
             GROUP BY account.estado, per.centro_id, per.sin_unidades;

            {Staff}
            SELECT centro_id AS CenterId, perfil_codigo AS Profile, COUNT(DISTINCT cuenta_id) AS Accounts
              FROM staff
             GROUP BY centro_id, perfil_codigo;

            {Staff}
            -- De «credenciales» solo se mira hasta cuándo dura el bloqueo: la tabla tiene la contraseña transformada y la clave del código del móvil.
            SELECT COUNT(*) AS Total,
                   ISNULL(SUM(CASE WHEN account.estado <> 'ACTIVE' THEN 1 ELSE 0 END), 0) AS Suspended,
                   ISNULL(SUM(CASE WHEN per.centros >= 2 THEN 1 ELSE 0 END), 0) AS InSeveralCenters,
                   ISNULL(SUM(per.bloqueada), 0) AS Locked,
                   ISNULL(SUM(per.con_passkey), 0) AS WithPasskey
              FROM (SELECT grouped.cuenta_id, grouped.centros, {HasPasskey("grouped.cuenta_id")} AS con_passkey,
                           CASE WHEN EXISTS (SELECT 1 FROM dbo.credenciales credential
                                              WHERE credential.cuenta_id = grouped.cuenta_id AND credential.bloqueada_hasta > @Now)
                                THEN 1 ELSE 0 END AS bloqueada
                      FROM (SELECT cuenta_id, COUNT(DISTINCT centro_id) AS centros FROM staff GROUP BY cuenta_id) grouped) per
              JOIN dbo.cuentas account ON account.id = per.cuenta_id;
            """, new { PlatformCenterId = PlatformCenter.Id, Now = new DateTimeOffset(DateTime.SpecifyKind(now, DateTimeKind.Utc)) }, cancellationToken: ct));

        var buckets = (await results.ReadAsync<BucketRow>()).ToLookup(row => row.CenterId);
        var profiles = (await results.ReadAsync<ProfileRow>()).ToLookup(row => row.CenterId);
        var totals = await results.ReadSingleAsync<TotalsRow>();
        var centers = buckets.Select(group => new PlatformCenterAccounts(
            CenterId.From(group.Key),
            group.Where(row => row.Status == "ACTIVE" && row.WithoutUnits == 0).Sum(row => row.Accounts),
            group.Where(row => row.Status != "ACTIVE").Sum(row => row.Accounts),
            group.Where(row => row.Status == "ACTIVE" && row.WithoutUnits == 1).Sum(row => row.Accounts),
            profiles[group.Key].ToDictionary(row => EnumCode.ParseCode<SystemProfile>(row.Profile), row => row.Accounts),
            group.Sum(row => row.WithPasskey))).ToList();
        return new PlatformAccounts(totals.Total, totals.Suspended, totals.InSeveralCenters, centers, totals.Locked, totals.WithPasskey);
    }

    public async Task<IReadOnlyList<PlatformAccessCount>> ReadAccessCountsAsync(PlatformAccess access, DateOnly from, DateOnly to, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        // Solo el día, el tipo y cuántos: ni la cuenta ni la dirección salen de la base. «eventos_acceso» no guarda el centro y no se cruza con los ámbitos.
        // NOLOCK, como el resto de lecturas de esta tabla: contar no puede frenar a quien está entrando.
        var rows = await connection.QueryAsync<AccessRow>(new CommandDefinition("""
            SELECT item.dia AS Day, item.tipo AS Type, COUNT(*) AS Events
              FROM (SELECT CAST(CAST(ocurrido_en AS DATETIMEOFFSET) AT TIME ZONE 'Romance Standard Time' AS DATE) AS dia, tipo
                      FROM dbo.eventos_acceso WITH (NOLOCK)
                     WHERE ocurrido_en >= @FromUtc AND ocurrido_en < @ToUtc AND tipo IN @Types) item
             GROUP BY item.dia, item.tipo
             ORDER BY item.dia;
            """, new
        {
            FromUtc = MidnightUtc(from),
            ToUtc = MidnightUtc(to.AddDays(1)),
            Types = PlatformAccessTypes.Entries.Concat(PlatformAccessTypes.Failures).Select(type => type.ToCode()).ToArray(),
        }, cancellationToken: ct));
        return rows.Select(row => new PlatformAccessCount(DateOnly.FromDateTime(row.Day), EnumCode.ParseCode<AccessEventType>(row.Type), row.Events)).ToList();
    }

    private static DateTime MidnightUtc(DateOnly day) => TimeZoneInfo.ConvertTimeToUtc(day.ToDateTime(TimeOnly.MinValue), CenterTime.Madrid);

    public async Task<PlatformInvitations> ReadInvitationsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        // Como máximo hay una invitación sin usar ni anular por cuenta (UX_invitaciones_acceso_viva). Se cuenta por la cuenta y no por el centro de la invitación:
        // las que crea Plataforma para quien trabaja en varios centros quedan en el reservado.
        using var results = await connection.QueryMultipleAsync(new CommandDefinition($"""
            {Staff}
            SELECT item.centro_id AS CenterId,
                   SUM(1 - item.caducada) AS Pending,
                   SUM(item.caducada) AS Expired,
                   -- El aviso es solo de quien todavía no puede entrar: a quien ya puede, una recuperación caducada no le impide nada (Orlando, 2026-12-10).
                   SUM(CASE WHEN item.caducada = 1 AND item.administracion = 1 AND item.otros_centros = 0 AND item.entra = 0 THEN 1 ELSE 0 END) AS ExpiredAdministration
              FROM (SELECT per.centro_id, per.administracion,
                           CASE WHEN invitation.caduca_en <= @Now THEN 1 ELSE 0 END AS caducada,
                           CASE WHEN EXISTS (SELECT 1 FROM dbo.ambitos_perfil other
                                              WHERE other.cuenta_id = per.cuenta_id AND other.centro_id <> per.centro_id AND other.estado = 'ACTIVE')
                                THEN 1 ELSE 0 END AS otros_centros,
                           CASE WHEN {CanEnter("per.cuenta_id")} THEN 1 ELSE 0 END AS entra
                      FROM (SELECT centro_id, cuenta_id, MAX(CASE WHEN perfil_codigo = 'ADMINISTRACION' THEN 1 ELSE 0 END) AS administracion
                              FROM staff GROUP BY centro_id, cuenta_id) per
                      JOIN dbo.cuentas account ON account.id = per.cuenta_id AND account.estado = 'ACTIVE'
                      JOIN dbo.invitaciones_acceso invitation
                        ON invitation.cuenta_id = per.cuenta_id AND invitation.usada_en IS NULL AND invitation.anulada_en IS NULL) item
             GROUP BY item.centro_id;

            {Staff}
            SELECT ISNULL(SUM(CASE WHEN invitation.caduca_en > @Now THEN 1 ELSE 0 END), 0) AS Pending,
                   ISNULL(SUM(CASE WHEN invitation.caduca_en <= @Now THEN 1 ELSE 0 END), 0) AS Expired
              FROM dbo.invitaciones_acceso invitation
              JOIN dbo.cuentas account ON account.id = invitation.cuenta_id AND account.estado = 'ACTIVE'
             WHERE invitation.usada_en IS NULL AND invitation.anulada_en IS NULL
               AND invitation.cuenta_id IN (SELECT cuenta_id FROM staff);

            -- Las mismas cuentas que lista «Cuentas de varios centros», que es donde se vuelve a crear.
            SELECT COUNT(*)
              FROM dbo.invitaciones_acceso invitation
              JOIN dbo.cuentas account ON account.id = invitation.cuenta_id AND account.estado = 'ACTIVE'
             WHERE invitation.usada_en IS NULL AND invitation.anulada_en IS NULL AND invitation.caduca_en <= @Now
               AND NOT {CanEnter("invitation.cuenta_id")}
               AND invitation.cuenta_id IN (SELECT cuenta_id FROM dbo.ambitos_perfil WHERE estado = 'ACTIVE' AND cuenta_id <> @ActorId
                                             GROUP BY cuenta_id HAVING COUNT(DISTINCT centro_id) >= 2)
               -- Como el resto de avisos, solo si trabaja en algún centro activo.
               AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil profile JOIN dbo.centros center ON center.id = profile.centro_id AND center.estado = 'ACTIVE'
                            WHERE profile.cuenta_id = invitation.cuenta_id AND profile.estado = 'ACTIVE');
            """, new { PlatformCenterId = PlatformCenter.Id, ActorId = access.AccountId.Value, Now = now }, cancellationToken: ct));

        var centers = (await results.ReadAsync<InvitationRow>())
            .Select(row => new PlatformCenterInvitations(CenterId.From(row.CenterId), row.Pending, row.Expired, row.ExpiredAdministration)).ToList();
        var totals = await results.ReadSingleAsync<OpenRow>();
        return new PlatformInvitations(centers, totals.Pending, totals.Expired, await results.ReadSingleAsync<int>());
    }

    private sealed record CenterRow(Guid CenterId, string Name, bool Active, DateTime CreatedAt, string? ServiceTypeCode, bool AdministrationCanEnter, bool AdministrationOnlyShared);

    private sealed record UnitRow(Guid CenterId, string ServiceTypeCode, bool Active, int Units);

    private sealed record OrphanRow(Guid CenterId, string Name);

    private sealed record BucketRow(string Status, Guid CenterId, int WithoutUnits, int Accounts, int WithPasskey);

    private sealed record ProfileRow(Guid CenterId, string Profile, int Accounts);

    private sealed record TotalsRow(int Total, int Suspended, int InSeveralCenters, int Locked, int WithPasskey);

    private sealed record AccessRow(DateTime Day, string Type, int Events);

    private sealed record InvitationRow(Guid CenterId, int Pending, int Expired, int ExpiredAdministration);

    private sealed record OpenRow(int Pending, int Expired);
}
