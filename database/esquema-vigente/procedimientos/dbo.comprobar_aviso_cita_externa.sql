-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.comprobar_aviso_cita_externa
    @envio_id UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    EXEC dbo.comprobar_aviso_cita_externa_en @envio_id = @envio_id, @ahora_utc = @ahora;
END;
GO
