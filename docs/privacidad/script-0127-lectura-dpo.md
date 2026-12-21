# Script 0127 (ADR 0020, PR 2, parte A): lectura de protección de datos del borrador

> **BORRADOR del agente `dpo-residapp`; lo valida una persona antes de usarlo con datos reales.** No soy el delegado de protección de datos designado ni abogado: es una segunda lectura, no un dictamen.
>
> Fecha: 2026-12-05. Rama leída: `adr-0020-script-0127` (igual que `origin/main`, con el `0126` fusionado y aplicado en Azure dev). Lo leído: el borrador de ingeniería `diseno-0127.md` (fuera del repositorio, en el espacio de trabajo de la sesión), el ADR 0020 entero, mis lecturas `script-0126-lectura-dpo.md` y `unidades-dos-tipos-lectura-dpo.md`, el script aplicado `database/scripts/0126_servicios_centro_tipo_unidad.sql` (695 líneas), la copia de lectura de `database/esquema-vigente/` (`unidades`, `intervalos_ubicacion_residente`, `asistencia_*`, `ausencias_programadas`, `comunicados_horario_centro` y su historial, `modulos_centro`, `ambitos_perfil_unidad`, las funciones `seg.fn_*`), el ADR 0019 y el código `SqlAttendanceRepository.cs`, `SqlCenterStructureRepository.cs`, `SqlFamilyCommunicationScheduleRepository.cs`, `SqlFamilyCommunicationCorrection.cs`, `SqlFamilyPortalReader.cs`, `SqlAdministrativeAuditDirectory.cs`, `SoloCentroDeDiaAttribute.cs`, los puntos de `ClinicalEventCloser.cs` y `SqlResidentTransferRepository.cs` que tocan el horario y los intervalos. **No he ejecutado nada**: lo que digo de pruebas sale de leer el código. **Nada está construido.**
>
> Normas citadas de `normativa-local/` (`INDICE.md` generado el 2026-12-04; la comprobación de hoy, `tools/normativa.ps1 -Comprobar`, dio 41 entradas revisadas y 2 pendientes de renovar que no cito): RGPD, versión consolidada a 2016-05-04, y LOPDGDD, BOE actualizado el 2026-10-08. Son textos consolidados, no la versión oficial.

Etiquetas: **[Hecho]** comprobado en el repositorio; **[Suposición]**; **[A verificar]**; **[Decide Orlando]**; **[Persona experta]** debe validarlo un DPO real o un abogado antes de datos reales; **[CJ]**.

## Conclusión

El borrador es **admisible con condiciones**. Ninguna de las cinco preguntas es inadmisible. Partir el `0127` en dos PR no empeora la protección de datos, **siempre que el PR A lleve juntas las reglas por persona y el levantamiento de «un servicio por centro»**, que es lo que pedía mi condición 5.1 del `0126`. Nada de lo propuesto crea un tratamiento nuevo de datos de personas atendidas; lo que cambia es **quién ve y quién puede anotar la asistencia cuando una persona cambia de servicio**.

Lo más importante, por orden:

1. **Una sola definición de «estaba en una unidad de día ese día»**, en la base, usada igual para escribir y para leer, con pruebas de frontera (medianoche, zona horaria). Si escribir y leer divergen un día, se anota a alguien que no se ve, o se ve a alguien que no se pudo anotar (apartado 6.1).
2. **Todas las lecturas de asistencia deben partir de «personas que estuvieron en una unidad de día»**, no de «residentes activos del centro». Hoy la lista del día y las tres listas de seguimiento parten de todos los residentes activos (`SqlAttendanceRepository.cs:128-137`, `275-284`): en un centro mixto sacarían a las personas de la residencia como «Sin pauta» o «Sin anotar» (apartado 6.2).
3. **El alcance de escribir debe ser el de leer.** Hoy rectificar una marca, anular o acortar una ausencia se autoriza por la unidad **actual** de la persona (`SqlAttendanceRepository.cs:480-491`). Tras un traslado, quien solo tiene la unidad de residencia podría rectificar lo que no puede ver (apartado 6.3).
4. **El apagado automático no puede dejar un hueco por concurrencia ni inventar autores** en los datos que ya existen (apartado 6.5).
5. **Los eventos de auditoría que firma Plataforma sobre una unidad no concedida deben ir sin `unidad_id`**, o el filtro de la pantalla de auditoría se los oculta a la Administración (`SqlAdministrativeAuditDirectory.cs:49-52`; apartado 5).

## Palabras que se usan

- **Responsable / encargado / subencargado:** quien decide para qué se usan los datos (la residencia), quien los trata por su cuenta (ResidApp) y un proveedor de este último.
- **Seguridad por filas:** filtro de la base que impide ver o escribir filas de otro centro.
- **Disparador:** regla que la base ejecuta sola al escribir una tabla. **`CHECK`:** regla sobre una fila.
- **Procedimiento con permisos del dueño:** programa guardado en la base que se salta la seguridad por filas; por eso comprueba él mismo quién llama.
- **Constancia:** tabla de solo añadir que deja prueba de quién cambió qué y cuándo.
- **Intervalo de ubicación:** fila que dice en qué unidad estuvo una persona y entre qué instantes (`intervalos_ubicacion_residente`). Al trasladar, el intervalo viejo se cierra y el nuevo se abre **en el mismo instante** (`SqlResidentTransferRepository.cs:111-116`); al dar de baja se cierra y al reactivar se abre otro, con un hueco entre medias.
- **Etapa de día:** tiempo seguido en que una persona está en unidades de Centro de Día.
- **Bloqueo (`XLOCK`, `UPDLOCK`, `READCOMMITTEDLOCK`, `FORCESEEK`):** formas de leer o escribir esperando a que otra operación a la vez termine, para que dos operaciones simultáneas no se crucen. **Interbloqueo:** dos operaciones que se esperan entre sí y la base mata una.
- **Fallar cerrado:** ante la duda, el sistema rechaza en vez de suponer.
- **EIPD:** evaluación de impacto. **RAT:** registro de actividades de tratamiento.

## Resumen

| # | Pregunta | Veredicto |
| --- | --- | --- |
| 1 | Intervalo entre el PR A y el PR B con dos servicios posibles en la base | **Admisible con condiciones** |
| 2 | Qué ve el centro de una petición y cuánto se conserva (cuenta del operador) | **Admisible con condiciones** |
| 3a | El día del traslado cuenta para los dos servicios hasta que conteste CJ | **Admisible como provisional, con condiciones**; CJ debe contestar antes de datos reales |
| 3b | La etapa de día se corta por cualquier hueco o solo por la residencia | **Admisible**; recomiendo cortar por cualquier día completo fuera de una unidad de día |
| 4 | Comunicado de quien está de baja: tomar el servicio de la unidad del episodio | **Admisible con condiciones** |
| 5 | Qué de lo que hace Plataforma debe ver ya el centro en su auditoría | **No hace falta ya; admisible aplazarlo al PR B con condiciones** (una de ellas cambia el PR A) |

