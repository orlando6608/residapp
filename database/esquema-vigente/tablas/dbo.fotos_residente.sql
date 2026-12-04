-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.fotos_residente (
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    contenido VARBINARY(MAX) NOT NULL,
    actualizada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actualizada_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    actualizada_en DATETIME2(3) NOT NULL,
    consentimiento_firmante_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    consentimiento_fecha DATE NOT NULL,
    CONSTRAINT PK_fotos_residente PRIMARY KEY CLUSTERED (residente_id),
    CONSTRAINT FK_fotos_residente_cuenta FOREIGN KEY (actualizada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_fotos_residente_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_fotos_residente_consentimiento_fecha CHECK ([consentimiento_fecha]<=dateadd(day,(1),CONVERT([date],[actualizada_en]))),
    CONSTRAINT CK_fotos_residente_contenido CHECK (datalength([contenido])>=(4) AND datalength([contenido])<=(1048576)),
    CONSTRAINT CK_fotos_residente_firmante CHECK ([consentimiento_firmante_codigo]='REPRESENTANTE' OR [consentimiento_firmante_codigo]='RESIDENTE'),
    CONSTRAINT CK_fotos_residente_perfil CHECK ([actualizada_por_perfil]='ENFERMERIA' OR [actualizada_por_perfil]='ADMINISTRACION')
);
GO
CREATE NONCLUSTERED INDEX IX_fotos_residente_version ON dbo.fotos_residente (centro_id, residente_id) INCLUDE (actualizada_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.fotos_residente;
GO
