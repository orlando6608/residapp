-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    equipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    modalidad_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    inicio_en DATETIME2(3) NOT NULL,
    fin_en DATETIME2(3) NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    operacion_id UNIQUEIDENTIFIER NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_citas PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_citas_centro UNIQUE NONCLUSTERED (centro_id, id),
    CONSTRAINT FK_citas_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_citas_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_citas_vinculo FOREIGN KEY (centro_id, residente_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, residente_id, id),
    CONSTRAINT CK_citas_equipo CHECK ([equipo_codigo]='ENFERMERIA' OR [equipo_codigo]='MEDICO'),
    CONSTRAINT CK_citas_estado CHECK ([estado_codigo]='FINALIZADA' OR [estado_codigo]='CANCELADA' OR [estado_codigo]='CONFIRMADA'),
    CONSTRAINT CK_citas_modalidad CHECK ([modalidad_codigo]='VIDEOCONFERENCIA' OR [modalidad_codigo]='TELEFONICA' OR [modalidad_codigo]='PRESENCIAL'),
    CONSTRAINT CK_citas_rango CHECK ([fin_en]>[inicio_en])
);
GO
CREATE NONCLUSTERED INDEX IX_citas_agenda ON dbo.citas (centro_id, inicio_en);
CREATE NONCLUSTERED INDEX IX_citas_residente ON dbo.citas (centro_id, residente_id, inicio_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_citas_hueco ON dbo.citas (centro_id, equipo_codigo, inicio_en) WHERE ([estado_codigo]<>'CANCELADA');
CREATE UNIQUE NONCLUSTERED INDEX UX_citas_operacion ON dbo.citas (cuenta_id, operacion_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas;
GO

CREATE TRIGGER dbo.TR_citas_no_delete ON dbo.citas INSTEAD OF DELETE AS
    THROW 50521, 'APPOINTMENT_NO_DELETE', 1;
GO

/* De una cita solo cambian el estado y la hora (reprogramar); el residente, el vínculo, quien reservó, el equipo y la modalidad no. Una cita
   cancelada o finalizada no vuelve a cambiar. */
CREATE TRIGGER dbo.TR_citas_update_guard ON dbo.citas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(centro_id) OR UPDATE(residente_id) OR UPDATE(vinculo_id) OR UPDATE(cuenta_id) OR UPDATE(equipo_codigo) OR UPDATE(modalidad_codigo)
       OR UPDATE(operacion_id) OR UPDATE(creada_en) OR UPDATE(id)
        THROW 50522, 'APPOINTMENT_IDENTITY_IMMUTABLE', 1;
    IF EXISTS (SELECT 1 FROM deleted WHERE estado_codigo <> 'CONFIRMADA')
        THROW 50523, 'APPOINTMENT_CLOSED', 1;
END;
GO
