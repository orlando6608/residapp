# Canal «Sugerencias y fallos»: lectura de protección de datos

**BORRADOR del agente `dpo-residapp`, 2026-11-27. Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Es una segunda lectura experta, no un dictamen, y no sustituye al delegado de protección de datos que la residencia piloto necesita.

Objeto: un diseño solo conversado. No hay nada construido ni ADR. No se ha tocado código ni otros documentos.

Etiquetas: **[Hecho]** verificado en el repositorio o leído en el texto de la norma; **[Suposición]** mía; **[Decidir]** lo fija Orlando, CJ, la dirección del centro, el DPO real o un abogado; **[A verificar]** no comprobado.

Las citas legales salen de `normativa-local/` (comprobada el 2026-11-20): RGPD consolidado a 2016-05-04; LOPDGDD (BOE actualizado el 2026-10-08); Reglamento de IA consolidado a 2026-07-27; Llei 32/2010 (BOE, 2026-11-17, en castellano); Estatuto de los Trabajadores (BOE, 2026-11-19); lista de EIPD de la AEPD; directrices 07/2020 del CEPD (en inglés). Un texto consolidado no es la versión oficial.

## 0. Palabras que se usan

| Término | En lenguaje corriente |
|---|---|
| Responsable | Quien decide para qué y cómo se usan los datos. Aquí, normalmente, el centro. |
| Encargado | Quien trata datos por cuenta del responsable y solo según sus órdenes. Aquí, ResidApp. |
| Subencargado | Empresa que el encargado contrata para tratar esos datos (Azure, Mistral). |
| Categoría especial | Datos que la ley protege más, entre ellos los de salud. |
| EIPD | Evaluación de impacto: análisis escrito de riesgos antes de empezar un tratamiento delicado. |
| ADR | Documento donde el proyecto deja escrita una decisión de arquitectura. |
| Retención cero | Modo en que el proveedor no conserva lo que se le envía más allá de contestar. |
| Seudónimo | Dato sin nombre que, combinado con otro, vuelve a señalar a una persona. Sigue siendo dato personal. |
| Control sin IA | Comparación mecánica del texto con listas y formatos (nombres, teléfonos, habitaciones). |
| Oráculo | Pantalla que, por cómo contesta, deja averiguar algo que no debería verse (por ejemplo, si alguien vive en el centro). |
| TempData | Mensaje que la aplicación pasa de una pantalla a la siguiente; en ASP.NET viaja por defecto en una cookie del navegador. |

## 1. Conclusión

| Variante | Desarrollo con datos inventados (pruebas de CJ) | Centro real |
|---|---|---|
| **Sin IA** | **Admisible con condiciones.** Se puede construir una vez haya ADR y Orlando apruebe el cambio de base de datos. | **Admisible con condiciones**: contrato que lo incluya, información al personal, plazos, procedimiento y política actualizada. |
| **Con IA (Mistral)** | **Admisible con condiciones**, solo con textos inventados y tras un ADR nuevo y el visto bueno de CJ (apartado 3.7). | **Hoy no.** Admisible más adelante si se cumplen todas las condiciones de 3.4. No la recomiendo en la primera versión. |

**El riesgo más importante.** Un texto libre acabará llevando datos de salud e identificativos de residentes. En el flujo propuesto salen hacia Mistral **antes** de que la persona confirme nada, y llegan a Plataforma, que por diseño no ve residentes (`docs/decisiones-arquitectura/0006-perfil-plataforma.md:15-17`). Ningún filtro puede garantizar que no ocurra.

**El segundo riesgo** no es de datos sino de seguridad de la persona residente: que quien escribe crea que ya ha avisado de algo.

**Recomendación.** Construir primero la variante sin IA, con formulario guiado. La propia exigencia de que el canal funcione sin IA demuestra que la IA es una ayuda y no una necesidad. El proyecto ya dice que «la IA solo se usa donde las reglas deterministas no bastan» (`0011-arquitectura-ia.md:78`) y la ley pide datos «limitados a lo necesario» (RGPD art. 5.1.c).

## 2. Hallazgos por orden de gravedad

