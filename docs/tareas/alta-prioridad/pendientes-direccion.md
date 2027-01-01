# Pendientes del vertical Dirección / Coordinación Clínica

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

Estado al 2026-10-01 (tras los bloques 1 y 4). Historias de referencia: [`docs/historias-usuarios/direccion-coordinacion-clinica.md`](../../historias-usuarios/direccion-coordinacion-clinica.md).
Flujo: [`supervision-clinica-direccion.md`](../../flujos-clinicos/supervision-clinica-direccion.md); wireframe
[`direccion-coordinacion-clinica.md`](../../bocetos-pantallas/wireframes-funcionales/direccion-coordinacion-clinica.md).

## Hecho

- **«Requiere atención» en el Inicio de Dirección (2026-11-27, sin script; historia 1; fase 3 de la especificación de dashboards)** — cuatro líneas
  (protocolo urgente activo, prioritario sin valorar, seguimiento pendiente, indicación no realizada) que cuentan episodios y enlazan a
  `Direccion/Pendientes?tipo=…` (tipo nuevo `PrioritarioSinValorar`). Si falla la lectura, ni ceros ni «no tienes unidades». La lista y el detalle usan
  ya fecha **y hora** para «pendiente», y marcan «Residente suspendido» (sus episodios siguen contando; decisión de Orlando). Fuera, por decisión de
  Orlando: hitos fuera de plazo. **No es un fallo:** un seguimiento de Enfermería escalado a Medicina no sale como seguimiento en el Inicio ni en la
  lista porque CJ lo confirmó así (confirmaciones de la segunda tanda, 4.3, 2026-10-10: consta como escalado); los indicadores sí lo siguen contando.
  Pruebas: `DireccionAvisosPagesTests`, `DireccionSupervisionTests` y `SupervisionPendingRulesTests`. Se prueba en la guía 4 de CJ, prueba 1 (versión
  2026-11-28). Falta: el aviso de episodios antiguos (umbral de CJ, preguntado el 2026-12-10; desde el 2026-12-14 en `docs\pendientes-cj\avisos-direccion-clinica-cj.html`; contestado el 2026-12-30, sin tratar) y lo anotado en `avisos-abiertos.md`.
- **Publicar comunicados a la familia antes de hora (CJ 5.3 de las confirmaciones de la segunda tanda, 2026-10-10; sin script)** — Dirección Clínica
  puede publicar un comunicado antes de su hora (`Direccion/Comunicados` + `PublicarComunicado`, `FamilyCommunicationPublicationApplicationService`),
  además de Administración. Es, con publicar una corrección o retirar un comunicado ya publicado (script `0053`, `FAMILY_COMMUNICATION_CORRECTIVE` y `FAMILY_COMMUNICATION_WITHDRAW`), la **única acción de escritura** de este perfil (el resto sigue en solo lectura). Alcance: los eventos de sus unidades y
  residentes (`DirectionScopedEventsFrom`, con la restricción por residente si la tiene); no hace falta permiso ni declaración de acceso clínico porque no
  se lee contenido clínico, solo el texto aprobado del comunicado, sin el nombre de quien lo preparó. Auditoría `FAMILY_COMMUNICATION_PUBLISH_NOW` con
  el perfil `DIRECCION_CLINICA`. Con un residente sin contacto urgente, el hito «llamada a la familia» de la calidad de proceso no se mide (CJ 2.1).
  Sobre 4.2 (cierre del episodio): `IProcessQuality` no cambia; un episodio con indicaciones sin cumplir ya no se cierra, salvo por fallecimiento o
  protocolo urgente (ver `pendientes-medicina.md`).
- **Bloque 1 (supervisión operativa, solo lectura; DIR-01 a DIR-04, DIR-17; historias 1, 2 y 8)** — 2026-09-30.
  - **Qué hace:** inicio de Dirección (`/Direccion`) con los contadores por unidad del ámbito y su denominador (episodios abiertos,
    sin valorar, en valoración, escalados, seguimientos y vencidos, indicaciones pendientes y no realizadas, protocolos urgentes);
    `/Direccion/Pendientes` con la lista de episodios abiertos, filtrable por tipo de pendiente y unidad; `/Direccion/Episodio` con el
    detalle operativo (estado, origen, seguimiento, hitos por perfil y hora); `/Direccion/Ambito` con el centro, las unidades y los
    permisos vigentes del ámbito. La tarjeta del inicio convive con la consulta auditada del basal, que ya existía.
  - **Decisiones del usuario (2026-09-30):** alcance = panel + pendientes + detalle operativo + mi ámbito; se muestra el nombre del
    residente y la unidad, nunca la observación ni texto clínico.
  - **Suposiciones aprobadas con el plan:**
    - basta un ámbito activo de `DIRECCION_CLINICA`, sin permiso ni auditoría (la matriz de permisos da «Ver panel de supervisión
      clínica» y «Abrir detalle operativo de episodio» a Dirección);
    - «cierres pendientes» = episodios abiertos (estado distinto de `CERRADO`), y el denominador de cada unidad son sus abiertos;
    - no hay equipos ni turnos (Administración): el detalle dice que el responsable es el equipo de la unidad.
  - **Implementación:** sin script. `ISupervisionDirectory` / `SqlSupervisionDirectory` (predicado de ámbito propio, gemelo de
    `SqlChangeInboxDirectory.ScopedEventsFrom`, que fija Enfermería y Medicina) y `DireccionApplicationService`, que exige un ámbito
    activo de la cuenta con perfil Dirección. Los tipos de supervisión (`SupervisionEpisode`, `SupervisionMilestone`) no tienen ningún
    campo de texto clínico: lo comprueba un test por reflexión. Un episodio cerrado, ajeno o inexistente da el mismo mensaje neutro.
  - **Tests:** `DireccionSupervisionTests` (integración).
