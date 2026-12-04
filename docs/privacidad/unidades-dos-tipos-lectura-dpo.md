# Unidades de residencia y de Centro de Día en un mismo centro: lectura de protección de datos

> **BORRADOR del agente `dpo-residapp`. NO está validado.** Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales. No soy el delegado de protección de datos designado ni abogado: es una segunda lectura, no un dictamen.
>
> Fecha: 2026-12-04. Rama leída: `pregunta-cj-estancia-temporal`. Consulta previa al ADR 0020 (que enmendará el 0017) y al script `0126`. **Nada está construido.**
> Fuente de la consulta: `docs/tareas/alta-prioridad/pendientes-centro-de-dia.md`, apartado «5 octies» (líneas 151 a 184).

Etiquetas: **[Hecho]** comprobado en el repositorio; **[Suposición]**; **[Opinión]** criterio mío que debe confirmar una persona experta; **[Decidir]** quién debe decidir; **[A verificar]** no confirmado.

## 0. Conclusión

Ninguna de las seis decisiones es inadmisible. Se pueden construir con las condiciones de este documento.

El riesgo más importante no está en dar un tipo a cada unidad, sino en **lo que pasa con una persona después de cambiar de servicio**: quién sigue viendo lo anotado en la etapa anterior, cuánto se conserva, que la regla de la base pase a mirar el centro en vez de la persona y que lo ya anotado deje de poder leerse.

| Decisión | Veredicto |
| --- | --- |
| 1. El tipo de la unidad lo fija Plataforma | Admisible con condiciones |
| 2. El tipo no cambia, salvo error en una unidad que nunca ha tenido personas | Admisible con condiciones |
| 3. Un horario de comunicados por servicio | Admisible |
| 4. Cambio de servicio con un traslado, en los dos sentidos | Admisible con condiciones (las que más pesan) |
| 5. Una sola etiqueta con los nombres de los servicios | Admisible |
| 6. Un interruptor de asistencia por centro | Admisible con condiciones (una cambia la regla propuesta para la base) |
| Filtro «Servicio» en las listas de personas | Admisible, con una aclaración en el ADR |

Nada de esto autoriza datos reales.

### Palabras que se usan

- **Responsable del tratamiento:** quien decide para qué y cómo se usan los datos. Aquí, el centro.
- **Encargado:** quien los trata por cuenta del responsable y siguiendo sus instrucciones. Aquí, ResidApp. Un **subencargado** es un proveedor del encargado.
- **Base jurídica:** el motivo legal que permite tratar un dato (art. 6 RGPD). Los datos de salud necesitan además una **excepción** del art. 9, que en general prohíbe tratarlos.
- **Finalidad:** para qué se usa un dato. **Minimización:** usar solo los necesarios.
- **Plazo de conservación:** hasta cuándo se guarda. **Expurgo:** borrado ordenado al vencer. **Bloqueo:** guardar un dato apartado, sin usarlo, solo para responsabilidades legales.
- **EIPD:** evaluación de impacto en protección de datos, el documento donde el centro analiza los riesgos. **RAT:** registro de actividades de tratamiento, el inventario de lo que se hace con los datos.
- **DPD o DPO:** delegado de protección de datos. **AEPD:** autoridad española. **APDCAT:** autoridad catalana. **ENS:** Esquema Nacional de Seguridad.
- **Seguridad por filas:** filtro de la base que impide leer filas de otro centro. **Disparador:** regla de la base que se ejecuta al escribir. **Procedimiento con permisos del dueño:** programa de la base que se salta la seguridad por filas y por eso debe comprobar él quién llama.
- **Intervalo de ubicación:** registro de en qué unidad estuvo una persona y entre qué fechas (`intervalos_ubicacion_residente`).
- **`D1-P04`:** regla de traslado respondida por CJ (`docs/flujos-clinicos/gestion-basal-barthel.md:68`): los episodios abiertos pasan a la unidad de destino y los cerrados solo se abren con un motivo, 1 hora y con auditoría. **Auditoría:** registro de quién hizo qué.
- **Etapa de día:** tiempo en que una persona está en una unidad de Centro de Día.

## 1. Condiciones que cambian algo de lo decidido

Por orden de gravedad.

### 1.1. Todas las unidades de un centro son del mismo responsable (condición previa)

