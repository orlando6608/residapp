# Avisos abiertos (fuera de alcance, sin corregir)

> Registro vivo de lo que se detectó durante otros bloques y no se corrigió por quedar fuera de su alcance. Movido tal cual desde `continuar-construccion.md` el 2026-11-18. Al corregir un aviso, bórralo de aquí; al detectar uno nuevo, añádelo aquí con su fecha y no en el relevo.

Se detectaron durante otros bloques. No se han corregido porque quedaban fuera de su alcance; propónselos al
usuario cuando encajen:

- **El dossier del dictado para el delegado de protección de datos está anticuado (2026-12-25; revisarlo entero antes de enviarlo):** `docs/seguridad/dictado-por-voz-dossier-dpo.md` dice todavía que es la
  única función de IA aprobada (el ADR 0022 aprobó otra), que los modelos son «latest» (son fijos desde el 2026-12-23), que no se sugiere temperatura (sí, de 34,0 a 42,0 °C) y que la clave de Mistral
  no está en Azure dev (sí está, y Orlando lo probó allí). Además le falta la activación por centro (ADR 0015), cita una prueba con un nombre que ya no existe y llama a CJ «la responsable». Lo de la
  validación de las frases y el riesgo de omisiones ya está corregido.
- **La guía 2 de CJ se ha quedado corta con la vuelta de Urgencias (2027-01-02; importancia baja):** las pruebas 6 y 7 de `pruebas-2-medicina-indicaciones.html` dicen que, tras derivar, se
  puede cerrar con indicaciones sin cumplir y que entonces salen de la lista. Desde ese día solo pasa si no consta la vuelta; con la vuelta registrada, frenan el cierre. Además, ninguna guía de
  pruebas tiene pasos para la vuelta de Urgencias. Propuesta: corregir esas dos pruebas y añadir una nueva. Cambiar lo que se le pide a CJ sube el `data-version`: lo decide Orlando.
- **La línea temporal no dice qué pasó con una comunicación a la familia después de publicarse (2026-12-25; visto en el código, sin reproducir; importancia baja):** desde ese día dice si se corrigió
  antes de publicarse, pero no que Administración o Dirección Clínica la publicaran antes de su hora, publicaran una corrección o la retiraran (`comunicaciones_familiares_publicacion_anticipada`,
  `_correctoras` y `_retiradas`): Enfermería y Medicina pueden creer que la familia sigue viendo ese texto. «Comunicaciones» y el detalle del evento tampoco lo dicen: enseñan «Publicada el…»
  aunque después se corrigiera o se retirara. Propuesta para la línea temporal: un registro por cada una, con su hora y su perfil. Antes hay que decidir si el motivo
  de la retirada, que hoy es solo interno, se enseña.
- **Al enviar un formulario sin red sale el error del navegador, no una pantalla de ResidApp (2026-12-27; importancia baja):** medido en Chrome de escritorio con un formulario de Administración. `sw.js` no
  interviene en los envíos (a propósito). Si la red se corta cuando el servidor ya lo ha recibido, el dato queda guardado aunque se vea ese error. Al volver atrás con la red recuperada, el formulario salió
  vacío; al recargar la pantalla de error, se envió otra vez sin duplicar nada. La página «Sin conexión», la ficha `TOD-14` y el Manual ya dicen que se compruebe antes de repetirlo. Sin medir: el móvil, la
  aplicación instalada y un Chrome normal, que puede recuperar el formulario tal como estaba (las pruebas apagan esa función). Avisar antes de enviar sin red sería una función nueva: lo decide Orlando.
- **La pantalla de importar no dice cuántas filas y columnas admite (2026-12-24; importancia baja):** en `Views/Administracion/Importar.cshtml`, la ayuda del fichero solo dice «de hasta 5 MB». El
  límite de 2.000 filas y 60 columnas (`ExchangeLimits`) solo se ve al fallar, en el Manual y, desde hoy, en la ficha `ADM-08`. Propuesta: «de hasta 5 MB, 2.000 filas y 60 columnas».
- **«Pregunta a ResidApp» con IA: lo que se deja como está (2026-12-24, `qa-revisor-residapp`; importancia baja; encendida en Azure dev desde el 2026-12-25):**
  - La comprobación del servidor no ve un plazo en letra en singular («una hora», «un mes»): rechazarlo tiraría respuestas buenas, porque la documentación escribe «1 h».
  - En `tools/PruebaPregunta/casos.json`, los casos de premisa falsa se dan por buenos con cualquier «no» de la respuesta: hay que leerlas, como pide su `README.md`.
  - Seis líneas de los apartados que se envían nombran cuentas de prueba (`almendros-…`), sin contraseñas: la IA podría contestar «entra con almendros-enfermeria». Son frases del Manual y de
    «Acceso y sesión» sobre el entorno de pruebas; al preparar la documentación para un centro real, se quitan.
