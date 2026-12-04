-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_bloqueos (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    equipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    modalidad_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    inicio_en DATETIME2(3) NOT NULL,
    fin_en DATETIME2(3) NOT NULL,
    motivo NVARCHAR(200) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    retirado_en DATETIME2(3) NULL,
    CONSTRAINT PK_citas_bloqueos PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_citas_bloqueos_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_citas_bloqueos_cuenta FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_citas_bloqueos_equipo CHECK ([equipo_codigo]='ENFERMERIA' OR [equipo_codigo]='MEDICO'),
    CONSTRAINT CK_citas_bloqueos_modalidad CHECK ([modalidad_codigo] IS NULL OR ([modalidad_codigo]='VIDEOCONFERENCIA' OR [modalidad_codigo]='TELEFONICA' OR [modalidad_codigo]='PRESENCIAL')),
    CONSTRAINT CK_citas_bloqueos_motivo CHECK (len(ltrim(rtrim([motivo])))>(0)),
    CONSTRAINT CK_citas_bloqueos_rango CHECK ([fin_en]>[inicio_en])
);
GO
CREATE NONCLUSTERED INDEX IX_citas_bloqueos_centro ON dbo.citas_bloqueos (centro_id, equipo_codigo, inicio_en) WHERE ([retirado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_bloqueos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_bloqueos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_bloqueos;
GO

CREATE TRIGGER dbo.TR_citas_bloqueos_no_delete ON dbo.citas_bloqueos INSTEAD OF DELETE AS
    THROW 50527, 'APPOINTMENT_BLOCK_NO_DELETE', 1;
GO

CREATE TRIGGER dbo.TR_citas_bloqueos_update_guard ON dbo.citas_bloqueos AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF UPDATE(id) OR UPDATE(centro_id) OR UPDATE(equipo_codigo) OR UPDATE(modalidad_codigo) OR UPDATE(inicio_en) OR UPDATE(fin_en)
       OR UPDATE(motivo) OR UPDATE(creado_por_cuenta_id) OR UPDATE(creado_en)
        THROW 50525, 'APPOINTMENT_BLOCK_IMMUTABLE', 1;
    IF EXISTS (SELECT 1 FROM deleted WHERE retirado_en IS NOT NULL)
        THROW 50525, 'APPOINTMENT_BLOCK_IMMUTABLE', 1;
END;
GO
