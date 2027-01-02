/*
 * 0147 — Vuelta de Urgencias en el mismo episodio (CJ, 2026-12-30, vuelta-de-urgencias-cj 1.1 a 1.3, 2.1 y 2.3; plan y tablas aprobados por Orlando el 2027-01-02:
 * docs/tareas/alta-prioridad/pendientes-vuelta-de-urgencias.md; lectura previa de dpo-residapp del mismo día, borrador:
 * docs/privacidad/vuelta-de-urgencias-lectura-dpo.md).
 *
 * Hasta ahora, firmado el informe de derivación, el episodio solo podía cerrarse. Desde aquí, si el residente vuelve, se registra la vuelta y el episodio sigue:
 *
 *   - vueltas_urgencias: el registro de la vuelta (hora de llegada, qué hay del informe del hospital, su resumen en cuatro apartados y dónde está el original).
 *   - vueltas_urgencias_valoraciones: las valoraciones breves de la vuelta, aparte de la valoración anterior, que ya no se toca.
 *   - vueltas_urgencias_pendientes: lo que falta por conseguir, con el perfil al que le toca (nunca una persona) y para cuándo.
 *   - vueltas_urgencias_pendientes_resueltos: cómo terminó cada pendiente, o que se anuló.
 *
 * Nada se cambia ni se borra. Una corrección o una anulación es otra fila de la misma cadena (registro_id, numero) y la aplicación calcula cuál vale: la última, si
 * no es una ANULACION. Una fila de anulación no lleva texto. Con RESIDENTE_EQUIVOCADO la aplicación deja de leer el texto de toda la cadena (dpo-residapp,
 * apartado 5) y se puede anotar también con el episodio cerrado, con el residente suspendido o sobre algo que ya se anuló por otro motivo, porque es un dato de
 * otra persona; todo lo demás, no. De un pendiente caben una resolución y una anulación, para poder anular el que ya se resolvió, y después esa otra.
 *
 * Las cuatro cuelgan del episodio (con su residente y su centro) y del informe de derivación, no unas de otras: si se anula la vuelta porque todavía no había
 * llegado, una valoración que sí valga no se pierde.
 *
 * TR_ea_transition_guard parte de su última versión (0142), con estos cambios:
 *   - Del protocolo urgente se sale a la valoración del perfil que lo llevaba, solo con el registro de la vuelta guardado en la MISMA transacción.
 *   - Con el informe firmado, a un protocolo urgente solo se vuelve con la anulación de la vuelta guardada en la misma transacción. Sin informe, como hasta ahora.
 *   - Un episodio escalado que viene de una derivación avanza de revisión sin cambiar de estado: ahí también se anotan llamadas, valoraciones y pendientes.
 *   - La suspensión no cierra un episodio que viene de una derivación, tampoco después de la vuelta: lo termina una persona (Orlando, 2027-01-02).
 *
 * Auditoría: una fila sin texto por escritura, en la misma transacción; no necesita nada nuevo aquí. Sin datos que mover.
 *
 * Expurgo: resoluciones, pendientes, valoraciones y vueltas se borran antes que el informe y el episodio (docs/privacidad/expurgo-y-supresion.md).
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.vueltas_urgencias (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_vu PRIMARY KEY,
    registro_id               UNIQUEIDENTIFIER NOT NULL,
    numero                    INT              NOT NULL,
    accion_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo             NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    evento_id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vu_informe REFERENCES dbo.informes_derivacion (evento_id),
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    llegada_en                DATETIME2(3)     NULL,
    informe_codigo            NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    que_hacer                 NVARCHAR(2000)   NULL,
    cambios_tratamiento       NVARCHAR(2000)   NULL,
    controles_citas           NVARCHAR(2000)   NULL,
    volver_a_consultar        NVARCHAR(2000)   NULL,
    ubicacion_informe         NVARCHAR(200)    NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vu_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    transaccion_id            BIGINT           NOT NULL CONSTRAINT DF_vu_transaccion DEFAULT (CURRENT_TRANSACTION_ID()),
    CONSTRAINT UQ_vu_cadena UNIQUE (registro_id, numero),
    CONSTRAINT UQ_vu_evento UNIQUE (id, evento_id),
    CONSTRAINT FK_vu_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vu_registro FOREIGN KEY (registro_id, evento_id) REFERENCES dbo.vueltas_urgencias (id, evento_id),
    CONSTRAINT CK_vu_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_vu_accion CHECK (
        (accion_codigo = 'REGISTRO' AND registro_id = id AND numero = 1 AND motivo_codigo IS NULL)
        OR (accion_codigo = 'CORRECCION' AND registro_id <> id AND numero > 1 AND motivo_codigo IS NOT NULL AND motivo_codigo = 'DATO_MAL_ANOTADO')
        OR (accion_codigo = 'ANULACION' AND registro_id <> id AND numero > 1 AND motivo_codigo IS NOT NULL
            AND motivo_codigo IN ('RESIDENTE_EQUIVOCADO', 'TODAVIA_NO_HABIA_VUELTO'))),
    CONSTRAINT CK_vu_contenido CHECK (
        (accion_codigo = 'ANULACION' AND llegada_en IS NULL AND informe_codigo IS NULL AND que_hacer IS NULL AND cambios_tratamiento IS NULL
            AND controles_citas IS NULL AND volver_a_consultar IS NULL AND ubicacion_informe IS NULL)
        OR (accion_codigo <> 'ANULACION' AND llegada_en IS NOT NULL AND informe_codigo IS NOT NULL)),
    CONSTRAINT CK_vu_informe CHECK (informe_codigo IN ('CON_INFORME', 'SIN_INFORME', 'INCOMPLETO_O_ILEGIBLE', 'SIN_NUEVAS_INDICACIONES')),
    CONSTRAINT CK_vu_resumen CHECK (ISNULL(informe_codigo, '') <> 'CON_INFORME' OR COALESCE(que_hacer, cambios_tratamiento, controles_citas, volver_a_consultar) IS NOT NULL),
    CONSTRAINT CK_vu_textos CHECK (
        (que_hacer IS NULL OR LEN(LTRIM(RTRIM(que_hacer))) > 0)
        AND (cambios_tratamiento IS NULL OR LEN(LTRIM(RTRIM(cambios_tratamiento))) > 0)
        AND (controles_citas IS NULL OR LEN(LTRIM(RTRIM(controles_citas))) > 0)
        AND (volver_a_consultar IS NULL OR LEN(LTRIM(RTRIM(volver_a_consultar))) > 0)
        AND (ubicacion_informe IS NULL OR LEN(LTRIM(RTRIM(ubicacion_informe))) > 0)),
    CONSTRAINT CK_vu_no_futuro CHECK (llegada_en <= DATEADD(MINUTE, 5, registrado_en))
);
CREATE INDEX IX_vu_evento ON dbo.vueltas_urgencias (evento_id, accion_codigo);
CREATE INDEX IX_vu_centro ON dbo.vueltas_urgencias (centro_id, residente_id);
GO

CREATE TABLE dbo.vueltas_urgencias_valoraciones (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_vuv PRIMARY KEY,
    registro_id               UNIQUEIDENTIFIER NOT NULL,
    numero                    INT              NOT NULL,
    accion_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo             NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    evento_id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vuv_informe REFERENCES dbo.informes_derivacion (evento_id),
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    estado_habitual           NVARCHAR(1000)   NULL,
    cambios                   NVARCHAR(1000)   NULL,
    vigilancia                NVARCHAR(1000)   NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vuv_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    CONSTRAINT UQ_vuv_cadena UNIQUE (registro_id, numero),
    CONSTRAINT UQ_vuv_evento UNIQUE (id, evento_id),
    CONSTRAINT FK_vuv_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_vuv_registro FOREIGN KEY (registro_id, evento_id) REFERENCES dbo.vueltas_urgencias_valoraciones (id, evento_id),
    CONSTRAINT CK_vuv_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_vuv_accion CHECK (
        (accion_codigo = 'REGISTRO' AND registro_id = id AND numero = 1 AND motivo_codigo IS NULL)
        OR (accion_codigo = 'CORRECCION' AND registro_id <> id AND numero > 1 AND motivo_codigo IS NOT NULL AND motivo_codigo = 'DATO_MAL_ANOTADO')
        OR (accion_codigo = 'ANULACION' AND registro_id <> id AND numero > 1 AND motivo_codigo IS NOT NULL
            AND motivo_codigo IN ('RESIDENTE_EQUIVOCADO', 'TODAVIA_NO_HABIA_VUELTO'))),
    CONSTRAINT CK_vuv_contenido CHECK (
        (accion_codigo = 'ANULACION' AND estado_habitual IS NULL AND cambios IS NULL AND vigilancia IS NULL)
        OR (accion_codigo <> 'ANULACION' AND COALESCE(estado_habitual, cambios, vigilancia) IS NOT NULL)),
    CONSTRAINT CK_vuv_textos CHECK (
        (estado_habitual IS NULL OR LEN(LTRIM(RTRIM(estado_habitual))) > 0)
        AND (cambios IS NULL OR LEN(LTRIM(RTRIM(cambios))) > 0)
        AND (vigilancia IS NULL OR LEN(LTRIM(RTRIM(vigilancia))) > 0))
);
CREATE INDEX IX_vuv_evento ON dbo.vueltas_urgencias_valoraciones (evento_id, registrado_en);
CREATE INDEX IX_vuv_centro ON dbo.vueltas_urgencias_valoraciones (centro_id, residente_id);
GO

CREATE TABLE dbo.vueltas_urgencias_pendientes (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_vup PRIMARY KEY,
    evento_id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vup_informe REFERENCES dbo.informes_derivacion (evento_id),
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    que_falta                 NVARCHAR(500)    NOT NULL,
    perfil_responsable_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fecha_prevista            DATE             NOT NULL,
    hora_prevista             TIME(0)          NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vup_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    CONSTRAINT UQ_vup_evento UNIQUE (id, evento_id, residente_id, centro_id),
    CONSTRAINT FK_vup_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_vup_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_vup_responsable CHECK (perfil_responsable_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_vup_que_falta CHECK (LEN(LTRIM(RTRIM(que_falta))) > 0)
);
CREATE INDEX IX_vup_evento ON dbo.vueltas_urgencias_pendientes (evento_id);
CREATE INDEX IX_vup_centro ON dbo.vueltas_urgencias_pendientes (centro_id, perfil_responsable_codigo, fecha_prevista);
GO

CREATE TABLE dbo.vueltas_urgencias_pendientes_resueltos (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_vupr PRIMARY KEY,
    pendiente_id              UNIQUEIDENTIFIER NOT NULL,
    evento_id                 UNIQUEIDENTIFIER NOT NULL,
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    resultado_codigo          NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    motivo_codigo             NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    nota                      NVARCHAR(500)    NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_vupr_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    CONSTRAINT FK_vupr_pendiente FOREIGN KEY (pendiente_id, evento_id, residente_id, centro_id)
        REFERENCES dbo.vueltas_urgencias_pendientes (id, evento_id, residente_id, centro_id),
    CONSTRAINT CK_vupr_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_vupr_resultado CHECK (
        (resultado_codigo = 'CONSEGUIDO' AND motivo_codigo IS NULL AND (nota IS NULL OR LEN(LTRIM(RTRIM(nota))) > 0))
        OR (resultado_codigo = 'NO_CONSEGUIDO' AND motivo_codigo IS NULL AND LEN(LTRIM(RTRIM(ISNULL(nota, '')))) > 0)
        OR (resultado_codigo = 'ANULADO' AND nota IS NULL AND motivo_codigo IS NOT NULL
            AND motivo_codigo IN ('DATO_MAL_ANOTADO', 'RESIDENTE_EQUIVOCADO', 'TODAVIA_NO_HABIA_VUELTO')))
);
CREATE UNIQUE INDEX UX_vupr_resuelto ON dbo.vueltas_urgencias_pendientes_resueltos (pendiente_id) WHERE resultado_codigo <> 'ANULADO';
CREATE UNIQUE INDEX UX_vupr_anulado ON dbo.vueltas_urgencias_pendientes_resueltos (pendiente_id, motivo_codigo) WHERE resultado_codigo = 'ANULADO';
CREATE INDEX IX_vupr_evento ON dbo.vueltas_urgencias_pendientes_resueltos (evento_id);
CREATE INDEX IX_vupr_centro ON dbo.vueltas_urgencias_pendientes_resueltos (centro_id, residente_id);
GO

/* Una sola vuelta vigente por episodio; cada corrección o anulación sigue a la anterior y después de una anulación solo cabe la de residente equivocado. La
   llegada no es anterior a la firma del informe (se compara por minutos, que es como se escribe). Con el episodio cerrado o el residente suspendido, tampoco cabe
   otra cosa que anular por residente equivocado. */
