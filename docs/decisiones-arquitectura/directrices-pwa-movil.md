# Directrices PWA y Mobile-First para ResidApp.Web

## 1. Contexto

ResidApp se opera como una **PWA instalable**, no como una aplicación web de escritorio tradicional:
auxiliares, enfermería y medicina la usan en tablets de planta, y las familias en su móvil. Esto no es
una decisión nueva — `docs/producto/alcance.md` ya fija "la primera versión es web adaptable/PWA", y el
propio scaffold inicial del repositorio incluye `wwwroot/manifest.json` y `wwwroot/sw.js` (vacíos,
versionados desde el primer commit) anticipando este trabajo. Este documento fija cómo se traduce esa
necesidad funcional — que médicos, enfermería y familias puedan trabajar desde sus tablets y teléfonos —
a decisiones concretas de ingeniería en `ResidApp.Web`, sin reabrir ni ampliar `docs/producto/alcance.md`.

## 2. Vistas Razor mobile-first

Toda vista nueva bajo `src/ResidApp.Web/Views/`:

- Usa Bootstrap 5 (ya presente en `wwwroot/lib/bootstrap`) con clases responsivas; nada de layouts fijos
  de escritorio sin alternativa en pantalla estrecha.
- Controles interactivos con área táctil amplia (`btn-lg`, padding suficiente) — el usuario final opera
  con el dedo, no con precisión de ratón.
- Formularios con el `type`/`inputmode` que active el teclado correcto en móvil (`type="date"`,
  `type="tel"`, `type="number"`, etc.), no siempre `type="text"`.
- Tablas de datos densas se muestran como listas de tarjetas (`.card`) en viewports estrechos (por
  ejemplo `d-none d-md-table-row` / `d-md-none`), no solo con scroll horizontal.
- La paleta de colores, el contraste (WCAG 2.2 AA) y el mapeo a clases utilitarias de Bootstrap 5
  siguen `docs/bocetos-pantallas/guia-diseno-sistema-visual.md` — es la directriz vinculante para
  cualquier vista nueva o modificada.

Las vistas ya construidas (`Residents/Create`, `Baseline/Sign`, `Baseline/Direction`)
ya aplican esta directriz: controles `-lg`, `type`/`inputmode` correctos, botones en `d-grid d-md-block`
(ancho completo en móvil, ancho natural en pantallas medianas+). `Baseline/DirectionResult` es la única
vista con datos tabulares y ya alterna tabla (`d-none d-md-block`) / tarjetas (`d-md-none`) según
viewport.

## 3. Identidad PWA: manifest y service worker

- `src/ResidApp.Web/wwwroot/manifest.json` y `src/ResidApp.Web/wwwroot/sw.js` son los únicos archivos de
  identidad PWA de la aplicación. Cualquier cambio de nombre, iconos, `start_url` o `scope` pasa por
  este documento.
- `Views/Shared/_Layout.cshtml` y `Views/Shared/_LayoutFamilia.cshtml` (Portal Familiar) deben enlazar el manifest
  (`<link rel="manifest" href="~/manifest.json">`) y registrar el service worker (`navigator.serviceWorker.register('/sw.js')`).
- `/Home/Offline` se guarda en la caché al instalarse el service worker, con las cookies de quien esté entonces en la app, y
  después la ve cualquiera que use el dispositivo sin red. Por eso usa `_LayoutOffline.cshtml`, que no lee cookies ni muestra
  identidad, perfil, centro ni enlaces a paneles. Todo lo que el service worker precachea se renderiza como si no hubiera sesión.
- El service worker cachea el shell de la aplicación (assets estáticos) y sirve `/Home/Offline` como
  fallback de navegación cuando no hay red. **No** cachea ni reintenta envíos de formularios clínicos —
  eso es responsabilidad de la idempotencia del punto 4, no del service worker.
- Los assets se piden primero a la red y solo sin conexión se sirven del shell, buscando sin la query
  (`?v=` de `asp-append-version`), para que la página sin conexión salga con el tema. Si se añade una hoja,
  un script o una imagen que necesite esa página, va en `SHELL_ASSETS` y se sube `CACHE_NAME`.
- `orientation: any` en el manifest: las tablets de planta se usan también en horizontal (hasta el
  2026-10-04 estaba fijada en vertical sin decisión documentada).

Estado actual: hecho. `manifest.json` (nombre, iconos en `wwwroot/images/logo.svg` /
`wwwroot/images/logo-maskable.svg`, `display: standalone`) y `sw.js` (shell cacheado, fallback de
navegación a `/Home/Offline`, ignora todo lo que no sea `GET`) están enlazados desde `_Layout.cshtml`.
Los iconos ya son la marca comercial definitiva (gradiente azul/teal, ver
`docs/bocetos-pantallas/guia-diseno-sistema-visual.md`), con una variante `logo-maskable.svg` de fondo
opaco para el `purpose: "maskable"` del manifest.

## 4. Idempotencia como defensa ante pérdida de cobertura

Un auxiliar en una zona con mala cobertura puede reenviar un formulario sin darse cuenta (doble toque,
timeout del móvil, reintento manual al recuperar señal). Esto ya está resuelto en el vertical
Residente/Basal y se formaliza aquí como regla general:

- Toda acción de escritura expuesta a un controlador MVC que use Dapper exige y valida un `operationId`,
  siguiendo el patrón ya construido en `CreateResident`/`SignBaseline`
  (`ResidApp.Application.UseCases`, tabla `dbo.idempotency_operations`). También cubre
  `ReadDirectionBaseline`: aunque es una lectura, escribe en `audit_events`, y sin idempotencia un
  reintento duplicaba la fila de auditoría — corregido añadiendo `OperationId` a
  `ClinicalDirectionReadInput` y envolviendo `SqlBaselineRepository.ReadAsClinicalDirectionAsync` con el
  mismo patrón.
- Un reenvío con el mismo `operationId` debe ser un no-op seguro (devuelve el resultado ya obtenido, no
  duplica el registro clínico) — ver `SqlResidentRepositoryTests`/`SqlBaselineRepositoryTests` en
  `tests/IntegrationTests/` para el patrón de test esperado.
- **Las lecturas auditadas de Dirección Clínica son la excepción** (Orlando, 2026-12-26): repetir una consulta vuelve a leer el
  contenido de ese momento, así que solo vale mientras su declaración de acceso siga vigente (una hora como máximo), y en cada
  petición se vuelven a comprobar el permiso y el ámbito. Mientras tanto es la misma consulta y no deja otra fila, tampoco al
  recargar, volver o abrir otra parte de una línea temporal larga. Si es de un basal y después se ha firmado otro, hay que consultar
  de nuevo. Es una decisión del proyecto con las condiciones de `dpo-residapp`, no de una norma: la valida una persona experta antes
  de usar datos reales (`docs/privacidad/antes-de-datos-reales.md`, apartado 32).
- **Límite explícito:** esto es resiliencia de reintento sobre un envío que sí llegó a completarse (o
  que se reintenta antes de tener éxito), no una cola de trabajo offline. No habilita capturar ni
  almacenar datos clínicos mientras el dispositivo está desconectado.

## 5. Página de fallback offline — no "modo de trabajo offline"

`docs/producto/alcance.md` mantiene explícitamente **"Modo clínico offline con sincronización
posterior" fuera de alcance**, y los principios invariantes de `docs/producto/objetivos.md`
("Autorización en servidor", "Denegación por defecto") exigen validar cada actuación en el servidor —
algo que no es posible sin conexión. Por tanto:

- `/Home/Offline` (`HomeController.Offline()` + `Views/Home/Offline.cshtml`) es una pantalla
  **puramente informativa**: avisa de la pérdida de conexión, dice que desde ahí no se puede saber si lo
  último que se envió llegó a guardarse (la red puede cortarse cuando el servidor ya lo ha recibido) y pide
  comprobarlo antes de repetirlo. Al enviar un formulario sin red no sale esta página, sino el error del navegador.
- No incluye formularios, no persiste datos localmente (IndexedDB, localStorage, etc.) para sincronizar
  después, y no encola escrituras clínicas.
- Si en el futuro se quisiera construir una cola local con sincronización posterior, es una ampliación
  de alcance de producto que corresponde decidir a CJ actualizando `docs/producto/alcance.md` primero —
  no una consecuencia automática de esta directriz ni una decisión de ingeniería unilateral.

## 6. Verificación

- Toda vista nueva se revisa en un viewport móvil (DevTools ≤ 480px) antes de darse por terminada.
- `manifest.json` es JSON válido y `_Layout.cshtml` lo referencia; el service worker se registra sin
  errores en la consola del navegador.
- Test manual/automatizado de "doble envío": enviar el mismo formulario dos veces con idéntico
  `operationId` no debe crear un segundo registro en SQL Server.
