-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicados_horario_centro_historial (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hora_anterior TIME(0) NOT NULL,
    margen_anterior_minutos INT NOT NULL,
    hora_nueva TIME(0) NOT NULL,
    margen_nuevo_minutos INT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    resumen_anterior_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_chch_resumen_anterior DEFAULT ('SEMANAL'),
    resumen_nuevo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_chch_resumen_nuevo DEFAULT ('SEMANAL'),
    servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_chch PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_chch_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_chch_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_chch_margen CHECK ([margen_anterior_minutos]>=(0) AND [margen_anterior_minutos]<=(1440) AND ([margen_nuevo_minutos]>=(0) AND [margen_nuevo_minutos]<=(1440))),
    CONSTRAINT CK_chch_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_chch_resumen_anterior CHECK ([resumen_anterior_codigo]='DIARIA' OR [resumen_anterior_codigo]='SEMANAL'),
    CONSTRAINT CK_chch_resumen_nuevo CHECK ([resumen_nuevo_codigo]='DIARIA' OR [resumen_nuevo_codigo]='SEMANAL'),
    CONSTRAINT CK_chch_servicio CHECK ([servicio_codigo] IS NULL OR ([servicio_codigo]=N'CENTRO_DE_DIA' OR [servicio_codigo]=N'RESIDENCIA') AND datalength([servicio_codigo])=(2)*len([servicio_codigo]))
);
GO
CREATE NONCLUSTERED INDEX IX_chch_centro_fecha ON dbo.comunicados_horario_centro_historial (centro_id, cambiado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro_historial AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro_historial AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro_historial;
GO

CREATE TRIGGER dbo.TR_chch_immutable ON dbo.comunicados_horario_centro_historial INSTEAD OF UPDATE, DELETE AS
    THROW 50500, 'FAMILY_COMMUNICATION_SCHEDULE_HISTORY_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_chch_servicio ON dbo.comunicados_horario_centro_historial AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE (i.servicio_codigo IS NULL
                AND (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) <> 1)
            OR (i.servicio_codigo IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo)))
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
END;
GO
