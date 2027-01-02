/*
 * 0149 — Vuelta de Urgencias, entrega 2 (CJ, 2026-12-30, vuelta-de-urgencias-cj 2.2 y 2.4; plan y tablas aprobados por Orlando el 2027-01-02:
 * docs/tareas/alta-prioridad/pendientes-vuelta-de-urgencias.md; lectura previa de dpo-residapp del mismo día, borrador:
 * docs/privacidad/vuelta-de-urgencias-lectura-dpo.md, apartado 11).
 *
 *   - indicaciones_hospital: la marca «Realizada en el hospital» de una indicación de Medicina que se hizo allí, y su anulación. Dentro, la indicación sigue siendo
 *     REALIZADA: las listas, el freno al cierre, los plazos y los indicadores no cambian. Sin texto libre: fuente de una lista y, si se sabe, el día de la prueba.
 *   - episodios_enlazados: el episodio que se registra por otra urgencia después de la vuelta, con el anterior. Ninguno se cierra ni se copia por el otro.
 *
 * Nada se cambia ni se borra. En la marca, las filas impares son el registro y las pares su anulación; vale la última. Solo Enfermería la registra. La anula también
 * quien anula la vuelta de Urgencias entera, que puede ser Medicina.
 *
 * Anular la marca con el episodio abierto devuelve la indicación a LEIDA, para que nadie la dé por hecha: es el único paso nuevo de TR_im_guard (última versión:
 * 0106), y solo vale con la anulación guardada en la MISMA transacción y si lo que la dio por hecha fue esa marca. Con el episodio cerrado solo se añade la fila: no se
 * reabre ni queda nada pendiente, y la pantalla deja de decir que se hizo (dpo-residapp, condiciones 20 y 21). Por eso la anulación también vale con el residente
 * suspendido: corrige lo que se lee, no atiende a nadie.
 *
 * El enlace no se anula: dice desde qué episodio se registró el nuevo, y eso es cierto aunque después resulten no tener relación.
 *
 * Auditoría: una fila sin texto por escritura, en la misma transacción; no necesita nada nuevo aquí. Sin datos que mover.
 *
 * Expurgo: las marcas se borran antes que las indicaciones, y el enlace antes que cualquiera de sus dos episodios (docs/privacidad/expurgo-y-supresion.md).
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

-- Para que la marca lleve el episodio, el residente y el centro de su indicación, y no otros.
CREATE UNIQUE INDEX UX_im_episodio ON dbo.indicaciones_medicas (id, evento_id, residente_id, centro_id);
GO

CREATE TABLE dbo.indicaciones_hospital (
    id                        UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ih PRIMARY KEY,
    indicacion_id             UNIQUEIDENTIFIER NOT NULL,
    numero                    INT              NOT NULL,
    accion_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    fuente_codigo             NVARCHAR(32) COLLATE Latin1_General_100_BIN2 NULL,
    fecha_prueba              DATE             NULL,
    evento_id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ih_informe REFERENCES dbo.informes_derivacion (evento_id),
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ih_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    transaccion_id            BIGINT           NOT NULL CONSTRAINT DF_ih_transaccion DEFAULT (CURRENT_TRANSACTION_ID()),
    CONSTRAINT UQ_ih_cadena UNIQUE (indicacion_id, numero),
    CONSTRAINT FK_ih_indicacion FOREIGN KEY (indicacion_id, evento_id, residente_id, centro_id)
        REFERENCES dbo.indicaciones_medicas (id, evento_id, residente_id, centro_id),
    CONSTRAINT CK_ih_numero CHECK (numero >= 1),
    CONSTRAINT CK_ih_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA')),
    CONSTRAINT CK_ih_accion CHECK (
        (accion_codigo = 'REGISTRO' AND numero % 2 = 1 AND perfil_codigo = 'ENFERMERIA' AND fuente_codigo IS NOT NULL
            AND fuente_codigo IN ('INFORME_DEL_HOSPITAL', 'LLAMADA_AL_HOSPITAL', 'OTRA'))
        OR (accion_codigo = 'ANULACION' AND numero % 2 = 0 AND fuente_codigo IS NULL AND fecha_prueba IS NULL))
);
CREATE INDEX IX_ih_evento ON dbo.indicaciones_hospital (evento_id);
CREATE INDEX IX_ih_centro ON dbo.indicaciones_hospital (centro_id, residente_id);
GO

CREATE TABLE dbo.episodios_enlazados (
    evento_id                 UNIQUEIDENTIFIER NOT NULL CONSTRAINT PK_ee PRIMARY KEY,
    evento_anterior_id        UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ee_informe REFERENCES dbo.informes_derivacion (evento_id),
    residente_id              UNIQUEIDENTIFIER NOT NULL,
    centro_id                 UNIQUEIDENTIFIER NOT NULL,
    perfil_codigo             NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL,
    registrado_por_cuenta_id  UNIQUEIDENTIFIER NOT NULL CONSTRAINT FK_ee_registrado_por REFERENCES dbo.cuentas (id),
    registrado_en             DATETIME2(3)     NOT NULL,
    CONSTRAINT FK_ee_evento FOREIGN KEY (evento_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT FK_ee_anterior FOREIGN KEY (evento_anterior_id, residente_id, centro_id) REFERENCES dbo.eventos_asistenciales (id, residente_id, centro_id),
    CONSTRAINT CK_ee_distintos CHECK (evento_id <> evento_anterior_id),
    CONSTRAINT CK_ee_perfil CHECK (perfil_codigo IN ('ENFERMERIA', 'MEDICINA'))
);
CREATE INDEX IX_ee_anterior ON dbo.episodios_enlazados (evento_anterior_id);
CREATE INDEX IX_ee_centro ON dbo.episodios_enlazados (centro_id, residente_id);
GO

/* Registrar: con una vuelta vigente, el episodio abierto, la indicación emitida antes de firmar el informe y dada por hecha por esta misma marca (misma cuenta y misma
   hora). El día de la prueba va del de la derivación al de la llegada; la aplicación lo mira con la hora del centro y aquí se deja un día de margen, porque estas horas
   están en UTC. Anular: solo la marca que está vigente, y mientras siga siendo ella la que dio por hecha la indicación. */
