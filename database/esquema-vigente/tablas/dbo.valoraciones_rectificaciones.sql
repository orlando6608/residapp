-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.valoraciones_rectificaciones (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NOT NULL,
    motivo NVARCHAR(500) NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_vr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_vr_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vr_registrado_por FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_vr_motivo CHECK (len(ltrim(rtrim([motivo])))>(0)),
    CONSTRAINT CK_vr_perfil CHECK ([perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA'),
    CONSTRAINT CK_vr_texto CHECK (len(ltrim(rtrim([texto])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_vr_evento ON dbo.valoraciones_rectificaciones (evento_id, perfil_codigo);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_rectificaciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_rectificaciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_rectificaciones;
GO

CREATE TRIGGER dbo.TR_vr_immutable ON dbo.valoraciones_rectificaciones INSTEAD OF UPDATE, DELETE AS
    THROW 50382, 'ASSESSMENT_RECTIFICATION_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_vr_suspension_guard ON dbo.valoraciones_rectificaciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
