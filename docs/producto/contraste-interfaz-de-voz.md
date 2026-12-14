# Interfaz de voz: contraste con una propuesta externa

**Estado:** análisis (2026-12-14). No decide ni autoriza construir nada; la voz sigue aparcada como dice [contraste-voz-y-simulador.md](contraste-voz-y-simulador.md).

**Origen.** Orlando encargó a ChatGPT, el 12 de diciembre de 2026, «Interfaz de voz · Propuesta de producto y arquitectura» (versión 1.0). Se guarda fuera del repositorio. ChatGPT leyó nuestros documentos del 8 y 9 de diciembre, así que buena parte repite lo que ya está decidido. Este documento separa lo que repite, lo que añade y lo que contradice. También se contrastan dos apartados breves de otras propuestas del 13 de diciembre: el dictado para el cuestionario de CJ y la voz en la demostración.

**Para quién.** Orlando y la sesión que retome la voz. Las decisiones vigentes siguen siendo las del 9 de diciembre (`contraste-voz-y-simulador.md`, líneas 119-128).

## 1. Lo comprobado en el código (`main`, `34c3181`)

- Existen las piezas que cita: `ISpeechTranscriber` y `IStructuredGenerator` (`src/ResidApp.Application/Ports/IVoiceDictation.cs`), `MistralClient` que implementa los dos, `SuggestDailyChangeFromVoice`, `wwwroot/js/dictado.js`, `GuiaCatalogo`, el módulo `DICTADO_VOZ` y `GuiaDerivaTests`.
- El dictado solo existe para Auxiliar en «Registrar cambio» y **nunca guarda nada**: marca casillas propuestas que la persona acepta («Está bien») o quita una a una. Solo queda en la auditoría que se usó (`VOICE_DICTATION_USED`), sin audio ni texto.
- No hay salida hablada en la aplicación (solo en la página de prueba `tools/prueba-voz/`) ni asistente contextual.
- La Guía por perfil tiene hoy **175 fichas**, no 165 como dice la propuesta: esa cifra era la del 9 de diciembre.
- El idioma del dictado va fijo a `es` (`SuggestDailyChangeFromVoice.cs:39`).

## 2. Lo que repite de lo ya decidido

Primero Auxiliar y Enfermería; solo castellano y el catalán cuando cada área tenga su guía traducida; un único módulo de voz que amplía `DICTADO_VOZ`, con la ficha de privacidad v2; descartar el «agente autónomo»; la voz nunca guarda ni firma; responder primero con el catálogo de la Guía y solo después, si hace falta, con IA; mantener el monolito y los puertos del ADR 0011.

## 3. Lo que añade y conviene conservar

1. **Criterios para saber si la voz aporta algo**, medidos con personas: tiempo total hasta guardar (incluidas las correcciones), aciertos al reconocer la petición, tiempo de respuesta, y dos criterios de parada sin margen: cero guardados sin confirmar y cero operaciones en el residente equivocado. Sus cifras (≥ 30 % menos de tiempo, ≥ 95 % de aciertos, ≤ 3 s) son hipótesis para un piloto.
2. **Un catálogo cerrado de intenciones** (pedir ayuda, explicar un campo, proponer navegación, proponer valores, repetir, volver, cancelar, aclarar, desconocida). Sirve de punto de partida para el ADR que exige el contraste del 9 de diciembre antes de construir.
3. **Los casos difíciles que CJ debería revisar:** negaciones («no ha tenido fiebre»), decimales hablados («treinta y siete con ocho»), dos momentos en una frase («ayer comió poco, hoy bien»), frases sin contexto («está igual») y cambiar de residente mientras llega la respuesta.
4. **Las transiciones que hay que probar:** cancelar, doble pulsación, respuesta tardía, pérdida de red, sesión caducada y desconexión del auricular. Algunas ya están cubiertas en `dictado.js`; habría que contrastarlas una a una antes de ampliar.

## 4. Lo que contradice una decisión vigente

**La lectura en voz alta de valores clínicos.** El 9 de diciembre Orlando decidió que los valores clínicos se pueden leer en voz alta solo si se supera al empezar una prueba del auricular (frase neutra y respuesta sí o no). La propuesta recomienda, para la primera versión, mantenerlos **solo en pantalla incluso tras la prueba**, porque el auricular puede desconectarse después y el navegador no deja elegir la salida de audio en todos los móviles. El argumento es razonable y coincide con lo que se vio en la prueba en Android (`tools/prueba-voz/RELEVO.md`). **No se cambia nada sin que Orlando lo decida**, y no corre prisa: la voz está aparcada.

## 5. Lectura crítica

- **El orden de las fases es correcto, pero se salta el paso que lleva semanas pendiente:** el dictado que ya existe no se ha probado nunca con voz real en un móvil (`continuar-construccion.md`, «Siguiente tarea», punto 2) ni se ha hecho la prueba del auricular (`tools/prueba-voz/RELEVO.md`). Sin eso, cualquier ampliación se diseña a ciegas. Es la «fase 0» de la propuesta y no requiere código.
- **La prioridad que da a la voz cambia entre documentos.** El del 12 de diciembre la pone por detrás de la medicación; el plan del 13 la deja para después de la demostración. Lo segundo es lo coherente con el estado del proyecto.
- **El contrato `VoiceContext` y los diagramas** son ilustrativos; no se deben copiar sin contrastarlos con los tipos reales, como la propia propuesta advierte.

## 6. El dictado en el cuestionario de CJ

Otra propuesta del 13 de diciembre sugiere probar si a CJ le ahorra tiempo dictar sus respuestas largas en los documentos de `docs/pendientes-cj/`. **No hace falta construir nada para averiguarlo:** el teclado del móvil ya trae dictado. Basta con que CJ lo pruebe en un par de respuestas largas y diga si le compensa. La propia propuesta lo recomienda como primer paso. Lo que se mida no dice nada de la voz en una residencia (ruido, varios residentes, datos de salud).

Dos detalles que sí son de nuestro código y salen de esa propuesta:

- Los cuestionarios **guardan solos** dos segundos después de cada cambio (`docs/pendientes-cj/*.html`, función de autoguardado) y el servidor **sustituye el fichero entero**: si CJ tiene el mismo documento abierto en dos pestañas o dos aparatos, gana la última que guarda y la otra se pierde (solo queda una copia `.anterior.json`). No hay ninguna protección. Es un riesgo pequeño pero real; se anota en `docs/prompts-ia/avisos-abiertos.md` para decidir si se corrige.
- Si algún día se dicta en el cuestionario con un servicio propio, la transcripción no debe entrar en ese autoguardado hasta que CJ la acepte.

## 7. Decisión pendiente (de Orlando, sin prisa)

Si en la primera versión del asistente de voz los valores clínicos se leen en voz alta tras la prueba del auricular (decisión del 9 de diciembre) o se quedan solo en pantalla (recomendación de la propuesta). Se pregunta cuando se retome la voz, después de la prueba con voz real.
