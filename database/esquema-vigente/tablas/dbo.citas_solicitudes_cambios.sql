-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_solicitudes_cambios (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    solicitud_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    actor_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actor_perfil_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    inicio_propuesto_en DATETIME2(3) NULL,
    detalle NVARCHAR(500) NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    causa_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_citas_solicitudes_cambios PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_citas_solicitudes_cambios_cuenta FOREIGN KEY (actor_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_citas_solicitudes_cambios_solicitud FOREIGN KEY (centro_id, solicitud_id) REFERENCES dbo.citas_solicitudes (centro_id, id),
    CONSTRAINT CK_citas_solicitudes_cambios_accion CHECK ([accion_codigo]='CERRADA' OR [accion_codigo]='CANCELADA' OR [accion_codigo]='ACEPTADA' OR [accion_codigo]='OTRO_HORARIO' OR [accion_codigo]='PROPUESTA' OR [accion_codigo]='CREADA'),
    CONSTRAINT CK_citas_solicitudes_cambios_causa CHECK ([causa_codigo] IS NULL OR [causa_codigo]='BAJA_RESIDENTE' AND [accion_codigo]='CERRADA'),
    CONSTRAINT CK_citas_solicitudes_cambios_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_citas_solicitudes_cambios_perfil CHECK ([actor_perfil_codigo]='ADMINISTRACION' OR [actor_perfil_codigo]='FAMILIAR')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_citas_solicitudes_cambios_numero ON dbo.citas_solicitudes_cambios (solicitud_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes_cambios AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes_cambios AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes_cambios;
GO

CREATE TRIGGER dbo.TR_citas_solicitudes_cambios_causa ON dbo.citas_solicitudes_cambios AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.causa_codigo IS NOT NULL
           AND (ISNULL(i.detalle, N'') <> N'Cerrada por el sistema al dar de baja al residente.'
                OR NOT EXISTS (SELECT 1 FROM dbo.citas_solicitudes s WITH (FORCESEEK)
                                 JOIN dbo.bajas_residente b ON b.residente_id = s.residente_id AND b.centro_id = s.centro_id
                                WHERE s.id = i.solicitud_id AND s.centro_id = i.centro_id AND b.transaccion_id = CURRENT_TRANSACTION_ID())))
        THROW 50581, 'APPOINTMENT_REQUEST_CAUSE_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_citas_solicitudes_cambios_immutable ON dbo.citas_solicitudes_cambios INSTEAD OF UPDATE, DELETE AS
    THROW 50530, 'APPOINTMENT_REQUEST_CHANGE_IMMUTABLE', 1;
GO
