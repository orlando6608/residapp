# Contraste de dos propuestas con lo ya decidido: asistente de voz y simulador de pruebas

> **Estado:** análisis (2026-12-09) con las decisiones de Orlando del mismo día (§6). **No autoriza construir.** Contrasta con el repositorio las dos propuestas del 2026-12-08:
> [asistente-voz-interactivo-propuesta.md](asistente-voz-interactivo-propuesta.md) y [simulador-agentes-pruebas-propuesta.md](simulador-agentes-pruebas-propuesta.md).
> Cada afirmación del repositorio se comprobó leyendo el fichero o el código (las dudas van marcadas **[A verificar]**). Lo que está por decidir va como **[Decidir]** y dice quién decide.
> Palabras técnicas: *puerto* = interfaz que dice qué se necesita sin decir quién lo hace; *STT* = voz a texto; *TTS* = texto a voz; *LLM* = modelo de lenguaje.

## 1. Veredicto en cuatro líneas

1. **Voz:** la idea de fondo (una guía hablada que sabe en qué pantalla estás y no ve datos de residentes) encaja con lo que Orlando ya quería el 2026-11-27 y con la Guía por perfil que ya existe. Pero **la propuesta se salta tres cosas medidas o decididas**: que `enumerateDevices()` no prueba adónde sale el sonido, que el valor clínico no debería ir a un TTS de servidor, y que el ADR 0011 pide demostrar que lo determinista no basta antes de usar un modelo. Además mete el **inglés** y el **Portal Familiar**, que hoy no tienen ninguna decisión detrás.
2. **Simulador:** el esqueleto es sólido y se apoya en piezas que ya existen. Lo que hay que corregir es qué se promete: **un robot no mide las metas de `objetivos.md`** (son de personas) y su Capa 1 repite en parte lo que ya cubren unas 2.900 pruebas automáticas.
3. **Ninguna de las dos se puede empezar a construir hoy.** La de voz depende de tres cosas pendientes que ya estaban en la lista (§2.5); la del simulador, de decisiones de Orlando (§3.5).
4. **Lo más aprovechable de cada una** está en §2.3 y §3.3.

## 2. Asistente de voz interactivo

### 2.1 Lo que ya existe y se reutiliza (evita código nuevo)

| La propuesta crea… | Ya hay… | Qué hacer |
|---|---|---|
| Contrato `ISpeechTranscriber` «con parámetro `language`» | **[Hecho]** `ISpeechTranscriber.TranscribeAsync(audio, contentType, language, ct)` ya lo tiene (`Application/Ports/IVoiceDictation.cs`). | Nada: ya cumple. |
| Puerto `IGuidedAssistant` con salida de esquema estricto | **[Hecho]** `IStructuredGenerator.GenerateAsync<T>(promptName, input, schema, ct)`: prompt versionado en git + esquema + «devuelve null si no cumple». | Reutilizarlo con otro prompt y otro esquema; un puerto nuevo solo si hace falta de verdad (regla de `CLAUDE.md`: mínimo código). |
| Motor determinista sobre `GuiaCatalogo` | **[Hecho]** 165 fichas (≈656 KB) con `Pregunta`, `Palabras`, `Permisos`, `Rutas`, `Mensajes`, `Pasos` con `Botones` y `Campos`. `GuiaDerivaTests` ya obliga a que los permisos sean los del código, las rutas existan como acciones de un controlador y los botones, campos y mensajes sigan en las vistas. | Es la mejor base posible. Ojo: ese test garantiza que las rutas **existen**, no que **estén todas** (solo Plataforma tiene el control de «toda acción está en una ficha»): la auditoría de cobertura que pide la propuesta es real. |
| Módulo opcional con 404 si no está contratado | **[Hecho]** `DICTADO_VOZ` (`HasOwnData = false`, `[RequiereModulo]`, comprobación en el caso de uso, clave global de Mistral como interruptor maestro, ficha de privacidad v1). | Ver §2.2, punto 6. |
| Cabeceras compatibles con audio | **[Hecho]** `media-src 'self' blob:`, `connect-src 'self'`, `microphone=(self)` (`SecurityHeaders.cs`). | Nada. |
| Límite de tasa propio | **[Hecho]** `IaOptions.RateLimitPolicy = "dictado"`, 6 por minuto. | La política nueva `asistente-voz` es razonable. |
| Pruebas con micrófono falso y audios generados | **[Hecho]** `tools/PruebaDictado` genera audios con el TTS de Mistral (en el historial del 2026-10-23 figura `voxtral-mini-tts-3`, voz Elena; la propuesta escribe `voxtral-mini-tts-latest`: **[A verificar]** el nombre vigente) y los Chrome de prueba usan `--use-fake-device-for-media-stream`. | Para la PoC de precisión en `ca` y `en`, sirve tal cual. |
| Medir micrófono, auricular, botón y voz del aparato | **[Hecho]** `tools/prueba-voz/` (resultados del 2026-11-28 en `RELEVO.md`; la página guiada del 2026-12-02 **sigue sin probarse en el móvil con el auricular**). | La propuesta repite como «pendiente» investigación que ya está medida en parte (§2.2, puntos 1 y 7). |
| Dobles falsos (`FakeSpeechTranscriber`…) | **[Hecho]** el dictado ya se prueba con proveedores falsos. | Mismo patrón. |

