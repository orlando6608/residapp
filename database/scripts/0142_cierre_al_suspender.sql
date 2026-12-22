/*
 * 0142 — La suspensión por un ingreso hospitalario cierra sola los demás episodios abiertos del residente (CJ, 2026-12-19, aclaraciones-bajas-y-basal-cj 2.1;
 * «opción C», decidida por Orlando el 2026-12-20; diseño aprobado por Orlando el 2026-12-22 tras la lectura de dpo-residapp del mismo día, borrador:
 * docs/privacidad/cierre-al-suspender-lectura-dpo.md).
 *
 * Hasta ahora la suspensión dejaba abiertos los episodios y TR_ea_suspension_guard impedía tocarlos hasta reanudar. Desde aquí, como la baja por fallecimiento
 * (0042), los cierra la propia suspensión, en su misma transacción:
 *
 *   - suspensiones_residente.transaccion_id: la transacción que guardó la suspensión (CURRENT_TRANSACTION_ID()). Nula en las que ya existían: no cierran nada y
 *     sus episodios siguen abiertos hasta reanudar, como hasta ahora. TR_spr_guard no deja cambiarla.
 *   - eventos_asistenciales.cierre_sistema_codigo admite SUSPENSION. TR_ea_transition_guard solo admite ese cierre desde un estado no cerrado que no sea un protocolo
 *     urgente (la derivación se termina antes de suspender: derivacion-urgencias.md), con comunicación NO_COMUNICAR, si el residente tiene una suspensión abierta
 *     guardada en la MISMA transacción, por la misma cuenta que cierra y a la misma hora del cierre (así se sabe qué suspensión cerró cada episodio).
 *   - TR_ea_suspension_guard deja pasar ese cierre, y solo ese: todo lo demás sigue parado mientras la suspensión esté abierta.
 *
 * La valoración a medias, las indicaciones y los seguimientos no se tocan: se quedan como estaban dentro del episodio cerrado. La aplicación deja una fila de
 * auditoría sin texto por episodio (CLINICAL_EVENT_CLOSE_SUSPENSION), que no necesita nada nuevo aquí. La suspensión es siempre por un ingreso hospitalario
 * prolongado: si algún día hubiera otro motivo, este cierre no se heredaría sin decidirlo. CK_ea_cierre_sistema y TR_ea_transition_guard parten de su última
 * versión (0139), con todo lo anterior.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

-- Sin WITH VALUES: las suspensiones que ya existían se quedan con NULL; las nuevas toman su transacción.
ALTER TABLE dbo.suspensiones_residente ADD transaccion_id BIGINT NULL CONSTRAINT DF_spr_transaccion DEFAULT (CURRENT_TRANSACTION_ID());
GO

-- Mismas reglas que en 0041, más la transacción, que no cambia.
ALTER TRIGGER dbo.TR_spr_guard ON dbo.suspensiones_residente AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE d.finalizada_en IS NOT NULL OR i.finalizada_en IS NULL
           OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id OR i.unidad_id <> d.unidad_id
           OR ISNULL(i.nota, '') <> ISNULL(d.nota, '') OR i.iniciada_por_cuenta_id <> d.iniciada_por_cuenta_id OR i.iniciada_en <> d.iniciada_en
           OR ISNULL(i.transaccion_id, -1) <> ISNULL(d.transaccion_id, -1))
        THROW 50452, 'RESIDENT_SUSPENSION_END_ONLY', 1;
END;
GO

ALTER TABLE dbo.eventos_asistenciales DROP CONSTRAINT CK_ea_cierre_sistema;
ALTER TABLE dbo.eventos_asistenciales ADD CONSTRAINT CK_ea_cierre_sistema CHECK (
    cierre_sistema_codigo IS NULL
    OR (cierre_sistema_codigo IN ('FALLECIMIENTO', 'DIRECCION_EXCEPCIONAL', 'POR_BAJA', 'SUSPENSION') AND estado_codigo = 'CERRADO'));
GO

-- Mismas reglas que en 0139, más el cierre al suspender.
ALTER TRIGGER dbo.TR_ea_transition_guard ON dbo.eventos_asistenciales AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        CROSS APPLY (SELECT CASE WHEN i.estado_codigo = 'CERRADO' AND d.estado_codigo <> 'CERRADO'
                                      AND ((i.cierre_sistema_codigo = 'FALLECIMIENTO'
                                            AND EXISTS (SELECT 1 FROM dbo.bajas_residente b
                                                         WHERE b.residente_id = i.residente_id AND b.centro_id = i.centro_id
                                                           AND b.motivo_codigo = 'FALLECIMIENTO' AND b.transaccion_id = CURRENT_TRANSACTION_ID()))
                                           OR (i.cierre_sistema_codigo = 'DIRECCION_EXCEPCIONAL'
                                               AND EXISTS (SELECT 1 FROM dbo.cierres_excepcionales_direccion c WITH (FORCESEEK)
                                                            WHERE c.evento_id = i.id AND c.transaccion_id = CURRENT_TRANSACTION_ID())
                                               AND EXISTS (SELECT 1 FROM dbo.indicaciones_medicas im WITH (FORCESEEK)
                                                            WHERE im.evento_id = i.id AND im.estado_codigo IN ('PENDIENTE_LECTURA', 'LEIDA'))
                                               AND NOT EXISTS (SELECT 1 FROM dbo.protocolos_urgentes pu WITH (FORCESEEK) WHERE pu.evento_id = i.id)
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))
                                           OR (i.cierre_sistema_codigo = 'POR_BAJA'
                                               AND EXISTS (SELECT 1 FROM dbo.cierres_por_baja c WITH (FORCESEEK)
                                                             JOIN dbo.avisos_baja a ON a.id = c.aviso_baja_id
                                                            WHERE c.evento_id = i.id AND c.transaccion_id = CURRENT_TRANSACTION_ID()
                                                              AND c.cerrado_por_cuenta_id = i.cerrado_por_cuenta_id
                                                              AND a.retirado_en IS NULL AND a.terminado_por_baja_id IS NULL
                                                              AND a.avisado_en > DATEADD(DAY, -30, SYSUTCDATETIME()))
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))
                                           OR (i.cierre_sistema_codigo = 'SUSPENSION'
                                               AND d.estado_codigo NOT IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO')
                                               AND i.comunicacion_familiar_codigo = 'NO_COMUNICAR'
                                               AND EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WITH (FORCESEEK)
                                                            WHERE s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                                                              AND s.transaccion_id = CURRENT_TRANSACTION_ID()
                                                              AND s.iniciada_por_cuenta_id = i.cerrado_por_cuenta_id AND s.iniciada_en = i.cerrado_en)))
                                 THEN 1 ELSE 0 END AS SystemClosure) sc
        WHERE i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR (i.unidad_id <> d.unidad_id
               AND NOT (i.estado_codigo = d.estado_codigo AND d.estado_codigo <> 'CERRADO'
                        AND EXISTS (SELECT 1 FROM dbo.traslados_residente t
                                     WHERE t.residente_id = i.residente_id AND t.centro_id = i.centro_id
                                       AND t.unidad_origen_id = d.unidad_id AND t.unidad_destino_id = i.unidad_id
                                       AND t.transaccion_id = CURRENT_TRANSACTION_ID())))
           OR i.origen_codigo <> d.origen_codigo
           OR ISNULL(i.cierre_id, '00000000-0000-0000-0000-000000000000') <> ISNULL(d.cierre_id, '00000000-0000-0000-0000-000000000000')
           OR ISNULL(i.evento_clinico_id, '00000000-0000-0000-0000-000000000000') <> ISNULL(d.evento_clinico_id, '00000000-0000-0000-0000-000000000000')
           OR i.clasificacion_codigo <> d.clasificacion_codigo OR i.recibido_en <> d.recibido_en
           OR i.revision <> d.revision + 1
           OR (ISNULL(i.cierre_sistema_codigo, '') <> ISNULL(d.cierre_sistema_codigo, '') AND sc.SystemClosure = 0)
           OR (d.valoracion_medica_iniciada_por_cuenta_id IS NOT NULL
               AND (i.valoracion_medica_iniciada_por_cuenta_id <> d.valoracion_medica_iniciada_por_cuenta_id
                    OR i.valoracion_medica_iniciada_en <> d.valoracion_medica_iniciada_en))
           OR NOT (sc.SystemClosure = 1
                   OR (i.unidad_id <> d.unidad_id AND i.estado_codigo = d.estado_codigo)
                   OR (d.estado_codigo IN ('PENDIENTE', 'EN_VALORACION') AND i.estado_codigo = 'EN_VALORACION')
                   OR (d.estado_codigo IN ('EN_VALORACION', 'EN_SEGUIMIENTO')
                       AND i.estado_codigo IN ('EN_SEGUIMIENTO', 'ESCALADO_MEDICINA', 'PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE' AND i.estado_codigo IN ('PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo IN ('ESCALADO_MEDICINA', 'EN_VALORACION_MEDICA') AND i.estado_codigo = 'EN_VALORACION_MEDICA')
                   OR (d.estado_codigo IN ('EN_VALORACION_MEDICA', 'CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO')
                       AND i.estado_codigo IN ('CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO', 'PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE_MEDICO' AND i.estado_codigo IN ('PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))))
        THROW 50310, 'CLINICAL_EVENT_TRANSITION_INVALID', 1;
END;
GO

/* Mismas reglas que en 0056: toda acción sobre un evento avanza su revisión y se frena aquí mientras haya una suspensión abierta; mover la unidad del evento por
   un traslado no cambia nada clínico y se deja pasar. Desde aquí también el cierre que hace la propia suspensión, en su transacción (las demás condiciones de ese
   cierre las comprueba TR_ea_transition_guard). Con ISNULL en las dos comparaciones: una escritura que no cierra no lleva código de cierre y las suspensiones de
   antes de 0142 no tienen transacción, y comparar con NULL dejaría pasar la escritura en vez de pararla. */
ALTER TRIGGER dbo.TR_ea_suspension_guard ON dbo.eventos_asistenciales AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                WHERE i.unidad_id = d.unidad_id
                  AND NOT (ISNULL(i.cierre_sistema_codigo, '') = 'SUSPENSION' AND d.cierre_sistema_codigo IS NULL
                           AND ISNULL(s.transaccion_id, -1) = CURRENT_TRANSACTION_ID()))
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

COMMIT TRANSACTION;
GO
