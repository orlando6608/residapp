# Diseño de Simulador de Pruebas en 2 Capas y Agentes Evaluadores de Experiencia (UX)

> **Estado:** Propuesta de diseño técnico y operativo (2026-12-08) para entregar a **Claude Code** antes de construir.  
> **Público destinatario:** Orlando (arquitectura/desarrollo), CJ (producto/validación) y Claude Code (implementación).  
> **Objetivo:** Ejecutar bajo demanda simulaciones realistas de un día normal (Residencia o Centro de Día) y las 9 guías de pruebas existentes, tanto en la app clásica como con la futura guía contextual/voz, generando un **informe HTML en lenguaje llano**.

---

## 1. Visión general: arquitectura en 2 capas sobre la base existente

El repositorio ya dispone de una base sólida en `.claude/skills/probar-en-navegador/` (`comun.js`, `sembrar.sh`, `alta-juego.js`, `preparar-almendros.js`, `recorrido-intercambio.js`) que abre **Chrome real con `playwright-core`**, crea centros aislados con datos ficticios, gestiona contraseñas y códigos TOTP, recorre vistas en `claro`, `oscuro`, `movil` (`375 px`) y `movil-oscuro`, y detecta errores de consola y desbordamientos.

El simulador extiende esa base en **dos capas complementarias**:

```text
+-------------------------------------------------------------------------+
|                    ORQUESTADOR DE PRUEBAS A DEMANDA                     |
|  Entrada: [Escenario / Guía 1..9] + [Modo: Clásico | Guía/Voz] +        |
|           [Idioma: es | ca | en] + [Aspectos: móvil / escritorio]       |
+------------------------------------+------------------------------------+
                                     |
          +--------------------------+--------------------------+
          v                                                     v
+-----------------------------------+   +---------------------------------+
| CAPA 1: Motor Determinista (0 €)  |   | CAPA 2: Agentes Humanos LLM     |
| - Simula "Día normal" (JSON)      |   | - Perfiles sin guion fijo       |
| - Ejecuta Guías 1..9 de CJ        |   | - Evalúan fricción y claridad   |
| - Mide tiempos, clics, HTTP,      |   | - Prueban app clásica y voz     |
|   consola JS, desborde y WCAG     |   | - Redactan hallazgos en llano   |
+-----------------------------------+   +---------------------------------+
          |                                                     |
          +--------------------------+--------------------------+
                                     v
+-------------------------------------------------------------------------+
|             GENERADOR DE INFORME HTML EN LENGUAJE LLANO                 |
|  Salida: <carpeta-local>/informe-<fecha>.html (autocontenido + fotos)   |
|  - Resumen ejecutivo para CJ y Orlando (semáforos A/B/C/D y metas)      |
|  - Fricciones detectadas y dónde se necesitó ayuda                      |
|  - Anexo técnico desplegable (solo consola, rutas y tiempos)            |
+-------------------------------------------------------------------------+
```

---

## 2. Capa 1: Simulador determinista de jornadas y guías de CJ

La Capa 1 es 100 % reproducible, rápida y de coste **0 €** en APIs externas. Tiene **tres modos de ejecución**:

### 2.1. Modo A — Simulador de «Día normal de Residencia» (por turnos)
Ejecuta un guion declarativo en JSON (p. ej. `escenarios/dia-residencia.json`) sobre un centro limpio creado por `sembrar.sh` (o sobre un centro de pruebas aislado):

1. **Preparación:**
   - Crea centro + unidad + cuentas de todos los perfiles (`Administración`, `Auxiliar`, `Enfermería`, `Medicina`, `Dirección Clínica` y, cuando esté construido, `Portal Familiar`) usando el flujo real de `comun.js`.
   - Da de alta residentes ficticios (o importa `datos/residentes-erp.csv`) y firma al menos un estado basal + Barthel (reutilizando la lógica de `preparar-almendros.js`).
2. **Simulación cronológica por turnos:**
   - **Turno Mañana:** Auxiliar consulta *Mis residentes*, cierra residentes «Sin cambios», registra un cambio ordinario y un cambio prioritario. Enfermería revisa bandejas, valora un cambio, deja un seguimiento y escala el prioritario.
   - **Turno Tarde:** Medicina atiende el escalado, emite indicación a Enfermería y registra conducta; Enfermería marca lectura/ejecución de indicación; Administración registra o gestiona cita externa / ubicación.
   - **Turno Noche / Cierre:** Auxiliar de relevo comprueba continuidad de eventos abiertos y realiza cierres pendientes; Dirección Clínica consulta indicadores/calidad según permisos.
