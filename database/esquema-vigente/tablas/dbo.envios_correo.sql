-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.envios_correo (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    plantilla_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    plantilla_version NVARCHAR(8) COLLATE Latin1_General_100_BIN2 NOT NULL,
    idioma NVARCHAR(2) COLLATE Latin1_General_100_BIN2 NOT NULL,
    familiar_id UNIQUEIDENTIFIER NOT NULL,
    referencia_id UNIQUEIDENTIFIER NOT NULL,
    referencia_clave NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado_codigo NVARCHAR(10) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    acs_operacion_id NVARCHAR(64) NULL,
    intentos TINYINT NOT NULL CONSTRAINT DF_envios_correo_intentos DEFAULT ((0)),
    creado_en DATETIME2(3) NOT NULL,
    resuelto_en DATETIME2(3) NULL,
    CONSTRAINT PK_envios_correo PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_envios_correo_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_envios_correo_familiar FOREIGN KEY (centro_id, familiar_id) REFERENCES dbo.familiares (centro_id, id),
    CONSTRAINT CK_envios_correo_cambio_correo CHECK ([plantilla_codigo]<>'AVISO_CAMBIO_CORREO' OR [estado_codigo]<>'PENDIENTE'),
    CONSTRAINT CK_envios_correo_estado CHECK ([estado_codigo]='OMITIDO' OR [estado_codigo]='FALLIDO' OR [estado_codigo]='ENVIADO' OR [estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_envios_correo_idioma CHECK ([idioma]='ca' OR [idioma]='es'),
    CONSTRAINT CK_envios_correo_motivo CHECK ([motivo_codigo] IS NULL OR ([motivo_codigo]='CORREO_APAGADO' OR [motivo_codigo]='NO_PUEDE' OR [motivo_codigo]='YA_CUBIERTA' OR [motivo_codigo]='BAJA_DE_AVISOS' OR [motivo_codigo]='AVISOS_DESACTIVADOS' OR [motivo_codigo]='FAMILIA_NO_VE' OR [motivo_codigo]='RESULTADO_DESCONOCIDO' OR [motivo_codigo]='TIEMPO_AGOTADO' OR [motivo_codigo]='ACS_NO_DISPONIBLE' OR [motivo_codigo]='ACS_RECHAZADO' OR [motivo_codigo]='DESTINO_NO_PERMITIDO' OR [motivo_codigo]='FUERA_DE_PLAZO' OR [motivo_codigo]='CITA_RECIENTE' OR [motivo_codigo]='CITA_PASADA' OR [motivo_codigo]='CITA_NO_VIGENTE' OR [motivo_codigo]='PROPUESTA_NO_VIGENTE' OR [motivo_codigo]='DIRECCION_NO_CONFIRMADA' OR [motivo_codigo]='SIN_ACCESO' OR [motivo_codigo]='SIN_CORREO')),
    CONSTRAINT CK_envios_correo_plantilla CHECK ([plantilla_codigo]='AVISO_CAMBIO_CORREO' OR [plantilla_codigo]='AVISO_CITA_EXTERNA_SIN_CUBRIR' OR [plantilla_codigo]='AVISO_CITA_EXTERNA' OR [plantilla_codigo]='RECORDATORIO_CITA' OR [plantilla_codigo]='AVISO_CAMBIO_CITA' OR [plantilla_codigo]='AVISO_PROPUESTA_CITA'),
    CONSTRAINT CK_envios_correo_resolucion CHECK ([estado_codigo]='PENDIENTE' AND [motivo_codigo] IS NULL AND [resuelto_en] IS NULL OR [estado_codigo]='ENVIADO' AND [motivo_codigo] IS NULL AND [resuelto_en] IS NOT NULL OR ([estado_codigo]='OMITIDO' OR [estado_codigo]='FALLIDO') AND [motivo_codigo] IS NOT NULL AND [resuelto_en] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_envios_correo_centro ON dbo.envios_correo (centro_id, creado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_envios_correo_referencia ON dbo.envios_correo (plantilla_codigo, referencia_id, referencia_clave, familiar_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.envios_correo AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.envios_correo AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.envios_correo;
GO

CREATE TRIGGER dbo.TR_envios_correo_guard ON dbo.envios_correo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(id) OR UPDATE(centro_id) OR UPDATE(plantilla_codigo) OR UPDATE(plantilla_version) OR UPDATE(idioma) OR UPDATE(familiar_id)
       OR UPDATE(referencia_id) OR UPDATE(referencia_clave) OR UPDATE(creado_en)
        THROW 50590, 'EMAIL_LOG_IDENTITY_IMMUTABLE', 1;
    IF EXISTS (SELECT 1 FROM deleted d WHERE d.estado_codigo <> 'PENDIENTE')
        THROW 50591, 'EMAIL_LOG_ALREADY_RESOLVED', 1;
END;
GO