- **[Hecho]** Lo anotado en 5 octies es que «la Administración es la misma» (`pendientes-centro-de-dia.md:153`). El ADR 0017 dejaba abierto «Si la entidad es **un responsable o dos**» (`0017-tipo-de-servicio-del-centro.md:55`).
- **Norma.** RGPD art. 4.7: responsable es «la persona física o jurídica, autoridad pública, servicio u otro organismo que, solo o junto con otros, determine los fines y medios del tratamiento».
- **Por qué importa.** Las mismas personas administrando no equivale a la misma entidad. Si la unidad de día fuera de otra entidad (o se gestionara por encargo de otra Administración), compartir basal, antecedentes y episodios sería entregar datos de salud de un responsable a otro, y la seguridad por filas, que separa por centro, no los separaría.
- **Acción.** Escribirlo como regla fija en el ADR 0020: un centro de ResidApp tiene un solo responsable; si hay dos, son dos centros (apartado 1 de las pendientes). El contrato lo declara el centro. No se construye ningún campo para ello.

### 1.2. Decisión 6: «centro con el servicio de Centro de Día» no basta como regla de la base

- **[Hecho]** Hoy las reglas de la asistencia comprueban el tipo del centro (`0115`, y las vigentes de `0118`, líneas 20 y 47). Como todas las personas del centro son de ese tipo, con eso bastaba. La lectura exige además que el centro **sea** de Centro de Día (`SqlAttendanceRepository.cs:460-468`).
- **Riesgo.** Cambiado tal cual a «centro con el servicio», se podría anotar asistencia, pauta o ausencias a una persona de la unidad de residencia. Y al cerrar la unidad de día, lo ya anotado dejaría de poder leerse.
- **Norma.** RGPD art. 5.1.c (solo lo necesario), 5.1.d (exactitud), 15 (acceso) y 16 (rectificación).
- **Condiciones.**
  1. «Centro con el servicio» vale **solo para el interruptor**.
  2. La marca de un día exige que la persona estuviera en una unidad de Centro de Día **ese día**. La pauta nueva y la ausencia nueva exigen que lo esté **ahora**. No se anota nada con fecha anterior a su entrada en la unidad de día.
  3. Rectificar lo ya anotado (incluidas las ausencias anuladas o acortadas) sigue siendo posible después del traslado.
  4. **Escribir depende de lo que el centro y la persona tienen ahora; leer, de lo que tuvieron.** Cerrar la unidad de día no hace desaparecer lo anotado (ADR 0019, punto 8: apagar no oculta).

### 1.3. Decisión 4: «sin borrarse ni cerrarse» y las lecturas por la unidad actual

- **[Hecho]** El alcance de las consultas de asistencia usa la ubicación **actual** (`SqlAttendanceRepository.cs:31-49`, línea 40). La lista de un día pasado filtra por la unidad actual, no por la de aquel día (117-152). El seguimiento cuenta desde la fecha más reciente entre alta y ficha (264-340, en especial 312-314). Una reactivación tras una baja puede hacerse en cualquier unidad activa y crea un intervalo nuevo, sin traslado (`SqlResidentStatusRepository.cs:212-229`).
- **Condiciones.**
  1. El servicio de cada día se deduce de los **intervalos de ubicación**, nunca de la tabla de traslados: también se cambia de servicio al reactivar.
  2. La lista de un día pasado usa la unidad **de ese día**. Si no, una asistencia anotada desaparece al trasladar a la persona y los días de residencia saldrían como «Sin anotar».
  3. El seguimiento cuenta solo desde el inicio de la **etapa de día actual**; no salta por encima de una temporada en la residencia.
  4. Hay que fijar qué unidad cuenta **el día del traslado** (pregunta a CJ). La misma regla para escribir y para leer.
  5. **La pauta antigua no puede volver a aplicarse en silencio.** Si no se cierra, al regresar la persona se la espera los mismos días que antes: eso contesta de hecho la pregunta 1.3 que CJ aún no ha respondido (`estancia-temporal-residencia-cj`), y puede dejar un dato inexacto (art. 5.1.d). Mientras CJ no conteste, que se vea que la pauta es anterior a la temporada fuera para que alguien la revise, o que el ADR declare el comportamiento como provisional. **[Decidir]** Orlando.

### 1.4. Decisión 6: la confirmación al encender no cubre a quien llega después

- **[Hecho]** Se confirma que el centro «**ya ha informado** a las personas que acuden» (`Views/Asistencia/Ajustes.cshtml:59`; ADR 0019, punto 8). En un centro con dos servicios, personas de la residencia pasarán a la unidad de día después.
- **Norma.** RGPD arts. 12.1 y 13; art. 5.2 (poder demostrarlo).
- **Acción.** Cambiar el texto para que diga también que **informará a quien se incorpore después, antes de anotar su asistencia**. No hace falta casilla ni registro por persona.

### 1.5. Filtro «Servicio» en la dirección de la página

- **[Hecho]** El ADR 0017, punto 9 (`0017:30`), dice de la etiqueta que «No aparece en correos, títulos de pestaña, direcciones, cookies ni en la auditoría de ninguna persona». El filtro irá en la dirección (`pendientes-centro-de-dia.md:176`).
- **[Opinión]** No es incompatible: la frase protege contra que el tipo de servicio quede unido a una persona, y un filtro de lista no identifica a nadie.
- **Acción.** Aclararlo en el ADR 0020 y no poner nunca en una misma dirección el filtro y el identificador de una persona (revisar los enlaces de «volver a la lista»).

