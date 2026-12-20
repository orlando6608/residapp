/*
 * 0139 — Aviso de baja y cierre «por baja» de un episodio (CJ, 2026-12-17, bajas-ingresos-y-basal-cj 2.1 B y 2.2 B; decisiones de Orlando del
 * 2026-12-20; lectura previa de dpo-residapp del mismo día, borrador).
 *
 * Salvo por fallecimiento, Administración no puede dar de baja a un residente con episodios abiertos, y hasta ahora Enfermería y Medicina no recibían
 * ningún aviso y cerraban esos episodios con la valoración entera. Desde aquí:
 *
 *   - avisos_baja: Administración avisa de que una baja espera a que se cierren los episodios. Sin ninguna columna de texto: tampoco el motivo de la baja,
 *     que Enfermería y Medicina no necesitan (dpo-residapp). Un solo aviso vivo por residente (ni retirado ni terminado). Solo cambia una vez: para
 *     retirarlo (quién y cuándo) o para terminarlo con la baja, que tiene que darse en la misma transacción. No se borra: un cierre por baja lo cita.
 *     Caduca a los 30 días de avisar (Orlando): después sigue vivo para el índice, hasta que se retira o se termina, pero ya no permite cerrar.
 *   - cierres_por_baja: una fila inmutable por episodio cerrado así, con el aviso al que responde (del mismo residente y centro), el motivo (300 caracteres),
 *     el perfil y la cuenta que cerró y la hora. No guarda cuántas indicaciones quedaban abiertas: siguen dentro del episodio.
 *   - eventos_asistenciales.cierre_sistema_codigo admite POR_BAJA. TR_ea_transition_guard solo admite ese cierre desde cualquier estado no cerrado si en la
 *     MISMA transacción se ha guardado la fila de cierres_por_baja de ese episodio, con la misma cuenta que cierra, su aviso está vivo y tiene menos de 30 días,
 *     y el episodio no tiene informe de derivación. Con el residente suspendido lo para TR_ea_suspension_guard, como cualquier cierre. A diferencia del
 *     fallecimiento y del cierre excepcional, la comunicación a la familia la decide quien cierra (Orlando).
 *
 * Que quien avisa sea Administración y quien cierra tenga el episodio en su ámbito y lo lleve su perfil lo comprueba la aplicación dentro de su
 * transacción, como el resto de permisos. El cierre por baja es repetible sin cerrar dos veces, como el normal: operaciones_idempotencia admite su acción
 * (CLINICAL_EVENT_CLOSE_DISCHARGE). Las filas de auditoría (DISCHARGE_NOTICE, DISCHARGE_NOTICE_WITHDRAW y CLINICAL_EVENT_CLOSE_DISCHARGE) no llevan
 * el motivo y no necesitan nada nuevo. Sin datos que mover.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.avisos_baja (
    id                      UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_avb PRIMARY KEY,
    centro_id               UNIQUEIDENTIFIER NOT NULL,
    residente_id            UNIQUEIDENTIFIER NOT NULL,
    avisado_por_cuenta_id   UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_avb_avisado_por REFERENCES dbo.cuentas(id),
    avisado_en              DATETIME2(3) NOT NULL,
    retirado_por_cuenta_id  UNIQUEIDENTIFIER NULL CONSTRAINT FK_avb_retirado_por REFERENCES dbo.cuentas(id),
    retirado_en             DATETIME2(3) NULL,
    terminado_por_baja_id   UNIQUEIDENTIFIER NULL CONSTRAINT FK_avb_baja REFERENCES dbo.bajas_residente(id),
    CONSTRAINT FK_avb_residente FOREIGN KEY (centro_id, residente_id) REFERENCES dbo.residentes (centro_id, id),
    CONSTRAINT CK_avb_retirada CHECK ((retirado_en IS NULL AND retirado_por_cuenta_id IS NULL)
                                      OR (retirado_en IS NOT NULL AND retirado_por_cuenta_id IS NOT NULL AND retirado_en >= avisado_en)),
    CONSTRAINT CK_avb_fin CHECK (retirado_en IS NULL OR terminado_por_baja_id IS NULL)
);
CREATE UNIQUE INDEX UX_avb_ambito ON dbo.avisos_baja (id, residente_id, centro_id);
CREATE UNIQUE INDEX UX_avb_vivo ON dbo.avisos_baja (residente_id) WHERE retirado_en IS NULL AND terminado_por_baja_id IS NULL;
CREATE INDEX IX_avb_centro ON dbo.avisos_baja (centro_id, residente_id, avisado_en);
GO

/* Solo se retira o se termina un aviso vivo, una vez; ningún otro cambio ni borrado. Terminarlo exige la baja de ese residente dada en la misma transacción. */
CREATE TRIGGER dbo.TR_avb_guard ON dbo.avisos_baja INSTEAD OF UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM deleted) RETURN; -- una sentencia que no afecta a ninguna fila
    IF NOT EXISTS (SELECT 1 FROM inserted) -- DELETE
        THROW 51230, 'DISCHARGE_NOTICE_IMMUTABLE', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE d.retirado_en IS NOT NULL OR d.terminado_por_baja_id IS NOT NULL
            OR i.centro_id <> d.centro_id OR i.residente_id <> d.residente_id
            OR i.avisado_por_cuenta_id <> d.avisado_por_cuenta_id OR i.avisado_en <> d.avisado_en
            OR NOT ((i.retirado_en IS NOT NULL AND i.terminado_por_baja_id IS NULL)
                    OR (i.retirado_en IS NULL AND i.terminado_por_baja_id IS NOT NULL
                        AND EXISTS (SELECT 1 FROM dbo.bajas_residente b
                                     WHERE b.id = i.terminado_por_baja_id AND b.residente_id = i.residente_id AND b.centro_id = i.centro_id
                                       AND b.transaccion_id = CURRENT_TRANSACTION_ID()))))
        THROW 51230, 'DISCHARGE_NOTICE_IMMUTABLE', 1;

    UPDATE t SET retirado_por_cuenta_id = i.retirado_por_cuenta_id, retirado_en = i.retirado_en, terminado_por_baja_id = i.terminado_por_baja_id
      FROM dbo.avisos_baja t JOIN inserted i ON i.id = t.id;
