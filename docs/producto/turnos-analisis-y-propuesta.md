# Turnos de trabajo: análisis y propuesta

**Estado (2027-01-02):** análisis y propuesta. Orlando decidió ese día tres cosas: el cierre del Auxiliar pasa a ser **por turno**, es **Administración quien marca los turnos del día** de su centro, y el Auxiliar puede cerrar también el turno inmediatamente anterior. También dio el visto bueno al cambio en la base de datos de la primera fase, que **está construida** (script `0148`; apartado 6, «Cómo ha quedado»). Las fases 2 a 4 no tienen decisión. Los apartados 1 a 5 describen la aplicación de antes de esa fase.

**Origen.** Orlando pidió valorar si lo que ResidApp maneja sobre los turnos es suficiente y coherente con el trabajo de cada perfil, si el turno pesa en la comunicación entre perfiles (su sospecha) y cuál es la mejor forma de llevar los turnos según la práctica real en Cataluña y en el resto de España.

**Cómo se ha hecho.** Lectura del código, las pruebas y los documentos de `main` (commit `172ce338`), de las respuestas de CJ (también las del 2026-12-30, que están sin tratar) y una búsqueda en fuentes públicas el 2027-01-02. Cada dato de la búsqueda lleva su grado de certeza (apartado 9). No se ha hablado con ningún centro, y la entrevista «Cuéntanos cómo es tu turno» ([entrevista-turno](../entrevista-turno/README.md)) aún no tiene respuestas. Nada se ha comprobado en un navegador.

## 1. Resumen

- **«Turno» nombra dos cosas distintas.** Una es *quién trabaja cuándo* (la planificación del personal). La otra es *la parte del día* en que se trabaja (mañana, tarde, noche) y el relevo entre una y otra. ResidApp ha construido la primera, que es la que menos influye en la comunicación. La segunda no existe en ningún flujo: todo se cuenta por día natural o por horas de reloj.
- **La sospecha de Orlando es cierta, con un matiz.** El turno pesa mucho en la comunicación, pero por el relevo, no por el cuadrante. Un relevo tiene dos mitades: lo que queda pendiente y lo que ha pasado. ResidApp da la primera y no la segunda.
- **Ninguna norma encontrada obliga a llevar un registro de cambio de turno.** El relevo existe en todas partes y es de palabra, con un libro o un parte de apoyo. Los programas del sector tratan el turno como gestión de personal; ninguno anuncia un «relevo».
- **Propuesta en cuatro fases:** turnos del día y cierre del Auxiliar por turno (decidida); una pantalla «Relevo» de solo lectura; un «relevo leído» en lugar de la recepción asunto por asunto, si CJ lo decide; y conceder a un Auxiliar una unidad entera, que es una decisión de permisos.
- **No se propone** cuadrante por persona, ausencias, fichaje, bandejas personales ni acceso según el turno.

## 2. Dos cosas que se llaman «turno»

| | Planificación del personal | Turno del día |
| --- | --- | --- |
| Qué es | Quién trabaja qué días y en qué horario | La parte del día en curso (mañana, tarde, noche) y el paso de una a otra |
| Para qué sirve en un centro | Organizar al personal | Ordenar el trabajo y el relevo |
| En ResidApp | Construida: catálogo de turnos, equipos, planificación por equipo y «Mis turnos» (apagado en todos los centros) | No existe |
| Quién la usa en los flujos asistenciales | Nadie. Solo se lee la lista de equipos para dar nombre al «equipo entrante» de una transferencia | — |

El *catálogo de turnos* es la lista que Administración crea en «Turnos»: cada turno tiene un nombre libre y dos horas, y sus horas no se cambian (otras horas son otro turno). Un *equipo* es un grupo de personas con nombre. La *planificación* dice qué equipo hace qué turno cada día en cada unidad. «Mis turnos» es la pantalla donde cada persona vería los suyos ([propuesta](turnos-visibles-al-personal-propuesta.md)).

## 3. Qué hay hoy, perfil por perfil

