-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.administraciones_principales_cambios (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    ambito_perfil_id UNIQUEIDENTIFIER NOT NULL,
    numero INT NOT NULL,
    principal BIT NOT NULL,
    cambiado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    cambiado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_apc PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_apc_ambito FOREIGN KEY (ambito_perfil_id, centro_id) REFERENCES dbo.ambitos_perfil (id, centro_id),
    CONSTRAINT FK_apc_cuenta FOREIGN KEY (cambiado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_apc_numero CHECK ([numero]>(0)),
    CONSTRAINT CK_apc_perfil CHECK ([cambiado_por_perfil]='PLATAFORMA' OR [cambiado_por_perfil]='ADMINISTRACION')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_apc_numero ON dbo.administraciones_principales_cambios (ambito_perfil_id, numero);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.administraciones_principales_cambios AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_estructura_escribe]([centro_id],[cambiado_por_cuenta_id],[cambiado_por_perfil])) ON dbo.administraciones_principales_cambios AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.administraciones_principales_cambios;
GO

CREATE TRIGGER dbo.TR_apc_immutable ON dbo.administraciones_principales_cambios INSTEAD OF UPDATE, DELETE AS
    THROW 50470, 'ADMIN_PRINCIPAL_CHANGE_IMMUTABLE', 1;
GO

/* Solo ámbitos de Administración; el primer cambio es el número 1 y cada uno sigue al anterior y lo contradice. */
CREATE TRIGGER dbo.TR_apc_valid ON dbo.administraciones_principales_cambios AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.ambitos_perfil p ON p.id = i.ambito_perfil_id
         WHERE p.perfil_codigo <> 'ADMINISTRACION')
        THROW 50471, 'ADMIN_PRINCIPAL_PROFILE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.administraciones_principales_cambios previous WITH (FORCESEEK (UX_apc_numero (ambito_perfil_id, numero)))
                 ON previous.ambito_perfil_id = i.ambito_perfil_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.principal = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.principal = i.principal)))
        THROW 50472, 'ADMIN_PRINCIPAL_SEQUENCE_INVALID', 1;
END;
GO
