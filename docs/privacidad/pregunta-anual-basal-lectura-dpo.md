# Pregunta anual del basal («¿sigue igual?»): lectura de protección de datos

**BORRADOR de `dpo-residapp` (2026-12-20). Es una segunda lectura, no un DPO designado ni un abogado: lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Las citas de la ley salen de `normativa-local\` (textos consolidados, no la versión oficial; índice comprobado el 2026-12-14): RGPD (consolidado a 2016-05-04), LOPDGDD (BOE act. 2026-10-08), Ley 41/2002 (BOE act. 2026-11-27), Llei 21/2000 (BOE act. 2026-02-16, en castellano) y el cuadro de plazos de la Comissió Tècnica de Documentació Clínica (CTMDC, 07-04-2017). No se ha leído código de la aplicación: solo el esquema vigente y los documentos citados. No contiene datos de personas.

**Construida el 2026-12-26 (script `0145`).** `dpo-residapp` repasó ese día el código: las condiciones 1 a 8 y 12 se cumplen, y la 9 se cumplió al actualizar los documentos con sus textos. Las 10 y 11 (persona experta y plazo de la auditoría) siguen abiertas, en `antes-de-datos-reales.md`, apartado 30. CJ decidió ese día lo que quedaba: esperar 2 meses desde la vuelta del hospital, el botón «Sigue igual» y la línea con la fecha en el historial del basal. Lo que sigue es la lectura anterior a construirla.

Etiquetas: **[Hecho]** verificado en el repositorio o en el texto de la ley, **[Suposición]** mía, **[Decidir]** lo fija Orlando o CJ, **[A verificar]** necesita una persona experta o una fuente.

## La pregunta

Antes de que Orlando decida el script SQL: ¿es admisible guardar, en una tabla nueva que solo se añade (sin cambiar ni borrar filas), que Enfermería contestó «sigue igual» sobre el basal vigente de un residente, con quién lo contestó y cuándo, sin mostrarlo en la ficha, la cronología, los PDF ni el Portal Familiar?

## Cómo es hoy

- **[Hecho]** El basal firmado vive en `dbo.basales_version`: una fila por versión, con quién la firmó y cuándo (`firmado_por_cuenta_id`, `firmado_por_perfil`, `firmado_en`), y no se puede cambiar ni borrar (trigger `TR_bv_immutable`, `database\esquema-vigente\tablas\dbo.basales_version.sql`, líneas 47-48). La versión vigente de cada residente es una fila de `dbo.basales_vigentes_residente`.
- **[Hecho]** La auditoría general (`dbo.eventos_auditoria`) guarda cuenta, perfil, centro, residente, acción y hora de cada escritura, sin contenido (`dbo.eventos_auditoria.sql`, líneas 2-14). **No tiene plazo de conservación decidido ni vía de borrado** (`expurgo-y-supresion.md`, línea 13 y tabla de la línea 89; `antes-de-datos-reales.md`, apartado 8).
- **[Hecho]** El plazo que ResidApp aplica a lo clínico es de 15 años desde la última baja del residente, con expurgo manual y de las hojas hacia el tronco (`expurgo-y-supresion.md`, líneas 63 y 135; `antes-de-datos-reales.md`, apartado 8). Está pendiente de que una persona experta confirme si una residencia cuenta como centro sanitario a efectos del art. 12 de la Llei 21/2000.
- **[Hecho]** CJ (2026-12-19) y Orlando (2026-12-20) decidieron: pregunta al cumplirse 12 meses de la firma, sin obligar, nunca adelantada por un ingreso; si contesta «sigue igual», no se anota nada en la ficha ni en la cronología y se vuelve a preguntar al año (`pendientes-enfermeria.md`, línea 288). Para saber cuándo volver a preguntar hay que guardar, como mínimo, que se contestó y cuándo.
- **[Hecho]** `dbo.cierres_cotidianos_residente` bloquea la escritura mientras el residente está suspendido (`TR_cc_suspension_guard`, líneas 36-42 de su archivo de esquema). No tiene un bloqueo equivalente para residentes de baja; lo impide la aplicación.
- **[Hecho]** No existe hoy una exportación de la historia clínica; la consulta se hace desde las pantallas del centro, con «Trazabilidad clínica» para Dirección Clínica (`procedimiento-derechos-borrador.md`, líneas 191 y 356).

## Veredicto

**Admisible, con condiciones.** La tabla propuesta es proporcionada y es mejor idea que las dos alternativas obvias: (a) una columna que se sobrescribe en `basales_vigentes_residente`, que perdería el historial y rompería su regla de «solo cambia hacia una versión más nueva»; (b) deducir «cuándo volver a preguntar» de la auditoría, que no tiene plazo y, el día que se purgue, haría reaparecer la pregunta de golpe para todos los residentes.

El riesgo más importante no es la tabla sino **tratarla como si no existiera** porque no se ve en la ficha. «No mostrarlo» (decisión de producto de CJ) y «no registrarlo» son cosas distintas: mi lectura es que esta fila es documentación clínica, y debe conservarse, poder sacarse ante una petición de acceso o una inspección, y llevar su autor. Si se cumplen las condiciones siguientes, no veo choque con la ley.

## 1. ¿Guardar quién contestó (cuenta y perfil) en la propia tabla?

**Sí; es necesario si la fila es documentación clínica (mi lectura), y prescindible solo si una persona experta dice que no lo es.** Razones:

- La Llei 21/2000, art. 9.3, exige que «debe garantizarse que quedan registrados todos los cambios e identificados los médicos y los profesionales asistenciales que los han realizado». La Ley 41/2002, art. 14.1, define la historia clínica «con la identificación de los médicos y de los demás profesionales que han intervenido en ellos». «Sigue igual» es una afirmación de un profesional sobre el estado funcional: sin su autor no se puede responder de ella (exactitud y responsabilidad proactiva, RGPD art. 5.1.d y 5.2).
- La auditoría ya tiene los mismos datos, pero cumple otra función (seguridad y responsabilidad por accesos y escrituras) y **no tiene plazo ni vía de borrado**. Un dato clínico no debe depender para su autoría de una tabla cuya vida es distinta de la suya. Lo que se duplica es una cuenta y un perfil: es el coste mínimo, y es el mismo patrón que `basales_version` (`firmado_por_*`).
- **Minimización (art. 5.1.c):** la tabla debe quedarse exactamente en lo propuesto. Sin texto libre, sin motivo, sin comentario, sin IP ni dispositivo, sin «lo dejó para más tarde». El perfil se mantiene porque una misma cuenta puede tener dos perfiles y la fila debe decir en cuál actuó.
- La hora, la pone el servidor, no el navegador.

## 2. ¿Es dato de salud, es historia clínica, choca con el acceso del residente?

**Dato de salud: sí.** El art. 4.15 del RGPD define los datos relativos a la salud como los que «revelen información sobre su estado de salud». Una fila que dice «Enfermería confirmó que el estado funcional de base de este residente sigue igual el [fecha]» lo revela, aunque no lleve ninguna puntuación. Se trata por la excepción del art. 9.2.h (asistencia sanitaria o social) en los términos del art. 9.3 (profesional sujeto a secreto), amparada por la disposición adicional 17.ª, apartado 1, de la LOPDGDD, que cubre los tratamientos regulados en la Ley 41/2002 y en sus disposiciones de desarrollo (la Llei 21/2000 es una de ellas por ser norma autonómica de desarrollo: **[A verificar]** por persona experta). Es la misma base que el resto del basal; no hace falta una nueva ni un consentimiento.

**¿Historia clínica?** **[Suposición, conservadora]** Sí, o al menos documentación asistencial que acompaña a la historia. La Ley 41/2002, art. 15.1, pide que la historia incorpore «la información que se considere trascendental para el conocimiento veraz y actualizado del estado de salud del paciente», y entre el contenido mínimo está «la evolución y planificación de cuidados de enfermería» (art. 15.2.m). Que el basal siga vigente y cuándo se comprobó es justo lo que hace que el conocimiento sea «actualizado». Que sea trascendental o no lo decide, en último término, la dirección médica del centro (Llei 21/2000, art. 12.8; CTMDC, aspecto 2), y esa persona hoy no está identificada. Mientras no se decida, **se trata como clínico**: es lo que protege al residente y a la residencia.

**¿Choca no mostrarlo?** No, con condiciones:

- **Derecho de acceso (RGPD art. 15; Ley 41/2002 art. 18.1 y 18.2):** el derecho es a los datos y a la copia de la documentación de la historia, no a verlos en una pantalla concreta. Lo que no puede pasar es que, al pedir la copia, esta fila no salga. Como hoy no hay exportación de la historia (`procedimiento-derechos-borrador.md`, línea 191), la tabla debe constar en el catálogo de lo que hay que entregar cuando exista, y mientras tanto en el procedimiento escrito de derechos.
- **Unidad e integración de la historia (Ley 41/2002 art. 15.4; Llei 21/2000 art. 9.1):** una fila que ningún perfil puede consultar rompe esa idea en la práctica. El mínimo es que **Dirección Clínica pueda verla en «Trazabilidad clínica»** (pantalla distinta de la ficha y de la cronología; la inspección sanitaria tiene acceso a la historia por la Ley 41/2002, art. 16.5, y la Llei 21/2000, art. 11.5). **[Decidir]** CJ: él pidió no verlo en la ficha ni en la cronología; esta pantalla de trazabilidad no se lo contradice, pero hay que decírselo.
- **Exactitud (art. 5.1.d):** la ficha seguirá mostrando una firma de hace más de 12 meses aunque Enfermería la haya confirmado hace dos. No es un incumplimiento, pero conviene que quien lea el basal sin saberlo no deduzca que nadie lo ha mirado. Es una decisión de producto de CJ; mi sugerencia es una sola línea discreta dentro del historial del basal («Confirmado por Enfermería el [fecha]», sin nombre), no en la ficha ni la cronología. **[Decidir]** CJ.

## 3. Plazo de conservación, baja y fallecimiento

- **Plazo:** el mismo que el resto de lo clínico del residente, **15 años desde su última baja**, porque la fila es hija de `basales_version` y no puede sobrevivir a la versión que referencia. Fuentes: Llei 21/2000, art. 12.4 (15 años desde el alta de cada proceso asistencial para consentimientos, informes de alta y otras piezas enumeradas; el basal no está en esa lista), art. 12.6 («puede destruirse una vez hayan transcurrido cinco años») y el cuadro de la CTMDC, que recomienda 15 años también para el curso clínico. Sigue la decisión ya tomada para todo lo clínico (`expurgo-y-supresion.md`, línea 63). **[A verificar]** por persona experta, junto con la pregunta general de si una residencia es «centro sanitario» a efectos del art. 12.
- **No inventar un plazo corto propio.** Con una fila al año por residente no hay coste de minimización relevante, y un plazo distinto del de la versión de basal que referencia no tendría sentido.
- **Baja:** la pregunta deja de salir (residente no activo). Las filas ya guardadas se conservan con el resto. Si el residente se reactiva, el reloj de los 12 meses sigue desde la última firma o confirmación; no se reinicia por la reactivación.
- **Fallecimiento:** igual que la baja. Estas filas forman parte de lo que pueden pedir las personas vinculadas al fallecido por la vía de la historia clínica (Ley 41/2002 art. 18.4; LOPDGDD art. 3), nunca por el portal. La pregunta anual no debe salir para un residente ya dado de baja, aunque el centro aún no lo haya registrado: el riesgo es solo que salga una pregunta absurda, no un tratamiento indebido.
- **Expurgo:** la tabla nueva debe añadirse al catálogo de tablas del expurgo (`expurgo-y-supresion.md`, línea 135), **antes de `basales_version`** en el orden de borrado de las hojas al tronco. Si se olvida, la clave ajena impedirá borrar el basal. Mismo asunto que el resto: el borrado material frente al bloqueo del art. 32 de la LOPDGDD sigue sin decidir (`antes-de-datos-reales.md`, apartado 8).

## 4. Qué documentos hay que tocar

- **Registro de actividades (RGPD art. 30):** una línea (de la residencia, art. 30.1, y la correspondiente de ResidApp como encargada, art. 30.2): confirmación periódica del estado funcional de base; datos de salud del residente y cuenta y perfil del profesional; accede Enfermería del ámbito y Dirección Clínica en trazabilidad; plazo 15 años desde la baja, a validar; base: art. 9.2.h. Se suma a la lista de líneas pendientes del registro (no se ha encontrado en el repositorio un registro único al que añadirla).
- **`antes-de-datos-reales.md`:** apartado nuevo (el siguiente libre tras el 24) con «Con datos de prueba sí; con datos reales no hasta cerrar:» los puntos de la sección siguiente que dependen de una persona. No se toca ahora.
- **Política de privacidad (`politica-privacidad-portal.md`, línea 62):** no hay categoría ni finalidad nuevas, así que no hace falta capa nueva. Pero la línea describe el basal como «valoración inicial […] al ingresar», y el basal se revisa. Propongo añadir «y su revisión periódica». Es una mejora de exactitud, no una condición.
- **Información al personal:** una frase: «Si contestas "sigue igual" sobre el basal de un residente, queda registrado con tu nombre, tu perfil y la fecha, como parte de su documentación clínica» (mismo patrón que el apartado 23.3).
- **Procedimiento de derechos y expurgo:** la tabla nueva consta en ambos catálogos (apartado 3 y apartado 2).
- **EIPD:** una línea en el anexo (tabla clínica nueva, solo se añade, bajo la misma política por centro). No cambia el riesgo.
- **Información a residentes y representantes (art. 13):** no cambia; la finalidad es la misma (asistencia).

## Condiciones

**Antes de usar datos reales:**

1. La tabla guarda solo lo propuesto. Sin texto libre y sin datos nuevos. Hora del servidor.
2. **Misma transacción que la fila de auditoría** (acción sin contenido, p. ej. «confirmación anual del basal»), como el resto de escrituras clínicas.
3. **Quien contesta debe tener el permiso que ya hace falta para reevaluar el basal** en esa unidad, no solo ver el Inicio. Es una afirmación clínica, no un acuse de lectura.
4. La tabla lleva las mismas políticas de seguridad por centro que las demás clínicas, no se puede cambiar ni borrar, y se bloquea mientras el residente está suspendido. **[A verificar]** que la aplicación también la impida con el residente de baja, con una prueba funcional (hoy `cierres_cotidianos_residente` solo tiene el bloqueo de suspensión en la base).
5. **No se lee desde la ficha, la cronología, los PDF ni el Portal Familiar** (prueba que lo compruebe). Sí desde el Inicio de Enfermería (el aviso), Dirección Clínica en trazabilidad y el futuro procedimiento de acceso.
6. **Finalidad cerrada (art. 5.1.b):** la tabla sirve para saber cuándo preguntar y para dejar constancia clínica. No se usa para medir cuánto tarda o con qué rapidez contesta cada persona de Enfermería, ni para indicadores de personal. Cualquier uso nuevo, con nueva lectura.
7. **«Ha cambiado» no se guarda** (basta el borrador de reevaluación que empieza). Tampoco se guarda «recordármelo más tarde» ni «ocultar»: anotar los aplazamientos de cada persona sería un registro de su conducta sin finalidad asistencial. Mientras haya un borrador de basal abierto, la pregunta no sale.
8. El texto del botón dice con claridad qué se afirma (la redacción clínica la fija CJ, por ejemplo «El basal vigente sigue reflejando su estado funcional habitual»), y el personal sabe que queda a su nombre. Ese texto evita que «sigue igual» sirva solo para quitar un aviso.
9. La tabla entra en el catálogo del expurgo y en el del procedimiento de derechos (apartado 3 de arriba).

**Antes de producción:**

10. Que una persona experta valide: que esta fila es documentación clínica y su plazo; que Dirección Clínica la vea en trazabilidad; y la base jurídica (apartado 2).
11. Plazo de conservación de las filas de auditoría que la acompañan: sigue sin decidir para toda la auditoría.

**Recomendable:**

12. **Si la pregunta vence mientras el residente está suspendido** por un ingreso, saldrá justo al volver, en el momento que CJ describe como de deterioro que suele recuperarse. Contestar «sigue igual» entonces dejaría una afirmación que puede dejar de ser cierta en pocas semanas. Es una decisión clínica, no de protección de datos, pero afecta a la exactitud (art. 5.1.d): **[Decidir]** CJ, por ejemplo, empezar a contar el año de nuevo al volver, o esperar un número de semanas.
13. Si en el futuro Medicina también contesta, ampliar el perfil permitido con un script nuevo; no cambia este análisis.

## Lo valida la persona experta (DPO real o abogado)

1. Que la fila de confirmación es documentación clínica de la residencia (y no solo un dato interno de gestión) y quién es la «dirección médica» que decide su conservación (Llei 21/2000, art. 12.8).
2. Los 15 años desde la baja para esta tabla, y si una residencia es centro sanitario a efectos del art. 12.
3. Que no mostrarla en ficha ni cronología, pero sí en trazabilidad y en cualquier copia que se entregue, cumple el derecho de acceso y la integridad de la historia.
4. El texto de la frase para el personal y la línea del registro de actividades.
5. El plazo de la auditoría que la acompaña y el borrado frente al bloqueo (LOPDGDD art. 32), ambos ya abiertos.
6. Que lo decida y firme la residencia como responsable del tratamiento, no ResidApp ni CJ.

## A verificar o decidir (resumen)

- **Orlando:** el script SQL, preguntándole antes; que la tabla entre en el catálogo del expurgo; que el aviso lo vea quien tenga el permiso de reevaluar.
- **CJ:** el texto del botón; si Dirección Clínica ve la fila en trazabilidad; si el historial del basal enseña una línea discreta de «confirmado»; qué hacer si la pregunta vence durante un ingreso.
- **Persona experta:** los seis puntos de arriba.
- **A verificar en fuente:** la norma catalana que desarrolla el art. 16.7 de la Ley 41/2002 (constancia de accesos a la historia) no está en la base local; y la Llei 21/2000 está leída en castellano del BOE, el original catalán está en el DOGC.
