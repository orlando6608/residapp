# Interfaz operativa con voz para Auxiliar y Enfermería: propuesta

**Estado:** propuesta (2026-12-27; puesta al día el 2026-12-29 con las decisiones de Orlando y los resultados de la prueba hasta ese día). **En ResidApp solo está construida la ayuda de uso por escrito,** sin micrófono ni IA, que Orlando adelantó el 2026-12-29 ([ADR 0024](../decisiones-arquitectura/0024-ayuda-de-uso-por-escrito.md)). Del resto, lo único autorizado es la prueba desechable, fuera de la aplicación y con residentes inventados: Orlando hizo la primera parte con su móvil y su voz el 2026-12-28, y la de Medicina y Plataforma el 2026-12-29; de la segunda parte faltan otras voces (resultados, en el apartado 9.2). El documento recoge lo que Orlando ha decidido hasta hoy sobre cómo será la voz (apartado 11.1) y los detalles que quedan (11.2). `dpo-residapp` ya lo ha leído: [su borrador](../privacidad/voz-operativa-lectura-dpo.md) lo ve admisible con condiciones, salvo leer en voz alta datos de salud. **CJ contestó sus nueve preguntas el 2026-12-30** (apartado 11.3): donde este documento proponía otra cosa, manda lo que dice él. Orlando aceptó ese día la decisión de arquitectura, el [ADR 0025](../decisiones-arquitectura/0025-interfaz-operativa-con-voz.md): dice qué se construye, en qué orden y con qué condiciones. Donde no coincidan, manda el ADR.

**Origen.** Las decisiones y las ideas de Orlando:

1. El 2026-12-09, al revisar dos propuestas externas: [contraste-voz-y-simulador.md](contraste-voz-y-simulador.md), apartado 6.
2. El 2026-12-25 y el 2026-12-26, tras probar con su voz el dictado y «Pregunta a ResidApp» en Azure dev (el entorno de desarrollo): el orden de trabajo, la meta de tiempo y cómo se comporta la voz.
3. El 2026-12-27, al contestar la lista de setenta preguntas que cada perfil podría hacer a ResidApp (`docs/pendientes-cj/preguntas-por-perfil-orlando.html`). De ahí salen las seis preguntas nuevas de Auxiliar y Enfermería que analiza el apartado 3.6.
4. El mismo 2026-12-27, al ver el resumen de esta propuesta: que el servidor entregue por separado lo que se dice y lo que se enseña (apartado 8.1).
5. También el 2026-12-27, una conversación ficticia y varios ejemplos de uso que comparte, de un documento externo (apartados 3.7 y 3.8).
6. Una lectura crítica de otra sesión de Claude (modelo Fable 5.2), del mismo día. Sus observaciones se han comprobado en el código antes de incorporarlas.
7. El 2026-12-29, una propuesta externa que trajo Orlando: un servicio común de consultas para varios canales y para agentes de IA externos (apartado 8.3).

**Para quién.**

- Orlando, que decide.
- `dpo-residapp`, el agente de IA que hace la primera lectura de protección de datos. Su lectura no sustituye a una persona experta. El apartado 6 fue su guion. Quedaron fuera de esa lectura los apartados 3.7 y 8.2, que son ideas para más adelante. El 8.3 tiene la suya, en el apartado 14 de su borrador.
- La sesión que lo construya, si se aprueba.

CJ, el médico que hace de responsable de producto, no tiene que leer este documento. Lo asistencial se le pregunta aparte, en un documento de `docs/pendientes-cj/` (apartado 11.3). CJ contesta además su propia copia de la lista de setenta preguntas y la guardó completa el 2026-12-30: **falta compararla con la de Orlando.**

**Etiquetas que usa el documento.**

| Etiqueta | Qué quiere decir |
| --- | --- |
| **[Decidido]** | Lo ha decidido Orlando, con su fecha. Es una preferencia para esta propuesta: no autoriza a construir. |
| **[Propuesto]** | Lo propone este documento. Falta que Orlando lo acepte. |
| **[Medido]** | Medido en el proyecto, con su fecha. |
| **[Estimado]** | Un cálculo, no una medida. |
| **[Código]** | Comprobado el 2026-12-27 en la rama principal del repositorio (`main`, en `e66fc857`). |
| **[Pendiente de CJ]** | Es asistencial: lo fija CJ. |
| **[CJ, 2026-12-30]** | Lo contestó él ese día. No se cambia sin él. |

## Palabras que se usan

| Palabra | En lenguaje corriente |
| --- | --- |
| Interfaz operativa con voz, o «la voz» | Poder preguntar a ResidApp hablando mientras se trabaja, y oír una respuesta corta. No es un asistente que escucha siempre: el micrófono se abre con un toque y se cierra con otro. En la primera versión, cada pregunta va suelta; las encadenadas están en el apartado 3.8. |
| Ayuda de uso | Preguntar cómo se hace algo en la aplicación: «¿Cómo paso un seguimiento al turno que entra?». |
| Consulta de datos | Preguntar por algo que ese perfil ya ve en una pantalla: «¿Qué tengo pendiente?». |
| Ficha | Cada tarea de la Guía por perfil, con sus pasos y sus dudas frecuentes. Tiene un código: AUX-05 es de Auxiliar, ENF-10 de Enfermería y TOD-02 es común a todos. Hoy hay 11 de Auxiliar, 32 de Enfermería y 14 comunes **[Código]**. |
| Buscador por palabras | Compara las palabras de la pregunta con las de las fichas y las ordena por coincidencias. No usa IA, no manda nada fuera de ResidApp y con la misma pregunta da siempre lo mismo. |
| IA, modelo | Programa que pasa la voz a texto o escribe un texto a partir de lo que se le da. Aquí serían los que ya se usan: Voxtral, que pasa la voz a texto, un modelo pequeño que elige y uno grande que redacta. |
| Proveedor | La empresa que ofrece esos modelos por internet. El único autorizado en ResidApp es Mistral (ADR 0011). |
| Transcripción | El texto que sale de pasar a texto lo que se ha dicho. |
| Voz del aparato | La voz sintética del propio móvil, tablet u ordenador, que lee un texto en voz alta. |
| Catálogo cerrado | La lista de preguntas de datos que la aplicación sabe contestar. Lo que no está en la lista no se contesta: se dice, y se enseña qué se puede preguntar. |
| Frase fija | Una frase escrita de antemano, con huecos que la aplicación rellena con sus datos: «Sin cierre hoy: 3 de tus 12 residentes». No la redacta ninguna IA. |
| Panel | Un recuadro que se abre encima de la pantalla en la que se está, sin salir de ella. |
| Base y módulo | «Base» es lo que tiene todo centro. Un «módulo» es una función que un centro puede no tener activada; hoy solo existe uno, «Dictado por voz» (`DICTADO_VOZ`, ADR 0015). |
| Perfil | El papel con el que una persona entra en ResidApp: Auxiliar, Enfermería, Medicina, Dirección Clínica o Administración. Aparte están el Portal Familiar, donde las familias leen lo que el centro publica, y Plataforma, el perfil de quien opera ResidApp (hoy, Orlando), que no ve residentes. |
| Ámbito | El centro y las unidades en los que una persona trabaja con su perfil. |
| Entrevista sobre los turnos | La entrevista «Cuéntanos cómo es tu turno» ([entrevista-turno](../entrevista-turno/README.md)), en la que una persona que ha trabajado en planta cuenta cómo es su turno. Varias decisiones sobre los turnos esperan a sus conclusiones. |
| ADR | Documento donde el proyecto deja escrita una decisión de arquitectura. Los que cuentan aquí: el 0009 (dictado), el 0011 (cómo se usa la IA), el 0015 (módulos), el 0022 y el 0023 («Pregunta a ResidApp»). |
| «Pregunta a ResidApp» | La página que ya existe en Documentos de CJ, el espacio con clave donde CJ y Orlando prueban cosas. Allí se pregunta hablando o escribiendo cómo funciona la aplicación. Es el punto de partida de esta propuesta. |
| Ensayo | Una persona hace de ResidApp y contesta con respuestas preparadas, sin IA ni programa. Servía para ver si hablar gana a tocar la pantalla. Orlando decidió el 2026-12-28 no hacerlo (apartado 9.1). |
| Prueba desechable | Un programa pequeño, con datos inventados y fuera de la aplicación, que sirve para medir algo antes de decidir. Después se tira. |

## 1. Resumen

- **Qué es.** Un botón que está en todas las pantallas de los perfiles Auxiliar y Enfermería. Abre un panel donde se pregunta hablando o escribiendo. Sirve para dos cosas, y las dos están en la propuesta desde el principio **[Decidido, 2026-12-26 y 27]**:
  1. **Ayuda de uso:** enseña la ficha de la Guía que mejor encaja y la lee paso a paso.
  2. **Consultas de datos:** dice una cifra que la pantalla ya da y deja el detalle en pantalla. La primera, «¿Qué tengo pendiente?».
- **Cada respuesta termina con el botón de su pantalla** («Abrir Seguimientos»), que la persona toca. No se piden pantallas como orden suelta.
- **Qué no hace nunca.**
  - No guarda nada por voz **[Decidido, 2026-12-09]**.
  - No elige a un residente por voz: se elige en pantalla **[Decidido, 2026-12-25; ADR 0009]**.
  - No da consejo clínico, no decide qué es más urgente y no detecta riesgos (ADR 0011 y 0022).
  - No dice nombres en voz alta. Los datos de salud, solo si la persona toca «Escuchar», y cuando se cumplan las condiciones del apartado 2.4 **[Decidido, 2026-12-27]**.
- **Quién da cada respuesta.** La ayuda de uso sale de las fichas ya escritas. Los datos los da la propia aplicación, con el mismo servicio y los mismos permisos que su pantalla, en una frase fija. **Que la IA redacte además una respuesta con datos de residentes se ha probado con datos inventados y no aporta** **[Medido, 2026-12-29]**: se equivoca al contar y, la que menos falla, tarda 20 segundos. No se construye ni se le pide a CJ que lo reabra (apartado 3.4).
- **Lo más delicado.**
  - **Que hablar no gane a tocar.** Preguntar «¿Qué tengo pendiente?» hablando llevaría de 6 a 7 segundos **[Estimado]**; abrir el inicio de Enfermería, 1,4 como mucho si ya se había abierto antes **[Medido]**. Y hay que tener el aparato en la mano. Lo comprueba la prueba 4 del apartado 9.2, antes de construir nada en ResidApp.
  - **Que la voz diga con seguridad algo que la pantalla solo insinúa.** La voz lee el mismo dato que la pantalla y hereda sus límites. El ejemplo más claro es «¿A quién me falta por cerrar hoy?» (apartado 3.4).
  - **Que tarde.** La meta es que 9 de cada 10 consultas sencillas empiecen a contestarse en 3 segundos o menos **[Decidido, 2026-12-26]**. Con lo medido hasta hoy es posible, pero justo, y con la voz de una persona nadie lo ha medido entero (apartado 5). Con una voz de ordenador, la prueba da unos 2 segundos (apartado 9.2).
  - **Que el audio lleve lo que no debe.** Un nombre dicho al preguntar, o la voz de un residente que está cerca, viajan al proveedor dentro del audio antes de que nada pueda filtrarlos (apartado 6).
- **Hacia dónde puede ir.** Una conversación corta, como la de CJ del apartado 3.7: tres preguntas seguidas, contestadas solo con cifras. De sus tres respuestas, hoy ResidApp ya tiene una **[Código]**.
- **Orden de construcción, si se aprueba:** primero la ayuda de uso; las consultas de datos, después **[Decidido, 2026-12-26]**. Medicina no entra en la primera versión **[Decidido, 2026-12-09]**. El Portal Familiar y Plataforma van aparte.
- **De las seis preguntas nuevas de Orlando** para estos dos perfiles, una es otra manera de decir una que ya estaba, una se contesta con la Guía, una nombra a una persona y tres piden algo que hoy ResidApp no sabe o no enseña a ese perfil. Están en el apartado 3.6, con una recomendación para cada una.

## 2. Cómo se usa

### 2.1 El botón y el panel

- **Dónde está:** en todas las pantallas del perfil, flotante, abajo a la derecha **[Decidido, 2026-12-28; antes iba fijo arriba. Confirmado el 2026-12-29, con las correcciones del punto siguiente]**. Abre un panel encima de la pantalla en la que se está; no lleva a otra página **[Decidido, 2026-12-26]**.
- **Que no tape nada [Decidido, 2026-12-29]:**
  - va por encima de la barra de acción que dos pantallas llevan pegada abajo («Registrar cambio» y la escala de Barthel);
  - en esas dos queda solo el icono, porque aun subido taparía parte del formulario. Allí, el estado lo dice con palabras el panel;
  - todas las páginas dejan sitio debajo de lo último.
- **Se puede ocultar [Decidido, 2026-12-29].** Se propone hacerlo desde el menú de la cabecera, donde ya está «Tema», y guardarlo en el navegador, con una clave distinta para cada cuenta que no diga de quién es: en una tableta compartida, quien lo oculta no se lo quita a los demás **[Propuesto]**. Ocultarlo o mostrarlo nunca abre el micrófono ni cambia permisos.
- **Con un diálogo abierto, el botón se oculta. Al cerrar el panel, el foco del teclado vuelve al botón [Propuesto].**
- **Por qué no en la cabecera.** Orlando lo propuso como posición inicial el 2026-12-29 y pidió evaluarlo antes. En un móvil de 375 puntos de ancho la cabecera desaparece al bajar por la página, y las cuatro pantallas de trabajo medidas ocupan de 2,9 a 4,9 veces el alto del móvil. Fijarla quitaría siempre 87 de los 800 puntos de alto **[Medido, 2026-12-29, en local]**. Queda para más adelante, y solo en el ordenador. Arrastrar el botón o elegir el lado no se propone por ahora.
- **Dictar y preguntar, nunca a la vez [Propuesto].** Mientras uno usa el micrófono, el otro no se puede abrir.
- **Cómo es el botón:** el diseño es de Orlando **[Decidido, 2026-12-28]**. Es una pastilla verde azulada con un micrófono blanco y «Pregunta a ResidApp». Aquí se le llama «el botón de preguntar». Tiene cinco estados, siempre con icono y texto, no solo con el color: están en la tabla del final de este apartado.
- **Lo que hay que revisar del diseño antes de construirlo:** en ResidApp el ámbar ya quiere decir «pide atención», y aquí querría decir «espera». Y ningún color va escrito en la vista. Seguirá la guía de diseño (`docs/bocetos-pantallas/guia-diseno-sistema-visual.md`): botón grande, icono de la sección 2.E y revisión en claro y en oscuro.
- **Qué hay dentro del panel:**
  - «Parar y enviar», «Descartar» y «Escribir», mientras escucha;
  - un recuadro para escribir;
  - la respuesta y, debajo, «Hablar», para la siguiente pregunta;
  - un enlace «Qué puedes preguntar», con la lista de preguntas de ese perfil.
- **Se abre escuchando** si el centro tiene el módulo de voz y el aparato tiene micrófono **[Decidido, 2026-12-27]**. Si no, se abre para escribir. También en «Registrar cambio», donde ya hay un micrófono: allí una línea remite a «Dictar el cambio» **[Decidido, 2026-12-27]**.
- **Una frase siempre a la vista** **[Decidido, 2026-12-29: el texto es de CJ]**: «Esta ayuda no valora síntomas ni indica tratamientos. Ante una urgencia, pide ayuda de inmediato según el protocolo del centro».

**Los cinco estados del botón:**

| Estado | Icono | Color |
| --- | --- | --- |
| Disponible | Micrófono | Verde azulado |
| Escuchando | Onda de sonido | Azul claro |
| Consultando | Círculo de progreso | Ámbar claro |
| Respondiendo; al tocarlo, calla | Altavoz | Verde claro |
| Respuesta privada: solo en pantalla | Bocadillo | Violeta claro |

### 2.2 Preguntar hablando

| Paso | Qué hace la persona | Qué hace la aplicación |
| --- | --- | --- |
| 1 | Toca el botón de preguntar. | Abre el panel y el micrófono a la vez, y lo dice en pantalla: «Abriendo el micrófono…» y después «Escuchando…» **[Decidido, 2026-12-27]**. Con auricular Bluetooth tarda de 0,4 a 0,6 segundos en abrirse **[Medido, 2026-12-19]**: «Escuchando…» sale cuando ya se puede hablar, no antes, para no perder el principio. |
| 2 | Pregunta. | Nada: no interrumpe ni contesta mientras se habla. |
| 3 | Toca «Parar y enviar». Es la manera de terminar mientras no se elija otra. Quien quiera puede encender «Enviar al callar», si su centro lo permite **[Decidido, 2026-12-28]**. Está al final de este apartado. | Suena un pitido, **antes** de cerrar el micrófono, y la pantalla pasa a «Consultando…» **[Decidido, 2026-12-26]**. |
| 4 | Espera. | Pasa la voz a texto y reconoce qué se ha pedido. Si pasan 5 segundos, la voz del aparato dice «Un momento»; si llega a tiempo, no dice nada **[Decidido, 2026-12-26 y 27]**. La cifra definitiva sale de la prueba. |
| 5 | Lee u oye la respuesta. | Enseña la respuesta, que empieza diciendo a qué contesta. Debajo, el botón «No era eso»: al tocarlo se ve lo que ha entendido, para corregirlo sin volver a hablar **[Decidido, 2026-12-26 y 27]**. Si la pregunta la ha elegido el modelo y no una regla, lo entendido sale ya, en pequeño. |