### 2.2 Dónde choca con lo decidido, medido o pendiente

1. **Detectar el auricular con `enumerateDevices()` y, con eso, leer valores clínicos en voz alta.** Choca con lo anotado en `RELEVO.md` (2026-12-02, hipótesis 5 y 6): Chrome en Android **no deja elegir la salida de audio** (`setSinkId`), un micro de auricular **no prueba que el sonido salga por él**, y el fallo peligroso es que el auricular se desconecte a media frase y la aplicación siga hablando por el altavoz **sin enterarse**. La propuesta dice que la detección es «orientativa, sin bloqueo duro» y luego la usa de puerta para la lectura clínica: son cosas incompatibles.
   **Lo que ya estaba propuesto (sin aprobar):** pitidos y frases neutras siempre; voz con contenido solo si la persona la activa y **supera una prueba al empezar** (frase neutra, «¿la has oído en el auricular? Sí / No»). Es más robusto que la detección. **[Decidir]** Orlando, y antes `dpo-residapp` y CJ: reabrir del ADR 0009 «no por respuesta hablada».
2. **Mandar el valor clínico («fiebre de 38,2») a un TTS de servidor.** Hay una vía que no saca nada del aparato: la voz local del navegador (`speechSynthesis`). En la prueba del 2026-11-28 salió «español España · en el aparato» y funcionó en modo avión (en Edge, la lista de voces salió vacía). `RELEVO.md` (hipótesis 8) ya propone aceptar **solo voces del aparato**. Propuesta: **todo lo que lleve valores va por voz local**; el TTS de servidor, si llega a hacer falta, solo para frases fijas sin datos. Límite a medir: qué voces `ca` y `en` trae cada Android.
3. **«Nunca se envían nombres al proveedor».** Es cierto del texto del *prompt*, no del **audio**: si la persona dice «las alergias de Carmen», el nombre viaja en la voz a Mistral (y puede colarse la voz de un residente; por eso `RELEVO.md` descartó el micrófono abierto todo el turno, y el pulsar-para-hablar de la propuesta lo respeta). La redacción debe decir lo que es: el audio puede llevar datos personales y lo protege el contrato y la retención cero, que hoy **no están comprobados** (ficha del dictado: ninguna condición cumplida; `avisos-abiertos.md`: la dirección europea de Mistral sin comprobar).
4. **Un segundo caso de uso de IA.** El ADR 0011 aprueba uno solo (el dictado) y fija el orden para abrir otro: un caso de uso que **las reglas no resuelvan**, visto bueno de CJ si toca datos o decisiones clínicas, contrato y EIPD del proveedor, y ADR nuevo. Falta el primer paso, que es el criterio de Orlando (2026-10-21) de comprobar antes si lo determinista basta. Con el motor de §2.1 ya puntúas fichas por `Palabras`/`Pregunta`; **STT + ese ranking + leer el texto verificado de la ficha** da una guía hablada **sin LLM**, sin esquema nuevo y sin riesgo de que un modelo invente un botón que no existe. El modelo solo añadiría tolerancia a frases libres: se mide en la PoC (§2.4) con transcripciones reales antes de aprobarlo. Además, aunque se use LLM, mejor que **elija** una ficha entre las 3–5 candidatas a que **redacte** el texto («textoPantalla»): lo redactado hay que verificarlo; lo elegido ya está verificado.
5. **Caché de audios en servidor.** El ADR 0011 descarta la caché de respuestas (por los datos de salud); la propuesta la reabre solo para texto no clínico. Más simple y sin tocar ese punto: **clips fijos pregenerados** con la herramienta existente y servidos desde `wwwroot/audio` (sin TTS en tiempo de ejecución, sin tercero, sin clave de caché).
6. **Un único módulo para todo y para todos.** CJ contestó (2026-10-30) que lo opcional es el dictado y la exportación (esta pasó luego a base). Una guía hablada para todos los perfiles es **otra función**: **[Decidir]** Orlando si es base u opcional (afecta al precio), y preguntar a CJ. Ampliar `DICTADO_VOZ` obliga a subir su ficha a v2 y que cada centro la vuelva a aceptar; hoy ningún centro real lo tiene (ninguna condición cumplida), así que **cambiarlo ahora cuesta poco y después mucho**. La alternativa, un módulo aparte que dependa del dictado, es la primera con dependencias y el ADR 0015 (punto 5) deja esa regla sin fijar. Y **Plataforma** no cabe en «módulo por centro»: vive en el centro reservado `PLATAFORMA` y en la idea de consultas del 2026-11-27 Orlando la planteó como función propia, no como módulo.
7. **Idiomas.** `ca`: el ADR 0018 es solo propuesta, la interfaz y las fichas están en castellano y el propio ADR deja el dictado en catalán fuera de la primera versión, con un paso previo (probar Voxtral con voz real en catalán y actualizar el ADR 0011 con el DPO). **`en` no está en ningún documento**: el ADR 0018 lo deja fuera de alcance y el 0013 exige revisión del DPO por idioma. Un asistente que habla inglés citando botones en español no se entiende (lo reconoce la propia propuesta, §5 fila 2). Propuesta: el parámetro `language` ya existe; primera versión en `es`; `ca` cuando la guía de esa área esté traducida (ADR 0018, punto 12); `en` solo si Orlando lo decide expresamente.
8. **Portal Familiar.** La propuesta lo incluye (§2) y luego dice que no lo expone aunque el centro tenga el módulo «porque se contrata aparte» (§6.1): **se contradice**. Es además otra clase de interesados (familiares, no personal): otra base jurídica, otra información y la voz de personas que no firman el anexo del centro. El Portal Familiar tiene decidido su catalán (ADR 0013, aceptado pero **sin construir**) y ninguna IA; el ADR 0011 ni siquiera permite traducir con IA un comunicado. **[Decidir]** Orlando; antes, `dpo-residapp`. Hasta entonces, fuera de la primera versión.
9. **El botón físico del auricular.** Lo medido (2026-11-28): la pulsación simple llega como `pause`, la doble como `nexttrack` una vez, la triple no llega, y **parar con el micro abierto falló en la mayoría** (2 de 6 en Edge, 2 de 7 en Chrome). Sirve como **«empezar a hablar»** y nada más; **el fin del turno no puede depender del botón**. Falta comparar pantalla, botón y parada automática al callar (`RELEVO.md`, punto 2).
10. **Pantalla bloqueada.** La propuesta pide cortar el micro al bloquear. Coincide con el ADR 0009 (solo en primer plano) y con lo medido (con la pantalla bloqueada la página **no recoge la voz y lo da por abierto**: fallo silencioso). Añadir lo que `RELEVO.md` anota como pendiente: comprobar si `visibilitychange` avisa a tiempo para parar y avisar.
11. **Lo que Orlando pedió el 2026-11-27 y la propuesta no recoge:** sugerir **preguntas cercanas** en lugar de «no sé responder» y **registrar lo que quede sin resolver**. Y la regla de `CLAUDE.md` sobre **fallos de lectura**: si falla la transcripción o la respuesta, el asistente debe **decir** «No se ha podido… Vuelve a intentarlo», no callar ni dar una guía vacía (la propuesta dice «degradación elegante»; hay que precisar que no es silencio).
12. **Memoria en `sessionStorage` (3–5 turnos)** y **resaltado de controles**: son extras sin necesidad demostrada. Para una primera versión sobran (mínimo código).