Comprobado en el código. Los nombres entre comillas son rótulos de pantalla.

| Perfil | Lo que hay | Lo que falla o falta |
| --- | --- | --- |
| Auxiliar: cierre | El cierre cotidiano (una de tres acciones por residente: «Sin cambios», «No valorable» o «Registrar cambio») cuenta por día natural del centro, y vale el de cualquier persona (`SqlAssignedResidentDirectory.cs`) | Quien entra por la tarde o por la noche lo ve todo «Cerrado hoy». A las 00:00 todo vuelve a «Pendiente», en mitad del turno de noche. La pantalla dice «Turno ya cerrado hoy», que mezcla las dos cosas |
| Auxiliar: lo que recibe | Su lista de residentes y el estado del cierre | No ve qué anotó el turno anterior ni si Enfermería vio su cambio. No hay camino de vuelta de Enfermería hacia el Auxiliar |
| Auxiliar: acceso | Administración le asigna residentes de uno en uno | Una suplencia decidida a primera hora no ve a nadie hasta que actúa Administración |
| Enfermería | Bandeja común de la unidad; transferencia de cada seguimiento a un «equipo entrante»; plazo para confirmar la recepción | El Inicio dice lo que está abierto ahora, no lo que pasó desde el turno anterior. Ninguna pantalla suya enseña los cierres del Auxiliar. La recepción la confirma cualquiera de Enfermería de la unidad: el equipo es solo un nombre |
| Medicina | Bloque «Al terminar tu turno»: transferir o conservar. La recepción es opcional | La aplicación no sabe cuándo hay médico; el plazo de 24 horas corre igual un sábado |
| Dirección | Indicador «Continuidad entre turnos» | Cuenta transferencias confirmadas por día natural: mide el uso de un botón, no si el relevo funciona |
| Administración | «Turnos», equipos, planificación y el interruptor de «Mis turnos» | Doble trabajo si el centro lleva su cuadrante en otra herramienta |
| Centro de Día | Sin turnos; un cierre al día | Correcto: debe seguir así |

**Lo que ya está bien resuelto.** El trabajo es de la unidad, no de una persona: las bandejas son comunes y nada desaparece al cambiar el turno. Y el turno no concede permisos (`alcance.md`: «Un cargo, organigrama, turno o posición organizativa no concede permisos por sí mismo»).

**Una contradicción ya conocida en el flujo clínico.** `docs/flujos-clinicos/registro-cotidiano-auxiliar.md` empieza diciendo que el Auxiliar «cierra cada turno» y, unas líneas después, llama a las tres acciones «cierre del día». CJ la resolvió el 2026-12-19 a favor del turno, con el nombre del turno y sin la hora.

**Plazos.** Los plazos de los hitos (por ejemplo, ocho horas para la valoración de Enfermería) son horas de reloj y no miran quién está. Un cambio anotado de noche en un centro sin enfermería nocturna gasta su plazo antes de que nadie pueda verlo. CJ ya ha dicho qué quiere: el 2026-12-30, al contestar por un Centro de Día sin enfermera ni médico, respondió que el plazo sigue contando por reloj y el aviso sigue abierto, y que quien responde del turno contacta con el recurso sanitario previsto por el centro. Esa respuesta está sin tratar. Lo que falta, entonces, no es parar el plazo, sino que la aplicación ayude a saber a quién avisar.

**Lo que CJ da por hecho.** En sus respuestas del 2026-12-30 a otros documentos (también sin tratar), CJ habla varias veces de «el relevo» como el sitio donde queda lo pendiente y lo que hay que vigilar en el turno siguiente, y de un «responsable de turno». ResidApp no tiene ninguna de las dos cosas.

## 4. La práctica real en Cataluña y en España

Leyenda: **[oficial]** dato sacado de una página oficial; **[sectorial]** de una web del sector; **[general]** conocimiento general, sin fuente; **[sin comprobar]** no se ha podido confirmar. Las direcciones están en el apartado 9, con una advertencia sobre las citas literales.

### Lo que dicen las normas

