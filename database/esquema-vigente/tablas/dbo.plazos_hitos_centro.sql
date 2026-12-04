-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.plazos_hitos_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hito_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    plazo_minutos INT NULL,
    plazo_prioritario_minutos INT NULL,
    CONSTRAINT PK_phc PRIMARY KEY CLUSTERED (centro_id, hito_codigo),
    CONSTRAINT FK_phc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_phc_hito CHECK ([hito_codigo]='REALIZACION_INDICACION' OR [hito_codigo]='LECTURA_INDICACION' OR [hito_codigo]='LLAMADA_FAMILIA' OR [hito_codigo]='INFORME_DERIVACION' OR [hito_codigo]='RECEPCION_TRANSFERENCIA' OR [hito_codigo]='VALORACION_MEDICA' OR [hito_codigo]='VALORACION_ENFERMERIA'),
    CONSTRAINT CK_phc_plazo CHECK ([plazo_minutos] IS NULL OR [plazo_minutos]>=(1) AND [plazo_minutos]<=(10080)),
    CONSTRAINT CK_phc_plazo_prioritario CHECK ([plazo_prioritario_minutos] IS NULL OR [plazo_prioritario_minutos]>=(1) AND [plazo_prioritario_minutos]<=(10080))
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro;
GO
