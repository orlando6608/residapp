-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_cambios (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cita_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    actor_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actor_perfil_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_anterior DATE NULL,
    fecha_nueva DATE NULL,
    hora_anterior TIME(0) NULL,
    hora_nueva TIME(0) NULL,
    estado_anterior_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    estado_nuevo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    motivo NVARCHAR(100) NULL,
    causa_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cext_cambios PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cext_cambios_cita FOREIGN KEY (centro_id, cita_id) REFERENCES dbo.citas_externas (centro_id, id),
    CONSTRAINT FK_cext_cambios_cuenta FOREIGN KEY (actor_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cext_cambios_accion CHECK ([accion_codigo]='CANCELADA' OR [accion_codigo]='ESTADO_CAMBIADO' OR [accion_codigo]='REPROGRAMADA' OR [accion_codigo]='MODIFICADA' OR [accion_codigo]='CREADA'),
    CONSTRAINT CK_cext_cambios_causa CHECK ([causa_codigo] IS NULL OR [causa_codigo]='BAJA_RESIDENTE' AND [accion_codigo]='CANCELADA' AND [motivo_codigo] IS NULL),
    CONSTRAINT CK_cext_cambios_estado_anterior CHECK ([estado_anterior_codigo] IS NULL OR ([estado_anterior_codigo]='CANCELADA' OR [estado_anterior_codigo]='NO_ACUDIDA' OR [estado_anterior_codigo]='REALIZADA' OR [estado_anterior_codigo]='CONFIRMADA_HOSPITAL' OR [estado_anterior_codigo]='PROGRAMADA')),
    CONSTRAINT CK_cext_cambios_estado_nuevo CHECK ([estado_nuevo_codigo] IS NULL OR ([estado_nuevo_codigo]='CANCELADA' OR [estado_nuevo_codigo]='NO_ACUDIDA' OR [estado_nuevo_codigo]='REALIZADA' OR [estado_nuevo_codigo]='CONFIRMADA_HOSPITAL' OR [estado_nuevo_codigo]='PROGRAMADA')),
    CONSTRAINT CK_cext_cambios_motivo CHECK ([motivo] IS NULL OR len(ltrim(rtrim([motivo])))>(0) AND charindex(nchar((10)),[motivo])=(0) AND charindex(nchar((13)),[motivo])=(0) AND charindex(nchar((9)),[motivo])=(0)),
    CONSTRAINT CK_cext_cambios_motivo_codigo CHECK ([motivo_codigo] IS NULL OR ([motivo_codigo]='OTRO' OR [motivo_codigo]='ERROR_DE_REGISTRO' OR [motivo_codigo]='PETICION_DE_LA_FAMILIA' OR [motivo_codigo]='CAMBIO_EN_EL_CENTRO' OR [motivo_codigo]='FALTA_TRANSPORTE_O_ACOMPANANTE' OR [motivo_codigo]='CAMBIO_DEL_HOSPITAL')),
    CONSTRAINT CK_cext_cambios_motivo_exigido CHECK (([accion_codigo]='CANCELADA' OR [accion_codigo]='REPROGRAMADA') AND ([motivo_codigo] IS NOT NULL OR [causa_codigo] IS NOT NULL) OR NOT ([accion_codigo]='CANCELADA' OR [accion_codigo]='REPROGRAMADA') AND [motivo_codigo] IS NULL AND [motivo] IS NULL),
    CONSTRAINT CK_cext_cambios_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_cext_cambios_perfil CHECK ([actor_perfil_codigo]='ENFERMERIA' OR [actor_perfil_codigo]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cext_cambios_numero ON dbo.citas_externas_cambios (cita_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_cambios AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_cambios AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_cambios;
GO

/* La causa BAJA_RESIDENTE solo se admite con el texto fijo de la aplicación y una baja de ese residente creada en la MISMA transacción (bajas_residente.transaccion_id, 0042):
   no hay otra forma de anotar una cancelación «por la baja». */
CREATE TRIGGER dbo.TR_cext_cambios_causa ON dbo.citas_externas_cambios AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.causa_codigo IS NOT NULL
           AND (ISNULL(i.motivo, N'') <> N'Cancelada por el sistema al dar de baja al residente.'
                OR NOT EXISTS (SELECT 1 FROM dbo.citas_externas c WITH (FORCESEEK)
                                 JOIN dbo.bajas_residente b ON b.residente_id = c.residente_id AND b.centro_id = c.centro_id
                                WHERE c.id = i.cita_id AND c.centro_id = i.centro_id AND b.transaccion_id = CURRENT_TRANSACTION_ID())))
        THROW 50935, 'EXTERNAL_APPOINTMENT_CAUSE_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_cext_cambios_immutable ON dbo.citas_externas_cambios INSTEAD OF UPDATE, DELETE AS
    THROW 50930, 'EXTERNAL_APPOINTMENT_CHANGE_IMMUTABLE', 1;
GO
