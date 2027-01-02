# Vuelta de Urgencias en el mismo episodio: lectura de protección de datos

**BORRADOR de `dpo-residapp` (2027-01-02). Es una segunda lectura, no un DPO designado ni un abogado: lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Se ha leído el plan [`pendientes-vuelta-de-urgencias.md`](../tareas/alta-prioridad/pendientes-vuelta-de-urgencias.md) y el código de la rama `feat/vuelta-de-urgencias`. No hay nada construido. Las citas legales salen de `normativa-local/` (textos consolidados, no son la versión oficial; índice del 2026-12-23, y el 2027-01-02 se comprobó que RGPD, LOPDGDD, Ley 41/2002 y Llei 21/2000 siguen al día). La lectura del 2026-12-21 sobre una versión más pequeña no está en el repositorio: sus condiciones se toman del encargo de hoy.

Glosario: un *episodio* es un cambio o evento clínico de un residente que sigue su ciclo hasta que se cierra; *anular* es añadir una fila que deja sin efecto otra, sin borrarla; *bloquear* es guardar un dato apartado, sin que se pueda ver ni usar, salvo para un juez o una autoridad (LOPDGDD, art. 32).

## 1. Veredicto

**Admisible con condiciones.** No hay tratamiento de otra naturaleza: es historia clínica del mismo residente, la escriben y la leen los mismos perfiles, sin terceros, IA, correos ni cookies nuevos. Pero el plan, tal como está, **no se debe programar sin cambiar tres cosas**:

1. **Residente equivocado.** La corrección solo cubre el registro de la vuelta. La valoración de la vuelta y los pendientes, que pueden llevar el mismo texto de otra persona, no tienen forma de anularse.
2. **Medicina y los episodios no escalados.** El plan le manda avisos y pendientes de episodios que no puede ver (plan, líneas 30 y 39). O no le llegan nunca, o alguien amplía su acceso sin decidirlo.
3. **Faltan las ayudas junto a cada texto**, que eran condición de la lectura anterior y no aparecen en el plan.

## 2. Base jurídica

Historia clínica: RGPD art. 9.2.h en los términos del 9.3, con la disposición adicional 17.ª de la LOPDGDD; Llei 21/2000. La base del art. 6 depende del tipo de centro (6.1.b, c o e), sin decidir (**a verificar**); también la autoridad (AEPD o APDCAT, Llei 32/2010, art. 3) y si aplica el Esquema Nacional de Seguridad. No cambian el diseño. No requiere evaluación de impacto propia, pero **debe entrar en la del centro** (RGPD art. 35) y en el registro de actividades (art. 30).

## 3. Condiciones

### 3.1 Al construir: base de datos

1. Las cuatro tablas llevan `evento_id`, `residente_id` y `centro_id`, con clave ajena compuesta al episodio (como `FK_id_evento`, `0016`), de modo que sea imposible mezclar residentes o centros. El plan no las enumera en las columnas.
2. Solo se añaden (disparador que rechaza `UPDATE` y `DELETE`), con seguridad por centro, guardas de residente suspendido y, en el script, **solo `GRANT INSERT`** y `DENY` de lo demás para `residapp_aplicacion` (`0091`: una tabla nueva no recibe permisos sola). Prueba de cada cosa.
3. «La anterior queda marcada» se **calcula** leyendo la fila posterior: no hay `UPDATE`.
4. Las tres clases de texto se pueden anular: registro de la vuelta, valoraciones y pendientes (añadir resultado `ANULADO` o equivalente). Una fila de anulación no lleva texto (`CHECK`). Un pendiente anulado no frena el cierre. *(Hecho. Al construirlo se vio que lo anulado por otro motivo no se podía marcar después como «Residente equivocado» y su texto seguía a la vista: desde el `0147` se puede, una vez.)*
5. `perfil` del pendiente, con `CHECK` limitado a `ENFERMERIA` y `MEDICINA`. Nunca Administración.
6. Topes de longitud también en la base, **incluidos los que el plan no fija**: los tres textos de valoración y la nota del resultado.
7. Una fila de auditoría por registro, corrección, anulación, valoración, apertura y resolución, **en la misma transacción y sin texto**. El plan habla de etiquetas de trazabilidad (línea 82) pero no de escribir las filas. Los códigos se añaden a la lista cerrada `ClinicalTraceability.cs` (junto a la línea 37) y no aportan contenido a la auditoría de Administración.

