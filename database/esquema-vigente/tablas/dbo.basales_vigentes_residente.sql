-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_vigentes_residente (
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    version_basal_id UNIQUEIDENTIFIER NOT NULL,
    activado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_rcb PRIMARY KEY CLUSTERED (residente_id),
    CONSTRAINT FK_rcb_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rcb_version FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id)
);
GO
CREATE NONCLUSTERED INDEX IX_rcb_scope ON dbo.basales_vigentes_residente (centro_id, residente_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_rcb_version ON dbo.basales_vigentes_residente (version_basal_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_vigentes_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_vigentes_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_vigentes_residente;
GO
CREATE TRIGGER dbo.TR_rcb_no_delete ON dbo.basales_vigentes_residente INSTEAD OF DELETE AS
    THROW 50191, 'BASELINE_CURRENT_DELETE_FORBIDDEN', 1;
GO
-- Traduce resident_current_baselines_validate_insert/_update (solo version_basal_id/activado_en
-- pueden cambiar en un update, y solo hacia una versión más nueva del mismo residente — ya lo garantiza
-- la FK compuesta a basales_version(id, residente_id, centro_id) más este guard) y _no_delete.
CREATE TRIGGER dbo.TR_rcb_update_guard ON dbo.basales_vigentes_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.residente_id = d.residente_id
        WHERE i.centro_id <> d.centro_id)
        THROW 50190, 'BASELINE_CURRENT_UPDATE_INVALID', 1;
END;
GO