- **Ninguna norma encontrada exige un registro o un protocolo de cambio de turno.** Ni el Acuerdo estatal de 2022, ni el convenio estatal, ni la página de la Generalitat sobre organización interna. [oficial]
- **Cataluña pide siete protocolos y siete registros, todos por residente y ninguno por turno:** incontinencia, lesiones por presión, caídas, contenciones, higiene, medicación (con constancia de quién la administra) y participación en actividades. [oficial]
- **El libro de incidencias es función del gerocultor** en el convenio estatal: observar y registrar cualquier cambio de comportamiento o físico, y comunicar las incidencias de salud. El convenio no regula un tiempo de solape entre turnos en la parte leída. [oficial]
- **De noche puede no haber enfermería.** Cataluña cuenta «personas» de noche, sin pedir una categoría: hasta 35 residentes, una persona y otra localizable; de 36 a 80, dos. [oficial] No se ha encontrado norma catalana que exija enfermería las 24 horas. [sin comprobar]
- **Los centros no están obligados a tener médico:** la atención médica es del centro de atención primaria. [oficial, folleto de 2015]
- **El Acuerdo estatal de 2022** pide unidades de convivencia de hasta 15 personas, personal con permanencia estable en la unidad, turnos organizados «minimizando las rotaciones» y un profesional de referencia para cada persona. [oficial]
- **Centro de día:** el Acuerdo calcula el personal para ocho horas al día y cinco días por semana; la página de la Generalitat no habla de turnos. [oficial]

### Lo que se hace

- **Horarios habituales de gerocultor:** mañana de 7 u 8 a 15, tarde de 15 a 22 y noche de 22 a 7 u 8, con variantes de una hora. [sectorial, ofertas de empleo]
- **El relevo es de palabra.** Una sentencia (Tribunal Superior de Justicia de Castilla y León, 589/2018) describe que las enfermeras de residencias públicas transmiten la información verbalmente en el cambio de turno, «de forma habitual aunque no sistemática». El Procurador del Común de Castilla y León recomendó en 2020 un protocolo de intercambio de información entre turnos. [oficial]
- **Ese tiempo es trabajo si se acredita** (misma sentencia). De ahí una cautela: un registro de relevo con horas puede acabar usándose como prueba laboral. Lo que impide usar lo anotado en ResidApp para controlar la jornada es la limitación de finalidad del Reglamento General de Protección de Datos (artículo 5.1.b). La nota de 2021 de la Agencia Española de Protección de Datos habla del caso contrario: los datos del registro de jornada no pueden usarse para otra cosa. [oficial]
- **Lo habitual es relevo oral más un libro o un parte escrito, por planta.** [general]
- **Programas del sector** (ResiPlus, Gerosalus, GdR): el turno aparece como gestión de personal, con cuadrantes, horas y fichajes. El traspaso queda repartido entre evolutivos, incidencias y mensajes; ninguno anuncia un «relevo». [sectorial, solo sus webs públicas]

### Lo que no se ha podido comprobar

- El articulado del convenio catalán del sector.
- Qué pide la Inspección de la Generalitat en la práctica sobre partes o libros de incidencias.
- Si el convenio estatal leído (vigente hasta el 31-12-2025, con prórroga anual) sigue siendo el vigente en 2027.
- Cuánto dura el relevo de los gerocultores y quién lo dirige.

## 5. ¿Influye el turno en la comunicación entre perfiles?

Sí, pero no por donde se ha construido.

1. **Un relevo tiene dos mitades.** «Qué queda pendiente» ya está: son las bandejas. «Qué ha pasado» no está: nadie que entra puede ver en una pantalla lo ocurrido desde que se fue. El ADR 0025 ya lo reconoce para la voz: ResidApp no sabe contestar todavía «¿cómo ha ido la noche?».
2. **Lo que influye es el turno del día, no el cuadrante.** Usar la planificación como filtro sería peligroso: un cuadrante desfasado escondería trabajo a quien de verdad está en planta.
3. **La comunicación va en un solo sentido.** El Auxiliar avisa a Enfermería; no hay vuelta. No sabe si se vio su cambio ni qué se decidió.
4. **El cierre por día rompe el relevo del Auxiliar.** Con tres turnos, solo el primero que cierra deja rastro; los otros dos no tienen nada que cerrar.
5. **Los plazos no saben de presencia, y según CJ no deben pararse** (apartado 3). Lo que falta es saber a quién se avisa cuando el perfil que tiene que actuar no está.

