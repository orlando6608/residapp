-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_correo_familiar (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    familiar_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    sin_avisos BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cextcf PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextcf_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cextcf_familiar FOREIGN KEY (centro_id, familiar_id) REFERENCES dbo.familiares (centro_id, id),
    CONSTRAINT CK_cextcf_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_cextcf_perfil CHECK ([cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextcf_numero ON dbo.citas_externas_correo_familiar (centro_id, familiar_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_familiar AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_familiar AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_correo_familiar;
GO
CREATE TRIGGER dbo.TR_cextcf_immutable ON dbo.citas_externas_correo_familiar INSTEAD OF UPDATE, DELETE AS
    THROW 50942, 'EXTERNAL_APPOINTMENT_FAMILY_ACTION_IMMUTABLE', 1;
GO

/* La primera fila es una baja de avisos y cada una cambia el valor de la anterior. */
CREATE TRIGGER dbo.TR_cextcf_reglas ON dbo.citas_externas_correo_familiar AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_correo_familiar previous WITH (FORCESEEK (UX_cextcf_numero (centro_id, familiar_id, numero))) ON previous.centro_id = i.centro_id AND previous.familiar_id = i.familiar_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.sin_avisos = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.sin_avisos = i.sin_avisos)))
        THROW 50946, 'EXTERNAL_APPOINTMENT_MAIL_SEQUENCE_INVALID', 1;
END;
GO