### 2.3 Qué aprovechar tal cual

- La guía contextual sobre `Guia/*.json`, filtrada **en servidor** por perfil, permisos y ruta antes de enviar nada, con un tope de 3–5 fichas.
- Acciones de un **catálogo cerrado** validado en servidor contra los permisos (compatible con el ADR 0011 mientras sea cerrado: no es un agente que encadene acciones).
- Pulsar para hablar, micrófono solo mientras se pulsa (ya es lo que hace `dictado.js`), `echoCancellation`, y el selector `Silencio / Solo sonidos / Voz + sonidos`: coincide con el diseño propuesto en `RELEVO.md` (pitidos y frases neutras siempre).
- La lista de pruebas de §6 de la propuesta (aislamiento por perfil, 404 sin módulo, ruta inventada por el modelo descartada, la auditoría no guarda audio ni texto, pruebas en `es`/`ca`): buena y se puede enlazar con `AtajosDeLecturaTests`.
- Mantener `Plataforma` en castellano (ADR 0018) y preguntarlo, como hace la propuesta.

### 2.4 Orden que propongo (sin construir nada todavía)

0. **Lo pendiente de antes, que esta propuesta da por hecho:** (a) probar con la clave de Orlando que `api.eu.mistral.ai` ofrece los modelos y cubre la retención cero (`avisos-abiertos.md`); (b) la prueba de la página guiada con el auricular (`tools/prueba-voz/RELEVO.md`; hay un recordatorio abierto a Orlando); (c) el dictado real con voz (`guia-pruebas-dictado-orlando.html`). Ampliar la voz sin esto es construir sobre lo no verificado.
1. **Decisiones de Orlando, de una en una:** perfiles de la primera versión (propongo Auxiliar y Enfermería, como el dictado), idiomas, base u opcional, Portal Familiar.
2. **`dpo-residapp`** con la propuesta y este contraste: segundo caso de uso, audio de consulta con nombres posibles, TTS (local frente a servidor), clips fijos, familias. **[A verificar]** lo que la propuesta afirma de Azure Speech (voces `ca-ES` en región europea): el análisis del DPO sobre Azure del 2026-11-15 es provisional, no se pudo leer el contrato de Microsoft y Spain Central no admitía Azure Speech entonces.
3. **CJ:** el matiz del ADR 0009 (lectura de un valor solo con la prueba del auricular superada, y siempre confirmación en pantalla). Es seguridad del flujo clínico.
4. **PoC desechable** (en `tools/`, frases inventadas): ¿acierta el ranking determinista con transcripciones reales de `es` (y luego `ca`)? ¿qué voces locales hay? Con esos números se decide si el LLM hace falta.
5. **ADR nuevo** (el siguiente libre; comprobar `origin/main` antes) que enmiende 0009 y 0011 y coordine 0015 y 0018, enlazado en `docs/INDICE.md`.

