-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.declaraciones_acceso_clinico (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    proposito_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    justificacion NVARCHAR(300) NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    terminada_en DATETIME2(3) NULL,
    CONSTRAINT PK_dac PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_dac_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_dac_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_dac_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_dac_scope FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT CK_dac_end CHECK ([terminada_en] IS NULL OR [terminada_en]>=[creada_en]),
    CONSTRAINT CK_dac_expiry CHECK ([caduca_en]>[creada_en]),
    CONSTRAINT CK_dac_justification CHECK (len(ltrim(rtrim([justificacion])))>(0)),
    CONSTRAINT CK_dac_purpose CHECK ([proposito_codigo]='TRAZABILIDAD_DOCUMENTAL' OR [proposito_codigo]='INCIDENCIA_RECLAMACION' OR [proposito_codigo]='CONTINUIDAD_ASISTENCIAL')
);
GO
CREATE NONCLUSTERED INDEX IX_dac_account_open ON dbo.declaraciones_acceso_clinico (cuenta_id, terminada_en, caduca_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_acceso_clinico AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_acceso_clinico AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_acceso_clinico;
GO

/* Solo se puede terminar una declaración abierta; ningún otro cambio ni borrado. */
CREATE TRIGGER dbo.TR_dac_guard ON dbo.declaraciones_acceso_clinico INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN; -- una sentencia que no afecta a ninguna fila
    IF NOT EXISTS (SELECT 1 FROM inserted) -- DELETE
        THROW 50380, 'CLINICAL_ACCESS_DECLARATION_IMMUTABLE', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE d.terminada_en IS NOT NULL OR i.terminada_en IS NULL
            OR i.centro_id <> d.centro_id OR i.cuenta_id <> d.cuenta_id OR i.ambito_perfil_id <> d.ambito_perfil_id
            OR i.residente_id <> d.residente_id OR i.proposito_codigo <> d.proposito_codigo OR i.justificacion <> d.justificacion
            OR i.creada_en <> d.creada_en OR i.caduca_en <> d.caduca_en)
        THROW 50380, 'CLINICAL_ACCESS_DECLARATION_IMMUTABLE', 1;

    UPDATE t SET terminada_en = i.terminada_en
      FROM dbo.declaraciones_acceso_clinico t JOIN inserted i ON i.id = t.id;
END;
GO
