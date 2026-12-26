# Historias de usuario — Centro de Día: asistencia

Quién vino cada día a un Centro de Día, qué días se espera a cada persona (su **pauta**), las **ausencias programadas** y la **lista de seguimiento** de quien falta varios días seguidos (ADR [0019](../decisiones-arquitectura/0019-asistencia-centro-de-dia.md) y [0020](../decisiones-arquitectura/0020-tipo-de-servicio-de-la-unidad.md), puntos 12 a 17). Está apagada al principio. La usan Administración, Auxiliar, Enfermería y Medicina; no Dirección, Plataforma ni la familia.

## Cómo leer estas historias

Cada historia sigue el formato «Como…, quiero…, para…», con criterios de aceptación en lenguaje llano. Describen lo construido; el porqué de cada regla está en los ADR.

**Criterio común (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera: dice que no se ha podido cargar y no ofrece anotar ni cambiar. La regla completa está en `CLAUDE.md`, «Fallos de lectura».

**Criterio común (quién ve a quién):** Auxiliar, Enfermería y Medicina ven a las personas de sus unidades de Centro de Día y, si tienen personas asignadas, solo a esas. Administración, a las de todo el centro. Una persona suspendida o de baja no sale, y sobre ella no se anota nada: lo que ya tenía anotado lo corrige Administración (historia 10).

**Validado por CJ el 2026-12-19** (`confirmaciones-rapidas-cj`, 3.1 a 3.3): quién anota, los 7 días del Auxiliar, quién lleva la pauta y las ausencias, los 90 días de una ausencia y de un cambio de pauta, la nota de una línea, que Enfermería vea el motivo y los 3 días de la lista de seguimiento. **Sin validar:** los 80 caracteres de la nota y los 60 días que mira la lista de seguimiento.

## Historias de usuario

### 1. Activar y desactivar la asistencia

**Como** Administración, **quiero** activar la asistencia cuando mi centro esté preparado, **para** no recoger datos antes de haber informado.

- Solo Administración, en un centro con el servicio de Centro de Día y al menos una unidad de día activa.
- Activarla pide dos confirmaciones: que el centro ha informado a las personas, a sus representantes y a sus familias, y que ha revisado su evaluación de impacto y su registro de actividades (o ha dejado por escrito por qué no hacía falta).
- Desactivada no se anota ni se cambia nada, pero lo ya anotado se sigue pudiendo consultar.
- Si dos personas la cambian a la vez, la segunda recibe un aviso y no pisa a la primera.
- Se apaga sola al inactivar la última unidad de Centro de Día, avisando antes. Si Plataforma da de baja el servicio, queda solo la consulta de los días anotados.

### 2. Anotar quién ha venido

**Como** Auxiliar, Enfermería o Medicina, **quiero** anotar si cada persona ha venido, **para** que el centro lo sepa.

- «Vino» no lleva causa. «No vino» exige una: avisó la familia, no avisó u otro motivo. No hay hora de llegada, ni «tarde».
- Solo con «Otro motivo» cabe una nota, de una línea y 80 caracteres. La pantalla pide no escribir en ella enfermedades, diagnósticos, ingresos, nombres de otras personas ni lo que haya contado la familia sobre la salud.
- «Sin anotar» no es «no vino», y la pantalla lo dice. También dice que se espere al final del horario antes de marcar «No vino», y que queda registrado quién anota.
- El resultado sale en la fila de esa persona.
- Nunca se anota un día futuro, anterior al alta de la ficha ni en el que la persona no estaba en una unidad de Centro de Día.
- Administración lee la lista, pero no anota ni ve la nota. Solo corrige lo que no puede corregir nadie más (historia 10).

### 3. Corregir un día

**Como** Auxiliar, Enfermería o Medicina, **quiero** corregir lo anotado, **para** arreglar un error.

- El Auxiliar corrige hasta 7 días atrás; Enfermería y Medicina, sin ese tope.
- Vale lo último anotado y lo anterior se conserva. Guardar lo mismo otra vez no crea nada.
- Un día pasado lo ve y lo corrige quien tiene la unidad de Centro de Día en la que la persona estaba ese día. El día de un traslado cuenta para las dos unidades.

### 4. Fijar qué días se espera a cada persona

**Como** Administración o Enfermería, **quiero** fijar la pauta de cada persona, **para** que un día que no le toca no parezca una falta.

- Siete casillas, sin horas, con al menos un día. Sin pauta, se espera a la persona todos los días.
- La primera vale desde siempre. Un cambio vale desde el día elegido: hoy, uno futuro (hasta 90 días) o uno pasado, nunca anterior al de la pauta en vigor. La pantalla avisa de lo que supone una fecha pasada o futura, sin impedir guardar.
- Sustituir un cambio programado exige marcarlo a propósito.
- Un día que no toca se dice en la lista, y aun así se puede anotar.
- El Auxiliar ve la pauta en vigor y los próximos cambios; los demás, también el historial, con el día y el perfil de quien lo anotó.
- Tras un día completo fuera de una unidad de Centro de Día, la pauta anterior no vuelve a valer.

### 5. Registrar una ausencia por adelantado

**Como** Administración o Enfermería, **quiero** registrar que una persona no vendrá unos días, **para** que nadie tenga que marcarla cada día.

- Primer y último día (el último cuenta), 90 días como máximo, sin solaparse con otra de la misma persona, y un motivo de una lista: ingreso hospitalario, vacaciones u otro. Sin texto libre.
- El primer día no puede ser anterior a la entrada de la persona en el Centro de Día; pasar de una de sus unidades a otra no cuenta como entrada nueva. Si ya ha pasado, la pantalla avisa, sin impedir guardar.
- Esos días se leen «Ausencia programada». Si alguien anota ese día que vino o que no vino, manda lo anotado.
- El motivo solo lo ven Enfermería y Medicina. Administración lo elige y no lo vuelve a ver.
- Tras un día completo fuera de una unidad de Centro de Día, las ausencias anteriores dejan de contar.

### 6. Corregir una ausencia

**Como** Administración o Enfermería, **quiero** acortar o anular una ausencia, también si ya ha terminado, **para** que los días se lean bien.

- Acortar pide un último día anterior al que tenía; una ausencia de un solo día solo se puede anular.
- Las terminadas salen en un apartado plegado, solo para Administración y Enfermería. La pantalla advierte de que esos días pueden pasar a «sin anotar» y de que una ausencia anulada no se recupera.
- Cada ausencia dice a Administración y Enfermería qué día y con qué perfil se registró, y lo mismo de la última vez que se acortó, sin nombres. A Auxiliar y Medicina no se les entrega.
- Si dos personas la cambian a la vez, solo se guarda un cambio y la otra recibe un aviso.

### 7. Saber quién falta varios días seguidos

**Como** Administración, **quiero** una lista de quien lleva varios días sin venir, **para** decidir a quién llamar.

- Solo Administración. Sale quien lleva 3 o más días seguidos en que se le esperaba y está anotado como «No vino», hasta ayer, con la causa y el último día que vino, hoy incluido; si no consta ninguno, dice desde qué día se ha mirado. Nunca la nota ni el motivo de una ausencia.
- Un día que vino, una ausencia programada o un día sin anotar cortan la cuenta. Si lo que está sin anotar son los últimos días en que se la esperaba, la persona sale aparte y no como falta. Quien no tiene pauta sale, además, en su propio apartado.
- La cuenta empieza de cero tras un día completo fuera de una unidad de Centro de Día.
- Se calcula al abrirla y dice lo que no es: ni un aviso de seguridad ni un sustituto del contacto con la familia. No se imprime, no avisa a nadie y no tiene contador en el Inicio.

### 8. Cambiar de unidad

**Como** profesional de un Centro de Día, **quiero** que lo que hace falta para atender a una persona vaya con ella, **para** no perder su pauta ni sus ausencias.

- Entre dos unidades de Centro de Día, la pauta y las ausencias, también las terminadas, pasan a la unidad nueva y la anterior deja de verlas. Los días pasados los sigue viendo la unidad en la que estaba.
- Al pasar a la Residencia, la pauta y las ausencias dejan de verse. Lo ya anotado, y las ausencias que tenía, los puede corregir quien tiene la unidad de Centro de Día en la que estaba; quien solo tiene la de Residencia, no.

### 9. Saber quién ha hecho cada cosa

**Como** Administración, **quiero** que quede registrado quién anota, cambia y abre la lista de seguimiento, **para** poder responder a una reclamación.

- Cada línea de auditoría lleva quién, cuándo, la persona y su unidad. Nunca si vino, la causa, la nota, el motivo, las fechas ni la pauta.
- Abrir la lista de seguimiento se registra sin decir quién aparecía en ella.

### 10. Corregir lo de quien ya no asiste

**Como** Administración, **quiero** corregir lo ya anotado de una persona que está de baja o suspendida, o cuando mi centro ya no ofrece Centro de Día, **para** atender a quien pide que se corrija un dato suyo o arreglar un error del centro.

- Se entra desde la persona, con «Corregir asistencia»: en su ficha o en «Residentes dados de baja». El botón sale para cualquier persona si el centro tiene o tuvo Centro de Día: no dice quién asistió.
- Solo Administración, con alguna de las unidades de Centro de Día en las que estuvo la persona. A quien no la tiene se le dice lo mismo haya asistido o no.
- Se cambia un día **ya anotado** (vino, o no vino con su causa), se anula o se acorta una ausencia y se retira una restricción de entrega, con o sin borrar el nombre. No se añade nada: ni un día sin anotar, ni una pauta, ni una ausencia, ni una restricción.
- Funciona también con la asistencia o la restricción de entrega desactivadas.
- No se ven la nota de «Otro motivo» ni el motivo de una ausencia, ni se sabe si un día tenía nota. Un día corregido queda sin ella.
- Los nombres de las restricciones solo salen al pedirlos, y queda registrado. Al borrar uno, la pantalla dice que sigue en las copias de seguridad hasta que caducan.
- Cada corrección pide por qué: «Lo pide la persona o su representante» o «El centro ha detectado un error». Lo anterior se conserva.
- La auditoría registra quién abre la pantalla y cada corrección, con el porqué, y nunca lo que había ni lo que queda. Si no se puede registrar, ni se enseña ni se guarda nada.
- Si la persona sigue activa, sus días se corrigen en «Asistencia» (historia 3); aquí solo salen las ausencias de una etapa anterior y, si ya no está en una unidad de Centro de Día, las restricciones.
- Si la situación de la persona cambia con la pantalla abierta, o dos personas corrigen lo mismo a la vez, no se guarda y se avisa.

Decidido por Orlando el 2026-12-21 (ADR 0019, punto 12). CJ confirmó el 2026-12-26 que funciona así en la práctica (`tus-respuestas-diciembre-cj`, 4.1). **Sin validar:** la persona experta, antes de datos reales.

## Lo que queda abierto

El parte del día para la familia y su correo (sin decidir), las cifras para Dirección (esperan a que CJ fije la mínima) y lo que valida una persona experta antes de datos reales: ADR 0019, «Asuntos abiertos».
