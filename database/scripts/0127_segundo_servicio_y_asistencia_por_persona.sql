/*
 * 0127 — Un centro puede tener más de un servicio: la base y sus reglas, sin pantallas nuevas (ADR 0020, PR 2, parte A; decisiones de Orlando del 2026-12-05 en el apartado «Decidido antes del
 * script 0127» del ADR; lectura de dpo-residapp en docs/privacidad/script-0127-lectura-dpo.md, borrador sin validar). Respuestas de CJ del 2026-12-04 (estancia-temporal-residencia-cj): el día del
 * cambio de servicio cuenta como día de Centro de Día (2.1), la cuenta de días sin venir empieza de cero al volver (2.3) y la pauta no se conserva al volver (1.3).
 *
 * PROVISIONAL HASTA EL PR B. Desde este script la base admite que un centro tenga dos servicios, pero solo por un procedimiento de Plataforma que ninguna pantalla llama todavía. Un centro con dos
 * servicios NO puede usarse con datos reales hasta que el PR B (lo que se ve: palabras por unidad, etiqueta, filtro, pantallas de Plataforma, auditoría) esté fusionado y el centro haya revisado su
 * EIPD y su registro de actividades (RGPD art. 35.11: «al menos cuando exista un cambio del riesgo»).
 *
 * Lo que cambia, junto (condición 1.1 del DPO: el levantamiento y las reglas por persona en el mismo script):
 *
 *   «un servicio por centro»        TR_sc_reglas pasa de «exactamente uno» a «al menos uno» y añade «no se da de baja un servicio con una unidad activa de él».
 *   anadir_servicio_centro          Plataforma añade un servicio a petición del centro (PETICION_CENTRO, con referencia que asigna ResidApp, vía y fecha), con su horario de comunicados inicial.
 *   quitar_servicio_centro          Plataforma lo da de baja: nunca el único, nunca con una unidad activa de él. Sus unidades inactivas conservan su tipo y ya no se pueden reactivar.
 *   crear_unidad_plataforma         En un centro con más de un servicio solo Plataforma crea unidades, con la petición del centro y sin concederlas a nadie (ADR 0020, puntos 4 y 5).
 *   corregir_tipo_unidad            Plataforma corrige el tipo de una unidad que nunca ha tenido personas, en un centro con más de un servicio; una auditoría por unidad.
 *   fn_intervalos_dia, fn_etapas_dia  LA definición de «estaba en una unidad de Centro de Día ese día» y de la etapa de día (condición 3a.1 del DPO): la usan los disparadores y las lecturas.
 *   reglas de la asistencia         Por persona: la marca de un día exige presencia en una unidad de día ese día; pauta y ausencia nuevas, estar ahora; encender exige una unidad de día activa.
 *   apagado automático              Con la asistencia encendida el centro tiene al menos una unidad de día activa: la base rechaza dejarlo sin ninguna y quien desactiva la apaga antes.
 *   horario por servicio            comunicados_horario_centro pasa a tener una fila por servicio (la frecuencia del resumen sigue siendo una por centro: todas sus filas la comparten).
 *
 * EL DÍA. Un intervalo de ubicación cuenta para el día D (en la zona del centro) si empieza antes del final de D y acaba después de su principio; uno que sigue abierto cuenta. Así el día de un
 * traslado cuenta para las dos unidades (CJ, 2.1). La etapa de día son los días seguidos con presencia en unidades de día: la corta cualquier día completo sin ella (Orlando, 2026-12-05).
 *
 * EL HISTORIAL DEL HORARIO. Gana servicio_codigo, nulo en las filas anteriores y admitido nulo solo si el centro tiene un único servicio: nulo significa siempre «el único servicio del centro».
 *
 * Errores nuevos: 51158 y 51215 (asistencia) y 51199 a 51214. La auditoría, en la misma transacción y sin el tipo; la de Plataforma sobre una unidad que nadie tiene concedida va sin unidad_id (condición
 * 5.2 del DPO), con el identificador en recurso_id. residapp_tareas no recibe nada.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

IF OBJECT_ID(N'dbo.servicios_centro', N'U') IS NULL OR OBJECT_ID(N'dbo.corregir_servicio_centro', N'P') IS NULL
    THROW 51199, 'FALTA_0126: aplica antes el script de la lista de servicios', 1;
IF EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro h WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WHERE s.centro_id = h.centro_id))
    THROW 51199, 'HORARIO_DE_UN_CENTRO_SIN_SERVICIO: revisalo a mano antes de aplicar 0127', 1;
GO

/* ---- 1. Índice de los intervalos de cada persona: los abiertos y los cerrados (UX_rli_active solo cubre los abiertos). Lo usa la definición del día. ---- */

CREATE INDEX IX_rli_residente ON dbo.intervalos_ubicacion_residente (residente_id, vigente_desde) INCLUDE (centro_id, unidad_id, vigente_hasta);
GO

/* ---- 2. La definición del día y de la etapa ---- */

/* Los intervalos de una persona en unidades de Centro de Día, con su primer y su último día en la zona del centro (el último, nulo si sigue abierto). Un intervalo que se cierra a las 00:00:00.000
   de D no cuenta para D: su último día es el anterior. Se lee con bloqueo, por la persona: una pauta o una ausencia que entren a la vez que su traslado esperan a que termine y ven el estado nuevo.
   El índice se indica con INDEX y no con FORCESEEK: aplicada a muchas personas en una consulta, el optimizador puede convertirla en un JOIN y, con FORCESEEK, no encontrar plan (error 8622). */
CREATE FUNCTION dbo.fn_intervalos_dia(@centro_id UNIQUEIDENTIFIER, @residente_id UNIQUEIDENTIFIER)
RETURNS TABLE
AS
RETURN
    SELECT location.unidad_id AS unidad_id, location.vigente_desde AS vigente_desde,
           CAST(CAST(location.vigente_desde AS DATETIMEOFFSET) AT TIME ZONE zone.nombre_windows AS DATE) AS primer_dia,
           CASE WHEN location.vigente_hasta IS NULL THEN NULL
                ELSE CAST(CAST(DATEADD(MILLISECOND, -1, location.vigente_hasta) AS DATETIMEOFFSET) AT TIME ZONE zone.nombre_windows AS DATE) END AS ultimo_dia
      FROM dbo.intervalos_ubicacion_residente location WITH (READCOMMITTEDLOCK, INDEX (IX_rli_residente))
      JOIN dbo.unidades unit ON unit.id = location.unidad_id AND unit.centro_id = location.centro_id AND unit.tipo_de_servicio = N'CENTRO_DE_DIA'
      JOIN dbo.zonas_vigentes_centros zone ON zone.centro_id = location.centro_id
     WHERE location.residente_id = @residente_id AND location.centro_id = @centro_id;
