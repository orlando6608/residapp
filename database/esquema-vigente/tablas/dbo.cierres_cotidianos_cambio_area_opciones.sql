-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cierres_cotidianos_cambio_area_opciones (
    id UNIQUEIDENTIFIER NOT NULL,
    area_id UNIQUEIDENTIFIER NOT NULL,
    area_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    opcion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_cccao PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cccao_area FOREIGN KEY (centro_id, area_id, area_codigo) REFERENCES dbo.cierres_cotidianos_cambio_areas (centro_id, id, area_codigo),
    CONSTRAINT CK_cccao_opcion CHECK ([opcion_codigo]='PIEL_ENROJECIDA' OR [opcion_codigo]='HEMATOMA' OR [opcion_codigo]='UPP' OR [opcion_codigo]='HERIDA' OR [opcion_codigo]='SOMNOLENCIA' OR [opcion_codigo]='INSOMNIO' OR [opcion_codigo]='CAMBIOS_COLORACION_ORINA' OR [opcion_codigo]='DISMINUCION_DIURESIS' OR [opcion_codigo]='ESTRENIMIENTO' OR [opcion_codigo]='DIARREA' OR [opcion_codigo]='DOLOR_OTRO' OR [opcion_codigo]='DOLOR_ABDOMINAL' OR [opcion_codigo]='DOLOR_MMII' OR [opcion_codigo]='DOLOR_MMSS' OR [opcion_codigo]='CEFALEA' OR [opcion_codigo]='HIPERREACTIVIDAD' OR [opcion_codigo]='AGRESIVIDAD' OR [opcion_codigo]='IRRITABILIDAD' OR [opcion_codigo]='DISMINUCION_ANIMO' OR [opcion_codigo]='DEBILIDAD_GENERALIZADA' OR [opcion_codigo]='CAMINA_CON_DIFICULTAD' OR [opcion_codigo]='INCAPACIDAD_CAMINAR' OR [opcion_codigo]='NO_QUIERE_LEVANTARSE' OR [opcion_codigo]='COME_MENOS_HABITUAL' OR [opcion_codigo]='ATRAGANTAMIENTO' OR [opcion_codigo]='DISMINUCION_INGESTA_LIQUIDOS' OR [opcion_codigo]='RECHAZA_INGESTA' OR [opcion_codigo]='NULA_INGESTA')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cccao_opcion ON dbo.cierres_cotidianos_cambio_area_opciones (area_id, opcion_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_area_opciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_area_opciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_cambio_area_opciones;
GO

CREATE TRIGGER dbo.TR_cccao_immutable ON dbo.cierres_cotidianos_cambio_area_opciones INSTEAD OF UPDATE, DELETE AS
    THROW 50302, 'DAILY_CLOSURE_CHANGE_AREA_OPTION_IMMUTABLE', 1;
GO
