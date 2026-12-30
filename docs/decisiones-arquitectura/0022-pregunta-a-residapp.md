# ADR 0022 — «Pregunta a ResidApp»: preguntar a la aplicación, también por voz, con respuestas sin IA

Estado: **aceptada** (2026-12-22, decisión de Orlando; propuesta el mismo día). Recoge las decisiones que Orlando tomó ese día, de una en una (las de la propuesta y las de este ADR), y las condiciones obligatorias de la lectura de privacidad. Aceptarla autoriza a construir la etapa 1 en el orden de «Consecuencias», pero no enciende nada: el micrófono no se enciende hasta cumplir todas las condiciones del apartado «Condiciones para encender el micrófono», y el 2026-12-24 Orlando lo encendió en Azure dev (ese apartado lo cuenta). **Construido:** los pasos 1, 2 y 3. El 1, la IA en su proyecto propio (`src/ResidApp.IA`), con la prueba `AislamientoIaTests`, que vigila quién usa la IA. El 2, la página sin micrófono (la vista `src/ResidApp.Web/Views/PreguntaResidApp/Index.cshtml`, servida en `/pendientes-cj/pregunta` detrás de la clave), con el buscador, el catálogo y la voz que contesta; el guardado y las preguntas que leen el avance de CJ están construidos, pero detrás de dos interruptores apagados (apartado «Condiciones para encender el guardado y el avance»). El 3 (2026-12-23), el micrófono, detrás de su propio interruptor, apagado: su cliente de Mistral (`PreguntaVoz`), su clave (`IA__Pregunta__ApiKey`) y la dirección europea fija en el código (apartados 2 y 8). No se guarda nada: la excepción a «Ni el audio ni la transcripción se guardan» del 0011 no se usa hasta encender el guardado. Siguen abiertas las decisiones de «Asuntos abiertos» (no el responsable, su registro de actividades ni su contacto, que se decidieron el 2026-12-23; del contacto solo falta poner la dirección en el ajuste al encender), y la lectura de privacidad que recoge es un borrador que todavía no ha validado una persona (su apartado 11.8). **Ampliado (2026-12-30) por el [ADR 0025](0025-interfaz-operativa-con-voz.md)**, preguntar hablando y consultar datos para Auxiliar y Enfermería, sin construir: allí se contesta sin revisar antes la transcripción. Esta página no cambia.

- **Cambiado por el [ADR 0023](0023-pregunta-a-residapp-con-ia.md) (2026-12-24):** una IA contesta las preguntas sobre el funcionamiento de la aplicación. Cambian los apartados 1, 2 y 12. Donde este ADR dice que la página contesta sin IA, vale mientras el interruptor de esa IA (`PendientesCj__Pregunta__RespuestasIa`) esté apagado; el catálogo sobre los documentos de CJ contesta siempre sin IA.
- **Propuesta de producto:** [preguntar-a-residapp-propuesta.md](../producto/preguntar-a-residapp-propuesta.md). Explica para qué sirve, por etapas y con ejemplos.
- **Lectura de protección de datos** que este ADR recoge: [preguntar-a-residapp-lectura-dpo.md](../privacidad/preguntar-a-residapp-lectura-dpo.md), apartados 1 a 11; del 12 al 14 leen los pasos 1 y 2 de la construcción, el 15, el diseño del paso 3, y el 16, su código. Es un borrador del agente `dpo-residapp`, sin validar: lo valida una persona antes de usarlo con datos reales.
- **Amplía el [ADR 0011](0011-arquitectura-ia.md)** (arquitectura de la IA).

Etiquetas:

- **[Hecho]:** verificado en el repositorio.
- **[Decidido]:** lo fijó Orlando.
- **[Condición]:** lo pide la lectura de privacidad como obligatorio.
- **[A verificar]:** no comprobado.

## Contexto

- **Qué pidió Orlando (2026-12-22).** Una página en «Documentos de CJ» (`/pendientes-cj`) donde CJ y Orlando pregunten a ResidApp, hablando o escribiendo:
  - cómo funciona la aplicación;
  - en qué punto están los documentos de CJ.

  La aplicación contesta también con voz. Es, además, la antesala de la voz en la aplicación. Después vendría Plataforma, dentro de la aplicación.
- **Qué dice hoy el ADR 0011:**
  - «Lo que no recoja este ADR no está aprobado» (línea 23);
  - el único caso de uso aprobado es el dictado del ADR 0009;
  - «Ni el audio ni la transcripción se guardan», y cada uso «se audita sin datos» (líneas 36-37);
  - la IA se separará en un proyecto propio «si llega un segundo caso de uso» (líneas 74-75).

  Para abrir una puerta pide, en este orden: un caso de uso, el visto bueno de CJ si toca lo clínico, el contrato y la evaluación de impacto del proveedor, y un ADR nuevo.
- **Documentos de CJ** se protege con una clave compartida, que es «un freno para la fase de desarrollo, no autenticación real» (`docs/pendientes-cj/README.md`, «La clave»). No va a producción (ADR 0014) **[Hecho]**.

## Decisión

### 1. Dos motores que contestan sin IA [Decidido]

