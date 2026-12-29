# Asistentes de inteligencia artificial: instrucción del centro a su personal

**BORRADOR — lo valida una persona experta (un delegado de protección de datos, también llamado DPO, o un abogado) antes de usarlo con datos reales.** Fecha del borrador: 2026-12-29. Responde al apartado 33 de [antes-de-datos-reales.md](antes-de-datos-reales.md).

Etiquetas: **[Hecho]** verificado en el repositorio o en el texto citado, **[Interpretación]** lectura de `dpo-residapp`, **[A verificar]** sin comprobar. Los huecos entre corchetes y en mayúsculas los rellena el centro.

## Parte 1. Nota para la dirección del centro (no se reparte)

**Para qué sirve.** Cualquiera puede pegar en un asistente de inteligencia artificial (IA) lo que ve en una aplicación, o dejar que lea la pantalla, y los datos de residentes acaban en una empresa con la que el centro puede no tener contrato. Este texto lo prohíbe y dice qué hacer si ocurre.

**Por qué lo firma el centro.** Es el *responsable* de los datos (decide para qué se usan) y quien dirige al personal. ResidApp es la *encargada* (los trata por cuenta del centro): le ofrece un punto de partida que usted puede cambiar, pero **no puede impedir de forma fiable lo que aquí se prohíbe**.

**Antes de firmar:**

1. Rellene los huecos y borre lo que no corresponda. Lea además «Lo que decide cada centro», al final: incluye si prohíbe dictar con el micrófono del teclado del móvil.
2. En la lista de herramientas autorizadas ponga solo las revisadas con su delegado de protección de datos: con contrato de encargado y, si hace falta, evaluación de impacto (análisis previo de los riesgos para las personas). Si no hay, escriba «Ninguna».
3. Deje la línea del dictado de ResidApp solo si lo tiene activado. Este texto no basta para usarlo con datos reales.
4. Pregunte a su asesoría laboral si antes debe dar participación a quienes representan al personal.
5. Entréguelo, explíquelo y guarde constancia.
6. Si alguien avisa, valore si es una brecha de seguridad (datos que salen sin permiso). El plazo para notificarla a la autoridad de protección de datos obliga **al centro, no al trabajador**: «sin dilación indebida y, de ser posible, a más tardar 72 horas después de que haya tenido constancia de ella», salvo que sea improbable que suponga un riesgo para las personas (RGPD, art. 33.1).

## Parte 2. Texto para el personal (se reparte: una página, justa)

> # No lleve datos de residentes a asistentes de inteligencia artificial
>
> **[NOMBRE DEL CENTRO].** Para todo el personal que ve datos de residentes. Un **asistente de inteligencia artificial (IA)** es un programa al que se le escribe o se le habla y que contesta, resume, traduce o redacta. Por ejemplo, ChatGPT, Claude, Gemini o Copilot. También cuentan los que ya vienen dentro del móvil, del ordenador o del navegador (el programa con el que se entra en internet).
>
> **Por qué.** Lo que se le da a un asistente sale del centro y llega a otra empresa. Los residentes confían en que cuidemos también sus datos.
>
> **Con un asistente que el centro no haya autorizado, no haga nada de esto:**
>
> - Copiar y pegar algo de ResidApp o de un documento sobre un residente, o subirle una foto o una captura de pantalla.
> - Contárselo de memoria. Por ejemplo: «Tengo una residente de 89 años que anoche se cayó, ¿qué anoto?».
> - Dictarle, o grabar una conversación o un cambio de turno para que lo escriba o lo resuma.
> - Pedirle que resuma o traduzca la pantalla de ResidApp, ni siquiera con el botón del navegador.
> - Dejar que maneje el navegador o lea sus páginas mientras ResidApp está abierta.
>
> **Quitar el nombre no basta.** La edad, la habitación, una enfermedad o lo que pasó pueden decir de quién se trata.
>
> **Da igual** que la cuenta sea suya o del trabajo, gratuita o de pago, y que use su propio móvil, dentro o fuera del centro. Lo mismo vale para los datos de familiares y compañeros.
>
> **Esto sí puede usarlo:**
>
> - [SOLO SI ESTÁ ACTIVADO] **El dictado de ResidApp** («Dictar el cambio», en la pantalla «Registrar cambio»). Siga usándolo como siempre, sin decir nombres de personas.
> - Las herramientas que el centro autoriza por escrito, solo para lo que se indica: [HERRAMIENTA, PARA QUÉ Y CON QUÉ CUENTA / «NINGUNA»].
> - [DECIDA EL CENTRO: DEJAR O QUITAR] Cualquier asistente, solo para preguntas generales que no hablen de ninguna persona ni del centro.
>
> **Si ya ha pasado, o no está seguro, avise cuanto antes** a [PERSONA O CARGO], en [TELÉFONO O CORREO]; si no está, a [SUPLENTE].
>
> - Cuente qué asistente era, con qué cuenta y aparato, cuándo y qué clase de datos vio. No vuelva a copiar los datos en el aviso.
> - Si el asistente sigue conectado o actuando, párelo.
> - **No borre la conversación** ni se dé de baja, y no siga usando ese asistente: espere a que le digan qué hacer.
> - Avisar pronto ayuda a reducir el daño. [QUÉ CONSECUENCIAS TIENE Y CÓMO SE VALORA QUE LA PERSONA AVISE]
>
> El deber de guardar reserva sigue cuando deje de trabajar aquí. **Dudas:** [PERSONA O CARGO] o el delegado de protección de datos del centro (quien vigila que se cumpla la protección de datos), en [CONTACTO].
>
> Firmado: [NOMBRE Y CARGO DE QUIEN DIRIGE EL CENTRO]. Fecha: [FECHA].