## 6. Propuesta

### Principios

1. **Dos cosas, dos nombres:** «turnos del día» y «planificación del personal».
2. **La aplicación sabe el turno por el reloj y por lo que marcó el centro**, nunca por quién está planificado. El acceso no depende del turno.
3. **El relevo se compone con lo ya anotado.** No se escribe dos veces.
4. **El trabajo sigue siendo de la unidad.**
5. **No es un fichaje.** Sin cifras por persona ni por el turno de una sola persona, y sin guardar duraciones.
6. **ResidApp no regula la organización del centro:** no impone cuántos turnos hay ni sus horas. El centro dice cuáles son.

### Fase 1 (construida el 2027-01-02): turnos del día y cierre del Auxiliar por turno

- En «Turnos», Administración marca cuáles de los turnos de su catálogo son **los turnos del día**. Tienen que cubrir las 24 horas sin pisarse. Si no marca ninguno, el centro sigue cerrando por día, como hoy.
- El cierre del Auxiliar cuenta **por turno**: la tarde no ve cerrado lo de la mañana, y la noche no se reinicia a las 00:00. La pantalla dice el nombre del turno, no la hora.
- Cada cierre guarda en qué turno se hizo, para que cambiar los turnos del centro no reescriba lo pasado.
- Las unidades de Centro de Día siguen con un cierre al día.
- **Antes de construir:** el cambio en la base de datos tiene el visto bueno de Orlando (2027-01-02) y la lectura del asesor de protección de datos (abajo).

#### Diseño de la fase 1 (aprobado por Orlando el 2027-01-02)

**Qué se guarda.** Un script nuevo de base de datos (sería el `0148`: el `0147` lo usa otro bloque en curso), con tres cosas:

1. Una tabla con cada cambio de «los turnos del día» de un centro: su número de orden, quién lo hizo y cuándo. No se modifica ni se borra: cada cambio es una fila nueva, como el interruptor de «Mis turnos».
2. Una tabla con los turnos del catálogo marcados en cada cambio. Un cambio sin turnos significa «ninguno marcado». La base de datos rechaza un conjunto que no cubra las 24 horas o que se pise, y no deja añadir turnos a un cambio anterior.
3. Dos columnas nuevas y opcionales en cada cierre del Auxiliar: el turno del día y la fecha en que empezó ese turno. Las dos van vacías si el centro no tenía turnos marcados o la unidad es de Centro de Día. Los cierres ya guardados se quedan vacíos: vacío significa «sin turno anotado», nunca «sin cerrar».

**Qué no se guarda.** Quién está de turno, presencia, duraciones ni horas nuevas.

**Cómo sabe la aplicación el turno.** Con la hora del centro y el último cambio de los turnos del día. Un turno de noche que pasa de medianoche es un solo turno: la fecha que se guarda es la del día en que empezó. «Cerrado en este turno» quiere decir que hay un cierre de ese residente con ese turno y esa fecha, lo haya hecho quien lo haya hecho, como hoy.

**Reglas.**

- Solo se marcan turnos activos del catálogo, y un turno marcado no se puede desactivar sin cambiar antes los turnos del día.
- Un cambio de los turnos del día vale desde ese momento, y los cierres anteriores conservan su turno. Si se cambia a mitad de un turno, lo ya cerrado puede volver a «Pendiente»: la pantalla de Administración lo avisará antes de guardar.
- Si no se pueden leer los turnos del día, la lista del Auxiliar lo dice y no enseña ni «cerrado» ni «pendiente». Tampoco se guarda un cierre sin saber su turno.

