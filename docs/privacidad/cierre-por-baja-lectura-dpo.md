# Aviso de baja y cierre «por baja» de un episodio: lectura de protección de datos

**BORRADOR de `dpo-residapp` (2026-12-20). Es una segunda lectura, no un DPO designado ni un abogado: lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Las citas de la ley salen del texto consolidado del BOE guardado en `normativa-local\` (no oficial): RGPD, LOPDGDD, Ley 41/2002 y Llei 21/2000.

## Qué cambia

CJ pidió el 2026-12-17 (`bajas-ingresos-y-basal-cj`, apartados 2.1 B y 2.2 B) una forma de no bloquear una baja por episodios abiertos que nadie va a valorar ya. Orlando decidió el diseño el 2026-12-20 y se construyó con el script `0139`:

- **El aviso.** En «Dar de baja», si el residente tiene episodios abiertos, Administración puede pulsar «Avisar a Enfermería y Medicina». El aviso guarda solo quién avisó y cuándo: **no guarda el motivo de la baja**. Administración puede retirarlo, y caduca a los 30 días (cifra de Orlando, no legal ni clínica). Termina solo cuando se da la baja.
- **El cierre «por baja».** Mientras el aviso está vivo, Enfermería y Medicina ven en su Inicio el nombre del residente, que la baja espera y cuántos episodios suyos quedan. Cada perfil cierra los que lleva (Enfermería, también los pendientes de valorar; Medicina, también los escalados que aún no ha cogido) con un **motivo corto de texto libre, de 300 caracteres como mucho, y sin valoración**. El cierre no se puede deshacer.
- **Administración** solo ve, al llegar a cero, «ya puede dar la baja». No ve quién cerró, ni el motivo, ni el tipo de cierre.

Glosario: un *episodio* es un cambio o evento clínico de un residente que sigue su ciclo hasta que se cierra; la *trazabilidad* es la pantalla de Dirección Clínica que enseña quién hizo qué en los episodios; la *política de seguridad por centro* es la regla de la base de datos que impide leer o escribir filas de otro centro.

## Veredicto

**Admisible en desarrollo, con condiciones.** Las dos tablas nuevas son proporcionadas: el aviso no lleva el motivo de la baja y la auditoría no copia el texto del motivo del cierre. En eso mejora al cierre excepcional de Dirección (`0075`), cuyo motivo se copió también a la auditoría (`historial-tras-traslado-06`).

El riesgo principal no es de protección de datos sino de **integridad clínica**: una persona de Administración, que no es personal asistencial, abre con un botón un atajo que cierra episodios sin valoración, y ese cierre es inmutable. Si el aviso fue un error o la baja no llega, los episodios quedan cerrados sin que nadie los haya valorado. Afecta a la exactitud (RGPD art. 5.1.d) y a la historia clínica (Llei 21/2000, art. 9.3).

## Base jurídica, según el agente

- **El aviso** es un dato administrativo del residente (que hay una baja prevista), no historia clínica (suposición del agente). Base: gestión de la estancia, RGPD art. 6.1.b o 6.1.c; si el centro es público, 6.1.e. Cuál aplica depende del tipo de centro, sin decidir (**a verificar**).
- **El cierre «por baja»** se trata como historia clínica (suposición conservadora): RGPD art. 9.2.h en los términos del 9.3, con la disposición adicional 17.ª de la LOPDGDD. Plazo: el del resto de lo clínico, 15 años desde la última baja (`expurgo-y-supresion.md`, apartado 1).
- **Quién lo ve:** solo quien ya ve el contenido clínico del episodio. Nunca Administración (Ley 41/2002, art. 16.4; Llei 21/2000, art. 11.4: el personal de administración solo accede a lo relacionado con sus funciones), ni la familia, ni Plataforma.

## Condiciones para desarrollo y estado en la rama `feat/cierre-por-baja`

| # | Condición del agente | Estado |
|---|---|---|
| 1 | El aviso sin ninguna columna de texto libre ni motivo de baja, con prueba de esquema | **Hecho**, con prueba (`ElAviso_NoTieneNingunaColumnaDeTexto`) |
| 2 | La base de datos comprueba al cerrar, en la misma transacción: aviso vivo y sin caducar del mismo residente y centro, sin informe de derivación a Urgencias y residente no suspendido | **Hecho**, con pruebas (`TR_ea_transition_guard` en `0139`; la suspensión la bloquea `TR_ea_suspension_guard`, que ya existía) |
| 3 | Política de seguridad por centro en las dos tablas; el cierre, inmutable; el aviso solo cambia una vez, para retirarse o terminar con la baja | **Hecho**, con pruebas (otro centro, inmutabilidad, un solo aviso vivo) |
| 4 | Una fila de auditoría por aviso, retirada y cierre, sin el texto del motivo, en la misma transacción | **Hecho**, con prueba |
| 5 | La ayuda del motivo y el aviso antes de confirmar | **Hecho**, con un cambio: la ayuda propuesta decía que el motivo lo vería también Dirección Clínica, pero ninguna pantalla de Dirección lo enseña (su trazabilidad dice que se cerró por baja y quién lo hizo). La ayuda dice «Lo verán Enfermería y Medicina dentro del episodio» |
| 6 | Quién lo ve, con pruebas funcionales: lectura fallando sin ocultarse, cambio de unidad, Administración y familia sin ver el motivo, el motivo fuera de la actualización a la familia | **Hecho**, con pruebas (al trasladar al residente, sus episodios abiertos se van con él y la baja que espera pasa al Inicio de la unidad nueva; otra unidad del mismo centro o un ámbito limitado a otro residente no lo ven; Dirección Clínica ve el cierre en la trazabilidad, sin el motivo) |
| 7 | El aviso no se ofrece para «Fallecimiento» | **Adaptado**: el aviso no sabe el motivo de la baja (a propósito, para no guardarlo), así que no puede ocultarse según él. La pantalla dice junto al botón: «Si la baja es por fallecimiento, no avises: dala con ese motivo y los episodios se cierran solos» |
| 8 | Consultar a `doc-usuario-residapp` | Ver el mensaje de cierre del bloque |

Otras medidas del agente que se han seguido:

- La pantalla de cierre enseña el cambio registrado (la observación o las áreas) antes de cerrar, y el detalle del episodio cerrado explica que «se cerró sin valoración» y que la valoración guardada «se quedó tal como estaba, sin terminar».
- La ayuda de la comunicación a la familia dice «no anticipes la baja: la comunica Administración». El motivo no entra en esa comunicación, ni en el Portal Familiar, ni en ningún PDF.
- Al retirar el aviso, la pantalla dice que los episodios ya cerrados por baja siguen cerrados. Un aviso retirado no sale en ningún Inicio ni lista: solo en la auditoría de Administración y en la trazabilidad de Dirección Clínica.
- Un cierre por baja no cuenta como «valorado en plazo» en Calidad de proceso.
- Con el residente suspendido, el Inicio lo marca («Suspendido: no se puede cerrar hasta que se reanude su atención») y no se ofrece el cierre.

**Se aparta del agente (decisión de Orlando, 2026-12-20):** el agente pedía que la pantalla de cierre dijera quién avisó y cuándo. Dice solo cuándo avisó Administración, sin el nombre de la persona: para decidir el cierre basta saber que el aviso es de Administración y su fecha, y así no se enseña el nombre a todo el personal de la unidad. El nombre consta en la base y en la auditoría.

## Antes de datos reales

Está en `antes-de-datos-reales.md`, apartado 25. Además, para decidir:

- **Orlando y CJ:** una lista cerrada de motivos con texto opcional corto, en vez del texto libre (las opciones son valores clínicos: se piden a CJ en `docs/pendientes-cj/`).
- **CJ:** si cerrar por baja un episodio pendiente de valorar exige marcar «He leído el cambio registrado».

## A verificar por una persona experta

- Que la Llei 21/2000 cuente como «disposición de desarrollo» de la Ley 41/2002 a efectos de la disposición adicional 17.ª de la LOPDGDD.
- Que una residencia sea «centro sanitario» a efectos del art. 12 de la Llei 21/2000 (plazos de conservación).
- La norma catalana que desarrolla el art. 16.7 de la Ley 41/2002 (constancia de los accesos a la historia clínica): no está en la base local.

## Artículos citados y de qué fichero de `normativa-local\`

Textos consolidados, no versiones oficiales. Índice comprobado por el agente el 2026-12-14.

| Artículo | Fichero |
|---|---|
| RGPD arts. 5.1.b, c, d, e y f; 5.2; 6.1.b, c, e y f; 9.2.h y 9.3; 17.3.b y e; 25, 30 y 32 | `rgpd.txt` |
| LOPDGDD disposición adicional 17.ª, apartado 1; art. 32 (bloqueo) | `lopdgdd.txt` |
| Ley 41/2002 arts. 14.1, 15.1, 15.4 y 16.4 | `ley-41-2002.txt` |
| Llei 21/2000 arts. 9.3, 11.4, 11.6, 12.4, 12.6 y 12.8 | `llei-21-2000.txt` |
