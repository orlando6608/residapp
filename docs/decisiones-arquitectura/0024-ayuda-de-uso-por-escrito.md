# ADR 0024 — Ayuda de uso por escrito para Auxiliar y Enfermería, sin IA

Estado: **aceptada** (2026-12-29, decisión de Orlando; propuesta el mismo día). CJ escribió las frases de los apartados 3 y 5 y dijo qué señales las hacen salir ese mismo día: ya puede llegar a la aplicación, con datos de prueba. **Con residentes de verdad, no hasta que la dirección médica o de enfermería valide los textos** ([antes-de-datos-reales.md](../privacidad/antes-de-datos-reales.md), 34). **Ampliado (2026-12-30) por el [ADR 0025](0025-interfaz-operativa-con-voz.md)**, preguntar hablando y consultar datos para Auxiliar y Enfermería, sin construir: añade la voz a esta ayuda y, después, las consultas de datos.

- **Propuesta de producto de la que sale:** [voz-operativa-propuesta.md](../producto/voz-operativa-propuesta.md), apartados 2.1, 2.3, 3.2, 3.5 y 7.
- **Lectura de protección de datos:** [voz-operativa-lectura-dpo.md](../privacidad/voz-operativa-lectura-dpo.md), apartado 13, hecha sobre este ADR: admisible con condiciones, ya recogidas aquí. Borrador del agente `dpo-residapp`, sin validar por una persona experta.
- **No cambia** el [ADR 0011](0011-arquitectura-ia.md) (IA), el [0022](0022-pregunta-a-residapp.md) ni el [0023](0023-pregunta-a-residapp-con-ia.md) («Pregunta a ResidApp» en Documentos de CJ).

Etiquetas: **[Hecho]** verificado en el repositorio; **[Decidido]** lo fijó Orlando; **[Medido]** en la prueba desechable; **[Propuesta]** de ingeniería; **[CJ, 2026-12-29]** lo escribió o lo decidió él, y no se cambia sin él.

## Contexto

La interfaz operativa con voz iba a tener un solo ADR, después de terminar la prueba y de preguntar a CJ. El 2026-12-29 Orlando decidió adelantar la parte que no depende de nada de eso: preguntar **escribiendo** cómo se hace algo en ResidApp. No usa micrófono, ni IA, ni datos de residentes.

Hoy, para resolver una duda hay que ir al pie de la página, abrir la Guía por perfil y buscar la ficha, lo que obliga a dejar la pantalla en la que se estaba **[Hecho]**.

El buscador que se propone se midió con frases escritas por quien no había visto sus reglas: pone la ficha correcta entre las tres primeras en 34 de 42 dudas normales y en 21 de 32 dichas de forma rebuscada, de Auxiliar y de Enfermería **[Medido, 2026-12-29]**. Con las palabras de la calle, la buena puede salir la tercera: es lo que pasa con «¿Cómo apunto que ha comido poco?». Orlando dio la búsqueda por suficiente para esta parte con esas dos cifras a la vista **[Decidido]**; ese ejemplo se comprobó después.

## Decisión

1. **Qué hace y para quién [Decidido].** En las pantallas de Auxiliar y de Enfermería, un botón abre un panel sin salir de donde se está. La persona escribe su duda y salen, como mucho, **tres fichas de la Guía**, con su título, lo que hace falta antes y sus pasos. Se presentan como opciones («¿Es alguna de estas?»), sin dar ninguna por buena.
2. **De dónde sale la respuesta.** De las fichas ya escritas (`src/ResidApp.Web/Guia/`): las del perfil activo y las comunes, filtradas en el servidor. La aplicación no redacta nada. Se usa el buscador ajustado de la prueba; el de Documentos de CJ no cambia **[Propuesta]**. Si ninguna ficha se parece, lo dice y enlaza la Guía.
3. **Lo clínico no se contesta.** Antes de buscar, unas reglas por palabras reconocen quien pide un consejo («¿es grave?», «¿le doy paracetamol?») y sale una frase fija. El panel lleva además, siempre a la vista, que la ayuda no valora síntomas ni indica tratamientos. Las frases, y qué señales las hacen salir, son de CJ **[CJ, 2026-12-29]**:
   - **Una señal de alarma** (los seis motivos prioritarios del Auxiliar y las que añadió) saca primero el aviso de avisar ya. Ninguna ficha ni preguntar «cómo» o «dónde» lo quita. Recuerda, no clasifica: sale también con «no se ha caído» o «se cayó ayer».
   - **Si no hay señal y ninguna ficha encaja,** sale un recordatorio breve, sin color de alarma, y debajo las fichas parecidas. Sale en 31 de las 74 dudas de uso medidas; a cambio, casi ninguna frase urgente se queda sin nada.
   - **Lo que se dice de un aparato no cuenta** («no responde el botón de guardar»), pero ante la duda el aviso sale: uno de más molesta y uno de menos puede hacer daño **[Propuesta]**.
   - **Las reglas pueden no reconocer una pregunta:** entonces solo salen fichas ya escritas, nunca un consejo, y la frase fija sigue a la vista. Se comparan por cómo suenan las palabras, para que valgan con faltas de ortografía **[Propuesta]**.
