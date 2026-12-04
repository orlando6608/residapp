-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

-- Lo que se vería afectado al cambiar la zona de un centro: las franjas de citas activas y las citas futuras sin cancelar. Son dos números, sin identificar a nadie. citas y citas_franjas tienen
-- seguridad por filas del centro del ámbito (0054), así que Plataforma, que no tiene ámbito en el centro, vería ceros: el procedimiento lee con los permisos de su dueño. Solo devuelve esos dos
-- recuentos y solo lo puede ejecutar el usuario de la aplicación (no es público, a diferencia de dbo.nombres_unidades_vinculacion, 0090); la aplicación lo llama después de comprobar que quien pide
-- tiene ahora un ámbito activo de Plataforma. Un SQL inyectado desde un centro obtendría, como mucho, esos dos números de otro centro.
CREATE PROCEDURE dbo.recuento_citas_centro
    @centro_id UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SELECT (SELECT COUNT(*) FROM dbo.citas_franjas WHERE centro_id = @centro_id AND retirada_en IS NULL) AS franjas,
           (SELECT COUNT(*) FROM dbo.citas WHERE centro_id = @centro_id AND estado_codigo = 'CONFIRMADA' AND inicio_en > SYSUTCDATETIME()) AS citas;
END;
GO
