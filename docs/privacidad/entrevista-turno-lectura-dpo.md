# Entrevista a una persona colaboradora de planta: lectura de privacidad

**BORRADOR del agente `dpo-residapp`. Lo valida una persona experta (DPO o abogado) antes de usarlo; hasta entonces, el formulario no debe recibir datos reales.** Fecha: 2026-12-14. Segunda lectura experta, no un dictamen.

Etiquetas: **[Hecho]** verificado en el guion o en el repositorio, **[Suposición]** mía, **[Decidir]** lo fija Orlando, **[A verificar]** necesita una fuente o una persona experta.

Este documento no contiene datos de la persona colaboradora. No se la nombra ni con un alias y no se citan frases del guion que la identifiquen. El guion completo vive fuera de git (`privado-local/`). **Las decisiones que tomó Orlando el 2026-12-14 están al final («Decidido por Orlando») y mandan sobre esta lectura; entre otras, las respuestas no pasan por ninguna IA.**

**Fuentes** (`normativa-local/`, comprobadas el 2026-12-14 15:09 con `tools/normativa.ps1`; son textos consolidados, no la versión oficial): RGPD (CELEX 02016R0679-20160504) y sus considerandos del Diario Oficial; LOPDGDD (BOE act. 2026-10-08); LSSI (BOE act. 2025-12-18); Estatuto de los Trabajadores (BOE act. 2026-12-10); Ley 41/2002 (BOE act. 2026-11-27); Llei 21/2000 y Llei 32/2010 (BOE, en castellano). Web (resúmenes, no texto literal): documentación pública de Anthropic sobre uso y retención de datos de Claude Code, leída hoy (ver apartado 4).

## Conclusión

**Admisible, con condiciones.** Es un tratamiento pequeño: una sola persona, texto libre sobre su trabajo, sin datos de residentes previstos y sin decisiones sobre ella. No exige evaluación de impacto ni delegado de protección de datos (apartado 7). Lo que hay que arreglar antes de construir son cuatro cosas:

1. **El texto de bienvenida promete más de lo que el sistema cumple** («nadie más lo ve», «sin tu nombre») y le falta información obligatoria (quién es el responsable, la transferencia a EE. UU. por usar Claude, el plazo, cómo retirarse, a quién reclamar).
2. **Falta un acto de aceptación** antes de que el formulario guarde nada, y que quede registrado.
3. **El análisis con Claude depende de la cuenta que use Orlando** (comercial o de consumo, y si el entrenamiento está activado), y de que Orlando lea y limpie el texto antes de pasárselo.
4. **El mayor riesgo es para la persona colaboradora, no para sus datos:** que su empleador actual la reconozca (o reconozca el centro) por lo que cuenta, o por el dispositivo o la red desde los que contesta. Con una sola persona colaboradora, cualquier conclusión «generalizada» es atribuible a ella por quien sepa que participa.

El riesgo de datos de terceros (residentes, compañeros) es real aunque se pida que no se pongan; se gestiona sobre todo **leyendo antes de pasar a la IA** y con un procedimiento de borrado (apartado 6).

---

## 1. Base jurídica y quién es responsable (lenguaje llano)

**Quién es responsable.** [Suposición razonable] Quien decide para qué se recoge y cómo: **Orlando** (o la sociedad que constituya, [Decidir]). Es el mismo supuesto que en el aviso a CJ (`docs/privacidad/aviso-cj-notas-lectura-dpo.md`): esto **no** cae en el ADR 0007 (la residencia es responsable y ResidApp encargada), porque no se tratan datos de ninguna residencia ni de sus residentes. Ninguna residencia interviene; no hay triángulo residencia–ResidApp–subencargado. Definición: RGPD art. 4.7, «la persona física o jurídica […] que […] determine los fines y medios del tratamiento».

Quien presta el servicio técnico actúa por cuenta de Orlando (**encargados**, art. 4.8 y art. 28):
- **Microsoft Azure** (el servidor de dev, región Spain Central según el ADR 0014, línea 19 [Hecho]; ahí viven los JSON).
- **Anthropic** (Claude), si se usa con un contrato comercial; con cuenta de consumo la figura jurídica es distinta y peor encajada (apartado 4).

**Base jurídica recomendada: consentimiento (art. 6.1.a RGPD).** Razones en llano:

- Es una colaboración voluntaria y puntual; la persona colaboradora no depende de Orlando para su empleo ni para nada.
- Con consentimiento, la persona colaboradora puede **retirarse cuando quiera** (art. 7.3: «Será tan fácil retirar el consentimiento como darlo») y borrar lo suyo. Eso encaja con el «borrador privado» y con «puedes pedir que se borre» que ya quiere el guion.
- El interés legítimo (6.1.f, considerando 47) también serviría, pero exige hacer una ponderación por escrito y deja a la persona colaboradora solo con el derecho de oposición. Para un caso con una persona y datos casi inocuos, el consentimiento es más limpio y más barato.

