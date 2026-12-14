using System.Data;
using Dapper;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// La autorización se comprueba al empezar la petición: antes de escribir un cambio o un cierre se bloquea la ficha del residente y se exige que
/// siga de alta en la unidad autorizada. La baja, la suspensión y el traslado bloquean esa misma fila antes que nada, así que quien llega después
/// espera: la baja ve ya el episodio abierto y el traslado lo mueve con los demás. No se bloquea la ubicación: con varios índices, cada consulta
/// bloquea el suyo y dos operaciones pueden no estorbarse.
/// </summary>
internal static class ResidentRegistrationLock
{
    public const string ChangedCode = "RESIDENT_CHANGED_WHILE_REGISTERING";

    /// <summary>Bloquea la ficha del residente hasta el final de la transacción y devuelve su estado. Va lo primero de la transacción.</summary>
    public static Task<string?> LockResidentAsync(
        IDbConnection connection, IDbTransaction transaction, Guid residentId, Guid centerId, CancellationToken ct) =>
        connection.QuerySingleOrDefaultAsync<string>(new CommandDefinition(
            "SELECT estado FROM dbo.residentes WITH (UPDLOCK, ROWLOCK) WHERE id = @ResidentId AND centro_id = @CenterId",
            new { ResidentId = residentId, CenterId = centerId }, transaction, cancellationToken: ct));

    /// <summary>Para lo que no depende de la unidad (guardar, cancelar y firmar un borrador de basal ya creado): bloquea la ficha y rechaza si el
    /// residente ya no está de alta. Un residente que no existe lo rechaza la comprobación propia de cada escritura.</summary>
    public static async Task AcquireStillAdmittedAsync(
        IDbConnection connection, IDbTransaction transaction, Guid residentId, Guid centerId, CancellationToken ct)
    {
        if (await LockResidentAsync(connection, transaction, residentId, centerId, ct) is { } state && state != "ACTIVE")
        {
            throw new DomainValidationException(ChangedCode);
        }
    }

    public static async Task AcquireAsync(
        IDbConnection connection, IDbTransaction transaction, Guid residentId, Guid centerId, Guid unitId, CancellationToken ct)
    {
        var state = await LockResidentAsync(connection, transaction, residentId, centerId, ct);
        var currentUnit = await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition("""
            SELECT unidad_id FROM dbo.intervalos_ubicacion_residente
             WHERE residente_id = @ResidentId AND centro_id = @CenterId AND vigente_hasta IS NULL
            """, new { ResidentId = residentId, CenterId = centerId }, transaction, cancellationToken: ct));
        if (state != "ACTIVE" || currentUnit != unitId)
        {
            throw new DomainValidationException(ChangedCode);
        }
    }
}
