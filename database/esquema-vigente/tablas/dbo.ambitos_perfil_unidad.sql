-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.ambitos_perfil_unidad (
    id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    concedido_en DATETIME2(3) NOT NULL,
    concedido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    revocado_en DATETIME2(3) NULL,
    revocado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_pus PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_pus_granted_by FOREIGN KEY (concedido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pus_revoked_by FOREIGN KEY (revocado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pus_scope FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT FK_pus_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_pus_revocation CHECK ([revocado_en] IS NULL AND [revocado_por_cuenta_id] IS NULL OR [revocado_en] IS NOT NULL AND [revocado_por_cuenta_id] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_pus_lookup ON dbo.ambitos_perfil_unidad (centro_id, unidad_id, ambito_perfil_id, revocado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_pus_active ON dbo.ambitos_perfil_unidad (ambito_perfil_id, unidad_id) WHERE ([revocado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_asignacion_escribe]([centro_id],[concedido_por_cuenta_id])) ON dbo.ambitos_perfil_unidad AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.ambitos_perfil_unidad AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.ambitos_perfil_unidad;
GO
CREATE TRIGGER dbo.TR_pus_no_delete ON dbo.ambitos_perfil_unidad INSTEAD OF DELETE AS
    THROW 50111, 'PROFILE_UNIT_SCOPE_DELETE_FORBIDDEN', 1;
GO
CREATE TRIGGER dbo.TR_pus_revoke_only ON dbo.ambitos_perfil_unidad AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.revocado_en IS NOT NULL OR i.revocado_en IS NULL
           OR i.ambito_perfil_id <> d.ambito_perfil_id OR i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id
           OR i.concedido_en <> d.concedido_en OR i.concedido_por_cuenta_id <> d.concedido_por_cuenta_id)
        THROW 50110, 'PROFILE_UNIT_SCOPE_REVOKE_ONLY', 1;
END;
GO
