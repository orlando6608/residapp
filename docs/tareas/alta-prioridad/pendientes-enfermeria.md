# Pendientes del vertical Enfermería

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

Estado al 2026-09-29 (tras la historia 6 completa). Historias de referencia: [`docs/historias-usuarios/enfermeria.md`](../../historias-usuarios/enfermeria.md).
Flujos: [`valoracion-escalado-enfermeria.md`](../../flujos-clinicos/valoracion-escalado-enfermeria.md),
[`gestion-basal-barthel.md`](../../flujos-clinicos/gestion-basal-barthel.md),
[`derivacion-urgencias.md`](../../flujos-clinicos/derivacion-urgencias.md).

## Hecho

- **Foto de identificación del residente (2026-10-20, script `0059`; estudio de mercado, R2)**: la foto (o las iniciales) sale en las listas y fichas de
  Enfermería, Medicina y Auxiliar (también en el registro cotidiano), junto a la ubicación, que ahora dice «Sin habitación asignada» si no la tiene. Enfermería la
  pone, cambia o quita desde la ficha del residente, con el consentimiento marcado, y desde el 2026-10-21 la encuadra (mover y acercar) antes de guardarla;
  Medicina y Auxiliar solo la ven. Detalle en `pendientes-administracion.md`;
  desde el 2026-10-25 (script `0071`, respuestas de CJ) solo con el permiso «Poner, cambiar y quitar la foto del residente» que da Administración, con quién
  firmó el consentimiento y cuándo, y con «No quiere foto» (`docs/pendientes-cj/archivados/foto-residente-confirmaciones-cj.html`).
- **Historia 1 (bandejas)**: bandeja prioritaria y bandeja de ordinarios
  (`EnfermeriaController/Prioritarios`, `/Ordinarios`) con los cambios que registra Auxiliar y los eventos
  propios de Enfermería, compartidas por unidad, ordenadas de más antiguo a más reciente y con su estado
  real; detalle del evento con la observación original, la temperatura y el basal vigente resumido
  (`/DetalleCambio`).
- **Historia 2 (valorar un evento)** — 2026-09-28: "Empezar valoración" (`/EmpezarValoracion`) registra
  profesional y hora sin crear propiedad; formulario de valoración con hallazgos, valoración, actuaciones,
  comunicaciones, resultado y constantes opcionales (`/Valoracion`, "guardar borrador"). Concurrencia
  optimista por revisión del evento: con una versión desactualizada se exige recargar y no se sobrescribe
  el trabajo ajeno. Script `0007_enfermeria_valoracion`: tabla común `eventos_asistenciales` (ciclo de vida
  de cualquier evento, con el mismo id que su origen) y `valoraciones_enfermeria`.
- **Historia 3 (cerrar y decidir la comunicación familiar)** — 2026-09-28: "Pasar a decisión asistencial"
  desde el detalle con la valoración guardada (`/Decision`, las cuatro salidas; solo cerrar está activa) y
  cierre (`/Cerrar`) con resumen de la valoración y decisión explícita "No comunicar" / "Preparar
  comunicación" (tipo ordinaria o relevante y texto). El cierre exige una valoración guardada, es
  idempotente (`CLINICAL_EVENT_CLOSE` en `operaciones_idempotencia`) y con concurrencia optimista; el
  evento pasa a CERRADO, sale de las bandejas y la valoración queda CERRADA e inmutable. La comunicación
  preparada se guarda en `comunicaciones_familiares` como PENDIENTE_APROBACION y se lista en
  `/Comunicaciones` (tarjeta del inicio). Cada guardado de la valoración deja además una versión inmutable
  en `valoraciones_enfermeria_versiones`. Script `0009_enfermeria_cierre_evento`. Desde `0013` el cierre es
  común con Medicina (`ClinicalEventCloser`) y el formulario de comunicación es el parcial
  `Shared/_ComunicacionFamiliarFormulario`; un evento escalado no lo cierra Enfermería, sino Medicina.
- **Historia 4 (seguimiento y transferencia)** — 2026-09-28: "Iniciar seguimiento" desde la decisión
  asistencial (`/IniciarSeguimiento`, fecha prevista y/o criterio e indicaciones de continuidad); el
  evento pasa a EN_SEGUIMIENTO, sale de ordinarios y prioritarios y entra en la bandeja `/Seguimientos`
  (tarjeta del inicio con contador y vencidos). En `/Seguimiento`: registrar actuaciones, reprogramar con
  justificación, transferir al equipo o turno entrante con nota y confirmar la recepción, cada acción con
  su autoría. Un seguimiento vencido sigue abierto y visible. "Resolver" vuelve a `/Decision`, desde donde
  se cierra (la valoración sigue en borrador durante el seguimiento y se cierra al cerrar el evento).
  Tablas de solo inserción `seguimientos` y `seguimiento_acciones`; script `0010_enfermeria_seguimiento`.
- **Historia 5 (escalado a Medicina)** — 2026-09-28: "Escalar a Medicina" desde la decisión asistencial
  (con la valoración guardada o al resolver un seguimiento) en `/Escalar`, que muestra la información
  reunida (parcial `Shared/_InformacionReunida`) y exige el motivo. El evento pasa a ESCALADO_MEDICINA, sale
  de las bandejas de Enfermería y la valoración queda CERRADA. Tabla de solo inserción `escalados_medicina`;
  script `0011_enfermeria_escalado_medicina`. Del lado de Medicina se construyó solo su historia 1 en
  lectura (`MedicinaController`: inicio, bandeja `/Medicina/Escalados` y detalle `/Medicina/Escalado`):
  un ámbito de Medicina solo ve eventos escalados de sus unidades. Cuenta de desarrollo
  `dev-integrado-medicina`.
- **Historia 6, bloque 1 (protocolo urgente)** — 2026-09-29: "Activar protocolo urgente" desde la decisión
  asistencial (con la valoración guardada o al resolver un seguimiento) en `/ActivarProtocolo`. Es un solo
  paso con nota opcional, para no retrasar la atención. El evento pasa a PROTOCOLO_URGENTE, sale de las
  bandejas y entra en `/Enfermeria/Protocolos` (tarjeta del inicio). En `/Protocolo` se registran actuaciones,
  evolución y contactos con servicios (servicio y hora del contacto, no futura, solo en la trazabilidad
  interna, DER-04), cada uno con su autoría. Desde el protocolo solo se cierra (el cierre común). **Decisiones
  del usuario (2026-09-29):**
  - dos bloques;
  - desde el protocolo, derivar o cerrar, sin escalar;
  - el protocolo pertenece al perfil que lo activa (Medicina tiene PROTOCOLO_URGENTE_MEDICO) y el otro lo ve
    en solo lectura;
  - las horas se leen y muestran en la hora local del servidor, y el usuario configura Europe/Madrid en la
    Azure Web App.

  Módulo común a los dos perfiles: `UrgentProtocolWriter`, parciales `Shared/_ProtocoloUrgente*`. Tablas de
  solo inserción `protocolos_urgentes` y `protocolo_urgente_registros`; script `0015_protocolo_urgente`.
- **Historia 6, bloque 2 (derivación a Urgencias)** — 2026-09-29: "Derivar a Urgencias" desde el protocolo
  urgente del propio perfil (`/Derivar`, DER-01 a DER-06, común con Medicina).
  - **Informe:** los datos automáticos los reúne `ReferralReportBuilder` (Web) y no se editan:
    identificación y centro, basal con Barthel, cognición, comunicación y el resto de áreas, observación,
    valoraciones, constantes y oxigenoterapia, actuaciones y evolución. Nunca incluye CFS, los contactos con
    servicios ni el campo "Comunicaciones" de la valoración de Enfermería (DER-04). El profesional escribe el
    motivo (obligatorio) y la información adicional (opcional).
  - **Vista previa y firma:** la vista previa es obligatoria y muestra la huella SHA-256 del contenido. Firmar
    exige la misma huella: si el protocolo cambió, se enseña la vista previa nueva. La firma es idempotente
    (`REFERRAL_REPORT_SIGN`) y electrónica simple (cuenta, fecha y hora, y huella).
  - **PDF:** se genera con QuestPDF (licencia Community) y la fuente Liberation Sans incrustada (OFL). Se guarda
    inmutable en `informes_derivacion` con su huella, y se descarga desde los dos perfiles con auditoría
    `REFERRAL_REPORT_DOWNLOAD`.
  - **Tras firmar:** el evento sigue en el protocolo y se registran los intentos de llamada a la familia
    (`intentos_llamada_familia`: a quién en texto libre, hora no futura, resultado y nota).
  - **Cierre de un evento derivado:** exige al menos un intento y una comunicación Relevante; "No
    comunicar" no se ofrece.
  - **Decisiones del usuario (2026-09-29):**
    - el evento sigue en el protocolo;
    - datos fijos y dos campos editables;
    - actualización relevante y llamada obligatorias al cerrar;
    - PDF descargable por los dos perfiles con auditoría.

  Script `0016_derivacion_urgencias`.
- **Historia 7 (indicaciones de Medicina)** — 2026-09-28: bandeja `/Enfermeria/Indicaciones` (tarjeta del
  inicio con contador y no leídas), compartida por unidad, con "Confirmar lectura" y, ya leída,
  "Registrar como realizada" o "como no realizada" con incidencia obligatoria (`/ProgresoIndicacion`).
  Hitos distintos, con concurrencia optimista por la revisión de la indicación; ninguna caduca, tampoco si
  Medicina cierra el evento (historia 4 de Medicina, 2026-09-28): siguen aquí hasta registrar su
  resultado. Tabla `indicaciones_medicas`, script `0012_medicina_valoracion_indicaciones` (lo que emite Medicina está en
  `pendientes-medicina.md`).
- **Historia 8 (evento propio)**: registro de un evento observado por Enfermería (`/RegistrarEvento`,
  tabla `eventos_clinicos`, script `0006`), inmutable; al guardarlo se continúa en su detalle y entra en
  las bandejas con su autoría real. Desde `0017` Medicina registra también su evento propio (historia 7 de
  Medicina) con los mismos casos de uso; ese evento no entra en las bandejas de Enfermería, que lo ve en el
  detalle ("evento propio de Medicina", sin valoración de Enfermería) si recibe una indicación suya. Desde
  `0018` la BD exige que el perfil que registra el evento coincida con su origen (clave foránea compuesta
  `FK_ea_evento_clinico_perfil`).
