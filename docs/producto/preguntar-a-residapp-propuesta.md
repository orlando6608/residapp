# Preguntar a ResidApp, también por voz: propuesta

**Estado:** propuesta (2026-12-22). De la etapa 1 están construidos los tres pasos: la IA en su proyecto propio, la página y su micrófono, este encendido en Azure dev desde el 2026-12-24 (ADR 0022, «Consecuencias»). La etapa 3 (una IA que redacta la respuesta) está construida, y encendida en Azure dev desde el 2026-12-25, según el [ADR 0023](../decisiones-arquitectura/0023-pregunta-a-residapp-con-ia.md). Lo que Orlando ya ha decidido está en el apartado 9; lo demás se le pregunta de una en una, cuando haga falta. La decisión técnica está en el [ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md).

**Origen.** Orlando, el 2026-12-22, en tres pasos:

1. Añadir una opción a «Documentos de CJ» (`https://dev.residapp.es/pendientes-cj`), el espacio con clave donde CJ (el médico que hace de responsable de producto de ResidApp) contesta preguntas y prueba la aplicación. CJ podría preguntar cómo funciona ResidApp, o contar un caso inventado, y la aplicación le contestaría.
2. Al revisar la primera versión, Orlando añadió que sea dos cosas a la vez:
   - la antesala de la interfaz por voz de la aplicación;
   - la de un sistema de consulta para CJ, para Orlando y para Plataforma, que la aplicación conteste también con voz.
3. Después precisó que CJ y los demás usuarios del modo por voz preguntarán con el micrófono.

**Para quién.**

- Orlando, que decide.
- La sesión que lo construya, si se aprueba.
- `dpo-residapp`, el agente de IA que hace la primera lectura de protección de datos. Su lectura no sustituye a una persona experta.

CJ no tiene que leer este documento. Si se construye, antes se le pide su aceptación por escrito, y la propia página le informa la primera vez que entra (apartado 7).

**Lectura de privacidad:** [preguntar-a-residapp-lectura-dpo.md](../privacidad/preguntar-a-residapp-lectura-dpo.md). Es un borrador del agente y la valida una persona antes de usarlo con datos reales. Lo esencial está en el apartado 7.

## Palabras que se usan

| Palabra | En lenguaje corriente |
| --- | --- |
| IA, modelo de lenguaje | Programa que escribe o transcribe un texto a partir de lo que se le da. Aquí serían Voxtral (pasa la voz a texto) y Mistral Small (redacta), los dos que ya usa el dictado. |
| Proveedor | Empresa que ofrece el modelo por internet. El único autorizado en ResidApp es Mistral (ADR 0011). |
| ADR | Documento donde el proyecto deja escrita una decisión de arquitectura. El 0011 fija cómo se usa la IA, y hoy solo aprueba el dictado. |
| Plataforma | El perfil de quien opera ResidApp (hoy, Orlando). Da de alta centros, activa módulos y vigila el servicio. No ve residentes ni contenido clínico (ADR 0006). |
| Ficha | Cada tarea de la Guía por perfil (por ejemplo, «¿Cómo registro un cambio prioritario?»). Trae sus pasos, a quién le llega el trabajo después y sus dudas frecuentes. Tiene un código, como AUX-06. |
| Motor de documentación | La parte que contesta «¿cómo se hace…?» buscando en la Guía por perfil. |
| Motor de datos | La parte que contesta «¿qué pasa…?». Reconoce una pregunta de un catálogo cerrado, y la contesta la propia aplicación con la misma consulta que usa su pantalla. |
| Catálogo cerrado | La lista de preguntas de datos que la aplicación sabe contestar. Lo que no está en la lista no se contesta: se dice, y se enseña la lista. |
| Plantilla de respuesta | Una frase fija con huecos que la aplicación rellena con los datos («Hay 2 cosas que requieren atención…»). No la redacta ninguna IA. |
| Buscador sin IA | Compara las palabras de la pregunta con las de las fichas y las ordena por coincidencias. Con la misma pregunta da siempre lo mismo y no manda nada fuera de ResidApp. |
| «Hablar» y «Parar y enviar» | El micrófono graba desde que se pulsa «Hablar» hasta que se pulsa «Parar y enviar», como mucho un minuto; «Descartar» lo suelta sin enviar nada. Sustituye a «pulsar para hablar» (grabar mientras se mantiene pulsado el botón, como en el dictado de «Registrar cambio»), cambiado el 2026-12-23. |
| Transcripción | Pasar a texto lo que se ha dicho. En el dictado la hace Voxtral, de Mistral, en sus servidores. |
| Dictado del sistema | El micrófono del teclado del móvil, o el dictado de Windows, que escribe lo que dices en cualquier casilla. No lo hace ResidApp sino el fabricante (Google, Apple o Microsoft), a veces en sus servidores. |
| Voz del aparato | La voz sintética del propio móvil u ordenador. Algunas leen el texto en el aparato y otras lo mandan al fabricante; aquí solo se usarían las primeras. |
| Esquema estricto | Plantilla que obliga al modelo a contestar solo con los apartados previstos: la respuesta, las fichas en que se basa y si la ha encontrado. |
| Prompt | Las instrucciones fijas que se dan al modelo con cada pregunta. |
| Tokens | Trozos de palabra con los que el proveedor cuenta lo que se le manda y lo que contesta. Es lo que se paga. |
| Inventar («alucinar») | Cuando el modelo contesta algo con seguridad aunque no esté en lo que se le ha dado. |
| Retención cero | Modo en que el proveedor no conserva lo que se le envía, una vez que ha contestado. |
| Passkey | Forma de entrar con la huella, la cara o el PIN del aparato, sin contraseña. |

## 1. Resumen

- **Qué es.** «Pregunta a ResidApp». Se pregunta hablando, con el micrófono de la página, o escribiendo. La aplicación contesta en pantalla y en voz alta. Hay dos clases de pregunta, cada una con su motor:
  - «¿Cómo se hace…?»: el motor de documentación contesta desde la Guía por perfil, citando siempre sus fichas.
  - «¿Qué pasa…?»: el motor de datos contesta solo preguntas de un catálogo cerrado. Contesta la propia aplicación, con sus consultas y con los permisos de quien pregunta. Ninguna IA ve los datos.

  Encima va una capa de voz común: pulsar para hablar, ver lo que se ha entendido y oír la respuesta. Es la pieza que después pasaría a la aplicación.