### H1. La IA no puede ser el filtro de lo que recibe ella misma
- «Quitar la información privada» con IA protege lo que llega a Plataforma, no lo que llega a Mistral. Para quitar un dato, Mistral ya lo ha recibido. La confirmación de la persona (paso d) es posterior a ese envío.
- Contradice reglas aceptadas: «Al proveedor no va nada que identifique al residente» (`0011:37`); se descartó «Anonimizar antes de enviar como garantía principal» (`0011:80-81`); la IA no «resume» datos de residentes (criterio de 2026-10-21, `0011:71`).
- Norma: RGPD art. 9.1 (prohibición general sobre datos de salud) y art. 25.1 (protección desde el diseño). **[Suposición]** No encuentro una condición del art. 9.2 que cubra con comodidad enviar un dato de salud de un residente a un tercero para resumir un comentario sobre el producto. La del art. 9.2.h habla de «asistencia o tratamiento de tipo sanitario o social, o gestión de los sistemas y servicios de asistencia sanitaria y social». Por eso el diseño debe tratar cualquier dato de salud como **un fallo que se evita y se corrige**, no como algo previsto.
- Acción: condiciones de 3.4. La principal es que la IA sea un **botón que la persona pulsa**, con aviso previo, y no un paso automático.

### H2. Un informe de fallo puede ser una brecha de seguridad
- «Me aparecen las alergias de otra persona» o «veo residentes de otra unidad» es un fallo y, a la vez, un posible acceso no autorizado y un riesgo asistencial.
- Si llega directo a Plataforma sin pasar por el centro, ResidApp **ya tiene conocimiento**. RGPD art. 33.2: «El encargado del tratamiento notificará sin dilación indebida al responsable del tratamiento las violaciones de la seguridad de los datos personales de las que tenga conocimiento». El centro tiene, «de ser posible», 72 horas desde que le consta (art. 33.1).
- Acción (condición): casilla «He visto datos que no debería ver, o datos equivocados de una persona»; esos mensajes van primero, con aviso a quien opera Plataforma (correo **sin el texto**), plazo máximo de lectura escrito y aviso al centro. Quien escribe ve además: «Avisa ahora también a tu centro». Un buzón que nadie lee a diario no es admisible para este caso.

### H3. Falsa sensación de haber avisado
- Con el flujo propuesto, «Alberto se ha caído» se detendría en el paso (b) con la petición de quitar el nombre. Eso invita a reescribirlo («un residente se ha caído») y a creer que así sí llega.
- Norma: RGPD art. 5.1.a (lealtad y transparencia). El resto es seguridad asistencial.
- Acción (condición): **todo** mensaje de bloqueo o de rechazo, también el del control sin IA, empieza por «No se ha enviado nada y no se ha avisado a nadie». El aviso fijo se ve en todos los pasos. El enlace depende del perfil; Administración y Dirección no registran actos clínicos, así que ahí se remite al canal del centro, sin que la aplicación dicte cuál.

### H4. Plataforma pasa a leer texto libre de todos los centros
- **[Hecho]** Plataforma «no ve residentes ni contenido clínico» (`0006:15-17`); su salto entre centros está limitado por tabla y operación, y no lee la auditoría ajena (`0008-multicentro-y-grupos.md:60-65`); «ninguna consulta ni clave foránea nueva cruza centros fuera del perfil `PLATAFORMA`» (`0008:82`).
- **[Hecho]** La política dice «No ve residentes ni contenido clínico» (`Privacy.cshtml:129`) y «ResidApp no usa tus datos para sus propios fines» (`Privacy.cshtml:39`; `politica-privacidad-portal.md:41`).
- Acción: ADR que cambie el 0008 (Plataforma lee una tabla nueva de todos los centros), tabla bajo la seguridad por filas, sin exportación, sin envío del texto por correo y mostrado como texto plano.

### H5. Usar las sugerencias para mejorar el producto puede convertir a ResidApp en responsable
- RGPD art. 28.10: el encargado que determina fines y medios «será considerado responsable del tratamiento con respecto a dicho tratamiento».
- LOPDGDD art. 33.2: «Tendrá asimismo la consideración de responsable del tratamiento quien figurando como encargado utilizase los datos para sus propias finalidades». El mismo apartado añade el caso de quien «en su propio nombre y sin que conste que actúa por cuenta de otro, establezca relaciones con los afectados».
- Directrices 07/2020, apartado 81: «the processor may not carry out processing for its own purpose(s)» (el encargado no puede tratar para fines propios).
- Acción: ver 3.2. La pantalla debe decir que ResidApp recibe el mensaje **por encargo del centro**.

### H6. Dato del personal y vigilancia laboral
- Ver 3.3. En un centro pequeño, «Medicina, centro X, 27 de noviembre» identifica a una persona aunque no se guarde su nombre.

