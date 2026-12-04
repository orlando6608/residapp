-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

/* ---- 7. El horario inicial de comunicados sale del servicio de la lista (hasta el 0127, el único del centro) ---- */

CREATE   PROCEDURE dbo.fijar_horario_inicial_centro
    @centro_id UNIQUEIDENTIFIER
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

    DECLARE @tipo NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @tipo = MAX(service.servicio_codigo)
      FROM dbo.servicios_centro service WITH (FORCESEEK)
      JOIN dbo.centros center ON center.id = service.centro_id AND center.codigo <> N'PLATAFORMA'
     WHERE service.centro_id = @centro_id;
    IF @servicios <> 1
        THROW 51141, 'FAMILY_SCHEDULE_INITIAL_CENTER_INVALID', 1;

    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro WHERE centro_id = @centro_id)
        INSERT INTO dbo.comunicados_horario_centro (centro_id, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
        VALUES (@centro_id,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN CAST('18:00' AS TIME(0)) ELSE CAST('19:00' AS TIME(0)) END,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN 30 ELSE 60 END,
                N'SEMANAL');
END;
GO
