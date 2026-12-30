# ADR 0025 — Preguntar a ResidApp hablando y consultar datos, para Auxiliar y Enfermería

Estado: **propuesta** (2026-12-30). **No autoriza a construir nada** hasta que Orlando la acepte. Antes tiene que contestar las decisiones del apartado «Lo que falta por decidir».

- **Propuesta de producto de la que sale:** [voz-operativa-propuesta.md](../producto/voz-operativa-propuesta.md). Allí están el detalle, los ejemplos y lo medido; aquí, lo que se decide.
- **Lectura de protección de datos:** [voz-operativa-lectura-dpo.md](../privacidad/voz-operativa-lectura-dpo.md). Este ADR se leyó el 2026-12-30 (apartado 15): admisible con condiciones, ya recogidas aquí. Borrador del agente `dpo-residapp`, sin validar por una persona experta.
- **Lo asistencial:** CJ contestó el 2026-12-30 las nueve preguntas de `preguntar-hablando-cj`.
- **Amplía** el [0009](0009-nfc-voz-acceso-fisico.md), el [0011](0011-arquitectura-ia.md), el [0015](0015-modulos-opcionales.md), el [0022](0022-pregunta-a-residapp.md), el [0023](0023-pregunta-a-residapp-con-ia.md) y el [0024](0024-ayuda-de-uso-por-escrito.md). Lo que cambia de cada uno está en «Qué cambia de otros ADR».

Etiquetas: **[Decidido]** lo fijó Orlando antes de este ADR; **[CJ, 2026-12-30]** lo fijó él y no se cambia sin él; **[Código]** comprobado ese día en `main` (`eac86f44`); **[Medido]** en la prueba desechable; **[Propuesta]** falta que Orlando la acepte.

## Contexto

Auxiliar y Enfermería ya pueden escribir una duda de uso en el botón «Pregunta a ResidApp» y ver hasta tres fichas de la Guía (ADR 0024). No pueden hablar, ni preguntar por sus datos («¿qué tengo pendiente?»).

La prueba desechable, con residentes inventados y solo la voz de Orlando, dejó esto **[Medido, 2026-12-28 y 29]**:

- Con reglas y enviándose sola, la respuesta llegó a tiempo en 14 de 14 consultas del segundo día. Cuando decidía un modelo, en ninguna de 7: añade 1,3 segundos.
- En total no se cumplió la meta de 9 de cada 10 en 3 segundos: 30 de 35 el primer día y 22 de 39 el segundo.
- Que la IA redacte con datos de residentes no aporta: cuenta mal. **No entra en este ADR.**

Lo que más cambia con las respuestas de CJ es **qué se oye**: pide que, de entrada, casi ninguna cifra se diga en voz alta.

## Decisión

### 1. Qué hace y para quién

1. **Dos usos, en el mismo botón y el mismo panel del ADR 0024 [Decidido]:** la ayuda de uso y las consultas de datos. Solo Auxiliar y Enfermería, y solo en castellano.
2. **Escribir es base y no usa IA; hablar es del módulo de voz [Decidido].** Es el módulo que hoy se llama «Dictado por voz» (`DICTADO_VOZ`), ampliado.
3. **Nunca, ni hablando ni escribiendo:** guardar o marcar algo, elegir a un residente por su nombre, dar consejo clínico, decir qué es más urgente, ni decir un nombre en voz alta **[Decidido]**.

### 2. Lo que se oye: modo discreto y modo privado [CJ, 2026-12-30]

Sin auricular, la respuesta la oye quien esté cerca, y ResidApp no puede saber por dónde suena.

| | Modo discreto (así empieza siempre) | Modo privado (lo activa la persona) |
|---|---|---|
| **En voz alta** | Solo los recuentos de cierres y de asistencia, si el grupo no es tan pequeño que señalen a alguien | Los recuentos de su perfil, sin nombres ni datos clínicos de nadie |
| **Solo en pantalla** | Eventos prioritarios, protocolos urgentes, seguimientos, indicaciones de Medicina, basales pendientes y citas. La voz dice «Consulta el detalle en pantalla» | Quiénes son y qué les pasa |

