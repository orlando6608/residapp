-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.citas_externas_no_puedo (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cita_id UNIQUEIDENTIFIER NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    no_puede BIT NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_cextr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cextr_cita FOREIGN KEY (centro_id, cita_id) REFERENCES dbo.citas_externas (centro_id, id),
    CONSTRAINT FK_cextr_vinculo FOREIGN KEY (centro_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, id),
    CONSTRAINT CK_cextr_numero CHECK ([numero]>=(1))
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_cextr_numero ON dbo.citas_externas_no_puedo (cita_id, vinculo_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_no_puedo AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_no_puedo AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.citas_externas_no_puedo;
GO
CREATE TRIGGER dbo.TR_cextr_immutable ON dbo.citas_externas_no_puedo INSTEAD OF UPDATE, DELETE AS
    THROW 50942, 'EXTERNAL_APPOINTMENT_FAMILY_ACTION_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_cextr_reglas ON dbo.citas_externas_no_puedo AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.citas_externas c ON c.centro_id = i.centro_id AND c.id = i.cita_id
          JOIN dbo.residentes_familiares link ON link.centro_id = i.centro_id AND link.id = i.vinculo_id
         WHERE link.residente_id <> c.residente_id)
        THROW 50944, 'EXTERNAL_APPOINTMENT_LINK_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.citas_externas_no_puedo previous WITH (FORCESEEK) ON previous.cita_id = i.cita_id AND previous.vinculo_id = i.vinculo_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.no_puede = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.no_puede = i.no_puede)))
        THROW 50948, 'EXTERNAL_APPOINTMENT_REFUSAL_SEQUENCE_INVALID', 1;
END;
GO
