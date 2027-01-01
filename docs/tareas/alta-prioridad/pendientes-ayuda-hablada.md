# Ayuda hablada para Auxiliar y Enfermería: plan

**Estado (2027-01-01): los cuatro cambios, hechos. Encendida en la web de desarrollo desde ese día, solo en la Residencia Los Almendros.** Lo que falta está en «Resultado en la web de desarrollo». Es el paso 1 del [ADR 0025](../../decisiones-arquitectura/0025-interfaz-operativa-con-voz.md), que Orlando aceptó el 2026-12-30. Si algo no coincide, manda el ADR.

## Qué podrá hacer la persona

Marta, enfermera, toca «Pregunta a ResidApp». El panel se abre escuchando. Pregunta «¿cómo paso un seguimiento al turno que entra?» y toca «Parar y enviar». Suena un pitido. Lo que ha entendido queda escrito en el recuadro, por si hay que corregirlo, y debajo salen hasta tres fichas de la Guía. La voz dice cuántas hay. Marta toca la suya y oye el primer paso; con «Siguiente», el segundo.

Quien prefiera escribir lo hace como hoy. En un centro sin el módulo de voz no cambia nada.

## Qué no entra

Consultas de datos, preguntas encadenadas, «Enviar al callar», otros perfiles y que la IA redacte.

## Lo que se aprovecha y lo que falta

| Pieza | Hoy | Qué hay que hacer |
|---|---|---|
| Panel, buscador, señales de urgencia y textos de CJ | Hechos (`AyudaController`, `AyudaDeUso`, `SenalesClinicas`) | Que la pregunta hablada entre por el mismo camino que la escrita |
| Pasar la voz a texto | Lo hace `PreguntaVoz`, con la clave de Documentos de CJ | Un cliente con su propia clave (`IA__Ayuda__ApiKey`) y la dirección europea fija. Se comparte el código, no la clave. Plazo corto y sin reintento |
| Grabar | `dictado.js`, atado a «Registrar cambio» | Un grabador para el panel, con sus propias reglas: 15 segundos y, al llegar, borrar |
| Leer en voz alta | Solo en la página de Documentos de CJ | Llevarlo al panel, paso a paso |
| Módulo de voz | **No mira qué versión de la ficha aceptó el centro** | Hablar exige la versión 2. El dictado sigue con la 1 |
| Ajuste de desarrollo que activa todos los módulos | Enciende el dictado en centros sin configurar | **No vale para hablar:** hace falta que Plataforma lo active en ese centro |

## Cambios, de uno en uno

Cada uno es un PR. Se pueden desplegar sin que se note: sin la clave nueva, no aparece el micrófono.

### 1. El servidor

- La entrada `POST /Ayuda/Hablar`: audio dentro, respuesta fuera, sin guardar nada. Lo que se dice y lo que se enseña van por separado.
- Antes de enviar el audio comprueba, por este orden: sesión, perfil Auxiliar o Enfermería, módulo activo con la ficha 2 y clave puesta. Si algo falta o no se puede leer, no sale nada.
- Límite por cuenta y tope al día, en memoria. Tamaño máximo acorde con 15 segundos.
- Las frases nuevas de CJ: para quien pide registrar algo, para cuando no se entiende y la corta ante una urgencia. Si se pregunta por un dato («¿qué tengo pendiente?»), dice que solo ayuda a usar ResidApp y que ese dato se mira en la pantalla.
- Reconocer «ResidApp» por cómo suena. El vocabulario que dio CJ es casi todo para consultar datos: aquí solo sirve para reconocer esas preguntas y decir que todavía no se contestan.
- La ficha de privacidad del módulo, versión 2, y la prueba `AislamientoIaTests` con el uso nuevo, citando el ADR.

### 2. La pantalla

- El botón flotante, con el diseño de Orlando (`docs/producto/voz-operativa-propuesta.md`, apartado 2.1): disponible, escuchando, consultando y respondiendo, cada uno con su icono y su texto. El estado se repite dentro del panel, que en el móvil puede tapar el botón. El quinto, «respuesta privada», llega con las consultas de datos. «Consultando» es amarillo suave y «Callar», rosa: lo decidió Orlando el 2026-12-30 al ver las capturas, para que los estados se distingan, aunque en el resto de ResidApp el ámbar quiera decir «pide atención». Capturas a Orlando antes de darlo por bueno.
- «Parar y enviar», «Descartar» y «Escribir». Cerrar el panel, cambiar de pantalla, ocultar la página o bloquear el aparato borran lo grabado.
- Siempre a la vista: «No digas nombres de personas», que la voz va a Mistral y «ResidApp no avisa a nadie en caso de emergencia».
- La voz que lee: primero el aviso, si lo hay. «Callar», «Repítemelo» y «Siguiente».
- Dos preferencias en el aparato: abrir el panel para escribir y no leer en voz alta.
- En «Registrar cambio» se abre para escribir, y nunca graban a la vez el dictado y el panel.

### 3. Los documentos

- `antes-de-datos-reales.md`. La página de privacidad y el procedimiento de corte van ya en el cambio 1: el ADR pide actualizarlos antes de desplegar cada paso.
- Guía, Manual y guía 1 de CJ, tras consultar a `doc-usuario-residapp`.
- Revisión de `qa-revisor-residapp`, y otra de `dpo-residapp` sobre lo ya construido.

### 4. Encenderlo en la web de desarrollo

