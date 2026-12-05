-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.intervalos_ubicacion_residente (
    id UNIQUEIDENTIFIER NOT NULL,
    residente_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    episodio_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    edificio_id UNIQUEIDENTIFIER NULL,
    planta_id UNIQUEIDENTIFIER NULL,
    habitacion_id UNIQUEIDENTIFIER NULL,
    plaza_id UNIQUEIDENTIFIER NULL,
    vigente_desde DATETIME2(3) NOT NULL,
    vigente_hasta DATETIME2(3) NULL,
    modificado_en DATETIME2(3) NOT NULL,
    modificado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    modificado_por_perfil NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    CONSTRAINT PK_rli PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_rli_building FOREIGN KEY (centro_id, edificio_id) REFERENCES dbo.edificios (centro_id, id),
    CONSTRAINT FK_rli_changed_by FOREIGN KEY (modificado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_rli_episode FOREIGN KEY (episodio_id, residente_id, centro_id) REFERENCES dbo.episodios_residente_centro (id, residente_id, centro_id),
    CONSTRAINT FK_rli_floor FOREIGN KEY (centro_id, edificio_id, planta_id) REFERENCES dbo.plantas (centro_id, edificio_id, id),
    CONSTRAINT FK_rli_place FOREIGN KEY (centro_id, unidad_id, habitacion_id, plaza_id) REFERENCES dbo.plazas (centro_id, unidad_id, habitacion_id, id),
    CONSTRAINT FK_rli_room FOREIGN KEY (centro_id, unidad_id, habitacion_id) REFERENCES dbo.habitaciones (centro_id, unidad_id, id),
    CONSTRAINT FK_rli_unit FOREIGN KEY (centro_id, unidad_id) REFERENCES dbo.unidades (centro_id, id),
    CONSTRAINT CK_rli_hierarchy CHECK (([planta_id] IS NULL OR [edificio_id] IS NOT NULL) AND ([plaza_id] IS NULL OR [habitacion_id] IS NOT NULL)),
    CONSTRAINT CK_rli_profile CHECK ([modificado_por_perfil]='ENFERMERIA' OR [modificado_por_perfil]='ADMINISTRACION'),
    CONSTRAINT CK_rli_time CHECK ([vigente_hasta] IS NULL OR [vigente_hasta]>[vigente_desde])
);
GO
CREATE NONCLUSTERED INDEX IX_rli_current_lookup ON dbo.intervalos_ubicacion_residente (centro_id, unidad_id, residente_id, vigente_hasta);
CREATE NONCLUSTERED INDEX IX_rli_residente ON dbo.intervalos_ubicacion_residente (residente_id, vigente_desde) INCLUDE (centro_id, unidad_id, vigente_hasta);
CREATE UNIQUE NONCLUSTERED INDEX UX_rli_active ON dbo.intervalos_ubicacion_residente (residente_id) WHERE ([vigente_hasta] IS NULL);
CREATE UNIQUE NONCLUSTERED INDEX UX_rli_place_active ON dbo.intervalos_ubicacion_residente (plaza_id) WHERE ([vigente_hasta] IS NULL AND [plaza_id] IS NOT NULL);
CREATE UNIQUE NONCLUSTERED INDEX UX_rli_scope ON dbo.intervalos_ubicacion_residente (id, residente_id, centro_id);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intervalos_ubicacion_residente AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intervalos_ubicacion_residente AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.intervalos_ubicacion_residente;
GO
CREATE TRIGGER dbo.TR_rli_close_only ON dbo.intervalos_ubicacion_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.vigente_hasta IS NOT NULL OR i.vigente_hasta IS NULL
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id OR i.episodio_id <> d.episodio_id
           OR i.unidad_id <> d.unidad_id OR ISNULL(i.edificio_id,'00000000-0000-0000-0000-000000000000') <> ISNULL(d.edificio_id,'00000000-0000-0000-0000-000000000000')
           OR ISNULL(i.planta_id,'00000000-0000-0000-0000-000000000000') <> ISNULL(d.planta_id,'00000000-0000-0000-0000-000000000000')
           OR ISNULL(i.habitacion_id,'00000000-0000-0000-0000-000000000000') <> ISNULL(d.habitacion_id,'00000000-0000-0000-0000-000000000000')
           OR ISNULL(i.plaza_id,'00000000-0000-0000-0000-000000000000') <> ISNULL(d.plaza_id,'00000000-0000-0000-0000-000000000000')
           OR i.vigente_desde <> d.vigente_desde)
        THROW 50150, 'RESIDENT_LOCATION_INTERVAL_CLOSE_ONLY', 1;
END;
GO
CREATE TRIGGER dbo.TR_rli_no_delete ON dbo.intervalos_ubicacion_residente INSTEAD OF DELETE AS
    THROW 50151, 'RESIDENT_LOCATION_INTERVAL_DELETE_FORBIDDEN', 1;
GO
