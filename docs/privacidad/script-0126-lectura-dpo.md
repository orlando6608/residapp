# Script 0126 (ADR 0020, PR 1): lectura de protección de datos del esquema

> **BORRADOR del agente `dpo-residapp`; lo valida una persona antes de usarlo con datos reales.** No soy el delegado de protección de datos designado ni abogado: es una segunda lectura, no un dictamen.
>
> Fecha: 2026-12-04. Rama leída: `esquema-vigente`. Lo leído: el borrador del esquema del 0126 (`diseno-0126.md`, fuera del repositorio), el ADR 0020, `unidades-dos-tipos-lectura-dpo.md` y la copia de lectura de `database/esquema-vigente/` (`centros`, `tipos_servicio_centro`, `unidades`, `modulos_centro`, `asistencia_centro`, `corregir_tipo_servicio_centro`, `fijar_horario_inicial_centro`, las funciones `seg.fn_*`) y la cabecera del `0113`. **Nada está construido.**
>
> Normas citadas de `normativa-local/` (`INDICE.md` generado el 2026-12-04): RGPD, versión consolidada a 2016-05-04. Texto consolidado, no la versión oficial.

## Conclusión

El esquema es admisible con condiciones. Ninguna de las ocho primeras cuestiones es inadmisible. Nada de lo propuesto crea un tratamiento nuevo de datos de personas atendidas: todo es estructura del centro y datos seudonimizados de quien opera (cuentas).

Lo más importante: **el paso intermedio de la pregunta 5 solo es admisible si la base impide que un centro tenga dos servicios vigentes a la vez** (hoy el borrador lo deja por convención, no por regla). Y hay dos huecos que cerrar en la constancia de las unidades (pregunta 3): que nadie pueda escribir a mano una línea `ALTA` retroactiva en una unidad anterior al script, y qué ve Plataforma de las líneas de la Administración.

## Resumen

| # | Pregunta | Veredicto |
| --- | --- | --- |
| 1 | `ALTA_CENTRO` sin petición | Admisible con condiciones |
| 2 | Columnas de la petición y `PETICION_CENTRO` ya en el 0126 | Admisible con condiciones |
| 3 | Línea `ALTA` de cada unidad, también la de la Administración | Admisible con condiciones |
| 4 | P2 apaga la asistencia con autora Plataforma | Admisible con condiciones; sí debe dejar `ATTENDANCE_CENTER_OFF` |
| 5 | Reglas de la asistencia miran «centro con el servicio» | Admisible como paso intermedio, con una condición en la base |
| 6 | Una sola auditoría por corrección del centro | Admisible |
| 7 | Lista T1 sin seguridad por filas | Admisible; una cosa que quitar (opcional) y otra que vigilar |
| 8 | Cerrar `tipos_servicio_centro` y verla junto a T2 | Admisible con condiciones |

## 1. `ALTA_CENTRO` sin petición del centro

**Admisible con condiciones.** El punto 3 del ADR («cada alta o baja de un servicio es una línea… y la petición del centro») no exige la petición aquí si se aclara que habla de servicios que se añaden o se dan de baja **después** de crear el centro. Ya lo dice el apartado «Decidido antes del script», punto 5: el servicio del alta va con el centro «en una transacción» y el segundo se añade «con la petición del centro».

**Por qué.** RGPD art. 28.3.a: el encargado trata «únicamente siguiendo instrucciones documentadas del responsable». Para el servicio inicial, la instrucción documentada es el contrato y el alta del centro, que hoy no tiene referencia ni canal en ninguna tabla (`CENTER_CREATE` no los lleva). Exigirla solo en esta línea inventaría un dato que el acto principal no tiene, y obligaría a ResidApp a rellenar una referencia ficticia (art. 5.1.d, exactitud).

**Condiciones para el script.**

1. Aclarar el punto 3 del ADR en una frase («los servicios posteriores al alta del centro»); si no, el ADR y el esquema se contradicen.
2. Reglas por `CHECK`: las tres columnas de petición son **todas nulas o todas rellenas**, y rellenas **si y solo si** el motivo es `PETICION_CENTRO`. Así `ALTA_CENTRO` no puede llevar una petición a medias.
3. `ALTA_CENTRO` solo como primera línea de un centro, con `vigente = 1`, y solo puede escribirla P1 (disparador que lo compruebe, no solo el procedimiento).
4. **P1 debe comprobar «sin ninguna línea» en T1, no en T2.** Los centros que ya existen tendrán fila en T1 y ninguna en T2 (decisión 1 del ADR): si P1 mirase T2, se podría llamar a P1 sobre un centro existente.
5. El disparador de secuencia de T2 debe admitir que la primera línea de un centro anterior al script sea `ERROR_DE_ALTA` sin línea previa (como hizo `TR_tsc_valid` del 0113, que parte de «RESIDENCIA» si no hay fila). Si no, P2 no podrá corregir los centros que ya existen.
6. La cuenta, el perfil y el momento del alta sí se guardan (como hoy en `tipos_servicio_centro`).

## 2. Columnas de la petición y motivo `PETICION_CENTRO` desde ya

**Admisible con condiciones.** Las columnas vacías no tratan ningún dato. Evitar reestructurar una tabla inmutable y con seguridad por filas es una ventaja real. No contradice el art. 25.2 RGPD («solo sean objeto de tratamiento los datos personales que sean necesarios») porque no hay dato.

**Condiciones.**

