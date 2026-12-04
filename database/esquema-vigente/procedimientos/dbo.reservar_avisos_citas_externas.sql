-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.reservar_avisos_citas_externas
    @idioma NVARCHAR(2),
    @version NVARCHAR(8)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    EXEC dbo.reservar_avisos_citas_externas_en @ahora_utc = @ahora, @idioma = @idioma, @version = @version;
END;
GO
