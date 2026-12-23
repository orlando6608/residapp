# ADR 0008 — Varios centros en una base de datos y grupos empresariales

Estado: **propuesta** (2026-10-06, solo documentación). Pendiente de validación de CJ y del responsable de protección de datos. No se
ha tocado `src/` ni `database/`.

## Contexto

Se quiere que la misma aplicación y el mismo despliegue de Azure sirvan a un cliente con una residencia y a otro con cincuenta,
agrupadas bajo una misma empresa (`Grupo → Centros`), y que un centro o un grupo pueda pasar a su propia base de datos sin reescribir
la capa de acceso a datos.

Lo que ya hay (verificado el 2026-10-06):

- **El esquema es multi-centro por filas.** Todas las tablas de negocio llevan `centro_id NOT NULL` y las claves foráneas son
  compuestas `(centro_id, id)`: el motor impide referenciar filas de otro centro. Los identificadores son `UNIQUEIDENTIFIER`, así que
  mover un centro a otra base no genera colisiones.
- **Hay un único punto de conexión:** `SqlConnectionFactory`, con una sola cadena (`ConnectionStrings:ResidApp`), que usan 37
  clases de Infrastructure (repositorios, directorios y escritores) (Dapper, SQL a mano). No existe `ITenantProvider` ni nada equivalente.
- **Globales:** `cuentas` (con `sujeto_externo` único) y `centros`. `ambitos_perfil` une cuenta y centro (`centro_id NOT NULL`); una
  cuenta puede tener ámbitos en varios centros y elige uno activo.
- **La autorización la resuelve SQL**, no los claims (ADR 0007).
- **`PLATAFORMA` provisiona centros y no ve contenido clínico** (ADR 0006), y vive en un centro reservado porque toda la
  autorización trabaja con un centro.
- **No hay RLS.** La defensa es la capa de aplicación, las claves compuestas y los triggers.

## Decisión

1. **El tenant es el centro (`centro_id`).** No se renombra a «residencia» ni se añade ningún identificador de tenant paralelo. La
   opción «varias residencias en una base de datos» ya está cumplida a nivel de datos.
2. **El centro nunca viaja en claims del proveedor de identidad.** Sale del ámbito activo ya validado contra SQL (ADR 0007, punto 5).
3. **Sin borrado lógico genérico (`Activo`/`FechaBaja`).** El modelo ya es append-only/close-only con `estado` y triggers
   `no_delete`; un segundo mecanismo duplicaría el existente.
4. **Grupo empresarial** (cuando haya un cliente con varias residencias, no antes):
   - tabla `dbo.grupos (id, codigo, nombre_visible, estado, creado_en)` y `centros.grupo_id UNIQUEIDENTIFIER NULL` con clave foránea.
     Un cliente de una sola residencia queda con `grupo_id = NULL`;
   - **no** se añade `grupo_id` a ninguna tabla clínica: `centro_id` sigue siendo el único tenant de los datos;
   - **administrador de grupo, primera versión sin perfil nuevo:** una cuenta con ámbito `ADMINISTRACION` en cada centro del grupo.
     Funciona con el multi-ámbito actual y no rompe la regla «todo trabaja con un centro». Plataforma, al crear un centro dentro de un
     grupo, podrá conceder ese ámbito a los administradores del grupo (incremento posterior);
   - **vistas transversales del grupo** (informes entre residencias), solo si producto las pide: un ámbito propio, de solo
     agregados no clínicos, modelado como el centro reservado del ADR 0006. No son un salto de RLS sobre tablas clínicas.
