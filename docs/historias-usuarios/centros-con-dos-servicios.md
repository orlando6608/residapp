# Historias de usuario — Centros con unidades de Residencia y de Centro de Día

Un mismo centro, con un solo responsable de los datos, puede tener **unidades de Residencia y unidades de Centro de Día** (ADR 0020). El tipo de servicio es de cada unidad. Si la unidad de día es de otra empresa u organismo, es otro centro y entre ellos no pasa el historial. Estas historias recogen lo que cambia para cada perfil; lo demás de cada uno sigue en su fichero, y las reglas propias de la asistencia, en el ADR 0019.

Nada de lo que hay aquí autoriza el uso con datos reales: antes está lo que dice `docs/privacidad/antes-de-datos-reales.md`, apartados 20 y 20.1.

## Cómo leer estas historias

Cada historia sigue el formato "Como [perfil], quiero..., para...", e incluye criterios de aceptación verificables en lenguaje llano. Las marcas:

- **[CJ n.n]**: lo contestó CJ en `estancia-temporal-residencia-cj` (2026-12-04), con ese número de pregunta.
- **[Pendiente CJ]**: falta que CJ lo diga. No se inventa ni se da por criterio.

El resto lo fija el ADR 0020, cuyas decisiones son de Orlando salvo las que el propio ADR marca como propuesta de protección de datos o de ingeniería.

**Criterio común a todas: un centro con un solo servicio.** Se usa como antes: no ve el filtro «Servicio», ni dos horarios, ni avisos de cambio de servicio, y su Administración sigue creando sus unidades.

