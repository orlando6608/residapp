-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.scripts_aplicados (
    nombre NVARCHAR(200) NOT NULL,
    aplicado_en DATETIME2(3) NOT NULL CONSTRAINT DF_scripts_aplicados_aplicado_en DEFAULT (sysutcdatetime()),
    CONSTRAINT PK_scripts_aplicados PRIMARY KEY CLUSTERED (nombre)
);
GO