CREATE TRIGGER dbo.TR_vu_guard ON dbo.vueltas_urgencias AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
          JOIN dbo.informes_derivacion rd WITH (FORCESEEK) ON rd.evento_id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR DATEADD(MINUTE, 1, i.llegada_en) <= rd.firmado_en
            OR (i.accion_codigo <> 'REGISTRO'
                AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias a
                                 WHERE a.registro_id = i.registro_id AND a.numero = i.numero - 1
                                   AND (a.accion_codigo <> 'ANULACION' OR (i.motivo_codigo = 'RESIDENTE_EQUIVOCADO' AND a.motivo_codigo <> 'RESIDENTE_EQUIVOCADO'))))
            OR (i.accion_codigo = 'REGISTRO'
                AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias a
                             WHERE a.evento_id = i.evento_id AND a.accion_codigo = 'REGISTRO' AND a.id <> i.id
                               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = a.id AND x.accion_codigo = 'ANULACION'))))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO

/* La misma cadena; una valoración solo la corrige quien la escribió (Orlando, 2027-01-02). */
CREATE TRIGGER dbo.TR_vuv_guard ON dbo.vueltas_urgencias_valoraciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR (i.accion_codigo <> 'REGISTRO'
                AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_valoraciones a
                                 WHERE a.registro_id = i.registro_id AND a.numero = i.numero - 1
                                   AND (a.accion_codigo <> 'ANULACION' OR (i.motivo_codigo = 'RESIDENTE_EQUIVOCADO' AND a.motivo_codigo <> 'RESIDENTE_EQUIVOCADO'))
                                   AND (i.accion_codigo = 'ANULACION' OR a.registrado_por_cuenta_id = i.registrado_por_cuenta_id))))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_vup_guard ON dbo.vueltas_urgencias_pendientes AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id WHERE ea.estado_codigo = 'CERRADO')
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO

