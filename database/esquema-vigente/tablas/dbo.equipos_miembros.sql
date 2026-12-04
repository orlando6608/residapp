-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.equipos_miembros (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    equipo_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    concedido_en DATETIME2(3) NOT NULL,
    concedido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    revocado_en DATETIME2(3) NULL,
    revocado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_team_members PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_tm_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_tm_granted_by FOREIGN KEY (concedido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_tm_revoked_by FOREIGN KEY (revocado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_tm_team FOREIGN KEY (centro_id, equipo_id) REFERENCES dbo.equipos (centro_id, id),
    CONSTRAINT CK_tm_revocation CHECK ([revocado_en] IS NULL AND [revocado_por_cuenta_id] IS NULL OR [revocado_en] IS NOT NULL AND [revocado_por_cuenta_id] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_tm_account ON dbo.equipos_miembros (cuenta_id, revocado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_tm_active ON dbo.equipos_miembros (equipo_id, cuenta_id) WHERE ([revocado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos_miembros AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos_miembros AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos_miembros;
GO
CREATE TRIGGER dbo.TR_tm_no_delete ON dbo.equipos_miembros INSTEAD OF DELETE AS
    THROW 50455, 'TEAM_MEMBER_DELETE_FORBIDDEN', 1;
GO
CREATE TRIGGER dbo.TR_tm_revoke_only ON dbo.equipos_miembros AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
         WHERE d.revocado_en IS NOT NULL OR i.revocado_en IS NULL
            OR i.centro_id <> d.centro_id OR i.equipo_id <> d.equipo_id OR i.cuenta_id <> d.cuenta_id
            OR i.concedido_en <> d.concedido_en OR i.concedido_por_cuenta_id <> d.concedido_por_cuenta_id)
        THROW 50454, 'TEAM_MEMBER_REVOKE_ONLY', 1;
END;
GO
