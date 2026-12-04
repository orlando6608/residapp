-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_version_barthel_items (
    id UNIQUEIDENTIFIER NOT NULL,
    barthel_id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    instrumento_version_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    item_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    opcion_seleccionada_codigo NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    puntuacion_otorgada INT NOT NULL,
    CONSTRAINT PK_bvbi PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bvbi_barthel FOREIGN KEY (barthel_id, version_basal_id, residente_id, centro_id, instrumento_version_codigo) REFERENCES dbo.basales_version_barthel (id, version_basal_id, residente_id, centro_id, instrumento_version_codigo),
    CONSTRAINT CK_bvbi_score CHECK ([puntuacion_otorgada]=(15) OR [puntuacion_otorgada]=(10) OR [puntuacion_otorgada]=(5) OR [puntuacion_otorgada]=(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_bvbi_item ON dbo.basales_version_barthel_items (barthel_id, item_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel_items AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel_items AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel_items;
GO
CREATE TRIGGER dbo.TR_bvbi_immutable ON dbo.basales_version_barthel_items INSTEAD OF UPDATE, DELETE AS
    THROW 50183, 'BASELINE_VERSION_BARTHEL_ITEM_IMMUTABLE', 1;
GO
