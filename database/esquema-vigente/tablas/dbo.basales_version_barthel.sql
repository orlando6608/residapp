-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_version_barthel (
    id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    instrumento_version_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_valoracion DATE NOT NULL,
    puntuacion_total INT NOT NULL,
    registrado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    registrado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_bvb PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bvb_recorded_by FOREIGN KEY (registrado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bvb_version FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT CK_bvb_total CHECK ([puntuacion_total]>=(0) AND [puntuacion_total]<=(100))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_bvb_scope ON dbo.basales_version_barthel (id, version_basal_id, residente_id, centro_id, instrumento_version_codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_bvb_version ON dbo.basales_version_barthel (version_basal_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version_barthel;
GO
CREATE TRIGGER dbo.TR_bvb_immutable ON dbo.basales_version_barthel INSTEAD OF UPDATE, DELETE AS
    THROW 50182, 'BASELINE_VERSION_BARTHEL_IMMUTABLE', 1;
GO
