-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.declaraciones_historial_traslado (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    motivo NVARCHAR(300) NOT NULL,
    creada_en DATETIME2(3) NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    terminada_en DATETIME2(3) NULL,
    proposito_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    CONSTRAINT PK_dht PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_dht_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_dht_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_dht_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_dht_scope FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT CK_dht_end CHECK ([terminada_en] IS NULL OR [terminada_en]>=[creada_en]),
    CONSTRAINT CK_dht_expiry CHECK ([caduca_en]>[creada_en]),
    CONSTRAINT CK_dht_proposito CHECK ([proposito_codigo] IS NULL OR ([proposito_codigo]='OTRO' OR [proposito_codigo]='TRAZABILIDAD_DOCUMENTAL' OR [proposito_codigo]='INCIDENCIA_RECLAMACION' OR [proposito_codigo]='CONTINUIDAD_ASISTENCIAL')),
    CONSTRAINT CK_dht_reason CHECK (len(ltrim(rtrim([motivo])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_dht_account_open ON dbo.declaraciones_historial_traslado (cuenta_id, terminada_en, caduca_en);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_historial_traslado AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_historial_traslado AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.declaraciones_historial_traslado;
GO

/* Mismas reglas que en 0077; el propósito tampoco cambia. */
CREATE TRIGGER dbo.TR_dht_guard ON dbo.declaraciones_historial_traslado INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN; -- una sentencia que no afecta a ninguna fila
    IF NOT EXISTS (SELECT 1 FROM inserted) -- DELETE
        THROW 50570, 'TRANSFER_HISTORY_DECLARATION_IMMUTABLE', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE d.terminada_en IS NOT NULL OR i.terminada_en IS NULL
            OR i.centro_id <> d.centro_id OR i.cuenta_id <> d.cuenta_id OR i.ambito_perfil_id <> d.ambito_perfil_id
            OR i.residente_id <> d.residente_id OR i.motivo <> d.motivo OR ISNULL(i.proposito_codigo, N'') <> ISNULL(d.proposito_codigo, N'')
            OR i.creada_en <> d.creada_en OR i.caduca_en <> d.caduca_en)
        THROW 50570, 'TRANSFER_HISTORY_DECLARATION_IMMUTABLE', 1;

    UPDATE t SET terminada_en = i.terminada_en
      FROM dbo.declaraciones_historial_traslado t WITH (FORCESEEK) JOIN inserted i ON i.id = t.id;
END;
GO
