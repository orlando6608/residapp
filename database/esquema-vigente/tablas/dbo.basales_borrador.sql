-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.basales_borrador (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    creado_en_unidad_id UNIQUEIDENTIFIER NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_bd_status DEFAULT ('ACTIVE'),
    motivo_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    fuente_informacion_comun_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    fuente_informacion_comun_otro_texto NVARCHAR(500) NULL,
    fecha_informacion_comun DATE NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    creado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    actualizado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    actualizado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    actualizado_en DATETIME2(3) NOT NULL,
    revision_borrador INT NOT NULL CONSTRAINT DF_bd_revision DEFAULT ((1)),
    cancelado_en DATETIME2(3) NULL,
    cancelado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    cancelado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    motivo_cancelacion NVARCHAR(1000) NULL,
    cancelado_por_traslado_id UNIQUEIDENTIFIER NULL,
    cancelado_por_creador_ausente BIT NOT NULL CONSTRAINT DF_bd_cancelled_absent_creator DEFAULT ((0)),
    CONSTRAINT PK_bd PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_bd_cancelled_by FOREIGN KEY (cancelado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bd_cancelled_by_transfer FOREIGN KEY (cancelado_por_traslado_id, residente_id, centro_id) REFERENCES dbo.traslados_residente (id, residente_id, centro_id),
    CONSTRAINT FK_bd_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_bd_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_bd_unit FOREIGN KEY (centro_id, creado_en_unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT FK_bd_updated_by FOREIGN KEY (actualizado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_bd_cancellation CHECK ([estado]<>'CANCELLED' AND [cancelado_en] IS NULL AND [cancelado_por_cuenta_id] IS NULL AND [cancelado_por_perfil] IS NULL AND [motivo_cancelacion] IS NULL AND [cancelado_por_traslado_id] IS NULL AND [cancelado_por_creador_ausente]=(0) OR [estado]='CANCELLED' AND [cancelado_en] IS NOT NULL AND len(ltrim(rtrim(isnull([motivo_cancelacion],''))))>(0) AND ([cancelado_por_traslado_id] IS NULL AND [cancelado_por_creador_ausente]=(0) AND [cancelado_por_cuenta_id]=[creado_por_cuenta_id] AND [cancelado_por_perfil]=[creado_por_perfil] OR [cancelado_por_traslado_id] IS NOT NULL AND [cancelado_por_creador_ausente]=(0) AND [cancelado_por_cuenta_id] IS NOT NULL AND [cancelado_por_perfil] IS NOT NULL OR [cancelado_por_traslado_id] IS NULL AND [cancelado_por_creador_ausente]=(1) AND [cancelado_por_cuenta_id] IS NOT NULL AND ([cancelado_por_perfil]='MEDICINA' OR [cancelado_por_perfil]='ENFERMERIA') AND ([cancelado_por_cuenta_id]<>[creado_por_cuenta_id] OR [cancelado_por_perfil]<>[creado_por_perfil]) AND len([motivo_cancelacion])<=(300))),
    CONSTRAINT CK_bd_profiles CHECK (([creado_por_perfil]='MEDICINA' OR [creado_por_perfil]='ENFERMERIA') AND ([actualizado_por_perfil]='MEDICINA' OR [actualizado_por_perfil]='ENFERMERIA')),
    CONSTRAINT CK_bd_reason CHECK ([motivo_codigo] IS NULL OR ([motivo_codigo]='CAMBIO_FUNCIONAL_CONSOLIDADO' OR [motivo_codigo]='REVISION_PROGRAMADA' OR [motivo_codigo]='ALTA')),
    CONSTRAINT CK_bd_revision CHECK ([revision_borrador]>=(1)),
    CONSTRAINT CK_bd_source CHECK ([fuente_informacion_comun_codigo] IS NULL OR ([fuente_informacion_comun_codigo]='NO_DOCUMENTADO' OR [fuente_informacion_comun_codigo]='OTRA' OR [fuente_informacion_comun_codigo]='FUENTES_COMBINADAS' OR [fuente_informacion_comun_codigo]='FAMILIAR_O_CUIDADOR' OR [fuente_informacion_comun_codigo]='PERSONAL_DEL_CENTRO' OR [fuente_informacion_comun_codigo]='HISTORIA_O_INFORME_CLINICO' OR [fuente_informacion_comun_codigo]='VALORACION_DIRECTA')),
    CONSTRAINT CK_bd_source_other CHECK ([fuente_informacion_comun_codigo]='OTRA' AND len(ltrim(rtrim(isnull([fuente_informacion_comun_otro_texto],''))))>(0) OR isnull([fuente_informacion_comun_codigo],'')<>'OTRA' AND len(ltrim(rtrim(isnull([fuente_informacion_comun_otro_texto],''))))=(0)),
    CONSTRAINT CK_bd_status CHECK ([estado]='SIGNED' OR [estado]='CANCELLED' OR [estado]='ACTIVE')
);
GO
CREATE NONCLUSTERED INDEX IX_bd_scope_status ON dbo.basales_borrador (centro_id, creado_en_unidad_id, residente_id, estado);
CREATE UNIQUE NONCLUSTERED INDEX UX_bd_active ON dbo.basales_borrador (residente_id) WHERE ([estado]='ACTIVE');
CREATE UNIQUE NONCLUSTERED INDEX UX_bd_scope ON dbo.basales_borrador (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.basales_borrador;
GO
CREATE TRIGGER dbo.TR_bd_no_delete ON dbo.basales_borrador INSTEAD OF DELETE AS
    THROW 50161, 'BASELINE_DRAFT_DELETE_FORBIDDEN', 1;
GO
CREATE TRIGGER dbo.TR_bd_suspension_guard ON dbo.basales_borrador AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

/* El traslado cancela el borrador (cancelado_por_traslado_id lleno) y se deja pasar, como TR_ea_suspension_guard deja pasar el cambio de unidad de un evento. */
CREATE TRIGGER dbo.TR_bd_suspension_update_guard ON dbo.basales_borrador AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                WHERE i.cancelado_por_traslado_id IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO
-- Transition guard + no-delete (traduce baseline_drafts_transition_guard / _no_delete). Es el trigger
-- más importante de este script: es la garantía física, a nivel de base de datos, de la concurrencia
-- optimista que SqlBaselineRepository ya comprueba en aplicación con RowsAffected==1.
CREATE TRIGGER dbo.TR_bd_transition_guard ON dbo.basales_borrador AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.estado <> 'ACTIVE'
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id OR i.creado_en_unidad_id <> d.creado_en_unidad_id
           OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id OR i.creado_por_perfil <> d.creado_por_perfil
           OR i.creado_en <> d.creado_en
           OR i.estado NOT IN ('ACTIVE', 'CANCELLED', 'SIGNED')
           OR (i.estado = 'ACTIVE' AND i.revision_borrador <> d.revision_borrador + 1)
           OR (i.estado <> 'ACTIVE' AND i.revision_borrador <> d.revision_borrador)
           OR (i.estado = 'SIGNED' AND NOT EXISTS (SELECT 1 FROM dbo.basales_version v WHERE v.borrador_origen_id = d.id)))
        THROW 50160, 'BASELINE_DRAFT_TRANSITION_INVALID', 1;
END;
GO
