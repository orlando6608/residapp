-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
/*
 * 0124 — La reserva de avisos de citas externas cede ante un interbloqueo y lo vuelve a intentar (docs/prompts-ia/avisos-abiertos.md, «Interbloqueo al reservar avisos de citas
 * externas»; decisión de Orlando del 2026-12-03).
 *
 * El alta de un familiar escribe primero en familiares y después en residentes_familiares. La reserva (calcular_avisos_citas_externas, 0105 y 0123) lee al revés: para cada vínculo
 * recorre familiares mientras mantiene bloqueada la página del vínculo. Sin lectura por versiones (READ_COMMITTED_SNAPSHOT apagado, como en la CI y las bases locales), si el vínculo
 * nuevo cae en esa página, cada una espera a la otra y SQL Server cancela una (error 1205). Pasó en la CI el 2026-11-29 y el 2026-12-02, y se reprodujo a mano el 2026-12-03.
 *
 * Solo se sustituye reservar_avisos_citas_externas_en (la versión de 0110), con ALTER; el resto es igual:
 *   - DEADLOCK_PRIORITY LOW: en un choque, pierde siempre la tarea, nunca el trabajo de una persona.
 *   - Si la cancelan, repite el cálculo y la reserva, hasta 3 intentos. Es seguro: no hay transacción alrededor (si la hubiera, no se repite) y la reserva no duplica avisos
 *     (NOT EXISTS y la clave única UX_envios_correo_referencia).
 * No cambia permisos: ALTER los conserva.
 */