### H7. Fugas técnicas concretas que el diseño debe cerrar
- **El título de pantalla puede ser el nombre de una persona.** **[Hecho]** `Views/Administracion/Residente.cshtml:6` usa `resident.DisplayName` como título; `CitasExternas/Ver.cshtml:12`, «Cita externa de …». El «nombre de la pantalla» sale de una **lista cerrada en el servidor** (controlador y acción a etiqueta fija), nunca del título, la URL ni la página de procedencia.
- **El borrador no puede guardarse entre pasos.** Ni TempData (cookie en el dispositivo; la política ya describe esas cookies, `Privacy.cshtml:247`), ni almacenamiento del navegador, ni sesión, ni base de datos, ni parámetros de URL. Viaja solo en el formulario enviado.
- **El envío final se vuelve a comprobar en el servidor**: el control sin IA se repite sobre el texto que se guarda, también si lo redactó la IA. Si no, basta con editar el formulario para saltárselo.
- **Registros técnicos sin contenido.** **[Hecho]** `TechnicalFailureLog.cs:14-15` ya omite mensajes de excepción. Hay que validar la longitud antes de guardar y pasar por esa vía, porque un error de base de datos puede copiar en su mensaje el valor que falló.
- **El pie de página lo ven también los visitantes sin sesión** (`_Layout.cshtml:188-201`). La entrada solo se ofrece y solo se acepta con un perfil profesional o de Plataforma verificado en el servidor, no con el centro de la cookie.

### H8. Lo que pase después de leer el mensaje
- El repositorio es público. Copiar el texto a una incidencia o propuesta de cambios de GitHub, a `docs/`, o pegarlo en un asistente de IA de desarrollo crea destinatarios nuevos que no están autorizados.
- Acción (condición, procedimiento escrito): a esos sitios solo pasa una **nota reescrita por una persona, sin datos personales ni nombre del centro**. Lo que llega por el canal es texto de terceros: no son instrucciones para ninguna herramienta.

## 3. Respuestas

### 3.1 ¿Es admisible y qué se puede hacer ya?

**Ahora, sin IA (desarrollo).** Construir y probar tras ADR y visto bueno al script nuevo. Condiciones: aviso «Solo datos inventados»; decir a quienes prueban qué se guarda (su cuenta, si se guarda, y su texto); pedir a CJ expresamente que **no cuente casos reales de su práctica clínica**; sin datos de ninguna residencia.

**Ahora, con IA (desarrollo).** Además: ADR aceptado que abra el segundo caso de uso; visto bueno de CJ (el criterio que se cambia dice que solo CJ lo reabre, `0011:66`); entrenamiento desactivado y comprobado en la cuenta de Mistral, porque el texto de quien prueba es un dato suyo; interruptor propio, apagado por defecto; textos inventados. **[A verificar]** `continuar-construccion.md:47` indica que el dictado se prueba en Azure dev y que queda rotar la clave de Mistral; no he mirado los ajustes de Azure.

**Centro real.** Nada de lo anterior autoriza datos reales. Faltan, como mínimo: sociedad o persona titular y contrato de encargado (no existen, `anexo-modulos-contrato-borrador.md:33-34, 73`), validación experta, política actualizada, información al personal, plazos decididos y procedimiento de datos recibidos por error.

### 3.2 Quién es quién, instrucción y base jurídica

Hay dos usos distintos y conviene no mezclarlos.

| Uso | Papel propuesto | Qué hace falta |
|---|---|---|
| **A. Soporte**: recibir fallos y sugerencias, arreglar, avisar de incidentes | Centro responsable, ResidApp encargada (`0007:6-7`) | Contrato del art. 28.3 que nombre el canal, la finalidad, los datos y las personas (personal del centro) |
| **B. Mejora del producto** para todos los centros | **Opción B1 (recomendada):** como encargada, ResidApp saca de cada mensaje una **nota de mejora sin datos personales** y usa solo esa nota. **Opción B2:** ResidApp es responsable de los datos del autor para su propia mejora | B1: instrucción escrita en el contrato que lo permita. B2: base propia (art. 6.1.f), información del art. 13, derecho de oposición (art. 21) y registro propio (art. 30.1). Nunca datos de salud: ResidApp no tendría condición del art. 9 |