1. Ninguna columna más «por si acaso»: nada de texto libre, notas ni nombres del contacto del centro. Solo las tres (referencia que asigna ResidApp, canal de la lista cerrada de `modulos_centro`, fecha de recepción) con `solicitud_recibida_en <= cambiado_en`, como `CK_mc_solicitud`.
2. Hasta el 0127 ningún procedimiento escribe `PETICION_CENTRO`, y la aplicación no puede insertar en T2 (DENY). Una prueba debe demostrarlo.
3. En T4 las columnas de petición no tienen motivo propio (solo `ALTA` y `ERROR_DE_ALTA`): déjalas «todas nulas o todas rellenas» y que el 0127 añada la regla de cuándo son obligatorias. No inventes ahora un motivo más.
4. Índice único de la referencia por centro (como `UX_mc_referencia`), con filtro por no nulo en T4.
5. El 0127 necesitará su propia lectura mía: qué ve el centro de una petición y cuánto se conserva.

## 3. Línea `ALTA` de cada unidad nueva, también la de la Administración

**Admisible con condiciones.** Es coherente con mi lectura previa (apartado 6.1: «en las unidades que toman el tipo solas, el autor puede ser la Administración»). Es un dato personal seudonimizado más (id de cuenta de un profesional), como en `zonas_centro` y `modulos_centro`, y de una tabla inmutable con clave ajena a `cuentas`.

**Matiz que conviene saber.** Esa misma cuenta, perfil y momento ya los guarda `UNIT_CREATE` en la auditoría (`SqlCenterStructureRepository.cs:70`). La línea `ALTA` no aporta el autor, aporta el **tipo original** (para que tras una corrección se sepa de qué se corrigió) y el número 1 de la serie. Es admisible duplicar la cuenta por uniformidad, pero:

**Condiciones.**

1. **Plazo sin decidir, apuntado.** Añadir T2, T4 y `tipos_servicio_centro` a `expurgo-y-supresion.md` y a `antes-de-datos-reales.md` como «plazo sin decidir; un expurgo exigirá un procedimiento escrito» (como dice el 0113). Con la clave ajena a `cuentas`, hoy esas cuentas no se pueden borrar: es el mismo problema que ya tienen las tablas existentes (RGPD art. 5.1.e y 17), no uno nuevo, pero hay que anotarlo.
2. **Que nadie escriba una `ALTA` retroactiva.** La Administración tiene INSERT en T4. Un disparador debe exigir que una línea `ALTA` solo se inserte si la unidad **no tiene ninguna línea** y su `cambiado_en` es **igual a `unidades.creado_en`** (la aplicación ya usa el mismo `occurredAt` para ambos, `SqlCenterStructureRepository.cs:60-70`). Así una cuenta de Administración no puede atribuirse ni atribuir a otra una alta de una unidad anterior al script, que debe quedar sin línea («anterior al script»). El predicado de seguridad por filas ya impide firmar con la cuenta de otro (`fn_estructura_escribe`).
3. **Qué ve Plataforma de T4.** «Seguridad por filas como T2» da a Plataforma las líneas de **todas** las unidades, incluidas las `ALTA` de la Administración de otros centros, con la cuenta de cada persona. El ADR (punto 8) dice que Plataforma ve de cada unidad «nombre, tipo, estado y fecha». **Recomendable:** que Plataforma lea de T4 solo las líneas firmadas por Plataforma (su propia actuación), con un predicado propio; si es demasiado, que **ninguna pantalla** enseñe a Plataforma la cuenta de una línea de la Administración. [Decidir: Orlando.]
4. Perfil de la línea: `ADMINISTRACION` o `PLATAFORMA`, con `CHECK`.
5. La línea y la unidad en la misma transacción (ya previsto).

## 4. P2 apaga la asistencia con una fila cuya autora es Plataforma

**Admisible con condiciones, y sí debe dejar `ATTENDANCE_CENTER_OFF`.**

**Por qué es admisible.** Apagar reduce el tratamiento; Plataforma no puede encenderla. El encendido es una declaración del centro (informó, hizo la EIPD: `confirma_informada`, `confirma_eipd`), que Plataforma no puede hacer por él. Apagar por una corrección de error de alta es una consecuencia técnica del cambio y la hace el encargado dentro de su instrucción (art. 28.3.a).

**Por qué debe dejar `ATTENDANCE_CENTER_OFF` además de la de la corrección.**

- Hoy cada fila de `asistencia_centro` tiene su auditoría con el id de la fila (`SqlAttendanceRepository.cs:110`) y la pantalla y las pruebas cuentan con esa pareja (`AuditoriaModels.cs:58-59`, `AsistenciaCasosDeUsoTests.cs:510`). Una fila sin su auditoría rompe la pareja.
- La auditoría de la corrección va «sin el tipo»: por sí sola no dice que la asistencia se apagó. La Administración del centro, que es la responsable del interruptor, debe poder ver quién la apagó y cuándo (art. 5.2, responsabilidad proactiva; art. 32).
- Coste: una línea más en la misma transacción, con la cuenta y el perfil `PLATAFORMA`, `recurso_id` = id de la fila del interruptor. No lleva el tipo.

**Condiciones para el script.**

