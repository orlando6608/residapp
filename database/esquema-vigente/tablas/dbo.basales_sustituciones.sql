-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_sustituciones (
    version_anterior_id UNIQUEIDENTIFIER NOT NULL,
    version_nueva_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    sustituido_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_bs PRIMARY KEY CLUSTERED (version_anterior_id),
    CONSTRAINT FK_bs_new FOREIGN KEY (version_nueva_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT FK_bs_previous FOREIGN KEY (version_anterior_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT CK_bs_distinct CHECK ([version_anterior_id]<>[version_nueva_id])
);
GO
CREATE NONCLUSTERED INDEX IX_bs_scope ON dbo.basales_sustituciones (centro_id, residente_id, sustituido_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_bs_new ON dbo.basales_sustituciones (version_nueva_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_sustituciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_sustituciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_sustituciones;
GO
CREATE TRIGGER dbo.TR_bs_immutable ON dbo.basales_sustituciones INSTEAD OF UPDATE, DELETE AS
    THROW 50192, 'BASELINE_SUPERSESSION_IMMUTABLE', 1;
GO
