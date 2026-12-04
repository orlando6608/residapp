-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.portal_familiar_visitas (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    visto_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_portal_familiar_visitas PRIMARY KEY CLUSTERED (cuenta_id, residente_id),
    CONSTRAINT FK_pfv_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pfv_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id)
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.portal_familiar_visitas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.portal_familiar_visitas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.portal_familiar_visitas;
GO