- **En modo discreto, la frase es la misma haya lo que haya [Propuesta]:** también con un cero. Si solo sonara cuando hay algo, ya lo estaría contando.
- **La ayuda de uso, las negativas y el aviso ante una urgencia se dicen en los dos modos [Propuesta]:** no llevan datos.
- **El modo privado se activa tocando, nunca hablando,** con una línea que dice qué supone: «Se oirán cifras de tus residentes. Actívalo solo si nadie más puede oírlo.» **[Propuesta; el texto lo confirma CJ]**. Mientras dura, el panel lo dice con icono y texto.
- **Cuándo un grupo es demasiado pequeño [Propuesta].** Cuenta cuántos residentes hay en el grupo, no cuántos salen en la respuesta: si la voz callara solo cuando queda uno, el silencio ya lo diría. Se propone que con menos de 5 residentes todo se vea solo en pantalla. La cifra es de `dpo-residapp`, sin norma ni criterio clínico detrás. Hasta que se fije, también esos recuentos van solo en pantalla.
- **El centro permite o no el modo privado [Propuesta];** viene sin permitir. El centro responde de esos datos, y ResidApp no decide por él cómo se oyen.
- **El modo privado acaba solo [Propuesta]:** al pasar un tiempo sin preguntar (decisión B), al salir, al caducar la sesión, al cambiar de cuenta, centro o perfil, al bloquear el aparato u ocultar la página, y al desconectarse el auricular si el navegador lo avisa. Se recuerda solo en esa pestaña, con un código interno de la cuenta, y se borra al salir. No se anota quién lo activa.
- **No protege si alguien deja su sesión abierta:** quien coja entonces la tableta encuentra también el modo privado, hasta que acabe.
- **La voz se corta al desconectarse el auricular,** y cada persona puede dejar su aparato sin lectura automática.
- **Escribiendo no se lee nada solo** **[Decidido]**. «Escuchar» respeta el modo en que se esté. En un centro sin el módulo de voz no se lee ningún dato en voz alta: no se podría asegurar que no sale nada fuera **[Propuesta]**.
- **Los datos de salud no se leen en ningún modo.** `dpo-residapp` no lo ve admisible mientras no se pueda garantizar que el texto no sale del aparato, y en Chrome para Android no se puede.

### 3. Qué contesta a las consultas de datos

Un catálogo cerrado: cada pregunta tiene su código, su perfil, la consulta de la pantalla de la que sale y su frase fija. La lista completa está en la propuesta, 3.4. Lo que ha fijado CJ **[CJ, 2026-12-30]**:

- **Auxiliar, «¿A quién me falta por cerrar hoy?»:** se contesta ya, aunque el cierre no sea por turno.
  - Si quedan: «Desde medianoche, 3 de tus 12 residentes siguen sin cierre registrado. El recuento incluye todos los turnos.»
  - Si no queda ninguno: «Hoy todos tus residentes tienen un cierre registrado. El recuento incluye todos los turnos.»
  - A «¿puedo terminar el turno?» o «¿he acabado?» se contesta con ese recuento, y se aclara que no confirma que estén hechas todas las tareas.
- **Enfermería, «¿Qué tengo pendiente ahora mismo?»,** en modo privado, tres cifras: «En tus unidades hay 2 eventos prioritarios abiertos, 1 protocolo urgente activo y 2 indicaciones de Medicina sin leer.» Se añade «Hay más pendientes en pantalla» solo si los hay.
- **Los avisos del inicio:** «Tienes avisos en tu inicio» va antes de las cifras si hay derivaciones de más de 24 horas sin cerrar o plazos vencidos o a punto de vencer. Si solo hay otros, al final. Una sola vez. En modo discreto, en pantalla **[Propuesta]**.
- **«¿Qué es lo más urgente?»:** las mismas cifras, sin esas palabras. La prioridad la decide el profesional. El aviso de la «Bandeja prioritaria» sale escrito y no se dice.
- **Indicaciones:** sin leer, pendientes de realizar y vencidas son tres cosas. Leída no es hecha. De cuántas haya no se deduce que el médico haya pasado.
- **Novedades del turno anterior no es lo mismo que pendientes de ahora.** ResidApp no sabe contestar todavía «¿cómo ha ido la noche?» para estos perfiles, y lo dice.

**Reglas del catálogo:**

