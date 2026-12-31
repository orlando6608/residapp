---
name: probar-en-navegador
description: Arranca ResidApp.Web en local contra la BD local (ACER-ORLANDO/ResidApp) y recorre sus pantallas en un Chrome real sin interfaz (Playwright), entrando como una persona de verdad (invitación, contraseña y código del móvil) con una cuenta de prueba recién sembrada de cualquier perfil profesional o con las cuentas de los centros de prueba; hace capturas en claro, oscuro y 375 px y comprueba desplazamiento lateral y errores de consola; también mide el contraste de los textos de todas las pantallas. También da de alta un juego de cuentas de prueba y prepara la Residencia Los Almendros para las guías de CJ, en local o en Azure dev. Úsala para ver un cambio funcionando en la app de verdad, sobre todo si la pantalla usa JavaScript, que las pruebas funcionales por HTTP no ejecutan.
---

# Probar ResidApp en un navegador real

Las pruebas funcionales (`tests/FunctionalTests`) hablan con el servidor por HTTP y no ejecutan el JavaScript de las páginas. Esta skill
recorre las pantallas en Chrome como lo haría una persona. Así salieron dos fallos de `intercambio.js` que ninguna prueba veía.

Se entra siempre como en un centro real: no hay acceso de desarrollo (se retiró el 2026-10-24). La primera vez, cada cuenta usa su
invitación, elige contraseña y prepara el código del móvil; `comun.js` lee la clave del código en la pantalla del alta y calcula los
códigos. Las credenciales que elige se guardan **fuera del repositorio**, en `~/.residapp/credenciales-<servidor>.json` (una por entorno;
otro fichero con `CREDENCIALES`), y con ellas vuelve a entrar las siguientes veces. Nunca las copies al repositorio, a un documento ni a
una captura.

## Requisitos (ya cumplidos en el equipo de Orlando)

- SQL Server local `ACER-ORLANDO`, base `ResidApp`, con todos los scripts y la semilla aplicados
  (`SQL_SERVER=ACER-ORLANDO SQL_DATABASE=ResidApp APLICAR_SEED=1 bash database/aplicar-scripts.sh`) y `sqlcmd` en el PATH. Las pruebas
  automáticas usan otra base, `ResidAppPruebas`, sin semilla.
- La cadena de conexión en los user-secrets de `src/ResidApp.Web` (`ConnectionStrings:ResidApp`).
- Node 20 o posterior y Google Chrome instalado: se usa `channel: "chrome"`, sin descargar navegadores de Playwright.
- `playwright-core` en la caché de npx. `comun.js` lo busca solo en `%LOCALAPPDATA%\npm-cache\_npx\*\node_modules\playwright-core`.
  Si no lo encuentra, ejecuta una vez `npx -y playwright-core@1.63.0 --version`, o pasa la ruta en `PLAYWRIGHT_CORE`.

## Pasos

Desde la raíz del repositorio, en Bash:

1. **Compilar con la app parada.** Si está en marcha, los DLL están bloqueados y la compilación falla:

   ```bash
   dotnet build src/ResidApp.Web -v q -nologo
   ```

2. **Arrancar la app en segundo plano** (`run_in_background`), con el perfil `http`. Con `--no-launch-profile` no carga los
   user-secrets y falla por falta de la cadena de conexión. Para otra base, pon `ConnectionStrings__ResidApp=…` delante.

   ```bash
   dotnet run --project src/ResidApp.Web --launch-profile http --no-build > "<scratchpad>/app.log" 2>&1
   ```

   Está lista cuando `curl -s -o /dev/null -w '%{http_code}' http://localhost:5203/Acceso/Entrar` devuelve `200`. Si no arranca,
   mira `app.log`.

3. **Sembrar una cuenta.** Cada llamada crea un centro nuevo «Residencia de prueba (navegador …)» con la unidad «Unidad Sur» y una
   cuenta con un solo perfil en él, le emite su invitación con `database/operaciones/invitar_cuenta.sql` e imprime dos líneas: el usuario y
   el enlace de la invitación. Perfiles: `ADMINISTRACION` (por defecto), `AUXILIAR`, `ENFERMERIA`, `MEDICINA` y `DIRECCION_CLINICA`.

   ```bash
   mapfile -t cuenta < <(bash .claude/skills/probar-en-navegador/sembrar.sh ENFERMERIA)
   ```

   El centro no tiene residentes. Si la pantalla los necesita, créalos en el propio recorrido como lo haría el perfil, o importa
   `datos/residentes-erp.csv` con una cuenta de Administración del mismo centro.

   Para mirar sin sembrar nada, usa el juego de cuentas de Orlando de los centros de prueba (`almendros-orlando-enfermeria`, etc.;
   `database/seed/centros_prueba.sql`), dado de alta con `alta-juego.js` (más abajo). Es un centro compartido: lo que hagas en él se queda.
   El juego sin `-orlando` es de CJ: no lo uses.

4. **Recorrer.** `SALIDA` es la carpeta de las capturas y descargas: usa el scratchpad, nunca el repositorio.

   ```bash
   SUJETO="${cuenta[0]}" ENLACE="${cuenta[1]}" SALIDA="<scratchpad>/navegador" node .claude/skills/probar-en-navegador/recorrido-intercambio.js
   ```

   Con una cuenta ya dada de alta basta `SUJETO`. Imprime un informe en JSON y sale con código 1 si hay errores de consola o
   desplazamiento lateral. Si falla un paso, deja `fallo.png` en `SALIDA`.

5. **Mira las capturas** con Read. Un código de salida 0 no basta: comprueba que la pantalla muestra lo que debe.

6. **Para la app** al terminar (detén la tarea en segundo plano).

## Dar de alta un juego de cuentas y preparar Los Almendros

Tras recrear una base (local o Azure dev) con la semilla, las cuentas existen sin contraseña. Para el juego de Orlando (el de CJ lo da de alta
él mismo con las hojas que le entrega Orlando; **excepción de Orlando, 2026-11-03, solo Azure dev y datos ficticios:** alta asistida del
juego de CJ con `JUEGO=cj`, `CONTRASENA` (una contraseña única que teclea Orlando; sin ella, cada cuenta recibe una distinta) y
`CREDENCIALES` aparte, y la clave del móvil de una cuenta copiada al resto con SQL; nunca en un centro real):

1. La invitación de `plataforma-orlando`, con el administrador de esa base (en Azure dev, el administrador de Azure SQL):

   ```bash
   sqlcmd -S <servidor> -d <base> <autenticación> -b -I -f 65001 -v CUENTA="plataforma-orlando" -i database/operaciones/invitar_cuenta.sql
   ```

   Imprime la ruta `/Acceso/Invitacion/…`: ponle delante la dirección de la app. El `sqlcmd` de Windows no admite `:` ni `/` en los
   valores de `-v` y no abre rutas absolutas de Git Bash: ejecútalo desde la raíz del repositorio con la ruta relativa.

2. `alta-juego.js` hace el resto por el camino real: Plataforma entra con esa invitación, invita a las Administraciones de Los Almendros y
   Los Olmos y a `varios-centros-orlando`, y cada Administración invita a su personal y a su familiar. Se salta las cuentas que ya tienen
   credenciales.

   ```bash
   JUEGO=orlando ENLACE="<dirección><ruta>" BASE_URL="<dirección>" node .claude/skills/probar-en-navegador/alta-juego.js
   ```

3. `preparar-almendros.js` deja hecho por la aplicación lo que no se puede sembrar y esperan las guías de CJ: el basal firmado de Antonio y
   de Pilar, la foto de Manuel y el historial de Pilar (un evento cerrado y una derivación a Urgencias con su informe firmado). Comprueba
   antes qué está hecho y no lo repite.

   ```bash
   JUEGO=orlando BASE_URL="<dirección>" SALIDA="<scratchpad>/preparar" node .claude/skills/probar-en-navegador/preparar-almendros.js
   ```

Para que Orlando entre a mano con esas cuentas, la clave del código del móvil de cada una está en el fichero de credenciales: se añade a su
aplicación de autenticación escribiéndola. Las cuentas de Plataforma entran solo con passkey en cuanto tienen una: estos guiones no se la
registran.

## El centro de demostración

`database/seed/demostracion.sql` crea «Centro de demostración (ficticio)», con Residencia y Centro de Día, y el juego `demo`
(`demo-administracion`, `demo-direccion`, `demo-medicina`, `demo-enfermeria-eva`, `demo-enfermeria-ines`, `demo-auxiliar-lara` y
`demo-familiar`), sin residentes. Es para enseñar la app a terceros; no se usa para las guías de CJ ni para probar. **Excepción de Orlando,
2026-12-14, solo Azure dev y datos ficticios**, como la del juego de CJ: una contraseña única que teclea Orlando (`CONTRASENA`) y la misma
clave del móvil para todo el personal. El juego no pasa por Plataforma (en Azure dev entra con passkey):

1. La invitación de `demo-administracion`, igual que la de Plataforma del apartado anterior (`-v CUENTA="demo-administracion"`).
2. `JUEGO=demo CONTRASENA=… ENLACE="<dirección><ruta>" BASE_URL="<dirección>" node .claude/skills/probar-en-navegador/alta-juego.js`:
   la Administración invita al resto del personal. `demo-familiar` no: donde la familia entra con un código por correo (Azure dev), su
   invitación exige un correo en su ficha, que solo se abre desde un residente; se hace a mano tras el paso 5 (guía de Orlando
   `docs/pendientes-cj/orlando/alta-juego-demo.html`, paso 8, que explica todo esto en lenguaje llano).
3. Con el administrador de la base, `database/operaciones/igualar_clave_movil_demo.sql`: el personal pasa a usar la clave del móvil de
   `demo-administracion` (solo cuentas `demo-` del centro DEMOSTRACION).
4. Otra vez `alta-juego.js` con `JUEGO=demo IGUALAR_CLAVE=1` y la misma `BASE_URL`: apunta esa clave en el fichero de credenciales y
   comprueba que cada cuenta entra (tarda unos minutos: el mismo código no se escribe dos veces seguidas).
5. Antes de cada ensayo, `BASE_URL="<dirección>" node .claude/skills/probar-en-navegador/preparar-demo.js`. La primera vez enciende la
   asistencia y el regreso a casa (las dos funciones, con sus confirmaciones). Cada vez cierra los episodios abiertos (sin comunicar a la
   familia salvo tras una derivación, con una llamada ficticia «No contesta»), da de baja a los residentes con «Otro motivo: Reinicio de la
   demostración» y da de alta a Rosa (Residencia) y a Tomás (Centro de Día), asignados a Lara, con Rosa vinculada al familiar de
   demostración (contacto urgente y Portal Familiar). Si un episodio no se deja cerrar, se para antes de la baja y dice cuál.

## Escribir un recorrido para otra pantalla

Copia `recorrido-intercambio.js` al scratchpad, o junto a él si merece quedarse, y usa `comun.js`:

- `abrirChrome()` y `contexto(browser, aspecto, opciones)`. Los aspectos son `claro`, `oscuro`, `movil` (375 px) y `movil-oscuro`.
- `entrar(ctx, sujeto, enlace)`: abre una página, entra con la cuenta (por defecto `SUJETO` y `ENLACE`) y apunta los errores de consola en
  `errores`. Sin credenciales guardadas y con enlace, la da de alta (`darDeAlta`).
- `captura(page, nombre)`, a página completa, y `desborde(page)`, en píxeles (0 = cabe en el ancho).

Lecciones de los recorridos anteriores:

- Los formularios que envían por `fetch` (por ejemplo `intercambio.js`) no navegan. Espera a un selector del resultado
  (`waitForSelector`), no a `waitForNavigation`.
- `change` de un campo de texto salta al pulsar el botón siguiente. Prueba siempre rellenar un campo de texto y pulsar el botón a
  continuación, como haría una persona.
- Con un solo perfil, entrar lleva directamente a Inicio. Con varios, hay que pasar por `/ProfileScope/Select`.
- El mismo código del móvil no se escribe dos veces seguidas: `comun.js` espera al siguiente (cambia cada 30 segundos), así que entrar
  varias veces con la misma cuenta puede tardar.
- Sin sesión, toda pantalla salvo las públicas redirige al login, y la sesión caduca a los 30 minutos sin uso: un recorrido largo con
  pausas tiene que volver a entrar.
- Comprueba el foco tras cada paso (`document.activeElement?.id`): la accesibilidad (WCAG 2.2 AA) lo exige.

## Medir el contraste de todas las pantallas

`auditoria-contraste.js` entra con cada cuenta, recorre las pantallas enlazadas desde su Inicio (solo abre enlaces: no pulsa botones ni envía
formularios) y mide cada texto visible contra el fondo que tiene detrás. Apunta lo que no llega a 4,5:1, o a 3:1 si el texto es grande
(WCAG 1.4.3), con su color, su fondo, si está dentro de un aviso o una tarjeta y en qué pantallas sale. Sale con código 1 si hay alguno.
Pásalo en los dos temas tras tocar `residapp-theme.css` o los colores de una pantalla:

```bash
CUENTAS="cuenta-adm,cuenta-enf,cuenta-med" TEMA=claro node .claude/skills/probar-en-navegador/auditoria-contraste.js
CUENTAS="cuenta-adm,cuenta-enf,cuenta-med" TEMA=oscuro node .claude/skills/probar-en-navegador/auditoria-contraste.js
```

Las cuentas tienen que estar ya dadas de alta (credenciales en `~/.residapp`). `MAX` (40 por defecto) limita las pantallas por cuenta,
y cada ruta se abre como mucho dos veces. No ve lo que solo aparece al enviar un formulario (los mensajes de error) ni las pantallas a las que
no llegan los datos de esas cuentas: para un botón concreto, mételo en una pantalla con `page.evaluate` y mídelo igual. El 2026-12-20 recorrió
132 pantallas con Administración, Enfermería y Medicina, sin ningún fallo en claro ni en oscuro.

## Recorridos de «Pregunta a ResidApp» y del dictado

- `recorrido-pregunta.js` recorre la página de Documentos de CJ (ADR 0022 y 0023) en nueve modos: en local, con los interruptores apagados, encendidos y solo el del
  avance, con el micrófono y con las respuestas de IA (los dos llaman de verdad a Mistral, por la dirección europea), las señales de grabar y de esperar (sin llamar a nadie), el límite de peticiones y el token caducado; en
  Azure dev, con los interruptores apagados. Su cabecera dice qué ajustes lleva la app en cada modo y cómo
  entra en dev con la clave de los documentos de CJ sin verla.
- `recorrido-dictado-dev.js` dicta en Azure dev con un micrófono falso: Chrome lee un WAV hecho con la voz de Windows como si fuera el micrófono. Su cabecera
  explica cómo hacer el WAV; el modo `microfono` de `recorrido-pregunta.js` usa el mismo micrófono falso. Llama de verdad a Mistral: solo con el visto
  bueno de Orlando.
- `recorrido-esperas.js` comprueba en local las señales de espera de toda la aplicación (sección «Señales de lo que está pasando» de la guía de diseño):
  dictado, importar, exportar, passkeys y descarga de un PDF. Retiene cada petición, mira que el botón diga lo que está pasando y que algo se mueva, y corta
  la conexión. No llama a Mistral. Su cabecera dice cómo se lanza; con `PARTES=dictado`, `administracion` o `pdf` va solo una parte. Las peticiones GET las
  hace el service worker y `page.route` no las ve: para retenerlas, contexto con `serviceWorkers: "block"`.
- `recorrido-ayuda.js` comprueba en local la ayuda de uso por escrito (ADR 0024) con `PERFIL=auxiliar` y con `PERFIL=enfermeria`: el panel, la espera, el
  foco, los avisos ante lo clínico, los fallos, ocultar el botón, sin JavaScript y al imprimir. No llama a ningún proveedor ni escribe en la base.
- `recorrido-ayuda-hablada.js` comprueba en local la ayuda hablada (ADR 0025) con un micrófono falso, la voz del navegador simulada y respuestas inventadas: los
  estados del botón, que cada forma de salir borra lo grabado y suelta el micrófono, los fallos y las preferencias. Su cabecera dice qué necesita.
- `recorrido-ayuda-hablada-dev.js` hace preguntas de verdad a la ayuda hablada en Azure dev, con voz sintética. Si el centro la tiene apagada, lo dice y no pregunta.
  Llama de verdad a Mistral: solo con el visto bueno de Orlando.
- Playwright apaga la caché de «Atrás» de Chrome (bfcache), y si se enciende se le cae la página. En un navegador normal, volver a un formulario
  puede recuperarlo tal como quedó, con su `OperacionId` ya usado (`pageshow` con `persisted`). Para probarlo: `chrome.exe --headless=new
  --remote-debugging-port=…` con un perfil temporal, las cookies de una sesión de Playwright (`Network.setCookies`) y `history.back()` por el protocolo
  de Chrome; con Node 20, `node --experimental-websocket`.

## Lo que queda en la BD

Cada siembra deja un centro y una cuenta `prueba-navegador-<perfil>-<fecha>` en `ACER-ORLANDO/ResidApp`, y cada recorrido deja sus datos
y su auditoría. No se borran: la auditoría es inmutable. `sembrar.sh` se niega a ejecutarse contra `*.database.windows.net`.
