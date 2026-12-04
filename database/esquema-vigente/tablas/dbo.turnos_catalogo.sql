-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.turnos_catalogo (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    nombre_visible NVARCHAR(100) NOT NULL,
    hora_inicio TIME(0) NOT NULL,
    hora_fin TIME(0) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_shifts_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_shifts PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_shifts_center FOREIGN KEY (centro_id) REFERENCES dbo.centros (id),
    CONSTRAINT FK_shifts_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT CK_shifts_name CHECK (len(ltrim(rtrim([nombre_visible])))>(0)),
    CONSTRAINT CK_shifts_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_shifts_center_id ON dbo.turnos_catalogo (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_shifts_center_name ON dbo.turnos_catalogo (centro_id, nombre_visible);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_catalogo AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_catalogo AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_catalogo;
GO
CREATE TRIGGER dbo.TR_shifts_guard ON dbo.turnos_catalogo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.hora_inicio <> d.hora_inicio OR i.hora_fin <> d.hora_fin
            OR i.creado_en <> d.creado_en OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id)
        THROW 50450, 'SHIFT_IMMUTABLE_FIELD', 1;
END;
GO
CREATE TRIGGER dbo.TR_shifts_no_delete ON dbo.turnos_catalogo INSTEAD OF DELETE AS
    THROW 50451, 'SHIFT_DELETE_FORBIDDEN', 1;
GO
