-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.purgar_codigos_acceso
    @lote INT = 2000
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    IF @lote < 1 OR @lote > 10000
        THROW 51181, 'ACCESS_CODE_PURGE_BATCH_INVALID', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Un código caducado que nadie cerró pierde su resumen.
    UPDATE dbo.codigos_acceso_correo SET resumen = NULL, cerrado_en = @ahora, motivo_cierre = N'CADUCADO'
     WHERE cerrado_en IS NULL AND caduca_en < @ahora;

    DECLARE @limite DATETIME2(3) = DATEADD(DAY, -30, @ahora), @borradas INT = 0, @lote_borrado INT = 1;
    WHILE @lote_borrado > 0
    BEGIN
        DELETE TOP (@lote) FROM dbo.codigos_acceso_correo WHERE creado_en < @limite;
        SET @lote_borrado = @@ROWCOUNT;
        SET @borradas += @lote_borrado;
    END;

    SELECT @borradas AS borradas;
END;
GO