GO

/* Las etapas de día de una persona: cada una, del primer al último día con presencia seguida (fin nulo si sigue en una unidad de día). Dos intervalos son de la misma etapa si no queda entre
   ellos ningún día completo sin presencia: un traslado entre dos unidades de día, o una baja por la tarde y una reactivación a la mañana siguiente, no la cortan. Todo día de una etapa tiene
   presencia, así que «estaba en una unidad de día el día D» es «D está en una etapa». */
CREATE FUNCTION dbo.fn_etapas_dia(@centro_id UNIQUEIDENTIFIER, @residente_id UNIQUEIDENTIFIER)
RETURNS TABLE
AS
RETURN
    WITH dias AS (
        SELECT primer_dia, ISNULL(ultimo_dia, CONVERT(DATE, '9999-12-31')) AS ultimo FROM dbo.fn_intervalos_dia(@centro_id, @residente_id)),
    previos AS (
        SELECT primer_dia, ultimo, MAX(ultimo) OVER (ORDER BY primer_dia, ultimo ROWS BETWEEN UNBOUNDED PRECEDING AND 1 PRECEDING) AS previo FROM dias),
    islas AS (
        SELECT primer_dia, ultimo, SUM(CASE WHEN previo IS NULL OR DATEDIFF(DAY, previo, primer_dia) > 1 THEN 1 ELSE 0 END)
                                       OVER (ORDER BY primer_dia, ultimo ROWS UNBOUNDED PRECEDING) AS isla
          FROM previos)
    SELECT MIN(primer_dia) AS inicio, NULLIF(MAX(ultimo), CONVERT(DATE, '9999-12-31')) AS fin FROM islas GROUP BY isla;
GO

/* ---- 3. La lista de servicios: al menos uno y ninguno quitado con una unidad activa de él ---- */

CREATE OR ALTER TRIGGER dbo.TR_sc_reglas ON dbo.servicios_centro AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted) AND EXISTS (SELECT 1 FROM deleted)
       AND (EXISTS (SELECT centro_id FROM inserted EXCEPT SELECT centro_id FROM deleted) OR EXISTS (SELECT centro_id FROM deleted EXCEPT SELECT centro_id FROM inserted))
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;
    -- Ningún centro tocado se queda sin servicio (desde el 0127 puede tener más de uno).
    IF EXISTS (
        SELECT 1 FROM (SELECT centro_id FROM inserted UNION SELECT centro_id FROM deleted) tocado
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = tocado.centro_id))
        THROW 51192, 'CENTER_SERVICES_INVALID', 1;

    DECLARE @cambios TABLE (centro_id UNIQUEIDENTIFIER NOT NULL, servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL, esta BIT NOT NULL,
                            ultima_vigente BIT NULL, ultima_motivo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL);
    INSERT INTO @cambios (centro_id, servicio_codigo, esta, ultima_vigente, ultima_motivo)
    SELECT cambio.centro_id, cambio.servicio_codigo, cambio.esta, ultima.vigente, ultima.motivo_codigo
      FROM (SELECT centro_id, servicio_codigo, CAST(1 AS BIT) AS esta FROM (SELECT centro_id, servicio_codigo FROM inserted EXCEPT SELECT centro_id, servicio_codigo FROM deleted) entra
            UNION ALL
            SELECT centro_id, servicio_codigo, CAST(0 AS BIT) FROM (SELECT centro_id, servicio_codigo FROM deleted EXCEPT SELECT centro_id, servicio_codigo FROM inserted) sale) cambio
      OUTER APPLY (SELECT TOP (1) l.vigente, l.motivo_codigo FROM dbo.servicios_centro_constancia l WITH (FORCESEEK)
                    WHERE l.centro_id = cambio.centro_id AND l.servicio_codigo = cambio.servicio_codigo ORDER BY l.numero DESC) ultima;
    -- La última línea de constancia de cada servicio que entra o sale coincide con el cambio. Sin ninguna línea solo entra el único servicio de un centro (como en el 0126, la forma de un centro anterior
    -- a la constancia); un segundo servicio sin la suya, no: hasta el 0127 lo impedía «exactamente uno» y ahora lo impide esto (condición 6.6.4 del DPO).
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_vigente <> c.esta
            OR (c.ultima_vigente IS NULL
                AND (EXISTS (SELECT 1 FROM deleted)
                     OR (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = c.centro_id) > 1)))
        THROW 51134, 'CENTER_SERVICE_TYPE_HISTORY_MISSING', 1;
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.ultima_motivo = N'ERROR_DE_ALTA'
           AND (EXISTS (SELECT 1 FROM dbo.residentes r WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE r.centro_id = c.centro_id)
                OR EXISTS (SELECT 1 FROM dbo.familiares f WITH (READCOMMITTEDLOCK) WHERE f.centro_id = c.centro_id)))
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
    -- Un servicio que sale no deja ninguna unidad activa de él (ADR 0020, punto 3; condición 6.6.1 del DPO: ni siendo dueño). Salvo en la corrección de un error de alta (centro sin personas), que
    -- cambia justo después, en la misma transacción, el tipo de todas sus unidades: no pueden tomar el servicio nuevo antes de que esté en la lista.
    IF EXISTS (
        SELECT 1 FROM @cambios c
         WHERE c.esta = 0 AND ISNULL(c.ultima_motivo, N'') <> N'ERROR_DE_ALTA'
           AND EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                        WHERE u.centro_id = c.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = c.servicio_codigo))
        THROW 51203, 'CENTER_SERVICE_HAS_UNITS', 1;
END;
GO