CREATE TRIGGER dbo.TR_ih_guard ON dbo.indicaciones_hospital AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
               WHERE i.accion_codigo = 'REGISTRO')
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.indicaciones_medicas im ON im.id = i.indicacion_id
          JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
          JOIN dbo.informes_derivacion rd WITH (FORCESEEK) ON rd.evento_id = i.evento_id
         OUTER APPLY (SELECT TOP (1) vu.llegada_en FROM dbo.vueltas_urgencias vu
                       WHERE vu.evento_id = i.evento_id
                         AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = vu.registro_id AND x.accion_codigo = 'ANULACION')
                       ORDER BY vu.numero DESC) live
         WHERE im.estado_codigo <> 'REALIZADA'
            OR (i.numero > 1 AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital a WHERE a.indicacion_id = i.indicacion_id AND a.numero = i.numero - 1))
            OR (i.accion_codigo = 'REGISTRO'
                AND (ea.estado_codigo = 'CERRADO' OR live.llegada_en IS NULL OR im.emitida_en >= rd.firmado_en
                     OR im.resuelta_en <> i.registrado_en OR im.resuelta_por_cuenta_id <> i.registrado_por_cuenta_id
                     OR i.fecha_prueba < DATEADD(DAY, -1, CAST(rd.firmado_en AS DATE)) OR i.fecha_prueba > DATEADD(DAY, 1, CAST(live.llegada_en AS DATE))))
            OR (i.accion_codigo = 'ANULACION'
                AND NOT EXISTS (SELECT 1 FROM dbo.indicaciones_hospital m
                                 WHERE m.indicacion_id = i.indicacion_id AND m.numero = i.numero - 1 AND m.registrado_en = im.resuelta_en)))
        THROW 51290, 'HOSPITAL_MARK_NOT_APPLICABLE', 1;
END;
GO

