-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_version (
    id UNIQUEIDENTIFIER NOT NULL,
    borrador_origen_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    creado_en_unidad_id UNIQUEIDENTIFIER NOT NULL,
    numero_version INT NOT NULL,
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fuente_informacion_comun_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fuente_informacion_comun_otro_texto NVARCHAR(500) NULL,
    fecha_informacion_comun DATE NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    firmado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    firmado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    firmado_en DATETIME2(3) NOT NULL,
    vigente_desde DATETIME2(3) NOT NULL,
    operacion_activacion_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_bv PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bv_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bv_draft FOREIGN KEY (borrador_origen_id) REFERENCES dbo.basales_borrador (id),
    CONSTRAINT FK_bv_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_bv_signed_by FOREIGN KEY (firmado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bv_unit FOREIGN KEY (centro_id, creado_en_unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_bv_number CHECK ([numero_version]>=(1)),
    CONSTRAINT CK_bv_reason CHECK ([motivo_codigo]='CAMBIO_FUNCIONAL_CONSOLIDADO' OR [motivo_codigo]='REVISION_PROGRAMADA' OR [motivo_codigo]='ALTA'),
    CONSTRAINT CK_bv_signer CHECK ([creado_por_cuenta_id]=[firmado_por_cuenta_id] AND [creado_por_perfil]=[firmado_por_perfil] AND ([firmado_por_perfil]='MEDICINA' OR [firmado_por_perfil]='ENFERMERIA')),
    CONSTRAINT CK_bv_time CHECK ([firmado_en]>=[creado_en] AND [vigente_desde]=[firmado_en])
);
GO
CREATE NONCLUSTERED INDEX IX_bv_scope_time ON dbo.basales_version (centro_id, residente_id, numero_version, firmado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_bv_activation_operation ON dbo.basales_version (operacion_activacion_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_bv_resident_number ON dbo.basales_version (residente_id, numero_version);
CREATE UNIQUE NONCLUSTERED INDEX UX_bv_scope ON dbo.basales_version (id, residente_id, centro_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_bv_source_draft ON dbo.basales_version (borrador_origen_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_version;
GO
-- Append-only estricto (traduce baseline_versions_no_update/no_delete). No se traduce el trigger
-- baseline_versions_validate_insert (~230 líneas, revalida campo a campo contra el borrador origen):
-- SqlBaselineRepository copia esos campos literalmente desde la fila de basales_borrador ya leída
-- dentro de la misma transacción, así que la revalidación sería tautológica (ver riesgos en 0001).
CREATE TRIGGER dbo.TR_bv_immutable ON dbo.basales_version INSTEAD OF UPDATE, DELETE AS
    THROW 50180, 'BASELINE_VERSION_IMMUTABLE', 1;
GO
