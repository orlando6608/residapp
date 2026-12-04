-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.plazos_hitos_centro_historial (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hito_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    plazo_anterior_minutos INT NULL,
    prioritario_anterior_minutos INT NULL,
    plazo_nuevo_minutos INT NULL,
    prioritario_nuevo_minutos INT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_phch PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_phch_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_phch_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_phch_hito CHECK ([hito_codigo]='REALIZACION_INDICACION' OR [hito_codigo]='LECTURA_INDICACION' OR [hito_codigo]='LLAMADA_FAMILIA' OR [hito_codigo]='INFORME_DERIVACION' OR [hito_codigo]='RECEPCION_TRANSFERENCIA' OR [hito_codigo]='VALORACION_MEDICA' OR [hito_codigo]='VALORACION_ENFERMERIA'),
    CONSTRAINT CK_phch_perfil CHECK ([cambiado_por_perfil]='DIRECCION_CLINICA')
);
GO
CREATE NONCLUSTERED INDEX IX_phch_centro_fecha ON dbo.plazos_hitos_centro_historial (centro_id, cambiado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro_historial AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro_historial AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.plazos_hitos_centro_historial;
GO

CREATE TRIGGER dbo.TR_phch_immutable ON dbo.plazos_hitos_centro_historial INSTEAD OF UPDATE, DELETE AS
    THROW 50460, 'PROCESS_DEADLINES_HISTORY_IMMUTABLE', 1;
GO