- **Instrucción del centro: sí hace falta.** Art. 28.3.a: «únicamente siguiendo instrucciones documentadas del responsable». Basta una cláusula del contrato o del anexo; no un acuerdo aparte **[Decidir abogado]**.
- **Mistral para esta función: autorización escrita.** Art. 28.2: el encargado «no recurrirá a otro encargado sin la autorización previa por escrito, específica o general». Lo redactado hoy autoriza a Mistral solo para el dictado.
- **Base del centro** para los datos de su personal: **[Suposición]** interés legítimo (art. 6.1.f) en un centro privado; misión de interés público (art. 6.1.e) en uno público, porque la letra f «no será de aplicación al tratamiento realizado por las autoridades públicas en el ejercicio de sus funciones». No el consentimiento: entre empleado y empleador cuesta que sea libre. **[Decidir DPO real]**
- **Plataforma que informa de un fallo**: es personal de ResidApp; ahí ResidApp es responsable. En desarrollo, el proyecto (misma lectura que `aviso-cj-notas-lectura-dpo.md`).
- **Autoridad de control** (Llei 32/2010, art. 3). Centro público o ente dependiente (letras a a d), o entidad privada con mayoría pública de capital, ingresos o dirección (letra e): APDCAT. Entidad privada que presta servicios públicos mediante gestión directa o indirecta, por ejemplo concertada (letra f): APDCAT solo «si se trata de ficheros y tratamientos vinculados a la prestación de dichos servicios»; si este canal lo está es discutible. Centro privado sin nada de eso: AEPD. ResidApp como responsable en la opción B2: **[Suposición]** AEPD. **Falta saber la titularidad del centro piloto.** Si es público o concertado, revisar además el Esquema Nacional de Seguridad **[A verificar]**.

### 3.3 Datos del personal

**Qué guardar.**

| Opción | A favor | En contra |
|---|---|---|
| 1. Cuenta en cada mensaje, oculta en pantalla | Permite contestar y atender derechos | Más datos; quien administra la base los une |
| 2. **Centro, perfil, versión y fecha sin hora; sin cuenta** (recomendada) | Minimiza (art. 25.2) | No es anónimo; no se puede contestar |
| 3. Opción 2 y casilla voluntaria «Quiero que me puedan contactar» | Guarda la cuenta solo si la persona lo elige | Una casilla y un borrado más |

- Recomiendo la **3**. La casilla no es la base jurídica del canal: solo decide si se guarda un dato de más.
- **No prometer anonimato.** **[Hecho]** El alcance exige que «toda actuación» conserve cuenta, perfil, ámbito y hora (`alcance.md:34`), hay registros de sesión e IP, y el estilo de escribir delata. Si se audita el envío con cuenta y hora, esa fila permite unir autor y texto. **[Decidir]** si el envío sin IA se audita o basta la propia fila del mensaje.
- Las acciones del canal **no entran en la lista cerrada** que ve Administración (`AdministrativeAudit.cs:17-22`): hoy una acción nueva no aparece si no se añade.
- Centro pequeño: la lista de sugerencias no necesita mostrar el centro; la de fallos sí (reproducir y avisar). Se guarda siempre y se muestra según el tipo.
- **Límite de finalidad** (art. 5.1.b), escrito en contrato y pantalla: no se usa para evaluar, sancionar ni medir a nadie; sin recuentos por persona ni por perfil dentro de un centro. El art. 20.3 del Estatuto permite al empresario controlar el cumplimiento laboral; este canal no es esa herramienta.
- **Envío directo y centro.** Es admisible que Administración no revise antes. Pero el centro, como responsable, puede pedir lo enviado desde su centro (art. 28.3.e y h): hay que decirlo al personal. Basta entrega a petición, sin pantalla.
- **No es un canal de denuncias ni de quejas laborales o asistenciales.** Decirlo en pantalla. **[A verificar abogado]** el encaje con la normativa de protección de informantes, no comprobada aquí.
- **Representación de las personas trabajadoras.** **[A verificar con asesoría laboral]** si hay que informarla. El art. 64.4.d del Estatuto cubre algoritmos o IA «que afectan a la toma de decisiones que pueden incidir en las condiciones de trabajo»; **[Suposición]** no aplica si la salida no se usa para eso.

**Información que debe darse (art. 13)**: ver los textos del apartado 5. La segunda capa va en la política, e incluye que escribir es voluntario (art. 13.2.e).

### 3.4 Texto libre a Mistral

#### Qué falla en el control de nombres

- Apodos y diminutivos («Quimet», «la Pepi», «Berto»); variantes castellano y catalán (Josep, José, Pep).
- Erratas, falta de acentos, apellido suelto, iniciales, nombres partidos o pegados.
- Referencias sin nombre: «la de la 12», «el señor del oxígeno de la segunda planta», «la que ingresó el lunes», «la hija de la de la 204».
- Una enfermedad rara, o edad, sexo y suceso: en un centro de pocas plazas identifica sola.
- Personas que no están en las listas: otros profesionales externos, visitas, residentes de otro centro (cuenta con varios centros), o de baja o fallecidos si la lista no los incluye.
- Compañeros y compañeras de trabajo.
- Datos pegados desde un mensaje de error o desde la dirección de la página.
- **Falsos positivos** frecuentes: Dolores, Rosa, Pilar, Luz, Mar, Sol, Consuelo, Remedios, Cruz, Paz, Pau. «No puedo registrar dolores» no puede quedar bloqueado sin salida.
- **Oráculo:** si se busca en todo el centro, cualquiera con acceso puede teclear un apellido y saber, por el bloqueo, si vive allí o si hay un familiar con ese apellido, aunque su perfil no lo vea. Un mensaje igual para todos no lo evita con apellidos raros.
- **Plataforma** no ve residentes: para ese perfil no puede haber lista de ningún centro.

