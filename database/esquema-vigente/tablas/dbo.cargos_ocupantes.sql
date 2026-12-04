-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cargos_ocupantes (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    cargo_id UNIQUEIDENTIFIER NOT NULL,
    cuenta_id UNIQUEIDENTIFIER NULL,
    nombre_texto NVARCHAR(200) COLLATE Latin1_General_100_CI_AI NULL,
    puesto_en DATETIME2(3) NOT NULL,
    puesto_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_cargos_ocupantes PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_cocu_cargo FOREIGN KEY (centro_id, cargo_id) REFERENCES dbo.cargos (centro_id, id),
    CONSTRAINT FK_cocu_cuenta FOREIGN KEY (cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cocu_puesto_por FOREIGN KEY (puesto_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_cocu_persona CHECK ([cuenta_id] IS NOT NULL AND [nombre_texto] IS NULL OR [cuenta_id] IS NULL AND [nombre_texto] IS NOT NULL AND len(ltrim(rtrim([nombre_texto])))>(0))
);
GO
CREATE NONCLUSTERED INDEX IX_cocu_cargo ON dbo.cargos_ocupantes (cargo_id);
CREATE NONCLUSTERED INDEX IX_cocu_cuenta ON dbo.cargos_ocupantes (cuenta_id);
CREATE UNIQUE NONCLUSTERED INDEX UX_cocu_cuenta ON dbo.cargos_ocupantes (cargo_id, cuenta_id) WHERE ([cuenta_id] IS NOT NULL);
CREATE UNIQUE NONCLUSTERED INDEX UX_cocu_nombre ON dbo.cargos_ocupantes (cargo_id, nombre_texto) WHERE ([nombre_texto] IS NOT NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_ocupantes AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_ocupantes AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_ocupantes;
GO

-- Las personas de un cargo: solo se añaden o se quitan; en un cargo de una persona no cabe una segunda, ni en uno inactivo.
CREATE TRIGGER dbo.TR_cargos_ocupantes_no_update ON dbo.cargos_ocupantes INSTEAD OF UPDATE AS
    THROW 50555, 'POSITION_OCCUPANT_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_cargos_ocupantes_rules ON dbo.cargos_ocupantes AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.cargos c WITH (FORCESEEK) ON c.id = i.cargo_id
         WHERE c.estado <> 'ACTIVE')
        THROW 50556, 'POSITION_INACTIVE', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.cargos c WITH (FORCESEEK) ON c.id = i.cargo_id
         WHERE c.una_persona = 1
           AND (SELECT COUNT(*) FROM dbo.cargos_ocupantes o WITH (FORCESEEK) WHERE o.cargo_id = i.cargo_id) > 1)
        THROW 50552, 'POSITION_SINGLE_OCCUPANT', 1;
END;
GO