## 1. El intervalo entre el PR A y el PR B (pregunta 1)

**Admisible con condiciones.**

**Por qué.** Mi condición 5.1 del `0126` (`script-0126-lectura-dpo.md`, apartado 5) decía que la base debía impedir el segundo servicio «hasta tener las reglas por persona». El riesgo que protegía es anotar asistencia, pauta o ausencias a una persona de la unidad de residencia (RGPD art. 5.1.c, «adecuados, pertinentes y limitados a lo necesario», y art. 5.1.d, exactitud). Ese riesgo desaparece si las reglas por persona y el levantamiento entran **en el mismo script**: ninguna base tiene un instante con dos servicios y las reglas viejas. Lo que se queda para el PR B (palabras, etiqueta, filtro, aviso, marca «anterior al `0126`», recordatorio de la EIPD) es información y presentación, no acceso a datos. Entre el PR A y el PR B, un centro mixto solo podría existir por un procedimiento que ninguna pantalla llama y **con datos ficticios** (el ADR 0020 no autoriza datos reales, punto 24).

**Condiciones.**

1. **Mismo script, misma transacción.** El levantamiento de `TR_sc_reglas` (`0126:161-192`, la cuenta «exactamente uno» está en 169-172) y las reglas por persona de los tres disparadores de asistencia (`0126:367-482`) y del interruptor (`0126:346-363`) van en el `0127`, no en uno posterior. Prueba: en un centro mixto de prueba, anotar marca, pauta nueva y ausencia nueva de una persona de una unidad de residencia **se rechaza** y de una persona de una unidad de día **se admite**.
2. **Regresión con un servicio.** Con un solo servicio, todas las pruebas de asistencia y de comunicados que ya existen siguen pasando **sin editarlas**. Si una prueba antigua tuviera que cambiar, se explica y se pregunta antes (instrucción del proyecto).
3. **Cabecera del script y del ADR: «PROVISIONAL HASTA EL PR B».** Debe decir: «un centro con dos servicios no puede usarse con datos reales hasta que el PR B esté fusionado y el centro haya revisado su EIPD y su registro de actividades (RGPD art. 35.11: "al menos cuando exista un cambio del riesgo")». El recordatorio al añadir el servicio es del PR B; hasta entonces no hay nada que se lo recuerde al centro.
4. **Apuntarlo en `antes-de-datos-reales.md` §20** («ningún centro real con dos servicios sin el PR B»).
5. **Los centros que existen no cambian.** Comprobación solo con lecturas tras aplicar: todo centro sigue con un servicio y ninguno tiene fila nueva en las dos constancias.

**[Decide Orlando]** si basta lo anterior o prefiere que la **base** impida añadir un segundo servicio hasta el PR B.

- *Recomendación:* lo del borrador, con las condiciones 1 a 5. Coste cero.
- *Alternativa más estricta:* no conceder `EXECUTE` de los procedimientos de añadir y de dar de baja un servicio a `residapp_aplicacion` en el `0127`, y concederlo en el script del PR B. Así «ningún centro tiene dos servicios» lo impone la base y no la ausencia de pantalla (que era el espíritu de mi condición 5.1). Coste: las pruebas de centro mixto del PR A tienen que conceder y retirar el permiso dentro de la prueba o llamar como dueño, y el PR B necesita un script solo para un `GRANT`.

## 2. Qué ve el centro de una petición y cuánto se conserva (pregunta 2)

**Admisible con condiciones.** La respuesta corta a la pregunta del borrador: **basta con que el centro vea «Plataforma»**, no la cuenta de la persona del equipo de ResidApp que hizo el cambio.

**Qué hay hoy [Hecho].**

- Las dos constancias tienen seguridad por filas: el centro ve **todas** las suyas, también las que firma Plataforma (`0126:148-153` y la función de `0126:314-330`). Cada línea guarda el identificador de la cuenta que firma, no su nombre.
- La pantalla de auditoría de la Administración **ya muestra el nombre visible de la cuenta de quien actuó**, también cuando es Plataforma: `COALESCE(actor.nombre_visible, actor.sujeto_externo) AS ActorName` (`SqlAdministrativeAuditDirectory.cs:28`) con `JOIN dbo.cuentas actor` (línea 37). Eso ya está apuntado como «A verificar» en `antes-de-datos-reales.md:208`: la auditoría enseña al operador de Plataforma con su nombre, no con la palabra «Plataforma», y hay que decidir si se oculta.
- El `modulos_centro` ya funciona así (el centro lee la línea con la cuenta, `0104`).

**Por qué es admisible.** La cuenta de un miembro del equipo de ResidApp es un dato personal pseudonimizado (un identificador). Que el centro, responsable, pueda **demostrar** qué instrucción dio y qué hizo el encargado es lo que pide el RGPD art. 28.3.h («pondrá a disposición del responsable toda la información necesaria para demostrar el cumplimiento») y el art. 5.2 («capaz de demostrarlo»). Pero el centro no necesita saber **quién** del equipo fue para ese fin: necesita que fue Plataforma, cuándo, y con qué petición. Por minimización y accesibilidad por defecto (art. 25.2: «por defecto, solo sean objeto de tratamiento los datos personales que sean necesarios… Esta obligación se aplicará… a su accesibilidad») lo proporcionado es enseñar «Plataforma» y la referencia de la petición; quién fue, a petición del centro y a través de ResidApp.

**Condiciones.**