#### ¿Bastan el control y la confirmación?

**No.** Reducen el riesgo, no lo eliminan, y la confirmación llega tarde para Mistral.

#### Control sin IA que propongo

1. Lista de personas **que quien escribe ya puede ver** (incluidas bajas dentro de su ámbito) y personal que su perfil ve. **[Decidir]** frente a «todo el centro».
2. Lista general de nombres y apellidos frecuentes en castellano y catalán (**[A verificar]** fuente y licencia).
3. Formatos: DNI o NIE, tarjeta sanitaria, teléfono, correo, direcciones web, identificadores largos, «habitación», «cama», «plaza» seguidos de número, tratamientos seguidos de palabra («Sra.», «Don»).
4. Coincidencia con la lista 1: hay que cambiar el texto. Coincidencia solo con 2 o 3: la persona puede declarar «No es un dato de una persona» y enviar **sin IA**. Cualquier coincidencia, descartada o no, **impide usar la IA** con ese texto.
5. No registrar el texto ni la coincidencia.
6. Límite corto de longitud (propongo 600 caracteres, **[Decidir]**), sin adjuntos, y para fallos tres casillas guiadas: «¿Qué estabas haciendo?», «¿Qué esperabas?», «¿Qué ha pasado?».
7. Conjunto de frases inventadas con trampas, que CJ revise, para medir lo que se cuela y los fallos legítimos rechazados.

#### Condiciones de la IA (todas, antes de un centro real)

| # | Condición |
|---|---|
| 1 | ADR nuevo que cambie el 0011, con el caso de uso, por qué no bastan las reglas y visto bueno de CJ (`0011:93-94`). |
| 2 | Botón voluntario «Ayúdame a resumirlo», con aviso **antes** de enviar. El envío sin IA siempre disponible y en el mismo plano. |
| 3 | A Mistral va solo el texto: ni cuenta, ni centro, ni perfil, ni pantalla. |
| 4 | Contrato: confirmación escrita de que cubre datos de salud que puedan colarse. **[Hecho, resumen automático de 2026-11-27, no literal]** El anexo de tratamiento de Mistral (en vigor desde el 27-07-2026) dice «Special categories of personal data (if applicable): None». |
| 5 | Entrenamiento desactivado y comprobado. El mismo resumen indica que Mistral puede entrenar «unless Customer is or has opted-out of training». No usar las valoraciones de «me gusta». |
| 6 | **Retención cero aprobada por escrito.** Su documentación la limita a pago por uso, requiere aprobación y excluye modelos de prueba (resumen de 2026-11-27). Comprobar que los modelos con nombre «latest» no lo son. |
| 7 | Región de la UE confirmada por escrito, lista de subencargados y garantía si hay transferencia (arts. 44 y siguientes). |
| 8 | Autorización del centro para esta función (art. 28.2) e interruptor por centro, apagado por defecto, con corte global escrito. |
| 9 | Auditoría sin contenido **antes** de enviar; si no se puede escribir, no sale nada (igual que el dictado). |
| 10 | Respuesta con esquema cerrado (tipo y resumen), registro técnico sin contenido (como `MistralClient.cs:15-17`) y nada persistido. Límite de usos por cuenta. |
| 11 | Transparencia: «Este resumen lo ha hecho una IA (Mistral). Puede equivocarse: revísalo». Reglamento de IA art. 50.1 (informar de que se interactúa con una IA) y 50.5 (a más tardar en la primera interacción), aplicable desde el 2026-08-02 (art. 113). Art. 4.1: apoyar la alfabetización en IA del personal. |
| 12 | La clasificación **orienta, no veta**: la persona puede corregir o enviar como fallo o sugerencia. |
| 13 | La salida no se usa para evaluar al personal. Si se usara para «supervisar y evaluar el rendimiento y el comportamiento», entraría en el anexo III, punto 4.b (alto riesgo). |
| 14 | EIPD previa. La lista de la AEPD pide evaluación «en la mayoría de los casos» con dos o más criterios; aquí pueden concurrir el 4 (categorías especiales), el 9 (personas vulnerables) y el 10 (uso innovador de tecnología). La hace el responsable (art. 35.1) con ayuda de ResidApp. |