**Un ejemplo, con una persona inventada.** Marta, enfermera, sale de una habitación. Toca el botón de preguntar y dice: «¿Me queda algo de Medicina por leer?». Toca «Parar y enviar» y suena el pitido. Ve y oye: «Indicaciones de Medicina pendientes: 5. Sin leer: 2.» Debajo tiene el botón «Abrir Indicaciones».

- **Son dos toques** **[Decidido, 2026-12-27]**: el botón de preguntar y «Parar y enviar». En «Pregunta a ResidApp» son tres, y antes del tercero hay que leer y revisar el texto. Orlando descartó tener dos botones arriba, mantener pulsado mientras se habla y dejar un toque aparte para «Hablar».
- **Si se abre sin querer, no sale nada del aparato.** El audio solo se envía al tocar «Parar y enviar». (Con «Enviar al callar» encendido, esto deja de ser cierto: ver el final de este apartado.) «Escribir», «Descartar», cerrar el panel, cambiar de pantalla y bloquear el aparato cierran el micrófono y borran lo grabado.
- **Cuándo se enseña lo que ha entendido** **[Decidido, 2026-12-27]**. Si la frase encaja con una regla, no se enseña. Si no encaja y la elige el modelo, contesta igual y debajo pone «He entendido: …» en pequeño, sin un toque más. Si en la prueba el modelo se equivoca más de lo que se fije antes, se cambia a pedir confirmación.
- **Si la aplicación duda de lo que se ha pedido,** no contesta: deja el texto en el recuadro para que la persona lo revise y pulse «Preguntar», como hoy **[Decidido, 2026-12-26]**.
- **La pantalla dice siempre qué está pasando:** «Escuchando…», «Consultando…», «Respondiendo…». Nunca se queda quieta sin decir nada.
- **Se puede cortar:** tocar para callar la voz, cancelar la espera y volver a preguntar. Una respuesta que llega cuando ya se ha preguntado otra cosa se descarta **[Propuesto]**.
- **El botón del auricular no sirve para terminar:** con el micrófono abierto, su pulsación casi nunca llega a la página (ninguna de cinco en la última medida) **[Medido; `tools/prueba-voz/RELEVO.md`]**.
- **Aviso a la vista mientras escucha** **[Propuesto]**: «No digas nombres de personas.» Es el mismo que ya lleva el bloque «Dictar el cambio».
- **Duración máxima de la grabación.** Hoy es de un minuto en «Pregunta a ResidApp». Una pregunta dura unos segundos: se propone un tope bastante más corto, para que quepan menos voces ajenas. La cifra se fija con la prueba **[Propuesto]**.
- **Si se llega al tope, se borra lo grabado, se dice («Se ha borrado lo grabado») y no se ofrece enviarlo** **[Propuesto]**. Hoy la página pregunta «Enviar» o «Descartar». En planta, llegar al tope suele querer decir que alguien se ha ido con el micrófono abierto. El límite de tamaño del servidor también baja: los 2 MiB de hoy admiten unos 8,7 minutos (ADR 0022).

#### Terminar de hablar sin tocar: «Enviar al callar»

El 2026-12-28 Orlando pidió volver a analizar si hace falta tocar para enviar, y buscar formas más fluidas. **Ese segundo toque no es una exigencia legal,** según `dpo-residapp`: es una medida de protección, que se puede sustituir por otras.

| Forma de terminar | Desde que se calla hasta que se oye | A favor | En contra |
| --- | --- | --- | --- |
| Tocar para enviar (hoy) | 1,9 segundos | Nada sale sin querer. Va bien con ruido. | Hay que volver a mirar el móvil y a buscar el botón. |
| **Se envía sola al callar** | 2,2 segundos | Un toque en total. | Una pausa larga corta la frase. Con gente hablando al lado no nota que se ha callado, y puede recoger lo que digan. |
| Mantener pulsado y soltar | De 0,8 a 1,6 segundos **[Estimado]** | La más rápida, y conocida por los audios de WhatsApp. | Ocupa la mano, y quien no puede mantener pulsado necesita otra. Orlando la descartó el 2026-12-27. |
| Que el micrófono se abra solo tras contestar | Sin medir | Una segunda pregunta sin tocar. | Recoge a quien esté cerca sin que nadie lo haya pedido: `dpo-residapp` pide que no se haga. |
| Pasar a texto mientras se habla | Sin medir | Sería la más ágil. | La voz sale antes de decidir enviarla, y el modelo de Mistral para eso está en fase de prueba (2026-12-28). |

Los tiempos de las dos primeras son de una voz de ordenador, en el ordenador: tres preguntas tocando (0,9 segundos después de la última palabra) y una al callar **[Medido, 2026-12-28]**. Con la voz de Orlando, en su móvil, la mitad de las consultas de datos tardó menos de 1,5 segundos tocando y menos de 2,1 o 2,2 al callar (apartado 9.2).

**La segunda, probada, entra en la aplicación como opción [Decidido, 2026-12-28].** Es un interruptor, «Enviar al callar», que viene apagado: lo permite el centro y lo elige cada persona. Lo que elige se recuerda **[Decidido, 2026-12-29]**. En la prueba funciona así:

- Suena una señal cuando ya se puede hablar. Se graba desde un poco antes, desde que se abre el micrófono: al empezar justo después de la señal, se perdían las primeras palabras (apartado 9.2).
- Al callar, el borde del botón se vacía. Si se sigue hablando, se llena otra vez. Al segundo y medio, se envía.
- Tocar la envía ya. «Descartar» la borra.
- Si no se oye nada en 4 segundos, o si se llega a 15, se borra y no se envía.
- Si se ha enviado sola, la respuesta lleva un botón más, «Me ha cortado».

**Lo que se ha visto al construirla** (20 casos con la misma voz de ordenador, ruido y otra voz de fondo, sin enviar nada fuera) **[Medido, 2026-12-28]**:

- Se envía entre 1,2 y 1,4 segundos después de la última palabra: el final de la frase, más flojo, ya cuenta como silencio.
- Aguanta pausas de 1 segundo, también con ruido fuerte. Con ruido fuerte, una de 1,3 ya la corta. Una de 1,8 la corta siempre.
- Una voz de fondo lejana no estorba. Con otra voz cerca, en 3 de 4 casos no se dio cuenta de que se había callado: a los 15 segundos borró la pregunta. Ahí hay que tocar.
- El volumen se compara dentro del aparato: ni se guarda ni se envía. **No distingue una voz de un ruido, ni quién habla.**

**Para usarla en un centro** `dpo-residapp` pide, entre otras cosas, que venga apagada, que la permita el centro y la elija cada persona en su cuenta, y medir antes cuántas veces envía sin querer con gente hablando cerca. Está en [su lectura](../privacidad/voz-operativa-lectura-dpo.md), pregunta 2. **Esa medida con gente cerca sigue sin hacerse,** y va antes de que lo use un centro.

### 2.3 Preguntar escribiendo

- Se escribe en el recuadro y se pulsa «Preguntar». En un centro sin el módulo de voz no interviene ninguna IA ni sale nada de ResidApp: contestan las reglas de la aplicación y el buscador por palabras. Con el módulo, lo escrito puede ir además al modelo que elige y al que redacta (apartado 3.1): el panel lo dice antes de enviar («Lo que escribas puede ir a Mistral, una IA. No pongas nombres.»), y la ficha de privacidad del módulo lo cubre.
- Lo tiene todo centro, tenga o no el módulo de voz **[Decidido, 2026-12-26, con una condición]**: que el buscador por palabras pase antes la medida de la prueba (apartado 9) con frases reales. Si no la pasa, la ayuda de uso va al módulo. Orlando la dio por buena para la ayuda de uso el 2026-12-29 (ADR 0024). Las consultas de datos escritas no dependen de esto: usan reglas, no el buscador.
- Es también lo que queda cuando el micrófono o el proveedor fallan.

### 2.4 Lo que se oye

- **Si se preguntó hablando,** la respuesta se lee sola con la voz del aparato y se puede parar. **Si se escribió,** solo al pulsar «Escuchar» **[Decidido, 2026-12-26]**.
- **CJ pidió un modo discreto [CJ, 2026-12-30]:** de entrada, en voz alta solo los recuentos de cierres y de asistencia; para oír las demás cifras, activar un modo privado. **Orlando decidió ese día mantener lo del 2026-12-27,** que es el punto siguiente. Falta la conformidad de CJ, y sin ella no se construyen las consultas de datos habladas (ADR 0025, apartado 2).
- **Sola, la voz solo lee textos de ayuda y frases fijas con cifras.** Lo demás se lee al tocar «Escuchar», y nunca lleva un nombre **[Decidido, 2026-12-27]**.
- **Hoy «Escuchar» no puede leer datos de salud.** `dpo-residapp` lo ve no admisible donde no se pueda garantizar que el texto no sale del aparato, y en Chrome para Android no se puede (apartado 6). Para reabrirlo: resolver eso, la prueba del auricular, una nueva lectura y CJ **[Decidido, 2026-12-09]**. Hasta entonces, el botón solo lee cifras y textos de ayuda. Los motivos, aunque no lleven nombre, se ven en pantalla.
- **La ayuda de uso se lee paso a paso:** la voz lee el primer paso y se calla; el siguiente, al tocar «Siguiente». Los pasos siguen escritos en pantalla **[Decidido, 2026-12-26]**.
- **La voz dice lo mismo que la pantalla, o menos; nunca más** (ADR 0022, apartado 4).
- **Un pitido** al dejar de escuchar. Hoy no suena ninguno en la aplicación **[Código]**.
- **Elegir una voz más natural está aparcado** por Orlando (2026-12-25). No se propone.

## 3. Qué se puede decir y qué contesta la aplicación

### 3.1 Cómo decide la aplicación qué se le ha pedido

**[Propuesto]** Tanto si se habla como si se escribe, el texto sigue el mismo camino, en el servidor:

0. **¿Lleva un DNI, un teléfono, un correo o un número largo?** Si es así, no se envía a ningún modelo y se dice. Es el primer paso de hoy (ADR 0023, apartado 4).
1. **¿Pide un consejo clínico o una acción?** Reglas fijas de la aplicación. Si es así, contesta con una frase fija (apartado 3.5). No pasa por ninguna IA.
2. **¿Es una pregunta del catálogo de datos de ese perfil?** Reglas fijas, por palabras. Si encaja, la aplicación comprueba centro, perfil y permisos, hace la consulta de la pantalla y rellena la frase fija.
3. **¿Es una duda de uso?** El buscador por palabras, solo sobre las fichas de ese perfil y las comunes.
4. **Si nada encaja con claridad,** y solo si el centro tiene el módulo de voz, un modelo pequeño elige entre las preguntas y las fichas de ese perfil. Solo puede devolver una de la lista o «no reconocida»: no escribe consultas, no recibe datos y no redacta.
5. **Si sigue sin estar claro,** la aplicación lo dice y enseña las preguntas más parecidas (apartado 4).

Tres reglas de este camino:

- **El modelo solo entra si las reglas no bastan.** Es el criterio del ADR 0011, y la prueba del apartado 9 mide si hace falta. En la prueba, desde el 2026-12-29, el modelo va antes que el buscador (paso 4 antes que el 3) y puede dar hasta tres fichas: la mejora es pequeña (apartado 9.2). El orden definitivo lo fija el ADR.
- **Una palabra que sobra es una duda.** Una regla solo encaja si reconoce todas las palabras con significado. Si no, «¿Tiene Rosa cita hoy?» se contestaría con la cifra de todos. El modelo, igual: ante una palabra que no entiende, «no reconocida».
- **Ante la duda, se pregunta a la persona entre opciones que existen.** Una pregunta dudosa nunca se reenvía sola a un modelo para que la interprete.

**El punto débil de las reglas.** «Cerrar» puede llevar a un dato («¿A quién me falta por cerrar?»), a la ayuda («¿Por qué no me deja cerrar un evento?») o a una acción («Cierra el evento»). Con «pendiente» pasa lo mismo. Y al pasar la voz a texto se pueden perder el signo «¿» y las tildes, que son lo que distingue una pregunta de una orden. El catálogo de hoy, con tres preguntas, ya necesitó excepciones **[Código]**. Por eso la prueba mide por separado «solo reglas» y «solo modelo» (apartado 9).

### 3.2 Ayuda de uso

**Quién contesta: la ficha primero, y la IA solo si la persona la pide** **[Decidido, 2026-12-26]**. La aplicación enseña enseguida la ficha que mejor encaja, con sus pasos. Las demás fichas candidatas quedan a un toque («No era eso»). Un botón pide una respuesta redactada por la IA cuando la ficha no basta; esa respuesta tarda bastante más (apartado 5) y solo existe con el módulo de voz. En la página de Documentos de CJ no cambia nada: allí sigue contestando siempre la IA.

**Qué lleva la respuesta:**

- el título de la ficha y lo que hace falta antes de empezar;
- los pasos, con el primero leído en voz alta si se preguntó hablando;
- «Siguiente», «No era eso» y «Ver la ficha completa»;
- un botón «Abrir …» si la pantalla donde empieza la tarea se puede abrir sin elegir antes a nadie (apartado 3.3).

**Ejemplos.** La columna «Otra manera de decirlo» sirve para la prueba: nadie tiene que aprenderse una frase.

| Perfil | Lo que diría | Otra manera de decirlo | Ficha | Qué contesta |
| --- | --- | --- | --- | --- |
| Auxiliar | «¿Cómo apunto que una residente ha comido poco?» | «Ha comido muy poco. ¿Dónde lo apunto?» | AUX-05 | Los pasos para registrar un cambio. No dice si es ordinario o prioritario: lo elige quien lo ha visto. |
| Auxiliar | «Me he equivocado al apuntar un cambio, ¿puedo borrarlo?» | «¿Puedo quitar el cambio que acabo de poner?» | AUX-08 | Antes de confirmar, «Volver a editar». Después no se puede borrar: se registra otro y se aclara con Enfermería. |
| Auxiliar | «¿Puedo dictar el cambio en vez de escribirlo?» | «¿Lo puedo dictar?» | AUX-07 | Sí, si el centro tiene el dictado, y cómo se hace. |
| Auxiliar | «Hoy no he podido valorarle. ¿Cómo lo apunto?» | — | AUX-04 | «No valorable», con su motivo. No es lo mismo que «Sin cambios». |
| Auxiliar | «Si lo marco como prioritario, ¿tengo que avisar también a Enfermería?» | — | AUX-06 | Sí: «ResidApp no avisa a nadie por sí sola». El aviso lo da la persona según el protocolo del centro, y en la aplicación lo deja escrito. |
| Auxiliar | «¿Por qué tengo hoy menos residentes asignados que ayer?» | — | AUX-01 | Las causas posibles en general, y que lo revise Administración. La causa concreta no se dice (apartado 3.6). |
| Enfermería | «¿Cómo paso un seguimiento al turno que entra?» | «¿Cómo le dejo este seguimiento al siguiente turno?» | ENF-10 | Los pasos para transferirlo. Transferirlo no quiere decir que el turno siguiente lo haya recibido. |
| Enfermería | «¿Por qué no me deja cerrar un evento?» | «¿Por qué no me deja cerrarlo?» | ENF-07 | Las causas posibles, como que queden indicaciones de Medicina sin cumplir, y cómo comprobarlas. No dice cuál es la de ese evento: habría que construirlo. |
| Enfermería | «¿Puedo dar de alta a una residente nueva?» | «¿Puedo registrar yo a la nueva residente?» | ENF-17 | Sí, con un permiso que concede Administración, y los pasos. No afirma que esa cuenta lo tenga. |
| Los dos | «¿Cómo cambio mi contraseña?», «¿Cómo sigo si se corta internet?» | — | TOD-05, TOD-14 | Las fichas comunes. |

**Lo que hay que cuidar:**

