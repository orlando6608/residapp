-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.tipos_servicio_unidad (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    tipo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    referencia_solicitud NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    canal_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    solicitud_recibida_en DATETIME2(3) NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_tipos_servicio_unidad PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_tsu_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_tsu_unidad FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_tsu_alta CHECK ([motivo_codigo]<>N'ALTA' OR [numero]=(1)),
    CONSTRAINT CK_tsu_motivo CHECK ([motivo_codigo]=N'ERROR_DE_ALTA' OR [motivo_codigo]=N'ALTA'),
    CONSTRAINT CK_tsu_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_tsu_perfil CHECK (([cambiado_por_perfil]=N'PLATAFORMA' OR [cambiado_por_perfil]=N'ADMINISTRACION') AND ([motivo_codigo]<>N'ERROR_DE_ALTA' OR [cambiado_por_perfil]=N'PLATAFORMA')),
    CONSTRAINT CK_tsu_peticion CHECK ([referencia_solicitud] IS NULL AND [canal_codigo] IS NULL AND [solicitud_recibida_en] IS NULL OR [referencia_solicitud] IS NOT NULL AND len(ltrim(rtrim([referencia_solicitud])))>(0) AND [canal_codigo] IS NOT NULL AND ([canal_codigo]=N'OTRO' OR [canal_codigo]=N'TICKET' OR [canal_codigo]=N'TELEFONO' OR [canal_codigo]=N'CORREO') AND [solicitud_recibida_en] IS NOT NULL AND [solicitud_recibida_en]<=[cambiado_en] AND [motivo_codigo]=N'ALTA' AND [cambiado_por_perfil]=N'PLATAFORMA'),
    CONSTRAINT CK_tsu_tipo CHECK (([tipo_codigo]=N'CENTRO_DE_DIA' OR [tipo_codigo]=N'RESIDENCIA') AND datalength([tipo_codigo])=(2)*len([tipo_codigo]))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_tsu_numero ON dbo.tipos_servicio_unidad (unidad_id, numero);
CREATE UNIQUE NONCLUSTERED INDEX UX_tsu_referencia ON dbo.tipos_servicio_unidad (centro_id, referencia_solicitud) WHERE ([referencia_solicitud] IS NOT NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.tipos_servicio_unidad AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.tipos_servicio_unidad AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_tipo_unidad_visible]([centro_id],[cambiado_por_perfil])) ON dbo.tipos_servicio_unidad;
GO

CREATE TRIGGER dbo.TR_tsu_immutable ON dbo.tipos_servicio_unidad INSTEAD OF UPDATE, DELETE AS
    THROW 51197, 'UNIT_SERVICE_TYPE_HISTORY_IMMUTABLE', 1;
GO

/* La constancia del tipo de cada unidad: la línea ALTA lleva la petición del centro si y solo si el centro tiene más de un servicio, y una línea con petición solo la escribe el dueño (condiciones
   6.8.1 y 6.8.2 del DPO). El resto, como en el 0126. */
CREATE   TRIGGER dbo.TR_tsu_valid ON dbo.tipos_servicio_unidad AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
         WHERE i.motivo_codigo = N'ALTA'
           AND (i.cambiado_en <> u.creado_en OR i.tipo_codigo <> u.tipo_de_servicio
                OR u.creado_en <= ISNULL((SELECT s.aplicado_en FROM dbo.scripts_aplicados s WHERE s.nombre = N'0126_servicios_centro_tipo_unidad.sql'), CONVERT(DATETIME2(3), '9999-12-31'))
                OR EXISTS (SELECT 1 FROM dbo.tipos_servicio_unidad x WITH (FORCESEEK (UX_tsu_numero (unidad_id))) WHERE x.unidad_id = i.unidad_id AND x.id <> i.id)))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE referencia_solicitud IS NOT NULL OR motivo_codigo = N'ERROR_DE_ALTA')
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.motivo_codigo = N'ALTA'
           AND CASE WHEN i.referencia_solicitud IS NULL THEN 0 ELSE 1 END
               <> CASE WHEN (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) > 1 THEN 1 ELSE 0 END)
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
          LEFT JOIN dbo.tipos_servicio_unidad previous WITH (FORCESEEK) ON previous.unidad_id = i.unidad_id AND previous.numero = i.numero - 1
         WHERE i.motivo_codigo = N'ERROR_DE_ALTA' AND ((i.numero > 1 AND previous.id IS NULL) OR i.tipo_codigo = u.tipo_de_servicio))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
END;
GO
