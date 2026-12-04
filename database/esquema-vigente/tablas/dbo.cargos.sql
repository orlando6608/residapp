-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cargos (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    nombre NVARCHAR(100) COLLATE Latin1_General_100_CI_AI NOT NULL,
    una_persona BIT NOT NULL,
    superior_id UNIQUEIDENTIFIER NULL,
    nota_coordinacion NVARCHAR(500) NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_cargos_estado DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    modificado_en DATETIME2(3) NULL,
    modificado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_cargos PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cargos_centro FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_cargos_creado_por FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cargos_modificado_por FOREIGN KEY (modificado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cargos_superior FOREIGN KEY (centro_id, superior_id) REFERENCES dbo.cargos (centro_id, id),
    CONSTRAINT CK_cargos_estado CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE'),
    CONSTRAINT CK_cargos_modificacion CHECK ([modificado_en] IS NULL AND [modificado_por_cuenta_id] IS NULL OR [modificado_en] IS NOT NULL AND [modificado_por_cuenta_id] IS NOT NULL),
    CONSTRAINT CK_cargos_nombre CHECK (len(ltrim(rtrim([nombre])))>(0)),
    CONSTRAINT CK_cargos_nota CHECK ([nota_coordinacion] IS NULL OR len(ltrim(rtrim([nota_coordinacion])))>(0)),
    CONSTRAINT CK_cargos_superior CHECK ([superior_id] IS NULL OR [superior_id]<>[id])
);
GO
CREATE NONCLUSTERED INDEX IX_cargos_superior ON dbo.cargos (superior_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cargos_centro_id ON dbo.cargos (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cargos_centro_nombre ON dbo.cargos (centro_id, nombre);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos;
GO

-- Lo que no cambia nunca de un cargo; no se puede inactivar con ocupantes ni dejar de ser «de una persona» con más de una.
CREATE TRIGGER dbo.TR_cargos_guard ON dbo.cargos AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.creado_en <> d.creado_en OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id)
        THROW 50550, 'POSITION_IMMUTABLE_FIELD', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.estado = 'INACTIVE' AND d.estado = 'ACTIVE'
           AND EXISTS (SELECT 1 FROM dbo.cargos_ocupantes o WITH (FORCESEEK) WHERE o.cargo_id = i.id))
        THROW 50553, 'POSITION_HAS_OCCUPANTS', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.una_persona = 1 AND d.una_persona = 0
           AND (SELECT COUNT(*) FROM dbo.cargos_ocupantes o WITH (FORCESEEK) WHERE o.cargo_id = i.id) > 1)
        THROW 50552, 'POSITION_SINGLE_OCCUPANT', 1;
END;
GO

-- Un cargo no puede depender de sí mismo ni de uno de sus subordinados (directos o no).
CREATE TRIGGER dbo.TR_cargos_no_cycle ON dbo.cargos AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted WHERE superior_id IS NOT NULL)
        RETURN;
    DECLARE @ciclo BIT = 0;
    WITH ancestros (origen_id, ancestro_id) AS (
        SELECT i.id, i.superior_id FROM inserted i WHERE i.superior_id IS NOT NULL
        UNION ALL
        SELECT a.origen_id, c.superior_id
          FROM ancestros a
          JOIN dbo.cargos c WITH (FORCESEEK) ON c.id = a.ancestro_id
         WHERE c.superior_id IS NOT NULL AND a.ancestro_id <> a.origen_id
    )
    SELECT @ciclo = 1 FROM ancestros WHERE ancestro_id = origen_id OPTION (MAXRECURSION 100);
    IF @ciclo = 1
        THROW 50554, 'POSITION_CYCLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_cargos_no_delete ON dbo.cargos INSTEAD OF DELETE AS
    THROW 50551, 'POSITION_DELETE_FORBIDDEN', 1;
GO
