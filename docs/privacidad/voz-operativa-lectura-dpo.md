# Interfaz operativa con voz (Auxiliar y Enfermería): primera lectura de protección de datos

**BORRADOR del agente `dpo-residapp`, 2026-12-27. Lo valida una persona (delegado de protección de datos real o abogado) antes de usar datos reales.**

## Qué es y qué no es este documento

- Es una **segunda lectura experta** de [voz-operativa-propuesta.md](../producto/voz-operativa-propuesta.md), que no está construida ni autorizada.
- **No es** un dictamen ni la designación de un delegado de protección de datos (la persona con independencia y conocimientos acreditados de los arts. 37 a 39 del RGPD). El centro piloto la necesitará igualmente.
- **No autoriza** construir, encender nada ni usar datos reales.
- No lee los apartados 3.7 (conversación de ejemplo) y 8.2 (aplicación pequeña de voz) de la propuesta.

**Etiquetas.** **[Comprobado]**: leído hoy en el repositorio o en el texto de la norma. **[Interpretación]**: mi criterio, discutible. **[Sin comprobar]**: no lo he podido confirmar.

**De dónde salen las normas.** De `normativa-local/` (comprobación del 2026-12-23): RGPD consolidado a 2016-05-04; LOPDGDD, LSSI, Estatuto de los Trabajadores, Llei 32/2010 y RD 311/2022 (texto del BOE); Reglamento de IA consolidado a 2026-07-27; Reglamento de productos sanitarios consolidado a 2026-11-09; guía MDCG 2019-11 rev.1; directrices 02/2021 del CEPD sobre asistentes de voz; lista de la AEPD de tratamientos que exigen evaluación de impacto. Un texto consolidado no es la versión oficial.

**Lecturas anteriores que aplican y no repito:** [dictado-enfermeria-lectura-dpo.md](dictado-enfermeria-lectura-dpo.md), [preguntar-a-residapp-lectura-dpo.md](preguntar-a-residapp-lectura-dpo.md), [dictado-proveedor-mistral-vs-azure-lectura-dpo.md](dictado-proveedor-mistral-vs-azure-lectura-dpo.md), [dictado-modelos-fijos-lectura-dpo.md](dictado-modelos-fijos-lectura-dpo.md), [ficha-modulo-dictado-voz.md](ficha-modulo-dictado-voz.md), [procedimiento-corte-global-dictado.md](procedimiento-corte-global-dictado.md) y [antes-de-datos-reales.md](antes-de-datos-reales.md).

## Palabras

| Palabra | Qué quiere decir |
| --- | --- |
| Responsable | Quien decide para qué y cómo se usan los datos. En un centro, la residencia. |
| Encargado y subencargado | Quien trata los datos por cuenta del responsable (ResidApp) y la empresa que este usa a su vez (Mistral, Microsoft). |
| Base jurídica | El motivo que la ley admite para tratar un dato (arts. 6 y 9 del RGPD). |
| Categoría especial | Datos más protegidos; aquí, los de salud (art. 9). |
| Evaluación de impacto (EIPD) | Análisis de riesgos escrito, obligatorio antes de ciertos tratamientos (art. 35). |
| Retención cero | El proveedor no conserva lo que recibe una vez contestado. |
| Seudonimizado | Sin nombre, pero atribuible a una persona con información adicional. Sigue siendo dato personal. |
| Singularización | Reconocer a alguien sin nombre porque el dato solo puede ser suyo («la única caída de anoche»). |
| Producto sanitario | Programa o aparato que su fabricante destina a un fin médico (Reglamento (UE) 2017/745). |

## Resumen

**La propuesta es admisible con condiciones, salvo una parte:** que «Escuchar» lea datos de salud **no es admisible hoy** en los aparatos donde no se pueda garantizar que la voz es local, como Chrome para Android.

**El riesgo principal** es el audio grabado en planta: sale hacia el proveedor con lo que se haya oído (un nombre, la voz de un residente o de una visita) antes de que nada pueda filtrarlo. Se reduce; no se elimina.

**El segundo, que la propuesta no ve del todo, es contestar sobre otra persona.** Si alguien nombra a un residente y las reglas reconocen las demás palabras, la aplicación contestaría con la cifra de todos o, peor, con los datos de la persona que esté abierta en pantalla (pregunta 3).

| N.º | Pregunta | Veredicto |
| --- | --- | --- |
| 1 | Audio al proveedor desde un centro | Admisible con condiciones |
| 2 | Micrófono al tocar el botón; tope de tiempo | Admisible con condiciones |
| 3 | Contestar sin revisar la transcripción | Admisible con condiciones |
| 4 | Lo escrito también a un modelo, con el módulo | Admisible con condiciones |
| 5 | Cifras en voz alta | Admisible con condiciones |
| 5 | «Escuchar» datos de salud | **No admisible hoy** donde la voz no sea comprobadamente local |
| 6a | IA que redacta, con residentes inventados | Admisible con condiciones |
| 6b | La misma, con datos reales | Admisible con condiciones, solo si añade algo que una frase fija no dice; consultar antes a una persona experta |
| 7 | Reparto en módulos y clave del proveedor | Admisible con condiciones |
| 8 | Registro del uso | Admisible con condiciones |
| 9 | Preguntas encadenadas | Admisible con condiciones |
| 10 | Prueba desechable | Admisible con condiciones; hoy no están cumplidas |
| 11 | Ensayo sin IA | Admisible con condiciones ligeras |

**Lo que bloquea.** El ensayo: casi nada. La prueba: aceptación escrita de cada voz, decidir dónde se guardan las grabaciones, el contrato de Microsoft si entra Azure, un modelo de voz cubierto por la retención cero y no analizar transcripciones ajenas con una cuenta sin contrato. Construir: un ADR nuevo y la regla contra contestar sobre otra persona. Datos reales: contrato con Mistral que cubra salud, evaluación de impacto, información a personal, residentes y visitas, y validación experta.

**Otros canales y agentes de IA externos (2026-12-29):** hoy no, si reciben datos de residentes (apartado 14).

---

## 1. El audio de la pregunta enviado desde un centro

**Admisible con condiciones.** Hoy no, porque faltan.

