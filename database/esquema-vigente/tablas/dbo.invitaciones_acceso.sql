-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.invitaciones_acceso (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    tipo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    resumen_token CHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    emitida_en DATETIME2(3) NOT NULL,
    emitida_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    perfil_emisor NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    usada_en DATETIME2(3) NULL,
    anulada_en DATETIME2(3) NULL,
    CONSTRAINT PK_invitaciones_acceso PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_invitaciones_acceso_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_invitaciones_acceso_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_invitaciones_acceso_emisor FOREIGN KEY (emitida_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_invitaciones_acceso_cierre CHECK ([usada_en] IS NULL OR [anulada_en] IS NULL),
    CONSTRAINT CK_invitaciones_acceso_emisor CHECK ([perfil_emisor]='ARRANQUE' OR [perfil_emisor]='PLATAFORMA' OR [perfil_emisor]='ADMINISTRACION'),
    CONSTRAINT CK_invitaciones_acceso_fechas CHECK ([caduca_en]>[emitida_en]),
    CONSTRAINT CK_invitaciones_acceso_tipo CHECK ([tipo]='RECUPERACION' OR [tipo]='ALTA')
);
GO
CREATE NONCLUSTERED INDEX IX_invitaciones_acceso_cuenta ON dbo.invitaciones_acceso (cuenta_id, tipo) INCLUDE (usada_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_invitaciones_acceso_token ON dbo.invitaciones_acceso (resumen_token);
CREATE UNIQUE NONCLUSTERED INDEX UX_invitaciones_acceso_viva ON dbo.invitaciones_acceso (cuenta_id) WHERE ([usada_en] IS NULL AND [anulada_en] IS NULL);
GO

CREATE TRIGGER dbo.TR_invitaciones_acceso_no_delete ON dbo.invitaciones_acceso INSTEAD OF DELETE AS
    THROW 50540, 'ACCESS_INVITATION_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_invitaciones_acceso_update_guard ON dbo.invitaciones_acceso AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    -- Solo cambia usada_en o anulada_en, y solo de NULL a un valor.
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.cuenta_id <> d.cuenta_id OR i.centro_id <> d.centro_id OR i.tipo <> d.tipo OR i.resumen_token <> d.resumen_token
           OR i.emitida_en <> d.emitida_en OR i.emitida_por_cuenta_id <> d.emitida_por_cuenta_id OR i.perfil_emisor <> d.perfil_emisor
           OR i.caduca_en <> d.caduca_en
           OR (d.usada_en IS NOT NULL AND (i.usada_en IS NULL OR i.usada_en <> d.usada_en))
           OR (d.anulada_en IS NOT NULL AND (i.anulada_en IS NULL OR i.anulada_en <> d.anulada_en)))
        THROW 50539, 'ACCESS_INVITATION_UPDATE_INVALID', 1;
    IF (SELECT COUNT(*) FROM deleted d JOIN inserted i ON i.id = d.id) <> (SELECT COUNT(*) FROM deleted)
        THROW 50539, 'ACCESS_INVITATION_UPDATE_INVALID', 1;
END;
GO
