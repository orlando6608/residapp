-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.equipos (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    nombre_visible NVARCHAR(100) NOT NULL,
    estado NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT DF_teams_status DEFAULT ('ACTIVE'),
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_teams PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_teams_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_teams_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_teams_name CHECK (len(ltrim(rtrim([nombre_visible])))>(0)),
    CONSTRAINT CK_teams_status CHECK ([estado]='INACTIVE' OR [estado]='ACTIVE')
);
GO
CREATE UNIQUE NONCLUSTERED INDEX UX_teams_center_id ON dbo.equipos (centro_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_teams_unit_id ON dbo.equipos (centro_id, unidad_id, id);
CREATE UNIQUE NONCLUSTERED INDEX UX_teams_unit_name ON dbo.equipos (centro_id, unidad_id, nombre_visible);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.equipos;
GO
CREATE TRIGGER dbo.TR_teams_guard ON dbo.equipos AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id
            OR i.creado_en <> d.creado_en OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id)
        THROW 50452, 'TEAM_IMMUTABLE_FIELD', 1;
END;
GO
CREATE TRIGGER dbo.TR_teams_no_delete ON dbo.equipos INSTEAD OF DELETE AS
    THROW 50453, 'TEAM_DELETE_FORBIDDEN', 1;
GO
