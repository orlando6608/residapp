-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.avisos_baja (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    avisado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    avisado_en DATETIME2(3) NOT NULL,
    retirado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    retirado_en DATETIME2(3) NULL,
    terminado_por_baja_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_avb PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_avb_avisado_por FOREIGN KEY (avisado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_avb_baja FOREIGN KEY (terminado_por_baja_id) REFERENCES dbo.bajas_residente (id),
    CONSTRAINT FK_avb_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_avb_retirado_por FOREIGN KEY (retirado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_avb_fin CHECK ([retirado_en] IS NULL OR [terminado_por_baja_id] IS NULL),
    CONSTRAINT CK_avb_retirada CHECK ([retirado_en] IS NULL AND [retirado_por_cuenta_id] IS NULL OR [retirado_en] IS NOT NULL AND [retirado_por_cuenta_id] IS NOT NULL AND [retirado_en]>=[avisado_en])
);
GO
CREATE NONCLUSTERED INDEX IX_avb_centro ON dbo.avisos_baja (centro_id, residente_id, avisado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_avb_ambito ON dbo.avisos_baja (id, residente_id, centro_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_avb_vivo ON dbo.avisos_baja (residente_id) WHERE ([retirado_en] IS NULL AND [terminado_por_baja_id] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.avisos_baja AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.avisos_baja AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.avisos_baja;
GO

/* Solo se retira o se termina un aviso vivo, una vez; ningún otro cambio ni borrado. Terminarlo exige la baja de ese residente dada en la misma transacción. */
CREATE TRIGGER dbo.TR_avb_guard ON dbo.avisos_baja INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN; -- una sentencia que no afecta a ninguna fila
    IF NOT EXISTS (SELECT 1 FROM inserted) -- DELETE
        THROW 51230, 'DISCHARGE_NOTICE_IMMUTABLE', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE d.retirado_en IS NOT NULL OR d.terminado_por_baja_id IS NOT NULL
            OR i.centro_id <> d.centro_id OR i.residente_id <> d.residente_id
            OR i.avisado_por_cuenta_id <> d.avisado_por_cuenta_id OR i.avisado_en <> d.avisado_en
            OR NOT ((i.retirado_en IS NOT NULL AND i.terminado_por_baja_id IS NULL)
                    OR (i.retirado_en IS NULL AND i.terminado_por_baja_id IS NOT NULL
                        AND EXISTS (SELECT 1 FROM dbo.bajas_residente b
                                     WHERE b.id = i.terminado_por_baja_id AND b.residente_id = i.residente_id AND b.centro_id = i.centro_id
                                       AND b.transaccion_id = CURRENT_TRANSACTION_ID()))))
        THROW 51230, 'DISCHARGE_NOTICE_IMMUTABLE', 1;

    UPDATE t SET retirado_por_cuenta_id = i.retirado_por_cuenta_id, retirado_en = i.retirado_en, terminado_por_baja_id = i.terminado_por_baja_id
      FROM dbo.avisos_baja t JOIN inserted i ON i.id = t.id;
END;
GO
