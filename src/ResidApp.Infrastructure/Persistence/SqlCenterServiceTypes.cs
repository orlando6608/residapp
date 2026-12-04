using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// El servicio de un centro (ADR 0017; desde el script 0126, ADR 0020). La fuente de verdad es la lista <c>servicios_centro</c>, que la aplicación no puede escribir (DENY): la escriben
/// <c>fijar_servicio_inicial_centro</c> al crear el centro y <c>corregir_servicio_centro</c>, que comprueba el ámbito de Plataforma y que el centro no tiene personas. Hasta el 0127 un centro tiene un
/// solo servicio. La constancia es <c>servicios_centro_constancia</c> y, de antes del 0126, <c>tipos_servicio_centro</c>, que ya no admite filas.
/// «Tiene personas» lo contesta <c>centro_tiene_personas</c> (sí o no, nunca cuántas).
/// </summary>
public sealed class SqlCenterServiceTypes(SqlConnectionFactory connections) : ICenterServiceTypeRepository, ICenterServiceTypeDirectory
{
    public async Task<CenterServiceType?> FindForScopeAsync(string externalSubject, Guid profileScopeId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        var code = await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
            """
            SELECT (SELECT service.servicio_codigo FROM dbo.servicios_centro service WHERE service.centro_id = center.id)
              FROM dbo.cuentas account
              JOIN dbo.ambitos_perfil profile ON profile.cuenta_id = account.id AND profile.id = @ProfileScopeId AND profile.estado = 'ACTIVE' AND profile.revocado_en IS NULL
              JOIN dbo.centros center ON center.id = profile.centro_id AND center.codigo <> @PlatformCode
             WHERE account.sujeto_externo = @ExternalSubject AND account.estado = 'ACTIVE'
            """, new { ExternalSubject = externalSubject, ProfileScopeId = profileScopeId, PlatformCode = PlatformCenter.Code }, cancellationToken: ct));
        return code is null ? null : EnumCode.ParseCode<CenterServiceType>(code);
    }

    public async Task<CenterServiceTypeState> GetAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        var current = await connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT service.servicio_codigo FROM dbo.servicios_centro service JOIN dbo.centros center ON center.id = service.centro_id AND center.codigo <> @PlatformCode WHERE service.centro_id = @CenterId",
            new { CenterId = centerId.Value, PlatformCode = PlatformCenter.Code }, cancellationToken: ct))
            ?? throw new DomainValidationException("CENTER_SERVICE_TYPE_CENTER_INVALID");
        var rows = (await connection.QueryAsync<HistoryRow>(new CommandDefinition(
            """
            SELECT numero AS Number, servicio_codigo AS TypeCode, motivo_codigo AS Reason, cambiado_en AS ChangedAt
              FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId AND vigente = 1
            UNION ALL
            SELECT numero, tipo_codigo, motivo_codigo, cambiado_en FROM dbo.tipos_servicio_centro WHERE centro_id = @CenterId
             ORDER BY ChangedAt DESC
            """, new { CenterId = centerId.Value }, cancellationToken: ct))).ToList();
        var hasPeople = await connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            "EXEC dbo.centro_tiene_personas @CenterId", new { CenterId = centerId.Value }, cancellationToken: ct));
        var history = rows.Select(row => new CenterServiceTypeChange(
            row.Number, EnumCode.ParseCode<CenterServiceType>(row.TypeCode), row.Reason, new DateTimeOffset(DateTime.SpecifyKind(row.ChangedAt, DateTimeKind.Utc)))).ToList();
        return new CenterServiceTypeState(EnumCode.ParseCode<CenterServiceType>(current), history, hasPeople);
    }

    public async Task ChangeAsync(PlatformAccess access, CenterId centerId, CenterServiceType type, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
        // Todo lo importante lo hace el procedimiento, con permisos del dueño: comprueba el ámbito de Plataforma, que el centro está vacío, cambia la lista y el tipo de sus unidades, deja la constancia
        // y la auditoría y, si deja de ser Centro de Día, apaga la asistencia. Si falla, se deshace todo.
        await connection.ExecuteAsync(new CommandDefinition(
            "EXEC dbo.corregir_servicio_centro @CenterId, @Type, @ActorId",
            new { CenterId = centerId.Value, Type = type.ToCode(), ActorId = access.AccountId.Value }, transaction, cancellationToken: ct));
        transaction.Commit();
    }

    private sealed record HistoryRow(int Number, string TypeCode, string Reason, DateTime ChangedAt);
}