- **Por etapas. Las respuestas, primero sin IA.**
  1. **Documentos de CJ, para CJ y Orlando.** La documentación, unas pocas preguntas de estado sobre los propios documentos y la voz. El micrófono de la página usa la transcripción de Voxtral, como el dictado; hasta que se cumplan sus requisitos, se escribe o se usa el dictado del teclado.
  2. **Plataforma, dentro de la aplicación.** «¿Qué requiere atención?» y «¿Cómo van los accesos?», y las fichas de Plataforma, también con voz.
  3. **Solo si lo medido lo justifica:** respuestas redactadas por la IA a las preguntas de documentación.

  Después vendrían los perfiles de los centros; eso no se propone ahora.
- **Por qué este orden.**
  - Documentos de CJ no tiene residentes ni centros, solo entran CJ y Orlando, y producción no lo lleva (ADR 0014, el del entorno de producción).
  - Plataforma tampoco ve residentes, la usa una sola persona y sus preguntas son pocas y concretas. Además es la primera pieza real dentro de la aplicación: lo que se aprenda ahí vale para los demás perfiles.
  - Usar en la etapa 1 la misma transcripción que usará la aplicación hace que lo medido valga para ella.
- **Lo que no demuestra:** que el personal de planta lo use, ni cómo funciona la voz con ruido, auricular y residentes delante. Eso sigue en `tools/prueba-voz/` y en un piloto.
- **Los riesgos principales.**
  - Que un caso «inventado» de CJ parta de un paciente real; CJ es médico en activo.
  - Que la voz de quien pregunta, o la de otros que estén cerca, llegue a Mistral.
  - Que Plataforma, que llegará a producción, diga en voz alta algo que señale a una persona.
  - Que una respuesta hablada diga «no hay nada» cuando en realidad no se ha podido leer.

  El apartado 5 dice cómo se evita cada uno.
- **Antes de activar el micrófono hacen falta:**
  - un ADR que amplíe el 0011 con el uso «transcribir preguntas habladas, sin datos de residentes»;
  - el entrenamiento desactivado en la cuenta de Mistral, y comprobado;
  - la dirección europea de Mistral, fija en el código de la página (ofrece Voxtral: comprobado el 2026-12-23), y pedir la retención cero;
  - la aceptación por escrito de CJ para su voz.

## 2. Qué se podrá preguntar

### 2.1 «¿Cómo se hace…?» (motor de documentación)

Ejemplos inventados:

| Tipo | Ejemplo | Qué contestaría |
| --- | --- | --- |
| «¿Cómo…?» | «¿Cómo aviso al médico de que una residente está peor?» | Lo que dice la ficha de escalar a Medicina (ENF-08): sus pasos y a quién le llega. |
| «¿Quién…?» o «¿Qué pasa si…?» | «¿Quién decide si la familia se entera de una caída?» | Que se decide al cerrar el evento, desde Enfermería (ENF-07) o Medicina (MED-09). |
| De Plataforma | «¿Cómo activo el dictado en un centro?» | La ficha PLA-09, con sus pasos. |
| Caso inventado | «Una residente se ha caído en el baño y se queja de la cadera; la auxiliar lo anota. ¿Qué pasa después y quién se entera?» | La cadena de fichas, ver debajo. |

La cadena de fichas del caso inventado:

- La Auxiliar lo registra como cambio prioritario («Caída, lesión o traumatismo», AUX-06).
- Le llega a la bandeja prioritaria de Enfermería (ENF-04).
- Enfermería valora, decide y, si hace falta, escala a Medicina (ENF-05, ENF-06 y ENF-08).

La página no diría qué hacer clínicamente.

**Lo que no contestaría:**

- **Consejo clínico** («¿Qué le doy para el dolor?»). Diría lo mismo que la Guía: ResidApp no diagnostica ni sustituye los protocolos del centro.
- **Datos de residentes.** Ninguno de los dos motores los ve.
- **Valores clínicos.** Si se pregunta por uno (a partir de qué temperatura sale como alterada), diría dónde se fija (DIR-14), nunca una cifra que no esté en la ficha.
- **Lo que no está en la documentación.** Diría «No lo encuentro en la documentación de ResidApp» y enseñaría las fichas más cercanas. Nunca lo inventaría.

### 2.2 «¿Qué pasa…?» (motor de datos)

| Dónde | Quién | Pregunta del catálogo | De dónde sale la respuesta |
| --- | --- | --- | --- |
| Documentos de CJ | CJ | «¿Qué me queda por contestar?» | Los documentos con preguntas y cuántas lleva contestadas en cada uno («N de M»), lo mismo que ya cuenta el aviso a Orlando. |
| Documentos de CJ | CJ | «¿Dónde hay notas de ingeniería?» | Los documentos que tienen notas publicadas. |
| Documentos de CJ | Orlando | «¿Qué ha contestado CJ?» | En qué documentos ha respondido, cuántas preguntas lleva en cada uno y la fecha del último cambio. Nunca el contenido de sus respuestas. |
| Plataforma (aplicación) | Plataforma | «¿Qué requiere atención?» | Lo mismo que «Requiere atención» en «Centros» (PLA-18), con un enlace a cada pantalla. |
| Plataforma (aplicación) | Plataforma | «¿Cómo van los accesos?» | Lo del panel de servicio (PLA-19): cuentas bloqueadas, entradas correctas e intentos fallidos, y cuántas cuentas tienen passkey. |

Las cinco las decidió Orlando el 2026-12-22. «¿Qué ha contestado CJ?», con los límites de la lectura de privacidad: solo documentos, «N de M» y fecha del último cambio, sin hora ni frecuencia, informando a CJ y sin usarla para evaluarle.

**Reglas del motor de datos:**

