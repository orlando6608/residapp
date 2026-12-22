# Preguntar a ResidApp desde «Documentos de CJ»: propuesta

**Estado:** propuesta (2026-12-22). No decide ni autoriza construir nada. Las decisiones son de Orlando y están en el apartado 9.

**Origen.** Orlando, el 2026-12-22. Propone añadir una opción a «Documentos de CJ» (`https://dev.residapp.es/pendientes-cj`), el espacio con clave donde CJ (el médico que hace de responsable de producto de ResidApp) contesta preguntas y prueba la aplicación. Con esa opción, CJ podría hacer preguntas generales sobre cómo funciona ResidApp, o contar un caso inventado, y la aplicación le contestaría. Además, serviría para empezar a probar una interfaz por voz que algún día podría extenderse a toda la aplicación.

**Para quién.**
- Orlando, que decide.
- La sesión que lo construya, si se aprueba.
- `dpo-residapp`, el agente de IA que hace la primera lectura de protección de datos. Su lectura no sustituye a una persona experta.

CJ no tiene que leer este documento. Si se construye, antes se le pide su aceptación por escrito y la propia página le informa la primera vez que entra (apartado 7).

**Lectura de privacidad:** [preguntas-a-residapp-cj-lectura-dpo.md](../privacidad/preguntas-a-residapp-cj-lectura-dpo.md). Es un borrador del agente y la valida una persona antes de usarlo con datos reales. Lo esencial está en el apartado 7.

## Palabras que se usan

| Palabra | En lenguaje corriente |
| --- | --- |
| IA, modelo de lenguaje | Programa que escribe un texto a partir de lo que se le pide. Aquí sería Mistral Small, el modelo que ya usa el dictado. |
| Proveedor | Empresa que ofrece el modelo por internet. El único autorizado en ResidApp es Mistral (ADR 0011). |
| ADR | Documento donde el proyecto deja escrita una decisión de arquitectura. El 0011 fija cómo se usa la IA, y hoy solo aprueba el dictado. |
| Ficha | Cada tarea de la Guía por perfil (por ejemplo, «¿Cómo registro un cambio prioritario?»). Trae sus pasos, a quién le llega el trabajo después y sus dudas frecuentes. Tiene un código, como AUX-06. |
| Buscador sin IA | Compara las palabras de la pregunta con las de las fichas y las ordena por coincidencias. Con la misma pregunta da siempre lo mismo y no manda nada fuera de ResidApp. |
| Esquema estricto | Plantilla que obliga al modelo a contestar solo con los apartados previstos: la respuesta, las fichas en que se basa y si la ha encontrado. |
| Prompt | Las instrucciones fijas que se dan al modelo con cada pregunta. |
| Tokens | Trozos de palabra con los que el proveedor cuenta lo que se le manda y lo que contesta. Es lo que se paga. |
| Inventar («alucinar») | Cuando el modelo contesta algo con seguridad aunque no esté en lo que se le ha dado. |
| Dictado del teclado | El micrófono del teclado del móvil, que escribe lo que dices en cualquier casilla. No lo hace ResidApp sino el fabricante del móvil (Google o Apple), a veces en sus servidores. |
| Voz del aparato | La voz sintética del propio móvil u ordenador. Algunas leen el texto en el aparato y otras lo mandan al fabricante. Aquí solo se usarían las primeras. |
| Pulsar para hablar | El micrófono solo escucha mientras se mantiene pulsado el botón, como en el dictado de «Registrar cambio». |
| Retención cero | Modo en que el proveedor no conserva lo que se le envía, una vez que ha contestado. |

## 1. Resumen

- **Qué es.** Una página nueva en «Documentos de CJ»: «Pregunta a ResidApp». CJ escribe (o dicta) una pregunta o un caso inventado. La página le contesta a partir de la documentación de usuario, sobre todo de la Guía por perfil, y cita siempre las fichas en que se basa.
- **Por fases, y la IA no va primero.**
  - Fase 1: un buscador sin IA que enseña las fichas que mejor encajan.
  - Fase 2: solo si la 1 se queda corta, una respuesta redactada por la IA a partir de esas fichas.
  - Fase 3: la voz.

  Cada fase empieza solo si Orlando lo decide con lo medido en la anterior.
