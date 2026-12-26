# Prueba de precisión del dictado (ADR 0009)

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

Herramienta de desarrollo, **fuera de la solución y de la aplicación**. Comprueba si Voxtral (voz a texto) y un modelo Mistral Small (texto
a campos) rellenan bien «Registrar cambio» del Auxiliar. **No uses audios ni nombres de residentes reales**: todavía no hay contrato de
encargado con Mistral ni evaluación de impacto.

En lenguaje llano: *transcribir* es pasar la voz a texto; *esquema estricto* es una plantilla que obliga al modelo a contestar solo con
los campos y valores permitidos; *TTS* (*text to speech*) es una voz sintética que lee un texto; *user-secrets* es un almacén de claves de
tu usuario de Windows, fuera del repositorio.

## Uso

```powershell
dotnet user-secrets --project tools/PruebaDictado set Mistral:ApiKey <tu clave>

# 1. Solo texto (prueba el segundo paso, sin audio)
dotnet run --project tools/PruebaDictado -- tools/PruebaDictado/casos/jerga-es.json salida.json

# 2. Generar los audios con voz sintética (Voxtral TTS, voz Elena) y sus variantes con ruido y velocidad (necesita ffmpeg)
dotnet run --project tools/PruebaDictado -- generar tools/PruebaDictado/casos/jerga-es.json tools/PruebaDictado/audios/limpio
bash tools/PruebaDictado/variantes.sh

# 3. Evaluar con voz: transcribe <carpeta>/<id>.* y estructura el resultado
dotnet run --project tools/PruebaDictado -- tools/PruebaDictado/casos/jerga-es.json salida.json --voz tools/PruebaDictado/audios/planta
```

Los audios (`audios/`) no se suben a git: se regeneran con los comandos de arriba.

## Los casos

`casos/ejemplo.json` (4 casos, sin validar por CJ), `casos/caidas.json` (33 frases con y sin caída, sin validar por CJ) y `casos/jerga-es.json` (31 casos de habla de planta con jerga: UPP, Mepentol, dieta túrmix, absorbente,
decul, cambios posturales…). Cada caso: `texto` (lo que se dice y, con `generar`, lo que se sintetiza), `esperado` (áreas, opciones rápidas y
temperatura), `jerga` (términos que no deben perderse al transcribir), `dudoso` y `nota` (mapeo clínico que CJ debe confirmar) y
`noDebeAparecer` (nombres que no deben salir en el resultado). **CJ validó los 31 de `jerga-es.json` el 2026-10-25**
(`docs/pendientes-cj/archivados/dictado-por-voz-confirmaciones-cj.respuestas.json`, pregunta 5.1): se corrigieron los casos c01, c03, c10, c25 y c28 y
ninguno queda dudoso; cada `nota` cita la respuesta de CJ que lo decide.

## Qué mide

Áreas exactas, opciones exactas, temperatura, sugerencias inválidas (opción de otra área o área repetida), fugas de nombre y, con voz,
las palabras que difieren del texto original y la jerga que se perdió al transcribir. Se resume con y sin los casos dudosos. El `texto`
libre no se puntúa: se revisa a ojo en `salida.json`.

## Límites de la prueba

- **El audio sintético es limpio y claro; el de la planta no.** La prueba es optimista con el reconocimiento de voz y **no sustituye** a
  audios reales de planta (ADR 0009). Las variantes añaden velocidad ×1,3, ruido rosa 10 dB por debajo de la voz y calidad de móvil (opus
  a 24 kbps), pero el ruido de una residencia real (carros, voces, timbres, acentos) es otra cosa.
- Hay una sola voz en español (Elena); no se clonan voces de personas sin su consentimiento.
- La voz puede pronunciar mal la jerga; ante un fallo hay que mirar si falla la transcripción (columna de jerga perdida) o la estructuración.

El prompt (las instrucciones que recibe el modelo) está en `Prompts/`, versionado como el código (ADR 0011). Por defecto se usa
`registrar-cambio-v5` con **esquema por área** (cada área admite solo sus opciones): es el mismo texto que usa la aplicación
(`src/ResidApp.IA/Prompts/registrar-cambio.md`) y lleva las reglas de CJ del 2026-10-25 («que proponga menos», jerga de piel y
comida, somnolencia, ánimo sin deducir). Si cambias uno, cambia el otro. Las versiones anteriores (`-v4`, `-v3`, `-v2` y `registrar-cambio`, el v1) se conservan para comparar
(`Mistral__Prompt=registrar-cambio-v2`; el v1 con `Mistral__EsquemaPorArea=false`).

