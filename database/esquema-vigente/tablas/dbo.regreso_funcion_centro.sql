-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.regreso_funcion_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    funcion_codigo NVARCHAR(24) COLLATE Latin1_General_100_BIN2 NOT NULL,
    numero INT NOT NULL,
    activa BIT NOT NULL,
    confirma_informada BIT NOT NULL,
    confirma_eipd BIT NOT NULL,
    confirma_autoridad BIT NOT NULL,
    confirma_personal BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_rfc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rfc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_rfc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_rfc_confirmaciones CHECK ([funcion_codigo]=N'COMO_VUELVE' AND [confirma_autoridad]=(0) AND [confirma_personal]=(0) AND ([activa]=(0) OR [confirma_informada]=(1) AND [confirma_eipd]=(1)) OR [funcion_codigo]=N'RESTRICCION_ENTREGA' AND ([activa]=(0) OR [confirma_informada]=(1) AND [confirma_eipd]=(1) AND [confirma_autoridad]=(1) AND [confirma_personal]=(1))),
    CONSTRAINT CK_rfc_funcion CHECK ([funcion_codigo]=N'RESTRICCION_ENTREGA' OR [funcion_codigo]=N'COMO_VUELVE'),
    CONSTRAINT CK_rfc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_rfc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_rfc_numero ON dbo.regreso_funcion_centro (centro_id, funcion_codigo, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_funcion_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_funcion_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.regreso_funcion_centro;
GO

/* ---- Solo se añade ---- */

CREATE TRIGGER dbo.TR_rfc_immutable ON dbo.regreso_funcion_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51225, 'REGRESO_IMMUTABLE', 1;
GO

/* ---- Las reglas de cada tabla ---- */

-- El interruptor: un centro con el servicio de Centro de Día; encender exige una unidad de día activa; la primera fila de cada función es un encendido y cada una cambia el valor de la anterior.
CREATE TRIGGER dbo.TR_rfc_reglas ON dbo.regreso_funcion_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                              WHERE u.centro_id = i.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA')))
        THROW 51217, 'REGRESO_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.regreso_funcion_centro previous WITH (FORCESEEK (UX_rfc_numero (centro_id, funcion_codigo, numero)))
                 ON previous.centro_id = i.centro_id AND previous.funcion_codigo = i.funcion_codigo AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51220, 'REGRESO_SEQUENCE_INVALID', 1;
END;
GO
