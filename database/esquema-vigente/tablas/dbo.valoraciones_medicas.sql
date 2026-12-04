-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.valoraciones_medicas (
    id UNIQUEIDENTIFIER NOT NULL,
    evento_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_vm_estado DEFAULT ('BORRADOR'),
    hallazgos_exploracion NVARCHAR(2000) NULL,
    valoracion NVARCHAR(2000) NULL,
    actuaciones NVARCHAR(2000) NULL,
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
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    actualizado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actualizado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_vm PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_vm_actualizado_por FOREIGN KEY (actualizado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vm_creado_por FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vm_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_vm_estado CHECK ([estado_codigo]='CERRADA' OR [estado_codigo]='BORRADOR'),
    CONSTRAINT CK_vm_flujo CHECK ([flujo_o2_lpm] IS NULL OR [flujo_o2_lpm]>(0) AND [soporte_respiratorio_codigo]='OXIGENOTERAPIA'),
    CONSTRAINT CK_vm_otra CHECK ([otra_constante_nombre] IS NULL AND [otra_constante_valor] IS NULL AND [otra_constante_unidad] IS NULL OR len(ltrim(rtrim([otra_constante_nombre])))>(0) AND len(ltrim(rtrim([otra_constante_valor])))>(0)),
    CONSTRAINT CK_vm_positivos CHECK (([temperatura_celsius] IS NULL OR [temperatura_celsius]>(0)) AND ([tension_sistolica_mmhg] IS NULL OR [tension_sistolica_mmhg]>(0)) AND ([tension_diastolica_mmhg] IS NULL OR [tension_diastolica_mmhg]>(0)) AND ([frecuencia_cardiaca_lpm] IS NULL OR [frecuencia_cardiaca_lpm]>(0)) AND ([frecuencia_respiratoria_rpm] IS NULL OR [frecuencia_respiratoria_rpm]>(0)) AND ([glucemia_mg_dl] IS NULL OR [glucemia_mg_dl]>(0))),
    CONSTRAINT CK_vm_saturacion CHECK ([saturacion_o2_pct] IS NULL OR [saturacion_o2_pct]>=(0) AND [saturacion_o2_pct]<=(100)),
    CONSTRAINT CK_vm_soporte CHECK ([soporte_respiratorio_codigo] IS NULL OR ([soporte_respiratorio_codigo]='OXIGENOTERAPIA' OR [soporte_respiratorio_codigo]='AIRE_AMBIENTE')),
    CONSTRAINT CK_vm_tension CHECK ([tension_sistolica_mmhg] IS NULL AND [tension_diastolica_mmhg] IS NULL OR [tension_sistolica_mmhg] IS NOT NULL AND [tension_diastolica_mmhg] IS NOT NULL)
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_vm_centro_scope ON dbo.valoraciones_medicas (centro_id, id, evento_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_vm_evento ON dbo.valoraciones_medicas (evento_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_vm_evento_scope ON dbo.valoraciones_medicas (id, evento_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_medicas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_medicas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.valoraciones_medicas;
GO

-- Mismas reglas que en 0012, más la corrección de una valoración médica CERRADA.
CREATE TRIGGER dbo.TR_vm_guard ON dbo.valoraciones_medicas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.evento_id <> d.evento_id OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id OR i.creado_en <> d.creado_en
           OR (d.estado_codigo <> 'BORRADOR'
               AND (i.estado_codigo <> d.estado_codigo OR i.actualizado_en = d.actualizado_en
                    OR NOT EXISTS (
                        SELECT i.hallazgos_exploracion, i.valoracion, i.actuaciones,
                               i.temperatura_celsius, i.tension_sistolica_mmhg, i.tension_diastolica_mmhg,
                               i.frecuencia_cardiaca_lpm, i.frecuencia_respiratoria_rpm, i.saturacion_o2_pct,
                               i.soporte_respiratorio_codigo, i.flujo_o2_lpm, i.glucemia_mg_dl,
                               i.otra_constante_nombre, i.otra_constante_valor, i.otra_constante_unidad,
                               i.actualizado_por_cuenta_id, i.actualizado_en
                        INTERSECT
                        SELECT c.hallazgos_exploracion, c.valoracion, c.actuaciones,
                               c.temperatura_celsius, c.tension_sistolica_mmhg, c.tension_diastolica_mmhg,
                               c.frecuencia_cardiaca_lpm, c.frecuencia_respiratoria_rpm, c.saturacion_o2_pct,
                               c.soporte_respiratorio_codigo, c.flujo_o2_lpm, c.glucemia_mg_dl,
                               c.otra_constante_nombre, c.otra_constante_valor, c.otra_constante_unidad,
                               c.corregido_por_cuenta_id, c.corregido_en
                          FROM dbo.valoraciones_medicas_correcciones c
                         WHERE c.valoracion_id = i.id))))
        THROW 50330, 'MEDICAL_ASSESSMENT_IMMUTABLE', 1;
END;
GO
CREATE TRIGGER dbo.TR_vm_no_delete ON dbo.valoraciones_medicas INSTEAD OF DELETE AS
    THROW 50331, 'MEDICAL_ASSESSMENT_DELETE_FORBIDDEN', 1;
GO