5. **RLS por centro como segunda barrera, por fases.** El centro de la cookie del ámbito activo no es de fiar (no está firmada), así
   que `SESSION_CONTEXT` no lleva el centro sino el **sujeto verificado por el proveedor de identidad y el id del ámbito activo**,
   fijados en cada apertura de conexión en `SqlConnectionFactory` (el pool reutiliza conexiones) con `read_only`. El predicado
   (`seg.fn_centro_del_ambito`) comprueba en SQL que ese ámbito es de esa cuenta, que ambos están activos y que el ámbito es del
   centro de la fila: una cookie manipulada no sale de los ámbitos de la propia cuenta. La `SECURITY POLICY` lleva `FILTER` y `BLOCK`
   (insertar y actualizar) por tabla.
   - **Los predicados de RLS se aplican también a `dbo` y a sysadmin.** La función deja pasar a los miembros de `db_owner` (scripts,
     seeds y tests), así que la política queda **latente en cualquier entorno cuya aplicación se conecte como `db_owner`**. En Azure dev
     la aplicación ya usa un usuario sin `db_owner` y la política se aplica de verdad. Un `db_owner` puede desactivarla: protege de errores de la aplicación, no de
     quien administra la base.
   - **Segunda excepción, un rol para la tarea programada (script `0083`, 2026-10-31; ADR 0012).** La tarea del aviso de cambio de cita no tiene persona conectada ni
     ámbito, así que la función también deja pasar a los miembros del rol `residapp_tareas`, que nace sin miembros: lo ocupa un usuario aparte (`database/seguridad/crear_usuario_tarea_azure.sql`)
     que solo usa la tarea, con su propia cadena de conexión (`ConnectionStrings:ResidAppTareas`). El rol salta el filtro de centro pero solo con permisos por columnas sobre
     `envios_correo` y lo mínimo de `citas`, `citas_cambios` (con `DENY` sobre `motivo`), `residentes_familiares`, `familiares` (solo el correo), `residentes`,
     `suspensiones_residente` y `familiares_autorizaciones_cambios`; sin insertar, borrar ni leer tablas clínicas. La función no se puede modificar mientras la política la referencia
     (error 3729): el script quita la política, cambia la función y la recrea con los predicados leídos de `sys.security_predicates`, todo en una transacción y con comprobación;
     en un entorno con usuarios reales se aplica en ventana de mantenimiento. Toda tabla futura de la política queda sin filtro para este rol, y solo la frenan los permisos: hay que
     revisar sus permisos al añadir tablas. Lectura de privacidad: `docs/privacidad/tarea-correo-identidad-rls.md`.
   - **Las tablas clínicas no tienen ningún salto.** El «administrador global» ya existe como `PLATAFORMA` y, por el ADR 0006, no ve
     contenido clínico. Su salto se limita a las tablas que escribe al provisionar: `centros`, `unidades`, `cuentas`,
     `ambitos_perfil`, `ambitos_perfil_unidad` y `eventos_auditoria`.
     **Actualización 2026-11-04 (M1, scripts `0088` y `0090`; lectura de `dpo-residapp`).** El salto es por tabla y por operación, y nunca de UPDATE ni de DELETE: `eventos_auditoria`, solo
     INSERT (Plataforma no lee la auditoría de otros centros); `unidades`, `ambitos_perfil_unidad` y `administraciones_principales_cambios`, lectura e INSERT en cualquier centro (la lectura es
     necesaria para contar unidades, mostrar las Administraciones y numerar los cambios de principal); `logos_centro`, solo INSERT al dar de alta un centro (ni lee ni cambia los de centros ya creados). El INSERT
     exige un ámbito vigente de un perfil PLATAFORMA (cuenta activa, sujeto coincidente) y, donde la tabla tiene columnas de autor, que lleven la cuenta y el perfil del ámbito activo. El ámbito de
     Plataforma solo puede vivir en el centro reservado (disparador). El filtro es siempre por centro, nunca por unidad. El DELETE ya lo impiden los disparadores `INSTEAD OF` de `unidades`,
     `ambitos_perfil_unidad` y `administraciones_principales_cambios`. `centros`, `cuentas` y `ambitos_perfil` siguen sin política (el login las lee antes de elegir ámbito).
     Insertar en `unidades` y `ambitos_perfil_unidad` exige además un ámbito de ADMINISTRACION o PLATAFORMA (decisión de Orlando tras la revisión de calidad: un auxiliar o un familiar no puede darse una unidad). La hoja de
     acceso a otro centro (`vinculaciones_cuenta`) la ve alguien sin ámbito en ese centro y enseña los nombres de las unidades: lo resuelve el procedimiento `dbo.nombres_unidades_vinculacion` (`EXECUTE AS OWNER`, solo
     de una hoja viva y con el resumen de su código), no un salto de lectura en `unidades`.
   - El login lista los ámbitos de una cuenta antes de elegir centro: esas consultas (`cuentas`, `ambitos_perfil`) van en un modo de
     autenticación propio, fuera de las tablas clínicas.
   - El ámbito llega al factory por `ITenantContext` (puerto en Application; `RequestTenantContext` en Web lee el sujeto de
     `ISessionIdentityProvider` y el id de ámbito de la cookie). Sin ámbito, la conexión no lleva contexto y el usuario limitado no ve
     ninguna fila.
