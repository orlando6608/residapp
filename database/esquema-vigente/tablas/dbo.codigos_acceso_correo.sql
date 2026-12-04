-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.codigos_acceso_correo (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    resumen VARBINARY(32) NULL,
    creado_en DATETIME2(3) NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    intentos_fallidos TINYINT NOT NULL CONSTRAINT DF_codigos_acceso_intentos DEFAULT ((0)),
    cerrado_en DATETIME2(3) NULL,
    motivo_cierre NVARCHAR(12) COLLATE Latin1_General_100_BIN2 NULL,
    cuenta_para_limites BIT NOT NULL CONSTRAINT DF_codigos_acceso_limites DEFAULT ((1)),
    plantilla_version NVARCHAR(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    idioma NVARCHAR(2) COLLATE Latin1_General_100_BIN2 NOT NULL,
    envio_estado_codigo NVARCHAR(10) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_codigos_acceso_envio DEFAULT (N'PENDIENTE'),
    envio_motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    acs_operacion_id NVARCHAR(64) NULL,
    CONSTRAINT PK_codigos_acceso_correo PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_codigos_acceso_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_codigos_acceso_cierre CHECK ([cerrado_en] IS NULL AND [motivo_cierre] IS NULL AND [resumen] IS NOT NULL OR [cerrado_en] IS NOT NULL AND [motivo_cierre] IS NOT NULL AND ([motivo_cierre]='CADUCADO' OR [motivo_cierre]='NO_ENVIADO' OR [motivo_cierre]='AGOTADO' OR [motivo_cierre]='ANULADO' OR [motivo_cierre]='USADO') AND [resumen] IS NULL),
    CONSTRAINT CK_codigos_acceso_envio CHECK (([envio_estado_codigo]='ENVIADO' OR [envio_estado_codigo]='PENDIENTE') AND [envio_motivo_codigo] IS NULL OR [envio_estado_codigo]='FALLIDO' AND [envio_motivo_codigo] IS NOT NULL AND ([envio_motivo_codigo]='TIEMPO_AGOTADO' OR [envio_motivo_codigo]='ACS_NO_DISPONIBLE' OR [envio_motivo_codigo]='ACS_RECHAZADO' OR [envio_motivo_codigo]='DESTINO_NO_PERMITIDO')),
    CONSTRAINT CK_codigos_acceso_fechas CHECK ([caduca_en]>[creado_en]),
    CONSTRAINT CK_codigos_acceso_idioma CHECK ([idioma]='ca' OR [idioma]='es')
);
GO
CREATE NONCLUSTERED INDEX IX_codigos_acceso_cuenta ON dbo.codigos_acceso_correo (cuenta_id, creado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_codigos_acceso_vivo ON dbo.codigos_acceso_correo (cuenta_id) WHERE ([cerrado_en] IS NULL);
GO

-- Un código no cambia de cuenta ni de plazo, sus fallos no bajan y, cerrado, no vuelve a estar vivo.
CREATE TRIGGER dbo.TR_codigos_acceso_guard ON dbo.codigos_acceso_correo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d LEFT JOIN inserted i ON i.id = d.id
         WHERE i.id IS NULL OR i.cuenta_id <> d.cuenta_id OR i.creado_en <> d.creado_en OR i.caduca_en <> d.caduca_en
            OR i.intentos_fallidos < d.intentos_fallidos
            OR (d.cerrado_en IS NOT NULL AND (i.cerrado_en IS NULL OR i.cerrado_en <> d.cerrado_en OR i.motivo_cierre <> d.motivo_cierre))
            OR (i.resumen IS NOT NULL AND (d.resumen IS NULL OR i.resumen <> d.resumen)))
        THROW 51180, 'ACCESS_CODE_UPDATE_INVALID', 1;
END;
GO
