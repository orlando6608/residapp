/*
 * 0146 — «Mis turnos»: que el personal vea su planificación (propuesta docs/producto/turnos-visibles-al-personal-propuesta.md; decidido por Orlando el 2026-12-30 y esta
 * tabla aprobada ese día; lectura previa de dpo-residapp, 2026-12-30, borrador).
 *
 *   turnos_personal_centro   El interruptor del centro, apagado por defecto (sin fila = apagado). El patrón de asistencia_centro (0115): una fila por CAMBIO, y el estado vigente es el
 *                            de mayor numero. Solo Administración. Encender exige confirmar que se ha informado al personal y a su representación; apagar no pide nada.
 *
 * No toca la planificación, los equipos ni sus miembros (0027), y no guarda quién consulta sus turnos: sería un registro de la conducta de cada persona.
 * La fila de auditoría (STAFF_SCHEDULE_ON / STAFF_SCHEDULE_OFF) va en la misma transacción y no necesita nada nuevo. Sin datos que mover.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.turnos_personal_centro (
    id                       UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_tpc PRIMARY KEY,
    centro_id                UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_tpc_centro REFERENCES dbo.centros(id),
    numero                   INT NOT NULL,
    activa                   BIT NOT NULL,
    confirma_informado       BIT NOT NULL,
    cambiado_por_cuenta_id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_tpc_cuenta REFERENCES dbo.cuentas(id),
    cambiado_por_perfil      NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cambiado_en              DATETIME2(3) NOT NULL,
    CONSTRAINT CK_tpc_numero CHECK (numero >= 1),
    CONSTRAINT CK_tpc_perfil CHECK (cambiado_por_perfil = 'ADMINISTRACION'),
    CONSTRAINT CK_tpc_confirmacion CHECK (activa = 0 OR confirma_informado = 1)
);
CREATE UNIQUE INDEX UX_tpc_numero ON dbo.turnos_personal_centro (centro_id, numero);
GO

-- La primera fila es un encendido y cada una cambia el valor de la anterior.
CREATE TRIGGER dbo.TR_tpc_reglas ON dbo.turnos_personal_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.turnos_personal_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51260, 'STAFF_SCHEDULE_SEQUENCE_INVALID', 1;
END;
GO

CREATE TRIGGER dbo.TR_tpc_immutable ON dbo.turnos_personal_centro INSTEAD OF UPDATE, DELETE AS
    THROW 51261, 'STAFF_SCHEDULE_IMMUTABLE', 1;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_personal_centro,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_personal_centro AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.turnos_personal_centro AFTER UPDATE;
GO

GRANT INSERT ON dbo.turnos_personal_centro TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.turnos_personal_centro TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
