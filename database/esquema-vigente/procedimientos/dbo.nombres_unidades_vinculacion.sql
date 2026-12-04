-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE PROCEDURE dbo.nombres_unidades_vinculacion
    @resumen_token NVARCHAR(64),
    @ahora DATETIME2(3)
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT unit.nombre_visible AS nombre
      FROM dbo.vinculaciones_cuenta link
      JOIN dbo.vinculaciones_cuenta_unidades link_unit ON link_unit.vinculacion_id = link.id
      JOIN dbo.unidades unit ON unit.centro_id = link_unit.centro_id AND unit.id = link_unit.unidad_id
     WHERE link.resumen_token = @resumen_token
       AND link.anulada_en IS NULL AND link.canjeada_en IS NULL AND link.caduca_en > @ahora
     ORDER BY unit.nombre_visible;
END;
GO
