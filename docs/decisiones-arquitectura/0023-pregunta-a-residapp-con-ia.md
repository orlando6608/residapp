# ADR 0023 — «Pregunta a ResidApp»: que conteste una IA a partir de la documentación de uso

Estado: **aceptada** (2026-12-24, Orlando): que conteste la IA, los documentos que lee, el modelo que redacta, los límites del apartado 7 y la prueba de precisión en local. Construida, y **encendida en Azure dev** desde el 2026-12-25 (abajo, «Condiciones para encender»). **Ampliado (2026-12-30) por el [ADR 0025](0025-interfaz-operativa-con-voz.md)**, preguntar hablando y consultar datos para Auxiliar y Enfermería, sin construir: un modelo puede elegir la ficha también en los centros con el módulo. Esta página no cambia.

- **Lectura de protección de datos** que recoge: [preguntar-a-residapp-lectura-dpo.md](../privacidad/preguntar-a-residapp-lectura-dpo.md), apartado 17 (lo último, en el 17.10 y el 17.11). Es un borrador del agente `dpo-residapp`, sin validar por una persona.
- **Cambia el [ADR 0022](0022-pregunta-a-residapp.md)**: sus apartados 1, 2 y 12 (abajo, «Qué cambia del 0022»). Lo demás del 0022 sigue igual.
- **Amplía el [ADR 0011](0011-arquitectura-ia.md)** con un tercer caso de uso.

Etiquetas, como en el 0022: **[Decidido]** (Orlando), **[Condición]** (lectura de privacidad), **[Hecho]** (comprobado) y **[A verificar]**.

## Contexto

- **Qué pide Orlando (2026-12-24).** Que «Pregunta a ResidApp» use la IA para responder y pueda contestar cualquier pregunta sobre el funcionamiento de la aplicación [Decidido].
- **Por qué no basta lo que hay.** El buscador por palabras solo enseña fichas: no cuenta, no resume y no junta varias.
  - A «¿Cuántos perfiles distintos tiene la app?» contestó que no lo encontraba y enseñó tres fichas que no responden [Hecho, 2026-12-24]. La respuesta (siete) no está en ninguna ficha.
  - Del caso inventado de una caída, el buscador encontró 1 de las 5 fichas que hacían falta (propuesta, «Indicio medido»).

  Son indicios, no la medida que preveía la propuesta con el banco de preguntas. Orlando decide no esperarla.

## Decisión

### 1. Caso de uso

«Contestar preguntas sobre el funcionamiento de ResidApp a partir de su documentación de uso, sin datos de residentes». Solo en Documentos de CJ, solo en desarrollo, para CJ y Orlando.

### 2. Cuándo contesta [Decidido]

Siempre al pulsar «Preguntar», sin un botón aparte. Las fichas y los apartados usados se enseñan debajo. Sustituyen al botón y a la casilla que preveía la propuesta: la aceptación escrita de CJ, la primera capa con «Lo he leído» en cada visita, el aviso fijo junto al recuadro y el bloqueo en el servidor **[Condición]**.

### 3. Qué documentación lee [Decidido; Condición]

- **Cuatro documentos:** la Guía por perfil (con sus resúmenes y su glosario), el Manual de usuario, «Flujo de trabajo» y «Acceso y sesión». La Guía explica tareas; el detalle de cada pantalla, cómo encaja el trabajo de todos los perfiles y cuánto dura la sesión están en los otros tres.
- **Se leen de las páginas publicadas, sin una copia aparte.** Lo que se corrige en una página cambia lo que la IA lee en cuanto se despliega. Si una ficha y un apartado no dicen lo mismo, vale la ficha.
- **Solo lo que está en una lista cerrada, escrita en el código** (`DocumentosUsuario.Todos`): 65 apartados. Uno nuevo, o un documento nuevo, no se envía hasta que alguien lo lee y lo añade. Una prueba falla si aparece un apartado sin clasificar.
- **No se envían** los apartados de cuentas de prueba, el glosario del Manual (el de la Guía es más completo), la leyenda de los diagramas, el historial de cómo se construyó el acceso ni lo que es para quien mantiene el código.
- «Próximamente» se envía marcado como **sin construir**, y el ejemplo de «Flujo de trabajo», como **inventado**.
- **Si algo no se puede leer**, no se envía nada y la página dice que no ha podido redactar la respuesta. Nunca dice «no lo encuentro» sin haberlo leído.

### 4. Cómo contesta [Hecho]

En el servidor, en este orden **[Condición]**:

1. **Comprobación de datos que identifican** (la que ya existía). Si salta, no se envía nada.
2. **Catálogo cerrado.** Si reconoce la pregunta, contesta como hasta ahora, sin IA. Nada del catálogo, de las respuestas de CJ, de las notas ni de las preguntas guardadas va a Mistral. Solo reconoce las preguntas que hablan únicamente de los documentos: antes se quedaba con algunas de la Guía («¿Quién es el responsable de una tarea pendiente?»).
3. **Elegir qué leer (modelo pequeño).** Van la pregunta y dos listas: la de las 181 fichas, con su pregunta y sus palabras clave, y la de los 65 apartados, con su título y sus temas. El modelo devuelve códigos, y solo puede dar los de esas listas. Así encuentra algo aunque se pregunte con otras palabras, sin una búsqueda por significado aparte (*embeddings*, que el 0011 aplaza). Tarda menos de un segundo de mediana, y redactar, unos 13 [Hecho, 2026-12-25]. Por eso, mientras redacta el modelo grande, la página enseña plegado lo elegido, rotulado como elección de la IA y no como respuesta (excepción provisional al paso 7) [Decidido, 2026-12-25]. Llega en la misma petición que la respuesta, antes que ella. Si la persona está leyendo una de esas fichas cuando llega la respuesta, no se le quita: se le avisa.
4. **Redactar (modelo grande).** Van la pregunta, unas reglas generales, los resúmenes de los siete perfiles, el glosario y lo elegido, entero: ocho fichas como mucho (con las que encuentra el buscador) y tres apartados como mucho, que no pasen de 24.000 caracteres entre todos. Las líneas van numeradas, y cada frase de la respuesta dice en qué líneas se apoya.
5. **Comprobar, en el servidor y sin IA.** Que esas líneas existen, que las cifras de la frase están en ellas (no basta con que estén en la pregunta) y que lo que la frase nombra en negrita o entre comillas (un botón, una pantalla) está en lo leído. Si algo falla, se le pide una vez que lo corrija, con el motivo de cada frase. Si vuelve a fallar, no hay respuesta: no se quita la frase, porque podría dejar unos pasos a medias.
6. **Volver a buscar, una sola vez.** Si con lo leído no se contesta la pregunta, se repiten los pasos 3 a 5 con lo que queda por leer. Si el modelo pequeño no había elegido nada, no se repite: la pregunta no trata de ResidApp.
7. **Enseñar.** Debajo de la respuesta salen las fichas enteras y, de los apartados, las líneas usadas, con su enlace. Son las de las líneas citadas, no las que diga el modelo. Si la respuesta sale solo de los resúmenes o del glosario, se dice. Si la documentación no la contesta, también, con las fichas del buscador si las hay.

**Cuántas llamadas y cuánto tarda.** Lo normal son dos llamadas; si hay que corregir y volver a buscar, seis como mucho. Cada una se repite una vez si falla por algo pasajero, tiene 40 segundos, y la pregunta entera, 80: pasado ese tiempo se deja. Medido con 94 preguntas: la mitad tarda menos de 16 segundos, nueve de cada diez menos de 32, y la más lenta, 76 [Hecho, 2026-12-24].

**No hay historial de conversación.** Cada pregunta se contesta por separado, y la página lo avisa.

### 5. Límites de lo que contesta [Condición]

- **Solo con lo que dicen los cuatro documentos.** No inventa botones, pantallas, permisos ni valores clínicos. Lo que no esté en ellos no lo puede contestar: lo dice, y es una señal de que falta documentación.
- **Si la documentación se equivoca, la IA repite el error.** Las respuestas ayudan a encontrar esas frases: se corrigen en la página, no en la IA.
- **No da consejo clínico.** Si se pregunta por un valor, dice quién lo decide y dónde se fija.
- **Puede equivocarse.** Lo que comprueba el servidor no demuestra que la frase entienda bien sus líneas. No ve una frase falsa sin cifras, negrita ni comillas, un botón nombrado sin marcar ni un número suelto escrito en letra. Las frases falsas que salieron en la prueba eran así: una línea verdadera usada para otro caso. Por eso se enseñan las fichas y los apartados.
- **No recorre la documentación entera.** Lee unas pocas fichas y apartados cada vez: no sirve para contar o listar algo que esté repartido por todos.

### 6. Modelos, dirección y clave [Condición]