END;
GO

CREATE TABLE dbo.cierres_por_baja (
    evento_id              UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_cpb PRIMARY KEY,
    centro_id              UNIQUEIDENTIFIER NOT NULL,
    residente_id           UNIQUEIDENTIFIER NOT NULL,
    aviso_baja_id          UNIQUEIDENTIFIER NOT NULL,
    motivo                 NVARCHAR(300) NOT NULL,
    perfil_codigo          NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NOT NULL,
    cerrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_cpb_cuenta REFERENCES dbo.cuentas(id),
    cerrado_en             DATETIME2(3) NOT NULL,
    transaccion_id         BIGINT NOT NULL CONSTRAINT DF_cpb_transaccion DEFAULT (CURRENT_TRANSACTION_ID()),
    CONSTRAINT FK_cpb_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_cpb_aviso FOREIGN KEY (aviso_baja_id, residente_id, centro_id) REFERENCES dbo.avisos_baja (id, residente_id, centro_id),
    CONSTRAINT CK_cpb_motivo CHECK (LEN(LTRIM(RTRIM(motivo))) > 0),
    CONSTRAINT CK_cpb_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA'))
);
CREATE INDEX IX_cpb_residente ON dbo.cierres_por_baja (centro_id, residente_id, cerrado_en);
CREATE INDEX IX_cpb_aviso ON dbo.cierres_por_baja (aviso_baja_id);
GO

CREATE TRIGGER dbo.TR_cpb_immutable ON dbo.cierres_por_baja INSTEAD OF UPDATE, DELETE AS
    THROW 51231, 'DISCHARGE_CLOSURE_IMMUTABLE', 1;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.avisos_baja,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.avisos_baja AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.avisos_baja AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.cierres_por_baja,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.cierres_por_baja AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.cierres_por_baja AFTER UPDATE;
GO

GRANT INSERT ON dbo.avisos_baja TO residapp_aplicacion;
GRANT UPDATE (retirado_por_cuenta_id, retirado_en, terminado_por_baja_id) ON dbo.avisos_baja TO residapp_aplicacion;
DENY UPDATE (id, centro_id, residente_id, avisado_por_cuenta_id, avisado_en) ON dbo.avisos_baja TO residapp_aplicacion;
DENY DELETE ON dbo.avisos_baja TO residapp_aplicacion;
GRANT INSERT ON dbo.cierres_por_baja TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.cierres_por_baja TO residapp_aplicacion;
GO

ALTER TABLE dbo.operaciones_idempotencia DROP CONSTRAINT CK_idem_action;
ALTER TABLE dbo.operaciones_idempotencia ADD CONSTRAINT CK_idem_action
    CHECK (accion_codigo IN (
        'RESIDENT_CREATE', 'BASELINE_SIGN', 'CLINICAL_DETAIL_READ',
        'DAILY_CLOSURE_NO_CHANGE', 'DAILY_CLOSURE_NOT_ASSESSABLE', 'DAILY_CLOSURE_CHANGE_REPORTED',
        'BASELINE_DRAFT_CREATE', 'CLINICAL_EVENT_REGISTER', 'CLINICAL_EVENT_CLOSE', 'REFERRAL_REPORT_SIGN',
        'CLINICAL_EVENT_CLOSE_DISCHARGE'));
GO

ALTER TABLE dbo.eventos_asistenciales DROP CONSTRAINT CK_ea_cierre_sistema;
ALTER TABLE dbo.eventos_asistenciales ADD CONSTRAINT CK_ea_cierre_sistema CHECK (
    cierre_sistema_codigo IS NULL
    OR (cierre_sistema_codigo IN ('FALLECIMIENTO', 'DIRECCION_EXCEPCIONAL', 'POR_BAJA') AND estado_codigo = 'CERRADO'));
GO

-- Mismas reglas que en 0079, más el cierre por baja.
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
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id)))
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

COMMIT TRANSACTION;
GO