1. Ampliar `CK_asc_perfil` solo así: `perfil = 'ADMINISTRACION' OR (perfil = 'PLATAFORMA' AND activa = 0 AND confirma_informada = 0 AND confirma_eipd = 0)`. Plataforma **solo apaga**.
2. Disparador: una fila con perfil `PLATAFORMA` solo la inserta quien tiene permisos de dueño (es decir, P2), no la aplicación. La seguridad por filas de `asistencia_centro` (`fn_centro_del_ambito`) ya bloquea a una sesión de Plataforma, pero que no dependa de eso.
3. **Orden dentro de P2.** `TR_asc_reglas` hoy exige que el centro sea de Centro de Día. Si P2 cambia primero la lista y luego inserta la fila, el disparador rechazará la fila. O se inserta la fila antes de cambiar T1, o el disparador acepta apagados sin exigir el servicio. Que lo decida ingeniería; que haya una prueba.
4. Si la pantalla «Ajustes» de asistencia muestra quién cambió el interruptor, comprobar que sabe pintar «Plataforma» sin romper (a verificar en el código).

## 5. Las cuatro reglas de la asistencia miran «el centro tiene el servicio vigente»

**Admisible como paso intermedio, con una condición en la base.** Mientras ningún centro pueda tener dos servicios, la conducta es la de hoy y no se trata nada nuevo. Mi lectura previa (apartado 1.2) pedía las reglas por persona; el riesgo que quería evitar (anotar asistencia a quien está en la unidad de residencia) **solo existe si hay un segundo servicio**. El orden «primero las reglas por persona, o a la vez que la vía del segundo servicio» es el que lo protege.

**Condiciones.**

1. **Que sea la base quien impida el segundo servicio, no la falta de pantalla.** El borrador dice «ningún centro puede tener todavía dos servicios (no hay vía)», pero T1 solo tiene la regla «ningún centro se queda sin servicio vigente». Añadir en el 0126 la regla contraria: **como mucho un servicio vigente por centro** (disparador en T1; el 0127 la levanta a la vez que añade las reglas por persona). Sin ella, una fila puesta a mano por el dueño reabre el riesgo del apartado 1.2.
2. El cambio de servicio en P2 debe hacerse con **una sola sentencia** `UPDATE` sobre T1 (con `CASE`), no con dos: con dos, las reglas «al menos uno» y «como mucho uno» fallarían en el paso intermedio.
3. Dejarlo escrito en la cabecera del 0126: «provisional; 0127 trae las reglas por persona antes de que ningún centro pueda tener dos servicios». Y que la lectura de la asistencia (`RequireDayCenterAsync`) pase también a leer T1 sin cambiar su conducta. Las reglas de lectura del punto 14 del ADR («leer no exige que el centro siga teniendo el servicio») llegan con el 0127.
4. Ningún centro real ni dato real mientras no estén los dos PR (ya es así: el ADR no autoriza datos reales).

## 6. Una sola auditoría `CENTER_SERVICE_TYPE_CHANGE` por corrección del centro

**Admisible.** La auditoría dice quién y cuándo; el detalle por unidad está en T4, que el centro ve con seguridad por filas. Una por unidad multiplicaría líneas sin aportar y haría visible, si llevase `unidad_id`, un mapa de unidades. Sin el tipo, como hoy.

**Condiciones.** Todas las líneas de T2 y T4 de esa corrección con el **mismo** `cambiado_en` y la misma cuenta que la auditoría, para poder reconstruir el conjunto. `recurso_id` = la línea de T2 del servicio nuevo, como dice el borrador. Para la corrección **unidad a unidad** del 0127 sí hará falta una auditoría por unidad: acción nueva, con su lectura mía.

## 7. La lista T1 sin seguridad por filas

**Admisible.** Lo que expone es lo mismo que exponía la columna `centros.tipo_de_servicio` (sin seguridad por filas, para el selector de ámbito y las invitaciones) y sigue sin ser dato de ninguna persona: centro, servicio y si está vigente. RGPD art. 25.2 (accesibilidad por defecto): se queda en lo mínimo.

- **Qué quitar (opcional, decidir antes del 0127).** `vigente` y el «no se borra ninguna fila» dejan visible a **cualquier sesión de la aplicación**, de cualquier centro, que un centro dio de baja un servicio. No es un dato personal, pero es información comercial del centro que hoy no está en ninguna tabla abierta. Si T1 solo tuviera filas de servicios vigentes, y el historial viviera solo en T2 (con seguridad por filas), esa información no se expondría. Si se prefiere mantener la fila, es aceptable con el 0126 (nunca hay bajas todavía).
- **Qué no poner.** Ninguna cifra (número de unidades, de personas), ninguna fecha, cuenta ni petición. Comprobarlo con una prueba de columnas, como se hace con otras tablas.
- DENY de INSERT, UPDATE y DELETE a la aplicación y nada para `residapp_tareas`: correcto.

## 8. Cerrar `tipos_servicio_centro`, conservarla y verla junto a T2

**Admisible con condiciones.** Es prueba de lo contratado; borrarla sería perder constancia sin base (art. 5.2 y 28.3.a).

**Condiciones.**

1. El disparador que rechaza toda inserción **no debe tener excepción para el dueño** (sin `IS_MEMBER(N'db_owner')`), y debe sustituir a `TR_tsc_valid`, que lee `centros.tipo_de_servicio` y bloquearía retirar la columna.
2. No se copian las filas antiguas a T2: sin inventar autores ni motivos.
3. La pantalla de Plataforma debe **ordenar por fecha** (`cambiado_en`), no por `numero`: los números de las dos tablas son independientes y se pisan. Y debe decir que una fila es «anterior al 0126» o equivalente.
4. Seguridad por filas sin cambios: el centro ve las suyas y Plataforma todas. Si la unión se hace en una vista, que no la ejecute el dueño.
5. Plazo de conservación de la tabla antigua, sin decidir, apuntado junto a T2 y T4.

