-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.residentes_familiares (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    familiar_id UNIQUEIDENTIFIER NOT NULL,
    relacion NVARCHAR(100) NOT NULL,
    vinculado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    vinculado_en DATETIME2(3) NOT NULL,
    es_referente BIT NOT NULL CONSTRAINT DF_rfa_referente DEFAULT ((0)),
    es_tutor_legal BIT NOT NULL CONSTRAINT DF_rfa_tutor DEFAULT ((0)),
    desvinculado_en DATETIME2(3) NULL,
    desvinculado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    desvinculado_motivo NVARCHAR(500) NULL,
    CONSTRAINT PK_residentes_familiares PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_rfa_centro UNIQUE NONCLUSTERED (centro_id, id),
    CONSTRAINT UQ_rfa_residente UNIQUE NONCLUSTERED (centro_id, residente_id, id),
    CONSTRAINT FK_rfa_desvinculado_por FOREIGN KEY (desvinculado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rfa_familiar FOREIGN KEY (centro_id, familiar_id) REFERENCES dbo.familiares (centro_id, id),
    CONSTRAINT FK_rfa_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rfa_vinculado_por FOREIGN KEY (vinculado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_rfa_desvinculo CHECK ([desvinculado_en] IS NULL AND [desvinculado_por_cuenta_id] IS NULL AND [desvinculado_motivo] IS NULL OR [desvinculado_en] IS NOT NULL AND [desvinculado_por_cuenta_id] IS NOT NULL AND [desvinculado_motivo] IS NOT NULL AND len(ltrim(rtrim([desvinculado_motivo])))>(0)),
    CONSTRAINT CK_rfa_relacion CHECK (len(ltrim(rtrim([relacion])))>(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_rfa_par ON dbo.residentes_familiares (residente_id, familiar_id) WHERE ([desvinculado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_familiares AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_familiares AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_familiares;
GO

CREATE TRIGGER dbo.TR_rfa_no_delete ON dbo.residentes_familiares INSTEAD OF DELETE AS
    THROW 50403, 'RESIDENT_FAMILY_LINK_DELETE_FORBIDDEN', 1;
GO

/* Mismas reglas de siempre, y un vínculo ya desvinculado no admite ningún cambio más. */
CREATE TRIGGER dbo.TR_rfa_update_guard ON dbo.residentes_familiares AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.centro_id <> d.centro_id OR i.residente_id <> d.residente_id OR i.familiar_id <> d.familiar_id
           OR i.vinculado_por_cuenta_id <> d.vinculado_por_cuenta_id OR i.vinculado_en <> d.vinculado_en)
        THROW 50402, 'RESIDENT_FAMILY_LINK_UPDATE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM deleted d WHERE d.desvinculado_en IS NOT NULL)
        THROW 50402, 'RESIDENT_FAMILY_LINK_UPDATE_INVALID', 1;
END;
GO