**Condiciones para que el consentimiento valga** (art. 4.11 «libre, específica, informada e inequívoca»; considerando 32: «el silencio, las casillas ya marcadas o la inacción no deben constituir consentimiento»; art. 7.1: el responsable debe poder demostrarlo):

- Un **acto afirmativo previo a escribir** (apartado 2 de esta lectura).
- **Libre:** considerando 43 (desequilibrio). Aquí no hay autoridad pública ni contrato que dependa de ello, pero sí una relación de confianza personal que puede generar presión social. Se mitiga con: nada obligatorio, saltar temas sin penalización, retirada fácil y que lo diga el texto.
- Que quede **constancia**: versión del texto aceptado y fecha, guardadas por el servidor (no por el navegador).

**Datos especiales (art. 9).** [Hecho] El guion no pide salud ni nada del art. 9. Las opiniones sobre el trabajo no son categoría especial. Si la persona colaboradora cuenta algo suyo de ese tipo (su salud, afiliación sindical), sería un dato suyo aportado por ella; por eso la bienvenida debe decir que no hace falta contar nada sensible y que se puede quitar. Los datos de residentes sí serían salud (art. 4.15), y de ellos se trata en el apartado 6.

**Autoridad de control.** [Hecho] La Llei 32/2010, art. 3, limita la APDCAT a instituciones públicas, entes vinculados a ellas y entidades privadas con vínculos de capital, ingresos o dirección con ellas, o que presten servicios públicos «si se trata de ficheros y tratamientos vinculados a la prestación de dichos servicios». Un proyecto privado que recoge opiniones de una profesional no entra: corresponde la **AEPD**. [A verificar por abogado si Orlando constituye una sociedad con vínculos públicos; improbable.]

---

## 2. El texto de información a la persona colaboradora

### Qué falla en el párrafo de la bienvenida

1. **«nadie más lo ve» (mientras es borrador).** No es cierto en sentido técnico: las respuestas están en un fichero del servidor al que Orlando, como administrador de Azure, tiene acceso. Lo que sí puede prometer es que **Orlando no lo lee ni lo pide** hasta que ella pulse. Una promesa falsa vulnera el principio de lealtad y transparencia (art. 5.1.a).
2. **«sin tu nombre».** Engaña si se entiende como anonimato. Orlando sabe quién eres, porque te ha invitado él; el fichero está ligado a tu clave. Legalmente son datos **seudonimizados**, que siguen siendo personales (art. 4.5; considerando 26: «deben considerarse información sobre una persona física identificable»). Lo cierto es: «no te pedimos tu nombre, y a la IA se lo pasamos sin él», y que no es anónimo.
3. **«una herramienta de inteligencia artificial».** Falta nombrarla y decir que está **fuera de la UE** (art. 13.1.e y 13.1.f: destinatarios y transferencia a un tercer país con sus garantías).
4. **«[plazo]»:** art. 13.2.a obliga a decirlo (o el criterio).
5. **Falta:** quién es el responsable y cómo contactarle (art. 13.1.a), la base (13.1.c), derechos y retirada (13.2.b-c), el derecho a reclamar ante la AEPD (13.2.d) y que contestar es voluntario (13.2.e).
6. **Falta un aviso laboral** para la persona colaboradora (apartado 5): no uses el wifi ni los equipos del centro; no cuentes nada que tu contrato o tu centro consideren reservado.

### Redacción mínima suficiente

Por capas, como permite la LOPDGDD art. 11.1-2 (información básica: «identidad del responsable», «finalidad», «posibilidad de ejercer los derechos», con un medio que dé acceso «de forma sencilla e inmediata» al resto). La primera capa sustituye al párrafo actual de la bienvenida; la segunda va en un bloque desplegable en la misma página. **Borrador [A verificar por persona experta].**

**Primera capa (visible, en la bienvenida):**

> **Qué haremos con lo que escribas.**
> El responsable es [RESPONSABLE: Orlando X / sociedad], que decide para qué se usa. Lo usamos solo para entender cómo es un turno y mejorar ResidApp: no para evaluarte a ti, ni para dirigirnos a tu centro.
> **Mientras sea un borrador, Orlando no lo lee.** Lo lee cuando tú pulses «Listo para Orlando». Después, para ordenar las ideas, lo repasa con una herramienta de inteligencia artificial (Claude, de la empresa Anthropic, en EE. UU.), **después de quitar lo que pueda identificarte**. No te pedimos tu nombre, pero Orlando sabe quién eres porque te ha invitado él: por eso no es anónimo.
> Se guarda como máximo [3 meses] desde que pulses «Listo para Orlando» y se borra todo (también las copias de Orlando). Un borrador que no marques se borra a los [30 días] sin cambios. Puedes retirarte y pedir que se borre cuando quieras, sin dar explicaciones: [medio de contacto]. Más información y tus derechos, abajo.
> **Contesta solo lo que quieras. No escribas nombres, iniciales, habitaciones, fechas concretas ni datos de salud de nadie, ni nada que tu contrato o tu centro consideren reservado.** Si dudas, no lo escribas: puedes inventar un ejemplo parecido. Haz el formulario desde tu móvil y tu conexión, **no desde el wifi ni los equipos de tu centro**.
> ☐ **Lo he leído y quiero participar.** (No se guarda nada hasta que lo marques.)

