# Propuesta funcional y técnica: Módulo único de Voz Interactivo («Nivel 3 acotado»)

> **Estado:** Borrador / Propuesta de producto y arquitectura (2026-12-08). Preparado para revisión de producto (CJ), privacidad (`dpo-residapp`), arquitectura (Orlando) y entrega a **Claude Code** antes de redactar un ADR definitivo o tocar código.  
> **Origen:** Evolución planteada por Orlando sobre las limitaciones del dictado actual (`DICTADO_VOZ`, ADR 0009, ADR 0011, ADR 0015 y ADR 0018).

---

## 1. Propósito y encaje comercial en ResidApp

El módulo actual `DICTADO_VOZ` (ADR 0009 y ADR 0015) está muy acotado: solo permite dictar un cambio en una pantalla concreta de Auxiliar (`RegistrarCambio`).

Esta propuesta plantea evolucionarlo hacia **un único módulo opcional de voz completo** que reúne dictado y **Asistente de Voz Interactivo («Nivel 3 acotado»)**: una interfaz conversacional *push-to-talk* multilingüe que entiende el contexto de pantalla y perfil del profesional, le guía con pasos breves en pantalla y voz natural, resalta controles, propone navegación o pre-rellenado, y confirma sus acciones bajo validación visual en pantalla.

### Encaje como módulo único opcional de pago (ADR 0015)

- **App base más económica con todas las funcionalidades:** toda residencia que contrata ResidApp base dispone del 100 % de las funcionalidades de la plataforma operadas manualmente por pantalla.
- **Un único módulo de voz aparte por coste variable:** la interacción por voz (STT + LLM + TTS) genera gasto variable de APIs de IA; por ello permanece fuera de la base como **un único módulo opcional completo** en `CenterModules` (evolución/ampliación directa de `DICTADO_VOZ`, con una única activación comercial y contractual por centro, no dividido en dos productos).
- **Sin datos propios (`HasOwnData = false`):** si un centro no contrata el módulo (o vence su vigencia), las funciones de voz desaparecen de la interfaz y sus endpoints responden `404`.

---

## 2. Decisiones de alcance ya fijadas en esta propuesta

