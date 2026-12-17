using System.Data;
using Dapper;

namespace ResidApp.IntegrationTests.TestSupport;

/// <summary>
/// Desde la decisión de CJ del 2026-12-17, la aplicación no suspende con un protocolo urgente o una derivación sin cerrar, pero puede haber
/// suspensiones anteriores que los dejaron así. Esto escribe en la base una de ellas, con los mismos datos que guardaba entonces la suspensión.
/// </summary>
internal static class SuspensionAnteriorAlBloqueo
{
    public static Task RegistrarAsync(IDbConnection connection, Guid residentId, Guid accountId) =>
        connection.ExecuteAsync("""
            INSERT INTO dbo.suspensiones_residente (id, residente_id, centro_id, unidad_id, iniciada_por_cuenta_id, iniciada_en)
            SELECT NEWID(), residente_id, centro_id, unidad_id, @accountId, SYSUTCDATETIME()
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @residentId AND vigente_hasta IS NULL;
            """, new { residentId, accountId });
}