- **Historias 9 y 10 (basal)**: crear borrador, completar las 9 áreas y el Barthel, cancelar, confirmar y
  firmar (`EnfermeriaBasalController` → `BaselineController/Sign`), con concurrencia optimista e
  idempotencia (script `0005_enfermeria_borrador_basal`).
- Residentes del ámbito y ficha del residente (`/Residentes`, `/Residente`).
- Tests de integración: `EnfermeriaApplicationServiceTests` (incluidos el cierre, el seguimiento, el protocolo urgente y el
  escalado), `MedicinaApplicationServiceTests` (incluidas las indicaciones leídas y registradas por Enfermería), `SqlChangeInboxDirectoryTests`,
  `SqlClinicalEventRepositoryTests`, `SqlEnfermeriaResidentDirectoryTests`, `SqlBaselineRepositoryDraftTests`.

- **Historia 11, bloque 1 (Historial: eventos cerrados y versiones del basal)** — 2026-09-30, común con la
  historia 9 de Medicina. «Ver historial» desde la ficha (`/Enfermeria/Historial`, vista común
  `Shared/Historial`):
  - **Eventos cerrados (HIS-01, ENF-23):** los del residente, con la misma regla de ámbito que las bandejas,
    del cierre más reciente al más antiguo. Se abren en el detalle de solo lectura que ya existía.
  - **Contexto de su fecha (HIS-03):** cada evento guarda al crearse la versión del basal y el intervalo de
    ubicación vigentes (`eventos_contexto`, de solo inserción). Lo escriben `SqlClinicalEventRepository` y
    `SqlDailyClosureRepository` en la misma transacción que el evento. Los eventos anteriores se rellenaron en
    el script, deduciéndolo del histórico inmutable. El detalle de un evento cerrado muestra ese contexto en
    vez del basal actual.
  - **Versiones del basal (ENF-24):** vigente e históricas, con motivo, perfil firmante, fecha, Barthel y la
    versión a la que sustituyó. Se habilitó en `RequestAuthorizationContext` la rama `BaselineHistory` para
    Enfermería y Medicina, que la política ya permitía; Dirección sigue entrando solo por su lectura
    auditada.
  - **Decisiones del usuario (2026-09-30):**
    - este bloque = eventos cerrados + historial del basal;
    - instantánea guardada, no deducida en cada lectura;
    - Medicina ve los mismos eventos que en sus bandejas;
    - la línea temporal (HIS-02) se abriría con un permiso nuevo. **Sustituida en el bloque 2:** por ámbito,
      como la matriz de permisos del prototipo.
  - **Suposiciones confirmadas:** el historial del basal no pide permiso adicional (la política heredada, no
    el boceto ENF-19); se listan las versiones sin abrir sus nueve áreas.

  Script `0019_historial_contexto_evento`; tests en `HistorialTests`.
- **Historia 11, bloque 2 (línea temporal, HIS-02)** — 2026-09-30, común con Medicina (MED-03, MED-24).
  «Ver línea temporal» desde el Historial y desde el detalle de cualquier evento (`/Enfermeria/LineaTemporal`,
  vista común `Shared/LineaTemporal`), agrupada por días y del hito más reciente al más antiguo.
  - **Contenido:** cada evento visible, abierto o cerrado, con sus hitos y su texto:
    - registro y escalado;
    - cada versión guardada de las valoraciones de Enfermería y médica (por fin se ven
      `valoraciones_*_versiones`);
    - indicaciones emitidas, leídas y resueltas;
    - inicio y acciones de los seguimientos de los dos perfiles;
    - protocolo urgente con sus registros y contactos;
    - informe de derivación firmado (con descarga del PDF) e intentos de llamada;
    - comunicación preparada y cierre.

    También entran las versiones del basal y los cambios de ubicación del residente. Autoría por perfil, sin
    nombres.
  - **Implementación:** `ReadResidentTimeline` comprueba primero con `FindScopeResident` que el residente está
    en el ámbito (deny-by-default). `SqlChangeInboxDirectory.ListTimelineAsync` (fichero
    `SqlChangeInboxDirectory.Timeline.cs`) hace una consulta tipada por fuente, limitada a los eventos de
    `ScopedEventsFrom`, y los hitos son records tipados (`TimelineEntry.*`, `Ports/ResidentTimeline.cs`). Sin
    script nuevo.
  - **Decisiones del usuario (2026-09-30):**
    - **autorización por ámbito**, como la matriz de permisos del prototipo (fila «Ver línea temporal
      completa»: Enfermería y Medicina `LECT ámbito`, Dirección `COND-LECT clínica auditada`), sin permiso ni
      auditoría nuevos; sustituye a la del permiso nuevo del bloque 1, que se tomó sin conocer la matriz;
    - hitos con su texto;
    - sin los cierres cotidianos de Auxiliar «sin cambios» y «no valorable»;
    - página propia, cargada solo cuando se pide («plegada»).

  Tests en `MedicinaApplicationServiceTests` (recorrido completo y visibilidad de Medicina) y `HistorialTests`
  (versiones del basal y acceso denegado).
  - **Pestaña «Semana» (2026-12-25, sin script; pedida por Orlando):** segunda pestaña junto a «Lista», que no cambia y sale primero. Vale para
    Enfermería, Medicina y Dirección (`_LineaTemporalVistas`, `_LineaTemporalSemana`, `TimelineWeek`, `linea-temporal.js`).
    - Muestra los siete días con su número de registros y cada registro a su hora, plegado. Las semanas sin registros se saltan y se dice cuántas son.
    - Las dos pestañas salen de una sola lectura: cambiar de una a otra no es otro acceso en la auditoría. Al imprimir sale siempre la lista (con un historial largo, la del tramo que se ve).
    - Plegado se sigue viendo lo prioritario, lo urgente, si una valoración se guardó de nuevo (desde el 2026-12-26), se corrigió o se rectificó después y si es de una unidad anterior.
    - Si faltan episodios de una unidad anterior, o no se ha podido comprobar, cada semana lo dice.
    - **Comunicación a la familia corregida antes de publicarse (2026-12-25, sin script):** cada corrección es un registro propio, con su hora y el perfil que la hizo
      (`TimelineEntry.FamilyCommunicationCorrected`). Orlando decidió enseñar solo el texto vigente: el sustituido puede llevar el error que se corrigió y la familia no lo leyó.
    - **Preguntado a CJ el 2026-12-25, contestado el 2026-12-30 y sin tratar** (`docs/pendientes-cj/linea-temporal-semana-cj.html`): qué pestaña sale primero, si se entiende que la hora es la del registro y qué se marca en rojo como «Urgente». Hoy
      son la activación del protocolo urgente y el informe de derivación, no las anotaciones posteriores del protocolo.
  - **Por tramos (2026-12-26, sin script; decidido por Orlando):** un historial largo se reparte en semanas completas, del más reciente al más antiguo, hasta reunir al menos 100
    registros (`TimelineChunk`). Motivo: con un año de historial la página pesaba de 1,4 a 3,8 MB y tardaba de 10 a 23 segundos en un móvil con mala cobertura.
    - Cada tramo es otra página: «Ver registros anteriores» y «Ver registros más recientes» en «Lista»; en «Semana», los botones de semana siguen solos al tramo de al lado.
    - Siempre se dice qué parte se ve, también en papel. «Ver todo en una página» carga el historial entero, para leerlo seguido o imprimirlo.
    - Se corta **solo en la web**, con la lista entera ya leída: las etiquetas («Corregida después»…), el nombre del evento y el aviso de episodios de la unidad anterior no dependen
      del tramo. La consulta no cambia, así que con historiales muy largos sigue tardando lo mismo (1,1 s con 468 eventos en local).
    - En Dirección todos los tramos son la misma consulta y dejan una sola fila en la auditoría (Orlando, 2026-12-26; al principio, una por tramo). Sus enlaces no llevan la finalidad
      ni la justificación, para que una declaración caducada no se renueve sola (condición de `dpo-residapp`).
    - En Enfermería y Medicina, con la petición de la unidad anterior, cada tramo cuenta como otra lectura. Se queda así (Orlando, 2026-12-26): es un acceso excepcional que vigila
      Dirección, y `dpo-residapp` no lo cambiaría.
- **Historia 11, bloque 3 (corrección y rectificación, COR-01/COR-02)** — 2026-09-30, común con Medicina
  (historia 9, MED-23).
  - **Decisiones del usuario (2026-09-30), política provisional:** el prototipo no concreta qué objetos se
    habilitan (matriz v0.2.1: «COND objeto habilitado», «COND política clínica») y `roadmap.md` la da como
    pendiente del centro y del responsable de protección de datos.
    - solo se corrigen las valoraciones de Enfermería y médica;
    - dentro de la ventana, versión corregida con motivo obligatorio, que pasa a ser la que se muestra;
    - fuera de ella, rectificación añadida (texto y motivo) que no cambia la valoración;
    - ventana global de 6 h en `appsettings.json` (`Correccion:VentanaHoras`).
  - **Suposiciones aprobadas con el plan:**
    - el autor es la cuenta que guardó la última versión ordinaria (`valoraciones_*_versiones`);
    - la ventana empieza en ese guardado y las correcciones no la amplían;
    - solo se ofrece cuando la valoración ya no se guarda de forma normal (el evento salió de `EN_VALORACION`
      o `EN_VALORACION_MEDICA`);
    - la versión corregida es la que usan todas las lecturas, incluido un informe de derivación aún sin
      firmar.
  - **Pantallas:** en el detalle (`Enfermeria/DetalleCambio`, `Medicina/Escalado`), el autor ve «Corregir
    valoración» (con la hora límite) o «Añadir rectificación». Los demás ven el aviso de la corrección y las
    rectificaciones, también en la información reunida (`Shared/_CorreccionesValoracion`). La línea temporal
    muestra la versión original, cada corrección con su motivo y cada rectificación.
  - **Implementación:** script `0020_correccion_valoraciones`.
    - **Tablas de solo inserción:** `valoraciones_enfermeria_correcciones`, `valoraciones_medicas_correcciones`
      (contenido completo y motivo) y `valoraciones_rectificaciones`.
    - **Triggers:** `TR_ve_guard` y `TR_vm_guard` solo dejan cambiar una valoración `CERRADA` si su contenido,
      autor y hora coinciden con una corrección registrada.
    - **Código:** `SqlAssessmentCorrectionRepository` bloquea la valoración y comprueba en una transacción la
      disponibilidad, el autor, la ventana y el número de correcciones o rectificaciones, que es el token
      contra el doble envío. No toca la revisión del evento.
  - **Tests:** `CorreccionTests`, `CorreccionMedica_…` en `MedicinaApplicationServiceTests` y
    `AssessmentCorrectionTests` (unitarios).