- **Por qué allí.**
  - No hay residentes ni centros, y solo entran CJ y Orlando.
  - Producción no lleva ese espacio (ADR 0014, el del entorno de producción).
  - CJ conoce el oficio y la aplicación.
  - Lo que pregunte y no tenga respuesta señala los huecos de la Guía y del Manual, aunque la idea no siga adelante.
- **Lo que no demuestra:** que el personal de planta lo use, ni cómo funciona la voz con ruido, auricular y residentes delante. Eso sigue en `tools/prueba-voz/` y en un piloto.
- **El riesgo principal**, según la lectura de privacidad: que un caso «inventado» parta de un paciente real de CJ, que es médico en activo. Ninguna comprobación automática lo impide. Por eso se guarda poco, se puede borrar de verdad y CJ acepta las condiciones por escrito.
- **Antes de la fase 2 hacen falta:**
  - un ADR, porque hoy el dictado es el único uso de IA aprobado;
  - lo que sigue pendiente de Mistral: entrenamiento desactivado y comprobado, que su dirección europea ofrezca los modelos y que no guarde lo que se le envía;
  - la aceptación por escrito de CJ.

## 2. Qué preguntaría CJ y qué le contestaría la página

Ejemplos inventados:

| Tipo | Ejemplo | Qué contestaría |
| --- | --- | --- |
| «¿Cómo…?» | «¿Cómo aviso al médico de que una residente está peor?» | Lo que dice la ficha de escalar a Medicina (ENF-08): sus pasos y a quién le llega. |
| «¿Quién…?» o «¿Qué pasa si…?» | «¿Quién decide si la familia se entera de una caída?» | Que se decide al cerrar el evento, desde Enfermería (ENF-07) o Medicina (MED-09). |
| Caso inventado | «Una residente se ha caído en el baño y se queja de la cadera; la auxiliar lo anota. ¿Qué pasa después y quién se entera?» | La cadena de fichas, ver debajo. |

La cadena de fichas del caso inventado:
- La Auxiliar lo registra como cambio prioritario («Caída, lesión o traumatismo», AUX-06).
- Le llega a la bandeja prioritaria de Enfermería (ENF-04).
- Enfermería valora, decide y, si hace falta, escala a Medicina (ENF-05, ENF-06 y ENF-08).

La página no diría qué hacer clínicamente.

**Lo que no contestaría:**
- **Consejo clínico** («¿Qué le doy para el dolor?»). Diría lo mismo que la Guía: ResidApp no diagnostica ni sustituye los protocolos del centro.
- **Datos de residentes reales.** La página no tiene acceso a ningún centro.
- **Valores clínicos.** Si se pregunta por uno (a partir de qué temperatura sale como alterada), diría dónde se fija (DIR-14), nunca una cifra que no esté en la ficha.
- **Lo que no está en la documentación.** Diría «No lo encuentro en la documentación de ResidApp» y enseñaría las fichas más cercanas. Nunca lo inventaría.

## 3. Por qué en «Documentos de CJ», y la alternativa

**Lo que limita este laboratorio:**
- CJ es una sola persona y ya conoce la aplicación: sus preguntas no son las de una auxiliar recién llegada.
- La clave de «Documentos de CJ» es un freno de la fase de desarrollo, no una autenticación de verdad (`docs/pendientes-cj/README.md`, «La clave»). En la fase 2, quien la tuviera podría gastar llamadas a Mistral. Por eso se proponen un límite de peticiones y un interruptor (apartado 5).
- Desde el 2026-12-15, por decisión de Orlando, la Guía solo se ve con la sesión iniciada, para protegerla de la competencia. Este laboratorio enseñaría su contenido a quien tenga la clave de CJ (hoy, CJ y Orlando, que ya la ven con su sesión). En la fase 2 mandaría además trozos de ella a Mistral. No es un asunto de datos personales, sino de confidencialidad: lo decide Orlando (apartado 9).

**Alternativa: dentro de la aplicación, en la Guía (`/Guia`).** CJ entraría con su sesión de siempre.
- A favor: estaría más cerca del asistente final y sabría con qué perfil entra CJ.
- En contra: cambia pantallas de la aplicación (Manual, Guía, módulos y pruebas de cada perfil) y llegaría a los centros si no se aparta.

