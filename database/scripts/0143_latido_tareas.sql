/*
 * 0143 — Latido de las tareas en segundo plano (Plataforma «Operación técnica», fase 1; docs/producto/Especificación de dashboards de ResidApp.md, decidido por Orlando el
 * 2026-12-22; lecturas de dpo-residapp del 2026-11-19, apartado 1 de docs/privacidad/operacion-tecnica-plataforma-lectura-dpo.md, y del 2026-12-22: admisible con condiciones).
 *
 * Una fila por tarea, que cada vuelta SOBRESCRIBE: nunca historia. Dice cómo acabó la última vuelta (CORRECTA, ERROR, APAGADA por configuración o SIN_IDENTIDAD: la conexión de
 * la tarea no es del rol residapp_tareas y no hizo nada), cuándo fue, cuándo fue la última correcta, cuánto duró y, si falló, solo el nombre corto de la clase de la excepción.
 * Sin centro, cuenta, persona, residente, mensaje ni recuento de lo tratado («elementos tratados» descartado por Orlando el 2026-11-19), sin identidad creciente ni versionado.
 *
 *   ultima_correcta_franja_en  Solo el recordatorio de cita y los avisos de citas externas, las dos tareas que solo reservan de 10:00 a 18:59: la última vuelta que acabó
 *                              CORRECTA dentro de esa franja, en hora de Madrid (la de la especificación, regla R2; un centro de Canarias tiene la suya una hora después).
 *                              Sin ella no se sabría si la aplicación durmió toda la franja y se perdieron los avisos del día siguiente.
 *
 * La escribe la conexión PRINCIPAL de la aplicación (rol residapp_aplicacion, sin contexto de ámbito), no la de la tarea: así el latido puede decir SIN_IDENTIDAD justo cuando la
 * conexión de la tarea está mal. residapp_tareas no recibe nada y se le niega la tabla expresamente. INSERT y UPDATE de todas las columnas salvo la tarea; DELETE denegado.
 * Sin seguridad por filas: no es de ningún centro (como entorno_bd). Solo la enseña la pantalla «Operación técnica» de Plataforma, que vuelve a autorizar el ámbito antes de leer.
 * No se audita: no actúa ninguna persona (ADR 0012).
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TABLE dbo.latidos_tareas (
    tarea                     NVARCHAR(40)  COLLATE Latin1_General_100_BIN2 NOT NULL CONSTRAINT PK_latidos_tareas PRIMARY KEY,
    estado                    NVARCHAR(20)  COLLATE Latin1_General_100_BIN2 NOT NULL,
    ultima_vuelta_en          DATETIME2(0)  NOT NULL,
    ultima_correcta_en        DATETIME2(0)  NULL,
    duracion_ms               INT           NULL,
    tipo_excepcion            NVARCHAR(100) COLLATE Latin1_General_100_BIN2 NULL,
    ultima_correcta_franja_en DATETIME2(0)  NULL,
    CONSTRAINT CK_latidos_tareas_tarea CHECK (tarea IN (
        N'AVISO_CAMBIO_CITA', N'RECORDATORIO_CITA', N'AVISO_CITA_EXTERNA', N'CIERRE_AVISOS_SIN_RESOLVER',
        N'PURGA_ENVIOS_CORREO', N'PURGA_CODIGOS_ACCESO', N'AVISO_RESPUESTAS_CJ', N'AVISO_NOTAS_CJ')),
    CONSTRAINT CK_latidos_tareas_estado CHECK (estado IN (N'CORRECTA', N'ERROR', N'APAGADA', N'SIN_IDENTIDAD')),
    CONSTRAINT CK_latidos_tareas_duracion CHECK (duracion_ms IS NULL OR duracion_ms >= 0),
    CONSTRAINT CK_latidos_tareas_correcta CHECK (estado <> N'CORRECTA' OR ultima_correcta_en IS NOT NULL),
    -- El tipo de la excepción, solo en un error y solo el nombre corto de la clase (letras, dígitos, punto y subrayado) o «(omitido)»: nunca un mensaje.
    CONSTRAINT CK_latidos_tareas_tipo CHECK ((estado = N'ERROR' AND tipo_excepcion IS NOT NULL) OR (estado <> N'ERROR' AND tipo_excepcion IS NULL)),
    CONSTRAINT CK_latidos_tareas_tipo_caracteres CHECK (tipo_excepcion IS NULL OR tipo_excepcion = N'(omitido)'
        OR (LEN(tipo_excepcion) BETWEEN 1 AND 100 AND tipo_excepcion COLLATE Latin1_General_BIN2 NOT LIKE N'%[^A-Za-z0-9_.]%')),
    CONSTRAINT CK_latidos_tareas_franja CHECK (ultima_correcta_franja_en IS NULL OR tarea IN (N'RECORDATORIO_CITA', N'AVISO_CITA_EXTERNA'))
);
GO

/* ---- Permisos mínimos del usuario de la aplicación (0091): inserta y sobrescribe su fila; no cambia de qué tarea es ni borra. Nada para residapp_tareas ---- */

GRANT INSERT ON dbo.latidos_tareas TO residapp_aplicacion;
GRANT UPDATE (estado, ultima_vuelta_en, ultima_correcta_en, duracion_ms, tipo_excepcion, ultima_correcta_franja_en) ON dbo.latidos_tareas TO residapp_aplicacion;
DENY UPDATE (tarea) ON dbo.latidos_tareas TO residapp_aplicacion;
DENY DELETE ON dbo.latidos_tareas TO residapp_aplicacion;
-- La tarea no recibe nada: lo garantiza la base con un DENY, no solo la ausencia de GRANT (lectura del DPO, 2026-12-22).
DENY SELECT, INSERT, UPDATE, DELETE ON dbo.latidos_tareas TO residapp_tareas;
GO

COMMIT TRANSACTION;
