-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.valoraciones_enfermeria_versiones (
    id UNIQUEIDENTIFIER NOT NULL,
    valoracion_id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    revision_evento INT NOT NULL,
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
    guardado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    guardado_en DATETIME2(3) NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_vev PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_vev_guardado_por FOREIGN KEY (guardado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vev_valoracion FOREIGN KEY (centro_id, valoracion_id, evento_id) REFERENCES dbo.valoraciones_enfermeria (centro_id, id, evento_id)
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_vev_revision ON dbo.valoraciones_enfermeria_versiones (valoracion_id, revision_evento);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_versiones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_versiones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_enfermeria_versiones;
GO

CREATE TRIGGER dbo.TR_vev_immutable ON dbo.valoraciones_enfermeria_versiones INSTEAD OF UPDATE, DELETE AS
    THROW 50314, 'NURSING_ASSESSMENT_VERSION_IMMUTABLE', 1;
GO