- **Misma consulta, mismos permisos y mismo registro que la pantalla [Decidido].** La cifra de la voz y la de la pantalla salen de una sola pieza. Hoy las de Enfermería se cuentan en `EnfermeriaController`, y si falla la lectura «sin leer» vale cero **[Código]**: esa pieza tiene que distinguir el fallo del cero.
- **La voz cambia cuando cambia la pantalla, no antes.** CJ ha pedido ese mismo día que una persona ingresada no cuente como pendiente de cierre. Hoy sí cuenta **[Código]**. Se cambia primero «Mis residentes»; si no, la voz y la pantalla dirían cifras distintas.
- **Con una persona abierta en pantalla,** las preguntas sobre ella son una tanda posterior, con su propia lectura de protección de datos. La respuesta enseñará siempre arriba de quién son los datos.

### 4. Cuando no puede contestar [CJ, 2026-12-30]

| Situación | Qué dice |
|---|---|
| Piden registrar algo | «No se ha registrado nada. Te muestro cómo hacerlo.» Y la ficha |
| Un Auxiliar pregunta qué ha pasado con un cambio | «Consulta con Enfermería el seguimiento de ese cambio.» |
| Dicen un nombre | «No busco a nadie por su nombre. Abre su ficha en la pantalla.» |
| Es de otro perfil | «Tu perfil no tiene acceso a esa información.» |
| No se entiende | «No he entendido la pregunta. ¿Puedes repetirla?» Y las opciones. Con varias interpretaciones, pregunta cuál |
| Falla la consulta | «No he podido consultar los datos. Inténtalo de nuevo.» Nunca «cero» ni «no hay» |

**Ante algo que puede ser urgente,** la voz dice: «ResidApp no avisa a nadie. Activa ya el protocolo del centro. Si es una emergencia, llama al 112». A la vez se ve el aviso completo del ADR 0024. **Junto al micrófono está siempre escrito** «ResidApp no avisa a nadie en caso de emergencia»: la voz a texto puede fallar, y entonces el aviso no sale. Las señales que lo hacen salir son las del 0024.

Estos textos los valida la dirección médica o de enfermería antes de usarlos con residentes de verdad, como los del 0024.

### 5. Cómo se decide qué se ha preguntado

En el servidor, en este orden. El primero que resuelve, contesta:

1. **Señales de urgencia y consejo clínico.** Reglas fijas, sin IA.
2. **Un DNI, un teléfono, un correo o un número largo, o el nombre de un residente que esa persona puede ver:** no se contesta con datos y el texto no va a ningún modelo. Si se ha dicho hablando, el audio ya ha salido, y se avisa. Se compara en el servidor, sin anotar qué ha coincidido. **Si no se puede leer la lista de nombres, tampoco se contesta con datos ni se envía nada.**
3. **El catálogo de datos de ese perfil,** por reglas.
4. **Las fichas de la Guía de ese perfil y las comunes,** con el buscador del ADR 0024.
5. **Solo con el módulo de voz, y si nada de lo anterior encaja con claridad,** un modelo pequeño elige un código de la lista, o «no reconocida». No recibe datos ni redacta. **Si la frase parece llevar cualquier otro nombre** (de un familiar, un compañero o un residente de otra unidad), no se le envía. Reconocerlos no es infalible: por eso se pide también no decirlos.

- **Las preguntas corrientes las contesta una regla, no el modelo [Propuesta].** Es la diferencia entre llegar a tiempo y no llegar.
- **Una palabra que sobra es una duda [Decidido].** Si una frase lleva algo que la regla no conoce, no se contesta con la cifra de todos.
- **El vocabulario sale de lo que ha escrito CJ,** y él pide contrastarlo con el equipo. Reconoce «la abuelita» o «mi viejito», pero al contestar nunca los usa. Reconocer una palabra no quiere decir tener el dato.
- **«ResidApp» se reconoce por cómo suena,** porque la voz a texto lo escribe mal **[Medido]**.
- **La respuesta empieza diciendo a qué contesta,** y lleva «No era eso» **[Decidido]**. Cuando ha elegido el modelo, se ve además lo que ha entendido.

**Preguntas encadenadas** («¿y mañana?»), cuando lleguen. El modelo necesita saber cuál fue la pregunta anterior **[Medido]**, y su título va también a Mistral:

- El navegador devuelve un código, el servidor lo comprueba con el perfil y pone él el título. Nunca se envía un texto que venga del navegador, ni cifras, ni la respuesta, ni la unidad, ni lo que ha hecho otra persona.
- El tema, el periodo y el filtro son valores de una lista cerrada. Se recuerdan solo en la memoria de la página y se olvidan al cerrar el panel, salir, cambiar de persona, centro o perfil, y a los pocos minutos.
- Los permisos se comprueban otra vez en cada pregunta.
- El aviso, la ficha del módulo y la evaluación de impacto lo dicen.

