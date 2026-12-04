-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.residentes_identidad_correcciones (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    nombre_anterior NVARCHAR(200) NOT NULL,
    fecha_nacimiento_anterior DATE NOT NULL,
    sexo_anterior_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    nombre_nuevo NVARCHAR(200) NOT NULL,
    fecha_nacimiento_nueva DATE NOT NULL,
    sexo_nuevo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo NVARCHAR(1000) NOT NULL,
    corregido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    corregido_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    corregido_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_ric PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_ric_corregido_por FOREIGN KEY (corregido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_ric_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_ric_cambio CHECK (([nombre_nuevo]) collate Latin1_General_100_BIN2<>([nombre_anterior]) collate Latin1_General_100_BIN2 OR [fecha_nacimiento_nueva]<>[fecha_nacimiento_anterior] OR [sexo_nuevo_codigo]<>[sexo_anterior_codigo]),
    CONSTRAINT CK_ric_motivo CHECK (len(ltrim(rtrim([motivo])))>(0)),
    CONSTRAINT CK_ric_nombre CHECK (len(ltrim(rtrim([nombre_nuevo])))>(0)),
    CONSTRAINT CK_ric_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_ric_perfil CHECK ([corregido_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_ric_sexo CHECK (([sexo_anterior_codigo]='unknown' OR [sexo_anterior_codigo]='other' OR [sexo_anterior_codigo]='female' OR [sexo_anterior_codigo]='male') AND ([sexo_nuevo_codigo]='unknown' OR [sexo_nuevo_codigo]='other' OR [sexo_nuevo_codigo]='female' OR [sexo_nuevo_codigo]='male'))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_ric_numero ON dbo.residentes_identidad_correcciones (residente_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_identidad_correcciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_identidad_correcciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_identidad_correcciones;
GO

CREATE TRIGGER dbo.TR_ric_immutable ON dbo.residentes_identidad_correcciones INSTEAD OF UPDATE, DELETE AS
    THROW 50390, 'RESIDENT_IDENTITY_CORRECTION_IMMUTABLE', 1;
GO
