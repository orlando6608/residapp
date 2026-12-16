/*
 * 0137 — La aplicación deja de poder borrar el Barthel de un borrador de basal (basales_borrador_barthel).
 *
 * El 0091 le dio ese permiso porque volver a guardarlo borraba la cabecera y la creaba de nuevo. Desde el 0136 se corrige en su sitio y el permiso no se usa. No se pudo retirar allí: los scripts se
 * aplican antes de desplegar el código nuevo, y el anterior todavía borraba.
 *
 * El borrado en cascada de las respuestas (0132) se queda: ya solo puede usarlo el dueño de la base o un procedimiento con sus permisos, como cualquier purga (cabecera del 0091).
 * Sin tablas, columnas, índices ni datos nuevos.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

REVOKE DELETE ON dbo.basales_borrador_barthel FROM residapp_aplicacion;
DENY DELETE ON dbo.basales_borrador_barthel TO residapp_aplicacion;
GO

COMMIT TRANSACTION;
GO
