-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.eventos_clinicos (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    estado_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_ec_estado DEFAULT ('PENDIENTE'),
    observacion NVARCHAR(2000) NOT NULL,
    clasificacion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    datos_clinicos_pertinentes NVARCHAR(2000) NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_ec PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ec_account FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ec_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_ec_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_ec_clasificacion CHECK ([clasificacion_codigo]='PRIORITARIO' OR [clasificacion_codigo]='ORDINARIO'),
    CONSTRAINT CK_ec_estado CHECK ([estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_ec_observacion CHECK (len(ltrim(rtrim([observacion])))>(0)),
    CONSTRAINT CK_ec_profile CHECK ([registrado_por_perfil]='MEDICINA' OR [registrado_por_perfil]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_ec_resident_time ON dbo.eventos_clinicos (centro_id, residente_id, ocurrido_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_ec_perfil ON dbo.eventos_clinicos (id, registrado_por_perfil);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_clinicos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_clinicos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_clinicos;
GO

CREATE TRIGGER dbo.TR_ec_immutable ON dbo.eventos_clinicos INSTEAD OF UPDATE, DELETE AS
    THROW 50303, 'CLINICAL_EVENT_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_ec_suspension_guard ON dbo.eventos_clinicos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