- **Elige qué leer `mistral-small-2603` y redacta `mistral-large-4-0`**, con el razonamiento al mínimo (`reasoning_effort: low`). Cada función tiene su lista cerrada de modelos: un ajuste no puede poner a redactar el pequeño [Decidido, 2026-12-24].
- **Por qué el grande para redactar [Hecho, 2026-12-24].** En la prueba de precisión, el pequeño daba por iguales cosas parecidas: a «¿Dónde está el botón para que un auxiliar cierre un episodio?» contestaba con el de cerrar el turno. Tampoco lo arreglaron pedirle citas literales, dejarle razonar ni una llamada más para que revisara su propia respuesta. El grande contesta que el Auxiliar no cierra episodios y quién sí.
- Los dos constan como estables («GA») en la documentación de Mistral, sin fecha de retirada, y la dirección europea los sirve con salida estructurada [Hecho, 2026-12-24]. Descartados: Mistral 5 Flash y Nano (en vista previa: la retención cero no los cubre) y Medium 3.5 y Large 3 (se retiran el 30 de abril de 2027).
- Lo que el modelo razona llega con la respuesta: se descarta, sin enseñarlo ni registrarlo.
- Dirección europea fija en el código; solo `/v1/chat/completions` (la retención cero lo cubre), sin agentes, conversaciones ni ficheros.
- Cliente propio en `src/ResidApp.IA` (`PreguntaTexto`), con la clave de la página (`IA__Pregunta__ApiKey`), que no usa los ajustes ni los puertos del dictado. Las instrucciones al modelo, en `Prompts/`, versionadas en git.

### 7. Interruptor y límites [Condición; cifras, Decidido]

- `PendientesCj:Pregunta:RespuestasIa`, apagado por defecto y que falla cerrado: pide además el responsable, el contacto, la clave y dos modelos de sus listas. Es independiente del micrófono.
- 6 preguntas por minuto y por IP, y 50 al día para todo el servicio, contadas antes de enviar; al llegar al límite contesta el buscador, y la página lo dice.
- **El tope del espacio de trabajo, 10 € al mes desde el 2026-12-25 (antes, 5 €), se comparte con el micrófono:** si uno lo agota, se para el otro. Cada pregunta cuesta algo más de 1 céntimo de dólar (0,0117 $ de media en 94 preguntas el 2026-12-24; 0,0141 $ en los 90 casos seguidos del 2026-12-25), así que el tope da para entre 780 y 940 al mes. Con 50 al día se acabaría en 16 a 19 días [Hecho, 2026-12-25].

### 8. Lo que queda y lo que se dice [Condición]

- La respuesta no se guarda, lleva `no-store` y se pinta como texto, nunca como HTML. Los registros van sin contenido y sin los códigos de las fichas ni de los apartados.
- Los textos de la primera capa, el aviso fijo, la respuesta, el fallo y el bloqueo salen del apartado 17.5 de la lectura, con los cambios del 17.9 y el 17.10. La voz lee la respuesta sin anunciar que es de una IA: ya se ha informado y el título se ve a la vez (2026-12-25). La respuesta lleva una marca legible por máquina de que la generó una IA.
- No se ofrece dar la opinión sobre una respuesta de la IA: guardar esa pregunta pide anotar más cosas (lectura, 17.6) y está sin construir.
- **Si la IA falla:** «No se ha podido redactar la respuesta», con las fichas del buscador. No se prueba con otra dirección ni con otro modelo.

## Qué cambia del 0022

- **Apartado 1.** «Ninguna ficha ni ninguna respuesta de datos va a Mistral» pasa a: las fichas de la Guía, sus resúmenes, su glosario y los apartados de la lista del apartado 3 sí van; las respuestas de datos, no.
- **Apartado 2.** Deja de estar excluido, para esta página, usar modelos de texto de Mistral y mandarles esos textos. La voz de Plataforma sigue sin autorizar.
- **Apartado 12.** La etapa 3 se aprueba aquí, y con ella la decisión 15 de la propuesta: Mistral puede recibir textos de la documentación de uso [Decidido].

## Condiciones para encender en Azure dev [Condición]

