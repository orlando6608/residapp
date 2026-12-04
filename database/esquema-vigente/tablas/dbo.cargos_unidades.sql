-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.cargos_unidades (
    cargo_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    ligada_en DATETIME2(3) NOT NULL,
    ligada_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_cargos_unidades PRIMARY KEY CLUSTERED (cargo_id, unidad_id),
    CONSTRAINT FK_cuni_cargo FOREIGN KEY (centro_id, cargo_id) REFERENCES dbo.cargos (centro_id, id),
    CONSTRAINT FK_cuni_ligada_por FOREIGN KEY (ligada_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_cuni_unidad FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id)
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_unidades AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_unidades AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.cargos_unidades;
GO

CREATE TRIGGER dbo.TR_cargos_unidades_no_update ON dbo.cargos_unidades INSTEAD OF UPDATE AS
    THROW 50557, 'POSITION_UNIT_IMMUTABLE', 1;
GO