### 6. Hablar

- **Tocar el botón abre el micrófono,** y se ve desde el primer momento **[Decidido]**. En un centro con el módulo, el botón lleva un micrófono y no un bocadillo.
- **Mientras escucha, a la vista: «No digas nombres de personas».**
- **Hablar es voluntario.** Escribir está siempre, sin consecuencias para quien no quiera grabar su voz. Cada persona puede hacer que el panel se abra para escribir.
- **Se termina tocando «Parar y enviar» [Decidido].** «Enviar al callar» viene apagado, lo permite el centro y lo elige cada persona en su cuenta:
  - avisa antes de activarlo y mientras escucha de que puede recoger a quien hable cerca, y suena una señal al enviar;
  - si no se oye nada en 4 segundos, borra lo grabado;
  - no se ofrece en un centro hasta medir, con un máximo fijado antes, cuántas veces envía sin querer con gente hablando cerca.
- **Tope corto: 15 segundos [Propuesta],** el de la prueba. Al llegar, se borra lo grabado y se dice; nunca se envía. El servidor pone además un límite de tamaño acorde.
- **«Descartar», «Escribir», cerrar el panel, cambiar de pantalla, ocultar la página o bloquear el aparato** cierran el micrófono y borran lo grabado.
- **El micrófono no se abre solo tras contestar.** Por eso «Para», «Silencio» o «Cancela», que propone CJ, son botones y no órdenes habladas: mientras ResidApp contesta, no escucha **[Propuesta]**.
- **«¿Qué más?» y «Repítemelo»,** que también pide CJ, son dos botones bajo la respuesta desde el principio. Respetan el modo de ese momento y se borran al cerrar el panel. Dichos de viva voz llegan con las preguntas encadenadas **[Propuesta]**. «¿Y los seguimientos?» y «¿Tengo algo vencido?» se entienden solas: van en el catálogo.
- **La meta** sigue siendo 9 de cada 10 en 3 segundos o menos **[Decidido]**. Se mide desde el toque de «Parar y enviar», o desde que se calla si se envía sola **[Propuesta]**. En modo discreto, hasta que la respuesta se ve.

### 7. Qué devuelve el servidor

- **Lo que se dice y lo que se enseña van por separado [Decidido],** como datos y no como un trozo de página. Lo que se dice nunca añade nada a lo que se enseña, y una prueba lo vigila.
- **El servidor recibe en qué modo está quien pregunta y, en discreto, no manda la cifra dentro de lo que se dice.** Así no depende de que la página se acuerde de callar.
- **Cada respuesta dice cómo ha acabado:** contestada, con dudas, sin permiso, sin poder leer o no se contesta.
- **No se guardan respuestas para reutilizarlas,** y llevan `Cache-Control: no-store`. La pregunta va siempre por `POST`, con 600 caracteres como mucho, y se borra del panel con su respuesta al cerrarlo o salir.
- **Cada canal nuevo se decide aparte,** con su forma de entrar, su lista de preguntas, su registro, su lectura de protección de datos y su ADR. Aquí el canal es uno: la web de ResidApp con la sesión abierta. Un agente de IA externo que reciba datos de residentes sigue sin ser admisible.

### 8. Qué sale de ResidApp y qué se guarda

| Qué | Qué se hace |
|---|---|
| **El audio** | Va a Mistral, el único proveedor autorizado, a su dirección europea, sin entrenamiento y con retención cero (no conserva lo que recibe). Solo viajan el modelo, el idioma y el audio. No se guarda en ningún sitio |
| **La transcripción** | No se guarda ni se anota. No hay «guardar la pregunta» |
| **La pregunta, si elige el modelo** | Va a Mistral con la lista de códigos y títulos, con las mismas garantías que el audio: dirección europea, retención cero y sin entrenamiento. Nunca con datos de la base. El recuadro lo avisa antes de enviar |
| **Las cifras** | No salen de ResidApp, salvo en la voz del aparato |
| **El uso** | Contadores por centro y día, sin cuenta, unidad, turno ni contenido. Se borran a los 13 meses como mucho **[Propuesta]**, no sirven para evaluar a nadie y constan en el contrato y en la ficha. Sin una línea de auditoría por pregunta: sería vigilar el trabajo de cada persona. Lo que en su pantalla deja registro lo deja también aquí |
| **Los registros técnicos y los límites por cuenta** | Sin contenido y con plazo corto. No pueden acabar siendo un registro de quién pregunta |

