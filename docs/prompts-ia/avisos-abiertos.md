# Avisos abiertos (fuera de alcance, sin corregir)

> Registro vivo de lo que se detectó durante otros bloques y no se corrigió por quedar fuera de su alcance. Movido tal cual desde `continuar-construccion.md` el 2026-11-18. Al corregir un aviso, bórralo de aquí; al detectar uno nuevo, añádelo aquí con su fecha y no en el relevo.

Se detectaron durante otros bloques. No se han corregido porque quedaban fuera de su alcance; propónselos al
usuario cuando encajen:

- **`AllowedHosts` de producción tumbaría `/healthz` (2026-12-14):** el ADR 0014 (líneas 76 y 321) prevé `AllowedHosts=app.residapp.es`, pero el health check de App Service
  llama al dominio por defecto (`*.azurewebsites.net`, [documentación](https://learn.microsoft.com/en-us/azure/app-service/monitor-instances-health-check)): respondería 400 y,
  tras una hora seguida, App Service sustituiría la web. Al retomar el ADR 0014 (consultando antes a `dpo-residapp`), añadir el dominio por defecto de `app-residapp-prod`
  y comprobarlo en el portal («Comprobación de estado»).
- **Suspensión: la espera para corregir una valoración la validan CJ o el DPO real (2026-12-11):** el script `0129` bloquea toda escritura clínica de un residente suspendido,
  también corregir y rectificar (Orlando); la ficha de alergias, enfermedades y medicación sigue editable. `dpo-residapp` lo ve admisible como aplazamiento (art. 16 RGPD) si hay
  una vía urgente, que hoy es reanudar al residente. Faltan que lo confirmen CJ o el DPO real, saber si hace falta un plazo máximo de suspensión y una línea en
  `docs/privacidad/procedimiento-derechos-borrador.md` (la redacta `dpo-residapp` si se pide).
- **Revalidación al guardar, lo que queda (2026-12-11):** el #570 solo comprueba el residente al registrar un cambio, un evento o un cierre. La valoración en curso ya
  estaba protegida por la revisión del episodio (reproducido).
  - Corregir o rectificar tras un traslado o un alta se admite (Orlando, 2026-12-12: se deja así; falta que CJ lo confirme).
  - Tras un fallecimiento, las indicaciones sin cumplir siguen en las listas de Enfermería y Medicina, marcadas «Residente fallecido», y se pueden
    confirmar y registrar (2026-12-12). **CJ:** si deben salir de las listas y si Enfermería puede registrarlas después
    (`docs/pendientes-cj/bajas-ingresos-y-basal-cj.html`, 4.1). El detalle del episodio sigue ofreciendo «Ir a Indicaciones».
  - «Residente suspendido» sale en el detalle del episodio y en la lista de indicaciones, pero no en las demás listas de Enfermería y Medicina ni en las pantallas de
    seguimiento, de protocolo y de cada formulario: ahí se sabe al intentar guardar (2026-12-15, por lectura).
  - Ninguna escritura clínica vuelve a comprobar la unidad concedida al profesional, la asignación del Auxiliar ni sus permisos.
  - `AuthorizationGuard` no lo llama nadie.
- **Prueba que admite dos resultados (2026-12-12, `qa-revisor-residapp`):** `EstadoResidenteAlGuardarTests.Un_cambio_registrado_con_la_suspension_a_medias_…` da por bueno que el registro
  se guarde (antes de la suspensión) o se rechace; no fuerza ninguno de los dos órdenes.
- **Dos pestañas pisan las respuestas de CJ (2026-12-14, por lectura):** los cuestionarios de `docs/pendientes-cj/` guardan solos y el `PUT` de `RespuestasCjController` sustituye
  el fichero entero sin versión ni `If-Match`; con el mismo documento abierto en dos pestañas o aparatos gana el último guardado (solo queda `.anterior.json`). Visto al
  contrastar las propuestas externas (`docs/producto/contraste-interfaz-de-voz.md`, apartado 6). Decidir si se corrige.
- **La nota de la transferencia de un seguimiento es opcional (2026-12-14, por lectura):** `FollowUp.cs:100` admite nota vacía y la historia 4 de Enfermería no la exige.
  No es un fallo; una propuesta externa daba por hecho que era obligatoria. Si CJ la quiere obligatoria, se le pregunta.
- **Pantallas de Plataforma sin ficha en la Guía (2026-12-10):** `GuiaDerivaTests` solo exige ficha a las acciones POST de Plataforma; una pantalla nueva de solo lectura puede quedarse sin explicar sin que falle ninguna prueba.
- **Dirección europea de Mistral sin comprobar (2026-12-03):** falta `GET /v1/models` con la clave de Orlando y un dictado completo contra `api.eu.mistral.ai` (en dev, con
  `IA__Mistral__SoloUe=true`), y la respuesta escrita de Mistral sobre transcripción, retención cero y países (la [documentación](https://docs.mistral.ai/inference/regional-inference)
  dice UE y AELC, y un 10 % de recargo). Ver `antes-de-datos-reales.md`, apartado 13. En dev la voz de quien prueba sale a la dirección general: si va a probar alguien distinto de Orlando,
  valorar antes `SoloUe=true`. `tools/PruebaDictado` lleva la general fija: usarlo solo con audio inventado.
- **Reactivar una unidad dentro de un edificio o planta inactivos (2026-12-03, por lectura):** `SqlCenterStructureRepository` no lo comprueba y queda una unidad activa donde no se
  deja colocar ninguna. Falta decidir si debe impedirse.
- **Dirección, una frase del flujo (2026-12-03, por lectura):** el flujo de supervisión dice que Dirección solo tiene dos escrituras, y Dirección Clínica con permiso también guarda
  rangos de referencia y plazos de proceso: aclarar si la frase habla solo de episodios y comunicados.
- **Pruebas intermitentes de las respuestas de CJ (2026-11-28):** en la funcional completa en local han fallado sueltas `RespuestasCjTests.UnSegundoGuardado_SustituyeAlPrimero_…` (dos pasadas), `RespuestasCjTests.VariosGuardadosAlMismoTiempo_…` (un guardado de 40 respondió error 500) y `AvisoRespuestasCjTests.VariosCambiosSeguidos_…`; al repetir, sus clases y la suite completa pasaron. Escriben ficheros en disco. Causa sin investigar.
- **Revisión de calidad al cerrar los fallos de lectura (2026-11-29, `qa-revisor-residapp`, por lectura del código; fuera de la lista cerrada; lo grave, lo medio y lo menor que encontró ya está corregido):**
  - La revisión buscó atajos por texto y no es exhaustiva. Los atajos nuevos los vigila `AtajosDeLecturaTests` (2026-12-02: cuenta `Value ?? []` y `Ok ? Value : null` en `src` y falla si la cifra cambia; no detecta el fallo, solo obliga a mirar cada atajo nuevo). No ve otras formas (`: 0`, un `catch` que devuelve vacío).
- **Prueba intermitente de citas externas con el residente suspendido (2026-12-10):** en la suite completa en local falló `CitasExternasFamiliaActuaTests.ConElResidenteSuspendidoODeBaja_…` (una operación de estado no salió
  bien; la salida solo decía `Assert.True`, así que no consta el error); la clase sola pasó (24 de 24). Si era el interbloqueo al reanudar, está corregido desde el 2026-12-15 (PR del script `0135`).
- **Interbloqueo al guardar el Barthel del borrador del basal (2026-12-15), también con `READ_COMMITTED_SNAPSHOT` (como Azure dev):** con ocho centros guardándolo a la vez en una base recién creada se cancelan de 1 a 3 de cada
  80 guardados (de 4 a 8 sin esa opción): error 1205, «No se ha podido completar la operación.», y repetir funciona. Al volver a guardar se borra la cabecera y sus respuestas caen en cascada (`0132`); SQL Server bloquea para
  ello también las filas vecinas del índice (`RangeS-U` en `UX_bdbi_item`), que pueden ser de otro residente. No es la búsqueda sin índice: el plan ya va por él. Guardar un área no falla. En la suite completa en local rompió
  una vez `HistorialTests.Direccion_LeeLineaTemporal…`, `EstadoResidenteAlGuardarTests.Un_borrador_de_basal_…` y `DatabaseTriggerTests.ForbiddenWrite_…`. Siguiente paso (Orlando, 2026-12-15): preparar el arreglo aparte y
  enseñárselo antes de tocar la base; la idea es actualizar las respuestas en vez de borrarlas y crearlas.
- **Activar dos veces a la vez el mismo módulo de un centro deja dos altas seguidas (2026-12-15):** el código y `TR_mc_valid` admiten un alta sobre otra (por ejemplo, una renovación) y la pantalla no manda qué versión se vio.
  Sin efecto en el acceso; solo una fila de más en el historial.
- **Prueba intermitente de citas externas (2026-12-11):** `CitasExternasFamiliaActuaTests.QuienTomaMientrasOtraPersonaSuelta_NoDejaDosDuenos_…` falló una vez en la suite completa en local: la lectura de
  después (`SeenAsync`, línea 513) devolvió «No se ha podido completar la operación.» y la prueba tardó 47 s. Su clase sola pasó tres veces (24 de 24) y la siguiente pasada completa, también. No consta el error de SQL.
- **Qué cuentas entran en «Cuentas de varios centros» de Plataforma, sin escribir (2026-12-15, `qa-revisor-residapp`, por lectura):** la lista cuenta cualquier perfil activo, también el de Familiar y el de Plataforma, y el
  panel de servicio solo los de personal; el ADR 0007 (I2b) dice «solo perfiles de personal». Sin comprobar si una cuenta de familia puede tener perfil en dos centros. Falta además la prueba funcional de
  `/Plataforma/Cuentas` con la lectura fallando.
- **Consultas que tardan en prepararse, no en ejecutarse (2026-12-15):** la primera vez tras reiniciar la base o perder el plan guardado. En la suite completa en local alguna pasa de 30 s y falla una prueba suelta. El Inicio de
  Administración y «requiere atención» ya están partidos (ver `lecciones-tecnicas.md`), y las citas externas de la familia, resueltas. Queda la asistencia del Centro de Día, 4,1 s en Azure dev (una sola muestra del
  Almacén de consultas). Azure dev es Basic (5 DTU) y alarga unas 12 veces el trabajo de procesador; el ADR 0014 descarta ese nivel para producción.
- **Citas externas: las pantallas del personal y los botones de la familia aún recorren todos los familiares (2026-12-15).** La ficha y la lista de citas del personal, y los botones de la familia («Me encargo yo», «Ya no puedo» y
  «No puedo»), llaman a `fn_citas_externas_encargos_vigentes` sin dar el vínculo: unos 300–340 ms con 23.000 familiares en la base. La lista y la ficha que lee la familia ya no
  (`docs/tareas/alta-prioridad/citas-externas-familia-rendimiento.md` explica la causa, lo que sirve y lo descartado).
- **Las listas con `OPENJSON` pueden volverse lentas según qué centro las estrene (2026-12-15):** en unas 20 consultas (`SqlIdList`), si el plan se calcula para un centro vacío, el siguiente con muchas filas vuelve a abrir
  el JSON por cada una. Medido en las correcciones de comunicados (`SqlFamilyCommunicationPublication.ListAsync`): 12 s con 2.150, frente a 0,1 s. Corregido solo en
  `SqlPlatformCenterDirectory.ListMultiCenterAccountsAsync` (ver `lecciones-tecnicas.md`). Conviene un arreglo común.
- **Panel de Plataforma, cuentas (2026-12-15):** `SqlPlatformDashboard.ReadAccountsAsync` gastó hasta 8,5 s de procesador con unas 2.100 cuentas de personal en la suite completa y llegó a 29 s. Sin localizar la parte lenta.
- **La lista de centros de Plataforma puede fallar si a la vez se crea un centro (2026-12-15):** la lectura (`SqlPlatformCenterDirectory.ListAsync`, y lo mismo las cifras del panel) y el alta se interbloquean y SQL Server cancela
  la lectura. En la suite completa en local tumbó tres funcionales de Plataforma (`ServiciosYUnidadesPaginasTests`, `TipoServicioPaginasTests` y `PlataformaPanelPagesTests`), que solas pasan. La pantalla avisa y repetir funciona.
  **Causa:** el alta escribe `centros` y después `unidades` y `ambitos_perfil_unidad`; la lectura recorre esas tablas en otro orden y cada una espera a la otra. Reproducido en una copia con las clases reales: con la
  configuración local, 13 lecturas canceladas en 265 altas; con `READ_COMMITTED_SNAPSHOT`, que es como está Azure dev, ninguna en 286 (y ningún interbloqueo en el registro de Azure dev del último mes).
  **Propuesta, sin decidir:** activar esa opción en la base de la CI y en las locales, para que las pruebas se parezcan a Azure, en lugar de cambiar la lista. Antes hay que pasar la suite así: se romperán las pruebas que
  esperan a una fila bloqueada. Si no compensa, la alternativa es que la lectura vaya tabla a tabla.
- **Prueba intermitente: el alta de un centro y una inserción masiva de auditoría se interbloquean (2026-12-15):** tumbó el primer intento del CI/CD de `main` tras el PR #644 (ejecución 49657422023) y dejó ese cambio sin
  desplegar. Falló `AsistenciaPaginasTests.Si_la_pantalla_pedida_no_se_puede_leer_se_vuelve_al_dia_diciendo_cual` al crear su centro (`SqlPlatformCenterRepository.CreateCenterAsync`, error 1205), 1 de 1063 funcionales.
  Según el registro de SQL Server, el alta tenía bloqueada una fila de `centros` y esperaba una página de `eventos_auditoria`; `AdministracionAuditoriaTests.ConMasDeQuinientosEventos_…`, que inserta 501 registros de
  golpe, tenía esa página y esperaba la fila. No es el caso de la lista de centros: aquí chocan dos escrituras, así que `READ_COMMITTED_SNAPSHOT` podría no evitarlo (sin probar). La inserción masiva es solo de la prueba.
  Sin reproducir ni corregir. Por examinar: por qué la inserción espera la fila de `centros` de otro centro (hipótesis: la comprobación de la clave ajena) y si basta con cambiar la preparación de esa prueba.
- **Prueba intermitente de la auditoría por centro (2026-12-15):** `RlsCentroTests.La_auditoria_solo_se_ve_la_del_centro_del_ambito` falló una vez en local con un interbloqueo (error 1205): su recuento recorre
  `eventos_auditoria` entera (busca por `accion_codigo`, sin índice) mientras otra prueba escribía en ella. Sola pasa (3 de 3). Es una consulta solo de la prueba.
- **Prueba intermitente de ubicación pendiente (2026-12-10):** `TipoServicioCentroTests.Un_residente_sin_habitacion_solo_tiene_la_ubicacion_pendiente_en_una_residencia` falló una vez con un interbloqueo (error 1205) en la suite completa con base recién creada; la clase entera pasa al repetirla (52 de 52). No se examinó la causa.
- **Prueba intermitente de Plataforma (2026-12-10):** `ResidentsFlowTests.PlataformaEInvitacionIlegibles_VencimientosCentroYAcceso_NoDesaparecen_…` falló una vez en la suite completa en local (base temporal con muchos centros, los tres proyectos a la vez); pasó dos veces sola y en las funcionales completas. Otra pasada de las funcionales falló en otra comprobación de Plataforma (no apareció «Nuevo centro») y la siguiente pasó entera. La base acumulaba 27 834 centros: causa probable, sin examinar.
- **Pruebas que faltan del script `0126` (2026-12-04, `qa-revisor-residapp`, por lectura; lo grave ya está cubierto):** `fijar_horario_inicial_centro` (`TipoServicioCentroTests.El_procedimiento_del_horario_inicial_solo_lo_ejecuta_Plataforma_…`, anterior al `0126`,
  promete «no pisa una fila» y solo prueba el rechazo sin ámbito; faltan el centro reservado y el centro sin servicio); volver a encender la asistencia tras
  el apagado de Plataforma y que una corrección con la asistencia ya apagada no escriba fila; un alta de centro a la vez que la corrección de otro;
  un familiar dado de alta durante la corrección; los perfiles distintos de Plataforma y Administración; las comprobaciones de la petición (`CK_scc_peticion` a medias,
  `CK_tsu_peticion`) y del perfil de la línea de unidad; que las líneas de una corrección comparten instante y cuenta con su auditoría; el historial con filas de
  `tipos_servicio_centro`; un espacio final en `unidades` y en `tipos_servicio_unidad`; y los dos mensajes nuevos por HTTP. La prueba `Con_la_correccion_parada_antes_de_cambiar_la_lista_…` acepta
  el 1205 en los dos hilos. Si un centro que no es el reservado se queda sin fila en la lista (solo a mano), `SqlCenterServiceTypes` lo trata como Plataforma, sin aviso.
- **Prueba intermitente de traslado (2026-11-27):** `TrasladoResidenteTests.Trasladar_EnfermeriaConUnaSolaUnidad_…` falló una vez en la integración en local con «No se ha podido completar la operación.» y pasó al repetirla. No se examinó la causa.
- **Prueba intermitente de la lista de centros (2026-12-10):** `TipoServicioCentroTests.Plataforma_ve_el_tipo_en_la_lista_de_centros_…` falló una vez en la suite completa en local (`ListCentersAsync` devolvió un fallo) y su clase sola pasó entera (52/52). No se examinó la causa. Ese mismo día falló igual, otra vez en la suite completa, `PlataformaCentrosTests.Alta_CreaCentroUnidadYAdministrador_…` (una lectura de Plataforma devolvió un fallo; sola, 16/16). Son dos lecturas de Plataforma en un día: conviene mirar qué error dan antes de que se repita. **Repetida** esa tarde (rama del parche de .NET, 15.320 centros en la base): la misma de `TipoServicioCentroTests` en integración (1261 de 1262; su clase sola, 52/52) y, en la funcional, `ServiciosYUnidadesPaginasTests.Un_centro_con_los_dos_servicios_lleva_una_sola_etiqueta_…` (887 de 888; la tanda repetida, 888/888). El error no se llegó a capturar.
- **Integración casi parada con la base acumulada (2026-11-27):** repetida sobre una base con unos 3.400 centros de pasadas anteriores, en 35 minutos apenas avanzó (la consulta en curso era el cálculo de avisos de citas externas); con la base recién creada pasó entera. Causa probable, sin demostrar. El 2026-12-03 el script `0125` quitó el recorrido que hacía lento ese cálculo (de 17-23 s a unos 2 s por reserva con unos 1.200 centros); no se ha repetido con una base acumulada así.
- **Paneles, lo que queda sin corregir (2026-11-27 y 2026-12-11):** (1) El aviso de invitaciones del Inicio de Administración no cuenta las cuentas solo de familia (sin comprobar si es a propósito).
  (2) `Views/Shared/_ResumenBasal.cshtml` dibuja la barra de Barthel con `style` en línea.
- **Calidad e Indicadores de Dirección con un centro grande: acelerados, queda margen (2026-12-11):** medido en local (un solo usuario, compilación Release, filtro por centro activo; **sin medir en Azure**) con
  300 residentes, 30.000 episodios, 20.000 citas y unos 6.000 comunicados por centro. Leyendo los episodios una sola vez por pantalla, Calidad pasó de 6,2 y 6,7 s (30 días y un año) a 1,4 y 1,9 s, e Indicadores de
  2,5 y 6,0 s a 1,7 y 2,7 s. Lo que más pesa ahora sigue siendo el filtro por centro (RLS), que comprueba fila a fila: aligerarlo es cambiar `seg.fn_centro_del_ambito` (esquema y seguridad; pregunta a Orlando).
  Comunicados y «Todas» las solicitudes se pintan en páginas de 50, pero la lista se sigue leyendo entera de la base.
- **Estado «Pendiente médica», redacción (2026-12-11):** `valoracion-conducta-medicina.md` lo describe como «Escalado recibido o evento propio sin valorar», pero un evento propio de Medicina nace ya
  `EN_VALORACION_MEDICA` (el paso 6 del flujo sigue en el 4). No es una contradicción del código; la frase se puede leer mal.
- **Prueba intermitente del portal familiar (2026-11-27):** `PortalFamiliarFlowTests.Citas_AdministracionConfigura_LaFamiliaReservaSinDuplicar_…` falló una vez en
  la suite funcional en local, en un `Assert.Contains`, y pasó sola y al repetir. No se guardó cuál de las comprobaciones fue. El 2026-12-03 se le añadió una
  espera para no leer los huecos justo en el cambio de franja, que es una causa posible y **no demostrada**: si reaparece, guardar la salida completa.
- **Código de acceso de la familia, antes de datos reales (2026-11-26, revisión de calidad):** (1) «Entorno de desarrollo» se decide solo por configuración (`FamilyAccessGate`); los módulos exigen además la marca de la base: una producción con `Entorno__Tipo=Desarrollo` copiado y el código apagado dejaría entrar a las familias solo con la contraseña. (2) Una cuenta que fue de personal y hoy es solo de familia, con passkey o aplicación de códigos, entra sin el código por correo, también con la familia «cerrada». (3) Si Administración cambia el correo justo entre que se acepta el código y se abre la sesión, esa sesión sobrevive. (4) Una persona con ficha en dos centros se queda sin acceso a los dos si uno cambia su correo, y el mensaje solo dice que falta el correo. (5) La advertencia de «Editar familiar» sobre cerrar sesiones sale también en cuentas que además son de personal, donde no ocurre. (6) Los envíos que fallan gastan el límite de 5 por hora (revisar las direcciones permitidas antes de probar). (7) `portal-familiar.md` y `administracion.md` (historias de usuario) no recogen criterios de aceptación del código, la última entrada ni la baja de avisos. (8) Sin la conexión `ResidAppTareas` los códigos no se purgan a los 30 días.
- **El registro público del despliegue lista cuentas y centros de Azure dev (2026-11-26):** la consulta final de `database/seed/centros_prueba.sql` saca cada cuenta de prueba (la elige por el
  prefijo de su nombre) con el nombre de **todos** los centros donde tiene perfil, también los creados a mano. El repositorio es público, y los registros del CI también. Opción: limitar la consulta a
  los centros de la semilla; si algún nombre no debía publicarse, borrar además los registros de las ejecuciones que lo muestran (no se ha mirado desde cuándo aparece). Orlando decidió el 2026-12-03 dejarlo así: vale mientras solo haya nombres de centros ficticios.
- **Inicio y permisos:** desde el bloque 4 de Administración, «Alta de residente» y «Rangos de referencia» solo salen con
  el permiso, y «Firmar borrador de basal» con el de basal inicial o el de reevaluar (2026-10-01). Si cambian las reglas
  de perfiles o permisos de una pantalla, revisa también los `@if` de `Views/Home/Index.cshtml`.
- **Datos de prueba en Azure:** Residente Integrado Dos tiene abierto el escalado «Prueba manual escalados
  abiertos: tos productiva.», en valoración médica, que se dejó como ejemplo de la lista de escalados. El
  usuario confirmó el 2026-09-30 que toda la BD de Azure es de desarrollo, así que se pueden crear datos de
  prueba allí.

- **Rediseño visual, lo que queda (2026-10-04, tras el cierre):** párrafos introductorios largos en muchas pantallas (Planificación, Estructura, Usuarios…):
  el usuario decidió no acortarlos mientras la app siga en desarrollo.
- **Baja con episodios abiertos y color de «Basal pendiente» (CJ, 2026-12-08, `docs/pendientes-cj/bajas-firma-basal-y-colores-cj.html`): construidos el 2026-12-10, sin scripts SQL.**
  Salvo por fallecimiento, la baja se rechaza mientras haya episodios abiertos y la pantalla dice cuántos (1.1); «Basal pendiente» va en ámbar (3.1); «Vencido» se queda como está (3.2).
  **Queda:** no hay un cierre propio «por baja» ni un campo de motivo (CJ cuenta con que Enfermería lo explique; hoy va en la valoración normal): preguntado el 2026-12-10; desde el 2026-12-14 en `docs/pendientes-cj/bajas-ingresos-y-basal-cj.html`, 2.1.
  Enfermería no recibe aviso de que hay una baja esperando: Administración tiene que decírselo. Con indicaciones médicas sin cumplir, el episodio solo lo cierra Dirección Clínica.
  La firma de una aportación al basal (2.1) sigue sin construir: `pendientes-enfermeria.md`, historia 9.

- **Zonas lejanas: lo que queda como está (2026-11-22).** Con zonas a 4–6 h de UTC siguen usando el día UTC, a propósito o por ser el lado seguro: `RetainUntil` de una baja (día UTC de la baja + 15 años, script `0086`: sale un día más largo, nunca más corto), el tope de año de las fichas de antecedentes (`0096`, `0097`) y la vigencia de los contratos de módulos, que es hora de Madrid por decisión de Orlando (2026-11-16): con UTC-5 un contrato «hasta el día 30» vence a las 18:00 locales del 29. Ver `docs/producto/zonas-horarias-por-centro-estudio.md`, apartado 3.8.
- **Comunicados que la familia no ve, de personas de baja o suspendidas (2026-12-10, revisado leyendo el código):** que la familia no vea a esas personas está pedido así
  (`docs/historias-usuarios/portal-familiar.md`). Queda:
  - **De baja:** el evento que quedó abierto se puede cerrar con «Preparar comunicado»; ninguna pantalla de Enfermería ni de Medicina marca la baja, y «Comunicados» de
    Administración y Dirección lo da por publicado a su hora, sin marca. CJ ya contestó el 2026-12-08 que una baja sin fallecimiento no se dé con cosas abiertas (aviso
    «Dos etiquetas en rojo y bajas…», más arriba): al construirlo deja de pasar en las bajas nuevas. No hay que volver a preguntárselo.
  - **Suspendida por ingreso:** Administración puede suspender con una derivación sin terminar, sin aviso en pantalla, y entonces no se puede firmar el informe, anotar la
    llamada ni cerrar el episodio hasta reanudar (comprobado ejecutándolo el 2026-12-10). Además, la actualización relevante de la derivación
    (`docs/flujos-clinicos/derivacion-urgencias.md`) preparada antes de suspender queda oculta hasta reanudar, y la llamada basta con intentarla (deducido del código).
    Preguntado a CJ en `docs/pendientes-cj/bajas-ingresos-y-basal-cj.html`, tema 3. CJ ya había decidido que al suspender se corta el acceso y que la derivación se avisa por
    teléfono (preguntas 1.3 y 2.1 del portal): no volver a preguntarlo.
- **Vulnerabilidad alta de .NET, denegación de servicio (CVE-2026-128145, GHSA-jhxf-6qff-p2jg, publicada el 2026-12-10):** datos JSON o CBOR preparados, sin iniciar sesión,
  agotan el procesador; no permite leer ni cambiar datos. Afecta al motor de .NET hasta la 10.0.15 y se corrige en la 10.0.16. El paquete `Microsoft.Bcl.Cryptography` se fijó
  en 10.0.16 (quita el `NU1903`), **pero eso no corrige el motor**: la web se publica sin .NET dentro y usa el que tenga Azure. **Pendiente:** comprobar la versión en Azure dev
  (consola de la Web App, `dotnet --list-runtimes`) y actualizar .NET en los equipos de desarrollo. Cerrar antes de datos reales. El aviso no nombra la función que falla; la
  app recibe JSON sin sesión al entrar con llave de acceso (`PasskeyController`, 120 peticiones por minuto y dirección).