- **La misma consulta que la pantalla.** Usa el mismo servicio y los mismos permisos que la pantalla de la que sale. Así, lo que dice la voz y lo que enseña la pantalla no pueden contar cosas distintas, y una prueba lo comprueba. No abre ningún acceso nuevo.
- **La voz dice lo mismo que la pantalla, o menos; nunca más.** Lo que pueda señalar a una persona se dice «míralo en pantalla». Pasa con un nombre, pero también con un recuento de 1 en un centro pequeño, como «1 cuenta bloqueada».
- **Si la consulta falla, se dice.** Por ejemplo: «No se ha podido consultar lo que requiere atención. Vuelve a intentarlo.». Nunca «No hay nada que requiera atención». En una respuesta hablada es el error más peligroso, porque no hay pantalla que lo desmienta. La pantalla de «Requiere atención» ya distingue «no se ha podido leer» de «no hay nada», y la voz lo hereda. Cada pregunta del catálogo lleva su prueba funcional con la lectura fallando (regla de fallos de lectura de `CLAUDE.md`).
- **Reconocer la pregunta, sin IA.** Con dos o tres preguntas por sitio bastan palabras clave y una lista de equivalencias. El catálogo no admite nombres dentro de la pregunta (ni «en la residencia X»): si algún día hace falta elegir un centro, se elige de una lista, no se dicta. Si no reconoce la pregunta, contesta «No sé contestar eso todavía. Puedo contestarte: …» y enseña la lista.
- **Las respuestas son plantillas.** Frases fijas con huecos, en español y versionadas en git, como las fichas de la Guía. Ninguna IA redacta una respuesta de datos, y ninguna respuesta de datos va a Mistral.

## 3. Dónde y por qué

### 3.1 Documentos de CJ (CJ y Orlando)

- **CJ es una sola persona** y ya conoce la aplicación: sus preguntas no son las de una auxiliar recién llegada.
- **La clave es compartida.** La de «Documentos de CJ» es un freno de la fase de desarrollo, no una autenticación de verdad (`docs/pendientes-cj/README.md`, «La clave»). La página no sabe quién pregunta: la primera vez se elige «Soy CJ» o «Soy Orlando», y esa marca va con lo que se guarde. Es una etiqueta que cualquiera de los dos puede elegir, no una identificación, así que no da ni quita nada. Quien tenga la clave podría gastar llamadas a Mistral: por eso hay un límite de peticiones y un interruptor (apartado 5).
- **La Guía sale de la sesión.** Desde el 2026-12-15, por decisión de Orlando, la Guía solo se ve con la sesión iniciada, para protegerla de la competencia. Este laboratorio enseña el texto completo de las fichas con la clave de CJ. Orlando lo aceptó el 2026-12-22, porque esa clave solo la tienen CJ y Orlando, que ya ven la Guía con su sesión. En la etapa 3 se mandarían además trozos de la Guía a Mistral: eso es otra decisión (apartado 9).

### 3.2 Plataforma (dentro de la aplicación)

- **A favor.**
  - Tiene una sola persona usuaria, que entra con su passkey.
  - No ve residentes ni contenido clínico.
  - Sus dos preguntas salen de pantallas que ya existen.
  - Es la primera pieza real dentro de la aplicación.
- **Cuidado.** Llegará a producción con centros reales. Lo que diga en voz alta serán recuentos y nombres de centros, y un recuento de 1 puede señalar a una persona del personal. Por eso:
  - la voz dice lo mismo que la pantalla o menos;
  - solo la voz del aparato;
  - ninguna IA en las respuestas;
  - no guarda nada.

  Además, cambia texto visible de la aplicación, así que necesita su ficha en la Guía de Plataforma y su apartado en el Manual (agente `doc-usuario-residapp`).

### 3.3 La alternativa: la Guía de la aplicación para todo el personal

El buscador de documentación, que no usa IA, podría ir más adelante a la Guía de la aplicación (`/Guia`) para todo el personal. Sería una decisión aparte, con su propia lectura de privacidad, porque allí sí escribiría gente que trabaja con residentes reales.

## 4. De dónde salen las respuestas

**Motor de documentación:**

| Fuente | Qué tiene | Cómo se usaría |
| --- | --- | --- |
| Guía por perfil (`src/ResidApp.Web/Guia/*.json`) | 180 fichas (19 de Plataforma), 872 dudas resueltas y 44 términos de glosario. Está revisada para la versión 0.5.0, la actual. | Fuente principal. Una prueba automática (`GuiaDerivaTests`) comprueba que sus permisos, rutas, botones, campos y mensajes siguen existiendo en el código. Cada ficha trae ya una lista de palabras clave que hoy no usa ningún buscador. |
| Manual de usuario, «Flujo de trabajo» y «Acceso y sesión» | Unos 600 KB de páginas | Son más largos y no están ordenados por tarea. Segundo paso, si la Guía se queda corta. |
| `docs/flujos-clinicos/` | Los procesos asistenciales que fijó CJ | Mandan sobre todo lo demás, pero no van en el paquete de la aplicación. Quedan fuera de las primeras etapas. |

Entre todo suman unos 1,4 MB de texto con sus marcas. Mandarlo entero con cada pregunta sería lento y caro, y puede que no quepa en lo que el modelo lee de una vez (**[A verificar]**). Por eso el buscador elige primero unas pocas fichas y solo esas se usan.

Una respuesta es tan buena como la documentación de la que sale. Si una ficha se queda atrás respecto a la aplicación, la respuesta también. El botón «No me ha servido» sirve para detectarlo.

**Motor de datos:**

- En Documentos de CJ, la carpeta del servidor con las respuestas de CJ y la lista de documentos. Solo recuentos, fechas y nombres de documentos, nunca el contenido de las respuestas.
- En Plataforma, los mismos servicios que llenan «Requiere atención» y el panel de servicio.

## 5. Las etapas

### Etapa 1: Documentos de CJ, para CJ y Orlando (respuestas sin IA)

- **Dónde está.** Una cuarta tarjeta en el índice de «Documentos de CJ», «Pregunta a ResidApp», que abre una página con un botón de micrófono y una casilla de texto.
- **La primera vez:**
  - «Soy CJ» o «Soy Orlando»;
  - una explicación breve con la casilla «Lo he leído», que dice:
    - quién es el responsable;
    - qué se guarda, cuánto tiempo y cómo borrarlo;
    - que el fichero lleva preguntas de los dos y no son privadas entre ellos;
    - que lo lee también la sesión de análisis con IA (Claude), después de bajarlo;
    - que la voz se transcribe en Mistral;
    - qué puede consultar Orlando de su actividad (la pregunta «¿Qué ha contestado CJ?» y el aviso por correo que ya recibe).
