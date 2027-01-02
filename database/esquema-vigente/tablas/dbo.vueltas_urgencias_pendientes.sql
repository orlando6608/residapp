-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vueltas_urgencias_pendientes (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    que_falta NVARCHAR(500) NOT NULL,
    perfil_responsable_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_prevista DATE NOT NULL,
    hora_prevista TIME(0) NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_vup PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_vup_evento UNIQUE NONCLUSTERED (id, evento_id, residente_id, centro_id),
    CONSTRAINT FK_vup_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vup_informe FOREIGN KEY (evento_id) REFERENCES dbo.informes_derivacion (evento_id),
    CONSTRAINT FK_vup_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_vup_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_vup_que_falta CHECK (len(ltrim(rtrim([que_falta])))>(0)),
    CONSTRAINT CK_vup_responsable CHECK ([perfil_responsable_codigo]='MEDICINA' OR [perfil_responsable_codigo]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_vup_centro ON dbo.vueltas_urgencias_pendientes (centro_id, perfil_responsable_codigo, fecha_prevista);
CREATE NONCLUSTERED INDEX IX_vup_evento ON dbo.vueltas_urgencias_pendientes (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.vueltas_urgencias_pendientes;
GO

CREATE TRIGGER dbo.TR_vup_guard ON dbo.vueltas_urgencias_pendientes AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id WHERE ea.estado_codigo = 'CERRADO')
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO
CREATE TRIGGER dbo.TR_vup_immutable ON dbo.vueltas_urgencias_pendientes INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