**Qué datos son.**

- **La voz de quien pregunta** es dato personal (art. 4.1). No es categoría especial mientras no se use para identificar (arts. 4.14 y 9.1). El CEPD recuerda que la voz es «intrínsecamente biométrica» y que la excepción del art. 9 hace falta cuando se trata para identificar (directrices 02/2021, apartado 31).
- **El contenido** puede llevar datos de salud de residentes: art. 9.2.h con el secreto del art. 9.3, y disposición adicional 17.ª.1.c de la LOPDGDD (Ley 41/2002). **[Interpretación]**
- **Las voces ajenas** (residentes, familiares, visitas) no son necesarias para contestar. El CEPD las llama usuarios accidentales: sin base, lo recogido por accidente «deben suprimirse» (apartado 30), y hay que informarles «a más tardar, en el momento del tratamiento» (apartado 59).

**Base para la voz del personal.** En un centro privado, ejecución del contrato (art. 6.1.b) o interés legítimo (6.1.f); en uno público, misión de interés público (6.1.e), porque la letra f) no vale para autoridades públicas. **No el consentimiento**: considerando 43, hay un «desequilibro claro» (así en el texto oficial) entre empleada y empleador. La fija la persona experta.

**El nombre dicho al preguntar.** Lo decidido (no se nombra a nadie) cumple la minimización (art. 5.1.c), pero es una norma para las personas, no una medida técnica. El riesgo que queda solo se asume con garantías en el proveedor.

**Condiciones.**

1. Contrato con Mistral que cubra datos de salud por escrito, sin entrenamiento, retención cero y modelo que no sea de vista previa (art. 28.3 y 28.4). Son las condiciones ya pendientes del dictado.
2. Autorización del centro para este uso y para Enfermería (arts. 28.2 y 28.3.a). La del dictado de Auxiliar no vale para preguntar.
3. Escribir siempre como alternativa, sin consecuencias para quien no quiera grabar su voz.
4. Aviso «No digas nombres» visible mientras escucha; grabación corta; «Descartar».
5. A Mistral solo van modelo, idioma y audio, como en el ADR 0022. **Nunca** nombres de residentes como vocabulario de contexto para mejorar el reconocimiento, ni separación de hablantes.
6. No identificar a nadie por la voz ni inferir emociones (Reglamento de IA, art. 5.1.f, en el trabajo).
7. Información: al personal, a residentes y representantes, y un **cartel para visitas y familias**.
8. Si el micrófono es el del móvil personal, criterios escritos de uso (LOPDGDD, art. 87.3, que habla de dispositivos «puestos a su disposición por el empleador»; si alcanza al móvil propio está **[Sin comprobar]**).

## 2. El micrófono al tocar el botón, y el tope de tiempo

**Admisible con condiciones, las dos cosas.**

**Abrir el micrófono al tocar.** Acceder al micrófono es acceder al aparato. La LSSI (art. 22.2) no pide consentimiento cuando es «estrictamente necesario, para la prestación de un servicio de la sociedad de la información expresamente solicitado por el destinatario»; el CEPD aplica esa excepción a la ejecución de lo que pide el usuario (apartado 29). Para que sea «expresamente solicitado», **la persona tiene que saber que ese botón graba**.

- El nombre y el icono del botón (sin decidir, apartado 2.1) deben decir que se abre el micrófono, al menos en un centro con módulo de voz.
- El estado se dice **desde que se pide el micrófono**, no solo cuando ya se puede hablar: «Abriendo el micrófono…» y después «Escuchando…». El dictado ya lo hace así (`wwwroot/js/dictado.js:76`); el apartado 2.2 de la propuesta solo prevé «Escuchando…».
- Nada sale sin tocar «Parar y enviar». «Escribir», «Descartar», cerrar, cambiar de pantalla, ocultar la página o bloquearla cortan las pistas del micrófono y borran lo grabado.
- **Recomendado** (art. 25.2, protección por defecto): que cada persona pueda dejar el panel abriéndose para escribir en su aparato. No cambia lo decidido: es una preferencia individual.

**El tope.** Borrar sin ofrecer el envío es **mejor** que lo de hoy (arts. 5.1.c y 25.2). Condiciones: decir «Se ha borrado lo grabado», cortar las pistas, tope corto en el aparato y límite de tamaño bajo en el servidor (un tope de tamaño no es un tope de duración: ADR 0022, apartado 2).

**Fuera de esta propuesta, apuntado:** el dictado actual, al llegar a su tope, se para **y envía solo** (`dictado.js:91` y `103`). Conviene revisarlo con el mismo criterio.

### Añadido el 2026-12-28: que se envíe sola al callar

**Respuesta del mismo agente a una pregunta de Orlando. BORRADOR, igual que el resto.** La idea: la página mide el volumen en el propio aparato y envía sola la pregunta cuando la persona lleva callada alrededor de un segundo y medio. Tocar sigue sirviendo para acabar antes.

**Admisible con condiciones y apagada por defecto.** «Nada sale sin tocar «Parar y enviar»», más arriba, no es una exigencia legal: es una medida de este documento, y se puede sustituir por las de abajo.

- **[Comprobado]** El RGPD pide medidas «apropiadas» al riesgo (arts. 25.1 y 32), minimización (5.1.c) y seguridad (5.1.f); no habla de toques. La LSSI (art. 22.2) permite acceder al aparato si es estrictamente necesario para un servicio «expresamente solicitado». Las directrices 02/2021 del CEPD admiten activar con un botón (apartado 17), advierten que es «muy poco probable» que una activación accidental quede exenta (30) y piden suprimir lo captado sin base (110).
- **El riesgo principal** es enviar lo que dicen residentes o familias con el micrófono abierto sin querer. Un umbral de volumen no distingue voz de ruido ni quién habla: «no enviar si no se ha oído voz» no protege si alguien habla cerca.

**Imprescindible para usarla en planta [Interpretación]:**

