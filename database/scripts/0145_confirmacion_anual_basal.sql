/*
 * 0145 — Pregunta anual del basal: «¿Sigue igual?» (CJ, 2026-12-19, aclaraciones-bajas-y-basal-cj 1.1 y 1.2, y 2026-12-26, tus-respuestas-diciembre-cj 2.1 a 2.3;
 * tabla aprobada por Orlando el 2026-12-24; lectura previa de dpo-residapp, 2026-12-20, borrador).
 *
 * A los 12 meses de firmar un basal, o de la última vez que se confirmó, Enfermería ve en su Inicio la pregunta de si sigue igual. Para saber cuándo volver a
 * preguntar, y porque es una afirmación clínica con autor, cada «Sigue igual» queda guardado:
 *
 *   - basales_confirmaciones: una fila por respuesta, con la versión confirmada, quién (cuenta y perfil, solo ENFERMERIA) y cuándo. Sin texto libre, sin «ha
 *     cambiado» (basta el borrador de la reevaluación) y sin aplazamientos: anotarlos sería un registro de la conducta de cada persona (dpo-residapp). Va unida a
 *     la versión: un basal nuevo empieza de cero.
 *   - No se cambia ni se borra. TR_bcf_guard impide además insertarla con el residente de baja, suspendido por un ingreso hospitalario o con un borrador de basal
 *     abierto, y sobre una versión que no sea la vigente.
 *   - La misma seguridad por centro (seg.pol_centro) que las demás tablas del basal, y la aplicación solo inserta.
 *
 * Que quien contesta tenga el permiso de reevaluar el basal (BASELINE_REEVALUATE) en la unidad del residente lo comprueba la aplicación al empezar la petición; que siga
 * de alta en esa unidad y que hayan pasado los 12 meses (y 2 desde que volvió del último ingreso), con su ficha bloqueada: así dos respuestas a la vez dejan una sola fila.
 * La fila de auditoría (BASELINE_CONFIRM), en la misma transacción, no necesita nada nuevo. Sin datos que mover.
 *
 * Expurgo: es hija de basales_version y se borra antes que ella (docs/privacidad/expurgo-y-supresion.md).
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.basales_confirmaciones (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_bcf PRIMARY KEY,
    version_basal_id          UNIQUEIDENTIFIER NOT NULL,
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    confirmado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_bcf_cuenta REFERENCES dbo.cuentas(id),
    confirmado_por_perfil     NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    confirmado_en             DATETIME2(3) NOT NULL,
    CONSTRAINT FK_bcf_version FOREIGN KEY (version_basal_id, residente_id, centro_id) REFERENCES dbo.basales_version (id, residente_id, centro_id),
    CONSTRAINT CK_bcf_perfil CHECK (confirmado_por_perfil = 'ENFERMERIA')
);
CREATE INDEX IX_bcf_version ON dbo.basales_confirmaciones (version_basal_id, confirmado_en);
CREATE INDEX IX_bcf_residente ON dbo.basales_confirmaciones (centro_id, residente_id);
GO

/* Solo se confirma el basal vigente de un residente de alta, sin suspender y sin un borrador de basal abierto. */
CREATE TRIGGER dbo.TR_bcf_guard ON dbo.basales_confirmaciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.residentes r WHERE r.id = i.residente_id AND r.centro_id = i.centro_id AND r.estado = 'ACTIVE')
            OR NOT EXISTS (SELECT 1 FROM dbo.basales_vigentes_residente v
                            WHERE v.residente_id = i.residente_id AND v.centro_id = i.centro_id AND v.version_basal_id = i.version_basal_id)
            OR EXISTS (SELECT 1 FROM dbo.basales_borrador b
                        WHERE b.residente_id = i.residente_id AND b.centro_id = i.centro_id AND b.estado = 'ACTIVE'))
        THROW 51250, 'BASELINE_CONFIRMATION_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_bcf_immutable ON dbo.basales_confirmaciones INSTEAD OF UPDATE, DELETE AS
    THROW 51251, 'BASELINE_CONFIRMATION_IMMUTABLE', 1;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.basales_confirmaciones,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.basales_confirmaciones AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.basales_confirmaciones AFTER UPDATE;
GO

GRANT INSERT ON dbo.basales_confirmaciones TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.basales_confirmaciones TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
