-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.cerrar_sesiones_terminadas
    @inactividad_minutos INT,
    @lote INT = 2000
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    -- Es una tarea de fondo que se repite: si choca con la petición de una persona, pierde la tarea, que lo repite en la vuelta siguiente.
    SET DEADLOCK_PRIORITY LOW;
    IF @inactividad_minutos IS NULL OR @inactividad_minutos < 5 OR @inactividad_minutos > 720
        THROW 51240, 'SESSION_CLOSE_IDLE_INVALID', 1;
    IF @lote IS NULL OR @lote < 1 OR @lote > 2000
        THROW 51241, 'SESSION_CLOSE_BATCH_INVALID', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Con el margen: caducada hace más de 5 minutos, o sin uso desde hace más de la inactividad y 5 minutos.
    DECLARE @caducada_antes DATETIME2(3) = DATEADD(MINUTE, -5, @ahora);
    DECLARE @usada_antes DATETIME2(3) = DATEADD(MINUTE, -(@inactividad_minutos + 5), @ahora);
    DECLARE @cerradas INT = 0, @candidatas INT = 1, @lote_cerrado INT = 1;
    CREATE TABLE #candidatas (id UNIQUEIDENTIFIER NOT NULL PRIMARY KEY);

    WHILE @candidatas > 0 AND @lote_cerrado > 0
    BEGIN
        TRUNCATE TABLE #candidatas;
        -- Solo las abiertas, por su índice filtrado: la tabla crece siempre y nunca se borra.
        INSERT INTO #candidatas (id)
        SELECT TOP (@lote) session.id
          FROM dbo.sesiones session WITH (INDEX (IX_sesiones_cuenta_abiertas))
         WHERE session.cerrada_en IS NULL AND (session.caduca_en <= @caducada_antes OR session.ultima_actividad_en < @usada_antes);
        SET @candidatas = @@ROWCOUNT;

        -- Por su clave y repitiendo la condición: si entre tanto alguien la usó o la cerró, no se toca.
        UPDATE session
           SET cerrada_en = CASE WHEN session.caduca_en <= DATEADD(MINUTE, @inactividad_minutos, session.ultima_actividad_en)
                                 THEN session.caduca_en ELSE DATEADD(MINUTE, @inactividad_minutos, session.ultima_actividad_en) END,
               motivo_cierre = CASE WHEN session.caduca_en <= DATEADD(MINUTE, @inactividad_minutos, session.ultima_actividad_en)
                                    THEN N'CADUCIDAD' ELSE N'INACTIVIDAD' END
          FROM #candidatas candidata
          JOIN dbo.sesiones session WITH (FORCESEEK) ON session.id = candidata.id
         WHERE session.cerrada_en IS NULL AND (session.caduca_en <= @caducada_antes OR session.ultima_actividad_en < @usada_antes);
        SET @lote_cerrado = @@ROWCOUNT;
        SET @cerradas += @lote_cerrado;
    END;

    SELECT @cerradas AS cerradas;
END;
GO
