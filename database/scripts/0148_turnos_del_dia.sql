/*
 * 0148 — Los turnos del día y el cierre del Auxiliar por turno (docs/producto/turnos-analisis-y-propuesta.md, fase 1; decidido por Orlando el 2027-01-02 y este
 * esquema aprobado ese día; lectura previa de dpo-residapp, 2027-01-02, borrador).
 *
 *   turnos_del_dia_centro          Una fila por CAMBIO de «los turnos del día» de un centro (el patrón de turnos_personal_centro, 0146): la vigente es la de mayor numero.
 *                                  Solo Administración. Sin fila, o con la última sin turnos, el centro cierra por día, como hasta ahora.
 *   turnos_del_dia_centro_turnos   Los turnos del catálogo marcados en cada cambio. Se insertan de una vez y solo en el último cambio: un cambio ya guardado no se
 *                                  toca (reescribiría el pasado). Tienen que estar activos y cubrir las 24 horas sin pisarse.
 *   cierres_cotidianos_residente   Dos columnas nuevas, las dos o ninguna: turno_id y turno_fecha (el día en que empezó ese turno; el de noche que pasa de medianoche es
 *                                  un solo turno). Es el turno del centro al que se apunta el cierre: el que estaba en curso al guardarlo o, si el Auxiliar lo dice, el
 *                                  inmediatamente anterior. NO es el turno de la persona ni dice que estuviera trabajando (exactitud, RGPD art. 5.1.d). Los cierres
 *                                  anteriores se quedan en NULL, sin rellenar: NULL es «sin turno anotado», nunca «sin cerrar».
 *
 * No guarda quién está de turno, presencia ni duraciones, y no toca la planificación ni los equipos (0027). El turno de un cierre sirve para el cuidado del residente,
 * no para controlar la jornada ni evaluar al personal (RGPD art. 5.1.b). Sin datos que mover.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.turnos_del_dia_centro (
    id                       UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_tdc PRIMARY KEY,
    centro_id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_tdc_centro REFERENCES dbo.centros(id),
    numero                   INT NOT NULL,
    cambiado_por_cuenta_id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_tdc_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil      NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en              DATETIME2(3) NOT NULL,
    CONSTRAINT CK_tdc_numero CHECK (numero >= 1),
    CONSTRAINT CK_tdc_perfil CHECK (cambiado_por_perfil = 'ADMINISTRACION')
);
CREATE UNIQUE INDEX UX_tdc_numero ON dbo.turnos_del_dia_centro (centro_id, numero);
CREATE UNIQUE INDEX UX_tdc_centro_id ON dbo.turnos_del_dia_centro (centro_id, id);
GO

CREATE TABLE dbo.turnos_del_dia_centro_turnos (
    version_id   UNIQUEIDENTIFIER NOT NULL,
    centro_id    UNIQUEIDENTIFIER NOT NULL,
    turno_id     UNIQUEIDENTIFIER NOT NULL,
    CONSTRAINT PK_tddt PRIMARY KEY (version_id, turno_id),
    CONSTRAINT FK_tddt_version FOREIGN KEY (centro_id, version_id) REFERENCES dbo.turnos_del_dia_centro (centro_id, id),
    CONSTRAINT FK_tddt_turno FOREIGN KEY (centro_id, turno_id) REFERENCES dbo.turnos_catalogo (centro_id, id)
);
GO

-- Los números de un centro van seguidos: 1, 2, 3…
CREATE TRIGGER dbo.TR_tdc_reglas ON dbo.turnos_del_dia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.numero > 1
           AND NOT EXISTS (SELECT 1 FROM dbo.turnos_del_dia_centro previous WHERE previous.centro_id = i.centro_id AND previous.numero = i.numero - 1))
        THROW 51280, 'DAY_SHIFTS_SEQUENCE_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_tdc_immutable ON dbo.turnos_del_dia_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51281, 'DAY_SHIFTS_IMMUTABLE', 1;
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

-- Un turno marcado como turno del día en el cambio vigente no se inactiva: antes hay que cambiar los turnos del día.
-- READCOMMITTEDLOCK: espera a quien esté marcando los turnos del día a la vez, para no dejar marcado un turno inactivo.
CREATE TRIGGER dbo.TR_shifts_dia_guard ON dbo.turnos_catalogo AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN deleted d ON d.id = i.id
          JOIN dbo.turnos_del_dia_centro_turnos marked WITH (READCOMMITTEDLOCK) ON marked.turno_id = i.id AND marked.centro_id = i.centro_id
          JOIN dbo.turnos_del_dia_centro ver WITH (READCOMMITTEDLOCK) ON ver.id = marked.version_id
         WHERE d.estado = 'ACTIVE' AND i.estado <> 'ACTIVE'
           AND NOT EXISTS (SELECT 1 FROM dbo.turnos_del_dia_centro newer WITH (READCOMMITTEDLOCK) WHERE newer.centro_id = ver.centro_id AND newer.numero > ver.numero))
        THROW 51284, 'SHIFT_IS_DAY_SHIFT', 1;
END;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro_turnos,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro_turnos AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_del_dia_centro_turnos AFTER UPDATE;
GO

GRANT INSERT ON dbo.turnos_del_dia_centro TO residapp_aplicacion;
GRANT INSERT ON dbo.turnos_del_dia_centro_turnos TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.turnos_del_dia_centro TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.turnos_del_dia_centro_turnos TO residapp_aplicacion;
GO

ALTER TABLE dbo.cierres_cotidianos_residente ADD
    turno_id      UNIQUEIDENTIFIER NULL,
    turno_fecha   DATE NULL,
    CONSTRAINT FK_ccr_turno FOREIGN KEY (centro_id, turno_id) REFERENCES dbo.turnos_catalogo (centro_id, id),
    CONSTRAINT CK_ccr_turno CHECK ((turno_id IS NULL AND turno_fecha IS NULL) OR (turno_id IS NOT NULL AND turno_fecha IS NOT NULL));
GO

COMMIT TRANSACTION;
GO
