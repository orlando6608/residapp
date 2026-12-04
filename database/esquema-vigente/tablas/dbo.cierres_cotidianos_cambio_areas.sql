-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cierres_cotidianos_cambio_areas (
    id UNIQUEIDENTIFIER NOT NULL,
    cierre_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    area_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto_libre NVARCHAR(1000) NULL,
    CONSTRAINT PK_ccca PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ccca_closure FOREIGN KEY (cierre_id, residente_id, centro_id) REFERENCES dbo.cierres_cotidianos_residente (id, residente_id, centro_id),
    CONSTRAINT CK_ccca_area CHECK ([area_codigo]='ESTADO_CONCIENCIA' OR [area_codigo]='INCIDENCIAS_CAIDAS' OR [area_codigo]='PARTICIPACION_RELACION_SOCIAL' OR [area_codigo]='LESIONES_PIEL' OR [area_codigo]='SUENO' OR [area_codigo]='HECES_DIURESIS' OR [area_codigo]='DOLOR_MALESTAR' OR [area_codigo]='ANIMO_CONDUCTA' OR [area_codigo]='MOVILIDAD_FUNCIONALIDAD' OR [area_codigo]='ALIMENTACION_HIDRATACION'),
    CONSTRAINT CK_ccca_text CHECK (NOT ([area_codigo]='ESTADO_CONCIENCIA' OR [area_codigo]='INCIDENCIAS_CAIDAS' OR [area_codigo]='PARTICIPACION_RELACION_SOCIAL') OR len(ltrim(rtrim(isnull([texto_libre],''))))>(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_ccca_area ON dbo.cierres_cotidianos_cambio_areas (cierre_id, area_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_ccca_centro_scope ON dbo.cierres_cotidianos_cambio_areas (centro_id, id, area_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_ccca_scope ON dbo.cierres_cotidianos_cambio_areas (id, area_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_areas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_areas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_areas;
GO

CREATE TRIGGER dbo.TR_ccca_immutable ON dbo.cierres_cotidianos_cambio_areas INSTEAD OF UPDATE, DELETE AS
    THROW 50301, 'DAILY_CLOSURE_CHANGE_AREA_IMMUTABLE', 1;
GO