## 9. Otras cosas del borrador

1. **Columna `unidades.tipo_de_servicio`: sin valor por defecto que se quede** tras migrar (mi lectura previa, 9.1.2) y con la comprobación de que el centro reservado `PLATAFORMA` **no tiene unidades**; si las tuviera, la migración debe parar con un mensaje claro en vez de dejar nulos. En binario SQL Server ignora los espacios finales al comparar (lo comenta el 0113, línea 24): añadir en los `CHECK` la comprobación de que el valor es el canónico, o que los procedimientos lo normalicen como hace el 0113, y que `unidades` no admita `'RESIDENCIA '`.
2. **`DENY UPDATE (tipo_de_servicio)`** para la aplicación en `unidades`: bien, y probar que sigue pudiendo cambiar nombre y estado.
3. **Disparador de defensa al cambiar el tipo** (unidad sin intervalos y última línea `ERROR_DE_ALTA`): lee los intervalos con bloqueo por el índice `UX_units_center_id` (ADR, consecuencias), con prueba de concurrencia. Si la unidad no tiene línea de constancia («anterior al script»), P2 y el 0127 deben crear la línea `ERROR_DE_ALTA` sin exigir una `ALTA` previa.
4. **P1 y P2 (permisos del dueño):** comprobar `SESSION_CONTEXT` y la cuenta como hace el 0113 (líneas 13 a 21 del procedimiento actual); códigos de error cerrados, sin explicar por qué (no decir si el centro tiene personas, solo que no se puede); sin cifras en las respuestas; EXECUTE solo para la aplicación.
5. **Códigos de error:** el 0113 usa `CENTER_SERVICE_TYPE_*` y `ApplicationResult.cs:150-162` los traduce; los nuevos deben traducirse sin detalle y sin nombrar personas.
6. **Permisos por T4 y la matriz de `0091`:** incorporar T1, T2 y T4 a la matriz y a su prueba de cobertura (consecuencias del ADR). Nada para `residapp_tareas`.
7. **Migración sin tocar datos de personas.** Verificar solo con lecturas; antes de datos reales, comprobar con cada centro que no use una unidad de una «Residencia» como unidad de día (decisión 1 del ADR).
8. **Familiares y personas:** P2 lee `residentes` y `familiares` con `READCOMMITTEDLOCK` y solo devuelve éxito o fallo. Bien: no se debe distinguir «tiene residentes» de «tiene familiares».
9. **Plataforma ve más centros que antes:** con T2 y la tabla antigua, Plataforma ve la cuenta de operadores de todos los centros; es lo que ya pasa con `modulos_centro`. Sin novedad, pero consta.
10. **Documentos a actualizar al construirlo** (ya en el ADR): `expurgo-y-supresion.md`, `antes-de-datos-reales.md` (§9), la política del portal y `Views/Home/Privacy.cshtml`. El 0126 por sí solo no cambia lo que ve nadie; no hace falta tocar la información a personas.

## Qué debe validar una persona

- Que para el servicio inicial basta la instrucción del contrato y el alta (pregunta 1) y cómo recoge el contrato los servicios.
- Que apagar la asistencia por parte del encargado queda dentro de la instrucción del responsable (pregunta 4).
- Plazo de conservación de T2, T4 y la tabla antigua, y si hay que bloquear o borrar al vencer (RGPD art. 5.1.e; LOPDGDD art. 32).
- Si el centro, al abrir un segundo servicio, revisa su EIPD y su registro de actividades (RGPD art. 35.11, 30): sigue siendo cosa del 0127.

## A verificar o decidir

- **[Decidir: Orlando]** Si Plataforma lee de T4 solo sus propias líneas (pregunta 3, condición 3).
- **[Decidir: Orlando]** Si T1 conserva las filas de servicios dados de baja o solo las vigentes (pregunta 7).
- **[A verificar en el código]** Que `Ajustes` de asistencia y `AuditoriaModels` aceptan una fila del interruptor con autora Plataforma (pregunta 4).
- **[A verificar en el código]** Que `unidades.creado_en` y la línea `ALTA` comparten el mismo instante en todas las rutas de creación de unidades, incluida la de Plataforma al dar de alta el centro (pregunta 3).
- Lo que sigue pendiente del ADR 0020 y no cambia por este script: plazos, estancias temporales (CJ), responsable único, autoridad competente y ENS.

## Segunda lectura (2026-12-04): el script construido

> **BORRADOR del agente `dpo-residapp`; lo valida una persona antes de usarlo con datos reales.** Segunda lectura, no dictamen. Lo leído: `database/scripts/0126_servicios_centro_tipo_unidad.sql` entero (690 líneas), el ADR 0020 (apartados «Decidido antes del script» y «Decidido al construir el 0126»), `SqlCenterServiceTypes.cs`, `SqlPlatformCenterRepository.cs` (líneas 75 a 147), `SqlCenterStructureRepository.cs` (líneas 56 a 77), `SqlAttendanceRepository.cs`, `ApplicationResult.cs` (150 a 167), `AdministrativeAudit.cs`, la vista `_TipoServicioCentro.cshtml` y las pruebas `TipoServicioCentroTests.cs`, `RlsCentroTests.cs`, `PermisosAplicacionTests.cs`, `CoberturaRlsTests.cs` y `TareaCorreoRlsTests.cs`. **No he ejecutado el script ni las pruebas**: lo que digo de ellas sale de leer su código. Las líneas citadas son del script salvo que se indique otro fichero.