- **Bloque 4 (indicadores agregados, evolución e informe imprimible; DIR-08, DIR-09, DIR-10, DIR-16; historias 4 y 7)** — 2026-10-01.
  - **Qué hace:** `/Direccion/Indicadores?desde=&hasta=` (tarjeta «Indicadores e informe de actividad» del inicio). Para cada unidad del
    ámbito y en total, como «n de m»:
    - **actividad:** episodios registrados en el periodo (por origen y prioritarios) y cerrados en el periodo;
    - **escalados y urgencias:** de los registrados, escalados, con protocolo urgente y con informe de derivación firmado;
    - **indicaciones médicas** emitidas en el periodo: leídas, realizadas, no realizadas y sin resolver;
    - **continuidad (DIR-09):** transferencias de seguimiento de Enfermería y de Medicina, y cuántas tienen la recepción confirmada.

    Debajo, la evolución mes a mes (DIR-10), con los meses de los extremos recortados al periodo. La página explica cómo se cuenta
    cada indicador. «Imprimir / guardar como PDF» es el informe de actividad (DIR-16): una cabecera de informe y estilos de impresión,
    sin menú ni formulario.
  - **Decisiones del usuario (2026-10-01):**
    - los cuatro grupos de indicadores, por unidad y en total, nunca por profesional;
    - periodo con «desde» y «hasta» (por defecto, los últimos 30 días, hoy incluido; máximo 366) y evolución mes a mes;
    - el informe es la versión imprimible de la página, sin librerías ni descargas.
  - **Suposiciones aprobadas con el plan:**
    - un episodio entra en el periodo por su registro; los escalados, protocolos y derivaciones cuentan lo que le pasó después, hasta
      hoy, y las indicaciones se muestran con su estado de hoy;
    - sin porcentajes, metas ni colores de alerta, para que nada parezca un juicio automático (DIR-08);
    - sin permiso ni auditoría, como el bloque 1: no entrega contenido clínico ni datos de personas (matriz: «Ver indicadores
      agregados» y «Generar informes agregados», SI para Dirección).
  - **Implementación:** sin script. `SqlSupervisionDirectory.ListIndicatorFactsAsync` (la regla de ámbito del bloque 1, extraída a
    `ScopedEventsFrom`/`ScopedEventsWhere`, sin el filtro de abiertos) devuelve hechos con solo unidad, códigos y fecha: ni texto, ni
    residente, ni cuenta. `SupervisionIndicatorRules.Aggregate` (función pura) los cuenta por unidad, en total y por mes.
    `DireccionApplicationService.ReadIndicatorsAsync` exige el ámbito de Dirección y rechaza un periodo imposible.
  - **Tests:** `SupervisionIndicatorRulesTests` (unitarios), `IndicatorPeriodFilterTests` (funcionales) y los `Indicadores_…` de
    `DireccionSupervisionTests` (integración, con la comprobación por reflexión de que los tipos no tienen texto ni identificadores).

## Pendiente

### Respuestas de CJ del 2026-10-25, por construir

De `docs/pendientes-cj/confirmaciones-tercera-tanda-cj.respuestas.json` y `portal-familiar-confirmaciones-cj.respuestas.json`. Lo que confirma lo que ya hace la app (3.1 a 3.5:
una anotación por consulta, Dirección ve también las consultas de Dirección, ve el nombre de quien firma o corrige, ve los comunicados sin declarar, la tabla de frecuencia
está bien, y corregir o retirar un comunicado publicado sigue en manos de Administración y Dirección Clínica, portal 4.1) no cambia nada; las decisiones marcadas «mías, sin confirmar» en el bloque 2 que coinciden con estas respuestas quedan confirmadas.

