/*
 * 0129 — Con un residente suspendido por un ingreso hospitalario no se escribe nada clínico, tampoco lo que el 0041 dejaba pasar (Orlando, 2026-12-11).
 *
 * La guía de Administración dice que no se puede actuar sobre un residente suspendido y la cabecera del 0041 que no se escribe nada clínico, pero sus
 * disparadores solo frenan lo que nace nuevo (cambios, eventos clínicos, borradores de basal, comunicados) y toda acción sobre un episodio (porque avanza su
 * revisión). Quedaban cuatro escrituras que no tocan el episodio ni insertan nada de los casos anteriores; se reprodujeron todas el 2026-12-11:
 *
 *  - corregir una valoración de Enfermería o de Medicina (valoraciones_enfermeria_correcciones, valoraciones_medicas_correcciones);
 *  - rectificarla (valoraciones_rectificaciones);
 *  - confirmar la lectura de una indicación, o resolverla (UPDATE de indicaciones_medicas);
 *  - guardar un área o el Barthel de un borrador ya empezado (basales_borrador_areas y basales_borrador_barthel, que se reescriben enteras; los ítems
 *    del Barthel nacen con su cabecera) y firmarlo o cancelarlo (UPDATE de basales_borrador).
 *
 * Mismo error que el 0041 (50454, RESIDENT_SUSPENDED), que la aplicación ya explica: «no se puede actuar sobre él hasta que Administración reanude su
 * atención». Es una espera, no una pérdida: al reanudar, lo mismo se guarda con su fecha real. Lo único que sigue pasando a propósito:
 *  - el traslado cancela el borrador del residente (cancelado_por_traslado_id lleno): no lo hace ningún profesional y el 0041 ya deja trasladar;
 *  - la ficha de alergias, enfermedades y medicación (decisión de Orlando: anotar una alergia o un cambio de medicación durante el ingreso protege al
 *    residente cuando vuelva);
 *  - los comunicados a familias, que ya frena el 0049.
 *
 * Como en 0056, la búsqueda de la suspensión abierta va con WITH (FORCESEEK) (UX_spr_open / IX_spr_lookup) para que, en una base recién creada, el
 * disparador no recorra la clave primaria y no pida bloqueos compartidos sobre filas que otra transacción acaba de insertar (interbloqueos, error 1205).
 * Las dos correcciones llegan a la valoración por su clave primaria, que es también como se busca en FORCESEEK.
 *
 * Revisión de protección de datos (dpo-residapp, 2026-12-11, lectura rápida): admisible como aplazamiento, no como negativa (art. 16 RGPD); la vía para
 * una corrección urgente es reanudar al residente. Pendiente de que CJ o el DPO real confirmen que la espera es aceptable en lo clínico.
 */

SET XACT_ABORT ON;
BEGIN TRANSACTION;
GO

CREATE TRIGGER dbo.TR_vec_suspension_guard ON dbo.valoraciones_enfermeria_correcciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i
                JOIN dbo.valoraciones_enfermeria v WITH (FORCESEEK) ON v.id = i.valoracion_id
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = v.residente_id AND s.centro_id = v.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_vmc_suspension_guard ON dbo.valoraciones_medicas_correcciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i
                JOIN dbo.valoraciones_medicas v WITH (FORCESEEK) ON v.id = i.valoracion_id
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = v.residente_id AND s.centro_id = v.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_vr_suspension_guard ON dbo.valoraciones_rectificaciones AFTER INSERT AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_im_suspension_guard ON dbo.indicaciones_medicas AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_bda_suspension_guard ON dbo.basales_borrador_areas AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT residente_id, centro_id FROM inserted UNION ALL SELECT residente_id, centro_id FROM deleted) r
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = r.residente_id AND s.centro_id = r.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

CREATE TRIGGER dbo.TR_bdb_suspension_guard ON dbo.basales_borrador_barthel AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT residente_id, centro_id FROM inserted UNION ALL SELECT residente_id, centro_id FROM deleted) r
                JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                  ON s.residente_id = r.residente_id AND s.centro_id = r.centro_id AND s.finalizada_en IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

/* El traslado cancela el borrador (cancelado_por_traslado_id lleno) y se deja pasar, como TR_ea_suspension_guard deja pasar el cambio de unidad de un evento. */
CREATE TRIGGER dbo.TR_bd_suspension_update_guard ON dbo.basales_borrador AFTER UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.suspensiones_residente s WITH (FORCESEEK)
                ON s.residente_id = i.residente_id AND s.centro_id = i.centro_id AND s.finalizada_en IS NULL
                WHERE i.cancelado_por_traslado_id IS NULL)
        THROW 50454, 'RESIDENT_SUSPENDED', 1;
END;
GO

COMMIT TRANSACTION;
GO
