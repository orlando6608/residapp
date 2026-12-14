# Avisos abiertos (fuera de alcance, sin corregir)

> Registro vivo de lo que se detectó durante otros bloques y no se corrigió por quedar fuera de su alcance. Movido tal cual desde `continuar-construccion.md` el 2026-11-18. Al corregir un aviso, bórralo de aquí; al detectar uno nuevo, añádelo aquí con su fecha y no en el relevo.

Se detectaron durante otros bloques. No se han corregido porque quedaban fuera de su alcance; propónselos al
usuario cuando encajen:

- **Suspensión: la espera para corregir una valoración la validan CJ o el DPO real (2026-12-11):** el script `0129` bloquea toda escritura clínica de un residente suspendido,
  también corregir y rectificar (Orlando); la ficha de alergias, enfermedades y medicación sigue editable. `dpo-residapp` lo ve admisible como aplazamiento (art. 16 RGPD) si hay
  una vía urgente, que hoy es reanudar al residente. Faltan que lo confirmen CJ o el DPO real, saber si hace falta un plazo máximo de suspensión y una línea en
  `docs/privacidad/procedimiento-derechos-borrador.md` (la redacta `dpo-residapp` si se pide).
- **Guardar dos veces el Barthel de un borrador de basal falla siempre (2026-12-11, reproducido):** `SqlBaselineRepository.SaveBarthelAsync` borra la cabecera antes que sus
  ítems y choca con `FK_bdbi_barthel`; la segunda vez devuelve «No se ha podido completar la operación.». Anterior al `0129`, sin relación con la suspensión.
- **Revalidación al guardar, lo que queda (2026-12-11):** el #570 solo comprueba el residente al registrar un cambio, un evento o un cierre. La valoración en curso ya
  estaba protegida por la revisión del episodio (reproducido).
  - Confirmar la lectura de una indicación autorizada justo antes de un traslado se guarda (reproducido; ventana muy corta).
  - Corregir o rectificar tras un traslado o un alta se admite (Orlando, 2026-12-12: se deja así; falta que CJ lo confirme).
  - Tras un fallecimiento, las indicaciones sin cumplir siguen en las listas de Enfermería y Medicina, marcadas «Residente fallecido», y se pueden
    confirmar y registrar (2026-12-12). **CJ:** si deben salir de las listas y si Enfermería puede registrarlas después
    (`docs/pendientes-cj/correcciones-e-indicaciones-tras-baja-cj.html`). El detalle del episodio sigue ofreciendo «Ir a Indicaciones».
  - Ninguna escritura clínica vuelve a comprobar la unidad concedida al profesional, la asignación del Auxiliar ni sus permisos.
  - `AuthorizationGuard` no lo llama nadie.