- **Cuarta finalidad, «calidad asistencial»** (tercera 2.1) — **hecho el 2026-10-26, script `0076`:** da **solo datos agregados por unidad y periodo** (cumplimiento de hitos, indicadores), sin abrir la historia de
  ningún residente. Un caso concreto se abre con las finalidades que ya existen, con su declaración y su auditoría. Con esto se cierra el bloque 2.
  - **Decisiones de Orlando (2026-10-26):** no hay cuarta finalidad (`ClinicalDetailAccessPurpose` y `CK_dac_purpose` no cambian); es un **permiso nuevo `QUALITY_REVIEW`**, solo
    `DIRECCION_CLINICA`, que concede Administración. Sin él, `/Direccion/Indicadores` y `/Direccion/Calidad` no se abren ni se enlazan. **No se concede a las Direcciones que
    ya existen** (la semilla se lo da a las de los centros de prueba). **Suposición mía:** la consulta de cifras no se audita (como hoy).
  - **Cómo está hecho:** `ProfilePermissions.QualityReview` y su etiqueta; `DireccionApplicationService.ReadIndicatorsAsync`/`ReadProcessQualityAsync` lo comprueban con los permisos
    del ámbito y `SqlSupervisionDirectory.ListIndicatorFactsAsync`/`ListMilestoneFactsAsync` vuelven a comprobarlo contra `permisos_perfil` (`AccessDeniedException`); sin permiso, el
    controlador vuelve al inicio con un aviso, el inicio de Dirección no enseña las dos tarjetas y el camino de migas de Plazos no enlaza a Calidad. Script `0076`: `CK_pp_code` y `TR_pp_profile_catalog`.
  - **Tests:** `Calidad_SinElPermisoNoHayCifras_ConElPermisoSi_YRevocarloLoCorta` (integración: aplicación y SQL por separado, revocar, y la base solo lo admite en Dirección Clínica) y
    `IndicadoresYCalidad_SinElPermisoNoSeAbrenNiSeEnlazan_ConElPermisoSi_ConLaAppEntera` (funcional).
- **Cerrar un episodio con indicaciones que nadie va a cumplir** (tercera 5.1) — **hecho el 2026-10-26, script `0075`:** **solo Dirección Clínica, indicando un motivo** que queda en la auditoría con su nombre.
  Enfermería y Medicina siguen sin poder (`MEDICAL_INDICATIONS_PENDING`, CJ 4.2 de la primera tanda).
  - **Decisiones de Orlando (2026-10-26):** las indicaciones **no se tocan** (siguen «pendiente de lectura» o «leída» y los indicadores las cuentan sin resolver); basta el perfil (sin permiso
    configurable). **Suposición mía, sin confirmar con CJ:** el cierre lleva comunicación familiar «No comunicar» (Dirección no redacta comunicado) y solo existe si el episodio tiene indicaciones
    abiertas (no es un cierre libre). El motivo admite hasta 300 caracteres (el límite de `eventos_auditoria.justificacion`).
  - **Cómo está hecho:** tabla inmutable `cierres_excepcionales_direccion` (motivo, cuenta, hora, indicaciones abiertas), valor `DIRECCION_EXCEPCIONAL` en `cierre_sistema_codigo` y
    `TR_ea_transition_guard` (copia de `0042`) que solo admite ese cierre con la fila de **esa misma transacción** y alguna indicación abierta. `SqlSupervisionDirectory.CloseExceptionallyAsync`
    (transacción con `UPDLOCK`, regla de ámbito de Dirección repetida, cierra y audita `CLINICAL_EVENT_CLOSE_EXCEPTIONAL` con perfil `DIRECCION_CLINICA` y el motivo como justificación),
    `DireccionApplicationService.CloseEpisodeExceptionallyAsync` (`ExceptionalEpisodeClosure.NormalizeReason`), `DireccionController.CerrarEpisodio` y el formulario de `Direccion/Episodio` (solo si hay
    indicaciones abiertas, con casilla de confirmación). La trazabilidad clínica (DIR-14) lleva la acción y **muestra el motivo** (`ClinicalTraceabilityEntry.Reason`, solo en esa acción).
  - **Tests:** `CierreExcepcionalTests` (integración, 6: cierra con motivo, fila y auditoría, indicaciones intactas, trazabilidad; motivo vacío o de más de 300; solo Dirección del ámbito;
    sin indicaciones abiertas; Enfermería y Medicina siguen sin cerrar; la BD solo admite el cierre con su fila de la misma transacción y la fila es inmutable) y el funcional
    `Direccion_CierraUnEpisodioConIndicacionesSinCumplir_ConMotivo_ConLaAppEntera`.