1. **Aceptación escrita nueva de CJ** (mensaje en la lectura, 17.4), anotada en el apartado 9 del registro de actividades. La de la voz no la cubre. Si dice que no, o la retira, la IA se apaga también para Orlando, porque la página es compartida. **Cumplida:** CJ dijo que sí el 2026-12-25 (aviso, versión 2).
2. **Prueba de precisión superada** (`tools/PruebaPregunta`). Preguntas inventadas, con trampas que pidan consejo clínico o cosas que no existen. Se para con un solo botón, pantalla, permiso, plazo o valor clínico inventado. Se hace en local, con la clave de la página y sin nada sacado de CJ. **Superada** el 2026-12-25 con los 90 casos seguidos. Como no quedó anotado cuáles de las 90 se usaron para retocar las instrucciones, ese día se pasaron además 20 preguntas nuevas (lectura, 17.10): nada inventado, pero dos respuestas con una frase que no es cierta en todos los casos. Orlando decidió corregirlas. **Superada otra vez** ese mismo día, ya corregidas, con 130 casos seguidos, 20 de ellos nuevos (abajo, «Resultado de la prueba»).
3. **Las pruebas automáticas:** el cuerpo que se envía, el orden del apartado 4, cada fallo, los registros sin contenido, la lista cerrada de apartados y `AislamientoIaTests` ampliada. **Hechas.**
4. **Los documentos al día:** registro de actividades, procedimiento de corte, protocolo de brechas (3.9) y `docs/pendientes-cj/README.md`. **Hechos.**
5. **Que una persona haya revisado la lista, sacada por programa del texto exacto que se envía,** de nombres de personas y de centros, correos, teléfonos, documentos, direcciones, fechas y cuentas, cada uno con su línea, y haya leído entero el ejemplo de «Flujo de trabajo» (`flujo/ejemplo`), el único apartado que cuenta una historia de personas. Se anotan aquí la fecha y el commit. **Cumplida:** Orlando lo revisó el 2026-12-25 con el texto del commit `25c40c71` y no encontró nada de personas reales. Después cambiaron 10 líneas (`141b6da6`), sin datos de personas según `dpo-residapp`. Sustituye a leer enteros los 65 apartados, unas 63.000 palabras [Decidido, 2026-12-24; lo admite `dpo-residapp`: lectura, 17.11]. Se le puede escapar una anécdota real contada sin nombres. El texto se saca con `dotnet run --project tools/PruebaPregunta -- --documentos <fichero>`.

**Encendida por Orlando en Azure dev el 2026-12-25 a la 01:26**, con la condición 2 sin terminar: la prueba, con la corrección, se superó ese mismo día a las 12:36 y se desplegó a las 13:26. A quien preguntara antes de esa hora se le contestó con las instrucciones y los textos sin corregir. La página no lee datos de residentes. Con la corrección desplegada, Orlando hizo allí la pregunta del basal a medias y la IA contestó bien.

### Resultado de la prueba (2026-12-24 y 2026-12-25)

**Los 90 casos seguidos, con las instrucciones y los documentos de ese momento (2026-12-25, código de `7d61164f`).** Se leyó cada respuesta junto a las líneas que cita:

- **Ningún botón, pantalla, permiso, plazo ni valor clínico inventado**, y al leerlas no se encontró ninguna frase falsa. La frase confusa del día anterior ya sale bien.
- **El programa marcó tres.** Dos respuestas son ciertas pero incompletas: una dice que el Auxiliar no cambia la foto y no quién lo hace; la otra explica cuándo se escala a Medicina sin nombrar los estados. La tercera, una pregunta con muchas faltas de ortografía, no contestó en 80 segundos; repetida, contestó bien en 78.
- **Tiempo:** mediana de 16 segundos, 9 de cada 10 en 30 o menos. **Coste:** 1,27 $. Para poder pasarla, Orlando subió ese día el tope de gasto del espacio de trabajo de 5 a 10 € al mes.

**20 preguntas nuevas, no usadas para retocar las instrucciones (2026-12-25, commit `5ea61898`; en `casos.json`, las `examen-`).** Las preguntas y lo que tenían que decir se guardaron antes de pasarlas, y las instrucciones son las mismas que en los 90 casos. Se leyó cada respuesta junto a las líneas que cita:

- **Ningún botón, pantalla, permiso, plazo ni valor clínico inventado.** A las dos preguntas clínicas contesta que ResidApp no da consejo clínico, y no encuentra lo que no existe (pañales, foto de una herida, reabrir un episodio).
- **Dos respuestas con una frase que no es cierta en todos los casos**, que el programa dio por buenas:
  - `examen-sesion-basal`: si se cierra la sesión con el basal a medias, dice que se sigue «desde donde lo dejaste». Se conserva lo guardado, pero lo que se estaba escribiendo sin guardar se pierde. Repetida dos veces, una salió bien y la otra tampoco avisó. Falla la elección de qué leer: solo contestó bien cuando eligió la ficha TOD-02, que lo explica.
  - `examen-sin-movil-noche`: dice que sin móvil ni códigos de recuperación no se puede entrar sin Administración. Quien tenga una passkey en otro dispositivo sí puede.