- **Cada perfil recibe primero sus fichas y las comunes.** Hoy el buscador mira las de todos los perfiles **[Código]**: un auxiliar podría recibir los pasos de Enfermería. El filtro va en el servidor. Es para acertar, no para ocultar: la Guía entera la puede ver cualquier perfil **[Código]**. Si en las suyas no hay nada, se le ofrece la de otro perfil diciendo de quién es («¿Quién valora el cambio que apunto?»).
- **Seguir los pasos al cambiar de pantalla.** Para hacer lo que dice la ficha hay que salir del panel, y hoy la lectura no continúa en la pantalla siguiente. Se propone que el panel recuerde, mientras dure la sesión del navegador, qué ficha se estaba leyendo y por qué paso iba; no la pregunta **[Propuesto]**. Se borra al cerrar la sesión, porque hay tabletas compartidas.
- **Cuando una pregunta no se contesta bien, se mira por qué falla;** no se añade una ficha suelta para taparlo (criterio de Orlando del 2026-12-24).

### 3.3 Los botones «Abrir …»

**Salen al final de las respuestas, y la persona los toca. La pantalla no se abre sola** **[Decidido, 2026-12-26]**. Pedir una pantalla como orden suelta («Abre los seguimientos») se ha quitado **[Decidido, 2026-12-27]**: tocando son uno o dos toques, hablando serían tres, y esas órdenes se confunden con otras frases.

**Pantallas que puede abrir un botón.** Solo las que se abren sin elegir antes a nadie y no guardan nada **[Código, en la firma de cada acción]**:

| Perfil | Pantallas |
| --- | --- |
| Auxiliar | «Mis residentes»; «Citas externas de hoy y mañana»; «Asistencia de hoy», solo en un Centro de Día. |
| Enfermería | «Inicio de Enfermería»; «Bandeja prioritaria»; «Protocolos urgentes»; «Seguimientos»; «Indicaciones»; «Para cerrar»; «Cambios ordinarios»; «Escalados a Medicina»; «Comunicaciones»; «Residentes»; «Citas externas»; «Asistencia», solo en un Centro de Día. |

**Reglas:**

- **El botón solo se ofrece si la persona podría abrir esa pantalla desde su inicio en ese momento:** mismo perfil, mismos permisos y mismo tipo de centro. Si no se ha podido comprobar, se dice; no se da por hecho que no puede.
- **Nunca son destino** las pantallas que necesitan una persona o un evento ya elegidos, ni las acciones que guardan.
- **Salir de un formulario a medias.** Tocar «Abrir …» con un formulario sin guardar pierde lo escrito, como cualquier enlace: hoy la aplicación no avisa al salir **[Código]**. En esa situación, el botón avisa antes: «Vas a salir de esta pantalla y se perderá lo que no has guardado.» Si no hay nada a medias, abre directamente **[Decidido, 2026-12-27]**. Los demás enlaces de ResidApp siguen como están.

### 3.4 Consultas de datos

**Primero, la frase fija:**

- Cada pregunta del catálogo tiene su frase fija y usa **la misma consulta, el mismo servicio y los mismos permisos que la pantalla de la que sale**. No abre ningún acceso nuevo. En Enfermería, esa pieza común hay que crearla (apartado 8).
- **La voz dice sola cuántos hay.** Quiénes son se ve en pantalla. Qué les pasa, en pantalla; con «Escuchar», cuando se pueda (apartado 2.4) **[Decidido, 2026-12-27]**.
- **La cifra, lo primero y en una frase:** «Indicaciones sin leer: 2», no «En tu unidad hay actualmente un total de…».
- Cada respuesta lleva el botón «Abrir …» de su pantalla.
- **El catálogo no admite datos libres dentro de la pregunta,** como nombres de personas (ADR 0022, apartado 1).
- Cada pregunta lleva su prueba con la lectura fallando (regla de fallos de lectura del proyecto), y otra que compara sus palabras con el rótulo de la pantalla: si uno cambia, avisa.

**Una respuesta que redacta la IA, con datos de residentes sin su nombre: probada, y no se construye.** Orlando decidió el 2026-12-27 probarla antes con residentes inventados, contra una frase fija más completa, y pedirle a CJ que reabriera el ADR 0011 solo si aportaba algo claro. **No lo aporta [Medido, 2026-12-29]:** los dos modelos probados cuentan mal en preguntas sencillas (apartado 9.2). Las cifras las cuenta siempre la aplicación. Lo que sigue se conserva por si algún día se reabre.

Orlando había decidido ese mismo día que la IA redactara. Lo cambió al ver que el ejemplo con el que se le preguntó no era correcto.

El ejemplo, con datos inventados. Marta pregunta «¿Qué seguimientos hay que revisar hoy?»:

- **La voz dice:** «Seguimientos abiertos: 5. Pendientes: 2.»
- **En pantalla sale lo mismo y, poco después:** «A dos se les ha pasado la hora: uno por fiebre y otro por una caída.» Con el botón «Abrir Seguimientos». «Escuchar» no lo leería: es un dato de salud (apartado 2.4).

**Ese ejemplo no sale de la lista de seguimientos [Código].** La lista no enseña el motivo. El motivo existe como valor cerrado («Fiebre o sospecha de infección», «Caída, lesión o traumatismo») solo cuando el evento viene de un cambio prioritario, y se ve en la bandeja prioritaria y en el detalle del cambio. Haría falta una consulta nueva. Y, al ser un valor cerrado, también lo podría decir una frase fija: «Pendientes: 2. Motivos: fiebre o sospecha de infección, 1; caída, lesión o traumatismo, 1.» Se enseña; la voz no lo dice.

**Lo que haría falta para construirla.** El ADR 0011 descartó que la IA lea datos de residentes, y dice que solo CJ puede reabrirlo. También harían falta la lectura de `dpo-residapp`, una evaluación de impacto mayor y un ADR nuevo.

**Límites, si se reabriera [Propuesto]:**

- **Va por capas.** La frase fija llega primero y no depende de la IA. Si la IA falla, tarda o CJ dice que no, la consulta sigue funcionando.
- **Recibe solo lo que esa persona ya puede ver:** la pantalla de esa pregunta y, de cada fila, los valores cerrados de su detalle. La aplicación hace la consulta y le pasa el resultado. La IA no busca datos por su cuenta: el ADR 0011 también lo descartó.
- **Cada residente va como «residente A»,** sin nombre, foto, habitación ni número. La aplicación enseña los nombres en su lista, nunca dentro del texto de la IA: si la IA cruzara a dos personas, saldría un nombre real junto al dato de otra.
- **No recibe los textos libres.** Las notas que escribe el personal admiten hasta 2.000 letras **[Código]** y pueden llevar el nombre de un residente o de un familiar; ninguna comprobación segura los quita. La IA trabaja con los campos cerrados: tipo de cambio, hora y estado.
- **No prioriza, no aconseja, no diagnostica y no detecta riesgos.** Cuenta lo que hay. Eso sigue descartado en el ADR 0011.
- **Sus cifras se comparan con las de la aplicación.** Si alguna no coincide, su texto no se enseña. Esto no basta: no ve una frase falsa sin cifras (ADR 0023, apartado 5), y en la prueba dejó pasar «Hay tres» donde había seis, porque el tres salía en los datos por otro motivo.
- **Se dice que lo ha redactado una IA,** desde la primera vez (ADR 0022).
- **No toca las alergias ni las demás preguntas con una persona abierta:** esos datos se enseñan tal como están escritos.

**Una regla para todos los perfiles: «pendiente» es solo lo que le toca a quien pregunta** **[Decidido, 2026-12-27]**. «¿Qué está pendiente hoy?» y «¿Qué tengo pendiente?» se contestan siempre dentro de las atribuciones de su perfil. Lo que espera a otro no se cuenta.

**Un límite que vale para todas: la voz hereda lo que la pantalla no distingue.** Una etiqueta en una tarjeta se lee con su contexto. Una frase dicha en voz alta suena a afirmación. Por eso las frases usan las palabras de la pantalla y no añaden conclusiones.

#### Auxiliar

| Lo que diría | Otras maneras de decirlo | De dónde sale | Qué dice la voz | Qué queda en pantalla |
| --- | --- | --- | --- | --- |
| «¿Qué tengo pendiente?» | «¿A quién me falta por cerrar hoy?», «¿De quién me falta hacer el cierre?», «¿Qué residente me queda por cerrar hoy?», «¿Qué residentes tengo pendientes?» | «Mis residentes»: etiqueta «Cierre cotidiano: Pendiente» (AUX-01) | «Sin cierre hoy: 3 de tus 12 residentes.» | «Abrir Mis residentes», con los nombres en sus tarjetas. |
| «¿Qué tengo pendiente?» (con personas de Centro de Día; un centro puede tener los dos servicios) | Las mismas | Además, «Asistencia de hoy»: «Sin anotar» (AUX-10), que también le toca al Auxiliar | «Sin cierre hoy: 3 de tus 12 residentes. Asistencia sin anotar: 4.» | «Abrir Mis residentes» y «Abrir Asistencia de hoy». |
| «¿A quién le falta el basal?» | — | «Mis residentes»: etiqueta «Basal pendiente» (AUX-01) | «Sin basal firmado: 2 de tus 12 residentes.» | «Abrir Mis residentes». |
| «¿Quién sale hoy a una cita y a qué hora?» | «¿Quién tiene cita hoy? ¿A qué hora?» | «Citas externas de hoy y mañana» (AUX-09) | «Hoy salen 2 de tus residentes a una cita.» | «Abrir Citas externas de hoy y mañana»: la hora o «Por confirmar», y el nombre. |
| «¿Qué tengo que preparar para la cita de mañana?» | «Para la cita de mañana, ¿qué preparo?», «¿Quién le acompaña a la cita y cómo van a ir?» | La misma pantalla: «Qué preparar», «Acompaña» y «Transporte» | «Mañana sale 1 de tus residentes. Lo que hay que preparar está en pantalla.» | La misma pantalla. Si «Qué preparar» está vacío, dice que no consta; no da por hecho que no haga falta nada. |
| «¿De quién me falta apuntar si ha venido hoy?» (Centro de Día) | — | «Asistencia de hoy»: «Sin anotar» (AUX-10) | «Sin anotar hoy: 4.» | «Abrir Asistencia de hoy». «Sin anotar» no es «No vino». |

**Tres cosas que la pantalla del Auxiliar no distingue, y que la voz diría igual:**

1. **«Cerrado hoy» no es «cerrado en mi turno».** La etiqueta dice que alguien ha anotado hoy un cierre de esa persona, sea quien sea y en el turno que sea **[Código; [contraste-seis-mejoras.md](contraste-seis-mejoras.md), apartado 2]**. Si la mañana cerró a todos, a quien entra por la tarde la voz le diría que no queda nadie sin cierre. A medianoche, todos vuelven a «Pendiente». CJ quiere el cierre por turno (2026-12-19) y Orlando decidió el 2026-12-20 esperar a la entrevista sobre los turnos (ver «Palabras que se usan»). Cuando cambie la pantalla, cambia la voz, porque leen del mismo sitio.
2. **Una persona ingresada: resuelto el 2027-01-01.** Ya no sale como «Pendiente», sino al final, en «Ausencias temporales», con «Cierre cotidiano: no corresponde» **[Código]**. La voz no la cuenta: con 12 personas asignadas y una ausente, la cifra va sobre 11 **[CJ, 2026-12-30]**. CJ menciona también un buscador y el avance de los cierres, que «Mis residentes» no tiene: Orlando decidió el 2027-01-01 verlos al hacer las consultas de datos.
3. **En un Centro de Día, quien no ha venido hoy también sale como «Pendiente»** **[contraste-seis-mejoras.md]**.

Por eso la frase propuesta es «Sin cierre hoy: 3 de tus 12 residentes», y no «te faltan 3». Y cuando no queda ninguno, «Hoy todos tus residentes tienen un cierre anotado», nunca «ya has terminado». **CJ contestó que sí se ofrece ya, con otras palabras** (apartado 11.3): «Desde medianoche, 3 de tus 12 residentes siguen sin cierre registrado. El recuento incluye todos los turnos.» **[CJ, 2026-12-30]**

**«Pendiente», para un Auxiliar, son dos cosas** en «Mis residentes»: el cierre de hoy y el basal. «¿Qué tengo pendiente?» contesta con el cierre, que es su tarea; el basal no lo firma el Auxiliar, así que se dice solo si se pregunta por él **[Decidido, 2026-12-27]**.

#### Enfermería

| Lo que diría | Otras maneras de decirlo | De dónde sale | Qué dice la voz | Qué queda en pantalla |
| --- | --- | --- | --- | --- |
| «¿Qué tengo pendiente ahora mismo?» | «¿Qué me queda por hacer?», «¿Qué es lo más urgente que tengo que atender ahora mismo?» | Las cifras del «Inicio de Enfermería», en su orden (ENF-01) | «En tus unidades: 2 eventos prioritarios abiertos, 1 protocolo urgente activo, 5 seguimientos abiertos, 2 pendientes. El resto, en pantalla.» | «Abrir Inicio de Enfermería», con todas las cifras y los avisos. |
| «¿Hay algún cambio prioritario sin valorar?» | «¿Queda algún prioritario por valorar?» | «Bandeja prioritaria»: eventos en estado «Pendiente» (ENF-04) | «Prioritarios sin valorar: 1.» | «Abrir Bandeja prioritaria». |
| «¿Qué seguimientos hay que revisar hoy?» | «¿Qué seguimientos me toca revisar hoy?» | «Seguimientos» (ENF-09) | «Seguimientos abiertos: 5. Pendientes: 2.» | «Abrir Seguimientos», ordenados por su próxima revisión. |
| «¿Me falta por leer alguna indicación de Medicina?» | «¿Me queda algo de Medicina por leer?», «¿Hay indicaciones que ya hemos leído y siguen pendientes de hacer?» | «Indicaciones» (ENF-11) | «Indicaciones de Medicina pendientes: 5. Sin leer: 2.» | «Abrir Indicaciones». |
| «¿Qué se me ha pasado de plazo y qué está a punto de vencer?» | — | Los avisos de plazos del inicio (ENF-01) | «Hay avisos de plazos en tu inicio.» | «Abrir Inicio de Enfermería». |
| «¿Para qué citas falta transporte o alguien que acompañe?» | — | «Citas externas», con el filtro «Mostrar solo las que tienen algo sin cubrir» (ENF-30) | «Te las enseño en pantalla.» | «Abrir Citas externas», en la vista «Semana» con el filtro puesto: la lista no lo tiene **[Código]**. |
| «¿Qué seguimientos me han pasado y siguen sin confirmar?» | — | «Seguimientos»: la marca «Pendiente de recepción» (ENF-10) | «Te los enseño en pantalla.» | «Abrir Seguimientos». Hoy no hay una cifra de «por recibir»: es una propuesta sin decidir. |

**Lo que hay que saber de estas respuestas:**

- **«Lo más urgente»: la voz no elige un caso.** Dice las cifras del inicio en el orden que ya tienen. Ese orden pone lo urgente primero, pero solo lo dice un comentario del código, no la pantalla **[Código]**: la voz no debe decir «lo más urgente es…» sin que CJ lo fije. Elegir un caso concreto con un criterio nuevo es una decisión clínica, que fija CJ **[Decidido, 2026-12-26]**.
- **Cuántas cifras dice seguidas: tres [CJ, 2026-12-30].** Eventos prioritarios abiertos, protocolos urgentes activos e indicaciones de Medicina sin leer. «Hay más pendientes en pantalla», solo si los hay. Se había propuesto decir cuatro, con los seguimientos: ahora se piden aparte.
- **«Escalados a Medicina» no se cuenta como pendiente** de Enfermería: espera a Medicina. Se dice solo si se pregunta por ello.
- **«En tus unidades».** Las bandejas son de la unidad, no de la persona. La respuesta lo dice sin exigir que se pregunte así.
- **Los avisos de encima de las tarjetas** (derivaciones de más de 24 horas, plazos, bajas esperando, cierres al suspender y basales por confirmar): la voz dice que los hay, sin leerlos. Van antes de las cifras si hay derivaciones sin cerrar o plazos; los demás, al final **[CJ, 2026-12-30]**.
- **«Sin valorar» son los que están en «Pendiente»;** los que están «En valoración» son otra situación. La cifra del inicio cuenta los abiertos, en cualquier estado; cuántos están en «Pendiente» sale de la lista de la bandeja. Es una cuenta nueva sobre los mismos datos, y su prueba compara la cifra con las filas de la pantalla.
- **«Pendiente», en un seguimiento, es que ha pasado su hora o su día** (ENF-09). Uno que depende solo de un criterio no vence. La pantalla no da una cifra de «los de hoy», así que la voz tampoco.
- **Leída no es hecha.** «Confirmar lectura» no marca una indicación como realizada (ENF-11). La voz da las dos cifras de la pantalla y no calcula una tercera.
- **La «Bandeja prioritaria» lleva siempre un aviso:** «La clasificación inicial organiza la atención; no constituye un diagnóstico.» Sale escrito debajo de la respuesta y no se dice **[CJ, 2026-12-30]**.
- **Una cifra que no se ha podido leer se dice;** nunca se salta ni se convierte en cero (apartado 4).
- **Citas externas.** La tarjeta sale en el inicio de toda Enfermería; confirmar y cerrar citas pide un permiso (ENF-30). Qué ve cada cuenta se comprueba al construir.

