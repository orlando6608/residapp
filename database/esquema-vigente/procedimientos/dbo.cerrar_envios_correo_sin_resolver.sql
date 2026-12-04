-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- Cerrar los avisos atascados: las plantillas nuevas se suman a las del cambio y el recordatorio ---- */

CREATE PROCEDURE dbo.cerrar_envios_correo_sin_resolver
    @lote INT = 2000
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    IF @lote < 1 OR @lote > 10000
        THROW 50880, 'EMAIL_LOG_CLOSE_BATCH_INVALID', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @cerradas INT = 0, @lote_cerrado INT = 1;
    DECLARE @limite_propuesta DATETIME2(3) = DATEADD(MINUTE, -15, @ahora), @limite_cambio DATETIME2(3) = DATEADD(MINUTE, -30, @ahora), @limite_sin_reclamar DATETIME2(3) = DATEADD(HOUR, -24, @ahora);
    WHILE @lote_cerrado > 0
    BEGIN
        UPDATE TOP (@lote) dbo.envios_correo
           SET estado_codigo = 'FALLIDO', motivo_codigo = 'RESULTADO_DESCONOCIDO', resuelto_en = @ahora
         WHERE estado_codigo = 'PENDIENTE' AND resuelto_en IS NULL
           AND ((plantilla_codigo = 'AVISO_PROPUESTA_CITA' AND creado_en < @limite_propuesta)
             OR (plantilla_codigo IN ('AVISO_CAMBIO_CITA', 'RECORDATORIO_CITA', 'AVISO_CITA_EXTERNA', 'AVISO_CITA_EXTERNA_SIN_CUBRIR') AND intentos >= 1 AND creado_en < @limite_cambio));
        SET @lote_cerrado = @@ROWCOUNT;
        SET @cerradas += @lote_cerrado;
    END;

    -- Un recordatorio o un aviso de cita externa que nunca se reclamó y tiene más de 24 horas ya no puede enviarse (pasó la franja o el día): «no se envió» es verdad, no «sin confirmar».
    SET @lote_cerrado = 1;
    WHILE @lote_cerrado > 0
    BEGIN
        UPDATE TOP (@lote) dbo.envios_correo
           SET estado_codigo = 'OMITIDO', motivo_codigo = 'FUERA_DE_PLAZO', resuelto_en = @ahora
         WHERE estado_codigo = 'PENDIENTE' AND resuelto_en IS NULL
           AND plantilla_codigo IN ('RECORDATORIO_CITA', 'AVISO_CITA_EXTERNA', 'AVISO_CITA_EXTERNA_SIN_CUBRIR') AND intentos = 0 AND creado_en < @limite_sin_reclamar;
        SET @lote_cerrado = @@ROWCOUNT;
        SET @cerradas += @lote_cerrado;
    END;

    SELECT @cerradas AS cerradas;
END;
GO