**Temperaturas imposibles con el v5 (2026-12-26, solo texto, `mistral-small-2603`, 7 frases inventadas y una de control, 5 veces cada una, siempre con el mismo resultado).** El modelo devuelve el número tal
cual en 5 de las 7, y entonces la pantalla avisa: «Cuarenta y cinco grados», «Tiene cuarenta y cinco grados de temperatura», «Hoy ha comido poco y tiene setenta y tres con ocho de temperatura», «Tiene treinta
y tres con cinco de temperatura» y «Está fría, treinta y tres con dos». En «Temperatura setenta y tres con ocho» lo calla: no hay aviso y sale «No se ha entendido nada…». En «Le he puesto el termómetro y marca
378» devuelve 37,8, que se sugiere y se revisa como cualquier otra. Las dos cosas las decide el modelo; cambiarlas pide otra versión de las instrucciones y volver a medir.

**Resultado del v5 (2026-12-25, solo texto, `mistral-small-2603`, frente al v4 el mismo día).** El v4 dejaba sin anotar algunas caídas sin heridas (c31 y «ha resbalado al ir al baño, no se ha hecho daño»),
seguramente por la regla 3, «lo que va bien no lo anotes». El v5 añade la regla 15 y aclara en la 9 qué es una bebida. Las frases están en `casos/caidas.json`; la nota de cada una dice si se usó para elegir la redacción.

| Qué | v4 | v5 |
| --- | --- | --- |
| Caídas anotadas, 12 frases que sí se usaron para elegir | 61 de 84 | 84 de 84 |
| Caídas anotadas, 15 frases que no se usaron | 65 de 66 | 66 de 66 |
| Una de esas 15 repetida más veces (cai-09) | 20 de 24 | 24 de 24 |
| Casillas exactas, 31 casos de CJ (8 pasadas) | 240 de 248 | 245 de 248 |
| Casillas exactas, 18 frases de comer y beber | 74 de 80 | 73 de 80 |
| Anota de más «Se me ha caído la bandeja a mí, a ella no le ha pasado nada» (cai-13) | 0 de 24 | 14 de 24 |
| Marca «Camina con dificultad» en «va muy bien con el andador» (cai-14) | 1 de 24 | 6 de 24 |

La mejora está casi toda en las frases con las que se ajustó: es la segunda fila la que dice qué esperar de una frase cualquiera. Dos de las caídas que perdía el v4 no llevaban aviso, porque se dictaron junto con otra cosa.
A cambio, el v5 anota más cosas de la cuenta: también unas gafas rotas o un plato tirado, como nota en «Incidencias / caídas». «Casi se cae» y «no se ha caído en toda la semana» se anotan con los dos.
«El batido lo ha dejado entero» marca «Rechaza ingesta» con los dos. Ninguna fuga de nombre. Se descartaron otras cinco redacciones: dos anotaban que se había caído un vaso, dos perdían parte de lo ganado
con las bebidas y la quinta (regla y ejemplo a la vez) no se midió entera.

**Resultado del v4 (2026-12-25, solo texto, `mistral-small-2603`, frente al v3 el mismo día).** Sale de la primera prueba real de Orlando: «Ha comido muy poco hoy y ha rechazado
el agua» marcaba «Rechaza ingesta». El v4 separa la bebida de la comida en la regla 9 y añade un ejemplo. En 56 repeticiones de 14 frases inventadas sobre comer y beber, las casillas
exactas pasan de 24 a 56. En los 31 casos de CJ (8 pasadas, 248), 242 con el v3 y 240 con el v4; los que variaban (c07, c15 y c31), repetidos 12 veces más cada uno, salen 28 y 31 de 36:
la diferencia es la variación del propio modelo, que con la misma frase no contesta siempre lo mismo. Con una o dos pasadas no se ve. **Fallo que ya estaba (corregido en el v5):** c31 (la caída sin consecuencias) se queda sin
anotar 10 de 20 veces con el v3 y 13 de 20 con el v4. Que rechazar una bebida sea «Disminución de ingesta de líquidos» sale del ejemplo que ya llevaba el v3; CJ no lo ha confirmado expresamente.

**Resultado del v3 (2026-10-25, solo texto, `mistral-small-latest`, dos pasadas):** 27 de 31 casos exactos en áreas y opciones, las 5 temperaturas
bien, ninguna sugerencia inválida, ninguna fuga de nombre y **ninguna casilla marcada de más**: los fallos son notas de más (por ejemplo, la orina
de c02 también como «Estado de conciencia») o de menos (c31, la caída, en una pasada), que la auxiliar corrige al revisar. El v2, con los mismos
casos: 27 en áreas y 26 en opciones, con «Disminución del ánimo» deducida en c03.
Modelos por defecto: `voxtral-mini-2602`, `mistral-small-2603` (los mismos que la aplicación desde el 2026-12-23; antes, `voxtral-mini-latest` y `mistral-small-latest`) y `voxtral-mini-tts-3` (cámbialos con `Mistral:ModeloVoz`,
`Mistral:ModeloTexto` y `Mistral:ModeloTts`; la voz con `Mistral:VozTts`). No uses `voxtral-mini-tts-latest`: apunta a una versión sin voces
predefinidas.