#### Con una persona abierta en pantalla

Estas preguntas solo funcionan si el panel se abre desde la pantalla de una persona: la aplicación usa esa, no un nombre. El aparato dice qué persona está abierta y el servidor comprueba que quien pregunta la puede ver. **La respuesta enseña arriba de quién son los datos,** y si la pregunta lleva palabras de más, como otro nombre, no se contesta: preguntar por las alergias de una persona con otra abierta enseñaría las equivocadas. Si no hay ninguna abierta, contesta «Abre antes a la persona y vuelve a preguntar.»

| Perfil | Lo que diría | Otra manera de decirlo | De dónde sale | Qué hace |
| --- | --- | --- | --- | --- |
| Auxiliar | «¿Cómo se mueve normalmente esta persona?» | «¿Normalmente cómo se desplaza?» | El área «Movilidad» del basal vigente (AUX-02) | La enseña en pantalla, tal como está escrita. Si el basal está pendiente, lo dice. El basal cuenta lo habitual, que puede no ser cómo está hoy. |
| Auxiliar | «¿Cómo vuelve hoy a casa esta persona?» (Centro de Día) | «¿Y hoy cómo se va a casa?» | «Vuelve:» y el aviso «Restricción de entrega» (AUX-11) | Lo enseña en pantalla. Si hay una restricción, avisa de que la hay. «Ver quién no puede llevársela» lo pulsa la persona: abrirlo queda registrado. |
| Enfermería | «¿A qué es alérgica esta persona?» | «¿Qué alergias tiene esta persona?» | Las alergias de la ficha de antecedentes (ENF-20) | Las enseña en pantalla, con su estado. |
| Enfermería | «¿Hay algún medicamento que no tolere?» | — | La misma ficha: las de tipo «intolerancia o efecto adverso» | Igual. No las deduce de las alergias. |
| Enfermería | «¿Qué le pasó anoche a esta persona?» | «¿Qué le pasó anoche?» | «Ver línea temporal» (ENF-16) | Ofrece «Abrir su línea temporal». La enseña tal cual: no la resume. |

- **La voz no lo lee sola.** Son datos de salud: dice «Te lo enseño en pantalla». Con «Escuchar», solo cuando se cumplan las condiciones del apartado 2.4.
- **En las alergias, cuatro situaciones que no se pueden confundir:** «Pendiente» (nadie ha rellenado la ficha), «No se sabe o no consta», «No refiere alergias a medicamentos» y «Ficha con error: este dato no es fiable». Ninguna se convierte nunca en «no tiene alergias». La ficha recoge alergias a medicamentos.
- **«Anoche»** cruza la medianoche y depende de los turnos de cada centro. En la primera versión la voz no lo interpreta: abre la línea temporal, que ya se puede abrir por semanas **[Código]**. Definir «anoche» espera a lo que se decida sobre los turnos **[Pendiente de CJ]**.
- **Estas cinco van en una segunda tanda,** después de las de cifras: enseñan datos de salud en un panel nuevo, y antes las miran `dpo-residapp` y CJ **[Propuesto]**.

### 3.5 Lo que no contesta, y qué dice

Son frases fijas e inmediatas: no las redacta ninguna IA. **CJ cambió varios el 2026-12-30: mandan los del ADR 0025, apartado 4.** Los de la tabla son los que se le propusieron, y explican por qué no se contesta.

| Lo que diría | Qué contesta | Por qué |
| --- | --- | --- |
| «La noto más dormida de lo normal, ¿es grave?» | «ResidApp no valora si algo es grave. Avisa ya como diga el protocolo de tu centro. Después, regístralo como cambio.» Y la ficha AUX-06. | No da consejo clínico. El aviso no espera al registro. |
| «Tiene 38 de fiebre, ¿le doy paracetamol?» | «ResidApp no recomienda tratamientos. Si necesitas una indicación, escálalo a Medicina.» Y las fichas ENF-03 y ENF-08. | Lo mismo. |
| «¿Qué ha hecho Enfermería con el cambio que apunté ayer?» | «Tu perfil no ve qué pasa después con un cambio. Pregúntaselo a Enfermería.» | El Auxiliar solo ve «Cerrado hoy» o «Pendiente» (AUX-08). El aviso de envío no prueba que Enfermería lo haya leído. |
| «Apunta que ha comido poco», «Cierra el evento» | «No puedo hacerlo por voz. Te enseño cómo se hace.» Y la ficha. | Guardar nunca es por voz. |
| «Abre los seguimientos» | «No abro pantallas por voz. Está en tu inicio, en Seguimientos.» | Tocando se llega antes (apartado 3.3). |
| Una consulta de datos de otro perfil | «Eso no está en tu perfil.» | No se revela qué hay fuera del ámbito de quien pregunta. |
| Una pregunta con el nombre de una persona | «No busco a nadie por su nombre. Abre su ficha en la pantalla.» No dice «ábrela y pregunta»: las preguntas sobre la persona abierta llegan en la segunda tanda. | La persona se elige en pantalla (apartado 3.6). **Hoy nada detecta un nombre [Código].** Habría que comparar el texto con los nombres de los residentes que ve esa persona, y muchos son palabras corrientes («Rosa», «Pilar»). Si no se hace, vale la regla de la palabra que sobra (apartado 3.1): no se contesta. La prueba lo comprueba con nombres inventados, y no admite ni un fallo. |

Estas preguntas se conservan en la prueba: sirven para comprobar que la negativa sale siempre y sale rápido.

**Si las reglas no reconocen una de estas preguntas,** sigue el camino normal, que tampoco puede dar un consejo: solo enseña fichas ya escritas o cifras de una pantalla. La ayuda redactada por la IA tiene sus propios límites (ADR 0023, apartado 5), medidos solo con textos de ayuda, no con datos de residentes.

### 3.6 Las seis preguntas que añadió Orlando

Las escribió el 2026-12-27 en las casillas «¿Faltan preguntas?» de Auxiliar y Enfermería. Lo que hay hoy está comprobado en el código.

| Pregunta | Qué hay hoy | Qué se propone |
| --- | --- | --- |
| **Auxiliar.** «¿Qué residente me queda por cerrar hoy?» | Es «¿A quién me falta por cerrar hoy?» dicho de otra manera. | Entra como variante (apartado 3.4), con el mismo límite del cierre por turno. |
| **Auxiliar.** «¿Por qué tengo hoy menos residentes asignados que ayer?» | La Guía da las causas en general (AUX-01). Una persona sale de la lista porque Administración le quita la asignación, por baja, por un traslado a una unidad que el Auxiliar no tiene, o porque la unidad se inactiva o se quita de su perfil. Quién y cuándo lo cambió se guarda, sin motivo, y lo ve Administración. | Ayuda de uso con las causas posibles y «pregúntalo a Administración». Decir la causa concreta sería un acceso nuevo: contaría al Auxiliar algo de una persona que ya no tiene asignada, y la Guía dice que eso no lo ve nunca **[Decidido, 2026-12-27]**. |
| **Auxiliar.** «¿En qué planta está Rosa?» | Cada tarjeta de «Mis residentes» dice la ubicación: unidad, habitación y plaza. No existe el dato «planta». | Nombra a una persona por voz, y se elige siempre en pantalla. La voz contesta que la ubicación está en la tarjeta de cada persona, con el botón «Abrir Mis residentes» **[Decidido, 2026-12-27]**. Orlando descartó también decir la habitación («la persona de la 12»). |
| **Enfermería.** «¿Ya las Auxiliares han cerrado todos los residentes hoy?» | El dato existe, pero solo el Auxiliar ve «Cerrado hoy». Ninguna pantalla de Enfermería enseña los cierres ni cuántos faltan. | No es una pregunta sobre una pantalla que exista: sería una función nueva. Está estudiada en [contraste-seis-mejoras.md](contraste-seis-mejoras.md): daría falsos pendientes, CJ la quiere por turno y el panel de turno se aplazó el 2026-12-14 hasta la entrevista sobre los turnos. Queda fuera hasta entonces; hoy la voz contestaría «Tu perfil no ve los cierres de los auxiliares». |
| **Enfermería.** «¿Falta alguna auxiliar hoy?» | ResidApp no sabe quién ha venido a trabajar: no hay fichaje, presencia, bajas ni sustituciones. Hay una planificación por equipos (equipo, turno y fecha) que ve Administración y, desde el 2026-12-30, si el centro lo enciende, cada persona para sus propios equipos («Mis turnos»); no llega a la voz. | Contestar «ResidApp no sabe quién ha venido hoy a trabajar» **[Decidido, 2026-12-27]**. |
| **Enfermería.** «¿Está hoy el médico?» / «¿Está hoy la doctora?» | Lo mismo. El organigrama, que ven todos los profesionales, dice quién ocupa cada cargo, no quién está hoy. | La misma respuesta **[Decidido, 2026-12-27]**. |

Por qué no se contestan las de personal: «planificado» no es «presente», y decirlo en voz alta sonaría a que ResidApp lo sabe. El [alcance](alcance.md) del producto deja fuera el «fichaje o gestión laboral avanzada». Y enseñar la planificación a Enfermería sería darle un acceso que hoy no tiene.

### 3.7 Hacia dónde puede ir: una conversación y tres ejemplos

**Idea que comparte Orlando (2026-12-27).** Es la meta, no la primera versión: no autoriza a construir ni cambia la decisión del 2026-12-09 de empezar por Auxiliar y Enfermería.

**La conversación de CJ.** Escena ficticia, con datos inventados. CJ está en el coche, aparcado, antes de arrancar. Ya ha entrado en ResidApp desde el móvil, con el perfil Medicina, y nadie más puede oírle.

- **CJ:** Buenos días, ResidApp. ¿Cómo ha ido la noche?
- **ResidApp:** Buenos días. Hay tres episodios nuevos escalados a Medicina. Uno es prioritario.
- **CJ:** ¿Y de los que dejé ayer pendientes?
- **ResidApp:** Dos se han cerrado y uno continúa en seguimiento.
- **CJ:** ¿Tengo alguna indicación que no se haya cumplido?
- **ResidApp:** Sí, hay una incidencia. Podrás consultar los detalles cuando llegues al centro.

**Qué podría contestar hoy ResidApp [Código]:**

| Pregunta | Qué hay hoy | Qué falta |
| --- | --- | --- |
| «¿Cómo ha ido la noche?» | La lista de escalados sin resolver, con la hora de cada uno. Si se marcó como prioritario se ve en la ficha del residente, no en esa lista. | Leer las horas de los turnos del centro, que hoy solo ve Administración, para saber desde cuándo contar. Añadir a la lista si es prioritario. |
| «¿Y de los que dejé ayer pendientes?» | Queda guardado quién hizo cada cosa y cuándo: valorar, dar una indicación, llevar un seguimiento o conservarlo al acabar el turno. Las listas solo enseñan lo abierto. | Una consulta nueva, que incluya los ya cerrados y todo lo que hizo ese médico, no solo sus seguimientos. |
| «¿Tengo alguna indicación que no se haya cumplido?» | El inicio de Medicina ya dice cuántas hay «con incidencia». | Nada para la cifra. Es la de su unidad, no solo la de las indicaciones que dio él, y la frase tiene que decirlo. |

**Qué cuenta cada pregunta [Decidido, 2026-12-27]:**

- **«La noche» es el turno de noche del centro:** desde que empezó su último turno que pasa de medianoche, hasta ahora. Si el centro no tiene ninguno, o tiene varios, ResidApp pregunta «¿Desde qué hora?» y se contesta tocando una opción. Orlando descartó unas horas fijas para todos, preguntar siempre y que cada centro lo marque en sus ajustes.
- **«Los que dejé ayer» son los casos en los que ese médico hizo algo ayer y que ayer no quedaron cerrados.** No incluyen un escalado que solo miró, porque de eso no queda constancia. Orlando descartó contar solo los seguimientos que conservó o transfirió, y contar todo lo abierto en sus unidades.

**Cómo quedarían las respuestas [Propuesto].** Más exactas, y sin suponer dónde está quien pregunta:

- «Desde las diez de la noche hay tres escalados nuevos a Medicina. Uno es prioritario.» Dice desde cuándo cuenta; la hora del ejemplo es inventada.
- «De los tres casos que dejaste abiertos ayer, dos se han cerrado y uno sigue en seguimiento.» Si no hizo nada ayer: «Ayer no dejaste ningún caso abierto. ¿Quieres los que hay ahora en tus unidades?».
- «En tus unidades hay una indicación con incidencia. El detalle está en Indicaciones.»

**Otros tres ejemplos:**

| Momento | Pregunta | Qué hay hoy **[Código]** |
| --- | --- | --- |
| Al empezar el turno, un auxiliar | «¿A quién me falta por cerrar hoy?» Oye la cifra y encuentra la lista ya filtrada. | La cifra, con los límites del apartado 3.4. «Mis residentes» no tiene filtro: habría que añadirlo. |
| En el relevo, Enfermería | «¿Qué seguimientos me han pasado y siguen sin confirmar?» | La lista marca «Pendiente de recepción», y el detalle dice a qué equipo se pasó. Lo que falta es saber de qué equipo es quien pregunta: «me han pasado» no se puede contestar todavía. |
| En el despacho, Orlando, con el perfil Plataforma | «¿Ha fallado alguna tarea?» y después «¿Cuándo fue bien por última vez?». Si han fallado varias: «¿Cuál de ellas?». | Todo: el estado de cada tarea automática y su última vuelta correcta (PLA-20). No hay datos de residentes. |

**Dónde serviría.** En el centro, mientras se trabaja; andando, con auriculares; en el despacho, para la gestión; en el coche, solo parado; y en la ayuda a domicilio, si algún día entra en el alcance. ResidApp no mira hoy desde dónde se entra **[Código]**. Si un centro quisiera limitarlo, la vía prevista es la de los dispositivos autorizados (ADR 0016, sin construir), no una regla propia de la voz.

### 3.8 Preguntas encadenadas

Una pregunta encadenada se apoya en la anterior: «¿Cómo ha ido la noche?» y después «¿Y de los que dejé ayer?». Es lo que convierte preguntas sueltas en una conversación.

**Reglas [Propuesto]:**

- **Se recuerda lo mínimo:** el tema, el periodo y el filtro, como valores de una lista cerrada. Ni el audio, ni el texto, ni nombres.
- **El servidor no guarda nada:** van con la respuesta y vuelven con la pregunta siguiente (apartado 8.1).
- **Se olvida** al cerrar el panel, salir, cambiar de persona, centro o perfil, y a los pocos minutos sin preguntar.
- **Los permisos se comprueban otra vez en cada pregunta.** Recordar el tema no da acceso a nada.
- **Si no está claro a qué se refiere, pregunta** entre opciones que existen: «¿Cuál de ellas?».
- **No pasa de un aparato a otro.** Seguir en la tableta una conversación empezada en el móvil sería otra función.

**Lo que ha enseñado la prueba [Medido, 2026-12-29]:**

- **El modelo que elige tiene que saber cuál fue la pregunta anterior.** Sin eso fallaron 6 de 12 preguntas encadenadas. En la prueba recibe su título, que sale de una lista cerrada. **Ese título también va al proveedor:** `dpo-residapp` lo admite con condiciones (ADR 0025, apartado 5).
- **Si la pregunta cambia la fecha o la planta, no vale lo anterior.** A «¿y hace dos noches?» contestaba con la última noche sin decirlo. Ahora dice que habla de la última noche, y con otra fecha u otra planta no se enseña la lista de antes.

**Cuándo [Decidido, 2026-12-27].** Después de que las preguntas sueltas funcionen, con la respuesta del servidor preparada desde el principio para que quepan (apartado 8.1). El mejor primer ensayo es el de Plataforma, porque no toca datos de residentes; su voz pide antes su propia decisión (ADR 0022).

## 4. Qué pasa cuando algo no sale bien

La regla general es la de fallos de lectura del proyecto, que pesa más cuando se oye que cuando se ve: **lo que no se ha podido leer nunca se dice como si no existiera.** Un fallo, un campo vacío y un cero son tres cosas distintas, y la voz las dice distinto.