### Conclusión

El script cumple, en lo esencial, lo que pedí: la base impide el segundo servicio, Plataforma solo lee de la constancia de las unidades lo que firma Plataforma, la lista no guarda más que centro y servicio, la constancia antigua queda cerrada incluso para el dueño y Plataforma apaga la asistencia dejando su `ATTENDANCE_CENTER_OFF`. Los cuatro cambios de ingeniería son admisibles. **No hay nada que impida fusionar el PR 1 desde el punto de vista de la protección de datos**, con estos matices, de más a menos importantes:

1. **Hueco menor en la línea `ALTA` de las unidades (condición 3.2).** El disparador cumple lo que escribí, pero lo que escribí no basta para el fin que buscaba (que nadie se atribuya el alta de una unidad anterior al script). Un `ALTA` con `cambiado_en = unidades.creado_en` y el tipo actual de la unidad **pasa** en una unidad anterior al script, porque el firmante conoce ambos valores. La Administración del centro tiene `INSERT` en la tabla; el predicado de seguridad por filas solo le impide firmar con la cuenta de otra persona, no le impide atribuirse el alta de una unidad que no creó. La prueba que lo cubre (`TipoServicioCentroTests.cs:888-916`, «Nadie se atribuye el alta…») solo prueba el instante de ahora y un tipo equivocado; no prueba el caso que pasa. Es un fallo mío al formular la condición.
2. **La Administración no ve el `ATTENDANCE_CENTER_OFF` de Plataforma en su pantalla de auditoría.** El script lo escribe bien, pero `ATTENDANCE_CENTER_ON` y `_OFF` no están en `AdministrativeAudit.Actions` (`src/ResidApp.Domain/Audit/AdministrativeAudit.cs`: solo está `CENTER_SERVICE_TYPE_CHANGE`, línea 55), y `SqlAdministrativeAuditDirectory` filtra por esa lista. Mi razón para exigir la auditoría («la Administración, responsable del interruptor, debe poder ver quién la apagó y cuándo») queda cumplida en la base y no en la pantalla. Ocurre igual con el encendido por la propia Administración: no es nuevo, pero ahora importa más porque lo apaga un tercero.
3. Tres faltas pequeñas de endurecimiento (índice único de la referencia, `ALTA_CENTRO` solo con la lista vacía, columnas de petición de la constancia de las unidades): ninguna es explotable por la aplicación hoy.

### Tabla de condiciones

Estados: **cumple**, **cumple en parte**, **no cumple**, **0127** (queda para el segundo PR, de acuerdo con la decisión a).

