-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_familia_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    familia_no_ve BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cextfr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextfr_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cextfr_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_cextfr_numero CHECK ([numero]>=(1)),
    CONSTRAINT CK_cextfr_perfil CHECK ([cambiado_por_perfil]='ENFERMERIA' OR [cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextfr_numero ON dbo.citas_externas_familia_residente (centro_id, residente_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_familia_residente;
GO

CREATE TRIGGER dbo.TR_cextfr_immutable ON dbo.citas_externas_familia_residente INSTEAD OF UPDATE, DELETE AS
    THROW 50939, 'EXTERNAL_APPOINTMENT_FAMILY_IMMUTABLE', 1;
GO

/* Lo mismo, por residente: la primera fila es un «la familia no lo ve» y cada una cambia el valor de la anterior. */
CREATE TRIGGER dbo.TR_cextfr_reglas ON dbo.citas_externas_familia_residente AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_familia_residente previous WITH (FORCESEEK (UX_cextfr_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.familia_no_ve = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.familia_no_ve = i.familia_no_ve)))
        THROW 50940, 'EXTERNAL_APPOINTMENT_FAMILY_SEQUENCE_INVALID', 1;
END;
GO