## 2. Decisión por decisión

### Decisión 1. El tipo de una unidad lo fija Plataforma

**Admisible con condiciones.**

**Porqué.** El contrato de encargado debe fijar «el objeto, la duración, la naturaleza y la finalidad del tratamiento, el tipo de datos personales y categorías de interesados» (RGPD art. 28.3), y el encargado trata los datos «únicamente siguiendo instrucciones documentadas del responsable» (art. 28.3.a). Que Plataforma cree la unidad **a petición documentada del centro** encaja con eso. Se justifica por sí sola, sin depender de cómo se facture.

**Condiciones.**

1. De cada unidad creada por Plataforma queda quién, cuándo, tipo, referencia de la petición del centro (la asigna ResidApp), vía de la petición (lista cerrada) y su fecha, como en el ADR 0015 (`0015:65-67`). Sin texto libre.
2. La base lo impone: quien no es Plataforma solo puede crear una unidad del único servicio del centro; con varios servicios, solo Plataforma; nadie puede cambiar la columna por la vía ordinaria.
3. **Una sola fuente de verdad** sobre qué servicios tiene el centro. Hoy es `centros.tipo_de_servicio`. El ADR 0020 debe decir cuál la sustituye y cómo adquiere un centro su segundo servicio; no pueden quedar dos que puedan discrepar. **[Opinión]** Un registro propio de solo añadir, escrito por Plataforma con la petición, refleja mejor el contrato que deducirlo de las unidades. **[Decidir]** Orlando.
4. **Quién ve la unidad nueva.** **[Hecho]** Una unidad solo se ve si está concedida al ámbito (`0006-perfil-plataforma.md:8-9`; `SqlCenterStructureRepository.cs:63-64`). Si la crea Plataforma, debe concederla solo a los ámbitos de **Administración** vigentes de ese centro, con constancia; el reparto al personal lo hace la Administración. Plataforma no elige qué profesionales la ven.
5. La pantalla de Plataforma muestra de cada unidad nombre, tipo, estado y fecha. Nunca ocupación ni personas.
6. Es una excepción nueva a «Plataforma no cambia un centro ya creado» (`0006:48`): enmendar los ADR 0006 y 0008.

### Decisión 2. El tipo no cambia, salvo error en una unidad que nunca ha tenido personas

**Admisible con condiciones.** Además es una garantía de protección de datos: como una unidad con historia no cambia nunca, el servicio de cualquier día pasado se puede saber, y de él dependen las finalidades y el cómputo de los plazos (apartado 3). Condiciones en el apartado 6.

### Decisión 3. Un horario de comunicados por servicio

**Admisible.** El horario no es un dato personal (solo lo es la cuenta de quien lo cambia).

Para construirlo:

- Horario por centro y servicio. **[Hecho]** Hoy la clave es solo el centro (`0051`, líneas 13-18) y el historial es inmutable (21-39): se añade el servicio sin reescribir lo anterior. Abrir un servicio crea su horario sin pisar el existente.
- Usa la unidad en la que está **la persona** al guardar. **[Hecho]** La corrección de un comunicado lee hoy la unidad del episodio (`SqlFamilyCommunicationCorrection.cs:33`), que tras un traslado puede no ser la actual.
- Lo ya guardado conserva su hora. Si no se puede leer el servicio, no se supone «Residencia».
- La frecuencia sigue siendo del centro. Los correos a la familia siguen sin nombrar el servicio.
- La familia debe saber que la hora puede cambiar con el servicio (información del centro).

### Decisión 4. Cambio de servicio con un traslado

**Admisible con condiciones:** las de 1.3 y los apartados 3 y 4.

**Porqué es admisible.** El responsable es el mismo (condición 1.1) y el fin general, atender a la persona, continúa. Rehacer alta, basal y antecedentes duplicaría datos de salud, contra la minimización. La alternativa de baja y alta, además, ya se descartó por lo que pidió CJ.

### Decisión 5. Una sola etiqueta

**Admisible.** Describe el centro, no a una persona. Condiciones: se deduce de los servicios verificados en la base (nunca de la cookie), mantiene los límites del ADR 0017 punto 9, las frases sobre una persona siguen el servicio de **su** unidad y, si no tiene unidad actual (baja) o la página no habla de una persona concreta, se usa «el centro».

### Decisión 6. Un interruptor de asistencia por centro

**Admisible con condiciones:** 1.2 y 1.4. Que sea del centro es correcto: informar y evaluar son deberes del responsable.

### Filtro «Servicio»