- **En un centro sin el módulo, ningún camino envía nada fuera,** y una prueba lo vigila.
- **El precio de no auditar:** si hubiera una fuga, no se podría saber qué cuentas enviaron audio. Se acepta a sabiendas.
- **No se identifica a nadie por su voz** ni se deducen emociones.
- **CJ sugiere revisar, sin nombres y de forma controlada, las expresiones que no se entiendan.** Hoy no se hace, porque obligaría a guardar lo que se pregunta. Pide otra decisión y otra lectura.

### 9. Módulo, clave y límites

- **Ficha de privacidad versión 2.** Quien aceptó la primera solo aceptó el dictado del Auxiliar: preguntar hablando no se enciende hasta que el centro acepta la nueva.
- **Se puede activar por perfil [Propuesta],** como recomienda `dpo-residapp`.
- **Clave de Mistral propia,** distinta de la del dictado y de la de «Pregunta a ResidApp»: cortar una no apaga las otras. El procedimiento de corte se amplía con ella.
- **Límites por cuenta y tope por centro,** no por dirección de internet. En una residencia todos comparten la misma. La cuenta de Mistral admite hoy 100 peticiones por minuto con el modelo pequeño **[Medido, 2026-12-29]**: antes de varios centros a la vez hay que ampliarlo.
- **El modelo que pasa la voz a texto, `voxtral-mini-2602`, se retira el 2027-04-30.** No se enciende en un centro sin un sustituto cubierto por la retención cero, probado otra vez.

### 10. Base de datos

La ayuda y las consultas no necesitan cambios. Sí los pedirían los contadores, el tope por centro que no se pierda al reiniciar, lo que permite cada centro (modo privado y «Enviar al callar») y lo que elige cada persona en su cuenta. **Ningún script se escribe sin preguntar antes a Orlando.**

## Lo que falta por decidir

| | Decisión de Orlando | Lo que se recomienda |
|---|---|---|
| **A** | **¿Se adopta el modo discreto de CJ?** Cambia lo decidido el 2026-12-27 («la voz dice sola las cifras») | **Sí.** Es el responsable clínico quien lo pide, y protege más |
| **B** | **¿Cuánto dura el modo privado sin preguntar nada?** CJ no lo dice | **5 minutos.** Es lo que propone `dpo-residapp`, y lo mismo que CJ pide para cerrar la sesión en un equipo compartido. `dpo-residapp` admite 15 si acaba también al bloquear el aparato u ocultar la página, como aquí |
| **C** | **¿Por dónde se empieza?** Lo decidido el 2026-12-26 es la ayuda y después los datos. La ayuda escrita ya está hecha | **Por las consultas de datos escribiendo.** Son base, no usan IA ni micrófono, no esperan a contratos, y lo que se construye lo aprovecha después la voz |
| **D** | **¿Se compara hablar con tocar antes de programar la voz?** Es la prueba 4 de la propuesta, sin fecha | **Sí.** En modo discreto, Enfermería pregunta hablando y mira la pantalla: puede que tocar su inicio sea más rápido. Si lo es, la voz sobra en esa pregunta |

**Más adelante, cuando se vaya a construir la voz:** el mínimo de 5 residentes lo valida el delegado de protección de datos, con la opinión de CJ; y CJ confirma el texto que avisa al activar el modo privado.

## Orden de construcción [Propuesta]

Si se acepta la decisión C. Cada paso es un cambio aparte:

1. La persona ingresada en «Mis residentes», según la respuesta de CJ. Es un cambio propio, que no depende de este ADR.
2. La pieza común de las cifras de Enfermería, que distingue el fallo del cero.
3. Las consultas de datos escribiendo, en el panel que ya existe.
4. La comparación de hablar con tocar (decisión D), con la página de la prueba.
5. Hablar: el módulo con su ficha nueva, el micrófono, la voz que contesta y los dos modos.
6. Las preguntas encadenadas. Después, las de una persona abierta en pantalla.

## Qué cambia de otros ADR