- **Aviso fijo, junto al micrófono y a la casilla,** con ejemplos: «Pregunta o cuenta un caso inventado: "una residente", sin nombres, iniciales, edades exactas, fechas, habitaciones ni el nombre de tu hospital. Si te viene a la cabeza un paciente real, cambia el caso entero, no solo el nombre. No lo uses con gente cerca ni en el hospital.»
- **Preguntar hablando, con Voxtral** (decidido por Orlando el 2026-12-22; la forma de grabar, el 2026-12-23).
  - Al pulsar «Hablar», la página graba; al pulsar «Parar y enviar», manda el audio al servidor, que lo pasa a texto con Voxtral y no lo guarda. «Descartar» lo suelta sin enviar nada. Al minuto, la grabación se para y pregunta «Enviar» o «Descartar».
  - La página enseña lo que ha entendido, y se puede corregir o borrar antes de buscar.
  - Sobre ese texto se aplican el límite de longitud y la comprobación de DNI y teléfonos, como si se hubiera escrito.
  - No usa las piezas del dictado: tiene su propio cliente de Mistral, su clave y la dirección europea fija en el código, para no heredar por descuido la clave o la dirección del dictado (ADR 0022, apartado 2).
  - **Requisitos antes de activarlo:** las condiciones de encendido del [ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md). Hasta entonces, el botón no aparece y se escribe o se usa el dictado del teclado. Entre ellas:
    - la aceptación de CJ por escrito, aparte, para su voz;
    - el entrenamiento desactivado en la cuenta de Mistral, y comprobado;
    - la dirección europea, fija en el código de la página, y la transcripción probada contra ella con voz sintética (hecho el 2026-12-23);
    - la retención cero, pedida a Mistral. Si la niega, el micrófono se enciende igualmente en desarrollo, si CJ lo acepta sabiendo que Mistral puede conservar lo enviado (decidido por Orlando el 2026-12-22);
    - una clave de Mistral solo para esta página, con su tope de gasto (decidido por Orlando el 2026-12-22);
    - el responsable decidido y su registro de actividades.
  - **Además:** sin guardar el audio, sin identificar a quien habla, con un límite de peticiones y un tope diario propios, y con un interruptor propio apagado por defecto. El procedimiento de corte global del dictado se actualiza para contar con esta página y su clave.
- **Oír la respuesta: la voz del aparato.**
  - Solo con una voz que funcione en el propio aparato, comprobado en el código, porque algunas voces del navegador mandan el texto al fabricante. Si no hay ninguna, no se ofrece la lectura.
  - Si se ha preguntado hablando, la respuesta se lee sola, y se puede parar. Si se ha escrito, se lee al pulsar «Escuchar». La de «¿Qué ha contestado CJ?», solo al pulsar «Escuchar» (decidido por Orlando el 2026-12-22).
  - **Qué lee.** Las respuestas de datos, su plantilla. Las de documentación, primero lo encontrado: «He encontrado tres fichas. Una: cómo escalo un evento a Medicina. Dos: …». Al elegir una ficha, lee sus pasos.
- **Qué contesta.**
  - A una pregunta del catálogo de datos (apartado 2.2), su plantilla.
  - A cualquier otra, las 3 fichas que mejor encajan, cada una con su pregunta, sus pasos y a quién le llega después, y un enlace para abrirla en la aplicación (pide entrar).
- **Opinión.** «Me ha servido» o «No me ha servido», con un comentario si se quiere.
- **Qué se guarda** (decidido por Orlando el 2026-12-22):
  - solo cuando se da la opinión: la pregunta (el texto, nunca el audio), quién pregunta (CJ u Orlando), los códigos de las fichas enseñadas o la pregunta del catálogo, la opinión y la fecha;
  - sin hora, sin la dirección de internet del aparato y sin sesión;
  - en un fichero propio de la carpeta del servidor de las respuestas de CJ, fuera del repositorio, sin la copia «anterior» que guardan las respuestas, para que borrar sea borrar de verdad;
  - con botones «Quitar» y «Quitar todas» desde la primera versión;
  - la copia que Orlando baja para analizarlas se borra al cerrar cada tanda y, como máximo, a los 30 días (decidido por Orlando el 2026-12-22);
  - hasta cerrar el análisis de esta etapa y, como máximo, 6 meses. Las de CJ se borran también si termina su colaboración;
  - antes de guardar, el servidor busca DNI o NIE, teléfonos, correos y números largos, y si encuentra alguno no guarda.
- **Límite de longitud: 600 caracteres** (decidido por Orlando el 2026-12-22), escritos o transcritos. Son unas 100 palabras, unos 40 segundos hablando (a medir): cabe un caso inventado, pero no un historial.
- **Si algo falla,** la página lo dice, en pantalla y en voz alta:
  - «No se ha podido buscar…», «No se ha podido consultar…» o «No se ha podido entender el audio…», siempre con «Vuelve a intentarlo.»;
  - nunca «No hay resultados» ni «No hay nada».
- **Cómo se construye.** Es código nuevo y sigue las reglas de siempre: PR, pruebas y una prueba con cada lectura fallando.
- **Lo guardado no circula.** Ninguna pregunta pasa al repositorio (es público), a pruebas ni a incidencias sin que una persona la reescriba. Si se cuela un caso real, se sigue el procedimiento de la lectura de privacidad (apartado 4), que se añadirá al protocolo de brechas.

**Qué deja:**

- un banco de preguntas reales, cada una con si sirvió o no, que dice si hace falta que la IA redacte (el ADR 0011 pide demostrar que lo hecho sin IA no basta);
- las primeras medidas de la voz:
  - cuánto se tarda desde soltar el botón hasta oír la respuesta;
  - cuántas transcripciones hay que corregir, sobre todo con vocabulario clínico;
  - cuánto puede durar una respuesta hablada para que se entienda;
  - si los códigos de ficha y los nombres de botón se entienden de oído.

**Indicio medido hoy.** Lo medí con una prueba desechable, que no se guarda, con un buscador como el de esta etapa:

- **Las 872 dudas de las fichas, usadas como preguntas** (buscando sin ellas, para que no se encuentren a sí mismas). Su ficha sale entre las 3 primeras en el 76 % y la primera en el 52 %. Es una cifra optimista, porque las dudas usan las mismas palabras que su ficha.
- **15 preguntas escritas con palabras de planta** (las escribí yo, no CJ). Alguna ficha buena sale entre las 3 primeras en 9 de 15, y la primera en 2 de 15. Falla cuando la pregunta no usa las palabras de la aplicación: «avisar al médico» por escalar a Medicina, «mandar al hospital» por derivar a Urgencias, «la tensión» por las constantes.
- **El caso inventado de la caída.** De las 5 fichas de la cadena esperada sale 1.