/* Su constancia: desde el 0127 admite PETICION_CENTRO (solo con permisos del dueño, como todas sus líneas). El resto, como en el 0126. Índice único de la referencia (condición 2.4 del DPO). */
CREATE OR ALTER TRIGGER dbo.TR_scc_valid ON dbo.servicios_centro_constancia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF IS_MEMBER(N'db_owner') = 0
       OR EXISTS (SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id WHERE c.codigo = N'PLATAFORMA')
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.motivo_codigo = N'ALTA_CENTRO'
           AND (EXISTS (SELECT 1 FROM dbo.servicios_centro_constancia x WITH (FORCESEEK (UX_scc_numero (centro_id))) WHERE x.centro_id = i.centro_id AND x.id <> i.id)
                OR EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id)))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.servicios_centro_constancia previous WITH (FORCESEEK)
                 ON previous.centro_id = i.centro_id AND previous.servicio_codigo = i.servicio_codigo AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL OR previous.vigente = i.vigente))
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.vigente = CASE WHEN EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo) THEN 1 ELSE 0 END)
        THROW 51194, 'CENTER_SERVICES_HISTORY_INVALID', 1;
END;
GO

CREATE UNIQUE INDEX UX_scc_referencia ON dbo.servicios_centro_constancia (centro_id, referencia_solicitud) WHERE referencia_solicitud IS NOT NULL;
CREATE UNIQUE INDEX UX_tsu_referencia ON dbo.tipos_servicio_unidad (centro_id, referencia_solicitud) WHERE referencia_solicitud IS NOT NULL;
GO

/* ---- 4. Las unidades ---- */

/* Al crearla, el tipo es un servicio del centro; en un centro con más de un servicio solo la crea un procedimiento con permisos del dueño (crear_unidad_plataforma; ADR 0020, punto 4). La lista se lee
   con bloqueo: una baja de servicio o una corrección a la vez esperan. */
CREATE OR ALTER TRIGGER dbo.TR_units_service_type ON dbo.unidades AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio))
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0
       AND EXISTS (SELECT 1 FROM inserted i WHERE (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) > 1)
        THROW 51205, 'UNIT_CREATE_PLATFORM_ONLY', 1;
END;
GO

/* Al reactivar una unidad, su tipo tiene que ser un servicio vigente del centro; y, con la asistencia encendida, el centro no se queda sin ninguna unidad de Centro de Día activa (ADR 0020, punto 12:
   quien la deja sin ninguna, la apaga antes en la misma transacción). Lee con bloqueo, centro y después unidad, como todas las rutas que cambian unidades (condición 6.5.2 del DPO). */
CREATE TRIGGER dbo.TR_units_estado ON dbo.unidades AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT (UPDATE(estado) OR UPDATE(tipo_de_servicio))
        RETURN;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN deleted d ON d.id = i.id
         WHERE i.estado = 'ACTIVE' AND d.estado <> 'ACTIVE'
           AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.tipo_de_servicio))
        THROW 51206, 'UNIT_SERVICE_NOT_OFFERED', 1;
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT centro_id FROM inserted) tocado
         CROSS APPLY (SELECT TOP (1) sw.activa FROM dbo.asistencia_centro sw WITH (READCOMMITTEDLOCK) WHERE sw.centro_id = tocado.centro_id ORDER BY sw.numero DESC) interruptor
         WHERE interruptor.activa = 1
           AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                            WHERE u.centro_id = tocado.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA'))
        THROW 51208, 'ATTENDANCE_NEEDS_DAY_UNIT', 1;
END;
GO

/* La constancia del tipo de cada unidad: la línea ALTA lleva la petición del centro si y solo si el centro tiene más de un servicio, y una línea con petición solo la escribe el dueño (condiciones
   6.8.1 y 6.8.2 del DPO). El resto, como en el 0126. */
CREATE OR ALTER TRIGGER dbo.TR_tsu_valid ON dbo.tipos_servicio_unidad AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
         WHERE i.motivo_codigo = N'ALTA'
           AND (i.cambiado_en <> u.creado_en OR i.tipo_codigo <> u.tipo_de_servicio
                OR u.creado_en <= ISNULL((SELECT s.aplicado_en FROM dbo.scripts_aplicados s WHERE s.nombre = N'0126_servicios_centro_tipo_unidad.sql'), CONVERT(DATETIME2(3), '9999-12-31'))
                OR EXISTS (SELECT 1 FROM dbo.tipos_servicio_unidad x WITH (FORCESEEK (UX_tsu_numero (unidad_id))) WHERE x.unidad_id = i.unidad_id AND x.id <> i.id)))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE referencia_solicitud IS NOT NULL OR motivo_codigo = N'ERROR_DE_ALTA')
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE i.motivo_codigo = N'ALTA'
           AND CASE WHEN i.referencia_solicitud IS NULL THEN 0 ELSE 1 END
               <> CASE WHEN (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) > 1 THEN 1 ELSE 0 END)
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.unidades u WITH (FORCESEEK) ON u.centro_id = i.centro_id AND u.id = i.unidad_id
          LEFT JOIN dbo.tipos_servicio_unidad previous WITH (FORCESEEK) ON previous.unidad_id = i.unidad_id AND previous.numero = i.numero - 1
         WHERE i.motivo_codigo = N'ERROR_DE_ALTA' AND ((i.numero > 1 AND previous.id IS NULL) OR i.tipo_codigo = u.tipo_de_servicio))
        THROW 51198, 'UNIT_SERVICE_TYPE_HISTORY_INVALID', 1;
END;
GO

/* ---- 5. Las reglas de la asistencia, por persona (ADR 0020, punto 14). Se suman a «el centro tiene el servicio de Centro de Día» del 0126, que se conserva al escribir. ---- */

