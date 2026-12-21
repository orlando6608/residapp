# Historias de usuario — Centro de Día: regreso a casa

Dos funciones de un Centro de Día, cada una con su interruptor, apagado al principio: **«Cómo vuelve»** a casa cada persona y la **«Restricción de entrega»**, quién no puede llevársela (ADR [0021](../decisiones-arquitectura/0021-regreso-a-casa-centro-de-dia.md)). Las ven Administración, Enfermería y Auxiliar; no Medicina, Dirección, Plataforma ni la familia.

## Cómo leer estas historias

Cada historia sigue el formato «Como…, quiero…, para…», con criterios de aceptación en lenguaje llano.

**Criterio común (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera: dice que no se ha podido cargar, no ofrece anotar ni cambiar y, donde se entrega a la persona, remite a Administración. La regla completa está en `CLAUDE.md`, «Fallos de lectura».

**Validado por CJ el 2026-12-19** (`confirmaciones-rapidas-cj`, 3.5 a 3.7, «De acuerdo, como está»): quién ve y anota cada cosa (Medicina, Dirección y la familia no lo ven), el máximo de 5 nombres por persona y que una ambulancia o un taxi cuenten como «empresa de transporte». Sigue preguntado en `centro-de-dia-pendiente-cj` (temas 1 y 2) lo demás del regreso a casa.

## Historias de usuario

### 1. Activar y desactivar cada función

**Como** Administración, **quiero** activar por separado «Cómo vuelve» y la «Restricción de entrega», **para** usar solo lo que mi centro haya decidido y preparado.

- Solo Administración, en un centro con el servicio de Centro de Día y al menos una unidad de día activa. No depende de que la asistencia esté activada.
- «Cómo vuelve» pide dos confirmaciones: que el centro ha informado a las personas, a sus representantes y a sus familias, y que ha revisado su evaluación de impacto y su registro de actividades (o ha dejado por escrito por qué no hacía falta).
- La restricción pide cuatro: esas dos, que ha decidido por escrito quién puede pedirla y qué documento exige, y que el personal sabe que se registra quién abre la lista.
- Desactivar la restricción pide confirmar que se entiende que el personal que entrega dejará de verla.
- Las dos se apagan solas al inactivar la última unidad de Centro de Día, avisando antes. Plataforma no puede dejar al centro sin unidades de día con una función activada.
- Quien apaga una función mientras otra persona está guardando espera a que termine: no se guarda nada con la función ya apagada.

### 2. Anotar cómo vuelve cada persona

**Como** Administración o Enfermería, **quiero** anotar cómo vuelve a casa cada persona, **para** que quien la entrega lo sepa.

- Lista cerrada: transporte del centro, empresa de transporte, con su familia o se va sin acompañante. No hay «otro», dirección ni hora.
- Sin anotar se lee «No consta», nunca como si se fuera sola.
- «Se va sin acompañante» exige declarar que consta por escrito la autorización.
- Solo con la persona ahora en una unidad de Centro de Día; si pasa a la Residencia y vuelve, se anota otra vez.

### 3. Anotar quién no puede llevarse a una persona

**Como** Administración o Enfermería, **quiero** anotar el nombre de quien no puede llevársela, **para** que no se le entregue.

- Solo el nombre y los apellidos (de 2 a 60 caracteres, sin cifras); sin motivo, parentesco, teléfono ni DNI.
- Hay que declarar que consta por escrito que lo pide la propia persona o su representante legal, o que lo dice una resolución.
- Como máximo 5 por persona, sin repetir nombre.

### 4. Comprobarlo antes de entregar

**Como** Auxiliar, **quiero** ver en la lista del día cómo vuelve cada persona y si tiene una restricción, **para** no entregarla a quien no debo.

- La lista de hoy muestra «Vuelve: …» y la marca «Restricción de entrega», sin ningún nombre de terceros; los días anteriores no lo muestran.
- Los nombres se ven solo al abrir a la persona, y queda registrado quién y cuándo.
- Sin nombres anotados dice «Sin restricciones anotadas en la aplicación» y que eso no significa que no las haya.
- Si alguno está borrado, dice que se consulte a Administración antes de entregar.
- El Auxiliar solo ve a las personas de sus unidades (y, si tiene asignadas, solo esas).
- Si el centro no ha activado nunca la asistencia, la lista dice que se muestra para el regreso a casa.

### 5. Retirar una restricción y borrar un nombre

**Como** Administración, **quiero** retirar una restricción y, si procede, borrar el nombre, **para** no conservar datos de un tercero que no hacen falta.

- Solo Administración retira o borra, también con la función apagada. Si la persona ya no está en una unidad de Centro de Día, está de baja o suspendida, o el centro ya no ofrece el servicio, lo hace en «Corregir asistencia» (`centro-de-dia-asistencia.md`, historia 10).
- Al retirar elige si además borra el nombre; una restricción vigente puede quedarse sin nombre.
- Borrar pide confirmar que se anotó por error o que lo ha decidido la Dirección o el delegado de protección de datos. No se puede deshacer.

### 6. Traslado a la Residencia

**Como** Administración o Enfermería, **quiero** saber al trasladar a una persona que tiene una restricción, **para** que el centro decida qué hacer.

- Al elegir una unidad de Residencia se avisa, sin nombres, también con la función apagada. No impide el traslado.
- Si no se ha podido comprobar, se dice.

### 7. Saber quién ha visto y cambiado

**Como** Administración, **quiero** ver en la auditoría quién activa cada función y quién abre, anota, retira o borra, **para** poder responder a una reclamación.

- Cada línea lleva quién, cuándo, la persona atendida y su unidad; nunca un nombre de tercero.
- Cada Administración ve solo las líneas de sus unidades.

## Lo que queda abierto

Las preguntas a CJ (arriba) y lo que valida una persona experta antes de datos reales (`docs/privacidad/antes-de-datos-reales.md`, apartado 22).