- **Referencias a líneas de código desfasadas en los documentos (2026-12-23; importancia baja):** muchos documentos citan el código como `Fichero.cs:120-131`, y cada cambio
  las desplaza. El bloque del cierre de sesiones (`0144`) desplazó 20, sobre todo en lecturas del DPO con fecha (`docs/privacidad/`) y en `expurgo-y-supresion.md`; alguna
  ya apuntaba antes a otro sitio (la de `ACCOUNT_SUSPEND` señalaba la comprobación de otros centros; corregida). Propuesta: en un bloque solo de documentación, cambiar
  las de los documentos vivos por el nombre de la función (como pidió el DPO para las nuevas) y dejar las de las lecturas con fecha, que valen para ese día.
- **Una cuenta activa sin contraseña y sin invitación no sale en ningún aviso (2026-12-23; importancia baja; Orlando lo deja para un bloque aparte):** si se suspende y se reactiva una cuenta cuya invitación de alta seguía sin usar, la invitación queda anulada (rama `fix/sesion-inactividad-y-recuperacion-suspendida`) y la cuenta desaparece de «Requiere atención» en Administración y de los avisos de Plataforma: los dos solo cuentan invitaciones sin anular (`SqlProfessionalAccountDirectory` → `ProfessionalAccountAttention.HasOpenInvitation`; `SqlPlatformDashboard` y `SqlPlatformCenterDirectory`), y `NeedsReview` no mira la contraseña. Ya pasaba al anular la invitación a mano. Al reactivar, la ficha lo dice («Todavía no tiene contraseña…») y la Guía (ADM-16) pide crear otra. Propuesta pendiente: que «Requiere atención» cuente también las cuentas activas sin contraseña ni invitación abierta, como ya hace `CanEnter` en el panel de Plataforma.
- **El «Panel de servicio» de Plataforma tarda más de 30 s con muchos centros (2026-12-23; importancia baja):** en local, con la base llena tras pasar las pruebas funcionales (2.739 centros y 8.928 cuentas), la consulta de invitaciones (`SqlPlatformDashboard.ReadInvitationsAsync`) agotó los 30 s, y con ella dos pruebas de `PlataformaPanelTests` (`Las_invitaciones_sin_usar_separan_las_caducadas_que_solo_puede_volver_a_crear_Plataforma` y `El_aviso_de_cuentas_de_varios_centros_solo_cuenta_centros_activos_y_quien_todavia_no_puede_entrar`). Fallaron igual sin los cambios de la rama en la que salió (`fix/sesion-inactividad-y-recuperacion-suspendida`), y con la base limpia pasan. En el CI no ha salido: allí todas las tandas corren a la vez y la base es más pequeña cuando llegan esas pruebas. Ningún centro real se acerca a esas cifras, pero la consulta crece con el número de centros y de cuentas. Sin analizar: antes de tocarla, mirar su plan de ejecución con una base así (basta pasar las funcionales y después esas dos pruebas).
- **El modelo de voz del dictado está en desuso (2026-12-23):** `voxtral-mini-2602` (Voxtral Mini Transcribe 2), fijado ese día en `IaOptions.ModelosVozAutorizados`, figura en la tabla de
  modelos de Mistral en desuso desde el 31-10-2026 y retirado el 30-04-2027; la API europea le pone el 28-02-2027. Tras la retirada, según Mistral, las peticiones fallan o van al modelo de
  reemplazo, que hoy es Voxtral Mini Transcribe 3, en «Public Preview» (sin la desactivación del entrenamiento ni la retención cero). Lo que pide la lectura del DPO
  (`docs/privacidad/dictado-modelos-fijos-lectura-dpo.md`): antes del 28-02-2027, elegir un reemplazo que cumpla las condiciones de la lista cerrada y cambiarla con un PR; si solo hay
  modelos en vista previa, el dictado queda apagado en producción hasta nueva decisión. Recomendable y sin construir: anotar en el registro el modelo que dice la respuesta de Mistral y
  avisar si no es el pedido. Orlando lo pregunta a Mistral en su petición de retención cero (2026-12-23). El micrófono de «Pregunta a ResidApp» usa el mismo modelo, con su propia lista cerrada (`PreguntaVozOptions`; ADR 0022, apartado 2).
- **La purga diaria de «Pregunta a ResidApp» no deja latido y «Operación técnica» no la vigila (2026-12-22):** el PR #736 añadió una novena tarea en segundo plano,
  `PreguntasGuardadasPurgaWorker` (cada 24 horas, tras 2 minutos de espera al arrancar), a la vez que el #735 creaba el latido de las otras ocho, y ninguno cubrió al otro. La pantalla enseña ocho
  tareas y R1 y R4 no miran esta. Darle latido exige un script SQL nuevo, porque `CK_latidos_tareas_tarea` (script `0143`) solo admite los ocho códigos de hoy. Propuesta: un código nuevo en
  `BackgroundTask` y en ese CHECK, el latido en la tarea como en las otras ocho (`TaskHeartbeatRecorder`), su línea en `RegisteredTask.In`, las pruebas que recorren todas las tareas y los textos
  que hablan de ocho (criterios de `docs/historias-usuarios/plataforma-modulos.md` y el relevo); antes, consultar a `dpo-residapp` por el esquema (Orlando, 2026-12-22: apuntarlo, sin construir).