**Lo que se apunta justo después del cambio de turno (decidido por Orlando el 2027-01-02).** El turno lo marca el reloj: quien termina de anotar a las 15:05 lo de su mañana lo dejaría en el turno de tarde. Por eso el Auxiliar podrá decir que está cerrando el turno anterior: en «Mis residentes», un enlace lleva al turno inmediatamente anterior, y solo a ese. Por defecto se cierra el turno en curso. La hora que se guarda es siempre la real.

**Quién lee hoy «Cerrado hoy».**

- La consulta de la lista del Auxiliar (`SqlAssignedResidentDirectory.cs`), la única que lo calcula.
- «Mis residentes» (`Views/Auxiliar/Index.cshtml`): la etiqueta «Cierre cotidiano: Cerrado hoy», «Pendiente» o «no corresponde».
- El registro de cada residente (`Views/Auxiliar/Registro.cshtml`): «Turno ya cerrado hoy».
- Los documentos que lo explican: la Guía del Auxiliar (que hoy avisa de que de noche vuelve a «Pendiente» a medianoche), el Manual, las guías de pruebas 1 y 5 de CJ, la historia de usuario del Auxiliar y el flujo clínico `registro-cotidiano-auxiliar.md`.
- Nadie más. Enfermería ve cada cambio y la trazabilidad enseña cada cierre, pero ninguna lee ese estado. Dirección no lee los cierres.

**Qué pruebas dan por hecho el día.** `CierreCotidianoZonaLejanaTests` (el «hoy» es el día del centro) y, en `ResidentsFlowTests`, las que miran las etiquetas «Cierre cotidiano: Pendiente», «no corresponde» y «Turno ya cerrado hoy». Siguen valiendo sin tocarlas, porque un centro sin turnos marcados se comporta como hoy. Lo del turno se comprueba con pruebas nuevas.

**Lectura del asesor de protección de datos (2027-01-02).** Es un borrador: lo valida una persona experta antes de usar datos reales. Admisible con condiciones. Las que afectan al esquema ya están dentro de lo descrito arriba. Las demás:

- El turno de un cierre sirve para el cuidado de la persona, no para controlar la jornada ni para evaluar al personal.
- No se dan cifras de cierres por persona, ni por un turno o una unidad donde pueda haber una sola persona, como la noche.
- No se cruzan los cierres con los equipos ni con la planificación.
- Se le dice al personal, con una frase nueva en la información de privacidad.
- Queda para la persona experta: si cerrar por turno obliga a informar antes a la representación del personal, la base jurídica de los datos del personal y los plazos de conservación.

**Cómo ha quedado (2027-01-02).** Como está diseñado, con estas precisiones que salieron al construirlo y al revisarlo:

- **El turno elegido viaja con la pantalla.** Si el reloj pasa a otro turno entre la lista, la ficha y el formulario, lo que se registra se apunta al turno que la persona tenía delante, y la ficha dice que es el anterior.
- **No se pierde lo escrito.** Si la pantalla se queda abierta hasta que ese turno ya no se puede cerrar, no se guarda y se avisa; el motivo de «No valorable» y el cambio siguen escritos y, al confirmarlos otra vez, se apuntan al turno en curso.
- **A quien solo tiene residentes de Centro de Día no se le habla de turnos**, y un centro que solo es Centro de Día no puede marcarlos.
- **Lo cerrado por día antes de marcar los turnos no cuenta para el turno en curso**, y si se quitan, lo cerrado hoy vuelve a contar por día.
- **Recién marcados los turnos se ofrece cerrar el anterior**, aunque entonces todavía no fuera un turno del día.
- **Si no se pueden leer los turnos del día, la lista sale sin cierres:** los residentes siguen ahí y cada uno abre solo su estado basal, sin decir si está cerrado o pendiente y sin poder cerrar ni registrar cambios (decisión de Orlando del 2027-01-02; al principio se ocultaba la lista entera).

