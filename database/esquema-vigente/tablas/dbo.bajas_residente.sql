-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.bajas_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    episodio_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_texto NVARCHAR(500) NULL,
    conservar_hasta DATE NOT NULL,
    dada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    dada_en DATETIME2(3) NOT NULL,
    reactivada_en DATETIME2(3) NULL,
    reactivada_por_cuenta_id UNIQUEIDENTIFIER NULL,
    transaccion_id BIGINT NOT NULL CONSTRAINT DF_bjr_transaccion DEFAULT (current_transaction_id()),
    CONSTRAINT PK_bjr PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bjr_by FOREIGN KEY (dada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bjr_episode FOREIGN KEY (episodio_id, residente_id, centro_id) REFERENCES dbo.episodios_residente_centro (id, residente_id, centro_id),
    CONSTRAINT FK_bjr_reactivated_by FOREIGN KEY (reactivada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bjr_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_bjr_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_bjr_motivo CHECK ([motivo_codigo]='OTRO' OR [motivo_codigo]='TRASLADO_OTRO_CENTRO' OR [motivo_codigo]='ALTA_VOLUNTARIA' OR [motivo_codigo]='FALLECIMIENTO'),
    CONSTRAINT CK_bjr_motivo_texto CHECK ([motivo_codigo]='OTRO' AND len(ltrim(rtrim(isnull([motivo_texto],''))))>(0) OR [motivo_codigo]<>'OTRO' AND ([motivo_texto] IS NULL OR len(ltrim(rtrim([motivo_texto])))>(0))),
    CONSTRAINT CK_bjr_reactivacion CHECK ([reactivada_en] IS NULL AND [reactivada_por_cuenta_id] IS NULL OR [reactivada_en] IS NOT NULL AND [reactivada_por_cuenta_id] IS NOT NULL AND [reactivada_en]>=[dada_en])
);
GO
CREATE NONCLUSTERED INDEX IX_bjr_lookup ON dbo.bajas_residente (centro_id, unidad_id, dada_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_bjr_open ON dbo.bajas_residente (residente_id) WHERE ([reactivada_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.bajas_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.bajas_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.bajas_residente;
GO
CREATE TRIGGER dbo.TR_bjr_guard ON dbo.bajas_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.reactivada_en IS NOT NULL OR i.reactivada_en IS NULL
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id OR i.episodio_id <> d.episodio_id
           OR i.unidad_id <> d.unidad_id OR i.motivo_codigo <> d.motivo_codigo OR ISNULL(i.motivo_texto, '') <> ISNULL(d.motivo_texto, '')
           OR i.conservar_hasta <> d.conservar_hasta OR i.dada_por_cuenta_id <> d.dada_por_cuenta_id OR i.dada_en <> d.dada_en)
        THROW 50450, 'RESIDENT_DISCHARGE_REACTIVATE_ONLY', 1;
END;
GO
CREATE TRIGGER dbo.TR_bjr_no_delete ON dbo.bajas_residente INSTEAD OF DELETE AS
    THROW 50451, 'RESIDENT_DISCHARGE_DELETE_FORBIDDEN', 1;
GO