**Admisible.** Se filtra en el servidor, solo reduce lo que el ámbito ya ve y solo aparece si el ámbito tiene más de un servicio. No separar las listas ordenadas por urgencia es acertado. Aclaración de 1.5. Si algún día los indicadores de Dirección se separan por servicio, harán falta reglas para cifras pequeñas.

## 3. Finalidades, plazos, información, registro y evaluación de impacto

### 3.1. Finalidades

El ADR 0017 prohibió cambiar el tipo porque «cambiarla con datos cambiaría las finalidades, las bases jurídicas y los plazos» (`0017:23`). Ahora el tipo de la unidad sigue sin cambiar; quien cambia es la persona, con una fecha registrada. Eso permite tratar cada etapa por separado.

- **Lo que sigue con la persona** (identificación, basal, antecedentes, episodios abiertos, familiares vinculados): **[Opinión]** es el mismo fin de atención o uno compatible. RGPD art. 5.1.b y art. 6.4, que para valorarlo pide mirar, entre otras cosas, la «relación entre los fines», el contexto, la naturaleza de los datos, las consecuencias y las garantías. Lo confirma una persona experta.
- **Lo propio de la etapa de día** (asistencia, nota, pauta, ausencias programadas): su fin de gestión diaria termina con la etapa. Se conserva lo que corresponda, pero no se usa para otra cosa.
- **Bases.** **[Opinión]** Las decide el centro: art. 6.1.b (contrato) o, si el servicio es función pública, 6.1.e, y art. 9.2.h, que cubre la «prestación de asistencia o tratamiento de tipo sanitario o social, o gestión de los sistemas y servicios de asistencia sanitaria y social», con secreto profesional (9.3) y, en España, apoyo en una norma con rango de ley (LOPDGDD art. 9.2).
- **Ingreso en la residencia.** Llei 12/2007 art. 10.c: «El consentimiento debe darse por escrito cuando implique el ingreso en un establecimiento residencial de servicios sociales». Es el consentimiento a la **intervención**, no el consentimiento del RGPD. Lo recoge el centro (con las medidas de apoyo o la representación que procedan, Ley 8/2021). La aplicación no debe presentarlo como consentimiento de datos ni exigir una casilla para trasladar.
- **Autoridad y seguridad.** Llei 32/2010 art. 3.f incluye en el ámbito de la APDCAT a las entidades privadas que prestan servicios públicos «si se trata de ficheros y tratamientos vinculados a la prestación de dichos servicios». Si en el centro piloto un servicio es concertado y el otro privado, puede haber dos autoridades para un mismo centro, y el ENS para los tratamientos vinculados al concierto **[A verificar]**.
- **DPD.** LOPDGDD art. 34.1.l obliga a «Los centros sanitarios legalmente obligados al mantenimiento de las historias clínicas de los pacientes». Si el centro entra en esa letra u otra **[A verificar]**, se aplica a todo el centro.

### 3.2. Plazos de conservación

- **[Hecho]** Lo clínico se propone conservar desde la última baja, incluidas las estancias anteriores (`expurgo-y-supresion.md:36` y `:63`). Un traslado no es una baja.
- Mínimos legales vigentes en los textos consolidados leídos: Llei 21/2000 art. 12.4, «como mínimo durante quince años desde la fecha de alta de cada proceso asistencial» (para la documentación que enumera); Ley 41/2002 art. 17.1, «como mínimo, cinco años contados desde la fecha del alta de cada proceso asistencial».
- Si un cambio de servicio es el «alta de un proceso asistencial» no está decidido. **[Decidir]** persona experta. Seguir contando desde la baja conserva más, nunca menos.
- **Lo propio de la etapa de día** no es sin más historia clínica. Su plazo sigue sin decidir (ADR 0019, punto 11), pero ahora hay que fijar **desde cuándo se cuenta**: **[Opinión]** desde el último día en una unidad de Centro de Día (teniendo en cuenta varias etapas), no desde la baja del centro; si no, quien pasa a la residencia arrastra esos datos durante años sin fin que lo justifique (art. 5.1.e). Se puede calcular con los intervalos y el tipo inmutable. Una versión de pauta no se borra mientras explique un día que se conserva. No invento ningún número.
- No hay mecanismo de bloqueo (LOPDGDD art. 32) para esos datos. **[Decidir]** DPD: borrar o bloquear.
- Añadir este «inicio del cómputo» al catálogo de `expurgo-y-supresion.md`.

### 3.3. Información a la persona, a su representante y a la familia

La da el centro; ResidApp la apoya.