**Segunda capa («Más información sobre tus datos»):**

> - **Qué datos.** Tus respuestas escritas, el puesto que indiques y, si lo señalas, qué día trabajabas de qué. También se guarda la fecha en que aceptas este texto y la fecha en que pulsas «Listo». Como en cualquier web, el servidor puede registrar tu dirección IP y la hora de cada visita [A verificar: qué registra y cuánto conserva Azure dev]. Tu navegador guarda una copia del borrador en tu dispositivo para no perderlo si falla la conexión.
> - **Para qué y con qué base.** Para conocer cómo se trabaja en un turno y decidir mejoras de ResidApp. Base: tu consentimiento (art. 6.1.a RGPD). Lo puedes retirar cuando quieras; retirarlo no afecta a lo ya hecho.
> - **Quién lo ve.** Orlando, tras «Listo para Orlando». Las conclusiones que se comuniquen a otras personas del proyecto se redactan en general, sin tus palabras y sin datos que te señalen a ti o a tu centro. Proveedores que tratan los datos por cuenta del responsable: Microsoft (servidor, en España) y Anthropic (análisis; sus servidores están en EE. UU. [garantía: cláusulas contractuales tipo del contrato comercial de Anthropic; confirmar el contrato y el estado del marco UE–EE. UU.]). La herramienta de IA **no toma decisiones sobre ti**.
> - **Cuánto tiempo.** Hasta [3 meses] después de «Listo para Orlando» (o antes, si lo pides). Después se borra el contenido, en el servidor y en los ordenadores de Orlando. Solo se conserva una anotación sin contenido (que participaste, la versión del texto que aceptaste y cuándo se borró) [A verificar el plazo con un abogado].
> - **Tus derechos.** Acceder a lo que has escrito, corregirlo, borrarlo, limitar su uso, oponerte y retirar tu consentimiento, escribiendo a [medio de contacto]. Responderemos en un mes como máximo. Si no estás de acuerdo, puedes reclamar ante la Agencia Española de Protección de Datos (aepd.es).
> - **Es voluntario.** No contestar o retirarte no tiene ninguna consecuencia para ti.

Notas de diseño:
- La primera capa cabe en la pantalla de un móvil. Lo que cambia respecto al guion: se añaden responsable, el nombre de la herramienta, la retirada y el aviso laboral; se quita «nadie más lo ve» y «sin tu nombre».
- **Si Orlando usa otra herramienta de IA** (se ha usado ChatGPT para otros documentos del proyecto) con las respuestas de la persona colaboradora, la información deja de ser verdadera. La regla debe ser: solo la herramienta nombrada; para otra, se avisa a la persona colaboradora antes (art. 13.3, 5.1.b).
- El botón de aceptar debe **desbloquear** el formulario; el servidor no guarda borradores antes de recibir la aceptación. [Decidir Orlando]: es un cambio pequeño en el script y la prueba funcional; el guion pedía «sin lógica condicional» para los temas, no para esta pantalla.

---

## 3. Plazo de conservación y qué copias contar al borrar

**No hay un plazo legal que cite aquí.** El principio es art. 5.1.e RGPD: «no más tiempo del necesario para los fines del tratamiento». La finalidad es descubrir hipótesis de producto: acaba cuando Orlando ha leído, hecho la llamada y generalizado las conclusiones. Esa fase se mide en semanas.

**Propuesta [Decidir Orlando; validar por persona experta]:**

| Qué | Plazo |
| --- | --- |
| Borrador sin pulsar «Listo» | Se borra a los **30 días sin cambios** (manual: Orlando ve la fecha del fichero, no el contenido; basta una anotación en su calendario). |
| Respuestas tras «Listo», en el servidor | Se cierra la participación **como máximo 3 meses** después del primer «Listo». En los **7 días siguientes** se baja la copia definitiva y se borra el servidor (carpeta y `.anterior`). |
| Copia local, fichas con citas y notas de la llamada | Hasta el **mismo tope de 3 meses**; antes, si ya no hacen falta. |
| Conclusiones generalizadas (sin citas ni datos identificativos) | Pueden quedar, solo si de verdad no se puede atribuir nada a la persona colaboradora (apartado 5). |
| Anotación sin contenido (aceptación, versión, fecha de borrado) | [A verificar con un abogado]: el tiempo que dure una posible reclamación. |

Se prorroga solo si la persona colaboradora lo acepta por escrito.