-- Encender exige una unidad de Centro de Día activa (más estricto que tener el servicio: es lo que hace coherente el apagado automático). Apagar no se impide nunca.
CREATE OR ALTER TRIGGER dbo.TR_asc_reglas ON dbo.asistencia_centro AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR (i.activa = 1 AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                                              WHERE u.centro_id = i.centro_id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA')))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF IS_MEMBER(N'db_owner') = 0 AND EXISTS (SELECT 1 FROM inserted WHERE cambiado_por_perfil = N'PLATAFORMA')
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_centro previous ON previous.centro_id = i.centro_id AND previous.numero = i.numero - 1
         WHERE (i.numero = 1 AND i.activa = 0)
            OR (i.numero > 1 AND (previous.id IS NULL OR previous.activa = i.activa)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

-- La marca de un día (también su rectificación) exige que la persona estuviera ese día en una unidad de Centro de Día. Se conserva «no anterior al día en que se creó la ficha» (condición 3a.3).
CREATE OR ALTER TRIGGER dbo.TR_asd_reglas ON dbo.asistencia_dia AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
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
    IF EXISTS (
        SELECT 1 FROM inserted i
          LEFT JOIN dbo.asistencia_dia previous WITH (FORCESEEK (UX_asd_numero (centro_id, residente_id, fecha, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.fecha = i.fecha AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.estado_codigo = i.estado_codigo AND ISNULL(previous.causa_codigo, N'') = ISNULL(i.causa_codigo, N'') AND ISNULL(previous.nota, N'') = ISNULL(i.nota, N''))))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
END;
GO

-- Una pauta nueva exige que la persona esté AHORA en una unidad de Centro de Día (una etapa sin fin).
CREATE OR ALTER TRIGGER dbo.TR_asp_reglas ON dbo.asistencia_pauta AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
        THROW 51153, 'ASSISTANCE_RESIDENT_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE NOT EXISTS (SELECT 1 FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL))
        THROW 51158, 'ASSISTANCE_NOT_IN_DAY_UNIT', 1;
    -- Los mismos días que la anterior no son un cambio, salvo que la anterior sea de una etapa de día pasada: la de quien vuelve no vale y hay que poder guardarla otra vez (punto 17).
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT e.inicio FROM dbo.fn_etapas_dia(i.centro_id, i.residente_id) e WHERE e.fin IS NULL) etapa
          LEFT JOIN dbo.asistencia_pauta previous WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id, numero)))
                 ON previous.centro_id = i.centro_id AND previous.residente_id = i.residente_id AND previous.numero = i.numero - 1
         WHERE i.numero > 1 AND (previous.id IS NULL
            OR (previous.dias_esperados = i.dias_esperados AND CAST(CAST(previous.cambiado_en AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) >= etapa.inicio)))
        THROW 51151, 'ASSISTANCE_SEQUENCE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM inserted i WHERE i.numero = 1 AND i.vigente_desde <> '00010101')
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i
          JOIN dbo.zonas_vigentes_centros z ON z.centro_id = i.centro_id
          CROSS APPLY (SELECT CAST(CAST(SYSUTCDATETIME() AS DATETIMEOFFSET) AT TIME ZONE z.nombre_windows AS DATE) AS hoy) t
          OUTER APPLY (SELECT TOP (1) p.vigente_desde FROM dbo.asistencia_pauta p WITH (FORCESEEK (UX_asp_numero (centro_id, residente_id)))
                        WHERE p.centro_id = i.centro_id AND p.residente_id = i.residente_id AND p.numero < i.numero AND p.vigente_desde <= t.hoy
                        ORDER BY p.numero DESC) inforce
         WHERE i.numero > 1 AND (i.vigente_desde > DATEADD(DAY, 90, t.hoy) OR i.vigente_desde < ISNULL(inforce.vigente_desde, '00010101')))
        THROW 51157, 'ASSISTANCE_PATTERN_DATE_INVALID', 1;
END;
GO

-- Una ausencia nueva exige que la persona esté AHORA en una unidad de Centro de Día y no empieza antes de su etapa de día actual; anularla o acortarla, no (ADR 0020, punto 14: rectificar sigue
-- siendo posible tras el traslado). Como la pauta, la de una etapa anterior no vale en la actual (Orlando, 2026-12-05): no choca con una nueva. El resto, como en 0118.
CREATE OR ALTER TRIGGER dbo.TR_aup_reglas ON dbo.ausencias_programadas AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.centros c ON c.id = i.centro_id
         WHERE c.codigo = N'PLATAFORMA'
            OR NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = N'CENTRO_DE_DIA'))
        THROW 51150, 'ASSISTANCE_CENTER_INVALID', 1;
    IF EXISTS (
        SELECT 1 FROM inserted i JOIN dbo.residentes r ON r.centro_id = i.centro_id AND r.id = i.residente_id
         WHERE r.estado <> N'ACTIVE'
            OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente s WHERE s.residente_id = i.residente_id AND s.finalizada_en IS NULL))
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

/* ---- 6. El horario de comunicados, una fila por servicio (ADR 0020, punto 18) ---- */

ALTER TABLE dbo.comunicados_horario_centro ADD servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL;
GO
UPDATE schedule SET servicio_codigo = service.servicio_codigo
  FROM dbo.comunicados_horario_centro schedule JOIN dbo.servicios_centro service ON service.centro_id = schedule.centro_id;
GO
ALTER TABLE dbo.comunicados_horario_centro ALTER COLUMN servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NOT NULL;
ALTER TABLE dbo.comunicados_horario_centro DROP CONSTRAINT PK_chc;
GO
ALTER TABLE dbo.comunicados_horario_centro ADD CONSTRAINT PK_chc PRIMARY KEY (centro_id, servicio_codigo);
ALTER TABLE dbo.comunicados_horario_centro ADD CONSTRAINT CK_chc_servicio
    CHECK (servicio_codigo IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(servicio_codigo) = 2 * LEN(servicio_codigo));
GO

/* Solo se escribe el horario de un servicio vigente del centro (condición 6.9.5), y la frecuencia del resumen es una por centro: todas sus filas la comparten (CJ, tercera tanda, 1.2). La fila de un
   servicio dado de baja se conserva, por si vuelve; no se puede volver a escribir mientras no sea vigente. */
CREATE TRIGGER dbo.TR_chc_reglas ON dbo.comunicados_horario_centro AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo))
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
    -- Entre los servicios vigentes: la fila conservada de uno dado de baja no cuenta (al volver, fijar_horario_inicial_centro la iguala).
    IF EXISTS (
        SELECT 1 FROM (SELECT DISTINCT centro_id FROM inserted) tocado
         WHERE (SELECT COUNT(DISTINCT h.resumen_frecuencia_codigo)
                  FROM dbo.comunicados_horario_centro h WITH (READCOMMITTEDLOCK, FORCESEEK)
                  JOIN dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) ON s.centro_id = h.centro_id AND s.servicio_codigo = h.servicio_codigo
                 WHERE h.centro_id = tocado.centro_id) > 1)
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
END;
GO

-- El historial dice de qué servicio es cada cambio. Nulo solo si el centro tiene un único servicio (lo son todas las filas anteriores al 0127): nulo es siempre «el único servicio del centro».
ALTER TABLE dbo.comunicados_horario_centro_historial ADD servicio_codigo NVARCHAR(16) COLLATE Latin1_General_100_BIN2 NULL
    CONSTRAINT CK_chch_servicio CHECK (servicio_codigo IS NULL OR (servicio_codigo IN (N'RESIDENCIA', N'CENTRO_DE_DIA') AND DATALENGTH(servicio_codigo) = 2 * LEN(servicio_codigo)));
