-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_borrador_barthel (
    id UNIQUEIDENTIFIER NOT NULL,
    borrador_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    instrumento_version_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_bdb_instrument DEFAULT ('BARTHEL_COMUN_V0_1'),
    fecha_valoracion DATE NULL,
    puntuacion_total INT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_bdb PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bdb_draft FOREIGN KEY (borrador_id, residente_id, centro_id) REFERENCES dbo.basales_borrador (id, residente_id, centro_id),
    CONSTRAINT FK_bdb_recorded_by FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_bdb_instrument CHECK ([instrumento_version_codigo]='BARTHEL_COMUN_V0_1'),
    CONSTRAINT CK_bdb_profile CHECK ([registrado_por_perfil]='MEDICINA' OR [registrado_por_perfil]='ENFERMERIA'),
    CONSTRAINT CK_bdb_total CHECK ([puntuacion_total] IS NULL OR [puntuacion_total]>=(0) AND [puntuacion_total]<=(100))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_bdb_draft ON dbo.basales_borrador_barthel (borrador_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_bdb_scope ON dbo.basales_borrador_barthel (id, borrador_id, residente_id, centro_id, instrumento_version_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_barthel;
GO
CREATE TRIGGER dbo.TR_bdb_active_guard ON dbo.basales_borrador_barthel AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador d WHERE d.id = i.borrador_id AND d.estado = 'ACTIVE'))
        THROW 50172, 'BASELINE_DRAFT_BARTHEL_PARENT_NOT_ACTIVE', 1;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador bd WHERE bd.id = d.borrador_id AND bd.estado = 'ACTIVE'))
        THROW 50173, 'BASELINE_DRAFT_BARTHEL_IMMUTABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_bdb_suspension_guard ON dbo.basales_borrador_barthel AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT residente_id, centro_id FROM inserted UNION ALL SELECT residente_id, centro_id FROM deleted) r
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = r.residente_id AND s.centro_id = r.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