| Pregunta y condición | Estado | Dónde / qué falta |
| --- | --- | --- |
| 1.1 Aclarar el punto 3 del ADR («posteriores al alta del centro») | cumple | ADR 0020, punto 3: «cada alta o baja de un servicio **posterior al alta del centro**… El servicio con el que nace el centro lleva su línea (`ALTA_CENTRO`) sin petición». |
| 1.2 Petición: todas o ninguna, y solo con `PETICION_CENTRO` | cumple | `CK_scc_peticion` (101 a 106), con cada `IS NOT NULL` explícito. |
| 1.3 `ALTA_CENTRO` solo primera línea del centro, vigente, y solo P1, por disparador | cumple en parte | Primera línea y vigente: `CK_scc_alta_centro` (99) y `TR_scc_valid` (128 a 132). «Solo P1» se impone con `db_owner` (122), no con una regla de datos: un dueño puede escribir una `ALTA_CENTRO` huérfana de otro servicio en un centro anterior al script (línea sin cambio de lista que la acompañe; después bloquearía la corrección de ese centro). Arreglo de una línea: en `TR_scc_valid`, rechazar `ALTA_CENTRO` si el centro ya tiene filas en `servicios_centro` (P1 escribe la línea antes que la lista, 550 a 552, así que no lo rompe). |
| 1.4 P1 mira la lista, no la constancia | cumple | 546 (`servicios_centro` con `UPDLOCK, HOLDLOCK`). |
| 1.5 Primera línea `ERROR_DE_ALTA` sin línea previa | cumple | `numero > 1` es lo único que exige la anterior, en `TR_scc_valid` (133 a 138) y en `TR_tsu_valid` (297 a 302); P2 usa `ISNULL(MAX)+1` (626, 630, 639). Prueba `:828`. |
| 1.6 Cuenta, perfil y momento guardados | cumple | `NOT NULL` en ambas constancias; `CK_scc_perfil` solo `PLATAFORMA`. |
| 2.1 Solo las tres columnas de petición, `solicitud_recibida_en <= cambiado_en` | cumple | 89 a 91 y 273 a 274. Sin texto libre. |
| 2.2 Hasta el 0127 nada escribe `PETICION_CENTRO`; la aplicación no inserta en la constancia del centro; hay prueba | cumple (centro) / **0127** (unidades) | Constancia del centro: 126 a 127, `DENY` 678, pruebas `:851-886` (incluye una petición completa rechazada) y `PermisosAplicacionTests`. En `tipos_servicio_unidad` la aplicación **sí** tiene `INSERT` y las columnas de petición se admiten con perfil `PLATAFORMA` (269 a 274). Ningún código las escribe, pero la base lo permitiría hasta el 0127. Opción barata: que `TR_tsu_valid` las rechace ahora y el 0127 lo levante; o aceptarlo, porque lo que se escribiría es estructura firmada por una cuenta de Plataforma y no hay pantalla. |
| 2.3 En la constancia de unidades, todas o ninguna, sin motivo propio | cumple | `CK_tsu_peticion` (269 a 274). |
| 2.4 Índice único de la referencia por centro (como `UX_mc_referencia`), filtrado por no nulo en la constancia de unidades | **no cumple** | No hay índice en ninguna de las dos constancias (solo `UX_scc_numero` y `UX_tsu_numero`). Como nadie escribe petición hasta el 0127, **puede ir en el 0127**, pero antes de la primera petición real. |
| 2.5 Lectura mía del 0127 (qué ve el centro de una petición, cuánto se conserva) | 0127 | Sigue pendiente. |
| 3.1 Plazo sin decidir, apuntado | cumple | `expurgo-y-supresion.md:82` y `antes-de-datos-reales.md:338`. |
| 3.2 Nadie escribe una `ALTA` retroactiva | **cumple en parte** | Ver la conclusión, punto 1. `TR_tsu_valid` (289 a 294) exige instante igual a `unidades.creado_en`, tipo igual y ninguna otra línea; el instante y el tipo de una unidad anterior al script los conoce quien la lee. Arreglos posibles, a elegir por ingeniería: (a) exigir además que `cambiado_en` sea reciente respecto al reloj de la base (por ejemplo, no anterior a unos minutos; el alta y la unidad se escriben en la misma petición); (b) exigir que `unidades.creado_en` sea posterior al momento de aplicar el 0126 (la fecha de creación de la tabla en `sys.tables`, o una fila de referencia); (c) aceptarlo como residual hasta datos reales. Cualquiera necesita su prueba (unidad anterior, instante y tipo correctos: debe rechazarse). Riesgo real: atribución falsa de una creación a una cuenta de la Administración del propio centro; no expone datos. |
| 3.3 Plataforma lee solo las líneas firmadas por Plataforma | cumple | `seg.fn_tipo_unidad_visible` (308 a 324): el centro del ámbito ve todas las suyas, Plataforma solo `@perfil_autor = 'PLATAFORMA'`. Pruebas `RlsCentroTests.cs:562-613` y `CoberturaRlsTests.cs`. Escritura sigue con `fn_estructura_escribe`. |
| 3.4 Perfil `ADMINISTRACION` o `PLATAFORMA` con `CHECK` | cumple | `CK_tsu_perfil` (267), y además `ERROR_DE_ALTA` solo `PLATAFORMA`. |
| 3.5 Línea y unidad en la misma transacción | cumple | `SqlCenterStructureRepository.cs:59-73` y `SqlPlatformCenterRepository.cs:93-106`, ambos con transacción. Las dos rutas de creación de unidades (la importación pasa por `CreateUnitAsync`) copian `unidades.creado_en`, así que la comprobación de mi «A verificar» queda hecha. |
| 4.1 `CK_asc_perfil`: Plataforma solo apaga | cumple | 334 a 336, literal. |
| 4.2 Fila de Plataforma solo por quien tiene permisos de dueño | cumple | 348; prueba `:1267`. |
| 4.3 Orden dentro de P2 | cumple | La fila va primero (617 a 618) y apagar no exige el servicio (346: solo `activa = 1`). |
| 4.4 Pantalla de ajustes sabe pintar «Plataforma» | cumple | La pantalla de ajustes (`ReadCenterAsync`, 74-82) no muestra autor, solo estado y número. |
| 4.5 (mía, sobre la auditoría) `ATTENDANCE_CENTER_OFF` con la misma pareja fila/auditoría | cumple en la base; **falta en pantalla** | 619 a 620 y prueba `:1239-1265`. No está en `AdministrativeAudit.Actions`: ver decisión D2. |
| 5.1 La base impide dos servicios | cumple | `TR_sc_reglas` (167 a 170): cada centro tocado se queda con exactamente uno; prueba `:1055-1087`. Los centros que nadie toca no se comprueban (ver observación 3). |
| 5.2 Cambio de servicio con un solo `UPDATE` | cumple | 634. |
| 5.3 Cabecera «provisional hasta el 0127» y la lectura de la asistencia sobre la lista | cumple | Cabecera 28 a 30; `SqlAttendanceRepository.cs:58, 78, 464`. Las reglas de lectura del punto 14 del ADR, al 0127. |
| 5.4 Ningún dato real hasta los dos PR | cumple | Consta en el ADR (punto 24). |
| 6 Una auditoría por corrección, mismo instante y cuenta, `recurso_id` = línea del servicio nuevo | cumple | `@ahora` y `@cuenta_id` en todas las filas (609 a 646); `recurso_id = @linea` (646). Una auditoría por unidad, al 0127. |
| 7 Lista sin seguridad por filas, solo centro y servicio, sin `vigente` | cumple | 68 a 73; prueba de columnas `:1055-1060`; `DENY` 677; `TareaCorreoRlsTests.cs:202-228` (sin nada para `residapp_tareas`). Decisión c aplicada. |
| 8.1 Disparador que cierra la constancia antigua, sin excepción de dueño; sustituye a `TR_tsc_valid` | cumple | 662 a 666, sin `IS_MEMBER`; prueba `:1039-1053`. |
| 8.2 No copiar filas antiguas | cumple | |
| 8.3 Ordenar por fecha y marcar «anterior al 0126» | cumple (orden) / **0127** (marca) | `SqlCenterServiceTypes.cs:40-47` ordena por `ChangedAt`; la vista no enseña el número (`_TipoServicioCentro.cshtml:43-49`), así que la colisión de números no se ve. La marca va al 0127: ver la revisión del cambio 3. |
| 8.4 Seguridad por filas sin cambios; la unión no la hace el dueño | cumple | La unión es una consulta de la aplicación con la sesión de Plataforma, no una vista. |
| 8.5 Plazo de la tabla antigua apuntado | cumple | Mismos dos ficheros que 3.1. |
| 9.1 Columna del tipo sin valor por defecto; el centro reservado sin unidades; valor canónico | cumple | 61 a 62, 194 a 204 (`DATALENGTH = 2 * LEN`), y los procedimientos normalizan (539, 584). Prueba `:918`. |
| 9.2 `DENY UPDATE (tipo_de_servicio)` y que nombre y estado sigan | cumple | 681; `PermisosAplicacionTests` (nombre sigue, tipo da 230). |
| 9.3 Disparador de defensa del tipo, con bloqueo y prueba de concurrencia | cumple en lo que usa el 0126 / **0127** | `TR_units_service_type_guard` (223 a 243) con `READCOMMITTEDLOCK`. En el 0126 solo cambia el tipo P2, con el centro bloqueado (`XLOCK`, 589) y sin personas, y hay pruebas de concurrencia (`:720, 744, 945, 1199`). El bloqueo por `UX_units_center_id` de la corrección unidad a unidad, al 0127. |
| 9.4 P1 y P2 comprueban sesión y cuenta; códigos cerrados; sin cifras; `EXECUTE` solo la aplicación | cumple | 528 a 538, 573 a 583, `GRANT` 684 a 685. Pruebas `:602, 644, 984`. |
| 9.5 Códigos traducidos sin detalle | cumple | `ApplicationResult.cs:150-167`. Los códigos de defensa (51191 a 51198) no tienen texto propio: solo salen de escrituras a mano, y caerían en un error genérico. |
| 9.6 Matriz del 0091 y su prueba de cobertura | cumple | `PermisosAplicacionTests` (`SoloProcedimientos`) y `CoberturaRlsTests`. |
| 9.7 Migración sin tocar datos de personas | cumple | Solo `centros`, `unidades` (columna nueva) y las tablas nuevas. |
| 9.8 P2 lee personas con `READCOMMITTEDLOCK` y solo devuelve éxito o fallo | cumple | 600 a 603. |
| 9.10 Documentos | cumple en `expurgo-y-supresion.md` y `antes-de-datos-reales.md`; política del portal y `Privacy.cshtml`: no hace falta en el PR 1 | El 0126 no cambia lo que ve ninguna persona atendida. |