- **Respuestas de CJ del 2026-10-28 a «Dirección y traslados» (`archivados/direccion-y-traslados-confirmaciones-cj`, 9/9) — hecho el 2026-10-28, script `0079`.** Confirmó 1.1 a 1.3 (el cierre excepcional no avisa a la familia, no toca las indicaciones y solo existe con indicaciones abiertas), 2.1 (el permiso `QUALITY_REVIEW` a los centros de prueba) y 3.1 (sin límite de antigüedad). Lo que cambió:
  - **Calidad de proceso, solo cifras (2.2 B):** `/Direccion/Calidad` ya no muestra la lista de episodios con nombre ni el enlace al detalle operativo; la lectura de Dirección ni siquiera lee el nombre (`ProcessMilestoneQueries.ListAsync(includeResidentName: false)`) y el informe sale sin `Exceptions`. Los avisos de Enfermería y Medicina no cambian.
  - **Constancia de quién consulta (2.3 B):** abrir Indicadores o Calidad escribe `DIRECTION_INDICATORS_VIEW` / `DIRECTION_QUALITY_VIEW` (sin residente ni unidad, tipo de recurso `DIRECTION_METRICS`), **una vez por apertura**: los formularios de periodo llevan `aplicado=true` y esas peticiones no auditan (suposición mía: un refresco con la URL ya filtrada tampoco). Se ven en la auditoría de Administración, categoría «Consultas de Dirección». Las pantallas dicen que sirve para detectar accesos indebidos, no para valorar el desempeño (condición del agente DPO).
  - **Lista de peticiones (3.3 B):** `/Direccion/PeticionesHistorial` (tarjeta en el inicio): quién, qué residente, cuándo, para qué y cuántas lecturas, sin contenido clínico, de residentes que están ahora en una unidad de su ámbito; sin permiso aparte; abrirla se audita (`TRANSFER_HISTORY_REVIEW`, antes de entregar la lista). Las lecturas llevan `eventos_auditoria.declaracion_id`; las peticiones anteriores a `0079` salen «sin dato». Sin ranking ni exportación (DPO).
  - **Motivo con lista cerrada (3.2 B):** ver `pendientes-enfermeria.md` («Tras un traslado entre unidades»).
  - **Cierre excepcional y derivación a Urgencias (cautela de 1.1):** no había nada que lo impidiera. Ahora `CloseExceptionallyAsync` lo rechaza si el episodio tiene protocolo urgente o informe de derivación, la vista no ofrece el formulario y `TR_ea_transition_guard` (reescrito en `0079`) lo repite. Prueba con el trigger desactivado: falla.
  - **Semilla de `QUALITY_REVIEW` (cautela de 2.1):** lista cerrada de cuentas (`almendros-direccion`, `almendros-orlando-direccion`, `varios-centros`, `varios-centros-orlando`) y no por patrón; prueba del ciclo revocar y volver a conceder.
  - **Privacidad (agente `dpo-residapp`, 2026-10-28):** admisible con condiciones; hechas las de código (mensaje de finalidad, texto corto de 150, sin ranking, auditoría previa a la lista, alcance por unidad). **Falta que una persona valide** (anotado en `docs/privacidad/antes-de-datos-reales.md`, apartado 5): base jurídica del registro de accesos, aviso por escrito a las Direcciones y al personal, quién revisa la lista y cada cuánto, y plazo de conservación.
  - **Tests:** `DireccionSupervisionTests` (Calidad sin nombre, constancia una vez por apertura, ciclo del permiso), `HistorialTrasTrasladoTests` (lista de peticiones y su ámbito), `CierreExcepcionalTests` (derivación en aplicación y base de datos), `TransferHistoryRequestTests` (unitarios) y los funcionales de Calidad y de la lista.

En el orden propuesto:

1. **Bloque 2 — lectura clínica auditada (historias 3 y 6; DIR-05, DIR-06, DIR-07, DIR-14, DIR-15):** detalle clínico con permiso, finalidad
   válida, ámbito y auditoría registrada **antes** de entregar el contenido; línea temporal (HIS-02, que reutilizaría `ReadResidentTimeline`),
   historial de eventos cerrados y correcciones y rectificaciones en solo lectura.
   **Decisión de CJ (2026-10-06, `docs/pendientes-cj/archivados/decisiones-direccion-basal-derivacion.respuestas.json`, tema 1) y mecanismo hecho el 2026-10-07 (script `0038`):**
   - **Finalidades de Dirección:** «Revisión de continuidad asistencial», «Revisión de una incidencia o reclamación asistencial» y
     «Verificación de trazabilidad documental» (`ClinicalDetailAccessPurpose`; la antigua `SUPERVISION_CLINICA` ya no se ofrece y solo
     sobrevive en las filas de auditoría anteriores). **La cuarta, «revisión de calidad asistencial», NO está:** CJ dice que debería pertenecer
     al perfil de Coordinación Clínica, pero en el modelo Dirección y Coordinación son el mismo perfil (`DIRECCION_CLINICA`); se añadirá cuando se decida cómo
     distinguirlas. **Respondido por CJ el 2026-10-07** (`docs/pendientes-cj/archivados/aclaraciones-respuestas-cj.html`, 3.1): se mantiene el perfil «Dirección / Coordinación Clínica» y la finalidad de calidad queda tras un **permiso específico** que Administración asigna según la designación del centro (no por el cargo de director). **Hecho el 2026-10-26 (script `0076`): el permiso `QUALITY_REVIEW`; no hay cuarta finalidad.**
   - **Justificación siempre:** texto breve (hasta 300 caracteres) en cada declaración, «sin copiar información clínica ni datos personales innecesarios»;
     se guarda en la declaración y en cada fila de auditoría (`eventos_auditoria.justificacion`).
   - **Una declaración por residente, 1 hora** (`AccesoClinico:DuracionMinutos` en `appsettings.json`, ajustable más adelante por centro): vale para
     todas las pantallas clínicas autorizadas de ese residente; termina al cambiar de residente, de perfil activo o de ámbito (`ProfileScopeController`),
     al cerrar sesión (`DevAuthController.Logout`) o al cumplirse la hora. Cada consulta escribe su propia fila de auditoría antes de entregar el
     contenido, y en cada petición se vuelven a comprobar el permiso y el ámbito. Tabla `declaraciones_acceso_clinico` (solo se crea y se termina; con seguridad por filas),
     cookie `residapp_clinical_access` (solo el id; SQL revalida todo), `ClinicalAccessDeclarations` (consultar la vigente y terminarlas).
     **Una fila por consulta (Orlando, 2026-12-26):** la deja pulsar «Consultar». Recargar, volver con «Atrás» o abrir otra parte de una línea temporal larga es la misma consulta
     y no deja otra, mientras su declaración siga vigente; con ella terminada no se enseña nada y se declara de nuevo. Cada consulta es de su declaración: otra posterior no la
     reabre. El basal se audita por versión: si después se firma otro, hay que consultar de nuevo. «Consultar» deja siempre su fila, también en el formulario que el navegador
     recupera tal como estaba al volver con «Atrás» (`Direction.cshtml` le da otra operación). Sustituye a la fila por cada parte y al margen de 2 minutos del mismo día.
     Motivo: esas filas eran iguales salvo la hora, no decían qué parte se vio y quitaban sitio en la trazabilidad (500 movimientos como máximo). Lo valida una persona experta
     antes de datos reales (`docs/privacidad/antes-de-datos-reales.md`, apartado 32).
     **El resultado tiene su propia dirección (Orlando, 2026-12-26):** el envío registra la lectura y redirige, así que recargar o volver con «Atrás» no pide confirmar el
     reenvío. Condiciones de `dpo-residapp`: esa dirección lleva residente, tipo de recurso, operación y parte de la línea temporal, nunca la finalidad ni la justificación, y
     solo repite una lectura ya hecha por esa cuenta (`RepeatOnly`), sin empezar otra. Los registros HTTP de Azure guardarían esas direcciones: están apagados (mismo apartado).
   - **DIR-05 hecho el 2026-10-07 (sin script):** `/Baseline/Direction` con «Basal vigente» muestra ahora el contenido de la versión vigente (nueve áreas y Barthel por
     ítem), con el parcial `_ContenidoVersionBasal` (el mismo de Enfermería/Medicina, `VersionBasal`). `ReadDirectionBaseline` devuelve `DirectionBaselineRead(Headers, Content)`: primero
     la lectura auditada («auditoría o nada», sin cambios en `ReadAsClinicalDirectionAsync`) y solo después `ReadVersionAsync` de la versión que acaba de auditar; «Historial de basal» sigue
     devolviendo solo cabeceras. `eventos_auditoria.tipo_recurso` no tiene `CHECK` de valores, así que no hizo falta script. **Decisión mía, sin confirmar:** el contenido de versiones
     históricas no se entrega aquí (llegará con DIR-15, versiones vinculadas). Test: `Direccion_LeeElContenidoDelBasalVigenteAuditado_ElHistorialSoloCabeceras_YSinPermisoNada`
     (falla si el historial entrega contenido). Comprobado por HTTP en local con un residente ficticio con basal firmado.
   - **DIR-06 y DIR-07 hechos el 2026-10-07 (sin script):** en el mismo `/Baseline/Direction`, dos tipos de recurso nuevos, «Línea temporal» (`RESIDENT_TIMELINE`) y «Historial de eventos cerrados»
     (`CLOSED_EVENTS_HISTORY`), con acciones propias en la política (`ResidentTimelineRead`, `ClosedEventsHistoryRead`: solo `DIRECCION_CLINICA` con `CLINICAL_DETAIL_READ`, finalidad y
     declaración). **Se audita el residente (una fila por lectura, `recurso_id` = residente), no cada evento** (decisión mía, sin confirmar). `ReadAsClinicalDirectionAsync` hace la
     auditoría con el mismo SQL y devuelve cabeceras vacías para estos tipos; solo entonces `ReadDirectionBaseline` pide `ListDirectionTimelineAsync` / `ListDirectionClosedEventsAsync`
     (`SqlChangeInboxDirectory`, con `DirectionScopedEventsFrom`, el gemelo de `ScopedEventsFrom` para Dirección: todos los eventos de las unidades y residentes del ámbito, sin la regla
     de Medicina; el SQL de la línea temporal y del historial se parametrizó por ese fragmento, sin duplicarse). Parciales `_LineaTemporalLista` y `_EventosCerradosLista`, compartidos con
     Enfermería y Medicina; sin `DetailAction` no hay enlaces a eventos ni al PDF (son de otros perfiles). Tests: `Direccion_LeeLineaTemporalYEventosCerrados_Auditados_ConTodosLosEventosDeSuAmbito`
     (falla con el ámbito de Enfermería). La línea temporal incluye el contenido clínico de los eventos (valoraciones, indicaciones, protocolo): es el detalle que pedía DIR-06.
   - **DIR-15 hecho el 2026-10-07 (sin script):** tercer tipo de recurso nuevo, «Correcciones y rectificaciones» (`ASSESSMENT_AMENDMENTS`, acción `AssessmentAmendmentsRead`), misma declaración y auditoría (una fila por lectura). Se construye en
     Application a partir de la línea temporal del ámbito de Dirección (`ResidentAmendmentHistory.From`, función pura): por cada valoración (Enfermería o Medicina, por evento) corregida o rectificada, el original (la última versión guardada), cada
     corrección (contenido corregido y motivo) y cada rectificación, y todos los basales firmados como versiones vinculadas (cabeceras de `ReadHistoryAsync`: vigente, «sustituye a la versión n», firmante, Barthel; nunca como edición). **Decisión de
     Orlando (2026-10-07): se ve el nombre de quien corrigió.** Cada hito lleva `TimelineEntry.AuthorName` (el `nombre_visible` de la cuenta, `0023`; sin nombre: «cuenta sin nombre registrado»), que solo se rellena si `ListDirectionTimelineAsync` se llama con `includeAuthorNames: true` (solo DIR-15; ni la línea temporal de DIR-06 ni las de Enfermería y Medicina lo llevan). Vista `_CorreccionesRectificaciones` y `_CamposHito`. Tests:
     `ResidentAmendmentHistoryTests` (3, unitarios) y `Direccion_LeeCorreccionesYRectificaciones_Auditadas_ConLosBasalesComoVersionesVinculadas` (falla sin las versiones del basal).
   - **DIR-14 hecho el 2026-10-07 (sin script):** cuarto tipo de recurso, «Trazabilidad clínica» (`CLINICAL_TRACEABILITY`, acción `ClinicalTraceabilityRead`), con la misma declaración y auditoría (una fila por lectura, que aparece la primera en la lista).
     `SqlChangeInboxDirectory.ListDirectionTraceabilityAsync` lee `eventos_auditoria` del residente (hasta 500 hitos, los más recientes primero, con aviso si hay más): hora, nombre visible de la cuenta (o «cuenta sin nombre registrado»), perfil, unidad,
     acción, recurso y, en las lecturas de Dirección, la finalidad (nunca la justificación ni texto clínico). **Solo las acciones de la lista cerrada `ClinicalTraceability.ActionCodes`** (39: eventos, valoraciones, indicaciones, seguimientos, protocolo urgente,
     derivación, llamadas y comunicaciones a la familia, basal y lecturas de Dirección); las administrativas (alta, familiares, permisos) tienen su auditoría en ADM-28 y no entran. Repite en SQL el ámbito de Dirección activo y que la unidad del hito esté
     concedida a él. Etiquetas en `ClinicalTraceabilityDisplay` (una acción nueva en la lista sin etiqueta hace fallar `ClinicalTraceabilityDisplayTests`). **Decisiones mías, sin confirmar:** qué acciones cuentan como «hitos clínicos» (lo anterior), incluir las
     propias lecturas de Dirección (útil para saber quién vio el expediente) y no mostrar la justificación. Test: `Direccion_LeeLaTrazabilidadClinica_Auditada_SoloConAccionesClinicas` (falla sin el filtro de acciones). No es un ranking: solo por residente, sin recuentos por persona.
   - **DIR-12, informe de derivación firmado, hecho el 2026-10-07 (sin script) — con lo que el bloque 2 queda completo salvo la 4ª finalidad:** quinto tipo de recurso, «Informes de derivación firmados» (`REFERRAL_REPORTS`, acción `ReferralReportsRead`),
     que lista los informes del residente (evento, fecha de firma, perfil y nombre de quien firmó; sin su contenido; sale de la línea temporal de Dirección con `includeAuthorNames`). Cada PDF se abre con `GET /Baseline/InformeDerivacion?residenteId=&eventoId=`
     (`DownloadDirectionReferralReport`, `SqlReferralReportRepository.DownloadAsDirectionAsync`): exige la declaración de acceso vigente del residente (la cookie `residapp_clinical_access`; sin ella o caducada, vuelve a la consulta con un aviso para declarar
     de nuevo) y la comprobación de la política; el SQL vuelve a exigir en una sola consulta cuenta activa, ámbito de Dirección, permiso `CLINICAL_DETAIL_READ`, evento de ese residente en una unidad concedida y la declaración, y **audita cada descarga**
     (`CLINICAL_DETAIL_READ` sobre `REFERRAL_REPORT`, con la finalidad y la justificación guardadas en la declaración, no las que mande quien llama) en la misma transacción. Dirección no genera ni firma informes. `Derivaciones` enlaza a la consulta de cada residente
     con informe firmado. Tests: `Direccion_ListaYDescargaElInformeFirmado_ConDeclaracionVigente_YCadaDescargaQuedaAuditada` (incluye llamadas directas al repositorio: falla sin la comprobación de la declaración en SQL). **Decisión mía, sin confirmar:** el nombre de
     quien firmó se ve (como en DIR-15), pero el motivo del informe solo está dentro del PDF. Comprobado por HTTP con un PDF real.
   - **Notas del repositorio de lectura:**
     `ReadAsClinicalDirectionAsync` (`SqlBaselineRepository`) es el patrón «auditoría o nada»; `SqlChangeInboxDirectory.ScopedEventsFrom` fija
     `perfil_codigo IN ('ENFERMERIA','MEDICINA')` y no sirve a Dirección tal cual (`SqlSupervisionDirectory.ScopedEventsFrom` es el gemelo); no reutilizar la ruta de
     Enfermería/Medicina (`HistorialTests` fija que Dirección recibe acceso denegado ahí).
   - **Defecto corregido de paso:** `CK_audit_direction_read` aceptaba una finalidad nula (`NULL = 'X'` da UNKNOWN y un `CHECK` acepta UNKNOWN); la nueva restricción lleva `proposito_codigo IS NOT NULL`.