- Norma: RGPD arts. 12.1 y 13; Llei 12/2007 art. 10.a y 10.c («información previa con relación a cualquier intervención que los afecte»); Ley 41/2002 art. 5.1 y 5.2 (el paciente es informado, y «cumpliendo con el deber de informar también a su representante legal»).
- **[Opinión]** Una sola cláusula, con una parte común y un apartado por servicio, y aviso **antes o al hacer** el cambio de lo que cambia: qué se registra, quién lo ve, a qué hora llegan los comunicados y que el historial acompaña.
- La familia vinculada sigue igual tras el traslado. El centro debe revisar en ese momento a quién autorizó la persona o su representante; no es algo que la aplicación decida.
- `Views/Home/Privacy.cshtml` habla de «una residencia o un centro de día» (líneas 23-24 y 38) y no menciona la asistencia: hay que actualizarla.
- **[Opinión]** Opcional: un aviso informativo, que no bloquee, en el formulario de traslado cuando el destino es de otro servicio. **[Decidir]** Orlando.

### 3.4. Registro de actividades y evaluación de impacto

- **RAT del centro (art. 30.1):** los dos servicios, el cambio de uno a otro y la asistencia solo en la etapa de día. **RAT de ResidApp como encargada (art. 30.2):** actualizar las categorías de tratamiento.
- **EIPD:** revisarla al abrir el segundo servicio (art. 35.11: «al menos cuando exista un cambio del riesgo»). Una sola puede cubrir los dos (art. 35.1: «Una única evaluación podrá abordar una serie de operaciones de tratamiento similares»). Riesgos que debe recoger: personal con las dos unidades que ve ambas etapas; personal de la unidad de origen que conserva episodios cerrados; datos de la etapa de día después de terminada; lectura por la unidad actual; pauta que revive; familiares cuya autorización no se revisa; cifras pequeñas si se factura por persona.

## 4. Quién puede ver qué

### 4.1. Hoy

- **[Hecho]** Un perfil ve los episodios cerrados de las unidades de su ámbito según la unidad **del episodio**, esté donde esté la persona (`SqlChangeInboxDirectory.cs:28-47`). El acceso con motivo, 1 hora, es solo para Enfermería y Medicina, con la unidad actual de la persona en su ámbito y para unidades de origen que no tienen (79-107).
- Por tanto: quien tiene **las dos unidades** ve las dos etapas sin pedir nada (la barrera de `D1-P04` no actúa para él); quien tiene **solo la de origen** sigue viendo los episodios cerrados allí; quien tiene **solo la de destino** necesita pedirlo con motivo.
- Es la regla existente y no la reabro. Debe constar en la EIPD y en la información. No propongo cómo asignar al personal.
- Administración alcanza todo el centro, sin nota de asistencia ni motivo de ausencia (ADR 0019). La familia vinculada recibe sus comunicados; nunca ve asistencia ni por qué servicios pasó la persona.

### 4.2. Si basta `D1-P04`

**Para lo clínico, sí:** Llei 21/2000 art. 11.1 («los profesionales asistenciales del centro que están implicados en el diagnóstico o el tratamiento del enfermo deben tener acceso a la historia clínica») y 11.4 (administración y gestión, solo lo relacionado con sus funciones). Confirmar con CJ que su respuesta, anterior a que hubiera tipos en un mismo centro, vale también entre servicios, y anotarlo en `gestion-basal-barthel.md:68`.

**Para la asistencia, no:** `D1-P04` no la contempla. Propuesta **[Decidir]** Orlando:

- La lista de un día pasado la ve quien tiene en su ámbito la unidad de Centro de Día en la que la persona estaba **ese día**.
- La pauta y las ausencias (incluidas las «Terminadas», con su motivo) solo se muestran de quien **está ahora** en una unidad de Centro de Día.
- Quien solo tiene la unidad de residencia no las ve.
- El resto se atiende, si alguien ejerce su derecho de acceso o rectificación, por la vía manual que falta (ADR 0019, línea 45).

Con ello se resuelve, para el cambio de servicio, lo que el ADR 0019 dejó sin examinar (línea 47: la unidad actual ve la asistencia pasada).

**[Hecho]** Hoy puede trasladar la Administración, o Enfermería con permiso de traslado (`ResidentTransferApplicationService.cs`), y eso ahora cambia de servicio. No se propone cambiarlo; sigue pendiente de validación (`antes-de-datos-reales.md` §16). La auditoría del traslado sigue sin nombrar el tipo.

## 5. La asistencia: centros y personas que ya existen

| Caso | ¿Bastan las confirmaciones actuales? |
| --- | --- |
| Residencia que abre su primera unidad de día | Sí para empezar: el interruptor está apagado y se confirma al encenderlo, con el texto de 1.4 |
| Personas que pasan a la unidad de día después de encendida | Solo con el texto de 1.4: el centro declara que informará a cada una antes de anotar |
| Centro de Día con la asistencia encendida que abre una unidad de residencia | La asistencia no cambia (la residencia nunca la tiene). Toca revisar EIPD, RAT e información |
| Se cierra la unidad de día y meses después se abre otra | El interruptor seguiría encendido y se volvería a anotar sin confirmar nada. **[Decidir]** Orlando: si se apaga al quedarse el centro sin unidades de día activas |