1. Orlando crea en Mistral un espacio de trabajo y una clave propios, con un tope de gasto, y la pone en Azure. Se le guía paso a paso; la clave no pasa por el chat.
2. CJ recibe el aviso corto sobre su voz y contesta que está de acuerdo. Aceptó por mensaje el 2026-12-30, sin haber leído todavía ese aviso.
3. Plataforma activa el módulo con la ficha 2 en la Residencia Los Almendros, y solo allí. Se enciende para todas sus cuentas de Auxiliar y Enfermería: antes se comprueba que solo son de Orlando y CJ. El formulario obliga a marcar las cuatro condiciones de la ficha y hoy no se cumple ninguna; se usa la referencia de anexo `PRUEBAS-DEV` y se anota que esas marcas no prueban nada.
4. Claude lo recorre con una voz de ordenador; después, Orlando con su móvil.

## Resultado en la web de desarrollo (2027-01-01)

- **Encendida** con su propia clave de Mistral, que caduca el 2027-06-30, y con el módulo activado con la ficha 2 hasta el 2027-04-30. Orlando confirmó ese día que las cuentas de Auxiliar y Enfermería de ese centro solo las usan él y CJ. CJ recibió el aviso sobre su voz y contestó por escrito que está de acuerdo.
- **Con voz de ordenador** (`recorrido-ayuda-hablada-dev.js`), cuatro preguntas de Enfermería: las cuatro bien entendidas, con la ficha, el aviso o la frase que tocaban. Tres tardaron unos 0,5 segundos desde «Parar y enviar» y una, 3,1; no se ha mirado por qué.
- **Con la voz de Orlando,** en su móvil (Samsung con Chrome, sin auricular), siete preguntas con la cuenta de Enfermería. Según él, texto y respuestas bien en todas, suena el pitido, la voz lee sola y ninguna pasó de 3 segundos. En el registro técnico, las siete con respuesta de Mistral, en 0,3 a 1,5 segundos, sin contar el envío desde el móvil. Son pocas para dar por cumplida la meta.

**Falta:**

- **Auricular Bluetooth.** La voz se calla cuando el navegador avisa de que ha cambiado un aparato de sonido (`devicechange`), para que al quitar el auricular no siga por el altavoz. Algunos podrían avisar también al soltar el micrófono, y eso cortaría la lectura.
- **iPhone con Safari,** por si la voz no suena sola tras la espera.
- **La prueba 16 de la guía 1,** que hace CJ.
- **Las 74 dudas ya medidas, dichas por una voz de ordenador,** frente al resultado de escribirlas.

## Cómo se comprueba

- **Automático:** cada motivo para no enviar el audio, uno a uno; que con la ficha 1 sigue el dictado y no la voz; que a Mistral solo van modelo, idioma y audio; que ni el audio ni el texto quedan en registros o en la base; que la urgencia va siempre la primera; y que un fallo no se confunde con no haber entendido.
- **En un navegador de verdad:** claro, oscuro, 375 puntos de ancho y teclado, en todas las pantallas de los dos perfiles. Que el micrófono se apaga en cada forma de salir.
- **En el móvil de Orlando:** con auricular y sin él. La meta es que 9 de cada 10 preguntas enseñen las fichas en 3 segundos o menos.
- **Si encuentra la ficha:** las 74 dudas ya medidas, dichas por una voz de ordenador, frente al resultado de escribirlas.

## Decisiones de Orlando (2026-12-30)

1. **El modelo que elige la ficha no entra al principio.** A Mistral solo va el audio y no hace falta leer los nombres de los residentes. El buscador pone la ficha buena entre las tres primeras en 34 de 42 dudas normales y en 21 de 32 rebuscadas, medido con frases escritas. Se añade si la prueba con voz sale floja.
2. **Sin cambios en la base de datos.** Quedan para antes de un centro real, con su script: contar el uso por centro, un tope que no se pierda al reiniciar, activar la voz por perfil y «Enviar al callar».
3. **Pantalla, aceptada con las capturas:** «Consultando» en amarillo y «Callar» en rosa.
4. **Si se pregunta por un dato,** la voz dice: «Solo te ayudo a usar ResidApp. Los datos del turno y de los residentes, míralos en la pantalla.» Se cambiará cuando lleguen las consultas de datos.
5. **Escucha desde el primer toque,** también la primera vez en cada aparato. La revisión de privacidad sugería esperar a un «Entendido»; se descartó, porque el aviso está siempre a la vista y nada se envía hasta tocar «Parar y enviar».
6. **«No era eso» y «¿Qué más?» se aplazan** a las consultas de datos: en la ayuda de uso repetirían lo que ya hacen las tres fichas y el recuadro.
7. **Si no se puede leer si el centro tiene la voz,** el botón queda como el de la ayuda escrita, sin aviso. Es una excepción a la norma de los fallos de lectura: no es un dato asistencial, no se pierde nada y el aviso saldría en todas las pantallas.

## Riesgos

- **El modelo de voz se retira el 2027-04-30** y hoy no hay sustituto que sirva. Cambiarlo es poco código, pero hay que comprobar sus condiciones con Mistral y volver a medir. Sin sustituto, la voz se apaga.
- **iPhone:** en Safari, la voz que lee puede no sonar sola tras esperar la respuesta. Se prueba pronto, en el cambio 2; si no suena, queda el botón «Escuchar».
- **Que hablar encuentre peor que escribir,** por errores al pasar la voz a texto.