1. **Ninguna pantalla del centro enseña el nombre ni el identificador de acceso de la cuenta de Plataforma en las acciones nuevas** (`CENTER_SERVICE_ADD`, `CENTER_SERVICE_REMOVE`, `UNIT_SERVICE_TYPE_CHANGE`, `UNIT_CREATE` de Plataforma, `ATTENDANCE_CENTER_OFF` de Plataforma). Para los eventos con `perfil_activo = PLATAFORMA` se muestra «Plataforma». Es del PR B (cuando el centro vea esas acciones), pero la decisión de Orlando (abajo) debe estar tomada **antes** de escribir la consulta, porque cambia `SqlAdministrativeAuditDirectory`.
2. **Qué prueba la «petición».** Hoy la referencia la asigna ResidApp (`{servicio}-{número:D4}`). Un número que genera el propio encargado no es por sí solo una «instrucción documentada» (art. 28.3.a: «únicamente siguiendo instrucciones documentadas del responsable»): la prueba es el documento de fuera de la base (el correo, el ticket, la llamada anotada) al que ese número remite. El procedimiento de operación de Plataforma debe decir **dónde se guarda esa prueba, quién la custodia y cuánto tiempo**, y la referencia debe poder localizarla. **[Persona experta]** si referencia + vía + fecha bastan como constancia de la instrucción. Escrito el 2026-12-21: `operacion-plataforma-prueba-peticiones-centro.md`.
3. **La referencia se asigna bajo bloqueo del centro** (el mismo `XLOCK` sobre `centros` del `0126:595`) y con el índice único que pedí en 2.4 de la primera lectura: `(centro_id, referencia_solicitud)` filtrado por no nulo, en `servicios_centro_constancia` y en `tipos_servicio_unidad`. La numeración de `UNIDAD-{n}` es por centro y la de `{servicio}-{n}` por centro y servicio: que el número salga de `MAX + 1` leído con el bloqueo, y una prueba de dos peticiones a la vez que no repite ni salta.
4. **Plazo de conservación: sin decidir**, igual que `modulos_centro`. Apuntar `comunicados_horario_servicio` y la columna nueva del historial en `expurgo-y-supresion.md`. Con la clave ajena a `cuentas`, las cuentas del equipo que firman no se pueden borrar (RGPD art. 5.1.e; LOPDGDD art. 32): el mismo problema que ya tienen las constancias del `0126`, no uno nuevo. **[Persona experta]**.
5. **Sin texto libre y sin más columnas** que las tres (referencia, vía de la lista cerrada, fecha de recepción no posterior al cambio). Una prueba de columnas, como en el `0126`.

**[Decide Orlando]** si la auditoría del centro muestra «Plataforma» o el nombre de la cuenta (la pregunta ya abierta en `antes-de-datos-reales.md:208`).

- *Recomendación:* «Plataforma» más la referencia de la petición; el nombre, a petición del centro por ResidApp. Afecta a todos los eventos de Plataforma, no solo a los nuevos.
- *Alternativa:* seguir enseñando el nombre visible. Es lo que pasa hoy con `CENTER_CREATE`, `ADMIN_PRINCIPAL_SET` y los módulos; asume que el centro conoce al equipo de ResidApp y que el contrato lo dice.

## 3. El día del traslado y la etapa de día (pregunta 3)

### 3a. El día del traslado cuenta para los dos servicios

**Admisible como provisional, con condiciones.**

**Por qué.** La regla «en algún momento de ese día» es la más permisiva de las posibles y es la que menos puede dar un dato inexacto. Mirando las alternativas: «la unidad al final del día» impediría anotar la asistencia de quien vino por la mañana al Centro de Día y por la tarde ingresó en la residencia, y se perdería un dato cierto (art. 5.1.d); «la unidad al principio del día» tiene el problema inverso. El coste de la permisiva es pequeño: un día más de lista para una persona que cambia de servicio.

**Condiciones.**