- Apagada por defecto. Es lo que mejor encaja con el art. 25.2, que no lo dice de este caso.
- La permite el centro, que es el responsable, y la elige cada persona en su cuenta, no en la tableta compartida. No hace falta un módulo aparte.
- Aviso antes de activarla («se envía al callar, y puede recoger a quien hable cerca»), visible también al escuchar, y una señal al enviar.
- Si nada supera el umbral en 3 o 4 segundos, se borra.
- Tope corto, de unos 15 segundos, que borra y nunca envía.
- «Descartar» grande. Ocultar la página, bloquear el aparato o cambiar de pantalla borra lo grabado.
- El micrófono no se vuelve a abrir solo tras la respuesta.
- Antes, medir los envíos involuntarios con conversación de fondo, con un máximo fijado de antemano. Y recogerlo en la evaluación de impacto, la ficha del módulo y el ADR.

**Recomendable:** un segundo de «Enviando…» con «Descartar» a la vista, que no sirve si el aparato está abandonado; y contar, sin cuenta ni contenido, los envíos por silencio y los descartes.

**En la prueba desechable** se puede añadir sin cambios de fondo: sin otras personas, televisión ni radio con conversaciones; las dos formas identificadas, y el toque por defecto; y, si se graba a otra persona, borrar en el acto también lo guardado.

**Medir el volumen en el aparato** no plantea nada relevante si solo se compara el nivel mientras el micrófono está abierto por un toque, sin guardar, enviar ni anotar la medida. No es identificación biométrica. No se puede derivar de ello quién habla ni su estado de ánimo, ni escuchar antes del toque.

**[Sin comprobar]:** criterios de la AEPD o de la APDCAT sobre este punto, y si el umbral funciona con el ruido de una planta. Las cifras de segundos son propuestas del agente, sin norma detrás. **Qué validar con una persona experta:** si el riesgo de voces ajenas es asumible con el cierre automático.

## 3. Contestar sin revisar la transcripción

**Admisible con condiciones.** No es una decisión automatizada sobre una persona (art. 22): solo se lee. El riesgo es de exactitud (art. 5.1.d) y de dato de la persona equivocada.

**Condiciones.**

1. Solo consultas del catálogo cerrado y fichas. Nunca guardar ni marcar nada (tampoco «leída»).
2. **Las reglas rechazan lo que no conocen.** Una pregunta solo encaja si todas sus palabras con significado son de esa pregunta. Si sobra una (un nombre, «habitación 12», «de la noche»), es duda: no se contesta. Hoy el catálogo de la página de pruebas ya hace algo así en dos de sus tres preguntas (`Pregunta/CatalogoDocumentosCj.cs:71`, **[Comprobado]**). Sin esta regla, la frase del apartado 3.5 de la propuesta («la respuesta es la de no reconocida») no es cierta: «¿Tiene Fulana cita hoy?» encajaría con «cita hoy» y se contestaría con la cifra de todos.
3. **Con una persona abierta**, la respuesta enseña arriba de quién son los datos, y una pregunta con palabras de más no se contesta. Si no, preguntar por las alergias de una persona con otra abierta enseñaría las de la otra: riesgo clínico y de confidencialidad.
4. Cuando elige el modelo, «no reconocida» es la salida por defecto ante palabras que no entiende, y se enseña lo entendido (ya decidido).
5. La respuesta empieza diciendo a qué contesta, y «No era eso» deja el texto a la vista (ya decidido).
6. Máximo de respuestas a otra pregunta fijado **antes** de la prueba. Los casos con nombre forman parte del banco, con un máximo de cero.
7. El ADR nuevo cambia expresamente el ADR 0022, apartado 2 («se ve y se puede corregir o borrar antes de buscar»).

La comprobación de DNI, teléfonos, correos y números largos (`Pregunta/DatosQueIdentifican.cs:14`) sigue antes de buscar, pero **no ve nombres** y, en la voz, llega cuando el audio ya ha salido: se avisa como hoy.

## 4. Que lo escrito vaya también a un modelo

**Admisible con condiciones.** Es un envío nuevo de datos que pueden ser de salud: lo aprobado en el ADR 0023 es solo para la página de pruebas y «sin datos de residentes». En un centro, alguien escribirá «Fulana tiene 38 de fiebre».

**Condiciones.**

1. Solo si las reglas y el buscador no bastan, como dice el apartado 3.1 (ADR 0011).
2. Aviso junto al recuadro **antes** de enviar: «Lo que escribas puede ir a Mistral, una IA. No pongas nombres.»
3. Los filtros de datos que identifican y de consejo clínico, en el servidor y antes de cualquier llamada. Límite de 600 caracteres.
4. Las mismas condiciones de contrato y retención cero que el audio.
5. Sin módulo de voz, ningún camino envía nada fuera, con una prueba que lo vigile (ya previsto, apartado 7).
6. El botón de respuesta redactada por la IA necesita quedar en el ADR nuevo: hoy solo está aprobado para la página de pruebas.
7. La lista de fichas y preguntas que se manda al modelo no lleva datos de la base.

## 5. Decir cifras en voz alta y «Escuchar» datos de salud

### 5.1 Cifras

**Admisible con condiciones.** Una cifra sin nombre puede señalar a alguien: «1 protocolo urgente activo» en una unidad pequeña (considerando 26, singularización). La oyen residentes y familias.

1. Sola, solo cifras, sin nombres, habitaciones ni **motivos**. La frase fija más completa del apartado 3.4 («fiebre…, 1; caída…, 1») se enseña, no se dice.
2. Solo si se preguntó hablando; se puede callar al instante y dejar el aparato sin lectura automática.
3. Al desconectarse el auricular, la voz se corta (ya previsto).
4. La evaluación de impacto del centro recoge que la página no sabe si suena por el auricular o por el altavoz.

### 5.2 «Escuchar» datos de salud

**No admisible hoy** en Chrome para Android ni en cualquier aparato donde no se pueda asegurar que el texto no sale.

- La propuesta mide que allí el navegador declara siempre «voz local» (`localService`), así que no sirve de prueba. **[Sin comprobar por mí]**, lo doy por medido.
- Si la voz fuera de red, datos de salud irían a un tercero sin contrato ni autorización del centro (arts. 28.2, 28.3 y 44). Que no lleven nombre no los hace anónimos.
- Para reabrirlo: una forma comprobable de garantizar la síntesis local por navegador y sistema (o un aparato configurado así por el centro, o una aplicación propia), y además la prueba del auricular, el responsable clínico y una nueva lectura. Tocar «Escuchar» solo protege de quien está cerca.

