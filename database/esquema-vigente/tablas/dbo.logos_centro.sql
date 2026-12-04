-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.logos_centro (
    centro_id UNIQUEIDENTIFIER NOT NULL,
    tipo NVARCHAR(4) COLLATE Latin1_General_100_BIN2 NOT NULL,
    contenido VARBINARY(MAX) NOT NULL,
    actualizado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actualizado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    actualizado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_logos_centro PRIMARY KEY CLUSTERED (centro_id),
    CONSTRAINT FK_logos_centro_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_logos_centro_cuenta FOREIGN KEY (actualizado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_logos_centro_contenido CHECK (datalength([contenido])>=(4) AND datalength([contenido])<=(524288)),
    CONSTRAINT CK_logos_centro_perfil CHECK ([actualizado_por_perfil]='ADMINISTRACION' OR [actualizado_por_perfil]='PLATAFORMA'),
    CONSTRAINT CK_logos_centro_tipo CHECK ([tipo]='JPEG' OR [tipo]='PNG')
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.logos_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[actualizado_por_cuenta_id],[actualizado_por_perfil])) ON dbo.logos_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.logos_centro;
GO