Conclusión provisional:

- El buscador sirve para parte de las preguntas «¿Cómo…?» si enseña varias fichas.
- No sirve para los casos inventados.
- Una lista de equivalencias sin IA («médico» → Medicina, «hospital» → Urgencias, «pastillas» → medicación), alimentada con las preguntas que fallen, puede mejorar lo primero.
- Lo segundo es lo que justificaría que la IA redacte.

Lo que decide es lo que se mida con las preguntas de CJ y de Orlando, no esta prueba.

### Etapa 2: Plataforma, dentro de la aplicación (sin IA)

- **Dónde está.** Una pantalla o una tarjeta más de Plataforma, con su sesión.
- **Qué contesta.**
  - «¿Qué requiere atención?» y «¿Cómo van los accesos?», con las reglas del motor de datos (apartado 2.2).
  - Lo demás, con el buscador de documentación sobre las 19 fichas de Plataforma.
- **Condiciones de la lectura de privacidad:**
  - **La voz dice lo mismo que la pantalla o menos.** Los recuentos se dan del servicio entero y de 7 días cerrados, sin «hoy». Lo que apunte a una sola persona o a un centro pequeño se dice «míralo en pantalla».
  - **Leer en voz alta solo al pulsar «Escuchar»,** nunca al abrir ni al contestar. Plataforma puede tener gente cerca.
  - **Solo voces del aparato,** comprobado en el código. Aquí no sería una pregunta, sino la respuesta, con nombres de centros y el estado de sus cuentas.
  - **No guarda nada:** ni preguntas, ni opiniones, ni audio. Guardarlas sería un registro de qué mira el operador de cada centro, y el panel ya dice que no se guarda nada. Lo que se aprenda de la voz sale de la etapa 1.
  - **Antes de datos reales,** se decide lo que ya bloquea el panel de servicio (`docs/privacidad/antes-de-datos-reales.md`, apartado 21, puntos 1 y 2): el plazo del registro de entradas (`eventos_acceso`) y la cifra mínima a partir de la cual se enseña cada número. Con la voz pesan más, porque no hay pantalla que lo desmienta.
  - **Documentación:**
    - una frase en la política de privacidad, en «Cifras del servicio» (`Privacy.cshtml`): también pueden leerse en voz alta en el aparato de quien las consulta, sin guardar ni enviar el audio;
    - anotarlo en el registro de actividades de ResidApp;
    - la ficha en la Guía de Plataforma y el apartado en el Manual.

    El contrato con los centros no cambia mientras la voz sea la del aparato y nadie mande audio de Plataforma a un tercero.
- **El micrófono, por decidir (apartado 9).** O se pregunta con el dictado del sistema, que no es un tratamiento de ResidApp, o con Voxtral. En este caso Mistral pasaría a ser un encargado más en el contrato con los centros, y haría falta una lectura de privacidad nueva.
- **El [ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md),** el propio de «Pregunta a ResidApp» (decisión 10, como recomendaba también la lectura de privacidad), vale también para esta etapa y deja sus reglas como obligatorias. Es la primera interfaz de conversación dentro de la aplicación. Fija los dos motores, el catálogo cerrado, la regla de que la voz no dice más que la pantalla, la voz del aparato y la transcripción.

### Etapa 3: respuesta redactada con IA (solo si lo medido lo justifica)

*Construida el 2026-12-24 según el [ADR 0023](../decisiones-arquitectura/0023-pregunta-a-residapp-con-ia.md), que manda sobre lo que sigue. Lo que cambia: contesta siempre al pulsar «Preguntar», sin botón ni casilla; lee también el Manual, «Flujo de trabajo» y «Acceso y sesión»; un modelo elige qué leer y otro redacta; y no se ofrece dar la opinión sobre la respuesta.*

Solo para el motor de documentación. El motor de datos nunca usa IA para contestar: sus respuestas son plantillas. Y ninguna IA entra en Plataforma sin una lectura de privacidad nueva.

- **Un botón que pulsa quien pregunta.** Debajo de las fichas encontradas aparece «Redactar una respuesta». Nunca se manda nada a Mistral solo. Es lo que recomendó la lectura de privacidad del canal de sugerencias: la IA, como un botón que la persona pulsa tras un aviso, no como un paso automático (`docs/privacidad/canal-sugerencias-fallos-lectura-dpo.md`, H1).
- **Una casilla cada vez,** antes de mandar: «Es un caso inventado y no hay datos de nadie real». Obliga a un gesto consciente.
- **Una comprobación sin IA antes de mandar.**
  - DNI o NIE, teléfonos, correos y números largos bloquean el envío. La página lo dice empezando por «No se ha enviado nada» y pide quitarlos.
  - Una edad con «años», una fecha completa o palabras como «planta» o «cama» avisan, pero no bloquean.
  - Los nombres no se pueden detectar de forma fiable: ahí protegen el aviso, la casilla y el cuidado de quien pregunta.
- **Qué va a Mistral.** Solo la pregunta y el texto de las fichas encontradas, unas pocas (por ejemplo, hasta 8). Nada más: estas preguntas no tienen residentes. Sin el texto de las fichas el modelo no tendría de dónde sacar la respuesta, así que mandar trozos de la Guía es condición de esta etapa (apartado 9).
- **Cómo contesta el modelo.** Con un esquema estricto: la respuesta, los códigos de las fichas que ha usado y si ha encontrado la respuesta. El servidor comprueba que cada código citado esté entre las fichas enviadas. Si cita otra, descarta la respuesta y lo dice: «No se ha podido redactar una respuesta fiable; mira las fichas de debajo.»
- **Pensada también para oírse.** Una versión corta para la voz, además de la de pantalla.
- **Qué se ve.**
  - Al abrir la página: «Hablas con una IA».
  - Con la respuesta: «Redactado con IA a partir de estas fichas. Puede equivocarse: compruébalo en ellas.», la respuesta, las fichas y los botones «Me ha servido» y «Está mal».
  - La respuesta no se guarda.