### 3.2 Al construir: pantalla y acceso

8. Ayuda visible junto a **cada** texto (no solo un texto de fondo en el campo): «Resume con tus palabras; no copies el informe. Solo lo observado o lo que dice el informe. Sin nombres de familiares, profesionales ni otros residentes». En «Dónde está el informe original»: lugar o programa, sin nombres, claves ni enlaces. En la nota de la llamada posterior, la misma regla de nombres.
9. Leen y escriben estos textos solo Enfermería y Medicina, **con la regla de ámbito actual** (`SqlChangeInboxDirectory.cs:70-90`). **No se amplía.** El aviso a Medicina, «Pendiente de revisión por Medicina» y los pendientes con perfil Medicina solo existen en episodios escalados o de origen médico (línea 86 de ese archivo). En un episodio no escalado, no se ofrece el perfil Medicina o se pide escalar antes; se dice en la pantalla. Auxiliar, Administración, familia y Plataforma, nada. Prueba de cada perfil.
10. Dirección Clínica: ver el apartado 6.
11. En el Inicio, de cada pendiente basta residente, para cuándo y enlace; el texto, dentro del episodio (la pantalla de Inicio queda a la vista de más gente).
12. Ni la hora de llegada ni los pendientes vencidos entran en indicadores, plazos de Calidad ni listados por persona (`ProcessMilestoneQueries` sin cambios, como dice el plan). El pendiente va a un perfil, no a una persona.
13. Sin botón de dictado ni IA en estos campos. Añadirlos es un caso de uso nuevo del ADR 0011 y otra lectura.
14. Cada lectura nueva que se muestre, con su prueba de lectura fallando (regla del proyecto): un pendiente que no se ha podido leer no puede parecer resuelto.

### 3.3 Al construir: documentos

15. `expurgo-y-supresion.md` (apartado 7 de esta lectura), `procedimiento-derechos-borrador.md` y `antes-de-datos-reales.md`, como dice el plan. Añadir la mención del resumen de la vuelta en `Home/Privacy.cshtml` (línea 57, lista de datos de salud) y en la plantilla de `politica-privacidad-portal.md`.

### 3.4 Antes de usar datos reales (puede esperar)

16. Validación de esta lectura por la persona experta, y el tratamiento en la evaluación de impacto y el registro de actividades del centro.
17. Instrucción al personal: resumir, qué hacer si se anota en el residente equivocado y a quién avisar.
18. Procedimiento escrito para entregar una copia al residente o a su representante (apartado 7).
19. Decisión sobre el bloqueo y la destrucción posterior del texto anulado por residente equivocado (hoy ninguna tabla lo permite).

## 4. Minimización

- **Sobran campos:** ninguno claramente. La opción sobre el informe, la llegada, los cuatro apartados, el lugar del original y los pendientes responden a la continuidad del cuidado. La lista de motivos con «Otro» sin texto está bien. Las tres preguntas de la valoración son criterio de CJ y son proporcionadas si son breves.
- **2.000 caracteres:** admisible como tope, y retiro el de 1.000 como condición: es el mismo de los demás textos clínicos (`UrgentProtocol.cs:42`, `NursingAssessment.cs:81`) y el RGPD no fija cifras, pide datos «limitados a lo necesario» (art. 5.1.c), también en «la extensión de su tratamiento» (art. 25.2). El riesgo real es que 4 × 2.000 invite a pegar el informe entero, con nombres de terceros. Lo compensa la condición 8. Si CJ no necesita tanto, 1.000 sigue siendo mejor. Para la valoración, que el plan llama «breve», recomiendo 1.000 por texto; para «qué falta» y la nota, 500.
- **Perfil responsable en vez de persona:** correcto. Evita un dato más del personal y una lista de incumplimientos con nombre. Quién abre y quién resuelve ya queda registrado.
- **«Se hizo en el hospital»:** marca, fuente de lista cerrada y fecha, sin texto libre. Proporcionado. «Otra» sin texto. Debe poder anularse si se marcó por error.

## 5. Residente equivocado

Añadir una anulación y marcar la anterior **sirve si además el texto deja de verse**. No basta con tacharlo.