### Revisión de los cuatro cambios

**1. La lista no cambia sin su constancia, ni el dueño: admisible, y refuerza lo que pedí.** `TR_scc_valid` hace que cada línea anuncie el cambio de la lista (139 a 142) y `TR_sc_reglas` exige que el servicio que entra o sale acabe como dice su última línea (181 a 182) y, si es `ERROR_DE_ALTA`, el centro sin personas (183 a 188). Esto cumple RGPD art. 5.2 (responsabilidad proactiva): no se puede cambiar lo contratado sin dejar rastro de quién. Tres observaciones, ninguna bloqueante:
- La garantía es en un solo sentido: una línea sin cambio de lista que la acompañe no se detecta (el caso de `ALTA_CENTRO` huérfana, condición 1.3). Solo la puede escribir el dueño.
- El centro que **no tiene ninguna fila** en la lista admite su primera fila sin línea (157 a 158, «centro creado a mano»). Es lo que necesitan los datos de prueba, pero significa que la regla «sin constancia no hay lista» no vale para un centro sin servicio. La aplicación nunca llega ahí (P1 va en la misma transacción que el alta, `SqlPlatformCenterRepository.cs:94-96`). Antes de datos reales, una comprobación con lecturas: todo centro salvo el reservado tiene exactamente una fila, y todo centro creado después del 0126 tiene su `ALTA_CENTRO`.
- `servicios_centro_constancia` y `tipos_servicio_unidad` guardan una cuenta de Plataforma o de la Administración: sigue valiendo lo dicho en la pregunta 3 sobre `cuentas` y el plazo.

**2. La corrección se rechaza con habitaciones activas y apaga la asistencia: admisible.** Rechazar en lugar de desactivar las habitaciones respeta que Plataforma no organiza el centro por dentro (ADR 0006), y es la decisión 4 del ADR aplicada a todas las unidades. El código `CENTER_SERVICE_TYPE_HAS_ROOMS` solo dice algo de la estructura, nada de personas; se comprueba después de «sin personas» (600 a 607), así que un centro con personas sigue recibiendo el mismo código que antes. El texto de pantalla (`ApplicationResult.cs:164-165`) nombra las habitaciones activas, que no son dato personal. Lo del apagado cumple las condiciones 4.1 a 4.3 de mi primera lectura. Pendiente la decisión D2 (visibilidad del apagado). Nota menor: el número 51190 se usa también en tres mensajes de comprobación de la cabecera del script (57 a 62) y en `HAS_ROOMS` (607); la aplicación traduce por texto, no por número, así que no choca.