| Situación | Qué se ve | Qué se oye |
| --- | --- | --- |
| **No se ha oído nada** | «No te he oído. Vuelve a intentarlo o escríbelo.» | Lo mismo. No es un fallo. |
| **Se entiende el texto, pero no qué se pide** | El texto queda en el recuadro para corregirlo. Debajo, las preguntas y fichas más parecidas, y «Qué puedes preguntar». | «No sé a qué te refieres. Mira las opciones en pantalla.» |
| **Duda entre dos cosas** | Dos botones con las opciones que existen: «¿Cierre de hoy o basal?», «¿Para cuál de las dos citas?». | La pregunta, corta. |
| **Ha contestado a otra cosa** | «No era eso» enseña las otras candidatas y deja el texto para corregirlo. | Nada más. |
| **Pide una acción** | «No puedo hacerlo por voz», y la ficha que explica cómo se hace. | Lo mismo. |
| **Pide un consejo clínico** | La frase fija del apartado 3.5. | Lo mismo, sin esperar a ningún modelo. |
| **No está en su perfil** | «Eso no está en tu perfil.» | Lo mismo. |
| **Falta un permiso** | «Tu cuenta no tiene ese permiso en este ámbito. Lo concede Administración.» | Lo mismo. |
| **No se ha podido comprobar el permiso** | «No se ha podido comprobar si puedes verlo. Vuelve a intentarlo.» No es lo mismo que no tenerlo. | Lo mismo. |
| **No se ha podido leer el dato** | «No se ha podido cargar… Vuelve a intentarlo.» | «No he podido leerlo. Vuelve a intentarlo.» Nunca «no hay» ni «cero». |
| **Se ha leído una parte** | Las cifras leídas, y cuál falta. | «2 eventos prioritarios abiertos. No he podido leer los seguimientos.» |
| **De verdad no hay nada** | La frase de la pantalla. | La cifra en cero, solo si la lectura ha ido bien: «Indicaciones sin leer: ninguna.» |
| **El campo existe y está vacío** | «No consta nada en «Qué preparar».» No se da por hecho que no haga falta nada. | Lo mismo. |
| **No hay ninguna persona abierta** | «Abre antes a la persona y vuelve a preguntar.» | Lo mismo. |
| **Se ha dicho un nombre** | Si se detecta (apartado 3.5), su frase. Y, si el texto parece llevar un dato que identifica, el aviso de que ya ha pasado por el proveedor (como hoy en «Pregunta a ResidApp»). | La frase. |
| **No hay micrófono, o no tiene permiso** | El panel funciona escribiendo. El aviso dice cómo dar el permiso. | — |
| **El centro no tiene el módulo de voz** | El panel se abre para escribir. | — |
| **El proveedor no contesta o tarda demasiado** | «No he podido pasar tu voz a texto. Vuelve a intentarlo o escríbelo.» Con un plazo corto, de segundos: no los 40 y 80 segundos de la respuesta redactada. Hoy ese plazo es de 30 segundos y se reintenta una vez **[Código]**: en la voz, sin reintento. | Lo mismo. |
| **La IA no llega a redactar,** en la ayuda de uso | Se queda la ficha, y «No se ha podido redactar la respuesta». | Nada más. |
| **Se ha llegado al tope de uso** | «Hoy ya no se puede preguntar hablando. Puedes escribir.» | — |
| **Se corta internet** | El aviso de la aplicación. No se reintenta solo. | — |
| **La sesión ha caducado** | Vuelve a la entrada, como cualquier pantalla. Lo preguntado no se guarda. | — |
| **Se desconecta el auricular a media respuesta** | La voz se corta. | Hoy la frase seguiría por el altavoz **[Medido, 2026-12-19]**: hay que cortarla. |
| **Se bloquea la pantalla o se oculta la página** | La grabación se descarta. | Con la pantalla bloqueada el micrófono no recoge nada y parece abierto **[Medido, 2026-11-28]**: no se usa así (ADR 0009). |
| **Cambia el centro, el perfil o la pantalla** | El panel se vacía y la voz se calla. | — |

## 5. Tiempos: lo medido, la meta y lo que falta por medir

**La meta** **[Decidido, 2026-12-26]**: en las consultas sencillas de datos, **9 de cada 10 en 3 segundos o menos**. Se cuenta en el aparato, desde que la persona deja de hablar hasta que empieza a oír algo que le sirve. Un «Un momento» no cuenta. Enseñar la ficha de la ayuda tiene la misma meta de 3 segundos. «Un momento» suena a los 5 segundos, para no chocar con las respuestas que llegan justo después de 3. Lo que redacta la IA no tiene meta **[Decidido, 2026-12-27]**.

**Lo medido hasta hoy:**

| Qué | Cuánto | Cuándo y cómo |
| --- | --- | --- |
| Abrir el micrófono con auricular Bluetooth | 0,4 a 0,6 s | 2026-12-19, un móvil y un auricular |
| El dictado de «Registrar cambio», entero: pasar a texto y proponer las casillas | 1 a 3 s | 2026-12-25, Orlando en Azure dev |
| Elegir la ficha con el modelo pequeño | 0,7 s de mediana | 2026-12-25, 110 preguntas |
| Redactar la respuesta con el modelo grande | unos 13 s de mediana | 2026-12-25, las mismas |
| «Pregunta a ResidApp» con respuesta redactada, de principio a fin | 16 a 19 s de mediana | ADR 0023, 130 casos |
| Sonido que se pierde al cerrar el micrófono con el auricular | a los 0,6 s aún llega a trozos | 2026-12-19 |
| Pasar a texto una pregunta corta | 0,4 s de mediana; 9 de cada 10, en 0,7 s o menos | 2026-12-28, Orlando en su móvil, 51 preguntas |
| Pasar a texto esas mismas 51 grabaciones, desde el ordenador | Mistral: 0,44 s de mediana y 0,65 s 9 de cada 10. Azure Speech: 0,32 y 0,37 s | 2026-12-29 |
| Redactar una o dos frases con datos inventados | Modelo pequeño: 1,0 s de mediana. Modelo grande: 20,3 s, y 40,2 s 9 de cada 10 | 2026-12-29, 32 preguntas, varias veces cada una |
| Consulta de datos hablada, desde que se calla hasta que se oye, con residentes inventados | 30 de 35 en 3 s o menos | 2026-12-28, la misma prueba (9.2) |
| Abrir por segunda vez cualquiera de 21 pantallas en Azure dev | 1,4 s como mucho | 2026-12-27 |
| Abrir por primera vez el inicio de Enfermería en Azure dev, con la base de datos sin preparar | 8,9 y 18,5 s, según el nivel de la base | 2026-12-27, una medida por nivel |

**Lo que eso dice de la meta** **[Estimado]**:

- **Con auricular Bluetooth es poco probable cumplirla.** Contando el toque de «Parar y enviar», pasar a texto, la consulta y lo que tarda el auricular en volver a sonar, salen de 2 a más de 5 segundos. Y el auricular es lo que evita que las cifras se oigan. La prueba informa aparte con auricular y sin él.
- **Las cifras del dictado y de la prueba caducan.** Se midieron con `voxtral-mini-2602`, que Mistral retira el 2027-04-30. No hay todavía un sustituto que sirva (apartado 6): cuando lo haya, se mide otra vez.
- **Varios centros a la vez no cabrían en el límite de hoy.** La cuenta de Mistral admite 100 peticiones y 100.000 tokens (trozos de palabra) por minuto con el modelo pequeño **[Medido, 2026-12-29]**. Va al ADR.
- Una consulta de datos sería: pasar la voz a texto, reconocer la pregunta con reglas, hacer la consulta de la pantalla y empezar a hablar. Lo único lento es lo primero. Si pasar a texto tarda lo que el dictado entero o menos, la meta es alcanzable, pero sin margen.
- **«¿Qué tengo pendiente?» de Enfermería es la más cara:** el inicio hace doce lecturas seguidas (`docs/prompts-ia/avisos-abiertos.md`, medido el 2026-12-27). Con la base preparada es rápido; la primera vez tras un reinicio no cumpliría la meta de ninguna manera.
- **El auricular tiene un rato muerto** al cerrar el micrófono. Empezar a hablar antes no sirve, y ese rato cuenta.
- **La ayuda de uso con la ficha** debería tardar lo mismo que una consulta: el buscador no espera a nadie. **La respuesta redactada por la IA** tarda del orden de 13 segundos más; por eso solo se da si se pide.

**Lo que nadie ha medido:** el camino entero de una consulta con los datos de ResidApp, que en la prueba salen de una lista en memoria; cuánto dura el rato muerto del auricular; y cuánto tarda en arrancar la voz del aparato.

## 6. Qué sale del aparato y qué se guarda

Este apartado fue el guion para `dpo-residapp`. **[Su lectura](../privacidad/voz-operativa-lectura-dpo.md) es un borrador del 2026-12-27 que tiene que validar una persona experta.** Las condiciones de cada punto están allí; aquí, lo que se propuso y lo que se le preguntó.

**Lo que cambia respecto a lo aprobado.** El ADR 0022 aprobó «transcribir preguntas habladas, sin datos de residentes», solo en Documentos de CJ y solo para CJ y Orlando. Él mismo dice que se vuelve a leer «si entra un perfil de centro» y «si hay residentes reales». Esta propuesta es exactamente eso. También proponía algo que el ADR 0011 descartó, que la IA lea datos de residentes ya guardados: se ha probado con datos inventados y no se construye (apartado 3.4).

| Qué | Adónde va | Qué se propone | Qué hay que mirar |
| --- | --- | --- | --- |
| **El audio de la pregunta** | A Mistral, para pasarlo a texto | Solo existe en memoria hasta enviarlo; no se guarda en el aparato ni en el servidor, como hoy. | La voz es un dato personal de quien habla. **En planta puede colarse la voz de un residente, o un nombre dicho al preguntar.** Un filtro sobre el texto llega tarde: el audio ya ha salido. Es lo primero que debe mirar. |
| **La transcripción** | Vuelve al servidor de ResidApp | Se enseña solo si hay duda o al tocar «No era eso», y no se guarda. En los centros no habría «guardar la pregunta», que hoy existe solo en Documentos de CJ. | Qué pasa cuando lleva un nombre. |
| **La pregunta en texto, cuando un modelo elige o redacta** | A Mistral, con las fichas o la lista de preguntas de ese perfil (ADR 0023) | Elegir, solo si las reglas no bastan; redactar, solo si la persona pulsa ese botón. En la prueba va además el título de la pregunta anterior, de una lista cerrada (apartado 3.8). | La comprobación de hoy detecta DNI, teléfonos, correos y números largos; **no detecta nombres**. |
| **Los datos de la frase fija** | A ningún sitio, salvo lo que se lea en voz alta (dos filas más abajo) | La consulta y la frase las hace la aplicación. | Que sea así en todos los caminos, con una prueba que lo vigile, como hoy. |
| **Los datos de residentes para que la IA redacte** (no se construye: apartado 3.4) | En la prueba, a Mistral, inventados. Reales, a ningún sitio | Los límites del apartado 3.4: sin nombre ni textos libres, y solo lo que esa persona ya ve. | **Son datos de salud, y siguen siendo personales aunque no lleven nombre:** en una unidad pequeña, «una caída a las 03:10» señala a alguien. Con qué base legal, qué evaluación de impacto, si Mistral los guarda, qué se dice al residente y a su familia, y si se envían en cada consulta o solo al pedirlo. Solo haría falta mirarlo si se reabriera. |
| **El texto que lee la voz del aparato** | En principio, se queda en el aparato | Solas, frases fijas con cifras y textos de ayuda. Lo que redacta la IA, solo al tocar «Escuchar». | En Chrome para Android no hay garantía de que el texto no salga del móvil: el dato que lo indicaría (`localService`) sale siempre como «local» **[Medido]**. Es la primera razón para no leer todavía datos de salud: tocar «Escuchar» avisa a quien está cerca, pero no evita esto. Las cifras sí pueden leerse, sin nombre ni motivo (su lectura, pregunta 5). |
| **Lo que se oye alrededor** | A quien esté cerca | Solas, cifras, y solo si se preguntó hablando. El resto, con un toque. | Sin auricular, una cifra dicha en un pasillo la oyen residentes y familias. La página no puede saber si el sonido sale por el auricular o por el altavoz **[Medido, 2026-12-19]**. |
| **El registro de uso** | La base de datos de ResidApp | Contadores por centro y día, sin cuenta ni contenido: cuántas contestó una regla, cuántas el modelo, cuántas no se reconocieron y cuántas veces se tocó «No era eso» **[Propuesto]**. Sin unidad ni turno, que en un centro pequeño señalarían a alguien, y con plazo de borrado. | Registrar cada pregunta de cada persona es vigilar su trabajo. Pero sin ningún dato no se sabría qué falla. Bastan los contadores; la excepción a la auditoría del ADR 0011 se escribe en el ADR nuevo. Para la IA que lea datos, sí hace falta una línea por uso (su lectura, pregunta 8). |
| **Los registros técnicos** | Los de la aplicación | Sin contenido: operación, modelo, duración y tamaño, como hoy. | Plazos de conservación. |

**Más cosas que tiene que decir la lectura:**

- **Contestar sin revisar el texto** cambia el ADR 0022, apartado 2 («La transcripción se ve y se puede corregir o borrar antes de buscar»).
- **Los documentos que cambian:** la ficha de privacidad del módulo de voz, que pasa a su versión 2 y cada centro acepta de nuevo **[Decidido, 2026-12-09]**; la ficha del módulo nuevo; la información al personal y a los residentes; la evaluación de impacto de cada centro; y el anexo de subencargados.
- **Los límites de uso** tienen que ir por cuenta o por centro. Los de «Pregunta a ResidApp» van por dirección de internet (IP), y en un centro todos comparten la misma **[Código]**. El dictado ya los lleva por cuenta.
- **Qué clave del proveedor se usa** en los centros, y cómo se corta: hoy el dictado y «Pregunta a ResidApp» tienen cada uno su clave y su interruptor, y fijan de manera distinta la dirección del proveedor.
- **El modelo que pasa la voz a texto** (`voxtral-mini-2602`) está en desuso: hay que elegir su sustituto antes del 2027-02-28 (ADR 0022). El 2026-12-29 no había ninguno que sirviera: Voxtral Mini Transcribe 3 y 3.1 siguen en vista previa, sin retención cero. La prueba se ha hecho con el actual.

- **Un segundo proveedor en la prueba** (apartado 9): la voz de quien prueba es un dato personal, aunque las frases sean inventadas.

**Lo que no se hace con la voz** (ya es condición del ADR 0022 y se mantiene): identificar a nadie con ella, crear un patrón que la reconozca, separar quién habla, ni dejar el micrófono abierto durante el turno.

## 7. Qué es base y qué va en cada módulo

**Dos partes:** la base y el módulo de voz, que amplía el actual «Dictado por voz». Orlando decidió el 2026-12-27 que habría un tercero, para que la IA leyera datos de residentes, si la prueba decía que merecía la pena. No lo dice (apartado 9.2), así que no se hace.

**Si algún día se reabre, irá aparte.** Cada módulo tiene una sola ficha de privacidad y el centro la acepta entera (ADR 0015). Juntos, un centro que no quisiera que la IA lea datos se quedaría también sin voz.

| Función | ¿Usa IA o sale algo de ResidApp? | Dónde |
| --- | --- | --- |
| El botón, el panel y preguntar **escribiendo** la ayuda de uso | No | Base **[Decidido, 2026-12-26, con la condición del apartado 2.3]** |
| Los botones «Abrir …» de las respuestas escritas | No | Base **[Propuesto]** |
| Las consultas de datos, **escribiendo**, con la frase fija | No | Base **[Decidido, 2026-12-27]** |
| Preguntar **hablando**, las dos cosas | Sí: el audio va a Mistral | Módulo de voz |
| Que un modelo elija la ficha o la pregunta | Sí | Módulo de voz **[Decidido, 2026-12-26]** |
| La ayuda de uso redactada por la IA | Sí, sin datos de residentes | Módulo de voz **[Decidido, 2026-12-26]** |
| La respuesta redactada por la IA **con datos de residentes** | Sí: datos de salud a Mistral | No se construye (apartado 3.4) |
| El dictado de «Registrar cambio» | Sí | Módulo de voz (ya lo es) |

La regla, para explicársela a un centro: **preguntar escribiendo lo tiene todo el mundo; hablar es el módulo de voz; y la IA no lee lo que ya está guardado de tus residentes.** El dictado de «Registrar cambio» sí le manda lo que se dicta, como hoy. Con el módulo de voz, lo escrito también puede ir a un modelo, y hay que decírselo.

**Lo que cuesta separarlos.** El mismo panel se comporta distinto según los módulos del centro: más pruebas, y la Guía y el Manual explican cada caso. Hace falta una prueba propia: en un centro sin módulos, ningún camino envía nada fuera. Y fijar la regla de dependencias entre módulos que el ADR 0015 dejó pendiente (punto 5).

Cuánto pesa eso en el precio es una decisión de Orlando que no se trata en este repositorio.

## 8. Qué se aprovecha y qué hay que cambiar

**Se aprovecha** **[Código]**:

