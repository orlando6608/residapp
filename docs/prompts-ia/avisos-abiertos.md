# Avisos abiertos (fuera de alcance, sin corregir)

> Registro vivo de lo que se detectó durante otros bloques y no se corrigió por quedar fuera de su alcance. Movido tal cual desde `continuar-construccion.md` el 2026-11-18. Al corregir un aviso, bórralo de aquí; al detectar uno nuevo, añádelo aquí con su fecha y no en el relevo.

Se detectaron durante otros bloques. No se han corregido porque quedaban fuera de su alcance; propónselos al
usuario cuando encajen:

- **Dirección europea de Mistral sin comprobar (2026-12-03):** falta `GET /v1/models` con la clave de Orlando y un dictado completo contra `api.eu.mistral.ai` (en dev, con
  `IA__Mistral__SoloUe=true`), y la respuesta escrita de Mistral sobre transcripción, retención cero y países (la [documentación](https://docs.mistral.ai/inference/regional-inference)
  dice UE y AELC, y un 10 % de recargo). Ver `antes-de-datos-reales.md`, apartado 13. En dev la voz de quien prueba sale a la dirección general: si va a probar alguien distinto de Orlando,
  valorar antes `SoloUe=true`. `tools/PruebaDictado` lleva la general fija: usarlo solo con audio inventado.
- **Reactivar en otra unidad deja el episodio abierto en la antigua (2026-12-03, `qa-revisor-residapp`; comprobado por lectura, sin ejecutar; grave):** una baja que no es por
  fallecimiento conserva los episodios abiertos y la reactivación no los mueve (`SqlResidentStatusRepository`), así que quien solo cubra la unidad nueva no los vería en su bandeja
  (`SqlChangeInboxDirectory` filtra por la unidad del episodio). Además, un traslado posterior intentaría moverlos desde la unidad actual y la regla de `0079` (`TR_ea_transition_guard`)
  exige que el origen sea la del episodio: fallaría. Falta reproducirlo con una prueba y decidir el arreglo (puede depender de la pregunta 1.1 de CJ).
- **Reactivar una unidad dentro de un edificio o planta inactivos (2026-12-03, por lectura):** `SqlCenterStructureRepository` no lo comprueba y queda una unidad activa donde no se
  deja colocar ninguna. Falta decidir si debe impedirse.
- **Dirección, restos del cierre excepcional y de las marcas (2026-12-03, por lectura):** (1) si el residente se suspende con el detalle abierto y se pulsa «Cerrar el episodio»,
  `DireccionController` sustituye el motivo por el mensaje general de conflicto (al volver al detalle sale la explicación correcta). (2) La lista de «Derivaciones» no lleva las
  marcas «Residente suspendido» ni «Residente de baja». (3) El flujo de supervisión dice que Dirección solo tiene dos escrituras, y Dirección Clínica con permiso también guarda
  rangos de referencia y plazos de proceso: aclarar si la frase habla solo de episodios y comunicados. (4) Sin prueba: Dirección cierra de verdad el episodio de un residente de
  baja, y Enfermería lo valora y cierra (comprobado una vez a mano el 2026-12-03).
- **Pruebas intermitentes de las respuestas de CJ (2026-11-28):** en la funcional completa en local han fallado sueltas `RespuestasCjTests.UnSegundoGuardado_SustituyeAlPrimero_…` (dos pasadas), `RespuestasCjTests.VariosGuardadosAlMismoTiempo_…` (un guardado de 40 respondió error 500) y `AvisoRespuestasCjTests.VariosCambiosSeguidos_…`; al repetir, sus clases y la suite completa pasaron. Escriben ficheros en disco. Causa sin investigar.
- **Revisión de calidad al cerrar los fallos de lectura (2026-11-29, `qa-revisor-residapp`, por lectura del código; fuera de la lista cerrada; lo grave, lo medio y lo menor que encontró ya está corregido):**
  - La revisión buscó atajos por texto y no es exhaustiva. Los atajos nuevos los vigila `AtajosDeLecturaTests` (2026-12-02: cuenta `Value ?? []` y `Ok ? Value : null` en `src` y falla si la cifra cambia; no detecta el fallo, solo obliga a mirar cada atajo nuevo). No ve otras formas (`: 0`, un `catch` que devuelve vacío).
- **Pruebas que faltan en «Requiere atención» de Dirección (2026-11-27):** sin prueba de las cifras de restricción por residente, de los eventos de Medicina y de
  Auxiliar y de un centro de Canarias.
- **Interbloqueo al reservar avisos de citas externas (2026-11-29; antes de encender esos correos, decisión de Orlando del 2026-12-03):** dos veces en cuatro
  días en la CI (PR #468 y #490, que no tocan la integración ni la base), con un 1205 al ejecutar `reservar_avisos_citas_externas_en`. En la segunda, el informe de
  interbloqueo da como otra parte una escritura con `@FamilyId`, `@LinkId` y `@ResidentId` (por sus parámetros, el alta de un familiar con su vínculo en otra
  prueba que corría a la vez; el informe corta la sentencia). **No es solo de las pruebas:** la aplicación ejecuta el mismo procedimiento
  (`ExternalNoticeWorker` → `ReserveDueAsync` → `reservar_avisos_citas_externas` → `_en`), pero solo con `Correo:Activo` y `Correo:AvisoCitaExterna` encendidos
  (si no, el trabajador no toca la base) y reintenta al minuto siguiente. Investigar qué índice o bloqueo cambiar (procedimiento en `0105` y `0110`) antes de
  encender esos correos; si exige un script nuevo, preguntar antes.
- **Prueba intermitente de traslado (2026-11-27):** `TrasladoResidenteTests.Trasladar_EnfermeriaConUnaSolaUnidad_…` falló una vez en la integración en local con «No se ha podido completar la operación.» y pasó al repetirla. No se examinó la causa.
- **Integración casi parada con la base acumulada (2026-11-27):** repetida sobre una base con unos 3.400 centros de pasadas anteriores, en 35 minutos apenas avanzó (la consulta en curso era el cálculo de avisos de citas externas); con la base recién creada pasó entera. Causa probable, sin demostrar.
- **Dashboards de Administración, lo que quedó sin corregir (2026-11-27, revisión de calidad):** (1) Si falla la lectura del resumen del Inicio, los dos avisos
  nuevos (invitaciones y bajas) no salen aunque se hayan leído. (2) El aviso de invitaciones no cuenta las cuentas solo de familia. (3) La rosquilla no tiene
  «Ver en tabla» (los datos van en texto al lado). (4) Sin prueba: restricción por residente, unidad retirada del ámbito, cambio de día según la zona, cuenta
  suspendida y tiempos con un centro grande. (5) `Views/Direccion/Indicadores.cshtml` usa `style` en línea, contra la guía de diseño (anterior).
- **Prueba intermitente del portal familiar (2026-11-27):** `PortalFamiliarFlowTests.Citas_AdministracionConfigura_LaFamiliaReservaSinDuplicar_…` falló una vez en
  la suite funcional en local, en un `Assert.Contains`, y pasó sola y al repetir. No se guardó cuál de las comprobaciones fue. El 2026-12-03 se le añadió una
  espera para no leer los huecos justo en el cambio de franja, que es una causa posible y **no demostrada**: si reaparece, guardar la salida completa.
- **Código de acceso de la familia, antes de datos reales (2026-11-26, revisión de calidad):** (1) «Entorno de desarrollo» se decide solo por configuración (`FamilyAccessGate`); los módulos exigen además la marca de la base: una producción con `Entorno__Tipo=Desarrollo` copiado y el código apagado dejaría entrar a las familias solo con la contraseña. (2) Una cuenta que fue de personal y hoy es solo de familia, con passkey o aplicación de códigos, entra sin el código por correo, también con la familia «cerrada». (3) Si Administración cambia el correo justo entre que se acepta el código y se abre la sesión, esa sesión sobrevive. (4) Una persona con ficha en dos centros se queda sin acceso a los dos si uno cambia su correo, y el mensaje solo dice que falta el correo. (5) La advertencia de «Editar familiar» sobre cerrar sesiones sale también en cuentas que además son de personal, donde no ocurre. (6) Los envíos que fallan gastan el límite de 5 por hora (revisar las direcciones permitidas antes de probar). (7) `portal-familiar.md` y `administracion.md` (historias de usuario) no recogen criterios de aceptación del código, la última entrada ni la baja de avisos. (8) Sin la conexión `ResidAppTareas` los códigos no se purgan a los 30 días.
- **El registro público del despliegue lista cuentas y centros de Azure dev (2026-11-26):** la consulta final de `database/seed/centros_prueba.sql` saca cada cuenta de prueba (la elige por el
  prefijo de su nombre) con el nombre de **todos** los centros donde tiene perfil, también los creados a mano. El repositorio es público, y los registros del CI también. Opción: limitar la consulta a
  los centros de la semilla; si algún nombre no debía publicarse, borrar además los registros de las ejecuciones que lo muestran (no se ha mirado desde cuándo aparece). Orlando decidió el 2026-12-03 dejarlo así: vale mientras solo haya nombres de centros ficticios.
- **Interruptor de la asistencia (2026-11-25):** encender o apagar la asistencia en varios centros **en el mismo instante** puede acabar en error 1205 («No se ha podido completar la operación.»;
  repetir funciona). En bases recién creadas, con 8 centros cambiándolo sin parar, falló en 3 de 4 intentos (con y sin `READ_COMMITTED_SNAPSHOT`). Causas, las mismas que arregló `0118` en la
  asistencia y la pauta: `LatestSwitchAsync` usa `UPDLOCK, HOLDLOCK` y `TR_asc_reglas` lee sin `FORCESEEK`. Aquí no hay fila de residente que ordene los cambios, así que el arreglo no es el mismo.
  En uso real es muy improbable: lo cambia la Administración de cada centro, muy de vez en cuando.
- **Inicio y permisos:** desde el bloque 4 de Administración, «Alta de residente» y «Rangos de referencia» solo salen con
  el permiso, y «Firmar borrador de basal» con el de basal inicial o el de reevaluar (2026-10-01). Si cambian las reglas
  de perfiles o permisos de una pantalla, revisa también los `@if` de `Views/Home/Index.cshtml`.
- **Datos de prueba en Azure:** Residente Integrado Dos tiene abierto el escalado «Prueba manual escalados
  abiertos: tos productiva.», en valoración médica, que se dejó como ejemplo de la lista de escalados. El
  usuario confirmó el 2026-09-30 que toda la BD de Azure es de desarrollo, así que se pueden crear datos de
  prueba allí.

- **Rediseño visual, lo que queda (2026-10-04, tras el cierre):** párrafos introductorios largos en muchas pantallas (Planificación, Estructura, Usuarios…):
  el usuario decidió no acortarlos mientras la app siga en desarrollo.
- **Dos etiquetas en rojo, preguntadas a CJ (2026-12-03):** «Basal pendiente» sale en rojo, como fija la guía «por exigencia estricta del PRD», y compite con las
  urgencias reales; y «Vencido» es ámbar en Dirección y rojo en el resto (coherente dentro de cada perfil). No se cambia nada hasta que conteste
  `docs/pendientes-cj/bajas-firma-basal-y-colores-cj.html` (preguntas 3.1 y 3.2). En el mismo documento se pregunta qué hacer con los avisos abiertos de una
  baja que no es por fallecimiento (1.1; hoy se marcan «Residente de baja» en Dirección y siguen abiertos) y cómo se firma una aportación a un borrador de basal
  ajeno (2.1).

- **Interbloqueo en el cambio de Administración principal (2026-11-20):** entre el disparador `TR_apc_valid` y el `INSERT` en
  `administraciones_principales_cambios` (`PK_apc` y `UX_apc_numero`); 11 errores 1205 en 1 de 3 vueltas completas con base nueva, y ninguno en las 3
  siguientes. Rompió `RlsCentroTests.Una_cuenta_con_ambitos_en_dos_centros_solo_ve_la_estructura_del_ambito_activo`. Es del mismo tipo que el que arregló `0056`:
  si reaparece, candidato a `FORCESEEK` en la búsqueda del disparador. Receta: «Cómo reproducir el CI en local» de `lecciones-tecnicas.md`, sin `--filter`.
- **Zonas lejanas: lo que queda como está (2026-11-22).** Con zonas a 4–6 h de UTC siguen usando el día UTC, a propósito o por ser el lado seguro: `RetainUntil` de una baja (día UTC de la baja + 15 años, script `0086`: sale un día más largo, nunca más corto), el tope de año de las fichas de antecedentes (`0096`, `0097`) y la vigencia de los contratos de módulos, que es hora de Madrid por decisión de Orlando (2026-11-16): con UTC-5 un contrato «hasta el día 30» vence a las 18:00 locales del 29. Ver `docs/producto/zonas-horarias-por-centro-estudio.md`, apartado 3.8.
