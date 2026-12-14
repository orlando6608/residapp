/*
 * 0132 — Guardar por segunda vez el índice de Barthel de un borrador de basal.
 *
 * La aplicación sustituye la valoración del borrador borrando su cabecera (basales_borrador_barthel) e insertando otra. Los diez ítems seguían apuntando a la cabecera y el borrado
 * chocaba con FK_bdbi_barthel: un Barthel ya guardado no se podía corregir antes de firmar. Desde este script, al borrar la cabecera la base borra sus ítems (ON DELETE CASCADE).
 *
 * Por la cascada, la aplicación borra ítems de forma indirecta aunque el 0091 le niegue DELETE sobre su tabla, y solo junto con su cabecera: sigue sin poder borrar ítems sueltos.
 * La cabecera ya la podía borrar (0091), y siguen frenando ese borrado el borrador que no está activo (TR_bdb_active_guard y TR_bdbi_active_guard) y el residente suspendido
 * (TR_bdb_suspension_guard, 0129). Las versiones firmadas están en otras tablas y no cambian. Sin tablas, columnas, datos ni permisos nuevos.
 * Consulta previa a dpo-residapp (2026-12-14): sin objeciones.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

ALTER TABLE dbo.basales_borrador_barthel_items DROP CONSTRAINT FK_bdbi_barthel;
GO

ALTER TABLE dbo.basales_borrador_barthel_items WITH CHECK ADD CONSTRAINT FK_bdbi_barthel
    FOREIGN KEY (barthel_id, borrador_id, residente_id, centro_id, instrumento_version_codigo)
    REFERENCES dbo.basales_borrador_barthel (id, borrador_id, residente_id, centro_id, instrumento_version_codigo)
    ON DELETE CASCADE;
GO

COMMIT TRANSACTION;
GO
