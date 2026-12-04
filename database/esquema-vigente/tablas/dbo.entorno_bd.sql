-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.entorno_bd (
    id TINYINT NOT NULL,
    tipo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_entorno_bd PRIMARY KEY CLUSTERED (id),
    CONSTRAINT CK_entorno_bd_id CHECK ([id]=(1)),
    CONSTRAINT CK_entorno_bd_tipo CHECK ([tipo]=N'Desarrollo')
);
GO