- Es un dato inexacto sobre este residente y un dato de salud de otro. Procede rectificar sin dilación (RGPD arts. 5.1.d y 16) y «el bloqueo de los datos» incluye impedir «su visualización» (LOPDGDD, art. 32.1 y 32.2).
- **Con el motivo «Residente equivocado»,** nadie ve el texto desde la aplicación: ni Enfermería, ni Medicina, ni Dirección con consulta justificada, ni la línea temporal, ni los episodios cerrados, ni el historial tras un traslado. La consulta **no lo lee** (no vale ocultarlo en la vista). Se muestra «Anotación anulada: residente equivocado», con perfil y hora. Prueba que busque el texto en cada una de esas lecturas.
- Con «Dato mal anotado», la versión anterior puede seguir visible como historial, marcada «Sustituida», igual que las correcciones de valoración (`0020`). Que el DPO real confirme esta diferencia.
- La fila se conserva en la base. Si hace falta recuperarla (una reclamación, o saber qué se hizo con ella), lo pide el centro por escrito a ResidApp.
- **Se puede anular aunque el episodio esté cerrado.** El plan limita las correcciones a episodios abiertos (línea 44); el art. 16 no tiene esa condición. La anulación tardía no cambia el estado.
- El plan deshace el paso de estado cuando el motivo es «Todavía no había vuelto». Con «Residente equivocado» ocurre lo mismo (ese residente no había vuelto) y debe comportarse igual.
- Lo ya hecho a partir del texto erróneo (indicaciones, seguimiento) no lo arregla la anulación: la confirmación debe recordarlo y decir que se avise a quien lleve la protección de datos del centro. El centro valora si es una brecha y, en todo caso, si la hay, la documenta (RGPD art. 33.5).

## 6. Qué ve Dirección Clínica y por dónde puede salir

| Sitio | Qué debe salir |
|---|---|
| «Derivaciones a Urgencias» y «Detalle operativo» (sin declaración) | Fecha y hora de la vuelta, como un hito más. Sin textos, sin el código del informe y sin pendientes. La vista ya anuncia que no enseña valoraciones (`Views/Direccion/Episodio.cshtml`) |
| Consulta con finalidad y justificación (línea temporal, episodios cerrados, correcciones) | Los textos, de solo lectura y auditada. En la línea temporal **sale sola** en cuanto se añada la consulta común, que usan `ListTimelineAsync` y `ListDirectionTimelineAsync` (`SqlChangeInboxDirectory.Timeline.cs:18-28`) |
| Historial tras un traslado (`0077`) | Los textos vigentes, con su petición y su auditoría (mismo archivo, líneas 50-57) |
| Informe de derivación y su PDF | Nada (el firmado no cambia). El informe de un **episodio nuevo enlazado** tampoco copia textos del anterior solo |
| Portal Familiar y comunicados | Nada automático. Lo que el profesional escriba al cerrar es texto suyo |
| Administración, su auditoría y las exportaciones | Nada |
| Impresión desde el navegador | Lo que haya en pantalla: el lugar del papel impreso lo regula el centro |

**Entrega 2, episodios enlazados:** el enlace exige que los dos sean del mismo residente y centro (clave en la base). Cada lado enseña el otro **solo si el perfil ya puede verlo** con su ámbito (Medicina y episodios no escalados; episodios de otra unidad sin petición de historial). Si no puede, se dice que hay un episodio enlazado fuera de su ámbito, sin contenido.

## 7. Conservación, expurgo y derecho de acceso

Lo que hay que escribir de las cuatro tablas en `expurgo-y-supresion.md`:

- **Categoría B (curso clínico):** siguen al residente, plazo por defecto de 15 años desde la última baja, como el resto. Incluye las filas anuladas.
- **Orden de purga:** resoluciones, pendientes, valoraciones, vueltas, y después el informe y el episodio. Necesitan en su disparador la rama de constancia del apartado 2.3 de ese documento, como las demás tablas inmutables. La tabla de enlace de la entrega 2, igual.
- **ResidApp no custodia el informe del hospital.** El resumen es una transcripción. El original lo conserva el centro; si es un informe de alta o de exploraciones, la Llei 21/2000, art. 12.4, pide como mínimo 15 años desde el alta del proceso.
- **Texto anulado por residente equivocado:** se destruye, como tarde, con el expurgo del residente en cuyo episodio está. El DPO decide si antes (LOPDGDD, art. 32.2).