Las confirmaciones son una declaración del centro, no una prueba de que cada persona fue informada. En todos los casos vale la regla de fecha de entrada (1.2).

## 6. Plataforma crea unidades y corrige su tipo

### 6.1. Constancia

- **Datos:** unidad, centro, número de versión, tipo, motivo (lista cerrada: `ALTA` o `ERROR_DE_ALTA`), cuenta, perfil y momento. En las creadas por Plataforma, además referencia, vía y fecha de la petición. Sin cifras, nombres de personas ni texto libre.
- En las unidades que toman el tipo solas, el autor puede ser la Administración.
- La cuenta es un dato personal del operador. El **plazo de la constancia queda sin decidir**, con el mismo criterio que las de módulos: prueba de lo contratado, no historia clínica.
- El centro la ve en su auditoría como actuación de Plataforma.

### 6.2. «Nunca ha tenido personas» sin que Plataforma vea cuántas

- **Qué es «nunca»:** no hay ninguna fila de intervalo de ubicación en esa unidad, abierta o cerrada. Como defensa añadida: ni episodios, basales, cierres cotidianos, bajas, suspensiones ni traslados que la tengan como origen o destino.
- Un procedimiento con permisos del dueño que comprueba que quien llama es Plataforma y devuelve **solo sí o no**, como `centro_tiene_personas` (`0113:140-159`).
- Se calcula al abrir la corrección de **una** unidad, no como columna de la lista (sería un mapa de qué unidades están ocupadas).
- Un único código de error, sin decir por qué. La auditoría, en la misma transacción y sin el tipo.
- **Altas simultáneas.** **[Hecho]** La clave ajena de los intervalos apunta al índice `UX_units_center_id` (`0002`, líneas 92 y 331). **[Suposición]** Bloquear la fila de la unidad por su clave principal puede no detener un alta que entra a la vez; el bloqueo debe pasar por ese índice y demostrarse con una prueba.
- La corrección antigua del tipo del centro (`corregir_tipo_servicio_centro`) se retira o se sustituye. Un disparador de guarda impide cambiar la columna por otra vía.
- Si la unidad corregida a Centro de Día tiene habitaciones, hay que decidir qué pasa con ellas (cuestión de diseño, no de datos personales).

## 7. Contar personas por centro, servicio y mes para facturar (sin decidir)

### 7.1. Si cuenta la aplicación

**Solo es admisible como instrucción documentada del centro, dentro del contrato** (ADR 0015, punto 9, `0015:115-116`). Si ResidApp cuenta por decisión propia para su propia finalidad (facturar), pasaría a ser responsable de ese tratamiento: RGPD art. 28.10 («al determinar los fines y medios del tratamiento, será considerado responsable») y LOPDGDD art. 33.2, segundo párrafo («quien figurando como encargado utilizase los datos para sus propias finalidades»). **[Opinión]** Como responsable, no tendría una excepción del art. 9 para tratar datos de personas atendidas.

Condiciones:

1. Regla de cómputo escrita en el contrato.
2. Solo la cifra por centro, servicio y mes. Nunca unidad, día, listas ni nombres.
3. Solo a partir de los intervalos de ubicación; no de asistencia, suspensiones, episodios ni ausencias, que dicen cosas de salud o vida que no hacen falta.
4. Se calcula dentro de la base y devuelve solo agregados. Plataforma sigue sin poder leer personas.
5. La cifra exacta aunque sea pequeña es una excepción escrita a la «cifra mínima», solo para facturar. Riesgo residual: quien conozca el centro puede deducir de un cambio de 1 que alguien ha fallecido o se ha trasladado.
6. Ningún otro uso: ni cuadros de mando, ni comparativas, ni material comercial.
7. La cifra guardada al facturar es una copia derivada: plazo según las obligaciones contables y fiscales **[A verificar]** (no están en la base local), no el clínico.
8. La Administración ve la misma cifra; los importes, fuera de la aplicación; cada consulta o cierre de mes, en auditoría.
9. Quien lleve la contabilidad recibe solo totales.
10. Enmendar el ADR 0006.

### 7.2. Si lo declara el centro

**Es la vía más limpia:** Plataforma no cuenta ni ve nada de las personas. El contrato fija qué se declara, cada cuánto y cómo se verifica **sin que ResidApp acceda a personas**.

### 7.3. Qué habría que pactar en el contrato

Instrucción, regla de cómputo, nivel de detalle, quién recibe la cifra, periodicidad, excepción de cifras pequeñas, prohibición de otros usos, plazo, cómo se resuelve una discrepancia sin mandar listas de personas y qué ocurre al terminar el contrato.

