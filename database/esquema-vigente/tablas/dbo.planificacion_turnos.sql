-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.planificacion_turnos (
    id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    unidad_id UNIQUEIDENTIFIER NOT NULL,
    equipo_id UNIQUEIDENTIFIER NOT NULL,
    turno_id UNIQUEIDENTIFIER NOT NULL,
    fecha DATE NOT NULL,
    lote_id UNIQUEIDENTIFIER NOT NULL,
    creado_en DATETIME2(3) NOT NULL,
    creado_por_cuenta_id UNIQUEIDENTIFIER NOT NULL,
    conflicto_justificacion NVARCHAR(500) NULL,
    retirado_en DATETIME2(3) NULL,
    retirado_por_cuenta_id UNIQUEIDENTIFIER NULL,
    CONSTRAINT PK_schedule PRIMARY KEY CLUSTERED (id),
    CONSTRAINT FK_sch_created_by FOREIGN KEY (creado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_sch_retired_by FOREIGN KEY (retirado_por_cuenta_id) REFERENCES dbo.cuentas (id),
    CONSTRAINT FK_sch_shift FOREIGN KEY (centro_id, turno_id) REFERENCES dbo.turnos_catalogo (centro_id, id),
    CONSTRAINT FK_sch_team FOREIGN KEY (centro_id, unidad_id, equipo_id) REFERENCES dbo.equipos (centro_id, unidad_id, id),
    CONSTRAINT CK_sch_justification CHECK ([conflicto_justificacion] IS NULL OR len(ltrim(rtrim([conflicto_justificacion])))>(0)),
    CONSTRAINT CK_sch_retirement CHECK ([retirado_en] IS NULL AND [retirado_por_cuenta_id] IS NULL OR [retirado_en] IS NOT NULL AND [retirado_por_cuenta_id] IS NOT NULL)
);
GO
CREATE NONCLUSTERED INDEX IX_sch_batch ON dbo.planificacion_turnos (lote_id);
CREATE NONCLUSTERED INDEX IX_sch_team_date ON dbo.planificacion_turnos (equipo_id, fecha, retirado_en);
CREATE NONCLUSTERED INDEX IX_sch_unit_date ON dbo.planificacion_turnos (centro_id, unidad_id, fecha, retirado_en);
CREATE UNIQUE NONCLUSTERED INDEX UX_sch_active ON dbo.planificacion_turnos (equipo_id, turno_id, fecha) WHERE ([retirado_en] IS NULL);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.planificacion_turnos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.planificacion_turnos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.planificacion_turnos;
GO
CREATE TRIGGER dbo.TR_sch_no_delete ON dbo.planificacion_turnos INSTEAD OF DELETE AS
    THROW 50457, 'SCHEDULE_DELETE_FORBIDDEN', 1;
GO
CREATE TRIGGER dbo.TR_sch_retire_only ON dbo.planificacion_turnos AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
         WHERE d.retirado_en IS NOT NULL OR i.retirado_en IS NULL
            OR i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id OR i.equipo_id <> d.equipo_id OR i.turno_id <> d.turno_id
            OR i.fecha <> d.fecha OR i.lote_id <> d.lote_id OR i.creado_en <> d.creado_en OR i.creado_por_cuenta_id <> d.creado_por_cuenta_id
            OR NOT EXISTS (SELECT i.conflicto_justificacion INTERSECT SELECT d.conflicto_justificacion))
        THROW 50456, 'SCHEDULE_RETIRE_ONLY', 1;
END;
GO