**3. El historial de Plataforma une las líneas vigentes y no lleva marca «anterior al 0126»: aceptable para el PR 1, con una condición de plazo.** Con un solo servicio y sin pantalla nueva, la unión no cambia lo que ve nadie salvo que ahora hay líneas de las dos tablas; el número no se enseña, y se ordena por fecha. Quien lo lee puede tomar por completa una constancia que empieza después del 0126 para un centro anterior (que ya antes tenía el aviso «Sin constancia: el centro es anterior a este dato…» solo cuando no había ninguna línea). Es el mismo riesgo que ya tenía el 0113 y no empeora, pero **la marca debe ir en el 0127 antes de que ningún centro real pueda tener dos servicios**, que es cuando una constancia incompleta empieza a importar. Que el ADR lo diga (ya lo dice, «Hecho en el 0126», tercer punto) es suficiente. Detalle: filtra `vigente = 1`, de modo que cada corrección enseña una sola línea, la del servicio nuevo; es lo mismo que enseñaba la constancia antigua.

**4. `FORCESEEK` en disparadores y procedimientos: sin objeción de protección de datos.** Si el optimizador no puede buscar por el índice, el hint produce un error (8622) y la escritura falla: se falla cerrado, no se abre ningún acceso. Dos observaciones técnicas que no son mías: `familiares` se lee con `READCOMMITTEDLOCK` y **sin** `FORCESEEK` (187, 601); si no hay índice por `centro_id`, esa lectura recorre la tabla y puede esperar filas a medias de otros centros; y `TR_asc_reglas` (350 a 355) y los demás disparadores de asistencia conservan lecturas sin hint que vienen del 0115 a 0118 (no son nuevas).

### Qué debe validar una persona

- Que la residencia (responsable) acepta que Plataforma, como encargada, apague la asistencia dentro de la corrección de un error de alta (pregunta 4 de la primera lectura, sigue abierta) y que lo vea en su pantalla de auditoría (D2).
- Plazo de conservación de las dos constancias nuevas y de la antigua: sigue sin decidir (art. 5.1.e RGPD; LOPDGDD art. 32).
- Que una atribución falsa del alta de una unidad (hueco 3.2) es aceptable como residual si no se cierra antes de datos reales.

### Qué decidir o hacer (por orden)

- **[D1, Orlando, antes de datos reales]** Hueco 3.2 (línea `ALTA` de una unidad anterior al script): cerrarlo con un disparador (opciones a y b de la tabla) o aceptarlo como residual. Mi recomendación: (a) o (b), con su prueba, en el 0127 si no se quiere tocar el 0126; no es explotable desde ninguna pantalla.
- **[D2, Orlando, 0127]** Añadir `ATTENDANCE_CENTER_ON` y `ATTENDANCE_CENTER_OFF` a `AdministrativeAudit.Actions` para que la Administración vea quién cambió el interruptor, o decir por escrito que basta con la fila de `asistencia_centro` (que no se enseña en ninguna pantalla). Cambia una pantalla (la auditoría de Administración), así que no entra en un PR «sin cambios visibles»: por eso lo apunto para el 0127.
- **[Ingeniería, antes de la primera petición real]** Índice único de la referencia (condición 2.4) en las dos constancias, y la regla de cuándo son obligatorias las columnas de petición de la constancia de unidades (2.2 y 2.3); decidir si `TR_tsu_valid` las rechaza hasta entonces.
- **[Ingeniería, pequeño]** `TR_scc_valid`: rechazar `ALTA_CENTRO` si el centro ya tiene fila en la lista (condición 1.3).
- **[0127]** Marca «anterior al 0126» en el historial; auditoría por unidad en la corrección unidad a unidad; reglas de lectura de la asistencia por persona; mi lectura del apartado 2.5 (qué ve el centro de una petición y cuánto se conserva); la lectura que dice el ADR para el segundo servicio (EIPD, registro de actividades).
- **[A verificar en el código, pequeño]** Que `SqlAdministrativeAuditDirectory` y su pantalla pintan sin romper una línea cuya autora es Plataforma con acción de asistencia, si se hace D2 (ya pinta `CENTER_SERVICE_TYPE_CHANGE` de Plataforma).
- **[Antes de datos reales]** Las comprobaciones de la observación 2 del cambio 1 (un servicio por centro, `ALTA_CENTRO` en los posteriores al 0126), hechas solo con lecturas.

### Respuesta de ingeniería (2026-12-04, después de esta lectura)

Cerrado ya en el `0126`, que aún no se ha aplicado en ningún entorno. Cada cambio tiene su prueba en `TipoServicioCentroTests.cs`, y esa prueba falla sin él:

- **Hueco 3.2 (D1), con la opción (b).** `TR_tsu_valid` rechaza la línea `ALTA` de una unidad creada antes de aplicar el `0126`, según la fila de ese script en `dbo.scripts_aplicados`; si esa fila no está, no admite ninguna. Lo decidió ingeniería por ser más estricto y sin coste: falta que Orlando lo confirme.
- **Condición 1.3.** `TR_scc_valid` rechaza `ALTA_CENTRO` si el centro ya tiene fila en la lista.
- **Condición 2.2.** `TR_tsu_valid` rechaza hasta el `0127` cualquier línea con petición del centro.

Sigue abierto: el índice único de la referencia (2.4), D2 y lo marcado para el `0127`.