**Aviso sobre el bloqueo (LOPDGDD art. 32).** El texto dice: «El responsable del tratamiento estará obligado a bloquear los datos cuando proceda a su rectificación o supresión»; el bloqueo reserva los datos para jueces, Ministerio Fiscal y autoridades «solo por el plazo de prescripción». Aplicado al pie de la letra, borrar «de verdad» el contenido podría chocar con esto. [A verificar con abogado] si en un caso de este tamaño y con este riesgo se aplica o basta con la anotación sin contenido. Mientras no se confirme, no prometer a la persona colaboradora un borrado «sin rastro»: prometer el borrado del contenido.

### Copias que hay que contar al borrar (lista de comprobación para `docs/entrevista-turno/README.md`)

1. **Servidor, carpeta de entrevista:** el JSON, la copia `.anterior` y cualquier fichero temporal de la escritura atómica.
2. **Copias de la plataforma de Azure:** copias de seguridad automáticas o manuales del sitio que incluyan `/home`, instantáneas, ranuras de despliegue. [A verificar] si hay alguna activa en dev; si la hay, el borrado en el servidor no las alcanza y hay que decir cuánto duran. El ADR 0014 (línea 110) prevé copias de la **base de datos de producción**, no de `/home`.
3. **Registros del servidor** (acceso por IP y hora, errores) en Kudu o en Log Analytics. No llevan el contenido (el guion lo prohíbe: «Nunca respuestas en git, pruebas, trazas ni mensajes de error»), pero sí la IP de la persona colaboradora. [A verificar] retención y si hay diagnósticos activos en dev (en `src` no hay Application Insights; el ADR 0014, línea 149, lo prevé para producción).
4. **Copia local de Orlando:** `privado-local/entrevista-turno/respuestas/`, `fichas/` (con citas), notas de la llamada, y cualquier copia suelta (Descargas, escritorio, papelera, el directorio temporal de las sesiones, historial de ficheros o copia de seguridad de Windows, sincronización en la nube si existe). [A verificar por Orlando] que esa carpeta no está sincronizada y que el disco está cifrado (BitLocker o cifrado de dispositivo).
5. **Claude Code, en el ordenador de Orlando:** las transcripciones de sesión se guardan en claro en `~/.claude/projects/`, **30 días por defecto** (ajustable con `cleanupPeriodDays`; fuente: documentación de Claude Code, «Data usage»). Incluye las transcripciones de los subagentes. Hay que borrarlas o dejar que caduquen, y **no copiar nunca texto de la persona colaboradora a la memoria del proyecto** (`MEMORY.md`), a `docs/` ni a `.claude/`.
6. **Anthropic:** retención en sus servidores. Según su documentación: cuentas **comerciales** (Team, Enterprise, API): **30 días**, sin entrenamiento salvo que se active expresamente. Cuentas **de consumo** (Free, Pro, Max): **30 días si el entrenamiento está desactivado, 5 años si está activado**. Lo enviado con `/feedback`, `/bug` o `/share` se conserva **5 años**; y las respuestas «Sí» a la encuesta de calidad de sesión suben la transcripción entera (hasta 6 meses). Regla: **ninguna sesión que haya tocado respuestas de la persona colaboradora envía `/feedback`, ni responde «Sí» a esa encuesta.** [A verificar] estos plazos en el contrato aplicable a la cuenta de Orlando.
7. **Otras herramientas con IA o de publicación** (ChatGPT, artefactos o documentos compartidos de claude.ai): **prohibido** para las respuestas de la persona colaboradora. Si ya se usó alguna por error, hay que anotarlo y avisar a la persona colaboradora.
8. **El dispositivo de la persona colaboradora:** el navegador guarda una copia del borrador. Debe poder borrarla con un botón o, al menos, decírselo en el README y en la segunda capa.
9. **Mensajes de invitación:** enlace y clave en el canal de Orlando; al terminar, **revocar ambas claves** (la de la persona colaboradora y la de Orlando) y borrar el mensaje de la clave.
10. **Anotaciones de la llamada** (en papel, en el móvil, en un calendario). Sin grabación ni transcripción automática (apartado 7).

Orlando deja constancia del borrado en una anotación sin contenido (fecha y qué copias se comprobaron).

---

## 4. El análisis con Claude

**¿Hace falta algo más?** Sí, tres cosas.

### 4.1 Transferencia internacional (RGPD, capítulo V)

Anthropic es una empresa de EE. UU. y la documentación indica que el tráfico va a sus servidores («all user prompts and model outputs» por TLS). Darle texto de la persona colaboradora es una **transferencia a un tercer país** (art. 44) que necesita una de las vías del art. 45 o 46 (garantías adecuadas) y que, además, hay que **decir a la persona colaboradora** (art. 13.1.f). Lo que he podido comprobar hoy por la web (resumen, no el texto literal):

