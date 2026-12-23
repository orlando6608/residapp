/*
 * 0144 — Las sesiones que terminan sin que nadie las cierre quedan anotadas, y suspender una cuenta cierra sus sesiones (ADR 0007, incremento I0; decidido por Orlando el
 * 2026-12-23, con lectura de dpo-residapp ese mismo día).
 *
 * Una sesión deja de valer tras la inactividad permitida (Sesion:InactividadMinutos, hoy 30 minutos) o al pasar caduca_en (12 horas). La aplicación lo comprueba en cada
 * petición, pero la cookie caduca a la vez y la petición siguiente se rechaza antes de llegar a la fila: la fila se quedaba abierta para siempre, sin hora ni motivo de cierre.
 * Volver a entrar o pulsar «Salir» con la cookie vencida tampoco la cerraban, y un navegador cerrado no avisa a nadie.
 *
 *   - dbo.cerrar_sesiones_terminadas cierra las filas abiertas que ya no valen con la hora en que dejaron de valer, MIN(ultima_actividad_en + inactividad, caduca_en), y el
 *     motivo de lo que llegó antes: CADUCIDAD si caduca_en <= ultima_actividad_en + inactividad (la caducidad se mira primero, como en SessionPolicy); si no, INACTIVIDAD.
 *     La hora sale de la propia fila y no de cuándo pasa la tarea: una tarea dormida retrasa la anotación, pero no la falsea. Deja 5 minutos de margen para no cerrar nunca
 *     una sesión que la aplicación aún aceptaría, aunque los relojes difieran un poco.
 *   - La inactividad llega como parámetro, del mismo ajuste que usa la aplicación, para no repetir la cifra aquí; se admite de 5 a 720 minutos. Lo peor que se puede hacer con
 *     ella es cerrar antes una sesión viva, que es fallar cerrado. Es una sola para todas las sesiones: el día que alguna tenga otra (la pulsera NFC), habrá que guardarla en
 *     cada fila al abrirla y quitar el parámetro.
 *   - Lo ejecuta solo la tarea programada (rol residapp_tareas, EXECUTE), como el propietario, y solo devuelve cuántas cerró. Un DENY impide además que la tarea lea o
 *     toque la tabla por su cuenta (como 0143). Elige las candidatas sin bloquear y las cierra por su clave repitiendo la condición, en lotes de 2000 como mucho. En un
 *     choque cede la tarea, nunca el trabajo de una persona (DEADLOCK_PRIORITY LOW), y la vuelta siguiente lo repite. Sin auditoría ni eventos de acceso: no actúa ninguna
 *     persona (como 0089).
 *   - Motivo de cierre nuevo, SUSPENSION (de la cuenta; no es el de los residentes de 0142): al suspender una cuenta se cierran sus sesiones abiertas, para que
 *     reactivarla no las devuelva, y al reactivarla, las que quedaran abiertas.
 *   - dbo.latidos_tareas admite la tarea nueva, CIERRE_SESIONES (Plataforma «Operación técnica», 0143).
 *
 * Los CHECK se rehacen aquí (no se editan 0122 ni 0143, ya aplicados). Los disparadores de dbo.sesiones no cambian: el procedimiento solo pasa cerrada_en de NULL a un valor.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

ALTER TABLE dbo.sesiones DROP CONSTRAINT CK_sesiones_cierre;
GO
ALTER TABLE dbo.sesiones ADD CONSTRAINT CK_sesiones_cierre CHECK (
    (cerrada_en IS NULL AND motivo_cierre IS NULL)
    OR (cerrada_en >= creada_en AND motivo_cierre IN (
        'LOGOUT', 'INACTIVIDAD', 'CADUCIDAD', 'CAMBIO_IDENTIDAD', 'RECUPERACION', 'CIERRE_PROPIO', 'CAMBIO_CORREO', 'SUSPENSION')));
GO

ALTER TABLE dbo.latidos_tareas DROP CONSTRAINT CK_latidos_tareas_tarea;
GO
ALTER TABLE dbo.latidos_tareas ADD CONSTRAINT CK_latidos_tareas_tarea CHECK (tarea IN (
    N'AVISO_CAMBIO_CITA', N'RECORDATORIO_CITA', N'AVISO_CITA_EXTERNA', N'CIERRE_AVISOS_SIN_RESOLVER',
    N'PURGA_ENVIOS_CORREO', N'PURGA_CODIGOS_ACCESO', N'AVISO_RESPUESTAS_CJ', N'AVISO_NOTAS_CJ', N'CIERRE_SESIONES'));
GO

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

IF DATABASE_PRINCIPAL_ID(N'residapp_tareas') IS NOT NULL
BEGIN
    GRANT EXECUTE ON OBJECT::dbo.cerrar_sesiones_terminadas TO residapp_tareas;
    -- La tarea solo ejecuta el procedimiento: lo garantiza la base con un DENY, no solo la ausencia de GRANT (lectura del DPO, 2026-12-23).
    DENY SELECT, INSERT, UPDATE, DELETE ON dbo.sesiones TO residapp_tareas;
END;
GO

COMMIT TRANSACTION;
GO
