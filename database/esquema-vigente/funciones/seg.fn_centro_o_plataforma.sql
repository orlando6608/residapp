-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.
/*
 * M1 de la revisión de seguridad, segunda parte: las cuatro tablas «Provisión» (unidades, ambitos_perfil_unidad, administraciones_principales_cambios y logos_centro) pasan a la política
 * seg.pol_centro (ADR 0008). Son estructura de la organización, sin datos de residentes ni de familiares; hasta hoy solo las protegía el WHERE centro_id de cada consulta.
 * Lectura de dpo-residapp del 2026-11-04 (salto estrecho por tabla, decidido por Orlando).
 *
 * Plataforma (el personal de ResidApp) opera ENTRE centros al dar de alta un centro y al fijar su Administración principal, así que no se puede filtrar todo por el centro del ámbito.
 * El salto es el mínimo que hace el código hoy, por tabla y por operación (el ámbito de Plataforma ya solo puede vivir en el centro reservado: lo exige un disparador):
 *
 *   unidades ........................ Plataforma LEE e INSERTA en cualquier centro (cuenta sus unidades, lista sus nombres, crea la primera).
 *   ambitos_perfil_unidad ........... Plataforma LEE e INSERTA en cualquier centro; la fila ha de llevar como autora (concedido_por_cuenta_id) la cuenta del ámbito activo.
 *   administraciones_principales_cambios  Plataforma LEE (necesita el último número para numerar y para saber quién es principal) e INSERTA en cualquier centro; la fila lleva la cuenta
 *                                    y el perfil del ámbito activo. Ya es inmutable por disparador (TR_apc_immutable).
 *   logos_centro .................... Plataforma SOLO INSERTA (al dar de alta un centro); no lee ni cambia el logo de un centro ya creado. La lectura y los cambios son del centro del ámbito
 *                                    (la Administración de ese centro).
 *
 * Nadie salta UPDATE ni DELETE: los BLOCK AFTER UPDATE impiden mover o cambiar una fila ajena, y ver no es borrar porque las tres tablas que Plataforma puede VER de otros centros
 * ya prohíben el DELETE con disparadores INSTEAD OF (TR_units_no_delete, TR_pus_no_delete, TR_apc_immutable); logos_centro solo se ve en el centro propio. El filtro es siempre por centro, nunca por unidad: las comprobaciones de «al menos una Administración principal» y la numeración de cambios necesitan ver
 * todo el centro. Las funciones repiten el cuerpo (sin llamarse entre sí) para no enlazar con SCHEMABINDING, como hace 0088, y ninguna sirve de «salto genérico» para tablas futuras.
 *
 * Insertar en unidades o en ambitos_perfil_unidad exige además que el ámbito activo sea de ADMINISTRACION o de PLATAFORMA (decidido por Orlando, 2026-11-04, tras la revisión de calidad):
 * solo esos dos perfiles escriben ahí; una sesión de otro perfil (un auxiliar, un familiar) no puede darse una unidad. Leer las unidades sí lo hace cualquier perfil del centro.
 *
 * La hoja de acceso a otro centro (vinculaciones) la ve una persona que NO tiene ámbito en ese centro, y su resumen enseña los nombres de las unidades que se le ofrecen: con el filtro de
 * unidades esa lectura saldría vacía. dbo.nombres_unidades_vinculacion lo resuelve con la menor apertura posible: dado el resumen del código de una hoja VIVA (sin anular, sin canjear,
 * sin caducar) devuelve solo los nombres de sus unidades, ejecutándose como el propietario. Conocer el código de la hoja es lo que da derecho a leerlos. El permiso va a public
 * (no se puede conceder a los roles fijos, y este script se aplica antes de crear el usuario de la aplicación en CI): es inocuo, porque sin el código de una hoja viva no devuelve nada.
 *
 * Mantenimiento: las columnas que usan los predicados (centro_id, autor y perfil de cada tabla) quedan enlazadas al esquema; para cambiarlas hay que quitar antes la política, como con 0030.
 */

CREATE FUNCTION seg.fn_centro_o_plataforma(@centro_id UNIQUEIDENTIFIER)
RETURNS TABLE
WITH SCHEMABINDING
AS
RETURN
    SELECT 1 AS permitido
     WHERE IS_MEMBER(N'db_owner') = 1
        OR EXISTS (
            SELECT 1
              FROM dbo.ambitos_perfil ambito
              JOIN dbo.cuentas cuenta ON cuenta.id = ambito.cuenta_id
             WHERE ambito.id = TRY_CONVERT(UNIQUEIDENTIFIER, SESSION_CONTEXT(N'ambito_perfil_id'))
               AND cuenta.sujeto_externo = CONVERT(NVARCHAR(200), SESSION_CONTEXT(N'sujeto_externo'))
               AND ambito.estado = 'ACTIVE' AND ambito.revocado_en IS NULL
               AND cuenta.estado = 'ACTIVE'
               AND (ambito.centro_id = @centro_id OR ambito.perfil_codigo = N'PLATAFORMA'));
GO
