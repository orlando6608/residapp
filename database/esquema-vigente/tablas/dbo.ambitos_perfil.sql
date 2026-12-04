-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.ambitos_perfil (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_ps_status DEFAULT ('ACTIVE'),
    concedido_en DATETIME2(3) NOT NULL,
    concedido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    revocado_en DATETIME2(3) NULL,
    revocado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_profile_scopes PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ps_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ps_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_ps_granted_by FOREIGN KEY (concedido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ps_revoked_by FOREIGN KEY (revocado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_ps_profile CHECK ([perfil_codigo]='PLATAFORMA' OR [perfil_codigo]='DIRECCION_CLINICA' OR [perfil_codigo]='ADMINISTRACION' OR [perfil_codigo]='FAMILIAR' OR [perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA' OR [perfil_codigo]='AUXILIAR'),
    CONSTRAINT CK_ps_revocation CHECK ([estado]='ACTIVE' AND [revocado_en] IS NULL AND [revocado_por_cuenta_id] IS NULL OR [estado]='REVOKED' AND [revocado_en] IS NOT NULL AND [revocado_por_cuenta_id] IS NOT NULL),
    CONSTRAINT CK_ps_status CHECK ([estado]='REVOKED' OR [estado]='ACTIVE')
);
GO
CREATE NONCLUSTERED INDEX IX_ps_authorization_lookup ON dbo.ambitos_perfil (centro_id, perfil_codigo, cuenta_id, estado);
CREATE UNIQUE NONCLUSTERED INDEX UX_ps_active ON dbo.ambitos_perfil (cuenta_id, centro_id, perfil_codigo) WHERE ([estado]='ACTIVE');
CREATE UNIQUE NONCLUSTERED INDEX UX_ps_id_center ON dbo.ambitos_perfil (id, centro_id);
GO
CREATE TRIGGER dbo.TR_ps_no_delete ON dbo.ambitos_perfil INSTEAD OF DELETE AS
    THROW 50101, 'PROFILE_SCOPE_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_ps_platform_center ON dbo.ambitos_perfil AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    DECLARE @PlatformCenterId UNIQUEIDENTIFIER = '5F3A1C00-0000-4000-8000-000000000001';
    IF EXISTS (SELECT 1 FROM inserted WHERE perfil_codigo = 'PLATAFORMA' AND centro_id <> @PlatformCenterId)
        THROW 50440, 'PLATFORM_PROFILE_ONLY_IN_PLATFORM_CENTER', 1;
    IF EXISTS (SELECT 1 FROM inserted WHERE perfil_codigo <> 'PLATAFORMA' AND centro_id = @PlatformCenterId)
        THROW 50441, 'PLATFORM_CENTER_ONLY_PLATFORM_PROFILE', 1;
END;
GO
-- Revoke-only + no-delete (traduce profile_scopes_revoke_only / profile_scopes_no_delete).
CREATE TRIGGER dbo.TR_ps_revoke_only ON dbo.ambitos_perfil AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.estado <> 'ACTIVE' OR i.estado <> 'REVOKED'
           OR i.cuenta_id <> d.cuenta_id OR i.centro_id <> d.centro_id OR i.perfil_codigo <> d.perfil_codigo
           OR i.concedido_en <> d.concedido_en OR i.concedido_por_cuenta_id <> d.concedido_por_cuenta_id)
        THROW 50100, 'PROFILE_SCOPE_REVOKE_ONLY', 1;
END;
GO
