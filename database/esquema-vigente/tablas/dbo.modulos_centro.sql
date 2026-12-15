-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.modulos_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    modulo_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero INT NOT NULL,
    estado_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    vigente_desde DATE NULL,
    vigente_hasta DATE NULL,
    referencia_anexo NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NULL,
    version_anexo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    version_ficha NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL,
    condiciones_codigos NVARCHAR(400) COLLATE Latin1_General_100_BIN2 NULL,
    motivo_baja_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NULL,
    solicitud_recibida_en DATETIME2(3) NOT NULL,
    canal_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    referencia_solicitud NVARCHAR(40) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_mc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_mc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_mc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_mc_alta CHECK ([estado_codigo]<>'ACTIVE' OR [vigente_desde] IS NOT NULL AND [vigente_hasta] IS NOT NULL AND [vigente_hasta]>=[vigente_desde] AND [referencia_anexo] IS NOT NULL AND len(ltrim(rtrim([referencia_anexo])))>(0) AND [version_anexo] IS NOT NULL AND len(ltrim(rtrim([version_anexo])))>(0) AND [version_ficha] IS NOT NULL AND len(ltrim(rtrim([version_ficha])))>(0) AND [condiciones_codigos] IS NOT NULL AND [motivo_baja_codigo] IS NULL),
    CONSTRAINT CK_mc_baja CHECK ([estado_codigo]<>'DISABLED' OR [motivo_baja_codigo] IS NOT NULL AND [vigente_desde] IS NULL AND [vigente_hasta] IS NULL AND [referencia_anexo] IS NULL AND [version_anexo] IS NULL AND [version_ficha] IS NULL AND [condiciones_codigos] IS NULL),
    CONSTRAINT CK_mc_canal CHECK ([canal_codigo]='OTRO' OR [canal_codigo]='TICKET' OR [canal_codigo]='TELEFONO' OR [canal_codigo]='CORREO'),
    CONSTRAINT CK_mc_estado CHECK ([estado_codigo]='DISABLED' OR [estado_codigo]='ACTIVE'),
    CONSTRAINT CK_mc_modulo CHECK ([modulo_codigo]='DICTADO_VOZ'),
    CONSTRAINT CK_mc_motivo CHECK ([motivo_baja_codigo] IS NULL OR ([motivo_baja_codigo]='OTRO' OR [motivo_baja_codigo]='IMPAGO' OR [motivo_baja_codigo]='FIN_CONTRATO' OR [motivo_baja_codigo]='PETICION_CENTRO')),
    CONSTRAINT CK_mc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_mc_perfil CHECK ([cambiado_por_perfil]='PLATAFORMA'),
    CONSTRAINT CK_mc_referencia CHECK (len(ltrim(rtrim([referencia_solicitud])))>(0)),
    CONSTRAINT CK_mc_solicitud CHECK ([solicitud_recibida_en]<=[cambiado_en])
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_mc_numero ON dbo.modulos_centro (centro_id, modulo_codigo, numero);
CREATE UNIQUE NONCLUSTERED INDEX UX_mc_referencia ON dbo.modulos_centro (centro_id, modulo_codigo, referencia_solicitud);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.modulos_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.modulos_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.modulos_centro;
GO

CREATE TRIGGER dbo.TR_mc_immutable ON dbo.modulos_centro INSTEAD OF UPDATE, DELETE AS
    THROW 50980, 'CENTER_MODULE_IMMUTABLE', 1;
GO

/* No se activa ni se apaga nada en el centro reservado de Plataforma; el primer cambio es el número 1 y es un alta; cada uno sigue al anterior, y una baja solo sigue a un alta.
   Aquí FORCESEEK nombra solo el centro: mientras la tabla admita un único módulo (CK_mc_modulo), SQL Server da por sabido el módulo y, si se le exige buscar también por él, no puede preparar la
   consulta (error 8622) y no se guarda ningún cambio. */
CREATE TRIGGER dbo.TR_mc_valid ON dbo.modulos_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50981, 'CENTER_MODULE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.modulos_centro previous WITH (FORCESEEK (UX_mc_numero (centro_id)))
                 ON previous.centro_id = i.centro_id AND previous.modulo_codigo = i.modulo_codigo AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.estado_codigo <> 'ACTIVE')
            OR (i.numero > 1 AND (previous.id IS NULL OR (i.estado_codigo = 'DISABLED' AND previous.estado_codigo = 'DISABLED'))))
        THROW 50982, 'CENTER_MODULE_SEQUENCE_INVALID', 1;
END;
GO
