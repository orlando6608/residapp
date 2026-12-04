-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.zonas_horarias (
    codigo NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nombre_windows NVARCHAR(60) NOT NULL,
    etiqueta NVARCHAR(80) NOT NULL,
    orden TINYINT NOT NULL,
    activa BIT NOT NULL CONSTRAINT DF_zonas_horarias_activa DEFAULT ((1)),
    CONSTRAINT PK_zonas_horarias PRIMARY KEY CLUSTERED (codigo),
    CONSTRAINT CK_zh_etiqueta CHECK (len(ltrim(rtrim([etiqueta])))>(0)),
    CONSTRAINT CK_zh_windows CHECK (len(ltrim(rtrim([nombre_windows])))>(0))
);
GO
