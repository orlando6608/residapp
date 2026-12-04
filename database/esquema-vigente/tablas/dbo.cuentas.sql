-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cuentas (
    id UNIQUEIDENTIFIER NOT NULL,
    sujeto_externo NVARCHAR(200) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_accounts_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    nombre_visible NVARCHAR(200) NULL,
    CONSTRAINT PK_accounts PRIMARY KEY CLUSTERED (id),
    CONSTRAINT CK_accounts_display_name CHECK ([nombre_visible] IS NULL OR len(ltrim(rtrim([nombre_visible])))>(0)),
    CONSTRAINT CK_accounts_status CHECK ([estado]='SUSPENDED' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_accounts_external_subject ON dbo.cuentas (sujeto_externo);
GO

CREATE TRIGGER dbo.TR_acc_no_delete ON dbo.cuentas INSTEAD OF DELETE AS
    THROW 50411, 'ACCOUNT_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_acc_update_guard ON dbo.cuentas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.sujeto_externo COLLATE Latin1_General_100_BIN2 <> d.sujeto_externo COLLATE Latin1_General_100_BIN2
           OR i.creado_en <> d.creado_en)
        THROW 50410, 'ACCOUNT_UPDATE_INVALID', 1;
    -- Cambiar el id dejaría deleted sin pareja en inserted.
    IF (SELECT COUNT(*) FROM deleted d JOIN inserted i ON i.id = d.id) <> (SELECT COUNT(*) FROM deleted)
        THROW 50410, 'ACCOUNT_UPDATE_INVALID', 1;
END;
GO