/* Un pendiente anulado ya no se resuelve ni se anula otra vez, salvo por residente equivocado. */
CREATE TRIGGER dbo.TR_vupr_guard ON dbo.vueltas_urgencias_pendientes_resueltos AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE (ea.estado_codigo = 'CERRADO' AND ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO')
            OR (ISNULL(i.motivo_codigo, '') <> 'RESIDENTE_EQUIVOCADO'
                AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias_pendientes_resueltos a
                             WHERE a.pendiente_id = i.pendiente_id AND a.resultado_codigo = 'ANULADO' AND a.id <> i.id)))
        THROW 51270, 'EMERGENCY_RETURN_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_vu_immutable ON dbo.vueltas_urgencias INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_vuv_immutable ON dbo.vueltas_urgencias_valoraciones INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_vup_immutable ON dbo.vueltas_urgencias_pendientes INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_vupr_immutable ON dbo.vueltas_urgencias_pendientes_resueltos INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO

-- Mismas reglas que en 0142, más la vuelta de Urgencias y su anulación.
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
                                               AND NOT EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id)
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
           OR (i.estado_codigo IN ('PROTOCOLO_URGENTE', 'PROTOCOLO_URGENTE_MEDICO') AND i.estado_codigo <> d.estado_codigo
               AND EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id)
               AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu WITH (FORCESEEK)
                                WHERE vu.evento_id = i.id AND vu.accion_codigo = 'ANULACION' AND vu.transaccion_id = CURRENT_TRANSACTION_ID()))
           OR NOT (sc.SystemClosure = 1
                   OR (i.unidad_id <> d.unidad_id AND i.estado_codigo = d.estado_codigo)
                   OR (d.estado_codigo IN ('PENDIENTE', 'EN_VALORACION') AND i.estado_codigo = 'EN_VALORACION')
                   OR (d.estado_codigo IN ('EN_VALORACION', 'EN_SEGUIMIENTO')
                       AND i.estado_codigo IN ('EN_SEGUIMIENTO', 'ESCALADO_MEDICINA', 'PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE' AND i.estado_codigo IN ('PROTOCOLO_URGENTE', 'CERRADO'))
                   OR (d.estado_codigo IN ('ESCALADO_MEDICINA', 'EN_VALORACION_MEDICA') AND i.estado_codigo = 'EN_VALORACION_MEDICA')
                   OR (d.estado_codigo IN ('EN_VALORACION_MEDICA', 'CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO')
                       AND i.estado_codigo IN ('CON_INDICACION_PENDIENTE', 'EN_SEGUIMIENTO_MEDICO', 'PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))
                   OR (d.estado_codigo = 'PROTOCOLO_URGENTE_MEDICO' AND i.estado_codigo IN ('PROTOCOLO_URGENTE_MEDICO', 'CERRADO'))
                   OR (((d.estado_codigo = 'PROTOCOLO_URGENTE' AND i.estado_codigo = 'EN_VALORACION')
                        OR (d.estado_codigo = 'PROTOCOLO_URGENTE_MEDICO' AND i.estado_codigo = 'EN_VALORACION_MEDICA'))
                       AND EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu WITH (FORCESEEK)
                                    WHERE vu.evento_id = i.id AND vu.accion_codigo = 'REGISTRO' AND vu.transaccion_id = CURRENT_TRANSACTION_ID()))
                   OR (d.estado_codigo = 'ESCALADO_MEDICINA' AND i.estado_codigo = 'ESCALADO_MEDICINA'
                       AND EXISTS (SELECT 1 FROM dbo.informes_derivacion rd WITH (FORCESEEK) WHERE rd.evento_id = i.id))))
        THROW 50310, 'CLINICAL_EVENT_TRANSITION_INVALID', 1;
END;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_valoraciones,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_valoraciones AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_valoraciones AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes_resueltos,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes_resueltos AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.vueltas_urgencias_pendientes_resueltos AFTER UPDATE;
GO

GRANT INSERT ON dbo.vueltas_urgencias TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.vueltas_urgencias TO residapp_aplicacion;
GRANT INSERT ON dbo.vueltas_urgencias_valoraciones TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.vueltas_urgencias_valoraciones TO residapp_aplicacion;
GRANT INSERT ON dbo.vueltas_urgencias_pendientes TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.vueltas_urgencias_pendientes TO residapp_aplicacion;
GRANT INSERT ON dbo.vueltas_urgencias_pendientes_resueltos TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.vueltas_urgencias_pendientes_resueltos TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
