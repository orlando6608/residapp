-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.fotos_residente_negativas (
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    anotada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    anotada_por_perfil NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    anotada_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_fotos_residente_negativas PRIMARY KEY CLUSTERED (residente_id),
    CONSTRAINT FK_frn_cuenta FOREIGN KEY (anotada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_frn_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_frn_perfil CHECK ([anotada_por_perfil]='ENFERMERIA' OR [anotada_por_perfil]='ADMINISTRACION')
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente_negativas AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente_negativas AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente_negativas;
GO