- **Piezas.**
  - Se reutilizan dos piezas del dictado. `IStructuredGenerator` es un puerto: dice que hace falta una respuesta con plantilla, sin decir qué proveedor la da. `MistralClient` es lo que habla con Mistral. No hace falta un puerto nuevo de conversación libre, que el ADR 0011 dejó sin crear.
  - Un prompt nuevo en `src/ResidApp.IA/Prompts/`, versionado en git como el del dictado.
  - El mismo límite de peticiones, tope diario e interruptor de la etapa 1.
  - En Documentos de CJ, la función no existe en producción, porque `/pendientes-cj` va fuera de su paquete (ADR 0014). La clave de Mistral sí estará allí, para el dictado.
  - El registro, sin contenido: `MistralClient` ya anota el modelo, los tokens, el tiempo y el servidor, nunca el texto. Con esos tokens se mide el coste.
- **Una prueba de precisión antes de enseñarla**, como la del dictado (`tools/PruebaDictado`), con el banco de la etapa 1 y las dudas de las fichas. Mide:
  - cuántas respuestas citan las fichas correctas;
  - cuántas veces dice con honradez «no lo encuentro».

  Y tiene un criterio de parada sin margen: ninguna respuesta puede inventar un botón, una pantalla, un permiso o un valor clínico.
- **Los casos inventados.** Si el buscador no encuentra la cadena de fichas (el indicio de la etapa 1 dice que no), hay dos salidas, a decidir con lo medido:
  - (a) el modelo parte primero el caso en pasos y el buscador busca cada paso (dos llamadas);
  - (b) una búsqueda por significado en lugar de por palabras (la puerta 2 que el ADR 0011 dejó aplazada, con su propio ADR).

Lo que no enseña ninguna etapa: el ruido de una planta, el auricular, la voz de los residentes y el móvil en el bolsillo. Eso sigue en `tools/prueba-voz/` (ver su `RELEVO.md`) y en un piloto en planta.

### Después: los perfiles de los centros

No se propone ahora. Antes harían falta:

- lo pendiente de la voz, según lo decidido el 2026-12-09 (`contraste-voz-y-simulador.md`, apartado 6): Auxiliar y Enfermería primero, solo castellano, el módulo `DICTADO_VOZ` ampliado y su ficha de privacidad nueva;
- el ADR 0009 (dictado y NFC). Los valores clínicos se confirman siempre en pantalla, no por respuesta hablada. Para datos de salud, la transcripción es de Voxtral y no del navegador, igual que en la etapa 1. Leer valores en voz alta necesita la prueba del auricular, y reabrir ese ADR con `dpo-residapp` y CJ (decisión del 2026-12-09);
- una lectura de privacidad nueva, porque allí habría residentes reales y personal que decide;
- el visto bueno de CJ.

Lo que estas etapas dejarían hecho:

- los dos motores y la capa de voz, con la misma transcripción;
- el banco de preguntas y el buscador medido;
- el catálogo cerrado con sus pruebas;
- las primeras medidas de la voz.

Es la idea que ya se decidió para el asistente: «responder primero con el catálogo de la Guía y solo después, si hace falta, con IA» (`contraste-interfaz-de-voz.md`, apartado 2).

## 6. Reglas que hay que respetar

- **ADR 0011 (IA).**
  - Hoy el dictado es el único uso de IA aprobado.
  - El micrófono de la etapa 1 necesita ampliarlo con «transcribir preguntas habladas, sin datos de residentes». Lo hace el ADR 0022 (decisión 10).
  - La etapa 3 necesita otro caso de uso: «contestar sobre el funcionamiento de ResidApp a partir de su documentación de usuario». Por prudencia, con el visto bueno de CJ, porque los casos inventados rozan lo clínico.
  - El 0011 dice también que la IA pasará a un proyecto propio «si llega un segundo caso de uso». Orlando decidió separarla como primer paso de la construcción de la etapa 1 (ADR 0022).
  - Las respuestas de las etapas 1 y 2 no usan IA.
- **ADR 0006 (Plataforma).** No ve residentes ni contenido clínico. El motor de datos reutiliza sus pantallas, así que no abre ningún acceso nuevo.
- **ADR 0009 (voz).** Solo obliga a confirmar los valores clínicos en pantalla. Ni Documentos de CJ ni Plataforma confirman valores clínicos, así que no hace falta reabrirlo hasta llegar a los perfiles de los centros. Su elección de Voxtral, y no del reconocimiento del navegador, es la misma de la etapa 1.
- **Valores clínicos.**
  - Nunca se inventan: el motor de documentación contesta solo con lo que dicen las fichas.
  - Si se pregunta por un valor, dice dónde se fija, no una cifra.
  - El prompt de la etapa 3 lo prohíbe y la prueba de precisión lo vigila.
- **ResidApp no diagnostica** (`docs/producto/vision-general.md` y `alcance.md`). La página lo dice y no da consejo clínico. Según la lectura de privacidad, eso es también lo que la mantiene lejos de ser un producto sanitario.
- **Reglamento de IA.** Cuando una IA redacte, se dice que se habla con una IA desde la primera vez. La lectura deja a verificar si alcanza a una herramienta interna de pruebas, pero el aviso cuesta poco.
- **Nada de esto sirve para evaluar a nadie:** ni el banco de preguntas, ni la pregunta «¿Qué ha contestado CJ?».
- **Fallos de lectura.** Si una búsqueda, una consulta, una transcripción o una redacción fallan, se dice («No se ha podido… Vuelve a intentarlo.»), en pantalla y en voz alta. Nunca se dice que no hay nada.
- **Producción.** `/pendientes-cj` no va a producción (ADR 0014). Plataforma sí irá: se decide cuándo (apartado 9).
- **Interfaz.**
  - En español y revisada en claro y en oscuro.
  - En Documentos de CJ, con el estilo de sus demás páginas.
  - En Plataforma, con la guía visual del proyecto (`docs/bocetos-pantallas/guia-diseno-sistema-visual.md`).

## 7. Lo que dice la lectura de privacidad

Resumen de [preguntar-a-residapp-lectura-dpo.md](../privacidad/preguntar-a-residapp-lectura-dpo.md). Es un borrador del agente `dpo-residapp`, no un dictamen. Sus apartados 1 a 9 leen la primera versión de la propuesta, que solo tenía a CJ. El 10 amplía la lectura a Orlando y Plataforma.

