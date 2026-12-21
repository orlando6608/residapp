using Dapper;
using ResidApp.Application.Ports;
using ResidApp.Domain.Attendance;
using ResidApp.Domain.Audit;
using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// ADM-28: lee dbo.eventos_auditoria para Administración. Una sola consulta que:
///   - repite que quien consulta tiene su ámbito de Administración vigente (EnsureAdministratorAsync);
///   - se limita a las acciones de AdministrativeAudit, al centro del ámbito y, en los eventos con unidad, a las unidades
///     concedidas sin revocar a ese ámbito;
///   - lo que hizo Plataforma sale como «Plataforma», sin el nombre de quien lo hizo (ADR 0020, punto 3), también lo anterior;
///   - resuelve por LEFT JOIN los nombres (quien actuó, la cuenta afectada vía ACCOUNT o PROFILE_SCOPE, la unidad, el residente);
///   - ordena por fecha descendente y trae un evento de más para saber si se trunca.
/// No devuelve valores ni texto: la tabla no los guarda.
/// </summary>
public sealed class SqlAdministrativeAuditDirectory(SqlConnectionFactory connections) : IAdministrativeAuditDirectory
{
    public async Task<AuditPage> ListAsync(AccountAdministrationAccess access, AdministrativeAuditQuery query, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlProfessionalAccountRepository.EnsureAdministratorAsync(connection, null, access, ct);
        var actions = query.Action is null ? AdministrativeAudit.Actions.Select(a => a.Code).ToList() : [query.Action];
        var rows = (await connection.QueryAsync<AuditRow>(new CommandDefinition($"""
            SELECT TOP ({AuditPage.MaxEntries + 1})
                   ev.ocurrido_en AS OccurredAt,
                   CASE WHEN ev.perfil_activo = N'PLATAFORMA' THEN N'Plataforma' ELSE COALESCE(actor.nombre_visible, actor.sujeto_externo) END AS ActorName,
                   ev.perfil_activo AS ActorProfileCode,
                   ev.accion_codigo AS Action,
                   COALESCE(affected.nombre_visible, affected.sujeto_externo) AS AffectedName,
                   COALESCE(unit.nombre_visible, platform_unit.nombre_visible) AS UnitName,
                   resident.nombre_visible AS ResidentName,
                   cargo.nombre AS PositionName,
                   module.modulo_codigo AS ModuleCode,
                   COALESCE(service_line.referencia_solicitud, created_line.referencia_solicitud) AS RequestReference,
                   COALESCE(service_line.servicio_codigo, unit_line.tipo_codigo, created_line.tipo_codigo) AS ServiceCode,
                   CASE WHEN ev.tipo_recurso IN ('ATTENDANCE', 'DELIVERY_RESTRICTION') THEN ev.proposito_codigo END AS RectificationCode
              FROM dbo.eventos_auditoria ev
              JOIN dbo.cuentas actor ON actor.id = ev.cuenta_id
              LEFT JOIN dbo.ambitos_perfil profile_scope ON ev.tipo_recurso = 'PROFILE_SCOPE' AND profile_scope.id = ev.recurso_id
              LEFT JOIN dbo.cuentas affected ON affected.id = CASE ev.tipo_recurso
                                                                 WHEN 'ACCOUNT' THEN ev.recurso_id
                                                                 WHEN 'PROFILE_SCOPE' THEN profile_scope.cuenta_id END
              LEFT JOIN dbo.unidades unit ON unit.centro_id = ev.centro_id AND unit.id = ev.unidad_id
              -- Lo que Plataforma hace a petición del centro (ADR 0020, punto 3): la línea de constancia que el evento guarda en recurso_id; el centro la lee con su seguridad por filas. Una unidad que
              -- Plataforma crea o corrige y nadie tiene concedida no lleva unidad_id: su nombre se busca por el recurso.
              LEFT JOIN dbo.servicios_centro_constancia service_line ON ev.tipo_recurso = 'CENTER_SERVICE' AND service_line.centro_id = ev.centro_id AND service_line.id = ev.recurso_id
              LEFT JOIN dbo.tipos_servicio_unidad unit_line ON ev.tipo_recurso = 'UNIT_SERVICE_TYPE' AND unit_line.centro_id = ev.centro_id AND unit_line.id = ev.recurso_id
              LEFT JOIN dbo.tipos_servicio_unidad created_line ON ev.tipo_recurso = 'UNIT' AND ev.unidad_id IS NULL AND created_line.centro_id = ev.centro_id
                                                                 AND created_line.unidad_id = ev.recurso_id AND created_line.numero = 1 AND created_line.cambiado_por_perfil = N'PLATAFORMA'
              LEFT JOIN dbo.unidades platform_unit ON platform_unit.centro_id = ev.centro_id
                                                  AND platform_unit.id = CASE WHEN ev.tipo_recurso = 'UNIT' AND ev.unidad_id IS NULL THEN ev.recurso_id WHEN ev.tipo_recurso = 'UNIT_SERVICE_TYPE' THEN unit_line.unidad_id END
              LEFT JOIN dbo.residentes resident ON resident.centro_id = ev.centro_id AND resident.id = ev.residente_id
              LEFT JOIN dbo.cargos cargo ON ev.tipo_recurso = 'POSITION' AND cargo.centro_id = ev.centro_id AND cargo.id = ev.recurso_id
              LEFT JOIN dbo.modulos_centro module ON ev.tipo_recurso = 'CENTER_MODULE' AND module.centro_id = ev.centro_id AND module.id = ev.recurso_id
             WHERE ev.centro_id = @CenterId
               AND ev.ocurrido_en >= @FromUtc AND ev.ocurrido_en < @ToExclusiveUtc
               AND ev.accion_codigo IN @Actions
               AND (ev.unidad_id IS NULL OR EXISTS (
                        SELECT 1 FROM dbo.ambitos_perfil_unidad unit_scope
                         WHERE unit_scope.ambito_perfil_id = @ProfileScopeId AND unit_scope.centro_id = @CenterId
                           AND unit_scope.unidad_id = ev.unidad_id AND unit_scope.revocado_en IS NULL))
               AND (@AffectedAccountId IS NULL OR affected.id = @AffectedAccountId)
             ORDER BY ev.ocurrido_en DESC, ev.id
            """, new
        {
            CenterId = access.CenterId.Value, access.ProfileScopeId, query.FromUtc, query.ToExclusiveUtc, Actions = actions,
            AffectedAccountId = query.AffectedAccountId?.Value,
        }, cancellationToken: ct))).ToList();

        var truncated = rows.Count > AuditPage.MaxEntries;
        return new AuditPage(
            rows.Take(AuditPage.MaxEntries).Select(row => new AuditEntry(
                new DateTimeOffset(DateTime.SpecifyKind(row.OccurredAt, DateTimeKind.Utc)), row.ActorName,
                EnumCode.ParseCode<SystemProfile>(row.ActorProfileCode), row.Action, row.AffectedName ?? CenterModules.Find(row.ModuleCode)?.Name, row.UnitName,
                row.ResidentName, row.PositionName, row.RequestReference,
                row.ServiceCode is null ? null : EnumCode.ParseCode<CenterServiceType>(row.ServiceCode),
                row.RectificationCode is null ? null : EnumCode.ParseCode<RectificationReason>(row.RectificationCode))).ToList(),
            truncated);
    }

    private sealed record AuditRow(
        DateTime OccurredAt, string ActorName, string ActorProfileCode, string Action, string? AffectedName, string? UnitName,
        string? ResidentName, string? PositionName, string? ModuleCode, string? RequestReference, string? ServiceCode, string? RectificationCode);
}