En `procedimiento-derechos-borrador.md`: la copia del art. 15.3 RGPD incluye vueltas, valoraciones, pendientes y sus resoluciones vigentes y sustituidas; **excluye siempre lo anulado por residente equivocado**, porque la copia «no afectará negativamente a los derechos y libertades de otros» (art. 15.4; Ley 41/2002, art. 18.3; Llei 21/2000, art. 13.2); revisa nombres de terceros; y recuerda que los profesionales pueden reservar sus anotaciones subjetivas. No hay hoy una exportación clínica: se hace a mano.

## 8. Otro ingreso tras la vuelta (decisión abierta del plan)

La propuesta del plan (lo cierra una persona) me parece preferible. No da a nadie un dato nuevo: Administración ve el mismo aviso de derivación sin terminar. Y evita que queden pendientes abiertos para siempre dentro de un episodio cerrado solo y sin que nadie haya valorado la vuelta (exactitud, art. 5.1.d). Hoy, sin cambiar nada, el episodio **sí se cerraría solo**: el freno mira los estados de protocolo (`SqlResidentStatusRepository.cs:336-344`; `0142`), y tras la vuelta el episodio ya no está en ellos. Si se opta por mantener el cierre automático, los pendientes deben dejar de salir en el Inicio y verse como «no resueltos al cerrar», nunca como conseguidos. Es sobre todo una decisión asistencial.

## 9. Errores u omisiones del plan

| Plan | Qué pasa |
|---|---|
| Líneas 30 y 39 | Contradicción con el ámbito de Medicina (condición 9) |
| Líneas 31 a 36 | Sin ayudas junto a los textos (condición 8) |
| Línea 44 | Solo corrige el registro de la vuelta, no valoraciones ni pendientes; solo con el episodio abierto; no dice quién puede corregir (las valoraciones de hoy solo las corrige su autor, `0020`: conviene que el plan diga si aquí es el autor o cualquiera de los dos perfiles, y no dejarlo implícito) |
| Línea 44 | «La anterior queda marcada» no puede ser un `UPDATE` |
| Líneas 52 a 54 | Sin longitud para los textos de valoración ni para la nota |
| Líneas 47 a 58 | No menciona las filas de auditoría, los permisos del `0091` ni de qué cuelgan valoraciones y pendientes |
| Lista 1 | Faltan: la consulta de Dirección con justificación (línea temporal, episodios cerrados y correcciones, `ReadDirectionBaseline.cs:82-115`, `Baseline/DirectionResult.cshtml`), el historial tras un traslado (`0077`), los episodios cerrados de Enfermería y Medicina (`SqlChangeInboxDirectory.cs:402-410`) y los permisos del `0091` |
| Línea 85 | Falta la información de privacidad (condición 15) |

Lo contrastado que **sí** es como dice el plan: tope de 2.000 en los textos clínicos; un informe por episodio (`UX_id_evento`, `0016`); las indicaciones salen de las listas al cerrar tras derivar (`SqlChangeInboxDirectory.cs:795`); los cierres excepcional y por baja excluyen episodios con informe (`0142`). No se han ejecutado pruebas ni revisado la «Lista 2».

## 10. A verificar o decidir

| N.º | Qué | Quién | Cuándo |
|---|---|---|---|
| 1 | Que con «Residente equivocado» el texto no lo vea nadie desde la aplicación, y que con «Dato mal anotado» siga visible | DPO real; CJ por la seguridad del residente | Antes de construir (recomendado así) |
| 2 | Quién puede corregir o anular: el autor o cualquier Enfermería o Medicina con acceso | Orlando, con CJ | Antes de construir |
| 3 | Pendientes para Medicina en episodios no escalados: no ofrecerlos o escalar antes | Orlando, con CJ | Antes de construir |
| 4 | Longitud de los textos de valoración y de la nota | Orlando, con CJ | Antes de construir |
| 5 | Plazo y destrucción anticipada del texto bloqueado (art. 32 LOPDGDD) | DPO real | Antes de datos reales |
| 6 | Tipo de centro: base del art. 6, autoridad y Esquema Nacional de Seguridad | Abogado | Antes de datos reales |
| 7 | Si una residencia es «centro sanitario» a efectos del art. 12 de la Llei 21/2000 (sigue abierto en `expurgo-y-supresion.md`) | Abogado | Antes de datos reales |
| 8 | Extender más adelante «Qué vigilar en el próximo turno» a las auxiliares: sería un acceso nuevo y necesita otra lectura | Orlando y CJ | Si se pide |

