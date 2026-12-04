-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.rangos_referencia_constantes_historial (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    constante_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    minimo_anterior DECIMAL(6, 1) NULL,
    maximo_anterior DECIMAL(6, 1) NULL,
    minimo_nuevo DECIMAL(6, 1) NULL,
    maximo_nuevo DECIMAL(6, 1) NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_rrch PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rrch_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_rrch_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_rrch_constante CHECK ([constante_codigo]='GLUCEMIA' OR [constante_codigo]='SATURACION_O2' OR [constante_codigo]='FRECUENCIA_RESPIRATORIA' OR [constante_codigo]='FRECUENCIA_CARDIACA' OR [constante_codigo]='TENSION_DIASTOLICA' OR [constante_codigo]='TENSION_SISTOLICA' OR [constante_codigo]='TEMPERATURA'),
    CONSTRAINT CK_rrch_perfil CHECK ([cambiado_por_perfil]='DIRECCION_CLINICA' OR [cambiado_por_perfil]='MEDICINA')
);
GO
CREATE NONCLUSTERED INDEX IX_rrch_centro_fecha ON dbo.rangos_referencia_constantes_historial (centro_id, cambiado_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes_historial AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes_historial AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes_historial;
GO
CREATE TRIGGER dbo.TR_rrch_immutable ON dbo.rangos_referencia_constantes_historial INSTEAD OF UPDATE, DELETE AS
    THROW 50320, 'REFERENCE_RANGE_HISTORY_IMMUTABLE', 1;
GO
