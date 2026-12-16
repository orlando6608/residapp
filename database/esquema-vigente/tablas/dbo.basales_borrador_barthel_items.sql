-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_borrador_barthel_items (
    id UNIQUEIDENTIFIER NOT NULL,
    barthel_id UNIQUEIDENTIFIER NOT NULL,
    borrador_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    instrumento_version_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    item_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    opcion_seleccionada_codigo NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    puntuacion_otorgada INT NOT NULL,
    CONSTRAINT PK_bdbi PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bdbi_barthel FOREIGN KEY (barthel_id, borrador_id, residente_id, centro_id, instrumento_version_codigo) REFERENCES dbo.basales_borrador_barthel (id, borrador_id, residente_id, centro_id, instrumento_version_codigo) ON DELETE CASCADE,
    CONSTRAINT CK_bdbi_item CHECK ([item_codigo]='ESCALERAS' OR [item_codigo]='DEAMBULACION' OR [item_codigo]='TRASLADO_CAMA_SILLON' OR [item_codigo]='USO_RETRETE' OR [item_codigo]='MICCION' OR [item_codigo]='DEPOSICION' OR [item_codigo]='ARREGLARSE' OR [item_codigo]='VESTIRSE' OR [item_codigo]='LAVARSE' OR [item_codigo]='COMER'),
    CONSTRAINT CK_bdbi_score CHECK ([puntuacion_otorgada]=(15) OR [puntuacion_otorgada]=(10) OR [puntuacion_otorgada]=(5) OR [puntuacion_otorgada]=(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_bdbi_item ON dbo.basales_borrador_barthel_items (barthel_id, item_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel_items AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel_items AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel_items;
GO
CREATE TRIGGER dbo.TR_bdbi_active_guard ON dbo.basales_borrador_barthel_items AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador d WHERE d.id = i.borrador_id AND d.estado = 'ACTIVE'))
        THROW 50174, 'BASELINE_DRAFT_BARTHEL_ITEM_PARENT_NOT_ACTIVE', 1;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador bd WHERE bd.id = d.borrador_id AND bd.estado = 'ACTIVE'))
        THROW 50175, 'BASELINE_DRAFT_BARTHEL_ITEM_IMMUTABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_bdbi_suspension_guard ON dbo.basales_borrador_barthel_items AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