GO
CREATE TRIGGER dbo.TR_chch_servicio ON dbo.comunicados_horario_centro_historial AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (
        SELECT 1 FROM inserted i
         WHERE (i.servicio_codigo IS NULL
                AND (SELECT COUNT(*) FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id) <> 1)
            OR (i.servicio_codigo IS NOT NULL
                AND NOT EXISTS (SELECT 1 FROM dbo.servicios_centro s WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE s.centro_id = i.centro_id AND s.servicio_codigo = i.servicio_codigo)))
        THROW 51209, 'FAMILY_SCHEDULE_SERVICE_INVALID', 1;
END;
GO

/* El horario inicial de un servicio: sin @servicio_codigo, el del único servicio del centro (como hasta ahora). No pisa una fila que ya exista; la frecuencia es la del centro si ya tiene alguna. */
CREATE OR ALTER PROCEDURE dbo.fijar_horario_inicial_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16) = NULL
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51140, 'FAMILY_SCHEDULE_INITIAL_FORBIDDEN', 1;

    -- Lo que sigue se ordena por la fila del centro (quien llama ya la tiene bloqueada: el alta, la corrección o añadir un servicio), no con HOLDLOCK sobre el horario: si la fila del servicio aún no
    -- existe, HOLDLOCK bloquea el hueco hasta la clave siguiente, que es de otro centro, y el alta de un centro y la corrección de otro se interbloqueaban.
    DECLARE @bloqueo UNIQUEIDENTIFIER = (SELECT id FROM dbo.centros WITH (UPDLOCK, ROWLOCK) WHERE id = @centro_id);
    DECLARE @tipo NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @tipo = MAX(service.servicio_codigo)
      FROM dbo.servicios_centro service WITH (FORCESEEK)
      JOIN dbo.centros center ON center.id = service.centro_id AND center.codigo <> N'PLATAFORMA'
     WHERE service.centro_id = @centro_id
       AND (@servicio_codigo IS NULL OR service.servicio_codigo = @servicio_codigo COLLATE Latin1_General_100_BIN2);
    IF @servicios <> 1
        THROW 51141, 'FAMILY_SCHEDULE_INITIAL_CENTER_INVALID', 1;

    -- La frecuencia del resumen es la del centro (la de sus otros servicios vigentes) o, si no tiene ninguna, la de siempre.
    DECLARE @frecuencia NVARCHAR(16) = ISNULL((
        SELECT TOP (1) h.resumen_frecuencia_codigo FROM dbo.comunicados_horario_centro h WITH (FORCESEEK)
          JOIN dbo.servicios_centro s WITH (FORCESEEK) ON s.centro_id = h.centro_id AND s.servicio_codigo = h.servicio_codigo
         WHERE h.centro_id = @centro_id AND h.servicio_codigo <> @tipo), N'SEMANAL');

    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo)
        INSERT INTO dbo.comunicados_horario_centro (centro_id, servicio_codigo, hora_publicacion, margen_minutos, resumen_frecuencia_codigo)
        VALUES (@centro_id, @tipo,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN CAST('18:00' AS TIME(0)) ELSE CAST('19:00' AS TIME(0)) END,
                CASE WHEN @tipo = N'CENTRO_DE_DIA' THEN 30 ELSE 60 END,
                @frecuencia);
    ELSE
        -- La fila conservada de un servicio que vuelve: su hora y su margen se quedan; la frecuencia, la del centro.
        UPDATE dbo.comunicados_horario_centro SET resumen_frecuencia_codigo = @frecuencia
         WHERE centro_id = @centro_id AND servicio_codigo = @tipo AND resumen_frecuencia_codigo <> @frecuencia;
END;
GO

/* La corrección del servicio de un centro con un solo servicio (0126), con el horario por servicio: si nunca se cambió, pasa al inicial del servicio nuevo (0120); si se cambió, la fila se queda con
   sus valores y pasa al servicio nuevo. El resto, como en el 0126. */
CREATE OR ALTER PROCEDURE dbo.corregir_servicio_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16),
    @cuenta_id       UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @servicio_codigo IS NULL OR @servicio_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @servicio_codigo = CASE WHEN @servicio_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;

    DECLARE @actual NVARCHAR(16), @servicios INT;
    SELECT @servicios = COUNT(*), @actual = MAX(servicio_codigo) FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id;
    -- Solo un centro con un servicio; con varios se corrige unidad a unidad (corregir_tipo_unidad).
    IF @servicios <> 1
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF @actual = @servicio_codigo
        THROW 51133, 'CENTER_SERVICE_TYPE_SEQUENCE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM dbo.residentes WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.familiares WITH (READCOMMITTEDLOCK) WHERE centro_id = @centro_id)
       OR EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id)
        THROW 51135, 'CENTER_SERVICE_TYPE_NOT_EMPTY', 1;
    IF @servicio_codigo <> N'RESIDENCIA'
       AND EXISTS (SELECT 1 FROM dbo.habitaciones WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND estado = 'ACTIVE')
        THROW 51190, 'CENTER_SERVICE_TYPE_HAS_ROOMS', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @linea UNIQUEIDENTIFIER = NEWID();

    DECLARE @interruptor INT, @activa BIT;
    SELECT TOP (1) @interruptor = numero, @activa = activa FROM dbo.asistencia_centro WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id ORDER BY numero DESC;
    IF @servicio_codigo <> N'CENTRO_DE_DIA' AND @activa = 1
    BEGIN
        DECLARE @apagado UNIQUEIDENTIFIER = NEWID();
        INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (@apagado, @centro_id, @interruptor + 1, 0, 0, 0, @cuenta_id, N'PLATAFORMA', @ahora);
        INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'ATTENDANCE', @apagado, N'ATTENDANCE_CENTER_OFF', @ahora);
    END;

    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @actual,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @actual), 0) + 1,
            0, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);
    INSERT INTO dbo.servicios_centro_constancia (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo,
            ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1,
            1, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);

    -- La lista, con un solo UPDATE (nunca se queda vacía); después todas sus unidades, activas o no: primero su línea de constancia y después el tipo (lo comprueba TR_units_service_type_guard).
    UPDATE dbo.servicios_centro SET servicio_codigo = @servicio_codigo WHERE centro_id = @centro_id;
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    SELECT NEWID(), unit.centro_id, unit.id,
           ISNULL((SELECT MAX(h.numero) FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK) WHERE h.unidad_id = unit.id), 0) + 1,
           @servicio_codigo, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora
      FROM dbo.unidades unit WITH (UPDLOCK, FORCESEEK) WHERE unit.centro_id = @centro_id;
    UPDATE dbo.unidades SET tipo_de_servicio = @servicio_codigo WHERE centro_id = @centro_id;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE_TYPE', @linea, N'CENTER_SERVICE_TYPE_CHANGE', @ahora);

    -- El horario: nunca cambiado, pasa al inicial del servicio nuevo (0120); cambiado, la fila conserva sus valores y pasa al servicio nuevo.
    IF NOT EXISTS (SELECT 1 FROM dbo.comunicados_horario_centro_historial WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id)
    BEGIN
        DELETE FROM dbo.comunicados_horario_centro WHERE centro_id = @centro_id;
        EXEC dbo.fijar_horario_inicial_centro @centro_id;
    END
    ELSE
        UPDATE dbo.comunicados_horario_centro SET servicio_codigo = @servicio_codigo WHERE centro_id = @centro_id AND servicio_codigo = @actual;

    COMMIT TRANSACTION;
