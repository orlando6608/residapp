# «Pregunta a ResidApp» en Documentos de CJ: lectura de protección de datos

**BORRADOR del agente `dpo-residapp`, 2026-12-22. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Segunda lectura experta, no un dictamen. Objeto: `docs/producto/preguntar-a-residapp-propuesta.md` (antes `preguntas-a-residapp-cj-propuesta.md`), sin construir ni aprobar. Los apartados 1 a 9 leen su primera versión, solo con CJ y Documentos de CJ. No se ha tocado código ni otros documentos.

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
