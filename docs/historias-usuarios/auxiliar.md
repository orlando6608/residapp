# Historias de usuario — Auxiliar

El Auxiliar es responsable del cierre cotidiano de cada residente que tiene asignado y del aviso directo ante situaciones prioritarias. No diagnostica, no valora clínicamente, no modifica el basal, no escala a Medicina y no aprueba publicaciones familiares.

## Cómo leer estas historias

Cada historia sigue el formato "Como Auxiliar, quiero..., para...", agrupa varios requisitos del PRD con sentido de negocio común, e incluye criterios de aceptación verificables en lenguaje llano. Para el detalle operativo paso a paso de estos flujos, ver `docs\flujos-clinicos\registro-cotidiano-auxiliar.md`.

**Criterio de aceptación común a toda historia que muestra datos (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera (ni lista vacía, ni cero, ni «No hay…», ni un bloque que desaparece): dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece acciones que escriban o sustituyan ese dato. La regla completa y sus excepciones están en `CLAUDE.md`, apartado «Fallos de lectura»; cada historia la cumple aunque no la repita.

## Historias de usuario

### 1. Ver mis residentes asignados y su estado basal resumido

**Como** Auxiliar, **quiero** ver únicamente los residentes que tengo asignados junto con un resumen de su basal vigente, **para** saber cómo cuidarlos sin acceder a información que no me corresponde.

Criterios de aceptación:
- La lista solo muestra residentes con asignación vigente para mi cuenta.
- El resumen del basal no incluye ninguna acción de edición, ni versiones históricas, ni detalle completo de Barthel.
- Intentar acceder a un residente no asignado se rechaza, sin revelar si el residente existe.
- Si Administración ha suspendido su atención por un ingreso, sale al final, en «Ausencias temporales» (con cuántas personas son y por orden alfabético), con «Ausencia temporal» y «Cierre cotidiano: no corresponde», sin el motivo hospitalario (CJ, 2026-12-30).
- Su registro cotidiano no ofrece ninguna forma de cerrar ni registrar cambios, y me dice que avise a Administración si ya ha vuelto. Si guardo con la pantalla abierta de antes, no se guarda y me lo dice, también sin el motivo.
- Al reanudarse su atención vuelve a su sitio; si ese día ya tenía un cierre, sale «Cerrado hoy» (con cierre por turno, «Turno de …: cerrado» si fue en el turno que miro).

Códigos de origen: `AUX-01`, `AUX-13`.

### 2. Cerrar el turno confirmando que no hay cambios

**Como** Auxiliar, **quiero** confirmar que la situación habitual de un residente se mantiene, **para** cerrar el día sin generar trabajo innecesario a Enfermería.

Criterios de aceptación:
- Confirmar y firmar registra mi autoría y la fecha/hora automáticamente.
- El cierre no genera ninguna tarea en la bandeja de Enfermería.
- Puedo repetir esta acción cada turno sin que quede duplicada por doble pulsación.

Códigos de origen: `AUX-02`, `AUX-03`.

### 3. Marcar un día como no valorable

**Como** Auxiliar, **quiero** indicar que no he podido valorar a un residente en un turno, **para** dejar constancia sin fingir una observación que no hice.

Criterios de aceptación:
- No puedo guardar esta opción sin indicar un motivo.
- El sistema nunca interpreta "no valorable" como estabilidad clínica del residente.
- Queda registrado quién y cuándo marcó el día como no valorable.

Códigos de origen: `AUX-02`, `AUX-04`.

### 4. Registrar un cambio observado en una o más áreas

**Como** Auxiliar, **quiero** registrar los cambios que observo en el día a día de un residente, **para** que Enfermería reciba la información necesaria para valorarlos.

Criterios de aceptación:
- Debo seleccionar al menos una de las diez áreas de registro cotidiano antes de poder guardar, salvo que solo haya cambiado la temperatura:
  un cambio con solo la temperatura se puede guardar, con un aviso de que no hay ningún área (decisión de CJ del 2026-10-25).
- Cada área admite opciones rápidas predefinidas y, cuando corresponda, texto adicional. «Come menos de lo habitual» (alimentación) y
  «Piel enrojecida» (lesiones en piel) se añadieron por decisión de CJ del 2026-10-25.
- La temperatura es un campo opcional; puedo guardar el registro sin completarla. Si la anoto, tiene que estar entre 34,0 y 42,0 °C.
- La fecha y hora del registro se generan automáticamente; no tengo que indicar la hora exacta en que observé el cambio.

Códigos de origen: `AUX-02`, `AUX-05`, `AUX-06`, `AUX-07`.

### 5. Clasificar y notificar un cambio como ordinario o prioritario

**Como** Auxiliar, **quiero** clasificar cada cambio registrado como ordinario o prioritario, y documentar el aviso directo cuando sea prioritario, **para** que Enfermería lo atienda con la urgencia adecuada.

Criterios de aceptación:
- Si marco un cambio como prioritario, debo elegir el motivo de una lista cerrada de situaciones predefinidas.
- Un cambio prioritario exige documentar el aviso directo antes de poder confirmarlo.
- Un cambio ordinario, tras confirmarse, llega a la bandeja ordinaria de Enfermería; uno prioritario, a la bandeja prioritaria.
- Mi autoría se conserva en el registro que recibe Enfermería.

Códigos de origen: `AUX-08`, `AUX-09`, `AUX-10`, `AUX-11`.

### 6. Reanudar el registro desde la pantalla de inicio

**Como** Auxiliar, **quiero** poder iniciar el registro de un cambio o evento directamente desde la pantalla de inicio, **para** no tener que navegar por pasos innecesarios cuando ya sé qué residente necesita atención.

Criterios de aceptación:
- Puedo elegir cualquier residente de los que tengo asignados y entrar directamente al registro de cambio.
- Este acceso no me permite ver ni actuar sobre residentes fuera de mi asignación, aunque conozca su identificador.
- El resultado es idéntico al de completar el mismo flujo desde la ficha del residente.

Códigos de origen: `AUX-13`.

## Tabla resumen de trazabilidad

| Historia | Códigos cubiertos |
| --- | --- |
| 1. Ver residentes asignados y basal resumido | `AUX-01`, `AUX-13` |
| 2. Cerrar sin cambios | `AUX-02`, `AUX-03` |
| 3. Marcar no valorable | `AUX-02`, `AUX-04` |
| 4. Registrar cambio por áreas | `AUX-02`, `AUX-05`, `AUX-06`, `AUX-07` |
| 5. Clasificar y notificar ordinario/prioritario | `AUX-08`, `AUX-09`, `AUX-10`, `AUX-11` |
| 6. Reanudar desde inicio | `AUX-13` |

Nota: `AUX-12` (validación de usabilidad del campo "Desde cuándo" y de la carga de persona/canal/hora del aviso) queda como punto de validación pendiente, no como historia cerrada.

### 7. Ver mis turnos

**Como** Auxiliar, **quiero** ver los turnos de mis equipos y con quién los hago, **para** saber cuándo trabajo sin preguntarlo.

Criterios de aceptación:
- Solo si Administración lo ha encendido en el centro; apagado, ni sale el acceso ni la dirección abre.
- Veo los turnos de los equipos en los que estoy ahora, de hoy a cuatro semanas, con sus horas, la unidad y los nombres de mis compañeros. El turno de noche que empezó ayer se ve hasta que termina. Solo lectura.
- No veo otros equipos ni otros centros, fechas pasadas o retiradas, justificaciones de solapamientos, ausencias, motivos ni datos de contacto.
- No estar en ningún equipo, no tener nada planificado y no haberse podido leer se dicen de forma distinta.

Origen: decisión de Orlando del 2026-12-30 ([propuesta](../producto/turnos-visibles-al-personal-propuesta.md)).

### 8. Cerrar por turno, y el turno anterior si el mío ya ha acabado

**Como** Auxiliar, **quiero** que el cierre cuente por turno y poder cerrar el turno anterior cuando termino de anotar tarde, **para** que el turno siguiente no vea cerrado lo que cerré yo ni mi cierre acabe en el turno de otro.

Criterios de aceptación:
- Solo si Administración ha marcado los turnos del día del centro. Sin ellos, y siempre en una unidad de Centro de Día, todo sigue contando por día, con los textos de siempre.
- «Mis residentes» dice qué turno está en curso, por su nombre, y cada tarjeta dice si esa persona está cerrada o pendiente en ese turno. Lo que cerró el turno anterior no cuenta, y el turno de noche no vuelve a empezar a medianoche.
- Puedo pasar a cerrar el turno inmediatamente anterior, y solo ese. La pantalla me avisa de que estoy en el turno anterior mientras dura, y lo que registro se apunta a ese turno con la hora real.
- El turno que elegí viaja con la pantalla: si el reloj pasa a otro turno mientras tanto, la ficha me lo dice, y lo que registro se apunta al turno que tenía delante.
- Si dejo la pantalla abierta hasta que ese turno ya no se puede cerrar, no se guarda, me lo dice y no pierdo lo que había escrito.
- Si no se pueden leer los turnos del día, la pantalla lo dice, no enseña quién está cerrado o pendiente y no guarda ningún cierre. Los residentes salen igual y cada uno abre solo su estado basal (Orlando, 2027-01-02).
- El turno que se guarda es el del centro, no el mío: no dice cuándo trabajo ni es un registro de jornada.

Origen: petición de CJ del 2026-12-19 y decisiones de Orlando del 2027-01-02 ([análisis y propuesta](../producto/turnos-analisis-y-propuesta.md), fase 1).

## Nota de procedencia

Estas historias agrupan los requisitos `AUX-01` a `AUX-13` del PRD v0.5, documentados durante la fase de diseño del producto previa a la migración hacia el monolito ASP.NET Core / SQL Server.