3. **Aserciones invariantes automáticas:**
   - Trazabilidad de autoría, perfil activo y hora en cada actuación.
   - Aislamiento por asignación y denegación por defecto (intentar abrir una ruta ajena al perfil devuelve denegación).
   - Comprobación de metas de `docs/producto/objetivos.md` (p. ej. tiempo mediano de cierre «Sin cambios» `<= 60 s`).

### 2.2. Modo B — Simulador de «Día normal de Centro de Día»
Mismo motor con escenario propio (`escenarios/dia-centro-dia.json`) sobre un centro o unidad configurada con tipo de servicio **Centro de Día** (ADR 0017, ADR 0019, ADR 0020):
- Control de asistencia diaria (llegada, ausencia justificada, salida) y validaciones de fechas/pautas.
- Flujo diario de observación/cambio y coordinación según los módulos activos del centro de día.
- Verificación de aislamiento respecto a flujos exclusivos de residencia (`[SoloResidencia]` / `[SoloCentroDeDia]`).

### 2.3. Modo C — Ejecutor automático de las 9 Guías de Pruebas de CJ (`docs/pendientes-cj/pruebas-*.html`)
El repositorio ya contiene **104 pruebas (36 imprescindibles)** repartidas en `docs/pendientes-cj/pruebas-1-*.html` a `pruebas-9-*.html`, todas con estructura HTML uniforme:
- `<section class="tema">` → perfil/contexto y nota de cuenta.
- `<article class="q" data-q="N">` → número y título `<h3 class="q-title">`.
- `<span class="tag-imp">Imprescindible</span>` → prioridad de la prueba.
- `<ol class="pasos">` → lista exacta de pasos humanos.
- `<div class="esperado">` → resultado esperado (`Qué debería ocurrir`).

**Cómo construir el ejecutor:**
1. **Parser automático (`parser-guias-cj.js`):** lee los ficheros `docs/pendientes-cj/pruebas-[1-9]-*.html` y extrae un inventario JSON con `{ guia, numero, titulo, imprescindible, seccion, pasos[], esperado }`. No se duplican los textos a mano: si una guía cambia, el parser lee la nueva versión.
2. **Mapeo progresivo a ejecutores:**
   - Un registro de acciones automatizadas por `(guia, numero)` ejecuta los pasos deterministas en Playwright y verifica las condiciones de `<div class="esperado">`.
   - Para pruebas nuevas o aún sin paso automatizado codificado, puede delegar en la **Capa 2** (el agente lee `<ol class="pasos">` y `<div class="esperado">`, los ejecuta en Chrome y devuelve calificación `A/B/C/D` con justificación).
3. **Regla estricta de seguridad sobre cuentas:**
   - Nunca usar el juego de cuentas de CJ (`almendros-*`) ni enviar peticiones a `api/respuestas/` del servidor de pruebas de CJ.
   - Ejecutar contra un centro sembrado nuevo o contra el juego `-orlando` en local/entorno aislado.

### 2.4. Sensores automáticos de experiencia (coste 0 € en cada paso de Capa 1)
En cada transición de pantalla, la Capa 1 recoge métricas objetivas:
- **Tiempo de tarea y carga:** duración de navegación, envío y espera hasta ver la pantalla estable.
- **Fricción mecánica:** número de clics, cambios de página, scrolls necesarios en `375 px` y errores de validación inesperados.
- **Salud técnica y visual:** errores de consola, excepciones JS, respuestas HTTP `>= 400` no esperadas, `desborde(page)` (`> 0 px` en móvil) y capturas en `claro`, `oscuro` y `movil`.
- **Accesibilidad WCAG 2.2 AA:** auditoría automatizada por vista inyectando `axe-core` (etiquetas sin `label`, contraste insuficiente, botones por debajo de área táctil mínima, falta de `aria-live` o foco invisible).

---

## 3. Capa 2: Agentes simuladores de perfil humano (evaluadores de UX y voz)

Mientras la Capa 1 comprueba que *"la app funciona como está diseñada"*, la Capa 2 comprueba si *"una persona real la entiende y la usa sin frustrarse"*.

### 3.1. Qué es un «Agente de perfil humano»
Es un bucle externo en Node (fuera de `ResidApp.Web`) que conecta **Playwright** con un **modelo multimodal/razonador** mediante un contrato fijo por turno:

- **Entrada al agente en cada turno:**
  1. **Ficha de Persona:** rol (`Auxiliar`, `Enfermería`, `Medicina`, `Administración`, `Dirección`, `Familiar`), nivel digital (*bajo / medio / alto*), contexto (*prisa en planta con tablet*, *despacho tranquilo*, *móvil en casa*), idioma (`es`, `ca`, `en`) y **modo de prueba** (`clásico` vs. `asistente con guía/voz`).
  2. **Misión en lenguaje natural:** por ejemplo, *"Cierra el turno de 3 residentes y registra que Carmen ha rechazado la comida y tiene 37,9 °C, sin abrir el manual"* (o la ficha `<ol class="pasos">` de una prueba de CJ).
  3. **Estado actual de la página:** captura de pantalla, URL actual, **árbol de accesibilidad / elementos interactivos visibles** (`role`, `name`, texto, si está en viewport sin scroll) e historial de los últimos pasos.
- **Salida estructurada del agente en cada turno:**
  1. **Acción en Playwright:** `click`, `fill`, `select`, `scroll`, `pulsar_push_to_talk`, `escuchar_guia`, `finalizar` o `atascado`.
  2. **Diario interno de experiencia (clave para el informe):**
     - *¿Encontró rápido lo que buscaba?* (`facil` / `dudoso` / `confuso` / `bloqueado`).
     - *¿Qué le hizo dudar o qué texto le resultó poco claro?*
     - *¿Habría necesitado ayuda en este punto?* (fundamental para alimentar la mejora de la app clásica y de `Guia/*.json`).

### 3.2. Cómo prueban tanto la App Clásica como la Guía Contextual / Voz

El simulador debe soportar un parámetro `--modo`:

1. **`--modo clasico` (sin asistencia de voz):**
   - Mide si un usuario novato completa tareas críticas **sin ayuda** (meta `>= 90 %` de `docs/producto/objetivos.md`).
   - Detecta exactamente **en qué pantallas y botones un humano real necesita ayuda**, qué etiquetas generan ambigüedad y qué rutas de `Guia/*.json` convendría reforzar o simplificar en la propia interfaz.
2. **`--modo voz` (con el futuro Asistente Interactivo «Nivel 3 acotado»):**
   - **Inyección de voz reproducible:** arranca Chrome con las banderas de audio sintético (`--use-fake-device-for-media-stream` y `--use-file-for-fake-audio-capture=<audio.wav>`, patrón ya mencionado en ADR 0009), usando clips de audio pregrabados o generados por TTS para cada pregunta de prueba (en `es`, `ca` o `en`), o un modo de prueba con `FakeAudio` configurable en local.
   - **Simulación de contexto con/sin auricular:** prueba ambos escenarios (con auricular conectado vs. sin auricular en planta) para verificar que:
     - El asistente entiende la pantalla y perfil sin recibir datos de residentes.
     - Resalta los botones correctos y propone navegación válida.
     - La respuesta hablada y el texto en pantalla coinciden, son breves, claros y respetan el idioma seleccionado.
     - Con auricular, la confirmación hablada de datos clínicos invita correctamente a confirmar en pantalla y nunca guarda sin toque humano; sin auricular, nunca lee valores clínicos por altavoz.
     - Mide la latencia percibida del turno de voz y evalúa si la conversación resulta fluida o tediosa.

---

## 4. El informe HTML en lenguaje llano (para Orlando y CJ)

El informe no debe ser un log de terminal ni una tabla técnica llena de `NullReferenceException` o selectores CSS. Debe generarse como **un único archivo HTML autocontenido** (CSS embebido claro/oscuro, sin dependencias externas, siguiendo la estética legible de `docs/pendientes-cj/pruebas-*.html`), con **dos niveles de lectura**:

### 4.1. Vista principal (lenguaje llano para CJ y Orlando)

1. **Cabecera de resumen:**
   - Qué se ejecutó (`Jornada tipo Residencia`, `Centro de Día` o `Guía 1 de CJ`), fecha, entorno, modo (`clásico` / `guía+voz`), idioma y cuántas pruebas se pasaron.
   - **Tarjeta de veredicto global:** cuántos objetivos pasaron sin problemas (`A`), cuántos funcionaron con pegas de uso (`B`), cuántos fallaron (`C`) y cuáles no pudieron probarse (`D`) — usando la misma escala `A/B/C/D` que CJ ya conoce.
2. **Semáforo por perfil y flujo:**
   - Una tarjeta por perfil (`Auxiliar`, `Enfermería`, `Medicina`, `Administración`, `Dirección`, `Familiar`) con: tareas intentadas, completadas sin ayuda, tiempo medio vs. meta (ej. `42 s / meta <= 60 s`) y valoración general de fluidez.
