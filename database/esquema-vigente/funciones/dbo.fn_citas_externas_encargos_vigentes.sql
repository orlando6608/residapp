-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.

CREATE FUNCTION dbo.fn_citas_externas_encargos_vigentes(@hoy DATE)
RETURNS TABLE
AS
RETURN
    SELECT arrangement.centro_id AS centro_id, arrangement.cita_id AS cita_id, arrangement.ambito_codigo AS ambito_codigo, arrangement.vinculo_id AS vinculo_id, arrangement.numero AS numero
      FROM dbo.citas_externas_encargos arrangement
      JOIN dbo.citas_externas appointment ON appointment.centro_id = arrangement.centro_id AND appointment.id = arrangement.cita_id
      -- APPLY por vínculo: se parte de los pocos encargos y se mira el acceso de cada uno por su clave; calcularlo para todas las familias del sistema por cada cita era inviable.
      CROSS APPLY dbo.fn_familiares_con_acceso(arrangement.vinculo_id, @hoy) access
     WHERE arrangement.accion_codigo = 'ME_ENCARGO'
       AND arrangement.numero = (SELECT MAX(latest.numero) FROM dbo.citas_externas_encargos latest WHERE latest.cita_id = arrangement.cita_id AND latest.ambito_codigo = arrangement.ambito_codigo)
       AND arrangement.fecha_cita = appointment.fecha
       AND appointment.estado_codigo IN ('PROGRAMADA', 'CONFIRMADA_HOSPITAL')
       -- Solo mientras el modo es de la familia Y el personal no lo ha confirmado: confirmado, ya no hay nada «ofrecido».
       AND ((arrangement.ambito_codigo = 'TRANSPORTE' AND appointment.transporte_modo_codigo = 'FAMILIA' AND appointment.transporte_estado_codigo = 'PENDIENTE')
         OR (arrangement.ambito_codigo = 'ACOMPANANTE' AND appointment.acompanante_modo_codigo = 'FAMILIAR' AND appointment.acompanante_estado_codigo = 'PENDIENTE'));
GO