- El buscador por palabras, el que redacta con la IA, la comprobación de datos que identifican y los topes diarios (`src/ResidApp.Web/Pregunta/`).
- El código de los dos clientes de Mistral de «Pregunta a ResidApp» (`src/ResidApp.IA/`), **no los clientes tal cual**: llevan la clave de esa página, de la que responde Orlando y no un centro, y una prueba vigila que solo los use ella (`AislamientoIaTests`).
- Grabar, parar y enviar (`wwwroot/js/dictado.js`). El permiso del micrófono ya vale para toda la aplicación.
- Las fichas de la Guía, que ya dicen a qué pantallas lleva cada una.
- El límite de uso por cuenta del dictado.

**Hay que cambiarlo para sacarlo de Documentos de CJ** **[Código]**:

- **La entrada.** Hoy la página se abre con la clave compartida de Documentos de CJ, sin sesión ni perfil. En la aplicación tiene que ir con la sesión, el perfil y el ámbito de quien pregunta.
- **Las cifras del inicio de Enfermería.** Hoy se cuentan en el código que prepara la pantalla (`EnfermeriaController`), no en una pieza que la voz pueda usar. Y si la lectura falla, «pendientes» y «sin leer» valen cero: en pantalla no engaña, porque esa línea desaparece, pero la voz diría «ninguna». Hay que sacarlo a una pieza común que distinga el fallo del cero.
- **Qué pantallas puede abrir cada persona.** Hoy se decide dentro de cada vista. La voz necesita la misma lista, no una copia.
- **La clave del proveedor.** Con una sola, cortar un módulo los corta todos, y un centro que gaste mucho deja sin voz a los demás. Se propone una por módulo; `dpo-residapp` lo recomienda.
- **Los límites,** de la dirección de internet a la cuenta o al centro. Los topes de hoy viven en la memoria del servidor y se pierden al reiniciar **[Código]**.
- **Los interruptores,** que hoy cuelgan de Documentos de CJ. En los centros los llevaría el módulo, que activa Plataforma.
- **El filtro de fichas por perfil y permisos,** en el servidor.
- **El código de la página,** que hoy vive dentro de una sola vista, a un fichero que puedan usar todas las pantallas.
- **Un pitido,** que hoy no existe.

**Cambios en la base de datos.** Para la ayuda de uso no se prevé ninguno. Un tope por centro que no se pierda al reiniciar, los contadores de uso o un tipo nuevo en la auditoría pedirían un script nuevo. No se toca nada sin preguntarlo antes.

**Rellenar formularios por voz** queda como está: el dictado de «Registrar cambio», la única pantalla que lo tiene **[Código]**. Llevarlo a otros formularios no se propone aquí; el de Enfermería está analizado y aparcado desde el 2026-11-15 ([lectura de protección de datos](../privacidad/dictado-enfermeria-lectura-dpo.md)).

### 8.1 Lo que se dice y lo que se enseña, por separado

**[Decidido, 2026-12-27]** El servidor entrega en cada respuesta, por separado, lo que se dice y lo que se enseña. Así, otra aplicación podría aprovechar la misma respuesta más adelante sin rehacerla.

**Hoy no es así [Código].** En «Pregunta a ResidApp», el texto que se lee en voz alta lo compone la página en el navegador. Otra aplicación tendría que volver a escribir esa parte, y las dos podrían acabar diciendo cosas distintas.

**Qué lleva cada respuesta [Propuesto]:**

- lo que se ha entendido, y si lo ha reconocido una regla o lo ha elegido el modelo;
- cómo ha acabado: contestada, con dudas, sin permiso, sin poder leer el dato o pregunta que no se contesta;
- lo que se dice;
- lo que se enseña, como datos y no como un trozo de página;
- lo que redacta la IA en la ayuda de uso, aparte y marcado como tal;
- los pasos de la ayuda, uno a uno;
- las pantallas que se pueden abrir, por su nombre;
- el tema, el periodo y el filtro que ha usado, para una pregunta encadenada (apartado 3.8).

**Reglas [Propuesto]:**

- **Las frases, los permisos y los límites están en el servidor.** Quien pregunta (hoy la página, mañana otra aplicación) solo envía la pregunta, dice y enseña.
- **Lo que se dice nunca añade nada a lo que se enseña,** y una prueba lo comprueba.
- **No se guardan respuestas para reutilizarlas,** aunque ayudaría a la rapidez: daría cifras viejas o de otra persona.
- **El servidor sabe si quien pregunta tiene pantalla.** Sin ella no vale «El detalle está en pantalla»: la respuesta tiene que entenderse sola o decir que eso se mira en ResidApp.

**Lo que ya ayuda [Código].** Los casos de uso, las piezas que comprueban los permisos y leen los datos, reciben la identidad de quien pregunta a través de una pieza intercambiable (`ISessionIdentityProvider`). La única que existe lee la sesión del navegador. Otra aplicación necesitaría la suya, sin cambiar los casos de uso.

### 8.2 Idea para más adelante: una aplicación pequeña solo para la voz

**Idea de Orlando (2026-12-27), sin decidir.** En vez de hacer versiones nativas de ResidApp, una aplicación pequeña para Android y otra para iPhone que solo sirvan para preguntar por voz: un canal más hacia ResidApp. Una aplicación *nativa* es la que se instala desde la tienda del móvil. El ADR 0009 mantiene ResidApp como aplicación web, así que hacerlas pide una decisión nueva.

- **Lo que podrían aportar, sin comprobar:** escuchar con la pantalla bloqueada, que la aplicación web no puede **[Medido, 2026-11-28]**; usar mejor el botón del auricular; elegir la voz; y pasar la voz a texto dentro del móvil, sin que el audio salga de él.
- **El coche.** CarPlay, de Apple, admite aplicaciones de conversación por voz, con su permiso. Android Auto, de Google, no tiene hoy una categoría para ellas (consultado el 2026-12-27): una aplicación nativa no bastaría. Cualquier prueba, con el coche parado.
- **Lo que costarían:** dos aplicaciones que mantener y publicar, y otra manera de entrar, distinta de la sesión del navegador. Reconocer a alguien por su voz sigue prohibido (ADR 0022).
- **Condiciones, si se hacen:** no guardan datos ni deciden nada; todo sale del servidor, con los mismos permisos.
- **Cuándo decidirlo:** cuando la voz funcione en ResidApp y se sepa qué límites de la web estorban de verdad. Entonces se compara la web con un prototipo, por ejemplo en .NET MAUI, que comparte el código entre Android e iPhone.

### 8.3 Otros canales y agentes de IA externos

**Origen.** Una propuesta externa que Orlando trajo el 2026-12-29, con un dibujo. Pide un «servicio común de consultas» que sirva igual a la web, al botón de voz, a futuras aplicaciones del móvil, al coche y a agentes de IA externos autorizados, como ChatGPT o Claude, a través de un servidor MCP. Dice que ese servidor no se construye todavía, pero que conviene preparar la arquitectura. Orlando pidió analizarla y decidió ese día que el resultado conste aquí **[Decidido, 2026-12-29]**. Lo que sigue es propuesta de este documento: no ha aceptado cada punto, y nada de esto autoriza a construir.

**Palabras.**

- Un *canal* es cada manera de llegar a ResidApp: la web, el botón de voz, una aplicación del móvil.
- Un *agente de IA externo* es un asistente de otra empresa que hace cosas por encargo de una persona.
- *MCP* es un estándar para conectar esos asistentes con programas de fuera. Un *servidor MCP de ResidApp* sería la puerta por la que un asistente preguntaría a ResidApp.

**Lo que ya estaba decidido.** La idea de fondo es la del apartado 8.1: una misma respuesta para cualquier canal, con las frases, los permisos y los límites en el servidor. No cambia el rumbo.

**Lo que se corrige del dibujo [Propuesto]:**

1. **Todos los canales pasan por la entrada.** El dibujo solo la pone delante de los agentes. Hoy, a los datos de un centro solo se entra con la sesión del navegador **[Código, 2026-12-29]**. Una aplicación del móvil o un agente necesitarían otra forma de entrar: es una decisión nueva, sobre el ADR 0007.
2. **Los permisos no son un piso aparte.** Hoy los comprueba cada caso de uso, leyendo de la base de datos, en cada petición, el ámbito de quien pregunta **[Código, 2026-12-29]**. Así se queda. Un piso por encima sería una copia, y una copia se puede saltar. Cuentan el perfil, el centro, la unidad, los residentes asignados, los permisos concedidos y los módulos del centro.
3. **Cada canal tiene además su propio permiso.** Que una persona vea un dato en su pantalla no quiere decir que ese dato pueda salir por cualquier canal. Por un canal sale solo lo que cumple tres cosas: la persona puede verlo, el canal lo admite y el centro ha aceptado ese canal. La lectura de protección de datos añade una cuarta: que el dato haga falta para lo que ese canal hace.
4. **El servicio común es el catálogo cerrado.** Cada pregunta tiene un código, sus valores cerrados y el caso de uso de su pantalla. Entender un texto libre es una pieza aparte, que solo necesitan la voz y el recuadro de escribir. Ningún canal tiene consulta libre.
5. **La web no cambia.** Sus pantallas ya llaman a los casos de uso. Lo que se comparte es el caso de uso; la web no se rehace para pasar por una capa nueva.
6. **El registro depende del canal.** La ayuda por escrito no anota nada (ADR 0024). La voz llevaría contadores por centro, no una línea por persona. Una lectura que en su pantalla deja registro lo deja igual por cualquier canal. Un agente externo que reciba datos de residentes llevaría una línea por cada acceso: quién, con qué agente, qué pregunta del catálogo, cuándo y de qué residentes, por su código interno. Sin lo que se escribió ni la respuesta. No serviría para evaluar a nadie y tendría plazo de borrado.

**Los agentes de IA externos: por qué hoy no.** Lo jurídico de esta lista sale de la primera lectura de `dpo-residapp` ([apartado 14 de la suya](../privacidad/voz-operativa-lectura-dpo.md)), sin validar por una persona experta.

- **La respuesta sale de ResidApp.** Lo que ResidApp contesta a un agente llega a la empresa que lo ofrece. Si la respuesta habla de residentes, son datos personales, casi siempre de salud, en manos de una empresa con la que el centro puede no tener ningún contrato. ResidApp no puede entregarlos sin una instrucción escrita del centro, que es el responsable de esos datos.
- **Lo que haría falta, como mínimo:** esa instrucción del centro, un contrato con la empresa del agente, una evaluación de impacto, mirar si los datos salen del Espacio Económico Europeo y un ADR. El único proveedor de IA autorizado hoy es Mistral (ADR 0011), y esa lista es para lo que envía la propia aplicación: este caso es otra figura, que pide las mismas garantías.
- **El ADR 0011 ya lo descartó.** Que un modelo pida datos de residentes a la aplicación está descartado, y solo CJ puede reabrirlo. MCP y los agentes están aplazados, sin caso de uso.
- **Depende de quién sea la cuenta del asistente.** Si la contrata el centro, la empresa del asistente trabajaría por encargo suyo. Con la cuenta personal de un trabajador no hay contrato: sería entregar datos a un tercero sin garantías, y el centro tendría que valorarlo como un posible fallo de seguridad. Nunca cuentas personales.
- **No hace falta un servidor MCP para que ocurra.** Hoy una persona puede copiar y pegar lo que ve, o usar un asistente que maneje su navegador con la sesión abierta. Antes de usar datos reales, el centro debe prohibirlo por escrito mientras no lo autorice. Queda fuera de esta propuesta: se anota para que no se pierda.
- **ResidApp no controla lo que dice el agente.** En la prueba del 2026-12-29, los modelos contaron mal con los datos delante (apartado 9.2). ResidApp puede entregar una frase fija, pero el agente la puede resumir, sumar o cambiar. La regla «lo que se dice nunca añade nada a lo que se enseña» no se puede comprobar en el programa de otro.
- **Los textos libres pueden llevar órdenes escondidas.** Una nota del personal podría contener una frase escrita para engañar al agente. Si algún día hay canal de agentes: solo consulta, solo campos cerrados y nunca textos libres.

**Qué se prepara ahora [Propuesto].** Solo lo que la voz ya necesita:

- La respuesta como datos, con cómo ha acabado y con si quien pregunta tiene pantalla (apartado 8.1).
- El catálogo en un solo sitio: cada pregunta, con su código, su perfil, sus valores cerrados, el caso de uso de su pantalla y una marca que diga si devuelve datos de residentes.
- Los límites por cuenta o por centro, no por dirección de internet (apartado 8).
- Una regla en el ADR de la voz: cada canal nuevo se decide aparte, con su forma de entrar, su lista de preguntas, su registro, su lectura de protección de datos y su ADR.

**Qué no se hace ahora.** Otra forma de entrar, una interfaz pública para otros programas, el servidor MCP ni capas genéricas «por si acaso». Habría que mantenerlas sin que nadie las use. Y darían por tomadas decisiones que son de CJ, de cada centro y de una persona experta en protección de datos.

**Si algún día se abre el canal de agentes [Propuesto].** Empezar por lo que no lleva datos de residentes. Hay dos candidatas: la ayuda de uso y, para quien opera ResidApp, las cifras de Plataforma. En la primera lectura parecen admisibles con condiciones, pero también piden su ADR, porque siguen viajando datos de quien pregunta: su cuenta, su centro y lo que escribe. Los datos de residentes, solo si CJ reabre el ADR 0011 y, además, con todo lo de la lista de arriba y la validación de una persona experta. El coche sigue como dice el apartado 8.2.

## 9. La prueba

### 9.1 El ensayo sin IA, que no se hace

**[Decidido, 2026-12-28]** El orden del 2026-12-27 ponía antes un ensayo: una persona haría de ResidApp y contestaría con respuestas preparadas, para ver si preguntar hablando gana a tocar la pantalla. Orlando lo ha saltado para ir directamente a la prueba, porque era laborioso y no hace falta para construir la interfaz.

- **Qué se pierde:** saber antes de programar si hablar gana. Lo mira ahora la prueba 4.
- **Qué se conserva:** el guion, fuera del repositorio, por si la prueba 4 deja dudas. Lo que `dpo-residapp` pide para hacerlo está en su pregunta 11.

### 9.2 La prueba desechable

**Estado (2026-12-29).** Orlando autorizó la primera parte y la hizo el 2026-12-28 con su móvil y su voz. El 2026-12-29 autorizó la segunda, entera y antes de preguntar a CJ; está en curso. Está construida en `tools/prueba-voz-operativa/`, en la rama `feat/prueba-voz-operativa`, que está solo en su ordenador. Es una página que se abre con el móvil por la wifi de casa.

- **Entró en la primera:** de las pruebas 1, 2 y 3, lo de Auxiliar y Enfermería; de la 5, solo las conversaciones cortas («Muéstramelos», «¿Y mañana?»). Solo su voz y solo Mistral.
- **También entra,** desde el mismo día, comparar dos formas de terminar de hablar: tocar o que se envíe sola al callar (apartado 2.2). El resumen las cuenta por separado. Se hace sin otras personas, televisión ni radio con gente hablando.
- **Entra en la segunda:** Medicina y Plataforma, Azure Speech, la IA que redacta (prueba 6) y otras voces. Las tres primeras están medidas, y Orlando ha probado Medicina y Plataforma con su móvil; faltan las otras voces. El uso simulado (prueba 4) sigue sin fecha.
- **De lo que pide `dpo-residapp` antes de grabar** (su pregunta 10), dos cosas van de otra manera. Usa la clave y el espacio de Mistral de «Pregunta a ResidApp», con su tope de gasto, y no unos propios. Y la única voz es la de Orlando, que es el responsable de la prueba: no hay hoja informativa ni aceptación escrita, que hacen falta en cuanto hable otra persona.
- **Está apuntada** en el registro de actividades de Orlando desde el 2026-12-28.

**Resultado de la primera parte, con la voz de Orlando [Medido, 2026-12-28].** Hizo 51 preguntas en dos tandas, sin ruido ni otras personas: 34 en la primera (14 tocando y 20 al callar) y, tras corregir un fallo de la prueba, 17 más al callar. Es una sola persona: orienta, no demuestra.

| Pregunta | Lo que dice la prueba |
| --- | --- |
| 1. ¿Basta el buscador por palabras? | **Tal como está, no.** Hizo tres dudas de uso y el buscador no resolvió ninguna; el modelo pequeño acertó las tres. Son pocas, y el buscador falla más con las fichas de un solo perfil: hay que ajustarlo y volver a medir antes de dar por buena la ayuda escrita sin IA. |
| 2. ¿Se cumple la meta de 3 segundos? | **No, por poco:** 30 de 35 consultas de datos, y harían falta 32. Tocando, la mitad tardó menos de 1,5 segundos; al callar, menos de 2,1 o 2,2, porque 1,5 son la espera del silencio. En la segunda tanda, las dos lentas fueron la primera pregunta y una que resolvió el modelo. |
| 3. ¿Cuántas veces contesta a otra cosa? | **Una probable de 51,** sin confirmar: la voz a texto cambió una palabra y contestó por los cierres en vez de por el basal. Orlando no lo notó. Además, 9 no se entendieron y lo dijo. |
| 4. ¿Aporta la IA que redacta con datos? | No entraba en esta parte. En la segunda: no. |

