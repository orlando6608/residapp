-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.comunicados_horario_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    hora_publicacion TIME(0) NOT NULL,
    margen_minutos INT NOT NULL,
    resumen_frecuencia_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_chc_resumen DEFAULT ('SEMANAL'),
    CONSTRAINT PK_chc PRIMARY KEY CLUSTERED (centro_id),
    CONSTRAINT FK_chc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_chc_margen CHECK ([margen_minutos]>=(0) AND [margen_minutos]<=(1440)),
    CONSTRAINT CK_chc_resumen CHECK ([resumen_frecuencia_codigo]='DIARIA' OR [resumen_frecuencia_codigo]='SEMANAL')
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.comunicados_horario_centro;
GO
