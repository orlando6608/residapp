/*
 * 0138 — Cancelar un borrador de basal cuando quien lo creó ya no puede firmarlo (D1-P05; Orlando, 2026-12-18).
 *
 * Hasta ahora solo lo cancelaba quien lo creó, con el mismo perfil, o un traslado (0040). Si a quien lo creó le desactivan la cuenta o le quitan el perfil,
 * la unidad o el permiso, el borrador se quedaba abierto y nadie podía crear otro para ese residente. Desde aquí lo puede cancelar, con motivo, quien tenga el
 * permiso para crear ese borrador en su unidad (el mismo que para aportar), y solo en ese caso.
 *
 * Que quien lo creó ya no puede firmarlo lo comprueba la aplicación al cancelar, dentro de la misma transacción, como el resto de permisos: la base no los
 * comprueba en ningún disparador. La base exige la marca nueva, que cancele otra cuenta u otro perfil (de Enfermería o Medicina) y un motivo corto, de 300
 * caracteres como mucho: lo escribe otra persona, que no debe contar por qué no está quien lo creó (dpo-residapp, 2026-12-18).
 *
 * Columna nueva cancelado_por_creador_ausente, a 0 en las filas que ya hay. Sin datos que mover. La fila de auditoría de esta cancelación
 * (BASELINE_DRAFT_CANCEL_ABSENT) no necesita nada nuevo: accion_codigo es un texto de hasta 32 caracteres.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

ALTER TABLE dbo.basales_borrador ADD cancelado_por_creador_ausente BIT NOT NULL CONSTRAINT DF_bd_cancelled_absent_creator DEFAULT (0);
GO

ALTER TABLE dbo.basales_borrador DROP CONSTRAINT CK_bd_cancellation;
ALTER TABLE dbo.basales_borrador ADD CONSTRAINT CK_bd_cancellation CHECK (
    (estado <> 'CANCELLED' AND cancelado_en IS NULL AND cancelado_por_cuenta_id IS NULL AND cancelado_por_perfil IS NULL
        AND motivo_cancelacion IS NULL AND cancelado_por_traslado_id IS NULL AND cancelado_por_creador_ausente = 0)
    OR (estado = 'CANCELLED' AND cancelado_en IS NOT NULL AND LEN(LTRIM(RTRIM(ISNULL(motivo_cancelacion, '')))) > 0
        AND ((cancelado_por_traslado_id IS NULL AND cancelado_por_creador_ausente = 0
                AND cancelado_por_cuenta_id = creado_por_cuenta_id AND cancelado_por_perfil = creado_por_perfil)
             OR (cancelado_por_traslado_id IS NOT NULL AND cancelado_por_creador_ausente = 0
                AND cancelado_por_cuenta_id IS NOT NULL AND cancelado_por_perfil IS NOT NULL)
             OR (cancelado_por_traslado_id IS NULL AND cancelado_por_creador_ausente = 1
                AND cancelado_por_cuenta_id IS NOT NULL AND cancelado_por_perfil IN ('ENFERMERIA', 'MEDICINA')
                AND (cancelado_por_cuenta_id <> creado_por_cuenta_id OR cancelado_por_perfil <> creado_por_perfil)
                AND LEN(motivo_cancelacion) <= 300))));
GO

COMMIT TRANSACTION;
GO