- El **contrato comercial** de Anthropic incorpora automáticamente su DPA, que remite a las cláusulas contractuales tipo (módulo 2, responsable a encargado). [A verificar] la versión vigente.
- No he podido confirmar en una fuente de Anthropic su adhesión al Marco de Privacidad de Datos UE–EE. UU. [A verificar] en el listado oficial del marco.
- Con **cuenta de consumo**, el régimen de datos es el de la política de privacidad de consumo (entrenamiento opcional, 5 años si se permite). Eso encaja mal con «encargado» (art. 28) y exigiría informar a la persona colaboradora de que sus datos pueden acabar en el entrenamiento de un modelo. **No recomiendo esta vía** para texto libre de una persona identificable.

**Condición:** que Orlando use Claude Code bajo **términos comerciales** (Team, Enterprise o API), con DPA aceptado, y que lo confirme por escrito [Decidir Orlando]. Si solo dispone de una cuenta de consumo, o bien se desactiva el entrenamiento y se informa a la persona colaboradora de la retención de 30 días, o bien las respuestas de la persona colaboradora no pasan por Claude (las analiza Orlando a mano). Esto último es perfectamente aceptable con una sola persona.

### 4.2 Minimización antes de pasar a la IA (art. 5.1.c, art. 25)

El control eficaz no es técnico, es **humano y previo**:

1. Orlando **lee él primero**, en su copia local, **antes de abrir nada con Claude**.
2. Quita o sustituye por «[quitado]» cualquier nombre, inicial, habitación, fecha concreta, cargo que señale a una persona, nombre de programa o de centro, y todo dato de salud de otra persona. Si hay datos de terceros, aplica el apartado 6.
3. A Claude solo le pasa el **texto de las respuestas** (sin la clave, la URL, el nombre del fichero ni las marcas de tiempo del servidor).
4. Las fichas (`fichas/`) no evalúan a la persona colaboradora (su rendimiento, su criterio, su manera de trabajar), solo describen situaciones y causas. Así no hay «elaboración de perfiles» en el sentido del art. 4.4, aunque no hay decisión automatizada ni efecto legal sobre ella (art. 22).

Esto cubre a la vez el riesgo de terceros y de reconocimiento (apartados 5 y 6).

### 4.3 Reglamento de IA

[Suposición] Usar un asistente de IA como herramienta de oficina para ordenar texto, sin decisiones sobre personas, no queda en ninguno de los usos prohibidos ni de alto riesgo. No lo analizo más porque, a diferencia del dictado del ADR 0011, no hay función de IA en el producto. Si la persona experta quiere que conste, basta con una línea en el registro (apartado 7).

---

## 5. Riesgos para la persona colaboradora

**Resumen: lo del guion es buena base, pero no basta.** Está bien lo que hace (no pedir el centro, el nombre del programa opcional, quitar la tabla de plantillas, aviso final de comprobación). Faltan seis cosas, ordenadas por importancia.

### 5.1 Qué deber de confidencialidad tiene la persona colaboradora y qué no se puede decidir desde aquí

- **Residentes y su información clínica.** Ley 41/2002 art. 2.7: «La persona que elabore o tenga acceso a la información y la documentación clínica está obligada a guardar la reserva debida.» Llei 21/2000: «Aquel personal que accede en uso de sus competencias a cualquier clase de datos de la historia clínica queda sujeto al deber de guardar el secreto de los mismos.» LOPDGDD art. 5: el deber de confidencialidad es complementario del secreto profesional. Aquí hay una línea roja: **no se pregunta ni se admite ningún dato de un residente**.
- **El empleador (información no personal).** El Estatuto de los Trabajadores art. 5.a obliga a cumplir «de conformidad con las reglas de la buena fe y diligencia», y el art. 54.2.d lista como incumplimiento contractual «La transgresión de la buena fe contractual, así como el abuso de confianza en el desempeño del trabajo». Contar a un tercero cómo se organiza un turno en general no es, en principio, revelar un secreto; pero **el contrato, el convenio o un código interno pueden decir más** y no los conocemos. [A verificar por la persona colaboradora, no por Orlando] Orlando no debe revisar ni pedir su contrato.
- Orlando tiene un deber propio: **no usar lo que la persona colaboradora cuente contra ella ni contra su centro**, y no dirigirse a ese centro con ello (limitación de la finalidad, art. 5.1.b).

### 5.2 Lo que el guion hace bien (sigue)

No pedir el centro; nombre del programa opcional; fuera la tabla de plantillas; «sin nombres, iniciales, habitaciones»; aviso antes de marcar; clave propia; sin correos.

### 5.3 Lo que falta, por orden