- **«Pregunta a ResidApp»: lo que no se ha podido comprobar del paso 2 (2026-12-22):** nada de esto afecta mientras el guardado siga apagado, como en Azure dev.
  - **Varias instancias de la Web App.** El cerrojo de `PreguntasGuardadasStore` (`SemaphoreSlim`) es de cada proceso, y la purga que corre antes de guardar y de
    listar borra todo lo que no tiene nombre de pregunta guardada. Con dos instancias, una podría borrar el `.tmp` que la otra está a punto de renombrar, y ese
    guardado fallaría. Revisarlo antes de encender el guardado si la Web App tiene más de una instancia.
  - **El orden dentro de un mismo día.** La lista de guardadas va por día y, dentro del día, por el identificador aleatorio, no por orden de llegada: a propósito, no
    se guarda la hora (ADR 0022).
  - **Un valor no numérico en `PendientesCj:Pregunta:PeticionesPorMinuto`.** El limitador de `Program.cs` lo lee con `GetValue<int>` en cada petición: probablemente
    daría un error 500 en toda la API de la página (sin probar). Propuesta: comprobarlo al arrancar o usar 30 si no es un número. El límite del micrófono
    (`PendientesCj:Pregunta:VozPorMinuto`, paso 3, 2026-12-23) ya usa 6 si no es un número, pero con 0 o un negativo cada pregunta hablada daría también un 500
    (sin probar; falla cerrado, porque no llega a llamar a Mistral: lectura del DPO, 16.5).
  - **Entrar o salir de ResidApp con la página abierta.** El token anti-CSRF va ligado a la identidad, y la página pide entonces volver a cargarla, pero solo se ha
    probado borrando la cookie del token. Comprobarlo en Azure dev con una cuenta de prueba.
- **Con la base de datos caída, quien tiene la sesión abierta recibe en cualquier pantalla un error 500 sin la página de ResidApp, también en la de error (2026-12-22; importancia baja):** cada
  petición con sesión la comprueba en la base (`SessionCookieEvents.ValidatePrincipal`, que llama a `SqlSessionStore.FindAsync`) antes de llegar a la pantalla, sin atrapar el fallo. La página de
  error (`/Home/Error`, la de `UseExceptionHandler` fuera de Development) vuelve a pasar por esa comprobación y falla igual, así que en lugar de «No se ha podido cargar… Vuelve a intentarlo.» se ve
  el error del navegador. Comprobado con una prueba temporal (una base local propia puesta OFFLINE con Plataforma dentro, en entorno Staging): la primera petición tardó unos 10 s en fallar y las
  siguientes fallaron al momento; `/healthz` siguió en «ok», como se decidió, y al volver la base todo funcionó. Que en Azure llegue como un 500 vacío se deduce de cómo trabaja ASP.NET Core; allí
  no se ha comprobado. Solo pasa con la base fuera de servicio (la de Azure dev no tiene pausa automática), y ya avisan las alertas de 5xx y de conexiones fallidas de SQL. Por eso «Operación
  técnica» no puede enseñar R6 con la base caída: no se abre ninguna pantalla. Propuesta: una página de error que no necesite la base (por ejemplo, un HTML fijo para cuando falla el propio
  manejador de errores), que diga que ResidApp no está disponible y que se vuelva a intentar en unos minutos.
- **R4 explica un tiempo de espera agotado con el texto genérico (2026-12-22; importancia baja):** desde el PR #737, una cancelación que no viene del apagado deja la vuelta en «Error» con el
  tipo `TaskCanceledException`. En la práctica solo pasa en los avisos de CJ, cuando el correo de Azure no responde a tiempo: los avisos de citas atrapan su propio tiempo agotado y las demás
  tareas con latido solo usan la base. R4 lo explica con el texto de un tipo desconocido («Busca ese tipo de error en el registro técnico de la Web App, a la hora de la última vuelta.»,
  `OperationRules.Explanation` en `PlataformaOperacionModels.cs`), pero el registro técnico solo anota el tipo, sin la causa. Propuesta: darle el mismo texto que a `TimeoutException` («Se agotó
  el tiempo de espera: mira en el panel de Azure si la base de datos o el correo van lentos.»), con su prueba, y preguntar a `doc-usuario-residapp` si la Guía o el Manual citan los textos de R4.
