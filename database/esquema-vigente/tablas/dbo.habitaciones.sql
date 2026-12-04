-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.habitaciones (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    nombre_visible NVARCHAR(200) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_rooms_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_rooms PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rooms_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rooms_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_rooms_name CHECK (len(ltrim(rtrim([nombre_visible])))>(0)),
    CONSTRAINT CK_rooms_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_rooms_unit_id ON dbo.habitaciones (centro_id, unidad_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_rooms_unit_name ON dbo.habitaciones (centro_id, unidad_id, nombre_visible);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.habitaciones AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.habitaciones AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.habitaciones;
GO
CREATE TRIGGER dbo.TR_rooms_guard ON dbo.habitaciones AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id
            OR i.creado_en <> d.creado_en OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id)
        THROW 50465, 'ROOM_IMMUTABLE_FIELD', 1;
END;
GO
CREATE TRIGGER dbo.TR_rooms_no_delete ON dbo.habitaciones INSTEAD OF DELETE AS
    THROW 50466, 'ROOM_DELETE_FORBIDDEN', 1;
GO