1. **Dispositivo y red.** [Hecho: el formulario se usa «desde el móvil»; el guion no dice nada de dónde.] Si la persona colaboradora entra desde el wifi o un equipo del centro, la dirección `dev.residapp.es/entrevista-turno/` puede quedar en los registros del proxy del empleador, y el contenido puede pasar por su red. Es el modo más fácil de «ser reconocida». Va en la invitación y en la bienvenida (ya incluido arriba): móvil y datos propios, nunca la red ni los equipos del centro; y si el navegador es de un dispositivo compartido, cerrar sesión y borrar.
2. **Frase explícita de voluntariedad laboral:** «no contestes nada que tu contrato o tu centro consideren reservado; si dudas, no lo pongas» (ya incluido arriba). Hoy el guion solo habla de identificar a personas o al centro.
3. **Combinaciones que identifican, aunque cada campo no lo haga.** El puesto, el turno, un número de residentes y el programa informático, juntos, pueden señalar un centro concreto a quien lo conozca. Propuestas:
   - **E1** (cifra de residentes por turno): pasar de cifra a **rangos** (por ejemplo, «menos de 15», «15 a 30», «más de 30») o quitar la cifra y hablarlo en la llamada.
   - **D2** («cómo se llama el programa»): **sacarlo del formulario** y, si hace falta, preguntarlo en la llamada. En el formulario aporta poco (la persona colaboradora no conoce ResidApp) y es el dato que más acerca al centro.
   - Los selectores «¿Dónde? residencia actual / anterior» están bien; pero las respuestas sobre el centro anterior son más seguras que las del actual: recordarlo en la llamada.
4. **Quién sabe que la persona colaboradora participa.** Con una sola participante, «conclusión generalizada» no equivale a «anónima»: cualquiera que sepa que la persona colaboradora colabora la reconocerá en cualquier conclusión que describa un flujo de trabajo propio del centro (considerando 26: hay que tener en cuenta «todos los medios […] que razonablemente pueda utilizar […] cualquier otra persona»). Regla: **a CJ y al repositorio llegan conclusiones sin puesto, sin número de residencias, sin turno ni cifras, y solo si se contrastan con más de una fuente.** [Decidir Orlando] si CJ sabe siquiera que existe esta colaboración, y que lo sepa solo con permiso de la persona colaboradora.
5. **El nombre de la ruta en un repositorio público.** [Hecho] La ruta del formulario, la rama y la carpeta de documentación usan un nombre neutro («entrevista-turno»), que no dice nada de la persona; se cambió el 2026-12-14, antes de publicar nada. [A verificar por Orlando] Tampoco debe haber en la rama, en el título del PR ni en el mensaje del commit nada que describa a la persona colaboradora más allá de «una persona colaboradora».
6. **La llamada.** Sin grabación ni transcripción automática (una grabación de voz es un dato personal más, y una transcripción por IA sería un segundo destinatario). Las notas son parte de este tratamiento (mismo plazo, mismo borrado).

### 5.4 Reconocimiento y compensación

Si alguna vez se le agradece con algo material, o se la cita en alguna parte, será con su permiso expreso y por separado; no forma parte de este tratamiento. [A verificar] si quiere ver cómo se resumen sus aportaciones antes de que lleguen a CJ. Es una garantía barata y la refuerza como persona informada.

---

## 6. Datos de terceros que se cuelen (residentes, compañeros)

**Posición.** Orlando no es responsable de los datos de los residentes (lo es la residencia de la persona colaboradora). Pero **recibirlos sin base** lo convierte en destinatario de datos de salud (art. 9.1: «Quedan prohibidos […] datos relativos a la salud»), y la persona colaboradora habría roto su deber de reserva (apartado 5.1). Por eso la prevención se hace antes y la corrección, inmediata.

### Prevención (ya en el guion, con dos refuerzos baratos)

- La bienvenida y el aviso final ya lo piden. Añadir **dos ejemplos de lo que no se escribe** («Sra. de la 12», «el doctor X», «mi supervisora de la planta 2»): los cargos que señalan a una persona cuentan.
- **[Recomendable, no imprescindible]** Un aviso en el cliente, sin enviar nada, que se muestre al marcar «Listo para Orlando» si el texto contiene patrones evidentes (dígitos con forma de teléfono, DNI o correo, palabras como «habitación» o «hab.»). Es un aviso, no un bloqueo; da falsa sensación de seguridad si se vende como filtro. No lo haría obligatorio: el control es la lectura previa de Orlando.

### Si aparece algo (procedimiento corto para el README)

1. **Orlando lo ve en su lectura previa, y no lo pasa a Claude.** Si lo detecta después de pasarlo, anota qué categoría fue (nombre de compañero, dato de salud…), cuándo, y en qué sesión; no copia el dato a la anotación.
2. **Lo sustituye** por «[quitado]» en su copia local y en las fichas.
3. **Lo corrige en el servidor** (procedimiento «cómo corregir un dato identificativo que se haya colado», del apartado 4 del guion). La corrección debe tocar también la copia `.anterior`.
4. **Informa a la persona colaboradora** de qué se ha quitado y por qué (art. 5.1.c y minimización); **no** contacta con el centro: no sabemos cuál, y avisar rompería lo que más protege a la persona colaboradora. Si es un dato de salud de un residente, la decisión de avisar a su propio DPO o dirección es de la persona colaboradora; Orlando le ofrece esa opción y no la hace por ella. [A verificar por abogado] si Orlando tiene alguna obligación propia de notificación; mi lectura es que no (no es responsable de ese tratamiento), pero es el punto más delicado.
5. **Plazo:** el mismo día que se detecta.
6. **Información a la persona nombrada (art. 14).** No se puede dar: no sabemos quién es, y el art. 11 RGPD (tratamiento que no requiere identificación) y el art. 14.5.b (esfuerzo desproporcionado) lo cubren, siempre que el dato se borre de inmediato y no se use.
7. **Si ya pasó por Claude:** no hay manera de borrar ese envío concreto; cuenta como copia hasta que caduque su retención (apartado 3, punto 6). Se anota.

