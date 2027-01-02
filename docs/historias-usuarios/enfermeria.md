# Historias de usuario — Enfermería

Enfermería gestiona bandejas de trabajo clínico, valora eventos, decide su desenlace, escala a Medicina, deriva a Urgencias, gestiona el estado basal cuando tiene permiso, y decide la comunicación familiar al cerrar un evento.

## Cómo leer estas historias

Cada historia sigue el formato "Como Enfermería, quiero..., para...", agrupa varios requisitos del PRD con sentido de negocio común, e incluye criterios de aceptación verificables en lenguaje llano. Para el detalle operativo paso a paso, ver `docs\flujos-clinicos\valoracion-escalado-enfermeria.md`, `docs\flujos-clinicos\derivacion-urgencias.md` y `docs\flujos-clinicos\gestion-basal-barthel.md`.

**Criterio de aceptación común a toda historia que muestra datos (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera (ni lista vacía, ni cero, ni «No hay…», ni un bloque que desaparece): dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece acciones que escriban o sustituyan ese dato. La regla completa y sus excepciones están en `CLAUDE.md`, apartado «Fallos de lectura»; cada historia la cumple aunque no la repita.

## Historias de usuario

### 1. Gestionar mis bandejas de trabajo

**Como** Enfermería, **quiero** ver mis bandejas de prioritarios, ordinarios, seguimientos, indicaciones y comunicaciones pendientes, compartidas por unidad, **para** organizar mi trabajo sin perder ningún caso.

Criterios de aceptación:
- Las bandejas están organizadas por unidad y son compartidas por todo el equipo de Enfermería de esa unidad.
- Un evento cerrado sale de las bandejas y pasa a Historial.
- Un evento abierto y vencido sigue visible; nunca desaparece por sí solo.

Códigos de origen: `ENF-01`, `ENF-02`.

### 2. Valorar un evento clínico

**Como** Enfermería, **quiero** empezar y completar la valoración de un evento recibido, **para** documentar mi aportación profesional sin alterar la observación original.

Criterios de aceptación:
- Al empezar a valorar, se registra qué profesional y en qué momento lo hace, sin que eso me otorgue propiedad permanente sobre el evento.
- Si otro profesional edita el mismo evento a la vez, se me exige recargar antes de continuar.
- La observación original nunca se modifica por mi valoración; se conserva junto a mis hallazgos, actuaciones y constantes.
- Las constantes son opcionales y admiten una constante adicional con nombre, valor y unidad.

Códigos de origen: `ENF-03`, `ENF-04`, `ENF-05`.

### 3. Cerrar un evento y decidir la comunicación familiar

**Como** Enfermería, **quiero** cerrar un evento y decidir si genero una comunicación a la familia, **para** finalizar mi gestión con la información adecuada llegando a quien corresponda.

Criterios de aceptación:
- Cerrar es una de cuatro salidas mutuamente excluyentes de la decisión asistencial.
- El cierre es idempotente: repetirlo no genera dos cierres.
- Al cerrar, debo decidir explícitamente entre no comunicar o preparar una comunicación familiar.
- Si preparo una comunicación, esta requiere aprobación humana y se muestra siempre como "Equipo asistencial del centro". Puedo corregirla (también Medicina, en su ámbito) hasta que se publique, a la hora que fije el centro.
- Cuando Medicina me indica algo, no puede cerrar el episodio hasta que lo cumpla: al cumplir todas las indicaciones (realizadas, o no realizadas con incidencia) cierro yo el episodio, con la misma decisión sobre la comunicación familiar (CJ, 2026-10-10).
- Si Administración me avisa de que va a dar de baja a un residente, lo veo en mi inicio con cuántos episodios suyos me quedan, y los cierro «por baja»: sin valoración, con un motivo corto y la misma decisión sobre la comunicación familiar, también los pendientes de valorar y aunque queden indicaciones sin cumplir, que salen de la lista; el detalle del episodio lo dice. No vale con una derivación a Urgencias ni con el residente suspendido, y no se deshace (CJ, 2026-12-17; Orlando, 2026-12-20).

Códigos de origen: `ENF-06`, `ENF-12`.

### 4. Iniciar y transferir un seguimiento

**Como** Enfermería, **quiero** iniciar un seguimiento con fecha o criterio y equipo responsable, y transferirlo explícitamente al cambio de turno, **para** que ningún caso pendiente se pierda entre turnos.

Criterios de aceptación:
- No puedo crear un seguimiento sin indicar una fecha prevista o un criterio.
- Cada actuación sobre el seguimiento conserva la autoría individual de quien la realizó.
- La transferencia entre turnos es una acción explícita; el evento sigue visible aunque la recepción no se confirme.
- Un seguimiento vencido permanece abierto y visible, nunca se cierra automáticamente.

Códigos de origen: `ENF-06`, `ENF-07`, `ENF-08`.

### 5. Escalar un evento a Medicina

**Como** Enfermería, **quiero** escalar un evento a Medicina con toda la información reunida, **para** que Medicina decida sin tener que repetir la valoración desde cero.

Criterios de aceptación:
- El escalado transmite observación, basal vigente, valoración, constantes, actuaciones y el motivo del escalado.
- El sistema no genera ningún resumen diagnóstico automático al escalar.
- Escalar no cierra el evento por mi parte; el desenlace queda en manos de Medicina.

Códigos de origen: `ENF-06`, `ENF-09`.

### 6. Activar protocolo urgente y derivar a Urgencias

**Como** Enfermería, **quiero** activar el protocolo urgente y, si procede, derivar al residente a Urgencias, **para** documentar la atención urgente sin retrasarla.

Criterios de aceptación:
- Documentar el protocolo urgente no retrasa la atención al residente.
- Si deriva, el informe se genera con vista previa obligatoria, permite editar el texto sin alterar los registros de origen, y se firma antes de generar el PDF.
- El informe nunca incluye la escala CFS ni un bloque externo de contactos.
- Toda derivación genera una actualización relevante para la familia y exige documentar el intento de llamada al contacto designado.
- Si el residente vuelve, registro la vuelta en el mismo episodio, también si lo lleva Medicina: la hora de llegada, el resumen del informe (o que no lo hay) y una valoración breve, aparte de la anterior. El episodio sigue abierto y regresa a la valoración del perfil que lo llevaba (CJ, 2026-12-30; Orlando, 2027-01-02; script `0147`).
- Lo que falta por conseguir se anota como pendiente de Enfermería o de Medicina, con una fecha. Sale en el Inicio de ese perfil y, mientras siga abierto, el episodio no se cierra.
- Si el episodio lo lleva Medicina, la vuelta que anoto queda «Pendiente de revisión por Medicina» hasta que Medicina escribe algo. Mientras tanto puedo empezar las curas y los controles de mi competencia; la aplicación no autoriza a dar un fármaco (CJ, 2026-12-30).
- En un episodio solo cabe una derivación: si después de la vuelta hace falta otra, registro un evento nuevo desde el mismo episodio, sin tener que cerrarlo. Los dos quedan enlazados, y en el nuevo veo qué sigue pendiente en el anterior; nada pasa solo de uno a otro (CJ, 2026-12-30; script `0149`).
- Lo anotado en el residente equivocado se anula, también con el episodio cerrado, y su texto deja de verse en toda la aplicación.

Códigos de origen: `ENF-06`, `DER-01` a `DER-06` (ver `docs\flujos-clinicos\derivacion-urgencias.md`).

### 7. Gestionar indicaciones recibidas de Medicina

**Como** Enfermería, **quiero** confirmar la lectura de una indicación médica y registrar después si la realicé, **para** que quede claro el estado real de cada tarea encomendada.

Criterios de aceptación:
- Confirmar la lectura de una indicación no la marca automáticamente como realizada.
- Puedo registrar una indicación como realizada o como no realizada con incidencia.
- Si el residente ha vuelto de Urgencias, puedo marcar como «Realizada en el hospital» una indicación de antes de derivar, con cómo consta y el día, si se sabe. Solo si consta: si no está confirmado, sigue pendiente. Si me equivoco, anulo la marca y queda constancia (CJ, 2026-12-30; script `0149`).
- Ambos hitos (lectura y realización) permanecen visibles hasta su resolución; no caducan silenciosamente. Si el residente fallece (CJ, 2026-12-17) o el episodio se cierra tras derivar a Urgencias sin haber registrado la vuelta (CJ, 2026-12-19), salen de la lista y quedan solo dentro del episodio.

Códigos de origen: `ENF-10`.

### 8. Registrar un evento que yo mismo observo

**Como** Enfermería, **quiero** registrar directamente un evento que yo observo, **para** documentarlo sin necesidad de que pase primero por el Auxiliar.

Criterios de aceptación:
- Registrar un evento propio no altera ni sustituye el rol del Auxiliar en otros casos.
- El evento sigue el mismo ciclo de valoración y decisión que uno recibido de Auxiliar.

Códigos de origen: `ENF-11`.

### 9. Iniciar el estado basal o una reevaluación

**Como** Enfermería, **quiero** crear un borrador de basal o iniciar una reevaluación cuando tengo permiso, **para** mantener actualizada la referencia habitual del residente.

Criterios de aceptación:
- Solo puedo crear o reevaluar el basal si tengo el permiso correspondiente y el residente está dentro de mi ámbito.
- Solo puede existir un borrador activo por residente a la vez.
- La reevaluación empieza con una copia del basal vigente (las nueve áreas y el Barthel) y cambio solo lo que haya variado; el primer basal empieza en blanco (CJ, 2026-12-17).
- Solo puedo elegir un motivo que encaje: «Alta» para el primer basal; «Revisión programada» o «Cambio funcional consolidado» si ya hay uno firmado. Si otra persona lo firma mientras tengo la pantalla abierta, el borrador no se crea y se me dice por qué.
- Lo que no cambio conserva quién lo anotó, su fuente y su fecha; la versión firmada muestra la fuente y la fecha de cada área copiada, y el perfil de quien la anotó y cuándo, sin su nombre.
- Otro profesional autorizado puede aportar al borrador sin convertirse en su autor.
- El permiso para gestionar el basal es distinto del permiso para crear la identidad administrativa de un residente.

Códigos de origen: `ENF-13` (ver `docs\flujos-clinicos\gestion-basal-barthel.md` para el detalle completo, requisitos `BAS-*`).

### 10. Completar las nueve áreas y firmar la versión vigente del basal

**Como** Enfermería, **quiero** completar las nueve áreas del basal y la escala Barthel, y firmar la versión resultante, **para** dejar constancia formal del estado habitual del residente.

Criterios de aceptación:
- Las nueve áreas deben estar respondidas para poder firmar.
- La escala Barthel calcula el total automáticamente a partir de los diez ítems.
- Solo puedo firmar un borrador que yo mismo haya creado, con mi mismo perfil profesional.
- Al firmar, la versión anterior pasa a histórica y la nueva a vigente, en una sola operación atómica.
- Un basal firmado es inmutable; un error se corrige con una nueva versión de rectificación, nunca editando la firmada.
- Puedo cancelar mi propio borrador activo indicando un motivo; queda cancelado (no se borra) y después se puede crear otro.
- Otra persona no puede cancelar mi borrador mientras yo pueda firmarlo. Si desde mi cuenta y mi perfil ya no se puede firmar (cuenta desactivada, o sin el perfil, la unidad o el permiso), lo cancela quien puede aportar, con un motivo de 300 caracteres como mucho y sin ver mi nombre ni la causa. Si sigo entrando, lo veo en la ficha del residente durante 14 días, sin el motivo (D1-P05, Orlando, 2026-12-18).
- Con el residente suspendido o dado de baja no se cancela ningún borrador, ni el propio ni el ajeno.
- Si trasladan al residente a otra unidad, el borrador se cancela solo y quien lo creó lo ve en la ficha durante 14 días.

Códigos de origen: `ENF-13` (ver `docs\flujos-clinicos\gestion-basal-barthel.md`, requisitos `BAS-*`).

### 11. Consultar el historial de eventos y del basal

**Como** Enfermería, **quiero** consultar el historial de eventos cerrados y las versiones anteriores del basal, **para** entender la evolución del residente cuando lo necesito.

Criterios de aceptación:
- Puedo consultar eventos cerrados y su línea temporal, respetando los permisos de mi ámbito.
- Puedo consultar versiones históricas del basal, no solo la vigente.
- Ningún elemento del historial permite editar los registros originales.

Códigos de origen: `HIS-01`, `HIS-02`, `HIS-03`.

## Tabla resumen de trazabilidad

| Historia | Códigos cubiertos |
| --- | --- |
| 1. Bandejas de trabajo | `ENF-01`, `ENF-02` |
| 2. Valorar evento | `ENF-03`, `ENF-04`, `ENF-05` |
| 3. Cerrar y decidir comunicación | `ENF-06`, `ENF-12` |
| 4. Seguimiento y transferencia | `ENF-06`, `ENF-07`, `ENF-08` |
| 5. Escalar a Medicina | `ENF-06`, `ENF-09` |
| 6. Protocolo urgente y derivación | `ENF-06`, `DER-01` a `DER-06` |
| 7. Indicaciones de Medicina | `ENF-10` |
| 8. Evento propio | `ENF-11` |
| 9. Iniciar basal/reevaluación | `ENF-13` |
| 10. Completar y firmar basal | `ENF-13` |
| 11. Consultar historial | `HIS-01`, `HIS-02`, `HIS-03` |

### 12. Ver mis turnos

**Como** Enfermería, **quiero** ver los turnos de mis equipos y con quién los hago, **para** saber cuándo trabajo sin preguntarlo.

Criterios de aceptación:
- Solo si Administración lo ha encendido en el centro; apagado, ni sale el acceso ni la dirección abre.
- Veo los turnos de los equipos en los que estoy ahora, de hoy a cuatro semanas, con sus horas, la unidad y los nombres de mis compañeros. El turno de noche que empezó ayer se ve hasta que termina. Solo lectura.
- No veo otros equipos ni otros centros, fechas pasadas o retiradas, justificaciones de solapamientos, ausencias, motivos ni datos de contacto.
- No estar en ningún equipo, no tener nada planificado y no haberse podido leer se dicen de forma distinta.

Origen: decisión de Orlando del 2026-12-30 ([propuesta](../producto/turnos-visibles-al-personal-propuesta.md)).

## Nota de procedencia

Estas historias agrupan los requisitos `ENF-01` a `ENF-13`, `DER-01` a `DER-06` e `HIS-01` a `HIS-03` del PRD v0.5, documentados durante la fase de diseño del producto previa a la migración hacia el monolito ASP.NET Core / SQL Server.
