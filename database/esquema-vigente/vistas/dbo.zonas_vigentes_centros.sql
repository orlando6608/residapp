-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE VIEW dbo.zonas_vigentes_centros AS
SELECT centro.id AS centro_id,
       ISNULL(actual.zona_codigo, N'Europe/Madrid') AS zona_codigo,
       CAST(ISNULL(zona.nombre_windows, N'Romance Standard Time') AS NVARCHAR(64)) COLLATE Latin1_General_100_BIN2 AS nombre_windows
  FROM dbo.centros centro
  OUTER APPLY (SELECT TOP (1) cambio.zona_codigo FROM dbo.zonas_centro cambio WHERE cambio.centro_id = centro.id ORDER BY cambio.numero DESC) actual
  LEFT JOIN dbo.zonas_horarias zona ON zona.codigo = actual.zona_codigo;
GO
