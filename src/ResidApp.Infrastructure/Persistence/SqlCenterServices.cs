using System.Data;
using Dapper;
using Microsoft.Data.SqlClient;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Structure;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Servicios y unidades de un centro para Plataforma (ADR 0020, B2). Las altas, las bajas, la unidad nueva y la corrección de su tipo las hacen los procedimientos del script 0127 (<c>anadir_servicio_centro</c>,
/// <c>quitar_servicio_centro</c>, <c>crear_unidad_plataforma</c>, <c>corregir_tipo_unidad</c>), con permisos del dueño: comprueban el ámbito de Plataforma, dejan la constancia y la auditoría y rechazan con un código
/// cerrado. Sus mensajes llegan tal cual a <c>ApplicationResult</c>, que los traduce. Las lecturas no traen nunca personas.
/// </summary>
public sealed partial class SqlCenterServiceTypes
{
    public async Task<CenterServicesState> GetServicesAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        await EnsureCenterAsync(connection, null, centerId, ct);
        var services = (await connection.QueryAsync<ServiceRow>(new CommandDefinition("""
            SELECT service.servicio_codigo AS Code,
                   CAST(CASE WHEN EXISTS (SELECT 1 FROM dbo.unidades unit
                                           WHERE unit.centro_id = service.centro_id AND unit.estado = 'ACTIVE'
                                             AND unit.tipo_de_servicio = service.servicio_codigo) THEN 1 ELSE 0 END AS BIT) AS HasActiveUnits
              FROM dbo.servicios_centro service WHERE service.centro_id = @CenterId ORDER BY service.servicio_codigo
            """, new { CenterId = centerId.Value }, cancellationToken: ct)))
            .Select(row => new CenterServiceEntry(EnumCode.ParseCode<CenterServiceType>(row.Code), row.HasActiveUnits)).ToList();
        var history = (await connection.QueryAsync<ServiceHistoryRow>(new CommandDefinition("""
            SELECT cambiado_en AS At, servicio_codigo AS Code, vigente AS Valid, motivo_codigo AS Reason, referencia_solicitud AS Reference, CAST(0 AS BIT) AS Legacy
              FROM dbo.servicios_centro_constancia WHERE centro_id = @CenterId
            UNION ALL
            SELECT cambiado_en, tipo_codigo, CAST(1 AS BIT), motivo_codigo, NULL, CAST(1 AS BIT) FROM dbo.tipos_servicio_centro WHERE centro_id = @CenterId
             ORDER BY At DESC
            """, new { CenterId = centerId.Value }, cancellationToken: ct)))
            .Select(row => new CenterServicesHistoryEntry(
                Utc(row.At), row.Reason switch
                {
                    "ALTA" or "ALTA_CENTRO" => CenterServicesHistoryKind.ServiceOrigin,
                    "PETICION_CENTRO" => row.Valid ? CenterServicesHistoryKind.ServiceAdded : CenterServicesHistoryKind.ServiceRemoved,
                    _ => CenterServicesHistoryKind.ServiceCorrected,
                },
                EnumCode.ParseCode<CenterServiceType>(row.Code), null, row.Reference, row.Legacy)).ToList();
        return new CenterServicesState(services, history);
    }

    public async Task<CenterUnitsState> GetUnitsAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, null, access, ct);
        await EnsureCenterAsync(connection, null, centerId, ct);
        var units = (await connection.QueryAsync<UnitRow>(new CommandDefinition("""
            SELECT id AS UnitId, codigo AS Code, nombre_visible AS Name, tipo_de_servicio AS TypeCode, estado AS Status, creado_en AS Since
              FROM dbo.unidades WHERE centro_id = @CenterId ORDER BY CASE WHEN estado = 'ACTIVE' THEN 0 ELSE 1 END, nombre_visible
            """, new { CenterId = centerId.Value }, cancellationToken: ct)))
            .Select(ToEntry).ToList();
        // Solo las líneas que firma Plataforma (lo que impone la seguridad por filas): la unidad que creó a petición del centro y la corrección de un tipo.
        var history = (await connection.QueryAsync<UnitHistoryRow>(new CommandDefinition("""
            SELECT line.cambiado_en AS At, line.tipo_codigo AS Code, line.motivo_codigo AS Reason, line.referencia_solicitud AS Reference, unit.nombre_visible AS UnitName
              FROM dbo.tipos_servicio_unidad line
              JOIN dbo.unidades unit ON unit.centro_id = line.centro_id AND unit.id = line.unidad_id
             WHERE line.centro_id = @CenterId AND line.cambiado_por_perfil = N'PLATAFORMA'
               AND ((line.motivo_codigo = N'ALTA' AND line.referencia_solicitud IS NOT NULL) OR line.motivo_codigo = N'ERROR_DE_ALTA')
             ORDER BY line.cambiado_en DESC
            """, new { CenterId = centerId.Value }, cancellationToken: ct)))
            .Select(row => new CenterServicesHistoryEntry(
                Utc(row.At), row.Reason == "ALTA" ? CenterServicesHistoryKind.UnitCreated : CenterServicesHistoryKind.UnitTypeCorrected,
                EnumCode.ParseCode<CenterServiceType>(row.Code), row.UnitName, row.Reference)).ToList();
        return new CenterUnitsState(units, history);
    }

    public Task<string> AddServiceAsync(PlatformAccess access, CenterId centerId, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default) =>
        ChangeServiceAsync("dbo.anadir_servicio_centro", access, centerId, service, request, ct);

    public Task<string> RemoveServiceAsync(PlatformAccess access, CenterId centerId, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default) =>
        ChangeServiceAsync("dbo.quitar_servicio_centro", access, centerId, service, request, ct);

    private async Task<string> ChangeServiceAsync(
        string procedure, PlatformAccess access, CenterId centerId, CenterServiceType service, CenterServiceRequest request, CancellationToken ct)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
        var parameters = new DynamicParameters();
        parameters.Add("@centro_id", centerId.Value);
        parameters.Add("@servicio_codigo", service.ToCode());
        parameters.Add("@canal_codigo", request.Channel.ToCode());
        parameters.Add("@recibida_en", request.ReceivedAt.UtcDateTime, DbType.DateTime2);
        parameters.Add("@cuenta_id", access.AccountId.Value);
        parameters.Add("@referencia", dbType: DbType.String, size: 40, direction: ParameterDirection.Output);
        await connection.ExecuteAsync(new CommandDefinition(procedure, parameters, transaction, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        transaction.Commit();
        return parameters.Get<string>("@referencia");
    }

    public async Task<string> CreateUnitAsync(
        PlatformAccess access, CenterId centerId, Guid unitId, CenterUnitData unit, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default)
    {
        // Un reenvío (doble pulsación) trae el mismo identificador: si la unidad ya existe con estos datos, se devuelve su referencia y no se crea otra.
        if (await EarlierCreationAsync(access, centerId, unitId, unit, service, ct) is { } earlier)
        {
            return earlier;
        }

        try
        {
            return await InsertUnitAsync(access, centerId, unitId, unit, service, request, ct);
        }
        catch (SqlException error) when (error.Number is 51210 or 51211 or 2601 or 2627)
        {
            // Dos envíos a la vez: el que perdió la carrera encuentra ya creada la unidad del que ganó. Si no es la misma, el rechazo del código o del nombre es el verdadero.
            if (await EarlierCreationAsync(access, centerId, unitId, unit, service, ct) is { } won)
            {
                return won;
            }

            throw;
        }
    }

    private async Task<string> InsertUnitAsync(
        PlatformAccess access, CenterId centerId, Guid unitId, CenterUnitData unit, CenterServiceType service, CenterServiceRequest request, CancellationToken ct)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
        // Un código escrito que ya existe es un conflicto (lo dice el procedimiento); uno derivado del nombre recibe -2, -3… como en la estructura del centro.
        var code = unit.Code;
        if (unit.CodeGenerated)
        {
            var taken = (await connection.QueryAsync<string>(new CommandDefinition(
                "SELECT codigo FROM dbo.unidades WHERE centro_id = @CenterId AND (codigo = @Code OR codigo LIKE @Code + N'-%')",
                new { CenterId = centerId.Value, unit.Code }, transaction, cancellationToken: ct))).ToHashSet(StringComparer.OrdinalIgnoreCase);
            code = CenterUnit.CodeCandidates(unit.Code).FirstOrDefault(candidate => !taken.Contains(candidate)) ?? throw new DomainValidationException("UNIT_CODE_TAKEN");
        }

        var parameters = new DynamicParameters();
        parameters.Add("@centro_id", centerId.Value);
        parameters.Add("@unidad_id", unitId);
        parameters.Add("@codigo", code);
        parameters.Add("@nombre", unit.Name);
        parameters.Add("@tipo_codigo", service.ToCode());
        parameters.Add("@canal_codigo", request.Channel.ToCode());
        parameters.Add("@recibida_en", request.ReceivedAt.UtcDateTime, DbType.DateTime2);
        parameters.Add("@cuenta_id", access.AccountId.Value);
        parameters.Add("@referencia", dbType: DbType.String, size: 40, direction: ParameterDirection.Output);
        await connection.ExecuteAsync(new CommandDefinition("dbo.crear_unidad_plataforma", parameters, transaction, commandType: CommandType.StoredProcedure, cancellationToken: ct));
        transaction.Commit();
        return parameters.Get<string>("@referencia");
    }

    /// <summary>La referencia de una unidad ya creada con este identificador y estos datos; nula si no existe; si existe con otros datos (o no la creó Plataforma), el identificador se ha reutilizado para otra cosa.</summary>
    private async Task<string?> EarlierCreationAsync(
        PlatformAccess access, CenterId centerId, Guid unitId, CenterUnitData unit, CenterServiceType service, CancellationToken ct)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
        var earlier = await connection.QuerySingleOrDefaultAsync<EarlierUnitRow>(new CommandDefinition("""
            SELECT unit.centro_id AS CenterId, unit.codigo AS Code, unit.nombre_visible AS Name, unit.tipo_de_servicio AS TypeCode, line.referencia_solicitud AS Reference
              FROM dbo.unidades unit
              LEFT JOIN dbo.tipos_servicio_unidad line ON line.centro_id = unit.centro_id AND line.unidad_id = unit.id AND line.numero = 1 AND line.cambiado_por_perfil = N'PLATAFORMA'
             WHERE unit.id = @UnitId
            """, new { UnitId = unitId }, transaction, cancellationToken: ct));
        transaction.Commit();
        if (earlier is null)
        {
            return null;
        }

        return earlier.CenterId == centerId.Value && earlier.Reference is not null && string.Equals(earlier.Name, unit.Name, StringComparison.Ordinal)
               && string.Equals(earlier.TypeCode, service.ToCode(), StringComparison.Ordinal)
               && (unit.CodeGenerated || string.Equals(earlier.Code, unit.Code, StringComparison.OrdinalIgnoreCase))
            ? earlier.Reference
            : throw new DomainValidationException("IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST");
    }

    public async Task<UnitTypeCorrectionState> GetUnitTypeCorrectionAsync(PlatformAccess access, CenterId centerId, UnitId unitId, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        try
        {
            await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
            await EnsureCenterAsync(connection, transaction, centerId, ct);
            var row = await connection.QuerySingleOrDefaultAsync<UnitRow>(new CommandDefinition("""
                SELECT id AS UnitId, codigo AS Code, nombre_visible AS Name, tipo_de_servicio AS TypeCode, estado AS Status, creado_en AS Since
                  FROM dbo.unidades WHERE centro_id = @CenterId AND id = @UnitId
                """, new { CenterId = centerId.Value, UnitId = unitId.Value }, transaction, cancellationToken: ct))
                ?? throw new DomainValidationException("UNIT_SERVICE_TYPE_UNIT_INVALID");
            var unit = ToEntry(row);
            var services = CenterServiceCodes.Parse(await connection.ExecuteScalarAsync<string?>(new CommandDefinition(
                $"SELECT {CenterServiceCodes.ListSql} FROM dbo.centros center WHERE center.id = @CenterId", new { CenterId = centerId.Value }, transaction, cancellationToken: ct)));
            if (services.Count < 2)
            {
                throw new DomainValidationException("UNIT_SERVICE_TYPE_SINGLE_SERVICE");
            }

            var target = services.First(candidate => candidate != unit.Type);
            // La regla es la del procedimiento, no una copia: se prueba la corrección y siempre se deshace, así que no queda nada escrito ni auditado.
            var block = UnitTypeCorrectionBlock.None;
            try
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "EXEC dbo.corregir_tipo_unidad @CenterId, @UnitId, @Type, @ActorId",
                    new { CenterId = centerId.Value, UnitId = unitId.Value, Type = target.ToCode(), ActorId = access.AccountId.Value }, transaction, cancellationToken: ct));
            }
            catch (SqlException error) when (error.Number is 51196 or 51207)
            {
                block = error.Number == 51196 ? UnitTypeCorrectionBlock.HasHadPeople : UnitTypeCorrectionBlock.HasRooms;
            }

            return new UnitTypeCorrectionState(unit, target, block);
        }
        finally
        {
            try
            {
                transaction.Rollback();
            }
            catch (Exception error) when (error is InvalidOperationException or SqlException)
            {
                // El rechazo de la base ya deshizo la transacción: no queda nada que deshacer.
            }
        }
    }

    public async Task CorrectUnitTypeAsync(PlatformAccess access, CenterId centerId, UnitId unitId, CenterServiceType service, CancellationToken ct = default)
    {
        using var connection = await connections.OpenAsync(ct);
        using var transaction = (SqlTransaction)connection.BeginTransaction(IsolationLevel.ReadCommitted);
        await SqlPlatformCenterRepository.EnsureOperatorAsync(connection, transaction, access, ct);
        await connection.ExecuteAsync(new CommandDefinition(
            "EXEC dbo.corregir_tipo_unidad @CenterId, @UnitId, @Type, @ActorId",
            new { CenterId = centerId.Value, UnitId = unitId.Value, Type = service.ToCode(), ActorId = access.AccountId.Value }, transaction, cancellationToken: ct));
        transaction.Commit();
    }

    private static async Task EnsureCenterAsync(SqlConnection connection, SqlTransaction? transaction, CenterId centerId, CancellationToken ct)
    {
        var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT COUNT(*) FROM dbo.centros WHERE id = @CenterId AND codigo <> @PlatformCode",
            new { CenterId = centerId.Value, PlatformCode = PlatformCenter.Code }, transaction, cancellationToken: ct));
        if (exists == 0)
        {
            throw new DomainValidationException("CENTER_SERVICE_TYPE_CENTER_INVALID");
        }
    }

    private static DateTimeOffset Utc(DateTime value) => new(DateTime.SpecifyKind(value, DateTimeKind.Utc));

    private static PlatformUnitEntry ToEntry(UnitRow row) => new(
        UnitId.From(row.UnitId), row.Code, row.Name, EnumCode.ParseCode<CenterServiceType>(row.TypeCode), row.Status == "ACTIVE", Utc(row.Since));

    private sealed record ServiceRow(string Code, bool HasActiveUnits);

    private sealed record ServiceHistoryRow(DateTime At, string Code, bool Valid, string Reason, string? Reference, bool Legacy);

    private sealed record UnitRow(Guid UnitId, string Code, string Name, string TypeCode, string Status, DateTime Since);

    private sealed record UnitHistoryRow(DateTime At, string Code, string Reason, string? Reference, string UnitName);

    private sealed record EarlierUnitRow(Guid CenterId, string Code, string Name, string TypeCode, string? Reference);
}
