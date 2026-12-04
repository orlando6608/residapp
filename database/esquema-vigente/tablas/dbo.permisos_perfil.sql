-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.permisos_perfil (
    id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    permiso_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    concedido_en DATETIME2(3) NOT NULL,
    concedido_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    revocado_en DATETIME2(3) NULL,
    revocado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_pp PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_pp_granted_by FOREIGN KEY (concedido_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pp_revoked_by FOREIGN KEY (revocado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_pp_scope FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT CK_pp_code CHECK ([permiso_codigo]='RESIDENT_TRANSFER' OR [permiso_codigo]='EXTERNAL_APPOINTMENT_MANAGE' OR [permiso_codigo]='HEALTH_BACKGROUND_EDIT' OR [permiso_codigo]='QUALITY_REVIEW' OR [permiso_codigo]='RESIDENT_PHOTO_MANAGE' OR [permiso_codigo]='PROCESS_DEADLINES_MANAGE' OR [permiso_codigo]='REFERENCE_RANGES_MANAGE' OR [permiso_codigo]='CLINICAL_DETAIL_READ' OR [permiso_codigo]='BASELINE_DRAFT_CONTRIBUTE' OR [permiso_codigo]='BASELINE_REEVALUATE' OR [permiso_codigo]='BASELINE_INITIAL_COMPLETE' OR [permiso_codigo]='RESIDENT_IDENTITY_CREATE'),
    CONSTRAINT CK_pp_revocation CHECK ([revocado_en] IS NULL AND [revocado_por_cuenta_id] IS NULL OR [revocado_en] IS NOT NULL AND [revocado_por_cuenta_id] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_pp_lookup ON dbo.permisos_perfil (centro_id, ambito_perfil_id, permiso_codigo, revocado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_pp_active ON dbo.permisos_perfil (ambito_perfil_id, permiso_codigo) WHERE ([revocado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.permisos_perfil AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.permisos_perfil AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.permisos_perfil;
GO
CREATE TRIGGER dbo.TR_pp_no_delete ON dbo.permisos_perfil INSTEAD OF DELETE AS
    THROW 50131, 'PROFILE_PERMISSION_DELETE_FORBIDDEN', 1;
GO

CREATE TRIGGER dbo.TR_pp_profile_catalog ON dbo.permisos_perfil AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ambitos_perfil p ON p.id = i.ambito_perfil_id
         WHERE (i.permiso_codigo IN ('RESIDENT_IDENTITY_CREATE', 'RESIDENT_PHOTO_MANAGE', 'EXTERNAL_APPOINTMENT_MANAGE', 'RESIDENT_TRANSFER') AND p.perfil_codigo <> 'ENFERMERIA')
            OR (i.permiso_codigo IN ('BASELINE_INITIAL_COMPLETE', 'BASELINE_REEVALUATE', 'BASELINE_DRAFT_CONTRIBUTE', 'HEALTH_BACKGROUND_EDIT')
                AND p.perfil_codigo NOT IN ('ENFERMERIA', 'MEDICINA'))
            OR (i.permiso_codigo IN ('CLINICAL_DETAIL_READ', 'PROCESS_DEADLINES_MANAGE', 'QUALITY_REVIEW') AND p.perfil_codigo <> 'DIRECCION_CLINICA'))
        THROW 50420, 'PROFILE_PERMISSION_NOT_ALLOWED', 1;
END;
GO
/*
 * Rangos de referencia de constantes: solo Dirección / Coordinación Clínica (CJ, 2026-10-07; pregunta 3.2: «solo quien coordina,
 * no Medicina»). Quien coordina fija los rangos del centro; Medicina deja de poder hacerlo.
 *
 *   - TR_pp_reference_ranges_profile solo admite DIRECCION_CLINICA para REFERENCE_RANGES_MANAGE (antes también MEDICINA).
 *   - Se revocan los permisos REFERENCE_RANGES_MANAGE vigentes de ámbitos MEDICINA. La revocación exige una cuenta
 *     (CK_pp_revocation): se usa la de quien lo concedió, porque no hay una cuenta de sistema. Nada se borra.
 *   - El historial de rangos conserva su restricción de perfil (CK_rrch_perfil): las filas anteriores hechas por Medicina siguen siendo válidas.
 */

CREATE   TRIGGER dbo.TR_pp_reference_ranges_profile ON dbo.permisos_perfil AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ambitos_perfil p ON p.id = i.ambito_perfil_id
         WHERE i.permiso_codigo = 'REFERENCE_RANGES_MANAGE' AND p.perfil_codigo <> 'DIRECCION_CLINICA')
        THROW 50321, 'REFERENCE_RANGES_PERMISSION_PROFILE_INVALID', 1;
END;
GO
CREATE TRIGGER dbo.TR_pp_revoke_only ON dbo.permisos_perfil AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.revocado_en IS NOT NULL OR i.revocado_en IS NULL
           OR i.ambito_perfil_id <> d.ambito_perfil_id OR i.centro_id <> d.centro_id OR i.permiso_codigo <> d.permiso_codigo
           OR i.concedido_en <> d.concedido_en OR i.concedido_por_cuenta_id <> d.concedido_por_cuenta_id)
        THROW 50130, 'PROFILE_PERMISSION_REVOKE_ONLY', 1;
END;
GO
