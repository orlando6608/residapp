# Pendientes del vertical Administración

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

Estado al 2026-10-01 (tras el bloque 5, el perfil de plataforma, la auditoría y los turnos y equipos). Historias de referencia: [`docs/historias-usuarios/administracion.md`](../../historias-usuarios/administracion.md).
No tiene flujo clínico propio; wireframe [`administracion.md`](../../bocetos-pantallas/wireframes-funcionales/administracion.md).

## Hecho

- **Panel de gestión y avisos de acceso y conservación (2026-11-27, sin script; historia 12; fases 1 y 2 de la especificación de dashboards)** — `Administracion/Panel`, con su tarjeta en «Inicio» desde el mismo día (cifras y gráficos de ocupación, altas y bajas, citas con la familia y autorizaciones; periodo de 7 días, 30 días o 12 meses; `AdministrationDashboardApplicationService`, `SqlAdministrationDashboard`, solo lectura) y, en «Requiere atención», las invitaciones sin usar y las bajas con el plazo de conservación vencido o a 12 meses o menos. Piezas comunes para otros paneles: `_TarjetaCifra`, `_GraficoBarras` y `_GraficoRosquilla` (SVG en servidor). Pruebas: `AdministrationDashboardTests`, `AdministracionPanelTests` y `AdministracionPanelPagesTests`. Lo que falta: «Estado actual» del relevo y `avisos-abiertos.md`.
- **Encuadre del logo del centro (2026-10-25, sin script; sobre el script `0068`)** — al elegir el logo en `Datos del centro` o en el alta de un centro (Plataforma) aparece, como en la foto del
  residente, un recuadro apaisado 3:1 (768×256 px) donde se mueve (arrastre, botones de flecha o teclado) y se acerca o aleja (0,25× a 3×); los márgenes quedan transparentes y se envía ese
  recuadro como PNG (JPEG sobre blanco si pesa más de 480 KB). `site.js` comparte la función `encuadre` con la foto; el servidor no cambia.
- **Foto y ubicación en la lista y la ficha de residentes (2026-10-20, script `0059`; estudio de mercado, R2)** — la lista de Administración muestra la foto
  (o las iniciales) y la columna «Ubicación» (unidad, habitación y plaza, o «Sin habitación asignada»: `ResidentLocationLabel`, ahora común a los cuatro perfiles), y la
  ficha, la foto en la cabecera, «Ubicación actual» y el recuadro «Foto de identificación» (`_FotoResidenteEditar`) para ponerla, cambiarla o quitarla con el
  consentimiento marcado. `FotoResidenteController` (`Ver`, `Guardar`, `Quitar`), `ResidentPhotoApplicationService` y `SqlResidentPhotoRepository`; tabla
  `fotos_residente` (una foto por residente, se sobrescribe y se borra, con seguridad por filas), auditoría `RESIDENT_PHOTO_SET` y `RESIDENT_PHOTO_REMOVE`.
  Las suposiciones las contestó CJ el 2026-10-25 y están hechas (ver «Respuestas de CJ del 2026-10-25», abajo; `docs/pendientes-cj/archivados/foto-residente-confirmaciones-cj.html`). **Encuadre (2026-10-21, sin script):** al elegir la foto se mueve (arrastre,
  botones de flecha o teclado) y se acerca (1× a 3×) en un recuadro, y se envía solo ese recorte cuadrado de 480 px (`site.js`); el servidor no cambia.
- **Portal Familiar, segunda entrega: corregir o retirar lo ya publicado (2026-10-12, script `0053`)** — Administración y Dirección Clínica, en `Comunicados a la familia`, publican una **corrección vinculada** (`PublishCorrectiveAsync`, auditoría `FAMILY_COMMUNICATION_CORRECTIVE`) o **retiran** un comunicado ya publicado (`WithdrawAsync`, auditoría `FAMILY_COMMUNICATION_WITHDRAW`, motivo obligatorio de hasta 500 caracteres y solo interno), con las acciones `PublicarCorreccion` y `RetirarComunicado` en `AdministracionController` y `DireccionController` y las vistas compartidas `Views/Shared/PublicarCorreccion.cshtml` y `RetirarComunicado.cshtml`. Tablas `comunicaciones_familiares_correctoras` y `comunicaciones_familiares_retiradas` (inmutables, con seguridad por filas; no se corrige un retirado ni se retira dos veces). Solo caben sobre un comunicado ya publicado (`FAMILY_COMMUNICATION_NOT_PUBLISHED`) y no retirado (`FAMILY_COMMUNICATION_WITHDRAWN`); antes de publicarse lo sigue corrigiendo Enfermería o Medicina (0049). **Suposiciones sin confirmar con CJ** (tema 4 de `portal-familiar-confirmaciones-cj.html`): quién lo hace, que la correctora tenga su propia ventana (30 días o 6 meses desde que se publica, aunque el original ya no se vea), que retirar oculte también las correctoras, que el motivo no lo vea la familia y que una retirada no se pueda deshacer. No se avisa a Enfermería ni a Medicina de que se ha corregido o retirado algo que prepararon (su lista de comunicaciones sigue mostrando el texto original).
- **Lista de residentes: filtro «Requiere atención» (2026-10-12, mejora del inicio de Administración; sin script)** — `Administracion/Residentes?atencion=` (`SinHabitacion`, `AutorizacionPendiente`, `AutorizacionCaducada`, `AutorizacionPorCaducar`) filtra la lista, en un desplegable nuevo que se combina con el nombre y la unidad, y las cuatro líneas del inicio enlazan a él. `IAdministracionResidentDirectory.ListAttentionAsync` / `ResidentAttention` (por residente: sin habitación, algún vínculo pendiente, caducado o que caduca en 30 días) usa los mismos `scoped` y `latest` que el inicio (`SqlAdministrationOverview.ScopedAuthorizationsCtes`, ahora compartidos), así que ambos cuentan igual; solo se lee si se filtra. La lista cuenta residentes y el inicio autorizaciones: con dos familiares pendientes de un mismo residente, el inicio suma dos y la lista muestra una vez a ese residente. Tests: `ListaDeResidentes_FiltraPorMotivoDeAtencion_…` (SQL real: cada motivo, la frontera de «hoy», ámbito y consistencia con el inicio; mutaciones: último cambio y «caducada» con <= hacen fallar), `RequiereAtencion_FiltraPorElMotivo_…` (el filtro del modelo) y las aserciones nuevas del funcional del inicio.
- **Inicio de Administración con lo que requiere atención (2026-10-12, ADM-01 y historia 10; sin script)** — `Administracion/Index` muestra, encima de las tarjetas, el bloque «Requiere atención»: solicitudes de cita por gestionar, propuestas esperando a la familia, autorizaciones de familiares pendientes de activar, caducadas o que caducan en 30 días, y residentes sin habitación asignada, cada una con su enlace; debajo, las citas confirmadas de hoy y de los próximos 7 días y los comunicados programados y publicados en la última semana. Solo cifras, ni nombres ni texto clínico ni de solicitudes (lo comprueba un funcional). `IAdministrationOverviewReader` / `SqlAdministrationOverview` (una consulta de solo lectura que repite en SQL ser Administración del centro y parte de `SqlAdministracionResidentDirectory.ScopedResidentsSelect`; la autorización vigente es el último cambio de cada vínculo no desvinculado) + `AdministrationOverviewApplicationService` (límites del día en la zona del centro, con el cambio de hora) + `AdministrationCommunicationsSummary` (sobre el servicio de comunicados ya existente). Si una de las lecturas falla, el inicio sigue funcionando sin el bloque. **Suposiciones mías, sin confirmar con CJ:** «ubicación pendiente» = residente sin habitación; «caduca pronto» = 30 días o menos (`AdministrationOverviewRules.ExpiringSoonDays`); un vínculo sin ningún cambio de autorización cuenta como pendiente de activar; las cifras de citas son del centro entero (como la agenda) y las de residentes, autorizaciones y comunicados, de las unidades del ámbito. **No incluido:** conflictos de turnos (no se guardan: la planificación los impide al planificar), ADM-29 y ADM-30 (dependen del proveedor de identidad) y filtrar la lista de Residentes por «sin habitación» o «autorización pendiente» (los enlaces llevan a la lista completa). Tests: `AdministrationOverviewTests` (unitarias: límites del día y de la semana con el cambio de hora, resumen de comunicados), `AdministracionInicioTests` (5, SQL real: cada cifra y sus fronteras, ámbito por unidad y por centro, desvinculados, citas canceladas, propuestas ya empezadas, solo Administración del centro; mutaciones comprobadas: sin el filtro de desvinculados, primer cambio en vez del último, contar canceladas, «hoy» fuera de «pronto» y autorizaciones sin ámbito hacen fallar un test) y el funcional `InicioDeAdministracion_MuestraLoQueRequiereAtencion_SoloCifras_…`. Guía de pruebas de CJ: 6.32 (81 pruebas, 30 imprescindibles).
- **Citas con solicitud previa (2026-10-12, script `0057`; historia 8 de Administración y `CIT-S01…CIT-S04`, `CIT-C02`)** — `Administracion/Citas` deja elegir el modo «Solicitud previa» (excluyente con la reserva directa; cambiarlo no toca lo abierto) y enlaza `Administracion/SolicitudesCitas` (bandeja: abiertas o todas, con lo que pidió la familia y su historial), `ProponerCita` (huecos libres del equipo y la modalidad, sin antelación mínima, con una marca en los que encajan con la disponibilidad de la familia; profesional interno opcional, solo para el centro) y `CerrarSolicitudCita` (motivo obligatorio e interno). Una propuesta **reserva su hueco** mientras viva (`AppointmentSql.ReadTakenAsync` suma las propuestas vivas; proponer se ordena con `LockTeamAsync`); si su hora empieza sin respuesta caduca. `AppointmentRequestsApplicationService`, `SqlAppointmentRequestRepository`; tablas `citas_solicitudes` y `citas_solicitudes_cambios` (inmutable) con triggers de transiciones. Auditoría en «Citas»: `APPOINTMENT_REQUEST_CREATE|PROPOSE|OTHER_TIME|ACCEPT|CANCEL|CLOSE`. **Suposiciones sin confirmar con CJ** (tema 6 de `portal-familiar-confirmaciones-cj.html`): lista de seis motivos, disponibilidad por días y mañana o tarde, una solicitud abierta por residente y equipo, el hueco propuesto queda reservado hasta que responda o empiece la hora, el profesional interno es texto libre, otro horario sin texto, la solicitud la ve solo quien la envió, cambiar de modo conserva lo abierto y el cierre del centro no enseña el motivo. **Pendiente:** avisos y recordatorios a la familia: ver el tema 6 de `confirmaciones-tercera-tanda-cj.html`, sin construir hasta que CJ responda.
- **Citas con reserva directa (2026-10-12, script `0054`; historia 7 de Administración y `CIT-01…CIT-C03`)** — `Administracion/Citas` (modo desactivado o reserva directa, modalidades por equipo, antelación mínima y horizonte, franjas semanales sin solapes y bloqueos; `AppointmentServiceApplicationService`, `SqlAppointmentServiceRepository`) y `Administracion/AgendaCitas` (semana a semana: reprogramar y cancelar con motivo obligatorio, finalizar). Auditoría en la categoría nueva «Citas» (`APPOINTMENT_SERVICE_UPDATE`, `..._WINDOW_ADD/RETIRE`, `..._BLOCK_ADD/RETIRE`, `APPOINTMENT_BOOK`, `..._RESCHEDULE`, `..._CANCEL`, `..._RESCHEDULE_ADMIN`, `..._CANCEL_ADMIN`, `APPOINTMENT_FINISH`). Solo Administración del centro; la agenda es la de todo el centro, no la de sus unidades. **Suposiciones sin confirmar con CJ** (tema 5 de `portal-familiar-confirmaciones-cj.html`): un equipo atiende una cita a la vez, una cita próxima por residente y equipo, la cita la ve solo quien la reservó, la familia cambia hasta la antelación mínima, 24 h y 30 días de partida, la familia no ve el motivo de un cambio del centro, la agenda es solo de Administración y la finalización es manual. **Pendiente:** avisos y recordatorios a la familia: no se construyen hasta que CJ responda el tema 6 de `confirmaciones-tercera-tanda-cj.html` (correo, aviso dentro del portal y push sin contenido; el piloto excluye correo, SMS y push en `alcance.md`) (la solicitud previa llegó con `0057`, justo encima).
- **Portal Familiar, primera entrega (2026-10-11, script `0052`)** — Administración da el acceso: en `Administracion/AutorizacionFamiliar`, la sección «Acceso al Portal Familiar» (`GrantFamilyPortalAccessAsync`, auditoría `FAMILY_PORTAL_ACCESS_GRANT`) crea la cuenta del familiar (un `sujeto_externo` escrito a mano mientras no haya proveedor de identidad, ADR 0007), le da un único ámbito `FAMILIAR` en el centro **sin unidades** y enlaza `familiares.cuenta_id` (solo pasa de NULL a un valor: trigger `FAMILY_PORTAL_ACCOUNT_IMMUTABLE`; una cuenta por familiar y centro). No abre ni activa la autorización: eso sigue siendo ADM-10/ADM-11. «Usuarios» no lista las cuentas de familia (`SqlProfessionalAccountDirectory` excluye el perfil FAMILIAR). Quitar el acceso es suspender o revocar la autorización. Lo demás (la lectura de las familias) está en `docs/historias-usuarios/portal-familiar.md`. Preguntas a CJ: `portal-familiar-confirmaciones-cj` (contestado el 2026-10-25 y retirado el 2026-11-27; ver `docs/pendientes-cj/README.md`).
- **Respuestas de CJ a las confirmaciones de la segunda tanda (2026-10-10; scripts `0050` y `0051`)** — `confirmaciones-segunda-tanda-cj` (12/12). Sin cambio: 2.2 (prioritario = urgente), 3.1 y 3.2 (Administración principal), 4.1 (aviso en el último cuarto del plazo) y 4.3 (el escalado sale en la lista de pendientes de Dirección como escalado).
  - **Vincular un familiar del centro (1.1 B, sin script):** la lista ya no se limita a los familiares de residentes del ámbito: se **busca por nombre o teléfono entre los de todo el centro** (`SqlAdministracionResidentDirectory.LinkableFamilySelect`, ahora solo `centro_id` + «no vinculado a este residente»; `LinkableFamilySearch`: mínimo 3 caracteres o cifras, 30 resultados, nombre sin mayúsculas ni acentos, teléfono por sus cifras). Se muestra `ActiveLinks` (a cuántos residentes está vinculado, nunca a cuáles) y se ofrecen también los que quedaron sin ningún vínculo vigente. La barrera entre centros es el filtro `centro_id` explícito (la RLS sigue latente mientras el usuario de la app sea `db_owner`). **Sustituye a la suposición del 2026-10-02** (más abajo). Auditoría `FAMILY_MEMBER_LINK` sin cambios.
  - **Residente sin contacto urgente, con motivo (2.1 B, script `0050`):** `residentes_contacto_urgente.accion_codigo` admite `SIN_CONTACTO` (sin vínculo, con `motivo` obligatorio de hasta 500; `CK_rcu_motivo`; sigue siendo solo de inserción). El alta (`CreateResidentCommand.MotivoSinContacto`, `ResidentFamilyAtAdmission.NoContactReason`) acepta no marcar ningún contacto prioritario si se escribe el motivo (con un contacto prioritario, el motivo se ignora); la ficha (`ContactoUrgente`) permite desmarcar a todos con motivo; desvincular al **único** contacto urgente ya no se rechaza: el residente queda sin contacto y el motivo del desvínculo consta también como motivo («Único contacto urgente desvinculado: …»). `EmergencyContactSet` trata `SIN_CONTACTO` como vaciar. Enfermería y Medicina ven «Sin contacto urgente: {motivo}» (`ResidentEmergencyContacts`, `ReferralDetail.NoContactReason`). **Derivaciones (decidido con Orlando):** sin contacto urgente no se exige el intento de llamada al cerrar (`ClinicalEventCloser`) y el hito «llamada a la familia» no se mide (`ProcessMilestoneQueries`).
  - **Comunicados a la familia (5.1 a 5.4, script `0051`):** (5.1) **hora de publicación y margen por centro**: `comunicados_horario_centro` (+ historial inmutable, RLS) y pantalla `Administracion/HorarioComunicados` (la edita Administración, con versión, historial, auditoría `FAMILY_SCHEDULE_UPDATE` y «ver el horario de CJ»; sin fila, 19:00 y 60 minutos); la hora se **fija al guardar el comunicado** (`comunicaciones_familiares.publicacion_programada_en`; los anteriores usan 19:00 y 1 h), así que cambiar el horario no mueve los ya guardados. (5.2) **se corrige hasta que se publique** (`FamilyCommunicationSchedule.CanCorrect(scheduledAt, …)`, ya no solo la primera hora). (5.3) **Dirección Clínica también publica antes de hora** (`Direccion/Comunicados`, `FamilyCommunicationPublicationApplicationService`, antes de Administración; auditoría con su perfil). (5.4) **Medicina** tiene `Medicina/Comunicaciones` y `CorregirComunicacion` (ver `pendientes-medicina.md`). Quedan como estaban: la publicación solo se puede una vez y «publicado» sigue sin Portal Familiar.
  - **Cierre del episodio con indicaciones (4.2):** ver `pendientes-medicina.md`.