1. **Perfiles cubiertos:** todos los perfiles profesionales (`Auxiliar`, `Enfermería`, `Medicina`, `Dirección Clínica`, `Administración`, `Plataforma` y `Portal Familiar`). **Portal Familiar quiero incluirlo.**
2. **Activación *push-to-talk*:** el usuario inicia cada turno pulsando un botón táctil accesible (`btn-lg`) o el **botón físico del auricular** (cuando el dispositivo/navegador lo soporte). Nunca escucha en segundo plano de forma continua.
3. **Conciencia de contexto no clínico:** el asistente conoce el **perfil activo**, los **permisos del ámbito**, la **ruta/pantalla actual**, el **idioma seleccionado por el usuario** y las fichas verificadas de `src/ResidApp.Web/Guia/*.json` (`GuiaCatalogo`). En el asistente de guía **nunca** se envían nombres ni identificadores de residentes al proveedor IA.
4. **Confirmación de datos clínicos (con auricular vs. sin auricular):**
   - **Con auricular conectado:** el asistente **puede pedir confirmación hablada de datos clínicos** (ej.: *"¿Confirmas fiebre de 38,2? Debes confirmarlo en pantalla."*), pero **siempre escribe primero los valores en pantalla y espera confirmación visual/táctil obligatoria** antes de guardar, para evitar que errores de audición o transcripción generen registros clínicos no deseados.
   - **Sin auricular (altavoz):** el uso del asistente **se permite**, pero con política de discreción: el auricular es **recomendado** en planta (Auxiliar, Enfermería), no obligatorio como bloqueo duro. Cuando no haya auricular conectado en planta, se recomienda activar un **modo discreto por defecto** (texto en pantalla + tonos/*earcons* suaves, sin leer datos clínicos por altavoz delante de residentes); en perfiles de despacho (`Medicina`, `Dirección Clínica`, `Administración`, `Plataforma`) el auricular es opcional.
5. **Idiomas desde el inicio (`es`, `ca`, `en`):** el módulo de voz debe diseñarse desde el inicio preparado para entender y hablar en el **idioma seleccionado por el usuario** (**español, catalán o inglés**). *(Nota: hay que coordinar esto explícitamente con el ADR 0018, actualmente en estado propuesta solo para `es`/`ca` y sin catalán en la primera versión del dictado).*

---

## 3. Fricciones con los ADR actuales y adaptaciones propuestas

### 3.1. Enmienda al ADR 0009 (`docs/decisiones-arquitectura/0009-nfc-voz-acceso-fisico.md`)

**Límites actuales en el ADR 0009:**
- Concibe la voz exclusivamente como dictado unidireccional en «Registrar cambio».
- Establece que *"la confirmación de los valores clínicos se hace siempre en pantalla, no por lectura en voz alta ni por respuesta hablada"*.
- Considera el auricular con micrófono solo una *"mejora opcional"*, sin distinguir comportamiento acústico con o sin auricular ni contemplar botón físico.
- Fija el alcance solo PWA en primer plano y prohíbe el reconocimiento de voz nativo del navegador (por envío de audio a Google).

**Adaptaciones propuestas:**
1. **Mantener la confirmación táctil obligatoria y matizar la lectura en voz alta:**
   - Ningún valor clínico se guarda ni se da por confirmado por voz: el registro válido exige siempre **verificación visual y toque en pantalla** (manteniendo el modo estricto del dictado).
   - **Con auricular conectado**, se autoriza que la app **lea en voz alta el dato clínico sugerido** para invitar a su revisión en pantalla (ej.: *"¿Confirmas fiebre de 38,2? Debes confirmarlo en pantalla."*), sin mencionar nunca el nombre ni datos identificativos del residente en la petición a la IA.
   - **Sin auricular**, nunca se leen valores clínicos por altavoz en planta; se confirman acciones de pantalla con **tonos cortos (*earcons*)** o mensajes genéricos no clínicos según el modo elegido.
2. **Guía de uso y navegación hablada:**
   - Autorizar la respuesta hablada (TTS) para guía de uso, pasos breves y confirmaciones de opciones/navegación en pantalla cuando esté activo el «Modo voz interactivo».
3. **Política de auriculares:**
   - Mantener la prohibición de STT del navegador (Google) y el alcance PWA en primer plano.
   - Formalizar el **auricular con ANC, micrófono cercano y botón físico** como configuración **recomendada** en planta (permitiendo operar sin él en modo discreto/visual o bajo aviso).
4. **Soporte progresivo a botón físico:** definir el botón físico del auricular como disparador *push-to-talk* en Chrome Android cuando el navegador entregue eventos multimedia (`MediaSession` / teclas multimedia), conservando siempre el botón táctil en pantalla como respaldo obligatorio.

---

### 3.2. Nuevo ADR o enmienda al ADR 0011 (`docs/decisiones-arquitectura/0011-arquitectura-ia.md`)

**Límites actuales en el ADR 0011:**
- Aprueba **un solo caso de uso**: extracción estructurada de texto libre en el dictado.
- No crea `IChatProvider` ni `IEmbeddingProvider` y no contempla síntesis de voz (`ITextToSpeech`).
- Descarta *tool calling* y agentes que encadenen acciones.
- Autoriza únicamente a **Mistral** (`IaOptions.ProveedoresAutorizados = ["Mistral"]`) con `voxtral-mini-latest` y `mistral-small-latest`, y descarta la caché de respuestas (porque el dictado lleva datos de salud).

**Adaptaciones propuestas:**
1. **Aprobar el segundo caso de uso del módulo único de voz:** *«Asistente interactivo de guía, navegación y confirmación guiada»*.
2. **Nuevos puertos en `ResidApp.Application/Ports/` (preparados para `es`, `ca`, `en`):**
   - `ISpeechTranscriber`: mantener contrato con parámetro `language` explícito (`es`, `ca`, `en`), sin autodetección ciega si el usuario ya tiene idioma seleccionado.
   - `IGuidedAssistant` (sobre salida estructurada estricta, **sin chat abierto libre**): el modelo recibe el idioma del usuario (`language`) y responde con un **esquema JSON estricto**:
     - `textoPantalla`: explicación breve (máx. 2–3 pasos) en el idioma seleccionado.
     - `textoLocucion`: frase corta y natural para TTS en el idioma seleccionado (sin Markdown, códigos internos ni nombres de residentes).
     - `fichaCodigo`: código de `GuiaFicha` si aplica (validado contra `GuiaCatalogo`).
     - `accionPropuesta`: identificador simbólico de un catálogo cerrado (`NAVEGAR_RUTA`, `RESALTAR_CONTROL`, `INICIAR_DICTADO`, `LEER_CONFIRMACION_PANTALLA`, `NINGUNA`) validado en servidor contra los permisos del perfil activo.
     - `elementosResaltar`: textos exactos de `Botones` / `Campos` extraídos de la ficha verificada.
   - `ITextToSpeech`: puerto independiente del proveedor que recibe `(texto, language, cancellationToken)` y devuelve audio reproducible desde `blob:` (compatible con `SecurityHeaders.cs`).
3. **Blindaje de datos y *tool calling*:**
   - Sigue **prohibido** cualquier *tool calling* sobre la base de datos de residentes o historial clínico.
   - Para la locución de confirmación clínica en pantalla (ej. *"¿Confirmas fiebre de 38,2? Debes confirmarlo en pantalla."*), la frase se construye en servidor/cliente con el dato ya estructurado en pantalla **sin incluir nombre ni identificador del residente**, y solo pasa por `ITextToSpeech` si el usuario tiene el modo hablado con auricular activo.
4. **Caché selectiva permitida (solo contenido no clínico):**
   - Para el dictado clínico sigue prohibida la caché.
   - Para el **asistente de guía**, los audios TTS de pasos estáticos de `Guia/*.json` y frases fijas de navegación (en `es`, `ca`, `en`) **sí pueden cachearse en servidor** (clave = hash de texto + idioma + voz), reduciendo latencia a ~0 ms y bajando el coste variable.
5. **Proveedor TTS y región UE:**
   - Verificar si Mistral (`https://api.eu.mistral.ai/`) ofrece `voxtral-mini-tts-latest` en UE con calidad adecuada en **español, catalán e inglés**, latencia baja y retención cero contractual.
   - Si no cubre los 3 idiomas (especialmente **catalán**) o latencia, evaluar añadir un segundo proveedor autorizado en `IaOptions.ProveedoresAutorizados` (candidato natural: **Azure AI Speech Neural TTS** en región europea, que cuenta con voces neuronales oficiales en `es-ES`, `ca-ES` y `en-*`) **previo** ADR específico, contrato de encargado y EIPD.
6. **Límite de tasa separado:** mantener `IaOptions.RateLimitPolicy = "dictado"` (`PeticionesPorMinuto = 6`) y añadir una política específica (ej. `"asistente-voz"`) dimensionada para turnos conversacionales cortos.

---

### 3.3. Adaptación del ADR 0015 (`docs/decisiones-arquitectura/0015-modulos-opcionales.md`)

**Situación actual:**
- `CenterModules` (`src/ResidApp.Domain/Modules/CenterModules.cs`) define `DICTADO_VOZ` con `HasOwnData = false` y `UsesThirdParty = true`, asociado a `docs/privacidad/ficha-modulo-dictado-voz.md` (v1) y 4 condiciones bloqueantes.

**Adaptación propuesta:**
- Consolidar **un único módulo completo** en `CenterModules` (ampliando `DICTADO_VOZ` o renombrando su nombre visible comercial a «Voz interactiva y dictado», con actualización de `PrivacySheetVersion = "2"` de su ficha de privacidad para cubrir TTS, guía contextual y locución con auricular).
- Mantener el patrón estricto del ADR 0015: `HasOwnData = false`, `UsesThirdParty = true`, activación/baja exclusiva por Plataforma con vigencia contractual, interruptor global de entorno y respuesta `404` cuando no esté contratado o esté vencido.

---

### 3.4. Alineación necesaria con el ADR 0018 (`docs/decisiones-arquitectura/0018-aplicacion-en-catalan-y-castellano.md`)

**Fricción detectada en el repo:**
- El ADR 0018 está actualmente en estado **propuesta**, contempla solo `es` y `ca` (deja `Plataforma` siempre en castellano, no contempla `en` y deja el dictado en catalán fuera de la primera versión).
- Además, `Program.cs` hoy solo configura `es-ES` y los JSON de `src/ResidApp.Web/Guia/` existen solo en castellano.

**Adaptaciones a coordinar:**
1. Aunque la interfaz completa de ResidApp siga su calendario propio de traducción (ADR 0018), el **contrato técnico del módulo de voz** (`ISpeechTranscriber`, `IGuidedAssistant`, `ITextToSpeech`, preferencias del widget y caché de audio) debe aceptar el código de idioma (`es`, `ca`, `en`) desde el primer día sin acoplamientos rígidos a `es-ES`.
2. Definir en qué orden se localiza la fuente de conocimiento del asistente (`Guia/*.json`) a `ca` y `en` (o si el LLM traduce respuestas de guía a `en`/`ca` manteniendo los nombres literales de los botones visibles en la UI actual para poder resaltarlos en el DOM).
3. Revisar con Orlando si `Plataforma` también admite idioma de voz o si en Plataforma el asistente habla solo en castellano como fija el ADR 0018.

---

## 4. Propuesta técnica de arquitectura (fluidez natural y seguridad)

### 4.1. Motor de contexto determinista sobre `GuiaCatalogo`

1. Reutilizar `GuiaCatalogo` (`src/ResidApp.Web/Models/GuiaModels.cs`), que ya carga en memoria las fichas de `Guia/*.json` verificadas por `GuiaDerivaTests`.
2. **Pre-filtrado determinista en C# (antes de llamar al LLM):**
   - Filtrar por `SystemProfile` activo + `GuiaComun` (`para-todos`) + `GuiaGlosario`.
   - Filtrar por `Permisos`: descartar fichas cuyos permisos no tenga el ámbito actual (`ActiveProfileScope`).
   - Priorizar fichas cuyas `Rutas` coincidan con la ruta actual (`Controller/Action`) y puntuar por `Palabras`, `Pregunta` y `Mensajes` frente a la transcripción STT.
   - Enviar al LLM únicamente el **top 3–5 fichas** (~2.500–3.500 tokens), evitando enviar los ~656 KB completos de `Guia/*.json`.

### 4.2. Flujo de interacción de baja latencia percibida

Un turno *push-to-talk* secuencial (subir audio → STT → LLM → TTS → reproducir) tarda típicamente 1,5–3,5 s. Para lograr una interacción **natural y agradable**:

1. **Feedback inmediato al soltar el botón:** tono local (*earcon* *"recibido"*) + indicador visual accesible (`aria-live`).
2. **Respuesta en dos tiempos (texto primero, audio enseguida):** el endpoint devuelve el JSON estructurado (texto en pantalla + ficha + acción/elementos a resaltar) y entrega de inmediato el audio TTS del `textoLocucion` corto para reproducirlo vía `blob:`.
3. **Confirmaciones de pantalla a 0 ms (*earcons* + clips estáticos):** banco de sonidos propios en `wwwroot/audio/` (compatibles con `media-src 'self'` de `SecurityHeaders.cs`) o Web Audio para: inicio/fin de escucha, selección en pantalla, avance de paso y aviso/error. Clips TTS estáticos pre-cacheados por idioma (`es`/`ca`/`en`) para transiciones frecuentes.
4. **Resaltado seguro en UI (`wwwroot/js/asistente-voz.js`):**
   - El script inyectado desde `_Layout.cshtml` (solo cuando el módulo esté activo y haya sesión válida) localiza botones/campos de la vista actual mediante los textos exactos de `GuiaPaso.Botones` / `GuiaPaso.Campos` (garantizados por `GuiaDerivaTests`) o atributos `data-guia-*` progresivos.
   - Resalta conforme a `docs/bocetos-pantallas/guia-diseno-sistema-visual.md` (WCAG 2.2 AA, claro y oscuro, nunca solo por color).
   - Para navegar a otra pantalla, muestra un botón `btn-lg` (*"Ir a …"*) o ejecuta la transición dentro del catálogo permitido cuando el usuario confirme.
5. **Confirmación clínica asistida (con auricular):**
   - Cuando el dictado (`DictarCambio`) u otra entrada asistida rellene valores clínicos en pantalla y haya auricular conectado + modo interactivo activo, se genera la locución breve (ej. *"¿Confirmas fiebre de 38,2? Debes confirmarlo en pantalla."*) mientras los controles quedan marcados para **toque obligatorio de revisión en pantalla**.
6. **Memoria conversacional efímera y segura:** guardar en `sessionStorage` únicamente los últimos 3–5 turnos de ayuda (resumen de consulta + código de ficha + paso actual), limpiándolo al cerrar sesión o cambiar de perfil/centro (`directrices-pwa-movil.md`).

### 4.3. Control técnico de audio y política de auriculares

- **Captura con limpieza ambiental:** `getUserMedia({ audio: { echoCancellation: true, noiseSuppression: true, autoGainControl: true } })`.
- **Selector explícito de modo en la UI:** `Silencio` / `Solo sonidos` / `Voz + sonidos`, apagable en un toque.
- **Detección orientativa de auricular (sin bloqueo duro):** mediante `navigator.mediaDevices.enumerateDevices()`, detectar si hay auricular/Bluetooth conectado para:
  - En **planta (Auxiliar / Enfermería) sin auricular:** mostrar recomendación discreta de conectar auricular, activar por defecto el modo seguro sin lectura clínica por altavoz y permitir su uso.
  - Con **auricular conectado:** habilitar el modo interactivo completo, incluida la pregunta hablada de confirmación de valores clínicos antes del toque en pantalla.

---

## 5. Investigaciones pendientes (antes de implementar)

| Área | Qué investigar / verificar | Por qué importa |
| --- | --- | --- |
| **Proveedor STT + TTS en `es`, `ca`, `en` (UE)** | Verificar en `https://api.eu.mistral.ai/`: (1) precisión de `voxtral-mini-latest` en **catalán** e **inglés** además de castellano; (2) disponibilidad, voces y latencia de `voxtral-mini-tts-latest` en `es`/`ca`/`en` con retención cero. Comparar frente a Azure AI Speech (UE). | El catalán y el inglés desde el inicio son requisito clave; si Mistral no ofrece TTS en catalán o falla calidad, habrá que autorizar Azure Speech UE o similar en `IaOptions`. |
| **Idioma de usuario vs. UI (`ADR 0018`)** | Verificar cómo se almacenará la preferencia de idioma (`es`/`ca`/`en`) cuando todavía no esté implementado el ADR 0018, y si en Inglés la UI sigue en español mientras el asistente habla en inglés citando botones literales en español. | Si el botón en pantalla dice `"Registrar cambio"` pero el asistente habla en inglés, debe decir qué botón pulsar sin inventar traducciones inexistentes. |
| **Botón físico y Bluetooth HFP en Android** | Probar en Chrome para Android cómo responde `navigator.mediaSession` / eventos multimedia con auriculares ANC Bluetooth/USB-C en primer plano y medir el retardo al conmutar Bluetooth HFP (micrófono) ↔ A2DP (audio). | El cambio de perfil Bluetooth SCO en Android puede recortar el inicio del audio o añadir 0,5–1 s de latencia; hay que medirlo en hardware real. |
| **Detección fiable de auricular en Chrome Android** | Comprobar qué devuelve `enumerateDevices()` en tablets/móviles Android con auricular Bluetooth y USB-C tras conceder permiso de micrófono (etiquetas `deviceId`/`label` y cambios `devicechange`). | La distinción automática «con auricular» vs «sin auricular» depende de lo fiable que sea esta señal en Android real. |
| **Precisión con ruido de planta** | Medir tasa de acierto de `voxtral-mini-latest` en habitación/pasillo con ruido de 60–65 dB usando auricular ANC vs. micrófono integrado. | Garantiza que el micrófono cercano no capte voces de residentes ni genere falsos comandos. |
| **Cobertura de `Guia/*.json`** | Auditar si faltan rutas (`Rutas`) o pantallas recientes de Enfermería/Medicina/Administración/Dirección/Plataforma en `Guia/*.json`. | Sin `Rutas` completas en `GuiaCatalogo`, el asistente pierde contexto automático de pantalla. |
| **Lectura DPO (`dpo-residapp`) y CJ** | (1) Validar con CJ el matiz al ADR 0009 (anuncio hablado de dato clínico sugerido solo con auricular + toque obligatorio en pantalla). (2) Evaluar con `dpo-residapp` el tratamiento efímero de voz en 3 idiomas, ruido con terceros, locución clínica con auricular, `sessionStorage` y caché de audios estáticos. | Regla de `CLAUDE.md`: obligatorio consultar a `dpo-residapp` antes de crear/modificar ADR de IA y a CJ ante cambios de flujo clínico. |

---

## 6. Pruebas pendientes (criterios de aceptación)

### 6.1. Pruebas automatizadas en `.NET` (`tests/`)
1. **Aislamiento, autorización y fail-closed (`UnitTests` / `IntegrationTests`):**
   - El asistente **nunca** devuelve fichas, pasos ni rutas de otro `SystemProfile` ni de permisos ausentes en `ActiveProfileScope`.
   - Portal Familiar no expone el módulo aunque el centro lo tenga contratado porque se contratra aparte.
   - Sin módulo contratado/vigente o sin clave global `IA:...`, responde `404` sin invocar al proveedor.
   - Si el LLM propone una ruta fuera del catálogo permitido o JSON inválido, el servidor la descarta.
2. **Privacidad, idiomas y consistencia del repo (`UnitTests`):**
   - La auditoría no registra audio, transcripción, texto de consulta ni `residenteId`.
   - Ninguna llamada al proveedor incluye nombres ni identificadores de residentes.
   - Pruebas parametrizadas para `es`, `ca` y `en` (selección de idioma en STT, prompt y TTS).
   - Mantener en verde `IndiceDeFuentesTests` (cuando se añada el ADR), `GuiaDerivaTests` y `AtajosDeLecturaTests`.
3. **Pruebas funcionales (`FunctionalTests`):**
   - Flujo completo con dobles falsos (`FakeSpeechTranscriber`, `FakeGuidedAssistant`, `FakeTextToSpeech`): recepción de audio, esquema estructurado + audio `blob:`, verificación de que el valor clínico sugerido **solo se guarda tras toque en pantalla** (incluso con confirmación hablada habilitada), degradación elegante ante fallo transitorio y límite `429`.

### 6.2. Pruebas en navegador y hardware real
1. **UI y accesibilidad (`probar-en-navegador`):**
   - Revisar en **modo claro y oscuro**, viewport móvil (`<= 480px`) y tablet, contraste WCAG 2.2 AA y foco con lector de pantalla.
2. **Pruebas de campo en tablet/móvil Android con auricular ANC:**
   - Medir latencia total (*soltar botón → texto visible → inicio de locución*) en `es`, `ca` y `en`.
   - Medir transición Bluetooth HFP/A2DP y comportamiento de `enumerateDevices()` / botón físico en auriculares reales candidatos para planta.
   - Verificar que **sin auricular** nunca se verbalizan valores clínicos por altavoz, y que **con auricular** la locución clínica siempre exige confirmación táctil en pantalla.
   - Verificar corte inmediato del micrófono al bloquear pantalla, cambiar de pestaña o desactivar el modo interactivo.

---

## 7. Secuencia recomendada para Claude Code

1. **No escribir código funcional todavía.** Someter este documento a:
   - Revisión clínica/producto de **CJ** (en especial la confirmación hablada con auricular manteniendo toque obligatorio en pantalla, y el catálogo de perfiles).
   - Lectura previa del agente **`dpo-residapp`** (voz multilingüe, TTS, auricular en planta, caché estática no clínica).
2. **Ejecutar PoC técnica acotada** en rama aparte:
   - Evaluar `voxtral-mini-latest` + TTS (Mistral vs. Azure AI Speech UE) en **español, catalán e inglés**.
   - Probar `enumerateDevices()`, botón físico y conmutación Bluetooth HFP/A2DP en Chrome Android real.
3. **Formalizar el nuevo ADR** (enmendando ADR 0009, 0011, 0015 y coordinando con ADR 0018, enlazado en `docs/INDICE.md` para no romper `IndiceDeFuentesTests`) y actualizar la ficha de privacidad en `docs/privacidad/`.
4. **Implementar por incrementos** siguiendo `CLAUDE.md` (puertos en `Application`, adaptador en `Infrastructure/IA`, interfaz WCAG 2.2 AA en `Web`, pruebas en `tests/`, y consulta final a `qa-revisor-residapp` y `doc-usuario-residapp`).
