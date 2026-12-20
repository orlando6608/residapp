-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
/* El horario inicial de un servicio: sin @servicio_codigo, el del único servicio del centro (como hasta ahora). No pisa una fila que ya exista; la frecuencia es la del centro si ya tiene alguna. */
CREATE   PROCEDURE dbo.fijar_horario_inicial_centro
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