- **Familiares de contacto en el alta y cierre por fallecimiento (CJ, 2026-10-07; scripts `0042` y `0043`)**
  - **Alta con familiares** (`administracion-ambito-familiares-cargos`, 2.3: «al añadir un residente se debe añadir al familiar o familiares de contacto prioritario, referentes o tutores legales»): `Residents/Create` lleva tres filas de familiar (nombre, relación, teléfono, correo opcional) con las marcas **referente** y **tutor legal** (`residentes_familiares.es_referente`/`es_tutor_legal`, por vínculo) y una casilla de **contacto prioritario** (= contacto urgente, `residentes_contacto_urgente`; **puede haber varios y tiene que haber al menos uno**, script `0044`). `NewResidentFamilyInput`/`ResidentFamilyAtAdmission` (dominio) validan con las reglas de siempre (filas en blanco ignoradas, una fila a medias, más de cinco o ningún prioritario = `FAMILY_MEMBER_INVALID`; sin filas (`null`) solo se admite si el alta no viene del formulario); `SqlResidentRepository` los crea en la misma transacción del alta, con auditoría `FAMILY_MEMBER_CREATE`, también cuando da el alta Enfermería con permiso (`CK_rcu_perfil` admite `ENFERMERIA`). No abre su autorización. Las marcas se editan en `Familiar` (Añadir/Editar) y la ficha las enseña; avisa si no hay familiares o ninguno es prioritario/referente/tutor.
    **Contactos urgentes múltiples (CJ, 2026-10-07):** `0044` añade `accion_codigo` (`REEMPLAZAR` = lo anterior, `AGREGAR`, `QUITAR`) al historial; el conjunto vigente sale de recorrerlo por número (`EmergencyContactSet`, dominio). `/Administracion/ContactoUrgente` pasa a casillas: se guarda el conjunto elegido (cada familiar añadido o quitado es una fila del historial) y no se puede dejar al residente sin ninguno. Enfermería/Medicina y la derivación muestran todos (la llamada precarga el primero). **Suposiciones mías, sin confirmar:** «más de un contacto prioritario o urgente por familiar» lo he leído como *por residente*; «al menos debe haber un contacto» = al menos un contacto prioritario en el alta (solo por el formulario) y nunca quedarse sin ninguno al cambiarlos en la ficha (un residente antiguo sin familiares sigue sin poder tenerlo); el alta enseña tres filas; un familiar puede ser referente y tutor a la vez.
- **Desvincular familiares** (`administracion-ambito-familiares-cargos`, 2.1, script `0045`): `residentes_familiares.desvinculado_en/_por_cuenta_id/_motivo`; el vínculo no se borra, `UX_rfa_par` pasa a filtrarse por vínculos vigentes (volver a vincular crea otro) y `TR_rfa_update_guard` no deja tocar uno desvinculado. `UnlinkFamilyMemberAsync`/`IResidentFamilyRepository.UnlinkAsync`: motivo obligatorio (500), revoca la autorización abierta con «Familiar desvinculado: …», quita el contacto urgente si lo era (si es el único, `EMERGENCY_CONTACT_INVALID`) y audita `FAMILY_MEMBER_UNLINK`; `/Administracion/DesvincularFamiliar`, botón en la ficha y sección «Familiares desvinculados» (`FormerFamilyMember`). El familiar sigue con sus demás residentes. **Supuestos míos:** desvincular no exige que quede algún familiar, referente o tutor (la ficha avisa); la 2.2 (quién edita datos compartidos) sigue sin construir.
  - **Cierre por fallecimiento** (`continuidad-supervision-comunicacion`, 3.2: «si el paciente fallece también se cierra»): la baja por **fallecimiento** cierra sola los eventos no cerrados del residente (`eventos_asistenciales.cierre_sistema_codigo = FALLECIMIENTO`, cierre a nombre de la Administración que da la baja, comunicación familiar `NO_COMUNICAR`); `TR_ea_transition_guard` solo lo admite con una baja por fallecimiento de la misma transacción y `CK_ea_inicio` deja cerrar un evento nunca valorado. La pantalla del evento dice «Cerrado por el sistema al dar de baja al residente por fallecimiento». Las valoraciones en borrador, las indicaciones pendientes y los seguimientos no se tocan. Con otro motivo de baja los eventos siguen abiertos.
- **Traslado, baja, reactivación y suspensión del residente (CJ, 2026-10-07; scripts `0040` y `0041`)** — ficha administrativa con «Trasladar», «Suspender» y «Dar de baja»; lista «Residentes dados de baja» (`/Administracion/Bajas`) con «Reactivar».
  - **Traslado** (`ResidentTransferApplicationService`, `SqlResidentTransferRepository`, tabla `traslados_residente`): solo entre unidades del mismo centro (también cambia de habitación o plaza dentro de la unidad); la unidad de destino debe ser de su ámbito. En una transacción cierra la ubicación y abre la nueva, guarda el traslado, **pasa a la unidad de destino los eventos no cerrados** (`eventos_asistenciales.unidad_id`; `TR_ea_transition_guard` solo lo admite con un traslado creado en la misma transacción, `CURRENT_TRANSACTION_ID()`; la revisión sube 1 y un formulario abierto da conflicto) y **cancela el borrador de basal** si cambia de unidad (`basales_borrador.cancelado_por_traslado_id`; el basal se rehace en la unidad nueva). Idempotente por el `OperacionId` del formulario; audita `RESIDENT_TRANSFER`.
    **Límites:** los eventos **cerrados** se quedan en su unidad (la unidad de destino no ve ese historial salvo que su ámbito incluya la de origen o lo pida con un motivo, script `0077`, CJ 5.2 C); un seguimiento con equipo entrante de la unidad de origen sigue la regla de recepción de siempre; las asignaciones de Auxiliares no se tocan (el Auxiliar de la unidad de origen deja de ver al residente porque su ubicación cambia). El traslado por Enfermería con permiso específico **está construido desde el 2026-11-20** (script `0108`, permiso `RESIDENT_TRANSFER`, apagado por defecto: lo concede Administración; ficha ENF-26 de la Guía; CJ había dicho «inicialmente Administración»). Origen y destino tienen que ser del ámbito de la cuenta; el permiso no abre baja, suspensión ni corrección de identidad; el traslado queda con el perfil real en la ubicación, el traslado, la auditoría y la cancelación del borrador; y quien creó un borrador de basal cancelado por un traslado ve un aviso en su ficha del residente (14 días). Lectura del DPO y condiciones: `docs/privacidad/traslado-por-enfermeria-lectura-dpo.md`.
  - **Baja** (`SqlResidentStatusRepository`, tabla `bajas_residente`): motivos fallecimiento, alta voluntaria, traslado a otro centro y otro (texto obligatorio). Cierra el episodio y la ubicación, pone `residentes.estado = INACTIVE` (la autorización y las listas ya lo tratan como no activo), termina la suspensión si la había y guarda `conservar_hasta` (baja + 15 años desde el 2026-11-03, script `0086`, art. 12 de la Llei 21/2000; **no hay tarea de purga**: los datos no se borran solos, y `Bajas` avisa de los plazos vencidos o que vencen en 12 meses). Los eventos abiertos del residente no se tocan. `Bajas` es la lista de solo lectura (con la regla de ámbito de la ficha sobre la última unidad) y **Reactivar** abre un episodio y una ubicación nuevos (la baja queda marcada como reactivada). Audita `RESIDENT_DISCHARGE` y `RESIDENT_REACTIVATE`.
  - **Suspensión por ingreso hospitalario prolongado** (tabla `suspensiones_residente`): el residente sigue activo pero los disparadores `TR_cc/ec/bd/cf/ea_suspension_guard` impiden las escrituras clínicas (cambios cotidianos, eventos, basales, comunicados y cualquier acción sobre un evento) con `RESIDENT_SUSPENDED`, que la app muestra como conflicto con un texto claro. Desde el 2026-12-17 no se suspende con un protocolo urgente o una derivación sin cerrar (CJ; `RESIDENT_SUSPEND_UNFINISHED_REFERRAL`). Se suspende y se reanuda desde la ficha (audita `RESIDENT_SUSPEND` y `RESIDENT_RESUME`). **Límites:** las listas de Enfermería, Medicina, Auxiliar y la de Administración no marcan al residente como suspendido (solo lo ve la ficha administrativa); el bloqueo es de escritura clínica, no de lectura.
  - Tests: `TrasladoResidenteTests` (6), `EstadoResidenteTests` (6) y funcionales `Administracion_Traslada…` y `Administracion_SuspendeDaDeBajaYReactiva…` (con la app limitada). Manual al día.

