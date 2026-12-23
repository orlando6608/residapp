-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.sesiones (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    ultima_actividad_en DATETIME2(3) NOT NULL,
    cerrada_en DATETIME2(3) NULL,
    motivo_cierre NVARCHAR(20) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_sesiones PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_sesiones_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_sesiones_cierre CHECK ([cerrada_en] IS NULL AND [motivo_cierre] IS NULL OR [cerrada_en]>=[creada_en] AND ([motivo_cierre]='SUSPENSION' OR [motivo_cierre]='CAMBIO_CORREO' OR [motivo_cierre]='CIERRE_PROPIO' OR [motivo_cierre]='RECUPERACION' OR [motivo_cierre]='CAMBIO_IDENTIDAD' OR [motivo_cierre]='CADUCIDAD' OR [motivo_cierre]='INACTIVIDAD' OR [motivo_cierre]='LOGOUT')),
    CONSTRAINT CK_sesiones_fechas CHECK ([caduca_en]>[creada_en] AND [ultima_actividad_en]>=[creada_en])
);
GO
CREATE NONCLUSTERED INDEX IX_sesiones_cuenta_abiertas ON dbo.sesiones (cuenta_id) WHERE ([cerrada_en] IS NULL);
GO

CREATE TRIGGER dbo.TR_sesiones_no_delete ON dbo.sesiones INSTEAD OF DELETE AS
    THROW 50536, 'SESSION_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_sesiones_update_guard ON dbo.sesiones AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.cuenta_id <> d.cuenta_id OR i.creada_en <> d.creada_en OR i.caduca_en <> d.caduca_en
           OR i.ultima_actividad_en < d.ultima_actividad_en
           OR (d.cerrada_en IS NOT NULL AND (i.cerrada_en IS NULL OR i.cerrada_en <> d.cerrada_en
               OR i.motivo_cierre <> d.motivo_cierre OR i.ultima_actividad_en <> d.ultima_actividad_en)))
        THROW 50535, 'SESSION_UPDATE_INVALID', 1;
    -- Cambiar el id dejaría deleted sin pareja en inserted.
    IF (SELECT COUNT(*) FROM deleted d JOIN inserted i ON i.id = d.id) <> (SELECT COUNT(*) FROM deleted)
        THROW 50535, 'SESSION_UPDATE_INVALID', 1;
END;
GO