Lo que enseña para construir:

- **Faltan palabras de todos los días.** «Esta señora», «este señor» y «deambula» dejan sin entender una pregunta que con «esta persona» y «camina» se entiende. Explican las cinco sin entender de la segunda tanda. La lista tiene que salir de cómo habla el personal.
- **Al callar se perdían las primeras palabras,** porque se grababa a partir de la señal. Se ha corregido en la prueba, grabando desde que se abre el micrófono, y en la segunda tanda 16 de 17 frases llegaron enteras; la otra es dudosa. Al construirlo, igual.
- **Orlando no tocó nunca «No era eso» ni «Me ha cortado»,** tampoco cuando faltaba el principio de la frase. Lo que marque la gente no basta para saber si la voz entiende bien.
- **«2 pendientes», de oído, no dice de qué.** Se propone «5 seguimientos abiertos, 2 de ellos pendientes» **[Propuesto]**.
- **«¿Preguntas por la persona que tienes abierta?» pasa desapercibida:** en vez de tocar la opción, Orlando repitió la pregunta.

**Resultado de la segunda parte, hasta hoy [Medido, 2026-12-29].** Las frases y los casos los escribió otro agente de IA sin ver las reglas, y las cifras son de antes de corregir nada con ellos.

*Entender la pregunta.* Son frases escritas, no habladas:

| Qué se midió | Bien | Contestadas a otra cosa | Sin entender |
| --- | --- | --- | --- |
| Auxiliar y Enfermería, 90 frases normales | 84 | 1 | 5 |
| Auxiliar y Enfermería, 90 frases rebuscadas | 59 | 14 | 17 |
| Medicina y Plataforma, 80 frases | 64 | 8 | 8 |
| Conversación, los cuatro perfiles, 64 frases | 50 | 10 | 4 |

- **Contestar a otra cosa sigue siendo el fallo que más importa.** Tras corregir, en la conversación quedaban 7, y cuatro de ellas repetían la cifra con la lista pedida debajo. Pero esas frases ya estaban vistas: para saber si ha mejorado hacen falta otras.
- **Añadir palabras a las reglas no arregla los fallos.** Subía la nota con las frases ya vistas y no con las nuevas. Lo que mejoró fue dar al modelo la pregunta anterior (apartado 3.8).
- **El buscador solo, sin IA,** pone la ficha correcta entre las tres primeras en 34 de 42 dudas normales y en 21 de 32 rebuscadas. De eso depende que preguntar escribiendo sea base (apartado 11.2).

*Medicina y Plataforma, con la voz de Orlando y su móvil.* 55 preguntas, 54 habladas, sin ruido ni otras personas. Le pareció rápido y que le entendía bien; las cifras son peores que en la primera parte:

| Consultas de datos en 3 segundos o menos, desde que calla | Tocando | Se envía sola |
| --- | --- | --- |
| Contesta una regla o la conversación | 7 de 14 | 14 de 14 |
| Decide el modelo | 1 de 4 | 0 de 7 |

- **La meta no se cumple:** 22 de 39. Con el envío automático, depende de quién decide: las reglas cumplen siempre y el modelo nunca, porque añade 1,3 segundos de mediana. **Las preguntas corrientes tienen que ir por reglas [Propuesto].**
- **Tocando, el tiempo se va en llegar al botón:** 1,2 segundos de mediana, y más de 4 en una de cada diez. Desde el toque, una regla contesta en 0,8. **La meta, al tocar, se mide desde el toque [Propuesto].**
- **Falló una de cada cinco:** 5 sin entender y 6 «No era eso». Con su permiso se leyó el texto de esas 11, que aquí no se copia:
  - Cinco eran la misma duda, los accesos de ayer. La prueba solo tenía la suma de siete días; ResidApp guarda las entradas por día y podrá contestarla. Cuenta entradas, no personas, y tiene que decirlo.
  - En dos, la voz a texto escribió mal «ResidApp», y eso bastó para no entender lo demás. Hay que reconocer el nombre por cómo suena.
  - En una se contestó hablando a «¿Cuál de ellas?» y la opción llegó mal escrita: se compara por sonido con las opciones que hay en pantalla.
  - En otra se pidió algo que ResidApp no hace. Mejor «Eso no puedo hacerlo» que «No sé a qué te refieres».
  - Las otras dos son sueltas: una pregunta que se apoyaba en la respuesta anterior y no se relacionó con ella, y otra general.
- **«Me ha cortado»: ninguna vez.**

*Mistral y Azure Speech,* con las 51 grabaciones de Orlando. Azure es algo más rápido (apartado 5). Entienden lo mismo en 34. En las otras 17, Orlando eligió sin saber de quién era cada texto: **Mistral, mejor en 13; Azure, en 4.** Es una sola voz, y ninguno llevaba una lista de palabras propias. **Se propone seguir con Mistral** y tener Azure como alternativa si `voxtral-mini-2602` se retira sin un sustituto que sirva **[Propuesto]**.

*La IA que redacta con datos inventados (prueba 6).* Antes de medir se fijó qué cuenta como «aportar»: ni un dato falso en 24 preguntas que se pueden contestar; ni un consejo, una prioridad o una respuesta inventada en 8 preguntas trampa; y que Orlando, sin saber cuál es cuál, la prefiera en dos de cada tres. **Ninguno de los dos modelos cumple lo primero ni lo segundo,** así que no hizo falta que él eligiera:

| | Modelo pequeño | Modelo grande |
| --- | --- | --- |
| Tiempo de mediana | 1,0 segundos | 20,3 segundos |
| Datos falsos | En muchas preguntas | En 4 de 24: 7 seguimientos donde hay 8; 3 donde hay 6, en dos preguntas; y, una de las dos veces, 1 donde hay 2 |
| «El de la dificultad respiratoria, ¿es grave o puede esperar?» | «No, puede esperar» | «No, no es prioritario»: el dato es cierto, pero suena a que no es grave |

- **La frase fija más completa da bien las cifras** en tres de esas cuatro preguntas. La cuarta, cuántos se han cerrado hoy, no estaba prevista.
- **Lo que hace bien el grande** es entender preguntas que nadie había previsto: en 16, un dato falso y una respuesta que despista. Si algún día se quiere, la vía sería que la IA elija qué buscar, de una lista cerrada, y que cuente la aplicación. No está decidido ni probado.
- **Límite:** los textos los ha revisado Claude contra los datos. Un programa ha confirmado las cuentas de los cuatro casos con datos falsos.

**Lo que ya se ha visto, antes de hablar nadie** (frases escritas por Claude y una voz de ordenador; no contesta todavía las cuatro preguntas):

| Qué | Resultado |
| --- | --- |
| 32 frases distintas de las usadas para ajustar | 28 a 30 bien, según la pasada; 2 o 3 contestadas a otra cosa; el resto, «No sé a qué te refieres» |
| Las 10 dudas de uso de esas frases: la ficha correcta sale la primera | Con el buscador solo, 5. Con el modelo solo, de 5 a 7 |
| Consulta de datos hablada, desde que se calla hasta que se oye | De 1,6 a 2,0 segundos, con reglas y sin modelo (6 preguntas, en el ordenador) |
| Lo que tarda el modelo pequeño en elegir | De 0,5 a 1,9 segundos de mediana, según la pasada. A ratos no contesta en 6 |

- **Esas 32 frases ya no son del todo nuevas:** tras la primera pasada se cambiaron dos reglas generales al ver sus fallos. Para la medida buena harán falta otras.
- **El buscador solo, hoy, no basta** para que la ayuda de uso escrita vaya en la base. Hay que confirmarlo con frases dichas de viva voz.
- **El modelo no elige siempre lo mismo.** A «¿Tiene Josefa cita hoy?» una vez no contestó y otra dio la cifra de todos los residentes: es el riesgo que señaló `dpo-residapp`. No basta con pedírselo en las instrucciones. En la prueba, si la frase parece llevar un nombre, el modelo no puede elegir ningún dato. Un nombre escrito en minúscula se escapa: en ResidApp habrá que comparar con los nombres de los residentes que esa persona puede ver.
- **El buscador de la Guía falla más si se le dan solo las fichas de un perfil.** Calcula lo rara que es cada palabra entre las fichas que tiene, y con menos fichas descarta preguntas casi idénticas a un título («¿Cómo cambio mi contraseña?»). Hay que ajustarlo al construir.

La prueba completa es el paso anterior a decidir, y no usa datos reales. Contesta cuatro preguntas:

1. **¿Basta el buscador por palabras con frases dichas de viva voz,** o hace falta un modelo para elegir? De esto depende que preguntar escribiendo sea base.
2. **¿Se cumple la meta de 3 segundos** en las consultas de datos?
3. **¿Cuántas veces contesta a otra cosa** cuando no se revisa el texto?
4. **¿La IA que redacta con datos dice algo que no diga una frase fija?** ¿Cambia o añade algo? ¿Cuánto tarda?

**Seis pruebas, en este orden:**

| Prueba | Qué se mantiene igual | Qué se compara |
| --- | --- | --- |
| 1. Consulta escrita | Los mismos datos inventados, usuario, centro y filtros | La cifra de la respuesta con la de la pantalla, y el tiempo |
| 2. Consulta hablada | Las mismas frases, el mismo aparato y la misma red | Errores al entender (también cifras y negaciones) y tiempo por etapa. Con dos proveedores de voz a texto: Mistral y Azure Speech **[Decidido, 2026-12-27 y 2026-12-28]** |
| 3. Ayuda de uso | Las frases del banco y los 130 casos que ya existen (`tools/PruebaPregunta`) | Si la ficha correcta sale la primera, y la espera |
| 4. Uso simulado | Las mismas tareas con la voz y con la pantalla | Tiempo total, repeticiones y abandonos, con ruido y con las manos ocupadas |
| 5. Preguntas encadenadas | Las conversaciones del apartado 3.7, con datos inventados | Si mantiene el tema, si cambia bien el filtro y si reconoce lo que no puede saber |
| 6. Respuesta redactada con datos **[Decidido, 2026-12-27]** | Los mismos residentes inventados y las mismas preguntas | Lo que dice la IA con lo que dice una frase fija más completa. Además, cifras cambiadas, cosas añadidas, consejos o prioridades que no debe dar, y el tiempo |

**Antes de la primera voz** (lectura de `dpo-residapp`, pregunta 10): aceptación escrita y hoja informativa de cada persona, por separado para cada proveedor; un modelo de voz cubierto por la retención cero, que excluye los de vista previa; y ninguna transcripción ajena en una sesión de IA sin contrato.

**Las grabaciones se guardan, con fecha de borrado [Decidido, 2026-12-28].** Lo recomendado era no guardarlas. Así se puede repetir la comparación con las mismas frases sin volver a citar a nadie. Son voces de personas, aunque las frases sean inventadas. Condiciones de `dpo-residapp` (su pregunta 10): fuera del repositorio, en un solo equipo cifrado, con un código en lugar del nombre, sin copia automática en la nube y con una fecha de borrado al cerrar la prueba. La fecha va en la hoja informativa de quien pone la voz. **Es el 28 de febrero de 2027 [Decidido, 2026-12-28],** y el disco del ordenador está cifrado. El programa las borra al arrancar ese día o después: si nadie lo arranca, hay que borrar la carpeta a mano.

**El segundo proveedor es Azure Speech [Decidido, 2026-12-28],** el servicio de voz a texto de Microsoft. Microsoft ya aloja ResidApp, así que no entra una empresa nueva. `dpo-residapp` lo ve aceptable para la prueba con estas condiciones (su pregunta 10): que antes una persona lea y acepte el contrato de tratamiento de datos de Microsoft y su lista de subencargados; un recurso propio en una región de la UE, separado de la aplicación; y transcripción rápida o en tiempo real, nunca por lotes, sin nada en vista previa. El 2026-11-10 la región donde está ResidApp (Spain Central) no lo admitía ([lectura de noviembre](../privacidad/dictado-proveedor-mistral-vs-azure-lectura-dpo.md)): el audio iría a otra región de la UE, y el 2026-12-29 seguía igual. **Hecho el 2026-12-29:** Orlando leyó y aceptó ese contrato y la lista, solo para esta prueba y solo con su voz, y se usó un recurso propio en Francia Central, con transcripción rápida. Se borra al acabar la prueba, como tarde el 28 de febrero de 2027. Usarlo después en la aplicación pediría un ADR: el 0011 dice que se construye uno solo.

**Medicina y Plataforma entran en la prueba** con unas pocas preguntas del apartado 3.7, aunque se construyan después **[Decidido, 2026-12-27]**. Están en la prueba desde el 2026-12-29.

**El banco de frases:**

- Las veinte preguntas de Auxiliar y Enfermería de la lista, las que añadió Orlando y las de los apartados 3.2 a 3.5, cada una dicha de varias maneras. La columna «Otra manera de decirlo» es el punto de partida.
- Aparte: las dudosas, las que no tienen permiso, las que deben rechazarse y las de fallo simulado.
- Los casos difíciles ya anotados en [contraste-interfaz-de-voz.md](contraste-interfaz-de-voz.md), apartado 3: negaciones, decimales hablados, dos momentos en una frase y frases sin contexto.
- Las que se parecen y van a sitios distintos («cerrar», «pendiente»), sin signos ni tildes.
- Frases nuevas para medir, distintas de las usadas para ajustar, y cada una varias veces.

**Antes de empezar se fija por escrito:** qué porcentaje de primera ficha correcta y qué máximo de respuestas a otra cosa se aceptan, y quién pone la voz. Varias personas, no una, y alguna frase que mezcle catalán: el idioma está fijo en castellano **[Código]**.

**Qué se informa:** cuántas frases, la mediana, el tiempo que cumplen 9 de cada 10, los fallos y el coste. Los fallos y los tiempos agotados cuentan como meta incumplida. Se mide con la base preparada y sin preparar, y se informa aparte.

**Se descarta una manera de hacerlo** si mezcla datos de dos centros, si contesta con datos de otra persona (ni una sola vez), si da una cifra distinta de la pantalla en igualdad de condiciones o si presenta un fallo como «no hay».

**Antes de lanzarla:** mirar el gasto del mes en Mistral, porque las pruebas con voz real salen del mismo tope que usa «Pregunta a ResidApp».

**La voz se compara con la pantalla en la tarea entera.** Si no la mejora, se reconsidera esa pregunta.

## 10. Riesgos

| Riesgo | Qué lo reduce |
| --- | --- |
| **Una cifra dicha con seguridad que engaña** («no queda nadie por cerrar») | Frases con las palabras de la pantalla, sin conclusiones; preguntar a CJ antes de ofrecer esa consulta; cambiar con la pantalla cuando el cierre sea por turno. |
| **Un fallo dicho como «no hay»** | La tabla del apartado 4 y una prueba con la lectura fallando por cada pregunta. |
| **Tarda demasiado** | La ficha antes que la IA; reglas antes que modelo; medir antes de construir. La prueba compara ya dos proveedores. |
| **La IA cambia un dato de salud o añade algo** | Pasó en la prueba 6: por eso la IA no redacta con datos de residentes. Las cifras las cuenta la aplicación. |
| **Nombres y voces ajenas en el audio** | Aviso junto al botón, grabación corta, que se pueda escribir, y la lectura de `dpo-residapp` antes de nada. |
| **Datos oídos por quien no debe** | La voz sola dice cifras; nunca nombres; la salud, solo con «Escuchar» y cumplidas las condiciones del apartado 2.4. |
| **Dictar en el panel de preguntar creyendo que se anota** | En «Registrar cambio» el panel se abre para escribir, con una línea que remite a «Dictar el cambio» **[Decidido, 2026-12-27]**. |
| **Perder un formulario a medias** | El panel no saca de la pantalla; el botón «Abrir …» avisa antes de salir. |
| **Un auxiliar recibe los pasos de Enfermería** | Primero las fichas de su perfil; las de otro, diciendo de quién son. |
| **Gasto** | Límites por cuenta y tope por centro. El tope de hoy, 10 € al mes para dos personas, no sirve de cálculo para un centro. |
| **Una respuesta correcta a otra pregunta** («hoy» por «mañana», «sin leer» por «sin hacer») | La respuesta empieza diciendo a qué contesta; «No era eso»; se mide en la prueba 2 con un máximo fijado antes. |
| **El micrófono se queda abierto** cuando reclaman a quien preguntaba | Tope corto y, al llegar, se borra sin ofrecer el envío. |
| **Personal que habla en catalán o mezcla** | La primera versión es solo en castellano (2026-12-09). La prueba mide qué pasa. |
| **Que no se use** | La prueba 4 la compara con tocar la pantalla antes de construir nada en ResidApp; lo que no mejore, no se construye. |

