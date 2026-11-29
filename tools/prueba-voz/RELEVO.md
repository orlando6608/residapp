# Pruebas del micrófono y el auricular: relevo

Estado al 2026-11-29. Las pruebas del 2026-11-28 quedan aplazadas para otro día. Orlando pide para entonces **una página de prueba nueva
con lo que no quedó claro, más interactiva con la grabación**. La página nueva **todavía no está hecha**. La carpeta está en el repositorio
para no perder el trabajo; la prueba sigue siendo desechable y no hay nada construido en la aplicación.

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

## Lo que no quedó claro (objetivo de la página nueva)

1. **¿Llega el botón con el micro encendido?** Hipótesis sin comprobar: el auricular pasa a «modo llamada» y su botón deja de llegar bien
   a la web. Comparar a propósito pulsaciones con el micro apagado y encendido, varias veces cada una.
2. **Cómo terminar de hablar.** Comparar botón, pantalla y **parada automática al callar** (unos 2 s de silencio, tope de 30 s). La parada
   automática se propuso y Orlando no respondió: entra como una forma más a comparar, sin darla por decidida.
3. **Pitidos.** La página vieja solo pita al empezar, 0,15 s y justo al abrir el micro. Hipótesis: se pierde mientras el auricular cambia a
   micrófono. Probar pitido más largo y algo retrasado al empezar, y otro claramente distinto al terminar.
4. **Avisar cuando no se ha oído nada** (nivel casi cero), en vez de dar la grabación por buena.

Si queda tiempo: pantalla bloqueada y modo bolsillo en Chrome; bolsillo más largo, sin partir del 100 % de batería y comprobando toques; tablet.

## Cómo hacer la página más interactiva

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
- Comprobar la página en Chrome en este equipo antes de dársela: [comprobar.js](comprobar.js) (ver [README.md](README.md)). Está escrito
  para la página actual; la nueva pide adaptarlo. Eso no demuestra nada del móvil ni del auricular.
- Arrancar (PowerShell, raíz del repositorio): `dotnet run tools/prueba-voz/servidor.cs`. La dirección que hay que abrir en el móvil la
  muestra el ordenador al arrancar. El móvil avisa «La conexión no es privada»: es el certificado de desarrollo; continuar.
- Guiar paso a paso, con los textos exactos de la pantalla, explicando para qué es cada paso, y esperar la respuesta.
- Solo frases inventadas, sin IA ni datos de ResidApp. Sin commit ni push sin su confirmación.
- Llevar estas ideas a la app no está aprobado: el ADR 0009 pide pantalla encendida y confirmación en pantalla, y antes de cualquier ADR o
  función con voz se consulta a `dpo-residapp`.