**Las cifras sí pueden leerse aunque la voz no sea comprobadamente local** **[Interpretación]**: un total sin nombre ni motivo, sin identificador, es de riesgo bajo para un tercero. Debe decirse en la ficha del módulo y en la evaluación de impacto.

**Consecuencia sobre lo ya construido (fuera de esta propuesta).** El ADR 0022, apartado 4, exige `localService === true` para «no mandar el texto a nadie», y la página actual filtra así (`Views/PreguntaResidApp/Index.cshtml:343`). En Chrome para Android esa condición no garantiza nada. Mi condición anterior era insuficiente. Allí no hay datos de residentes, pero el ADR y el texto de la página deben corregirse.

## 6. Que la IA redacte con datos de residentes sin nombre

### 6a. Prueba con residentes inventados

**Admisible con condiciones.** Sin personas reales no hay datos personales de residentes.

1. Casos inventados de cero, **no** recuerdos de una residente real con el nombre cambiado; sin notas libres reales.
2. Fuera de la aplicación y sin tocar ninguna base con datos reales.
3. Clave propia, dirección europea, retención cero y entrenamiento desactivado.
4. Autorización expresa y anotada de quien dirige el proyecto, porque el ADR 0011 dice «lo que no recoja este ADR no está aprobado». Precedente: lectura de la página de pruebas, apartado 17.7. Probarlo no reabre lo que solo el responsable clínico puede reabrir. **[Interpretación]**

### 6b. Con datos reales

**Admisible con condiciones, y solo si la prueba demuestra que añade algo.** Si una frase fija dice lo mismo, mandar datos de salud a Mistral **no es necesario** y por tanto no es lícito minimizado así (arts. 5.1.c, 9.2.h y 25.1). El criterio decidido y el legal coinciden.

**Base jurídica.** La del cuidado, no el consentimiento: art. 6.1.b o 6.1.c en un centro privado, 6.1.e en uno público; y art. 9.2.h con 9.3 y disposición adicional 17.ª de la LOPDGDD. ResidApp encargada y Mistral subencargado. La fija el centro con su delegado. Si la base fuera 6.1.e o f, hay derecho de oposición (art. 21).

**Condiciones.**

1. Evaluación de impacto **antes** (art. 35.1): se cumplen al menos los criterios 4 (salud), 9 (mayores con discapacidad) y 10 (tecnología nueva) de la lista de la AEPD, que presume obligatoria con dos. Si queda riesgo alto, consulta previa a la autoridad (art. 36).
2. Contrato, retención cero y autorización específica del centro (art. 28).
3. Seudonimización («residente A»), solo campos cerrados, sin textos libres, habitación, número ni foto; solo lo que esa persona ya ve. **Siguen siendo datos de salud** (considerando 26).
4. **Solo al pedirlo**, con un botón (decisión abierta 14): se envía menos (art. 25.2).
5. Rótulo de IA desde la primera vez y marca legible por máquina (Reglamento de IA, art. 50.1, 50.2 y 50.5, aplicables desde el 2026-08-02).
6. No prioriza, no aconseja, no detecta riesgos, no se guarda, no entra en la historia clínica.
7. Una línea de auditoría antes de enviar (pregunta 8).
8. La frase fija va primero y funciona sin la IA.
9. Información a residentes y representantes. En Cataluña, además, comprobar la normativa de documentación clínica (Llei 21/2000) con la persona experta.
10. Autorización del responsable clínico, ADR nuevo y módulo aparte.
11. Límite que la prueba debe medir: una frase falsa sin cifras no la ve ninguna comprobación (ADR 0023, apartado 5). Un dato cierto atribuido a otra persona es inexactitud (art. 5.1.d).

**¿Consultar a una persona experta en producto sanitario y Reglamento de IA? Sí, antes de datos reales.**

- El Reglamento 2017/745, art. 2.1, define producto sanitario por lo que el **fabricante** destina a un fin médico, y su regla 11 alcanza a los programas «destinados a proporcionar información que se utiliza para tomar decisiones con fines terapéuticos o de diagnóstico» (clase IIa o superior).
- La guía MDCG 2019-11 considera posible producto sanitario el programa que hace algo con los datos más allá de guardar, transmitir o buscar (paso 3), en beneficio de pacientes concretos (paso 4). Redactar sobre residentes puede caer ahí; contar y repetir campos, probablemente no. **[Interpretación]**
- Depende de la finalidad que se escriba y se anuncie. Debe decir: informa de lo registrado; no valora, no prioriza ni recomienda.
- Si fuera producto sanitario que necesita organismo notificado, sería además sistema de IA de alto riesgo (Reglamento de IA, art. 6.1 y anexo I), con obligaciones aplicables desde el 2028-08-02 (art. 113).
- No veo encaje en el anexo III mientras no haga triaje (5.d) ni evalúe a trabajadores (4.b). **[Interpretación]**
- ResidApp sería probablemente «proveedor» del sistema de IA y el centro «responsable del despliegue» (art. 3, puntos 3 y 4). El personal necesita una explicación básica (art. 4).

**Decisión abierta 16** (el módulo de datos sin el de voz): admisible, con su propia ficha, que diga que la pregunta escrita y los datos van a Mistral.

## 7. Base, módulo de voz, módulo aparte y clave única

### Reparto

**Admisible con condiciones, y mejora la situación:** el centro puede aceptar la voz sin aceptar que la IA lea datos (arts. 25.2 y 28.3.a).

1. **Quien aceptó la ficha versión 1 solo aceptó el dictado de Auxiliar.** Preguntar hablando no se enciende hasta aceptar la versión 2 y actualizar el anexo del contrato, incluido el nombre del módulo si ya no describe lo que hace.
2. La base no envía nada fuera, con prueba.
3. Cada módulo se comprueba en el servidor y con el centro verificado (ADR 0015, punto 8).
4. **Recomendado:** poder activar el módulo de voz por perfil (ya pedido en la lectura de Enfermería).
5. Fijar la regla de dependencias entre módulos que el ADR 0015 dejó pendiente.