/* El enlace nace con el episodio nuevo, desde uno que tiene una vuelta vigente. */
CREATE TRIGGER dbo.TR_ee_guard ON dbo.episodios_enlazados AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;

    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.eventos_asistenciales ea ON ea.id = i.evento_id
         WHERE ea.recibido_en <> i.registrado_en
            OR NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias vu
                            WHERE vu.evento_id = i.evento_anterior_id AND vu.accion_codigo = 'REGISTRO'
                              AND NOT EXISTS (SELECT 1 FROM dbo.vueltas_urgencias x WHERE x.registro_id = vu.id AND x.accion_codigo = 'ANULACION')))
        THROW 51291, 'LINKED_EVENT_NOT_APPLICABLE', 1;
END;
GO

CREATE TRIGGER dbo.TR_ih_immutable ON dbo.indicaciones_hospital INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO
CREATE TRIGGER dbo.TR_ee_immutable ON dbo.episodios_enlazados INSTEAD OF UPDATE, DELETE AS
    THROW 51271, 'EMERGENCY_RETURN_IMMUTABLE', 1;
GO

-- Igual que en 0106, más la vuelta a LEIDA al anular la marca del hospital con el episodio abierto.
ALTER TRIGGER dbo.TR_im_guard ON dbo.indicaciones_medicas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM deleted d JOIN inserted i ON i.id = d.id
        WHERE i.evento_id <> d.evento_id OR i.residente_id <> d.residente_id OR i.centro_id <> d.centro_id
           OR i.texto <> d.texto OR ISNULL(i.fecha_prevista, '19000101') <> ISNULL(d.fecha_prevista, '19000101')
           OR (i.hora_prevista IS NULL AND d.hora_prevista IS NOT NULL) OR (i.hora_prevista IS NOT NULL AND d.hora_prevista IS NULL)
           OR i.hora_prevista <> d.hora_prevista
           OR ISNULL(i.criterio, N'') <> ISNULL(d.criterio, N'') OR ISNULL(i.informacion_adicional, N'') <> ISNULL(d.informacion_adicional, N'')
           OR i.emitida_por_cuenta_id <> d.emitida_por_cuenta_id OR i.emitida_en <> d.emitida_en
           OR i.revision <> d.revision + 1
           OR (d.leida_por_cuenta_id IS NOT NULL AND (i.leida_por_cuenta_id <> d.leida_por_cuenta_id OR i.leida_en <> d.leida_en))
           OR NOT ((d.estado_codigo = 'PENDIENTE_LECTURA' AND i.estado_codigo = 'LEIDA')
                   OR (d.estado_codigo = 'LEIDA' AND i.estado_codigo IN ('REALIZADA', 'NO_REALIZADA'))
                   OR (d.estado_codigo = 'REALIZADA' AND i.estado_codigo = 'LEIDA'
                       AND EXISTS (SELECT 1 FROM dbo.indicaciones_hospital a
                                     JOIN dbo.indicaciones_hospital m ON m.indicacion_id = a.indicacion_id AND m.numero = a.numero - 1
                                     JOIN dbo.eventos_asistenciales ea ON ea.id = a.evento_id
                                    WHERE a.indicacion_id = i.id AND a.accion_codigo = 'ANULACION' AND a.transaccion_id = CURRENT_TRANSACTION_ID()
                                      AND m.registrado_en = d.resuelta_en AND ea.estado_codigo <> 'CERRADO'))))
        THROW 50333, 'MEDICAL_INDICATION_TRANSITION_INVALID', 1;
END;
GO

ALTER SECURITY POLICY seg.pol_centro
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.indicaciones_hospital,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.indicaciones_hospital AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.indicaciones_hospital AFTER UPDATE,
    ADD FILTER PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.episodios_enlazados,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.episodios_enlazados AFTER INSERT,
    ADD BLOCK PREDICATE seg.fn_centro_del_ambito(centro_id) ON dbo.episodios_enlazados AFTER UPDATE;
GO

GRANT INSERT ON dbo.indicaciones_hospital TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.indicaciones_hospital TO residapp_aplicacion;
GRANT INSERT ON dbo.episodios_enlazados TO residapp_aplicacion;
DENY UPDATE, DELETE ON dbo.episodios_enlazados TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