END;
GO

/* ---- 7. Añadir y dar de baja un servicio a petición del centro ---- */

CREATE PROCEDURE dbo.anadir_servicio_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16),
    @canal_codigo    NVARCHAR(16),
    @recibida_en     DATETIME2(3),
    @cuenta_id       UNIQUEIDENTIFIER,
    @referencia      NVARCHAR(40) OUTPUT
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @servicio_codigo IS NULL OR @servicio_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @servicio_codigo = CASE WHEN @servicio_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Los espacios finales no cuentan al comparar: sin la comprobación de longitud, «OTRO » se guardaría con su espacio.
    IF @canal_codigo IS NULL OR @canal_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO') OR DATALENGTH(@canal_codigo) <> 2 * LEN(@canal_codigo)
       OR @recibida_en IS NULL OR @recibida_en > @ahora
        THROW 51204, 'CENTER_SERVICE_REQUEST_INVALID', 1;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo)
        THROW 51200, 'CENTER_SERVICE_PRESENT', 1;

    DECLARE @linea UNIQUEIDENTIFIER = NEWID(), @numero INT =
        ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1;
    SET @referencia = CONCAT(@servicio_codigo, N'-', FORMAT(@numero, 'D4'));

    -- Primero la línea y después la lista, que la exige (TR_sc_reglas).
    INSERT INTO dbo.servicios_centro_constancia
        (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo, @numero, 1, N'PETICION_CENTRO', @referencia, @canal_codigo, @recibida_en, @cuenta_id, N'PLATAFORMA', @ahora);
    INSERT INTO dbo.servicios_centro (centro_id, servicio_codigo) VALUES (@centro_id, @servicio_codigo);

    -- Su horario inicial, sin pisar el que tuviera si ya fue un servicio del centro. La asistencia no se toca: encenderla exige una unidad de día activa y sus dos confirmaciones.
    EXEC dbo.fijar_horario_inicial_centro @centro_id, @servicio_codigo;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE', @linea, N'CENTER_SERVICE_ADD', @ahora);

    COMMIT TRANSACTION;
END;
GO

CREATE PROCEDURE dbo.quitar_servicio_centro
    @centro_id       UNIQUEIDENTIFIER,
    @servicio_codigo NVARCHAR(16),
    @canal_codigo    NVARCHAR(16),
    @recibida_en     DATETIME2(3),
    @cuenta_id       UNIQUEIDENTIFIER,
    @referencia      NVARCHAR(40) OUTPUT
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @servicio_codigo IS NULL OR @servicio_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @servicio_codigo = CASE WHEN @servicio_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Los espacios finales no cuentan al comparar: sin la comprobación de longitud, «OTRO » se guardaría con su espacio.
    IF @canal_codigo IS NULL OR @canal_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO') OR DATALENGTH(@canal_codigo) <> 2 * LEN(@canal_codigo)
       OR @recibida_en IS NULL OR @recibida_en > @ahora
        THROW 51204, 'CENTER_SERVICE_REQUEST_INVALID', 1;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    DECLARE @servicios INT, @tiene BIT;
    SELECT @servicios = COUNT(*), @tiene = MAX(CASE WHEN servicio_codigo = @servicio_codigo THEN 1 ELSE 0 END)
      FROM dbo.servicios_centro WITH (XLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id;
    IF ISNULL(@tiene, 0) = 0
        THROW 51201, 'CENTER_SERVICE_ABSENT', 1;
    IF @servicios = 1
        THROW 51202, 'CENTER_SERVICE_LAST', 1;
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id))) WHERE centro_id = @centro_id AND estado = 'ACTIVE' AND tipo_de_servicio = @servicio_codigo)
        THROW 51203, 'CENTER_SERVICE_HAS_UNITS', 1;

    DECLARE @linea UNIQUEIDENTIFIER = NEWID(), @numero INT =
        ISNULL((SELECT MAX(numero) FROM dbo.servicios_centro_constancia WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo), 0) + 1;
    SET @referencia = CONCAT(@servicio_codigo, N'-', FORMAT(@numero, 'D4'));

    INSERT INTO dbo.servicios_centro_constancia
        (id, centro_id, servicio_codigo, numero, vigente, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @servicio_codigo, @numero, 0, N'PETICION_CENTRO', @referencia, @canal_codigo, @recibida_en, @cuenta_id, N'PLATAFORMA', @ahora);
    -- Su horario se conserva, por si vuelve (ADR 0020, punto 18).
    DELETE FROM dbo.servicios_centro WHERE centro_id = @centro_id AND servicio_codigo = @servicio_codigo;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'CENTER_SERVICE', @linea, N'CENTER_SERVICE_REMOVE', @ahora);

    COMMIT TRANSACTION;
END;
GO

/* ---- 8. Crear una unidad en un centro con más de un servicio ---- */

/* Repite lo que hace la aplicación al crear una unidad (código y nombre no repetidos, con el centro bloqueado), con su tipo, su línea ALTA con la petición del centro (referencia UNIDAD-0001…,
   consecutiva por centro) y su auditoría, sin unidad_id: no se concede a nadie (ADR 0020, punto 5) y así la Administración la ve en su auditoría (condición 5.2 del DPO). */