Propongo hacer el laboratorio en «Documentos de CJ» y decidir lo de la aplicación con lo aprendido. El buscador de la fase 1, que no usa IA, podría ir más adelante a la Guía de la aplicación para todo el personal. Sería una decisión aparte, con su propia lectura de privacidad, porque allí sí escribiría gente que trabaja con residentes reales.

## 4. De dónde salen las respuestas

| Fuente | Qué tiene | Cómo se usaría |
| --- | --- | --- |
| Guía por perfil (`src/ResidApp.Web/Guia/*.json`) | 180 fichas, 872 dudas resueltas y 44 términos de glosario. Está revisada para la versión 0.5.0, la actual. | Fuente principal. Una prueba automática (`GuiaDerivaTests`) comprueba que sus permisos, rutas, botones, campos y mensajes siguen existiendo en el código. Cada ficha trae ya una lista de palabras clave que hoy no usa ningún buscador. |
| Manual de usuario, «Flujo de trabajo» y «Acceso y sesión» | Unos 600 KB de páginas | Son más largos y no están ordenados por tarea. Segundo paso, si la Guía se queda corta. |
| `docs/flujos-clinicos/` | Los procesos asistenciales que fijó CJ | Mandan sobre todo lo demás, pero no van en el paquete de la aplicación. Quedan fuera de las primeras fases. |

Entre todo suman unos 1,4 MB de texto con sus marcas. Mandarlo entero con cada pregunta sería lento y caro, y puede que no quepa en lo que el modelo lee de una vez (**[A verificar]**). Por eso el buscador elige primero unas pocas fichas y solo esas se usan.

Una respuesta es tan buena como la documentación de la que sale. Si una ficha se queda atrás respecto a la aplicación, la respuesta también. El botón «No me ha servido» sirve para detectarlo.

## 5. Las fases

### Fase 1: buscador sin IA

- **Dónde está.** Una cuarta tarjeta en el índice de «Documentos de CJ», «Pregunta a ResidApp», que abre una página con una casilla de texto.
- **La primera vez,** una explicación breve con la casilla «Lo he leído»: quién es el responsable, qué se guarda, cuánto tiempo, cómo borrarlo y quién lo lee. Lo lee Orlando y también la sesión de análisis con IA (Claude), después de bajarlo.
- **Aviso fijo junto a la casilla,** con ejemplos: «Escribe tu pregunta o cuenta un caso inventado: "una residente", sin nombres, iniciales, edades exactas, fechas, habitaciones ni el nombre de tu hospital. Si te viene a la cabeza un paciente real, cambia el caso entero, no solo el nombre.»
- **Límite de longitud corto.** La lectura propone 600 caracteres: cabe un caso inventado, pero no un historial.
- **Qué enseña.** Las 3 fichas que mejor encajan, cada una con su pregunta, sus pasos y a quién le llega después, y un enlace para abrirla en la aplicación (pide entrar).
- **Opinión de CJ.** «Me ha servido» o «No me ha servido», con un comentario si quiere.
- **Qué se guarda, si Orlando lo decide.**
  - Solo cuando CJ da su opinión: la pregunta, los códigos de las fichas enseñadas, la opinión y la fecha. Sin hora, sin la dirección de internet del aparato y sin sesión.
  - En un fichero propio de la carpeta del servidor de sus respuestas, fuera del repositorio. No lleva la copia «anterior» que guardan las respuestas, para que borrar sea borrar de verdad.
  - Botones «Quitar» y «Quitar todas» desde la primera versión.
  - Un plazo máximo; la lectura propone 6 meses.
  - Antes de guardar, el servidor busca DNI o NIE, teléfonos, correos y números largos. Si encuentra alguno, no guarda.
- **Si la búsqueda falla.** La página dice «No se ha podido buscar. Vuelve a intentarlo.», nunca «No hay resultados» (regla de fallos de lectura de `CLAUDE.md`).
- **Sin terceros.** No usa IA ni proveedor. Es código nuevo y sigue las reglas de siempre: PR, pruebas y una prueba con la búsqueda fallando.
- **Lo que se queda en el servidor no circula.** Ninguna pregunta de CJ pasa al repositorio (es público), a pruebas ni a incidencias sin que una persona la reescriba. Si se cuela un caso real, se sigue el procedimiento de la lectura de privacidad (apartado 4), que se añadirá al protocolo de brechas.

