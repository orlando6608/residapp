-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_configuracion_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    modo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    antelacion_minima_horas INT NOT NULL,
    horizonte_maximo_dias INT NOT NULL,
    version INT NOT NULL,
    CONSTRAINT PK_citas_config PRIMARY KEY CLUSTERED (centro_id),
    CONSTRAINT FK_citas_config_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT CK_citas_config_antelacion CHECK ([antelacion_minima_horas]>=(0) AND [antelacion_minima_horas]<=(720)),
    CONSTRAINT CK_citas_config_horizonte CHECK ([horizonte_maximo_dias]>=(1) AND [horizonte_maximo_dias]<=(180)),
    CONSTRAINT CK_citas_config_modo CHECK ([modo_codigo]='SOLICITUD_PREVIA' OR [modo_codigo]='RESERVA_DIRECTA' OR [modo_codigo]='DESACTIVADO'),
    CONSTRAINT CK_citas_config_version CHECK ([version]>(0))
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_configuracion_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_configuracion_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_configuracion_centro;
GO