- **Parte médica en el detalle de Enfermería** — 2026-09-30.
  - **Qué muestra:** el detalle de un evento escalado, o de uno propio de Medicina con indicaciones, enseña en
    solo lectura la valoración médica (con sus correcciones y rectificaciones), las indicaciones con su estado
    y el seguimiento médico (parcial `Shared/_ParteMedicaResumen`).
  - **Implementación:** los datos ya llegaban en `PendingChangeDetail.Medical`, así que no hay cambios de
    backend ni de esquema.
  - **Decisiones del usuario (2026-09-30):**
    - las indicaciones se muestran en solo lectura, con «Ir a Indicaciones» si queda alguna por leer o por
      realizar; se confirman y registran en esa bandeja;
    - entran valoración, indicaciones y seguimiento.
- **Historia 11, bloque 4 (contenido de una versión del basal, ENF-24)** — 2026-09-30, común con Medicina
  (historia 9).
  - **Qué muestra:** «Ver versión» en la tabla de versiones del Historial, y «Ver ese basal» en el detalle de
    un evento cerrado (el basal de su fecha, HIS-03), abren `VersionBasal` (vista común
    `Shared/VersionBasal`), en solo lectura: la cabecera de la versión, la fuente y la fecha de la
    información, las nueve áreas con el resumen «Campo: valores» y su observación, y el Barthel con la opción
    y los puntos de cada ítem.
  - **Decisiones del usuario (2026-09-30):** el Barthel se muestra con sus diez ítems, no solo el total, y
    el basal de la fecha del evento cerrado también enlaza a su versión.
  - **Implementación:** sin script. `ReadBaselineHistory.ExecuteVersionAsync` usa la misma autorización que
    el historial (`BaselineHistoryRead`, sin auditoría); `SqlBaselineRepository.ReadVersionAsync` lee la
    versión por su número dentro del residente y del centro, y devuelve null si no existe. Los ítems del
    Barthel (`BarthelItemCode`) tienen ya su nombre en español (el del contrato de datos del prototipo), que
    usa también el formulario del Barthel, donde antes salía el nombre interno («UsoRetrete»).
  - **Tests:** `VersionDelBasal_…` y el acceso denegado en `HistorialTests`, y
    `Barthel_CadaItemTieneNombreEnEspanol_…` en `BaselineAreaDisplayTests`.
- **Buscador de la lista de residentes (ENF-17)** — 2026-09-30, común con Medicina (MED-19).
  - **Qué hace:** encima de la lista, buscar por nombre sin distinguir mayúsculas ni acentos y filtrar por
    estado basal (vigente o pendiente) y por unidad, que solo se ofrece si el ámbito tiene residentes en más
    de una. Indica cuántos coinciden y «Limpiar» quita el filtro.
  - **Decisiones del usuario (2026-09-30):** nombre, estado basal y unidad, aplicado al pulsar «Buscar».
  - **Implementación:** formulario GET (`?q=&basal=&unidad=`, parcial común `Shared/_FiltroResidentes`) que
    filtra en memoria la lista ya autorizada del ámbito (`ResidentListViewModel`). Un valor mal formado en la
    URL se ignora. Sin cambios de backend ni de esquema.
  - **Tests:** `ResidentListFilterTests` (funcional).
- **Escalados abiertos (ENF-10)** — 2026-09-30, común con Medicina.
  - **Qué hace:** la tarjeta «Escalados a Medicina» del inicio (con su número) abre `/Enfermeria/Escalados`:
    los eventos que la Enfermería de las unidades del ámbito escaló y que Medicina todavía no ha cerrado, del
    escalado más antiguo al más reciente, con el residente, el estado actual en Medicina, el motivo, la unidad,
    la fecha y «Escalado por ti» en los propios. Cada uno abre `DetalleCambio`, que ya muestra la parte médica.
  - **Decisiones del usuario (2026-09-30):** la lista es de las unidades, como el resto de bandejas, y no solo
    de la propia cuenta; se entra por una tarjeta en el inicio.
  - **Implementación:** sin script. `ListOpenEscalations` (solo Enfermería) y
    `SqlChangeInboxDirectory.ListOpenEscalationsAsync`, con la misma regla de ámbito que las bandejas:
    eventos con fila en `escalados_medicina` y estado distinto de `CERRADO`.
  - **Tests:** `EscaladosAbiertos_LosVeLaUnidad_SiguenEnMedicina_YSalenAlCerrar` en
    `MedicinaApplicationServiceTests`.
- **Eventos abiertos en la ficha del residente (ENF-18)** — 2026-09-30, común con Medicina (MED-20).
  - **Qué hace:** la ficha muestra la tarjeta «Eventos abiertos», del más reciente al más antiguo: estado,
    «Prioritario» y «Escalado» si procede, el mismo resumen que el Historial, la fecha, el perfil que lo registró y
    «Ver detalle» (`DetalleCambio` en Enfermería, `Escalado` en Medicina). Los cerrados siguen en el Historial.
  - **Decisión del usuario (2026-09-30):** en las fichas de Enfermería y de Medicina.
  - **Implementación:** sin script. `ListOpenEvents`, gemelo de `ListClosedEvents` (cada controlador pasa su
    perfil), y `SqlChangeInboxDirectory.ListOpenEventsAsync`, con la regla de las bandejas: Medicina solo ve los
    escalados y sus eventos propios. Parcial común `Shared/_EventosAbiertos`.
  - **Tests:** `EventosAbiertos_…` en `HistorialTests`.
- **Filtro de la bandeja de cambios ordinarios (ENF-02)** — 2026-09-30.
  - **Qué hace:** encima de `/Enfermeria/Ordinarios`, filtrar por nombre del residente (sin distinguir mayúsculas
    ni acentos), unidad (solo si hay más de una) y estado (los que hay en la bandeja), al pulsar «Buscar». Indica
    cuántos coinciden y «Limpiar» quita el filtro. Con eso, la historia 1 queda completa.
  - **Decisión del usuario (2026-09-30):** nombre, unidad y estado.
  - **Implementación:** formulario GET (`?q=&unidad=&estado=`) que filtra en memoria la lista ya autorizada
    (`PendingChangeFilter`, `PendingChangeListViewModel`), con el patrón del buscador de residentes. Un valor mal
    formado en la URL se ignora. Sin cambios de backend ni de esquema.
  - **Tests:** `PendingChangeFilterTests` (funcional).

## Pendiente

### Respuestas de CJ del 2026-12-17, por construir

De `bajas-ingresos-y-basal-cj` (retirado; ver el README de `docs/pendientes-cj`). Construido: la reevaluación con copia (1.1), la aportación a un borrador ajeno (1.2, 2026-12-18), el cierre «por baja» y el aviso de la baja que espera (2.1 y 2.2, 2026-12-20; ver «Aviso de baja y cierre por baja», más abajo), no suspender con la derivación sin terminar (3.1) y las indicaciones de un fallecido fuera de las listas (4.1).

- **Aclarado por CJ el 2026-12-19** (`aclaraciones-bajas-y-basal-cj`, 7 de 7; resumen abajo, «Respuestas de CJ del 2026-12-19»). Lo que se le preguntaba:
  - Pregunta a Enfermería al año de firmarse un basal, sin obligar (1.3): tras qué otros hechos y qué se anota si el residente sigue igual.
  - Al ingresar en el hospital, los episodios abiertos deben quedar cerrados (2.3): si los cierra una persona o se cierran solos, y qué pasa con las indicaciones sin cumplir.
  - La familia puede leer durante una semana la última actualización, tras un ingreso o una baja (3.2): si vale también tras un fallecimiento, y si hace falta decirle que se intentó llamar. **Lectura previa de `dpo-residapp` (2026-12-17, borrador, no es un dictamen):** admisible con condiciones. Solo la última actualización ya publicada o aprobada, con autorización vigente en el momento de leer y corte inmediato si se revoca; 7 días desde la baja o la suspensión; lectura registrada; ningún correo nuevo; mencionarlo en la política del portal y en la autorización; y una excepción aparte, sin cambiar `fn_familiares_con_acceso`, porque de ella cuelgan los avisos de citas externas. En un fallecimiento recomienda no mantenerlo sin una decisión expresa (art. 3 LOPDGDD y 18.4 de la Ley 41/2002). Cambia la historia 1 del Portal Familiar («Mientras el residente está suspendido o de baja no lo veo»). El plazo y el caso del fallecimiento los valida el DPO real.
  - Si se guarda el resultado de una indicación anotado desde una lista abierta antes de registrar el fallecimiento (4.1).

### Respuestas de CJ del 2026-12-19, por construir (decidido el 2026-12-20)

De `aclaraciones-bajas-y-basal-cj` (7 de 7; retirado el 2026-12-20, ver el README de `docs/pendientes-cj`). Construido todo menos la vuelta de Urgencias. Orlando decidió lo pendiente el 2026-12-20, y a CJ se le cuenta en `tus-respuestas-diciembre-cj`. Lo que pide script SQL o toca datos personales se pregunta antes a Orlando y a `dpo-residapp`.