- **Dos envíos a la vez de la misma baja o de la misma reactivación (2026-12-22; sin reproducir; Orlando lo deja para un bloque aparte):** como pasaba con «Suspender» hasta el 2026-12-22, el reenvío de la misma operación se comprueba antes de bloquear la ficha
  (`SqlResidentStatusRepository.DischargeAsync`). Si el segundo envío pasa esa comprobación antes de que se guarde el primero, encuentra al residente ya de baja y dice «El estado del residente ha
  cambiado mientras preparabas la baja. Revisa su ficha.» aunque la baja se guardó bien y una sola vez. Aquí no basta con mover la comprobación, como en la suspensión: el bloqueo exige que el residente
  esté activo. Lo mismo en `ReactivateAsync`: el segundo encuentra al residente ya activo y dice «Esa plaza ya está ocupada, o el estado del residente ha cambiado. Revisa la lista de
  bajas.», y ahí el bloqueo exige que esté de baja. El aviso de baja no lo tiene: si ya hay uno vigente, el segundo envío termina sin error. Propuesta: bloquear la ficha leyendo su
  estado, mirar si es un reenvío y solo después exigir el estado (activo para la baja, de baja para la reactivación), con una prueba para cada una como
  `CierreAlSuspenderTests.DosEnviosALaVezDeLaMismaSuspension_DanLosDosElMismoResultado_YSuspendeUnaVez`.
- **El Manual se sale por la derecha en el móvil (2026-12-21):** a 375 px, 132 px. Lo causan dos etiquetas largas que no parten línea, «Perfil: Administración (o Enfermería con permiso…)» y
  «Perfil: Administración, Enfermería y Medicina (y una vista reducida del Auxiliar)» (`Views/Home/Manual.cshtml`, secciones `residentes-administracion` y `citas-externas`). Propuesta: dejar que
  partan línea (`text-wrap`).
- **«Citas con la familia» se sale 34 px por la derecha en un móvil de 320 px (2026-12-21; importancia baja):** a 375 px cabe. Lo causa el rótulo oculto «Acciones» (`visually-hidden`) de la tabla de
  franjas: al ir en posición absoluta, se escapa del desplazamiento propio de la tabla. Propuesta: `position: relative` en `.table-responsive`, que lo evita en todas las tablas.
- **El Manual dice que CJ confirmará valores que ya confirmó (2026-12-21):** los dos párrafos «Valores sin validar» (Asistencia y Regreso a casa) son anteriores a sus respuestas del 2026-12-19. De la
  asistencia solo falta la cifra de 80 letras de la nota (ADR 0019, «Valores propuestos y su confirmación por CJ»). Propuesta: reescribirlos, quizá sin nombrar a CJ.
- **«Regreso a casa» borra un nombre sin avisar de las copias de seguridad (2026-12-21):** «Corregir asistencia» ya dice que el nombre sigue en ellas hasta que caducan; `Views/Regreso/Persona.cshtml`,
  que también borra nombres, no. Propuesta: la misma frase en las dos.
- **Un evento escalado se queda atascado si después se retira la única cuenta de Medicina que tenía al residente (2026-12-20):** desde el PR #697 no se ofrece escalar sin ninguna
  cuenta activa de Medicina que tenga al residente, pero lo ya escalado no se mira: solo Medicina saca un evento de «Escalado a Medicina» (`TR_ea_transition_guard`), así que si se
  suspende esa cuenta, se revoca su perfil o se le quita la unidad o el residente, el evento queda abierto y vencido. Propuesta, sin decidir: avisar a quien retira la cuenta, el
  perfil o el ámbito si deja eventos escalados sin nadie que los recoja (Orlando, 2026-12-20: apuntarlo, sin construir).
- **Tras pasar de una unidad de Centro de Día a otra, la anterior todavía puede anular o acortar una ausencia que ya no ve (2026-12-21; importancia baja):** ninguna pantalla se lo ofrece,
  pero el servidor lo acepta con el identificador de la ausencia, y la auditoría anota la primera unidad en la que estuvo (`SqlAttendanceRepository.ChangeAbsenceAsync`, que admite
  cualquier unidad de día por la que haya pasado la persona). El ADR 0020, punto 14, lo quiere así para quien pasa a la Residencia; entre dos unidades de día no dice nada. Propuesta, sin
  decidir: si la persona está ahora en una unidad de Centro de Día, exigir esa.
