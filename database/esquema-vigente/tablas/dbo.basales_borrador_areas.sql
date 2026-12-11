-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_borrador_areas (
    id UNIQUEIDENTIFIER NOT NULL,
    borrador_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    area_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    catalogo_version_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    respuestas_json NVARCHAR(MAX) NOT NULL,
    observacion NVARCHAR(1000) NULL,
    fuente_informacion_sustituta_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    fuente_informacion_sustituta_otro_texto NVARCHAR(500) NULL,
    fecha_informacion_sustituta DATE NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_bda PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bda_draft FOREIGN KEY (borrador_id, residente_id, centro_id) REFERENCES dbo.basales_borrador (id, residente_id, centro_id),
    CONSTRAINT FK_bda_recorded_by FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_bda_area CHECK ([area_codigo]='AYUDAS_HABITUALES' OR [area_codigo]='SUENO' OR [area_codigo]='CONDUCTA' OR [area_codigo]='COMUNICACION' OR [area_codigo]='COGNICION' OR [area_codigo]='ASEO_HIGIENE' OR [area_codigo]='CONTINENCIA' OR [area_codigo]='ALIMENTACION' OR [area_codigo]='MOVILIDAD'),
    CONSTRAINT CK_bda_catalog CHECK ([catalogo_version_codigo]='BASAL_AREAS_V0_1'),
    CONSTRAINT CK_bda_feeding_enteral CHECK ([area_codigo]<>'ALIMENTACION' OR (isnull(json_value([respuestas_json],'$.foodTextureCode'),'')<>'NO_APLICA' AND isnull(json_value([respuestas_json],'$.liquidConsistencyCode'),'')<>'NO_APLICA' OR json_value([respuestas_json],'$.routeCode')='ENTERAL')),
    CONSTRAINT CK_bda_json CHECK (isjson([respuestas_json])=(1)),
    CONSTRAINT CK_bda_profile CHECK ([registrado_por_perfil]='MEDICINA' OR [registrado_por_perfil]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_bda_scope ON dbo.basales_borrador_areas (centro_id, residente_id, borrador_id, area_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_bda_area ON dbo.basales_borrador_areas (borrador_id, area_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_areas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_areas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador_areas;
GO
-- Mutable solo mientras el borrador padre está ACTIVE (traduce las 3 triggers
-- *_mutable_only_while_active_* / *_insert_only_while_active en una sola).
CREATE TRIGGER dbo.TR_bda_active_guard ON dbo.basales_borrador_areas AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador d WHERE d.id = i.borrador_id AND d.estado = 'ACTIVE'))
        THROW 50170, 'BASELINE_DRAFT_AREA_PARENT_NOT_ACTIVE', 1;
    IF EXISTS (SELECT 1 FROM deleted d WHERE NOT EXISTS (SELECT 1 FROM dbo.basales_borrador bd WHERE bd.id = d.borrador_id AND bd.estado = 'ACTIVE'))
        THROW 50171, 'BASELINE_DRAFT_AREA_IMMUTABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_bda_suspension_guard ON dbo.basales_borrador_areas AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT residente_id, centro_id FROM inserted UNION ALL SELECT residente_id, centro_id FROM deleted) r
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = r.residente_id AND s.centro_id = r.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