- **Claro:**
  - **Pregunta al año del basal (1.1 y 1.2):** sale solo a los 12 meses de firmarlo; ningún hecho la adelanta (tras volver del hospital suele haber un deterioro que puede recuperarse en meses: preguntar al volver sería precipitado). Si Enfermería contesta que sigue igual, no se anota nada y la pregunta vuelve un año después. Para saber cuándo volver a preguntar, la app tiene que guardar al menos la fecha de esa respuesta (y la auditoría registra quién la dio); se le explica a CJ en `tus-respuestas-diciembre-cj`. **Orlando, 2026-12-20: diseñarlo ya.** Lectura de `dpo-residapp` (`docs/privacidad/pregunta-anual-basal-lectura-dpo.md`): admisible en una tabla nueva que solo se añade, con cuenta, perfil y hora del servidor, tratada como documentación clínica (15 años desde la baja; entra en el catálogo del expurgo y en el del procedimiento de derechos). Solo contesta quien tiene el permiso de reevaluar el basal; no se guarda «ha cambiado» ni los aplazamientos; no sale con un borrador de basal abierto; se escribe en la misma transacción que la auditoría; no se lee desde la ficha, la cronología, los PDF ni el portal. **Decidido por Orlando el 2026-12-20:** Dirección Clínica la ve en «Trazabilidad clínica», y se le cuenta a CJ. A CJ se le pregunta en `tus-respuestas-diciembre-cj` (2.1 a 2.3): qué hacer si el año se cumple durante un ingreso o justo después, el texto del botón y si el historial del basal enseña una línea «Confirmado por Enfermería el [fecha]». **Contestado por CJ el 2026-12-26:** esperar 2 meses desde que vuelve del hospital (2.1), el botón dice «Sigue igual» (2.2) y el historial del basal enseña «Confirmado por Enfermería el [fecha]» (2.3). **Construida el 2026-12-26:** ver «Pregunta anual del basal», más abajo.
  - **Indicaciones sin cumplir al ingresar (2.2):** salen de las listas de Enfermería y Medicina y quedan solo dentro del episodio, como en un fallecimiento (#665); al volver, Medicina indica lo que haga falta. **Hecho el 2026-12-21 para el episodio de la derivación** (sin script; Orlando): al cerrarlo salen de las dos listas y de sus cifras, el detalle lo dice y la pantalla de cierre de Medicina lo avisa antes. Mientras sigue abierto, siguen en las listas; un protocolo urgente cerrado sin derivar tampoco las quita (`ListIndicationsAsync`, `ClosedAfterReferral`; pruebas `ProtocoloUrgenteMedico_ConIndicacionesSinCumplir_…`, que exigía lo contrario y cambió con permiso de Orlando, `ProtocoloUrgenteMedico_CerradoTrasDerivar_…`, `ProtocoloUrgenteMedico_CerradoSinDerivar_…` e `Indicaciones_TrasDerivarAUrgenciasYCerrar_…`). Para los demás episodios, **hecho el 2026-12-22** con el cierre al suspender (2.1 b; ver «Cierre al suspender por un ingreso»).
  - **Fallecimiento (3.1):** sin semana de lectura para la familia: informa una persona del centro y el acceso se corta al registrar la baja, como ahora. Coincide con la lectura previa del DPO.
  - **Derivación sin hablar con la familia (3.2):** la actualización debe decir que el centro ha intentado hablar con la familia y pedirle que llame. Sin un número fijo de intentos: depende del centro y de quien llama. La app ya guarda cada intento con su resultado (`FamilyCallResult`: contactado, no contesta, número erróneo) y hoy el texto lo escribe libremente quien cierra. **Orlando, 2026-12-20: una ayuda en el formulario de cierre** cuando ningún intento es «Contactado», para que el texto diga que el centro ha intentado hablar con la familia y le pida que llame; sin frase fija ni script SQL. Cambia un texto visible: antes, `doc-usuario-residapp`.
  - **Indicación anotada tras el fallecimiento desde una lista abierta antes (4.1):** se guarda. Ya es así, con la hora en que se guarda (`SqlMedicalIndicationRepository.cs`; prueba en `IndicacionesDeFallecidosTests`): no hay nada que construir.
  - Además, hasta el 2026-12-26, con el residente suspendido la familia no veía nada de él, ni la actualización de la derivación aunque se publicara. Por eso pesaba el «choca» de abajo. Ya puede leerla: ver «Lectura de la familia durante un ingreso».
- **Decidido por Orlando el 2026-12-20** (contado a CJ en `tus-respuestas-diciembre-cj`, retirado el 2026-12-26):
  - **Episodios abiertos al ingresar (2.1):** CJ no contesta sobre los demás episodios, sino sobre el de la propia derivación, y propone tres maneras: cerrarlo al derivar; cerrarlo al derivar y abrir otro si vuelve con indicaciones; o, la que prefiere, dejarlo abierto 24 horas: si vuelve antes, se sigue con las indicaciones del informe de Urgencias hasta cerrarlo, y si no hay noticias en 24 horas, se cierra (se ha quedado ingresado). No dice si ese cierre lo hace una persona o la app. **Pide nuestra opinión.** No contradice `docs/flujos-clinicos/derivacion-urgencias.md` (primero se cierra el episodio y después se suspende). Lo que prefiere es casi lo que ya hace la app: firmar el informe no cierra el episodio, que sigue en protocolo urgente, sin plazo, hasta que lo cierra Enfermería o Medicina (`ReferralWriter.cs`, `ClinicalEventCloser.cs`); falta un aviso a las 24 horas. Para los demás episodios sigue sin respuesta directa; hoy, con el residente suspendido, no se puede cerrar ninguno (`TR_ea_suspension_guard`), así que se quedan abiertos hasta que vuelve. **Decidido:** (a) el episodio de la derivación sigue como hoy, más un aviso en el Inicio de Enfermería y de Medicina cuando lleve más de 24 horas sin cerrar; nada se cierra solo, porque un cierre automático no prepararía la comunicación Relevante ni el intento de llamada, hoy obligatorios. **Hecho el 2026-12-20** (sin script): el aviso cuenta desde la firma del informe (`informes_derivacion.firmado_en`), lo ve el perfil que lleva el protocolo (el mismo que lo ve en su bandeja «Protocolos urgentes»), enlaza al protocolo y, si no se pueden leer los protocolos, lo dice (`_AvisosDerivacion`, `UnclosedReferral`; pruebas `DerivacionFirmada_SinCerrarMasDe24Horas_…`, que también mira que no avise sin derivación, ni al otro perfil, ni tras cerrar; `UnInicio_SiNoPuedeLeerLosProtocolos_…`, `DerivacionSinCerrar_…`, `DerivacionesSinCerrarPagesTests` (plural y orden) y `DerivacionSinCerrarDocumentacionTests`). (b) Los demás episodios: **opción C, sin volver a preguntar a CJ**: la suspensión por ingreso los cierra sola, como el fallecimiento (sin valoración ni actualización para la familia), y sus indicaciones salen de las listas (2.2). Sigue su criterio de que el residente sale del servicio del centro. No choca con `derivacion-urgencias.md`: el episodio con protocolo urgente se sigue cerrando antes de suspender. **Hecho el 2026-12-22** (script `0142`): ver «Cierre al suspender por un ingreso».
  - **Vuelta de Urgencias en el mismo episodio: decidido por Orlando el 2026-12-21, sin construir.** A CJ se le contó que, si el residente vuelve, el episodio sigue; hoy no se puede: con el protocolo urgente activo no se dan indicaciones ni se inicia un seguimiento, y `TR_ea_transition_guard` solo deja cerrarlo, así que hay que registrar otro evento. Se hará con un botón «Registrar la vuelta de Urgencias» (cuándo ha vuelto, qué manda el informe de Urgencias o «sin informe» y, si se quiere, cómo vuelve) que lo devuelve a la valoración del perfil que lo llevaba. Pide una tabla nueva y dos transiciones: script, preguntando antes a Orlando. `dpo-residapp` lo ve admisible con condiciones. CJ contestó el 2026-12-30 las siete preguntas de [`vuelta-de-urgencias-cj`](../../pendientes-cj/vuelta-de-urgencias-cj.html) (sin tratar); al construirlo, se quita ese documento. La propuesta entera está fuera del repositorio (`privado-local/caso-urgencias/`, solo en el equipo de Orlando). Al construirlo, lo de las listas (2.2) solo vale si no hay una vuelta registrada.
  - **Publicar antes de la hora (3.2):** propone que, si no se consigue hablar con la familia, se pueda publicar un comunicado antes de la hora fijada por el centro, como excepción. «Publicar ahora» ya existe, pero solo para Administración y Dirección Clínica (`_ComunicadosPublicacion.cshtml`). Además, la actualización de una derivación no se prepara al firmar el informe sino al cerrar el episodio (la escribe quien cierra, con texto libre), y publicar antes no avisa a la familia: la ve al entrar en el portal o en el siguiente resumen. **Decidido: basta con lo que hay;** no se construye nada. A CJ se le explica que publicar no manda correo y que lo urgente sigue yendo por teléfono, como decidió para el portal (2.1).
- **Acceso de la familia durante un ingreso (comentario de la 3.1): decidido por Orlando el 2026-12-19 y hecho el 2026-12-26** (ver «Lectura de la familia durante un ingreso»). CJ dice que un ingreso no debe cortar el acceso de la familia, y que la suspensión solo debe evitar que salgan actualizaciones o mensajes por error. Parecía contradecir su respuesta del 2026-10-25 (portal 1.3: el acceso se corta al suspender o dar de baja, como estaba construido), pero aquella pregunta juntaba el ingreso y la baja, y su motivo era el de la baja. Decidido: durante el ingreso la familia **lee las novedades ya publicadas**, con su fecha y una frase neutra, sin citas, reservas, solicitudes ni correos, hasta un **tope de días** que da CJ (igual para todos los centros); al pasarlo se corta y se avisa a Administración. El fallecimiento y las demás bajas cortan como ahora. Condiciones y lo que cambia: `docs/privacidad/acceso-familia-durante-ingreso-lectura-dpo.md`. **Tope decidido por Orlando el 2026-12-26: 30 días desde que se registra el ingreso.** CJ contestó ese día (`tus-respuestas-diciembre-cj`, 1.1) que lo mismo que con cualquier residente, y dio la cifra de 30 días: vale para los comunicados ordinarios, pero los relevantes se ven 6 meses. Con el tope, durante un ingreso los relevantes se dejan de ver a los 30 días y vuelven al reanudar, si siguen en su ventana; se le cuenta a CJ en la nota de la 1.1. Con esto, la semana de lectura solo quedaría para las bajas que no son un fallecimiento, y eso CJ no lo ha dicho.

### Lectura de la familia durante un ingreso (2026-12-26) — hecha

Sin script SQL. Un ingreso hospitalario ya no corta el acceso de la familia al Portal Familiar: lee las novedades publicadas, cada una en su plazo, durante 30 días desde que Administración registra el ingreso.

- **Lo que no ve:** citas con el equipo, solicitudes, citas fuera del centro ni correos sobre ellas. En lugar de los botones de citas, la pantalla dice que ahora no puede verlas ni pedirlas y que llame al centro. Nunca dice el motivo.
- **Un solo sitio para cada regla:** el plazo, en `FamilyPortalVisibility.SuspensionReadDays`; el criterio de lectura, en `SqlFamilyPortalReader.ReadableLinks`, privado de esa clase. `AccessibleLinks` y `fn_familiares_con_acceso`, que usan las citas y los correos, no cambian.
- **A los 30 días** la familia deja de verlo hasta que se reanude, y el Inicio de Administración dice en «Requiere atención» cuántos residentes llevan ese tiempo suspendidos, para que compruebe si siguen en el hospital. El aviso se queda hasta que se reanuda su atención o se le da de baja.
- **La baja,** también por fallecimiento, corta en el acto, igual que revocar la autorización o desvincular al familiar.
- **Lo ya preparado** sale a su hora y la familia lo lee. Mientras dura la suspensión no se puede corregir antes de publicarse; después, Administración o Dirección Clínica lo corrigen o lo retiran.
- **Condiciones** y lo que falta antes de datos reales: `docs/privacidad/acceso-familia-durante-ingreso-lectura-dpo.md` y `antes-de-datos-reales.md`, apartado 31.

### Pregunta anual del basal (2026-12-26) — hecha

Script `0145`. Orlando aprobó el diseño de la tabla el 2026-12-24, CJ contestó los detalles el 2026-12-26 (`tus-respuestas-diciembre-cj`, 2.1 a 2.3, ya quitadas) y Orlando decidió ese día dónde se contesta: **con el basal delante**. El Inicio de Enfermería avisa («N basales llevan un año o más sin revisar: ¿siguen igual?», plegado si son más de 3) y cada nombre abre el basal vigente; allí están la pregunta y los dos botones, «Sigue igual» y «Ha cambiado: iniciar reevaluación». La regla de cuándo se pregunta está solo en `BaselineAnnualReview`. Recorrida en local, en Chrome, en claro, en oscuro y a 375 px, sin desplazamiento lateral ni errores de consola. Sin recorrer en Azure dev: allí ningún basal cumple un año hasta el otoño de 2027.

**Decidido al construirla:** si a un residente ingresado se le da de baja y después se reactiva, los 2 meses cuentan desde que se reactiva: la baja termina la suspensión, pero no es la vuelta del hospital. Una baja sin ingreso no cambia nada.

1. **Tabla `basales_confirmaciones`,** una fila por cada «sigue igual»: `id`; `version_basal_id`, `residente_id` y `centro_id` (clave ajena compuesta a `basales_version`); `confirmado_por_cuenta_id`; `confirmado_por_perfil` (solo
   `ENFERMERIA`); y `confirmado_en` (hora del servidor). Sin texto libre, sin «ha cambiado» y sin aplazamientos.
2. **Cuándo se pregunta:** a los 12 meses de la firma o de la última confirmación de ese basal, lo más reciente, y nunca antes de 2 meses desde que volvió del último ingreso (CJ, 2026-12-26). Un basal nuevo empieza de cero, porque la confirmación va unida a la versión.
3. **Lo que impide la base:** cambiar o borrar una fila; verla o escribirla desde otro centro (`seg.pol_centro`); e insertarla con el residente suspendido o de baja, con un borrador de basal abierto o sobre una versión que no es la vigente.
   Permisos: `INSERT` para `residapp_aplicacion`, con `UPDATE` y `DELETE` denegados.
4. **Lo que comprueba la aplicación,** tras bloquear la ficha del residente (`ResidentRegistrationLock`): el permiso `BASELINE_REEVALUATE` en su unidad y que hayan pasado los 12 meses, para que dos respuestas a la vez dejen una sola fila. La auditoría,
   en la misma transacción y sin contenido.
5. **Lo que contestó CJ no cambia las columnas:** la vuelta del hospital sale de `suspensiones_residente.finalizada_en` (o de la reactivación, si esa suspensión la terminó una baja). El botón dice «Sigue igual», junto a la pregunta de si sigue igual el basal, y el historial del basal enseña una línea «Confirmado por Enfermería el [fecha]», sin nombre.
6. **Hecho al construirla:** está en «Trazabilidad clínica», en el catálogo del expurgo (antes de `basales_version`) y en el procedimiento de derechos; lo que falta antes de datos reales, en `antes-de-datos-reales.md`, apartado 30. Condiciones: `docs/privacidad/pregunta-anual-basal-lectura-dpo.md`.

### Cierre al suspender por un ingreso (2.1 b y 2.2, 2026-12-22) — hecho

Script `0142`. CJ contestó el 2026-12-19 (`aclaraciones-bajas-y-basal-cj`, 2.1 y 2.2); Orlando eligió la opción C el 2026-12-20 y decidió el diseño el 2026-12-22, tras la lectura de `dpo-residapp` (`docs/privacidad/cierre-al-suspender-lectura-dpo.md` y `antes-de-datos-reales.md`, apartado 26). CJ dio por buenos los textos el 2026-12-26 y dijo que un episodio prioritario cerrado sin valorar no necesita otro aviso (`cierre-al-suspender-cj`, 1.1 y 1.2; retirado ese día). Recorrido en local, en Chrome, en claro, en oscuro y a 375 px, sin desplazamiento lateral, sin errores de consola y con todos los textos por encima del contraste mínimo (suspender, ficha tras suspender y tras reanudar, Inicio de Enfermería y detalle del episodio); sin recorrer todavía en Azure dev.

1. **Al suspender:** «Suspender (ingreso hospitalario)» dice cuántos episodios abiertos se cerrarán, sin su contenido, y, si hay alguno, pide marcar «Entiendo que se cerrarán sus episodios abiertos y que no se pueden reabrir.». Si no puede
   contarlos, lo dice y no deja suspender. Con una derivación a Urgencias sin terminar sigue sin dejar suspender. La suspensión los cierra en su misma transacción, sin valoración y sin actualización para la familia
   (`NO_COMUNICAR`), y no se pueden reabrir. Lo anotado (valoración a medias, indicaciones, seguimientos) se queda en el episodio; las indicaciones sin cumplir salen de las listas de Enfermería y Medicina (2.2).
2. **Quién lo ve:** Enfermería, en su Inicio («Episodios cerrados al suspender por un ingreso hospitalario»), y Medicina solo si alguno era suyo (escalado o evento de Medicina), 7 días desde la suspensión y otros 7
   desde que se reanuda: cuántos se cerraron y cuántos no se habían llegado a valorar (cada perfil cuenta los que él no había empezado), sin el contenido ni quién suspendió. El detalle del episodio, el historial y la
   línea temporal dicen que lo cerró el sistema al suspender, y la valoración, si nadie la empezó, «No se llegó a empezar a valorar.». Dirección Clínica lo ve en su trazabilidad, con la cuenta de Administración. Al
   reanudar siguen cerrados, y el mensaje de Administración lo dice.
3. **Qué queda:** el episodio cerrado con `cierre_sistema_codigo = 'SUSPENSION'`, la cuenta y la hora de la suspensión (así se sabe qué suspensión lo cerró), y una fila de auditoría sin texto por episodio
   (`CLINICAL_EVENT_CLOSE_SUSPENSION`). Calidad de proceso no lo cuenta como incumplido: un hito sin terminar de un episodio cerrado no entra.
4. **La base:** `TR_ea_transition_guard` solo admite ese cierre desde un estado que no sea un protocolo urgente, sin comunicación, con una suspensión abierta guardada en la misma transacción, por la misma cuenta y a la
   misma hora; `TR_ea_suspension_guard` deja pasar ese cierre y solo ese. Las suspensiones anteriores a `0142` no tienen transacción: no cierran nada y sus episodios siguen abiertos hasta reanudar, como antes.
5. **Con una pantalla abierta desde antes:** quien guarda un paso en un episodio que acaba de cerrar la suspensión lee «El residente está suspendido…» y no que el episodio ha cambiado (`ClinicalEventConflict`);
   tras reanudar, que el episodio ha cambiado. Dirección Clínica, al intentar el cierre excepcional, lee «No se puede cerrar ese episodio: no está abierto o no es de tu ámbito.».

Pruebas: `CierreAlSuspenderTests` (integración, 17, dos de la categoría «Concurrencia»; también los diez pasos de Enfermería y Medicina con la pantalla abierta, suspender otra vez tras reanudar y una suspensión anterior a `0142`) y `CierreAlSuspenderPagesTests` (funcionales, 11 casos, con la trazabilidad de Dirección Clínica). Reescritas con permiso de Orlando, porque partían de que la suspensión dejaba los episodios abiertos: `CierrePorBajaTests`, `EstadoResidenteTests`, `DireccionSupervisionTests`, `CierreExcepcionalTests` e `IndicacionesDeFallecidosTests` (integración), y `CierrePorBajaPagesTests` y `ResidentsFlowTests` (funcionales).

Arreglos durante el bloque: la suspensión y quien escribía a la vez en un episodio podían interbloquearse (ahora la suspensión bloquea los episodios por su clave, como cualquier escritura); guardar tras la suspensión decía que el episodio había cambiado; `TR_ea_suspension_guard` dejaba pasar un valor nulo; y con un protocolo urgente se pedía la casilla aunque no se podía suspender. Tras la revisión de calidad: el aviso contaba como «sin valorar» para Enfermería un escalado que ella sí había valorado, y el detalle de un episodio cerrado sin valorar decía «Valoración iniciada por otro profesional de Enfermería el .» (pasaba también tras un fallecimiento o un cierre por baja).

Recorrido en Azure dev (2026-12-22, juego `-orlando` de Los Almendros, en claro, oscuro y móvil): un residente de prueba con un episodio escalado y otro sin valorar, suspendido y reanudado; todo
salió como se describe arriba, también la trazabilidad de Dirección Clínica. Salió un fallo que venía de antes: en Medicina, un escalado ya cerrado que Medicina no había empezado decía «Todavía no se
ha empezado. Al empezar se registra quién lo hace…»; ahora dice «No se llegó a empezar a valorar.», como Enfermería (prueba `UnEscaladoQueMedicinaNoEmpezo_CerradoAlSuspender_DiceQueNoSeLlegoAValorar`).
Al terminar se dio de baja al residente de prueba.

Lo que quedó apuntado, decidido por Orlando el 2026-12-22 (sin script):
- **La baja por fallecimiento deja, como la suspensión, una fila de auditoría sin texto por episodio que cierra** (`CLINICAL_EVENT_CLOSE_DEATH`), con la cuenta de Administración que da la baja y la unidad
  del episodio. Dirección Clínica la ve en su trazabilidad, que solo se abre con el residente activo (tras un fallecimiento, si se reactiva porque la baja fue un error); Administración, no. Las bajas
  anteriores no se rellenan. Lectura de `dpo-residapp`: `docs/privacidad/antes-de-datos-reales.md`, apartado 26.1.
- **Esa baja bloquea antes los episodios que cierra**, por su clave (`PK_ea`, nombrado porque `UX_ea_scope` también empieza por `id` y solo se quedaría su clave) y antes de escribir en la ficha, como
  la suspensión. Sin ese bloqueo, la prueba de concurrencia se interbloquea en cuanto el cierre busca por `IX_ea_residente`, como lo hará en una base con muchos episodios (en la de pruebas, pequeña, el
  cierre antiguo recorría la tabla por su clave y no llegaba a cruzarse).
- **Dos envíos a la vez de «Suspender» dan los dos el mensaje de éxito:** el reenvío se mira con la ficha ya bloqueada; antes, el segundo decía «El residente ya estaba suspendido o ha cambiado de
  estado. Revisa su ficha.».
- **Tras reanudar no se puede anotar una indicación de un episodio cerrado al suspender**, desde una lista abierta antes (CJ, 2026-12-26, `cierre-al-suspender-cj`, 1.3; **hecho ese día, sin script**): ni la lectura ni
  el resultado se guardan, y el aviso dice que el episodio se cerró al suspender y que, si hace falta, Medicina la vuelve a indicar en un evento nuevo (`MEDICAL_INDICATION_CLOSED_AT_SUSPENSION`; pruebas
  `CierreAlSuspenderTests.UnaIndicacionDeUnEpisodioQueCerroLaSuspension_…` y `CierreAlSuspenderPagesTests.ConLaListaDeIndicacionesAbierta…`). Tras un fallecimiento se sigue guardando. La prueba 12 de la guía 5 de
  CJ (`pruebas-5-administracion`) prueba ya el cierre.

Pruebas: `EstadoResidenteTests.Baja_PorFallecimiento_DejaUnaFilaDeAuditoriaPorEpisodioCerrado_…` y `…_BloqueaLosEpisodiosEnElMismoOrdenQueQuienLosEscribe_…` (concurrencia),
`CierreAlSuspenderTests.DosEnviosALaVezDeLaMismaSuspension_…` (concurrencia) y `CierreAlSuspenderPagesTests.ElCierrePorFallecimiento_SeVeEnLaTrazabilidadDeDireccion_…`; cada una falla sin su arreglo.
La antigua `CierreAlSuspenderTests.LaSuspension_BloqueaLosEpisodiosEnElMismoOrdenQueQuienLosEscribe_…` retiene ahora la fila del episodio por su clave, como la del fallecimiento: antes solo se
quedaba la clave de `UX_ea_scope`, que quien guarda en un episodio no toca (Orlando, 2026-12-22). Los dos envíos a la vez de la misma baja o reactivación quedan en `avisos-abiertos.md`.

Sin prueba, de la revisión de calidad (no urgen): los límites del disparador (cerrar uno ya cerrado, la suspensión de otro residente en la misma transacción, `PROTOCOLO_URGENTE_MEDICO` directamente en la base), el aviso con un ámbito limitado a otros residentes o con otros perfiles, la suspensión mezclada muchas veces con otras escrituras reales, el borde exacto de los 7 días y la hora en Canarias.

### Aviso de baja y cierre por baja (2.1 B y 2.2 B, 2026-12-20) — hecho

Script `0139`. CJ lo pidió el 2026-12-17 (`bajas-ingresos-y-basal-cj`); Orlando decidió el diseño el 2026-12-20, tras la lectura de `dpo-residapp` (`docs/privacidad/cierre-por-baja-lectura-dpo.md` y `antes-de-datos-reales.md`, apartado 25). Recorrido en local, en Chrome, en claro, en oscuro y a 375 px, y en Azure dev el 2026-12-20 con las cuentas `-orlando`, sin fallos (Inicio de cada perfil, «Bajas que esperan», cierre por baja sin comunicar, detalle del episodio cerrado y baja con «Otro motivo» del residente ficticio «Prueba Manual Baja»).

1. **El aviso:** en «Dar de baja», si quedan episodios abiertos, Administración pulsa «Avisar a Enfermería y Medicina». Guarda quién y cuándo, sin el motivo de la baja (la tabla no tiene ninguna
   columna de texto). Se puede retirar; caduca a los 30 días («Volver a avisar»); termina con la baja. No se da si el residente está suspendido ni hace falta por fallecimiento.
2. **Quién lo ve:** Enfermería y Medicina, en su Inicio («Bajas que esperan a que cierres episodios»), solo si les quedan episodios suyos de ese residente que puedan cerrar. Al trasladar al residente,
   sus episodios abiertos se van con él y el aviso pasa a la unidad nueva. Administración solo ve en «Requiere atención» cuándo ya puede dar la baja y los avisos caducados.
3. **El cierre por baja:** «Baja que espera» y «Cerrar por baja», sin valoración, con un motivo obligatorio de 300 caracteres como mucho (ayuda de `dpo-residapp`) y la decisión de comunicación a la
   familia de cualquier cierre. Enfermería cierra lo que ya cerraría más los pendientes de valorar; Medicina, lo suyo más los escalados sin coger; también los registrados después del aviso, aunque
   sean Prioritarios, porque lo decide quien cierra viendo el cambio (Orlando, 2026-12-20, tras la revisión de calidad). Cierra aunque queden indicaciones sin cumplir, que
   salen de las listas y se quedan dentro del episodio (desde el 2026-12-21 lo dice el detalle, en vez de ofrecer «Ir a Indicaciones»). No vale con un informe de derivación a Urgencias ni con el residente suspendido. No se puede deshacer.
4. **Qué queda:** la fila inmutable en `cierres_por_baja`, el episodio cerrado con `cierre_sistema_codigo = 'POR_BAJA'` y una fila de auditoría sin el motivo (`CLINICAL_EVENT_CLOSE_DISCHARGE`; el
   aviso, `DISCHARGE_NOTICE` y `DISCHARGE_NOTICE_WITHDRAW`). El motivo solo lo ven Enfermería y Medicina dentro del episodio; Dirección Clínica ve en su trazabilidad que se cerró por baja y quién.
5. **La base:** `TR_ea_transition_guard` solo admite el cierre con su fila en la misma transacción, de la misma cuenta, con un aviso vivo de menos de 30 días y sin informe de derivación.

Pruebas: `CierrePorBajaTests` (integración, 17: también un episodio Prioritario registrado después del aviso, otra unidad del mismo centro, un ámbito limitado a otro residente, el límite de los 30 días, la baja por fallecimiento con aviso y la retirada desde una pestaña antigua), `CierrePorBajaPagesTests` (funcionales, 9, con 18 casos: también Medicina de punta a punta, la trazabilidad de Dirección Clínica, la retirada con el residente suspendido o sin episodios y el aviso caducado en «Requiere atención»), `CierrePorBajaDocumentacionTests` (funcionales) y `DischargeNoticeTests` (unitarias).

Tras la revisión de calidad se arreglaron dos fallos: «Retirar el aviso» no salía con el residente suspendido ni cuando ya no le quedaban episodios, y retirar desde una pestaña antigua decía «Aviso retirado» aunque otra pestaña hubiera vuelto a avisar (ahora es un conflicto).

### Cancelar un borrador de basal cuando quien lo creó ya no puede firmarlo (D1-P05, 2026-12-18) — hecho

Script `0138`. Lo decidió Orlando el 2026-12-18, tras la lectura de `dpo-residapp` (`docs/privacidad/antes-de-datos-reales.md`, apartado 24). CJ lo confirmó tal cual el 2026-12-19 (`confirmaciones-rapidas-cj`, 1.5). Recorrido en Azure dev el 2026-12-18 con las cuentas `-orlando`: Administración quitó a la de Enfermería el permiso del primer basal, Medicina canceló el borrador, Enfermería vio el aviso y Dirección la fila sin el motivo; después se devolvió el permiso y se dio de baja al residente ficticio.

1. **Cuándo:** solo si desde la cuenta y el perfil que lo crearon ya no se puede firmar: cuenta desactivada, o sin ese perfil en el centro, sin la unidad del borrador o sin el permiso que toca. Mientras
   quien lo creó pueda firmarlo, quien aporta no lo cancela («No se puede acceder a esta operación.», como antes).
2. **Quién:** quien puede aportar, es decir, quien tiene en la unidad del borrador el permiso para crearlo. Vale también la misma cuenta con su otro perfil.
3. **Qué ve:** «Este borrador lo dejó abierto otra persona y ahora no puede continuarlo desde la aplicación. Si lo cancelas, habrá que crear uno nuevo.» No ve el nombre de quien lo creó ni la causa. Después
   ve «Cancelar borrador», con el motivo obligatorio (300 caracteres como mucho) y la ayuda «Escribe solo por qué hay que rehacer el borrador. No pongas nombres, ni datos de salud, ni motivos personales
   o laborales de ninguna persona.».
4. **Qué queda:** la marca `cancelado_por_creador_ausente` en el borrador, con quién lo canceló y el motivo, y una fila de auditoría `BASELINE_DRAFT_CANCEL_ABSENT` sin el motivo. Sale en la trazabilidad
   de Dirección Clínica («Borrador de basal de otra persona cancelado»), con quien lo hizo y sin el motivo. Quien lo creó, si sigue entrando, ve en la ficha del residente durante 14 días «Tu borrador de
   basal de este residente lo canceló otra persona el [fecha], porque desde tu cuenta ya no se podía firmar.», con el mismo aviso que ya había para el traslado.
5. **La base:** exige la marca, que cancele otra cuenta u otro perfil (de Enfermería o Medicina) y el motivo corto. Que quien lo creó ya no puede firmar lo comprueba la aplicación, dentro de la misma
   transacción, como el resto de permisos.

Pruebas: `Si_quien_lo_creo_ya_no_puede_firmarlo_lo_cancela_quien_puede_aportar` (las cuatro causas) y `La_cancelacion_por_otra_persona_pide_el_permiso_y_un_motivo_corto` (integración);
`La_trazabilidad_de_Direccion_ensena_quien_cancelo_un_borrador_del_basal_ajeno` (integración); `BorradorDelBasal_SiQuienLoCreoYaNoPuedeFirmarlo_LoCancelaQuienPuedeAportar_ConLaAppEntera` (funcional).

### Aportar a un borrador de basal ajeno (2026-12-18) — hecho

CJ, 1.2 A del 2026-12-17 (y 2.1 a 2.3 del 2026-10-06). Sin script SQL. Decisiones de Orlando (2026-12-18):

1. **Quién aporta:** quien tenga, en la unidad del borrador, el permiso que haría falta para crearlo («Basal inicial (al alta)» si es de alta; «Reevaluar el basal» si no). `BASELINE_DRAFT_CONTRIBUTE`
   sigue sin usarse como permiso. Vale también para la misma cuenta con su otro perfil. Firmar y cancelar, solo quien lo creó (como siempre; la base lo exige).
2. **Qué ve quien lo creó:** «Cambiada por [nombre] ([perfil]) el [fecha] a las [hora].» (en el Barthel, «Cambiado por…») en «Estado basal» y en la confirmación, que además avisa antes de firmar. Solo antes de
   firmar; quien aporta no ve nombres, y la versión firmada tampoco. Se aparta de «perfil sin nombre» (2026-12-17): `dpo-residapp` lo ve admisible con condiciones (`docs/privacidad/antes-de-datos-reales.md`, apartado 23).
3. **Registro sin cambiar la base:** cada área y el Barthel guardan quién los guardó por última vez (ya existía) y cada aportación deja una fila de auditoría `BASELINE_DRAFT_CONTRIBUTE` sin contenido (qué
   parte y qué borrador). No entra en la trazabilidad clínica de Dirección, que enseña nombres.
4. **Pruebas que cambian:** en `BorradorBasalProteccionesTests`, las filas «otra cuenta» y «otro perfil» pasan a «… sin el permiso» (siguen rechazadas); otra prueba comprueba que con el permiso se guarda.

Decidido en la sesión, sin preguntar: lo que otra persona guardó mientras se tenía abierta un área o el Barthel no se pisa (`BASELINE_DRAFT_PART_CHANGED`); la pantalla la vuelve a abrir como está ahora y lo
dice. Con el visto bueno de Orlando, crear el borrador con la pantalla abierta de antes dice «No se ha creado: mientras tenías abierta esta pantalla, se ha empezado otro borrador…» en lugar de «Revisa los datos de
la operación.» (era un aviso abierto).

Pruebas: `Con_el_permiso_otra_persona_aporta_…` y `Lo_guardado_por_otra_persona_mientras_estaba_abierto_no_se_pisa` (integración); `BorradorDelBasal_DeOtraPersona_ConElPermiso_SeAporta_…`,
`BorradorDelBasal_UnAreaGuardadaPorOtraPersona…` y `BorradorDelBasal_CrearloConLaPantallaDeAntes_…` (funcionales).

Revisado después (Orlando, 2026-12-18), y se deja como está:

- Si la cuenta que aportó no tiene nombre, quien creó el borrador ve su identificador de acceso («Cambiada por almendros-medicina (Medicina)…»), como en el resto de la app. Solo pasa con cuentas antiguas o
  sembradas a mano: la app exige el nombre al crear o renombrar una cuenta de personal.
- Si alguien guarda un área, vuelve con «Atrás» y la envía otra vez, no se guarda y dice «No se ha guardado: mientras lo tenías abierto, se ha vuelto a guardar…», aunque quien guardó fuera esa misma
  persona. Le enseña cómo está ahora y puede volver a guardar. El doble clic ya lo frena la app.

### Motivo y permiso del basal (2026-12-17 y 2026-12-18) — hecho

Detectado al hacer que el motivo encaje con el basal (#668: «Alta» solo sin basal firmado; los otros dos, solo con él). Sin script SQL.

1. **Borradores anteriores al arreglo: no hay ninguno.** La regla se aplica al crear el borrador, no al firmarlo (`SqlBaselineRepository.SignDraftAsync`). Consultado Azure dev el 2026-12-18 (solo lectura y recuentos, con la autorización
   de Orlando y el administrador de Entra, que ve todos los centros): 4 borradores, todos firmados y ninguno activo. Ya no pueden aparecer: solo hay un borrador activo por residente (`UX_bd_active`), y el basal vigente
   solo se escribe al firmar y no se puede borrar (`TR_rcb_no_delete`). Cerrado sin código, como se proponía. Los cinco de `ResidAppPruebas` son de pruebas antiguas y no importan.
2. **El basal solo se ofrece con el permiso que toca** (decisión de Orlando: la frase en lugar del botón). Reproducido antes en Medicina, en los dos sentidos, con una prueba temporal: el botón salía y, al crear el borrador,
   decía «No se puede acceder a esta operación.». Ahora `CanManageBaselineAsync` recibe si hay basal firmado (`TieneBasalVigente`, que ya viene con el residente) y prueba solo el motivo que toca; Orlando aceptó añadir ese
   dato en las tres llamadas de `ResidentBaselineApplicationServiceTests`. Sin el permiso, las dos fichas y la pantalla del borrador dicen «Para crear (o reevaluar) el basal hace falta el permiso «…»: pídeselo a
   Administración.» (`Views/Shared/_PermisoBasalQueFalta.cshtml`). En la ficha de Enfermería es una lectura nueva: si falla, «No se ha podido comprobar si puedes preparar el basal de este residente. Vuelve a intentarlo.».
3. **Borrador que no se puede abrir** (decisión de Orlando: ahora, no con «Aportar a un borrador ajeno»; y con el perfil, como pidió CJ en la prueba 5 de la guía 3). Sin borrador propio, la pantalla del
   borrador lee el perfil con el que se empezó el activo (`FindActiveDraftProfileAsync`) y, si lo hay, dice «Ya hay un borrador activo de Enfermería (o Medicina) para este residente. Mientras siga abierto no se
   puede crear otro.» sin ofrecer crearlo; nunca dice quién. Vale también para la misma cuenta con el otro perfil. Si no puede comprobarlo, lo dice y tampoco lo ofrece. «Aportar a un borrador ajeno» (CJ, 1.2) se
   construyó sobre esta pantalla el 2026-12-18 (apartado anterior).

Pruebas: `Basal_SoloSeOfreceConElPermisoQueToca_…`, `BorradorDelBasal_DeOtraPersona_…` (y que al cancelarlo ya se puede crear), `BorradorDelBasal_PropioConOtroPerfil_…`,
`BorradorDelBasal_SiNoSePuedeComprobarElPermisoOSiHayOtro_…`, `FichaDelResidente_SiNoSePuedeComprobarElPermisoDelBasal_…` y la fila de Enfermería de `FichaDelResidente_SiUnAvisoOUnPermisoNoSePuedenLeer_…`;
las doce filas que cambian de comportamiento fallan sin el arreglo. Visto en el navegador en local (claro, oscuro y 375 px), con el texto anterior del aviso.

### Respuesta de CJ del 2026-10-25, por construir

- **Motivo con lista cerrada (CJ, 2026-10-28, 3.2 B) — hecho, script `0079`:** la petición se hace eligiendo una finalidad (revisión de continuidad asistencial, revisión de una incidencia o reclamación asistencial, verificación de trazabilidad documental u «Otro motivo») y, si se quiere, un texto breve de hasta **150 caracteres** (recomendación del agente DPO; lo fija CJ), obligatorio solo con «Otro motivo». `declaraciones_historial_traslado.proposito_codigo` (nulo en las anteriores); `motivo` guarda la etiqueta y, si lo hay, el texto (`TransferHistoryRequest.Normalize`), así que el `NOT NULL` y las filas de lectura siguen igual. CJ aceptó que no haya límite de antigüedad (3.1) y la lista de Dirección (3.3, en `pendientes-direccion.md`). **Mejoras del DPO que siguen sin hacer:** que las lecturas no copien el texto libre (lo copian), registrar las peticiones rechazadas y la vía de purga (espera el plazo legal).
- **Tras un traslado entre unidades** (`docs/pendientes-cj/confirmaciones-tercera-tanda-cj.respuestas.json`, 5.2 C) — **hecho el 2026-10-28, script `0077`:** la unidad de destino **ve los
  episodios ya cerrados del residente solo si lo pide, indicando un motivo** que queda en la auditoría (como la declaración de acceso de Dirección).
  - **Decisiones de Orlando (2026-10-26):** abre **Historial, Línea temporal y Detalle** (solo lectura) de los cerrados anteriores al traslado, **no el PDF de derivación**; motivo de hasta 300
    caracteres; la petición **vale 1 hora, por cuenta y residente**, y termina al cambiar de residente, de perfil o de ámbito o al cerrar sesión; Enfermería y Medicina (Medicina conserva su regla de
    escalados y propios); el origen no cambia. **Suposiciones mías:** el bloque solo se ofrece si hay algún cerrado que abrir (se cuenta, sin mostrar contenido); cada lectura se audita
    (`TRANSFER_HISTORY_READ`, con el motivo) en su propia transacción **antes** de entregar, además de la fila de la petición.
  - **Cómo está hecho:** tabla inmutable `declaraciones_historial_traslado` (solo crear y terminar; RLS por centro), `SqlChangeInboxDirectory.TransferHistoryScopedEventsFrom` (la regla de las bandejas
    para eventos **cerrados** de una unidad desde la que se trasladó al residente después de cerrarse, estando el residente ahora en una unidad del ámbito y con la petición vigente; cubre A→B→C),
    `ListClosedEventsAsync`/`ListTimelineAsync`/`FindAsync` con `transferDeclarationId` opcional (la escritura nunca la pasa: la unidad anterior sigue sin poder escribir), `SqlTransferHistoryAccess` y
    `TransferHistoryAccess` (pedir y contar), cookie `residapp_transfer_history` (solo el id; se borra con la de Dirección) y `EndAccessDeclarationsAsync` que también termina estas peticiones.
    Pantalla: bloque «Episodios cerrados de la unidad anterior» en Historial y Línea temporal (`_HistorialUnidadAnterior`), marca «De una unidad anterior», aviso de solo lectura en el detalle y sin
    corregir/rectificar ni PDF.
  - **Privacidad (agente `dpo-residapp`, 2026-10-28):** admisible con condiciones; hecho en pantalla: advertencia junto al motivo (sin datos de salud ni nombres), aviso de 1 hora y de que
    Dirección puede revisar las lecturas, motivo visible para Dirección en la trazabilidad. **Borradores en `docs/privacidad/historial-tras-traslado-01…06`** (registro de actividades, nota de EIPD,
    información a residentes y personal, procedimiento de revisión de `TRANSFER_HISTORY_READ`, conservación del motivo y purga, nota retroactiva de `0075`/`0076`); **los valida una persona (DPO real o
    abogado) antes de usarlos con datos reales**, y cada uno deja sus decisiones abiertas (conservación, revisor y frecuencia, base jurídica del registro de accesos, autoridad de control).
  - **Mejoras que el agente propone y no están hechas (decidir con Orlando/CJ):** (1) una vista de Dirección con todas las peticiones del periodo (hoy solo ve las lecturas residente por residente y tras
    su propia lectura declarada); (2) motivo con lista cerrada más texto corto opcional, y que las filas de lectura no repitan el texto libre (facilita la purga); (3) anotar las peticiones rechazadas;
    (4) límite de antigüedad de los episodios accesibles (pregunta para CJ); (5) vía de purga (seudonimizar el texto del motivo con constancia, como `0075`); (6) auditar la consulta de Calidad de proceso
    de `0076` (muestra nombre del residente y tipo de hito) o documentarlo en la EIPD.
  - **Tests:** `HistorialTrasTrasladoTests` (integración, 5) y el funcional `UnidadDeDestino_PideLosEpisodiosCerradosDeLaAnterior_ConMotivo_ConLaAppEntera`.

En el orden propuesto de construcción:

1. **Historia 11 (común con Medicina): no queda ningún bloque pendiente.**
   - ~~Línea temporal para Dirección Clínica~~ — **hecha el 2026-10-07** (DIR-06 y DIR-07, sin script, en `/Baseline/Direction`): lectura condicional y auditada, con finalidad y declaración; ver `pendientes-direccion.md`, bloque 2.

Huecos de lo ya construido:

- **Derivación a Urgencias (historia 6, bloque 2):**
  - **Firmante:** desde el 2026-10-01 (`0023`), el PDF muestra el nombre visible de la cuenta, su perfil y su
    identificador. Las cuentas a las que Administración aún no ha puesto nombre siguen saliendo solo con perfil e
    identificador. Los PDF ya firmados no cambian: el nombre es el que tenía la cuenta al firmar.
  - **PDF generados a la vez (corregido el 2026-10-01):** PDFsharp/MigraDoc comparten estado de fuentes entre documentos, y
    dos firmas simultáneas podían dejar una palabra de un título sin negrita. `ReferralReportPdfRenderer` genera ahora los PDF
    de uno en uno (test `ReferralReportPdfRendererTests`). Los PDF firmados antes no se tocan: son inmutables.
  - **Sin corrección:** un informe firmado no se corrige ni tiene nueva versión (la política provisional de
    COR-01/02 solo habilita las valoraciones).
  - **Contacto familiar:** desde el 2026-10-01 la pantalla muestra el contacto urgente que designa Administración y
    precarga «A quién se llama» con él (ver `pendientes-administracion.md`); se sigue guardando como texto, sin enlace al
    familiar.
  - **«Comunicaciones» (CJ, 2026-10-06; hecho el 2026-10-07, script `0037`):** CJ eligió incluirlo en el informe, y matizó que el campo donde se
    explica lo ocurrido y el motivo es el «Motivo» (que ya existe), no «Comunicaciones»; este se deja para anotaciones de contacto («Contacto
    telefónico con SEM a las 18 h. Avisamos a los familiares del traslado»). **Suposición mía, sin confirmar:** es un campo propio del informe
    (`informes_derivacion.comunicaciones`, opcional, hasta 4000 caracteres; sección «Comunicaciones» no automática), y NO se copia el campo
    «Comunicaciones» de la valoración (que solo existe en Enfermería) ni los contactos del protocolo. Los informes firmados antes quedan sin él. Preguntado en
    `docs/pendientes-cj/archivados/aclaraciones-respuestas-cj.html` (4.1: un apartado propio que escribe el profesional, confirmado). Tests: `Derivacion_LasComunicacionesQueEscribeElProfesional_ViajanEnElInformeFirmado`
    y `Informe_ConComunicaciones_…`.

- **Seguimiento (historia 4)**: desde el 2026-10-01 (script `0028`) el equipo entrante de una transferencia se elige entre los equipos activos de la unidad
  del evento (los crea Administración) y se guarda su vínculo y su nombre; ya no es texto libre, y sin equipos activos no se puede transferir. Las
  transferencias anteriores conservan su texto. El equipo responsable sigue siendo la Enfermería de la unidad del evento. La fecha prevista es solo
  fecha (sin hora) y vence al día siguiente. Desde el 2026-10-02 la recepción solo la confirman los miembros vigentes del equipo entrante; si el equipo no
  tiene miembros (o la transferencia es anterior a `0028`), la confirma cualquiera del ámbito. Sigue sin mirar el turno planificado: **CJ respondió el 2026-10-07
  (`continuidad-supervision-comunicacion`, tema 1) que el equipo entrante **no** se propone según los turnos: se elige a mano entre los equipos de la unidad, como ahora (1.2, opción B). Sobre quién confirma la recepción (1.1) CJ no eligió opción: pidió una **bandeja de seguimientos común por unidad** para Enfermería y otra para Medicina, con bandejas personales para un futuro (calendario de turnos con personas; ver `pendientes-administracion.md`, «Guardado para el futuro»). **Sigue sin confirmar** si le vale la regla actual (solo miembros del equipo entrante).
- **Comunicación familiar (historia 3)**: solo se guarda la comunicación preparada, pendiente de
  aprobación. Quedan para Portal Familiar / Administración: aprobarla o volver a editarla (ENF-15), la
  audiencia autorizada (ENF-14), el momento de publicación y la publicación. `comunicaciones_familiares`
  es hoy inmutable (`TR_cf_immutable`); la aprobación tendrá que sustituir ese trigger por una guarda de
  transiciones. Queda por decidir con CJ quién aprueba (el PRD, ENF-12, dice que Enfermería "puede
  aprobar el texto familiar separado"). Preguntado en `docs/pendientes-cj/archivados/continuidad-supervision-comunicacion.html` (tema 5).
- Los borradores de valoración anteriores a `0009` solo tienen una versión (su contenido en ese momento):
  las versiones intermedias previas no se guardaron.
- **Rangos de referencia de constantes (fase 1 hecha; valores de CJ incorporados el 2026-10-07)**: CJ respondió el
  2026-10-06 (`docs/pendientes-cj/archivados/rangos-referencia-constantes.respuestas.json`) y aclaró el 2026-10-07
  (`docs/pendientes-cj/archivados/aclaraciones-respuestas-cj.respuestas.json`). Valores iguales para todos los centros por ahora:
  temperatura 36–36,9 (un decimal: avisa desde 37,0); PA 90–139 / 60–89; FC 60–100; FR 12–20; SatO₂ 95–100; glucemia 70–120.
  **Hecho:** botón «Cargar valores sugeridos» en la pantalla de rangos (`VitalSignReferenceRanges.Suggested`; rellena el formulario sin
  guardar, quien tiene el permiso lo revisa y guarda por el camino de siempre, con historial); la SatO₂ con oxigenoterapia se avisa con el
  mismo rango indicando el flujo (`VitalSignAlert.OxygenFlowLpm`); el campo de flujo de O₂ solo aparece al elegir «Oxigenoterapia».
  **Retirado el 2026-10-07 por decisión de CJ:** el aviso visual de temperatura de la Auxiliar (`AuxiliarTemperatureAlerts`, >37 / >38) y la regla
  «>37 en varias ocasiones seguidas»: basta el rango (CJ: «se debe correlacionar con la situación clínica»). Rangos por residente (constantes
  basales): futuro; cuando existan, Enfermería y Medicina podrán guardar los habituales de cada paciente. Decisiones del 2026-09-28 — aviso
  solo visual, que no bloquea ni cambia clasificación, prioridad ni desenlace; rangos por centro fijados en
  la pantalla "Rangos de referencia de constantes" (`RangosReferenciaController`) con el permiso
  `REFERENCE_RANGES_MANAGE`, que la BD solo deja conceder a Dirección/Coordinación Clínica
  (nunca Administración, ADM-29); historial inmutable de cada cambio; rangos por residente en una segunda
  fase. Script `0008`. En desarrollo tiene el permiso `dev-integrado-direccion` (seed del escenario
  integrado). Pendiente de CJ (lo recoge
  `docs/pendientes-cj/archivados/rangos-referencia-constantes.html`,
  que CJ completa con los valores y las respuestas a las preguntas abiertas):
  - Fijar los valores en la pantalla en cada centro real (CJ: «una vez concretado el uso en un centro»); sin ellos no se muestra ningún aviso.
  - Decidir a quién se concede el permiso en cada centro real. Desde el 2026-10-01 lo concede Administración en
    Usuarios (pantalla de cada perfil, solo a Medicina o Dirección Clínica).
- **Rangos de referencia por residente (fase 2, pendiente; fuera del mínimo producto)**: excepciones individuales (p. ej. objetivo de
  SpO2 88-92 % en EPOC). CJ (2026-10-06): sería lo ideal pero no entra en el mínimo producto salvo que sea sencillo; formarían parte del
  estado basal, cambian con el tiempo, los podría fijar Enfermería pero preferiblemente Medicina, y depende del centro (en algunos, Medicina no tendrá tiempo).
  Sin construir.
- Historia 9: la aportación de otro profesional autorizado a un borrador ajeno. **Construida el 2026-12-18** («Aportar a un borrador de basal ajeno», arriba); no usa el permiso
  `BASELINE_DRAFT_CONTRIBUTE`: aporta quien tiene el que haría falta para crear ese borrador (Orlando). **CJ respondió el 2026-10-06** (`decisiones-direccion-basal-derivacion`, tema 2): una aportación es un cambio directo en una respuesta del borrador, con registro de quién cambió qué y visible para el autor antes de firmar (2.1, A); se puede aportar sobre las nueve áreas y el Barthel (2.2, A); pueden aportar Enfermería y Medicina (2.3, texto libre); y una aportación a un basal ya firmado no debería firmarla quien la creó. **Aclarado por CJ el 2026-12-08** (`bajas-firma-basal-y-colores-cj`, 2.1, retirado; el detalle se preguntó en `bajas-ingresos-y-basal-cj`, tema 1, también retirado; no se refería a una segunda firma): se crea el borrador y se firma; después, otra persona autorizada que vea un cambio puede **editar ese basal ya firmado** y solo lo observado, sin repasarlo entero; consta como firmante la última que lo modificó, como en un repositorio de código. **Resuelto por CJ el 2026-12-17** (`bajas-ingresos-y-basal-cj`, 1.1 A y 1.2 A): cambiar un basal firmado es una reevaluación que empieza con una copia del vigente, también del Barthel, y se firma como versión nueva; lo firmado antes no se toca, así que no contradice el flujo. **Construido, sin script SQL:** lo copiado y no cambiado conserva autor, fuente y fecha (en los campos «sustituta», que ya existían), y se ve al firmar y en la versión firmada, con el perfil y la fecha de quien lo anotó, sin su nombre (Orlando, 2026-12-17). `dpo-residapp` lo ve admisible en desarrollo; antes de datos reales, el DPO real debe validar que esa autoría por área cumple el art. 9.3 de la Llei 21/2000. La aportación a un borrador ajeno (1.2) se construyó el 2026-12-18.

Al construir cada historia, actualizar el Manual de usuario (`src/ResidApp.Web/Views/Home/Manual.cshtml`),
sección "Próximamente".
