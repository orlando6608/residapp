-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.suspensiones_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    nota NVARCHAR(500) NULL,
    iniciada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    iniciada_en DATETIME2(3) NOT NULL,
    finalizada_en DATETIME2(3) NULL,
    finalizada_por_cuenta_id UNIQUEIDENTIFIER NULL,
    transaccion_id BIGINT NULL CONSTRAINT DF_spr_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_spr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_spr_by FOREIGN KEY (iniciada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_spr_ended_by FOREIGN KEY (finalizada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_spr_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_spr_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_spr_fin CHECK ([finalizada_en] IS NULL AND [finalizada_por_cuenta_id] IS NULL OR [finalizada_en] IS NOT NULL AND [finalizada_por_cuenta_id] IS NOT NULL AND [finalizada_en]>=[iniciada_en]),
    CONSTRAINT CK_spr_nota CHECK ([nota] IS NULL OR len(ltrim(rtrim([nota])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_spr_lookup ON dbo.suspensiones_residente (centro_id, residente_id, iniciada_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_spr_open ON dbo.suspensiones_residente (residente_id) WHERE ([finalizada_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.suspensiones_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.suspensiones_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.suspensiones_residente;
GO

-- Mismas reglas que en 0041, más la transacción, que no cambia.
CREATE TRIGGER dbo.TR_spr_guard ON dbo.suspensiones_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.finalizada_en IS NOT NULL OR i.finalizada_en IS NULL
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id
           OR ISNULL(i.nota, '') <> ISNULL(d.nota, '') OR i.iniciada_por_cuenta_id <> d.iniciada_por_cuenta_id OR i.iniciada_en <> d.iniciada_en
           OR ISNULL(i.transaccion_id, -1) <> ISNULL(d.transaccion_id, -1))
        THROW 50452, 'RESIDENT_SUSPENSION_END_ONLY', 1;
END;
GO
CREATE TRIGGER dbo.TR_spr_no_delete ON dbo.suspensiones_residente INSTEAD OF DELETE AS
    THROW 50453, 'RESIDENT_SUSPENSION_DELETE_FORBIDDEN', 1;
GO
