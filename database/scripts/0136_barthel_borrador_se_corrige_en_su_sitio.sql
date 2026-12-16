/*
 * 0136 — Volver a guardar el Barthel de un borrador de basal deja de interbloquearse (error 1205) con el de otro residente.
 *
 * La aplicación borraba la cabecera (basales_borrador_barthel) y la creaba de nuevo; sus diez respuestas caían en cascada (0132) y, para esa cascada, SQL Server bloquea también las filas vecinas de
 * UX_bdbi_item, que pueden ser de otro residente. A veces cancelaba uno de los dos guardados, sin dejar datos a medias. Desde el código de este mismo PR, la cabecera y las respuestas se corrigen en su
 * sitio. Este script le da lo que necesita y nada más:
 *
 *   1. UPDATE de siete columnas (cinco de la cabecera y dos de las respuestas) y DENY en las demás, como las declaraciones del 0091 (punto 4 de su cabecera). El 0091 había negado el UPDATE de las dos
 *      tablas enteras: se retira antes, porque lo que queda negado es cada columna. De qué borrador, residente y centro es la valoración, y qué pregunta es cada fila, sigue sin poder cambiarse.
 *   2. TR_bdbi_suspension_guard: con el residente suspendido no se cambia una respuesta. Hasta ahora bastaba con la cabecera (0129), porque las respuestas no se podían modificar.
 *
 * El permiso de borrar la cabecera se queda: este script se aplica antes de desplegar el código nuevo y el anterior todavía la borra. Sin tablas, columnas, índices ni datos nuevos.
 * Las versiones firmadas están en otras tablas y no cambian. Consulta previa a dpo-residapp (2026-12-15): sin objeciones.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

REVOKE UPDATE ON dbo.basales_borrador_barthel FROM residapp_aplicacion;
GRANT UPDATE (fecha_valoracion, puntuacion_total, registrado_por_cuenta_id, registrado_por_perfil, registrado_en) ON dbo.basales_borrador_barthel TO residapp_aplicacion;
DENY UPDATE (id, borrador_id, residente_id, centro_id, instrumento_version_codigo) ON dbo.basales_borrador_barthel TO residapp_aplicacion;

REVOKE UPDATE ON dbo.basales_borrador_barthel_items FROM residapp_aplicacion;
GRANT UPDATE (opcion_seleccionada_codigo, puntuacion_otorgada) ON dbo.basales_borrador_barthel_items TO residapp_aplicacion;
DENY UPDATE (id, barthel_id, borrador_id, residente_id, centro_id, instrumento_version_codigo, item_codigo) ON dbo.basales_borrador_barthel_items TO residapp_aplicacion;
GO

CREATE TRIGGER dbo.TR_bdbi_suspension_guard ON dbo.basales_borrador_barthel_items AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

COMMIT TRANSACTION;
GO