4. **No consulta datos.** «¿Qué tengo pendiente?» no se contesta con datos: el panel dice que explica cómo se usa la aplicación.
5. **Qué se envía y qué se guarda: nada fuera y nada guardado.**
   - La pregunta va del navegador al servidor de ResidApp por `POST`, con el token anti-CSRF, nunca en la dirección de la página, y la respuesta lleva `Cache-Control: no-store`.
   - No se manda a ningún proveedor. Una prueba vigila que este camino no use `ResidApp.IA`.
   - ResidApp no guarda ni anota la pregunta: ni en la base, ni en sus registros, ni en el navegador. Los registros técnicos del servidor pueden anotar que se llamó a la ayuda (dirección, hora, IP y navegador), nunca el texto; un error tampoco lo incluye.
   - El recuadro lleva `autocomplete="off"` y `spellcheck="false"`, se vacía al cerrar el panel y solo envía por `POST`, también si falla el JavaScript. El teclado del aparato, incluido su micrófono, queda fuera del control de ResidApp.
   - No hay contadores ni línea de auditoría: no se lee ningún dato de residentes, y contar por persona sería vigilar su trabajo.
   - Como mucho, 600 caracteres por pregunta, y un límite de peticiones por cuenta.
   - Junto al recuadro, un aviso de que escribir ahí no registra nada ni avisa al equipo, y de que no se incluyan datos personales **[CJ, 2026-12-29]**. Ya no afirma que nadie lo lea.
6. **El botón [Decidido, 2026-12-28 y 2026-12-29].** Flotante, abajo a la derecha, por encima de la barra que «Registrar cambio» y la escala de Barthel llevan pegada abajo; en esas dos, solo el icono. Las páginas dejan sitio al final para que no tape nada. No sale al imprimir ni con un diálogo abierto. **Sin micrófono en el icono** mientras no se pueda hablar: lleva un bocadillo **[Decidido, 2026-12-29]**.
7. **Se puede ocultar [Decidido, 2026-12-29].** Sale visible al principio. Cada persona lo oculta y lo vuelve a mostrar desde el menú de la cabecera. Se guarda en ese navegador solo al ocultarlo, y se borra al volver a mostrarlo: en una tableta compartida, ocultarlo no se lo quita a los demás **[Propuesta]**. La clave lleva un código interno de la cuenta, nunca el usuario, el nombre, el correo, el centro ni el perfil, y tampoco un resumen del usuario que se pueda adivinar. Si el navegador no deja guardar, el botón sale visible.
8. **Es base [Decidido].** Lo tienen todos los centros, sin módulo que activar y sin interruptor por centro.
9. **Si falla,** el panel dice «No se ha podido buscar. Vuelve a intentarlo.» y enlaza la Guía. No lo confunde con no haber encontrado nada.
10. **Sin cambios en la base de datos.**

## Qué no autoriza

El micrófono, la voz que contesta, que un modelo elija la ficha o redacte, las consultas de datos, otros perfiles, los contadores de uso ni guardar preguntas. Todo eso espera a la prueba, a CJ y a otro ADR.

CJ propuso además un botón fijo, «Está pasando ahora», con el teléfono y el protocolo del centro, que no dependiera de las palabras. **Orlando lo descartó el 2026-12-29.** Queda abierto el hueco que señaló CJ: si la señal no se reconoce, solo están la frase fija de arriba y, si ninguna ficha encaja, el recordatorio.

Quedan para después, dentro de este: los botones «Abrir …» y que el panel recuerde por qué paso se iba al cambiar de pantalla.

## Consecuencias

- **Se construye en dos cambios:** primero el buscador por perfil y su respuesta en el servidor; después el botón, el panel y ocultarlo.
- **Pruebas:** cada perfil recibe solo sus fichas y las comunes; otro perfil y quien no ha entrado no llegan; las frases clínicas salen antes que las fichas; el fallo se distingue de «no encontrado»; la pregunta no aparece en los registros de la aplicación ni en la base; nada llama a la IA. Las frases medidas en la prueba se guardan como prueba automática, para que un cambio en la Guía no empeore el buscador sin que se note. En un navegador real: claro, oscuro, 375 puntos de ancho, teclado y todas las pantallas de los dos perfiles.
- **Privacidad:** la página de privacidad y `docs/privacidad/politica-privacidad-portal.md` dicen hoy que la única preferencia guardada es el tema: se corrigen en el mismo cambio que el botón.
- **Documentación:** la Guía, el Manual y la guía de pruebas de CJ, tras consultar a `doc-usuario-residapp`.
- **La voz lo reutiliza:** el botón y el panel son los de la propuesta.

## Riesgos

- **Que alguien pregunte aquí en lugar de avisar.** Es el más serio. Por eso la frase fija va siempre a la vista y el aviso sale por delante de las fichas. **El aviso falla:** en 200 frases inventadas por quien no había visto las reglas, y antes de corregir lo que se vio con ellas, salió con 63 de las 90 que podían ser urgentes; con otras 17 salió solo el recordatorio, y con 10 no salió nada o salió solo el de los tratamientos **[Medido, 2026-12-29]**. No están escritas por personal de un centro. Avisó de más en 14 de 80 dudas de uso.
- **Que alguien cuente aquí un maltrato o una idea de muerte y no se entere nadie más.** Es así a propósito: no se guarda, no se cuenta qué aviso ha salido y no se envía nada. Cambiarlo pide otro ADR y otra lectura de protección de datos.
- **Que alguien crea que ha dejado algo registrado** por escribirlo aquí. Lo dice el aviso junto al recuadro.
- **Que salga la ficha equivocada.** Pasa en 1 de cada 5 dudas normales y en 1 de cada 3 rebuscadas: por eso son opciones.
- **Que el botón estorbe.** Se puede ocultar.

## Cuándo se vuelve a leer

Si entra otro perfil, si se guarda o se cuenta algo, si el texto sale de ResidApp, si contesta con datos o si se le añade voz o IA.