- **Alta de residente (historia 1, ADM-04)** — antes de este vertical, en Residente/Basal (`ResidentsController/Create`). El basal queda
  pendiente.
- **Bloque 1 (residentes, ficha administrativa y corrección de identidad; ADM-01 a ADM-03, RES-01, RES-03, RES-04; historia 1)** — 2026-10-01.
  - **Qué hace:**
    - `/Administracion` (inicio, ADM-01 mínimo): tarjetas «Residentes», con el número de residentes del ámbito, y «Alta de residente».
      La tarjeta del inicio general para Administración lleva aquí.
    - `/Administracion/Residentes` (ADM-02): nombre, edad calculada (RES-03), sexo documentado, unidad y fecha de alta, con búsqueda por
      nombre sin mayúsculas ni acentos y filtro por unidad.
    - `/Administracion/Residente` (ADM-03): identidad, unidad actual, fecha de alta, historial de ubicación (RES-04) e historial de
      correcciones de identidad.
    - `/Administracion/CorregirIdentidad`: nombre, fecha de nacimiento y sexo documentado, con motivo obligatorio.
    - Ninguna pantalla muestra basal, Barthel ni contenido clínico.
  - **Decisiones del usuario (2026-10-01):**
    - primer bloque = residentes (historia 1);
    - **traslado y baja (decidido por CJ el 2026-10-07, hecho en los scripts `0040` y `0041`):** `docs/flujos-clinicos/gestion-basal-barthel.md` declara `D1-P04` diferida; CJ la resolvió en `docs/pendientes-cj/archivados/traslado-y-baja-residente.html` (ver más abajo);
    - la corrección de identidad lleva motivo obligatorio e histórico de solo inserción, además de la auditoría.
  - **Suposiciones aprobadas con el plan:**
    - la lista y la ficha siguen la regla de ámbito de Enfermería (unidades concedidas y, si los restringe, sus residentes), para un ámbito
      activo de Administración;
    - cuenta de desarrollo `dev-integrado-administracion` en el seed del escenario integrado; en Azure la corrección se prueba sobre un
      residente nuevo, nunca sobre Residente Integrado Uno.
  - **Implementación:** script `0021_correccion_identidad_residente`.
    - Tabla de solo inserción `residentes_identidad_correcciones`, con los valores anteriores y nuevos, el motivo y un número por residente
      (`UX_ric_numero`, el token contra el doble envío).
    - `TR_res_identity_guard`: un cambio de nombre, fecha o sexo en `residentes` solo se acepta si coincide con la última corrección. El
      nombre se compara en binario, así que corregir solo mayúsculas o acentos cuenta como cambio.
    - Aplicación: `AdministracionApplicationService`, `IAdministracionResidentDirectory`/`SqlAdministracionResidentDirectory` y
      `IResidentIdentityRepository`/`SqlResidentIdentityRepository`. La corrección pasa por `RequestAuthorizationContextResolver`
      con el target nuevo `AuthorizationTarget.IdentityUpdate` (acción `ResidentIdentityUpdate`, que la política reserva a
      Administración). Validación en `Domain/Residents/ResidentIdentityCorrection.cs`. Auditoría `RESIDENT_IDENTITY_CORRECT`, sin
      los valores.
  - **Tests:** `AdministracionResidentesTests` (integración), `ResidentIdentityCorrectionTests` (unitarios) y
    `AdministrativeResidentListTests` (funcionales).

- **Bloque 2 (familiares, autorizaciones y contacto urgente; ADM-08 a ADM-11 del wireframe, FAM-01; historia 3)** — 2026-10-01.
  - **Qué hace:**
    - la ficha administrativa tiene la sección «Familiares» (nombre, relación, teléfono, correo y estado de la autorización, con
      la etiqueta del contacto urgente) y la sección «Contacto urgente» con su historial;
    - `/Administracion/AnadirFamiliar` y `/Administracion/EditarFamiliar` (vista `Familiar`): nombre, relación (texto libre),
      teléfono (6 a 15 dígitos) y correo opcional. Añadir no abre la autorización (FAM-01);
    - `/Administracion/AutorizacionFamiliar`: estado de hoy, cambios posibles e historial;
    - `/Administracion/ContactoUrgente`: elegir entre los familiares del residente o «Sin contacto urgente».
  - **Decisiones del usuario (2026-10-01):**
    - alcance: familiares, contacto urgente y autorizaciones con estados e historial, que no dan acceso a nada hasta que exista el
      Portal Familiar;
    - el contacto urgente es uno de los familiares vinculados, uno vigente, con historial;
    - la derivación no se toca en este bloque (ver Pendiente);
    - estados del PRD: Pendiente → Activa → Suspendida / Revocada / Caducada, con «válida hasta» opcional.
  - **Suposiciones aprobadas con el plan:**
    - todo se gestiona desde la ficha; el familiar se crea y se vincula al residente en el mismo paso (vincular un familiar ya
      existente a otro residente queda fuera, aunque las tablas lo permiten);
    - la relación es texto libre (no hay catálogo de parentescos decidido); los datos se editan con auditoría, sin versiones;
    - la autorización se abre en Pendiente; Activar vale desde Pendiente, Suspendida o Caducada; Suspender (solo una Activa
      vigente) y Revocar piden motivo y surten efecto al momento; Revocada es final; Caducada no se guarda: es una Activa con
      «válida hasta» pasada (día local, ese día incluido);
    - el contacto urgente no exige autorización activa;
    - se autoriza como la corrección de identidad (`AuthorizationTarget.IdentityUpdate`: Administración y residente de su ámbito).
  - **Implementación:** script `0022_familiares_autorizaciones`.
    - `familiares` (solo cambian nombre, teléfono y correo), `residentes_familiares` (vínculo; solo cambia la relación; sin
      borrado), `familiares_autorizaciones_cambios` (solo inserción, número por vínculo con `UX_fac_numero`;
      `TR_fac_transition` valida cada cambio contra el anterior) y `residentes_contacto_urgente` (solo inserción, número por
      residente; `FK_rcu_vinculo` exige un vínculo del mismo residente).
    - Dominio en `Domain/Families/` (`FamilyMember`, `FamilyAuthorizationRules`); repositorio `SqlResidentFamilyRepository`
      (transacción, conflicto por número esperado, auditoría `FAMILY_MEMBER_CREATE`, `FAMILY_MEMBER_UPDATE`,
      `FAMILY_AUTHORIZATION_CHANGE` y `EMERGENCY_CONTACT_DESIGNATE`, sin datos); lectura en `SqlAdministracionResidentDirectory`.
    - El identificador del familiar es el `OperacionId` del formulario, así que reenviar el alta no lo duplica.
  - **Tests:** `AdministracionFamiliaresTests` (integración), `FamilyRulesTests` (unitarios) y `FamilyAuthorizationDisplayTests`
    (funcionales).

- **Contacto urgente en la derivación y en la ficha de Enfermería y Medicina (sin script)** — 2026-10-01.
  - **Qué hace:** tras firmar la derivación, la pantalla del protocolo muestra el contacto urgente vigente (nombre, relación y
    teléfono pulsable con `tel:`) y precarga «A quién se llama» con «Nombre (relación)», editable; se sigue guardando como texto
    en `intentos_llamada_familia`. La ficha del residente de Enfermería y de Medicina tiene la tarjeta «Contacto urgente» de
    solo lectura (`_ContactoUrgente`). Sin contacto designado, lo dice. El correo no se muestra.
  - **Decisiones del usuario (2026-10-01):** mostrar y precargar, sin guardar el vínculo (sin script); verlo también en la ficha.
  - **Implementación:** `EmergencyContactQuery` (la designación con el número más alto; null si la quitó) la usan
    `SqlChangeInboxDirectory.FindReferralAsync` (`ReferralDetail.EmergencyContact`) y
    `SqlEnfermeriaResidentDirectory.FindEmergencyContactAsync`. El caso de uso `FindEmergencyContact` reutiliza
    `FindScopeResident` (solo Enfermería y Medicina, mismo criterio que abrir la ficha). El informe de derivación no lo incluye
    (DER-04).
  - **Tests:** `ContactoUrgenteLecturaTests` (integración: perfiles, ámbito, vigente, quitado y derivación),
    `ReferralReportBuilderTests` (el informe no lo incluye aunque el detalle lo tenga) y `EmergencyContactDisplayTests`.

- **Bloque 3 (usuarios profesionales, perfiles, unidades y residentes de Auxiliar; ADM-12 y ADM-13, ADM-04; historia 4 sin
  turnos ni permisos)** — 2026-10-01.
  - **Qué hace:**
    - `/Administracion/Usuarios` (ADM-12): las cuentas con algún perfil (vigente o revocado) en el centro, con nombre (o
      identificador), identificador de acceso, estado y perfiles vigentes con sus unidades. Tarjeta «Usuarios» en el inicio.
    - `/Administracion/NuevoUsuario`: identificador de acceso, nombre, perfil y unidades (casillas de las del ámbito de quien
      gestiona). La cuenta nace activa.
    - `/Administracion/Usuario` (ADM-13): datos, «Cambiar nombre» (`NombreUsuario`), «Suspender»/«Reactivar» (`EstadoUsuario`),
      perfiles vigentes y revocados, y «Conceder perfil» (`ConcederPerfil`).
    - `/Administracion/PerfilUsuario`: unidades vigentes (conceder y revocar, `UnidadPerfil`), residentes asignados de un
      perfil Auxiliar (asignar y retirar, `ResidentePerfil`), lo revocado y «Revocar perfil» (`RevocarPerfil`).
  - **Decisiones del usuario (2026-10-01):**
    - dos bloques: este, y los permisos configurables aparte (siguen por SQL; la matriz los pone en «COND política del centro»);
    - nombre visible nuevo en `cuentas`, obligatorio en el alta y editable con auditoría;
    - suspender o reactivar solo si todos los perfiles vigentes de la cuenta son de este centro (ADR 0005: retirar un centro
      no suspende la cuenta global); si no, se revocan los de este centro;
    - la propia cuenta de quien gestiona es de solo lectura.
  - **Suposiciones aprobadas con el plan:**
    - se ven todas las cuentas con algún perfil en el centro; las unidades que se conceden o revocan deben ser del ámbito de quien
      gestiona, y los residentes que se asignan, también (regla de `SqlAdministracionResidentDirectory`);
    - el alta lleva un perfil y al menos una unidad, así que toda cuenta nace ligada al centro. Un identificador que ya existe
      (en cualquier centro, sin distinguir mayúsculas) es un conflicto: para usar una cuenta que ya existe en otro centro, «Acceso de alguien de otro centro» (ADR 0007, I2b, 2026-10-23);
    - perfiles concedibles: Auxiliar, Enfermería, Medicina, Administración y Dirección Clínica; Familiar no;
    - revocar no pide motivo (las fuentes no lo definen); la última unidad de un perfil no se revoca; lo revocado no se
      reactiva; retirar el último residente de un Auxiliar lo deja sin nadie (ADR 0004);
    - la autorización es de centro, como la de los rangos de referencia: el servicio exige el ámbito activo de Administración
      y el repositorio lo repite dentro de la transacción, que además bloquea la cuenta gestionada (`UPDLOCK`).
  - **Implementación:** script `0023_gestion_cuentas_profesionales` (`cuentas.nombre_visible`, `TR_acc_update_guard`: el sujeto
    externo y la fecha de creación no cambian; `TR_acc_no_delete`). Las concesiones siguen en las tablas de `0002`.
    - Dominio en `Domain/Accounts/ProfessionalAccount.cs`; puertos en `Ports/IProfessionalAccountDirectory.cs`; lectura en
      `SqlProfessionalAccountDirectory` y escritura en `SqlProfessionalAccountRepository`. Auditoría sin datos: `ACCOUNT_CREATE`,
      `ACCOUNT_RENAME`, `ACCOUNT_SUSPEND`, `ACCOUNT_ACTIVATE`, `PROFILE_SCOPE_GRANT`, `PROFILE_SCOPE_REVOKE`,
      `PROFILE_UNIT_GRANT`, `PROFILE_UNIT_REVOKE`, `PROFILE_RESIDENT_GRANT` y `PROFILE_RESIDENT_REVOKE`.
    - El `OperacionId` del formulario es el id de la cuenta (alta) o del ámbito (conceder perfil): reenviar no duplica.
  - **Tests:** `AdministracionUsuariosTests` (integración, con la evidencia de autorización real), `ProfessionalAccountTests`
    (unitarios) y `ProfessionalAccountScreensTests` (funcionales, por HTTP).

