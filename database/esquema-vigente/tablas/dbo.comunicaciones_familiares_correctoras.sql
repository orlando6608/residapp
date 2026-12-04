-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicaciones_familiares_correctoras (
    id UNIQUEIDENTIFIER NOT NULL,
    comunicacion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    texto NVARCHAR(2000) NOT NULL,
    publicada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    publicada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cfco PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cfco_comunicacion FOREIGN KEY (comunicacion_id, centro_id) REFERENCES dbo.comunicaciones_familiares (id, centro_id),
    CONSTRAINT FK_cfco_cuenta FOREIGN KEY (publicada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cfco_texto CHECK (len(ltrim(rtrim([texto])))>(0)),
    CONSTRAINT CK_cfco_tipo CHECK ([tipo_codigo]='RELEVANTE' OR [tipo_codigo]='ORDINARIA')
);
GO
CREATE NONCLUSTERED INDEX IX_cfco_comunicacion ON dbo.comunicaciones_familiares_correctoras (comunicacion_id);
CREATE NONCLUSTERED INDEX IX_cfco_residente ON dbo.comunicaciones_familiares_correctoras (centro_id, residente_id, publicada_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correctoras AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correctoras AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_correctoras;
GO

CREATE TRIGGER dbo.TR_cfco_immutable ON dbo.comunicaciones_familiares_correctoras INSTEAD OF UPDATE, DELETE AS
    THROW 50510, 'FAMILY_COMMUNICATION_CORRECTIVE_IMMUTABLE', 1;
GO

/* El residente es el del comunicado, y no se publica una correctora sobre un comunicado retirado. */
CREATE TRIGGER dbo.TR_cfco_valid ON dbo.comunicaciones_familiares_correctoras AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares family ON family.id = i.comunicacion_id AND family.residente_id = i.residente_id
         WHERE family.id IS NULL)
        THROW 50512, 'FAMILY_COMMUNICATION_CORRECTIVE_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.comunicaciones_familiares_retiradas withdrawal ON withdrawal.comunicacion_id = i.comunicacion_id)
        THROW 50513, 'FAMILY_COMMUNICATION_WITHDRAWN', 1;
END;
GO