## A verificar o decidir

### Lo que decide cada centro

1. Herramientas autorizadas, para qué, con qué cuenta (Parte 2). Autorizar una no es solo ponerla en la lista: si trata datos por cuenta del centro, hace falta contrato de encargado (RGPD, art. 28.3).
2. Si se permiten las preguntas generales sin datos de personas ni del centro.
3. Si prohíbe también dictar con el micrófono del teclado del móvil, que no es un asistente, pero puede enviar la voz al fabricante **[A verificar]** según el aparato. No está en la hoja; si el centro lo prohíbe, puede añadir: «No dicte datos de residentes con el micrófono del teclado del móvil». **[Hecho]** ResidApp no lo controla ([ADR 0022](../decisiones-arquitectura/0022-pregunta-a-residapp.md), «Pasa por el fabricante del sistema»).
4. Si el navegador traduce o resume para alguien que lo necesita por el idioma: autorizar una herramienta concreta o dar otra solución.
5. A quién se avisa, por qué medio, quién le suple y si pone un plazo. La hoja dice «cuanto antes», sin plazo, porque el de la Parte 1, punto 6, obliga al centro y no al trabajador.
6. Consecuencias del incumplimiento. La sanción depende de la ley y del convenio colectivo (Estatuto de los Trabajadores, art. 58.1).
7. Medio de entrega, constancia de recepción y explicación de palabra.
8. Si se añaden otros datos (del personal o internos del centro).

### Lo que valida una persona experta

1. **Si la prohibición basta** o hacen falta además medidas técnicas en los equipos del centro (arts. 24 y 32 del RGPD). **[Interpretación]** No basta como única medida si el centro sabe que se usan estos asistentes. La AEPD, para su propia organización, recomienda «mecanismos que sean necesarios para evitar que los usuarios introduzcan información personal» en sistemas no autorizados (resumen de enero de 2026, ver Fuentes). Incluido si hay que prohibir el dictado con el micrófono del teclado.
2. **Quién responde** si un trabajador lo hace con su cuenta personal. **[Interpretación]** El centro sigue siendo responsable y tendría que valorar la brecha; si el trabajador usa los datos para fines propios, puede pasar a responder como responsable (directrices 07/2020 del CEPD, el comité que reúne a las autoridades europeas, apartado 19; ver [voz-operativa-lectura-dpo.md](voz-operativa-lectura-dpo.md), apartado 14).
3. **Representación del personal** (laboralista). El art. 87.3 de la LOPDGDD exige que los criterios de uso de los dispositivos digitales se elaboren con participación de los representantes; este texto fija un criterio de uso, así que **[Interpretación]** conviene darles participación antes. Valorar además el art. 64.5 del Estatuto de los Trabajadores (información y consulta sobre cambios relevantes en la organización del trabajo; las mismas competencias tienen los delegados de personal, art. 62.2) y el convenio aplicable.
4. **Uso de móviles personales** y hasta dónde puede el centro comprobar el cumplimiento sin invadir la intimidad (Estatuto de los Trabajadores, arts. 20.3 y 20 bis; LOPDGDD, art. 87). El texto para el personal no anuncia ningún control.
5. Que la redacción sobre avisar no se entienda como promesa de que no habrá consecuencias, ni desanime a avisar. Y que «no borre la conversación» sea lo acertado: conserva lo necesario para saber qué salió, pero deja los datos más tiempo en la otra empresa. **[Interpretación]**
6. Si, además de este texto, el centro necesita formar al personal en IA (ver abajo).
7. Si los datos de ResidApp en el centro son documentación clínica a efectos de la Llei 21/2000 y la Ley 41/2002, pensadas para centros sanitarios. **[A verificar]**
8. Versión en catalán: este borrador está solo en castellano. **Punto abierto.**