### Una sola clave del proveedor para todos los centros

**Admisible con condiciones.** No conozco norma que exija una clave por centro. **[Interpretación]**

1. El corte por centro lo hace el módulo; el corte general, quitar la clave.
2. Como no se puede borrar en Mistral por centro, la **retención cero es imprescindible** (ADR 0015, punto 6).
3. **Una clave por módulo** (recomendado con fuerza): así se corta la IA que lee datos sin dejar sin dictado, y el gasto de una función no apaga otra.
4. Límites por cuenta y un tope por centro, para que un centro no deje sin voz a los demás (art. 32.1.b); escribir siempre funciona.
5. Producción con organización y claves propias, distintas de desarrollo y de la página de pruebas (ADR 0022, apartado 10).
6. Ampliar el procedimiento de corte.

## 8. Qué se registra del uso

### Contadores por centro y día

**Admisible con condiciones.** Sin cuenta ni contenido es proporcionado; un registro por persona sería control del trabajo (art. 5.1.c; Estatuto de los Trabajadores, art. 20.3; [modulos-opcionales-lectura-dpo.md](modulos-opcionales-lectura-dpo.md), apartado 3).

1. Sin unidad, turno, perfil combinado con hora ni aparato: en un centro pequeño, una sola enfermera de noche quedaría señalada (considerando 26).
2. No se usan para evaluar a nadie, y el contrato lo dice.
3. Plazo de borrado fijado (art. 5.1.e); propongo como máximo 13 meses, cifra mía sin norma detrás.
4. **ResidApp es encargada:** mejorar su producto con estos contadores tiene que estar en las instrucciones del contrato; si no, decide un fin propio y pasa a ser responsable (art. 28.10).
5. La ficha del módulo dice que existen.

### ¿Además una línea en la auditoría?

- **Preguntar (voz o texto) con frase fija: no la veo necesaria.** No conozco norma que la exija, y sería una huella de cuándo y cuánto pregunta cada persona. Pero el ADR 0011 dice «Cada uso se audita sin datos»: el ADR nuevo debe escribir la excepción, como hizo el 0022. Si el delegado real quiere trazabilidad del envío de audio, línea con cuenta, centro y fecha, sin contenido, fuera del alcance de quien evalúa al personal y con plazo corto.
- **Las lecturas de datos quedan registradas igual que en su pantalla.** La voz no puede leer por un camino que se salte un registro (art. 32).
- **IA que lee datos de residentes: sí, obligatoria en mi criterio,** antes de enviar y sin contenido, como `VOICE_DICTATION_USED` (arts. 5.2 y 32).
- El dictado sigue como está.
- **Registros técnicos:** sin texto, sin audio, sin la persona abierta ni códigos de residente; la pregunta viaja en el cuerpo de la petición, nunca en la dirección.
- Informar a la representación del personal es recomendable. Si hay comité de empresa, el art. 64.5 del Estatuto pide información y consulta sobre cambios relevantes en la organización del trabajo; si esto lo es, lo valora un asesor laboral.

## 9. Lo que viaja entre preguntas encadenadas

**Admisible con condiciones.**

1. Solo valores de listas cerradas; ningún nombre, identificador, unidad libre ni texto.
2. El servidor los valida como entrada no fiable y comprueba permisos en cada pregunta.
3. En memoria de la página, no en almacenamiento persistente.
4. El filtro nunca puede referirse a la actividad de **otro** profesional.
5. Se olvida al cerrar, salir, cambiar de persona, centro o perfil, y a los pocos minutos.
6. Lo mismo para «ficha y paso» del apartado 3.2: se puede guardar mientras dure la sesión del navegador (exento por el art. 22.2 de la LSSI), pero el cierre de sesión lo **borra expresamente**; en una tableta compartida, la pestaña sigue abierta.

## 10. La prueba desechable

**Admisible con condiciones.** Las frases pueden ser inventadas; **las voces son reales** y son datos personales (art. 4.1).

### Antes de grabar la primera voz

1. **Responsable:** quien dirige el proyecto, como en la página de pruebas (ADR 0022). Las voces no se recogen a través de una residencia.
2. **Aceptación escrita de cada persona** (art. 6.1.a), libre, por separado para Mistral y para Microsoft, retirable (art. 7.3) y sin dependencia laboral con quien la pide (considerando 43). La aceptación que ya dio el responsable clínico para la página de pruebas no cubre esto.
3. **Hoja informativa** (art. 13): responsable y contacto, para qué, qué proveedores y en qué región, transferencias, cuánto se conserva (el plazo más largo de cada proveedor), derechos y reclamación ante la autoridad.
4. **Grabaciones: la propuesta no dice si se guardan.** Para comparar dos proveedores con el mismo audio hay que guardarlo. Entonces: fuera del repositorio (es público), en un solo equipo cifrado, con código en lugar de nombre, sin copia automática en la nube y con fecha de borrado al cerrar la prueba. La voz sigue identificando.
5. **Frases inventadas**, con nombres claramente ficticios; grabar sin terceros presentes. El ruido de planta se simula o se usa sin conversaciones reales. Nadie cuenta anécdotas reales.
6. **Mistral:** clave y espacio propios, dirección europea, retención cero (concedida el 2026-12-24, ADR 0022) y entrenamiento desactivado.
7. **Modelo de voz:** la retención cero excluye los de vista previa. El 2026-12-23 el sustituto `voxtral-mini-transcribe-3` lo era (ADR 0022); hoy la página de modelos de Mistral no dice el estado **[Sin comprobar]**. Si no hay sustituto cubierto, usar `voxtral-mini-2602` antes del 2027-02-28 o no enviar voces.
8. **Azure Speech** (decisión abierta 15: aceptable como segundo proveedor de la prueba):
   - una persona lee y acepta el contrato de tratamiento de datos de Microsoft y su lista de subencargados;
   - recurso propio en una región de la UE, separado de la aplicación;
   - transcripción rápida o en tiempo real, **nunca por lotes**; sin separación de hablantes ni modelos entrenados con estos audios; nada en vista previa;
   - Microsoft dice en su página (actualizada el 2026-12-16, leída hoy) que la transcripción rápida «doesn't store audio input or transcription output after it returns the response», también con sus modelos basados en lenguaje. Corrige lo que yo dejé sin comprobar en noviembre. Es documentación, no contrato.
