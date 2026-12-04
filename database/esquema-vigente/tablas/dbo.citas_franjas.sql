-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_franjas (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    equipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    dia_semana TINYINT NOT NULL,
    hora_inicio TIME(0) NOT NULL,
    hora_fin TIME(0) NOT NULL,
    duracion_minutos INT NOT NULL,
    creada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    retirada_en DATETIME2(3) NULL,
    CONSTRAINT PK_citas_franjas PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_citas_franjas_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_citas_franjas_cuenta FOREIGN KEY (creada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_citas_franjas_dia CHECK ([dia_semana]>=(1) AND [dia_semana]<=(7)),
    CONSTRAINT CK_citas_franjas_duracion CHECK ([duracion_minutos]>=(5) AND [duracion_minutos]<=(240)),
    CONSTRAINT CK_citas_franjas_equipo CHECK ([equipo_codigo]='ENFERMERIA' OR [equipo_codigo]='MEDICO'),
    CONSTRAINT CK_citas_franjas_horas CHECK ([hora_fin]>[hora_inicio])
);
GO
CREATE NONCLUSTERED INDEX IX_citas_franjas_centro ON dbo.citas_franjas (centro_id, equipo_codigo, dia_semana) WHERE ([retirada_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_franjas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_franjas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_franjas;
GO

CREATE TRIGGER dbo.TR_citas_franjas_no_delete ON dbo.citas_franjas INSTEAD OF DELETE AS
    THROW 50526, 'APPOINTMENT_WINDOW_NO_DELETE', 1;
GO

/* Las franjas y los bloqueos solo cambian al retirarlos. */
CREATE TRIGGER dbo.TR_citas_franjas_update_guard ON dbo.citas_franjas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(id) OR UPDATE(centro_id) OR UPDATE(equipo_codigo) OR UPDATE(dia_semana) OR UPDATE(hora_inicio) OR UPDATE(hora_fin)
       OR UPDATE(duracion_minutos) OR UPDATE(creada_por_cuenta_id) OR UPDATE(creada_en)
        THROW 50524, 'APPOINTMENT_WINDOW_IMMUTABLE', 1;
    IF EXISTS (SELECT 1 FROM deleted WHERE retirada_en IS NOT NULL)
        THROW 50524, 'APPOINTMENT_WINDOW_IMMUTABLE', 1;
END;
GO
