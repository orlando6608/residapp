# «Pregunta a ResidApp» en Documentos de CJ: lectura de protección de datos

**BORRADOR del agente `dpo-residapp`, 2026-12-22. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: `docs/producto/preguntar-a-residapp-propuesta.md` (antes `preguntas-a-residapp-cj-propuesta.md`), sin construir ni aprobar. Los apartados 1 a 9 leen su primera versión, solo con CJ y Documentos de CJ; el 10, la ampliación a Orlando y Plataforma; el 11, el borrador del [ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md); el 12, el paso 1 de su construcción; el 13 y el 14, el diseño y el código del paso 2. No se ha tocado código ni otros documentos.

Etiquetas: **[Hecho]** verificado en el repositorio o leído en el texto de la norma; **[Suposición]** mía; **[Decidir]** Orlando, CJ o un experto; **[A verificar]** no comprobado. Las normas salen de `normativa-local/` (índice del 2026-12-14): RGPD consolidado; Reglamento de IA consolidado (incluye la reforma de 2026); Llei 32/2010 (BOE, 2026-11-17, en castellano); directrices 02/2021 del CEPD. Un texto consolidado no es la versión oficial. Lo de Mistral que cito viene de mis lecturas anteriores (resúmenes de páginas, no contrato).

**Palabras.** *Responsable*: quien decide para qué y cómo se usan los datos. *Encargado*: quien los trata por cuenta de otro. *Retención cero*: el proveedor no conserva lo que se le envía. *Dato biométrico*: dato que sirve para identificar de forma única a una persona (huella, cara, a veces la voz).

## 1. Conclusión

El laboratorio es admisible con condiciones, **en desarrollo, con datos inventados y un solo colaborador**. Ninguna fase vale con datos reales.

| Fase | Veredicto | Condición clave |
|---|---|---|
| 1. Buscador sin IA (y guardar preguntas) | **Admisible con condiciones** | Aviso fijo, aceptación escrita de CJ, guardar poco y poder borrarlo de verdad |
| 2. Respuesta con Mistral | **Admisible con condiciones** (ADR nuevo antes) | Todo lo de la fase 1, comprobación de Mistral y botón con aviso |
| 3.2 Leer con la voz del aparato | **Admisible** | Solo voces que no salen del móvil |
| 3.3 Pulsar para hablar con Mistral | **Admisible con condiciones más estrictas** | Dirección europea, sin guardar audio, sin identificar al hablante, consentimiento escrito |

**El riesgo principal** es el que señala el encargo: CJ es médico en activo y un «caso inventado» puede estar construido sobre un paciente de su hospital. Un texto libre clínico es justo donde se cuela un dato real, y la comprobación sin IA (DNI, teléfonos, correos) **no detecta lo que identifica de verdad en un caso clínico**: edad, fecha, unidad, combinación de sucesos, un nombre. Ninguna medida técnica lo garantiza. Lo que sí se puede hacer es **que lo que se cuele no se quede y no vuelva a circular**.

**Segundo riesgo.** El texto de la Guía, que Orlando decidió proteger con sesión desde el 2026-12-15, se serviría con una clave compartida y saldría hacia Mistral (apartado 7).

## 2. Quién es responsable, base jurídica y qué informar

- **Responsable: Orlando (o la sociedad futura), para su proyecto.** [Suposición] Es el mismo razonamiento de `aviso-cj-notas-lectura-dpo.md`: no hay residencia ni residentes, así que el ADR 0007 (residencia responsable, ResidApp encargada) no aplica. CJ es un **tercero** cuyos datos trata Orlando. Mistral sería aquí encargado **de Orlando**, no subencargado de ninguna residencia.
- **Autoridad.** [Hecho] La Llei 32/2010, art. 3, enumera instituciones públicas, Administración, entes locales y entes vinculados (a-d), entidades con mayoría pública (e), entidades privadas que prestan servicios públicos «si se trata de ficheros y tratamientos vinculados a la prestación de dichos servicios» (f), etc. [Suposición] Este laboratorio no encaja en ninguna: **AEPD**. El tipo de centro piloto no cambia esto, porque el laboratorio no es un tratamiento del centro. A verificar si Orlando actúa dentro de alguna entidad de las letras e a h.
- **Qué datos de CJ hay.** Sus preguntas (reflejan su forma de trabajar), su opinión y, en la fase 3.3, su voz. Es poco, pero es suyo.
- **Base.** [Suposición] Art. 6.1.f RGPD (interés legítimo en probar y mejorar la documentación con quien la valida), o 6.1.b si hay acuerdo de colaboración. Para las partes **opcionales** (guardar preguntas, IA, voz) recomiendo apoyarse además en **su aceptación escrita**, por separado para cada una. Es libre si puede usar la página sin ellas y retirarla en cualquier momento: el buscador y el teclado siempre disponibles.
- **Qué informar a CJ (art. 13.1 y 13.2).** [Hecho] La norma pide: responsable y contacto; fines y base; destinatarios; transferencias a terceros países; plazo; derechos; y si facilitar los datos es obligatorio. En concreto, en la propia página y antes del primer uso:
  - quién es el responsable y para qué se usa lo que escribe;
  - qué se guarda, cuánto y cómo borrarlo;
  - que, con IA, el texto va a Mistral (empresa externa), a qué dirección y si la usa para entrenar;
  - que escribir un caso real, aun inventado «a medias», puede ser una infracción **suya** frente a su hospital y los pacientes. [A verificar con abogado] el alcance de su deber de secreto profesional: no está en `normativa-local/`.
- **La propuesta dice «CJ no tiene que leerlo»** («Para quién»). Para la información sí hace falta que lo lea: primera capa breve en la página, con casilla «Lo he leído» la primera vez. Para guardar preguntas y para Mistral, mensaje escrito suyo, como en el aviso por correo. Basta un mensaje.

## 3. Fase 1: buscador sin IA y guardado

**Admisible con condiciones.** Sin terceros, sin datos de residentes. El riesgo es solo el guardado.