**Art. 22 RGPD:** **[Suposición]** descartar un mensaje no produce efectos jurídicos ni similares sobre la persona, así que no es una decisión automatizada de ese artículo. El motivo para permitir corregir es la exactitud y la seguridad. **[A verificar]** si el art. 50.2 del Reglamento de IA (marcado de texto generado) alcanza a un resumen o cae en su excepción.

**Variante sin IA y EIPD:** **[Suposición]** no exige una evaluación propia; basta anotarla en la de la aplicación, con el riesgo de datos colados.

### 3.5 Conservación, auditoría, derechos y datos recibidos por error

#### Conservación (propuesta, ningún plazo es legal; art. 5.1.e)

| Dato | Propuesta **[Decidir]** |
|---|---|
| Borrador, texto original, mensajes bloqueados o rechazados | No se guardan nunca |
| Texto enviado | Hasta cerrarlo y 90 días más; tope de 12 meses desde que llegó, con borrado automático |
| Cuenta del autor (solo si pidió contacto) | Se borra al cerrar |
| Nota de mejora sin datos personales | Sin plazo propio |
| Marca de retirada o incidente, sin contenido | El del registro de brechas, sin decidir |
| Auditoría | El de la auditoría, sin decidir |
| Copias de seguridad | Caducan con su ciclo **[A verificar]** |
| Fin del contrato con un centro | Suprimir o devolver (art. 28.3.g) |

**La tabla del texto debe permitir borrar y sustituir.** No puede ser de solo añadir como la auditoría: sería repetir el problema de texto libre imborrable que ya está abierto (`antes-de-datos-reales.md`, apartado 2, punto 5).

#### Auditoría sin contenido

Uso de la IA, retirada de un texto, borrado, aviso al centro y entrega al centro. Sin texto, sin coincidencias, sin resumen. **[Decidir]** si se audita también el envío y la lectura en Plataforma.

#### Derechos

- Autor: se piden al centro; ResidApp ayuda (art. 28.3.e). Acceso, rectificación, supresión, limitación y oposición (art. 21 si la base es la letra e o f). Sin cuenta guardada, el art. 11.2 limita lo que se puede atender salvo que la persona aporte datos para identificar su mensaje: decirlo.
- Persona mencionada (residente, familiar, compañero): misma vía; el dato se retira.
- **[A verificar]** si al suprimir hay que bloquear (LOPDGDD art. 32.1: «El responsable del tratamiento estará obligado a bloquear los datos cuando proceda a su rectificación o supresión»). Es la misma decisión abierta de la anonimización de familiares.

#### Si a Plataforma le llega un dato personal pese a todo

1. No copiarlo, reenviarlo, capturarlo ni citarlo.
2. Pulsar «Retirar texto»: se sustituye en el acto y queda quién, cuándo y un motivo de lista cerrada. **Condición: ese botón existe desde la primera versión.**
3. Anotar el incidente sin el dato: fecha, centro, categoría, quién lo vio, si pasó por Mistral.
4. Avisar al centro sin dilación indebida. Un dato de un residente visto por quien no debe verlo se trata como **posible brecha** (art. 4.12: «comunicación o acceso no autorizados»). El centro decide si notifica a la autoridad (art. 33.1) y a las personas (art. 34), y la documenta (art. 33.5).
5. Si pasó por Mistral sin retención cero, pedir la supresión por escrito.
6. Revisar el filtro y, si se repite, apagar la IA o el canal.

Se añade al `protocolo-brechas-borrador.md`.

### 3.6 ¿Función base o módulo? ¿Es una finalidad nueva?

- **Canal sin IA: base.** Es soporte del servicio. «Disponible siempre» es admisible si el contrato lo recoge y el centro lo sabe.
- **Ayuda con IA: opcional por centro, apagada por defecto**, a petición del centro. Encaja con el mecanismo del ADR 0015 (usa un tercero, no guarda datos propios, `CenterModules.cs:39-47`), pero ese ADR define el módulo como compra con pago diferenciado (`0015:7`). **[Decidir]** módulo sin precio (cambia el 0015) o ajuste propio con la misma prueba de instrucción. El corte global actual (quitar la clave de Mistral) apagaría a la vez el dictado y esto: actualizar su procedimiento.
- **Sí hay novedades respecto a lo documentado:**

