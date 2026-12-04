-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.comprobar_aviso_cita_externa_en
    @envio_id UNIQUEIDENTIFIER,
    @ahora_utc DATETIME2(3)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @cita UNIQUEIDENTIFIER, @familiar UNIQUEIDENTIFIER, @centro UNIQUEIDENTIFIER, @clave NVARCHAR(40), @plantilla NVARCHAR(32), @estado NVARCHAR(10);
    SELECT @cita = referencia_id, @familiar = familiar_id, @centro = centro_id, @clave = referencia_clave, @plantilla = plantilla_codigo, @estado = estado_codigo
      FROM dbo.envios_correo WHERE id = @envio_id;

    -- «Hoy» en la zona del centro del aviso (sin centro, la de Madrid, y el aviso saldrá como «cita no vigente»).
    DECLARE @zona NVARCHAR(64) = ISNULL((SELECT nombre_windows FROM dbo.zonas_vigentes_centros WHERE centro_id = @centro), N'Romance Standard Time');
    DECLARE @local DATETIME2(3) = CAST(@ahora_utc AT TIME ZONE 'UTC' AT TIME ZONE @zona AS DATETIME2(3));
    DECLARE @hoy DATE = CAST(@local AS DATE);

    DECLARE @tramo NVARCHAR(2) = LEFT(@clave, 2), @fecha DATE = TRY_CONVERT(DATE, SUBSTRING(@clave, 4, 10), 23);
    DECLARE @motivo NVARCHAR(24), @cuenta UNIQUEIDENTIFIER, @vinculo UNIQUEIDENTIFIER;

    IF @cita IS NULL OR @estado <> 'PENDIENTE' OR @fecha IS NULL OR @tramo NOT IN ('7D', '1D', '2D')
       OR @plantilla <> CASE WHEN @tramo = '2D' THEN 'AVISO_CITA_EXTERNA_SIN_CUBRIR' ELSE 'AVISO_CITA_EXTERNA' END
        SET @motivo = 'CITA_NO_VIGENTE';
    ELSE IF @fecha <> DATEADD(DAY, CASE @tramo WHEN '7D' THEN 7 WHEN '1D' THEN 1 ELSE 2 END, @hoy)
        SET @motivo = 'FUERA_DE_PLAZO';
    ELSE IF NOT EXISTS (SELECT 1 FROM dbo.citas_externas WHERE id = @cita AND centro_id = @centro AND fecha = @fecha
                           AND estado_codigo IN ('PROGRAMADA', 'CONFIRMADA_HOSPITAL') AND visibilidad_familia_codigo <> 'OCULTA')
        SET @motivo = CASE WHEN EXISTS (SELECT 1 FROM dbo.citas_externas WHERE id = @cita AND centro_id = @centro AND fecha = @fecha
                                           AND estado_codigo IN ('PROGRAMADA', 'CONFIRMADA_HOSPITAL') AND visibilidad_familia_codigo = 'OCULTA')
                           THEN 'FAMILIA_NO_VE' ELSE 'CITA_NO_VIGENTE' END;
    ELSE
    BEGIN
        -- Una fila sin motivo quiere decir que sale; si la persona ya no figura entre los vinculados de la cita, no hay a quién escribir.
        DECLARE @encontrado BIT = 0;
        CREATE TABLE #calculo (
            centro_id UNIQUEIDENTIFIER NOT NULL, cita_id UNIQUEIDENTIFIER NOT NULL, fecha DATE NOT NULL, tramo NVARCHAR(2) COLLATE Latin1_General_100_BIN2 NOT NULL, vinculo_id UNIQUEIDENTIFIER NOT NULL,
            familiar_id UNIQUEIDENTIFIER NOT NULL, correo NVARCHAR(254) NULL, correo_confirmado_en DATETIME2(3) NULL, motivo_codigo NVARCHAR(24) NULL);
        INSERT INTO #calculo EXEC dbo.calcular_avisos_citas_externas @hoy = @hoy, @cita = @cita;
        SELECT TOP (1) @encontrado = 1, @motivo = notice.motivo_codigo, @vinculo = notice.vinculo_id
          FROM #calculo notice
         WHERE notice.cita_id = @cita AND notice.familiar_id = @familiar AND notice.tramo = @tramo AND notice.fecha = @fecha;
        IF @encontrado = 0
            SET @motivo = 'SIN_ACCESO';
        ELSE
            SELECT @cuenta = cuenta_id FROM dbo.familiares WHERE id = @familiar AND centro_id = @centro;
    END;

    SELECT @motivo AS motivo, @cuenta AS cuenta_id, @vinculo AS vinculo_id, @fecha AS fecha;
END;
GO
