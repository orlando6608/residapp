-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
/*
 * 0125 — La regla de acceso de la familia (fn_familiares_con_acceso, 0105) deja de recorrer las invitaciones por cada vínculo (docs/prompts-ia/avisos-abiertos.md, «Cálculo de
 * los avisos de citas externas»; decisión de Orlando del 2026-12-03).
 *
 * La condición «activación completada» estaba escrita como NOT EXISTS (invitación de alta) OR EXISTS (invitación de alta usada). Con ese OR entre dos subconsultas, SQL Server
 * no usa el índice IX_invitaciones_acceso_cuenta: en el cálculo de avisos (calcular_avisos_citas_externas) recorría invitaciones_acceso y familiares enteras por cada vínculo.
 * Medido el 2026-12-03 en una base con 1.221 centros: unas 413.000 lecturas de invitaciones_acceso por cálculo (el 95 % del total) y 17-23 s por reserva. De ahí venía también
 * el interbloqueo que cubre el 0124: la reserva leía familiares mientras mantenía bloqueada la página del vínculo.
 *
 * Ahora es una sola subconsulta con el mismo significado: sin invitación de alta, MAX da NULL y cuenta como completada; con alguna usada, 1; si ninguna se usó (viva o anulada), 0.
 * Con la misma base: unos 2 s por reserva, el mismo resultado del cálculo en 14 días distintos y la receta del interbloqueo ya no lo produce (sin el reintento del 0124).
 *
 * Solo cambia esa condición; el resto de la función es igual que en 0105. No cambia permisos: ALTER los conserva.
 */

CREATE FUNCTION dbo.fn_familiares_con_acceso(@vinculo UNIQUEIDENTIFIER, @dia DATE)
RETURNS TABLE
AS
RETURN
    SELECT link.centro_id AS centro_id, link.id AS vinculo_id, link.residente_id AS residente_id, link.familiar_id AS familiar_id, fam.cuenta_id AS cuenta_id,
           fam.correo AS correo, fam.correo_confirmado_en AS correo_confirmado_en
      FROM dbo.residentes_familiares link
      JOIN dbo.familiares fam ON fam.id = link.familiar_id AND fam.centro_id = link.centro_id
      JOIN dbo.residentes resident ON resident.id = link.residente_id AND resident.centro_id = link.centro_id
      JOIN dbo.cuentas account ON account.id = fam.cuenta_id
     WHERE link.id = @vinculo AND link.desvinculado_en IS NULL AND resident.estado = 'ACTIVE' AND account.estado = 'ACTIVE'
       AND NOT EXISTS (SELECT 1 FROM dbo.suspensiones_residente suspension
                        WHERE suspension.residente_id = resident.id AND suspension.centro_id = resident.centro_id AND suspension.finalizada_en IS NULL)
       AND EXISTS (SELECT 1 FROM dbo.familiares_autorizaciones_cambios auth
                    WHERE auth.vinculo_id = link.id AND auth.centro_id = link.centro_id AND auth.estado_codigo = 'ACTIVA'
                      AND (auth.valida_hasta IS NULL OR auth.valida_hasta >= @dia)
                      AND auth.numero = (SELECT MAX(latest.numero) FROM dbo.familiares_autorizaciones_cambios latest WHERE latest.vinculo_id = link.id))
       AND EXISTS (SELECT 1 FROM dbo.ambitos_perfil scope
                    WHERE scope.cuenta_id = fam.cuenta_id AND scope.centro_id = link.centro_id AND scope.perfil_codigo = 'FAMILIAR' AND scope.estado = 'ACTIVE' AND scope.revocado_en IS NULL)
       -- Activación completada: sin invitación de alta, o con una ya usada (una invitación de alta aún viva o anulada sin usar quiere decir que la persona no llegó a entrar).
       -- Una sola subconsulta, no NOT EXISTS ... OR EXISTS ...: con el OR, SQL Server recorría la tabla entera por cada vínculo (ver la cabecera).
       AND ISNULL((SELECT MAX(CASE WHEN invitation.usada_en IS NULL THEN 0 ELSE 1 END) FROM dbo.invitaciones_acceso invitation
                    WHERE invitation.cuenta_id = fam.cuenta_id AND invitation.tipo = 'ALTA'), 1) = 1;
GO