- **Documentación.** Un buscador por palabras sobre las fichas de la Guía por perfil (`src/ResidApp.Web/Guia/*.json`), más una lista de equivalencias sin IA («médico» → Medicina). En Documentos de CJ enseña las fichas completas.
- **Datos.** Un catálogo cerrado de preguntas. Cada una tiene su plantilla, que es una frase fija con huecos, versionada en git. Usa la misma consulta, el mismo servicio y los mismos permisos que la pantalla de la que sale, así que no abre ningún acceso nuevo.
  - **No admite datos libres dentro de la pregunta**, como nombres de centros, de personas o de residentes. Añadirlos es un cambio de este ADR.
  - Cada pregunta lleva su prueba funcional con la lectura fallando.
  - **Documentos de CJ:**
    - para CJ, «¿Qué me queda por contestar?» y «¿Dónde hay notas de ingeniería?»;
    - para Orlando, «¿Qué ha contestado CJ?»: solo el documento, «N de M» y la fecha del último cambio. Sin hora, duración, frecuencia ni evolución, y **no sirve para evaluar a CJ**.
  - **Plataforma (etapa 2):** «¿Qué requiere atención?» y «¿Cómo van los accesos?».
  - La etiqueta «Soy CJ» o «Soy Orlando» la elige cualquiera que tenga la clave. Por eso ninguna respuesta del catálogo de Documentos de CJ puede ser más sensible que lo que ya cuenta el aviso por correo a Orlando **[Condición]**.
  - Por lo mismo, «¿Qué me queda por contestar?» también enseña el avance de CJ a quien entre como «Soy Orlando». Las dos preguntas que leen las respuestas de CJ dependen de un mismo interruptor, apagado mientras CJ no lo acepte por escrito [Decidido, 2026-12-22, tras la lectura del paso 2]. Apagado, ninguna lee nada y las dos dicen que esperan su aceptación. «¿Dónde hay notas de ingeniería?» solo lee las notas, que son públicas, y funciona siempre.
- **Ninguna ficha ni ninguna respuesta de datos va a Mistral** **[Condición]**. *(Cambiado por el ADR 0023: las fichas y los apartados de su lista sí van; las respuestas de datos, no.)* Una prueba vigila que ni el buscador ni el motor de datos usen la IA: solo el punto de entrada de la voz la usa, con su propio cliente de transcripción (apartado 2).
- **No da consejo clínico** ni dice un valor clínico que no esté en una ficha: dice dónde se fija. Esto es también lo que la mantiene lejos de ser un producto sanitario.

### 2. Segundo caso de uso de IA: pasar a texto las preguntas habladas [Decidido]

- **Amplía el 0011** con el caso «transcribir preguntas habladas, sin datos de residentes»:
  - con Voxtral, el modelo de Mistral que pasa la voz a texto, con su nombre fijo y de una lista cerrada (`IA:Pregunta:Modelo`; hoy solo `voxtral-mini-2602`) [Decidido, 2026-12-23]. Es la versión estable: `voxtral-mini-transcribe-3` y la 3.1 son de vista previa («Public Preview»), y la retención cero de Mistral no cubre esos modelos (lectura, 15.7). Mistral la marca en desuso el 2027-02-28 en la dirección europea y la retira el 2027-04-30: **hay que cambiarla antes del 2027-02-28**, por un modelo que cumpla las cuatro condiciones del 15.7, y volver a leer este ADR. *2026-12-23:* la 2602 cumple tres (no es de vista previa, la ofrece la dirección europea y su nombre no se mueve); la cuarta, que la cubra la retención cero, depende de la respuesta de Mistral (condición 4 para encender);
  - con su **propio cliente** (`PreguntaVoz`, en `src/ResidApp.IA`), sus ajustes (`IA:Pregunta`), su clave y la dirección europea fija en el código [Decidido, 2026-12-23]. No usa el puerto `ISpeechTranscriber` ni el adaptador del dictado (`MistralClient`), ni sus ajustes: así no puede heredar por descuido su clave o su dirección, que en desarrollo es la general (lectura, 15.1 y 15.2). Solo comparten el código que envía y registra (`MistralEnvio`). `AislamientoIaTests` lo vigila.
- **Al principio, solo en Documentos de CJ,** para CJ y Orlando. **No autoriza** *(los dos primeros puntos los autoriza después el ADR 0023, solo para esta página)*:
  - la salida estructurada (`IStructuredGenerator`) ni Mistral Small para esta página;
  - mandar a Mistral el texto de las fichas;
  - la voz de Plataforma (decisión 13 de la propuesta, abierta). Necesitaría un ADR y una lectura nuevos, y nombrar a Mistral en el anexo de subencargados de los centros.
- **Cómo se cumple lo que el 0011 pide para abrir una puerta:**
  1. **Caso de uso:** preguntar hablando, con el mismo tipo de modelo que el dictado (Voxtral en el servidor, como eligió el ADR 0009 para los datos de salud), pero por un camino propio: su cliente, su clave y la dirección europea. Así se prueba la voz que usaría la aplicación, no el mismo camino (lectura, 15.2).
  2. **CJ:** no toca datos ni decisiones clínicas. Aun así, su aceptación por escrito es condición de encendido.
  3. **Contrato y evaluación de impacto:** el anexo de tratamiento de datos de Mistral, con Orlando como responsable. No hace falta una evaluación de impacto propia (lectura, 11.5), pero se deja escrito por qué en el registro de actividades.
  4. **ADR nuevo:** este.
- **La voz es un dato personal de quien habla** **[Condición]**. Se trata solo para pasarla a texto. Está prohibido:
  - identificar o autenticar a nadie con ella;
  - crear una *huella de voz* (un patrón que reconoce a una persona);
  - separar a quien habla (*diarización*) o marcar qué dice cada uno.