## 11. Entrega 2 (2027-01-02)

**BORRADOR sin validar, como el resto del documento: lo revisa una persona (DPO real o abogado) antes de usarlo con datos reales.** Se ha leído el apartado «Entrega 2» del plan (detallado el 2027-01-02, sin construir) y el código de la rama `feat/vuelta-urgencias-entrega-2`. No se han ejecutado pruebas. Citas del RGPD según `normativa-local/` (texto consolidado, no oficial; comprobación del 2026-12-23).

### 11.1 Veredicto

**Admisible con condiciones.** No hay datos de otra naturaleza, destinatarios nuevos ni texto libre nuevo. Antes de programar hay que cambiar el plan en un punto que, tal como está, fallaría (condición 20) y cerrar las condiciones 21 a 27.

### 11.2 Condiciones

**La marca «Realizada en el hospital»**

20. **Anular la vuelta con el episodio cerrado no puede chocar con las marcas.** La entrega 1 permite anularla así por «Residente equivocado» (`SqlEmergencyReturnRepository.cs`, `WriteAsync`). El punto 7 del plan incluye las marcas en la casilla, pero el punto 6 y la regla nueva de `TR_im_guard` solo dejan volver a «Leída» con el episodio abierto. La base rechazaría la operación entera, también la que oculta el texto de la otra persona. Con el episodio cerrado: se añade la fila de anulación, **no se cambia el estado** y la pantalla deja de decir «Realizada» y dice «Marca anulada: no consta que se hiciera». Con su prueba.
21. **Poder anular la marca también con el episodio cerrado**, con ese mismo efecto y sin elegir motivo (recomendado; es la misma pieza de la condición 20). Ver 11.3.
22. La pantalla y la línea temporal miran la **última** fila de la marca. Si tras una anulación se registra «Realizada» o «No realizada» de la forma normal, se ve esa resolución. El paso de `REALIZADA` a `LEIDA` solo vale si la resolución vigente venía de una marca (nunca deshace una realizada normal), vacía quién y cuándo la resolvió (`CK_im_resolucion`) y deja la marca original en `indicaciones_hospital` y en la auditoría.
23. El servidor y la base comprueban lo que hoy solo dice la pantalla: perfil `ENFERMERIA`, vuelta vigente, indicación anterior a la firma del informe, fuente de la lista y fecha dentro del intervalo. Si no se sabe la fecha, se dice; no se rellena con la de llegada.

**El episodio enlazado**

24. El identificador del episodio anterior llega del navegador: el servidor comprueba que **ese perfil lo ve**, que es del mismo residente y centro y que tiene una vuelta vigente. La clave de la base solo garantiza residente y centro.
25. El enlace se describe como un hecho: «Registrado desde el episodio del (fecha)». No se presenta como «otra derivación» ni como relación clínica mientras el informe nuevo no esté firmado (el episodio puede no acabar en derivación).
26. A quien no ve el otro episodio, la misma frase en los dos sentidos y en **todos** los sitios (tarjeta, línea temporal, confirmación): sin fecha, estado, motivo, recuentos ni identificador o enlace oculto en la página. La petición de historial tras un traslado (`0077`) no rellena la tarjeta sin su auditoría.
27. «Detalle operativo» y «Derivaciones» de Dirección, sin declaración: como mucho que existe y su fecha, sin motivo. El plan no lo dice.

**Documentos**

28. `expurgo-y-supresion.md` y `procedimiento-derechos-borrador.md`: el texto de 11.6, en el mismo cambio que el script.

**Recomendaciones (no son condición)**

- En las tarjetas, de indicaciones sin cumplir y pendientes bastan el número y los plazos; el texto se lee dentro del episodio (como la condición 11). Si se enseña el texto, que salga por la misma consulta que excluye lo anulado por residente equivocado.
- Al anular la vuelta por «Residente equivocado» sin marcar la casilla, avisar de que quedan indicaciones dadas por hechas con un informe que no era de este residente.

### 11.3 Anular la marca: ¿basta lo del plan?

El motivo «Residente equivocado» **no hace falta**: sirve para que deje de verse un texto, y la marca no tiene texto. La fuente de lista cerrada y la fecha no identifican a la otra persona. El texto de «Falta el resultado» es un pendiente y ya tiene su anulación.