**Documentos que se tocan al construir.** La Guía, el Manual, las guías de pruebas de CJ, el flujo clínico y la historia de usuario; y, por protección de datos, la política de privacidad y su pantalla, `docs/privacidad/antes-de-datos-reales.md` y `docs/privacidad/expurgo-y-supresion.md`.

### Fase 2: «Relevo», pantalla de solo lectura

Por unidad y perfil, con dos bloques: «Desde el turno anterior» (lo que ha pasado) y «Pendiente ahora» (lo que ya dan las bandejas). No pide datos nuevos: compone lo anotado. Es el panel de turno que la [especificación de dashboards](<Especificación de dashboards de ResidApp.md>) dejó aplazado el 2026-12-14, replanteado. Sin decisión.

### Fase 3: «relevo leído», si CJ lo decide

Una sola confirmación por turno y unidad («he leído el relevo») en lugar de confirmar la recepción seguimiento a seguimiento, y el indicador de Dirección medido por turnos. Cambia un flujo clínico: lo decide CJ.

### Fase 4: un Auxiliar con una unidad entera

Hoy Administración asigna residentes de uno en uno. Conceder una unidad entera resolvería las suplencias y va en la dirección del Acuerdo de 2022 (personal estable por unidad). Es una decisión de permisos: la toma Orlando, con CJ y el asesor de protección de datos.

### No recomendado

Cuadrante por persona, ausencias, fichaje, bandejas personales y acceso según el turno. La planificación actual se queda como está.

## 7. Lo que falta por decidir

| Quién | Qué |
| --- | --- |
| Orlando | Cuándo empezar la fase 2 |
| Orlando, con CJ y el asesor de protección de datos | Si un Auxiliar puede tener una unidad entera (fase 4) |
| CJ | Con qué palabras dice la pantalla que un turno está cerrado |
| CJ | Qué ve el Auxiliar de lo anotado por el turno anterior, y si ve qué pasó con el cambio que avisó |
| CJ | Qué debe salir en «Desde el turno anterior» (fase 2) |
| CJ | Si un «relevo leído» sustituye a la recepción seguimiento a seguimiento (fase 3) |
| CJ | Si la aplicación debe saber quién es el «responsable de turno» |
| CJ | Si quien vuelve de un ingreso el mismo día se cierra otra vez en el turno en que vuelve |
| CJ | Cómo se reparten los residentes entre los Auxiliares de un turno, también los suplentes (para la fase 4) |

Las preguntas a CJ van en un documento suyo, `docs/pendientes-cj/turnos-y-relevo-cj.html`. No se le vuelve a preguntar por los plazos: ya lo contestó (apartado 3).

**La entrevista.** Tres decisiones esperaban a sus conclusiones: cómo se cierra, cómo es el relevo y qué se necesita primero al entrar. La primera ya está decidida. Hay una previsión de las respuestas, hecha con la práctica general y guardada fuera del repositorio; no sustituye a las respuestas y se contrastará con ellas cuando lleguen.

**Un cabo suelto con la voz.** La [propuesta de voz operativa](voz-operativa-propuesta.md) (apartado 3.7) define «la noche» como el último turno del catálogo que pasa de medianoche y pregunta la hora si hay varios o ninguno. Con la fase 1 construida, el centro ya habrá dicho cuál es su turno de noche. Conviene revisar esa regla entonces; no se cambia ahora.

## 8. Visto y fuera de alcance (sin corregir)

- `docs/tareas/alta-prioridad/pendientes-enfermeria.md` y `pendientes-medicina.md` dicen que la recepción de una transferencia solo la confirman los miembros del equipo entrante. El código, las pruebas y el Manual dicen que la confirma cualquiera del perfil en la unidad.
- `docs/bocetos-pantallas/wireframes-funcionales/auxiliar.md` da por validado en el servidor el «turno vigente». El código solo valida la asignación del residente.

## 9. Fuentes

**Advertencia sobre las citas.** Las páginas largas se leyeron con una herramienta que extrae el texto por tramos y resume el resto. Los datos salen de la página indicada, pero las frases entre comillas no se han cotejado palabra por palabra, salvo las dos del Acuerdo de 2022 sobre la permanencia estable y el profesional de referencia. Antes de citar una frase fuera de este documento, léela en el original.