- **El audio:**
  - se graba entre «Hablar» y «Parar y enviar»; «Descartar» lo suelta sin enviar nada [Decidido, 2026-12-23]. Si se oculta la página, también se descarta;
  - dura como mucho 60 segundos, que cuenta el navegador: al llegar, la grabación se para y pregunta «Enviar» o «Descartar». El servidor solo puede limitar el tamaño: 2 MiB, unos 60 segundos con holgura para un navegador que no respete la tasa baja que pide la página (Chrome mandó unos 15 KB por 5 segundos). Un tope de tamaño no es un tope de duración: a la tasa que pide la página, 2 MiB son unos 8,7 minutos, y quien llame sin la página puede mandar un audio aún más largo con menos tasa. El freno real del gasto es el tope de 10 € al mes del espacio de trabajo (apartado 8; lectura, 16.4) **[Comprobado por Orlando el 2026-12-27 en Safari de un iPhone: un minuto entero se envía y se transcribe. A verificar: qué formato graba y cuánto ocupa; si es `audio/mp4`, queda probado con Mistral; si no, falta probar ese]**;
  - en el navegador, solo existe en la memoria de la página hasta enviarlo o soltarlo: no va a ningún elemento `<audio>` ni a una dirección, y al parar, descartar o fallar se cortan las pistas del micrófono. Un fallo no deja reenviar: se vuelve a grabar [Hecho];
  - en el servidor, existe solo en memoria durante la petición: se lee del cuerpo, sin formularios ni búferes que pasen a un fichero temporal, y no se escribe en disco ni en ningún registro [Hecho; lo vigila `AislamientoIaTests`];
  - a Mistral solo van el modelo, el idioma y el audio, con su tipo de una lista cerrada (webm, ogg o mp4): nada de diarización, marcas de tiempo, voces de referencia ni contexto [Hecho; lo comprueba `PreguntaResidAppVozTests`];
  - el idioma lo fija el servidor (castellano), nunca quien pregunta.
- **La transcripción** se ve y se puede corregir o borrar antes de buscar. Se le aplican el límite de 600 caracteres y la comprobación de DNI o NIE, teléfonos, correos y números largos, como a lo escrito.
  - Se devuelve entera, sin recortar ni quitar nada: ya ha pasado por Mistral, y ocultarla no la retira de allí. Si es demasiado larga o parece llevar un dato que identifica, la página avisa: «Esto ya ha pasado por Mistral. Si era un dato real de una persona, bórralo del recuadro y avisa a [contacto]» (lectura, 15.6) [Hecho].
  - Un silencio da «No se ha entendido nada…», que no es un fallo.

### 3. Excepciones al ADR 0011 y proyecto propio

- **Se guarda el texto de la pregunta**, escrito o transcrito, solo si quien pregunta da su opinión y solo en esta página [Decidido]. Es una excepción expresa a «Ni el audio ni la transcripción se guardan» (0011, línea 37), limitada a este caso de uso. El audio no se guarda nunca.
- **Sin auditoría en la base** **[Condición]**. No se usa `eventos_auditoria`: es la trazabilidad clínica, con centro, cuenta y residente, y esta página no tiene ninguno de los tres. La pauta «cada uso se audita sin datos» (línea 36) se cumple con el contador diario y el registro técnico sin contenido (apartado 7).
- **La IA pasa a un proyecto propio** [Decidido], como prevé el 0011. Es el primer paso de la construcción de la etapa 1, en su propio PR, y no cambia lo que hace el dictado.

### 4. La voz que contesta [Decidido; Condición]

- **Solo una voz del propio aparato.** La página asigna siempre, de forma explícita, una voz con `localService === true` (la que el navegador marca como del aparato). Nunca deja la voz por defecto del navegador, que puede no ser local. Si no hay ninguna, no ofrece la lectura.
- **Límite de esa condición** [Corregido el 2026-12-30, decisión de Orlando]. En Chrome para Android la marca sale siempre a `true` y no demuestra nada (leído en el código de Chromium el 2026-12-25): el texto podría pasar por el fabricante de la voz. Aquí se acepta, porque las respuestas no llevan datos de residentes, y la página lo dice. **No vale como garantía para leer datos de salud** (`docs/privacidad/voz-operativa-lectura-dpo.md`, 5.2).
- **Documentos de CJ:**
  - si se preguntó hablando, la respuesta se lee sola y se puede parar;
  - si se escribió, se lee al pulsar «Escuchar»;
  - **la respuesta de «¿Qué ha contestado CJ?» solo se lee al pulsar «Escuchar»** [Decidido], porque habla de la actividad de una persona.
- **Plataforma:** solo al pulsar «Escuchar».
- **La voz dice lo mismo que la pantalla, o menos; nunca más.**

### 5. Lo que se guarda (solo en Documentos de CJ) [Decidido; Condición]

- **Cuándo y qué.** Solo al dar la opinión («Me ha servido» o «No me ha servido»):
  - la pregunta (el texto);
  - la etiqueta «Soy CJ» o «Soy Orlando», que no identifica a nadie;
  - los códigos de las fichas enseñadas o la pregunta del catálogo;
  - la opinión, el comentario si lo hay, y la fecha.

  Sin hora, sin la dirección de internet (IP), sin sesión y sin la respuesta.