**Qué deja:** un banco de preguntas reales de CJ, cada una con si le sirvió o no. Ese banco dice si hace falta la IA (el ADR 0011 pide demostrar que lo hecho sin IA no basta) y sirve de prueba para la fase 2.

**Indicio medido hoy.** Lo medí con una prueba desechable, que no se guarda, con un buscador como el de esta fase:
- **Las 872 dudas de las fichas, usadas como preguntas** (buscando sin ellas, para que no se encuentren a sí mismas). Su ficha sale entre las 3 primeras en el 76 % y la primera en el 52 %. Es una cifra optimista, porque las dudas usan las mismas palabras que su ficha.
- **15 preguntas escritas con palabras de planta** (las escribí yo, no CJ). Alguna ficha buena sale entre las 3 primeras en 9 de 15, y la primera en 2 de 15. Falla cuando la pregunta no usa las palabras de la aplicación: «avisar al médico» por escalar a Medicina, «mandar al hospital» por derivar a Urgencias, «la tensión» por las constantes.
- **El caso inventado de la caída.** De las 5 fichas de la cadena esperada sale 1.

Conclusión provisional:
- El buscador sirve para parte de las preguntas «¿Cómo…?» si enseña varias fichas.
- No sirve para los casos inventados.
- Una lista de equivalencias sin IA («médico» → Medicina, «hospital» → Urgencias, «pastillas» → medicación), alimentada con las preguntas que fallen, puede mejorar lo primero.
- Lo segundo es lo que justificaría la IA.

Lo que decide es lo que se mida con las preguntas de CJ, no esta prueba.

### Fase 2: respuesta redactada con IA (solo si la fase 1 se queda corta)

- **Un botón que pulsa CJ.** Debajo de las fichas encontradas aparece «Redactar una respuesta». Nunca se manda nada a Mistral solo. Es lo que recomendó la lectura de privacidad del canal de sugerencias: la IA, como un botón que la persona pulsa tras un aviso, no como un paso automático (`docs/privacidad/canal-sugerencias-fallos-lectura-dpo.md`, H1).
- **Una casilla cada vez,** antes de mandar: «Es un caso inventado y no hay datos de nadie real». Obliga a un gesto consciente.
- **Una comprobación sin IA antes de mandar.**
  - DNI o NIE, teléfonos, correos y números largos bloquean el envío. La página lo dice empezando por «No se ha enviado nada» y pide quitarlos.
  - Una edad con «años», una fecha completa o palabras como «planta» o «cama» avisan, pero no bloquean.
  - Los nombres no se pueden detectar de forma fiable: ahí protegen el aviso, la casilla y el cuidado de CJ.
- **Qué va a Mistral.** Solo la pregunta y el texto de las fichas encontradas, unas pocas (por ejemplo, hasta 8). Nada más: en este espacio no hay residentes. Sin el texto de las fichas el modelo no tendría de dónde sacar la respuesta, así que mandar trozos de la Guía es condición de esta fase (apartado 3).
- **Cómo contesta el modelo.** Con un esquema estricto: la respuesta, los códigos de las fichas que ha usado y si ha encontrado la respuesta. El servidor comprueba que cada código citado esté entre las fichas enviadas. Si cita otra, descarta la respuesta y lo dice: «No se ha podido redactar una respuesta fiable; mira las fichas de debajo.»
- **Qué ve CJ.**
  - Al abrir la página: «Hablas con una IA».
  - Con la respuesta: «Redactado con IA a partir de estas fichas. Puede equivocarse: compruébalo en ellas.», la respuesta, las fichas y los botones «Me ha servido» y «Está mal».
  - La respuesta no se guarda.
