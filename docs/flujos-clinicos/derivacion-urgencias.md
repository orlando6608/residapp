# Derivación común a Urgencias

Enfermería y Medicina reutilizan un único módulo funcional para documentar la derivación de un residente a un servicio de urgencias externo, con un informe firmado y en PDF vinculado al evento que la originó.

## Alcance y exclusiones

Este fichero documenta solo el módulo de derivación en sí. No repite cómo se llega hasta aquí: ver [valoracion-escalado-enfermeria.md](valoracion-escalado-enfermeria.md) y [valoracion-conducta-medicina.md](valoracion-conducta-medicina.md) para el flujo completo del protocolo urgente que abre este módulo.

## Glosario mínimo

- **Informe de derivación**: documento que se genera al derivar a un residente a Urgencias, con la información clínica relevante.
- **Vista previa**: revisión obligatoria del informe antes de firmarlo.
- **Firma**: acción que fija el contenido del informe y genera el PDF definitivo.

## Flujo paso a paso

1. El punto de entrada es siempre el protocolo urgente activado desde el flujo de Enfermería o desde el flujo de Medicina; el módulo es idéntico para ambos perfiles.
2. Se genera una vista previa obligatoria del informe antes de poder firmarlo.
3. El profesional puede completar o editar el texto del informe; editarlo no altera los registros de origen (observación, valoración, constantes) de los que se nutre.
4. El profesional firma el informe.
5. Se genera un PDF firmado, vinculado de forma trazable al evento clínico que originó la derivación, y queda accesible desde el Historial del residente.

## Cuando el residente vuelve

Si el residente vuelve de Urgencias, se sigue en el mismo episodio (Orlando, 2026-12-21; CJ, 2026-12-30; scripts `0147` y `0149`):

1. Enfermería o Medicina, en un episodio que ya ven, registran la vuelta: la hora de llegada, qué hay del informe del hospital (con informe, sin informe, incompleto o ilegible, o sin nuevas indicaciones), un resumen en cuatro apartados («Qué hay que hacer y cuándo», «Cambios de tratamiento», «Controles y citas» y «Cuándo volver a consultar») y dónde está el original, que no se adjunta. Con informe hay que resumir al menos un apartado; la llegada se puede guardar aunque falte todo lo demás.
2. El episodio sale del protocolo urgente y vuelve a la valoración del perfil que lo llevaba, con la etiqueta «Ha vuelto de Urgencias». Desde ahí se indica, se sigue, se escala o se cierra como siempre. Si ya hubo un seguimiento, se retoma el mismo con un plan nuevo.
3. La valoración de la vuelta es breve y va aparte: cómo está respecto a su estado habitual, qué ha cambiado desde la derivación y qué vigilar en el próximo turno. La valoración anterior a la derivación se conserva y ya no se sigue escribiendo; su autor puede corregirla o rectificarla con un motivo, como cualquier otra.
4. Lo que falta por conseguir (por ejemplo, el informe) se anota como pendiente, con el perfil al que le toca (Enfermería o Medicina, nunca una persona) y para cuándo. Termina con «Conseguido» o «No se ha podido conseguir», que exige explicar por qué.
5. Si la vuelta la anota Enfermería en un episodio que lleva Medicina, queda «Pendiente de revisión por Medicina» hasta que Medicina escribe su valoración, da una indicación, inicia un seguimiento o cierra. Sale en el Inicio de los dos perfiles.
6. Las indicaciones de Medicina de antes de derivar siguen pendientes. Si consta que alguna se hizo en el hospital, Enfermería la marca como «Realizada en el hospital», con cómo consta (informe del hospital, llamada al hospital u otra) y el día, si se sabe. Si solo se lo han dicho y no está confirmado, no la marca: sigue pendiente. El resultado que falte es un pendiente aparte (CJ, 2026-12-30, 2.2).

**Otra urgencia después de la vuelta.** En un episodio cabe una sola derivación, así que se registra un evento nuevo desde el mismo episodio, sin cerrarlo (CJ, 2026-12-30, 2.4). Los dos quedan enlazados: en el nuevo se ve qué sigue pendiente en el anterior, y en el anterior, que hay otro. Nada pasa solo de uno a otro. A quien no puede ver el otro episodio se le dice únicamente que existe. Un evento registrado desde la ficha del residente nace sin enlace.

**Antes de que Medicina lo revise,** Enfermería puede empezar las curas y los controles de su competencia, si lo que pide el hospital está claro, encaja con cómo está el residente y el protocolo del centro lo permite. Ni el resumen ni la etiqueta autorizan a dar un fármaco. Si hay una contradicción, falta una orden o su situación ha cambiado, se consulta al profesional de guardia antes de actuar (CJ, 2026-12-30, 1.3).

**Correcciones y anulaciones.** Nada se borra. El registro de la vuelta lo corrige cualquier profesional de Enfermería o Medicina que vea el episodio; una valoración, solo su autor; un pendiente mal anotado se anula y se anota otro. Lo anotado en el residente equivocado se anula, también con el episodio cerrado: su texto deja de verse en toda la aplicación y solo queda que se anuló, con el perfil y la hora. Vale también para lo que ya se había anulado por otro motivo. La marca «Realizada en el hospital» la anula Enfermería, sin motivo: con el episodio abierto, la indicación vuelve a estar pendiente; cerrado, no se reabre y la indicación dice «Marca anulada: no consta que se hiciera». Si se anula la vuelta y nadie ha hecho nada después (una llamada a la familia o una indicación de antes que se cumple no cuentan), el episodio regresa al protocolo urgente; si ya se ha hecho algo, o ya se ha registrado otro evento desde él, se queda donde está y se puede volver a registrar.