CREATE PROCEDURE dbo.crear_unidad_plataforma
    @centro_id       UNIQUEIDENTIFIER,
    @unidad_id       UNIQUEIDENTIFIER,
    @codigo          NVARCHAR(64),
    @nombre          NVARCHAR(200),
    @tipo_codigo     NVARCHAR(16),
    @canal_codigo    NVARCHAR(16),
    @recibida_en     DATETIME2(3),
    @cuenta_id       UNIQUEIDENTIFIER,
    @referencia      NVARCHAR(40) OUTPUT
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @tipo_codigo IS NULL OR @tipo_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @tipo_codigo = CASE WHEN @tipo_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;
    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME();
    -- Los espacios finales no cuentan al comparar: sin la comprobación de longitud, «OTRO » se guardaría con su espacio.
    IF @canal_codigo IS NULL OR @canal_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'CORREO', N'TELEFONO', N'TICKET', N'OTRO') OR DATALENGTH(@canal_codigo) <> 2 * LEN(@canal_codigo)
       OR @recibida_en IS NULL OR @recibida_en > @ahora
        THROW 51204, 'CENTER_SERVICE_REQUEST_INVALID', 1;
    IF @unidad_id IS NULL OR @codigo IS NULL OR LEN(LTRIM(RTRIM(@codigo))) = 0 OR @nombre IS NULL OR LEN(LTRIM(RTRIM(@nombre))) = 0
        THROW 51212, 'UNIT_SERVICE_TYPE_UNIT_INVALID', 1;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF (SELECT COUNT(*) FROM dbo.servicios_centro WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id) < 2
        THROW 51213, 'UNIT_SERVICE_TYPE_SINGLE_SERVICE', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo_codigo)
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id AND codigo = @codigo)
        THROW 51210, 'UNIT_CODE_TAKEN', 1;
    IF EXISTS (SELECT 1 FROM dbo.unidades WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id AND nombre_visible = @nombre)
        THROW 51211, 'UNIT_NAME_TAKEN', 1;

    SET @referencia = CONCAT(N'UNIDAD-', FORMAT(1 + (SELECT COUNT(*) FROM dbo.tipos_servicio_unidad WITH (READCOMMITTEDLOCK)
                                                      WHERE centro_id = @centro_id AND referencia_solicitud LIKE N'UNIDAD-%'), 'D4'));

    INSERT INTO dbo.unidades (id, centro_id, codigo, nombre_visible, estado, creado_en, tipo_de_servicio)
    VALUES (@unidad_id, @centro_id, @codigo, @nombre, 'ACTIVE', @ahora, @tipo_codigo);
    INSERT INTO dbo.tipos_servicio_unidad
        (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, referencia_solicitud, canal_codigo, solicitud_recibida_en, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (NEWID(), @centro_id, @unidad_id, 1, @tipo_codigo, N'ALTA', @referencia, @canal_codigo, @recibida_en, @cuenta_id, N'PLATAFORMA', @ahora);

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'UNIT', @unidad_id, N'UNIT_CREATE', @ahora);

    COMMIT TRANSACTION;
END;
GO

/* ---- 9. Corregir el tipo de una unidad que nunca ha tenido personas (ADR 0020, punto 6) ---- */

/* Solo en un centro con más de un servicio (con uno, se corrige el centro entero) y a otro servicio vigente. Bloquea el centro y después la unidad por UX_units_center_id, la misma fila del índice
   que comprueba la clave ajena de cualquier tabla que la nombre: un alta, un traslado o un episodio que entren a la vez en ella esperan, y después ven el tipo nuevo. Las habitaciones se comprueban
   antes que las personas, para que su código no diga que no hay nadie (condición 6.7.2 del DPO); cualquier rastro de una persona da el mismo código, sin decir cuál. */
CREATE PROCEDURE dbo.corregir_tipo_unidad
    @centro_id   UNIQUEIDENTIFIER,
    @unidad_id   UNIQUEIDENTIFIER,
    @tipo_codigo NVARCHAR(16),
    @cuenta_id   UNIQUEIDENTIFIER