9. **Entrada en el registro de actividades** del responsable (art. 30.1; el art. 30.5 no la excusa si el tratamiento no es ocasional), con tres líneas sobre por qué no hace falta evaluación de impacto.
10. **No pegar transcripciones ni audios en una sesión de IA con cuenta sin contrato de tratamiento.** El ADR 0022 (asuntos abiertos) lo dice: «antes de datos de más personas, una cuenta con contrato». A esa sesión solo van cifras agregadas y frases inventadas tal como estaban escritas.

Los dos proveedores en la prueba **no autorizan** usar el segundo en la aplicación (ADR 0011).

## 11. El ensayo sin IA

**Admisible con condiciones ligeras.** No hay grabación ni programa, pero apuntar tiempos y preferencias de personas conocidas es tratar datos.

1. Voluntario, con explicación breve de qué se apunta y para qué; se puede dejar sin dar motivos.
2. Sin grabar audio ni vídeo; códigos en lugar de nombres; las notas individuales se borran al resumir.
3. No lo pide ni lo ve su empleador; no evalúa a nadie.
4. Datos inventados; sin anécdotas de residentes reales; fuera de una residencia en funcionamiento.
5. Si participan quienes hicieron la entrevista sobre los turnos, es una petición nueva, no cubierta por aquella.

## 12. Documentos que hay que cambiar o crear

| Documento | Qué |
| --- | --- |
| ADR nuevo (0024) | Amplía 0011, 0015, 0022 y 0023, y también el 0009 (voz en los centros). Excepciones: auditoría y transcripción sin revisar |
| Ficha del módulo de voz | Versión 2: dos perfiles, preguntar, texto a un modelo, contadores, voz del aparato; y subir `PrivacySheetVersion` |
| Ficha del módulo de datos | Nueva, solo si se construye |
| Anexo de módulos del contrato | Nombre y alcance; nueva firma; contadores |
| Anexo de subencargados | Mistral condicional a los dos módulos; Microsoft solo si Azure Speech llega al producto (nuevo servicio aunque ya aloje la aplicación) |
| Registro de actividades | Del centro (art. 30.1) y de ResidApp como encargada (art. 30.2) |
| Evaluación de impacto de cada centro | Dictado y preguntas en una, con anexo para datos; incluye voces ajenas y altavoz |
| Información al personal | Voz, proveedor, alternativa escrita, contadores, uso del móvil; que no se usa para evaluar |
| Residentes y representantes; cartel de visitas | Que se usa voz y puede oírse; para la IA de datos, texto propio |
| Política de privacidad (`Views/Home/Privacy.cshtml`) | Líneas 105, 164 a 186, 213, 232 y 280: hoy hablan solo del dictado de la auxiliar |
| Procedimiento de corte y protocolo de brechas | Claves nuevas; caso «se ha dicho un nombre o un dato» y petición de supresión |
| Guía y Manual | Con el agente de documentación, al construir |

---

## Qué hay que hacer

### Antes del ensayo

1. Las cinco condiciones de la pregunta 11.

### Antes de la prueba desechable

1. Los diez puntos de la pregunta 10.
2. Autorización expresa de la prueba con la IA que redacta (6a).
3. Añadir al banco de frases preguntas con nombres inventados y con una persona abierta que no es la nombrada, con máximo de respuestas equivocadas en cero.

### Antes de construir

1. ADR nuevo con las excepciones y las condiciones de las preguntas 2 a 5 y 9.
2. Regla de «palabra que sobra es duda» y persona visible en la respuesta.
3. Pruebas automáticas: sin módulo no sale nada; nombre inventado no se contesta; la voz no dice motivos ni nombres; «Escuchar» no lee salud; registros sin contenido; con la persona abierta se respetan los permisos y los registros de lectura.
4. Clave por módulo, límites por cuenta y centro.
5. Contadores sin cuenta, con plazo.

### Antes de usar datos reales

1. Contrato con Mistral que cubra salud, retención cero para el modelo de producción, sin entrenamiento, subencargados y región (art. 28).
2. Contrato con el centro, anexos y fichas aceptadas.
3. Evaluación de impacto del centro (art. 35).
4. Información al personal, a residentes y representantes, y cartel.
5. Delegado de protección de datos del centro y validación experta de este borrador y de los textos.
6. Criterios de uso del móvil; suplente para el corte.
7. Si el centro es público o concertado: comprobar el Esquema Nacional de Seguridad. RD 311/2022, `[op.nub.1.2]`: los servicios de terceros «deberán ser conformes con el ENS o cumplir con las medidas desarrolladas en una guía CCN-STIC». No consta que Mistral lo sea.
8. Saber la autoridad de control: **falta el tipo de centro piloto**. Público: APDCAT (Llei 32/2010, art. 3, letras a a d). Privado que presta servicio público (concertado): APDCAT para esos tratamientos (letras e o f). Privado sin ese vínculo: AEPD.
9. Para la IA que lee datos: además, la consulta de producto sanitario y Reglamento de IA y la autorización del responsable clínico.

## Qué preguntar a una persona experta, por orden

1. ¿Es admisible el riesgo de voces ajenas y nombres en el audio con retención cero, aviso y cartel?
2. Base jurídica de la voz del personal y de lo que se oye de residentes y visitas.
3. ¿Redactar con datos seudonimizados convierte a ResidApp en producto sanitario? ¿Qué finalidad hay que escribir?
4. ¿Los contadores por centro caben en el encargo o hace falta anonimizarlos o pactarlos aparte?
5. ¿Basta no auditar cada pregunta?
6. ¿Hace falta consultar a la representación del personal?
7. Transferencias de Mistral y de Microsoft y sus garantías (capítulo V).
8. ¿Basta la información por cartel para las visitas?

## A verificar o decidir

**Sin comprobar.**

