-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.eventos_auditoria (
    id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NOT NULL,
    perfil_activo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NULL,
    residente_id UNIQUEIDENTIFIER NULL,
    tipo_recurso NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    recurso_id UNIQUEIDENTIFIER NOT NULL,
    accion_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    proposito_codigo NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    ocurrido_en DATETIME2(3) NOT NULL,
    justificacion NVARCHAR(300) NULL,
    declaracion_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_audit_events PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_audit_account FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_audit_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_audit_resident FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_audit_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_audit_direction_read CHECK ([accion_codigo]<>'CLINICAL_DETAIL_READ' OR [perfil_activo]='DIRECCION_CLINICA' AND [unidad_id] IS NOT NULL AND [residente_id] IS NOT NULL AND [proposito_codigo] IS NOT NULL AND ([proposito_codigo]='SUPERVISION_CLINICA' AND [justificacion] IS NULL OR ([proposito_codigo]='TRAZABILIDAD_DOCUMENTAL' OR [proposito_codigo]='INCIDENCIA_RECLAMACION' OR [proposito_codigo]='CONTINUIDAD_ASISTENCIAL') AND [justificacion] IS NOT NULL AND len(ltrim(rtrim([justificacion])))>(0))),
    CONSTRAINT CK_audit_profile CHECK ([perfil_activo]='PLATAFORMA' OR [perfil_activo]='DIRECCION_CLINICA' OR [perfil_activo]='ADMINISTRACION' OR [perfil_activo]='FAMILIAR' OR [perfil_activo]='MEDICINA' OR [perfil_activo]='ENFERMERIA' OR [perfil_activo]='AUXILIAR')
);
GO
CREATE NONCLUSTERED INDEX IX_audit_centro_tiempo ON dbo.eventos_auditoria (centro_id, ocurrido_en DESC) INCLUDE (accion_codigo, unidad_id);
CREATE NONCLUSTERED INDEX IX_audit_declaracion ON dbo.eventos_auditoria (declaracion_id) WHERE ([declaracion_id] IS NOT NULL);
CREATE NONCLUSTERED INDEX IX_audit_recurso_accion ON dbo.eventos_auditoria (recurso_id, accion_codigo) INCLUDE (perfil_activo);
CREATE NONCLUSTERED INDEX IX_audit_residente_tiempo ON dbo.eventos_auditoria (centro_id, residente_id, ocurrido_en DESC) INCLUDE (accion_codigo, unidad_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_auditoria_escribe]([centro_id],[cuenta_id],[perfil_activo])) ON dbo.eventos_auditoria AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_auditoria AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.eventos_auditoria;
GO
CREATE TRIGGER dbo.TR_audit_immutable ON dbo.eventos_auditoria INSTEAD OF UPDATE, DELETE AS
    THROW 50200, 'AUDIT_EVENT_IMMUTABLE', 1;
GO