- **Piezas.**
  - Se reutilizan dos piezas del dictado. `IStructuredGenerator` es un puerto: dice que hace falta una respuesta con plantilla, sin decir qué proveedor la da. `MistralClient` es lo que habla con Mistral. No hace falta un puerto nuevo de conversación libre, que el ADR 0011 dejó sin crear.
  - Un prompt nuevo en `src/ResidApp.Infrastructure/IA/Prompts/`, versionado en git como el del dictado.
  - Límite de peticiones y tope diario propios.
  - Un interruptor propio, apagado por defecto. Sin él, la página dice que la respuesta redactada no está disponible, y el buscador sigue funcionando. Hace falta un interruptor propio porque la clave de Mistral (`IA__Mistral__ApiKey`) apaga a la vez el dictado. El procedimiento de corte global del dictado se tiene que actualizar para contar con esta página.
  - Esta función no existe en producción, porque `/pendientes-cj` va fuera de su paquete (ADR 0014). La clave de Mistral sí estará allí, para el dictado.
  - El registro, sin contenido: `MistralClient` ya anota el modelo, los tokens, el tiempo y el servidor, nunca el texto. Con esos tokens se mide el coste.
- **Una prueba de precisión antes de que lo vea CJ**, como la del dictado (`tools/PruebaDictado`), con el banco de la fase 1 y las dudas de las fichas. Mide:
  - cuántas respuestas citan las fichas correctas;
  - cuántas veces dice con honradez «no lo encuentro».

  Y tiene un criterio de parada sin margen: ninguna respuesta puede inventar un botón, una pantalla, un permiso o un valor clínico.
- **Los casos inventados.** Si el buscador no encuentra la cadena de fichas (el indicio de la fase 1 dice que no), hay dos salidas, a decidir con lo medido:
  - (a) el modelo parte primero el caso en pasos y el buscador busca cada paso (dos llamadas);
  - (b) una búsqueda por significado en lugar de por palabras (la puerta 2 que el ADR 0011 dejó aplazada, con su propio ADR).

### Fase 3: la voz

1. **Desde el primer día, sin construir nada:** el dictado del teclado del móvil en la casilla de la pregunta. Dice si a CJ le compensa hablar en vez de escribir. No lo hace ResidApp sino el fabricante del móvil, a veces en sus servidores, así que vale el mismo aviso de no contar casos reales.
2. **«Escuchar la respuesta»** con la voz del aparato. Solo se ofrece con una voz que funcione en el propio aparato, porque algunas voces del navegador mandan el texto al fabricante; si no hay ninguna, no aparece el botón. Enseña cuánto puede durar una respuesta hablada para que se entienda, y si los códigos de ficha y los nombres de botón se entienden de oído. Es una pieza pequeña.
3. **«Pulsar para hablar»** con la transcripción de Mistral (el mismo `ISpeechTranscriber` del dictado). La voz de CJ viaja a Mistral. Enseña:
   - cómo se transcribe el vocabulario clínico;
   - cuánto se espera;
   - cómo se alternan la pregunta y la respuesta.

   Necesita lo de la fase 2 y algo más, según la lectura de privacidad:
   - dirección europea comprobada y retención cero;
   - la aceptación de CJ por escrito, aparte, para la voz;
   - no guardar el audio ni identificar a quien habla;
   - un aviso de no usarlo con gente cerca ni en el hospital;
   - enseñar la transcripción antes de buscar.

Lo que esta fase no enseña: el ruido, el auricular, la voz de los residentes y el móvil en el bolsillo. Eso sigue en `tools/prueba-voz/` (ver su `RELEVO.md`) y en un piloto en planta.

### Después: llevarlo a la aplicación

No se propone ahora. Antes harían falta tres cosas:
- lo pendiente de la voz, según lo decidido el 2026-12-09 (`contraste-voz-y-simulador.md`, apartado 6): Auxiliar y Enfermería primero, solo castellano, el módulo `DICTADO_VOZ` ampliado y su ficha de privacidad nueva;
- una lectura de privacidad nueva, porque allí habría residentes reales y personal que decide;
- el visto bueno de CJ.

Lo que este laboratorio dejaría hecho: el banco de preguntas, el buscador medido, el prompt y el esquema, y cuánto puede durar una respuesta hablada. Es la idea que ya se decidió para el asistente: «responder primero con el catálogo de la Guía y solo después, si hace falta, con IA» (`contraste-interfaz-de-voz.md`, apartado 2).

## 6. Reglas que hay que respetar