- Que Chrome para Android declare siempre local la voz: lo doy por medido según la propuesta.
- Estado actual de los sucesores de `voxtral-mini-2602` y su cobertura por la retención cero.
- Contrato de Mistral (no leído el texto firmado) y contrato y subencargados de Microsoft (no leídos).
- No hay en la base local una guía de la AEPD o la APDCAT sobre voz o IA generativa en residencias; no la he buscado en la web.
- No he revisado el texto catalán original de ninguna ley; la normativa catalana de residencias y la Llei 21/2000 no las he analizado para esta consulta.
- Las directrices 02/2021 son de asistentes que se activan con una palabra; aplicarlas a un botón es interpretación mía.
- Del código he leído solo lo citado. No he ejecutado nada: la voz en los centros no existe.

**Por decidir:** el tipo de centro piloto; si se guardan las grabaciones de la prueba y cuánto; el plazo de los contadores; la duración máxima de la grabación; las decisiones 14, 15 y 16 (mi criterio: solo al pedirlo; Azure Speech aceptable para la prueba con sus condiciones; sí, con ficha propia).

## 13. Segunda lectura (2026-12-29): la ayuda de uso por escrito

Sobre el [ADR 0024](../decisiones-arquitectura/0024-ayuda-de-uso-por-escrito.md): preguntar escribiendo, sin micrófono, sin IA, sin proveedor y sin leer datos de residentes.

**Admisible con condiciones.** No hace falta evaluación de impacto, encargado nuevo ni auditoría.

**Obligatorio:**

1. **La clave del navegador no sale del usuario.** El identificador de la sesión es el nombre de usuario; usarlo, o un resumen suyo sin secreto, dejaría en una tableta compartida quién la ha usado (RGPD, arts. 5.1.c y 25.1). Vale un código interno de la cuenta: es un seudónimo, no un dato anónimo.
2. **No prometer más de lo que se controla.** El recuadro lleva `autocomplete="off"` y `spellcheck="false"`, se vacía al cerrar y solo envía por `POST`. Los registros técnicos pueden anotar que se llamó a la ayuda, nunca el texto. El teclado del aparato queda fuera del control de ResidApp.
3. **La página de privacidad** dice que la única preferencia guardada es el tema: se corrige antes de desplegar el botón (art. 5.1.a), y también `politica-privacidad-portal.md`.

**No es obligatorio** comprobar DNI, teléfonos o correos: el texto no sale ni se guarda, y esa comprobación no ve nombres ni datos de salud. Pasaría a serlo si algún día se guarda o sale fuera.

**Ocultar el botón** encaja en la excepción del artículo 22.2 de la LSSI (lo que la persona pide expresamente), sin aviso de cookies pero diciéndolo en la página de privacidad.

**Antes de datos reales, recomendado:** una frase en la información al personal («La ayuda de uso no guarda lo que escribes ni cuenta cuántas veces la usas») y una mención en el registro de actividades del centro.

**Lo valida una persona experta:** esta lectura y la excepción de la LSSI. **Lo mira Orlando en Azure:** que ningún diagnóstico puesto a mano anote el contenido de las peticiones.

**Relectura con los textos y las señales de CJ (2026-12-29): la conclusión no cambia.** Reconocer una señal en la frase es un tratamiento momentáneo que no se guarda ni se registra. **[Interpretación]** No crea en el RGPD un deber de actuar ni de comunicar, porque ni el centro ni ResidApp llegan a enterarse; y no conviene empezar a guardar para poder actuar: anotar que alguien escribió sobre un maltrato crearía datos de un residente y quizá de un compañero señalado. **Lo valida una persona experta:** si existe un deber de comunicar un maltrato, que no se ha podido comprobar en `normativa-local`, y si estos avisos acercan la ayuda a un producto sanitario. Lo que hay que cerrar está en [antes-de-datos-reales.md](antes-de-datos-reales.md), apartado 34.

## 14. Tercera lectura (2026-12-29): otros canales y agentes de IA externos

Sobre el apartado 8.3 de la propuesta. No autoriza a construir nada. Un *agente externo* es el asistente de IA de otra empresa que pregunta a ResidApp en nombre de una persona; un *servidor MCP* es la puerta técnica para hacerlo.

**Agente que recibe datos de residentes: no admisible hoy.**

- Entregarle una respuesta es comunicar datos fuera (art. 4.2). El centro sigue siendo el responsable; ResidApp, como encargada, solo puede entregarlos si el centro lo instruye por escrito (arts. 28.3.a y 29).
- **Cuenta que el centro contrata,** con contrato de encargado: la empresa es encargada del centro (art. 28.3), no subencargada de ResidApp, salvo que la contrate ResidApp.
- **Cuenta personal del trabajador:** no hay contrato del centro. Es una comunicación a un tercero sin garantías, y puede ser una violación de la seguridad (art. 4.12) que el centro tendría que valorar y, en su caso, notificar (art. 33). El trabajador actúa fuera de sus instrucciones (arts. 29 y 32.4) y compromete su deber de confidencialidad (LOPDGDD, art. 5). Si además usa los datos para fines propios, puede pasar a responder como responsable (directrices 07/2020 del CEPD, apartado 19). **[Interpretación]**
- La lista de «proveedores autorizados» del ADR 0011 es para los proveedores a los que la aplicación envía. Este caso es otra figura, pero pide las mismas garantías y un ADR.
- **Hoy puede ocurrir sin construir nada:** copiando y pegando, o con un asistente que maneje el navegador con la sesión abierta. **[Interpretación]** Antes de datos reales, el centro debe prohibirlo por escrito al personal mientras no lo autorice.

Mínimo para plantearlo: (1) que CJ reabra el ADR 0011, y un ADR nuevo; (2) instrucción del centro y contrato con la empresa del agente, sin entrenamiento, con plazo de borrado, región y transferencias (capítulo V); nunca cuentas personales; (3) evaluación de impacto previa (art. 35); (4) solo consultas del catálogo, con los campos necesarios, sin textos libres (arts. 5.1.c y 25.2); (5) acceso propio, limitado a un centro y un perfil, que caduque, se pueda revocar y caiga al suspender la cuenta (art. 32); (6) información a residentes, representantes y personal.

**Sin datos de residentes: admisible con condiciones,** pero tampoco hoy: faltan la forma de entrar y el ADR.