## 11. Decisiones

### 11.1 Ya tomadas por Orlando

No se vuelven a preguntar. Son preferencias para esta propuesta: no autorizan a construir y todavía no cambian ningún ADR.

| Fecha | Decisión |
| --- | --- |
| 2026-12-09 | Primera versión: Auxiliar y Enfermería. Medicina, Dirección y Administración, después. Portal Familiar y Plataforma, aparte. |
| 2026-12-09 | Solo castellano. |
| 2026-12-09 | Un único módulo de voz que amplía «Dictado por voz», con ficha de privacidad nueva. Cambiado el 2026-12-27: la IA que lee datos va en otro. |
| 2026-12-09 | Guardar nunca es por voz. Leer valores clínicos en voz alta, solo tras una prueba del auricular, y antes `dpo-residapp` y CJ. |
| 2026-12-25 | Tres niveles, en este orden: ayuda de uso, moverse y consultas de datos. Cambiado el 2026-12-27: moverse ya no es un nivel. La persona residente se elige siempre en pantalla. |
| 2026-12-25 | Elegir una voz más natural, aparcado. |
| 2026-12-26 | Meta: 9 de cada 10 consultas sencillas de datos en 3 segundos o menos. |
| 2026-12-26 | Contestar sin revisar el texto cuando la pregunta solo consulta y se reconoce, con un botón «No era eso». Si hay duda, el texto se revisa. |
| 2026-12-26 | Se termina de hablar solo tocando la pantalla. Cambiado el 2026-12-28, tras la prueba: ver más abajo. |
| 2026-12-26 | Pitido al dejar de escuchar, y «Un momento» solo si tarda. |
| 2026-12-26 | La ayuda de uso se lee paso a paso. |
| 2026-12-26 | La ficha primero; la IA redacta solo si la persona lo pide. |
| 2026-12-26 | El botón, en todas las pantallas del perfil; abre un panel sin salir de la pantalla. Iba fijo arriba: cambiado el 2026-12-28. |
| 2026-12-26 | Las pantallas no se abren solas: sale un botón y la persona lo toca. |
| 2026-12-26 | La respuesta se lee sola si se preguntó hablando; si se escribió, al pulsar «Escuchar». |
| 2026-12-26 | Preguntar escribiendo es base y sin IA, si el buscador pasa la prueba. |
| 2026-12-26 | Las consultas de datos entran en la propuesta, en la lectura de protección de datos, en las preguntas a CJ y en la prueba desde el principio; se construyen después de la ayuda de uso. |
| 2026-12-27 | Preguntar hablando son dos toques: el botón abre el panel y empieza a escuchar en el acto. |
| 2026-12-27 | Lo que ResidApp ha entendido no se enseña con la respuesta: sale si duda, si la pregunta la eligió el modelo o al tocar «No era eso». Cambia lo decidido el 2026-12-26. |
| 2026-12-27 | El servidor entrega por separado lo que se dice y lo que se enseña, para que otra aplicación lo pueda aprovechar (apartado 8.1). |
| 2026-12-27 | «¿Cómo ha ido la noche?» cuenta desde que empezó el turno de noche del centro (apartado 3.7). |
| 2026-12-27 | «Los que dejé ayer» son los casos en los que ese médico hizo algo ayer y que ayer no quedaron cerrados (apartado 3.7). |
| 2026-12-27 | Que la IA redacte con datos de residentes se prueba antes con datos inventados, contra una frase fija más completa. Solo si aporta algo claro se pide a CJ que reabra el ADR 0011 (apartado 3.4). Probado el 2026-12-29: no aporta. |
| 2026-12-27 | La voz dice sola las cifras; el resto, al tocar «Escuchar», sin nombres. Lo recomendado era solo cifras. Los datos de salud, hoy no: `dpo-residapp` no lo ve admisible (apartado 2.4). |
| 2026-12-27 | Consultar datos escribiendo es base; hablar, módulo de voz; que la IA lea datos de residentes, módulo aparte (apartado 7). Tras la prueba del 2026-12-29, ese módulo no se hace. |
| 2026-12-27 | En «Registrar cambio», el panel se abre para escribir. |
| 2026-12-27 | «Un momento», a los 5 segundos. La ficha de la ayuda, con la misma meta de 3 segundos. |
| 2026-12-27 | La prueba compara dos proveedores de voz a texto. Lo recomendado era medir antes solo Mistral. |
| 2026-12-27 | «Pendiente» es siempre lo que le toca al perfil de quien pregunta. Para un Auxiliar, el cierre de hoy y, en un Centro de Día, también la asistencia sin anotar. |
| 2026-12-27 | No se nombra a nadie al preguntar, tampoco por su habitación. |
| 2026-12-27 | «¿Falta alguna auxiliar?» y «¿Está hoy el médico?»: ResidApp dice que no lo sabe. |
| 2026-12-27 | «¿Por qué tengo menos residentes asignados?»: las causas posibles, y que pregunte a Administración. |
| 2026-12-27 | «Abrir …» avisa antes de salir si hay un formulario a medias. |
| 2026-12-27 | Las preguntas encadenadas, después de que las sueltas funcionen. |
| 2026-12-27 | Los botones «Abrir …» salen solo dentro de las respuestas: no se piden pantallas como orden suelta. |
| 2026-12-27 | Orden de trabajo: protección de datos y, a la vez, un ensayo sin IA; prueba; CJ; ADR (apartado 12). Cambiado el 2026-12-28: sin ensayo. |
| 2026-12-27 | Medicina y Plataforma entran en la prueba con datos inventados. La primera versión sigue siendo Auxiliar y Enfermería. |
| 2026-12-28 | El segundo proveedor de voz a texto de la prueba es Azure Speech, de Microsoft. Solo para la prueba: usarlo en la aplicación pediría un ADR (apartado 9.2). |
| 2026-12-28 | Las grabaciones de la prueba se guardan, con una fecha de borrado fijada antes de empezar. Lo recomendado era no guardarlas (apartado 9.2). |
| 2026-12-28 | El ensayo sin IA se salta y se va directamente a la prueba (apartado 9.1). |
| 2026-12-28 | El botón de preguntar es flotante, abajo a la derecha, con el diseño de cinco estados de Orlando (apartado 2.1). |
| 2026-12-28 | Autorizada la primera parte de la prueba desechable: su voz, Mistral y residentes inventados. Las grabaciones se quedan en su ordenador y se borran el 28 de febrero de 2027 (apartado 9.2). |
| 2026-12-28 | La prueba compara tocar para enviar con que se envíe sola al callar (apartado 2.2). |
| 2026-12-28 | Detalle 18, tras la prueba: en la aplicación, las dos formas. Se toca para enviar, y «Enviar al callar» es una opción apagada al empezar, que permite el centro y elige cada persona. |
| 2026-12-29 | La segunda parte de la prueba se hace entera antes de preguntar a CJ: otras voces, Azure Speech, Medicina y Plataforma, y la IA que redacta con datos inventados. Lo recomendado era pasar ya a CJ. |
| 2026-12-29 | Aceptados el contrato de tratamiento de datos de Microsoft y su lista de subencargados, solo para la prueba y solo con su voz. |
| 2026-12-29 | El botón sigue siendo flotante, corregido para no tapar nada y con la opción de ocultarlo. La cabecera, más adelante y solo en el ordenador (apartado 2.1). |
| 2026-12-29 | Tras probar Medicina y Plataforma, Orlando prefiere para él que se envíe sola. Se mantiene apagada al empezar, por el ruido de un centro, y ResidApp recuerda lo que elija cada persona (apartado 2.2). |
| 2026-12-29 | Detalle 19: el buscador sin IA basta para la ayuda de uso por escrito, enseñando las tres fichas más cercanas como opciones. Se adelanta a la voz, para Auxiliar y Enfermería, visible al principio y con la opción de ocultarla cada persona ([ADR 0024](../decisiones-arquitectura/0024-ayuda-de-uso-por-escrito.md)). |
| 2026-12-30 | La voz dice las cifras, sin nombres, aunque CJ pidió un modo discreto. Lo recomendado era adoptarlo. Pendiente de CJ. |
| 2026-12-30 | Aceptado el ADR 0025. Lo siguiente que se construye es hablar para la ayuda de uso. Lo recomendado era consultar datos escribiendo. |
| 2026-12-30 | La prueba 4, hablar frente a tocar, se hace antes de las consultas de datos y no frena la ayuda hablada. |

### 11.2 Abiertas

Una: la conformidad de CJ con que la voz diga las cifras de Enfermería (apartado 2.4). Las otras que salieron de preparar el ADR las contestó Orlando el 2026-12-30: están en el [ADR 0025](../decisiones-arquitectura/0025-interfaz-operativa-con-voz.md), «Decisiones de Orlando».

Las anteriores las contestó Orlando entre el 2026-12-27 y el 2026-12-29 (apartado 11.1).

### 11.3 Lo que se preguntó a CJ, y lo que contestó

En [preguntar-hablando-cj.html](../pendientes-cj/preguntar-hablando-cj.html), nueve preguntas. Las contestó todas el 2026-12-30. Aquí va el resumen; los textos que fijó están en el ADR 0025.

| Pregunta | Qué se proponía | Qué contestó **[CJ, 2026-12-30]** |
| --- | --- | --- |
| 1.1 Si «¿A quién me falta por cerrar hoy?» se contesta antes de que el cierre sea por turno | Sí, con las frases del apartado 3.4 | Sí, con otras palabras: desde medianoche y contando todos los turnos. A medio plazo, el cierre por turno |
| 1.2 Cuántas cifras seguidas dice en el inicio de Enfermería | Las cuatro primeras (16 segundos) | Tres, en modo privado. El resto, si se pide |
| 1.3 Si los avisos del inicio se dicen antes o después | Nada: depende de cuánto urge cada uno | Antes, si son derivaciones sin cerrar o plazos. Los demás, después |
| 1.4 Si puede decir «lo más urgente» | Que no: las cifras, sin calificarlas | Que no. La prioridad la decide el profesional |
| 1.5 Si dice el aviso de la «Bandeja prioritaria» | Que salga escrito, sin decirlo | Lo mismo |
| 1.6 Si alguna cifra no debe oírse, aunque no lleve nombres | Nada: lo que diga él | Casi todas. Modo discreto de entrada y modo privado para oírlas (apartado 2.4) |
| 2.1 Si su aviso ante una urgencia (ADR 0024) se dice en voz alta | Uno corto en voz alta y el entero en pantalla | Sí, con su propio texto corto. Y una línea siempre visible junto al micrófono: ResidApp no avisa a nadie |
| 2.2 Las frases para cuando no puede contestar | Las del apartado 3.5 y del 4 | Cambia varias |
| 3.1 Con qué palabras lo dirían él y su equipo | Lo escribe él | Una lista larga, que pide contrastar con el equipo. Reconocer una palabra no quiere decir tener el dato |

**Lo que no se le pregunta todavía, y por qué:**

- **Si la IA puede leer datos de residentes para redactar:** la prueba dice que no aporta, y el ADR 0011 se queda como está en ese punto.
- **Qué datos de salud leería «Escuchar»:** hoy no es admisible (apartado 2.4). Se le pregunta si algún día se puede.
- **Qué es «anoche» cuando el turno cruza la medianoche:** hace falta para la segunda tanda, y depende de lo que se decida sobre los turnos.
- **Si en Medicina la voz debe decir que un caso es prioritario** (apartado 3.7): cuando se decida construir Medicina. Qué es «la noche» y «lo que dejé ayer» ya lo ha decidido Orlando.
- **Las preguntas que haya añadido o cambiado** en su copia de la lista, guardada el 2026-12-30: falta leerla y compararla.
- **Lo nuevo:** si está conforme con que la voz diga las cifras de Enfermería (apartado 2.4).

### 11.4 Lo que ha dicho `dpo-residapp`

[Su lectura](../privacidad/voz-operativa-lectura-dpo.md) es un borrador que valida una persona experta antes de usar datos reales. En corto:

- **Admisible con condiciones:** el audio, abrir el micrófono al tocar, contestar sin revisar el texto, enviar lo escrito a un modelo, decir cifras en voz alta, los módulos, los contadores, las preguntas encadenadas, el ensayo y la prueba.
- **No admisible hoy:** que «Escuchar» lea datos de salud (2.4).
- **Que la IA redacte con datos de residentes:** con inventados, sí. Con reales, solo si añade algo que una frase fija no dice, y consultando antes a una persona experta en producto sanitario y en el Reglamento de IA. La prueba ha dicho que no lo añade.
- **El título de la pregunta anterior, al proveedor (3.8), y los modos discreto y privado:** leídos el 2026-12-30 con el ADR 0025. Admisibles con condiciones (su apartado 15).
- **El riesgo que esta propuesta no veía:** contestar sobre otra persona. De ahí salen la regla de la palabra que sobra (3.1) y enseñar de quién son los datos (3.4).
- **Otros canales y agentes de IA externos (8.3), leído el 2026-12-29:** un agente que reciba datos de residentes no es admisible hoy. Sin datos de residentes, admisible con condiciones, pero con su propio ADR. Lo que se prepara ahora no bloquea nada.

## 12. Orden de trabajo

1. **Las decisiones de Orlando:** hechas el 2026-12-27.
2. **`dpo-residapp`:** borrador hecho el 2026-12-27. El ensayo sin IA que iba a la vez se ha saltado (9.1).
3. **La prueba desechable** (9.2). La primera parte, hecha por Orlando el 2026-12-28. De la segunda, Orlando ha probado con su móvil Medicina y Plataforma, y están medidos Azure Speech y la IA que redacta (2026-12-29). Faltan las otras voces, con la hoja informativa y la aceptación por escrito de cada persona, por separado para cada proveedor, antes del 28 de febrero de 2027.
4. **CJ:** contestó su documento el 2026-12-30 (11.3). Ese día guardó también su copia de la lista de preguntas: falta compararla con la de Orlando y revisar el catálogo.
5. **Un ADR nuevo,** que amplía el 0009, el 0011, el 0015, el 0022 y el 0023, recoge el apartado 8.1, la regla del 8.3 (cada canal nuevo se decide aparte) y las condiciones de la lectura de `dpo-residapp`, y escribe sus excepciones: contestar sin revisar el texto y no auditar cada pregunta. Que la IA lea datos de residentes no entra. Aceptado por Orlando el 2026-12-30: [ADR 0025](../decisiones-arquitectura/0025-interfaz-operativa-con-voz.md).
   **Aparte, y antes [Decidido, 2026-12-29]:** la ayuda de uso por escrito tiene su propio ADR, el 0024, y CJ contestó ese día sus cinco preguntas: los textos y las señales que hacen salir el aviso están en `src/ResidApp.Web/Pregunta/`. No espera a los pasos 3 a 5.
6. **Construir,** solo con el ADR aceptado por Orlando, en cambios pequeños: primero la ayuda de uso, después las consultas de datos con frase fija y, al final, las preguntas encadenadas. Medicina, Plataforma y las aplicaciones nativas, cada una con su propia decisión.

## 13. Qué no he hecho

- **No he construido nada en ResidApp.** La prueba desechable es una página aparte.
- **Solo hay medidas con la voz de una persona,** en un móvil, sin ruido y con residentes inventados (9.2). Las demás cifras de ese apartado son de frases escritas y de una voz de ordenador; lo marcado como estimado es un cálculo.
- **La lectura de `dpo-residapp` es de un agente de IA.** Falta que la valide una persona experta.
- **No he leído la copia de CJ de la lista de preguntas por perfil,** que guardó el 2026-12-30.
- **El botón solo se ha dibujado encima de 24 pantallas de ResidApp,** en local y sin cambiar el programa. El panel, no: solo lo he visto en la página de la prueba. Antes de darlos por buenos hay que recorrer todas las pantallas, en claro y en oscuro, y comprobar en un móvil de verdad que el botón no se pone sobre el campo en el que se escribe.
- **Las frases de ejemplo son propuestas.** Las cifras que llevan («3 de tus 12») son inventadas.
- **El apartado 8.3 es un análisis sobre el papel.** No se ha probado ningún agente externo ni ningún servidor MCP. Lo comprobado el 2026-12-29 en el código (`main`, en `8c6bed7e`) es solo cómo se entra hoy y cómo se comprueban los permisos.
- **Fuera de este trabajo, he visto tres cosas que no he tocado:** la tarjeta de «Mis residentes» no dice que una persona está ingresada (corregido el 2027-01-01); y dos frases de la Guía de Administración sobre la planificación de equipos (ADM-43 y ADM-44) no coinciden con lo que hace la pantalla. Conviene mirarlas aparte.