## 3. Simulador de pruebas en dos capas

### 3.1 Lo que ya existe (la propuesta lo describe bien)

- **[Hecho]** `.claude/skills/probar-en-navegador/`: `comun.js` exporta `abrirChrome`, `contexto`, `entrar`, `captura`, `desborde`, `errores`, `aspectos` (`claro`, `oscuro`, `movil` a 375 px, `movil-oscuro`); `sembrar.sh` (se niega a correr contra Azure), `alta-juego.js`, `preparar-almendros.js`, `recorrido-intercambio.js`.
- **[Hecho]** Las guías de CJ: 9 guías, **104 pruebas, 36 imprescindibles** (cifras verificadas contando el HTML; `GuiasPruebasRecuentosTests` las mantiene al día), con la estructura que cita la propuesta (`.tema`, `.q-title`, `ol.pasos`, `.esperado`) y la escala A/B/C/D. Cada guía tiene además una página `-flujo.html` que el *parser* debe ignorar, como ya hace esa prueba.
- **[Hecho]** El patrón de informes locales (`tools/prueba-voz/informes/`) y el de micrófono falso.

### 3.2 Ajustes necesarios

1. **Las metas de `objetivos.md` son del piloto con personas** («hipótesis», dice el propio documento). Un agente de IA no mide «tareas críticas sin ayuda ≥ 90 %», y un script de Playwright no mide «cierre sin cambios ≤ 60 s por residente»: hace clic en milisegundos. Propuesta: el informe habla de **señales de fricción** (pasos, clics, esperas del servidor, dudas del agente) y de **regresión entre ejecuciones**, nunca de «meta cumplida». Esa meta la mide el piloto.
2. **La Capa 1 «Día normal», en lo que comprueba, ya está cubierta.** Autoría, perfil activo, aislamiento por asignación y denegación por defecto los verifican hoy 839 pruebas unitarias, 834 funcionales y 1.226 de integración (estado del 2026-12-05). Lo que **no** cubren y el simulador sí: JavaScript real, 375 px, claro y oscuro, foco, accesibilidad (axe) y un recorrido de extremo a extremo con varias cuentas. Centrar la Capa 1 ahí; no volver a probar permisos.
3. **Un robot no valida lo clínico.** Que el simulador pase una prueba de CJ no es que CJ la valide: el informe debe decir «comprobado por robot», no «validado». No toca `respuestas`, `data-version` ni las cuentas de CJ (la propuesta ya lo dice; mantenerlo como regla dura). Y no inventa valores clínicos: los de los escenarios son ficticios y no sirven para fijar rangos (los de temperatura siguen pendientes de CJ).
4. **Entornos.** Cada siembra deja centros y cuentas que no se borran (auditoría inmutable): un simulador que corre a menudo **llena la base local** (ya pasó con `ResidAppPruebas`). Debe usar una **base temporal recreable** y **puerto propio**, y no lanzarse a la vez que las pruebas (poca memoria; y la trampa de «dos sesiones a la vez»). Solo local y datos ficticios; nunca Azure dev con cuentas de CJ.
5. **Dependencias.** `axe-core` y `playwright-core` son paquetes de npm: instalación fuera del repositorio (`--prefix` al scratchpad) y **pidiendo permiso antes**, como ya está acordado.
6. **Capa 2 y el ADR 0011.** Es herramienta de desarrollo con datos ficticios y local: no es una función de IA de la aplicación, así que el ADR 0011 no aplica (la propuesta lo razona bien). Aun así, las capturas van a un proveedor externo: solo con datos ficticios, y el proveedor y el tope de coste los decide Orlando (§3.5).
7. **Estado de los verticales.** El Portal Familiar **ya está construido** (guía 6): la propuesta dice «cuando esté construido». El Modo B (Centro de Día) depende del ADR 0020, que **está cambiando ahora mismo en otra sesión** (B2): empezar por la residencia. Marcar «D · pendiente de vertical» con una marca **explícita por paso** del escenario, no deduciéndola de `roadmap.md` (se quedaría desfasada).
8. **El modo voz** (S4) depende de un asistente que no existe y, con micrófono falso, solo prueba el camino de la aplicación, **no** el auricular, el Bluetooth ni el ruido de planta (`RELEVO.md`). Dejarlo para cuando haya PoC.
9. **Mantenimiento.** Las guías cambian a menudo (la 1 va por la versión `2026-11-20b`): un ejecutor asociado a «guía 1, prueba 4» se rompe en silencio cuando CJ cambia los pasos. Cada ejecutor debe llevar la versión de la guía para la que se escribió y, si no coincide, marcar la prueba como «D · guía cambiada».

