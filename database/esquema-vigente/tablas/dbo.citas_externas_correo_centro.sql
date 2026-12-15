-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_correo_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    correo_activo BIT NOT NULL,
    confirma_informada BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cextcc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextcc_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_cextcc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cextcc_confirmacion CHECK ([correo_activo]=(0) OR [confirma_informada]=(1)),
    CONSTRAINT CK_cextcc_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_cextcc_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextcc_numero ON dbo.citas_externas_correo_centro (centro_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_centro;
GO
CREATE TRIGGER dbo.TR_cextcc_immutable ON dbo.citas_externas_correo_centro INSTEAD OF UPDATE, DELETE AS
    THROW 50942, 'EXTERNAL_APPOINTMENT_FAMILY_ACTION_IMMUTABLE', 1;
GO

/* Ni en el centro reservado de Plataforma; cada fila cambia el valor de la anterior; no se encienden los correos con las familias apagadas. */
CREATE TRIGGER dbo.TR_cextcc_reglas ON dbo.citas_externas_correo_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = 'PLATAFORMA')
        THROW 50945, 'EXTERNAL_APPOINTMENT_MAIL_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_correo_centro previous WITH (FORCESEEK (UX_cextcc_numero (centro_id, numero))) ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.correo_activo = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.correo_activo = i.correo_activo)))
        THROW 50946, 'EXTERNAL_APPOINTMENT_MAIL_SEQUENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.correo_activo = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.citas_externas_familia_centro family WITH (FORCESEEK (UX_cextfc_numero (centro_id, numero)))
                            WHERE family.centro_id = i.centro_id AND family.familia_ve = 1
                              AND family.numero = (SELECT MAX(latest.numero) FROM dbo.citas_externas_familia_centro latest WITH (FORCESEEK (UX_cextfc_numero (centro_id))) WHERE latest.centro_id = family.centro_id)))
        THROW 50947, 'EXTERNAL_APPOINTMENT_MAIL_NEEDS_FAMILY', 1;
END;
GO