**Equivalencias.** La lectura habla de «fases» y esta propuesta de «etapas»:
- su fase 1 es la etapa 1;
- su fase 2 (Mistral redacta) es la etapa 3;
- su fase 3.3, voz a Mistral, es el micrófono de la etapa 1, que Orlando decidió el 2026-12-22 después de la lectura. Las condiciones de esa fase 3.3 están recogidas en la etapa 1.

| Parte | Veredicto |
| --- | --- |
| Buscador y guardar preguntas (etapa 1) | Admisible con condiciones: aviso fijo, aceptación escrita de CJ, guardar poco y poder borrarlo de verdad |
| Micrófono con Voxtral (etapa 1) | Admisible con condiciones más estrictas: dirección europea, retención cero, sin guardar el audio ni identificar a quien habla, aceptación escrita aparte |
| Oír con la voz del aparato | Admisible, solo con voces que no salen del aparato |
| Respuesta redactada por Mistral (etapa 3) | Admisible con condiciones, con un ADR antes |
| Orlando como usuario | Admisible: «Soy…» es una etiqueta, y hay que decirle a CJ que el fichero no es privado entre los dos |
| «¿Qué ha contestado CJ?» | Admisible con condiciones: es un seguimiento de CJ, aunque el aviso por correo ya cuenta lo mismo. Se le informa, se limita a documentos, «N de M» y fecha, y no sirve para evaluarle |
| Plataforma en producción (etapa 2) | Admisible con condiciones, y no antes de decidir la cifra mínima y el plazo del registro de entradas |

Ninguna vale con datos reales de residentes.

- **Responsable.** Orlando, para su propio proyecto, como en el aviso por correo a CJ. CJ es un tercero cuyos datos trata Orlando. Mistral sería encargado de Orlando, no de ninguna residencia. En Plataforma, en cambio, ResidApp trata los datos de las cuentas por encargo de cada centro. La autoridad sería la AEPD (Agencia Española de Protección de Datos); está a verificar si cambia según cómo actúe Orlando.
- **Base jurídica.** Interés legítimo, o un acuerdo de colaboración con CJ. Para lo opcional (guardar preguntas, la voz y la IA), además su aceptación por escrito, por separado para cada una. Basta un mensaje, como en el aviso por correo.
- **Información a CJ, antes del primer uso:** lo de la primera vez de la etapa 1, y que contar un caso real puede comprometerle a él frente a su hospital. El alcance de su secreto profesional queda para un abogado.
- **Lo que no basta solo.** La comprobación de DNI, teléfonos y correos detecta formatos, no lo que identifica a alguien en un caso clínico: una edad, una fecha, una unidad o una combinación de sucesos. Por eso se suman:
  - el límite de longitud;
  - el aviso con ejemplos;
  - la casilla de «es inventado»;
  - el procedimiento si se cuela uno.
- **Lo que chocaba con lo ya escrito, y cómo queda aquí:**
  - **La Guía, protegida con sesión.** Lo decidió Orlando (apartado 3.1).
  - **Las voces del navegador.** Algunas mandan el texto fuera del aparato; solo se usan las que no lo hacen.
  - **El dictado del sistema.** Pasa por el fabricante; queda solo como alternativa mientras el micrófono no esté activo.
  - **El buscador para todo el personal.** Necesitaría su propia lectura (apartado 3.3). Además, la política de privacidad dice que Mistral interviene solo en los centros con dictado: habría que revisarla si se construye.
  - **«CJ no tiene que leerlo».** Corregido en «Para quién».
- **La etapa 2 no necesita una evaluación de impacto nueva** (suposición de la lectura): mismos datos y misma finalidad que el panel de servicio.
- **A verificar por una persona:**
  - el texto vigente del contrato de Mistral (entrenamiento, retención cero, región, modelos y empresas que subcontrata);
  - el secreto profesional de CJ;
  - si Orlando, al recibir por descuido un dato real, debería valorar una notificación;
  - los artículos del Reglamento de IA que podrían alcanzar a una herramienta interna;
  - qué móvil usa CJ y qué voces locales trae cada navegador;
  - si Azure hace copias de seguridad de la carpeta de preguntas;
  - si CJ conoce el aviso por correo a Orlando;
  - si el panel de servicio consta ya en el registro de actividades de ResidApp.

## 8. Riesgos

| Riesgo | Cómo se reduce |
| --- | --- |
| Una respuesta hablada dice «no hay nada» cuando no se ha podido leer | Un fallo se dice siempre, en pantalla y en voz alta. Una prueba funcional con cada lectura fallando. |
| Lo que cuenta la voz y lo que enseña la pantalla no coinciden | La misma consulta que la pantalla, y una prueba que lo compara. |
| La voz de Plataforma señala a una persona (un nombre, o un recuento de 1) | La voz dice lo mismo que la pantalla o menos. Lo que apunte a una persona: «míralo en pantalla». Solo la voz del aparato, y solo al pulsar «Escuchar». |
| La voz de quien pregunta, o la de quien esté cerca, llega a Mistral | Se graba solo entre «Hablar» y «Parar y enviar», como mucho un minuto, y «Descartar» no envía nada; aviso de no usarlo con gente cerca ni en el hospital, sin guardar el audio, dirección europea y retención cero. |
| CJ cuenta un caso real por descuido | Aviso con ejemplos, límite de longitud, la transcripción a la vista antes de buscar y comprobación sin IA antes de guardar o mandar. En la etapa 3, además, la casilla de «es inventado». Si se cuela uno, se sigue el procedimiento de la lectura (apartado 4). Lo guardado se borra de verdad. |
| Alguien con la clave de CJ gasta llamadas a Mistral | Límite de peticiones, tope diario e interruptor apagado por defecto. |
| Alguien da por cierta una respuesta equivocada y decide algo con ella | Cada respuesta de documentación va con sus fichas y con «compruébalo». «Está mal» queda anotado. Las decisiones de producto de CJ siguen yendo por sus documentos de preguntas. |
| La Guía sale de la sesión: con la clave de CJ y, en la etapa 3, hacia Mistral | Lo primero lo aceptó Orlando. Lo segundo lo decide antes de la etapa 3, con el entrenamiento desactivado. |
| La Guía se queda atrás respecto a la aplicación | La respuesta dice con qué versión se revisó la Guía. «No me ha servido» lo detecta. El agente `doc-usuario-residapp`, que revisa la documentación de usuario, ya vigila la Guía. |
| La página se desliza hacia el consejo clínico | La página lo rechaza. En la etapa 3, el prompt también, y la prueba de precisión tiene criterio de parada. |