1. **Una sola función de la base** (función de tabla en línea) para «la persona tuvo un intervalo en una unidad de tipo `CENTRO_DE_DIA` el día D, en la zona del centro». La usan los tres disparadores de escritura, el del interruptor y las consultas de lectura de `SqlAttendanceRepository` (las consultas la llaman con SQL; no se reescribe en C#). Así el cambio que decida CJ es en un solo sitio, como dice el borrador.
2. **Límites exactos.** Un intervalo cuenta para el día D si empieza **antes del final** de D y acaba **después del principio** de D (final exclusivo; sigue abierto cuenta). Pruebas: intervalo que se cierra a las 00:00:00.000 locales de D (no cuenta para D); intervalo que se abre a esa hora (cuenta); traslado a medianoche (cuenta para el día nuevo, no para el viejo); día con cambio de hora; centro de Madrid y centro de Canarias (el borrador usa «el día en la zona del centro»; las tres escrituras ya la leen de `zonas_vigentes_centros`, `0126:384`).
3. **No se quita la regla «no anterior al día en que se creó la ficha».** El borrador (apartado 5) dice que la «sustituye» la de entrada en la unidad de día. Pero el ADR 0019 (punto 2) y la pantalla prometen esa regla (`SqlAttendanceRepository.cs:149-150` pinta «antes de la ficha»), y mantenerla cuesta una línea y cubre un intervalo importado con fecha anterior. **Se añade la nueva y se conserva la vieja.**
4. **Marcado como provisional y con fecha límite.** [CJ] pregunta 2.1 (`estancia-temporal-residencia-cj`): debe estar contestada **antes de datos reales**. Las tablas de asistencia son de solo añadir (`TR_asd_immutable`): lo que se anote en la ventana permisiva no se puede deshacer si CJ elige otra regla.
5. **El texto de la pantalla no promete** más de lo que hace la regla (el aviso del traslado es del PR B).

### 3b. Cuándo se corta la etapa de día

**Admisible.** Recomiendo: **la etapa se corta por cualquier día completo (en la zona del centro) sin presencia en una unidad de día**, sea por una baja y reactivación, sea por un paso por la residencia. Un traslado entre dos unidades de día no la corta (los intervalos son contiguos).

**Por qué.** Un día en que la persona no estaba en ninguna unidad de día no es «esperado» ni «sin anotar»: contarlo daría **faltas falsas** (art. 5.1.d) y listas con «días sin anotar» de una persona que estaba de baja o en la residencia. La lista de seguimiento hoy cuenta desde `max(creado_en, fecha_ingreso)` (`SqlAttendanceRepository.cs:312-314`); la regla nueva añade «y desde el inicio de la etapa actual». Cortar solo por la residencia dejaría la baja con reactivación como un caso mal resuelto. Coincide con lo que dice el ADR 0020 (punto 16), que la cuenta no salta una temporada fuera; **si la cuenta empieza de nuevo al volver es cosa de CJ (2.3)**, y en cualquier caso el cómputo no debe incluir días fuera de la unidad de día.

**Condiciones.** La etapa se calcula con la misma función de 3a (no con otra consulta); un hueco de menos de un día completo (baja por la tarde y reactivación al día siguiente por la mañana) no corta; prueba con las cuatro formas: traslado día→día (no corta), día→residencia→día (corta), baja y reactivación (corta), baja de menos de un día (no corta).

**[Decide Orlando]** cortar por cualquier día completo fuera (recomendado) o solo por el paso por la residencia. Hasta que conteste CJ (2.3) es provisional en los dos casos.

## 4. Comunicado de quien está de baja (pregunta 4)

**Admisible con condiciones.** Tomar el servicio de la unidad **del episodio** cuando la persona no tiene unidad actual es un dato cierto y verificable, y más seguro que fallar (un cierre clínico que no se puede guardar) o que suponer «Residencia», que es justo lo que prohíbe el ADR (punto 18). Con las reglas del traslado (`D1-P04`, los episodios abiertos pasan al destino), en casi todos los casos la unidad del episodio y la actual coinciden; solo difieren cuando la persona no tiene ubicación abierta.

**Qué hay hoy [Hecho].** `ClinicalEventCloser.cs:150-153` lee el horario **del centro** (`SqlFamilyCommunicationScheduleRepository.ReadEffectiveAsync`, líneas 95-103) y fija `publicacion_programada_en` al guardar. Y `ReadEffectiveAsync` devuelve `FamilyCommunicationScheduleSettings.Default` si no hay fila (línea 102).

**Condiciones.**

1. **Orden fijo y probado:** (1) la unidad de la ubicación abierta de la persona; (2) solo si **no tiene** ubicación abierta (distinto de «no se pudo leer»), la unidad del episodio; (3) si no hay ninguna, el guardado falla con un código cerrado.
2. **Sin valor por defecto silencioso.** Con varios servicios, el `Default` (19:00 y 60 minutos, el horario de CJ para la residencia) **no puede salir** cuando falta la fila del servicio: se fallaría cerrado. Si no, una persona de la unidad de día recibiría su comunicado a la hora de la residencia sin que nadie lo vea. Prueba: borrar la fila de horario de un servicio y cerrar un episodio con comunicado → error, no comunicado.
3. **Lo ya guardado conserva su hora** (`publicacion_programada_en`; `FamilyCommunicationSql.cs:15-20` ya lo respeta): una prueba con un comunicado anterior al `0127` y el horario cambiado.
4. **No se guarda qué servicio se usó** (no hay columna nueva): mínimo de datos.
5. Prueba: persona de baja con episodio cerrado, en un centro con servicios de horarios distintos.

## 5. Qué debe ver ya el centro en su auditoría (pregunta 5)

**Respuesta: ya no hace falta; aplazarlo al PR B es admisible**, con tres condiciones. Una cambia el PR A.

**Por qué es admisible aplazar.** Las acciones se **escriben** en el PR A (en `eventos_auditoria`, en la misma transacción), así que no se pierde nada: el registro existe, solo falta la pantalla. Y en el PR A ningún centro puede tener dos servicios salvo por una llamada a mano, con datos ficticios (pregunta 1). El art. 28.3.h exige poner la información a disposición del responsable; no exige que sea en pantalla el mismo día en que el procedimiento existe.

**Condiciones.**

1. **El PR B no se fusiona sin ver esas acciones.** Añadir a `AdministrativeAudit.Actions` (`src/ResidApp.Domain/Audit/AdministrativeAudit.cs`) `CENTER_SERVICE_ADD`, `CENTER_SERVICE_REMOVE`, `UNIT_SERVICE_TYPE_CHANGE`, `ATTENDANCE_CENTER_ON` y `ATTENDANCE_CENTER_OFF` (esta es la **D2** de mi segunda lectura del `0126`, que sigue abierta). Lo apunto como puerta del PR B.
2. **Cambia el PR A: los eventos que firma Plataforma sobre una unidad que nadie tiene concedida van con `unidad_id` nulo.** La pantalla de auditoría filtra los eventos con unidad a las unidades **concedidas al ámbito** de quien mira (`SqlAdministrativeAuditDirectory.cs:49-52`). Una unidad que crea Plataforma «no se concede a nadie» (ADR 0020, punto 5): si su `UNIT_CREATE` o su `UNIT_SERVICE_TYPE_CHANGE` llevan `unidad_id`, **la Administración no los verá** hasta concederse esa unidad, que es justo el evento que más necesita ver. El identificador de la unidad va en `recurso_id`. Prueba: con la unidad sin conceder, la consulta de `SqlAdministrativeAuditDirectory` devuelve para esa Administración el `UNIT_CREATE` de Plataforma (es la única de las acciones nuevas que ya está en la lista de la pantalla). Sin `residente_id`, siempre.
3. **`UNIT_CREATE` ya está en `AdministrativeAudit.Actions`**, así que **en cuanto Plataforma cree una unidad con el `unidad_id` nulo, la pantalla actual la enseñará** (con el nombre del operador, ver pregunta 2). Es una excepción a «sin pantallas nuevas»: se acepta, pero hay que saberlo y probarlo (qué pinta la pantalla cuando el evento no trae nombre de unidad).

Para el **apagado automático** que firma la propia Administración (apartado 6.5) basta, como visibilidad inmediata, el aviso de la confirmación de desactivar; el registro queda visible en el PR B con D2.

## 6. Lo que no estaba en las preguntas y debe cambiar antes de escribir el script

Cada condición dice qué regla, dónde y qué prueba. Orden: lo que protege personas primero.

### 6.1 La definición del día, una sola (**imprescindible**)

Ya dicho en 3a: función única de la base para escribir y para leer, con límites exactos. **Prueba de pareja:** para cada caso de frontera de 3a, lo que el disparador acepta es exactamente lo que la consulta de lectura muestra. Sin esa prueba el borrador depende de que dos implementaciones (SQL del disparador y SQL de Dapper) no se separen con el tiempo.

### 6.2 Todas las lecturas de asistencia parten de «personas con presencia en unidad de día» (**imprescindible**)

**Hecho.** La lista de un día (`SqlAttendanceRepository.cs:128-137`) y el seguimiento (`275-284`) recorren **todos los residentes activos** del centro, con la ubicación **actual**; `ResidentScopeSql` exige que la ubicación actual esté en las unidades del ámbito (`31-49`, líneas 39-40). Con un centro mixto, la lista del día sacaría a las personas de la residencia y el seguimiento las pondría en «Sin pauta» y en «Con días sin anotar» (`316-319`, `326-329`). Es **un tratamiento sin fin** (art. 5.1.b y 5.1.c): se trataría la asistencia de quien nunca asiste, y Administración, que ve todo el centro, las vería.

**Condición.** Las **siete lecturas** parten de la función de 3a o de «tiene ahora un intervalo abierto en una unidad de día»:

| Lectura | Población |
| --- | --- |
| Lista de un día | quien tuvo presencia en unidad de día **ese día** |
| Seguimiento: faltas, «sin anotar» y «sin pauta» (tres listas) | quien **está ahora** en una unidad de día |
| Pauta (`ReadPatternAsync`) | quien está ahora en una unidad de día |
| Ausencias en curso y terminadas (`ReadAbsencesAsync`) | quien está ahora en una unidad de día |

**Prueba:** en un centro mixto, una persona de la unidad de residencia **no aparece en ninguna de las siete** y la dirección escrita a mano de su pauta o de su ausencia da el mismo «acceso denegado» que una persona inexistente (no un código distinto), igual que hace `ResidentNameAsync` (`SqlAttendanceRepository.cs:493-498`).

### 6.3 El alcance de escribir es el de leer (**imprescindible**)

**Hecho.** `RequireResidentAsync` (`480-491`) autoriza escribir por la unidad **actual** de la persona (`ResidentScopeSql`, `vigente_hasta IS NULL`) y se usa también para rectificar una marca, anular o acortar una ausencia (`425`).

**Riesgo.** Tras un traslado día→residencia:
- quien solo tiene la unidad de **residencia** pasa el alcance y **podría rectificar o anular** lo que, por el punto 15 del ADR, no puede ver;
- quien solo tiene la unidad de **día** no lo pasa y **no podría rectificar** una marca de un día en que estaba en su unidad, aunque el ADR (punto 14) dice que rectificar «sigue siendo posible» (RGPD art. 16, rectificación de datos inexactos).

**Condiciones.**
1. Rectificar una marca del día D exige tener en el ámbito la unidad de día **en la que la persona estaba ese día** (la misma regla que la lista de un día).
2. Una pauta nueva y una ausencia nueva exigen la unidad **actual** (que será de día, por 6.4).
3. Anular o acortar una ausencia exige tener en el ámbito **alguna unidad de día en la que la persona haya estado**. Hoy ninguna lista enseña esas ausencias a quien no está ahora en una unidad de día; si ese caso se cierra del todo, **debe decirse en el ADR** («después del traslado no se pueden anular ni acortar»), y no dejarlo abierto por un efecto lateral.
4. Conservar las reglas existentes: Administración lee y no anota (ADR 0019, punto 3); Auxiliar con personas asignadas, solo esas; 7 días de plazo y, después, solo Enfermería y Medicina.

**Prueba:** Enfermería con solo la unidad de residencia no rectifica ni anula tras el traslado; Enfermería con solo la unidad de día sí rectifica una marca de un día de su etapa; Auxiliar con restricción de personas.

### 6.4 «Ahora» en una unidad de día: concurrencia con el traslado

**Hecho.** Los disparadores de asistencia del `0126` leen sin bloqueo o con `FORCESEEK` las tablas de personas (`0126:376-378`).

**Condición.** Los nuevos `TR_asp_reglas` y `TR_aup_reglas` leen `intervalos_ubicacion_residente` con `READCOMMITTEDLOCK` y `FORCESEEK` por un índice que empiece por la persona, como el resto de lecturas de personas del `0126`. **Hecho:** el único índice que empieza por `residente_id` es `UX_rli_active`, y solo cubre los intervalos abiertos (`WHERE vigente_hasta IS NULL`); `IX_rli_current_lookup` empieza por `(centro_id, unidad_id)`. La función de 3a necesita buscar también intervalos **cerrados** de una persona: o el script añade un índice por `(residente_id, vigente_desde)`, o `FORCESEEK` falla (error 8622, falla cerrado pero la escritura no se puede hacer) o, sin el hint, la lectura recorre la tabla y espera filas a medias de otras altas, el interbloqueo que el `0126` ya sufrió (`0126:40-42`). **Prueba de concurrencia:** una pauta nueva a la vez que el traslado a la residencia de esa persona: o la pauta falla, o queda guardada antes del traslado; nunca guardada **después** con la persona ya en residencia. (Con aislamiento por versiones, el de Azure SQL, una lectura sin bloqueo vería el estado anterior; es la lección del propio `0126:36-37`.)

### 6.5 Apagado automático (**imprescindible**)

1. **Invariante sin retroactividad ni autores inventados.** El invariante «asistencia encendida ⇒ al menos una unidad de día activa» (borrador, apartado 6) **no se cumple hoy** en un Centro de Día de dev cuya única unidad esté desactivada con la asistencia encendida (el borrador reconoce que «esto sí cambia en dev»). El script **no inserta filas de apagado** para ese caso: no hay cuenta ni perfil que firmen, y una fila con autor inventado rompe la pareja fila/auditoría y mi condición de no inventar autores. Opciones: el disparador solo actúa **en la transición** (desactivar la última), y las reglas de escritura por persona (que ya exigen una unidad de día) cubren lo demás; el script **informa** con una lectura de los centros que lo incumplen, sin tocarlos.
2. **Un solo orden de bloqueo en todas las rutas** que pueden dejar a un centro sin unidad de día activa: desactivar una unidad (`SqlCenterStructureRepository.cs:100-128`, que ya bloquea el centro con `UPDLOCK` en la línea 105), `corregir_tipo_unidad`, `corregir_servicio_centro` y dar de baja un servicio. Orden: **centro, después unidad**, siempre. Es el orden que usa hoy la aplicación (`LockCenterAsync` y después `LockUnitAsync`, líneas 105-106) y el que evita el interbloqueo con `corregir_tipo_unidad`, que bloquea la unidad con `XLOCK` (borrador, apartado 4). **Prueba:** dos Administración desactivando a la vez las dos últimas unidades de día con la asistencia encendida → una falla o apaga; nunca quedan cero unidades con la asistencia encendida. Otra: `corregir_tipo_unidad` de la última unidad de día a la vez que una desactivación.
3. **El disparador de `unidades` lee con bloqueo** (`READCOMMITTEDLOCK` y `FORCESEEK` por `UX_units_center_id`), como el resto.
4. **El interruptor exige «unidad activa de día» al encender** (borrador, apartado 5): ambos disparadores (`TR_asc_reglas` y el de `unidades`) consultan la misma definición.
5. **El aviso se calcula en el servidor** al abrir la confirmación y **la regla se vuelve a comprobar en la transacción**. Si entre las dos otra Administración cambió algo, el aviso puede haber sido inexacto; lo que cuenta es el estado en la transacción y la auditoría `ATTENDANCE_CENTER_OFF`. La frase nueva en la confirmación es un **texto visible**: pasa por `doc-usuario-residapp` (regla del proyecto), y no es «ninguna pantalla nueva» sino un cambio de texto.
6. **La fila de apagado la firma la Administración que desactiva** (`CK_asc_perfil` ya lo admite, `0126:340-343`); sin confirmaciones (`activa = 0`).

### 6.6 Dar de baja un servicio (`cambiar_servicios_centro`)

1. **La regla «sin unidad activa de ese servicio» va en el disparador de la lista**, no solo en el procedimiento. Hoy `TR_sc_reglas` no la tiene (en el `0126` no había bajas). El ADR la fija como regla de la base (punto 2 de «Decidido antes del script `0126`»). Es la defensa en profundidad del `0126`: ni siendo dueño se salta.
2. **Concurrencia con reactivar una unidad.** Baja de un servicio y reactivación de una unidad inactiva de ese servicio, a la vez, pueden pasar las dos comprobaciones leyendo estados distintos. La baja bloquea la fila de la lista del servicio (`XLOCK`, como en `0126:599`) y comprueba las unidades con `READCOMMITTEDLOCK` y `FORCESEEK`; el disparador de reactivación lee la lista con `READCOMMITTEDLOCK` y `FORCESEEK`. **Prueba de concurrencia.**
3. **Reactivar una unidad cuyo tipo no es un servicio vigente se rechaza en la base** (el borrador lo trae). Y crear una unidad de un servicio no vigente ya lo rechaza `TR_units_service_type` (`0126:211-218`).
4. **La lista nunca se queda vacía** y la última constancia de cada servicio debe coincidir con el estado de la lista (`TR_sc_reglas`, `0126:183-184`): se conserva al levantar «exactamente uno».
5. **Lo anotado sigue leyéndose.** Hay un obstáculo **fuera** de la base: `AsistenciaController` lleva `[SoloCentroDeDia]` (`AsistenciaController.cs:18`) y el filtro redirige al inicio si el centro **no tiene ahora** el servicio (`SoloCentroDeDiaAttribute.cs:15-24`). El borrador retira `RequireDayCenterAsync` de las lecturas (el ADR, punto 14), pero **ninguna pantalla se podría abrir** tras dar de baja el servicio. El dato queda conservado y sin vía de lectura: contra el art. 15 (derecho de acceso) y el propio ADR 0019, punto 8 («apagar no oculta»).
   **[Decide Orlando]** (se vuelve a pedir en el apartado 7).
6. **Un procedimiento para añadir y otro para dar de baja**, no uno con un parámetro (el borrador deja «o dos»): son dos actos con efectos y comprobaciones distintos y un solo código de error cada uno; es una recomendación de ingeniería, no una exigencia mía.

### 6.7 `corregir_tipo_unidad`

1. **La lista de rastros de una persona se comprueba con una prueba del esquema, no solo con el código.** Recorrí el esquema vigente: las tablas con una columna de unidad son `bajas_residente`, `basales_borrador`, `basales_version`, `cierres_cotidianos_residente`, `eventos_asistenciales`, `eventos_clinicos`, `intervalos_ubicacion_residente`, `suspensiones_residente`, `traslados_residente` (todas en la lista del borrador) y las de organización (`ambitos_perfil_unidad`, `cargos_unidades`, `equipos`, `habitaciones`, `plazas`, `planificacion_turnos`, `tipos_servicio_unidad`, `vinculaciones_cuenta_unidades`), más `eventos_auditoria`. **Prueba:** que recorre `INFORMATION_SCHEMA` y falla si una tabla nueva con `unidad_id` no está ni en «rastro de persona» ni en una lista explícita de «no es de ninguna persona». Así una función futura (por ejemplo, otra tabla de personas con unidad) no queda fuera por olvido.
2. **Un solo código para todo rechazo, y que no dependa de personas.** El borrador pide «un solo código que no dice por qué» para los rastros, pero rechaza **también** por habitaciones activas (decisión 4 del ADR). En el `0126` el código de habitaciones se comprobaba **después** de «sin personas» (`0126:605-613`): un código distinto de habitaciones le dice a Plataforma «no hay personas». Con las unidades, el ADR (punto 6) pide explícitamente «sin decir por qué». O las dos causas devuelven el **mismo código**, o la comprobación de habitaciones va **antes** de la de rastros (así su código no depende de personas). **Prueba:** un rechazo por rastro y uno por habitaciones no se distinguen, o el de habitaciones se da también en una unidad con rastros.
3. **Bloqueo: centro y después la unidad por `UX_units_center_id` con `XLOCK`** (orden de 6.5, punto 2), con prueba de concurrencia de un alta y un traslado entrando a la vez, como pedía el ADR («Consecuencias») y mi condición 9.3 del `0126`.
4. **Solo con más de un servicio, a un servicio vigente y distinto del actual.** Prueba de cada una de las tres.
5. **La primera línea de una unidad anterior al `0126` es `ERROR_DE_ALTA` sin `ALTA` previa** (condición 1.5 del `0126`, que cumple `numero > 1`, `0126:303-308`). Prueba con una unidad anterior al script.
6. **La auditoría por unidad:** sin `residente_id`, con `unidad_id` nulo (apartado 5) y `recurso_id` = la línea. Todas las líneas y auditorías de esa corrección con el mismo instante y la misma cuenta.

### 6.8 `crear_unidad_plataforma` y la petición de la línea `ALTA`

1. **La línea `ALTA` con petición solo la escribe el dueño** (es decir, el procedimiento). `TR_tsu_valid` (`0126:289-310`) lo exigía para `ERROR_DE_ALTA`; hay que exigirlo también para cualquier línea con referencia, porque la aplicación sí tiene `INSERT` en la constancia de las unidades (`0126:685`). Si no, una sesión de Plataforma podría insertar a mano una línea con petición inventada.
2. **Matriz de pruebas de la regla nueva** (las cinco combinaciones): Administración con un servicio, sin petición → admitida; Plataforma con un servicio, sin petición → admitida (el alta de centro); Plataforma con un servicio, **con** petición → rechazada; Plataforma con más de un servicio, **sin** petición → rechazada; Plataforma con más de un servicio, con petición, por el procedimiento → admitida; con petición y perfil Administración → rechazada (`CK_tsu_peticion`, `0126:271-276`).
3. **«Más de un servicio al crearla»**: el recuento se lee con bloqueo de la lista (no un recuento que otra baja de servicio esté cambiando). Una baja de servicio y una creación de unidad a la vez no producen una unidad de un servicio que ya no existe.
4. **`TR_units_service_type`** rechaza la inserción de unidades en un centro con más de un servicio si no es el dueño (`IS_MEMBER(N'db_owner')`, como el resto). La aplicación, antes, devuelve el código cerrado nuevo en vez de dejar pasar el error de la base. **Hecho:** hoy `CreateUnitAsync` lee el servicio con una subconsulta que da error 512 si hay dos filas (`SqlCenterStructureRepository.cs:63`); el error **falla cerrado**, pero se debe comprobar antes con una lectura explícita.
5. **No se concede a nadie** (sin fila en `ambitos_perfil_unidad`), con prueba de que la Administración solo la ve cuando se la concede ella misma, y de que la unidad no sale en las listas de personal de nadie hasta entonces.
6. **El procedimiento repite lo que hace la aplicación al crear una unidad:** nombre y código no repetidos en el centro, con el centro bloqueado; solo puede crearlas Plataforma con la cuenta del ámbito (`0126:534-542` como modelo).

### 6.9 Horario de comunicados por servicio

1. **El historial no puede mezclar dos cosas con el mismo valor nulo.** El borrador dice que `servicio_codigo` es nulo en las filas anteriores. Pero la **frecuencia del resumen** sigue siendo del centro y las filas de historial guardan hora, margen **y** frecuencia (`comunicados_horario_centro_historial`, columnas `resumen_*`). Un cambio de solo la frecuencia no tiene servicio: ¿es nulo también? Entonces «nulo» significaría dos cosas. **Condición:** cada fila del historial dice sin ambigüedad qué cambió (horario de un servicio, o frecuencia del centro) y las anteriores al `0127` se reconocen como tales; un disparador rechaza `servicio_codigo` nulo en las filas nuevas de horario. La forma la decide ingeniería; **la propiedad se prueba**.
2. **Sin valor por defecto silencioso** (apartado 4, condición 2): todo servicio vigente tiene su fila de horario; si no está, el cierre del episodio y la lectura fallan cerrado.
3. **El resumen del Portal Familiar usa la hora de publicación del centro** (`SqlFamilyPortalReader.cs:99` y `Summarize`, `109-118`: `schedule.PublicationTime`). Si la hora se retira de `comunicados_horario_centro`, **este lector se queda sin dato** y el borrador no lo nombra. Hay que decidir qué hora marca el cierre del periodo del resumen de una persona (la del servicio de su unidad actual es la candidata) y probarlo. **[A verificar con ingeniería]**: otros lectores de `comunicados_horario_centro` (la búsqueda por `hora_publicacion` en `src/`).
4. **La pantalla de la Administración que guarda el horario** (`SqlFamilyCommunicationScheduleRepository.SaveAsync`, `38-85`) hoy sustituye la fila del centro. Con **más de un servicio no debe guardar ni leer «el primero»**: rechaza con un código cerrado hasta que el PR B traiga el horario por servicio; si no, la Administración creería cambiar «el horario del centro» y cambiaría el de un servicio.
5. **Permisos** de la tabla nueva como `comunicados_horario_centro`: seguridad por filas (filtro y bloqueo de escritura), la aplicación lee, inserta y borra y no actualiza (`SaveAsync` sustituye); `residapp_tareas` nada. Que la aplicación **no pueda escribir el horario de un servicio que el centro no tiene vigente**.
6. **La regla del `0120` por servicio**: al corregir el servicio de un centro con un solo servicio, el horario nunca cambiado pasa al del servicio nuevo (se conserva lo del `0126:654-659`); al corregir el tipo de una unidad no se toca ningún horario.

### 6.10 La aplicación: lecturas del servicio

**Hecho.** Al menos **diez consultas** leen el servicio del centro con una subconsulta de una sola fila (`SELECT service.servicio_codigo FROM dbo.servicios_centro service WHERE ...`): `SqlProfileScopeDirectoryProvider.cs:21` (el selector de ámbito, camino del inicio de sesión), `SqlAccessInvitationRepository.cs:28`, `SqlAccountLinkRepository.cs:49,102`, `SqlCenterModuleRepository.cs:113`, `SqlCenterServiceTypes.cs:23`, `SqlPlatformCenterDirectory.cs:21,36,101`, `SqlPlatformCenterRepository.cs:45` y `SqlCenterStructureRepository.cs:63`.

**Qué pasa con dos filas:** error 512 («la subconsulta devolvió más de un valor»): **falla cerrado, pero en el inicio de sesión del personal de ese centro** (disponibilidad, art. 32.1.b). Lo peor sería «arreglarlo» con `MAX` o `TOP (1)`, que elige un servicio **en silencio**.

**Condición.** Ninguna consulta elige un servicio con `MAX`, `MIN` ni `TOP`: leen el conjunto y el código decide con orden determinista y sin datos de personas. **Prueba con el mismo patrón que `AtajosDeLecturaTests`** (contar estas formas y fallar si la cifra cambia) y prueba funcional de inicio de sesión, selector de ámbito, invitación y panel de Plataforma con un centro de dos servicios. Con un servicio, nada cambia.

### 6.11 Procedimientos y permisos

1. `GRANT EXECUTE` solo a `residapp_aplicacion` y nada a `residapp_tareas`; cada procedimiento comprueba el ámbito vigente de Plataforma de la cuenta indicada (`0126:534-542`), normaliza el código de servicio (los espacios finales no cuentan al comparar, `0126:67`) y devuelve éxito o un código cerrado **sin cifras ni nombres**.
2. **Códigos de error nuevos:** que no choquen con los de `0126` (51190 a 51198) ni con los de asistencia (51150 a 51157) y que `ApplicationResult.cs` los traduzca sin detalle.
3. La matriz de permisos (`0091`) y su prueba de cobertura incorporan las tablas y procedimientos nuevos (`comunicados_horario_servicio`, `cambiar_servicios_centro` o sus dos, `crear_unidad_plataforma`, `corregir_tipo_unidad`).
4. Regenerar `database/esquema-vigente/` (regla del proyecto).

### 6.12 Documentos que cambian en el PR A

- `antes-de-datos-reales.md` §20: el intervalo del PR A (pregunta 1), los límites del día y la regla provisional del día del traslado (3a), `comunicados_horario_servicio` y las comprobaciones posteriores a la aplicación.
- `expurgo-y-supresion.md`: la tabla nueva de horario por servicio y el historial; el inicio de cuenta de la etapa de día sale de la misma función de 3a (propuesta, plazo sin decidir).
- ADR 0020: apartado «Decidido al construir el `0127`», con lo de 3a, 3b, 4, 6.3 (anular tras traslado) y 6.6 (leer tras la baja del servicio).
- **No** hace falta tocar `Privacy.cshtml` ni la política del portal en el PR A: no cambia lo que ve ninguna persona atendida. Sí en el PR B.

### 6.13 Algo que el PR A hace nuevo: una persona sale de la etapa de día

Hasta ahora nadie podía cambiar de servicio. Con el `0127`, una persona que pasa a la residencia deja **datos de asistencia (marcas, pauta, ausencias) que ninguna pantalla vuelve a enseñar a nadie** (punto 15 del ADR: la pauta y las ausencias solo de quien **está ahora** en una unidad de día). Es lo previsto, pero **el derecho de acceso (art. 15) y de rectificación (art. 16) de esa persona sobre esos datos no tiene vía**, un hueco que el ADR 0019 ya anotaba («una vía para atender el acceso y la rectificación de lo que ninguna pantalla enseña», «Asuntos abiertos») y que ahora puede darse de verdad. **[Persona experta]** y **[Decide Orlando]**: la vía manual (procedimiento de derechos) antes de datos reales.

## 7. Qué decide Orlando

1. **[Decide Orlando] Pregunta 1.** ¿Basta que la base admita dos servicios entre el PR A y el PR B (con las condiciones del apartado 1), o no se concede `EXECUTE` de añadir y quitar servicio a la aplicación hasta el PR B? *Recomendación:* lo primero, con las condiciones. *Alternativa:* lo segundo.
2. **[Decide Orlando] Pregunta 2.** Qué enseña la auditoría del centro de las acciones de Plataforma: «Plataforma» más referencia (recomendado) o el nombre de la cuenta (lo de hoy). Decídelo antes de escribir la consulta del PR B; ya estaba abierta en `antes-de-datos-reales.md:208`.
3. **[Decide Orlando] Pregunta 3a.** Dejar el día del traslado como «en algún momento de ese día», provisional hasta que CJ conteste 2.1. *Recomendación:* sí, con la fecha límite «antes de datos reales».
4. **[Decide Orlando] Pregunta 3b.** Cortar la etapa por cualquier día completo fuera de una unidad de día (recomendado) o solo por el paso por la residencia.
5. **[Decide Orlando] Pregunta 4.** Fallback a la unidad del episodio, con las condiciones del apartado 4. *Recomendación:* sí. *Alternativa:* fallar siempre sin ubicación, que impide cerrar un episodio de quien está de baja.
6. **[Decide Orlando] Pregunta 5.** D2 (`ATTENDANCE_CENTER_ON` y `_OFF` en la auditoría) se queda en el PR B como puerta de fusión (recomendado) o entra ya en el PR A. *Alternativa:* entrarlo en el PR A cambia una pantalla y rompe «sin cambios visibles».
7. **[Decide Orlando] Leer tras quitar el servicio (6.6, punto 5).** Si, tras dar de baja el servicio de Centro de Día, la pantalla de Asistencia se puede abrir en solo lectura para quien tenga una unidad de día con historia (recomendado: cumple el punto 14 del ADR y el art. 15) o se acepta que solo se llegue por la vía manual (alternativa: menos código; el dato queda sin pantalla).
8. **[Decide Orlando] Dónde se guarda la prueba de la petición** (apartado 2, condición 2): documento de operación de Plataforma que lo diga (recomendado) o dejarlo a cada ticket.
9. **[Decide Orlando] La vía manual de acceso y rectificación** de la asistencia de quien ya no está en una unidad de día (6.13), y quién la ejecuta, antes de datos reales.

## 8. Qué valida la persona experta antes de datos reales

- Que referencia + vía + fecha de la petición bastan como constancia de la **instrucción documentada** del responsable (art. 28.3.a), y que el contrato de encargado recoge las instrucciones nuevas: añadir o quitar un servicio, crear una unidad, corregir el tipo.
- **Plazos** de las constancias nuevas, del horario por servicio y de su historial, y desde cuándo corre el plazo de lo propio de la etapa de día (propuesta: desde el último día en una unidad de día, `expurgo-y-supresion.md`): art. 5.1.e y LOPDGDD art. 32 («impedir su tratamiento, incluyendo su visualización»).
- **EIPD y RAT** cuando un centro abre su segundo servicio (art. 35.11), y la información a personas, representantes y familias (art. 13), que es cosa del PR B y del centro.
- Si el apagado automático sin pedir nada a la persona afectada es aceptable (el ADR lo decidió; lo valida el DPO real).
- **La vía de acceso y rectificación** de lo que ninguna pantalla enseña (6.13) y quién la atiende.
- Si el nombre del operador de Plataforma puede enseñarse al centro (pregunta 2).
- Lo que ya seguía abierto del ADR 0020: un solo responsable entre los dos servicios, autoridad (AEPD o APDCAT) y ENS si algún servicio es concertado o público (Llei 32/2010, art. 3), obligación de DPD (LOPDGDD art. 34.1.l), el consentimiento escrito de ingreso (Llei 12/2007, art. 10.c) y las autorizaciones de la familia tras el cambio.

**[CJ]** (sin cambios): 2.1 el día del traslado, 2.2 si `D1-P04` vale entre servicios, 2.3 si la cuenta de faltas empieza de nuevo y 1.3 si la pauta anterior sigue vigente al volver.

## A verificar

- **[A verificar en el código]** Que `eventos_auditoria` acepta `unidad_id` nulo para los eventos de unidad (hoy `AuditAsync` de `SqlProfessionalAccountRepository` recibe el id de la unidad en dos parámetros, `SqlCenterStructureRepository.cs:74`).
- **[A verificar con una prueba]** Qué ve hoy la Administración de un centro de las acciones de Plataforma en la pantalla de auditoría (si la tabla `cuentas` deja leer al operador, como hace pensar el `JOIN` de `SqlAdministrativeAuditDirectory.cs:37`). La copia de lectura de `database/esquema-vigente/politicas/seg.pol_centro.sql` solo trae 4 líneas y no la lista completa de tablas protegidas; no he podido confirmar si `cuentas` tiene seguridad por filas.
- **[A verificar con ingeniería]** Otros lectores de `hora_publicacion` y de `margen_minutos` de `comunicados_horario_centro` distintos de los tres que he visto (`ClinicalEventCloser.cs:150-153`, `SqlFamilyPortalReader.cs:99`, `SqlFamilyCommunicationScheduleRepository.cs:22,53`).
- **[A verificar]** Que `UNIT_CREATE` con `unidad_id` nulo se pinta bien en la pantalla actual de auditoría (apartado 5, condición 3).
- **[A verificar]** Las dos entradas de `normativa-local/` pendientes de renovar en la comprobación de hoy no se citan aquí.
- Lo que sigue pendiente y no cambia con este PR: plazos, estancias temporales (CJ), responsable único, autoridad competente y ENS, y mi lectura del PR B (pantallas, marca «anterior al `0126`», recordatorio de la EIPD, texto de la información a personas y personal).