### 3.3 Qué aprovechar tal cual

- **S0**: el *parser* de las guías (solo lectura: no hay nada que mantener a mano) y el informe HTML en lenguaje llano, autocontenido, con el anexo técnico plegado y fuera del repositorio.
- Los sensores objetivos por pantalla (errores de consola, respuestas ≥ 400, desborde a 375 px, capturas en cuatro aspectos, axe).
- Los **agentes con personas** (Capa 2) para encontrar dónde alguien dudaría: es lo que ninguna prueba actual hace y alimenta la Guía por perfil. Útil aunque no mida metas.
- Lanzarlo como skill en lenguaje natural (S5).

### 3.4 Orden que propongo

1. **S0** (parser + informe + sensores sobre un recorrido que ya existe). Es de bajo riesgo y enseña a CJ y a Orlando el formato antes de gastar más.
2. **S2 parcial:** automatizar primero las imprescindibles de las guías con más repeticiones (la 1 y la 8, aislamiento, que es puramente determinista). Es donde se ahorran las horas de CJ.
3. **S1** reducido a lo que las pruebas actuales no ven (§3.2, punto 2), y solo la residencia hasta que cierre el B2.
4. **S3** (agentes en modo clásico) con tope de pasos y de coste. **S4** cuando exista la PoC de voz.