- **Dónde.** En un fichero propio de la carpeta del servidor donde están las respuestas de CJ:
  - sin copia «anterior»: no se reutiliza el `File.Copy` de `RespuestasCjStore.cs:99`;
  - no sale por la API de respuestas ni por `tools/respuestas-cj.ps1`, salvo con una acción propia;
  - `RespuestasCjStore.IsValidName` no puede apuntarlo por descuido.
  - **Construido así [Hecho]:** un fichero por pregunta en la subcarpeta `pregunta-a-residapp`, llamado `AAAA-MM-DD_<cj|orlando>_<identificador>.json` (`PreguntasGuardadasStore`). El contenido no lleva la hora, y la fecha de modificación del fichero se pone a las 00:00. El sistema de ficheros puede conservar la hora real en otra marca que la aplicación no puede cambiar.
- **Borrar.**
  - «Quitar» y «Quitar todas», desde la primera versión, borran de verdad: una prueba comprueba que el texto no queda en ningún fichero de la carpeta.
  - **Borrado automático a los 6 meses**, con prueba. Todo se borra antes si se cierra el análisis de la etapa, y lo de CJ si termina su colaboración.
  - **Listar y quitar funcionan también con el guardado apagado** **[Condición]**, igual que el borrado automático (una tarea diaria, y además al guardar y al listar).
  - **Excepción a la regla de fallos de lectura** [Decidido, 2026-12-22]: si la lista de preguntas guardadas no se puede cargar, la página lo dice y deja igualmente «Quitar todas», con confirmación. Borrar no pone un dato en lugar de otro, y es lo que necesita quien retira su aceptación. Está explicada junto al código (`Index.cshtml`, `cargarGuardadas`).
- **La comprobación de datos que identifican.** Antes de guardar, el servidor repite la comprobación de DNI o NIE, teléfonos, correos y números largos. Si salta, no guarda y lo dice: «No se ha guardado nada».
  - No es una garantía y no se presenta como tal: no ve una edad, una fecha o una combinación de sucesos.
  - La acompañan el límite de 600 caracteres, el aviso fijo con ejemplos, «Lo he leído» la primera vez y «no lo uses con gente cerca ni en el hospital».
