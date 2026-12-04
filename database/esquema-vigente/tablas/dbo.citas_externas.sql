-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    fecha DATE NOT NULL,
    hora TIME(0) NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    especialidad_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    lugar NVARCHAR(80) NULL,
    transporte_modo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_transporte_modo DEFAULT ('SIN_DETERMINAR'),
    transporte_estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_transporte_estado DEFAULT ('PENDIENTE'),
    acompanante_modo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_acompanante_modo DEFAULT ('SIN_DETERMINAR'),
    acompanante_estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_acompanante_estado DEFAULT ('PENDIENTE'),
    preparar_ayuno BIT NOT NULL CONSTRAINT DF_cext_prep_ayuno DEFAULT ((0)),
    preparar_informe BIT NOT NULL CONSTRAINT DF_cext_prep_informe DEFAULT ((0)),
    preparar_tarjeta BIT NOT NULL CONSTRAINT DF_cext_prep_tarjeta DEFAULT ((0)),
    preparar_medicacion BIT NOT NULL CONSTRAINT DF_cext_prep_medicacion DEFAULT ((0)),
    preparar_silla_ruedas BIT NOT NULL CONSTRAINT DF_cext_prep_silla DEFAULT ((0)),
    preparar_otra BIT NOT NULL CONSTRAINT DF_cext_prep_otra DEFAULT ((0)),
    preparar_texto NVARCHAR(100) NULL,
    estado_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_estado DEFAULT ('PROGRAMADA'),
    visibilidad_familia_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cext_visibilidad DEFAULT ('VISIBLE'),
    version INT NOT NULL CONSTRAINT DF_cext_version DEFAULT ((1)),
    creada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creada_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    modificada_en DATETIME2(3) NOT NULL,
    operacion_id UNIQUEIDENTIFIER NULL,
    cita_origen_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_citas_externas PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UQ_cext_centro UNIQUE NONCLUSTERED (centro_id, id),
    CONSTRAINT UQ_cext_centro_residente UNIQUE NONCLUSTERED (centro_id, id, residente_id),
    CONSTRAINT FK_cext_cuenta FOREIGN KEY (creada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cext_origen FOREIGN KEY (centro_id, cita_origen_id, residente_id) REFERENCES dbo.citas_externas (centro_id, id, residente_id),
    CONSTRAINT FK_cext_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_cext_acompanante_coherente CHECK (([acompanante_modo_codigo]<>'SIN_DETERMINAR' OR [acompanante_estado_codigo]='PENDIENTE') AND ([acompanante_modo_codigo]<>'NO_NECESITA' OR [acompanante_estado_codigo]='CONFIRMADO')),
    CONSTRAINT CK_cext_acompanante_estado CHECK ([acompanante_estado_codigo]='CONFIRMADO' OR [acompanante_estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_cext_acompanante_modo CHECK ([acompanante_modo_codigo]='SIN_DETERMINAR' OR [acompanante_modo_codigo]='NO_NECESITA' OR [acompanante_modo_codigo]='LO_LLEVA_TRANSPORTE' OR [acompanante_modo_codigo]='PERSONAL_CENTRO' OR [acompanante_modo_codigo]='FAMILIAR'),
    CONSTRAINT CK_cext_especialidad CHECK ([especialidad_codigo] IS NULL OR ([especialidad_codigo]='OTRA' OR [especialidad_codigo]='PROCTOLOGIA' OR [especialidad_codigo]='UROLOGIA' OR [especialidad_codigo]='GINECOLOGIA' OR [especialidad_codigo]='GENETICA' OR [especialidad_codigo]='PALIATIVOS' OR [especialidad_codigo]='CONDUCTAS_ADICTIVAS' OR [especialidad_codigo]='INFECCIOSAS' OR [especialidad_codigo]='RADIOTERAPIA' OR [especialidad_codigo]='ONCOLOGIA' OR [especialidad_codigo]='SALUD_MENTAL' OR [especialidad_codigo]='RADIOLOGIA_ECOGRAFIA' OR [especialidad_codigo]='ANALISIS' OR [especialidad_codigo]='PODOLOGIA' OR [especialidad_codigo]='ODONTOLOGIA' OR [especialidad_codigo]='DERMATOLOGIA' OR [especialidad_codigo]='OTORRINOLARINGOLOGIA' OR [especialidad_codigo]='OFTALMOLOGIA' OR [especialidad_codigo]='TRAUMATOLOGIA_REHAB' OR [especialidad_codigo]='NEUROLOGIA' OR [especialidad_codigo]='NEFROLOGIA' OR [especialidad_codigo]='ENDOCRINOLOGIA' OR [especialidad_codigo]='DIGESTIVO' OR [especialidad_codigo]='NEUMOLOGIA' OR [especialidad_codigo]='CARDIOLOGIA' OR [especialidad_codigo]='MEDICINA_INTERNA' OR [especialidad_codigo]='GERIATRIA')),
    CONSTRAINT CK_cext_estado CHECK ([estado_codigo]='CANCELADA' OR [estado_codigo]='NO_ACUDIDA' OR [estado_codigo]='REALIZADA' OR [estado_codigo]='CONFIRMADA_HOSPITAL' OR [estado_codigo]='PROGRAMADA'),
    CONSTRAINT CK_cext_lugar CHECK ([lugar] IS NULL OR len(ltrim(rtrim([lugar])))>(0) AND charindex(nchar((10)),[lugar])=(0) AND charindex(nchar((13)),[lugar])=(0) AND charindex(nchar((9)),[lugar])=(0)),
    CONSTRAINT CK_cext_origen_distinta CHECK ([cita_origen_id] IS NULL OR [cita_origen_id]<>[id]),
    CONSTRAINT CK_cext_perfil CHECK ([creada_por_perfil]='ENFERMERIA' OR [creada_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_cext_preparar_texto CHECK ([preparar_texto] IS NULL OR len(ltrim(rtrim([preparar_texto])))>(0) AND charindex(nchar((10)),[preparar_texto])=(0) AND charindex(nchar((13)),[preparar_texto])=(0) AND charindex(nchar((9)),[preparar_texto])=(0)),
    CONSTRAINT CK_cext_tipo CHECK ([tipo_codigo]='OTRA' OR [tipo_codigo]='TRATAMIENTO' OR [tipo_codigo]='CONSULTA' OR [tipo_codigo]='PRUEBA'),
    CONSTRAINT CK_cext_transporte_coherente CHECK ([transporte_modo_codigo]<>'SIN_DETERMINAR' OR [transporte_estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_cext_transporte_estado CHECK ([transporte_estado_codigo]='CONFIRMADO' OR [transporte_estado_codigo]='PENDIENTE'),
    CONSTRAINT CK_cext_transporte_modo CHECK ([transporte_modo_codigo]='SIN_DETERMINAR' OR [transporte_modo_codigo]='AMBULANCIA' OR [transporte_modo_codigo]='CENTRO' OR [transporte_modo_codigo]='FAMILIA'),
    CONSTRAINT CK_cext_version CHECK ([version]>=(1)),
    CONSTRAINT CK_cext_visibilidad CHECK ([visibilidad_familia_codigo]='OCULTA' OR [visibilidad_familia_codigo]='SIN_ESPECIALIDAD' OR [visibilidad_familia_codigo]='VISIBLE')
);
GO
CREATE NONCLUSTERED INDEX IX_cext_agenda ON dbo.citas_externas (centro_id, fecha);
CREATE NONCLUSTERED INDEX IX_cext_residente ON dbo.citas_externas (centro_id, residente_id, fecha);
CREATE UNIQUE NONCLUSTERED INDEX UX_cext_operacion ON dbo.citas_externas (creada_por_cuenta_id, operacion_id) WHERE ([operacion_id] IS NOT NULL);
CREATE UNIQUE NONCLUSTERED INDEX UX_cext_origen_viva ON dbo.citas_externas (centro_id, cita_origen_id) WHERE ([cita_origen_id] IS NOT NULL AND [estado_codigo]<>'CANCELADA');
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas;
GO

CREATE TRIGGER dbo.TR_cext_no_delete ON dbo.citas_externas INSTEAD OF DELETE AS
    THROW 50931, 'EXTERNAL_APPOINTMENT_NO_DELETE', 1;
GO

/* La cita de origen ha de estar realizada o no acudida: no se registra «la siguiente» de una cita que sigue abierta o se canceló. */
CREATE TRIGGER dbo.TR_cext_origen_estado ON dbo.citas_externas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.cita_origen_id IS NOT NULL
           AND NOT EXISTS (SELECT 1 FROM dbo.citas_externas o WITH (FORCESEEK)
                            WHERE o.id = i.cita_origen_id AND o.centro_id = i.centro_id AND o.estado_codigo IN ('REALIZADA', 'NO_ACUDIDA')))
        THROW 50938, 'EXTERNAL_APPOINTMENT_ORIGIN_INVALID', 1;
END;
GO

/* Igual que en 0102, más cita_origen_id: una vez registrada, de qué cita viene no cambia. */
CREATE TRIGGER dbo.TR_cext_update_guard ON dbo.citas_externas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(id) OR UPDATE(centro_id) OR UPDATE(residente_id) OR UPDATE(creada_por_cuenta_id) OR UPDATE(creada_por_perfil) OR UPDATE(creada_en) OR UPDATE(operacion_id) OR UPDATE(cita_origen_id)
        THROW 50932, 'EXTERNAL_APPOINTMENT_IDENTITY_IMMUTABLE', 1;
    IF EXISTS (SELECT 1 FROM deleted WHERE estado_codigo IN ('REALIZADA', 'NO_ACUDIDA', 'CANCELADA'))
        THROW 50933, 'EXTERNAL_APPOINTMENT_CLOSED', 1;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id WHERE i.version <> d.version + 1)
        THROW 50934, 'EXTERNAL_APPOINTMENT_VERSION_INVALID', 1;
END;
GO
