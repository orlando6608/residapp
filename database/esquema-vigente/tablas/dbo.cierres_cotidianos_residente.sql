-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cierres_cotidianos_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_no_valorable NVARCHAR(500) NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    temperatura_celsius DECIMAL(4, 1) NULL,
    clasificacion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    motivo_prioritario_codigo NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NULL,
    aviso_directo_documentado NVARCHAR(1000) NULL,
    turno_id UNIQUEIDENTIFIER NULL,
    turno_fecha DATE NULL,
    CONSTRAINT PK_ccr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ccr_account FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ccr_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_ccr_turno FOREIGN KEY (centro_id, turno_id) REFERENCES dbo.turnos_catalogo (centro_id, id),
    CONSTRAINT FK_ccr_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_ccr_change CHECK ([tipo_codigo]='CAMBIO_ENVIADO' AND ([clasificacion_codigo]='PRIORITARIO' OR [clasificacion_codigo]='ORDINARIO') OR [tipo_codigo]<>'CAMBIO_ENVIADO' AND [clasificacion_codigo] IS NULL AND [temperatura_celsius] IS NULL AND [motivo_prioritario_codigo] IS NULL AND [aviso_directo_documentado] IS NULL),
    CONSTRAINT CK_ccr_priority CHECK ([clasificacion_codigo]='PRIORITARIO' AND [motivo_prioritario_codigo] IS NOT NULL AND len(ltrim(rtrim(isnull([aviso_directo_documentado],''))))>(0) OR [clasificacion_codigo]='ORDINARIO' AND [motivo_prioritario_codigo] IS NULL AND [aviso_directo_documentado] IS NULL OR [clasificacion_codigo] IS NULL),
    CONSTRAINT CK_ccr_profile CHECK ([registrado_por_perfil]='AUXILIAR'),
    CONSTRAINT CK_ccr_reason CHECK ([tipo_codigo]='NO_VALORABLE' AND len(ltrim(rtrim(isnull([motivo_no_valorable],''))))>(0) OR ([tipo_codigo]='CAMBIO_ENVIADO' OR [tipo_codigo]='SIN_CAMBIOS') AND [motivo_no_valorable] IS NULL),
    CONSTRAINT CK_ccr_turno CHECK ([turno_id] IS NULL AND [turno_fecha] IS NULL OR [turno_id] IS NOT NULL AND [turno_fecha] IS NOT NULL),
    CONSTRAINT CK_ccr_type CHECK ([tipo_codigo]='CAMBIO_ENVIADO' OR [tipo_codigo]='NO_VALORABLE' OR [tipo_codigo]='SIN_CAMBIOS')
);
GO
CREATE NONCLUSTERED INDEX IX_ccr_resident_time ON dbo.cierres_cotidianos_residente (centro_id, residente_id, ocurrido_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_ccr_scope ON dbo.cierres_cotidianos_residente (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cierres_cotidianos_residente;
GO

/* Mientras haya una suspensión abierta, no se escribe nada clínico sobre el residente. */
CREATE TRIGGER dbo.TR_cc_suspension_guard ON dbo.cierres_cotidianos_residente AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_ccr_immutable ON dbo.cierres_cotidianos_residente INSTEAD OF UPDATE, DELETE AS
    THROW 50300, 'DAILY_CLOSURE_IMMUTABLE', 1;
GO
