# Historias de usuario — Administración

Administración gestiona la estructura subordinada del centro, las identidades, los familiares y sus autorizaciones, los usuarios profesionales, los turnos, la configuración de publicaciones y citas, y la auditoría administrativa. No accede a contenido clínico ni participa en actos asistenciales.

## Cómo leer estas historias

Cada historia sigue el formato "Como Administración, quiero..., para...", agrupa varios requisitos del PRD con sentido de negocio común, e incluye criterios de aceptación verificables en lenguaje llano.

**Criterio de aceptación común a toda historia que muestra datos (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera (ni lista vacía, ni cero, ni «No hay…», ni un bloque que desaparece): dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece acciones que escriban o sustituyan ese dato. La regla completa y sus excepciones están en `CLAUDE.md`, apartado «Fallos de lectura»; cada historia la cumple aunque no la repita.

## Historias de usuario

### 1. Gestionar la ficha administrativa y dar de alta a un residente

**Como** Administración, **quiero** dar de alta a un residente y gestionar su identidad y su historial de ubicación, **para** dejar constancia administrativa sin exponer información clínica.

Criterios de aceptación:
- El sexo documentado se toma literalmente de un catálogo cerrado (Hombre, Mujer, Otra categoría documentada, No consta), nunca por inferencia ni texto libre.
- El alta deja el basal en estado pendiente; no lo completo yo, lo completa Enfermería o Medicina cuando tengan permiso.
- Ninguna pantalla de gestión de residentes muestra basal, Barthel ni contenido clínico.
- No puedo suspender a un residente por ingreso hospitalario mientras tenga sin cerrar un episodio con protocolo urgente o derivación a Urgencias, también si el residente ya ha vuelto; la pantalla me dice por qué (CJ, 2026-12-17).
- Al suspenderlo, sus demás episodios abiertos se cierran solos, sin valoración y sin comunicado a la familia, y no se pueden reabrir. Antes de confirmar, la pantalla me dice cuántos son, sin su contenido, y, si hay alguno, tengo que marcar una casilla; si no se pueden contar, lo dice y no me deja suspender. Al reanudar siguen cerrados, y el mensaje lo dice (CJ, 2026-12-19; Orlando, 2026-12-20 y 2026-12-22; script `0142`).
- Con el residente suspendido, su familia sigue leyendo las novedades durante 30 días desde que registro el ingreso, sin citas; la pantalla de suspender me lo dice. Pasados los 30 días deja de verlo, y mi inicio me avisa para que compruebe si sigue en el hospital (CJ, 2026-12-19 y 2026-12-26; Orlando, 2026-12-26).
- Salvo por fallecimiento, no puedo dar de baja a un residente con episodios abiertos. Desde «Dar de baja» aviso a Enfermería y Medicina de que la baja espera; el aviso no lleva el motivo de la baja, caduca a los 30 días y lo puedo retirar. Mi inicio me dice cuándo ya no quedan episodios abiertos y qué avisos caducaron; no veo quién los cerró ni con qué motivo (CJ, 2026-12-17; Orlando, 2026-12-20).

Códigos de origen: `ADM-02`, `RES-01`, `RES-02`.

### 2. Gestionar la estructura física y organizativa del centro

**Como** Administración, **quiero** gestionar la estructura subordinada de un centro ya provisionado (edificios, plantas, unidades, habitaciones, plazas) y el organigrama, **para** adaptar el sistema a la organización real del centro.

Criterios de aceptación:
- No puedo crear un centro nuevo: solo gestiono la estructura subordinada de centros ya provisionados por la plataforma.
- Un traslado de residente cierra el intervalo de ubicación anterior y abre uno nuevo en una única operación atómica; nunca sobrescribe el historial.
- Asignar un cargo, un turno o una posición organizativa no concede acceso clínico por sí mismo.
- Cada centro crea sus cargos (con una plantilla inicial opcional), dice si cada uno lo ocupa una persona o varias, de cuál depende y qué unidades tiene ligadas. Los ocupan cuentas de la aplicación o personas sin cuenta de las que solo se guarda el nombre. Lo gestiona Administración y lo consultan en solo lectura todos los profesionales del centro, nunca la familia. Solo se guarda lo actual: la auditoría dice quién cambió qué cargo y cuándo, sin los nombres de las personas.

Códigos de origen: `ADM-11`, `ORG-*` (ver PRD v0.5, bloque de organización).

### 3. Gestionar familiares y sus autorizaciones

**Como** Administración, **quiero** gestionar los familiares vinculados a un residente y sus autorizaciones de acceso, **para** controlar quién puede entrar al Portal Familiar.

Criterios de aceptación:
- Crear un familiar no le concede automáticamente acceso a ningún residente; la autorización es un paso separado.
- Solo una autorización en estado Activa permite el acceso al Portal Familiar.
- Revocar o suspender una autorización tiene efecto inmediato en las nuevas solicitudes, aunque exista una sesión abierta, y queda auditado.
- Gestiono también el contacto urgente designado de cada residente: puede haber varios, y un residente puede quedarse sin ninguno indicando el motivo (por ejemplo, «sin familia conocida»); al dar de alta a un residente debo marcar al menos un contacto prioritario o indicar ese motivo (CJ, 2026-10-10).
- Al vincular un familiar que ya existe, lo busco por nombre o teléfono entre todos los familiares del centro, no solo los de mi ámbito, para no duplicarlo (CJ, 2026-10-10).
- Administración fija la hora de publicación y el margen de los comunicados a la familia de su centro; el cambio solo afecta a los comunicados que se guarden después (CJ, 2026-10-10).

Códigos de origen: `ADM-03`, `FAM-01`.

### 4. Gestionar usuarios profesionales, perfiles y turnos

**Como** Administración, **quiero** crear y gestionar cuentas profesionales con uno o varios perfiles, y planificar sus turnos, **para** que cada profesional tenga el acceso correcto en el momento correcto.

Criterios de aceptación:
- Puedo asignar varios perfiles a una misma cuenta, pero cada operación se realiza con un único perfil activo; los permisos de perfiles distintos nunca se combinan.
- Puedo activar y suspender cuentas de usuario.
- Al planificar turnos con fechas múltiples o recurrentes, el sistema muestra los conflictos de solapamiento antes de guardar, pero soy yo quien decide.
- Planificar un turno no concede acceso por sí solo; el acceso sigue dependiendo de la autorización de seguridad.
- Decido si el personal del centro ve los turnos de sus equipos («Mis turnos»). Empieza apagado; para encenderlo confirmo que se ha informado al personal y a su representación, y queda en la auditoría quién lo enciende y quién lo apaga (Orlando, 2026-12-30).
- Marco qué turnos parten el día del centro («Turnos del día»), y con ellos el personal auxiliar cierra una vez por turno. Tienen que estar activos y cubrir las 24 horas sin pisarse; sin ninguno marcado, el centro cierra una vez al día, y las unidades de Centro de Día siempre. La pantalla me avisa de lo que pasa si los cambio a mitad de un turno, no puedo inactivar un turno marcado y queda en la auditoría quién los cambió (Orlando, 2027-01-02).

Códigos de origen: `ADM-04`, `ORG-02`, `ORG-04`.

### 5. Configurar la comunicación familiar y supervisar publicaciones

**Como** Administración, **quiero** configurar la frecuencia y el horario de las publicaciones familiares y consultar su estado, **para** que la comunicación llegue con la periodicidad que decida el centro, sin redactar yo el contenido.

Criterios de aceptación:
- Configuro la modalidad por residente (diaria, semanal o solo actualizaciones relevantes) y el horario de publicación.
- No redacto ni apruebo el contenido de ninguna publicación; eso corresponde a Enfermería o Medicina.
- Consulto el estado administrativo y técnico de las publicaciones (programada, publicada, con error) sin ver el texto clínico completo por defecto.

Códigos de origen: `ADM-05`, `ADM-06`.

### 6. Retirar excepcionalmente una publicación

**Como** Administración, **quiero** poder retirar una publicación ya publicada en casos excepcionales, **para** proteger la privacidad o la seguridad cuando sea estrictamente necesario.

Criterios de aceptación:
- Solo puedo hacerlo con un permiso específico habilitado para esta acción.
- La retirada exige un motivo obligatorio (privacidad, seguridad, audiencia o residente incorrectos, o causa equivalente) y queda auditada.
- El contenido original se conserva internamente; la retirada no lo elimina.

Códigos de origen: `ADM-08`, `FAM-09`.

### 7. Configurar y gestionar citas en modo reserva directa

**Como** Administración, **quiero** configurar el servicio de citas en modo reserva directa y gestionar las citas resultantes, **para** que las familias puedan reservar un hueco disponible sin intervención previa mía.

Criterios de aceptación:
- Configuro equipos, modalidades habilitadas, franjas recurrentes, duración, antelación mínima, horizonte máximo y bloqueos.
- Una reserva directa exige exclusión transaccional del hueco: dos familiares no pueden reservar el mismo hueco.
- Puedo reprogramar o cancelar una cita ya confirmada, dejando trazabilidad de actor y fecha/hora.

Códigos de origen: `ADM-07`, `CIT-01`, `CIT-D01` a `CIT-D05`, `CIT-C01` a `CIT-C03`.

### 8. Configurar y gestionar citas en modo solicitud previa

**Como** Administración, **quiero** configurar el servicio de citas en modo solicitud previa y gestionar las solicitudes recibidas, **para** proponer fecha, hora y profesional interno antes de confirmar una cita.

Criterios de aceptación:
- Los dos modos de citas (reserva directa y solicitud previa) son excluyentes: solo uno puede estar vigente a la vez en un centro.
- Cambiar de modo afecta a las nuevas operaciones, pero no reescribe las solicitudes o citas ya existentes.
- Solo la aceptación de mi propuesta por parte del familiar produce una cita confirmada.

Códigos de origen: `ADM-07`, `CIT-01`, `CIT-S01` a `CIT-S04`, `CIT-C01` a `CIT-C03`.

### 9. Consultar la auditoría administrativa

**Como** Administración, **quiero** consultar el registro de auditoría de usuarios, perfiles, asignaciones, autorizaciones, horarios, citas, retiradas y seguridad, **para** revisar quién hizo qué y cuándo.

Criterios de aceptación:
- Los registros de auditoría son append-only: no puedo modificarlos ni borrarlos.
- La auditoría nunca expone texto clínico ni se usa como ranking de trabajadores.
- Cada registro conserva cuenta, perfil activo, ámbito, acción, recurso y fecha/hora.

Códigos de origen: `ADM-09`, `AUD-01` a `AUD-03`.

### 10. Configurar el centro y gestionar mi cuenta multirol

**Como** Administración, **quiero** ver el panel inicial de asuntos administrativos y gestionar mi propia cuenta con sus perfiles, **para** trabajar de forma eficiente sin mezclar información clínica.

Criterios de aceptación:
- La pantalla inicial no muestra eventos, constantes, seguimientos ni indicaciones clínicas.
- Si mi cuenta tiene varios perfiles, debo seleccionar explícitamente cuál está activo antes de operar.
- No accedo al basal ni, por defecto, al historial clínico, ni modifico registros profesionales.

Códigos de origen: `ADM-01`, `ADM-10`.

### 11. Abrir a las familias las citas externas y sus avisos por correo

**Como** Administración, **quiero** decidir cuándo las familias ven las citas externas de sus residentes y reciben avisos por correo, y ver lo que se ofrecen a hacer, **para** que la familia ayude sin que el centro pierda el control de lo que se muestra.

Criterios de aceptación:
- Todo viene apagado. Solo yo abro las citas externas a las familias, tras marcar tres confirmaciones (la residencia ha informado, tiene un procedimiento para la voluntad del residente y ha actualizado su EIPD) y ver cuántas citas se verían; cerrarlas no pide confirmación y surte efecto en el acto.
- Puedo restringir a la familia de un residente concreto, y la Enfermería de su unidad también, sin necesitar el permiso de gestionar citas; es todo o nada para esa persona.
- Solo yo enciendo los avisos por correo, con una confirmación y con las citas externas ya abiertas; además hace falta el interruptor del entorno. Si cierro las citas, la pantalla avisa de que no sale ningún correo.
- En la ficha de una cita veo lo que ha ofrecido la familia (con el nombre solo si tengo permiso) y cuántas personas dijeron «No puedo», nunca quiénes; en el Inicio la cita sale como «Ofrecido por un familiar, sin confirmar». Hasta que yo confirme el transporte o el acompañante, la cita no está «Cubierta».
- Puedo dar de baja de los avisos a una persona de la familia (y volver a darla de alta); vale para todos sus residentes del centro y no veo su dirección.
- Cada cambio queda en la auditoría con quién y cuándo, sin nombres ni direcciones.

Códigos de origen: ninguno del PRD (función posterior); ver `docs/producto/citas-externas-diseno.md`.

### 12. Ver el panel de gestión y los avisos de acceso y conservación

**Como** Administración, **quiero** ver en una pantalla las cifras de gestión de mi ámbito y que el inicio me avise de las invitaciones sin usar y de las bajas con el plazo de conservación por vencer, **para** saber cómo va el centro y no dejar nada sin atender.

Criterios de aceptación:
- El «Panel de gestión» muestra residentes activos, ocupación, altas, bajas, citas con la familia y comunicados, y gráficos de ocupación, altas y bajas, citas y autorizaciones de familiares. Se calcula al abrirlo; no guarda ninguna cifra. Solo lo abre Administración.
- Su tarjeta está en «Inicio», al lado de la de «Administración», y no se repite entre las tarjetas de Administración.
- Elijo 7 días (por días), 30 días (por semanas de lunes a domingo; es el que sale al abrir) o 12 meses (por meses naturales). El periodo viaja en la dirección de la página.
- Residentes, plazas, altas, bajas y autorizaciones son solo de las unidades de mi ámbito, también dentro de un edificio compartido; las citas con la familia son de todo el centro. Ninguna cifra lleva nombres, texto libre ni nada clínico.
- Un alta cuenta en su fecha de ingreso, si consta y es la primera estancia, o en el día en que se registró; una reactivación es un alta. Una baja cuenta el día en que se registró, por su categoría de motivo, y sigue contando aunque se anule con una reactivación; la pantalla lo dice.
- La ocupación pasada se calcula con las plazas de hoy y la pantalla lo dice. Las unidades sin plazas definidas enseñan solo sus residentes, fuera del porcentaje. «100 %» solo si está lleno.
- Si al empezar el periodo no había ningún residente registrado, en vez de la variación se lee «Sin datos anteriores para comparar».
- En un Centro de Día no se habla de ocupación ni de plazas.
- Un bloque que no se puede leer lo dice en su sitio y los demás se ven; nunca se pinta como cero.
- Cada gráfico dice sus valores en texto (también en el móvil y en papel) y, en pantallas anchas, tiene su tabla. Se ve en claro y en oscuro, sin desplazamiento lateral a 375 px, y al imprimir sale con la marca del centro, la fecha y «Datos agregados, no reidentificar», sin menús.
- El inicio cuenta las cuentas activas con algún perfil vigente y una invitación de este centro sin usar que Administración puede volver a entregar (ni la propia ni las de personas con perfil vigente en otro centro), y cuántas están caducadas, y enlaza a «Usuarios» filtrado por ellas. Cuenta las bajas de mi ámbito con el plazo de conservación vencido o a 12 meses o menos, y enlaza a la lista de bajas. «No hay nada pendiente» solo sale si se han podido leer todas las cifras y no quedan citas externas sin cubrir ni por cerrar.

Códigos de origen: (sin código del PRD; `docs\producto\Especificación de dashboards de ResidApp.md`).

## Tabla resumen de trazabilidad

| Historia | Códigos cubiertos |
| --- | --- |
| 1. Ficha administrativa y alta | `ADM-02`, `RES-01`, `RES-02` |
| 2. Estructura física y organizativa | `ADM-11`, `ORG-*` |
| 3. Familiares y autorizaciones | `ADM-03`, `FAM-01` |
| 4. Usuarios, perfiles y turnos | `ADM-04`, `ORG-02`, `ORG-04` |
| 5. Comunicación y publicaciones | `ADM-05`, `ADM-06` |
| 6. Retirada excepcional | `ADM-08`, `FAM-09` |
| 7. Citas — reserva directa | `ADM-07`, `CIT-01`, `CIT-D01` a `CIT-D05`, `CIT-C01` a `CIT-C03` |
| 8. Citas — solicitud previa | `ADM-07`, `CIT-01`, `CIT-S01` a `CIT-S04`, `CIT-C01` a `CIT-C03` |
| 9. Auditoría administrativa | `ADM-09`, `AUD-01` a `AUD-03` |
| 10. Panel inicial y cuenta multirol | `ADM-01`, `ADM-10` |
| 11. Citas externas y avisos a las familias | (sin código del PRD; `citas-externas-diseno.md`) |
| 12. Panel de gestión y avisos de acceso y conservación | (sin código del PRD; especificación de dashboards) |

## Nota de procedencia

Estas historias agrupan los requisitos `ADM-01` a `ADM-11`, `ORG-*`, `RES-01`/`RES-02`, `FAM-01`/`FAM-09`, `CIT-*` y `AUD-01` a `AUD-03` del PRD v0.5, documentados durante la fase de diseño del producto previa a la migración hacia el monolito ASP.NET Core / SQL Server.