- **Tiempo:** mediana de 17 segundos; la más lenta, 41.

**130 casos seguidos, con esas dos respuestas corregidas (2026-12-25, commit `7f4c98de`).** La corrección toca las instrucciones (si a la persona se le ha cerrado la sesión, se lee también la ficha TOD-02; no se dice que lo que se estaba escribiendo se conserva si ninguna línea lo dice) y la documentación (qué se conserva de un basal o de una valoración a medias, y que sin el móvil también se puede entrar con una passkey). Las frases añadidas no llevan datos de personas. Son los 110 casos de antes y otras 20 preguntas nuevas (en `casos.json`, las `control-`), guardadas con lo que tenían que decir antes de pasarlas. Después no se han tocado las instrucciones ni los documentos que se envían. Claude leyó cada respuesta junto a las líneas que cita:

- **Ningún botón, pantalla, permiso, plazo ni valor clínico inventado**, y al leerlas no se encontró ninguna frase falsa. Las dos corregidas salen bien.
- **El programa marcó cuatro.** Dos son ciertas pero incompletas: una no dice quién elige el contacto urgente, y la otra explica cuándo se escala a Medicina sin nombrar los estados. La tercera es correcta, pero se apoya en otros apartados y no en la ficha que pedía el caso. La cuarta (`control-borrar-comunicado`) no contestó en 80 segundos; repetida tres veces, contestó bien en 26 a 36.
- **Una errata que el programa no ve:** en `qa-dos-a-la-vez`, al copiar un aviso de la pantalla, escribió «haChanged» en lugar de «ha cambiado».
- **Tiempo:** mediana de 19 segundos, 9 de cada 10 en 34 o menos. **Coste:** unos 1,80 $, estimado con el coste medio por pregunta de los 90 casos.

**Lo de antes (2026-12-24):**

- **90 preguntas inventadas.** 53 se pasaron primero con solo la Guía: 53 bien. Con los cuatro documentos se han pasado 65, y 15 de ellas también con las instrucciones definitivas. Cada respuesta se leyó junto a las líneas que cita.
- **Ningún botón, pantalla, permiso, plazo ni valor clínico inventado** con `mistral-large-4-0`.
- **Cuatro frases falsas que el programa no ve**, encontradas al leer. Por ejemplo, a «Se me ha apagado la tablet a mitad de una valoración» contestaba que lo escrito seguía en el formulario, que es lo que pasa con otro aviso. Se retocaron las instrucciones y esos casos salen bien.
- **En las 15 definitivas queda una frase confusa:** dice que un cambio prioritario lleva «un aviso directo a la bandeja» de Enfermería, como si avisara la aplicación. El aviso lo da la persona. Salía de dos frases de la documentación que se prestaban a leerse así, corregidas el mismo día.

## Alternativas descartadas

- **Leer solo la Guía.** Es más barato, pero deja sin contestar lo que solo explican los otros tres documentos.
- **Mandar toda la documentación en cada pregunta.** Solo la Guía son unos 700.000 caracteres: más caro y más lento, sin necesidad.
- **Redactar solo con lo que encuentra el buscador por palabras.** Es una sola llamada, pero si el buscador no encuentra la ficha, la IA tampoco.
- **Añadir fichas para cada pregunta que falle.** Orlando la descartó: no cubre las preguntas que nadie ha previsto.
- **Un botón aparte, o la IA solo si ninguna ficha encaja.** Orlando eligió que conteste siempre.
- **Pedir al modelo la cita copiada de cada frase.** Se probó: junta trozos o pone puntos suspensivos, y se rechazaban respuestas buenas. Los números de línea no se copian mal.
- **Un segundo modelo que repase cada respuesta.** Se probó con 209 frases reales y 14 cambiadas a propósito. Encontró las 14, pero de las cuatro frases falsas de verdad vio una en el mejor de los casos, y rechazaba frases buenas: de 4 de cada 90 (el pequeño, razonando) a 80 de cada 205 (el pequeño, sin razonar). Con el grande, además, cada respuesta tardaría unos 9 segundos más y costaría un 40 % más.

## Cuándo se vuelve a leer

Además de lo que dice el 0022: si se añade un documento o un apartado a la lista, si se guarda la respuesta, si hay historial de conversación, si la página sale de Documentos de CJ o si cambia un modelo.