- **Bloque 4 (permisos configurables, historia 4; e Inicio por permiso)** — 2026-10-01.
  - **Qué hace:** la pantalla de cada perfil (`PerfilUsuario`) tiene la sección «Permisos» con el catálogo de ese perfil,
    cada uno «no concedido» o vigente (desde cuándo y quién), y «Conceder» o «Revocar» (`PermisoPerfil`). Los revocados
    pasan al historial «Revocado». El Inicio enseña «Alta de residente» a Enfermería y «Rangos de referencia» a Medicina y
    Dirección solo si el ámbito activo tiene el permiso.
  - **Decisiones del usuario (2026-10-01):**
    - la «política del centro» de la matriz la aplica su Administración: concede y revoca cualquier permiso del catálogo
      de cada perfil, con auditoría y sin motivo;
    - `CLINICAL_DETAIL_READ` se concede desde la pantalla: solo habilita lo que ya existe (histórico de basal con finalidad
      «supervisión clínica», auditado);
    - el Inicio respeta los permisos.
  - **Suposiciones aprobadas con el plan:**
    - catálogo (`Domain/Accounts/ProfilePermissions.cs`):
      - Enfermería: alta de residente, basal inicial y reevaluación;
      - Medicina: basal inicial, reevaluación y rangos;
      - Dirección Clínica: lectura clínica detallada y rangos;
      - Auxiliar, Administración y Familiar: ninguno;
      - `BASELINE_DRAFT_CONTRIBUTE` no se ofrece, porque no se usa;
    - se gestionan en la pantalla del perfil, no en el alta;
    - rigen las mismas reglas que el bloque 3 (propia cuenta, perfil vigente, revocar sin borrar).
  - **Implementación:**
    - script `0024_permisos_por_perfil` (`TR_pp_profile_catalog`, THROW 50420: un permiso solo en los perfiles que lo usan;
      `REFERENCE_RANGES_MANAGE` sigue en el trigger de 0008);
    - `SqlProfessionalAccountRepository.GrantPermissionAsync`/`RevokePermissionAsync`, con auditoría
      `PROFILE_PERMISSION_GRANT`/`_REVOKE`;
    - `IProfileScopeDirectoryProvider.ListPermissionsAsync` y el caso de uso `ListActiveScopePermissions` para el Inicio.
  - **Tests:** en `AdministracionUsuariosTests` (evidencia real y trigger), `ProfessionalAccountTests` y
    `ProfessionalAccountScreensTests` (Inicio con y sin el permiso).

- **Bloque 5 (estructura del centro: unidades; ADM-05; historia 2, primer bloque)** — 2026-10-01.
  - **Qué hace:** `/Administracion/Estructura` (tarjeta «Estructura del centro» del inicio) lista las unidades concedidas al ámbito
    activo de Administración, activas e inactivas, con su nombre, código, estado y residentes ubicados. `NuevaUnidad` (código y
    nombre), `NombreUnidad` (renombrar) y `EstadoUnidad` (inactivar o reactivar).
  - **Decisiones del usuario (2026-10-01):** primer bloque de la historia 2 = solo unidades (crear, renombrar, inactivar); edificios,
    plantas, habitaciones, plazas y organigrama quedan fuera. Se prefirió a turnos y equipos porque estos necesitan primero la estructura.
  - **Suposiciones aprobadas con el plan:**
    - Administración gestiona unidades de centros ya provisionados; no crea centros;
    - se ven y gestionan solo las unidades concedidas al ámbito de Administración (deny-by-default, como Usuarios);
    - una unidad nueva se concede al ámbito de quien la crea; desde Usuarios se concede después a cada perfil;
    - el código (2 a 64 caracteres: letras sin acentos, dígitos, «-» y «_»; se guarda en mayúsculas) no cambia; el nombre sí;
    - código y nombre no se repiten dentro del centro (sin distinguir mayúsculas);
    - una unidad con residentes ubicados (ubicación vigente) no se inactiva; una inactiva no se ofrece en el alta de residentes ni en
      Usuarios, que ya filtraban por unidades activas; no se borra.
  - **Implementación:** script `0025_estructura_unidades` (`TR_units_guard`, THROW 50430: centro, código, edificio, planta y fecha de
    creación no cambian; `TR_units_no_delete`, THROW 50431). Sin tablas nuevas: `dbo.unidades` ya existía.
    - Dominio `Domain/Structure/CenterUnit.cs`; puertos `Ports/ICenterStructure.cs`; lectura en `SqlCenterStructureDirectory` y
      escritura en `SqlCenterStructureRepository`, que reutiliza `EnsureAdministratorAsync` y `AuditAsync` de
      `SqlProfessionalAccountRepository` (ahora `internal`). Cada escritura bloquea la fila del centro (`UPDLOCK`) para ordenar los
      cambios de estructura y comprobar código y nombre sin carreras.
    - Auditoría sin datos: `UNIT_CREATE`, `UNIT_RENAME`, `UNIT_DEACTIVATE`, `UNIT_ACTIVATE`.
    - El `OperacionId` del formulario es el id de la unidad: reenviar no la duplica; con otro código o nombre, conflicto.
  - **Tests:** `AdministracionEstructuraTests` (integración), `CenterUnitTests` (unitarios) y
    `Estructura_AdministracionCreaYRenombraUnaUnidad_YOtroPerfilNoEntra` en `ProfessionalAccountScreensTests` (funcional).

- **Perfil de plataforma: alta de un centro nuevo (script `0026`; ADR `0006-perfil-plataforma.md`)** — 2026-10-01. Cierra el hueco del
  primer ámbito de Administración de un centro nuevo.
  - **Qué hace:** un séptimo perfil, `PLATAFORMA`, con la pantalla `/Plataforma` (lista de centros y «Nuevo centro»). El formulario
    crea en una transacción el centro, su primera unidad, la cuenta de su primer administrador (nueva, con nombre), su ámbito de
    Administración y la concesión de la unidad. Desde ahí el administrador usa Estructura, Usuarios y el alta de residentes.
  - **Decisiones del usuario (2026-10-01):** pantalla dentro de la app (no script ni herramienta); perfil de sistema nuevo (no lista
    en configuración); centro + unidad + administrador en un solo paso.
  - **Suposiciones aprobadas con el plan:**
    - el operador pertenece a un centro reservado «Plataforma» (id fijo), porque `ambitos_perfil.centro_id` es `NOT NULL` y toda la
      autorización trabaja con un centro; sin unidades ni residentes;
    - la primera cuenta de plataforma es la raíz de confianza y la pone un seed (desarrollo) o un `INSERT` único (entorno real);
    - el administrador es siempre una cuenta nueva; un identificador existente es un conflicto;
    - el operador no ve datos clínicos ni de residentes, no se concede desde Usuarios y se suspende o revoca por SQL.
  - **Implementación:** script `0026_perfil_plataforma` (`PLATAFORMA` en `CK_ps_profile` y `CK_audit_profile`, el centro reservado y
    `TR_ps_platform_center`, THROW 50440/50441); seed `dev_seed_plataforma.sql` (cuenta `dev-plataforma`). Dominio
    `Domain/Platform/NewCenter.cs`; puertos `Ports/IPlatformCenters.cs`; `PlatformApplicationService`; `SqlPlatformCenterDirectory` y
    `SqlPlatformCenterRepository` (bloquea la fila del centro reservado). Auditoría sin datos: `CENTER_CREATE`, `UNIT_CREATE`,
    `ACCOUNT_CREATE`, `PROFILE_SCOPE_GRANT` y `PROFILE_UNIT_GRANT`. El `OperacionId` del formulario es el id del centro.
  - **Tests:** `PlataformaCentrosTests` (integración, incluido el recorrido del administrador nuevo y la denegación en los demás
    servicios), `NewCenterTests` (unitarios) y `Plataforma_CreaUnCentro_…` en `ProfessionalAccountScreensTests` (funcional).

- **Auditoría administrativa (historia 9; ADM-28 / AUD-01 a AUD-03; sin script)** — 2026-10-01.
  - **Qué hace:** `/Administracion/Auditoria` lista, del más reciente al más antiguo, las acciones administrativas del centro del ámbito
    con cuándo, qué, quién la hizo y con qué perfil, y la cuenta afectada, la unidad y el residente si constan. Se filtra por periodo, tipo de
    acción y cuenta afectada.
  - **Decisiones del usuario (2026-10-01):**
    - solo eventos administrativos, con una lista cerrada de acciones en código (los clínicos no salen);
    - lista filtrable sin totales: filtros por periodo, tipo de acción y cuenta afectada; nada de contadores por persona, orden ni filtro
      por actor (AUD-02: la auditoría no es un ranking de trabajadores).
  - **Suposiciones aprobadas con el plan:**
    - acciones incluidas, por código y sea cual sea el perfil que las hizo: cuentas, perfiles y permisos (concesiones y revocaciones de
      perfil, unidad, residente y permiso), estructura (`CENTER_CREATE` y las de unidades) y residentes y familias (alta, corrección de
      identidad, familiares, autorizaciones y contacto urgente). Fuera: las clínicas, `CLINICAL_DETAIL_READ` y `REFERENCE_RANGES_UPDATE`;
    - ámbito («COND ámbito» de la matriz): el centro del ámbito activo y, en los eventos con unidad, las unidades concedidas al ámbito;
    - periodo por defecto de 30 días, máximo 366, y como mucho 500 filas con aviso;
    - consultar la auditoría no se audita (AUD-01 no lo pide).
  - **Implementación:** sin script en su día (se creyó que `IX_audit_scope_time` cubría el acceso por centro y fecha; **no era cierto**, midió 6.834 lecturas de página con 300.000 filas: lo arregló el script `0080`, ver `docs/decisiones-arquitectura/analisis-crecimiento-auditoria.md`). `Domain/Audit/AdministrativeAudit.cs`;
    `Ports/IAdministrativeAuditDirectory.cs`; `SqlAdministrativeAuditDirectory` (una consulta que repite el ámbito de Administración,
    limita a la lista y resuelve los nombres con `LEFT JOIN`); `AdministracionApplicationService.ListAuditAsync`. Los tipos de la
    lectura no tienen texto libre ni contadores. Etiquetas en `AuditActionDisplay`.
  - **Tests:** `AdministracionAuditoriaTests` (integración, con el test por reflexión de AUD-02 y el de solo inserción),
    `AdministrativeAuditTests` (unitarios), `AuditActionDisplayTests` y `Auditoria_Muestra…` en `ProfessionalAccountScreensTests` (funcionales).

