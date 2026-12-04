-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.residentes (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    fecha_nacimiento DATE NOT NULL,
    sexo_documentado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_residents_status DEFAULT ('ACTIVE'),
    motivo_inactivacion NVARCHAR(1000) NULL,
    inactivado_en DATETIME2(3) NULL,
    inactivado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    inactivado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_ingreso DATE NULL,
    CONSTRAINT PK_residents PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_residents_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_residents_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_residents_inactivated_by FOREIGN KEY (inactivado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_res_fecha_ingreso CHECK ([fecha_ingreso] IS NULL OR [fecha_ingreso]>=[fecha_nacimiento]),
    CONSTRAINT CK_residents_created_profile CHECK ([creado_por_perfil]='ENFERMERIA' OR [creado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_residents_inactivation CHECK ([estado]='ACTIVE' AND [motivo_inactivacion] IS NULL AND [inactivado_en] IS NULL AND [inactivado_por_cuenta_id] IS NULL AND [inactivado_por_perfil] IS NULL OR [estado]='INACTIVE' AND len(ltrim(rtrim(isnull([motivo_inactivacion],''))))>(0) AND [inactivado_en] IS NOT NULL AND [inactivado_por_cuenta_id] IS NOT NULL AND [inactivado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_residents_sex CHECK ([sexo_documentado_codigo]='unknown' OR [sexo_documentado_codigo]='other' OR [sexo_documentado_codigo]='female' OR [sexo_documentado_codigo]='male'),
    CONSTRAINT CK_residents_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_residents_center_id ON dbo.residentes (centro_id, id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes;
GO

CREATE TRIGGER dbo.TR_res_identity_guard ON dbo.residentes AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE (i.nombre_visible COLLATE Latin1_General_100_BIN2 <> d.nombre_visible COLLATE Latin1_General_100_BIN2
               OR i.fecha_nacimiento <> d.fecha_nacimiento OR i.sexo_documentado_codigo <> d.sexo_documentado_codigo)
          AND NOT EXISTS (
              SELECT d.nombre_visible COLLATE Latin1_General_100_BIN2, d.fecha_nacimiento, d.sexo_documentado_codigo,
                     i.nombre_visible COLLATE Latin1_General_100_BIN2, i.fecha_nacimiento, i.sexo_documentado_codigo
              INTERSECT
              SELECT latest.nombre_anterior COLLATE Latin1_General_100_BIN2, latest.fecha_nacimiento_anterior, latest.sexo_anterior_codigo,
                     latest.nombre_nuevo COLLATE Latin1_General_100_BIN2, latest.fecha_nacimiento_nueva, latest.sexo_nuevo_codigo
                FROM (SELECT TOP 1 c.* FROM dbo.residentes_identidad_correcciones c
                       WHERE c.residente_id = i.id AND c.centro_id = i.centro_id
                       ORDER BY c.numero DESC) latest))
        THROW 50391, 'RESIDENT_IDENTITY_CHANGE_REQUIRES_CORRECTION', 1;
END;
GO
