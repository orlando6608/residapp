-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.episodios_residente_centro (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    referencia_interna NVARCHAR(200) NULL,
    vigente_desde DATETIME2(3) NOT NULL,
    vigente_hasta DATETIME2(3) NULL,
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_rce PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rce_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rce_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_rce_profile CHECK ([creado_por_perfil]='ENFERMERIA' OR [creado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_rce_time CHECK ([vigente_hasta] IS NULL OR [vigente_hasta]>[vigente_desde])
);
GO
CREATE NONCLUSTERED INDEX IX_rce_lookup ON dbo.episodios_residente_centro (centro_id, residente_id, vigente_desde);
CREATE UNIQUE NONCLUSTERED INDEX UX_rce_active ON dbo.episodios_residente_centro (residente_id) WHERE ([vigente_hasta] IS NULL);
CREATE UNIQUE NONCLUSTERED INDEX UX_rce_scope ON dbo.episodios_residente_centro (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_residente_centro AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_residente_centro AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.episodios_residente_centro;
GO
-- Close-only + no-delete (traduce resident_center_episodes_close_only / _no_delete).
CREATE TRIGGER dbo.TR_rce_close_only ON dbo.episodios_residente_centro AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.vigente_hasta IS NOT NULL OR i.vigente_hasta IS NULL
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR ISNULL(i.referencia_interna, '') <> ISNULL(d.referencia_interna, '')
           OR i.vigente_desde <> d.vigente_desde OR i.creado_en <> d.creado_en
           OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id OR i.creado_por_perfil <> d.creado_por_perfil)
        THROW 50140, 'RESIDENT_CENTER_EPISODE_CLOSE_ONLY', 1;
END;
GO
CREATE TRIGGER dbo.TR_rce_no_delete ON dbo.episodios_residente_centro INSTEAD OF DELETE AS
    THROW 50141, 'RESIDENT_CENTER_EPISODE_DELETE_FORBIDDEN', 1;
GO