- **Revisión de calidad del bloque anterior (2026-12-12, `qa-revisor-residapp`, por lectura; corregidos solo los envíos del basal y de la ficha que no decían nada):**
  - Con el residente suspendido, «publicar ya», la correctora y la retirada de un comunicado no comprueban la suspensión; la guía, el manual y el flujo de trabajo dicen que
    no se emiten comunicados. **Decidir** si se frenan (retirar puede ser protector) o se cambian los textos.
  - Auxiliar: reenviar un cierre ya guardado tras un traslado dentro de su ámbito daría «clave reutilizada», que no aclara si quedó guardado (el #576 lo arregló solo en eventos).
  - Corregir un comunicado que ya no está en el ámbito vuelve a la lista sin aviso (Enfermería; Medicina parece igual).
  - Guardar un área o el Barthel, cancelar o firmar el basal a la vez que una baja podría escribir después de ella (sospecha; ventana muy estrecha).
  - Sin prueba: registrar la indicación de un fallecido; corregir y rectificar tras traslado o alta; con suspensión, indicación realizada o no realizada, rectificación de Medicina,
    corrección de comunicado y recorrido urgente. La del registro con la suspensión a medias admite los dos resultados.
- **Dos pestañas pisan las respuestas de CJ (2026-12-14, por lectura):** los cuestionarios de `docs/pendientes-cj/` guardan solos y el `PUT` de `RespuestasCjController` sustituye
  el fichero entero sin versión ni `If-Match`; con el mismo documento abierto en dos pestañas o aparatos gana el último guardado (solo queda `.anterior.json`). Visto al
  contrastar las propuestas externas (`docs/producto/contraste-interfaz-de-voz.md`, apartado 6). Decidir si se corrige.
- **La nota de la transferencia de un seguimiento es opcional (2026-12-14, por lectura):** `FollowUp.cs:100` admite nota vacía y la historia 4 de Enfermería no la exige.
  No es un fallo; una propuesta externa daba por hecho que era obligatoria. Si CJ la quiere obligatoria, se le pregunta.
- **El selector de cama no depende de la unidad elegida (2026-12-11):** en el alta, el reingreso y el traslado la lista junta las camas de todas las unidades, también cuando se elige una de Centro de Día; el envío se rechaza al guardar. Filtrarla al cambiar de unidad pide JavaScript en los tres formularios.
- **«Flujo de trabajo» ofrece una opción que «Nuevo centro» no tiene (2026-12-10):** `wwwroot/flujo-de-trabajo.html` dice que el tipo de servicio puede ser «Residencia y Centro de Día» y el desplegable solo ofrece «Residencia» o «Centro de Día».
- **Pantallas de Plataforma sin ficha en la Guía (2026-12-10):** `GuiaDerivaTests` solo exige ficha a las acciones POST de Plataforma; una pantalla nueva de solo lectura puede quedarse sin explicar sin que falle ninguna prueba.
- **Falta una prueba (2026-12-10, `doc-usuario-residapp`):** comparar la hora de «Flujo de trabajo» con `DayCenterDefault`; habría detectado un texto viejo.
- **Dirección europea de Mistral sin comprobar (2026-12-03):** falta `GET /v1/models` con la clave de Orlando y un dictado completo contra `api.eu.mistral.ai` (en dev, con
  `IA__Mistral__SoloUe=true`), y la respuesta escrita de Mistral sobre transcripción, retención cero y países (la [documentación](https://docs.mistral.ai/inference/regional-inference)
  dice UE y AELC, y un 10 % de recargo). Ver `antes-de-datos-reales.md`, apartado 13. En dev la voz de quien prueba sale a la dirección general: si va a probar alguien distinto de Orlando,
  valorar antes `SoloUe=true`. `tools/PruebaDictado` lleva la general fija: usarlo solo con audio inventado.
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
- **Prueba intermitente de zona horaria (2026-12-03):** `ZonaHorariaCentroTests.La_zona_del_ambito_solo_se_da_a_la_cuenta_que_lo_tiene_y_Plataforma_usa_Madrid` falló una vez en la CI de `main` (tras #492), en la comprobación de que Plataforma cambia la zona del centro (el registro no dice por qué), y pasó al relanzar el job con el mismo código. No se examinó la causa.
- **Interbloqueo al terminar una suspensión (2026-12-04):** en la CI del PR #502, `PortalFamiliarTests.AlSuspenderODarDeBajaAlResidente…` (línea 160) falló con el error 1205 dentro de
  `SqlResidentStatusRepository.ResumeAsync`: su `SELECT … WITH (UPDLOCK, ROWLOCK)` chocó con un `UPDATE` de `suspensiones_residente`. Pasó al relanzar el job con el mismo código. Es del mismo
  tipo que los que arreglaron `0056`, `0117` y `0118` (búsquedas sin `FORCESEEK` o bloqueos en distinto orden); no se examinó la causa. En uso real, «No se ha podido completar la operación.» y repetir funciona. Se repitió el 2026-12-04 en la suite completa en local (rama del `0126`, que no toca
  `suspensiones_residente`), en esa prueba y en `CitasExternasFamiliaTests.SinAccesoAlPortal_…` (línea 320), las dos en `ResumeAsync`; solas pasaron dos veces. El 2026-12-10 falló en la suite completa en local `CitasExternasFamiliaActuaTests.ConElResidenteSuspendidoODeBaja_…` (una operación de estado no salió bien; la salida
  solo decía `Assert.True`, así que **no consta que fuera el 1205**); la clase sola pasó (24 de 24).
- **Prueba intermitente de citas externas (2026-12-11):** `CitasExternasFamiliaActuaTests.QuienTomaMientrasOtraPersonaSuelta_NoDejaDosDuenos_…` falló una vez en la suite completa en local: la lectura de
  después (`SeenAsync`, línea 513) devolvió «No se ha podido completar la operación.» y la prueba tardó 47 s. Su clase sola pasó tres veces (24 de 24) y la siguiente pasada completa, también. No consta el error de SQL.
- **Prueba intermitente del cierre de avisos de correo (2026-12-11):** `TareaCorreoRlsTests.ElCierre_MarcaFallidoSinResolver_SoloLoQueSuperaElPlazo_…` falló una vez en la suite completa en local (`closed >= 2`, línea 331); su clase sola pasó (14 de 14). Causa probable, sin comprobar: el procedimiento cierra los pendientes de todos los centros y las funcionales, que corren a la vez contra la misma base, arrancan la app con `UnresolvedNoticeWorker`, que lo llama a los 2 minutos.
- **Prueba intermitente de ubicación pendiente (2026-12-10):** `TipoServicioCentroTests.Un_residente_sin_habitacion_solo_tiene_la_ubicacion_pendiente_en_una_residencia` falló una vez con un interbloqueo (error 1205) en la suite completa con base recién creada; la clase entera pasa al repetirla (52 de 52). No se examinó la causa.
- **Prueba intermitente de Plataforma (2026-12-10):** `ResidentsFlowTests.PlataformaEInvitacionIlegibles_VencimientosCentroYAcceso_NoDesaparecen_…` falló una vez en la suite completa en local (base temporal con muchos centros, los tres proyectos a la vez); pasó dos veces sola y en las funcionales completas. Otra pasada de las funcionales falló en otra comprobación de Plataforma (no apareció «Nuevo centro») y la siguiente pasó entera. La base acumulaba 27 834 centros: causa probable, sin examinar.
- **Prueba intermitente de avisos de citas externas (2026-12-04):** en la suite completa en local (rama del `0126`, base recién creada),
  `AvisosCitasExternasCorreoTests.LaBajaGeneralEntreReservarYEnviar_…` y `ElAvisoSeVuelveAComprobarAlEnviar_…(«se apagan los correos»)` acabaron en `FALLIDO / RESULTADO_DESCONOCIDO`
  en vez de `OMITIDO`; en otra pasada, el caso «el residente se restringe». Solas pasaron dos veces seguidas. Causa probable, sin demostrar: otras clases (`CitasExternasFamiliaActuaBaseTests`, `RecordatorioCitaTests`) lanzan a la vez
  `cerrar_envios_correo_sin_resolver`, que cierra los pendientes de toda la base.
- **Pruebas que faltan del script `0126` (2026-12-04, `qa-revisor-residapp`, por lectura; lo grave ya está cubierto):** `fijar_horario_inicial_centro` (`TipoServicioCentroTests.El_procedimiento_del_horario_inicial_solo_lo_ejecuta_Plataforma_…`, anterior al `0126`,
  promete «no pisa una fila» y solo prueba el rechazo sin ámbito; faltan el centro reservado y el centro sin servicio); volver a encender la asistencia tras
  el apagado de Plataforma y que una corrección con la asistencia ya apagada no escriba fila; cuenta suspendida o ámbito revocado en `fijar_servicio_inicial_centro`; dos altas de centro
  a la vez; un familiar dado de alta durante la corrección; los perfiles distintos de Plataforma y Administración; las comprobaciones de la petición (`CK_scc_peticion` a medias,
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
- **Baja con episodios abiertos y color de «Basal pendiente» (CJ, 2026-12-08, `docs/pendientes-cj/bajas-firma-basal-y-colores-cj.html`): construidos el 2026-12-10, sin scripts SQL.**
  Salvo por fallecimiento, la baja se rechaza mientras haya episodios abiertos y la pantalla dice cuántos (1.1); «Basal pendiente» va en ámbar (3.1); «Vencido» se queda como está (3.2).
  **Queda:** no hay un cierre propio «por baja» ni un campo de motivo (CJ cuenta con que Enfermería lo explique; hoy va en la valoración normal): preguntado el 2026-12-10 en `docs/pendientes-cj/baja-basal-y-otras-dudas-cj.html`.
  Enfermería no recibe aviso de que hay una baja esperando: Administración tiene que decírselo. Con indicaciones médicas sin cumplir, el episodio solo lo cierra Dirección Clínica.
  La firma de una aportación al basal (2.1) sigue sin construir: `pendientes-enfermeria.md`, historia 9.

- **Interbloqueo en el cambio de Administración principal (2026-11-20):** entre el disparador `TR_apc_valid` y el `INSERT` en
  `administraciones_principales_cambios` (`PK_apc` y `UX_apc_numero`); 11 errores 1205 en 1 de 3 vueltas completas con base nueva, y ninguno en las 3
  siguientes. Rompió `RlsCentroTests.Una_cuenta_con_ambitos_en_dos_centros_solo_ve_la_estructura_del_ambito_activo`. Es del mismo tipo que el que arregló `0056`:
  si reaparece, candidato a `FORCESEEK` en la búsqueda del disparador. Receta: «Cómo reproducir el CI en local» de `lecciones-tecnicas.md`, sin `--filter`.
- **Zonas lejanas: lo que queda como está (2026-11-22).** Con zonas a 4–6 h de UTC siguen usando el día UTC, a propósito o por ser el lado seguro: `RetainUntil` de una baja (día UTC de la baja + 15 años, script `0086`: sale un día más largo, nunca más corto), el tope de año de las fichas de antecedentes (`0096`, `0097`) y la vigencia de los contratos de módulos, que es hora de Madrid por decisión de Orlando (2026-11-16): con UTC-5 un contrato «hasta el día 30» vence a las 18:00 locales del 29. Ver `docs/producto/zonas-horarias-por-centro-estudio.md`, apartado 3.8.
- **Comunicados que la familia no ve, de personas de baja o suspendidas (2026-12-10, revisado leyendo el código):** que la familia no vea a esas personas está pedido así
  (`docs/historias-usuarios/portal-familiar.md`). Queda:
  - **De baja:** el evento que quedó abierto se puede cerrar con «Preparar comunicado»; ninguna pantalla de Enfermería ni de Medicina marca la baja, y «Comunicados» de
    Administración y Dirección lo da por publicado a su hora, sin marca. CJ ya contestó el 2026-12-08 que una baja sin fallecimiento no se dé con cosas abiertas (aviso
    «Dos etiquetas en rojo y bajas…», más arriba): al construirlo deja de pasar en las bajas nuevas. No hay que volver a preguntárselo.
  - **Suspendida por ingreso:** Administración puede suspender con una derivación sin terminar, sin aviso en pantalla, y entonces no se puede firmar el informe, anotar la
    llamada ni cerrar el episodio hasta reanudar (comprobado ejecutándolo el 2026-12-10). Además, la actualización relevante de la derivación
    (`docs/flujos-clinicos/derivacion-urgencias.md`) preparada antes de suspender queda oculta hasta reanudar, y la llamada basta con intentarla (deducido del código).
    Preguntado a CJ en `docs/pendientes-cj/ingreso-hospitalario-cj.html`. CJ ya había decidido que al suspender se corta el acceso y que la derivación se avisa por
    teléfono (preguntas 1.3 y 2.1 del portal): no volver a preguntarlo.
- **Vulnerabilidad alta de .NET, denegación de servicio (CVE-2026-128145, GHSA-jhxf-6qff-p2jg, publicada el 2026-12-10):** datos JSON o CBOR preparados, sin iniciar sesión,
  agotan el procesador; no permite leer ni cambiar datos. Afecta al motor de .NET hasta la 10.0.15 y se corrige en la 10.0.16. El paquete `Microsoft.Bcl.Cryptography` se fijó
  en 10.0.16 (quita el `NU1903`), **pero eso no corrige el motor**: la web se publica sin .NET dentro y usa el que tenga Azure. **Pendiente:** comprobar la versión en Azure dev
  (consola de la Web App, `dotnet --list-runtimes`) y actualizar .NET en los equipos de desarrollo. Cerrar antes de datos reales. El aviso no nombra la función que falla; la
  app recibe JSON sin sesión al entrar con llave de acceso (`PasskeyController`, 120 peticiones por minuto y dirección).