## 9. Decisiones

**Decididas por Orlando el 2026-12-22:**

1. Seguir con la propuesta, con las respuestas primero sin IA.
2. Enseñar el texto completo de las fichas con la clave de CJ (apartado 3.1).
3. Guardar las preguntas solo cuando se da la opinión («Me ha servido» o «No me ha servido»).
4. Ampliar el alcance: antesala de la voz de la aplicación y consultas también para Orlando y Plataforma, con el motor de datos y la voz desde la primera etapa.
5. Primer catálogo de Plataforma: «¿Qué requiere atención?» y «¿Cómo van los accesos?».
6. Plazo: hasta cerrar el análisis de la etapa 1 y, como máximo, 6 meses. Las de CJ, también al terminar su colaboración.
7. Límite de 600 caracteres por pregunta, escrita o transcrita.
8. Se pregunta con el micrófono de la página, y la voz la pasa a texto Voxtral, como en el dictado. Antes de activarlo:
   - el ADR;
   - el entrenamiento desactivado;
   - la dirección europea comprobada;
   - la retención cero pedida;
   - la aceptación escrita de CJ.
9. Primer catálogo de Documentos de CJ: «¿Qué me queda por contestar?», «¿Dónde hay notas de ingeniería?» y «¿Qué ha contestado CJ?». Esta última, limitada a documentos, «N de M» y fecha del último cambio, sin hora ni frecuencia, informando a CJ y sin usarla para evaluarle.
10. Un ADR propio para «Pregunta a ResidApp», escrito antes de construir la etapa 1. Fija los dos motores, el catálogo cerrado, la capa de voz, que la voz no diga más que la pantalla y la transcripción con Voxtral; amplía a la vez el 0011 y vale también para Plataforma. Al escribirlo se decide si la IA pasa a un proyecto propio: el 0011 lo prevé «si llega un segundo caso de uso», y el micrófono lo es.

**Decididas por Orlando al escribir el ADR 0022 (2026-12-22),** a partir de la lectura de privacidad (apartado 11.7, con sus códigos):

- D1: una clave de Mistral solo para esta página, con su tope de gasto.
- D2: en producción, una organización de Mistral distinta, a nombre de la entidad que firme con los centros (condición de la Puerta 2 del ADR 0014).
- D3: si Mistral niega la retención cero, el micrófono se enciende igualmente en desarrollo, si CJ lo acepta sabiendo que Mistral puede conservar lo enviado.
- D5: la copia local de las preguntas se borra al cerrar cada tanda de análisis y, como máximo, a los 30 días.
- D8: la respuesta de «¿Qué ha contestado CJ?» solo se lee al pulsar «Escuchar».
- La IA pasa a un proyecto propio, como primer paso de la construcción de la etapa 1.

**Decididas por Orlando el 2026-12-23:**

- D4: como mucho 60 segundos por pregunta hablada, 6 por minuto y por IP, 30 al día para todo el servicio y un tope de gasto de 5 € al mes en el espacio de trabajo propio de la página en Mistral (ADR 0022, apartado 8).
- D6: su registro de actividades como responsable va en el repositorio privado `residapp-empresa`, con un apartado para las aceptaciones de CJ.
- D7: el responsable es Orlando, por ahora; si lo asume la sociedad cuando exista, se cambian los ajustes y se vuelve a informar a CJ.

**Pendientes, antes de la etapa 2 (Plataforma):**

11. ¿Se aceptan las condiciones de la lectura?
    - la voz dice lo mismo que la pantalla o menos, con recuentos del servicio entero y de 7 días cerrados;
    - leer solo al pulsar «Escuchar»;
    - no guardar nada;
    - solo voces del aparato, comprobado en el código.
12. ¿Los nombres de centros se dicen en voz alta? La lectura propone que sí, salvo en las líneas que hablan de cuentas.
13. ¿Se pregunta con el dictado del sistema, o con Voxtral? Con Voxtral harían falta una lectura nueva y nombrar a Mistral en el contrato con los centros.
14. ¿Espera a que se decidan la cifra mínima y el plazo del registro de entradas, o se construye antes detrás de un ajuste y sin datos reales?

**Decidida por Orlando el 2026-12-24, para la etapa 3 (IA que redacta):**

15. ¿Puede Mistral recibir trozos de la Guía? **Sí,** y también del Manual, de «Flujo de trabajo» y de «Acceso y sesión» (ADR 0023). La lectura plantea como alternativa mandar solo la pregunta y lo que enseñó la etapa 1. Pero lo que enseña la etapa 1 son las propias fichas, así que la decisión real es: o Mistral recibe trozos de la Guía, o no hay etapa 3.

**De CJ**, por escrito (un mensaje basta), antes de lo que toque a cada una:

- que se guarden sus preguntas, sabiendo qué, cuánto tiempo y cómo borrarlas;
- que su voz se transcriba en Mistral; y, si llega la etapa 3, que su texto vaya a Mistral;
- que sabe qué puede consultar Orlando de su actividad (la pregunta «¿Qué ha contestado CJ?» y el aviso por correo);
- el compromiso de no contar casos de su práctica, ni cambiando los datos, y de avisar si se le escapa uno;
- qué móvil usaría.

## 10. Qué no he hecho

- No he tocado código ni las páginas de CJ ni las de Plataforma.
- El ADR de la decisión 10 es el [ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md), aceptado el 2026-12-22. La lectura de privacidad que recoge es el apartado 11 de la lectura.
- No he diseñado las pantallas ni las plantillas de respuesta; los ejemplos de este documento son orientativos.
- No he comprobado nada fuera del repositorio. Todo esto queda **[A verificar]**:
  - qué modelos ofrece la dirección europea de Mistral, y su retención (2026-12-23: ofrece `voxtral-mini-2602`; la retención cero, pendiente: condición 4 del ADR 0022);
  - cuánto texto lee el modelo de una vez;
  - qué voces locales traen los navegadores.
- La prueba del buscador era desechable y no se guarda. Sus 15 preguntas y las fichas que di por buenas las escribí yo.
- No he preguntado nada a CJ.