Lo que sí importa es el episodio cerrado, porque el derecho de rectificación (RGPD, art. 16) no termina al cerrarlo y los datos deben ser exactos (art. 5.1.d).

| Opción | Consecuencia práctica |
|---|---|
| Solo con el episodio abierto (plan) | Una marca errónea que se descubre después del cierre queda para siempre como «Realizada en el hospital», y alguien puede dar la prueba por hecha. Hoy pasa igual con una «Realizada» normal, que tampoco se puede deshacer. Además, obliga a excluir las marcas al anular la vuelta de un episodio cerrado (condición 20) |
| También cerrado, sin cambiar el estado (recomendada) | Se corrige lo que se lee sin reabrir ni dejar una indicación pendiente en un episodio cerrado. Coste: las vistas tienen que mostrar «Marca anulada» sobre un estado `REALIZADA`. Los indicadores la siguen contando como realizada |
| Con motivo «Residente equivocado» | No protege más: no hay nada que ocultar. Añade un paso y una lista |
| También cerrado, devolviéndola a «Leída» | No: rompe la regla de que no se cierra con indicaciones sin cumplir |

### 11.4 Que el enlace no se pueda anular

**Basta**, con las condiciones 24 y 25. Une dos episodios del mismo residente y centro, no lleva texto y dice desde dónde se registró, que es cierto aunque luego resulten no tener relación. No mete datos de otra persona. Si se anula la vuelta, la tarjeta lo dice y no enseña «volvió el» con la hora anulada. Si el episodio nuevo se registró en un residente equivocado, el problema es el episodio, que hoy no se puede anular (límite ya existente), no el enlace.

### 11.5 ¿Revelan algo de más las tarjetas y la frase?

**Admisible.** Quien ya puede ver el otro episodio no recibe nada nuevo. A quien no, la frase le dice solo que existe otro episodio enlazado del mismo residente (y, por cómo nace el enlace, que hubo antes una vuelta de Urgencias o habrá una derivación posterior). Es lo mínimo útil para atenderle y no dar por hecho que no hay nada más (RGPD, art. 5.1.c).

- **Medicina y un episodio no escalado:** sabe que existe, no qué pasó. La regla de ámbito no se amplía (`SqlChangeInboxDirectory.cs`, `ScopedEventsFrom`).
- **Traslado de unidad:** los episodios abiertos se van con el residente (`SqlResidentTransferRepository.cs:137`), así que se siguen viendo. Los cerrados se quedan en la unidad anterior: sale la frase, y el contenido solo por la petición de historial, auditada.

### 11.6 Qué añadir en los dos documentos

**`expurgo-y-supresion.md`**, junto al punto de la vuelta del apartado 2.4:

> **Entrega 2 (`0149`).** `indicaciones_hospital` y `episodios_enlazados` son curso clínico, con el mismo plazo que el resto. Se borran antes que las indicaciones y que los episodios a los que apuntan (las marcas, antes que `indicaciones_medicas`; el enlace, antes que cualquiera de sus dos episodios; los dos son del mismo residente, así que caen en la misma purga). Sus disparadores necesitan la rama de constancia del apartado 2.3. Las marcas anuladas se conservan igual.

**`procedimiento-derechos-borrador.md`**:

> En **Acceso**: la copia incluye las marcas «Realizada en el hospital» (fuente, fecha de la prueba, perfil y hora), también las anuladas, y qué episodios están enlazados. El derecho del residente alcanza a todos sus episodios, aunque el profesional que prepara la copia no vea alguno: la completa quien sí lo vea.
>
> En **Rectificación**: una marca errónea la anula Enfermería (con el episodio cerrado, solo si se construye la condición 21; si no, se anota la petición y el centro deja una aclaración en su historia). El enlace entre episodios no se anula; si no procede, el centro lo aclara por escrito.

### 11.7 A decidir

| Qué | Quién |
|---|---|
| Anular la marca con el episodio cerrado (condición 21, recomendado). La 20 hay que hacerla en cualquier caso | Orlando |
| Que Enfermería pueda dar por hecha en el hospital una prueba que pidió Medicina, y que «Otra» sin texto baste como fuente: es criterio asistencial, ya contestado en parte (2.2); contárselo a CJ, como ya anota el plan | CJ |
| Texto de 11.6 sobre aclaraciones del centro fuera de la aplicación | DPO real |