2. **Bloque 3 — derivaciones y comunicación familiar en solo lectura (historia 5; DIR-12, DIR-13).**
   - **Derivaciones (DIR-12), hecho el 2026-10-02 (sin script; suposiciones mías, sin confirmar con el usuario ni con CJ):** `/Direccion/Derivaciones`
     (tarjeta del inicio) lista los **episodios abiertos** del ámbito con protocolo urgente, del más reciente al más antiguo, con quién y cuándo activó el
     protocolo, si el informe está firmado (cuándo y por qué perfil), el número de llamadas a la familia y la última, y un resumen (en curso, firmadas,
     sin firmar, con llamadas). `SupervisionReferral` no tiene texto clínico, ni el contacto, ni el resultado de las llamadas, ni el contenido del informe
     (lo comprueba un test por reflexión); sin permiso ni auditoría, como el resto de la supervisión operativa. Solo abiertos: los cerrados salen en los
     indicadores agregados, no por nombre. Pedido a CJ que lo confirme (solo abiertos; auditoría) en `docs/pendientes-cj/archivados/continuidad-supervision-comunicacion.html`
     (tema 2). Consultar el informe firmado (permiso clínico y declaración de finalidad) está hecho desde el 2026-10-07: ver el bloque 2, DIR-12.
   - **Comunicación familiar (DIR-13), hecho:** desde la aprobación y publicación (script `0048`, `0053` y 2026-10-10) Dirección tiene `Direccion/Comunicados` con el estado de cada comunicado de sus unidades (programado, publicado, con correctora o retirado); además de leerlos puede publicar antes de hora, publicar una correctora o retirar (la única escritura de este perfil, ver «Hecho»). No queda nada pendiente de DIR-13. **Frecuencia por unidad (2026-10-12, sin script):** `Direccion/Comunicados` abre con la tabla «Frecuencia y estado por unidad» (`UnitCommunicationFrequency.From`, función pura sobre los comunicados que ya trae el servicio: total de la ventana de 30 días, por semana, programados, publicados, con correctora, retirados y preparados la última semana; un retirado cuenta como retirado y no como publicado; fila de totales si hay varias unidades). Solo cifras. **No hay estado «con error»:** el wireframe lo pedía, pero la publicación no tiene errores propios (la programada sale sola a su hora); queda dicho en la prueba 5.10 de la guía de CJ. Tests: `UnitCommunicationFrequencyTests` y las aserciones nuevas de `Medicina_CorrigeUnComunicado…` del funcional.