- **ADR 0011.**
  - Hoy el dictado es el único uso de IA aprobado. La fase 2 necesita un ADR nuevo, o ampliar el 0011, con un caso de uso nuevo: «contestar sobre el funcionamiento de ResidApp a partir de su documentación de usuario, sin datos de residentes».
  - Por prudencia, con el visto bueno de CJ, porque los casos inventados rozan lo clínico.
  - El 0011 dice también que la IA pasará a un proyecto propio «si llega un segundo caso de uso». Se decide en ese ADR.
- **Valores clínicos.**
  - Nunca se inventan: la página contesta solo con lo que dicen las fichas.
  - Si se pregunta por un valor, dice dónde se fija, no una cifra.
  - El prompt lo prohíbe y la prueba de precisión lo vigila.
- **ResidApp no diagnostica** (`docs/producto/vision-general.md` y `alcance.md`). La página lo dice y no da consejo clínico. Según la lectura de privacidad, eso es también lo que la mantiene lejos de ser un producto sanitario.
- **Reglamento de IA.** Decir que se habla con una IA desde la primera vez, como se describe en la fase 2. La lectura deja a verificar si alcanza a una herramienta interna de pruebas, pero el aviso cuesta poco.
- **El banco de preguntas no sirve para evaluar a CJ.**
- **Fallos de lectura.** Si la búsqueda o la redacción fallan, la página lo dice («No se ha podido… Vuelve a intentarlo.»). Nunca dice que no hay respuesta.
- **Producción.** `/pendientes-cj` no va a producción (ADR 0014).
- **Interfaz.** En español, revisada en claro y en oscuro, con el estilo de las demás páginas de «Documentos de CJ».

## 7. Lo que dice la lectura de privacidad

Resumen de [preguntas-a-residapp-cj-lectura-dpo.md](../privacidad/preguntas-a-residapp-cj-lectura-dpo.md). Es un borrador del agente `dpo-residapp` y no un dictamen.

| Fase | Veredicto |
| --- | --- |
| 1. Buscador y guardar preguntas | Admisible con condiciones: aviso fijo, aceptación escrita de CJ, guardar poco y poder borrarlo de verdad |
| 2. Respuesta con Mistral | Admisible con condiciones, con un ADR antes |
| 3.2. Escuchar con la voz del aparato | Admisible, solo con voces que no salen del aparato |
| 3.3. Pulsar para hablar con Mistral | Admisible con condiciones más estrictas |

Ninguna fase vale con datos reales.

- **Responsable.** Orlando, para su propio proyecto, como en el aviso por correo a CJ. CJ es un tercero cuyos datos trata Orlando. Mistral sería encargado de Orlando, no de ninguna residencia. La autoridad sería la AEPD (Agencia Española de Protección de Datos); está a verificar si cambia según cómo actúe Orlando.
- **Base jurídica.** Interés legítimo, o un acuerdo de colaboración con CJ. Para lo opcional (guardar preguntas, la IA y la voz), además su aceptación por escrito, por separado para cada una. Basta un mensaje, como en el aviso por correo.
- **Información a CJ, antes del primer uso:**
  - quién es el responsable y para qué se usa lo que escribe;
  - qué se guarda, cuánto tiempo y cómo borrarlo;
  - que, con IA, el texto va a Mistral y a qué dirección;
  - que contar un caso real puede comprometerle a él frente a su hospital. El alcance de su secreto profesional queda para un abogado.
- **Lo que no basta solo.** La comprobación de DNI, teléfonos y correos detecta formatos, no lo que identifica a alguien en un caso clínico: una edad, una fecha, una unidad o una combinación de sucesos. Por eso se suman el límite de longitud, el aviso con ejemplos, la casilla de «es inventado» y el procedimiento si se cuela uno.
- **Lo que choca con lo ya escrito, y cómo queda aquí.** Hay cinco choques:
  - **La Guía, protegida con sesión.** Lo decide Orlando (apartado 9).
  - **Las voces del navegador.** Algunas mandan el texto fuera del aparato; solo se usan las que no lo hacen (fase 3).
  - **El dictado del teclado.** Pasa por el fabricante del móvil; se dice en la fase 3.
  - **El buscador para todo el personal.** Necesitaría su propia lectura (apartado 3). Además, la política de privacidad (`Privacy.cshtml`) dice que Mistral interviene solo en los centros con dictado: habría que revisarla si se construye.
  - **«CJ no tiene que leerlo».** Corregido en «Para quién».
