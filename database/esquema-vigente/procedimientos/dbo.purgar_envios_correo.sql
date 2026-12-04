-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.purgar_envios_correo
    @lote INT = 2000
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    IF @lote < 1 OR @lote > 10000
        THROW 50850, 'EMAIL_LOG_PURGE_BATCH_INVALID', 1;

    DECLARE @limite DATETIME2(3) = DATEADD(MONTH, -12, SYSUTCDATETIME()), @borradas INT = 0, @lote_borrado INT = 1;
    WHILE @lote_borrado > 0
    BEGIN
        DELETE TOP (@lote) FROM dbo.envios_correo
         WHERE creado_en < @limite AND COALESCE(resuelto_en, creado_en) < @limite;
        SET @lote_borrado = @@ROWCOUNT;
        SET @borradas += @lote_borrado;
    END;

    SELECT @borradas AS borradas;
END;
GO