**La decisión 1 se sostiene con cualquiera de las dos vías** (apartado 2).

## 8. SAD y estancias temporales: qué no cerrar ahora

### 8.1. SAD (ayuda a domicilio)

- **Un centro, un responsable** (1.1). En un SAD municipal adjudicado a una empresa, el responsable sería probablemente el ayuntamiento, la empresa encargada y ResidApp subencargada **[A verificar]**: no podría compartir centro con la residencia de esa empresa. No diseñar nada que dé por hecho que el historial puede pasar de uno a otro.
- Una persona podría recibir a la vez SAD y Centro de Día. **[Hecho]** El modelo solo admite una ubicación activa (`UX_rli_active`, `0002:342`). Anotar ese supuesto en el ADR 0020 y no repetirlo sin necesidad en facturación, filtro, etiqueta ni textos.
- No añadir ahora campos de domicilio.

### 8.2. Estancias temporales

- La ley las prevé: Ley 39/2006 art. 25.2, la atención residencial puede ser permanente o «temporal, cuando se atiendan estancias temporales de convalecencia o durante vacaciones, fines de semana y enfermedades o periodos de descanso de las personas cuidadoras no profesionales».
- Por eso, ahora: no tratar el paso a la residencia como definitivo, no cerrar la pauta, no empezar a expurgar tras la primera salida de la unidad de día y admitir varias etapas.
- No añadir todavía un campo de fecha prevista de regreso. Un motivo de la estancia sería dato de salud (lista cerrada si algún día se pide).
- Si el consentimiento escrito de ingreso aplica a una estancia temporal **[A verificar]**.

## 9. Condiciones del script `0126` y del ADR 0020

### 9.1. Script `0126`

**Estructura y migración**

1. Script nuevo; ninguno aplicado se edita. Todo en una transacción, con `XACT_ABORT` (si algo falla se deshace entero) y comprobaciones previas.
2. Columna de tipo en `unidades`: código de lista cerrada, comparación exacta (sin colar mayúsculas ni espacios al final), obligatoria y **sin valor por defecto** que se quede después de migrar.
3. Las unidades existentes, activas o no, toman el tipo de su centro. **[Opinión]** Es correcto porque el tipo de un centro con personas no se podía cambiar. Antes de datos reales, comprobar con cada centro que no haya ya una «Residencia» que use una unidad como unidad de día: una vez ocupada no se podría corregir y habría que crear otra y trasladar.
4. El centro reservado de Plataforma no tiene unidades.
5. No inventar autores en la constancia: sin fila significa «anterior al script», como en `0113`.
6. No toca datos de personas, horarios existentes ni el interruptor. Verificar después solo con lecturas.

**Garantías en la base**

7. `DENY UPDATE` de la columna para la aplicación; disparador que valida el tipo al insertar.
8. Constancia de solo añadir, con seguridad por filas, incorporada a la matriz de permisos (`0091`) y a su prueba de cobertura. Nada para la cuenta de tareas programadas (`residapp_tareas`).
9. Cada procedimiento con permisos del dueño comprueba quién llama.
10. Cambiar **todas** las lecturas de `centros.tipo_de_servicio`: reglas de asistencia (`0115` a `0118`), `fijar_horario_inicial_centro` (`0114`), corrección y guarda (`0113`, `0120`) y código de la aplicación.
11. Reglas por persona de 1.2, con `FORCESEEK` donde haga falta (precedente de interbloqueos en `0117` y `0118`).
12. Horario de comunicados por centro y servicio.

**Pruebas**

13. Traslado en los dos sentidos; reactivación en otro servicio; escritura rechazada para quien no está en unidad de día; lectura tras cerrar la unidad de día; permisos; concurrencia de la corrección; correos neutros; auditoría sin tipo; lectura fallida que no se presenta como «no hay».

### 9.2. ADR 0020

- Que **no autoriza datos reales**.
- Qué enmienda: ADR 0017 (puntos 1 a 7 y 9 a 11, y el asunto abierto del paso de un servicio a otro, que **sigue abierto entre centros distintos**), ADR 0019 (interruptor, reglas por persona, alcance de lectura), ADR 0006 y 0008, y nota en el punto 9 de «Puertas abiertas» del 0015.
- La regla de un solo responsable; que el tipo no codifica titularidad ni concierto.
- Lista cerrada de lo que depende de la unidad y lo que depende del centro, y qué se hace con una función nueva que dependa del tipo.
- Datos de la etapa de día: quién los ve, plazo sin decidir y desde cuándo se contará.
- Supuesto de una sola ubicación a la vez; SAD fuera de alcance; estancias temporales pendientes de CJ; aclaración del filtro en la dirección.
- Documentos a actualizar: `expurgo-y-supresion.md`, `antes-de-datos-reales.md` (§9, lo que ve Plataforma), `politica-privacidad-portal`, `Privacy.cshtml`, `gestion-basal-barthel.md` (`D1-P04`) e `INDICE.md`.