WITH EXECUTE AS OWNER
AS
BEGIN
    SET NOCOUNT ON;
    SET XACT_ABORT ON;

    IF NOT EXISTS (
        SELECT 1
          FROM dbo.ambitos_perfil ambito
          JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
         WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
           AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
           AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL AND cuenta.estado = 'ACTIVE'
           AND cuenta.id = @cuenta_id AND ambito.perfil_codigo = N'PLATAFORMA')
        THROW 51136, 'CENTER_SERVICE_TYPE_FORBIDDEN', 1;
    IF @tipo_codigo IS NULL OR @tipo_codigo COLLATE Latin1_General_100_BIN2 NOT IN (N'RESIDENCIA', N'CENTRO_DE_DIA')
        THROW 51137, 'CENTER_SERVICE_TYPE_INVALID', 1;
    SET @tipo_codigo = CASE WHEN @tipo_codigo COLLATE Latin1_General_100_BIN2 = N'RESIDENCIA' THEN N'RESIDENCIA' ELSE N'CENTRO_DE_DIA' END;

    BEGIN TRANSACTION;

    IF NOT EXISTS (SELECT 1 FROM dbo.centros WITH (XLOCK, ROWLOCK) WHERE id = @centro_id AND codigo <> N'PLATAFORMA')
        THROW 51131, 'CENTER_SERVICE_TYPE_CENTER_INVALID', 1;
    IF (SELECT COUNT(*) FROM dbo.servicios_centro WITH (UPDLOCK, HOLDLOCK, FORCESEEK) WHERE centro_id = @centro_id) < 2
        THROW 51213, 'UNIT_SERVICE_TYPE_SINGLE_SERVICE', 1;
    IF NOT EXISTS (SELECT 1 FROM dbo.servicios_centro WITH (FORCESEEK) WHERE centro_id = @centro_id AND servicio_codigo = @tipo_codigo)
        THROW 51195, 'UNIT_SERVICE_TYPE_INVALID', 1;

    DECLARE @actual NVARCHAR(16);
    SELECT @actual = tipo_de_servicio FROM dbo.unidades WITH (XLOCK, ROWLOCK, INDEX (UX_units_center_id)) WHERE centro_id = @centro_id AND id = @unidad_id;
    IF @actual IS NULL
        THROW 51212, 'UNIT_SERVICE_TYPE_UNIT_INVALID', 1;
    IF @actual = @tipo_codigo
        THROW 51214, 'UNIT_SERVICE_TYPE_UNCHANGED', 1;
    IF @tipo_codigo <> N'RESIDENCIA'
       AND EXISTS (SELECT 1 FROM dbo.habitaciones WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND unidad_id = @unidad_id AND estado = 'ACTIVE')
        THROW 51207, 'UNIT_SERVICE_TYPE_HAS_ROOMS', 1;
    -- Cualquier rastro de una persona (la lista la vigila UnidadRastrosTests, que falla si aparece otra tabla con unidad sin clasificar).
    IF EXISTS (SELECT 1 FROM dbo.intervalos_ubicacion_residente WITH (READCOMMITTEDLOCK, FORCESEEK) WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.bajas_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.basales_borrador WHERE centro_id = @centro_id AND creado_en_unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.basales_version WHERE centro_id = @centro_id AND creado_en_unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.cierres_cotidianos_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.eventos_asistenciales WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.eventos_clinicos WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.suspensiones_residente WHERE centro_id = @centro_id AND unidad_id = @unidad_id)
       OR EXISTS (SELECT 1 FROM dbo.traslados_residente WHERE centro_id = @centro_id AND (unidad_origen_id = @unidad_id OR unidad_destino_id = @unidad_id))
        THROW 51196, 'UNIT_SERVICE_TYPE_IMMUTABLE', 1;

    DECLARE @ahora DATETIME2(3) = SYSUTCDATETIME(), @linea UNIQUEIDENTIFIER = NEWID();

    -- Si deja al centro sin ninguna unidad de Centro de Día activa con la asistencia encendida, la apaga, como corregir_servicio_centro (fila de Plataforma y su auditoría).
    DECLARE @interruptor INT, @activa BIT;
    SELECT TOP (1) @interruptor = numero, @activa = activa FROM dbo.asistencia_centro WITH (UPDLOCK, HOLDLOCK) WHERE centro_id = @centro_id ORDER BY numero DESC;
    IF @actual = N'CENTRO_DE_DIA' AND @activa = 1
       AND NOT EXISTS (SELECT 1 FROM dbo.unidades WITH (READCOMMITTEDLOCK, FORCESEEK (UX_units_center_id (centro_id)))
                        WHERE centro_id = @centro_id AND id <> @unidad_id AND estado = 'ACTIVE' AND tipo_de_servicio = N'CENTRO_DE_DIA')
    BEGIN
        DECLARE @apagado UNIQUEIDENTIFIER = NEWID();
        INSERT INTO dbo.asistencia_centro (id, centro_id, numero, activa, confirma_informada, confirma_eipd, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
        VALUES (@apagado, @centro_id, @interruptor + 1, 0, 0, 0, @cuenta_id, N'PLATAFORMA', @ahora);
        INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
        VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'ATTENDANCE', @apagado, N'ATTENDANCE_CENTER_OFF', @ahora);
    END;

    -- Primero la línea (la primera de una unidad anterior al 0126 puede ser esta, sin ALTA) y después el tipo, que la exige (TR_units_service_type_guard).
    INSERT INTO dbo.tipos_servicio_unidad (id, centro_id, unidad_id, numero, tipo_codigo, motivo_codigo, cambiado_por_cuenta_id, cambiado_por_perfil, cambiado_en)
    VALUES (@linea, @centro_id, @unidad_id,
            ISNULL((SELECT MAX(h.numero) FROM dbo.tipos_servicio_unidad h WITH (FORCESEEK) WHERE h.unidad_id = @unidad_id), 0) + 1,
            @tipo_codigo, N'ERROR_DE_ALTA', @cuenta_id, N'PLATAFORMA', @ahora);
    UPDATE dbo.unidades SET tipo_de_servicio = @tipo_codigo WHERE centro_id = @centro_id AND id = @unidad_id;

    INSERT INTO dbo.eventos_auditoria (id, cuenta_id, perfil_activo, centro_id, tipo_recurso, recurso_id, accion_codigo, ocurrido_en)
    VALUES (NEWID(), @cuenta_id, N'PLATAFORMA', @centro_id, N'UNIT_SERVICE_TYPE', @linea, N'UNIT_SERVICE_TYPE_CHANGE', @ahora);

    COMMIT TRANSACTION;
END;
GO

/* ---- 10. Permisos mínimos de la aplicación (0091). ---- */

GRANT SELECT ON dbo.fn_intervalos_dia TO residapp_aplicacion;
GRANT SELECT ON dbo.fn_etapas_dia TO residapp_aplicacion;
-- Solo el usuario de la aplicación los ejecuta: ni PUBLIC ni residapp_tareas.
GRANT EXECUTE ON OBJECT::dbo.anadir_servicio_centro TO residapp_aplicacion;
GRANT EXECUTE ON OBJECT::dbo.quitar_servicio_centro TO residapp_aplicacion;
GRANT EXECUTE ON OBJECT::dbo.crear_unidad_plataforma TO residapp_aplicacion;
GRANT EXECUTE ON OBJECT::dbo.corregir_tipo_unidad TO residapp_aplicacion;
GO

/* ---- 11. Lo que no se toca: si algún centro tiene la asistencia encendida sin ninguna unidad de Centro de Día activa, se avisa y no se le inventa una fila de apagado (condición 6.5.1 del DPO). ---- */

DECLARE @sin_unidad INT = (
    SELECT COUNT(*) FROM dbo.centros c
     CROSS APPLY (SELECT TOP (1) sw.activa FROM dbo.asistencia_centro sw WHERE sw.centro_id = c.id ORDER BY sw.numero DESC) interruptor
     WHERE interruptor.activa = 1
       AND NOT EXISTS (SELECT 1 FROM dbo.unidades u WHERE u.centro_id = c.id AND u.estado = 'ACTIVE' AND u.tipo_de_servicio = N'CENTRO_DE_DIA'));
IF @sin_unidad > 0
    PRINT CONCAT(N'AVISO 0127: ', @sin_unidad, N' centro(s) con la asistencia encendida y ninguna unidad de Centro de Día activa. No se cambian; su Administración debe apagarla.');
GO

COMMIT TRANSACTION;
GO
