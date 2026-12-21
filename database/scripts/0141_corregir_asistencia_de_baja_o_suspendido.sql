/*
 * 0141 — Administración puede corregir la asistencia ya anotada de quien está de baja, suspendido o en un centro que ya no ofrece Centro de Día (Orlando, 2026-12-21; lectura de dpo-residapp del
 * mismo día, docs/privacidad/correccion-asistencia-baja-suspension-lectura-dpo.md). Hasta ahora la base rechazaba cualquier fila de esas personas, también la que rectifica un error, y nadie
 * podía atender esa petición (derecho de rectificación).
 *
 * Solo corregir lo que ya existe:
 *   - una marca con versión anterior (nunca la primera de un día), sin nota: Administración no lee las notas, así que la fila que firma no la lleva. «Otro motivo» puede volver a anotarlo sobre el
 *     «Otro motivo» de otro perfil aunque ya no llevara nota (lo demás idéntico se sigue rechazando): si no, el rechazo le diría qué días la tenían;
 *   - anular o acortar una ausencia.
 * Sigue rechazado para esas personas todo lo nuevo (primera marca, pauta, ausencia, restricción de entrega y «cómo vuelve») y cualquier fila de otro perfil. Con la persona activa, sin suspender y
 * en un centro con el servicio, Administración sigue sin poder tocar una marca (error 51232). Retirar una restricción de entrega ya se admitía sin condiciones desde el 0131.
 *
 * Las tablas siguen siendo de solo añadir: la versión anterior queda. Por qué se corrige va en la auditoría (proposito_codigo), no en estas tablas. Sin tablas, columnas, datos ni permisos nuevos.
 * El resto de las dos reglas es, palabra por palabra, el del 0127.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

-- Administración firma una marca solo para corregir otra anterior, y sin nota.
ALTER TABLE dbo.asistencia_dia DROP CONSTRAINT CK_asd_perfil;
ALTER TABLE dbo.asistencia_dia ADD CONSTRAINT CK_asd_perfil CHECK (
    anotado_por_perfil IN ('AUXILIAR', 'ENFERMERIA', 'MEDICINA')
    OR (anotado_por_perfil = 'ADMINISTRACION' AND numero > 1 AND nota IS NULL));
GO

-- La marca de un día (también su rectificación) exige que la persona estuviera ese día en una unidad de Centro de Día. Se conserva «no anterior al día en que se creó la ficha» (condición 3a.3).
CREATE OR ALTER TRIGGER dbo.TR_asd_reglas ON dbo.asistencia_dia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.anotado_por_perfil <> N'ADMINISTRACION'
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.anotado_por_perfil <> N'ADMINISTRACION'
           AND (r.estado <> N'ACTIVE'
                OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    -- Administración solo corrige donde nadie más puede: con la persona activa, sin suspender y en un centro con el servicio, la marca la corrigen Auxiliar, Enfermería o Medicina, como siempre.
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.anotado_por_perfil = N'ADMINISTRACION' AND r.estado = N'ACTIVE'
           AND NOT EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)
           AND EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51232, 'ASSISTANCE_RECTIFICATION_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE i.fecha > CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE)
            OR i.fecha < CAST(CAST(r.creado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE))
        THROW 51154, 'ASSISTANCE_DATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.inicio <= i.fecha AND (e.fin IS NULL OR e.fin >= i.fecha)))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    -- Una versión igual que la anterior no se admite, salvo el «Otro motivo» de Administración sobre el de otro perfil: rechazarla le diría que aquel no llevaba nota.
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_dia previous WITH (FORCESEEK (UX_asd_numero (centro_id, residente_id, fecha, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.fecha = i.fecha AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.estado_codigo = i.estado_codigo AND ISNULL(previous.causa_codigo, N'') = ISNULL(i.causa_codigo, N'') AND ISNULL(previous.nota, N'') = ISNULL(i.nota, N'')
                AND NOT (i.anotado_por_perfil = N'ADMINISTRACION' AND previous.anotado_por_perfil <> N'ADMINISTRACION' AND ISNULL(i.causa_codigo, N'') = N'OTRO'))))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

-- Una ausencia nueva exige que la persona esté AHORA en una unidad de Centro de Día y no empieza antes de su etapa de día actual; anularla o acortarla, no (ADR 0020, punto 14: rectificar sigue
-- siendo posible tras el traslado). Como la pauta, la de una etapa anterior no vale en la actual (Orlando, 2026-12-05): no choca con una nueva. Desde el 0141, Administración puede anularla o
-- acortarla también con la persona de baja o suspendida, o sin el servicio.
CREATE OR ALTER TRIGGER dbo.TR_aup_reglas ON dbo.ausencias_programadas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (NOT (i.registrado_por_perfil = N'ADMINISTRACION' AND i.tipo_codigo IN (N'ANULADA', N'ACORTADA'))
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE NOT (i.registrado_por_perfil = N'ADMINISTRACION' AND i.tipo_codigo IN (N'ANULADA', N'ACORTADA'))
           AND (r.estado <> N'ACTIVE'
                OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL)))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'REGISTRADA' AND NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.tipo_codigo = N'REGISTRADA' AND EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL AND i.desde < e.inicio))
        THROW 51215, 'ASSISTANCE_ABSENCE_BEFORE_STAGE', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id
                AND base.id = i.ausencia_id AND base.tipo_codigo = N'REGISTRADA'
         WHERE i.tipo_codigo IN (N'ANULADA', N'ACORTADA')
           AND (base.id IS NULL
                OR EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = base.id
                              AND anulada.tipo_codigo = N'ANULADA' AND anulada.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.ausencias_programadas base WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
            ON base.centro_id = i.centro_id AND base.residente_id = i.residente_id AND base.ausencia_id = i.ausencia_id AND base.id = i.ausencia_id
         WHERE i.tipo_codigo = N'ACORTADA'
           AND (i.hasta < base.desde
                OR i.hasta >= (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                                WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = base.id
                                  AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA') AND x.id <> i.id)))
        THROW 51155, 'ASSISTANCE_ABSENCE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          JOIN dbo.ausencias_programadas other WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id)))
            ON other.centro_id = i.centro_id AND other.residente_id = i.residente_id AND other.tipo_codigo = N'REGISTRADA' AND other.id <> i.id
         WHERE i.tipo_codigo = N'REGISTRADA'
           AND CAST(CAST(other.registrado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio
           AND NOT EXISTS (SELECT 1 FROM dbo.ausencias_programadas anulada WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                            WHERE anulada.centro_id = i.centro_id AND anulada.residente_id = i.residente_id AND anulada.ausencia_id = other.id
                              AND anulada.tipo_codigo = N'ANULADA')
           AND other.desde <= i.hasta
           AND (SELECT MIN(x.hasta) FROM dbo.ausencias_programadas x WITH (FORCESEEK (IX_aup_residente (centro_id, residente_id, ausencia_id)))
                 WHERE x.centro_id = i.centro_id AND x.residente_id = i.residente_id AND x.ausencia_id = other.id
                   AND x.tipo_codigo IN (N'REGISTRADA', N'ACORTADA')) >= i.desde)
        THROW 51156, 'ASSISTANCE_ABSENCE_OVERLAP', 1;
END;
GO

COMMIT TRANSACTION;
GO
