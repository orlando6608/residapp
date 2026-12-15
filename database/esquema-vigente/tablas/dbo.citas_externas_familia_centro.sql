-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_familia_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    familia_ve BIT NOT NULL,
    confirma_informada BIT NOT NULL,
    confirma_voluntad BIT NOT NULL,
    confirma_eipd BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cextfc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextfc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_cextfc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cextfc_confirmaciones CHECK ([familia_ve]=(0) OR [confirma_informada]=(1) AND [confirma_voluntad]=(1) AND [confirma_eipd]=(1)),
    CONSTRAINT CK_cextfc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_cextfc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextfc_numero ON dbo.citas_externas_familia_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_centro;
GO

/* ---- Solo se añade ---- */

CREATE TRIGGER dbo.TR_cextfc_immutable ON dbo.citas_externas_familia_centro INSTEAD OF UPDATE, DELETE AS
    THROW 50939, 'EXTERNAL_APPOINTMENT_FAMILY_IMMUTABLE', 1;
GO

/* No se enciende nada en el centro reservado de Plataforma; la primera fila es un encendido y cada una cambia el valor de la anterior. */
CREATE TRIGGER dbo.TR_cextfc_reglas ON dbo.citas_externas_familia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50941, 'EXTERNAL_APPOINTMENT_FAMILY_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_familia_centro previous WITH (FORCESEEK (UX_cextfc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.familia_ve = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.familia_ve = i.familia_ve)))
        THROW 50940, 'EXTERNAL_APPOINTMENT_FAMILY_SEQUENCE_INVALID', 1;
END;
GO
