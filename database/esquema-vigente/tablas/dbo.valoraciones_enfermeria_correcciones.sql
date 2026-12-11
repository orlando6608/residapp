-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.valoraciones_enfermeria_correcciones (
    id UNIQUEIDENTIFIER NOT NULL,
    valoracion_id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    hallazgos NVARCHAR(2000) NULL,
    valoracion NVARCHAR(2000) NULL,
    actuaciones NVARCHAR(2000) NULL,
    comunicaciones NVARCHAR(2000) NULL,
    resultado NVARCHAR(2000) NULL,
    temperatura_celsius DECIMAL(4, 1) NULL,
    tension_sistolica_mmhg SMALLINT NULL,
    tension_diastolica_mmhg SMALLINT NULL,
    frecuencia_cardiaca_lpm SMALLINT NULL,
    frecuencia_respiratoria_rpm SMALLINT NULL,
    saturacion_o2_pct SMALLINT NULL,
    soporte_respiratorio_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    flujo_o2_lpm DECIMAL(4, 1) NULL,
    glucemia_mg_dl SMALLINT NULL,
    otra_constante_nombre NVARCHAR(100) NULL,
    otra_constante_valor NVARCHAR(50) NULL,
    otra_constante_unidad NVARCHAR(30) NULL,
    motivo NVARCHAR(500) NOT NULL,
    corregido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    corregido_en DATETIME2(3) NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_vec PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_vec_corregido_por FOREIGN KEY (corregido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vec_valoracion FOREIGN KEY (centro_id, valoracion_id, evento_id) REFERENCES dbo.valoraciones_enfermeria (centro_id, id, evento_id),
    CONSTRAINT CK_vec_motivo CHECK (len(ltrim(rtrim([motivo])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_vec_evento ON dbo.valoraciones_enfermeria_correcciones (evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_correcciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_correcciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_correcciones;
GO

CREATE TRIGGER dbo.TR_vec_immutable ON dbo.valoraciones_enfermeria_correcciones INSTEAD OF UPDATE, DELETE AS
    THROW 50380, 'NURSING_ASSESSMENT_CORRECTION_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_vec_suspension_guard ON dbo.valoraciones_enfermeria_correcciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i
                JOIN dbo.valoraciones_enfermeria v WITH (FORCESEEK) ON v.id = i.valoracion_id
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = v.residente_id AND s.centro_id = v.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