3. **Revisión de calidad de proceso (DIR-11 del boceto):** «cumplimiento de hitos definidos y excepciones». Nadie ha definido qué hitos
**Hecho el 2026-10-08, fase 1 (CJ tema 4; sin script):** `/Direccion/Calidad?desde=&hasta=` mide los 7 hitos con los plazos de CJ (`ProcessMilestoneRules.Defaults`: normal y prioritario, según la clasificación del evento) por hito y unidad (n de m, nunca por profesional) y lista los episodios con algún hito fuera de plazo o a punto de vencer (último cuarto del plazo; supuesto mío). `ISupervisionDirectory.ListMilestoneFactsAsync` (7 consultas, mismo ámbito) + `ProcessQualityRules.Build`. Supuestos: la valoración de Enfermería solo mide cambios de Auxiliar; la recepción solo la de Enfermería (en Medicina es opcional); un hito sin hacer de un episodio cerrado no se mide; la llamada se mide hasta `llamado_en`. Pantalla sin auditoría. **Fase 3 hecha (4.1 C, aviso al equipo responsable):** el Inicio de Enfermería y de Medicina enseña, arriba, los hitos de su perfil a punto de vencer o vencidos sin hacer (`ListMilestoneWarnings`, ventana de 30 días; consulta compartida `ProcessMilestoneQueries` con el ámbito de la bandeja, `IMilestoneFactDirectory`). Responsable de cada hito (supuesto mío): Enfermería, valoración de Enfermería, recepción, lectura y realización de indicaciones; Medicina, valoración médica; informe y llamada, el perfil que activó el protocolo. **Fase 2 hecha (script `0046`):** plazos configurables por centro: `plazos_hitos_centro` (plazo a NULL = no se mide; desde el script `0119`, 2026-11-25, todo centro tiene sus siete filas, volver al valor de CJ ya no borra la fila y la constante del código solo es el respaldo) + historial inmutable, permiso nuevo `PROCESS_DEADLINES_MANAGE` (solo Dirección Clínica; `CK_pp_code` y `TR_pp_profile_catalog` ampliados), `/PlazosProceso` (`ProcessDeadlinesApplicationService`, `SqlProcessDeadlineRepository`, versión por número de cambios, minutos de 1 a 10080), la ficha en el Inicio de Dirección y el botón en Calidad. `DireccionApplicationService` y `ListMilestoneWarnings` leen los plazos efectivos del centro (`GetEffectiveAsync`). Seed: permiso para `dev-integrado-direccion`. Auditoría `PROCESS_DEADLINES_UPDATE`. **DIR-11 queda completo** salvo lo que CJ no decidió (la finalidad «calidad asistencial» de la consulta clínica, aparte).
   ni con qué plazos; es una decisión clínica. Preguntado a CJ el 2026-10-02 en `docs/pendientes-cj/archivados/continuidad-supervision-comunicacion.html`
   (tema 4: tabla de plazos de 7 hitos y qué hacer con uno fuera de plazo).

