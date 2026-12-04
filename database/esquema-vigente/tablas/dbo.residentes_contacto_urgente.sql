-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.residentes_contacto_urgente (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    vinculo_id UNIQUEIDENTIFIER NULL,
    designado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    designado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    designado_en DATETIME2(3) NOT NULL,
    accion_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo NVARCHAR(500) NULL,
    CONSTRAINT PK_rcu PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rcu_designado_por FOREIGN KEY (designado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rcu_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT FK_rcu_vinculo FOREIGN KEY (centro_id, residente_id, vinculo_id) REFERENCES dbo.residentes_familiares (centro_id, residente_id, id),
    CONSTRAINT CK_rcu_accion CHECK (([accion_codigo]='SIN_CONTACTO' OR [accion_codigo]='QUITAR' OR [accion_codigo]='AGREGAR' OR [accion_codigo]='REEMPLAZAR') AND ([accion_codigo]='SIN_CONTACTO' OR [accion_codigo]='REEMPLAZAR' OR [vinculo_id] IS NOT NULL) AND ([accion_codigo]<>'SIN_CONTACTO' OR [vinculo_id] IS NULL)),
    CONSTRAINT CK_rcu_motivo CHECK ([accion_codigo]='SIN_CONTACTO' AND [motivo] IS NOT NULL AND len(ltrim(rtrim([motivo])))>(0) OR [accion_codigo]<>'SIN_CONTACTO' AND [motivo] IS NULL),
    CONSTRAINT CK_rcu_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_rcu_perfil CHECK ([designado_por_perfil]='ENFERMERIA' OR [designado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_rcu_numero ON dbo.residentes_contacto_urgente (residente_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_contacto_urgente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_contacto_urgente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.residentes_contacto_urgente;
GO

CREATE TRIGGER dbo.TR_rcu_immutable ON dbo.residentes_contacto_urgente INSTEAD OF UPDATE, DELETE AS
    THROW 50406, 'EMERGENCY_CONTACT_DESIGNATION_IMMUTABLE', 1;
GO
