using System.Data;
using Dapper;

namespace ResidApp.IntegrationTests.TestSupport;

/// <summary>
/// Desde la decisión de CJ del 2026-12-08, la aplicación no da de baja con episodios abiertos salvo por fallecimiento, pero puede haber bajas
/// anteriores que los dejaron así. Esto escribe en la base una de ellas (alta voluntaria), con los mismos cambios que hacía entonces la baja.
/// </summary>
internal static class BajaAnteriorAlBloqueo
{
    public static Task RegistrarAsync(IDbConnection connection, Guid residentId, Guid accountId) =>
        connection.ExecuteAsync("""
            DECLARE @IntervalId UNIQUEIDENTIFIER, @EpisodeId UNIQUEIDENTIFIER, @CenterId UNIQUEIDENTIFIER, @UnitId UNIQUEIDENTIFIER, @Since DATETIME2(3);
            SELECT @IntervalId = id, @EpisodeId = episodio_id, @CenterId = centro_id, @UnitId = unidad_id, @Since = vigente_desde
              FROM dbo.intervalos_ubicacion_residente WHERE residente_id = @residentId AND vigente_hasta IS NULL;
            DECLARE @Now DATETIME2(3) = SYSUTCDATETIME();
            IF @Now <= @Since SET @Now = DATEADD(MILLISECOND, 1, @Since);

            UPDATE dbo.intervalos_ubicacion_residente SET vigente_hasta = @Now WHERE id = @IntervalId;
            UPDATE dbo.episodios_residente_centro SET vigente_hasta = @Now WHERE id = @EpisodeId;
            UPDATE dbo.residentes
               SET estado = 'INACTIVE', motivo_inactivacion = N'Alta voluntaria', inactivado_en = @Now,
                   inactivado_por_cuenta_id = @accountId, inactivado_por_perfil = 'ADMINISTRACION'
             WHERE id = @residentId;
            INSERT INTO dbo.bajas_residente
                (id, residente_id, centro_id, episodio_id, unidad_id, motivo_codigo, conservar_hasta, dada_por_cuenta_id, dada_en)
            VALUES (NEWID(), @residentId, @CenterId, @EpisodeId, @UnitId, 'ALTA_VOLUNTARIA', DATEADD(YEAR, 15, CAST(@Now AS DATE)), @accountId, @Now);
            """, new { residentId, accountId });
}