- **Dos pruebas de concurrencia fallan de vez en cuando (2026-12-20):** `ListasGrandesTests.CuentasConVariosCentros_ConMasDe2100_SeLeenTodasConSusPerfiles` falló en local 4 de
  15 veces al pasar seguido el grupo `Categoria=Concurrencia` sobre la misma base. No se capturó el error: al repetirlo guardando un TRX, pasó las cinco veces. **2026-12-21:** falló otra vez con el grupo completo (1 de 2) y pasó las 6 veces
  que se ejecutó sola. **Ese mismo día se capturó el error,** en una pasada completa sin separar el grupo y con otra sesión pasando la suya a la vez: se agotan los 30 s
  al sembrar las 2.150 cuentas de una en una (línea 224), antes de llegar a la consulta que se prueba; el grupo aparte pasó.
  `TipoServicioCentroTests.Con_la_correccion_parada_antes_de_cambiar_la_lista_un_alta_de_residente_no_se_cuela` falló una vez en la CI (el alta terminó antes de 1,5 s) y pasó al
  relanzarla, y en local pasó las 15 veces. Ninguna toca lo cambiado en el PR #697. Si vuelven a salir, relanzar y guardar el mensaje de error antes de proponer un arreglo.
  **2026-12-23:** la de `ListasGrandesTests` volvió a agotar los 30 s en la línea 224, en una pasada completa sin separar el grupo; el grupo aparte, como en el CI, pasó entero.
  **2026-12-26:** falló una vez otra de la misma clase, `Comunicados_ConMasDe2100_SeLeenTodosConSuCorreccionYSuRetirada`, a los 47 s de empezar la integración y con las funcionales a la vez. No se guardó el motivo; pasó
  repetida sola y en las tres pasadas completas siguientes (dos en local y la de la CI). Para no perderlo otra vez: `--logger "trx;LogFileName=…"`.
- **Tras un error del servidor en «Cerrar» o «Cerrar por baja», el foco se queda en la página (2026-12-20):** si el navegador no detecta el fallo (por ejemplo, preparar la
  comunicación sin elegir el tipo), la pantalla vuelve con el resumen «Revisa los datos…» arriba, sin el foco en él ni un error junto al campo que falta. Pasa igual en el cierre
  normal de Enfermería y de Medicina. WCAG 2.2 AA pide que el error se anuncie: llevar el foco al resumen, como en los avisos con `data-foco-aviso`.
- **El detalle de un episodio cerrado sin valoración dice «Sin borrador guardado todavía» (2026-12-20):** en Enfermería y en Medicina, si se empezó la valoración y no se guardó nada,
  la tarjeta de la valoración sigue diciendo «todavía» (`DetalleCambio.cshtml` y `Escalado.cshtml`) con el episodio ya cerrado (por baja o por fallecimiento). El cierre por baja ya explica que la valoración «se quedó tal como
  estaba, sin terminar»; quitar «todavía» cuando el episodio está cerrado.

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
  - Tras un fallecimiento, las indicaciones salen de las listas de Enfermería y Medicina desde el 2026-12-17 (CJ, pregunta 4.1) y quedan en el episodio con el estado que
    tenían. Una lista abierta desde antes de la baja todavía deja confirmar la lectura o registrar el resultado, y se guarda:
    CJ lo quiere así (2026-12-19). Igual, desde el 2026-12-21, con una lista abierta desde antes de cerrar tras derivar a Urgencias.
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
- **Activar dos veces a la vez el mismo módulo de un centro deja dos altas seguidas (2026-12-15):** el código y `TR_mc_valid` admiten un alta sobre otra (por ejemplo, una renovación) y la pantalla no manda qué versión se vio.
  Sin efecto en el acceso; solo una fila de más en el historial.
- **Prueba intermitente de citas externas (2026-12-11):** `CitasExternasFamiliaActuaTests.QuienTomaMientrasOtraPersonaSuelta_NoDejaDosDuenos_…` falló una vez en la suite completa en local: la lectura de
  después (`SeenAsync`, línea 513) devolvió «No se ha podido completar la operación.» y la prueba tardó 47 s. Su clase sola pasó tres veces (24 de 24) y la siguiente pasada completa, también. No consta el error de SQL.
- **Qué cuentas entran en «Cuentas de varios centros» de Plataforma, sin escribir (2026-12-15, `qa-revisor-residapp`, por lectura):** la lista cuenta cualquier perfil activo, también el de Familiar y el de Plataforma, y el
  panel de servicio solo los de personal; el ADR 0007 (I2b) dice «solo perfiles de personal». Sin comprobar si una cuenta de familia puede tener perfil en dos centros. Falta además la prueba funcional de
  `/Plataforma/Cuentas` con la lectura fallando.