### Base legal comprobada

Textos de la base local `normativa-local/` (consultada el 2026-12-29; comprobación de versiones del 2026-12-23). Los consolidados no son la versión oficial.

| Qué | Norma y versión | Frase clave |
|---|---|---|
| El personal solo trata datos siguiendo instrucciones | RGPD (consolidado a 2016-05-04), art. 29 | «solo podrán tratar dichos datos siguiendo instrucciones del responsable» |
| El centro debe tomar medidas para que se sigan | RGPD, art. 32.4 | «tomarán medidas para garantizar que cualquier persona que actúe bajo la autoridad del responsable o del encargado [...] solo pueda tratar dichos datos siguiendo instrucciones» |
| Brecha y plazo (obliga al responsable) | RGPD, arts. 4.12, 33.1, 33.5 y 34.1 | Ver Parte 1, punto 6. Además, el centro documenta toda brecha y avisa a las personas afectadas si es probable un alto riesgo |
| Confidencialidad, también después | LOPDGDD (BOE act. 2026-10-08), art. 5 | «se mantendrán aun cuando hubiese finalizado la relación» |
| Deber de reserva sobre documentación clínica | Ley 41/2002 (BOE act. 2026-11-27), art. 2.7; Llei 21/2000 (BOE act. 2026-02-16, en castellano), art. 11.6 | «está obligada a guardar la reserva debida»; «queda sujeto al deber de guardar el secreto» |
| Poder de dirección e instrucciones | Estatuto de los Trabajadores (BOE act. 2026-12-21), arts. 5.c y 20.2 | «Cumplir las órdenes e instrucciones del empresario en el ejercicio regular de sus facultades directivas» |
| Alfabetización en IA (que el personal entienda lo que usa) | Reglamento de IA (UE) 2024/1689, consolidado a 2026-07-27, art. 4.1, modificado por el Reglamento (UE) 2026/1744; aplicable desde el 2025-02-02 (art. 113.a) | «adoptarán medidas para apoyar la promoción de la alfabetización en materia de IA de su personal» |

**[Interpretación]** El art. 4 del Reglamento de IA alcanza al centro por las herramientas de IA que su personal use en su nombre (el dictado, si está activado, y las que autorice). No obliga a prohibir las demás, y entregar este texto ayuda pero no es por sí solo esa formación.

La Llei 21/2000 y la Ley 41/2002 refuerzan la reserva; no se ha encontrado en ellas una regla propia sobre asistentes de IA.

### Fuentes de las autoridades (consultadas en la web el 2026-12-29; no están en la base local)

- AEPD (Agencia Española de Protección de Datos), [«Asistentes y agentes de IA. Decálogo para personas usuarias»](https://www.aepd.es/guias/decalogo-usuarios-asistentes-agentes-ia.pdf), con fecha de 27 de octubre de 2026 en el [listado de guías de la AEPD](https://www.aepd.es/guias-y-herramientas/guias?page=1) (el PDF no la lleva), página 11, «Si lo usas en el trabajo»: «Utiliza solo los asistentes autorizados por tu organización». También advierte (punto 9) de que un agente que controla el navegador «podría acceder a las páginas en las que hayas iniciado sesión y procesar lo que aparezca en pantalla». Son recomendaciones.
- AEPD, [resumen de obligaciones y recomendaciones sobre IA generativa](https://www.aepd.es/guias/sumario-recomendaciones-iag-aepd.pdf), enero de 2026. Es la política interna de la propia Agencia: sirve de referencia, no obliga al centro.
- APDCAT (Autoridad Catalana de Protección de Datos), [Recomanació 1/2023 sobre ChatGPT](https://www.apdcat.cat/content/dam/aem-apdcat/01-autoritat/normativa/documentos/Recomanacio12023_ChatGPT.pdf), de 21 de abril de 2023. Recomienda a las administraciones y entidades de su ámbito no incorporarlo a funciones o servicios públicos con datos personales hasta que se pronuncie el Comité Europeo de Protección de Datos. Trata de la incorporación por la entidad, no del uso individual del personal, y es anterior a la situación actual. Interesa a un centro público o concertado (Llei 32/2010, art. 3, letras a a f).
- No se ha encontrado en la búsqueda un criterio de la APDCAT específico sobre asistentes de IA usados por el personal. Que no se haya encontrado no significa que no exista.
- **[A verificar]** No se han revisado las condiciones de ningún asistente concreto; los nombres de la Parte 2 son solo ejemplos para reconocerlos.