- **Turnos y equipos, primer bloque (historia 4; ADM-14, ADM-15, ADM-17; ORG-02, ORG-04 parcial; script `0027`)** — 2026-10-01.
  - **Qué hace:**
    - `/Administracion/Turnos`: catálogo de turnos del centro (nombre y horas). Crear, renombrar, inactivar y reactivar.
    - `/Administracion/Equipos`: equipos con nombre dentro de las unidades del ámbito. Crear, renombrar, inactivar y reactivar; `MiembrosEquipo` añade y da
      de baja cuentas.
    - `/Administracion/Planificacion` (dos semanas, filtro por unidad) y `PlanificarTurno`: un equipo en un turno para un rango de fechas y días de
      la semana, con aviso de solapamientos que Administración decide; `RetirarPlanificacion`.
  - **Decisiones del usuario (2026-10-01):**
    - alcance: catálogo + planificación puntual por unidad y fecha (una o varias fechas), con solapamientos que decide Administración; **sin
      recurrencias ni excepciones** (ADM-16);
    - un equipo es una entidad propia con nombre dentro de una unidad, a la que se asignan personas y turnos.
  - **Suposiciones aprobadas con el plan:**
    - un turno tiene nombre y horas; fin igual o anterior al inicio cruza la medianoche; las horas no se editan (para otras, otro turno);
    - un equipo es de una sola unidad, con nombre único en ella; nada se borra;
    - miembros: cuentas activas con un perfil vigente de Auxiliar, Enfermería o Medicina con la unidad del equipo concedida; una persona puede estar
      en varios equipos; alta y baja con historial;
    - una fila de planificación es (unidad, equipo, turno, fecha); se crea en lote y se retira, nunca se edita; mismo equipo y turno en la misma
      fecha, no dos veces (se omite);
    - conflictos (ADM-17): el mismo equipo en turnos que se solapan, y una persona en dos equipos con turnos que se solapan, calculados con los
      intervalos reales (cruce de medianoche incluido) y solo entre unidades del ámbito; con ellos, solo se guarda con una justificación obligatoria de
      hasta 500 caracteres, que queda en las fechas afectadas;
    - fechas: de 1 a 62 distintas, de hoy a un año vista; solo se retiran las de hoy en adelante;
    - planificar no concede acceso a nada; auditoría con categoría «Turnos y equipos».
  - **Decisión de implementación:** la confirmación de un solapamiento lleva una huella (SHA-256) de los que se enseñaron. Si cambian entre la
    vista y la confirmación, no se confirma y se vuelven a enseñar.
  - **Implementación:** script `0027_turnos_equipos` (`turnos_catalogo`, `equipos`, `equipos_miembros`, `planificacion_turnos`; triggers que impiden cambiar
    horas, centro o unidad, borrar, y reescribir miembros o planificación: solo se revoca o se retira; `UX_sch_active`, `UX_tm_active`).
    - Dominio `Domain/Scheduling/` (`Shift`, `Team`, `SchedulePlan`: fechas, justificación y `FindConflicts` puras);
    - puertos `ISchedulingDirectory`/`ISchedulingRepository` (catálogo, equipos y miembros) e `ISchedulePlanDirectory`/`ISchedulePlanRepository`
      (planificación);
    - `Sql*` correspondientes: cada escritura repite el ámbito de Administración y bloquea la fila del centro; la planificación recalcula los
      conflictos dentro de la transacción;
    - controlador parcial (`AdministracionController.Turnos.cs` y `.Planificacion.cs`);
    - auditoría sin datos: `SHIFT_*`, `TEAM_*`, `TEAM_MEMBER_ADD/REMOVE` (recurso: la cuenta, con la unidad del equipo), `SCHEDULE_CREATE/RETIRE`.
  - **Tests:** `AdministracionTurnosTests` y `AdministracionPlanificacionTests` (integración), `SchedulingTests` y `SchedulePlanTests` (unitarios),
    `TurnosYEquipos_…` y `Planificacion_ConSolapamiento_…` en `ProfessionalAccountScreensTests` (funcionales).

- **Turnos recurrentes con excepciones (historia 4; ADM-16; sin script)** — 2026-10-01.
  - **Qué hace:** una serie son las fechas guardadas en un mismo envío de «Planificar un turno» (el lote ya existía). Hasta **367 fechas** por
    serie (de hoy a un año vista), así que «de lunes a viernes durante todo el año» cabe en un envío. `Planificar un turno` admite
    **«Fechas a saltar»** (festivos; `AAAA-MM-DD` o `DD/MM/AAAA`, separadas por comas, espacios o líneas); `Ver serie` (`/Administracion/SeriePlanificacion`)
    enseña sus fechas activas, retira una fecha suelta (como antes) o **retira la serie desde un día** (`RetirarSerie`; lo anterior a hoy no se toca).
  - **Decisiones del usuario (2026-10-01):** series con horizonte de un año (no una regla sin fecha final) y excepciones tanto al crear como después.
  - **Suposiciones aprobadas con el plan:**
    - se sigue guardando una fila por fecha, así que los solapamientos se calculan igual y la BD no cambia (sin script: `lote_id` ya era la serie);
    - las fechas saltadas no se guardan (no hay fila ni regla que las recree); las que caen fuera del rango o de los días elegidos se ignoran;
    - retirar la serie hace un solo evento de auditoría `SCHEDULE_SERIES_RETIRE` (recurso: el lote, con la unidad), no uno por fecha; retirar una
      fecha suelta sigue siendo `SCHEDULE_RETIRE`;
    - sin fechas activas desde esa fecha, la retirada es un conflicto («ya estaba retirada»); un lote ajeno o de otro ámbito, acceso denegado.
  - **Implementación:** `SchedulePlan.MaxDates` pasa a 367 y la ventana de consulta tiene su propia constante (`MaxListDays` = 62);
    `ISchedulePlanDirectory.FindSeriesAsync` y `ISchedulePlanRepository.RetireSeriesAsync` (`SqlSchedulePlanDirectory`/`SqlSchedulePlanRepository`);
    `FindScheduleSeriesAsync`/`RetireScheduleSeriesAsync` en `AdministracionTurnosApplicationService`; `ScheduleEntry` lleva `BatchId`;
    `PlanFormModel.Saltar`, `SkippedDates()` y `Dates()`; vista `SeriePlanificacion.cshtml`.
  - **Tests:** integración (`AdministracionPlanificacionTests`: serie de 367 fechas, retirar desde una fecha con un solo evento de auditoría, pasado,
    conflicto al repetir, accesos denegados), unitarios (`SchedulePlanTests`) y funcionales (`PlanFormModelTests`; la prueba de la pantalla de
    planificación recorre fechas a saltar inválidas, serie, retirada y acceso denegado a Enfermería).

- **Edificios, plantas, habitaciones y plazas (historia 2; script `0029`)** — 2026-10-02. **Fases 1 y 2 hechas.**
  - **Decisiones del usuario (2026-10-02):** este bloque cubre edificios, plantas, habitaciones y plazas (el organigrama queda fuera: ningún
    documento lo define) y habitación y plaza son opcionales en el alta de residente. Mover a un residente de habitación o plaza es un traslado
    y espera a CJ.
  - **Suposiciones aprobadas con el plan:**
    - edificios y plantas son del centro (como el catálogo de turnos): cualquier Administración del centro los gestiona; nombre único por centro
      (edificio) y por edificio (planta); habitaciones y plazas serán de una unidad (fase 2);
    - una unidad puede tener edificio y planta (opcionales); `TR_units_guard` se recreó para permitir cambiarlos (centro, código y fecha de creación
      siguen inmutables) y `unidades.edificio_id`/`planta_id` tienen ahora claves foráneas compuestas;
    - nada se borra; inactivar un edificio exige que no tenga plantas ni unidades activas, y una planta, que no tenga unidades activas; reactivar
      una planta exige el edificio activo; crear una planta, un edificio activo; colocar una unidad exige edificio y planta activos y de ese edificio;
    - colocar una unidad solo agrupa: no da acceso a nadie ni cambia dónde está ningún residente.
  - **Qué hace la fase 1:** `/Administracion/Edificios` (crear edificios y plantas, renombrar, inactivar y reactivar), `UbicacionUnidad` (una sola lista
    «Edificio (sin planta)» / «Edificio · Planta» por unidad) y la columna «Edificio y planta» de Estructura. Auditoría `BUILDING_*`, `FLOOR_*` y
    `UNIT_LOCATE`.
  - **Implementación:** script `0029` (las cuatro tablas, sus triggers 50461–50468, claves foráneas de `unidades` y de `intervalos_ubicacion_residente`,
    e índice único `UX_rli_place_active`; antes de crearlas comprueba que no hay ids huérfanos); `Domain/Structure/CenterLayout.cs`;
    `ICenterLayoutDirectory`/`ICenterLayoutRepository` con `SqlCenterLayoutDirectory`/`SqlCenterLayoutRepository` (patrón de `SqlCenterStructureRepository`:
    ámbito repetido, bloqueo del centro, idempotencia por `OperacionId`); métodos en `AdministracionEstructuraApplicationService`; controlador parcial
    `AdministracionController.Edificios.cs`; vistas `Edificios`, `NombreEstructura` y `UbicacionUnidad`.
  - **Tests:** `AdministracionEdificiosTests` (integración), `CenterLayoutTests` (unitarios) y `Edificios_…` en `ProfessionalAccountScreensTests` (funcional).
  - **Fase 2 (habitaciones y plazas, alta y ficha):**
    - habitaciones y plazas son de una unidad del ámbito (como los equipos): nombre único por unidad y por habitación; crear exige la unidad (o la
      habitación) activa; inactivar una habitación o plaza exige que no tenga un residente ubicado; reactivar una plaza exige la habitación activa;
    - **alta de residente** (`Residents/Create`, la misma pantalla para Administración y para Enfermería con el permiso de alta): una sola lista opcional
      «Ubicación en la unidad» agrupada por unidad, con «Habitación 12» y «Habitación 12 · Cama A» (`r:{id}` / `p:{id}`). El servidor deduce habitación,
      edificio y planta de lo elegido y de la unidad, **ignora** el edificio y la planta que mande el cliente y valida habitación y plaza (activas, de esa
      unidad y centro, plaza libre); una plaza ocupada es `PLACE_OCCUPIED` (conflicto), otra elección no válida es `PLACE_INVALID`/`ROOM_INVALID`. Dos altas
      a la vez en la misma plaza: gana una (índice `UX_rli_place_active`) y la otra recibe `PLACE_OCCUPIED`;
    - la ficha administrativa muestra habitación y plaza en el historial de ubicación;
    - `/Administracion/Habitaciones?unidadId=` (habitaciones con sus plazas y su ocupación), `NombreHabitacion`/`NombrePlaza` (vista `NombreEstructura`
      compartida con edificios y plantas), `EstadoHabitacion`/`EstadoPlaza`; auditoría `ROOM_*` y `PLACE_*` con la unidad;
    - `ILocationOptionsDirectory`/`SqlLocationOptionsDirectory` y el caso de uso `ListActiveScopeLocations` (hermano de `ListActiveScopeUnits`) dan las
      opciones del alta; `SqlResidentRepository.ResolveLocationAsync` las valida dentro de la transacción;
    - **tests:** `AdministracionHabitacionesTests` (integración: crear, rechazos, renombrar y estado, alta con plaza, alta rechazada, 6 altas simultáneas, inactivar
      con residentes, opciones del alta por perfil, triggers e índice) y `Habitaciones_…` en `ProfessionalAccountScreensTests` (funcional).