- **Consultas que tardan en prepararse, no en ejecutarse (2026-12-15):** la primera vez tras reiniciar la base o perder el plan guardado. En la suite completa en local alguna pasa de 30 s y falla una prueba suelta. El Inicio de
  Administración y «requiere atención» ya están partidos (ver `lecciones-tecnicas.md`), y las citas externas de la familia, resueltas. Queda la asistencia del Centro de Día, 4,1 s en Azure dev (una sola muestra del
  Almacén de consultas). Azure dev es Basic (5 DTU) y alarga unas 12 veces el trabajo de procesador; el ADR 0014 descarta ese nivel para producción. El 2026-12-26 volvió a verse allí: la primera línea temporal de
  Dirección tras los despliegues del #790 (script `0145`) y del #793, unos 30 s (las 60 consultas de ese recorrido suman 15 s de preparación y 0,5 s de ejecución; el servidor web, además, al 97-99 % de procesador), y el
  Inicio de Administración tras el del #795, 20,9 s. Tras un despliegue solo de documentación, la línea temporal tardó 2,4 s, y diez minutos después, 0,8 s: la preparación aguanta mientras no cambien la consulta o sus tablas ni se reinicie la
  base (ese día arrancó a las 18:37). Orlando decidió avisarlo en la guía del juego «demo» (abrir antes las pantallas) y no tocar nada más.
  - **Medido en dev el 2026-12-27, con la base recién cambiada de nivel (nada preparado) y una sola medida por nivel.** Primera apertura en Basic y en S1: Enfermería, 18,5 y 8,9 s; Inicio de Administración, 13,6 y 5,6; línea
    temporal de Dirección, 10,2 y 4,8; Panel de gestión, 7,4 y 5,5; Medicina, 5,1 y 2,1. La segunda vez, ninguna de las 21 pantallas pasó de 1,4 s en ningún nivel. S1 no se añadió a la guía del juego «demo»: abrir antes las
    pantallas consigue más, y la vuelta sola a Basic (`sql-dev-nivel.yml`) puede caer en plena demostración (23 de 54 días salió entre las 9 y las 20 h).
  - **Enfermería no tiene una consulta culpable.** `EnfermeriaController.Index` hace 12 lecturas seguidas, con 11 consultas distintas: todas repiten la regla del ámbito y casi todas leen de 10 a 21 tablas con seguridad por filas,
    que es lo que más cuesta preparar. Cada una se ejecuta en menos de 0,1 s; prepararlas todas cuesta unos 17 s en Basic y 2,9 s de procesador en el equipo de Orlando (`CompileCPU`). En producción cabe esperar unos 3 s, solo la
    primera vez tras cambiar esas consultas o sus tablas o reiniciarse la base (es un cálculo, no una medida). Orlando decidió el 2026-12-27 dejarlo así. Si molestara, el camino es el del Inicio de Administración: leer una sola vez
    qué residentes ve el perfil y que las demás partan de ahí, con menos tablas protegidas cada una (allí bajó de 15 a 3,4 s).
- **Citas externas: las pantallas del personal y los botones de la familia aún recorren todos los familiares (2026-12-15).** La ficha y la lista de citas del personal, y los botones de la familia («Me encargo yo», «Ya no puedo» y
  «No puedo»), llaman a `fn_citas_externas_encargos_vigentes` sin dar el vínculo: unos 300–340 ms con 23.000 familiares en la base. La lista y la ficha que lee la familia ya no
  (`docs/tareas/alta-prioridad/citas-externas-familia-rendimiento.md` explica la causa, lo que sirve y lo descartado).
- **Las listas con `OPENJSON` pueden volverse lentas según qué centro las estrene (2026-12-15):** en unas 20 consultas (`SqlIdList`), si el plan se calcula para un centro vacío, el siguiente con muchas filas vuelve a abrir
  el JSON por cada una. Medido en las correcciones de comunicados (`SqlFamilyCommunicationPublication.ListAsync`): 12 s con 2.150, frente a 0,1 s. Corregido solo en
  `SqlPlatformCenterDirectory.ListMultiCenterAccountsAsync` (ver `lecciones-tecnicas.md`). Conviene un arreglo común.
- **Panel de Plataforma, cuentas (2026-12-15):** `SqlPlatformDashboard.ReadAccountsAsync` gastó hasta 8,5 s de procesador con unas 2.100 cuentas de personal en la suite completa y llegó a 29 s. Sin localizar la parte lenta.
- **La CI tendrá la mitad de memoria y de procesadores cuando el repositorio sea privado (2026-12-25; mirarlo antes de privatizar):** los equipos Linux de GitHub pasan de 4 procesadores y 16 GB en un
  repositorio público a 2 y 8 GB en uno privado (su tabla pública, para `ubuntu-26.04`). Ahí trabajan a la vez SQL Server y los tres proyectos de pruebas. En local, solo las funcionales llegaban a 8,8 GB;
  desde ese día se quedan en 3,4 (`lecciones-tecnicas.md`), pero en la CI no está medido. También tardará más, y los minutos estimados en el ADR 0014 pueden quedarse cortos. Propuesta: medir memoria y
  duración en una pasada de la CI antes de privatizar y, si no cabe, limitar la memoria de SQL Server en el contenedor o lanzar los proyectos uno detrás de otro.
