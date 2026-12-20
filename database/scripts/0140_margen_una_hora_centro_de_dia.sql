/*
 * 0140 — El horario con el que nace un Centro de Día pasa a tener 1 hora de margen en vez de 30 minutos, con la misma hora de publicación, las 17:30 (CJ, 2026-12-19, confirmaciones-rapidas-cj
 * 3.4; decidido por Orlando el 2026-12-20 sin volver a preguntar; lectura de dpo-residapp del 2026-12-20: admisible con las condiciones del 0128, ver
 * docs/privacidad/unidades-dos-tipos-etiqueta-y-familia-lectura-dpo.md, apartado 4). Con 1 hora, lo guardado después de las 16:30 sale al día siguiente.
 *
 * Solo para lo que nazca desde ahora: un centro nuevo, el servicio de Centro de Día que se añade a un centro que nunca lo tuvo y la corrección de tipo de un centro que nunca cambió su horario.
 * NO se actualiza ninguna fila: los centros que ya tienen la suya conservan su hora y su margen (también al dar de baja el servicio y volver a añadirlo) y lo ya guardado conserva su hora
 * de publicación. «Ver el horario sugerido» propone 17:30 y 1 hora a todos los Centros de Día (lo pone la aplicación y no se guarda solo).
 *
 * El procedimiento es el del 0128 sin más cambio que el margen: mismas comprobaciones, mismo EXECUTE AS OWNER y mismos permisos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF COL_LENGTH(N'dbo.comunicados_horario_centro', N'servicio_codigo') IS NULL OR OBJECT_ID(N'dbo.fijar_horario_inicial_centro', N'P') IS NULL
    THROW 51216, 'HORARIO_POR_SERVICIO_NO_EXISTE: aplica antes 0127', 1;
GO
/* El horario inicial de un servicio: sin @servicio_codigo, el del único servicio del centro (como hasta ahora). No pisa una fila que ya exista; la frecuencia es la del centro si ya tiene alguna. */
CREATE OR ALTER PROCEDURE dbo.fijar_horario_inicial_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16) = NULL
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51140, 'FAMILY_SCHEDULE_INITIAL_FORBIDDEN', 1;

    -- Lo que sigue se ordena por la fila del centro (quien llama ya la tiene bloqueada: el alta, la corrección o añadir un servicio), no con HOLDLOCK sobre el horario: si la fila del servicio aún no
    -- existe, HOLDLOCK bloquea el hueco hasta la clave siguiente, que es de otro centro, y el alta de un centro y la corrección de otro se interbloqueaban.
    DECLARE @bloqueo UNIQUEIDENTIFIER = (SELECT id FROM dbo.centros WITH (UPDLOCK, ROWLOCK) WHERE id = @centro_id);
    DECLARE @tipo NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @tipo = MAX(service.servicio_codigo)
      FROM dbo.servicios_centro service WITH (FORCESEEK)
      JOIN dbo.centros center ON center.id = service.centro_id AND center.codigo <> N'PLATAFORMA'
     WHERE service.centro_id = @centro_id
       AND (@servicio_codigo IS NULL OR service.servicio_codigo = @servicio_codigo COLLATE Latin1_General_100_BIN2);
    IF @servicios <> 1
        THROW 51141, 'FAMILY_SCHEDULE_INITIAL_CENTER_INVALID', 1;

    -- La frecuencia del resumen es la del centro (la de sus otros servicios vigentes) o, si no tiene ninguna, la de siempre.
    DECLARE @frecuencia NVARCHAR(16) = ISNULL((
        SELECT TOP (1) h.resumen_frecuencia_codigo FROM dbo.comunicados_horario_centro h WITH (FORCESEEK)
          JOIN dbo.servicios_centro s WITH (FORCESEEK) ON s.centro_id = h.centro_id AND s.servicio_codigo = h.servicio_codigo
         WHERE h.centro_id = @centro_id AND h.servicio_codigo <> @tipo), N'SEMANAL');

    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo)
        INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
        VALUES (@centro_id, @tipo,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN CAST('17:30' AS TIME(0)) ELSE CAST('19:00' AS TIME(0)) END,
                60, -- 1 hora en los dos servicios (0140; antes, 30 minutos en un Centro de Día).
                @frecuencia);
    ELSE
        -- La fila conservada de un servicio que vuelve: su hora y su margen se quedan; la frecuencia, la del centro.
        UPDATE dbo.comunicados_horario_centro SET resumen_frecuencia_codigo = @frecuencia
         WHERE centro_id = @centro_id AND servicio_codigo = @tipo AND resumen_frecuencia_codigo <> @frecuencia;
END;
GO

COMMIT TRANSACTION;
GO
