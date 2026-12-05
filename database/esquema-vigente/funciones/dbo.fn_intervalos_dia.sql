-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- 2. La definición del día y de la etapa ---- */

/* Los intervalos de una persona en unidades de Centro de Día, con su primer y su último día en la zona del centro (el último, nulo si sigue abierto). Un intervalo que se cierra a las 00:00:00.000
   de D no cuenta para D: su último día es el anterior. Se lee con bloqueo, por la persona: una pauta o una ausencia que entren a la vez que su traslado esperan a que termine y ven el estado nuevo.
   El índice se indica con INDEX y no con FORCESEEK: aplicada a muchas personas en una consulta, el optimizador puede convertirla en un JOIN y, con FORCESEEK, no encontrar plan (error 8622). */
CREATE FUNCTION dbo.fn_intervalos_dia(@centro_id UNIQUEIDENTIFIER, @residente_id UNIQUEIDENTIFIER)
RETURNS TABLE
AS
RETURN
    SELECT location.unidad_id AS unidad_id, location.vigente_desde AS vigente_desde,
           CAST(CAST(location.vigente_desde AS DATETIMEOFFSET) AT TIME ZONE zone.nombre_windows AS DATE) AS primer_dia,
           CASE WHEN location.vigente_hasta IS NULL THEN NULL
                ELSE CAST(CAST(DATEADD(MILLISECOND, -1, location.vigente_hasta) AS DATETIMEOFFSET) AT TIME ZONE zone.nombre_windows AS DATE) END AS ultimo_dia
      FROM dbo.intervalos_ubicacion_residente location WITH (READCOMMITTEDLOCK, INDEX (IX_rli_residente))
      JOIN dbo.unidades unit ON unit.id = location.unidad_id AND unit.centro_id = location.centro_id AND unit.tipo_de_servicio = N'CENTRO_DE_DIA'
      JOIN dbo.zonas_vigentes_centros zone ON zone.centro_id = location.centro_id
     WHERE location.residente_id = @residente_id AND location.centro_id = @centro_id;
GO