### 3.5 Decisiones de Orlando (una a una)

1. Dónde se guardan los informes: carpeta ignorada por git dentro del proyecto o scratchpad. (Ojo: `tools/prueba-voz/informes/` sí se commitea; son de otra naturaleza.)
2. Proveedor y tope de coste de la Capa 2: usar la propia sesión de Claude Code (sin ejecutor nuevo, sin claves nuevas) o un ejecutor aparte con clave local.
3. Por dónde empezar: lo de §3.4 (S0, luego S2 parcial) u otra combinación.
4. Si el simulador vive como ampliación de la skill `probar-en-navegador` (reutiliza `comun.js` por ruta relativa) o en `tools/simulador-pruebas/` como propone el documento. Propongo ampliar la skill: una sola forma de entrar y de sembrar.

## 4. Imprecisiones de las propuestas (para corregirlas)

- Voz §3.1: el micrófono falso con `--use-file-for-fake-audio-capture` no está en el ADR 0009, sino en el historial del 2026-10-23 y en `tools/prueba-voz/comprobar*.js`.
- Voz §3.4: dice que el ADR 0018 «no contempla `en`»; correcto, pero además lo **excluye** expresamente («más idiomas que `es` y `ca`: fuera de alcance»).
- Voz §6.1 frente a §2: Portal Familiar dentro y fuera a la vez (ver §2.2, punto 8).
- Simulador §2.1 y §6: «Portal Familiar cuando esté construido»: ya lo está.
- Simulador §6.4: el estado de los verticales no debe deducirse de `roadmap.md` (§3.2, punto 7).

## 5. Qué no he hecho

- No he consultado a `dpo-residapp` ni a `qa-revisor-residapp`: este documento es análisis, no ADR, esquema ni integración. Hay que hacerlo antes de redactar el ADR de voz (§2.4, punto 2).
- No he comprobado nada fuera del repositorio (modelos y regiones de Mistral, voces de Azure, voces locales por Android): todo eso son **[A verificar]**.
- No he tocado código, scripts SQL ni los ADR existentes.

## 6. Decisiones de Orlando (2026-12-09)

Tomadas al revisar este contraste, de una en una. **Siguen sin autorizar construir:** quedan los pasos de §2.4 (pendientes previos, `dpo-residapp`, CJ, PoC y ADR) y, en el simulador, el permiso para instalar `axe-core` (§3.2, punto 5).

**Voz**

1. **Perfiles de la primera versión:** Auxiliar y Enfermería. Medicina, Dirección y Administración, después; Portal Familiar y Plataforma, aparte y con `dpo-residapp`.
2. **Idiomas:** solo castellano. El catalán entra con la guía de cada área traducida (ADR 0018, punto 12); el inglés solo si Orlando lo decide expresamente.
3. **Módulo:** se amplía `DICTADO_VOZ` en un único módulo de voz (una sola activación comercial). Consecuencia: ficha de privacidad v2 y que cada centro la acepte de nuevo; hoy ningún centro real lo tiene, así que es el momento barato. Queda dicho que Plataforma no encaja en «módulo por centro» (§2.2, punto 6).
4. **Leer valores clínicos en voz alta:** solo si se supera una **prueba del auricular al empezar** (frase neutra y respuesta Sí/No de la persona); sin ella, solo pitidos y frases neutras. Se descarta `enumerateDevices()` como puerta. Guardar nunca es por voz. Esto reabre del ADR 0009 «no por respuesta hablada»: antes, `dpo-residapp` y CJ. La lectura de valores, por la voz local del aparato (propuesta de §2.2, punto 2; Orlando aún no la ha confirmado por separado).

**Simulador**

5. **Arranque:** S0 y después S2 parcial (imprescindibles de las guías 1 y 8).
6. **Ubicación del código:** `tools/simulador-pruebas/` (como propone el documento original; se distancia de la recomendación de ampliar la skill). Importará `comun.js` de `probar-en-navegador` por ruta relativa para no duplicar la entrada ni la siembra.
7. **Informes:** en el scratchpad o carpeta de usuario, nunca en el repositorio.
8. **Capa 2:** la propia sesión de Claude Code, sin ejecutor ni clave nuevos, con tope de pasos. Solo local y con datos ficticios.