6. **Separación futura a otra base de datos: la unidad es el grupo, no el centro.** Un cliente grande puede querer su propia base. El
   resolvedor sería `centro → grupo → cadena de conexión`. No se construye ahora: sería una abstracción sin segundo destino.
   Cuando exista un caso real hará falta un **catálogo** (`cuentas`, `centros`, `grupos` y la entrada de `ambitos_perfil`) separado de
   las bases de datos de datos, porque las claves foráneas a `cuentas` no cruzan bases y el login necesita saber a qué base ir antes de
   conocer el centro. Tendrá su propio ADR.
7. **Regla desde ya:** ninguna consulta ni clave foránea nueva cruza centros fuera del perfil `PLATAFORMA`. Es lo que mantiene
   posible el punto 6.

## Acceso del grupo a datos clínicos

Decisión del usuario (2026-10-06): **un administrador de grupo no puede ver datos clínicos de varias residencias. Solo estructura y
agregados.** Si cada residencia es responsable del tratamiento de sus datos, esto evita la base jurídica y el contrato de encargo que
exigiría una lectura clínica transversal.

Consecuencias para el diseño:

- El ámbito de grupo (punto 4) se queda en agregados no clínicos y estructura; no se plantea ninguna variante con lectura clínica.
- Un administrador de grupo ve contenido clínico de un centro solo si tiene ahí un ámbito de un perfil clínico, como cualquier otra
  cuenta, y siempre un centro cada vez (el ámbito activo).
- Queda por definir, cuando se construya la vista de agregados, qué cifras entran y si necesitan un mínimo para no identificar a un
  residente en un centro pequeño. Es una decisión de producto de ese momento.

## Incrementos (cada uno con su encargo)