**Criterio de aceptación común a toda historia que muestra datos (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera (ni lista vacía, ni cero, ni «No hay…», ni un bloque que desaparece): dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece acciones que escriban o sustituyan ese dato. Aquí además: **un servicio que no se ha podido leer nunca se supone «Residencia»**. La regla completa y sus excepciones están en `CLAUDE.md`, apartado «Fallos de lectura».

## Historias de usuario

### 1. Añadir o dar de baja un servicio de un centro

**Como** Plataforma, **quiero** añadir o dar de baja un servicio de un centro a petición suya, **para** que el centro ofrezca lo que ha contratado y quede prueba de que lo pidió.

Criterios de aceptación:
- Solo Plataforma lo hace; la Administración y la Dirección del centro no tienen ningún botón para ello.
- Los servicios son una lista cerrada (hoy Residencia y Centro de Día). Un centro nace con uno y el segundo se añade después.
- Cada alta o baja exige la petición del centro (cuándo se recibió, no en el futuro ni de hace más de un año, y por qué canal) y dos casillas: que el centro lo ha pedido y que la petición viene de su dirección o de su Administración principal. La referencia la asigna ResidApp al guardar.
- Antes de añadir el segundo, la pantalla avisa de que desde entonces solo Plataforma crea las unidades, y recuerda que el centro tiene que revisar su evaluación de impacto (EIPD), su registro de actividades, la información que da y su contrato.
- Al añadir un servicio se crea su horario de comunicados inicial, sin pisar el que tuviera de antes. Si es el Centro de Día, su asistencia empieza apagada.
- No se puede dar de baja el único servicio ni uno con una unidad activa: la pantalla dice cuál de las dos cosas lo impide.
- La baja no borra nada de lo anotado y conserva el horario de ese servicio por si vuelve. Antes de guardarla, la pantalla recuerda lo que tiene que revisar el centro y, si es el Centro de Día, que lo anotado se conserva y que su Administración puede corregirlo.
- La constancia solo se añade: no se edita ni se borra. No lleva texto libre ni datos de personas.
- Un centro con un solo servicio y sin personas se corrige entero si se eligió mal al darlo de alta (ADR 0017). Con dos servicios, se corrige unidad a unidad.

Códigos de origen: ADR 0020 (puntos 3, 18 y 24), ADR 0017, ADR 0006.

### 2. Crear las unidades de un centro con dos servicios y corregir su tipo

**Como** Plataforma, **quiero** crear cada unidad con su servicio, a petición del centro, y poder corregir un error de alta, **para** que cada unidad sea de lo que el centro ha pedido.

Criterios de aceptación:
- Con dos servicios, solo Plataforma crea unidades: elige nombre y servicio (el código sale del nombre) y registra la petición del centro, con las mismas dos casillas. Con uno solo, Plataforma no las crea.
- Enviar dos veces el mismo formulario no crea dos unidades.
- La unidad nueva no se concede a nadie. Si el centro no tiene Administración principal, la pantalla lo avisa antes de crearla.
- El tipo de una unidad **no cambia nunca si ha tenido alguna persona**, aunque hoy esté vacía: para reconvertir una planta se crea otra unidad, se traslada a cada persona y se desactiva la antigua.
- Solo una unidad que nunca ha tenido personas se puede corregir, sin petición del centro y con una casilla que confirma el error. Para pasar a Centro de Día no puede tener habitaciones activas.
- Si la corrección deja el centro sin unidades de Centro de Día activas y la asistencia está encendida, se avisa antes y la asistencia se apaga.
- Plataforma ve de cada unidad su nombre, servicio, estado y fecha; **nunca personas ni ocupación**.

Códigos de origen: ADR 0020 (puntos 4 a 8), ADR 0008.

### 3. Organizar las unidades de un centro con dos servicios

**Como** Administración, **quiero** incorporar las unidades de los dos servicios y organizarlas, **para** repartirlas entre el personal sin crear un segundo centro.

Criterios de aceptación:
- Con dos servicios no puedo crear unidades: no sale «Nueva unidad», la pantalla dice que se piden a Plataforma, y tampoco funciona enviando el formulario directamente.
- La Administración principal añade a sus unidades la que ha creado Plataforma y la reparte al personal. Nadie la ve antes.
- Las habitaciones y las plazas solo son de las unidades de Residencia: no se crean ni se reactivan en una de Centro de Día, tampoco por una dirección directa ni importando.
- Al importar residentes en una unidad de Centro de Día, la habitación y la cama del fichero se ignoran, la persona se importa y la fila lo dice.
- Al inactivar la **última** unidad de Centro de Día activa del centro con la asistencia encendida, se pide confirmación: dice que la asistencia se apagará, que lo anotado no se borra y cómo volver a encenderla. Si no se puede comprobar, se pide confirmar igual y se dice.
- Al volver a tener una unidad de día, la asistencia hay que encenderla de nuevo, con sus dos confirmaciones. La primera incluye que el centro informará a quien se incorpore después antes de anotar su asistencia.
- No puedo reactivar una unidad de un servicio que el centro ya no ofrece.
- Una persona del personal puede tener unidades de uno o de los dos servicios y atender a los dos sin cambiar de ámbito.

Códigos de origen: ADR 0020 (puntos 5, 12, 13 y 22).

### 4. Ver en la auditoría lo que ha hecho Plataforma

**Como** Administración, **quiero** ver los cambios de servicios y unidades que hace Plataforma, con su petición, **para** comprobar que responden a lo que pidió mi centro.

Criterios de aceptación:
- Salen como «Plataforma», sin el nombre de la persona que los hizo, con la referencia de la petición (o «—» si no la lleva, como al corregir el tipo de una unidad), el servicio y la unidad.
- También constan el encendido y el apagado de la asistencia.
- Ninguna línea lleva datos de residentes ni el tipo de servicio junto a una persona.

Códigos de origen: ADR 0020 (puntos 7 y «Decidido antes del script `0127`», 3 y 7).

### 5. Trasladar a una persona de un servicio a otro

**Como** Administración, o Enfermería con permiso de traslado, **quiero** pasar a una persona de la unidad de día a la de residencia, o al revés, con un traslado, **para** no repetir el alta, el basal ni los antecedentes.

Criterios de aceptación:
- Funciona en los dos sentidos y hace lo mismo que cualquier traslado: mismos permisos y se conservan ficha, basal firmado, antecedentes y familiares vinculados.
- La regla de los episodios es la de siempre (`D1-P04`): los abiertos pasan a la unidad de destino y los cerrados se piden con motivo. **[CJ 2.2]**
- Al elegir una unidad de otro servicio sale un aviso, sin bloquear, que dice qué cambia en la aplicación (asistencia, pauta, ausencias, habitación y horario de comunicados). No habla de informar a la persona ni a su familia.
- Al pasar a la residencia, la habitación se elige en el traslado o queda «Ubicación pendiente».
- Al pasar al Centro de Día, la persona sale en «Sin pauta» hasta que se anote la suya.
- La auditoría del traslado no dice el tipo de servicio.
- Una estancia temporal en la residencia son dos traslados: la aplicación no da el paso por definitivo ni pide fecha de vuelta (CJ: pasa alguna vez y a veces no se sabe cuándo vuelve). **[CJ 1.1 y 1.2]**
- Pasar a alguien a **otro centro** sigue siendo un alta nueva, sin historial.

Códigos de origen: ADR 0020 (puntos 1, 9, 24 y 25), `D1-P04`.

### 6. Anotar la asistencia solo de quien está en la unidad de día

**Como** profesional que anota la asistencia (Auxiliar, Enfermería o Medicina), **quiero** que la lista y las reglas sigan a cada persona según dónde estaba cada día, **para** no anotar faltas ni esperar a quien vive en la residencia.

Criterios de aceptación:
- La lista de un día muestra a quien estaba **ese día** en una unidad de Centro de Día de mi ámbito, aunque hoy esté en otra. Quien solo tiene unidades de residencia no la ve.
- **El día del traslado cuenta como día de Centro de Día en los dos sentidos.** **[CJ 2.1]**
- No se puede anotar un día en que la persona no estaba en una unidad de día, ni anterior a su ficha: la pantalla dice por qué.
- La pauta y la ausencia nuevas exigen que la persona esté ahora en una unidad de día; la ausencia no puede empezar antes de que entrara.
- Lo anotado un día se puede rectificar también después del traslado, con las reglas del ADR 0019.
- La pauta y las ausencias, también las terminadas, solo se muestran de quien está ahora en una unidad de día. Las de quien ya no lo está se conservan: las ausencias las corrige Administración en «Corregir asistencia» (`centro-de-dia-asistencia.md`, historia 10); ver todo lo guardado va por una vía manual, ya escrita y **sin validar** (antes de datos reales).
- **Al volver al Centro de Día, los días se acuerdan de nuevo:** la pauta y las ausencias de antes no cuentan y sale «Sin pauta». **[CJ 1.3]** Se puede guardar con los mismos días que antes.
- **La cuenta de días seguidos sin venir empieza de cero al volver.** **[CJ 2.3]** La corta cualquier día completo fuera de una unidad de día (también una baja con reactivación posterior), no un traslado entre dos unidades de día.
- Si sirviera ver en la residencia cómo asistía la persona antes. **[Pendiente CJ: sin preguntar todavía]**

Códigos de origen: ADR 0020 (puntos 10, 11 y 14 a 17), ADR 0019.

### 7. Consultar la asistencia después de dejar de ofrecer Centro de Día

**Como** Administración, Enfermería o Medicina, **quiero** seguir consultando lo anotado cuando el centro da de baja el Centro de Día, **para** no perder el acceso a lo que ya se registró.

Criterios de aceptación:
- Si la asistencia llegó a encenderse alguna vez, los Inicios muestran «Asistencia (solo consulta)», aunque no se llegara a anotar nada (Orlando, 2026-12-09).
- En solo consulta no se anota, no se cambian pautas ni ausencias y no se entra en Ajustes, tampoco por una dirección directa.
- Si no se puede saber si hay algo que consultar, se dice; no se abre ni se oculta como si no hubiera nada.
- Lo anotado lo corrige Administración en «Corregir asistencia», desde la persona (`centro-de-dia-asistencia.md`, historia 10); la pantalla de solo consulta lo dice.

Códigos de origen: ADR 0020 («Decidido antes del script `0127`», 8), ADR 0019 (punto 8).

### 8. Poner un horario de comunicados para cada servicio

**Como** Administración, **quiero** una hora de publicación y un margen para Residencia y otros para Centro de Día, **para** que cada familia reciba los comunicados a una hora pensada para su servicio.

Criterios de aceptación:
- Con dos servicios, la pantalla tiene una tarjeta por servicio y una sola frecuencia del resumen para todo el centro (CJ, tercera tanda, 1.2); el historial dice de qué servicio es cada cambio.
- Cada comunicado toma el horario del servicio de la unidad en la que está **la persona** al guardarse; si está de baja, el de la unidad del episodio.
- Lo ya guardado conserva su hora aunque después cambie el horario o se traslade a la persona.
- Si no se puede saber qué horario corresponde, no se guarda nada y se dice; nunca se usa uno por defecto.
- La hora de partida de un Centro de Día es **17:30 con 1 hora de margen** (la hora, Orlando, 2026-12-09, a propuesta de CJ en el parte diario, 6.1; el margen, CJ, 2026-12-19, script `0140`; antes, 30 minutos): lo guardado después de las 16:30 sale al día siguiente. Solo vale para los centros y servicios nuevos; los que ya existen conservan la suya (las 18:00 o las 17:30, con 30 minutos). «Ver el horario sugerido» propone las 17:30 y 1 hora también a quien conserva otro horario, y la pantalla no dice que siga con el sugerido.

Códigos de origen: ADR 0020 (punto 18 y «Decidido antes del script `0127`», 6), ADR 0017.

### 9. Distinguir el servicio de cada persona

**Como** profesional del centro, **quiero** ver de qué servicio es cada persona y filtrar las listas, **para** trabajar con los dos sin confundirlos.

Criterios de aceptación:
- El centro lleva una sola etiqueta, siempre en el mismo orden: «Residencia y Centro de Día» (en el selector de ámbito, «Mi cuenta» y las hojas de invitación y de acceso a otro centro), sin desbordar en el móvil.
- Las frases sobre una persona siguen el servicio de su unidad; sin unidad actual, o en una página que no habla de nadie en concreto, se dice «el centro». «Residente» no cambia.
- En «Residentes» de Enfermería, Medicina y Administración hay un filtro «Servicio», junto al de unidad, solo si mi ámbito tiene unidades de más de un servicio. Empieza en «Todos», se filtra en el servidor, solo reduce lo que ya veo y cada fila dice su servicio.
- El filtro nunca va en una dirección junto al identificador de una persona: «Volver a la lista» vuelve sin filtrar.
- «Ubicación pendiente», el rótulo «Sin habitación asignada» y la ocupación del Panel solo cuentan para unidades de Residencia. «Residentes activos» cuenta a todos.
- Las listas ordenadas por urgencia (prioritarios, escalados, seguimientos, para cerrar, protocolos e indicaciones) no se separan ni se filtran, pero **cada fila dice el servicio**, junto a la unidad y solo si mi ámbito tiene los dos (Orlando, 2026-12-04 y confirmado el 2026-12-09). La lista de Auxiliar sigue como estaba y las de Dirección no cambian.
- Ese servicio es el de **la unidad que muestra la fila**, no el de la unidad actual de la persona (Orlando, 2026-12-10, a propuesta de protección de datos): en un episodio cerrado, quien solo tiene la unidad de origen no se entera de dónde está ahora. En un episodio abierto coinciden.
- Si no se pueden leer los servicios de mi ámbito, la lista sale igual y no supone ningún servicio: cada fila sigue diciendo el suyo aunque toda la lista sea de uno solo, también en las listas por urgencia (salvo en un centro de un solo servicio). En «Residentes», además, un aviso dice que puede faltar el filtro «Servicio».
- Las demás listas que filtran por unidad (cambios ordinarios de Enfermería, pendientes de Dirección) no llevan el filtro «Servicio» (Orlando, 2026-12-09).

Códigos de origen: ADR 0020 (puntos 19 a 23), ADR 0017 (punto 9).

### 10. Que la familia reciba lo que corresponde al servicio de su familiar

**Como** familiar, **quiero** que el portal hable del servicio al que acude mi familiar, **para** entender lo que leo.

Criterios de aceptación:
- En las citas fuera del centro, el portal dice «fuera de la residencia» o «fuera del centro de día» según la unidad actual de la persona; sin unidad actual, «fuera del centro».
- Los comunicados salen a la hora del servicio de la persona (historia 8). La aplicación no anuncia que la hora cambia con un traslado: lo cuenta el centro.
- Los correos a la familia no nombran el servicio.

Códigos de origen: ADR 0020 (puntos 18 y 20).

## Tabla resumen de trazabilidad

| Historia | Puntos del ADR 0020 |
| --- | --- |
| 1. Añadir o dar de baja un servicio | 3, 18, 24 |
| 2. Unidades y su tipo (Plataforma) | 4 a 8 |
| 3. Organizar las unidades | 5, 12, 13, 22 |
| 4. Auditoría | 7; antes del `0127`, 3 y 7 |
| 5. Traslado entre servicios | 1, 9, 24, 25 |
| 6. Asistencia por persona y día | 10, 11, 14 a 17 |
| 7. Asistencia en solo consulta | antes del `0127`, 8 |
| 8. Horario por servicio | 18; antes del `0127`, 6 |
| 9. Distinguir el servicio | 19 a 23 |
| 10. Familia | 18, 20 |

## Lo que queda abierto

- **[Pendiente CJ]** Ver la asistencia anterior desde la residencia (historia 6) y el margen de partida de un Centro de Día (historia 8).
- La persona experta (DPO real o abogado) tiene pendientes las puertas del ADR 0020, «Asuntos abiertos», entre ellas desde cuándo se cuenta el plazo de lo anotado en la etapa de día.

## Nota de procedencia

Escritas el 2026-12-09 a partir del ADR 0020, de las respuestas de CJ del 2026-12-04, de `pendientes-centro-de-dia.md` (apartado 5 octies) y de lo construido (scripts `0126` y `0127` y los PR B1, B2, B3a y B3b). Se escriben después de construir: los textos y límites concretos se han contrastado con el código, pero **el criterio es el requisito**, y una prueba que falle contra él señala un defecto o una decisión pendiente.