- **Importar y exportar datos por ficheros (estudio de mercado R1; ADR 0010; script `0060`)** — 2026-10-21. **Hecho.**
  - **Decisiones del usuario (2026-10-21):**
    - solo la parte administrativa de R1 y **sin IA**: el emparejamiento de columnas es determinista (plantilla del centro, sinónimos, formato de
      los datos y, si no, a mano). La IA se reserva para el dictado del ADR 0009;
    - R1 lo decide Orlando y CJ confirma después los supuestos;
    - la exportación (estructura y censo) entra en esta entrega.
  - **Qué hace:**
    - `/Administracion/Importar`: estructura o residentes desde CSV, XLS o XLSX (5 MB, 2.000 filas, 60 columnas, primera hoja). Pasos: analizar,
      ajustar el emparejamiento, vista previa fila a fila (se importará / ya existe / error con su motivo) e importar. Opcionalmente se guarda
      el emparejamiento como plantilla, que se aplica sola a un fichero con las mismas cabeceras. Descarga de la plantilla vacía de ResidApp
      (`PlantillaImportacion`).
    - `/Administracion/Exportar`: estructura y censo de residentes activos del ámbito en CSV (UTF-8 con BOM, «;», protección contra fórmulas),
      con las columnas de ResidApp o con una plantilla de exportación creada a partir de un fichero de ejemplo de otra aplicación.
    - Fichas «Importar datos» y «Exportar datos» en el inicio.
  - **Reglas:**
    - se importa fila a fila con los casos de uso de siempre (`AdministracionEstructuraApplicationService`, `CreateResident`), así que valen las
      mismas validaciones, disparadores, seguridad por filas y auditoría que a mano;
    - lo que existe no se duplica: estructura por nombre normalizado, residente por referencia interna o por nombre y fecha de nacimiento entre los
      activos del ámbito, y un `OperacionId` del alta derivado de la fila;
    - una unidad existente no se cambia de edificio ni de planta y lo inactivo no se usa;
    - los residentes no crean estructura;
    - el sexo nunca se deduce, y vacío es «No consta»;
    - el fichero no se guarda (lo reenvía `wwwroot/js/intercambio.js` en cada paso) y el análisis no enseña sus valores;
    - no se importan usuarios (`sujeto_externo` es inmutable y espera al ADR 0007), familiares ni nada clínico.
  - **Auditoría:** `IMPORT_RUN`, `EXPORT_RUN` (antes de entregar el fichero) y `EXCHANGE_TEMPLATE_SAVE`, sin datos, en la categoría «Importación y
    exportación».
  - **Implementación:**
    - script `0060` (`plantillas_intercambio`, bajo `seg.pol_centro`);
    - `Application/Intercambio/` (`ExchangeCatalog`, `ColumnMatcher`, `ExchangeValues`, `ImportPlanning` con `StructureImport` y
      `ResidentImportPlanner`, `CsvExport`);
    - `Ports/IExchange.cs` y `AdministracionIntercambioApplicationService`;
    - `Infrastructure/Intercambio/ExcelTableFileReader.cs` (ExcelDataReader 3.9.0, MIT), `SqlExchangeDirectory` y `SqlExchangeRepository`;
    - `AdministracionController.Intercambio.cs`, las vistas `Importar`, `Exportar`, `_ImportarEmparejamiento`, `_ImportarInforme`,
      `_ExportarEmparejamiento` y `_IntercambioAviso`, y `intercambio.js`.
  - **Tests:**
    - unitarios: `IntercambioTests`;
    - integración: `IntercambioTests` (estructura, residentes, reimportar, plantillas aisladas por centro, exportación auditada, Enfermería sin
      acceso) y `ExcelTableFileReaderTests`;
    - funcionales: `IntercambioScreensTests`.
  - **Supuestos a confirmar con CJ (no bloquea):** `docs/pendientes-cj/archivados/importacion-exportacion-confirmaciones-cj.html`.

## Pendiente

### Respuestas de CJ del 2026-10-25, por construir

CJ contestó cinco cuestionarios que tocan este vertical (`docs/pendientes-cj/*.respuestas.json`). Lo que confirma lo que ya hace la app no se repite aquí.
Orden decidido con Orlando: dictado por voz (va en `continuar-construccion.md`), Portal Familiar, foto e inicio, importación, organigrama y resumen periódico.

- **Portal Familiar** (`portal-familiar-confirmaciones-cj` y tercera tanda) — **hecho el 2026-10-25, script `0070` (el resumen periódico, el 2026-10-26, script `0074`); quedaban solo las respuestas que esperaban al correo (ADR 0012): portal 3.2, tercera 6.1 y 6.2, ya construidas (ver más abajo).** Revisado el 2026-10-28 contra el código: tercera 4.1 es **parcial** (aviso de «ubicación pendiente» por «sin plaza» solo si la unidad tiene plazas activas configuradas; `SqlAdministrationOverview.cs`, a comentar con CJ) y tercera 6.4 (sin notificaciones push) se cumple por ausencia: la app no tiene `push` ni permisos de notificación.
  - Al suspender o dar de baja al residente, el acceso de la familia **se corta solo**, y vuelve al reactivarlo (portal 1.3): `AccessibleLinks` exige
    `estado = 'ACTIVE'` y ninguna suspensión abierta; no toca la autorización. Las citas y solicitudes abiertas **se cancelan y se cierran solas con la baja, no con la suspensión** (CJ, `archivados/portal-familiar-cuarta-tanda-cj`, 1.1 B, **hecho el 2026-10-28, script `0078`**, ver abajo).
    Sin acceso, el título es «Ahora no tienes acceso a ningún residente».
  - Una corrección **deja de verse cuando deja de verse el original** (portal 4.2): `FamilyPortalVisibility.IsCorrectionVisible`.
  - Al entrar, **lo publicado desde la última visita** de esa cuenta a ese residente lleva «Nueva» y una **propuesta de cita viva** se destaca (tercera 6.3):
    tabla `portal_familiar_visitas` (solo la última visita; quién leyó qué sigue en la auditoría). En la primera visita todo es nuevo (**suposición**,
    pregunta 3.1 de la cuarta tanda; **CJ lo confirmó el 2026-10-28, opción A**).
  - En la solicitud de cita, junto al comentario: «No escribas datos clínicos detallados; el equipo te llamará» (portal 6.1).
  - Una propuesta del centro **caduca a las 48 horas o 24 horas antes de la cita, lo que llegue antes** (portal 6.4; `AppointmentRequestRules.ProposalExpiresAt`,
    columnas `propuesta_en` y `propuesta_caduca_en`); después, Administración vuelve a proponer (el trigger admite PROPUESTA → PROPUESTA). Solo se ofrecen
    huecos a más de 24 horas, porque los demás nacerían caducados (**suposición**, pregunta 2.1 de la cuarta tanda; **CJ lo confirmó el 2026-10-28, opción A**: si hay prisa, se acuerda por teléfono).
  - **La baja cancela las citas futuras y cierra las solicitudes abiertas (cuarta tanda 1.1 B) — hecho el 2026-10-28, script `0078`.** Solo las de ese residente (no las de la misma familia con otros residentes), en la transacción
    de la baja (`SqlResidentStatusRepository.DischargeAsync`, que ahora devuelve `DischargeOutcome` con eventos cerrados, citas canceladas y solicitudes cerradas). El historial de la cita y de la solicitud llevan `causa_codigo = BAJA_RESIDENTE` (se lee como
    «sistema, a causa de la baja del residente»); la autoría sigue siendo la cuenta de Administración que dio la baja (no hay cuenta de sistema, como en `0042`), con motivo fijo; dos triggers (`TR_citas_cambios_causa`, `TR_citas_solicitudes_cambios_causa`)
    solo admiten esa causa con una baja del residente en la misma transacción y con el motivo fijo. Auditoría `APPOINTMENT_CANCEL_DISCHARGE` y `APPOINTMENT_REQUEST_CLOSE_SYSTEM` (categoría «Citas»). La propuesta viva que se cierra libera su hueco. La pantalla de baja
    dice antes de confirmar cuántas citas y solicitudes se verán afectadas y que **la familia no recibe aviso** (`PreviewDischargeAsync`); al reactivar no se restauran.
    - **Suposiciones mías:** «futura» es `inicio_en` posterior a la hora de la baja, así que una cita confirmada ya pasada no se toca y sigue en «Citas pasadas sin cerrar» (de un residente de baja, hasta que Administración la finalice a mano); la reserva directa
      que llegara a la vez que la baja no se bloquea (el portal ya no ve al residente).
    - **Privacidad (agente `dpo-residapp`, 2026-10-28):** admisible con condiciones, todas cumplidas en el código: historial con causa y motivo fijo, aviso previo, alcance exacto con prueba por cada límite, auditoría solo con identificadores. **Falta, para validar una persona antes
      de datos reales** (anotado en `docs/privacidad/antes-de-datos-reales.md`): el texto informativo del Portal Familiar (que al terminar la estancia se cancelan las citas futuras y se cierran las solicitudes), quién avisa a la familia y por qué canal, la línea en el registro
      de actividades y el plazo de conservación.
    - **Tests:** `BajaCancelaCitasTests` (integración, 4: cancela y cierra con historial y auditoría y sin tocar a otro residente ni lo pasado, la suspensión no toca nada, sin citas el aviso va a cero y solo ve el aviso su Administración, y la base de datos rechaza la causa sin baja
      en la misma transacción), el funcional `Baja_AvisaAntesDeLasSolicitudesQueCerraria_YLasCierraAlConfirmar_ConLaAppEntera` y `EstadoResidenteTests` ajustado al nuevo resultado.
  - Lista de **citas pasadas sin cerrar** arriba de la agenda y su cifra en el inicio de Administración, que las sigue finalizando a mano (portal 5.8).
  - Tests: `PortalFamiliarTests` (suspensión y baja, novedades nuevas), `CitasSolicitudesTests` (caducidad a 48 horas y 24 horas antes, volver a proponer),
    `CitasTests` y `AdministracionInicioTests` (citas pasadas sin cerrar), `CorrectorasYRetiradasTests`, unitarias y `PortalFamiliarFlowTests`.
  - Corregir, solo mientras la familia vea el original (`FamilyCommunicationStatusView.CanCorrect`, y `FAMILY_COMMUNICATION_NOT_VISIBLE` en la transacción); retirar
    sigue cabiendo después. La lista del personal enseña los de 30 días y además los anteriores que la familia todavía ve (un relevante, hasta 6 meses), para
    poder corregirlos; la tabla de frecuencia de Dirección sigue contando solo los 30 días. Test `UnRelevanteDeHaceMasDe30Dias_…`.
  - **Resumen periódico** (tercera 1.1 a 1.5) — **hecho el 2026-10-26, script `0074`:** recopilación automática de los comunicados ya publicados en el periodo, sin texto nuevo;
    una frecuencia para todo el centro; si no hay nada, no se publica nada; se suma a los comunicados sueltos. La 1.3 («lo prepara y lo aprueba Enfermería, al guardarlo») no
    aplica a una recopilación automática, que no tiene redacción ni aprobación: **interpretación mía**, a confirmar si el resumen llegara a llevar texto nuevo.
    - **Decisiones de Orlando (2026-10-26, de producto, no de CJ):** frecuencias **diaria y semanal** (por defecto semanal); el corte es la **hora de publicación del centro**
      (19:00 por defecto), con el semanal cerrando el **domingo** (periodo de un domingo al siguiente, sin huecos: un comunicado justo en el corte entra en el periodo que cierra);
      **«solo relevantes» queda fuera por ahora**; el resumen es la **lista con fecha, tipo y texto** de cada comunicado; solo el **último periodo cerrado**.
    - **Cómo está hecho:** no se guarda, se **calcula al leer** (la app no tiene tareas en segundo plano). La frecuencia es una columna más del horario del centro
      (`comunicados_horario_centro.resumen_frecuencia_codigo` y, en el historial, `resumen_anterior_codigo` y `resumen_nuevo_codigo`; sin fila vale semanal),
      y se elige en «Horario de los comunicados» (`FamilyCommunicationScheduleSettings.SummaryFrequency`, auditoría `FAMILY_SCHEDULE_UPDATE`). El periodo lo da
      `FamilyCommunicationSchedule.LastClosedSummaryPeriod`; `SqlFamilyPortalReader.Summarize` filtra los visibles publicados en él, sin los retirados (una correctora cuenta como una
      novedad más) y `FamilyPortalResidentHome.Summary` lo entrega (null si no hay nada). Vista: tarjeta «Resumen semanal/diario» arriba de «Novedades del centro», con «Nuevo» hasta la
      siguiente visita.
    - **Tests:** unitarios (`FamilyCommunicationScheduleTests`: periodo diario y semanal, cambio de hora, validación), `ResumenPeriodicoTests` (integración: contenido, límites, retirados,
      sin resumen, «Nuevo», diaria/semanal, otro centro, historial y fila), y funcionales (`PortalFamiliarFlowTests`, `ResidentsFlowTests.Administracion_CambiaElHorarioDeLosComunicados`).
    - **Sin cerrar:** el aviso activo a la familia (correo o notificación) no existe: la app no envía correos (ADR 0012); y si CJ quiere «solo relevantes» o texto nuevo en el resumen,
      hay que revisar la 1.3.
- **Foto del residente** (`archivados/foto-residente-confirmaciones-cj`) — **hecho el 2026-10-25, script `0071`:**
  - El consentimiento guarda **quién lo firmó (el residente o su representante) y la fecha** (1.1; `ResidentPhotoConsent`, columnas
    `consentimiento_firmante_codigo` y `consentimiento_fecha`). Las fotos que había no lo tenían y `0071` **las borró** (decisión de Orlando).
  - **«No quiere foto»** (1.2; tabla `fotos_residente_negativas`): borra la foto y no deja poner otra hasta quitar la marca (`RESIDENT_PHOTO_REFUSED`;
    auditoría `RESIDENT_PHOTO_REFUSAL_SET` y `_CLEAR`). La marca se conserva al dar de baja.
  - **Enfermería solo con el permiso `RESIDENT_PHOTO_MANAGE`** que da Administración en su perfil (1.3), comprobado también dentro de la transacción. Las
    Enfermerías que ya existían lo perdieron (decisión de Orlando); la semilla se lo da, una sola vez, a las de los centros de prueba.
  - **Se borra al dar de baja** (2.2), en la transacción de la baja y con su `RESIDENT_PHOTO_REMOVE`; la suspensión la conserva.
  - **Aviso a los 12 meses** (2.3; `ResidentPhotoRenewal`): en la ficha de Administración, en el inicio y en el filtro `FotoAntigua`.