1. **Guardar solo cuando CJ actúa**: la pregunta se guarda si pulsa «Me ha servido» o «No me ha servido». Sin esa acción no queda nada. [Decidir] Minimiza (art. 5.1.c).
2. **Qué se guarda:** pregunta, códigos de las fichas mostradas, opinión y fecha (sin hora, sin IP, sin identificador de sesión). No se guarda ninguna respuesta de IA.
3. **Fichero propio, sin copia «anterior».** [Hecho] El almacén de respuestas conserva `.respuestas.anterior.json` (`docs/pendientes-cj/README.md:61`) y se baja a `respuestas-cj-local\` como copia de seguridad (línea 62). Si se reutiliza ese patrón, **borrar una pregunta no la borra**. Condición: fichero aparte, borrado que quita también cualquier copia del servidor, y el script de bajada no la conserva sin fecha de caducidad.
4. **Borrado por CJ.** Un botón «Quitar» por pregunta y «Quitar todas». Debe funcionar desde la primera versión.
5. **Plazo.** [Decidir] Propongo hasta cerrar el análisis de la fase 1 y **como máximo 6 meses**; borrado al terminar su colaboración. Ninguno es un plazo legal (art. 5.1.e).
6. **Quién lo lee.** [Hecho] Con la clave de CJ, cualquiera puede leer lo guardado (README:39). Y la sesión de análisis (Claude) lo lee tras bajarlo: es otro destinatario, con entrenamiento desactivado según lo anotado por Orlando. Decirlo a CJ.
7. **No pasar el banco a otros sitios.** El repositorio es público. A `docs/`, a una incidencia o a pruebas solo pasa una frase reescrita por una persona (misma regla que H8 de `canal-sugerencias-fallos-lectura-dpo.md`).
8. **Comprobación también al guardar.** La búsqueda sin IA de DNI, teléfono, correo y números largos se repite en el servidor antes de guardar, y no se guarda si salta.

## 4. ¿Bastan la comprobación y el aviso ante un caso real?

**No bastan solas; sí son necesarias.** Detectan formatos, no contexto. Sumo, de menor a mayor coste:

- **Límite de longitud** corto (propongo 600 caracteres, [Decidir]): un historial clínico no cabe y un caso inventado sí.
- **Aviso en el sitio donde se escribe**, con ejemplos: «una residente», no nombres, iniciales, edades exactas, fechas, habitaciones ni nombre del hospital. Añadir «si te viene a la cabeza un paciente real, cambia el caso entero, no solo el nombre».
- **Casilla antes de enviar a Mistral** (fase 2), cada vez: «Es un caso inventado y no hay datos de nadie real». Obliga a un gesto consciente. Es del mismo tipo que el botón recomendado en H1 del canal de sugerencias.
- **Avisos blandos**: edad con «años», fechas completas y términos de ubicación («planta», «cama») avisan, no bloquean.
- **Todo bloqueo empieza por «No se ha enviado nada»** (como H3 del canal).
- **Registro sin contenido**: `MistralClient` ya omite audio, texto y prompt [Hecho: `MistralClient.cs:15-17`]. El texto de la pregunta no va a logs ni a la telemetría.
- **Procedimiento si se cuela uno:** (1) CJ lo retira con «Quitar»; (2) no copiar, citar ni pegar en ninguna herramienta; (3) borrar la copia local de Orlando; (4) si pasó por Mistral, pedir la supresión por escrito; (5) anotar fecha y categoría, sin el dato; (6) CJ valora con su hospital si debe avisar. [A verificar con abogado] si Orlando, que recibe datos sin base ni contrato, debe además valorar una notificación (arts. 33 y 4.12 RGPD). Añadir al `protocolo-brechas-borrador.md`.

## 5. Qué falta de Mistral antes de la fase 2

[Hecho] ADR 0011: la dirección general (`api.mistral.ai`) no tiene compromiso de ubicación y se usa en desarrollo salvo `IA__Mistral__SoloUe=true` (`IaOptions.cs:49-52`); sin comprobar que la dirección UE ofrezca `voxtral-mini-latest` y `mistral-small-latest`, ni que la retención cero la cubra. [Hecho] Mi lectura anterior, resumen del 2026-11-27: el anexo dice «Special categories of personal data (if applicable): None» y Mistral puede entrenar «unless Customer is or has opted-out of training».

| Antes de la fase 2 | Peso |
|---|---|
| ADR nuevo o ampliación del 0011 con el caso «contestar sobre el funcionamiento de ResidApp con su documentación, sin datos de residentes» (0011 dice: «Lo que no recoja este ADR no está aprobado») | **Imprescindible** |
| Entrenamiento desactivado en la cuenta y comprobado (el texto de CJ y de la Guía no debe entrenar nada) | **Imprescindible** |
| Dirección europea: `SoloUe=true` y comprobar que ofrece los modelos y que las dos llamadas funcionan. Es un ajuste **global**: también cambia el dictado en dev | **Recomendado**; si no se puede, CJ lo sabe y la fase 2 sigue con texto genérico |
| Retención cero por escrito | **Muy recomendada**; es el único freno real si se cuela algo. Sin ella, límite de longitud más estricto |
| Contrato con datos de salud: el anexo dice «None». Con casos inventados no hace falta ampliarlo, **pero eso es otra razón para que no pasen datos reales** | Anotado, no bloquea |
| Interruptor propio apagado por defecto. [Hecho] La clave `IA__Mistral__ApiKey` apaga a la vez dictado y esta página (`ficha-modulo-dictado-voz.md:15`; `procedimiento-corte-global-dictado.md`): actualizar el procedimiento | Imprescindible |
| El endpoint **no existe en producción** (ADR 0014: `/pendientes-cj` fuera del paquete). *[Corrección de la sesión, 2026-12-22: el borrador decía que tampoco la clave de Mistral, pero el ADR 0014 la prevé en Key Vault para el dictado (línea 151), con la IA apagada al arrancar (línea 59).]* | Imprescindible |

**EIPD.** [Suposición] No hace falta una propia: no hay residentes ni categorías especiales previstas. Basta anotarlo en el registro de actividades del proyecto, con el riesgo de datos colados. Lo del ADR 0011, «contrato y EIPD del proveedor» para abrir una puerta, se resuelve en ese ADR; **no es la EIPD de la residencia**, que sigue siendo del dictado.

## 6. Reglamento de IA y producto sanitario

- **Transparencia (art. 50).** [Hecho] El art. 50.1 obliga a los proveedores de sistemas pensados para interactuar con personas a informar de que es IA, «excepto cuando resulte evidente»; el 50.5, a hacerlo «a más tardar con ocasión de la primera interacción». Es aplicable desde el 2026-08-02 (art. 113). El aviso previsto («Redactado con IA… Puede equivocarse») cumple lo esencial. Añadir una línea al abrir la página y en la voz: «Hablas con una IA».
- **¿Aplica a una herramienta interna?** [A verificar] El art. 2.8 excluye «la investigación, prueba o desarrollo» de sistemas **antes** de su puesta en servicio, y la definición 11 incluye el uso propio. Probablemente es desarrollo, pero **dar el aviso cuesta nada** y evita discutirlo.
- **Marcado (art. 50.2).** Exige que el texto generado se pueda detectar como artificial en formato legible por máquina. [A verificar] si alcanza a este uso. Medida barata: un atributo `generado-con-ia` en la respuesta.
- **Alfabetización (art. 4).** Dos personas; basta que la página explique qué hace y qué no.
- **Alto riesgo.** [Hecho] No hay evaluación de personal ni nada del anexo III. Condición: **el banco de preguntas no se usa para evaluar a CJ**.
- **Producto sanitario.** [Suposición] Con la finalidad escrita («contesta cómo funciona ResidApp»), y no «qué hacer con este paciente», no entra en la regla 11 del Reglamento 2017/745 («programas informáticos destinados a proporcionar información que se utiliza para tomar decisiones con fines terapéuticos o de diagnóstico»). El riesgo está en la **deriva**: «el caso inventado» puede acabar en «¿qué hago?». El prompt y la página deben rechazarlo y la prueba de precisión vigilarlo, como propone el documento. **Si el asistente sale a planta**, esto se vuelve a leer: allí sí habría residentes reales y personal que decide.

## 7. Choques con lo ya escrito

1. **Guía protegida con sesión frente a la clave de CJ.** [Hecho] La propuesta (apartado 3.1) reconoce que la clave es un «freno» (README:39: «no autenticación real»). La Guía se protegió **con sesión** el 2026-12-15 contra la competencia; este laboratorio la enseña con una clave compartida y manda trozos a Mistral. No es un asunto de datos personales, sino de confidencialidad. [Decidir] Orlando.
2. **El «no sale del móvil» de la fase 3.2 no es cierto en todos los navegadores.** [A verificar] Algunas voces del navegador (por ejemplo, las que Chrome marca como no locales) envían el texto a un servidor del fabricante. Condición: usar solo voces con `localService === true` y, si no hay, no ofrecer el botón.
3. **El dictado del teclado (3.1) no es «sin terceros»**: el micrófono del teclado lo trata Google o Apple, según el móvil (a veces en sus servidores). No es tratamiento de ResidApp, pero CJ debe saberlo, y el mismo riesgo del caso real aplica. [A verificar] por sistema.
4. **El buscador «para todo el personal»** (apartado 3.3) cambia el escenario: preguntas sobre residentes reales y Guía sin clave. Lectura aparte y revisión de `Privacy.cshtml:231` (Mistral «Interviene solo en los centros que tienen activo el módulo de dictado por voz»), que dejaría de ser cierta.
5. **ADR 0011.** Compatible con reutilizar `IStructuredGenerator` (no hay `IChatProvider`). La IA «no lee datos de residentes»: aquí no los lee. Aun así, la puerta se abre con el visto bueno de CJ si toca decisiones clínicas; por prudencia, pedirlo.
6. **Sin choque con** `0011:80-81` (caché): no se guarda la respuesta, solo la pregunta y la opinión.

## 8. Voz de CJ hacia Mistral (fase 3.3)

- **¿Dato biométrico?** [Hecho] El RGPD art. 4.14 los define como datos que «permitan o confirmen la identificación única»; el art. 9.1 prohíbe los «dirigidos a identificar de manera unívoca». El CEPD (directrices 02/2021, apdo. 31 y nota 14) recuerda que la voz es «intrínsecamente biométrica» y que solo exige art. 9 cuando se trata para **identificar** al hablante. [Opinión] **Transcribir no es identificar**: aquí no sería un dato biométrico de categoría especial, como ya dije en `dictado-enfermeria-lectura-dpo.md:124`.
- **Condiciones:**
  1. Nunca crear huella de voz, identificar ni autenticar con ella; sin diarización.
  2. El audio no se guarda en ResidApp (ni en log) y solo existe en la petición. Se pide a Mistral retención cero.
  3. Dirección **europea** (`SoloUe=true`), comprobada que ofrece Voxtral. Es la voz de una persona.
  4. Consentimiento escrito de CJ **específico** para la voz, retirable.
  5. **Terceros en el audio**: aviso «no lo uses con gente cerca, ni en el hospital». Si se oyen compañeros o pacientes, son datos de otros.
  6. Pulsar para hablar: nada se graba al soltar. La transcripción se muestra antes de enviarla a la búsqueda.
  7. Misma comprobación de DNI y teléfonos sobre la transcripción.
- [A verificar] Voxtral con vocabulario clínico en catalán; no es un tema de datos.

## 9. Decisiones, de una en una

**Orlando**
1. ¿Se guardan preguntas solo cuando CJ da opinión (recomendado) o siempre?
2. ¿Plazo de las preguntas guardadas? Propuesta: hasta cerrar la fase 1, máximo 6 meses.
3. ¿Se acepta que Mistral reciba trozos de la Guía, que Orlando protegió con sesión? ¿O la fase 2 manda solo la pregunta y las respuestas de la fase 1?
4. ¿ADR nuevo o ampliar el 0011 para la fase 2, con visto bueno de CJ?
5. Antes de la fase 2: ¿entrenamiento desactivado y comprobado, `SoloUe=true` y retención cero pedida? ¿Qué se hace si la dirección UE no ofrece los modelos?
6. ¿Se acepta servir contenido de la Guía tras una clave compartida, o se exige sesión (como en la aplicación) antes de la fase 2?
7. Para la voz: ¿solo con retención cero y dirección UE confirmadas?

**CJ**
1. ¿Acepta por escrito que se guarden sus preguntas (qué, plazo y cómo borrarlas)?
2. ¿Acepta por escrito que su texto vaya a Mistral? ¿Y su voz, por separado?
3. ¿Se compromete a no usar casos de su práctica, ni aun cambiando datos, y a avisar si se le escapa uno?
4. ¿Qué dirección y qué dispositivo usa para hablar?

## A verificar o decidir

- Titularidad y forma de Orlando (autoridad AEPD o APDCAT) y acuerdo de colaboración con CJ.
- Deber de secreto profesional de CJ y qué debe hacer ante una fuga: abogado.
- Si Orlando debe valorar una notificación al recibir datos reales sin base.
- Texto literal y vigente del anexo de Mistral: entrenamiento, retención cero, región, modelos, subencargados.
- Art. 2.8 y 50.2 del Reglamento de IA aplicados a una herramienta interna.
- Voces del navegador no locales y dictado del teclado: qué móvil usa CJ.
- Copias de seguridad de Azure de la carpeta de preguntas.

## 10. Ampliación del 2026-12-22: Orlando y Plataforma

Lee la propuesta reescrita (`preguntar-a-residapp-propuesta.md`). **Equivalencias de nombres:** lo que arriba llamo «fase 1» es su etapa 1; mi «fase 2» (Mistral redacta) es su etapa 3; mi «3.3» (voz a Mistral) era su etapa 4 *[Actualización de la sesión, 2026-12-22: después de esta ampliación, Orlando decidió que se pregunte con el micrófono de la página y Voxtral desde la etapa 1 de Documentos de CJ; la etapa 4 desaparece y sus condiciones, las del apartado 8, pasan a esa etapa 1]*; la voz del aparato y el dictado del sistema ya están en las etapas 1 y 2. La etapa 2 (Plataforma dentro de la aplicación, con centros reales) es lo nuevo. No he leído código de la pantalla de voz, que no existe.

### 10.1 Conclusión

| Punto | Veredicto |
|---|---|
| (a) Orlando como usuario | **Admisible.** Sus preguntas son datos suyos; el único riesgo es la marca «Soy…», que no identifica a nadie |
| (b) «¿Qué ha contestado CJ?» | **Admisible con condiciones.** Es un seguimiento de CJ, pero ya existe en el aviso a Orlando; hay que decírselo y limitarlo |
| (c) Plataforma en producción | **Admisible con condiciones, y no antes de datos reales**: la cifra mínima y el plazo de `eventos_acceso` siguen abiertos |
| (d) Mis conclusiones anteriores | Se mantienen; la voz del aparato pasa de consejo a condición |

### 10.2 (a) Orlando como usuario

- **[Hecho]** La clave es compartida (`docs/pendientes-cj/README.md:35-39`): «Soy CJ» o «Soy Orlando» es una **etiqueta que se elige**, no una identificación. Cualquiera de los dos puede marcar la otra.
- Consecuencias:
  1. No se usa para dar o quitar nada: ninguna respuesta ni permiso depende de la etiqueta. Solo sirve para ordenar el análisis, que puede estar equivocado.
  2. Preguntas y opiniones **no son privadas entre ambos**: quien tenga la clave puede leer el fichero, como dice el apartado 3.6. Se dice en el aviso inicial a los dos.
  3. Un fichero para los dos es admisible: las reglas de borrado, plazo, límite de longitud, comprobación de DNI y aviso valen igual. «Quitar» y «Quitar todas» actúan sobre lo propio según la etiqueta; lo contrario no se puede garantizar.
- **Orlando es el responsable**, así que no necesita informarse a sí mismo. Pero a CJ **hay que decirle que el fichero lleva también preguntas de Orlando y que Orlando lee las suyas**.
- **Riesgo de Orlando, no de datos personales:** que escriba asuntos confidenciales de la empresa (precios, clientes, plan). El fichero lo lee también la sesión de análisis (Claude). [Decidir] el aviso lo dice.
- [Suposición] Si Orlando, como operador de Plataforma, pegara en la página algo de un centro real (una cuenta, un correo), vale la misma comprobación y el mismo procedimiento del apartado 4.

### 10.3 (b) «¿Qué ha contestado CJ?»

- **Es un seguimiento de la actividad de CJ**, aunque sea poco: en qué documentos ha respondido y cuántas preguntas lleva, sin contenido.
- **[Hecho]** Ya lo hace el aviso por correo a Orlando: documentos cambiados y «N de M», «nunca las respuestas» (README:66-67). No es un dato nuevo, sino un segundo canal para consultarlo.
- Base: el interés legítimo de coordinar el trabajo de revisión (art. 6.1.f, como en `aviso-cj-notas-lectura-dpo.md`). Es una colaboración, no una relación laboral.
- **Condiciones:**
  1. **Informar a CJ** antes (art. 13.1.c, d y e): qué ve Orlando (documentos y recuento), para qué (coordinar), y que no ve el contenido. **No consta** que CJ esté informado del aviso a Orlando [A verificar]: se aprovecha para decirlo.
  2. **Limitar:** documentos, «N de M» y fecha de la última modificación. **No** hora, duración, frecuencia ni «última vez que entró»; **no** evolución por días.
  3. **No usarlo para evaluar a CJ** ni para presionarle en los plazos. Es la misma regla que en el apartado 6 (alto riesgo) y la que pedí en `operacion-tecnica-plataforma-lectura-dpo.md` contra la vigilancia por la puerta de atrás.
  4. Que **CJ pueda ver lo mismo** (la pregunta «¿Qué me queda por contestar?» ya lo hace). Con una etiqueta que cualquiera elige, tampoco se esconde nada.

### 10.4 (c) Plataforma dentro de la aplicación, en producción

**Qué datos personales aparecen en las dos respuestas**

- **[Hecho]** «Requiere atención» son líneas fijas con **recuentos y nombre de centro** («1 invitación de Administración caducada sin usar», «Ninguna cuenta de Administración puede entrar…»: `PlataformaPanelModels.cs:9-12, 28-48`). El panel de servicio (PLA-19, `plataforma.json:707-737`) da bloqueadas ahora, entradas correctas e intentos fallidos de 7 días día a día, y cuentas con passkey, **sin nombres, cuentas ni IP** (`plataforma.json:723`).
- **No hay nombres de personas.** Hay **datos que pueden señalar a una**: «1 cuenta bloqueada», «1 de 1 con passkey» o «ninguna Administración puede entrar» en un centro con **una sola** Administración, y «1 entrada correcta hoy» con pocos usuarios. Es la singularización del considerando 26 del RGPD. Ya lo marqué para la pantalla en `dashboards-lectura-dpo.md:51 y 147`. [Opinión] Son datos personales indirectos del personal de los centros.
- **Papeles.** [Suposición] Cada centro es responsable de sus cuentas; ResidApp, encargada, las trata para «seguridad y disponibilidad del servicio» (condición de `dashboards-lectura-dpo.md:51`); Plataforma es personal de la encargada, obligado a confidencialidad (art. 28.3.b). La voz **no cambia la finalidad ni los datos**: es otro canal para lo que ya enseña la pantalla.

**¿Basta «nombres de personas solo en pantalla»?** No del todo. Esa regla es correcta pero no cubre lo que realmente identifica aquí: un recuento de 1. Lo que propongo:

1. **Paridad con la pantalla:** la voz dice **menos o igual**, nunca más. La misma consulta, los mismos permisos y la misma cifra mínima.
2. **La voz da recuentos de todo el servicio y de 7 días cerrados** (sin «hoy») para accesos. Lo que apunte a una sola persona o a un centro pequeño se dice **«míralo en pantalla»**.
3. **Nombre de centro en voz solo** en líneas que no hablan de cuentas. [Decidir] Orlando.
4. **Leer en voz alta solo al pulsar «Escuchar»**, nunca solo al abrir ni al contestar. Plataforma puede estar con gente cerca y nadie lo sabe desde el aparato.
5. **Si no se ha podido leer, la voz lo dice** («No se ha podido consultar…»), como en la propuesta. Ya es regla del proyecto.

**El dictado del sistema con nombres de centros**

- La pregunta del catálogo («¿Qué requiere atención?») **no lleva nombre de centro**. El dictado la manda a Google, Apple o Microsoft: no sale ningún dato de un centro. Condición: **el catálogo no admite parámetros con nombres** (ni «en la residencia X»). Si algún día los admite, se elige de una lista, no se dicta.
- **[Hecho]** ADR 0009 (líneas 28-29) ya descarta el reconocimiento del navegador (`SpeechRecognition`) para datos de salud, porque manda el audio a terceros. Aquí no es de salud, pero la regla se mantiene: **la aplicación nunca recoge el micrófono en la etapa 2**. El dictado lo hace el sistema.
- **No es un subencargado de ResidApp**, porque ResidApp no lo elige ni recibe nada de él. Esto cambia si algún día la aplicación manda audio o texto a un servicio de voz: entonces sí (art. 28.2) y el contrato con los centros lo nombra.

**La voz que lee (el punto más delicado)**

- **[A verificar]** Algunas voces del navegador mandan el texto al fabricante (las que el navegador marca `localService === false`; por ejemplo, las «en línea» de Edge o las de Google en Chrome). Aquí no sería una pregunta, sino **la respuesta con nombres de centros y estado de sus cuentas**. En producción eso sería un destinatario sin contrato. Pasa de consejo a **condición**: solo voces locales, comprobado en el código, y si no hay, no hay botón.
- No guardar audio, ni pregunta, ni «me ha servido» en la etapa 2: lo que se aprenda de la voz se mide en Documentos de CJ. Guardar las preguntas de Plataforma en producción sería un **registro de qué mira el operador de cada centro**, y el propio panel dice «no se guarda nada» (`plataforma.json:723`).

**Documentación**

- **Política de privacidad.** `Privacy.cshtml:107` («Cifras del servicio») ya describe las cifras; falta añadir una frase, aunque la voz sea local: «también pueden leerse en voz alta en el aparato de quien las consulta, sin guardar el audio ni enviarlo». Cuando se quite el `@Pend` de esa línea, aprovechar. **No hace falta tocar** la línea 231 de Mistral: la etapa 2 no usa IA.
- **Registro de actividades de ResidApp (art. 30.2).** [Suposición] Si ya consta el panel de servicio, basta anotar la medida: la voz es local y no se guarda. Si no consta, es el momento (`antes-de-datos-reales.md:159`).
- **Contrato y anexo con los centros.** No cambian mientras la voz sea local y el dictado sea del sistema. Si falla cualquiera de las dos condiciones, el anexo de subencargados cambia.
- **Guía y Manual:** ficha nueva en la de Plataforma y apartado en el Manual (agente `doc-usuario-residapp`), como dice la propuesta.

### 10.5 (d) Qué cambia de mis conclusiones

- **Se mantienen** los apartados 1 a 9 para Documentos de CJ, la IA (etapa 3) y la voz a Mistral (hoy, el micrófono de la etapa 1). **Ninguna etapa de IA entra en Plataforma sin lectura nueva:** la respuesta de datos nunca va a Mistral y la pregunta de Plataforma tampoco.
- **Cambian tres cosas:**
  1. La voz del aparato (7.2) pasa de consejo a **condición bloqueante** de la etapa 2.
  2. Los dos bloqueos abiertos del panel (plazo de `eventos_acceso`, `antes-de-datos-reales.md:136 y 361`; y cifra mínima, línea 362) **ya bloquean la etapa 2 con datos reales**, y la voz los agrava: se dice sin pantalla que lo desmienta.
  3. La **etapa 2 no necesita EIPD nueva** [Suposición]: mismos datos, misma finalidad. Se anota en la del servicio.
- Un ADR propio para «Pregunta a ResidApp» (decisión 9 de la propuesta) lo recomiendo también desde aquí: es la primera interfaz de conversación en la aplicación y debe fijar el catálogo cerrado, la paridad con la pantalla y «solo voz local».

### 10.6 Decisiones nuevas para Orlando (de una en una)

1. ¿Se aplica a la voz la regla de paridad con la pantalla (menos o igual, y recuentos del servicio entero) en lugar de solo «nombres de personas solo en pantalla»?
2. ¿Se lee en voz alta solo al pulsar «Escuchar»?
3. ¿Los nombres de centros se dicen o solo se muestran? Mi propuesta: se dicen, salvo en líneas sobre cuentas.
4. ¿La etapa 2 **no guarda** preguntas ni opiniones? (recomendado: lo que se aprenda sale de Documentos de CJ)
5. ¿Solo voces locales, comprobado en el código, como condición para construir?
6. ¿La etapa 2 espera a decidir cifra mínima y plazo de `eventos_acceso`, o se construye antes detrás de un ajuste y sin datos reales? (responde a la decisión 10)
7. ¿Se informa a CJ del seguimiento («¿Qué ha contestado CJ?» y el aviso por correo) y se limita a documentos, «N de M» y fecha?
8. ¿El aviso inicial dice que el fichero lleva preguntas de los dos y que no son privadas entre ambos?

**A verificar (nuevo):** voces del navegador de cada sistema (Edge, Chrome, Safari) y si se pueden filtrar como locales; si la lectura del panel de servicio está auditada hoy (la paridad la hereda); si ya consta el panel en el registro de actividades de ResidApp; si CJ conoce el aviso por correo a Orlando.

## 11. Lectura del ADR previsto (2026-12-22)

**BORRADOR del agente `dpo-residapp`, 2026-12-22. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: el borrador de ADR 0022 «Pregunta a ResidApp» que me pasó la sesión (nueve puntos, sin escribir aún). Leído sobre la rama `docs/propuesta-consultas-cj`. No he tocado código ni documentos del repositorio.

*[Correcciones de la sesión al incorporarlo, 2026-12-22: tres citas de línea (la clave local está en `docs/pendientes-cj/README.md:36`, no en la 37; el registro de los contactos comerciales, en `landings-y-passkeys-por-subdominio.md:29`, no en la 27; la cifra mínima, en `antes-de-datos-reales.md:362`, no en la 136); «D7» donde la tabla de 11.5 decía «D8»; y dos notas, en O12 y al final de 11.7.]*

Etiquetas: **[Hecho]** verificado en el repositorio o leído en el texto de la norma; **[Suposición]** mía; **[Decidir]** Orlando, CJ o un experto; **[A verificar]** no comprobado. Las normas salen de `normativa-local/` (índice del 2026-12-14): RGPD consolidado, Reglamento de IA consolidado (incluye la reforma de 2026) y la lista de la AEPD de tratamientos que exigen EIPD. Un texto consolidado no es la versión oficial. **Lo que cito de Mistral viene de páginas públicas leídas hoy (resúmenes, no contrato):** `docs.mistral.ai/admin/monitor-comply/zero-data-retention`, `docs.mistral.ai/studio/governance`, `help.mistral.ai` (artículo sobre desactivar el entrenamiento) y su política de privacidad.

**Palabras nuevas.** *Retención cero (ZDR)*: el proveedor no guarda lo que se le envía una vez contestado. *Espacio de trabajo (workspace)*: subdivisión de una cuenta de Mistral; según su página de gobierno, las claves pertenecen a un espacio de trabajo y cada uno lleva su propio consumo. *DPA*: el anexo contractual de tratamiento de datos que se acepta con la cuenta. *Falla cerrado*: si algo no se puede comprobar, no se envía nada y no se enciende la función.

### 11.1 Conclusión

**Admisible con condiciones**, en desarrollo, con CJ y Orlando como únicos usuarios y sin datos de residentes. **El borrador no contradice mis apartados 1 a 10**; lo que le falta es que **varias cosas que yo pedí como condición no figuran** o aparecen como recomendación. Si el ADR se escribe como está en el borrador, deja el micrófono encendible por una sola decisión técnica (el interruptor) sin que nada obligue a haber cumplido antes lo escrito en la propuesta (aceptación de CJ, entrenamiento, dirección europea, retención cero).

**Riesgo principal (sin cambios):** que un caso «inventado» de CJ parta de un paciente real y llegue a Mistral por la voz o por el fichero guardado. **Riesgo nuevo que no traté:** que el ADR deje al servidor guardando texto transcrito, y que ese texto salga del servidor (copia local de Orlando, sesión de análisis, copias de seguridad de Azure) sin que «Quitar» lo alcance.

Lo único que choca con un texto ya vigente: el ADR 0011 dice, en su pauta de minimización, «Ni el audio ni la transcripción se guardan» (`0011-arquitectura-ia.md:37`) y que cada uso «se audita sin datos» (línea 36). La página guarda el **texto** de la pregunta, si CJ da su opinión. **El ADR nuevo debe decir expresamente que es una excepción a esa línea**, limitada a este caso de uso, y no dejar que el 0011 y el 0022 se contradigan.

### 11.2 Pregunta 1: qué contradice, qué falta y qué es obligatorio

**Lo que el borrador cubre bien** (sin comentarios): caso de uso acotado y sin datos de residentes; dos motores sin IA para contestar; ninguna respuesta de datos va a Mistral; transcripción visible y corregible; límite de 600 caracteres; solo voces locales para leer; guardado solo al dar la opinión, sin hora, IP ni sesión, fichero propio sin copia «anterior», «Quitar» y «Quitar todas»; interruptor propio apagado; fallos dichos; etapa 3 fuera.

**Observaciones al borrador, punto por punto**

| Punto | Observación |
|---|---|
| 1. Caso de uso | Falta decir **qué no autoriza**: solo `ISpeechTranscriber` (Voxtral). No autoriza `IStructuredGenerator` ni Mistral Small para esta página, ni ningún otro tratamiento del texto. Hoy el 0011 deja claro que «Lo que no recoja este ADR no está aprobado» (`0011:23`); el nuevo debe ser igual de estrecho. |
| 2. Dos motores | «Ninguna respuesta de datos va a Mistral» debe ser una **prueba automática** y no solo una frase: que ni el motor de datos ni el buscador referencien el espacio de nombres `Infrastructure.IA`. [Hecho] Hoy los únicos usos de los dos puertos en `src/` son el dictado y el registro en `Program.cs`; no he encontrado una prueba de aislamiento que lo vigile (`antes-de-datos-reales.md` habla de una que «aísla `Infrastructure/IA`»; la busqué en `tests/` por nombres de tipo y de ensamblado y no la hallé: [A verificar]). |
| 3. Voz de entrada | Faltan: tope propio de **duración** del audio (el del dictado es 5 MB: `SuggestDailyChangeFromVoice.cs:34`, demasiado para 600 caracteres, que son unos 40 segundos), **idioma fijado por el servidor**, ninguna opción de diarización ni de marcas por hablante, y que el audio **no se escribe en disco** ni en registro. Falta también el aviso de **no usarlo con gente cerca ni en el hospital** como parte del ADR, no solo de la pantalla. |
| 3. Voz de salida | «Solo voces locales» se queda corto: hay que **asignar siempre una voz local de forma explícita**. [A verificar] Si el código no fija `utterance.voice`, el navegador usa su voz por defecto para el idioma, y esa puede no ser local. `SpeechSynthesisVoice.localService` solo dice si el sintetizador es local o remoto (MDN, leído hoy); la página no dice nada de la voz por defecto. |
| 3. Lectura automática | Admisible en Documentos de CJ (mi 10.4 punto 4 era para Plataforma). **Recomiendo** que no se lea sola la respuesta de «¿Qué ha contestado CJ?»: es la que habla de la actividad de una persona. |
| 4. Guardado | Faltan: **comprobación de DNI, teléfono, correo y números largos en el servidor antes de guardar** (mi 3.8; el borrador solo la pone en la capa de voz), **borrado automático real a los 6 meses** (no basta con «como máximo»: sin una tarea o una comprobación al leer, el plazo es una frase), y el **rastro fuera del servidor** (ver 11.2.2). |
| 5. Interruptor | Bien, con dos añadidos: que el micrófono solo se ofrezca si **el interruptor está puesto, hay clave y la dirección es la europea** (`IaOptions.cs:49-52`: `SoloUe`), y que falle cerrado si falta cualquiera. |
| 6. Fallos | Bien. Añadir que **el mensaje de error nunca repite el texto de la pregunta**. |
| 7. Etapa 3 | Bien. Añadir que necesita **caso de uso propio y lectura nueva**, y que la decisión 15 (Mistral recibe trozos de la Guía) sigue abierta. |
| 8. Plataforma | «Queda fijada en sus reglas» debe significar que las **condiciones de mi 10.4 quedan escritas como obligatorias** (ver O13) y que **Voxtral en Plataforma (decisión 13) no queda aprobado por este ADR**. |
| (falta) | El borrador no menciona **la aceptación escrita de CJ, la información previa (art. 13), el procedimiento si se cuela un caso real, la ausencia de evaluación de personas ni los registros**. Todo ello es parte del tratamiento y no del código: debe constar en el ADR como condición de encendido. |

#### 11.2.1 Condiciones que el ADR debe escribir como obligatorias

Las numero para poder citarlas. **«Obligatoria» quiere decir: sin ella no se enciende el interruptor del micrófono, o no se construye la parte afectada.**

**Para encender el micrófono (todas, antes del primer audio de CJ):**

- **O1. El ADR lista las condiciones de encendido y el interruptor no se pone hasta que Orlando las anote como cumplidas:**
  1. aceptación escrita de CJ (un mensaje basta), por separado para guardar sus preguntas, para su voz, y de que Orlando puede ver «¿Qué ha contestado CJ?» (art. 13.1 y 13.2 RGPD; mi apartado 2);
  2. el entrenamiento desactivado en la cuenta de Mistral y comprobado;
  3. `IA__Mistral__SoloUe=true` y las llamadas de transcripción probadas contra la dirección europea;
  4. la retención cero **pedida** a Mistral y su respuesta anotada (ver decisión D3 si la deniega);
  5. el aviso fijo y la primera capa informativa en la página;
  6. el procedimiento de «se coló un caso real» añadido al protocolo de brechas (mi apartado 4, último punto).
- **O2. Falla cerrado.** Micrófono visible solo si interruptor + clave + dirección europea. Sin cualquiera, la página funciona escrita y no llama a Mistral.
- **O3. Alcance del caso de uso.** Solo Voxtral, solo para la pregunta de CJ u Orlando en Documentos de CJ. No autoriza Mistral Small, ni el texto de las fichas hacia Mistral, ni voz de Plataforma. Con una **prueba de arquitectura**: ni el buscador ni el motor de datos referencian `Infrastructure.IA`; solo el endpoint de voz usa `ISpeechTranscriber`.
- **O4. La voz es un dato personal de quien habla (art. 4, punto 1, RGPD: «toda información sobre una persona física identificada o identificable»)** y se trata solo para pasarla a texto. Prohibido: identificar o autenticar con ella, crear huella de voz, diarización, marcas por hablante (CEPD, directrices 02/2021, apdo. 31, ya citado en mi apartado 8). El audio solo existe en memoria durante la petición. Tope de duración propio. Idioma fijado por el servidor.

**Para el texto de la pregunta (obligatorias siempre):**

- **O5. La pregunta y la transcripción viajan siempre por `POST` en el cuerpo.** Nunca en la ruta ni en la cadena de consulta. [Hecho] Los registros HTTP de la Web App llevan la ruta completa y la IP y no se pueden filtrar antes de guardarse (`registros-tecnicos-lectura-dpo.md:13`, sobre producción; en dev, a verificar). Las respuestas llevan `Cache-Control: no-store`. El identificador de una pregunta guardada es **aleatorio y lo genera el servidor**, nunca derivado del texto.
- **O6. Sin copia en el navegador.** Ni `localStorage`, ni `sessionStorage`, ni IndexedDB, ni service worker, ni autocompletado del campo (`autocomplete="off"`). Así el texto no queda en el aparato de CJ fuera del alcance de «Quitar», y no hay que ampliar la línea de `Privacy.cshtml:256` sobre lo que guardan las guías de CJ. Si una versión futura guardara algo en el aparato, entraría en «Quitar todas» y en la política (LSSI, art. 22).
- **O7. La comprobación no es una garantía y el ADR no la presenta como tal.** DNI/NIE, teléfonos, correos y números largos se comprueban **en la página y de nuevo en el servidor**, antes de usar la transcripción y antes de guardar; si salta, no se guarda y se dice «No se ha guardado nada». Se acompaña de: 600 caracteres, aviso fijo con ejemplos, «Lo he leído» la primera vez, y «no lo uses con gente cerca ni en el hospital». Mis apartados 4 y 8.
- **O8. Guardado (solo Documentos de CJ).** Lo que ya dice el borrador, más:
  1. **borrado automático por fecha a los 6 meses**, con prueba, y borrado del conjunto si termina la colaboración de CJ;
  2. **«Quitar» borra de verdad**: tras quitar, el texto no está en ningún fichero de la carpeta (prueba que lo compruebe; no se reutiliza `File.Copy` a `.anterior.json`: [Hecho] `RespuestasCjStore.cs:99`);
  3. el fichero **no sale por la API de respuestas ni por `tools/respuestas-cj.ps1`** salvo con una acción explícita y propia; `RespuestasCjStore.IsValidName` no debe poder apuntarlo por descuido;
  4. **rastro fuera del servidor**, que el ADR debe nombrar: la copia local de Orlando (`respuestas-cj-local\`, ya prevista como copia de seguridad en `docs/pendientes-cj/README.md:62`), la sesión de análisis que lo lee (Claude) y las copias de seguridad de Azure ([A verificar] si existen para `/home/data`). Regla: ninguna pregunta pasa al repositorio, a una incidencia o a una prueba sin que una persona la reescriba, y la copia local se borra al cerrar el análisis (plazo en D5);
  5. el campo «quién» guarda solo la etiqueta (CJ u Orlando), que no es identificación; ninguna respuesta de la aplicación ni audio se guarda.
- **O9. El seguimiento de CJ** («¿Qué ha contestado CJ?») devuelve solo documento, «N de M» y fecha del último cambio, sin hora, duración, frecuencia ni evolución; CJ está informado antes; **no se usa para evaluarle ni presionarle**; y como la etiqueta «Soy…» la elige cualquiera, **ninguna respuesta del catálogo de Documentos de CJ puede ser más sensible de lo que ya contiene el aviso por correo a Orlando**: la etiqueta no es un control de acceso. Mi apartado 10.3.
- **O10. Nada de esto evalúa a nadie** (ni el banco de preguntas ni el seguimiento). El catálogo es cerrado y **no admite parámetros libres** (ni nombres de centros, personas o residentes).

**Para cuando está encendido:**

- **O11. Límites de abuso y de gasto, tres capas.** (1) Límite por minuto, como el del dictado. [Hecho] Hoy se reparte por cuenta o, si no hay, por IP en memoria (`Program.cs:240-248`); en Documentos de CJ no hay cuenta, así que sería por IP, y no frena a quien rote de IP. (2) **Tope diario global** (no por IP), que **falla cerrado**: si no puede contar, no envía. El contador guarda solo la fecha y una cifra. Si vive en memoria se pierde con cada despliegue: es un freno de gasto, no una medida de seguridad. (3) **Tope de gasto en Mistral por clave o por espacio de trabajo**: su página de gobierno dice que los topes se pueden fijar por espacio de trabajo, usuario o clave. Es el único tope que no depende de nuestro código.
- **O12. Corte.** Se amplía `procedimiento-corte-global-dictado.md`: en dev, quitar `IA__Mistral__ApiKey` apaga **también** el micrófono de esta página (y quitar solo el interruptor apaga solo la página); en producción la página no existe y el ADR 0014 lo comprueba como parte de «`/pendientes-cj` fuera del paquete». Hay que decir a CJ que el micrófono puede dejar de estar disponible. *[Nota de la sesión: con D1 (clave propia, decidida después), quitar `IA__Mistral__ApiKey` ya no apaga esta página; el ADR 0022 pide quitar las dos claves para cortar toda la IA.]*
- **O13. Plataforma (etapa 2), condiciones obligatorias al construir:** paridad con la pantalla (la voz dice lo mismo o menos); recuentos de todo el servicio y de 7 días cerrados, sin «hoy»; lo que apunte a una persona o a un centro pequeño se dice «míralo en pantalla»; leer en voz alta solo al pulsar «Escuchar»; **solo voz local asignada explícitamente**; sin guardar preguntas, opiniones ni audio; sin IA; el catálogo no admite nombres. **No se construye con datos reales hasta decidir la cifra mínima y el plazo de `eventos_acceso`** (`antes-de-datos-reales.md:136` y `361-362`). **Voxtral en Plataforma no está aprobado**: necesita ADR propio, lectura nueva y nombrar a Mistral en el anexo de subencargados de los centros (RGPD art. 28.2: «no recurrirá a otro encargado sin la autorización previa por escrito»).
- **O14. Cuándo se vuelve a leer este ADR** (se escribe en él): si entra un perfil de centro, si hay residentes reales, si Plataforma guarda algo, si se añade otro proveedor, si la página llega a producción, si cambia quién es el responsable o si se pasa a la etapa 3.

**Lo que no pongo como obligatorio y el ADR puede dejar como recomendación:** la lectura no automática del seguimiento de CJ; avisos blandos (edad con «años», fechas, «planta», «cama») antes de guardar; marcar `generado-con-ia` (no hay texto generado por IA en la etapa 1).

**Reglamento de IA.** [Hecho] En la etapa 1 ninguna IA redacta respuestas: Voxtral transcribe, y el buscador y las plantillas no son IA. El art. 50.1 se refiere a sistemas «destinados a interactuar directamente con personas físicas» y el 50.2 a los que «generen contenido sintético»; **ninguno encaja con claridad en la etapa 1** [Suposición]. Aun así, el aviso «La voz la pasa a texto una IA (Voxtral, de Mistral)» cuesta una línea y debe ir en la primera capa informativa por el art. 13 RGPD. La voz que lee es sintética: la fabrica el aparato, no ResidApp. El art. 2.8 excluye la investigación, prueba o desarrollo antes de la puesta en servicio; no cuento con él.

### 11.3 Pregunta 2: una cuenta, un contrato y una clave para dos papeles

**Respuesta corta.** Ninguna norma que haya leído prohíbe que una misma cuenta de proveedor sirva dos tratamientos con papeles distintos. Lo que exige el art. 28 es otra cosa: que cada tratamiento por encargo tenga su contrato u otro acto jurídico que fije «el objeto, la duración, la naturaleza y la finalidad del tratamiento» (art. 28.3), que el encargado trate «únicamente siguiendo instrucciones documentadas» del responsable (28.3.a) y que, si decide fines y medios por su cuenta, sea considerado responsable (28.10). **El problema de usar una sola es de prueba y de mezcla, no de ilegalidad** (art. 5.2: poder demostrar el cumplimiento). **En desarrollo es aceptable con una clave propia para la página; en producción no hay segundo papel y, si lo hubiera, no debe compartir cuenta.**

**Quién es quién**

| | Dictado en los centros | «Pregunta a ResidApp» (Documentos de CJ) |
|---|---|---|
| Responsable | La residencia (ADR 0007) | Orlando, o la sociedad futura |
| ResidApp | Encargada | Responsable (no hay residencia) |
| Mistral | Subencargado de la residencia | Encargado de Orlando |
| Personas | Personal y residentes | CJ y Orlando |
| Dónde | Producción y dev (en dev, datos inventados) | Solo dev (`/pendientes-cj` no va a producción: ADR 0014) |
| Dato más delicado | Salud (categoría especial) | Voz y preguntas de CJ (no es especial) |
| Contrato | Contrato con cada centro y anexo de subencargados (arts. 28.2 y 28.4) | DPA de Mistral directo |

**Hechos que cambian la respuesta**

1. **[Hecho]** En producción no hay segundo papel: la página no va (`0014`), y la clave de Mistral sí estará allí, para el dictado, en Key Vault (`0014:151`) y con la IA apagada al arrancar (`0014:59`). Mientras sea así, el papel de responsable de Orlando solo existe en dev.
2. **[Hecho]** La clave de dev y la de producción ya son ajustes distintos de dos Web App. Lo que hay que impedir es que **sean el mismo valor**.
3. **[Hecho, resumen de página pública]** Mistral dice que la retención cero se pide «for your Organization» y que se aprueba caso a caso (puede denegarla); que el entrenamiento se desactiva en el panel de administración; que las claves pertenecen a un espacio de trabajo y que cada espacio lleva su consumo y puede tener topes de gasto por clave. **[A verificar]** si la retención cero y el entrenamiento valen por organización o por espacio de trabajo: las páginas no lo aclaran.
4. **[Hecho]** El DPA que leí en el estudio anterior decía «categorías especiales: ninguna» y fijaba la retención en «la duración del contrato» (`dictado-proveedor-mistral-vs-azure-lectura-dpo.md:67 y 75`); su política de privacidad habla de 30 días móviles para vigilar abusos, salvo retención cero. Textos que no coinciden: **a CJ se le dice el más largo**.

**Qué riesgos concretos hay con una sola cuenta**

- **Parte contratante.** El DPA lo acepta quien abre la cuenta. Para el dictado en producción debe ser la sociedad que firma con los centros (la encargada), no Orlando como persona. Para el laboratorio, el responsable es Orlando o la sociedad. [A verificar] **a nombre de quién está hoy la cuenta, si es de empresa o de consumidor** (Mistral tiene términos de consumidor distintos), y qué versión del DPA se aceptó. Hoy no consta en el repositorio.
- **Ajustes de organización compartidos.** Cualquier cambio de entrenamiento, retención o funciones de observación (Mistral excluye de la retención cero las trazas de observación de Studio) que se haga «para el laboratorio» alcanza al dictado. En desarrollo no importa; en producción sí.
- **Acceso al panel.** Quien administra la cuenta ve el consumo de ambos usos. Para el dictado de un centro, ese acceso es el de un subencargado de ResidApp y debe estar en el anexo; mezclarlo con un uso propio de Orlando difumina el «objeto y la finalidad» del art. 28.3.
- **Revocar una clave filtrada.** La clave de la página vive detrás de una clave compartida que en el repositorio público vale `CJ123` en local (`docs/pendientes-cj/README.md:36 y 39`). Una clave común a los dos usos obliga a anular también el dictado si se filtra una.

**Qué debe decir el ADR**

*Obligatorio en cualquier entorno*
- **A1.** Un párrafo «Quién es quién» como la tabla de arriba, con los dos papeles de Mistral. La entrada correspondiente del registro de actividades (11.5) lo repite.
- **A2.** **Clave propia para la página** (ajuste distinto de `IA__Mistral__ApiKey`; la página solo funciona con su clave). Es barato y resuelve lo que el borrador ya ve: el interruptor, la revocación y el tope de gasto pasan a ser independientes. Para el nombre del ajuste, la decisión es técnica.
- **A3.** **Producción: ninguna clave, cuenta ni organización de Mistral compartida con desarrollo.** La clave de dev nunca llega a Key Vault de producción. Esta frase es una condición de la Puerta 2 del ADR 0014.
- **A4.** Si el laboratorio, o cualquier tratamiento donde ResidApp sea responsable, llega algún día a producción, **no usa la organización del dictado** sin ADR y lectura nueva.
- **A5.** **Ningún dato del dictado entra en el banco de preguntas ni al revés.** [Hecho] Hoy el dictado no guarda audio ni texto (`ficha-modulo-dictado-voz.md:9-10`), así que es verdad por construcción; el ADR lo deja escrito para que no cambie sin darse cuenta. Los registros técnicos llevan un nombre de operación distinto para cada uso (hoy `transcripcion` y `estructuracion`; la página usaría uno propio).

*Recomendado en desarrollo, obligatorio para producción*
- **A6.** Un **espacio de trabajo propio** para la página dentro de la misma organización (si Mistral lo permite sin coste): consumo y tope de gasto por separado.
- **A7.** **Una organización de Mistral distinta para producción**, abierta a nombre de la entidad que es encargada. Así la retención cero, el entrenamiento, el DPA y quién administra la cuenta se negocian para los centros y no para otros usos.

**En desarrollo, sin datos reales:** una sola cuenta y un solo DPA bastan, con A1, A2, A5 y el registro. **Un matiz que hay que decir:** «sin datos reales» significa sin datos de residentes. La voz de CJ y sus preguntas **sí son datos personales reales** (de CJ), y es nuevo que entren en la cuenta de dev; la regla del procedimiento de corte («nada de datos reales en un entorno de desarrollo», `procedimiento-corte-global-dictado.md:13`) habla de residentes y pacientes, y conviene decirlo con esas palabras en el ADR.

### 11.4 Pregunta 3: registros técnicos de esta página

**[Hecho]** `MistralClient` registra el nombre de la operación, el modelo, el estado, los bytes de audio, los milisegundos, los tokens y el servidor; nunca el audio, el texto, el prompt ni el cuerpo de un error (`MistralClient.cs:14-18, 110-111, 146-148`). Esa regla se adopta tal cual. **Lo que el ADR debe añadir es lo que queda fuera del cliente.**

| Qué | Regla |
|---|---|
| **En los registros de la aplicación (propios y de .NET)** | Solo: operación (`pregunta-voz`, nombre propio), resultado (código), milisegundos, bytes de audio, tokens, servidor. **Nunca:** la pregunta, la transcripción, el texto de un error de validación, la etiqueta CJ/Orlando, la IP, la cookie ni un identificador de sesión o de persona. Los mensajes de error al usuario **no repiten el texto**. |
| **Identificador para depurar** | Solo el identificador aleatorio de la propia petición (el de .NET), que no apunta a nadie. Ninguno ligado a CJ u Orlando. |
| **Registros de la plataforma (HTTP de la Web App)** | Llevan ruta, IP y agente y no se pueden filtrar (`registros-tecnicos-lectura-dpo.md:13`). Por eso O5: nada del contenido en la ruta ni en la consulta. La IP de CJ quedará ahí, como la de cualquier visita a dev: [A verificar] qué conservación tiene hoy dev. |
| **Límite de peticiones** | La IP como clave **en memoria**, sin escribirla ni registrarla. [A verificar] que el middleware de límites no escribe la clave de la partición en ningún nivel de registro. |
| **Tope diario** | Fecha y cifra. Nada más. |
| **Auditoría de la base (`eventos_auditoria`)** | **No se usa.** Es la trazabilidad clínica con centro, cuenta y residente; esta página no tiene ninguno de los tres. La pauta del 0011 («cada uso se audita sin datos») se cumple con el contador y el registro sin contenido, y el ADR lo dice como excepción expresa. |
| **Cuánto tiempo** | Lo mismo que propuse para producción en `registros-tecnicos-lectura-dpo.md:37-38`: **90 días** para lo que no lleva IP ni ruta con valores, **30 días** para lo que sí. Es una propuesta mía, sin cifra en ninguna norma que haya leído (ahí mismo, línea 35); la fija el DPO real. [A verificar] qué tiene configurado dev y alinearlo. |
| **Prueba** | Una prueba que capture el registro durante una petición correcta y durante cada fallo (como las que ya existen en `MistralClientTests`) y compruebe que no aparece ningún fragmento de la pregunta ni de la transcripción. Es el equivalente de las pruebas del aviso a CJ. |
| **En Mistral** | Sin retención cero, Mistral puede conservar lo enviado: 30 días móviles según su política, o la duración del contrato según el DPA leído. Se dice a CJ. |

### 11.5 Pregunta 4: registro de actividades y política de privacidad

**Sí hace falta una entrada nueva para la etapa 1, y lo previsto en mi 10.5 no basta.** Motivos:

- **Es otro papel.** En 10.5 yo anotaba la medida de la voz en el registro de ResidApp **como encargada** (art. 30.2), por cuenta de los centros. La etapa 1 es un tratamiento de Orlando **como responsable** (art. 30.1) sobre datos de CJ y de él mismo: otras personas, otros fines, otros destinatarios.
- **No cabe la excepción de menos de 250 personas.** [Hecho] El art. 30.5 exime a las organizaciones de menos de 250 personas «a menos que el tratamiento que realice pueda entrañar un riesgo para los derechos y libertades de los interesados, no sea ocasional, o incluya categorías especiales de datos personales». Es decir, solo exime un tratamiento ocasional, sin riesgo y sin categorías especiales. Un laboratorio que dura meses no es ocasional.
- **El precedente.** [Hecho] La lectura del aviso a CJ ya pidió una línea en «el registro de actividades propio del proyecto» (`aviso-cj-notas-lectura-dpo.md:16`) y la de las landings otra para los contactos comerciales (`landings-y-passkeys-por-subdominio.md:29`). **No encuentro en `docs/privacidad/` ese registro como documento**: solo hay referencias a él. [A verificar] con Orlando si existe fuera del repositorio (por ejemplo en el repositorio privado de la empresa).

**Propuesta:** un único documento de registro de actividades de Orlando como responsable, con **tres líneas** (correo de coordinación, contactos de la landing y «Pregunta a ResidApp»), en lugar de tres anotaciones sueltas. Contenido de la nueva (art. 30.1.a-g):

| Campo | Contenido propuesto |
|---|---|
| Responsable | `[RESPONSABLE]`: Orlando o la sociedad (D7). Contacto `[CONTACTO]`. |
| Fines | Probar y mejorar la documentación y la interfaz de voz de ResidApp con quien la valida. Coordinar el trabajo de revisión. |
| Personas y datos | CJ y Orlando. Preguntas escritas o transcritas, opinión y comentario, etiqueta «Soy…», fecha, voz solo durante la petición, recuento de documentos respondidos. |
| Base | Art. 6.1.f (interés legítimo) o 6.1.b si hay acuerdo de colaboración, **y** aceptación escrita para lo opcional (guardar, voz, seguimiento). |
| Destinatarios | Mistral (encargado: transcripción). La sesión de análisis con IA (Claude), con el entrenamiento desactivado: [A verificar] su papel y condiciones según el plan contratado. Quien tenga la clave de Documentos de CJ puede leer el fichero. |
| Transferencias | Ninguna prevista con la dirección europea; con la general, ubicación sin compromiso. Por eso `SoloUe` (O1). |
| Plazos | 6 meses como máximo; borrado automático; copia local hasta cerrar el análisis. |
| Seguridad | Clave de acceso compartida (freno, no autenticación real); POST sin contenido en URL; sin copia en el navegador; registros sin contenido; interruptor propio, tope diario y de gasto; solo dev. |

**EIPD.** **No hace falta una propia**, y conviene dejar por escrito por qué en tres líneas del propio registro. [Hecho] La lista de la AEPD dice que hace falta «en la mayoría de los casos» cuando se cumplen dos o más de sus criterios (`aepd-lista-eipd.txt:39`). La etapa 1 roza, como mucho, el 10 (nuevas tecnologías: voz con IA) y, con dudas, el 3 (observación: el seguimiento de CJ, que no es «sistemático y exhaustivo»). No hay categorías especiales (criterio 4), ni biometría para identificar (5), ni gran escala (7), ni vulnerables (9). **Se rehace si cambia algo de la lista de O14.**

**Política de privacidad.**
- **La información a CJ no va en `Privacy.cshtml`**, que es la política de la residencia hacia residentes, familias y personal (así lo concluyó la lectura del aviso a CJ, punto 4). Va en la **primera capa de la propia página** (art. 13) y en el mensaje escrito de CJ.
- **No hace falta tocar** `Privacy.cshtml:231` («Interviene solo en los centros que tienen activo el módulo de dictado por voz»): habla de los datos de los centros y sigue siendo cierto. **Recomiendo**, en cambio, no dejar que se desmienta: si algún día el micrófono sale de Documentos de CJ, se corrige esa línea.
- **Plataforma (etapa 2):** lo que ya dije en 10.4 (una frase en «Cifras del servicio», `Privacy.cshtml:107`) y la anotación en el registro de ResidApp como encargada. Es entrada distinta de la anterior y puede ir después.

### 11.6 Pregunta 5: otros puntos que después saldrían caros

1. **Antiabuso del endpoint de voz.** Cuesta dinero y recibe audio. [Hecho] La clave de Documentos de CJ es un freno, no autenticación (`docs/pendientes-cj/README.md:36 y 39`), y las respuestas viven en controladores anónimos protegidos por ella (`RespuestasCjController.cs:10-15`). [Hecho] La cookie va con `SameSite=Lax` (`PendientesCjAccess.cs:55`), que bloquea el `POST` desde otra página; por eso el endpoint **solo admite `POST`** y comprueba el origen o un encabezado propio. Nada de `GET` que gaste llamadas.
2. **El puerto sigue siendo el puerto.** La página usa `ISpeechTranscriber`, no `MistralClient`. Hay una lectura anterior que valora Azure para la transcripción (`dictado-proveedor-mistral-vs-azure-lectura-dpo.md`); si algún día cambia el proveedor del dictado, la página debe poder seguirle sin reescribirse, y el cambio es un ADR (0011: «Añadir uno a la lista es un cambio legal…»).
3. **Qué acepta CJ y cómo lo retira.** Al aceptar CJ por escrito, que quede dicho **qué** acepta (guardar, voz, seguimiento) y **cuándo puede retirarlo** (en cualquier momento, con «Quitar todas» y apagando el micrófono). Retirar la aceptación de la voz no puede romper la página escrita (art. 7.3 RGPD: «Será tan fácil retirar el consentimiento como darlo»; mi apartado 2).
4. **Si Mistral cambia las condiciones**, el corte se hace como dice el procedimiento y se vuelve a pedir la aceptación de CJ si la voz cambia de destino o de plazo.
5. **Quién lee el fichero.** El ADR debe nombrar a todos los que pueden leerlo: CJ, Orlando, quien tenga la clave, la sesión de análisis. Un fichero de preguntas de un médico en activo es un dato que él puede considerar sensible aunque no lo sea para el RGPD.
6. **El catálogo cerrado y su prueba.** El ADR fija que cada pregunta nueva del catálogo lleva su prueba con la lectura fallando (regla de `CLAUDE.md`), y que añadir una pregunta con parámetros libres es un cambio de ADR.
7. **Idioma.** El idioma de la transcripción lo fija el servidor; si algún día hay catalán (ADR 0018, propuesto), se añade con su prueba y no por parámetro del usuario.
8. **Qué vale como «producto sanitario».** La página no da consejo clínico ni contesta qué hacer con un paciente. El ADR lo escribe como límite de la etapa 1 y como condición de la etapa 3 (mi apartado 6; Reglamento (UE) 2017/745, regla 11). Si «el caso inventado» deriva a «¿qué hago?», se relee.

### 11.7 Decisiones para Orlando (de una en una, con recomendación)

1. **D1. Clave de Mistral propia para la página** (y, si se puede sin coste, espacio de trabajo propio). *Recomiendo sí, antes de encender el micrófono.* Es lo que hace real el «interruptor propio» y permite un tope de gasto aparte.
2. **D2. Organización de Mistral distinta para producción**, abierta a nombre de la entidad encargada. *Recomiendo sí, como condición de la Puerta 2 del ADR 0014*; no hace falta antes.
3. **D3. Si Mistral deniega la retención cero**, ¿se enciende igualmente el micrófono en dev? *Recomiendo sí, solo si CJ acepta por escrito sabiendo que Mistral puede conservar lo enviado (30 días o la duración del contrato), con el entrenamiento desactivado y `SoloUe=true`, que no son negociables.* En producción, para datos de centros, no.
4. **D4. Cifras de abuso:** duración máxima del audio (propongo del orden de 60 segundos, a medir), tope diario global (una cifra baja) y tope de gasto mensual en Mistral. *Recomiendo fijarlas al construir, con valores bajos y subirlos si hace falta.*
5. **D5. Copia local de Orlando de las preguntas guardadas:** plazo. *Recomiendo borrarla al cerrar el análisis de cada tanda y, como máximo, a los 30 días*, y que la sesión de análisis no copie ninguna pregunta a documentos del repositorio.
6. **D6. Un documento de registro de actividades de Orlando como responsable**, con las tres líneas (11.5). *Recomiendo sí, antes de la aceptación de CJ.*
7. **D7. Quién es el responsable:** Orlando como persona o la sociedad futura. *Recomiendo decidirlo antes de pedir la aceptación a CJ*, para que el aviso diga un responsable concreto. Mientras tanto, `[RESPONSABLE]`.
8. **D8. ¿Se lee sola la respuesta de «¿Qué ha contestado CJ?»?** *Recomiendo que no*: solo la lee al pulsar «Escuchar».

*[Decididas por Orlando el 2026-12-22, de una en una: D1, sí; D2, sí, como condición de la Puerta 2 del ADR 0014; D3, sí, con esas condiciones; D5, como se recomienda; D8, no se lee sola. Quedan D4 (al construir) y D6 y D7 (antes de pedir la aceptación a CJ). Además, Orlando decidió que la IA pase a un proyecto propio como primer paso de la etapa 1.]*

### 11.8 Qué valida una persona y qué queda a verificar

**Lo valida una persona (DPO real o abogado):**
- La base (art. 6.1.f o 6.1.b) para un tratamiento de Orlando sobre un médico en activo, y si hace falta algo más que la aceptación por escrito.
- El alcance del deber de secreto profesional de CJ y qué debe hacer si se le escapa un caso real (no está en `normativa-local/`).
- Si Orlando debe valorar una notificación si recibe por descuido datos reales de un paciente (arts. 33 y 4.12 RGPD).
- El texto del aviso a CJ y el procedimiento de «se coló un caso real».
- Que el ADR no da por hecho que existe un registro de actividades que no consta.

**A verificar (no comprobado):**
- A nombre de quién está la cuenta de Mistral, qué tipo de cuenta es y qué versión del DPA se aceptó; si la retención cero y el entrenamiento valen por organización o por espacio de trabajo; si Mistral concederá la retención cero (la revisa y puede denegarla).
- Que `api.eu.mistral.ai` ofrece `voxtral-mini-latest` y que la transcripción funciona (queda abierto desde el 0011).
- Qué voces locales trae cada navegador y si el navegador usa una voz remota por defecto si no se fija una.
- Qué conservan hoy los registros HTTP de la Web App de dev, y si el middleware de límites escribe la clave de la partición.
- Si hay copias de seguridad de Azure de `/home/data` y cuánto duran.
- El papel y las condiciones del servicio de IA que lee el fichero en la sesión de análisis.
- Que la lista de la AEPD no cambie el criterio 10 para voz con IA (revisar la versión vigente al escribir el registro).

## 12. Lectura del paso 1 de la etapa 1 (2026-12-22)

**BORRADOR del agente `dpo-residapp`, 2026-12-22, resumido por la sesión que construyó el paso. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: la rama `refactor/ia-proyecto-propio`, que pasa la IA a su proyecto propio (`src/ResidApp.IA`), crea la prueba `AislamientoIaTests` y acepta el ADR 0022. Las etiquetas son las del apartado 11.

- **Conclusión: admisible.** **[Hecho]** El paso no cambia el tratamiento del dictado: la clave (`IA__Mistral__ApiKey`), los ajustes, la dirección de Mistral según el entorno y lo que se le manda (solo la transcripción) siguen igual. En los registros técnicos solo cambia el nombre de su categoría, de `ResidApp.Infrastructure.IA.MistralClient` a `ResidApp.IA.MistralClient`. No hay que tocar `ficha-modulo-dictado-voz.md`, `procedimiento-corte-global-dictado.md` ni la política de privacidad. **[Hecho]** Nada filtra por esa categoría: ni en el repositorio ni en Azure dev, donde no hay registros de aplicación (ni Application Insights ni área de registros), ni alertas por consulta, ni libros; solo tres alertas de métricas (comprobado por la sesión el 2026-12-22).
- **La prueba cumple lo pedido para este paso.** **[Hecho]** Cubre el punto (5) del apartado 11 de `antes-de-datos-reales.md`, el punto 9 de `ficha-alergias-enfermedades-medicacion-lectura-dpo.md`, el punto 4 y las guardas técnicas de `antecedentes-medicacion-alergias-lectura-dpo.md`, y la parte de O3 que ya se puede vigilar: cualquier uso nuevo de los puertos de la IA (un buscador, un motor de datos, otro punto de entrada) la hace fallar hasta que se añada a su lista citando su ADR. Lee el texto del código: obliga a revisar cada uso nuevo, pero no demuestra que no lo haya, ni vigila lo que alguien diga al dictar.
- **El ADR 0011 (obligatorio, ya hecho):** su línea 6 dejó de decir «Mientras esté en propuesta, rige este ADR tal cual» y da por superado «Sin proyecto `AI` aparte por ahora», sin añadir líneas.
- **Para el paso 3** **[Decidir]**, propuesta de la sesión: la página con su propia clave, `IA:Pregunta:ApiKey` (en Azure, `IA__Pregunta__ApiKey`), su interruptor y sus límites, y siempre con la dirección europea de Mistral, fija en el código y sin ajuste que la cambie, en lugar de exigir `SoloUe` (que llevaría también el dictado de desarrollo a la dirección europea). No choca con O1.3, O2 ni A2: fijarla en el código es más fuerte que depender de un ajuste. Si se decide así, la condición 3 del ADR 0022 dirá que la página usa siempre la dirección europea, fija en el código, y que una prueba lo comprueba. Tres cautelas obligatorias:
  1. La página no recibe el transcriptor ni los ajustes del dictado, porque heredaría su clave y, en desarrollo, la dirección general: necesita su propio cliente, y `AislamientoIaTests` se adapta a él.
  2. Una prueba comprueba que el cliente de la página usa su clave y la dirección europea en cualquier entorno, y que quitar la clave del dictado no lo apaga.
  3. **[A verificar]** «Dirección europea» es lo que anuncia Mistral (proceso en la UE y la AELC), no un compromiso del contrato.

## 13. Lectura del paso 2 de la etapa 1 (2026-12-22)

**BORRADOR del agente `dpo-residapp`, 2026-12-22, resumido por la sesión que construyó el paso. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: el diseño de la página sin micrófono (rama `feat/pregunta-a-residapp-pagina`), leído antes de escribir el código: el buscador, el catálogo, la voz del aparato, el guardado y la primera capa informativa. Las etiquetas son las del apartado 11.

- **Conclusión: admisible con condiciones.** *[Nota de la sesión: aplicó en el código las obligatorias; lo que depende de Orlando queda como condición para encender (ADR 0022, «Condiciones para encender el guardado y el avance»). La revisión del código, con un punto obligatorio más, está en el apartado 14.]*
- **Obligatorio, y cómo quedó:**
  1. **El avance de CJ, bajo un solo criterio.** La etiqueta la elige cualquiera con la clave, así que «¿Qué me queda por contestar?» también enseña el avance de CJ a quien entre como «Soy Orlando». **[Decidido]** por Orlando: las dos preguntas que leen las respuestas de CJ, bajo el mismo interruptor, apagado.
  2. **Responsable y contacto como ajustes,** con el guardado cerrado si falta alguno.
  3. **En la primera capa:** la base (la aceptación escrita de CJ), los derechos, la reclamación ante la AEPD y que es voluntario.
  4. **La purga y «Quitar todas» borran por el nombre del fichero,** sin leerlo: un fichero ilegible también se borra.
  5. **Listar y quitar, siempre activos,** también con el guardado apagado.
  6. **Las condiciones para encender el guardado, en el ADR, y sus pruebas:** todo apagado si falta un ajuste o tiene un valor no válido; guardar con el guardado apagado responde que está apagado antes de mirar nada; el borrado automático funciona con los interruptores apagados.
- **Recomendable, también aplicado:** la fecha de los ficheros a las 00:00, para que no quede la hora; «/» como separador en la regla de los números de 9 cifras; una línea fija sobre el correo que recibe Orlando; y decir en la primera capa que la IP queda en los registros de peticiones de la plataforma.
- **Respuestas a las preguntas de la sesión:**
  - **(a)** Enseñar la primera capa en cada visita vale, y es mejor. La aceptación escrita de CJ, con fecha y alcance, la anota Orlando en el repositorio privado `residapp-empresa`, no en este. **[Decidir]** en qué fichero.
  - **(b)** Un fichero por pregunta en una subcarpeta cumple «un fichero propio».
  - **(c)** Listar y quitar con el guardado apagado es obligatorio. Si CJ retira su aceptación, Orlando apaga el interruptor y borra todo lo de la etiqueta `cj`.
  - **(d)** Responsable y contacto, como ajustes. Si D7 acaba en una sociedad, se cambia el ajuste y se vuelve a informar a CJ.
  - **(e)** Para encender el guardado: la aceptación escrita de CJ; D6 y D7 resueltas; el procedimiento de «se coló un caso real» en el protocolo de brechas; y comprobar si Azure hace copias de seguridad de `/home/data`.
- *[Nota de la sesión: Orlando decidió además una excepción, que no pide la lectura: si la lista de preguntas guardadas no se puede cargar, «Quitar todas» sigue disponible, con confirmación (ADR 0022, apartado 5).]*
- **Lo valida una persona:** lo del apartado 11.8 y, de este paso, la base jurídica y el texto de la primera capa.

## 14. Revisión del código del paso 2 (2026-12-22)

**BORRADOR del agente `dpo-residapp`, 2026-12-22, resumido por la sesión que construyó el paso. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: el código ya construido (`src/ResidApp.Web/Pregunta/`, `PreguntaResidAppController`, `docs/pendientes-cj/pregunta.html`), sus pruebas y los cambios de documentación de la rama. Las etiquetas son las del apartado 11; lo que hizo la sesión va entre corchetes y en cursiva.

- **Conclusión: admisible con condiciones; con los dos interruptores apagados, admisible en desarrollo.** El código cumple lo obligatorio del apartado 13 y del ADR (apartados 1, 4, 5, 6 y 7):
  - los interruptores fallan cerrados;
  - guardar con el guardado apagado responde 409 sin guardar;
  - con el avance apagado no se lee ninguna respuesta de CJ;
  - «Quitar», «Quitar todas» y la purga borran por el nombre, sin leer el fichero;
  - el servidor repite la comprobación de datos que identifican;
  - todo va por `POST`, con cabecera propia y `no-store`;
  - la página no usa almacenamiento del navegador.

  La prueba de los registros es buena: captura todos los niveles y la IP se fija en la petición.
- **Obligatorio antes de fusionar:**
  1. **Con el avance encendido y el guardado apagado, la página no decía quién es el responsable** (art. 13 RGPD). El responsable, el contacto, la base y los derechos solo salían con el guardado. Arreglo: que el avance también exija responsable y contacto, que el estado los dé con cualquiera de los dos encendido, y que la primera capa los diga entonces, con para qué y la base. *[Hecho.]*
  2. **El ADR no ponía como condición la forma de bajar las preguntas guardadas.** La primera capa dice que Orlando las lee y las analiza con Claude. Sin una acción propia habría que sacarlas desde la consola de Azure, fuera de los controles del ADR (copia local, 30 días). *[Hecho: es la condición 5 para encender el guardado.]*
- **Recomendable:**
  - **«Sin hora» en el fichero.** Se fija la fecha de modificación a las 00:00. **[Suposición]** En Linux la hora del último cambio no se puede fijar. El ADR y el README no deben prometer que no quede la hora. *[Hecho: corregidos los dos.]*
  - **La frase de la etiqueta.** «Si eliges la otra, no la ves» podía dar sensación de privacidad. *[Hecho: reescrita junto a «No es privado entre CJ y Orlando».]*
  - **La voz local.** «El texto no sale del aparato» es categórico: lo declara el navegador. *[Hecho: «según el navegador».]*
  - **El README exageraba.** Decía «no cuenta nada que no diga ya el correo». *[Hecho.]*
  - **La retirada.** Faltaba decir que retirar lo aceptado no afecta a lo anterior (arts. 7.3 y 13.2.c) y cómo se retira. *[Hecho, en la primera capa.]*
  - **La prueba de los registros.** No veía los ámbitos de registro ni peticiones con contenido que acaben en 413, 415 o 429. *[Hecho: ya los ve.]*
  - **La transferencia a EE. UU. (Anthropic).** El texto no nombra el mecanismo de garantía. Que lo decida una persona.
- **Sobre el apartado 13.** Dos frases eran de la sesión y estaban bajo la etiqueta del agente. *[Hecho: van como nota de la sesión. La lista de «lo valida una persona» remite también al 11.8.]*
- *[Nota de la sesión: tras la revisión de calidad cambiaron dos cosas. La comprobación de datos que identifican ve también un DNI escrito con espacios o guiones, y los separadores de espacio duro, tabulador y guion largo. Y «Quitar» ya no pasa por la purga, para que un fichero ajeno que no se pudiera borrar no impida quitar lo propio.]*
- **Lo valida una persona:**
  - la base jurídica: consentimiento, interés legítimo o ejecución de la colaboración, y si el consentimiento es libre cuando lo pide quien colabora con CJ. También la redacción «porque lo has aceptado por escrito», que no nombra el art. 6.1;
  - el texto completo de la primera capa, y si el aviso fijo basta como medida;
  - el secreto profesional de CJ y el procedimiento de «se coló un caso real»;
  - las garantías de la transferencia a Anthropic;
  - el plazo de los registros de la plataforma, que llevan la IP;
  - si hay copias de seguridad de `/home/data` y cuánto duran (condición para encender).
- **Nota de 2026-12-22, tras pasar la página a vista del servidor** (BORRADOR del agente `dpo-residapp`; lo valida una persona). La página ya no es `docs/pendientes-cj/pregunta.html`, sino la vista `src/ResidApp.Web/Views/PreguntaResidApp/Index.cshtml`, servida en `/pendientes-cj/pregunta` por `PreguntaResidAppController`, detrás de la misma clave. Dos frases de este apartado quedan matizadas. «Todo va por `POST`, con cabecera propia y `no-store`» sigue siendo cierto, y ahora los cinco `POST` validan además el token anti-CSRF. «La página no usa almacenamiento del navegador» sigue siendo cierto (ni `localStorage`, ni `sessionStorage`, ni IndexedDB, ni service worker), pero la página lleva un campo oculto con el token y, si el navegador aún no la tiene, la cookie técnica de antiforgery (de sesión, HttpOnly), la misma que ya pone el formulario de la clave. Ninguna cookie lleva la pregunta ni la etiqueta. Esa cookie es de seguridad y está exenta de consentimiento (LSSI, art. 22.2, último párrafo; Directiva 2002/58/CE, art. 5.3; guía de cookies de la AEPD, pp. 10-12), así que no cambia la primera capa. Recibir la política de contenido de la aplicación, con nonce, protege mejor el texto escrito frente a scripts ajenos. La conclusión, las condiciones y la lista de «lo valida una persona» no cambian. Lo que debe validar una persona: que la cookie anti-CSRF cabe en esa excepción (la guía de la AEPD no la nombra; encaja por su finalidad) y que la información sobre cookies exentas puede quedarse en la documentación, fuera de la primera capa.
