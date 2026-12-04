-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.reservar_recordatorios_cita_en
    @ahora_utc DATETIME2(3),
    @idioma NVARCHAR(2),
    @version NVARCHAR(8)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    IF @idioma NOT IN (N'es', N'ca') OR @version IS NULL OR LEN(@version) = 0
        THROW 50890, 'REMINDER_PARAMETERS_INVALID', 1;

    -- Una fila por zona en uso que está ahora dentro de la franja de envío (de las 10:00 a las 18:59 allí). Fuera de ella no se reserva nada (un «mañana» a otra hora podría no ser verdad).
    CREATE TABLE #ventana (
        nombre_windows NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL PRIMARY KEY, inicio_hoy DATETIME2(3) NOT NULL, desde DATETIME2(3) NOT NULL, hasta DATETIME2(3) NOT NULL, clave NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL);
    INSERT INTO #ventana (nombre_windows, inicio_hoy, desde, hasta, clave)
    SELECT zona.nombre_windows,
           CAST(CAST(day.hoy AS DATETIME2(3)) AT TIME ZONE zona.nombre_windows AT TIME ZONE 'UTC' AS DATETIME2(3)),
           CAST(CAST(DATEADD(DAY, 1, day.hoy) AS DATETIME2(3)) AT TIME ZONE zona.nombre_windows AT TIME ZONE 'UTC' AS DATETIME2(3)),
           CAST(CAST(DATEADD(DAY, 2, day.hoy) AS DATETIME2(3)) AT TIME ZONE zona.nombre_windows AT TIME ZONE 'UTC' AS DATETIME2(3)),
           CONVERT(NVARCHAR(10), DATEADD(DAY, 1, day.hoy), 23)
      FROM (SELECT DISTINCT nombre_windows FROM dbo.zonas_vigentes_centros) zona
     CROSS APPLY (SELECT CAST(@ahora_utc AT TIME ZONE 'UTC' AT TIME ZONE zona.nombre_windows AS DATETIME2(3)) AS local) now_local
     CROSS APPLY (SELECT CAST(now_local.local AS DATE) AS hoy) day
     WHERE DATEPART(HOUR, now_local.local) >= 10 AND DATEPART(HOUR, now_local.local) < 19;

    IF NOT EXISTS (SELECT 1 FROM #ventana)
    BEGIN
        SELECT CAST(0 AS INT) AS reservadas;
        RETURN;
    END;

    DECLARE @creadas INT = 0;
    BEGIN TRY
        INSERT INTO dbo.envios_correo
            (id, centro_id, plantilla_codigo, plantilla_version, idioma, familiar_id, referencia_id, referencia_clave, estado_codigo, motivo_codigo, intentos, creado_en, resuelto_en)
        SELECT NEWID(), c.centro_id, 'RECORDATORIO_CITA', @version, @idioma, link.familiar_id, c.id, w.clave,
               CASE WHEN r.reciente = 1 THEN 'OMITIDO' ELSE 'PENDIENTE' END, CASE WHEN r.reciente = 1 THEN 'CITA_RECIENTE' END, 0, @ahora_utc, CASE WHEN r.reciente = 1 THEN @ahora_utc END
          FROM dbo.citas c
          JOIN dbo.zonas_vigentes_centros zc ON zc.centro_id = c.centro_id
          JOIN #ventana w ON w.nombre_windows = zc.nombre_windows
          JOIN dbo.residentes_familiares link ON link.id = c.vinculo_id AND link.centro_id = c.centro_id
          CROSS APPLY (SELECT CASE WHEN c.creada_en >= w.inicio_hoy
                                     OR EXISTS (SELECT 1 FROM dbo.citas_cambios x
                                                 WHERE x.cita_id = c.id AND x.centro_id = c.centro_id AND x.accion_codigo IN ('CREADA', 'REPROGRAMADA') AND x.ocurrido_en >= w.inicio_hoy)
                                   THEN 1 ELSE 0 END AS reciente) r
         WHERE c.estado_codigo = 'CONFIRMADA' AND c.inicio_en >= w.desde AND c.inicio_en < w.hasta
           AND NOT EXISTS (SELECT 1 FROM dbo.envios_correo e WHERE e.plantilla_codigo = 'RECORDATORIO_CITA' AND e.referencia_id = c.id AND e.referencia_clave = w.clave);
        SET @creadas = @@ROWCOUNT;
    END TRY
    BEGIN CATCH
        -- Otra copia de la aplicación reservó lo mismo a la vez: la clave única lo impide y esa copia ya lo tiene. La vuelta siguiente reserva lo que falte.
        IF ERROR_NUMBER() NOT IN (2601, 2627)
            THROW;
        SET @creadas = 0;
    END CATCH;

    SELECT @creadas AS reservadas;
END;
GO