CREATE PROCEDURE dbo.reservar_avisos_citas_externas_en
    @ahora_utc DATETIME2(3),
    @idioma NVARCHAR(2),
    @version NVARCHAR(8)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    -- Es una tarea de fondo que se repite cada minuto: si choca con otra sesión, es ella la que cede.
    SET DEADLOCK_PRIORITY LOW;
    IF @idioma NOT IN (N'es', N'ca') OR @version IS NULL OR LEN(@version) = 0
        THROW 50890, 'REMINDER_PARAMETERS_INVALID', 1;

    -- Las zonas en uso que están ahora dentro de la franja de envío (de las 10:00 a las 18:59 allí), con su «hoy». Fuera de ella no se reserva nada.
    CREATE TABLE #ventana (nombre_windows NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL PRIMARY KEY, hoy DATE NOT NULL);
    INSERT INTO #ventana (nombre_windows, hoy)
    SELECT zona.nombre_windows, CAST(now_local.local AS DATE)
      FROM (SELECT DISTINCT nombre_windows FROM dbo.zonas_vigentes_centros) zona
     CROSS APPLY (SELECT CAST(@ahora_utc AT TIME ZONE 'UTC' AT TIME ZONE zona.nombre_windows AS DATETIME2(3)) AS local) now_local
     WHERE DATEPART(HOUR, now_local.local) >= 10 AND DATEPART(HOUR, now_local.local) < 19;

    IF NOT EXISTS (SELECT 1 FROM #ventana)
    BEGIN
        SELECT CAST(0 AS INT) AS reservadas;
        RETURN;
    END;

    DECLARE @creadas INT = 0, @zona NVARCHAR(64), @hoy DATE, @intento INT = 1;
    CREATE TABLE #pendientes (nombre_windows NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL PRIMARY KEY, hoy DATE NOT NULL);
    CREATE TABLE #calculo (
        centro_id UNIQUEIDENTIFIER NOT NULL, cita_id UNIQUEIDENTIFIER NOT NULL, fecha DATE NOT NULL, tramo NVARCHAR(2) COLLATE Latin1_General_100_BIN2 NOT NULL, vinculo_id UNIQUEIDENTIFIER NOT NULL,
        familiar_id UNIQUEIDENTIFIER NOT NULL, correo NVARCHAR(254) NULL, correo_confirmado_en DATETIME2(3) NULL, motivo_codigo NVARCHAR(24) NULL);
    CREATE TABLE #calculo_zona (
        centro_id UNIQUEIDENTIFIER NOT NULL, cita_id UNIQUEIDENTIFIER NOT NULL, fecha DATE NOT NULL, tramo NVARCHAR(2) COLLATE Latin1_General_100_BIN2 NOT NULL, vinculo_id UNIQUEIDENTIFIER NOT NULL,
        familiar_id UNIQUEIDENTIFIER NOT NULL, correo NVARCHAR(254) NULL, correo_confirmado_en DATETIME2(3) NULL, motivo_codigo NVARCHAR(24) NULL);

    WHILE 1 = 1
    BEGIN
        BEGIN TRY
            -- Cada intento empieza de cero: lo calculado en uno cancelado no vale.
            TRUNCATE TABLE #calculo;
            DELETE FROM #pendientes;
            INSERT INTO #pendientes SELECT nombre_windows, hoy FROM #ventana;

            -- Una vuelta por zona (como mucho unas pocas): se calcula con el «hoy» de esa zona y solo se guardan los centros que la usan.
            WHILE EXISTS (SELECT 1 FROM #pendientes)
            BEGIN
                SELECT TOP (1) @zona = nombre_windows, @hoy = hoy FROM #pendientes ORDER BY nombre_windows;
                DELETE FROM #pendientes WHERE nombre_windows = @zona;
                TRUNCATE TABLE #calculo_zona;
                INSERT INTO #calculo_zona EXEC dbo.calcular_avisos_citas_externas @hoy = @hoy;
                INSERT INTO #calculo
                SELECT notice.* FROM #calculo_zona notice JOIN dbo.zonas_vigentes_centros zc ON zc.centro_id = notice.centro_id WHERE zc.nombre_windows = @zona;
            END;

            INSERT INTO dbo.envios_correo
                (id, centro_id, plantilla_codigo, plantilla_version, idioma, familiar_id, referencia_id, referencia_clave, estado_codigo, motivo_codigo, intentos, creado_en, resuelto_en)
            SELECT NEWID(), notice.centro_id, CASE WHEN notice.tramo = '2D' THEN 'AVISO_CITA_EXTERNA_SIN_CUBRIR' ELSE 'AVISO_CITA_EXTERNA' END, @version, @idioma, notice.familiar_id, notice.cita_id,
                   notice.tramo + '|' + CONVERT(NVARCHAR(10), notice.fecha, 23), 'PENDIENTE', NULL, 0, @ahora_utc, NULL
              FROM #calculo notice
             WHERE notice.motivo_codigo IS NULL AND notice.correo IS NOT NULL AND notice.correo_confirmado_en IS NOT NULL
               AND NOT EXISTS (SELECT 1 FROM dbo.envios_correo existing
                                WHERE existing.plantilla_codigo = CASE WHEN notice.tramo = '2D' THEN 'AVISO_CITA_EXTERNA_SIN_CUBRIR' ELSE 'AVISO_CITA_EXTERNA' END
                                  AND existing.referencia_id = notice.cita_id AND existing.referencia_clave = notice.tramo + '|' + CONVERT(NVARCHAR(10), notice.fecha, 23)
                                  AND existing.familiar_id = notice.familiar_id);
            SET @creadas = @@ROWCOUNT;
            BREAK;
        END TRY
        BEGIN CATCH
            -- Otra copia de la aplicación reservó lo mismo a la vez: la clave única lo impide y esa copia ya lo tiene. La vuelta siguiente reserva lo que falte.
            IF ERROR_NUMBER() IN (2601, 2627)
            BEGIN
                SET @creadas = 0;
                BREAK;
            END;
            -- Interbloqueo: se repite, salvo que haya una transacción alrededor (la cancelación ya la deshizo entera) o se hayan agotado los intentos.
            IF ERROR_NUMBER() <> 1205 OR @@TRANCOUNT > 0 OR @intento >= 3
                THROW;
            SET @intento += 1;
        END CATCH;
    END;

    SELECT @creadas AS reservadas;
END;
GO
