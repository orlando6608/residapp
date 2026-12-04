-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.rangos_referencia_constantes (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    constante_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    minimo DECIMAL(6, 1) NULL,
    maximo DECIMAL(6, 1) NULL,
    CONSTRAINT PK_rrc PRIMARY KEY CLUSTERED (centro_id, constante_codigo),
    CONSTRAINT FK_rrc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_rrc_constante CHECK ([constante_codigo]='GLUCEMIA' OR [constante_codigo]='SATURACION_O2' OR [constante_codigo]='FRECUENCIA_RESPIRATORIA' OR [constante_codigo]='FRECUENCIA_CARDIACA' OR [constante_codigo]='TENSION_DIASTOLICA' OR [constante_codigo]='TENSION_SISTOLICA' OR [constante_codigo]='TEMPERATURA'),
    CONSTRAINT CK_rrc_limites CHECK (([minimo] IS NOT NULL OR [maximo] IS NOT NULL) AND ([minimo] IS NULL OR [maximo] IS NULL OR [minimo]<[maximo]))
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.rangos_referencia_constantes;
GO