- Siguen viajando datos de quien pregunta: su cuenta, su centro, que usa ResidApp y lo que escribe. Lo escrito llega a la empresa del agente antes que a ResidApp, y puede llevar un nombre.
- **Ayuda de uso:** solo fichas. **Cifras de Plataforma:** hoy son recuentos y nombres de centros y unidades, sin cuentas ni personas (`Ports/IPlatformDashboard.cs`). En un centro pequeño, una cifra de accesos o de cuentas puede señalar a un trabajador (considerando 26).
- Condiciones: (1) el acceso del agente no alcanza nada más; (2) las cifras, con la regla de cifra mínima pendiente en [dashboards-lectura-dpo.md](dashboards-lectura-dpo.md); (3) cuenta de empresa, no personal; (4) instrucción de quien sea responsable de cada dato.

**Registro por canal: admisible con condiciones.** Una línea por acceso a datos de residentes no choca con el apartado 8: deja constancia de que un dato salió (arts. 5.2 y 32), no mide el trabajo.

1. Sin pregunta ni respuesta, pero con los códigos internos de los residentes afectados o algo que permita reconstruirlos; sin eso no se puede acotar una brecha (art. 33.3.a).
2. Solo para seguridad y derechos, nunca para evaluar (Estatuto de los Trabajadores, art. 20.3); acceso restringido y plazo de borrado.
3. Se anota también conectar y revocar un agente. Sin datos de residentes bastan esas líneas y contadores.

**Permiso del canal: admisible con condiciones.** Un módulo por canal con su ficha (ADR 0015).

1. Apagado por defecto; la ficha nombra el proveedor, el tipo de cuenta, la región y la lista de preguntas. Si algo cambia, versión nueva y nueva aceptación.
2. Se comprueba en el servidor y se puede cortar por centro y para todos.
3. A las tres condiciones del 8.3 se suma que el dato sea necesario para ese canal (art. 25.2).
4. Aceptar el módulo no sustituye el contrato ni la evaluación de impacto. Que el anexo valga como instrucción sigue abierto en el ADR 0015.

**Lo que se prepara ahora: admisible.** Ninguna pieza bloquea.

1. La respuesta como datos lleva solo lo que se enseña, no registros enteros (art. 5.1.c).
2. Los contadores para limitar por cuenta duran poco y no sirven para evaluar.
3. Recomendado: que el catálogo marque qué preguntas devuelven datos de residentes.

**Lo valida una persona experta:** quién responde en el caso de la cuenta personal, si el acceso desde el navegador obliga a medidas además de la prohibición, y el registro del punto anterior. **[Sin comprobar]:** condiciones de ChatGPT, Claude u otros, y criterios de la AEPD o la APDCAT sobre agentes.

## 15. Cuarta lectura (2026-12-30): el borrador del ADR 0025

Sobre el [ADR 0025](../decisiones-arquitectura/0025-interfaz-operativa-con-voz.md), entonces en propuesta. **Admisible con condiciones.** Las obligatorias se han llevado al ADR ese mismo día. Resumen de lo nuevo:

- **Modos discreto y privado: admisibles.** De entrada, lo que se oye es lo mínimo (art. 25.2). El centro, que es el responsable, tiene que poder prohibir el modo privado (art. 28.3.a) **[Interpretación]**. Duración: propone 5 minutos sin preguntar, y admite 15 si acaba también al bloquear el aparato, ocultar la página, caducar la sesión o desconectar el auricular. Son cifras suyas, sin norma detrás. Guardarlo en la pestaña encaja en el art. 22.2 de la LSSI **[Interpretación]**.
- **Mínimo de residentes para decir un recuento: hace falta** (considerando 26, singularización), y cuenta el tamaño del grupo, no la cifra. Propone 5, también cifra suya. Hasta fijarlo, solo en pantalla.
- **El título de la pregunta anterior, a Mistral: admisible con condiciones.** Sale de un código que comprueba el servidor; sin cifras, respuesta, unidad ni nombres; solo en la memoria de la página; y dicho en el aviso, la ficha y la evaluación de impacto.
- **Consultas de datos escribiendo, sin IA: admisibles.** Es la misma lectura que la de la pantalla, sin base ni encargado nuevos **[Interpretación]**. Sin leer datos en voz alta en un centro sin el módulo, y con la página de privacidad al día antes de desplegar.
- **Comparar con los nombres de los residentes: admisible y recomendable** (arts. 5.1.c y 25.1), sin anotar qué coincide. Si no se puede leer la lista, ni se contesta con datos ni se envía. Lo que parezca llevar cualquier otro nombre tampoco va al modelo.
- **No auditar cada pregunta: admisible,** solo para transcribir y elegir de la lista. Se acepta por escrito que, ante una brecha, no se sabrá qué cuentas enviaron audio.

**Lo valida una persona experta:** las voces ajenas y los nombres en el audio, el modo privado que activa la propia persona, el mínimo de residentes, no auditar cada pregunta, la base jurídica, la evaluación de impacto y el contrato con Mistral.

**[Sin comprobar]:** el código, porque no hay nada construido; el contrato de Mistral; y los criterios de la AEPD o la APDCAT sobre estos puntos.

**Relectura del mismo día, tras las decisiones de Orlando.** Los modos discreto y privado no se adoptan, a falta de lo que diga CJ; lo de arriba sobre ellos vale si se recuperan. En ese caso, además: «Repítemelo» respeta el modo de ese momento, y quien encuentre una sesión abierta encuentra también el modo privado.

- **Decir las cifras sin nombres ni motivos: admisible con las condiciones de la pregunta 5.1.** El riesgo de señalar a alguien alcanza ahora a todas las cifras. **[Interpretación]** No exige el mínimo de residentes; lo recomienda, junto con que el centro pueda apagar las cifras habladas. Si no se pone, la evaluación de impacto lo justifica. La ficha del módulo dice que la voz del aparato puede no ser local.
- **La ayuda de uso hablada, en desarrollo: admisible con condiciones** (ADR 0025, «Antes de desplegar la ayuda hablada en desarrollo»). **[Interpretación]** CJ tiene que aceptar aparte que su voz se use ahí: el consentimiento es para fines específicos (art. 4.11). No ha leído el texto que aceptó CJ, que no está en este repositorio.