---

## 7. Otras cosas que cambiar o decidir antes de construir

### Imprescindible antes de que la persona colaboradora reciba el enlace

1. **Texto de bienvenida y segunda capa** del apartado 2, validados por una persona experta.
2. **Pantalla de aceptación** que bloquee el guardado hasta que la persona colaboradora la marque, con versión del texto y fecha del servidor en el JSON (art. 7.1, considerando 42).
3. **Cuenta de Claude** (apartado 4.1) confirmada: comercial, DPA aceptado, entrenamiento sin activar. Si no, sin Claude.
4. **Lista de borrado y procedimientos** del apartado 3 y 6 en `docs/entrevista-turno/README.md`.
5. **Retirar de la invitación y del formulario** lo que acerca al centro: nombre del programa (D2) y cifra de residentes (E1) por rangos.
6. **Nombres neutros** en la ruta, la rama y los documentos (apartado 5.3, punto 5): hecho el 2026-12-14.
7. **Invitación:** añadir la advertencia del dispositivo y la red, y que no hace falta que contacte con su centro.

### Recomendable

- Un botón **«Retirarme y borrar lo que he escrito»** que borre el fichero del servidor y la copia del navegador. Con el consentimiento como base, retirarse debe ser «tan fácil como darlo» (art. 7.3); escribir a Orlando por su canal cumple si el canal es inmediato, pero el botón evita depender de él.
- Que el botón «Seguir otro día» recuerde que el borrador **sigue** en el servidor, y que el navegador ofrezca «Salir y borrar esta copia».
- `X-Robots-Tag: noindex` en `/entrevista-turno` además de `Cache-Control: no-store` (el guion ya prevé lo segundo).
- Si la persona colaboradora prefiere escribir en la segunda vuelta, el segundo formulario (con lo «que he entendido») recibe el mismo tratamiento: misma información, mismo plazo, mismo borrado, misma aceptación (ya cubierta por la primera, si la bienvenida lo anuncia: «y, si lo prefieres, un segundo formulario»).

### Otras obligaciones, y por qué no hacen falta o son pequeñas

- **Registro de actividades (art. 30).** El art. 30.5 exime a quien emplea a menos de 250 personas «a menos que el tratamiento […] pueda entrañar un riesgo […], no sea ocasional, o incluya categorías especiales». Este es ocasional y sin categorías especiales; aun así, **una línea** en el registro propio del proyecto (como se recomendó para el aviso a CJ) cuesta nada y ayuda a demostrar responsabilidad proactiva (art. 5.2, art. 24). *[Nota de 2026-12-23: hecho; es la entrada 5 del registro de actividades de Orlando como responsable, borrador sin validar en `residapp-empresa` (`registro-actividades.md`).]*
- **EIPD (art. 35).** [Suposición] No hace falta: una persona, sin datos de salud previstos, sin seguimiento ni decisión. Busqué en la lista de la AEPD (`aepd-lista-eipd.txt`) los supuestos de empleados, trabajadores, profesionales y voz y no encontré ninguno aplicable. Conviene una nota de dos líneas con esta razón en el registro. *[Nota de 2026-12-23: está en la entrada 5.]*
- **Delegado de protección de datos.** No es obligatorio aquí; el DPO real del proyecto sigue pendiente por otros motivos (ADR 0007).
- **LSSI art. 22.2.** La cookie de sesión de acceso y la copia del borrador en el navegador se usan «en la medida que resulte estrictamente necesario, para la prestación de un servicio […] expresamente solicitado por el destinatario»: no necesitan banner. Basta con decirlo en la segunda capa. (El texto consolidado local del art. 22.2 aún cita la antigua LO 15/1999: es el estado del BOE, no un error mío.)
- **Seguridad (art. 32).** Una clave compartida por persona, una pausa por intento fallido, ficheros fuera del repositorio, JSON con escritura atómica: proporcionado para una persona y datos de bajo riesgo, **con la condición de que Orlando cifre el disco local y no sincronice `privado-local/`** [A verificar]. Que el fichero del servidor esté cifrado en reposo es el estándar de Azure; [A verificar] en dev.
- **Acceso técnico a los borradores.** Quien administra el App Service puede abrirlos. Compromiso de Orlando: no lo hace ni lo permite a ninguna sesión de IA (ninguna sesión de Claude lee la carpeta del servidor, solo la copia local ya marcada como lista).
- **Pruebas y datos de ejemplo.** Las pruebas funcionales y las capturas del navegador (apartado 4 del guion) usan **texto inventado**; nunca respuestas de la persona colaboradora, ni siquiera «para probar».
- **Producción.** Coincido con el guion: fuera de producción, como `/pendientes-cj` (ADR 0014; `entorno-produccion-lectura-dpo.md`, línea 219).

