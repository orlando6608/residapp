-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicaciones_familiares (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NOT NULL,
    estado_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cf_estado DEFAULT ('PENDIENTE_APROBACION'),
    preparado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    preparado_en DATETIME2(3) NOT NULL,
    publicacion_programada_en DATETIME2(3) NULL,
    CONSTRAINT PK_cf PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cf_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_cf_preparado_por FOREIGN KEY (preparado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cf_estado CHECK ([estado_codigo]='PENDIENTE_APROBACION'),
    CONSTRAINT CK_cf_texto CHECK (len(ltrim(rtrim([texto])))>(0)),
    CONSTRAINT CK_cf_tipo CHECK ([tipo_codigo]='RELEVANTE' OR [tipo_codigo]='ORDINARIA')
);
GO
CREATE NONCLUSTERED INDEX IX_cf_bandeja ON dbo.comunicaciones_familiares (centro_id, estado_codigo, preparado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_cf_evento ON dbo.comunicaciones_familiares (evento_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cf_id_centro ON dbo.comunicaciones_familiares (id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares;
GO

CREATE TRIGGER dbo.TR_cf_immutable ON dbo.comunicaciones_familiares INSTEAD OF UPDATE, DELETE AS
    THROW 50315, 'FAMILY_COMMUNICATION_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_cf_suspension_guard ON dbo.comunicaciones_familiares AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