Huecos de lo ya construido:

- **Seguimientos pendientes (antes «vencidos») por periodo (2026-10-02, sin script):** los indicadores los incluyen en «Continuidad entre turnos» y en la evolución mensual,
  - **Actualizado el 2026-10-08 (CJ 3.1/3.2):** el seguimiento solo deja de estar abierto al cerrarse el episodio; escalar a Medicina o activar el protocolo urgente ya no lo termina. En pantallas se dice «pendiente».
- **Derivaciones de episodios cerrados con periodo (2026-10-08, CJ 2.1 y 2.2; sin script):** `/Direccion/Derivaciones?cerradas=true&desde=&hasta=` añade a las derivaciones abiertas las de episodios cerrados cuyo `protocolos_urgentes.activado_en` cae en el periodo (por defecto, 30 días; máximo `MaxPeriodDays`). `ListReferralsAsync(query, closedFrom, closedTo)`; `SupervisionReferral.ClosedAt`. Las cerradas se marcan y no enlazan a `Episodio`. Sin auditoría de la consulta (2.2: «como ahora»). Test `Derivaciones_LasDeEpisodiosCerradosSoloSalenSiSePideElPeriodo`.
  como «n de m»: m son los seguimientos abiertos algún día del periodo y n los que tuvieron su fecha prevista pasada algún día, con el plan vigente al
  empezar ese día (`SupervisionIndicatorRules.WasOverdue`, función pura; reprogramar el mismo día en que vence no lo borra). **Es una deducción mía, sin
  confirmar con el usuario ni con CJ.** Un seguimiento deja de estar abierto al cerrarse el episodio, al escalarse (solo Enfermería) o al activarse el
  protocolo urgente, lo primero que ocurra tras iniciarse; **no se guarda cuándo termina por otras vías** (p. ej. una indicación médica), y esos casos
  cuentan hasta el cierre del episodio (las dos cosas, preguntadas a CJ en `docs/pendientes-cj/archivados/continuidad-supervision-comunicacion.html`, tema 3). Cada mes de la evolución se calcula por separado (un seguimiento puede contar en varios). Tests:
  `SupervisionIndicatorRulesTests` (la regla, con zona horaria) e `Indicadores_SeguimientosConLaFechaVencidaEnElPeriodo_…` (SQL; falla si se pierde el cierre).

- **Responsables de equipo:** el detalle operativo no los muestra porque no hay equipos ni turnos hasta que exista Administración.
- **Lectura de basal (`/Baseline/Direction`):** desde 2026-10-02 toma el ámbito y el centro del ámbito activo y el residente se
  elige en un desplegable (`DireccionApplicationService.ListResidentsAsync`, con el mismo criterio de ámbito que la autorización de
  la lectura). Desde 2026-10-07 la consulta pide una de las tres finalidades de CJ y una justificación (ver el bloque 2).
  Un residente sin ningún basal firmado ya no se deniega como un acceso no autorizado: tras autorizar, la consulta devuelve una lista
  vacía, sin auditoría, y el resultado dice «Este residente todavía no tiene ningún basal firmado.». Quien no está autorizado sigue
  recibiendo el mensaje neutro (`SqlBaselineRepositoryTests`).