---

## A verificar o decidir (resumen)

**Decidido por Orlando el 2026-12-14** (sustituye a la lista de decisiones abiertas de esta lectura; donde choque con el texto de arriba, manda esto):

1. **Responsable:** Orlando, como persona. **Contacto:** «escríbele por el mismo canal por el que te envió el enlace» (no se publica ninguna dirección en el repositorio).
2. **Base:** consentimiento, con pantalla de aceptación previa; el servidor no guarda nada antes y anota la versión del texto y la fecha.
3. **Plazos:** 3 meses desde el primer «Listo», 30 días para el borrador sin marcar, 7 días para vaciar el servidor tras el cierre.
4. **Sin IA:** la cuenta de Claude es de consumo, así que **las respuestas no pasan por ninguna herramienta de IA**; Orlando las lee y prepara las fichas a mano. La primera y la segunda capa no nombran a Anthropic ni a ninguna IA; quedan sin efecto los puntos de esta lectura sobre la transferencia a Anthropic y su retención, salvo que se cambie esta decisión (entonces, nueva lectura).
5. **Aceptación previa** (imprescindible) y botón **«Retirarme y borrar lo que he escrito»**, con confirmación.
6. **D2 sin el nombre del programa** y **E1 en rangos**.
7. **CJ** conoce a la persona colaboradora y estará al tanto de todo, **también de las respuestas**: las leen Orlando y CJ juntos desde la copia de Orlando (en persona o compartiendo pantalla), sin crear copias nuevas. CJ revisa el cuestionario por su cuenta antes del envío y puede estar en la llamada de la segunda vuelta. El texto de información debe decir que CJ las lee.
8. **Nombre neutro** «entrevista-turno» en la ruta, la rama y los documentos.
9. **Al construirlo (2026-12-14):** lo escrito **no se guarda en el navegador** (solo en el servidor; la página avisa y reintenta si no hay conexión), así que no hay copia en el dispositivo de la persona que borrar (apartado 3, punto 8), y la segunda capa lo dice. Las anotaciones sin contenido van en `registro.json` (aceptación, retirada y borrado). Detalle técnico y procedimientos en `docs/entrevista-turno/README.md`.
10. **Ordenador de Orlando (comprobado por Orlando el 2026-12-14):** `privado-local/` no se sincroniza con ninguna nube, y el disco tiene activado el cifrado de dispositivo de Windows desde el 2026-12-14, con la clave de recuperación en su cuenta de Microsoft y en una copia en papel fuera del portátil. Con esto se cumple la condición de seguridad del apartado 7 («que Orlando cifre el disco local y no sincronice `privado-local/`») y la comprobación pendiente del apartado 3, punto 4, queda hecha.
11. **Texto de información validado por Orlando el 2026-12-14**, tal como está en `docs/entrevista-turno/turno.html` (`data-aviso="2026-12-14"`), sin persona experta. Lo leyó en la página de dev, como lo verá la persona colaboradora. Quedan como **riesgo asumido por Orlando**, sin resolver por una persona experta, los puntos 1, 3 y 4 de la lista siguiente: el texto en conjunto, el bloqueo de la LOPDGDD art. 32 (el texto promete borrar el contenido, no un borrado sin rastro, y no fija cuánto se conserva la anotación sin contenido) y si habría que avisar a alguien si se cuela un dato de salud de un residente. Se comprobó que el servidor está en España (región Spain Central de Azure), como dice el texto. Los borrados a los 3 meses y a los 30 días los hace Orlando a mano con `tools/entrevista-turno.ps1`.

**A verificar (persona experta o fuente oficial):**
1. El conjunto del texto de información (apartado 2).
2. La garantía de la transferencia a Anthropic (DPA con cláusulas tipo, marco UE–EE. UU.) en el contrato real.
3. LOPDGDD art. 32 (bloqueo): si procede conservar algo y cuánto, o basta una anotación sin contenido.
4. Si Orlando tiene alguna obligación de aviso cuando se cuela un dato de salud de un residente (mi lectura: no).
5. Qué copias de Azure y qué registros existen en dev y cuánto duran.
6. Plazos de Anthropic en el contrato aplicable (los citados son los de su documentación pública, leída el 2026-12-14).
7. Si la sociedad futura, de constituirse, tiene vínculos que sitúen el tratamiento en el ámbito de la APDCAT (improbable).
8. Qué dice el contrato o el convenio de la persona colaboradora sobre confidencialidad (lo verifica ella, no Orlando).
