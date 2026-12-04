-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_version_areas (
    id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NOT NULL,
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
    CONSTRAINT PK_bva PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bva_recorded_by FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bva_version FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT CK_bva_area CHECK ([area_codigo]='AYUDAS_HABITUALES' OR [area_codigo]='SUENO' OR [area_codigo]='CONDUCTA' OR [area_codigo]='COMUNICACION' OR [area_codigo]='COGNICION' OR [area_codigo]='ASEO_HIGIENE' OR [area_codigo]='CONTINENCIA' OR [area_codigo]='ALIMENTACION' OR [area_codigo]='MOVILIDAD'),
    CONSTRAINT CK_bva_json CHECK (isjson([respuestas_json])=(1))
);
GO
CREATE NONCLUSTERED INDEX IX_bva_residente ON dbo.basales_version_areas (residente_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_bva_area ON dbo.basales_version_areas (version_basal_id, area_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_areas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_areas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_areas;
GO
-- No se traduce baseline_version_areas_copy_guard (revalida que la fila copiada coincide con el
-- borrador origen) por el mismo motivo tautológico que TR_bv_immutable; sí su inmutabilidad.
CREATE TRIGGER dbo.TR_bva_immutable ON dbo.basales_version_areas INSTEAD OF UPDATE, DELETE AS
    THROW 50181, 'BASELINE_VERSION_AREA_IMMUTABLE', 1;
GO
