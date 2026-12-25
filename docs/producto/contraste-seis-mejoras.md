# Seis mejoras funcionales: contraste con una propuesta externa

**Estado:** análisis (2026-12-15). Orlando aprobó los dos primeros cambios recomendados y están hechos: la lista del Auxiliar (4.1, PR #618) y los avisos de plazos (4.2, PR #620). Lo demás sigue sin decidir: ver el apartado 6.

**Origen.** Orlando pidió a ChatGPT que contrastara seis mejoras con el código. Este documento evalúa el resultado contra `main` (commit `14974875`) y contra lo ya decidido por Orlando y CJ. El original no está en el repositorio.

**Cómo se ha hecho.** Lectura de código, pruebas, flujos clínicos, historias y decisiones. En un navegador solo se han comprobado los dos cambios hechos (4.1 y 4.2).

## 1. Resumen

| Nº | Propuesta | Veredicto | Motivo principal |
|---|---|---|---|
| 1 | Cifra y filtro de transferencias pendientes de recepción | **Modificar y aplazar** | En Medicina la recepción es opcional; en Enfermería ya hay un aviso de plazos. Es parte del panel de turno, aplazado el 14 de diciembre |
| 2 | Filtro de cierres pendientes para Auxiliar y «Antes de salir» | **Descartar el filtro y el bloque; modificar la idea** | «Cerrado hoy» es del día y de cualquier persona, no del turno: el filtro escondería trabajo |
| 3 | Conservar la línea temporal | **Adoptar** (no hay que construir nada) | Ya existe y cubre la necesidad |
| 4 | Acceso directo a la línea temporal | **Aplazar** | Ahorra una pulsación en una consulta ocasional; nadie la ha pedido |
| 5 | Cambiar las etiquetas de lectura y marcar lo visto por cada persona | **Descartar** | Más palabras para el mismo estado, y un registro de lo que mira cada profesional |
| 6 | Tabla compacta por unidad para Dirección | **Descartar la tabla; modificar un detalle** | La tabla ya existe, con los denominadores que se piden |

La propuesta describe bien las pantallas. Falla sobre todo en lo que no se ve en ellas: decisiones de CJ, trabajo aplazado y qué significa cada dato.

## 2. Errores y omisiones de la propuesta

1. **Da por válido «Cerrado hoy» para saber qué queda por cerrar al acabar la jornada.** La consulta (`SqlAssignedResidentDirectory.cs`, `closure_today`) busca cualquier cierre del residente entre las 00:00 y las 24:00 del centro, sea de quien sea. El flujo clínico dice que el Auxiliar «cierra cada turno».
2. **Trata igual la recepción en Enfermería y en Medicina.** En Medicina es opcional, y la pantalla lo dice (`Medicina/Seguimiento.cshtml`). Por eso tampoco se mide en los plazos (`ProcessMilestones.cs`).
3. **No ve los avisos de plazos del Inicio** (`_AvisosHitos.cshtml`). Enfermería ya recibe ahí la recepción, la lectura y la realización sin hacer, con el plazo que fija cada centro.
4. **No cita que el panel de turno está aplazado.** Orlando lo aplazó el 14 de diciembre hasta tener las conclusiones de la entrevista-turno. Su borrador ya incluye los seguimientos «transferidos entre turnos» (`Especificación de dashboards de ResidApp.md`, fase 5).
5. **Propone «Con revisión vencida».** Desde octubre las pantallas de seguimiento dicen «pendiente», a raíz de las respuestas de CJ (`pendientes-direccion.md`, 2026-10-08).
6. **Propone una tabla que ya existe,** y no cita que las comparativas de Dirección son un módulo candidato de pago (ADR 0015).
7. **Mezcla la entrevista-turno con una prueba de uso.** La entrevista sirve para descubrir necesidades, no para validar la aplicación. Enseñar pantallas antes orientaría las respuestas.
8. **No usa lo que CJ ya ha pedido al probar.** Lo que pide simplificar está en otras pantallas (apartado 4).

## 3. Propuesta a propuesta

### 1. Transferencias pendientes a la vista: modificar y aplazar

**Recorrido actual.** La tarjeta Seguimientos del Inicio da el total y los pendientes por fecha. Dentro, cada fila transferida lleva «Pendiente de recepción». En Enfermería, además, el aviso de plazos salta cuando queda un cuarto del plazo: con los valores de partida, a las 6 horas de la transferencia, o a los 22 minutos y medio si el evento es prioritario.

**Problema real.** Existe, pero es menor de lo que se plantea. Quien entra una hora después de una transferencia normal no la ve en el Inicio hasta abrir Seguimientos.

**Por qué no tal cual.**
- En Medicina convertiría un paso opcional en una deuda visible.
- La marca no se quita al trabajar el seguimiento: solo al confirmar la recepción o al dejar de estar en seguimiento. La cifra mezclaría lo recién llegado con lo ya atendido sin confirmar.
- También contaría lo que acaba de transferir la persona que mira.
- La tarjeta ya dice «3 pendientes». Añadir «2 pendientes de recepción» obliga a distinguir dos clases de pendiente.
- El filtro sobra: la bandeja es corta y ya marca cada fila.

**Alternativa mínima, si la entrevista lo confirma.** Una línea en la tarjeta de Enfermería, «2 por recibir», sin filtro y sin tocar Medicina. Archivos: `EnfermeriaController.Index`, `EnfermeriaInicioViewModel`, `Enfermeria/Index.cshtml`, el Manual y una prueba funcional. Sin SQL.

### 2. Revisar antes de salir: descartar el filtro, modificar la idea

**Por qué el filtro es peligroso.** Si la mañana cierra a los 20 residentes, la tarde abre la lista y ve 20 «Cerrado hoy» en verde. Un filtro «Sin cierre hoy» le daría una lista vacía sin haber cerrado a nadie. De noche, a las 00:00 vuelven todos a «Pendiente».

Tendría además falsos pendientes. La consulta no mira si hay una suspensión abierta, aunque la base de datos rechaza el cierre de un residente suspendido. Tampoco mira la asistencia del Centro de Día, así que quien no ha venido sale como pendiente.

**Contradicción que hay que resolver antes.** El flujo `registro-cotidiano-auxiliar.md` dice que se «cierra cada turno», pero su glosario habla del «cierre del día». La pantalla dice «Cerrado hoy» en la lista y «Turno ya cerrado hoy» en el registro. No se resuelve por criterio propio: es una pregunta para CJ.

**Alternativa mínima, tras la respuesta de CJ.** Enseñar la hora: «Último cierre: hoy a las 10:15». Cada persona sabe si es de su turno sin que la aplicación tenga que conocer los turnos. Archivos: `SqlAssignedResidentDirectory.cs`, `AssignedResidentSummary`, dos vistas, el Manual, la guía 1 de CJ y `CierreCotidianoZonaLejanaTests`. Sin cambio de esquema.

**«Antes de salir» para Enfermería y Medicina.** Descartar: repite las tarjetas del Inicio y es el panel de turno con otro nombre.

### 3. Línea temporal: adoptar la decisión de no tocarla

Es correcto: existe, reúne todo y respeta los permisos de cada perfil. Tampoco hace falta el filtro por tipo mientras nadie diga que se pierde en ella.

**Actualización del 2026-12-25:** Orlando la encuentra detallada pero difícil de leer. La lista sigue igual y se le añade al lado una segunda pestaña, «Semana», con los días y cada registro a su hora. Falta que CJ la pruebe y diga cuál debe salir primero.

### 4. Acceso directo a la línea temporal: aplazar

El ahorro es real (de dos pulsaciones a una), pero en una consulta ocasional. La ficha de Enfermería ya tiene hasta tres botones grandes sobre los eventos abiertos, y en el móvil van apilados: un cuarto baja lo que más se usa. Las notas de las guías 1 y 2 no recogen ningún problema con este recorrido.

Si alguien no la encuentra, primero se prueba a cambiar el texto del botón a «Historial y línea temporal», que no añade nada a la pantalla.

### 5. Lo visto y lo confirmado: descartar

**Las etiquetas.** Hoy una indicación dice «Pendiente de lectura» y la tarjeta, «sin leer». La propuesta añade un texto distinto para cada perfil. Enfermería y Medicina dejarían de llamar igual al mismo estado, en una pantalla donde ya hubo que aclarar la diferencia entre dos etiquetas parecidas (notas de la guía 2, prueba 5).

**La marca personal.** Exige una tabla nueva y guarda qué ha mirado cada profesional y cuándo. Eso obliga a consultar a `dpo-residapp` y choca con el criterio de no vigilar a personas. Tampoco aporta seguridad: lo que cuenta es que el equipo lo haya confirmado, y eso ya consta. CJ pidió bandeja común; las personales quedaron para el futuro.

### 6. Pendientes por unidad: descartar la tabla, modificar un detalle

`Direccion/Index.cshtml` ya muestra por unidad los abiertos, los seguimientos pendientes «de» los que hay y las indicaciones pendientes, en tabla y en tarjetas para el móvil. Los casos «2 de 4» y «3 de 20» ya se ven así. La propuesta acierta al no llamarlo «carga de trabajo».

**Dos retoques útiles, sin prisa:**
- En la tabla de escritorio la columna se llama solo «Pendientes»; en el móvil, «Seguimientos pendientes». Conviene igualarlas.
- Enlazar esa cifra a Pendientes con el tipo y la unidad ya elegidos. El filtro existe (`tipo` y `unidad`).

CJ no ha contestado todavía la guía 4, la de Dirección. Mejor hacerlos con sus comentarios.

## 4. Lo que la propuesta pasa por alto

De más a menos útil para el trabajo diario:

1. **Auxiliar: volver al mismo punto de la lista. Hecho (PR #618).** Tras cada cierre, «Mis residentes» se abría por arriba. Con 20 residentes en un móvil de 375 px, la tarjeta del número 12 quedaba a unos 2.400 px del principio y había que bajar otra vez hasta ella. Ahora la lista se abre en la tarjeta de ese residente, con el aviso de guardado o de error dentro. No cambia el orden ni añade botones.
2. **Avisos de plazos: ir a la tarea. Hecho.** Cada aviso enlazaba a la ficha del residente, y confirmar una recepción costaba cuatro pulsaciones. Ahora abre la pantalla donde se hace la tarea y bastan dos. Sirve para los siete hitos y cubre buena parte de la propuesta 1.
3. **Lo que CJ ha pedido al probar** (`pendientes-medicina.md`, «Peticiones de CJ», y las notas de las guías 1 y 2):
   - Indicaciones dentro de la propia valoración médica. Hay un atajo; falta que CJ diga si le basta.
   - Enfermedades en texto libre en vez de una a una. Faltan la respuesta de CJ, la revisión de protección de datos y la decisión de Orlando.
   - Motivo de la derivación ya relleno. Falta la respuesta de CJ.
4. **Buscador en la lista del Auxiliar.** Enfermería y Medicina lo tienen. Está pendiente desde octubre (`estudio-mercado-ux-2026-10.md`, R2). El «orden por pendiente de cierre» de esa misma R2 tiene el problema del apartado 2 y no debería hacerse tal cual.

## 5. Orden recomendado

1. **Primer cambio, hecho (PR #618):** Auxiliar vuelve al mismo punto de la lista (4.1).
2. **Segundo cambio, hecho:** los avisos de plazos enlazan a la tarea (4.2).
3. **Pregunta a CJ:** si el cierre del Auxiliar es por turno o por día. Con la respuesta, la hora del último cierre.
4. **Con las conclusiones de la entrevista-turno:** decidir «por recibir» y el panel de turno.
5. **Con la guía 4 contestada:** los dos retoques de Dirección.

## 6. Decisiones pendientes

| Decisión | Quién |
|---|---|
| Si el cierre del Auxiliar es por turno o por día (`confirmaciones-rapidas-cj`, 1.4): CJ lo quiere por turno, con el nombre del turno y sin hora (2026-12-19); Orlando decidió el 2026-12-20 esperar a la entrevista-turno | Orlando |
| Si el atajo de las indicaciones le basta, y qué quiere en enfermedades y en el motivo de la derivación (ya preguntado en las notas) | CJ |
| Retomar el panel de turno tras la entrevista | Orlando y CJ |