3. **Top de fricciones y lugares donde un usuario real necesitaría ayuda:**
   - Redactado en español natural, con captura recortada o enlazada:
     - *Ejemplo:* **"En móvil (375 px), al registrar un cambio como Auxiliar, el botón «Continuar» queda fuera de la vista inicial y un usuario con prisa dudó 12 segundos antes de hacer scroll."**
     - *Ejemplo:* **"El agente de Enfermería confundió «Seguir observando» con «Cerrar evento» en la valoración inicial."**
     - *Ejemplo (modo voz):* **"Al preguntar por voz «¿dónde veo las alergias?» desde Enfermería, el asistente tardó 4,2 s y sugirió una ruta de un perfil distinto / acertó la ficha pero no resaltó la pestaña."**
4. **Tabla de pruebas (y equivalencia directa con las guías de CJ):**
   - Cada fila muestra: código/título de la prueba, calificación `A / B / C / D`, tiempo tardado, breve explicación en llano de qué ocurrió y enlace para abrir las capturas (`claro`, `oscuro`, `móvil`).

### 4.2. Anexo técnico desplegable (`<details>`)
Colapsado por defecto al final del documento, dirigido a Orlando y Claude Code:
- URL exactas, código HTTP, mensajes literales de consola JS/errores de red.
- Hallazgos detallados de `axe-core` (regla WCAG 2.2 AA, elemento DOM, contraste medido).
- Tiempos desglosados (navegación, servidor, STT/LLM/TTS en modo voz, tokens/coste estimado de la ejecución).

---

## 5. Cómo ejecutarlo a demanda (Orlando, CJ o agente)

El sistema debe poder lanzarse de **dos maneras sencillas**:

1. **Desde una skill / comando conversacional con el agente (Claude Code):**
   - Ampliar `.claude/skills/probar-en-navegador/` o crear una skill específica (ej. `.claude/skills/simular-jornada/`):
     - Orlando o CJ piden en lenguaje natural: *"Ejecuta la guía 1 de pruebas como agente UX en móvil y muéstrame el informe HTML"* o *"Simula un día normal de residencia con el modo voz y enséñame el informe"*.
     - El agente arranca la app en local contra BD limpia/sembrada, lanza la Capa 1 y/o Capa 2, guarda el informe en carpeta local fuera del repo y devuelve la ruta directa para abrirlo en el navegador.
2. **Desde línea de comandos con un único script de entrada** (en `tools/simulador/` o `.claude/skills/simular-jornada/`):
   - Un comando único (PowerShell / Node) que acepte parámetros legibles:
     - `--escenario dia-residencia | dia-centro-dia | guia-1..9 | todas-guias`
     - `--capa 1 | 2 | ambas`
     - `--modo clasico | voz`
     - `--idioma es | ca | en`
     - `--aspecto claro,oscuro,movil`
     - `--solo-imprescindibles` (para ejecutar rápido las 36 pruebas críticas de las guías de CJ).

---

## 6. Reglas de seguridad, privacidad y repositorio (para Claude Code)

1. **Datos 100 % ficticios y aislamiento total:**
   - Usar únicamente BD local (`ResidApp` o copia limpia) o centros sembrados al vuelo con `sembrar.sh`. Nunca ejecutar contra datos reales ni contra el juego de cuentas de CJ.
2. **Credenciales y artefactos fuera del repositorio:**
   - Credenciales de prueba en `~/.residapp/` (como ya hace `comun.js`).
   - Informes HTML generados, capturas y audios temporales **siempre en scratchpad o carpeta local ignorada por git** (p. ej. `informes-simulacion-local/` añadida a `.gitignore`), nunca commiteados.
3. **Independencia frente al ADR 0011:**
   - Los agentes evaluadores (Capa 2) son una herramienta externa de QA/desarrollo: **no** se integran dentro de `ResidApp.Web` ni añaden dependencias de IA a la aplicación de producción.
   - El proveedor que use el agente evaluador (Claude/OpenAI/Gemini) se configura por variables de entorno locales del desarrollador, nunca en `appsettings.json` ni en `IaOptions`.
4. **Acompasamiento al estado real de los verticales:**
   - El simulador debe declarar en cada escenario qué verticales están implementados y cuáles están en curso/pendientes (según `docs/producto/roadmap.md`), marcando automáticamente como `D · No implementado / pendiente de vertical` los tramos aún no construidos en lugar de dar falsos fallos.

---

## 7. Estructura de archivos recomendada e incrementos de construcción

