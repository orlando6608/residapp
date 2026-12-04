-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicaciones_familiares_publicacion_anticipada (
    id UNIQUEIDENTIFIER NOT NULL,
    comunicacion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    publicada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    publicada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cfpa PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cfpa_comunicacion FOREIGN KEY (comunicacion_id, centro_id) REFERENCES dbo.comunicaciones_familiares (id, centro_id),
    CONSTRAINT FK_cfpa_cuenta FOREIGN KEY (publicada_por_cuenta_id) REFERENCES dbo.cuentas (id)
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cfpa_comunicacion ON dbo.comunicaciones_familiares_publicacion_anticipada (comunicacion_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_publicacion_anticipada AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_publicacion_anticipada AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_publicacion_anticipada;
GO

CREATE TRIGGER dbo.TR_cfpa_immutable ON dbo.comunicaciones_familiares_publicacion_anticipada INSTEAD OF UPDATE, DELETE AS
    THROW 50480, 'FAMILY_COMMUNICATION_PUBLICATION_IMMUTABLE', 1;
GO