| Dato | Fuente | Certeza |
| --- | --- | --- |
| Protocolos y registros exigidos en Cataluña | Generalitat, [«Organització interna»](https://dretssocials.gencat.cat/ca/ambits_tematics/serveis_socials/entitats_serveis_i_equipaments_socials/condicions_de_funcionament_dels_establiments_residencials/organitzacio_interna/) | Oficial. La ausencia de un registro por turno solo se comprobó palabra por palabra en una parte de la página |
| Personal de noche y ratios en Cataluña | Generalitat, [«Ràtios en serveis residencials per a persones grans»](https://dretssocials.gencat.cat/ca/ambits_tematics/serveis_socials/entitats_serveis_i_equipaments_socials/condicions_de_funcionament_dels_establiments_residencials/ratios_en_serveis_residencials_per_a_persones_grans/) | Oficial |
| Perfiles profesionales y responsable higiénico-sanitario | Generalitat, [«Perfils professionals»](https://dretssocials.gencat.cat/ca/ambits_tematics/serveis_socials/entitats_serveis_i_equipaments_socials/condicions_de_funcionament_dels_establiments_residencials/perfils_professionals/) | Oficial |
| Los centros no están obligados a tener médico | Diputació de Barcelona, [folleto de 2015](https://imatgecorporativa.diba.cat/documents/167269/1355999/resid%C3%A8ncies+persones+grans.pdf/46288c59-4b94-477b-ad82-2513239ba66b) | Oficial, antiguo |
| Centros de día en Cataluña | Generalitat, [«Centres de dia»](https://dretssocials.gencat.cat/ca/ambits_tematics/gent_gran/residencies_centres_de_dia_i_habitatges_tutelats/centres_de_dia/) | Oficial |
| Funciones del gerocultor, jornada y nocturnidad | [VIII Convenio marco estatal de servicios de atención a las personas dependientes](https://www.boe.es/diario_boe/txt.php?id=BOE-A-2023-13742) | Oficial. No se leyó la parte final. Vigencia hasta el 31-12-2025 con prórroga anual: sin comprobar si sigue vigente |
| Unidades de convivencia, personal estable, rotaciones y profesional de referencia | [Acuerdo del Consejo Territorial de Servicios Sociales y del Sistema para la Autonomía y Atención a la Dependencia, de 28-6-2022](https://www.boe.es/diario_boe/txt.php?id=BOE-A-2022-13580) | Oficial |
| Relevo verbal y tiempo de trabajo; recomendación de un protocolo entre turnos | Procurador del Común de Castilla y León, [resolución de 2020](https://procuradordelcomun.org/archivos/resoluciones/1_1594051120.pdf), que cita la sentencia 589/2018 | Oficial. La sentencia no se ha leído directamente |
| Uso de los datos del registro de jornada | Agencia Española de Protección de Datos, [nota del 18-5-2021](https://www.aepd.es/prensa-y-comunicacion/notas-de-prensa/aepd-publica-guia-pd-y-relaciones-laborales) | Oficial |
| Horarios habituales de gerocultor | [Ofertas de empleo en InfoJobs](https://www.infojobs.net/ofertas-trabajo/centros-residenciales) | Sectorial, visto en el resumen del buscador |
| Convenio catalán del sector | [Ficha del convenio en vLex](https://vlex.es/vid/atencion-gente-mayor-gercat-879407610) | Sectorial. Articulado sin leer |
| Programas del sector | [ResiPlus](https://addinformatica.com/software-gestion-centros-mayores/). [Gerosalus](https://www.gerosalus.com/descripcion_software_salus.aspx). [GdR](https://www.gestionderesidencias.es/) | Sectorial, solo las webs públicas |

**No leído:** el Decret 142/2010 (cartera de servicios), el Decret 182/2003 (centros de día), la modificación de 2024 del Acuerdo estatal y el modelo catalán de atención integrada.
