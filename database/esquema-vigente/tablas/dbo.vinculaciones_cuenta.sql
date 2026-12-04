-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.vinculaciones_cuenta (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    resumen_token NVARCHAR(64) COLLATE Latin1_General_100_BIN2 NOT NULL,
    emitida_en DATETIME2(3) NOT NULL,
    emitida_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    caduca_en DATETIME2(3) NOT NULL,
    anulada_en DATETIME2(3) NULL,
    canjeada_en DATETIME2(3) NULL,
    canjeada_por_cuenta_id UNIQUEIDENTIFIER NULL,
    resuelta_en DATETIME2(3) NULL,
    resuelta_por_cuenta_id UNIQUEIDENTIFIER NULL,
    resolucion NVARCHAR(12) COLLATE Latin1_General_100_BIN2 NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_vinculaciones_cuenta PRIMARY KEY CLUSTERED (id),
    CONSTRAINT UX_vinculaciones_cuenta_token UNIQUE NONCLUSTERED (resumen_token),
    CONSTRAINT FK_vinculaciones_cuenta_ambito FOREIGN KEY (ambito_perfil_id) REFERENCES dbo.ambitos_perfil (id),
    CONSTRAINT FK_vinculaciones_cuenta_canje FOREIGN KEY (canjeada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vinculaciones_cuenta_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_vinculaciones_cuenta_emisor FOREIGN KEY (emitida_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_vinculaciones_cuenta_resolucion FOREIGN KEY (resuelta_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_vinculaciones_cuenta_anulada CHECK ([anulada_en] IS NULL OR [canjeada_en] IS NULL),
    CONSTRAINT CK_vinculaciones_cuenta_canje CHECK ([canjeada_en] IS NULL AND [canjeada_por_cuenta_id] IS NULL OR [canjeada_en] IS NOT NULL AND [canjeada_por_cuenta_id] IS NOT NULL),
    CONSTRAINT CK_vinculaciones_cuenta_fechas CHECK ([caduca_en]>[emitida_en]),
    CONSTRAINT CK_vinculaciones_cuenta_perfil CHECK ([perfil_codigo]='ADMINISTRACION' OR [perfil_codigo]='DIRECCION_CLINICA' OR [perfil_codigo]='MEDICINA' OR [perfil_codigo]='ENFERMERIA' OR [perfil_codigo]='AUXILIAR'),
    CONSTRAINT CK_vinculaciones_cuenta_resolucion CHECK ([resuelta_en] IS NULL AND [resuelta_por_cuenta_id] IS NULL AND [resolucion] IS NULL AND [ambito_perfil_id] IS NULL OR [canjeada_en] IS NOT NULL AND [resuelta_en] IS NOT NULL AND [resuelta_por_cuenta_id] IS NOT NULL AND ([resolucion]='CONFIRMADA' AND [ambito_perfil_id] IS NOT NULL OR [resolucion]='RECHAZADA' AND [ambito_perfil_id] IS NULL))
);
GO
CREATE NONCLUSTERED INDEX IX_vinculaciones_cuenta_centro ON dbo.vinculaciones_cuenta (centro_id, emitida_en);
GO

CREATE TRIGGER dbo.TR_vinculaciones_cuenta_no_delete ON dbo.vinculaciones_cuenta INSTEAD OF DELETE AS
    THROW 50542, 'ACCOUNT_LINK_DELETE_FORBIDDEN', 1;
GO

-- Lo emitido no cambia; canjear, resolver o anular se hace una sola vez y no se deshace.
CREATE TRIGGER dbo.TR_vinculaciones_cuenta_update_guard ON dbo.vinculaciones_cuenta AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.centro_id <> d.centro_id OR i.perfil_codigo <> d.perfil_codigo OR i.resumen_token <> d.resumen_token
           OR i.emitida_en <> d.emitida_en OR i.emitida_por_cuenta_id <> d.emitida_por_cuenta_id OR i.caduca_en <> d.caduca_en
           OR (d.anulada_en IS NOT NULL AND (i.anulada_en IS NULL OR i.anulada_en <> d.anulada_en))
           OR (d.canjeada_en IS NOT NULL AND (i.canjeada_en IS NULL OR i.canjeada_en <> d.canjeada_en OR i.canjeada_por_cuenta_id <> d.canjeada_por_cuenta_id))
           OR (d.resuelta_en IS NOT NULL AND (i.resuelta_en IS NULL OR i.resuelta_en <> d.resuelta_en
               OR i.resuelta_por_cuenta_id <> d.resuelta_por_cuenta_id OR i.resolucion <> d.resolucion
               OR ISNULL(i.ambito_perfil_id, CAST(0x0 AS UNIQUEIDENTIFIER)) <> ISNULL(d.ambito_perfil_id, CAST(0x0 AS UNIQUEIDENTIFIER)))))
        THROW 50541, 'ACCOUNT_LINK_UPDATE_INVALID', 1;
    -- Cambiar el id dejaría deleted sin pareja en inserted.
    IF (SELECT COUNT(*) FROM deleted d JOIN inserted i ON i.id = d.id) <> (SELECT COUNT(*) FROM deleted)
        THROW 50541, 'ACCOUNT_LINK_UPDATE_INVALID', 1;
END;
GO
