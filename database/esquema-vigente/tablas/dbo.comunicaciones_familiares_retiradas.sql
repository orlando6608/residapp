-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicaciones_familiares_retiradas (
    id UNIQUEIDENTIFIER NOT NULL,
    comunicacion_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    motivo NVARCHAR(500) NOT NULL,
    retirada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    retirada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cfr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cfr_comunicacion FOREIGN KEY (comunicacion_id, centro_id) REFERENCES dbo.comunicaciones_familiares (id, centro_id),
    CONSTRAINT FK_cfr_cuenta FOREIGN KEY (retirada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cfr_motivo CHECK (len(ltrim(rtrim([motivo])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_cfr_residente ON dbo.comunicaciones_familiares_retiradas (centro_id, residente_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cfr_comunicacion ON dbo.comunicaciones_familiares_retiradas (comunicacion_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_retiradas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_retiradas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicaciones_familiares_retiradas;
GO

CREATE TRIGGER dbo.TR_cfr_immutable ON dbo.comunicaciones_familiares_retiradas INSTEAD OF UPDATE, DELETE AS
    THROW 50511, 'FAMILY_COMMUNICATION_WITHDRAWAL_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_cfr_valid ON dbo.comunicaciones_familiares_retiradas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.comunicaciones_familiares family ON family.id = i.comunicacion_id AND family.residente_id = i.residente_id
         WHERE family.id IS NULL)
        THROW 50514, 'FAMILY_COMMUNICATION_WITHDRAWAL_RESIDENT_INVALID', 1;
END;
GO
