-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.ambitos_perfil_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    concedido_en DATETIME2(3) NOT NULL,
    concedido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    revocado_en DATETIME2(3) NULL,
    revocado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_prs PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_prs_granted_by FOREIGN KEY (concedido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_prs_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_prs_revoked_by FOREIGN KEY (revocado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_prs_scope FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT CK_prs_revocation CHECK ([revocado_en] IS NULL AND [revocado_por_cuenta_id] IS NULL OR [revocado_en] IS NOT NULL AND [revocado_por_cuenta_id] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_prs_lookup ON dbo.ambitos_perfil_residente (centro_id, residente_id, ambito_perfil_id, revocado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_prs_active ON dbo.ambitos_perfil_residente (ambito_perfil_id, residente_id) WHERE ([revocado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ambitos_perfil_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ambitos_perfil_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ambitos_perfil_residente;
GO
CREATE TRIGGER dbo.TR_prs_no_delete ON dbo.ambitos_perfil_residente INSTEAD OF DELETE AS
    THROW 50121, 'PROFILE_RESIDENT_SCOPE_DELETE_FORBIDDEN', 1;
GO
CREATE TRIGGER dbo.TR_prs_revoke_only ON dbo.ambitos_perfil_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.revocado_en IS NOT NULL OR i.revocado_en IS NULL
           OR i.ambito_perfil_id <> d.ambito_perfil_id OR i.centro_id <> d.centro_id OR i.residente_id <> d.residente_id
           OR i.concedido_en <> d.concedido_en OR i.concedido_por_cuenta_id <> d.concedido_por_cuenta_id)
        THROW 50120, 'PROFILE_RESIDENT_SCOPE_REVOKE_ONLY', 1;
END;
GO