- **Alta y ubicación** (foto 3.1 y tercera 4.1) — **hecho el 2026-10-25, sin script:** en el alta la cama es obligatoria si la unidad tiene alguna libre, salvo
  «Pendiente de asignar» (`PLACE_REQUIRED` en `SqlResidentRepository`, `CreateResidentCommand.UbicacionPendiente`); la habitación sola no basta. Solo en el
  alta (decisión de Orlando): trasladar y reactivar no cambian y la importación la pasa como pendiente. «Ubicación pendiente» en el inicio y en el filtro
  `UbicacionPendiente` (antes `SinHabitacion`) = sin habitación, o sin cama en una unidad con camas configuradas (en las que no tienen, la cama es opcional).
- **Inicio de Administración** (tercera 4.4) — **hecho el 2026-10-25, sin script:** lo primero, los **residentes sin contacto urgente ni motivo**
  (`SqlAdministrationOverview.WithoutEmergencyContact`, la misma regla que `EmergencyContactSet.Current`; filtro `SinContactoUrgente`); lo último, las
  **cuentas profesionales suspendidas, sin perfil vigente o con un perfil sin unidades** (`ProfessionalAccountAttention`; enlace a `Usuarios?revisar=true`).
  Los residentes de Los Almendros sin contacto (todos menos Rosa) salen ahí: es lo esperado.
- **Importación y exportación** (`archivados/importacion-exportacion-confirmaciones-cj`) — **hecho el 2026-10-26, script `0072`:**
  - El residente importado queda con **la fecha de ingreso que traiga el fichero**, si la trae (1.1): columna `residentes.fecha_ingreso` (`DATE NULL`, nunca anterior al
    nacimiento; la aplicación rechaza una posterior a hoy), campo `ExchangeField.FechaIngreso` («Fecha de ingreso», solo al importar residentes, no entra en el censo
    exportado) y `CreateResidentCommand.FechaIngreso`. Se ve en la ficha de Administración (`AdministrativeResidentSummary.AdmissionDate`); «Fecha de alta» sigue siendo la
    de ResidApp. El alta a mano no la pide y los residentes anteriores no la tienen. El formato de fecha elegido vale para nacimiento e ingreso.
  - «Ya existe» **solo si coincide la referencia interna** (1.2). Con el mismo nombre y fecha de nacimiento pero otra referencia (o ninguna), o repetidos en el propio
    fichero, la fila sale como **«Posible duplicado»** (`ImportOutcome.PosibleDuplicado`) y no se importa salvo que quien importa marque **«Importar de todos modos»**
    en esa fila (`ExchangeMappingInput.ConfirmedRows`, `Confirmadas` en el formulario; la vista previa se recalcula al marcar). Dos filas con la misma referencia siguen
    siendo error. La operación del alta de una fila confirmada incluye su número de fila, para que dos homónimos idénticos en un fichero no se confundan en la
    idempotencia. Un fichero sin referencias avisa de nuevo al reimportarse (nunca duplica sin confirmar). `intercambio.js` iguala las dos casillas de cada fila (lista
    móvil y tabla): sin eso, desmarcar la visible dejaba confirmada la oculta (lo encontró el recorrido en Chrome).
  - La vista previa y el resultado cuentan cuántos residentes quedan con el sexo «No consta» (1.4; `ImportReport.SexNoConsta`).
  - Exportar muestra el aviso «Contiene datos personales: guárdalo en un lugar seguro y bórralo cuando termines» (2.1). Importar y exportar ya quedaban en la auditoría
    (`IMPORT_RUN`, `EXPORT_RUN`).
  - Sin cambios, ya era así: nombre y apellidos unidos (1.3), sin familiares (1.5), censo mínimo (2.1), solo Administración (2.2). **Exportar registros asistenciales
    (3.1): después del piloto**, cuando se sepa qué programa usa el centro (y con contrato de encargado, auditoría y probablemente evaluación de impacto).
  - Tests: unitarios `IntercambioTests` (duplicados, confirmación, fecha de ingreso, emparejador), integración `IntercambioTests` (fecha guardada y listada, homónimo
    confirmado y reimportación) y funcionales `IntercambioScreensTests` (casilla, contador y aviso de exportar). Manual al día.
- **Organigrama y cargos (ADM-07)** (`archivados/organigrama-y-cargos-cj`, 8 decisiones) — **hecho el 2026-10-26, script `0073`:**
  - **Datos** (`cargos`, `cargos_ocupantes`, `cargos_unidades`, las tres bajo `seg.pol_centro`): los ocupan **cuentas del centro o solo un nombre** (1.1; sin contacto);
    cada cargo dice si es de **una persona o de varias** (1.3; trigger de ocupante único), depende de **un superior** (1.5; trigger anti-ciclos con recorrido recursivo y
    `FORCESEEK`) y lleva una **nota** de coordinación funcional; una persona puede tener **varios cargos** (1.4); se liga a **una o varias unidades** (1.6; los equipos de
    turnos, aparte). **Solo lo actual** (1.7): las personas y las ligas de unidad se añaden y se **borran**; los cargos **no se borran, se inactivan** (decisión de Orlando),
    para que la auditoría siga resolviendo su nombre.
  - **Decisiones de Orlando en la planificación:** (a) cualquier Administración del centro gestiona (no solo la principal); (b) la auditoría no guarda nombres: dice quién
    cambió qué cargo y cuándo (`POSITION_*`, categoría «Organigrama y cargos», con el nombre del cargo), **no quién lo ocupó antes**: así no hay registro de personal. **Se
    le dice a CJ** al archivar su cuestionario (matiza su 1.7); (c) la plantilla de ocho cargos (`PositionTemplate`) solo se carga con el centro sin cargos (1.2).
  - **Suposiciones mías, editables por el centro:** cuáles de los ocho son «una persona» (Dirección del centro, Dirección médica, Coordinación de Enfermería y
    Responsable de Administración); «Entidad titular o gerencia» no entra en la plantilla (el centro la añade como cargo si quiere, CJ 1.1); el personal administrativo va en
    la nota del Responsable de Administración y no como noveno cargo; Auxiliares dependen de Responsable de unidad (con nota si el centro no usa esa figura).
  - **Reglas:** inactivar exige sin ocupantes ni cargos activos dependientes; reactivar, superior activo; no se ocupa un cargo inactivo; el nombre es único por centro sin
    mayúsculas ni acentos. Quien gestiona **solo liga unidades de su ámbito** y al guardar se conservan las ligas a unidades que no tiene (`ReplaceUnitsAsync`). Los mensajes
    en español de los `POSITION_*` están en `ApplicationResult.Normalize` (`PositionFailures`); los triggers lanzan los mismos códigos (505xx, hasta 50557).
  - **Pantallas:** gestión en `/Administracion/Cargos` (lista anidada, `NuevoCargo`, `EditarCargo`, `OcuparCargo`, `EstadoCargo`, `QuitarOcupante`, `CargarPlantilla`; ficha en el
    inicio de Administración) y **consulta para todos los profesionales** en `/Organigrama` (enlace «Organigrama» en la barra superior; `OrganigramaApplicationService`
    revalida el ámbito y rechaza a la familia y a Plataforma, que vuelven a su inicio). Consultarlo no se audita. Un cargo no concede permisos: no se toca `permisos_perfil`.
  - **Lección:** una columna con colación propia (`Latin1_General_100_CI_AI`) mezclada con las de la BD (`Modern_Spanish_CI_AS` aquí) da «collation conflict» en un `COALESCE`
    u `ORDER BY`: usa `COLLATE DATABASE_DEFAULT` en la lectura.
  - **Tests:** unitarios `OrganigramaTests`, integración `AdministracionOrganigramaTests` (15) y funcionales `OrganigramaScreensTests` (3). Guía 5 de CJ (prueba 17), Manual y
    flujo de trabajo al día.
- **Aviso de propuesta de cita por correo (tercera 6.1) — construido el 2026-10-30, apagado por defecto, script `0081`** (ADR 0012, «Estado de la construcción»; `docs/privacidad/aviso-cita-por-correo.md`). CJ contestó `aviso-citas-por-correo-cj` el 2026-11-02 (6/6): **la casilla «Dirección confirmada con la familia» está construida (2026-11-02, script `0084`)**: Administración la marca tras leerle la dirección a la persona, desde la ficha del familiar (añadir y editar; no en el alta del residente); sin ella no sale ningún aviso, ni el de propuesta ni el de cambio, y confirmar después no manda el aviso atrasado. Falta la validación de una persona antes de usarlo con direcciones reales. Atiende a una familia con dudas Administración (el cambio de dirección queda en la auditoría como `FAMILY_EMAIL_CHANGE`); la familia podrá apagar los avisos desde el portal, más adelante (3.2).
- **Lo que esperaba al correo (ADR 0012, aceptado el 2026-10-30) está construido y apagado por defecto:** el aviso genérico por correo de las propuestas de cita (tercera 6.1), el recordatorio el día antes (6.2, 2026-11-14) y el código por correo
  para que entre el familiar (portal 3.2, con límite de intentos, caducidad de sesión y aviso de accesos nuevos; 2026-11-26, `docs/privacidad/codigo-acceso-familiar-por-correo.md`; encendido en Azure dev el 2026-11-27).
  - **Recordatorio de la víspera, respuestas de CJ del 2026-12-19** (`confirmaciones-rapidas-cj`): de acuerdo con uno por cita y día (2.5). Pide añadir «Si no vas a poder acudir, avísalo cuanto antes» (2.6), **construido el 2026-12-20 en la rama `feat/recordatorio-avisar-si-no-acude`, pendiente de PR**: versión 2 de `ReminderTemplate.cs`, con la frase en catalán como propuesta (la revisa quien sepa catalán), y puestos al día Privacidad y el borrador de la política, la ficha del familiar, el guion de Administración, el Manual, las guías de Administración y Familia y «Flujo de trabajo». Para `dpo-residapp` no cambian los datos, los destinatarios, la finalidad ni la conservación.

En el orden propuesto (cada bloque se planifica antes de construirlo):

1. **Traslado y baja/reactivación del residente:** hecho el 2026-10-07 (ver «Traslado, baja, reactivación y suspensión»); el traslado por Enfermería con permiso específico está hecho desde el 2026-11-20 (ver «Traslado, baja, reactivación y suspensión»).
2. **El organigrama y los cargos (ADM-07):** hecho el 2026-10-26 (ver «Organigrama y cargos» arriba). Los turnos recurrentes con excepciones (ADM-16), el equipo entrante de los seguimientos y los edificios, plantas, habitaciones y plazas ya están hechos (2026-10-01/02).
3. **Panel completo (10):** hecho el 2026-11-27 (ver «Panel de gestión» arriba). Las publicaciones familiares (historias 5 y 6) y las citas (7 y 8, con reserva directa y con solicitud previa) ya están hechas.

Huecos de lo ya construido:

- **Alta de residente:** desde el 2026-10-01 la unidad se elige entre las del ámbito activo, y esas unidades se crean, renombran e
  inactivan desde Estructura (bloque 5). Un centro nuevo ya no necesita SQL: el perfil de plataforma lo crea con su primera unidad y
  su administrador. Solo la primera cuenta de plataforma se pone fuera de la aplicación (raíz de confianza, ADR 0006).
- **Inactivar una unidad:** se comprueba que no tenga ubicaciones vigentes dentro de la transacción, pero un alta de residente que
  llegue a la vez no se bloquea (el alta autoriza la unidad antes, y la clave foránea no mira el estado). Es una carrera muy
  estrecha; si importa, habrá que comprobar el estado de la unidad al insertar la ubicación.
- **Turnos y equipos:** las recurrencias son series de hasta un año (una fila por fecha, sin regla abierta): lo que quede después hay que volver a planificarlo. Los seguimientos ya eligen el equipo entrante entre los equipos de la unidad (`0028`), pero no miran el turno planificado.
  Inactivar un equipo o un turno no retira lo ya planificado. Un equipo o turno ya usado no se corrige (las horas
  no cambian: se crea otro). La planificación no se edita: se retira y se vuelve a planificar. La vista solo enseña dos semanas, sin cuadrícula
  semanal ni vista por persona. Los conflictos se calculan entre unidades del ámbito de quien planifica; otra Administración con otro ámbito
  puede planificar sin ver lo de este.