## 10. Qué debe validar una persona experta antes de usarlo con datos reales

1. Que los dos servicios son de un mismo responsable y, si alguno es concertado o público, qué autoridad es competente y si se aplica el ENS.
2. Si el centro es «centro sanitario» a estos efectos y si necesita DPD.
3. Las bases de cada servicio (art. 6 y 9.2.h con LOPDGDD art. 9.2) y la compatibilidad de fines al cambiar.
4. El consentimiento escrito de ingreso y quién decide por un residente con apoyos.
5. Los plazos, desde cuándo se cuentan, si un traslado es un alta de proceso, y borrar o bloquear.
6. Quién ve los datos de la etapa de día.
7. Las autorizaciones de la familia tras el cambio.
8. La cláusula de facturación y la excepción de cifras pequeñas, si cuenta la aplicación.
9. Las cláusulas informativas, la EIPD, el RAT y el contrato de encargado.

## A verificar o decidir

### Preguntas para Orlando, por importancia

1. ¿Son los dos servicios de la misma entidad jurídica? ¿Alguno es concertado o público en el centro piloto?
2. ¿Quién ve los datos de la etapa de día después del traslado? (propuesta en 4.2).
3. Mientras CJ no conteste, ¿la pauta antigua revive al regresar, y cómo se avisa? (1.3).
4. ¿Se cambia el texto de la confirmación del interruptor? (1.4).
5. ¿Dónde queda registrado qué servicios tiene un centro y cómo se añade el segundo? (decisión 1).
6. ¿La unidad que crea Plataforma se concede solo a la Administración del centro? (decisión 1).
7. ¿Se apaga la asistencia al quedarse sin unidades de día? (apartado 5).
8. ¿Se acepta la aclaración del filtro en la dirección? (1.5).
9. ¿Aviso informativo en el traslado entre servicios? (opcional).
10. Más adelante: ¿la cifra la da la aplicación o la declara el centro?

### Preguntas para CJ

1. El día en que una persona pasa de un servicio a otro, ¿cuenta como día de Centro de Día?
2. ¿Vale `D1-P04` sin cambios al pasar de servicio (episodios abiertos que pasan, borrador de basal que se rehace)?
3. Las ya enviadas sobre estancias temporales (1.1 a 1.3).
4. Al volver a la unidad de día, ¿el seguimiento de ausencias empieza de nuevo?

### A verificar

- Responsable en un SAD adjudicado; autoridad y ENS en un centro con servicios de distinta titularidad (`ens-rd-311-2022`, art. 2).
- Obligación de DPD.
- Consentimiento escrito en estancias temporales.
- Plazos contables de la cifra de facturación.
- Visibilidad de la unidad nueva para la Administración y concesión por Plataforma bajo la seguridad por filas actual.
- Otras listas con filtro de unidad (cambios ordinarios de Enfermería, pendientes de Dirección): no revisadas.

## Fuentes

Base local `normativa-local/` (índice generado el 2026-12-04; comprobación más antigua, 2026-11-20). Los textos consolidados sirven de consulta y no son la versión oficial; las leyes catalanas están en castellano (versión del BOE; el original está en el DOGC).

| Norma | Versión | Comprobada |
| --- | --- | --- |
| RGPD, Reglamento (UE) 2016/679 | Consolidada a 2016-05-04 | 2026-11-20 |
| LO 3/2018 (LOPDGDD) | BOE actualizado 2026-10-08 | 2026-11-20 |
| Ley 41/2002 | BOE actualizado 2026-11-27 | 2026-12-04 |
| Llei 21/2000 | BOE actualizado 2026-02-16 | 2026-11-20 |
| Llei 12/2007 | BOE actualizado 2026-11-18 | 2026-11-20 |
| Llei 32/2010 | BOE actualizado 2026-11-17 | 2026-11-20 |
| Ley 39/2006 | BOE actualizado 2026-11-11 | 2026-11-20 |
| CEPD, directrices 07/2020 (responsable y encargado), en inglés | PDF de la base local | 2026-11-20 |

La comprobación del 2026-12-04 no pudo descargar las novedades del reglamento de productos sanitarios ni de la directiva de comunicaciones electrónicas, y dejó pendientes de renovar la Ley 40/2015 y el Estatuto de los Trabajadores. Ninguna se cita aquí como fundamento.

Ayuda a la lectura previa: `centro-de-dia-lectura-dpo.md`, `centro-de-dia-asistencia-lectura-dpo.md`, `centro-de-dia-pauta-fecha-efecto-lectura-dpo.md` y `modulos-opcionales-lectura-dpo.md`.