| Lo documentado | Qué cambia |
|---|---|
| El dictado es «el único caso de uso aprobado» (`0011:38`); «Lo que no recoja este ADR no está aprobado» (`0011:23`) | Segundo caso de uso |
| Mistral interviene «solo en los centros que tienen activo el módulo de dictado por voz» (`Privacy.cshtml:229`; `politica-privacidad-portal.md:229`) | Deja de ser cierto |
| «ResidApp no usa tus datos para sus propios fines» (`Privacy.cshtml:39`) | En riesgo si no se adopta la opción B1 |
| «No ve residentes ni contenido clínico» (`Privacy.cshtml:129`) | En riesgo por el texto libre |
| «Si una función no está aquí, es que no existe» (`Privacy.cshtml:51`) | Hay que describirla al construirla |

El canal es un **tratamiento nuevo** aunque sea sencillo. La mejora del producto es una **finalidad** que hoy no consta; si se parte de datos recogidos para otra cosa, art. 6.4 (compatibilidad) y art. 13.3 (informar antes).

### 3.7 Qué cambiar antes de construir

**Antes de escribir código**

1. ADR nuevo del canal: finalidad, papeles, datos, tabla, lectura entre centros (cambia 0006 y 0008), control sin IA, conservación. El script de base de datos lo aprueba Orlando.
2. Solo si hay IA: cambio del ADR 0011 (puede ir en el mismo ADR), cambio del 0015 si es módulo, y respuesta escrita de CJ.
3. `docs/producto/alcance.md`: añadir el canal (decisión de producto).

**Antes de un centro real**

4. Contrato de encargado y anexo de subencargados (Mistral, condicional a esta función) y ficha de privacidad de la ayuda con IA.
5. `Privacy.cshtml` y `politica-privacidad-portal.md`: apartados 1, 2.3, 4, 6, 8, 9 y 12.
6. Registro de actividades: línea del centro (art. 30.1), de ResidApp como encargada (art. 30.2) y, con la opción B2, de ResidApp como responsable. La excepción de menos de 250 personas no opera si el tratamiento «no sea ocasional» o incluye categorías especiales (art. 30.5).
7. EIPD (anotación o evaluación según 3.4).
8. Información al personal; protocolo de brechas; procedimiento de derechos; expurgo y supresión; corte global del dictado; apartado nuevo en `antes-de-datos-reales.md`.
9. Manual y Guía por perfil (agente `doc-usuario-residapp`).

## 4. Valoración del diseño

### Lo expresado por Orlando

| Punto | Valoración |
|---|---|
| 1. Disponible siempre en los perfiles | Admisible sin IA. «Siempre» no puede incluir la IA. |
| 2. Envío directo a Plataforma | Admisible con instrucción del centro, vía de incidentes (H2) y entrega al centro a petición. |
| 2. IA que resume y quita información privada | Resumir: admisible con condiciones. Quitar información privada: **no puede contarse como garantía** (H1). |
| 3. La IA descarta e informa de inmediato | Admisible con condiciones: aviso de «no se ha avisado a nadie» y posibilidad de corregir. |

### Lo propuesto por Claude

| Propuesta | Valoración | Cambio |
|---|---|---|
| Una entrada con selector de tipo | **Innecesaria** desde datos; dos botones valen igual | Decisión de producto |
| Contexto visible, sin URL ni capturas | **Condición** | Nombre de pantalla de lista cerrada; incluir y mostrar el centro; sin hora, IP ni datos del navegador salvo que se justifiquen |
| Aviso fijo | **Condición** | En todos los pasos; añadir «no es urgencias ni canal de denuncias» |
| (a) y (b) control de nombres sin IA | **Condición**, insuficiente sola | Alcance, formatos y reglas de 3.4; primero «no se ha enviado nada» |
| (c) IA clasifica y resume | **Opcional**, no es condición de nada | Botón voluntario; condiciones de 3.4 |
| (d) Ver y confirmar; guardar solo eso | **Condición** | Repetir el control en el servidor; sin guardar borrador |
| Mensaje claro si no se envía | **Condición** | Enlace según perfil |
| Funciona sin IA | **Condición** | Es el camino por defecto |
| Profesionales y Plataforma; Familia después | **Correcto** | Si se incluye Familia, nueva consulta; la entrada no sale en su diseño de página ni sin sesión |

### Flujo que propongo

1. Elegir tipo; formulario guiado con el aviso fijo y la casilla de «datos que no debería ver».
2. Control sin IA. Si falla: «No se ha enviado nada» y corregir.
3. Opcional, solo si el centro lo tiene y no hubo coincidencias: botón «Ayúdame a resumirlo».
4. Vista previa de exactamente lo que se guardará, con el contexto.
5. «Enviar»: el servidor vuelve a comprobar y guarda solo eso.