- **A verificar por una persona:**
  - el texto vigente del contrato de Mistral (entrenamiento, retención cero, región, modelos y empresas que subcontrata);
  - el secreto profesional de CJ;
  - si Orlando, al recibir por descuido un dato real, debería valorar una notificación;
  - los artículos del Reglamento de IA que podrían alcanzar a una herramienta interna;
  - qué móvil usa CJ;
  - si Azure hace copias de seguridad de la carpeta de preguntas.

## 8. Riesgos

| Riesgo | Cómo se reduce |
| --- | --- |
| CJ da por cierta una respuesta equivocada y decide algo de producto con ella | Cada respuesta va con sus fichas y con «compruébalo». «Está mal» queda anotado. Las decisiones de producto siguen yendo por sus documentos de preguntas. |
| CJ escribe un caso real por descuido | Aviso con ejemplos, límite de longitud y comprobación sin IA antes de guardar o mandar. En la fase 2, además, la casilla de «es inventado». Si se cuela uno, se sigue el procedimiento de la lectura (apartado 4). Lo guardado se borra de verdad. |
| Alguien con la clave gasta llamadas a Mistral | Límite de peticiones, tope diario e interruptor apagado por defecto. |
| La Guía sale de la sesión: con la clave de CJ y, en la fase 2, hacia Mistral | Lo decide Orlando. En la fase 2, con el entrenamiento desactivado. |
| La Guía se queda atrás respecto a la aplicación | La respuesta dice con qué versión se revisó la Guía. «No me ha servido» lo detecta. El agente `doc-usuario-residapp`, que revisa la documentación de usuario, ya vigila la Guía. |
| La página se desliza hacia el consejo clínico | El prompt y la página lo rechazan. La prueba de precisión tiene criterio de parada. |

## 9. Decisiones

Se preguntan de una en una, cuando hacen falta.

**De Orlando, antes de la fase 1:**
1. ¿Seguimos con la idea, empezando por la fase 1 (sin IA)?
2. ¿Se puede enseñar el contenido de las fichas con la clave de CJ? La otra opción es enseñar solo su pregunta y un enlace a la aplicación, que pide entrar.
3. ¿Se guardan las preguntas de CJ? La lectura recomienda guardarlas solo cuando CJ da su opinión.
4. ¿Durante cuánto tiempo? La lectura propone hasta cerrar el análisis de la fase 1, como máximo 6 meses.
5. ¿Con un límite de 600 caracteres?

**De Orlando, antes de la fase 2** (no hace falta decidirlas ahora):

6. ¿ADR nuevo o ampliar el 0011? ¿La IA en un proyecto propio o donde está?
7. ¿Puede Mistral recibir trozos de la Guía? La lectura plantea como alternativa mandar solo la pregunta y lo que enseñó la fase 1. Pero lo que enseña la fase 1 son las propias fichas, así que la decisión real es: o Mistral recibe trozos de la Guía, o no hay fase 2.
8. Entrenamiento desactivado y comprobado (imprescindible). Dirección europea (`IA__Mistral__SoloUe=true`) y retención cero pedida: muy recomendadas. Ojo: ese ajuste es global y cambia también el dictado en desarrollo. ¿Y qué se hace si la dirección europea no ofrece los modelos?
9. Para la voz: ¿solo con retención cero y dirección europea confirmadas?

**De CJ**, por escrito (un mensaje basta), antes de lo que toque a cada una:
- que se guarden sus preguntas, sabiendo qué, cuánto tiempo y cómo borrarlas;
- que su texto vaya a Mistral, y por separado su voz;
- el compromiso de no contar casos de su práctica, ni cambiando los datos, y de avisar si se le escapa uno;
- qué móvil usaría.

## 10. Qué no he hecho

- No he tocado código ni las páginas de CJ.
- No he comprobado nada fuera del repositorio: modelos, dirección europea y retención de Mistral, ni cuánto texto lee el modelo de una vez. Todo eso queda **[A verificar]**.
- La prueba del buscador era desechable y no se guarda. Sus 15 preguntas y las fichas que di por buenas las escribí yo.
- No he preguntado nada a CJ.
