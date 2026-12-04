-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_solicitudes (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    equipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    modalidad_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    comentario NVARCHAR(300) NULL,
    disponibilidad_dias NVARCHAR(13) COLLATE Latin1_General_100_BIN2 NOT NULL,
    disponibilidad_franja NVARCHAR(12) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    propuesta_inicio_en DATETIME2(3) NULL,
    propuesta_fin_en DATETIME2(3) NULL,
    profesional_interno NVARCHAR(100) NULL,
    cita_id UNIQUEIDENTIFIER NULL,
    operacion_id UNIQUEIDENTIFIER NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    propuesta_en DATETIME2(3) NULL,
    propuesta_caduca_en AS (case when dateadd(hour,(48),[propuesta_en])<dateadd(hour,(-24),[propuesta_inicio_en]) then dateadd(hour,(48),[propuesta_en]) else dateadd(hour,(-24),[propuesta_inicio_en]) end) PERSISTED,
    CONSTRAINT PK_citas_solicitudes PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_citas_solicitudes_centro UNIQUE NONCLUSTERED (centro_id, id),
    CONSTRAINT FK_citas_solicitudes_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_citas_solicitudes_cita FOREIGN KEY (centro_id, cita_id) REFERENCES dbo.citas (centro_id, id),
    CONSTRAINT FK_citas_solicitudes_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_citas_solicitudes_vinculo FOREIGN KEY (centro_id, residente_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, residente_id, id),
    CONSTRAINT CK_citas_solicitudes_cita CHECK ([estado_codigo]='ACEPTADA' AND [cita_id] IS NOT NULL OR [estado_codigo]<>'ACEPTADA' AND [cita_id] IS NULL),
    CONSTRAINT CK_citas_solicitudes_comentario CHECK ([comentario] IS NULL OR len(ltrim(rtrim([comentario])))>(0)),
    CONSTRAINT CK_citas_solicitudes_equipo CHECK ([equipo_codigo]='ENFERMERIA' OR [equipo_codigo]='MEDICO'),
    CONSTRAINT CK_citas_solicitudes_estado CHECK ([estado_codigo]='CERRADA' OR [estado_codigo]='CANCELADA' OR [estado_codigo]='ACEPTADA' OR [estado_codigo]='PROPUESTA' OR [estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_citas_solicitudes_franja CHECK ([disponibilidad_franja]='TARDE' OR [disponibilidad_franja]='MANANA' OR [disponibilidad_franja]='INDIFERENTE'),
    CONSTRAINT CK_citas_solicitudes_modalidad CHECK ([modalidad_codigo]='VIDEOCONFERENCIA' OR [modalidad_codigo]='TELEFONICA' OR [modalidad_codigo]='PRESENCIAL'),
    CONSTRAINT CK_citas_solicitudes_motivo CHECK ([motivo_codigo]='OTRO' OR [motivo_codigo]='INFORMACION_CUIDADOS' OR [motivo_codigo]='CAMBIO_RECIENTE' OR [motivo_codigo]='MEDICACION' OR [motivo_codigo]='RESULTADOS' OR [motivo_codigo]='SEGUIMIENTO_GENERAL'),
    CONSTRAINT CK_citas_solicitudes_propuesta CHECK (([estado_codigo]='ACEPTADA' OR [estado_codigo]='PROPUESTA') AND [propuesta_inicio_en] IS NOT NULL AND [propuesta_fin_en] IS NOT NULL AND [propuesta_fin_en]>[propuesta_inicio_en] AND [propuesta_en] IS NOT NULL OR NOT ([estado_codigo]='ACEPTADA' OR [estado_codigo]='PROPUESTA') AND [propuesta_inicio_en] IS NULL AND [propuesta_fin_en] IS NULL AND [propuesta_en] IS NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_citas_solicitudes_centro ON dbo.citas_solicitudes (centro_id, estado_codigo, creada_en);
CREATE NONCLUSTERED INDEX IX_citas_solicitudes_propuesta ON dbo.citas_solicitudes (centro_id, equipo_codigo, propuesta_caduca_en) INCLUDE (propuesta_inicio_en, propuesta_fin_en) WHERE ([estado_codigo]='PROPUESTA');
CREATE NONCLUSTERED INDEX IX_citas_solicitudes_residente ON dbo.citas_solicitudes (centro_id, residente_id, creada_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_citas_solicitudes_abierta ON dbo.citas_solicitudes (centro_id, residente_id, equipo_codigo) WHERE ([estado_codigo] IN ('PENDIENTE', 'PROPUESTA'));
CREATE UNIQUE NONCLUSTERED INDEX UX_citas_solicitudes_operacion ON dbo.citas_solicitudes (cuenta_id, operacion_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_solicitudes;
GO

/* Una solicitud nace pendiente. */
CREATE TRIGGER dbo.TR_citas_solicitudes_insert_guard ON dbo.citas_solicitudes AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted WHERE estado_codigo <> 'PENDIENTE')
        THROW 50534, 'APPOINTMENT_REQUEST_TRANSITION_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_citas_solicitudes_no_delete ON dbo.citas_solicitudes INSTEAD OF DELETE AS
    THROW 50531, 'APPOINTMENT_REQUEST_NO_DELETE', 1;
GO

/* De una solicitud solo cambian el estado, la propuesta y la cita; el residente, el vínculo, quien la envió, el equipo, la modalidad y lo que pidió
   no. PENDIENTE pasa a PROPUESTA, CANCELADA o CERRADA; PROPUESTA, a ACEPTADA, PENDIENTE (otro horario), PROPUESTA (otra propuesta, cuando la
   anterior caducó), CANCELADA o CERRADA; el resto son finales. */
CREATE   TRIGGER dbo.TR_citas_solicitudes_update_guard ON dbo.citas_solicitudes AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(id) OR UPDATE(centro_id) OR UPDATE(residente_id) OR UPDATE(vinculo_id) OR UPDATE(cuenta_id) OR UPDATE(equipo_codigo) OR UPDATE(modalidad_codigo)
       OR UPDATE(motivo_codigo) OR UPDATE(comentario) OR UPDATE(disponibilidad_dias) OR UPDATE(disponibilidad_franja) OR UPDATE(operacion_id) OR UPDATE(creada_en)
        THROW 50532, 'APPOINTMENT_REQUEST_IDENTITY_IMMUTABLE', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE d.estado_codigo IN ('ACEPTADA', 'CANCELADA', 'CERRADA')
            OR (d.estado_codigo = 'PENDIENTE' AND i.estado_codigo NOT IN ('PROPUESTA', 'CANCELADA', 'CERRADA'))
            OR (d.estado_codigo = 'PROPUESTA' AND i.estado_codigo NOT IN ('ACEPTADA', 'PENDIENTE', 'PROPUESTA', 'CANCELADA', 'CERRADA')))
        THROW 50533, 'APPOINTMENT_REQUEST_TRANSITION_INVALID', 1;
END;
GO
