# Vuelta de Urgencias en el mismo episodio

**Estado a 2027-01-02: entrega 1 construida (script `0147`, PR #830) y recorrida en Azure dev** con Teresa Gil (ficticia), de Los Olmos, de la caída al cierre con las dos cuentas: queda un episodio cerrado «Prueba manual: caída en el pasillo…» y su comunicación a la familia. El recuadro «Antes de que Medicina lo revise» que seguía saliendo después de la revisión se corrigió el mismo día (PR #831, comprobado en dev; queda un episodio «Prueba manual: segunda vuelta…»). **Entrega 2 construida** (script `0149`, visto bueno de Orlando del 2027-01-02, PR #833) **y recorrida en Azure dev** el mismo día con la misma residente y las dos cuentas, sin errores de consola: quedan dos episodios cerrados y enlazados, «Prueba manual: hemorragia nasal…» y «Prueba manual: mareo al levantarse…», y la comunicación a la familia del primero. **Falta:** que CJ conteste la 3.1 y la 3.2, y que una persona experta valide la lectura del DPO antes de datos reales. `dpo-residapp` lo leyó ese día: admisible con condiciones ([borrador](../../privacidad/vuelta-de-urgencias-lectura-dpo.md)). Las de construir (1 a 15) ya están recogidas aquí.

Orlando decidió el 2026-12-21 que, si el residente vuelve de Urgencias, se siga en el mismo episodio. CJ contestó el 2026-12-30 las siete preguntas de [`vuelta-de-urgencias-cj`](../../pendientes-cj/vuelta-de-urgencias-cj.html). El 2027-01-02 Orlando pidió valorar si lo que pide CJ es excesivo para esta etapa: lo que tenga fundamento se hace como él propone; lo demás, de la forma más práctica.

## Qué se ha contrastado

- **Ministerio de Sanidad (2019), [Recomendaciones de prácticas seguras en la conciliación de la medicación al alta](https://seguridaddelpaciente.sanidad.gob.es/informacion/publicaciones/2019/docs/Practicas-seguras-conciliacion-4-11-2019.pdf)**, puntos 2.4.1, 2.10 y 2.11: el informe separa la medicación nueva, la que sigue, la que cambia y la que se retira, el seguimiento necesario y un contacto. En un centro sociosanitario concilia la medicación **el médico responsable**, y también después de una atención en Urgencias, no solo tras un ingreso.
- **INTERACT, [Hospital to Post-Acute Care Data List](https://www.in.gov/dA/a41f768839/INTERACT_Hospital_to_Post-Acute_Care_Transfer_Data_List.pdf?language_id=1)** (Estados Unidos): lo prioritario de las siguientes 24 horas, las pruebas con resultado pendiente, las revisiones y citas, la última dosis (en los analgésicos) y los teléfonos de contacto. Es una referencia: **su formulario no se copia**, porque no permite incorporarlo a un programa sin permiso.
- **SEGG, [coordinación con el medio residencial](https://www.segg.es/media/descargas/geriatria-coordinacion-medio-residencial.pdf):** cuenta la gestión de resultados de pruebas hospitalarias y el apoyo en la conciliación entre lo que se coordina con el hospital.
- **Sin fuente directa:** una valoración breve al volver, comparada con el estado habitual. Es criterio de CJ. Tampoco se ha encontrado cómo lo hacen otros programas para residencias.

## Qué se hace con cada respuesta

| | Valoración | Qué se construye |
|---|---|---|
| 1.1 Quién la registra | Con fundamento | Como pide CJ: Enfermería o Medicina, con la hora de llegada, la de anotación y quién. El episodio sigue a cargo de quien lo llevaba |
| 1.2 Resumen del informe | Con fundamento | Como pide CJ: cuatro apartados y los casos sin informe, incompleto o ilegible y sin nuevas indicaciones. **Más práctico:** en vez de un gestor de tareas, un «pendiente» por cada dato que falta, con perfil responsable y plazo |
| 1.3 Qué empieza Enfermería | Con fundamento (2.10 y 2.11) | Como pide CJ: lo explica la pantalla. La aplicación no autoriza a dar medicación |
| 2.1 Valoración aparte | Criterio de CJ, poco coste | Como pide CJ: breve, aparte y sin tocar la anterior |
| 2.2 Prueba hecha en el hospital | Con fundamento, pero con demasiados estados | **Más práctico:** una marca «Se hizo en el hospital» al registrarla como realizada, con fuente y fecha. Sin confirmar, la indicación sigue pendiente, como hoy. El resultado que falta es otro «pendiente» |
| 2.3 Texto a la familia al volver | Avisar es lo habitual; un segundo texto escrito, excesivo ahora | **Más práctico:** poder anotar la llamada después de la vuelta (hoy no se puede) y un recordatorio. El texto escrito, al cerrar, como hoy. Un segundo texto obligaría a cambiar el Portal Familiar: solo admite uno por episodio (`UX_cf_evento`) y se publica solo a su hora |
| 2.4 Otra derivación | Con fundamento | Como pide CJ: episodio nuevo desde el anterior, enlazados en los dos sentidos y sin cerrar el primero. Nada pasa de uno a otro solo |

CJ matiza en la 1.3 lo que contestó el 2026-12-19 sobre la pauta «sin validar»: hay que llevarlo a `docs/producto/modulo-medicacion-analisis.md`. La administración de medicación sigue fuera de alcance (`docs/producto/alcance.md`).

## Entrega 1: registrar la vuelta

1. **Botón «Registrar la vuelta de Urgencias»** en el protocolo urgente con el informe firmado y en el detalle del episodio. Lo usan Enfermería y Medicina en los episodios que ya ven. Medicina no ve los que Enfermería no le ha escalado, y eso no cambia: esos los registra Enfermería.
2. **Qué se anota:** la hora de llegada (ni futura ni anterior a la firma del informe) y una opción sobre el informe: «Con informe», «Sin informe», «Informe incompleto o ilegible» o «Sin nuevas indicaciones».
   - **Resumen, en cuatro apartados:** «Qué hay que hacer y cuándo», «Cambios de tratamiento», «Controles y citas» y «Cuándo volver a consultar», de 2.000 caracteres cada uno, como los demás textos clínicos. Con informe hace falta al menos uno.
   - «Dónde está el informe original» (200 caracteres). El informe no se adjunta.
   - La llegada se puede guardar aunque falte todo lo demás.
   - **Ayuda visible junto a cada texto** (también en la valoración y los pendientes): resumir con palabras propias, sin copiar el informe; solo lo observado o lo que dice el informe; sin nombres de familiares, profesionales ni otros residentes. En «Dónde está el informe original», el lugar o el programa, sin nombres, claves ni enlaces. Sin dictado ni IA en estos campos.
3. **Valoración de la vuelta:** «Cómo está respecto a su estado habitual», «Qué ha cambiado desde la derivación» y «Qué vigilar en el próximo turno». De 1.000 caracteres cada uno. Se escribe al registrar la vuelta o después, con su autor y su hora. Puede haber varias, por ejemplo una de Enfermería y otra de Medicina. La valoración anterior a la vuelta se sigue viendo y ya no se puede sobrescribir.
4. **Pendientes:** qué falta (500 caracteres), a qué perfil le toca y para cuándo. Se resuelven con «Conseguido» o «No se ha podido conseguir» y una nota (500 caracteres). En un episodio que Medicina no ve, no se ofrece su perfil: la pantalla dice que antes hay que escalarlo. Con alguno abierto, el episodio no se cierra, igual que con una indicación sin cumplir. Si el residente fallece, el episodio se cierra solo y el pendiente queda como «Sin resolver al cerrar».
5. **Qué pasa con el episodio:** sale del protocolo urgente y vuelve a la valoración del perfil que lo llevaba, con la etiqueta «Ha vuelto de Urgencias». Desde ahí, lo que ya existe: indicaciones, seguimiento, escalado y cierre. Si ya hubo un seguimiento, se retoma con fecha nueva, porque solo cabe uno por episodio.
6. **Avisos en el Inicio:**
   - Medicina: en los episodios que lleva ella, las vueltas que registró Enfermería y Medicina no ha revisado. El aviso se quita cuando Medicina escribe su valoración, da una indicación, inicia un seguimiento o cierra.
   - Enfermería: las mismas, como «Pendiente de revisión por Medicina».
   - Los dos: los pendientes de su perfil, con los vencidos primero. Solo el residente, el plazo y el enlace: el texto se lee dentro del episodio.
   - Todo aviso dice si no se ha podido leer. No hay correos ni avisos en el móvil.
7. **Familia:** después de la vuelta, los dos perfiles pueden anotar llamadas. El cierre sigue exigiendo la actualización relevante y una llamada.
8. **Correcciones y anulaciones.** Nada se borra ni se cambia: se añade otra fila, y la pantalla calcula cuál vale. Alcanzan al registro de la vuelta, a las valoraciones y a los pendientes.
   - **Dato mal anotado:** se corrige mientras el episodio siga abierto. Lo anterior se sigue viendo, marcado «Sustituido».
   - **Residente equivocado:** se anula, también con el episodio cerrado. El texto deja de verse en toda la aplicación, incluida la consulta justificada de Dirección, y solo queda «Anotación anulada: residente equivocado», con el perfil y la hora. La consulta ni siquiera lo lee. También se puede marcar así, una vez, lo que ya se había anulado por otro motivo («Era de otro residente»): el episodio no se mueve. La confirmación recuerda que las indicaciones ya dadas no se anulan solas y que hay que avisar a quien lleve la protección de datos en el centro.
   - **Todavía no había vuelto:** se anula el registro de la vuelta.
   - **El estado del episodio:** si se anula la vuelta (por cualquiera de los dos motivos) y nadie ha hecho nada después, el episodio regresa al protocolo urgente. Así siguen valiendo el aviso de las 24 horas y el freno a la suspensión. No cuentan como «hacer algo» una llamada a la familia ni registrar que se cumplió una indicación de antes. Si ya se hizo algo, se queda donde está y vuelve a ofrecer «Registrar la vuelta de Urgencias». Anular con el episodio cerrado no lo reabre.
   - **Quién puede** (Orlando, 2027-01-02): el dato mal anotado de una valoración, solo su autor; el registro de la vuelta y los pendientes, cualquier profesional de Enfermería o Medicina que vea el episodio; y la anulación por residente equivocado, también cualquiera de ellos.
9. **Después de la vuelta no se ofrece «Activar protocolo urgente»** (solo cabe uno por episodio), sino un botón para registrar un episodio nuevo.

### Base de datos (script `0147`)

| Tabla | Cuelga de | Contenido |
|---|---|---|
| `vueltas_urgencias` | `informes_derivacion` | Acción (registro, corrección o anulación), llegada, código del informe, cuatro apartados, dónde está el original y motivo |
| `vueltas_urgencias_valoraciones` | `informes_derivacion` | Acción, tres textos y motivo |
| `vueltas_urgencias_pendientes` | `informes_derivacion` | Qué falta, perfil (solo Enfermería o Medicina), fecha y hora previstas |
| `vueltas_urgencias_pendientes_resueltos` | el pendiente | Resultado («Conseguido», «No se ha podido conseguir» o «Anulado») y nota. Una por pendiente; si se anuló por otro motivo, admite después otra anulación, por residente equivocado |

- Todas llevan `evento_id`, `residente_id` y `centro_id`, con clave ajena compuesta al episodio, y cuenta, perfil y hora del servidor. Los topes de longitud están también en la base. Una fila de anulación no lleva texto.
- Solo se añaden: disparador contra cambios y borrados, seguridad por centro y guarda de residente suspendido. `GRANT INSERT` y `DENY` del resto en el propio script, como en `0145`.
- Una fila de auditoría por cada escritura, en la misma transacción y sin texto.
- `TR_ea_transition_guard` admite cuatro pasos nuevos: del protocolo urgente a la valoración (Enfermería y Medicina) y la vuelta atrás por anulación. Solo con su fila guardada en la misma transacción.
- No se migra ningún dato.

## Entrega 2: prueba del hospital y episodio enlazado

Construida el 2027-01-02 con el script `0149`, con el visto bueno de Orlando. `dpo-residapp` lo leyó antes: admisible con condiciones ([borrador](../../privacidad/vuelta-de-urgencias-lectura-dpo.md), apartado 11, condiciones 20 a 28). Ya están recogidas aquí.

### «Realizada en el hospital» (CJ, 2.2)

1. **Dónde:** en «Indicaciones» de Enfermería, junto a «Registrar como realizada», un enlace **«Se hizo en el hospital»**. Solo sale si el episodio tiene una vuelta vigente y la indicación es anterior a la firma del informe de derivación. Como hoy, antes hay que confirmar la lectura, y solo lo registra Enfermería.
2. **Qué se anota:** la fuente («Informe del hospital», «Llamada al hospital» u «Otra», sin texto libre) y la fecha de la prueba, si se sabe: no anterior al día de la derivación ni posterior al día de la llegada.
3. **La pantalla dice** que solo se marque si consta que es la misma prueba que pidió Medicina. Si solo se lo han dicho y no está confirmado, no se marca: la indicación sigue pendiente. Eso sustituye al estado «Pendiente de confirmar» que propone CJ.
4. **El resultado es otra cosa:** una casilla «Falta el resultado» lleva, al guardar, a «Anotar un pendiente» (entrega 1), con su perfil y su plazo.
5. **Qué se ve:** la indicación pasa a «Realizada en el hospital», con la fuente, la fecha, el perfil y la hora, en todas las pantallas donde hoy dice «Realizada» y en la línea temporal. Por dentro el estado sigue siendo `REALIZADA`: las listas, el freno al cierre, los plazos de Calidad y los indicadores de Dirección no cambian.
6. **Si se marcó por error,** cualquier Enfermería que vea el episodio lo anula, sin motivo que elegir. Queda constancia de la marca y de la anulación.
   - **Con el episodio abierto,** la indicación **vuelve a estar pendiente** («Leída»), para que nadie la dé por hecha.
   - **Con el episodio cerrado,** no se reabre nada: la indicación deja de decir «Realizada en el hospital» y dice «Marca anulada: no consta que se hiciera».
   - Si después se registra como realizada en el centro, se ve eso. Solo vuelve a estar pendiente lo que se dio por hecho con una marca.
7. **Si se anula la vuelta:** la casilla que ya anula sus valoraciones y pendientes incluye también estas marcas, con el mismo efecto según esté el episodio abierto o cerrado. Como la vuelta la puede anular Medicina, ese es el único caso en que una marca la anula ese perfil. La pantalla avisa si hay marcas. Si no se usa, la marca cuenta como algo hecho después y el episodio se queda donde está.
8. **El servidor y la base comprueban** el perfil, la vuelta vigente, que la indicación sea anterior a la firma, la fuente y la fecha.
9. **Si se corrige la llegada** (o se registra otra vuelta tras anular la primera) y queda una indicación marcada con un día posterior, no se guarda y lo dice: hay que revisar la fecha o anular antes esa marca. Si no, constaría una prueba del hospital hecha después de volver.

### Episodio enlazado por otra derivación (CJ, 2.4)

1. **Desde dónde:** el botón que ya existe, «¿Otra urgencia? Registrar un evento nuevo» (decisión de Enfermería y conducta médica), y también en la tarjeta de la vuelta del detalle. Desde ahí, el episodio nuevo nace enlazado con el anterior. No hace falta cerrar el primero. Si se registra desde la ficha del residente, como hoy, nace sin enlace.
2. **Al registrarlo,** la pantalla dice de qué episodio viene y cuándo volvió. El servidor comprueba que el perfil ve ese episodio, que es del mismo residente y centro y que tiene una vuelta vigente. Si mientras tanto se anuló la vuelta, no se guarda, lo dice y lo escrito sigue en la pantalla, ya sin enlace: si se guarda otra vez, el evento se registra suelto.
3. **En el episodio nuevo,** la tarjeta «Registrado desde el episodio del…», que no habla de otra derivación hasta que se firme el informe: cuándo se derivó, cuándo volvió, su estado, las indicaciones sin cumplir y los pendientes abiertos, con el enlace para ir a él. Dice que nada pasa solo de uno a otro y que hay que revisar qué sigue haciendo falta. Se enseña el texto y no solo el número de cosas pendientes, como sugería `dpo-residapp`, porque CJ pide ver «lo que sigue pendiente» y quien lo lee ya tiene acceso a ese episodio.
4. **En el anterior,** la tarjeta «Episodio nuevo»: cuándo se registró, su estado, el motivo de la nueva derivación si ya se firmó, y el enlace.
5. **Solo se enseña si el perfil ya puede ver el otro episodio,** con la misma regla de las bandejas. Si no, dice «Hay otro episodio enlazado que tu perfil no puede ver», sin fecha, estado, número de pendientes ni enlace. Si no se ha podido leer, lo dice. En las listas de Dirección no se añade nada.
6. **Un episodio nuevo tiene un solo anterior;** uno anterior puede tener varios nuevos. Si el anterior se cierra mientras se escribe el nuevo, se enlazan igual, y la tarjeta no enseña lo que quedó sin resolver como si siguiera pendiente. El enlace no se cambia ni se borra. El informe de derivación nuevo no copia textos del anterior.
7. **Si se anula la vuelta** de un episodio que ya tiene otro enlazado, el anterior no regresa al protocolo urgente: ya se ha hecho algo después.

### Base de datos (script `0149`)

| Tabla o regla | Contenido |
|---|---|
| `indicaciones_hospital` (nueva) | Cuelga de la indicación: `numero`, acción (registro o anulación), fuente, fecha de la prueba, perfil, cuenta y hora del servidor. Una anulación no lleva fuente ni fecha |
| `episodios_enlazados` (nueva) | Episodio nuevo (único) y episodio anterior, con el mismo residente y centro en las dos claves ajenas; perfil, cuenta y hora |
| `indicaciones_medicas` | Un índice único más, para la clave ajena compuesta. Ninguna columna nueva ni datos que mover |
| `TR_im_guard` | Un paso nuevo: de `REALIZADA` a `LEIDA`, solo con la anulación de la marca guardada en la misma transacción, si lo que la dio por hecha fue esa marca y con el episodio abierto |

Las dos tablas, como las del `0147`: solo se añade, disparador contra cambios y borrados, seguridad por centro, guarda de residente suspendido, `GRANT INSERT` y `DENY` del resto. Una fila de auditoría sin texto por escritura, con códigos nuevos en `ClinicalTraceability`.

### Lista 1 de la entrega 2: sitios que leen estos datos

| Sitio | Qué cambia |
|---|---|
| `SqlEmergencyReturnRepository` | Registrar y anular la marca |
| `QueryIndicationsAsync` | Lee la marca vigente: de ahí salen las cinco vistas con la etiqueta «Realizada» (`Indicaciones` de los dos perfiles, `Cerrar` de los dos, `Escalado` y `_ParteMedicaResumen`) y el historial |
| Línea temporal | La marca, su anulación y el enlace. La resolución normal no se repite si hay marca |
| `ClinicalEventCloser`, `ListEventsReadyToClose`, `ProcessMilestoneQueries`, `SqlSupervisionDirectory`, `ReturnPendingMedicalReview` | Sin cambios: leen el estado, que sigue siendo `REALIZADA` o vuelve a `LEIDA` |
| `SqlEmergencyReturnRepository.VoidAsync` | Las marcas y el enlace, según los puntos 7 de arriba |
| `SqlClinicalEventRepository.RegisterAsync` y `RegistrarEvento` de los dos perfiles | El episodio anterior, en la misma transacción |
| `FindLinkedEventsAsync` (detalle) | El episodio enlazado, con la regla de ámbito de quien lo pide. Es una lectura aparte de `FindAsync`, para poder decir que no se ha podido leer sin perder el detalle |
| Consulta justificada de Dirección e historial tras un traslado | Salen por la línea temporal, con la auditoría que ya tienen |
| Informe de derivación y su PDF, Portal Familiar, Administración | Nada |
| Documentos | Los de la entrega 1, más `expurgo-y-supresion.md` y `procedimiento-derechos-borrador.md` |

### Lista 2 de la entrega 2: pruebas que dan por hecho lo de antes

**Ninguna ha cambiado lo que comprueba.** Solo se ha tocado cómo construyen `RegisterClinicalEvent` dos ficheros de pruebas, que ahora recibe también el directorio de eventos. `LaBaseDeDatos_RechazaSaltosDeEstadoYBorrados_DelCicloMedico` exige que la base rechace los saltos de estado de una indicación, y el paso nuevo solo vale con su anulación en la misma transacción.

## Lista 1 (entrega 1): sitios que leen el estado

| Sitio | Qué cambia |
|---|---|
| `TR_ea_transition_guard` | Los cuatro pasos nuevos |
| `ReferralWriter.RecordCallAttemptAsync` | Admite la llamada después de la vuelta |
| `SqlMedicalAssessmentRepository` y `SqlNursingAssessmentRepository` (`SaveAsync`) | No sobrescriben una valoración anterior a la vuelta. Si Enfermería escala después, Medicina sí empieza la suya |
| `StartFollowUpAsync` (los dos perfiles) | Retoma el seguimiento si ya lo hubo |
| `UrgentProtocolWriter.ActivateAsync` | Con una vuelta registrada, lo dice en vez de fallar por `UX_pu_evento` |
| `ClinicalEventCloser` | Frena el cierre con pendientes abiertos. La llamada y la actualización relevante no cambian |
| `ListIndicationsAsync` y `ClosedAfterReferral` | La regla de quitar las indicaciones de las listas al cerrar tras derivar solo vale sin una vuelta vigente. Además, la lista de Medicina incluye los episodios que han vuelto a valoración médica: sin eso, las indicaciones de antes de derivar desaparecían |
| Suspensión (`SqlResidentStatusRepository`, `SqlResidentStatusDirectory`, `0142`) | No se suspende con un episodio abierto que tenga informe de derivación, tampoco después de la vuelta |
| `ListUrgentProtocolsAsync`, aviso de las 24 horas | La consulta no cambia, porque el estado ya no es de protocolo. El texto recuerda que se puede registrar la vuelta |
| `SqlSupervisionDirectory`, «Derivaciones a Urgencias» de Dirección | Enseña la fecha de la vuelta, sin texto |
| Cierre excepcional de Dirección y cierre por baja | Sin cambios: ya excluyen cualquier episodio con informe de derivación |
| `ProcessMilestoneQueries` (plazos de Calidad) | Sin cambios. La hora de la vuelta no mide la rapidez de nadie |
| Línea temporal, `ClinicalTraceability`, `TrazabilidadModels` | Entradas, códigos y etiquetas nuevos |
| Consulta justificada de Dirección (`ReadDirectionBaseline`), historial tras un traslado (`0077`) y episodios cerrados | Enseñan los textos vigentes, con la auditoría que ya tienen. Lo anulado por residente equivocado, nunca |
| Informe de derivación y su PDF, Portal Familiar | Sin cambios: nada de la vuelta llega ahí |
| Pantallas | `_ProtocoloUrgente`, `DetalleCambio`, `Escalado`, `Decision`, `Conducta`, `Valoracion`, `Cerrar` y el Inicio de los dos perfiles; `Derivaciones` y `Episodio` de Dirección |
| Documentos | `derivacion-urgencias.md`, `valoracion-escalado-enfermeria.md`, `valoracion-conducta-medicina.md`, historias de usuario, Manual, Flujo de trabajo, fichas de la Guía y guías de CJ. En privacidad, `expurgo-y-supresion.md`, `procedimiento-derechos-borrador.md`, `antes-de-datos-reales.md` y `politica-privacidad-portal.md`, y la página `Home/Privacy.cshtml` |

## Lista 2 (entrega 1): pruebas que dan por hecho lo de antes

Leídas, sin ejecutar: **ninguna tendría que cambiar.** `ProtocoloUrgente_FueraDeAmbitoOConOtroPerfil_…` exige que la base de datos rechace salir del protocolo urgente a mano, y lo seguirá rechazando sin una vuelta guardada en la misma transacción. Las de las listas (`ProtocoloUrgenteMedico_CerradoTrasDerivar_…`, `Indicaciones_TrasDerivarAUrgenciasYCerrar_…`) cierran sin vuelta. `DerivacionSinCerrarDocumentacionTests` fija frases del aviso que no cambian. Si al construirlo alguna falla por su propio contenido, se pregunta antes de tocarla.

## Decidido por Orlando el 2027-01-02

- **Alcance:** dos entregas, con los recortes de la tabla de arriba.
- **Otro ingreso con el episodio abierto después de la vuelta:** lo cierra una persona antes de que Administración pueda registrarlo. Así se cumple `derivacion-urgencias.md` (toda derivación genera una actualización relevante y exige el intento de llamada).
- **Quién corrige o anula:** lo del punto 8.

**Falta que CJ conteste** la 3.1 y la 3.2 de su documento: si le vale lo que se ha hecho de forma más práctica (pendientes en vez de tareas, la llamada en vez de un segundo texto a la familia y una sola marca, que pone Enfermería, para la prueba del hospital).
