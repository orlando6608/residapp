-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.unidades (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    edificio_id UNIQUEIDENTIFIER NULL,
    planta_id UNIQUEIDENTIFIER NULL,
    codigo NVARCHAR(64) NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_units_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    CONSTRAINT PK_units PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_units_building FOREIGN KEY (centro_id, edificio_id) REFERENCES dbo.edificios (centro_id, id),
    CONSTRAINT FK_units_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_units_floor FOREIGN KEY (centro_id, edificio_id, planta_id) REFERENCES dbo.plantas (centro_id, edificio_id, id),
    CONSTRAINT CK_units_floor_requires_building CHECK ([planta_id] IS NULL OR [edificio_id] IS NOT NULL),
    CONSTRAINT CK_units_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_units_center_code ON dbo.unidades (centro_id, codigo);
CREATE UNIQUE NONCLUSTERED INDEX UX_units_center_id ON dbo.unidades (centro_id, id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.unidades AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_unidad_escribe]([centro_id])) ON dbo.unidades AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_o_plataforma]([centro_id])) ON dbo.unidades;
GO
CREATE TRIGGER dbo.TR_units_guard ON dbo.unidades AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.creado_en <> d.creado_en
            OR i.codigo COLLATE Latin1_General_100_BIN2 <> d.codigo COLLATE Latin1_General_100_BIN2)
        THROW 50430, 'UNIT_IMMUTABLE_FIELD', 1;
END;
GO
CREATE TRIGGER dbo.TR_units_no_delete ON dbo.unidades INSTEAD OF DELETE AS
    THROW 50431, 'UNIT_DELETE_FORBIDDEN', 1;
GO
