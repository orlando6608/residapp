-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.eventos_acceso (
    id UNIQUEIDENTIFIER NOT NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NULL,
    tipo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    sesion_id UNIQUEIDENTIFIER NULL,
    ip NVARCHAR(45) NULL,
    CONSTRAINT PK_eventos_acceso PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_eventos_acceso_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_eventos_acceso_sesion FOREIGN KEY (sesion_id) REFERENCES dbo.sesiones (id),
    CONSTRAINT CK_eventos_acceso_entrada CHECK (NOT ([tipo]='ENTRADA_PASSKEY' OR [tipo]='ENTRADA_DESARROLLO' OR [tipo]='ENTRADA') OR [cuenta_id] IS NOT NULL AND [sesion_id] IS NOT NULL),
    CONSTRAINT CK_eventos_acceso_tipo CHECK ([tipo]='PASSKEY_FALLIDA' OR [tipo]='PASSKEY_BAJA' OR [tipo]='PASSKEY_ALTA' OR [tipo]='ENTRADA_PASSKEY' OR [tipo]='VINCULACION_ACEPTADA' OR [tipo]='SESION_CERRADA' OR [tipo]='CODIGOS_REGENERADOS' OR [tipo]='CONTRASENA_CAMBIADA' OR [tipo]='INVITACION_NO_VALIDA' OR [tipo]='RECUPERACION_USADA' OR [tipo]='INVITACION_USADA' OR [tipo]='CODIGO_RECUPERACION_USADO' OR [tipo]='SEGUNDO_FACTOR_ALTA' OR [tipo]='SEGUNDO_FACTOR_FALLIDO' OR [tipo]='BLOQUEO' OR [tipo]='CONTRASENA_FALLIDA' OR [tipo]='ENTRADA')
);
GO
CREATE NONCLUSTERED INDEX IX_eventos_acceso_cuenta ON dbo.eventos_acceso (cuenta_id, ocurrido_en);
GO

CREATE TRIGGER dbo.TR_eventos_acceso_no_delete ON dbo.eventos_acceso INSTEAD OF DELETE AS
    THROW 50538, 'ACCESS_EVENT_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_eventos_acceso_no_update ON dbo.eventos_acceso INSTEAD OF UPDATE AS
    THROW 50537, 'ACCESS_EVENT_UPDATE_FORBIDDEN', 1;
GO
