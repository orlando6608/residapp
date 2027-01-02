-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
CREATE TABLE dbo.turnos_del_dia_centro_turnos (
    version_id UNIQUEIDENTIFIER NOT NULL,
    centro_id UNIQUEIDENTIFIER NOT NULL,
    turno_id UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_tddt PRIMARY KEY CLUSTERED (version_id, turno_id),
    CONSTRAINT FK_tddt_turno FOREIGN KEY (centro_id, turno_id) REFERENCES dbo.turnos_catalogo (centro_id, id),
    CONSTRAINT FK_tddt_version FOREIGN KEY (centro_id, version_id) REFERENCES dbo.turnos_del_dia_centro (centro_id, id)
);
GO
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro_turnos AFTER INSERT;
ALTER SECURITY POLICY seg.pol_centro ADD BLOCK PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro_turnos AFTER UPDATE;
ALTER SECURITY POLICY seg.pol_centro ADD FILTER PREDICATE ([seg].[fn_centro_del_ambito]([centro_id])) ON dbo.turnos_del_dia_centro_turnos;
GO

CREATE TRIGGER dbo.TR_tddt_immutable ON dbo.turnos_del_dia_centro_turnos INSTEAD OF UPDATE, DELETE AS
    THROW 51281, 'DAY_SHIFTS_IMMUTABLE', 1;
GO

CREATE TRIGGER dbo.TR_tddt_reglas ON dbo.turnos_del_dia_centro_turnos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;

    -- Solo en el último cambio del centro, y todos sus turnos de una vez.
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT version_id FROM inserted) i
          JOIN dbo.turnos_del_dia_centro mine ON mine.id = i.version_id
         WHERE EXISTS (SELECT 1 FROM dbo.turnos_del_dia_centro newer WHERE newer.centro_id = mine.centro_id AND newer.numero > mine.numero)
            OR (SELECT COUNT(*) FROM dbo.turnos_del_dia_centro_turnos saved WHERE saved.version_id = i.version_id)
               <> (SELECT COUNT(*) FROM inserted x WHERE x.version_id = i.version_id))
        THROW 51282, 'DAY_SHIFTS_VERSION_CLOSED', 1;

    -- Activos, cada uno empieza a una hora distinta, entre todos suman 24 horas y cada uno acaba justo cuando empieza otro: así cubren el día entero sin pisarse.
    -- READCOMMITTEDLOCK: la base lee por versiones, y sin esperar a quien esté inactivando uno de esos turnos a la vez se vería todavía activo.
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT version_id FROM inserted) i
         CROSS APPLY (
            SELECT COUNT(*) AS total, COUNT(DISTINCT sh.hora_inicio) AS inicios,
                   SUM(CASE WHEN sh.estado = 'ACTIVE' THEN 0 ELSE 1 END) AS inactivos,
                   SUM(CASE WHEN sh.hora_fin > sh.hora_inicio THEN DATEDIFF(SECOND, sh.hora_inicio, sh.hora_fin)
                            ELSE 86400 - DATEDIFF(SECOND, sh.hora_fin, sh.hora_inicio) END) AS segundos
              FROM dbo.turnos_del_dia_centro_turnos marked
              JOIN dbo.turnos_catalogo sh WITH (READCOMMITTEDLOCK) ON sh.id = marked.turno_id AND sh.centro_id = marked.centro_id
             WHERE marked.version_id = i.version_id) suma
         WHERE suma.inactivos > 0 OR suma.inicios <> suma.total OR suma.segundos <> 86400
            OR EXISTS (
                SELECT 1 FROM dbo.turnos_del_dia_centro_turnos marked
                  JOIN dbo.turnos_catalogo sh ON sh.id = marked.turno_id AND sh.centro_id = marked.centro_id
                 WHERE marked.version_id = i.version_id
                   AND NOT EXISTS (
                        SELECT 1 FROM dbo.turnos_del_dia_centro_turnos next_marked
                          JOIN dbo.turnos_catalogo next_shift ON next_shift.id = next_marked.turno_id AND next_shift.centro_id = next_marked.centro_id
                         WHERE next_marked.version_id = i.version_id AND next_shift.hora_inicio = sh.hora_fin)))
        THROW 51283, 'DAY_SHIFTS_INVALID', 1;
END;
GO