- **Primera carga lenta en Azure dev (medido el 2026-12-16; se deja así):** preparar las consultas del Inicio de Enfermería (`SqlChangeInboxDirectory`) suma 10,1 s la primera vez y 0,18 s las siguientes; lo preparado dura días. En local,
  entre el 70 y el 85 % de ese coste es la seguridad por filas, que no se toca. Dividir cada consulta en dos pasos ahorraría un 15 % en el detalle del episodio y un 35 % en el Inicio (estimado con el tiempo de preparación): no compensa.
  La ocupación de Administración bajó de 8,8 a 5,0 s con el #658; con un centro de 6 residentes, las cargas siguientes tardan lo mismo que antes. Sin medir allí un perfil restringido a algunos residentes.
- **Prueba intermitente de la auditoría por centro (2026-12-15):** `RlsCentroTests.La_auditoria_solo_se_ve_la_del_centro_del_ambito` falló una vez en local con un interbloqueo (error 1205): su recuento recorre
  `eventos_auditoria` entera (busca por `accion_codigo`, sin índice) mientras otra prueba escribía en ella. Sola pasa (3 de 3). Es una consulta solo de la prueba.
- **Prueba intermitente del panel de Administración (2026-12-16):** `AdministracionPanelTests.LoPasado_CuentaAQuienEstabaEntonces_TambienEnUnaUnidadHoyInactiva_YUnTrasladoNoEsAltaNiBaja` falló una vez sin guardar el mensaje; repetida
  después, agotó el tiempo en `ReadOccupancyAsync`, como otras al arrancar la suite en local cuando faltaba memoria (`lecciones-tecnicas.md`, SQL Server local). En la pasada de integración del 2026-12-25 no falló.
- **Prueba intermitente del cambio de correo de un familiar (2026-12-17):** `CambioCorreoFamiliaTests.SinCambioDeAcceso_NiCierraNiAvisa` (caso `perfil-revocado`) falló una vez en local con un interbloqueo (error 1205) en un `UPDATE` de
  la propia prueba sobre `ambitos_perfil`. No se ha repetido en las pasadas completas posteriores. No se examinó la causa.
- **Indicaciones de un fallecido, detalle del episodio (2026-12-17, `qa-revisor-residapp`, por lectura):** la frase que explica que ya no salen en las listas solo aparece si quedó algo sin cumplir; si todo está «No realizada», la incidencia
  sale de la lista de Medicina sin esa frase. Y las sin cumplir siguen con la marca «Vencida» dentro del episodio. Se deja así salvo que CJ diga otra cosa. Desde el 2026-12-21 pasa lo mismo en un episodio cerrado tras derivar a Urgencias.
- **Borrador del basal sin el permiso que toca (2026-12-18, por lectura):** sin el permiso que toca, con un borrador propio ya empezado, la pantalla dice «Para crear (o
  reevaluar) el basal hace falta el permiso…» aunque el borrador siga abierto y bloquee a los demás (`qa-revisor-residapp`; coherente con lo decidido). Lo demás de «Motivo y permiso del basal» está hecho
  (`pendientes-enfermeria.md`). Lo de crear el borrador con la pantalla abierta de antes se corrigió con «Aportar a un borrador ajeno» (2026-12-18). Desde el script `0138` (D1-P05),
  quien puede aportar puede cancelar ese borrador, porque desde esa cuenta ya no se puede firmar.
- **Aportaciones al borrador del basal fuera de la trazabilidad de Dirección (2026-12-18):** quedan en la auditoría (`BASELINE_DRAFT_CONTRIBUTE`, sin contenido), no en la trazabilidad clínica que ve Dirección,
  porque esta enseña nombres y el nombre de quien aporta solo debe verlo quien creó el borrador (`dpo-residapp`). El plazo de conservación de esas filas está sin decidir
  (`docs/privacidad/antes-de-datos-reales.md`, apartado 23).
- **Cancelar un borrador del basal sin quien lo creó: el botón sin `btn-lg` (2026-12-19, Orlando: se deja).** «Cancelar borrador» de `Views/EnfermeriaBasal/Draft.cshtml` es de tamaño normal, como unos 140 botones
  de acciones secundarias; el tema ya les da 48 px en pantalla táctil (`wwwroot/css/residapp-theme.css`). Si algún día se cambia, que sea para todas esas acciones a la vez. Lo demás que quedaba de esa
  revisión (las tres pruebas, el mensaje del motivo largo, el foco en el aviso, los criterios de aceptación y la frase del resumen de la guía 3 de CJ) se hizo el 2026-12-19.