### Ubicación sugerida en el repositorio
```text
tools/simulador-pruebas/                 (o dentro de .claude/skills/simular-jornada/)
  ejecutar.ps1                           # Punto de entrada único (arranca web, siembra, ejecuta, para web)
  orquestador.js                         # Coordina Capa 1, Capa 2 y generador HTML
  capa1/
    parser-guias-cj.js                   # Extrae las 104 pruebas de docs/pendientes-cj/pruebas-*.html
    escenarios/
      dia-residencia.json                # Datos ficticios y secuencia por turnos (Residencia)
      dia-centro-dia.json                # Datos ficticios y secuencia (Centro de Día)
    ejecutor-jornada.js                  # Recorridos deterministas reutilizando comun.js
    ejecutor-guias-cj.js                 # Ejecutores mapeados para pruebas 1..9
    sensores.js                          # Tiempos, clics, consola, desborde y axe-core (WCAG 2.2 AA)
  capa2/
    personas/                            # Definición de perfiles humanos (novato, con prisa, despacho...)
    agente-explorador.js                 # Bucle Playwright + árbol accesible + captura + LLM
    simulador-voz.js                     # Inyección de audio sintético y verificación de modo voz/auricular
    evaluador-llano.js                   # Traduce hallazgos técnicos y diario UX a español llano (A/B/C/D)
  informe/
    plantilla-informe.html               # Plantilla HTML autocontenida (claro/oscuro, sin red externa)
    generador-html.js                    # Compila métricas + hallazgos + capturas en un único HTML
```

### Orden recomendado de implementación (para Claude Code)

| Incremento | Entrega verificable | Valor inmediato |
| --- | --- | --- |
| **S0 — Base e Informe HTML + Parser de Guías** | `parser-guias-cj.js` + `sensores.js` + `generador-html.js` reutilizando `comun.js` sobre 2 recorridos ya existentes (ej. `preparar-almendros` + `recorrido-intercambio`). | Valida el formato del informe HTML en lenguaje llano y el parsing de las 104 pruebas sin riesgo. |
| **S1 — Capa 1: Día normal de Residencia y Centro de Día** | `dia-residencia.json` + `dia-centro-dia.json` + `ejecutor-jornada.js` cubriendo los verticales ya construidos (`Residente/Basal`, `Auxiliar`, `Enfermería`, `Medicina`, `Asistencia Centro de Día`). | Regresión automática reproducible de extremo a extremo con tiempos vs. metas de `objetivos.md`. |
| **S2 — Capa 1: Ejecutor de Guías 1..9 de CJ** | Automatización prioritaria de las **36 pruebas imprescindibles** de `pruebas-1..9`, marcando dependencias y capturas. | Orlando y CJ pueden validar en minutos lo que hoy toma horas manuales. |
| **S3 — Capa 2: Agentes evaluadores de UX (App Clásica)** | `agente-explorador.js` + `personas/` + `evaluador-llano.js` ejecutando misiones abiertas en modo clásico y reportando dónde se dudó o necesitó ayuda. | Descubre fricciones reales de usabilidad y alimenta mejoras de UI y de `Guia/*.json`. |
| **S4 — Capa 2: Extensión para Asistente de Voz («Nivel 3 acotado»)** | `simulador-voz.js` con Chrome fake audio (`--use-file-for-fake-audio-capture`), pruebas con/sin auricular y verificación de fluidez/latencia cuando se construya la PoC de voz. | Valida de forma repetible el futuro asistente de voz multilingüe en planta. |
| **S5 — Skill de invocación directa** | Skill en `.claude/skills/` para que Orlando o CJ puedan pedir la ejecución por nombre y abrir el informe HTML generado. | Uso cotidiano en lenguaje natural sin recordar comandos. |

---

## 8. Decisiones previas antes de que Claude Code empiece S0

1. **Dónde se guardan los informes generados en local:** carpeta gitignored dentro del proyecto (p. ej. `informes-pruebas-local/` en `.gitignore`) para abrirlos rápido desde el navegador, o carpeta de scratchpad/usuario.
2. **Proveedor para la Capa 2 (agentes LLM):** qué API/herramienta usará el runner externo en local (por ejemplo, reutilizar el propio entorno de Claude/Anthropic o Mistral/OpenAI con clave local de desarrollo) y tope máximo de pasos/coste por ejecución para evitar bucles largos si un agente se queda atascado.
3. **Prioridad de arranque:** confirmar si empezar por **S0 + S1** (jornada tipo de Residencia/Centro de Día) o **S0 + S2** (automatizar primero las 36 pruebas imprescindibles de las guías de CJ).