## 5. Textos propuestos (borrador)

**Aviso fijo**

> Esto llega a ResidApp, la empresa que hace la aplicación. **No avisa a tu centro ni a nadie sobre una persona residente** y no sirve para urgencias, quejas o denuncias. No escribas nombres, habitaciones ni datos de salud.

**Cuando no se envía**

> **No se ha enviado nada y no se ha avisado a nadie.** Si ha pasado algo a una persona residente, avisa ahora como se hace en tu centro y regístralo donde corresponda.

**Primera capa (junto al botón «Enviar»)**

> Responsable: [RESIDENCIA]. ResidApp lo recibe por su encargo para arreglar fallos y mejorar la aplicación. Se guarda tu texto, el tipo, la pantalla, tu perfil, el centro, la versión y la fecha [y tu cuenta solo si pides que te contactemos]. No es anónimo: [RESIDENCIA] puede pedir lo enviado desde el centro. No se usa para valorar tu trabajo. Escribir es voluntario. Se conserva [PLAZO]. Tus derechos: [CONTACTO DEL CENTRO O DPO]. [Más información].

**Antes de usar la IA**

> Si pulsas este botón, tu texto se envía a **Mistral AI**, una empresa externa, para proponer un resumen. Si no quieres, envíalo sin resumir.

Los textos finales van sin los corchetes pendientes y, si el centro lo pide, también en catalán.

## 6. Preguntas

**Para el DPO real o un abogado (por importancia)**

1. ¿Vale la opción B1 (encargada, con nota de mejora sin datos personales) o ResidApp es responsable de la mejora del producto?
2. ¿Es aceptable la ayuda con IA sabiendo que puede colarse un dato de salud? ¿Con qué condición del art. 9, si alguna?
3. ¿Basta la cláusula del contrato como instrucción y autorización de Mistral para esta función?
4. ¿Todo dato de residente que llegue a Plataforma es brecha, o incidente que el centro valora?
5. ¿Base jurídica de los datos del personal? ¿Hay que informar a su representación?
6. ¿Hay que bloquear antes de destruir un texto retirado?
7. ¿EIPD propia para la ayuda con IA?

**Para CJ**

1. ¿Reabre el criterio de que la IA no resume ni lee datos de residentes, para esta función?
2. ¿Valen las frases de prueba y los mensajes de rechazo? ¿Qué debe decir cada perfil sobre dónde registrar un suceso?

**Para la dirección del centro piloto**

1. ¿Es público, concertado o privado? ¿Quiere el canal, la IA y recibir lo que se envía?
2. ¿Quién recibe los avisos de incidente?

## 7. Decisiones de Orlando (de más a menos condicionante)

1. **¿IA en la primera versión?** Recomiendo que no.
2. **¿Mejora del producto como encargada (B1) o como responsable (B2)?** Recomiendo B1.
3. **¿Qué se guarda del autor?** Recomiendo centro, perfil y cuenta solo si la persona pide contacto.
4. **¿Quién lee el buzón, cada cuánto, y cómo se avisa de un incidente?**
5. **¿Alcance del control de nombres:** lo que ve quien escribe más lista general (recomendado) o todo el centro?
6. **¿Plazos de conservación?** Propuesta de 3.5.
7. **Si hay IA: ¿puede la persona corregir el descarte?** Recomiendo que sí.
8. **Si hay IA: ¿módulo sin precio o ajuste propio?**
9. **¿Entrega al centro a petición** (recomendado) o también pantalla para Administración?

## A verificar o decidir

- Titularidad del centro piloto, autoridad de control y Esquema Nacional de Seguridad.
- Texto literal y vigente del anexo de tratamiento de Mistral, entrenamiento, retención cero, región, subencargados y modelos «latest». Lo de 2026-11-27 es un resumen automático de [su anexo de tratamiento](https://legal.mistral.ai/terms/data-processing-addendum) y de [su página de retención cero](https://docs.mistral.ai/admin/monitor-comply/zero-data-retention); el resto, del dossier de 2026-10-23.
- Normativa de protección de informantes y deber de secreto profesional del personal sanitario: no consultados.
- Información a la representación de las personas trabajadoras.
- Art. 50.2 del Reglamento de IA.
- Ciclo de copias de seguridad de Azure y ajustes actuales de la Web App.
- Fuente y licencia de la lista general de nombres.
- Respuestas a las personas que escriben: no hay diseño; si se construyen, se revisan aparte.
- No he consultado guías del CEPD sobre reutilización de datos por el encargado distintas de las 07/2020.