## Contenido del informe

El informe de derivación reúne: identificación del residente y del centro, la ficha de antecedentes de salud (alergias e intolerancias a medicamentos, enfermedades e intervenciones y medicación habitual, cada una en su sección; si un apartado no está rellenado, el informe dice que está pendiente y que eso no equivale a «sin alergias», «sin enfermedades» ni «no toma medicación»; la medicación va como copia informativa de la receta o de la hoja de tratamiento oficial del centro), el basal relevante, la puntuación de Barthel, cognición y comunicación documentadas, el motivo y la observación de origen, las valoraciones registradas, las constantes, la oxigenoterapia si procede, las actuaciones realizadas, la evolución, y el profesional firmante. El profesional escribe el motivo de la derivación (qué ha sucedido y por qué se deriva), obligatorio, y, opcionales, información adicional para Urgencias y un apartado «Comunicaciones» propio del informe, para anotar los contactos de esa derivación (por ejemplo, «Contacto telefónico con SEM a las 18 h. Avisamos a la familia del traslado a Urgencias»).

## Reglas de negocio

- El informe nunca incluye la escala CFS: esta escala fue retirada por completo del producto y no existe como campo, puntuación, resumen ni contenido de informe.
- Los servicios contactados y las horas de contacto se conservan en la trazabilidad interna del sistema, pero no se añaden de forma automática al informe que se entrega externamente. Solo viaja con el informe lo que el profesional escribe en el apartado «Comunicaciones» (decisión de CJ, 2026-10-06); ese apartado no se rellena solo con los contactos del protocolo ni con el campo «Comunicaciones» de la valoración.
- El comportamiento del módulo es idéntico se active desde Enfermería o desde Medicina: mismas pantallas, mismo contenido, misma vista previa obligatoria.
- Toda derivación genera una actualización relevante para la familia y exige documentar el intento de llamada al contacto familiar designado, sin que esa documentación retrase la atención al residente.
- Mientras la derivación está sin terminar no se puede suspender al residente por ingreso hospitalario: primero se cierra el episodio (CJ, 2026-12-17). Se aplica a todo episodio abierto con protocolo urgente activo, de Enfermería o de Medicina, aunque todavía no tenga informe, y también al que sigue abierto después de la vuelta (Orlando, 2027-01-02). La pantalla del protocolo se lo recuerda a quien tiene que cerrarlo.
- Firmar el informe no cierra el episodio: sigue en protocolo urgente hasta que se registra la vuelta del residente o lo cierra el perfil que lo lleva. Si pasan más de 24 horas desde la firma sin cerrarlo, su Inicio (de Enfermería o de Medicina) lo avisa, con un enlace al protocolo. Nada se cierra solo, porque el cierre exige preparar la actualización relevante y documentar el intento de llamada (CJ, 2026-12-19; decidido por Orlando el 2026-12-20).
- Al cerrar el episodio, las indicaciones de Medicina que quedaron sin cumplir salen de las listas de Enfermería y Medicina y quedan solo dentro del episodio, como en un fallecimiento (CJ, 2026-12-19). Mientras sigue abierto, siguen en las listas. Con la vuelta registrada no salen: se cumplen como siempre y, sin cumplir, frenan el cierre.
- Con un pendiente de la vuelta sin resolver, el episodio no se cierra.
- Después de la vuelta, Enfermería y Medicina pueden anotar llamadas a la familia sin esperar al cierre. El texto escrito para la familia se prepara al cerrar, uno por episodio.
- Solo cabe un protocolo urgente, y por tanto una derivación, por episodio. Si después de la vuelta hace falta derivar otra vez, se registra un episodio nuevo, sin necesidad de cerrar el anterior (CJ, 2026-12-30, 2.4). Si se registra desde el primero, los dos quedan enlazados.

## Trazabilidad

| Paso del flujo | Requisitos PRD | Pantalla de referencia |
| --- | --- | --- |
| Punto de entrada desde protocolo urgente | `DER-01` | ENF-11 (Enfermería), MED-13 (Medicina) |
| Vista previa y edición del texto | `DER-02` | ENF-12, MED-14 |
| Contenido del informe | `DER-03` | ENF-12, MED-14 |
| Trazabilidad interna de contactos y horas; apartado «Comunicaciones» escrito por el profesional | `DER-04` | ENF-12, MED-14 |
| Firma y PDF vinculado al evento | `DER-05` | ENF-12, MED-14 |
| Actualización relevante e intento de llamada | `DER-06` | ENF-14, MED-16 |
| Vuelta de Urgencias en el mismo episodio | Decisión de Orlando (2026-12-21) y respuestas de CJ (2026-12-30) | Sin wireframe; detalle del episodio y «Registrar la vuelta de Urgencias» |

## Nota de procedencia

Este flujo consolida los requisitos `DER-01` a `DER-06` del PRD v0.5 y las pantallas de derivación de los wireframes funcionales de Enfermería v0.3 (ENF-11, ENF-12) y Medicina v0.3 (MED-13, MED-14), documentados durante la fase de diseño del producto previa a la migración hacia el monolito ASP.NET Core / SQL Server.
