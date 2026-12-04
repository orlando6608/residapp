-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.plantillas_intercambio (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    direccion NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    entidad NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nombre NVARCHAR(100) NOT NULL,
    firma_cabeceras CHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    mapeo_json NVARCHAR(MAX) NOT NULL,
    guardada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    guardada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_plantillas_intercambio PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_plantillas_intercambio_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_plantillas_intercambio_cuenta FOREIGN KEY (guardada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_plantillas_intercambio_direccion CHECK ([direccion]='EXPORT' OR [direccion]='IMPORT'),
    CONSTRAINT CK_plantillas_intercambio_entidad CHECK ([entidad]='RESIDENTS' OR [entidad]='STRUCTURE'),
    CONSTRAINT CK_plantillas_intercambio_mapeo CHECK (isjson([mapeo_json])=(1)),
    CONSTRAINT CK_plantillas_intercambio_nombre CHECK (len(ltrim(rtrim([nombre])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_plantillas_intercambio_firma ON dbo.plantillas_intercambio (centro_id, direccion, entidad, firma_cabeceras);
CREATE UNIQUE NONCLUSTERED INDEX UX_plantillas_intercambio_nombre ON dbo.plantillas_intercambio (centro_id, direccion, entidad, nombre);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plantillas_intercambio AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plantillas_intercambio AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plantillas_intercambio;
GO