- **Prueba intermitente de ubicación pendiente (2026-12-10):** `TipoServicioCentroTests.Un_residente_sin_habitacion_solo_tiene_la_ubicacion_pendiente_en_una_residencia` falló una vez con un interbloqueo (error 1205) en la suite completa con base recién creada; la clase entera pasa al repetirla (52 de 52). No se examinó la causa.
- **Prueba intermitente de Plataforma (2026-12-10):** `ResidentsFlowTests.PlataformaEInvitacionIlegibles_VencimientosCentroYAcceso_NoDesaparecen_…` falló una vez en la suite completa en local (base temporal con muchos centros, los tres proyectos a la vez); pasó dos veces sola y en las funcionales completas. Otra pasada de las funcionales falló en otra comprobación de Plataforma (no apareció «Nuevo centro») y la siguiente pasó entera. La base acumulaba 27 834 centros: causa probable, sin examinar.
- **Dos pruebas intermitentes con muchas altas a la vez (2026-12-20):** en la suite completa en local (los tres proyectos a la vez, base temporal con 5.587 centros de tres pasadas) fallaron, tras unos 30 s cada una, `TipoServicioCentroTests.Varias_altas_de_centros_distintos_a_la_vez_dejan_a_cada_uno_con_su_servicio` («No se ha podido completar la operación.» al dar de alta uno de los ocho centros) y `ServiciosYUnidadesPaginasTests.Con_la_lectura_de_la_correccion_de_una_unidad_fallando_no_se_ofrece_ninguna_correccion` (un 302 al abrir una página). Sus clases solas pasaron enteras (55/55 y 44/44). Causa probable, la misma que la del aviso de Plataforma de arriba; no se examinó.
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
- **Calidad e Indicadores de Dirección con un centro grande: acelerados, queda margen (2026-12-11):** medido en local (un solo usuario, compilación Release, filtro por centro activo; en Azure dev solo con los pocos datos de Los Almendros, el 2026-12-20: unos 3 s la primera apertura tras arrancar el servidor y menos de 0,3 s después, también con un año; **con un centro grande, sin medir en Azure**) con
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
- **Zonas lejanas: lo que queda como está (2026-11-22).** Con zonas a 4–6 h de UTC siguen usando el día UTC, a propósito o por ser el lado seguro: `RetainUntil` de una baja (día UTC de la baja + 15 años, script `0086`: sale un día más largo, nunca más corto), el tope de año de las fichas de antecedentes (`0096`, `0097`) y la vigencia de los contratos de módulos, que es hora de Madrid por decisión de Orlando (2026-11-16): con UTC-5 un contrato «hasta el día 30» vence a las 18:00 locales del 29. Ver `docs/producto/zonas-horarias-por-centro-estudio.md`, apartado 3.8.
- **Comunicados que la familia no ve, de personas de baja o suspendidas (2026-12-10, revisado leyendo el código):** que la familia no vea a esas personas está pedido así
  (`docs/historias-usuarios/portal-familiar.md`). Queda:
  - **De baja:** el evento que quedó abierto se puede cerrar con «Preparar comunicado»; ninguna pantalla de Enfermería ni de Medicina marca la baja, y «Comunicados» de
    Administración y Dirección lo da por publicado a su hora, sin marca. CJ ya contestó el 2026-12-08 que una baja sin fallecimiento no se dé con cosas abiertas (aviso
    «Dos etiquetas en rojo y bajas…», más arriba): al construirlo deja de pasar en las bajas nuevas. No hay que volver a preguntárselo.
  - **Suspendida por ingreso:** desde el 2026-12-17 Administración ya no puede suspender con una derivación sin terminar (CJ, pregunta 3.1). Quien ya estuviera suspendido así
    sigue sin poder firmar el informe, anotar la llamada ni cerrar hasta que se reanude. Queda que la actualización relevante de la derivación
    (`docs/flujos-clinicos/derivacion-urgencias.md`) preparada antes de suspender queda oculta hasta reanudar, y la llamada basta con intentarla (deducido del código).
    CJ contestó el 2026-12-17 que la familia pueda leerla durante una semana; sin construir, faltan detalles (`docs/pendientes-cj/aclaraciones-bajas-y-basal-cj.html`, tema 3). CJ ya había decidido que al suspender se corta el acceso y que la derivación se avisa por
    teléfono (preguntas 1.3 y 2.1 del portal): no volver a preguntarlo. **Pero el 2026-12-19, por su cuenta, en el comentario de la 3.1 de `aclaraciones-bajas-y-basal-cj`,
    CJ dice que un ingreso no debe cortar el acceso de la familia; y en la 3.2 pide poder publicar antes de la hora si no se consigue hablar con ella.** Lo primero lo decidió
    Orlando el 2026-12-19: la familia lee lo ya publicado durante el ingreso, con un tope de días (`docs/privacidad/acceso-familia-durante-ingreso-lectura-dpo.md`); sin construir.
    Lo segundo, decidido por Orlando el 2026-12-20: basta «Publicar ahora» de Administración y Dirección, más una ayuda en el formulario de cierre
    (`pendientes-enfermeria.md`, «Respuestas de CJ del 2026-12-19»). Y los demás episodios abiertos se cerrarán solos al suspender por ingreso (opción C), sin construir.
