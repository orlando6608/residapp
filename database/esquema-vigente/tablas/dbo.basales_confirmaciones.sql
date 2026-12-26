-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_confirmaciones (
    id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    confirmado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    confirmado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    confirmado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_bcf PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bcf_cuenta FOREIGN KEY (confirmado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bcf_version FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT CK_bcf_perfil CHECK ([confirmado_por_perfil]='ENFERMERIA')
);
GO
CREATE NONCLUSTERED INDEX IX_bcf_residente ON dbo.basales_confirmaciones (centro_id, residente_id);
CREATE NONCLUSTERED INDEX IX_bcf_version ON dbo.basales_confirmaciones (version_basal_id, confirmado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_confirmaciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_confirmaciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_confirmaciones;
GO

/* Solo se confirma el basal vigente de un residente de alta, sin suspender y sin un borrador de basal abierto. */
CREATE TRIGGER dbo.TR_bcf_guard ON dbo.basales_confirmaciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.residentes r WHERE r.id = i.residente_id AND r.centro_id = i.centro_id AND r.estado = 'ACTIVE')
            OR NOT EXISTS (SELECT 1 FROM dbo.basales_vigentes_residente v
                            WHERE v.residente_id = i.residente_id AND v.centro_id = i.centro_id AND v.version_basal_id = i.version_basal_id)
            OR EXISTS (SELECT 1 FROM dbo.basales_borrador b
                        WHERE b.residente_id = i.residente_id AND b.centro_id = i.centro_id AND b.estado = 'ACTIVE'))
        THROW 51250, 'BASELINE_CONFIRMATION_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_bcf_immutable ON dbo.basales_confirmaciones INSTEAD OF UPDATE, DELETE AS
    THROW 51251, 'BASELINE_CONFIRMATION_IMMUTABLE', 1;
GO
