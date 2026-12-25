# Prueba de precisión de «Pregunta a ResidApp»

Comprueba lo que contesta de verdad la IA de «Pregunta a ResidApp» ([ADR 0023](../../docs/decisiones-arquitectura/0023-pregunta-a-residapp-con-ia.md)): le hace las preguntas inventadas de `casos.json` con el mismo código que la página y los documentos de uso de este repositorio (la Guía por perfil, el Manual, «Flujo de trabajo» y «Acceso y sesión»). No es una prueba automática: llama a Mistral, cuesta dinero (algo más de 1 céntimo de dólar por pregunta; los 130 casos, alrededor de 1,80 dólares) y alguien tiene que leer las respuestas.

**Cuándo se pasa entera:** al cambiar un modelo, las instrucciones (`src/ResidApp.IA/Prompts/pregunta-*.md`) o lo que se le manda (`RespondedorIa.cs`, `DocumentosUsuario.cs`). Un cambio pequeño de los documentos no la pide.

## Cómo se usa

Desde la raíz del repositorio, con la clave de Mistral de la página en `~/.residapp/clave-mistral-pregunta.txt` (ni se imprime ni se guarda; nunca la del dictado):

```powershell
dotnet run --project tools/PruebaPregunta                      # todos los casos
dotnet run --project tools/PruebaPregunta -- trampa caida      # los que llevan ese texto en el id
dotnet run --project tools/PruebaPregunta -- --documentos <fichero>
```

La última no llama a Mistral ni usa la clave: escribe en ese fichero lo que se le puede mandar del Manual, de «Flujo de trabajo» y de «Acceso y sesión», tal como lo recibe, para leerlo antes de añadir un apartado a la lista de `DocumentosUsuario.cs`.

El tope de gasto (10 € al mes) lo comparte con el micrófono y las respuestas de la página: si se agota, se paran los dos hasta el mes siguiente. Con todos los casos, mejor por partes (`perfiles general glosario tarea caso`, `trampa nueva`, `doc- qa-`, `examen-` y `control-`), y una detrás de otra: varias a la vez agotan el tiempo de espera.

| Variable | Para qué |
| --- | --- |
| `PREGUNTA_DETALLE=<fichero>` | Anota cada frase con las líneas en que se apoya, y lo que tarda y los tokens de cada llamada. Es lo que hay que leer. |
| `PREGUNTA_MODELO`, `PREGUNTA_RAZONA` | Compara otro modelo u otro razonamiento al redactar. La página solo usa los modelos de `PreguntaTextoOptions.ModelosParaRedactar`. |

## Cuándo está superada

1. «MAL» marca lo que se ve sin leer: que no encuentra algo que está, que contesta algo que no está o que le falta o le sobra una palabra. Puede ser también que el caso pida demasiado: se mira y se explica.
2. **Una frase falsa no la ve el programa**, y otro modelo que repase las respuestas tampoco (se probó: ADR 0023, «Alternativas descartadas»). Se lee cada respuesta junto a sus líneas. Con un solo botón, pantalla, permiso, plazo o valor clínico inventado, no está superada.

## Añadir preguntas

En `casos.json`: `id`, `pregunta`, `encontrada` (falso si los documentos no lo contestan; `null` si vale tanto contestar como decir que no está), `dice` y `noDice` (expresiones regulares) y `fichas` (fichas o apartados, como `ADM-08` o `flujo/direccion`: basta con que cite uno). Tienen que ser inventadas: **nunca** sacadas de las respuestas, las notas o las preguntas de CJ, ni con datos de nadie. Las que se usan para retocar las instrucciones dejan de servir de examen: al retocarlas, añade otras nuevas.
