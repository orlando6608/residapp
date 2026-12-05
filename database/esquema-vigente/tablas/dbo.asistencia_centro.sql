-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.asistencia_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    activa BIT NOT NULL,
    confirma_informada BIT NOT NULL,
    confirma_eipd BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_asc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_asc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_asc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_asc_confirmaciones CHECK ([activa]=(0) OR [confirma_informada]=(1) AND [confirma_eipd]=(1)),
    CONSTRAINT CK_asc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_asc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION' OR [cambiado_por_perfil]='PLATAFORMA' AND [activa]=(0) AND [confirma_informada]=(0) AND [confirma_eipd]=(0))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_asc_numero ON dbo.asistencia_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.asistencia_centro;
GO

/* ---- Solo se añade ---- */

CREATE TRIGGER dbo.TR_asc_immutable ON dbo.asistencia_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51152, 'ASSISTANCE_IMMUTABLE', 1;
GO

/* ---- 5. Las reglas de la asistencia, por persona (ADR 0020, punto 14). Se suman a «el centro tiene el servicio de Centro de Día» del 0126, que se conserva al escribir. ---- */

-- Encender exige una unidad de Centro de Día activa (más estricto que tener el servicio: es lo que hace coherente el apagado automático). Apagar no se impide nunca.
CREATE   TRIGGER dbo.TR_asc_reglas ON dbo.asistencia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                              WHERE u.centro_id = i.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE cambiado_por_perfil = N'PLATAFORMA')
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO
