# Pruebas del micrófono y el auricular: relevo

Estado al 2026-12-19. **La página guiada ([index.html](index.html)) se probó en el móvil con el auricular Bluetooth** el 2026-12-19: resultados en
[«Prueba guiada del 2026-12-19»](#prueba-guiada-del-2026-12-19) e [informe completo](informes/informe-2026-12-19-chrome.txt). La anterior está en
[vieja.html](vieja.html), en `/vieja`. La carpeta está en el repositorio para no perder el trabajo; la prueba sigue siendo desechable y no hay
nada construido en la aplicación.

## De dónde viene (leer antes de construir nada)

Idea de Orlando (2026-11-27), solo conversada: **nada aprobado**.

- Preguntar a ResidApp por voz o por texto desde los perfiles. Lo que más le interesa es «hablar» con ResidApp con un auricular
  inalámbrico con micrófono (preguntar y oír la respuesta), idealmente con el móvil en el bolsillo. Las tablets, quizá compartidas,
  quedarían a la vista; las tablets personales no se descartan.
- Planteamiento propuesto: la IA no ve datos, solo reconoce preguntas de una lista cerrada; contesta la aplicación con los permisos de sus
  pantallas y el residente se elige en pantalla. Orlando pide además sugerir preguntas cercanas en vez de «no sé responder» y registrar lo
  que quede sin resolver.
- Canal «Sugerir una mejora» e «Informar de un fallo» hacia Plataforma, siempre disponible en los perfiles; no necesita voz ni IA. Orlando
  prefiere envío directo, con IA que resuma, quite datos privados, descarte lo que no sea sugerencia o fallo y avise al momento. Falta que
  acepte dos cambios propuestos: controlar los nombres sin IA antes de enviar nada al proveedor y que quien escribe confirme el texto.
  La [lectura de protección de datos](../../docs/privacidad/canal-sugerencias-fallos-lectura-dpo.md) (borrador) recomienda una primera
  versión sin IA; las decisiones de su apartado 7 están pendientes y se preguntan de una en una.
- Se descarta una aplicación nativa (instalada desde la tienda del móvil). Guardar una base de datos en el móvil y sincronizarla no
  resuelve el uso en el bolsillo, solo la mala cobertura.

Límites vigentes:

- [ADR 0009](../../docs/decisiones-arquitectura/0009-nfc-voz-acceso-fisico.md): el auricular es opcional y siempre con la pantalla
  encendida; los valores clínicos se confirman en pantalla; el residente no se identifica por voz; usar la aplicación con la pantalla
  apagada o en segundo plano queda fuera de alcance (se evaluaría aparte).
- [ADR 0011](../../docs/decisiones-arquitectura/0011-arquitectura-ia.md): el dictado es el único uso de IA aprobado; un asistente sobre
  el historial está descartado y solo CJ puede reabrirlo.
- [Alcance](../../docs/producto/alcance.md): trabajar sin conexión y sincronizar después está fuera.

Antes de redactar un ADR o construir una función con voz: consultar a `dpo-residapp` y contar con CJ.

## Qué se probó

Samsung Galaxy A53 (Android) con auricular **J500 Plus**, en Edge 158 y Chrome 158, con la página [index.html](index.html). Informes
completos: [Edge](informes/informe-2026-11-28-edge.txt) y [Chrome](informes/informe-2026-11-28-chrome.txt). Tablet: sin probar.

| Prueba | Edge | Chrome |
|---|---|---|
| Grabar con el auricular («Bluetooth headset») | Funciona; Orlando: se entiende con ruido | Funciona |
| Leer en voz alta | Se oye en el auricular, también en modo avión; la lista de voces sale vacía | Voz «español España · en el aparato» |
| Botón: empezar (micro apagado) | Las pulsaciones que constan arrancan | Igual |
| Botón: parar (micro encendido) | 2 de 6 grabaciones; resto, tope de 30 s y 1 desde pantalla | 2 de 7; resto, tope de 30 s |
| Pantalla bloqueada | La página sigue y habla, pero **no recoge la voz** (comprobado antes/durante/después) | Sin probar |
| Modo bolsillo (pantalla encendida en negro) | 7 min, 10 turnos, 6 pulsaciones, sin interrupciones | Sin probar |
| Página en segundo plano | Congelada a los 60 s; sonido de fondo pausado | Congelada a los 77 s; el botón volvió a funcionar al regresar |

Detalles:

- Pantalla bloqueada: el fallo es **silencioso**; la página da el micro por «abierto» y sigue recibiendo trozos de audio. «Sigo aquí» se oía bajo.
- Botón: la pulsación simple llega como `pause`; la doble como `nexttrack` (una vez); la triple no consta. Las dos paradas con botón en
  Chrome ocurrieron a los 21 y 23 s cuando se pidió hablar unos 5. Orlando: «Pulsé dos veces para que subiera el contador», «es un poco
  lioso», «no estoy claro para qué pulsarlo», y creía que debía sonar un pitido y no siempre lo oyó. En la prueba bloqueada de las 20:37 no
  consta ninguna pulsación (se pidió una; no confirmó haberla hecho).
- Grabación de las 20:34 en Edge casi muda (nivel máximo 2 %): no se sabe si hablaba.
- Modo bolsillo: batería 100 → 100 % (no mide consumo) y 0 toques registrados (no demuestra que se ignoren).
- Tiempo en abrir el micro, ya con permiso: casi siempre entre 0,3 y 0,6 s.

## Prueba guiada del 2026-12-19

Samsung Galaxy A53, Chrome 159, auricular Bluetooth J500 Plus, una sola pasada (sin auricular de cable). Orlando siguió la página en su
casa; el servidor se arrancó desde la carpeta principal del repositorio (con la copia de trabajo, Windows lo trata como programa nuevo y
pregunta por el cortafuegos). Informe: [informe-2026-12-19-chrome.txt](informes/informe-2026-12-19-chrome.txt). Respuestas a las dudas
del apartado siguiente:

1. **Botón con el micro encendido: no llega** (0 de 5). Con el micro apagado, 3 de 5, y llegan acciones distintas (`previoustrack`,
   `pause`). Confirma la hipótesis del «modo llamada»: el botón del auricular no sirve para terminar de hablar y es poco fiable incluso para
   empezar. En la prueba de terminar con el botón hubo que tocar la pantalla a los 11,7 s.
2. **Terminar de hablar:** tocar la pantalla y la parada automática al callar funcionaron (también con ruido: umbral 22 %, paró bien).
   **Orlando prefiere tocar la pantalla.**
3. **Pitidos:** los dos de inicio (al abrir el micro y 0,6 s después) y el de final antes de cerrar el micro se oyeron enteros; el de final
   **0,6 s después de cerrar** el micro llegó a trozos o bajo. Al revés de la hipótesis: lo que se come el pitido es la vuelta del auricular
   a sonido normal al cerrar el micro. El pitido de final debe sonar **antes** de cerrar el micro.
4. **Aviso de «no se oyó nada»: funciona.** En silencio (pico 4 %, 0 s de voz) avisó; hablando, oyó la voz. Es la detección de volumen en el
   móvil que quedó aparcada al arreglar el dictado en silencio (PR #678), pendiente de esta prueba. Orlando (2026-12-19): queda como
   propuesta sin decidir; antes de construirla, `dpo-residapp` y su visto bueno.
5. **Salidas de sonido:** la página solo ve «Predeterminado», con y sin auricular: no puede saber adónde sale el sonido. La lista de
   micrófonos sí cambia (desaparece «Bluetooth headset»).
6. **Quitar el auricular a media frase:** salta `devicechange` (a los 4,4 s) y la página se entera, pero el resto de la frase **sale por el
   altavoz del móvil**. La página podría cortar la voz al recibir ese aviso; esta prueba solo observa y no lo hace.
7. Bluetooth frente a cable: **sin probar con cable.**
8. **Voz de lectura del aparato:** sí, «español España (es_ES)» en el aparato.

Tiempo en abrir el micro: entre 0,38 y 0,6 s, como en noviembre. Sin probar todavía: auricular con cable, pantalla bloqueada y modo bolsillo
en Chrome, tablet, la comprobación 9 (precisión con transcripción real) y la 10 (`visibilitychange`, que no está en la página).

## Lo que no quedó claro (objetivo de la página nueva)

1. **¿Llega el botón con el micro encendido?** Hipótesis sin comprobar: el auricular pasa a «modo llamada» y su botón deja de llegar bien
   a la web. Comparar a propósito pulsaciones con el micro apagado y encendido, varias veces cada una.
2. **Cómo terminar de hablar.** Comparar botón, pantalla y **parada automática al callar** (unos 2 s de silencio, tope de 30 s). La parada
   automática se propuso y Orlando no respondió: entra como una forma más a comparar, sin darla por decidida.
3. **Pitidos.** La página vieja solo pita al empezar, 0,15 s y justo al abrir el micro. Hipótesis: se pierde mientras el auricular cambia a
   micrófono. Probar pitido más largo y algo retrasado al empezar, y otro claramente distinto al terminar.
4. **Avisar cuando no se ha oído nada** (nivel casi cero), en vez de dar la grabación por buena.

Si queda tiempo: pantalla bloqueada y modo bolsillo en Chrome; bolsillo más largo, sin partir del 100 % de batería y comprobando toques; tablet.

### Añadido el 2026-12-02: voz activa y adónde sale el sonido

Orlando quiere una voz **activa** (la aplicación responde con frases, pitidos o leyendo lo que ha entendido) y se planteó exigir el auricular con bloqueo. Lo que
hay que comprobar antes de decidir nada (solo frases inventadas; nada de esto está aprobado):

5. **¿Se puede saber adónde sale el sonido?** Chrome en Android no deja elegir la salida de audio (`setSinkId`: [caniuse](https://caniuse.com/mdn-api_htmlmediaelement_setsinkid)).
   La página vieja solo listó micrófonos («Predeterminado | Speakerphone | Headset earpiece | Bluetooth headset»). Comprobar si `enumerateDevices` lista **salidas**
   y si la lista **cambia sin auricular** (un micro de auricular no prueba que el sonido salga por él).
6. **Auricular que se desconecta a media frase.** Apagarlo mientras la página habla: ¿salta `devicechange`?, ¿adónde sale lo que queda de la frase?
   Esto decide si un «bloqueo» serviría de algo, porque el fallo peligroso es que siga hablando por el altavoz sin que la página se entere.
7. **Bluetooth frente a cable.** Pitidos y frases al empezar y al terminar con el auricular Bluetooth (hipótesis: el cambio a «modo llamada» al abrir el micro se
   come el pitido y degrada el audio) y con uno con cable (USB-C o 3,5 mm). El de cable evitaría además emparejar uno por persona en un aparato compartido.
8. **Voz de lectura.** Comprobar si la voz que usa la página es del aparato (`localService`) y no de red: una voz de red mandaría el texto leído a un tercero fuera
   de contrato. Solo se aceptarían voces del aparato; si no hay, solo pitidos.
9. **Precisión con el micro del auricular.** Mismas frases inventadas con el micro del auricular y con el del móvil, pasadas por la transcripción real (la prueba de
   precisión previa usó voz sintética limpia). Con la clave de Orlando y solo frases inventadas.

**Propuesta de diseño (sin aprobar, para contrastar con estos resultados):** en lugar de bloquear sin auricular, **minimizar y comprobar**.

- Siempre, con o sin auricular: pitidos y frases neutras («Te escucho», «Listo», «No te he entendido», «Revisa la pantalla»), sin nombres ni valores.
- Voz **con contenido** (leer valores o el nombre): solo si la persona la activa y supera una prueba al empezar. La aplicación dice una frase neutra («Prueba de
  auricular») y la persona responde Sí o No según la oiga en el auricular. Al ser neutra, si saliera por el altavoz no se filtra nada.
- Guardar nunca por voz; los valores clínicos se confirman en pantalla (ADR 0009). Esta propuesta **reabre** del ADR 0009 la frase «no por respuesta hablada»: antes
  de redactar nada, `dpo-residapp` y contar con CJ.

### Añadido el 2026-12-03: opinión externa sobre Android y auriculares

Orlando pidió opinión fuera y le señalaron tres particularidades de Android. Ninguna es nueva para la prueba (las tres ya están en las páginas), pero confirman
hipótesis y dejan cuatro cosas prácticas:

- **Abrir el micro solo al pulsar y cerrarlo al terminar**, como ya hace [dictado.js](../../src/ResidApp.Web/wwwroot/js/dictado.js). Confirman que con el micro
  abierto el auricular Bluetooth pasa a «modo llamada» (peor sonido y un retardo al abrir; aquí se midieron 0,3–0,6 s). El retardo se tapa con el pitido algo
  retrasado de la hipótesis 3.
- **Mantener la pantalla encendida** (`navigator.wakeLock`) en cualquier diseño con el móvil en el bolsillo; encaja con el ADR 0009. Está en [vieja.html](vieja.html)
  (modo bolsillo: 7 min y 10 turnos sin cortes), no en la guiada. Ojo: el navegador la suelta cuando la página se oculta y no impide que la persona bloquee con el botón.
- **Por eso, avisar en vez de fallar en silencio.** 10. Comprobar si, al bloquear la pantalla, la página se entera (`visibilitychange` a oculta) mientras graba. Si se
  entera, puede parar y avisar (pitido distinto y mensaje en pantalla al volver). No está en la página guiada: añadirlo si se retoca.
- **Botón del auricular** (Media Session): una sola acción, empezar. Lo de «pausar, repetir o activar la escucha» con pulsaciones múltiples no se sostiene con lo
  medido (la triple no llega, la doble una vez, parar con el micro abierto falla) y confundió a Orlando.

Descartado, con el porqué, para no volver a discutirlo:

- **Micrófono abierto todo el turno** (lo proponían para evitar el retardo): sería escucha continua en una residencia, con voces de residentes y familias (datos de
  salud de terceros); el auricular quedaría todo el turno en «modo llamada» y el botón llega peor con el micro abierto. Va contra el ADR 0009 y exigiría
  `dpo-residapp` y CJ.
- **Conexión permanente con el servidor (WebSocket) y un «flujo de voz» en tiempo real** (`VoicePipelineService.cs`, `audio-client.js`, que no existen): es una
  arquitectura de conversación continua no aprobada (ADR 0011). El dictado graba un fragmento y lo envía en una petición normal al terminar.

## Cómo hacer la página más interactiva

**Hecho en la página guiada (2026-12-02):** todo lo de esta lista salvo dos cosas. **No se hizo la guía por voz** (la voz podría sonar por el
altavoz o colarse en la grabación y mezclarse con lo que se está midiendo; los avisos son pitidos y pantalla) **ni «Enviar al ordenador»**
(no se pidió). Tampoco la comprobación 9 (precisión con transcripción real, que exige mandar audio a un proveedor de IA). La página saca sola
✔/✘ de las comprobaciones 1 a 8 y lo que solo puede saber la persona se le pregunta en el momento. Lo de la lista, por si hay que retocarlo:

- Un paso por pantalla: qué se prueba y **para qué**, una instrucción corta y un botón grande. Que la persona no dependa del chat.
- La página guía también por voz («Pulsa ahora el auricular»), con cuenta atrás, y **detecta sola** si llegó la pulsación y si hubo voz (✔ / ✘).
- Mientras graba: estado grande («Te oigo», «Silencio», «Terminado»), medidor de nivel y segundos; después, escuchar lo grabado.
- Preguntar solo lo que la página no puede saber («¿Oíste el pitido?», botones grandes Sí / No), en el momento y no al final.
- Silencio: calibrar con unos segundos de ruido ambiente antes de empezar; siempre queda el botón de pantalla y el tope.
- Resumen final en lenguaje llano y sin desplegables que rellenar.
- Propuesta (no pedida): botón «Enviar al ordenador» para que el informe llegue solo a `informes/` sin copiarlo desde el móvil. Solo el
  texto, nunca el audio; obliga a permitir `connect-src 'self'` y a aceptar un envío limitado en [servidor.cs](servidor.cs), y a cambiar el
  aviso de que nada sale del aparato.

Corregir también lo que confundió: el botón «Botón activado» en gris parecía roto, y «Sigo aquí completadas estando oculta: 2 de 4» parecía un
fallo (el total incluía las dichas con la pantalla visible).

## Cómo trabajar

- Comprobar antes el repositorio (`git fetch`, rama, worktrees): otras sesiones lo cambian. La prueba no depende de la rama ni de la base de datos.
- Comprobar la página en Chrome en este equipo antes de dársela: [comprobar-guiada.js](comprobar-guiada.js) para la guiada y
  [comprobar.js](comprobar.js) para `/vieja` (ver [README.md](README.md)). Eso no demuestra nada del móvil ni del auricular.
- Arrancar (PowerShell, raíz del repositorio): `dotnet run tools/prueba-voz/servidor.cs`. La dirección que hay que abrir en el móvil la
  muestra el ordenador al arrancar. El móvil avisa «La conexión no es privada»: es el certificado de desarrollo; continuar.
- Guiar paso a paso, con los textos exactos de la pantalla, explicando para qué es cada paso, y esperar la respuesta.
- Solo frases inventadas, sin IA ni datos de ResidApp. Sin commit ni push sin su confirmación.
- Llevar estas ideas a la app no está aprobado: el ADR 0009 pide pantalla encendida y confirmación en pantalla, y antes de cualquier ADR o
  función con voz se consulta a `dpo-residapp`.