| ADR | Qué cambia |
|---|---|
| 0009 | La voz en los centros deja de ser solo el dictado de «Registrar cambio» |
| 0011 | Dos casos de uso más: transcribir preguntas en un centro y elegir un código de una lista cerrada. Y dos excepciones, solo para esos dos casos. Una, a «cada uso se audita»: aquí, contadores; el dictado sigue dejando su línea (`VOICE_DICTATION_USED`), y no vale para otros canales. Otra, a «al proveedor no va nada que identifique al residente»: se pide no decir nombres, pero el audio puede llevar uno. Que la IA lea datos de residentes sigue descartado |
| 0015 | El módulo se amplía, con ficha nueva y activación por perfil |
| 0022 | «La transcripción se ve y se puede corregir antes de buscar» no se aplica aquí: se contesta directamente, porque solo se consulta. Su página no cambia |
| 0023 | Que un modelo elija la ficha se admite en los centros con el módulo. Su página no cambia |
| 0024 | «No consulta datos» deja de valer cuando se construya el paso 3. En los centros con el módulo, el botón lleva micrófono |

## Qué no autoriza

Que la IA redacte o lea datos de residentes; leer en voz alta datos de salud; otros perfiles; el catalán; guardar por voz; una aplicación aparte para la voz; agentes de IA externos; y guardar preguntas. La respuesta de la ayuda redactada por la IA, prevista en la propuesta, queda fuera de esta primera versión **[Propuesta]**: tarda unos 13 segundos más y la ficha ya contesta.

## Antes de usarlo con datos reales

Lo que pide `dpo-residapp`, entero en su lectura («Antes de usar datos reales»). Lo principal: contrato con Mistral que cubra datos de salud; contrato, anexo y ficha aceptados por el centro; evaluación de impacto; información al personal, a los residentes y a sus representantes, y un cartel para las visitas; criterios para usar el móvil personal; anexo de subencargados y protocolo de brechas al día; y la validación de una persona experta. La evaluación recoge las voces ajenas, los dos modos y que ResidApp no sabe por dónde suena.

**Antes de desplegar las consultas escritas,** aunque sea con datos de prueba, se actualiza la página de privacidad.

Los textos clínicos, validados por la dirección médica o de enfermería.

## Pruebas

- Cada pregunta del catálogo: la misma cifra que su pantalla, con la lectura fallando y con un cero de verdad.
- En modo discreto, lo que se dice no lleva ninguna cifra de las reservadas a la pantalla, tampoco si es cero.
- Con un grupo por debajo del mínimo, la voz dice siempre lo mismo.
- El modo privado no pasa a otra cuenta, centro o perfil, caduca y no aparece si el centro no lo permite.
- «Escuchar» nunca lee datos de salud y, sin el módulo, ningún dato.
- Cada perfil recibe solo sus preguntas, y nadie ve cifras de otro centro o unidad.
- Ningún nombre inventado de residente se contesta con datos, tampoco en minúscula. Máximo de fallos: cero. Si no se puede leer la lista de nombres, no se contesta ni se envía.
- Cuántas veces contesta a otra cosa, con un máximo fijado antes de medir.
- Lo que se envía a Mistral es exactamente lo previsto, también en una pregunta encadenada.
- Las señales de urgencia salen antes que cualquier otra respuesta, y su frase corta se dice en los dos modos.
- Sin módulo no sale nada fuera. Los registros no llevan la pregunta ni la persona abierta.
- En un navegador real: claro, oscuro, 375 puntos de ancho y teclado. En un móvil real, con auricular y sin él.

## Riesgos

- **El audio puede llevar un nombre o la voz de otra persona** antes de que nada pueda filtrarlo. Se reduce con el aviso, el tope corto, «Descartar» y la retención cero; no se elimina.
- **Que se active el modo privado donde no toca.** Lo decide la persona; ResidApp no puede comprobarlo.
- **Que en modo discreto hablar no compense.** Por eso la decisión D.
- **Que alguien crea que ha avisado al equipo.** Lo dicen la voz y la línea fija junto al micrófono.
- **Todo lo medido es con una sola voz,** sin ruido. Faltan otras voces, que se graban antes del 2027-02-28 o no se graban.

## Cuándo se vuelve a leer

Si entra otro perfil u otro proveedor, si se guarda o se audita lo que se pregunta, si se leen datos de salud en voz alta, si se pregunta por una persona abierta en pantalla o si aparece otro canal.