| # | Incremento | Condición para empezarlo |
|---|---|---|
| G0 | Este ADR y la actualización de `continuar-construccion.md` | — |
| G1 | RLS por centro. **Hecho (2026-10-06; `0030` y `0031` en `main` y aplicados a Azure de desarrollo, PR #1; tanda 1 del basal, `0032`, mergeada en el PR #2; tanda 2 del flujo clínico, `0033`, mergeada en el PR #3; tanda 3 de estructura, `0034`, PR #4 en `main` y aplicada en Azure; tanda 4a de cierres y familias, `0035`, PR #5 en `main`; tanda 4b de la autorización, `0036`, PR #6 en `main` y aplicada en Azure):** script `0030` sobre `residentes`, `eventos_asistenciales` y `familiares`; `ITenantContext` y `SESSION_CONTEXT` en `SqlConnectionFactory` (parámetro opcional: los tests siguen construyendo `new SqlConnectionFactory(cadena)`); `RlsCentroTests` (10 pruebas, suplantando un usuario sin login con `EXECUTE AS`). La aplicación entera se ha probado con un usuario sin `db_owner` (`database/seguridad/crear_usuario_aplicacion.sql`, variable `RESIDAPP_TEST_APP_CONNECTION_STRING`, paso nuevo del CI): los 68 tests funcionales pasan, aunque no crean filas en `familiares` ni en `eventos_asistenciales`. Las diez hijas que no tenían `centro_id` lo llevan ya (script `0031`, claves compuestas con su padre), así que todas las tablas de datos pueden recibir política. **Hecho en la 4b:** todas las tablas de datos con `centro_id` quedan cubiertas (`CoberturaRlsTests` ya solo lista las de diseño y las de provisión; `database/seguridad/comprobar_aislamiento.sql` comprueba las 55 con datos reales). **Activación en Azure hecha (PR #7):** la app de Azure dev se conecta como un usuario sin `db_owner` y la política se aplica de verdad; el despliegue aplica scripts con un administrador guardado en secretos de GitHub. **Pendiente:** prueba de CJ en dev; el salto de `PLATAFORMA` en las tablas de provisión | Aceptar este ADR |
| G2 | `grupos` y `centros.grupo_id` (script `0031`), alta de centro con grupo opcional en `/Plataforma`, con auditoría | Un cliente con varias residencias |
| G3 | Catálogo y resolvedor `centro → grupo → BD` | Un cliente que pida su propia base, con ADR propio |

## Permisos de escritura de la aplicación (`0091`, hallazgo M2, 2026-11-04)

La seguridad por filas decide **qué filas** ve y escribe la aplicación; no decide **qué operaciones** puede hacer en cada tabla. Hasta `0091`, `residapp_app` era `db_datawriter`: podía modificar y borrar en cualquier tabla, y lo único que lo impedía en las
inmutables eran los disparadores `INSTEAD OF`. Ahora el usuario es `db_datareader` más el rol `residapp_aplicacion` (el usuario se crea después de los scripts, así que los permisos van al rol, como en `residapp_tareas`, `0083`):

- INSERT en las 100 tablas de la aplicación; UPDATE solo donde el código actualiza (48; en `declaraciones_acceso_clinico` y `declaraciones_historial_traslado`, solo la columna `terminada_en`); DELETE solo en 12 tablas de configuración, borradores y credenciales (13 hasta el `0137`).
- Todo lo no concedido va con `DENY`, que gana a cualquier permiso heredado. Una tabla nueva no recibe permiso alguno hasta que un script la añada, y `PermisosAplicacionTests` obliga a declararlo: compara la matriz con los permisos
  efectivos y con el código de `src/`.
- **No cubre:** el INSERT (lo acotan las políticas por filas), qué columnas se actualizan en las tablas con UPDATE ni la autoría de lo insertado. Una purga futura se hace con un procedimiento `EXECUTE AS OWNER` (`0085`, `0089`), no quitando un `DENY`.
  Detalle y reversión de emergencia en `docs/privacidad/antes-de-datos-reales.md`, apartado 10.
- **Latido de las tareas** (`latidos_tareas`, script `0143`, 2026-12-22): tabla fuera de la seguridad por filas por diseño, porque no es de ningún centro ni lleva persona. La escribe la conexión principal
  (`residapp_aplicacion`: INSERT, UPDATE solo de las columnas de estado y nunca de `tarea`, DELETE denegado), no `residapp_tareas`, que no recibe nada nuevo y tiene la tabla denegada. Solo la lee la pantalla
  «Operación técnica» de Plataforma, que antes vuelve a comprobar el ámbito `PLATAFORMA`. Lectura de privacidad: `docs/privacidad/operacion-tecnica-plataforma-lectura-dpo.md`.
- **Cierre de sesiones terminadas** (`dbo.cerrar_sesiones_terminadas`, script `0144`, 2026-12-23): procedimiento `EXECUTE AS OWNER` que solo puede ejecutar `residapp_tareas`, con
  `dbo.sesiones` denegada a ese rol (SELECT, INSERT, UPDATE y DELETE); solo devuelve cuántas cerró. La aplicación no puede ejecutarlo (`PermisosAplicacionTests`).

## Consecuencias

- Hoy no cambia ningún comportamiento de la aplicación.
- Un cliente con una residencia y uno con cincuenta usan el mismo esquema; solo cambia cuántos centros hay y si tienen grupo.
- El riesgo de G1 es operativo (pool de conexiones, modo de autenticación, usuario sin `db_owner`), no de modelo. Por eso se prueba
  antes en la base de desarrollo, con dos centros sembrados.