- **El rastro fuera del servidor, que «Quitar» no alcanza:**
  - la copia local de Orlando (`respuestas-cj-local\`): se borra al cerrar cada tanda de análisis y, como máximo, a los 30 días [Decidido];
  - la sesión de análisis con IA (Claude), que la lee y no copia ninguna pregunta al repositorio;
  - las copias de seguridad automáticas de Azure **[Hecho, comprobado el 2026-12-23]**: una cada hora, con toda la carpeta `/home` (también `/home/data`), guardadas 30 días en el mismo centro de datos; en el plan Basic no se pueden apagar. Lo borrado sigue en ellas hasta 30 días.

  Ninguna pregunta pasa al repositorio, a una incidencia o a una prueba sin que una persona la reescriba.
- **Quién puede leer el fichero:** CJ, Orlando, quien tenga la clave de Documentos de CJ y la sesión de análisis. Se le dice a CJ.
- **Plataforma no guarda nada:** ni preguntas, ni opiniones, ni audio.

### 6. La pregunta en tránsito [Condición]

- La pregunta y el audio viajan por `POST`, en el cuerpo, nunca en la dirección de la página. Los registros de peticiones de la Web App, si se encienden, guardan la dirección completa y la IP, y no se pueden filtrar (`registros-tecnicos-lectura-dpo.md:13`); hoy están apagados en desarrollo, en disco y en el diagnóstico **[Hecho, comprobado el 2026-12-23]**.
- Las respuestas llevan `Cache-Control: no-store`, que pide al navegador no guardarlas.
- El identificador de una pregunta guardada es aleatorio y lo genera el servidor.
- **Token anti-CSRF** [Decidido, 2026-12-22, tras cinco alertas de CodeQL `cs/web/missing-token-validation`]. La página es una vista del servidor, no un HTML estático, para llevar el token de ASP.NET Core. Los seis `POST` de la API (`preguntar`, `opinion`, `guardadas`, `quitar`, `quitar-todas` y, desde el paso 3, `voz`) lo validan, y el script lo manda en la cabecera `RequestVerificationToken`, además de la cabecera propia. Si el token ya no vale (la persona entró en ResidApp o se cerró su sesión tras abrir la página), el envío da 400 sin explicación y la página pide recargarla. La página recibe la política de contenido de la aplicación, con nonce. La petición `GET` de la página no cuenta para el límite por IP; las de la API, sí.
- **Sin copia en el navegador:** ni `localStorage`, ni `sessionStorage`, ni IndexedDB, ni service worker, y el campo con `autocomplete="off"`. Así no queda nada en el aparato que «Quitar» no alcance. Las únicas cookies son técnicas y de sesión, y las pone ya el acceso a Documentos de CJ (la de la clave y la del token anti-CSRF); ninguna lleva la pregunta ni la etiqueta, y están exentas de consentimiento (LSSI, art. 22.2, último párrafo).
- **El punto de entrada de la voz** (`POST /pendientes-cj/api/pregunta/voz`) **[Hecho]**:
  - solo admite `POST`. La cookie de la clave es `SameSite=Lax` (`PendientesCjAccess.cs:55`): el navegador no la manda en un `POST` que venga de otra página, así que esa petición no pasa;
  - además valida el token anti-CSRF y la cabecera propia;
  - con el micrófono apagado responde 404 antes de mirar el tipo, el tamaño o leer el audio, sin llamar a Mistral;
  - ningún `GET` gasta llamadas a Mistral.

### 7. Registros técnicos [Condición]

- **Se adopta la regla de `MistralClient`,** con un nombre de operación propio (`pregunta-voz`): se anotan la operación, el modelo, el estado, los bytes de audio, los milisegundos, los tokens y el servidor; nunca el contenido. **[Hecho]** Es el mismo código (`MistralEnvio`), y `PreguntaResidAppVozTests` comprueba, en cada camino (200, un silencio, 400, 402, 403, 404, 413, 415, 429, los 5xx y una 307), que no aparecen la transcripción, la IP ni la clave.
- **En los registros de la aplicación nunca aparecen:**
  - la pregunta, la transcripción o el texto de un error de validación;
  - la etiqueta CJ u Orlando;
  - la IP, la cookie ni un identificador de sesión o de persona.

  Los mensajes de error no repiten el texto. El único identificador es el de la propia petición.
- **El límite de peticiones** usa la IP solo en memoria, sin escribirla. **[Hecho]** En los registros de la aplicación no aparece, ni siquiera en el nivel más detallado cuando el límite salta (`PreguntaResidAppApiTests`). Los registros de peticiones de la Web App la guardarían, como cualquier otra petición, pero están apagados (apartado 6). Azure (Microsoft) recibe la IP igualmente y puede anotarla en sus registros técnicos; la primera capa de la página lo dice así.
- **Una prueba** captura el registro en una petición correcta y en cada fallo, y comprueba que no aparece ningún fragmento de la pregunta.
- **Plazos:** los fija el DPO real. La lectura propone 90 días sin IP y 30 con IP (`registros-tecnicos-lectura-dpo.md:37-38`).

### 8. Clave, interruptor, límites y corte [Decidido; Condición]

- **Clave de Mistral propia para la página** [Decidido], distinta de `IA__Mistral__ApiKey`, la del dictado. La página solo funciona con ella.
  - Lleva un tope de gasto en Mistral para esa clave, o para un *espacio de trabajo* propio si no cuesta. Un espacio de trabajo es una subdivisión de la cuenta, con su propio consumo.
  - Así, el gasto, el interruptor y anular una clave son independientes del dictado.
- **Interruptor propio, apagado por defecto** (`PendientesCj:Pregunta:Microfono`). El micrófono solo aparece si están puestos el interruptor (`true`), el responsable y su contacto (como los otros dos interruptores), la clave propia (`IA__Pregunta__ApiKey`) y un modelo de la lista cerrada. Si falta cualquiera, *falla cerrado*: la página funciona por escrito y no llama a Mistral. La dirección europea no es un ajuste: está fija en el código y ninguno la cambia [Decidido, 2026-12-23].
- **Tres límites** [Decidido, 2026-12-23]:
  1. 6 preguntas habladas por minuto y por IP (`PendientesCj:Pregunta:VozPorMinuto`), porque Documentos de CJ no tiene cuentas; aparte de las 30 peticiones por minuto del resto de la página (`PendientesCj:Pregunta:PeticionesPorMinuto`);
  2. 30 preguntas habladas al día para todo el servicio (`PendientesCj:Pregunta:VozAlDia`, día de Madrid). Se cuentan en memoria antes de enviar el audio, y la cuenta no se devuelve si Mistral falla. Es un freno, no una garantía: se pierde al reiniciar la Web App y cada instancia cuenta lo suyo (lectura, 15.5);
  3. el tope de gasto del espacio de trabajo propio de la página en Mistral, 10 € al mes desde el 2026-12-25 (antes, 5 €), el único que no depende de nuestro código. Al llegar, Mistral responde 402 y la página lo dice como cualquier otro fallo, sin reintentar.

  Se suben si hace falta.
- **Corte.** El procedimiento de corte global (`docs/privacidad/procedimiento-corte-global-dictado.md`) se amplía:
  - **con la clave propia, quitar `IA__Mistral__ApiKey` ya no apaga esta página;**
  - para cortar toda la IA se quitan las dos claves;
  - quitar el interruptor (`PendientesCj__Pregunta__Microfono`) o la clave de la página (`IA__Pregunta__ApiKey`) apaga solo su micrófono; anular esa clave en su espacio de trabajo de Mistral, también;
  - si el problema es de Mistral (por ejemplo, cambia sus condiciones), se cortan las dos; si se filtra una clave, se anula esa.

  Se le dice a CJ que el micrófono puede dejar de estar disponible.
- **En producción la página no existe** (ADR 0014).

### 9. Fallos [Condición; regla de `CLAUDE.md`]

Si falla una búsqueda, una consulta, una transcripción o la lectura del fichero, la página lo dice en pantalla y en voz alta: «No se ha podido… Vuelve a intentarlo.».

- Nunca dice «No hay resultados» ni «No hay nada», y el mensaje no repite el texto de la pregunta.
- Cada lectura lleva su prueba funcional con la lectura fallando.

### 10. Quién es quién [Condición; Decidido]

| | Dictado en los centros | «Pregunta a ResidApp» en Documentos de CJ |
|---|---|---|
| Responsable | La residencia (ADR 0007) | Orlando, por ahora [Decidido, 2026-12-23]; la sociedad, si lo asume cuando exista |
| ResidApp | Encargada de cada centro | Del propio responsable; no hay residencia |
| Mistral | Subencargado del centro | Encargado de Orlando |
| Personas | Personal y residentes | CJ y Orlando |
| Dónde | Producción y desarrollo (en desarrollo, datos inventados) | Solo desarrollo |
| Dato más delicado | Salud (categoría especial) | Voz y preguntas de CJ (no son categoría especial) |
| Contrato | Contrato con cada centro y anexo de subencargados | Anexo de tratamiento de datos de Mistral, directo |

- **En desarrollo** bastan una sola cuenta de Mistral y un solo contrato, con estas condiciones:
  - una clave propia para la página;
  - ningún dato del dictado en el banco de preguntas, ni al revés. Hoy el dictado no guarda nada (`ficha-modulo-dictado-voz.md:9-10`), así que es cierto por construcción;
  - su entrada en el registro de actividades.
- **«Sin datos reales» quiere decir sin datos de residentes.** La voz y las preguntas de CJ sí son datos personales reales, de CJ.
- **Producción** [Decidido]:
  - una organización de Mistral distinta, a nombre de la entidad que firme con los centros;
  - sin cuenta, organización ni clave compartida con desarrollo: la clave de desarrollo nunca llega al almacén de secretos (Key Vault) de producción.

  Es condición de la Puerta 2 del ADR 0014 (anotada en `docs/privacidad/antes-de-datos-reales.md`). Si algún tratamiento en el que ResidApp sea responsable llega a producción, no usa la organización del dictado sin un ADR y una lectura nuevos.

### 11. Plataforma (etapa 2) [Condición]

- **Reglas obligatorias al construirla:**
  - la voz dice lo mismo que la pantalla, o menos;
  - los recuentos son de todo el servicio y de 7 días cerrados, sin «hoy»;
  - lo que apunte a una persona o a un centro pequeño se dice «míralo en pantalla»;
  - solo se lee al pulsar «Escuchar», con una voz local asignada de forma explícita;
  - no guarda nada;
  - no usa IA;
  - el catálogo no admite nombres.
- **No se construye con datos reales** hasta decidir el plazo del registro de entradas (`eventos_acceso`) y la cifra mínima a partir de la cual se enseña cada número (`antes-de-datos-reales.md`, apartado 21, puntos 1 y 2).
- **Voxtral en Plataforma no está aprobado.**
- Antes hacen falta las decisiones 11 a 14 de la propuesta.

### 12. La etapa 3 (IA que redacta) no se aprueba aquí

*Aprobada el 2026-12-24 en el [ADR 0023](0023-pregunta-a-residapp-con-ia.md), y con ella la decisión 15.*

- Necesita su propio caso de uso, el visto bueno de CJ, una lectura nueva y otro ADR.
- Sigue abierta la decisión 15 de la propuesta: si Mistral puede recibir trozos de la Guía.
- Cuando una IA redacte, se dirá desde la primera vez.

## Condiciones para encender el guardado y el avance [Condición; Decidido]

Dos interruptores de la Web App, apagados por defecto [Decidido, 2026-12-22]:

- `PendientesCj:Pregunta:GuardarPreguntas` (en Azure, `PendientesCj__Pregunta__GuardarPreguntas`): guardar las preguntas al dar la opinión;
- `PendientesCj:Pregunta:AvanceDeCj`: las dos preguntas del catálogo que leen las respuestas de CJ (apartado 1).

**Fallan cerrados** **[Condición]**:

- un valor que no sea `true` los deja apagados;
- los dos necesitan además `PendientesCj:Pregunta:Responsable` y `PendientesCj:Pregunta:Contacto`. Si falta uno, están apagados. Con cualquiera de los dos encendido, la primera capa dice quién es el responsable, cómo escribirle, cómo retirar lo aceptado y los derechos (lectura de privacidad, apartado 14);
- con el guardado apagado, guardar responde que está apagado antes de mirar lo escrito.

Las pruebas lo comprueban, y también que cada interruptor enciende solo lo suyo y que listar, quitar y el borrado automático funcionan con los dos apagados.

No se encienden hasta que Orlando anote como cumplidas estas condiciones (lectura de privacidad, apartado 13):

1. **Aceptación escrita de CJ** (un mensaje basta), por separado para cada interruptor: guardar sus preguntas, y que se lea su avance (lo ve quien entre con la clave). Cada aceptación enciende solo lo suyo [Decidido, 2026-12-23]: el guardado se enciende con la de guardar, aunque CJ diga que no al avance, y al revés. Orlando la anota con la fecha y el alcance en el repositorio privado `residapp-empresa`, no en este, que es público. *2026-12-23:* en el apartado «Aceptaciones escritas de CJ» de su registro de actividades (`registro-actividades.md`) [Decidido]. El mensaje le dice también que lo guardado lo analiza Claude, de Anthropic (EE. UU.), con una cuenta personal de Orlando sin contrato de tratamiento de datos, y CJ lo acepta por separado [Decidido, 2026-12-23; lo valida una persona]. Si no lo acepta, el guardado puede encenderse igualmente, y lo guardado lo analiza Orlando sin Claude [Decidido, 2026-12-23].
2. **El responsable decidido y su registro de actividades** (D6 y D7 de la lectura): los ajustes `Responsable` y `Contacto` dicen quién es. Si acaba siendo la sociedad, se cambian y se vuelve a informar a CJ. *2026-12-23:* el responsable es Orlando, por ahora, y su registro de actividades está en `residapp-empresa` (`registro-actividades.md`) [Decidido]; es un borrador que valida una persona. El contacto es el correo personal de Orlando, el que ya usa con CJ [Decidido]; la dirección no se escribe en este repositorio. Orlando la pone en el ajuste `Contacto` al encender: sin él, los interruptores no se encienden.
3. **El procedimiento de «se coló un caso real»** añadido al protocolo de brechas. *2026-12-23:* añadido, en borrador sin validar, al protocolo de brechas (`docs/privacidad/protocolo-brechas-borrador.md`, apartado 3.9); lo valida una persona.
4. **Comprobado si Azure hace copias de seguridad de `/home/data`**, la carpeta de las respuestas, y cuánto duran. *2026-12-23:* comprobado [Hecho]: las hace cada hora y las guarda 30 días (apartado 5, «El rastro fuera del servidor»). El mensaje a CJ lo dice.
5. **Solo para el guardado: una forma de bajar las preguntas guardadas para el análisis**, con los mismos controles que las respuestas de CJ (la copia local se borra al cerrar cada tanda y, como mucho, a los 30 días). Sin ella habría que sacarlas desde la consola de Azure, fuera de esos controles. Está sin construir.

Si CJ retira una aceptación, Orlando apaga ese interruptor y, si es la del guardado, borra todo lo guardado con la etiqueta `cj`.

## Condiciones para encender el micrófono [Condición; Decidido]

**Encendido el 2026-12-24** en Azure dev por Orlando [Hecho]: transcribe bien con su voz. En Safari de un iPhone también (Orlando, 2026-12-27), con una pregunta corta y con un minuto entero. Falta que una persona valide el aviso y el procedimiento de «se coló un caso real», que siguen en borrador. El guardado y el avance, apagados.

El interruptor no se pone hasta que Orlando anote como cumplidas **todas** estas condiciones:

1. **Aceptación escrita de CJ** (un mensaje basta), por separado para cada cosa. Cada aceptación enciende solo lo suyo [Decidido, 2026-12-23]: para el micrófono basta la de la voz, aunque CJ diga que no a las otras dos, y entonces funciona sin guardar nada ni enseñar su avance. Las tres:
   - guardar sus preguntas. Si pregunta hablando, se guarda el texto del recuadro, nunca el audio (lectura, 16.4);
   - que su voz se pase a texto en Mistral. Si no hay retención cero, sabiendo que Mistral puede conservar lo enviado: se le dice el plazo más largo de sus textos;
   - que Orlando puede ver «¿Qué ha contestado CJ?».

   Con el compromiso de no contar casos de su práctica, ni cambiando los datos, y cómo retirar cada aceptación. Retirar la de la voz no rompe la página escrita (RGPD art. 7.3: «Será tan fácil retirar el consentimiento como darlo»). Se anota en el mismo apartado del registro que las del guardado y el avance.
2. **El entrenamiento desactivado** en la cuenta de Mistral, y comprobado.
3. **La dirección europea de Mistral,** fija en el código del cliente de la página, sin ningún ajuste que la cambie y con una prueba que lo vigila, según anuncia Mistral (no es un compromiso del contrato). La transcripción está probada contra ella con voz sintética, no con la de una persona, y después de desactivar el entrenamiento (lectura, 15.2). *2026-12-23:* la dirección europea ofrece `voxtral-mini-2602`, y la pregunta «¿Cómo se registra una caída de una residente?», en voz sintética, se transcribió exacta con él, primero con un script y después desde la página en local, con el micrófono falso del navegador.
4. **La retención cero** (que Mistral no guarde lo que recibe) pedida a Mistral, y su respuesta anotada. Si la niega, el micrófono se enciende igualmente en desarrollo con la aceptación del punto 1 [Decidido]. El entrenamiento desactivado y la dirección europea no se negocian. *2026-12-24:* **concedida** por escrito y comprobada activada en la consola, para toda la organización [Hecho]. Según su documentación cubre la transcripción de audio (`/v1/audio/transcriptions`) y excluye los modelos «Labs» y «Public Preview».
5. **La clave propia,** con su tope de gasto en Mistral. *2026-12-23:* un espacio de trabajo propio con un tope de 5 € al mes (10 € desde el 2026-12-25) y su clave, anotados en `residapp-empresa`; en Azure no se pone hasta fusionar el código.
6. **El aviso fijo y la primera capa informativa** de la página. Dice siempre quién es el responsable y que la voz la pasa a texto una IA (Voxtral, de Mistral). Y, de lo que esté encendido (cada aceptación enciende solo lo suyo, punto 1):
   - con el guardado: qué se guarda, cuánto tiempo y cómo borrarlo; que el fichero no es privado entre CJ y Orlando; y quién lo analiza;
   - con el avance: qué puede ver Orlando.

   El párrafo del micrófono (lectura, 15.4; desde el 2026-12-24, con la frase de la variante con retención cero) está construido y solo se ve con el micrófono encendido; la página ya no dice solo «sin IA» [Hecho]. Lo valida una persona.
7. **El procedimiento de «se coló un caso real»** añadido al protocolo de brechas (lectura, apartado 4). *2026-12-23:* añadido, en borrador sin validar, al protocolo de brechas (apartado 3.9); lo valida una persona.
8. **El responsable decidido,** Orlando o la sociedad, y la entrada en su registro de actividades, con el porqué de no hacer una evaluación de impacto. *2026-12-23:* Orlando, por ahora; la entrada está en su registro, en borrador sin validar (condiciones para encender el guardado y el avance, punto 2).

## Cuándo se vuelve a leer este ADR [Condición]

- si entra un perfil de centro;
- si hay residentes reales;
- si Plataforma guarda algo;
- si se añade otro proveedor;
- si la página llega a producción;
- si cambia quién es el responsable;
- si se pasa a la etapa 3;
- si Mistral cambia sus condiciones. Si la voz cambia de destino o de plazo, se vuelve a pedir la aceptación de CJ;
- si se encienden los registros de peticiones de la Web App (apartados 6 y 7);
- si cambia el modelo de transcripción de la página.

## Alternativas descartadas

- **Preguntar con el dictado del teclado o con el reconocimiento de voz del navegador.** Pasa por el fabricante del sistema, ResidApp no lo controla y no prueba la cadena de la aplicación. Queda como alternativa mientras el micrófono esté apagado.
- **Cualquier voz del navegador para contestar.** Algunas mandan el texto fuera del aparato.
- **Guardar todas las preguntas, también sin opinión.** Son más datos de los necesarios.
- **La misma clave de Mistral que el dictado.** Mezcla los dos papeles, y anularla apagaría también el dictado.
- **Usar el transcriptor del dictado** (el puerto `ISpeechTranscriber` y `MistralClient`). La página heredaría por descuido su clave o su dirección, que en desarrollo es la general (lectura, 15.1, riesgo 3).
- **Grabar mientras se mantiene pulsado el botón.** Se cambió por «Hablar» y «Parar y enviar», con «Descartar» [Decidido, 2026-12-23].
- **Una IA que redacte desde el principio.** El 0011 pide demostrar antes que lo hecho sin IA no basta, y la etapa 1 lo mide.
- **Dejar la IA dentro de `Infrastructure`.** Orlando decidió separarla, como preveía el 0011.

## Consecuencias

- **Hay dos casos de uso de IA aprobados:** el dictado y la transcripción de preguntas, esta construida y, desde el 2026-12-24, encendida en Azure dev. Lo dice una nota en la cabecera del 0011. *(El ADR 0023 añade el tercero.)*
- **Construcción de la etapa 1, en este orden y cada paso con sus pruebas:**
  1. la IA, a su proyecto propio (hecho el 2026-12-22);
  2. la página, con el buscador, el catálogo y la voz que contesta, sin micrófono (hecho el 2026-12-22, con el guardado y el avance apagados);
  3. el micrófono, detrás de su interruptor y apagado (hecho el 2026-12-23).
- **Documentación:**
  - ampliar el procedimiento de corte;
  - el procedimiento de «se coló un caso real», en el protocolo de brechas (borrador del 2026-12-23, apartado 3.9);
  - el registro de actividades del responsable (borrador del 2026-12-23, en `residapp-empresa`, `registro-actividades.md`).

  Documentos de CJ no es parte del producto que usan los centros (no va a producción), así que el Manual y la Guía no cambian en la etapa 1. En la etapa 2, sí: la ficha de Plataforma, el Manual y una frase en «Cifras del servicio» de la política de privacidad (`Privacy.cshtml:107`).
- **`Privacy.cshtml:231` no cambia** («Interviene solo en los centros que tienen activo el módulo de dictado por voz»): habla de los centros y sigue siendo cierto. Si algún día el micrófono sale de Documentos de CJ, se corrige.

## Asuntos abiertos

- **Decisiones de Orlando:** las decisiones 11 a 14 de la propuesta, antes de la etapa 2. *(La 15, tomada el 2026-12-24: ADR 0023.)*
- **A verificar:**
  - a nombre de quién está la cuenta de Mistral, qué tipo de cuenta es y qué versión de su anexo de tratamiento se aceptó;
  - *resuelto el 2026-12-24:* la retención cero (concedida) y el entrenamiento apagado valen para toda la organización, también para el espacio de trabajo de la página;
  - que Mistral acepta `audio/mp4`: el minuto entero funciona en Safari de un iPhone (2026-12-27), pero no se ha mirado en qué formato graba; Safari en un Mac no se ha probado;
  - cuántas instancias tiene la Web App de desarrollo (cada una cuenta su propio tope diario) y que el tope de gasto del espacio de trabajo cubre la transcripción;
  - qué voces locales trae cada navegador;
  - cuánto guarda Microsoft sus registros técnicos con la IP (los registros de peticiones de dev están apagados, comprobado el 2026-12-23; que el componente de límites no escribe la IP en los registros de la aplicación ya está comprobado);
  - el papel y las condiciones del servicio de IA que lee el fichero en la sesión de análisis. La cuenta de Claude es personal y sin contrato de tratamiento de datos (`docs/entrevista-turno/README.md`); decidido el 2026-12-23: se le dice a CJ, que lo acepta por separado (condiciones del guardado, punto 1), y antes de datos de más personas, una cuenta con contrato.
- **Sin construir:** una acción propia para bajar las preguntas guardadas para el análisis (apartado 5). Es la condición 5 para encender el guardado.
- **Lo valida una persona (DPO real o abogado):**
  - la base jurídica para tratar datos de un médico en activo;
  - el alcance del secreto profesional de CJ;
  - si Orlando debe valorar una notificación si le llega por descuido un dato real de un paciente;
  - el texto del aviso a CJ y el procedimiento de «se coló un caso real»;
  - el registro de actividades del responsable (borrador en `residapp-empresa`).
