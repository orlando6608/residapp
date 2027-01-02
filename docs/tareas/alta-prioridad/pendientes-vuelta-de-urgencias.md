# Vuelta de Urgencias en el mismo episodio

**Estado a 2027-01-02: entrega 1 construida (script `0147`, PR #830) y recorrida en Azure dev** con Teresa Gil (ficticia), de Los Olmos, de la caída al cierre con las dos cuentas: queda un episodio cerrado «Prueba manual: caída en el pasillo…» y su comunicación a la familia. La entrega 2 necesita su propio script y el visto bueno de Orlando. `dpo-residapp` lo leyó ese día: admisible con condiciones ([borrador](../../privacidad/vuelta-de-urgencias-lectura-dpo.md)). Las de construir (1 a 15) ya están recogidas aquí.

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

- Marca «Se hizo en el hospital», que se puede anular, con la fuente («Informe del hospital», «Llamada al hospital», «Otra») y la fecha, si se sabe. El estado sigue siendo «Realizada», así que las listas y los indicadores no cambian.
- «Registrar otro episodio por una nueva derivación» crea el enlace entre los dos. Cada uno enseña el otro, con sus indicaciones y pendientes abiertos, solo si el perfil ya puede verlo; si no, dice que hay otro episodio fuera de su ámbito. El enlace exige el mismo residente y centro. El informe nuevo no copia textos del episodio anterior.
- Un script propio.

## Lista 1: sitios que leen el estado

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

## Lista 2: pruebas que dan por hecho lo de antes

Leídas, sin ejecutar: **ninguna tendría que cambiar.** `ProtocoloUrgente_FueraDeAmbitoOConOtroPerfil_…` exige que la base de datos rechace salir del protocolo urgente a mano, y lo seguirá rechazando sin una vuelta guardada en la misma transacción. Las de las listas (`ProtocoloUrgenteMedico_CerradoTrasDerivar_…`, `Indicaciones_TrasDerivarAUrgenciasYCerrar_…`) cierran sin vuelta. `DerivacionSinCerrarDocumentacionTests` fija frases del aviso que no cambian. Si al construirlo alguna falla por su propio contenido, se pregunta antes de tocarla.

## Decidido por Orlando el 2027-01-02

- **Alcance:** dos entregas, con los recortes de la tabla de arriba.
- **Otro ingreso con el episodio abierto después de la vuelta:** lo cierra una persona antes de que Administración pueda registrarlo. Así se cumple `derivacion-urgencias.md` (toda derivación genera una actualización relevante y exige el intento de llamada).
- **Quién corrige o anula:** lo del punto 8.

**Falta contárselo a CJ:** lo que se ha hecho de forma más práctica (pendientes en vez de tareas, la marca de la prueba del hospital y la llamada en vez de un segundo texto a la familia).