- **Auditoría:** solo cubre las acciones que existen hoy. Las de horarios, citas y retiradas de publicaciones se añadirán a la lista cerrada
  cuando se construyan. No se audita la propia consulta, ni hay exportación. Los eventos de acciones sin unidad (cuentas y perfiles) los
  ve cualquier Administración del centro, aunque la cuenta afectada tenga unidades de otro ámbito.
- **Estructura:** una unidad que ya está en tu ámbito sí se concede al perfil de otra cuenta, **también a otra Administración** (Usuarios → persona →
  perfil → «Añadir unidad»; lo cubre `UnaUnidadDelAmbito_SeConcedeAlPerfilDeOtraAdministracion_…`; este pendiente decía lo contrario por error). Lo que
  sigue sin existir: ver las unidades del centro que no están en el ámbito propio y concederse (o conceder) una unidad que no se tiene, de modo que una
  unidad que ningún ámbito de Administración tenga no se puede recuperar desde la app. Es una decisión de política (¿quién puede ampliar su propio
  ámbito dentro del centro?) que no está en ningún documento; el organigrama (ADM-07) y los cargos ya existen, pero no dan permisos. Preguntado a CJ en
  `docs/pendientes-cj/archivados/administracion-ambito-familiares-cargos.html` (tema 1, con la opción de impedir que una unidad se quede sin Administración).
- **Niveles de ubicación:** edificios, plantas, habitaciones y plazas existen (script `0029`) y se eligen al dar de alta, pero **cambiar de habitación o de plaza**
  (y liberar una plaza al dar de baja) se hace desde la ficha con «Trasladar» (script `0040`); dar de baja libera la plaza (script `0041`). Desde el 2026-10-02 Enfermería,
  Medicina y Auxiliar ven la habitación y la plaza junto a la unidad (listas, ficha y registro del residente; `ResidentLocationLabel`, sin script). Una unidad o una habitación que se inactive justo mientras llega un
  alta a ella no se bloquea (carrera muy estrecha, como la de las unidades).
- **Usuarios:** desde el 2026-10-22 (ADR 0007, I2) la ficha de la cuenta y la autorización del familiar entregan la invitación de acceso
  o de recuperación (hoja con QR, 72 horas, un solo uso); una cuenta que ya existe en otro centro se vincula con «Acceso de alguien de otro centro» (ADR 0007, I2b, hecha el 2026-10-23: hoja sin decir a quién, la persona acepta con su segundo factor y Administración confirma; solo personal; esas cuentas las suspende y recupera Plataforma);
  no se restringe por residente a Enfermería, Medicina o Dirección; «Mi cuenta» (ADM-30, hecha el 2026-10-22, ADR 0007 I3: contraseña, códigos de recuperación y sesiones propias; el segundo factor solo se prepara desde una invitación; ADR 0007 I4, hecha el 2026-10-23: passkeys, que se registran y quitan aquí con contraseña y código del móvil, y Plataforma entra solo con passkey; el cambio de perfil ya es «Cambiar ámbito»). Fuera de estas pantallas, el
  nombre de la cuenta solo se usa en la firma del PDF de derivación (2026-10-01). Los permisos no se eligen en el alta ni
  en «Conceder perfil», sino después en la pantalla del perfil.
- **Familiares:** desde el 2026-10-02 un familiar se vincula a un segundo residente (`VincularFamiliar`, sin script; auditoría `FAMILY_MEMBER_LINK`;
  ver más abajo), pero **no se puede desvincular**; la edición
  de sus datos lleva desde el 2026-10-02 un token de concurrencia (huella SHA-256 de los datos que enseñó la pantalla, `FamilyMemberData.Version`, sin
  script): si otra persona los cambió entretanto, se rechaza (`FAMILY_MEMBER_CONFLICT`) y se vuelve a enseñar el formulario con los datos actuales; un
  cambio que deja los datos como estaban (A→B→A) no se detecta. La «fecha efectiva» de ADM-11 es siempre el momento del cambio. Ninguna cuenta
  de familiar existe todavía: llegará con el Portal Familiar y el proveedor de identidad.
  - **Vincular un familiar existente (2026-10-02; suposiciones mías; SUSTITUIDA el 2026-10-10 por la respuesta 1.1 de CJ: ahora se busca en todo el centro, ver arriba):** solo se ofrecían los familiares ya
    vinculados a algún residente **del ámbito de quien gestiona** y no a este (`SqlAdministracionResidentDirectory.LinkableFamilySelect`; así nadie
    descubre a personas ligadas solo a residentes ajenos u otros centros), y la escritura repite ese filtro dentro de su transacción; la relación se
    escribe para cada residente; vincular no abre la autorización (FAM-01); un par ya vinculado es conflicto y cualquier otro motivo, acceso denegado;
    el identificador del formulario es el del vínculo (un reenvío no duplica). Los datos de contacto son compartidos: editarlos desde un residente
    cambia a todos, y la pantalla de edición avisa con el número de otros residentes (`ResidentFamilyMember.OtherResidentLinks`), sin decir cuáles.
    **Resuelto por CJ (2026-10-07):** desvincular (2.1, hecho en `0045`) y que quien edita un familiar compartido no ve los residentes ajenos a su ámbito (2.2, opción A: «está bien así», lo cambia cualquiera que gestione a alguno de sus residentes; fijado con `FamiliarEnUnidadesDistintas_LoEditaCualquieraQueGestioneAAlgunoDeSusResidentes_SinVerLosDemas`). Preguntados
    a CJ, con la confirmación del filtro por ámbito, en `docs/pendientes-cj/archivados/administracion-ambito-familiares-cargos.html` (tema 2).

## Guardado para el futuro (CJ, 2026-10-07)

Respuestas de `administracion-ambito-familiares-cargos` y `continuidad-supervision-comunicacion` que CJ pidió guardar sin construir:

- **Organigrama (ADM-07), hecho el 2026-10-26 (ver arriba); lo que se guardó para el futuro era:** estructura organizativa del personal del centro (cargos y equipos, quién los ocupa y de quién dependen; distinto de la estructura física y de los turnos). Administración debería poder registrar y actualizar esas relaciones; **ocupar un cargo no concede permisos** (los roles y ámbitos se asignan aparte). Estructura orientativa y adaptable a cada centro: Dirección del centro (depende de la entidad titular o gerencia); Dirección médica / Coordinación médica (de Dirección, si existe); Coordinación / Supervisión de Enfermería (de Dirección, con coordinación funcional con la médica); Responsable de unidad o planta (de Coordinación de Enfermería, si el centro usa la figura); Medicina (de Dirección médica o, sin ella, de Dirección); Enfermería (de Coordinación de Enfermería; una o varias unidades); Auxiliares / Gerocultores (del responsable de unidad o, sin él, de Coordinación de Enfermería); Responsable de Administración (de Dirección; el personal administrativo depende de él).
- **Calendario de turnos con asignación de personas y bandejas personales, futuro:** Dirección de Enfermería gestionaría en la aplicación el calendario y quién va en cada turno y unidad, de modo que los seguimientos aparecieran en bandejas personales. Hasta entonces, **bandeja común por unidad** para Enfermería y otra para Medicina.
- **Administración «principal» del centro** (1.1 y 1.2) — **hecho el 2026-10-08, script `0047`:** la marca es un historial inmutable (`administraciones_principales_cambios`, estado = último cambio; triggers de numeración sin huecos y solo ámbitos ADMINISTRACION; no tiene política RLS por ser de provisión, como `ambitos_perfil_unidad`). Solo la principal ve todas las unidades del centro y se añade las que no tiene (`/Administracion/AmbitoCentro`, `AdministrationScopeApplicationService`, `SqlAdministrationScope`; auditoría `ADMIN_SCOPE_UNIT_ADD`), y marca o quita la marca a otra Administración desde la ficha de su perfil (`ADMIN_PRINCIPAL_SET`; el centro conserva al menos una: `ADMIN_PRINCIPAL_LAST`). Soporte de la plataforma: `/Plataforma/Centro` lista las Administraciones y unidades de un centro y permite marcar la principal y añadir una unidad al ámbito de cualquier Administración; el primer administrador de un centro nuevo nace principal. 1.2: no se impide que una unidad se quede sin Administración (la principal o el soporte la recuperan). **Supuestos míos:** quien marca como principal es otra principal o el soporte (no cualquier Administración); una Administración no principal ve la pantalla solo para saber que no lo es; los centros ya existentes (Azure) no tienen principal hasta que el soporte la marque; el seed marca a `dev-integrado-administracion`. Tests: `AdministracionPrincipalTests` y dos funcionales.
- **Comunicados a la familia: aprobación y publicación** (5.1 y 5.2 de `continuidad-supervision-comunicacion`) — **hecho el 2026-10-08, script `0048`, sin Portal Familiar:** quien prepara el comunicado lo aprueba al guardarlo (el `estado_codigo` histórico `PENDIENTE_APROBACION` de `0009` ya no significa «sin aprobar»). Tras **1 h de margen** se publica a las **19:00** locales (la primera 19:00 a partir de «preparado + 1 h»; `FamilyCommunicationSchedule`, zona del servidor, Europe/Madrid en Azure); no se guarda ninguna fecha, «publicado» es «llegó su hora o hay una publicación anticipada». Administración la publica antes con `Administracion/Comunicados` + `PublicarComunicado` (tabla `comunicaciones_familiares_publicacion_anticipada`, inmutable, una por comunicado; solo comunicados de unidades de su ámbito; auditoría `FAMILY_COMMUNICATION_PUBLISH_NOW`; segunda publicación o ya publicado = conflicto). Enfermería ve en `Comunicaciones` los de 30 días con su hora y estado. **Suposiciones a confirmar con CJ:** (a) 19:00 y 1 h son fijos del producto, no configurables por centro; (b) publicar es posible también dentro del margen de 1 h; (c) la ventana es de 30 días; (d) Medicina no tiene pantalla de comunicados (sus comunicados salen en Enfermería y Administración). **Corrección del texto durante el margen — hecha, script `0049`:** la hace cualquier Enfermería del ámbito del evento (no solo quien lo preparó), solo durante la hora de margen y mientras Administración no lo haya publicado antes; corrige el tipo y el texto completos, con la versión esperada (si otra persona corrigió antes, aviso y conserva lo escrito), sin cambios no se guarda; cada corrección es una fila inmutable (`comunicaciones_familiares_correcciones`) con su autoría y la auditoría `FAMILY_COMMUNICATION_CORRECT` (entra en la trazabilidad clínica de Dirección). **Suposiciones a confirmar con CJ:** corregir es solo en el margen (no hasta la publicación) y lo hace Enfermería del ámbito (Medicina no tiene pantalla). **Sin construir:** que la familia lea los comunicados (Portal Familiar; una vez publicado, un error se corregiría con una publicación correctora), y el estado de la comunicación familiar en Dirección (DIR-13: frecuencia, pendientes, errores).

## Ideas de interoperabilidad (2026-12-02, por decidir; nada construido)

Salen de una revisión de propuestas externas contrastada con el ADR 0010. Ninguna está aprobada; las dos primeras tocan el ADR 0010 y los datos de terceros, así que antes de redactar nada se consulta a `dpo-residapp` y se pregunta a Orlando.

- **Contacto urgente opcional en la plantilla de importación** (nombre, relación y teléfono). Hoy no se importan familiares, así que todo residente importado sale en el aviso «sin contacto urgente». Crearía un familiar **sin autorización** (vincular no abre la autorización, FAM-01) y lo marcaría como contacto urgente por el flujo de siempre.
- **Diferencias al reimportar.** Reimportar ya no duplica (referencia interna); falta avisar de «ya no aparece en el fichero» y «cambia de habitación o plaza». Solo como **propuestas que Administración confirma fila a fila** y que ejecutan los flujos de Baja y Traslado de siempre. **Nunca bajas automáticas por ausencia de fila**: una baja cancela citas, corta el acceso de la familia y borra la foto, y un fichero parcial daría de baja a media residencia.
- **Exportación completa al fin de contrato** (art. 28.3.g del RGPD): ya es la decisión pendiente n.º 7 del ADR 0015. Si se construye, el CSV sigue el formato de la exportación actual (UTF-8 con BOM y «;»), no comas.
- **Descartado:** un botón «Copiar resumen para el ERP» que deje texto clínico en el portapapeles. Saca datos de salud sin auditoría, duplica el registro (el «doble registro» que se quiere evitar) y un resumen incompleto parecería completo.
