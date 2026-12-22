# Cierre automático de episodios al suspender por ingreso hospitalario: lectura de protección de datos

**BORRADOR de `dpo-residapp` (2026-12-22). Es una segunda lectura, no un DPO designado ni un abogado: lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Las citas de la ley salen del texto consolidado guardado en `normativa-local\` (no oficial; comprobado el 2026-12-22): RGPD (consolidado a 2016-05-04), LOPDGDD (BOE actualizado el 2026-10-08), Ley 41/2002 (BOE del 2026-11-27) y Llei 21/2000 (BOE del 2026-02-16, en castellano). Esta lectura es previa al script: el agente leyó el código de la rama `feat/cierre-al-suspender` (igual que `origin/main`), no un diseño ya escrito.

## Qué cambia

CJ contestó el 2026-12-19 y Orlando decidió el 2026-12-20 la «opción C» (`docs/tareas/alta-prioridad/pendientes-enfermeria.md`, apartado «Respuestas de CJ del 2026-12-19, por construir», punto «Episodios abiertos al ingresar (2.1)», letra b): al suspender la atención por un ingreso hospitalario prolongado, la propia suspensión cierra sola los demás episodios clínicos abiertos del residente, como ya hace la baja por fallecimiento (`0042`), sin valoración y sin actualización para la familia. Sus indicaciones médicas sin cumplir salen de las listas de Enfermería y Medicina y quedan solo dentro del episodio.

Hoy la suspensión (`SqlResidentStatusRepository.cs:276-321`) guarda una fila en `suspensiones_residente` y una auditoría `RESIDENT_SUSPEND`, y los episodios abiertos se quedan abiertos hasta reanudar, porque `TR_ea_suspension_guard` (`0041:136-144`) impide cualquier escritura sobre ellos. La reanudación (`:323-345`) no toca episodios.

Glosario: un *episodio* es un cambio o evento clínico de un residente que sigue su ciclo hasta cerrarse; la *trazabilidad* es la pantalla de Dirección Clínica que enseña quién hizo qué en los episodios; un *cierre de sistema* es el que hace la base de datos como consecuencia de otro acto (la baja, la suspensión), sin que ninguna persona sanitaria valore el episodio.

## Veredicto

**Admisible, con condiciones. No veo impedimento legal.** El cierre no borra nada, no añade datos clínicos nuevos ni se muestra a quien no lo veía ya, y la regla viene de quien responde de lo clínico en el producto (CJ). El precedente (fallecimiento, `0042`; y cierre por baja, `0139`) está construido y con pruebas.

Pero es **más delicado que el del fallecimiento** por tres razones, y de ellas salen las condiciones:

1. **Es reversible en la vida real y no en la base de datos.** Un fallecimiento no se deshace; una suspensión sí (se reanuda, o se hizo a la persona equivocada), y los episodios cerrados no se reabren. El riesgo principal es de **integridad clínica** (RGPD art. 5.1.d y 5.1.f; Llei 21/2000 art. 9.3): que un clic de Administración, que no ve el contenido, cierre de forma irreversible episodios de un residente que sigue en el centro o vuelve en dos días.
2. **Lo dispara una persona no sanitaria, sin umbral objetivo.** «Ingreso prolongado» no tiene una duración definida en el sistema. La app no debe regular la organización del centro, pero la residencia debe tener un criterio escrito de quién confirma que el ingreso es prolongado (ver «A verificar o decidir»).
3. **Hoy el sistema atribuye mal los cierres de sistema.** El cierre llevaría como autor la cuenta de Administración, y varias pantallas deducen quién cerró (ver hallazgo 1). Si no se corrige para el código nuevo, el historial clínico diría que cerró Enfermería o Medicina algo que cerró el sistema.

## Base jurídica, según el agente

- **El cierre** es parte de la documentación clínica del residente (suposición conservadora, la misma que en `0042` y `0139`): RGPD art. 9.2.h en los términos del 9.3, con la disposición adicional 17.ª de la LOPDGDD («Se encuentran amparados en las letras g), h), i) y j) del artículo 9.2 […] los tratamientos de datos relacionados con la salud […] regulados en las siguientes leyes y sus disposiciones de desarrollo: […] c) La Ley 41/2002»). No hay finalidad nueva: es mantenimiento de la historia clínica (art. 5.1.b y 5.1.c del RGPD).
- **Plazo:** el de lo clínico, 15 años desde la última baja (`expurgo-y-supresion.md`, apartado 1; Llei 21/2000, art. 12.4 y 12.6). El cierre no abre ningún reloj nuevo. La columna `transaccion_id` que se propone en `suspensiones_residente` es técnica y no es dato personal; la tabla ya está en el catálogo del expurgo (`expurgo-y-supresion.md:135`).
- **Qué ve Administración:** solo el número de episodios abiertos, y solo para decidir sobre su propia acción. Es el mismo dato que ya ve en «Dar de baja» (`DarDeBaja.cshtml:40-44`). La Ley 41/2002 art. 16.4 («El personal de administración y gestión de los centros sanitarios sólo puede acceder a los datos de la historia clínica relacionados con sus propias funciones») y la Llei 21/2000 art. 11.4 se respetan mientras se quede en el número, sin tipo, prioridad, estado ni contenido. Es un dato de salud indirecto (que hay episodios abiertos); suposición del agente: proporcionado, porque Administración ya sabe del ingreso y el número es lo mínimo para que decida con conocimiento.
- **No es una decisión automatizada del art. 22 del RGPD** (suposición): la dispara una persona (Administración) y la regla clínica la fijó CJ; no hay perfilado ni efecto jurídico sobre el residente. Lo que sí hay es un efecto sobre la asistencia (lo que sale de las listas), tratado en las condiciones.

## Hallazgos y condiciones, por gravedad

### 1. Atribución del cierre (alta; condición para construir)

Hecho verificado: el cierre de sistema por fallecimiento guarda como `cerrado_por_cuenta_id` la cuenta de Administración (`SqlResidentStatusRepository.cs:102-107`) y la pantalla distingue ese caso con un indicador propio (`_CierreEvento.cshtml:11`, `ClosedBySystemForDeath`; `SqlChangeInboxDirectory.cs:365`). Para cualquier otro cierre de sistema, el código deduce el autor:

- `_CierreEvento.cshtml:12-14`: «por ti» si `ClosedByCurrentAccount` (compara `cerrado_por_cuenta_id` con la cuenta del perfil activo, `SqlChangeInboxDirectory.cs:244`; falso si la cuenta que suspendió tiene también un perfil sanitario), y si no, «por Medicina» o «por otro profesional de Enfermería».
- `HistorialModels.cs:99-101` (lista del historial) y `SqlChangeInboxDirectory.Timeline.cs:78-79` (línea temporal): sin perfil en la auditoría, deducen Enfermería o Medicina.

**Condición:** el código nuevo necesita su propio indicador en el detalle, el historial y la línea temporal, antes que cualquier deducción, con el texto «cerrado por el sistema al suspender la atención por ingreso hospitalario» y la fecha. **No** hay que añadir la acción de auditoría nueva a `ClosedByProfileSql` (`SqlChangeInboxDirectory.cs:24-27`): su perfil sería Administración y el historial lo mostraría como «Enfermería». Es la exigencia de la Llei 21/2000 art. 9.3 («debe garantizarse que quedan registrados todos los cambios e identificados los médicos y los profesionales asistenciales que los han realizado») y de la Ley 41/2002 art. 14.3 (autenticidad de la historia clínica y de sus cambios): la historia no puede atribuir a un sanitario lo que no hizo. Prueba: una cuenta con Administración y Enfermería ve el episodio y no dice «por ti» ni «Enfermería».

Fuera de alcance, para examinar aparte: el mismo atajo ya aplica hoy al fallecimiento en el historial y la línea temporal (cierre sin perfil de auditoría). Propongo un examen a fondo y un arreglo; no lo toco.

### 2. Un error de suspensión no se puede deshacer (alta)

**Condiciones:**

1. La pantalla de Administración (`Suspender.cshtml`) dice, antes de confirmar, **cuántos** episodios abiertos se cerrarán y que **no se puede deshacer**; sin su contenido, sin tipo ni prioridad. El nombre del residente ya consta en la pantalla.
2. Si no se puede leer el número, la pantalla lo dice («No se ha podido comprobar cuántos episodios abiertos tiene. Vuelve a intentarlo.») y **no ofrece Suspender**: la acción cierra de forma irreversible y el consentimiento informado de quien la pulsa depende de ese dato (regla de fallos de lectura de `CLAUDE.md`). Es una excepción posible a decidir por Orlando, no una exigencia legal.
3. Tras confirmar, la pantalla dice **cuántos se cerraron de verdad**, no el número que se vio antes: entre la pantalla y la confirmación puede registrarse un episodio nuevo y la transacción cierra todos los que haya.
4. La red que detecta un error es el aviso a los profesionales (hallazgo 5), no la reapertura. No propongo reabrir (la decisión es de Orlando); si el riesgo de equivocarse de residente preocupa, la alternativa sería una reapertura por Dirección Clínica con su propio guard, y se estudiaría aparte.
5. La reanudación dice que los episodios cerrados al suspender siguen cerrados y que, si procede, se registre uno nuevo.

### 3. Redacción exacta del cierre: exactitud (media; condición)

RGPD art. 5.1.d («exactos y, si fuera necesario, actualizados»); Ley 41/2002 art. 15.1 («conocimiento veraz y actualizado del estado de salud»).

- La pantalla del episodio dice lo que pasó y nada más: cerrado por el sistema al suspender, sin una valoración de cierre. **No** dice «resuelto», «finalizado» ni «sin valoración» a secas: un episodio con valoración hecha no estuvo «sin valoración». El texto del cierre por baja («Se cerró sin valoración…», `_CierreEvento.cshtml:29`) no se copia sin cambiar: «Se cerró por el sistema, sin una valoración de cierre. Lo que hubiera anotado (valoración sin terminar, indicaciones, seguimientos) se queda como estaba».
- Un episodio que nunca llegó a valorarse (pendiente) debe poder distinguirse, porque es el más delicado de cerrar sin que nadie lo vea. No hace falta guardar nada nuevo: se deduce de que no tiene inicio de valoración (`valoracion_iniciada_en` nulo, `0042:63-74`).
- La comunicación a la familia es siempre «No comunicar» (`NO_COMUNICAR`) y no se crea ningún texto para el portal.
- Una valoración en borrador no se completa, no se firma y no se borra (como en `0042`).

### 4. Indicaciones sin cumplir y cifras (media; condición)

`SqlChangeInboxDirectory.cs:726-744` (`ListIndicationsAsync`) deja fuera hoy tres casos a mano: fallecido, `POR_BAJA` y cerrado tras derivar. **Condición:** el código nuevo entra en esa exclusión y en **todo** lugar que lea indicaciones o episodios para listar o contar; no basta con la lista. Hay que revisarlos uno a uno (por ejemplo `ProcessMilestoneQueries.cs:76,82`, `SqlSupervisionDirectory.cs:63-65,182,417`, `SqlMedicalIndicationRepository.cs:65` y las cifras del Inicio) y con una prueba cada uno, incluida la lectura que falla, que no puede quedarse en cero ni desaparecer (regla de fallos de lectura).

- Las indicaciones son órdenes médicas, parte de la historia clínica (Ley 41/2002 art. 15.2.f). No se borran ni se anulan: dejan de estar en la lista de trabajo y siguen legibles dentro del episodio, por Enfermería y Medicina, en el historial y la línea temporal. Lo que no puede pasar es que queden **inalcanzables**.
- Los seguimientos programados y sus «vencidos» de un episodio cerrado no avisan ni cuentan (misma prueba).
- Un cierre de sistema por suspensión no cuenta como «valorado en plazo» ni como incumplido en Calidad de proceso, y no entra en ningún indicador por persona (finalidad cerrada, como en el apartado 25.6 de `antes-de-datos-reales.md`).
- Al volver, CJ decidió que Medicina indica lo que haga falta. Para que eso ocurra, quien reanuda tiene que **saber** que había indicaciones sin cumplir: es el aviso del hallazgo 5.

### 5. Aviso a los profesionales cuyos episodios se cierran (media; recomiendo hacerlo, no solo el detalle)

Con el detalle del episodio no basta, por dos razones: el episodio simplemente **desaparece** de la bandeja de quien lo llevaba, y es la única forma de que alguien note una suspensión hecha a la persona equivocada o un episodio prioritario cerrado sin valorar. El precedente del fallecimiento no sirve del todo, porque allí nadie espera que el episodio siga; en la suspensión el residente vuelve.

**Condición recomendada** (no exigida por la ley; lo decide Orlando): un aviso en el Inicio de Enfermería y de Medicina, solo a quien llevaba episodios de ese residente en el ámbito de su perfil, que diga el nombre del residente, que se suspendió su atención por ingreso hospitalario, **cuántos episodios se cerraron al suspender** y cuántos de ellos nunca se valoraron, con un enlace al historial. Sin texto clínico, sin nombre de quien suspendió (la misma decisión de Orlando del 2026-12-20 en el cierre por baja: no enseñar a toda la unidad el nombre de quien actúa; consta en la base y en la auditoría).

- Se **calcula** con lo que ya se guarda (suspensión abierta o reanudada hace poco y episodios con el código de cierre nuevo); no hace falta tabla nueva. El tiempo que se muestra tras reanudar no es una cifra legal ni clínica: lo decide Orlando.
- Debe aparecer también al reanudar («vuelve; se cerraron N episodios al suspender; revisa si hace falta registrar uno nuevo o indicar algo»), que es el momento útil para Medicina.
- Si no se puede leer, el Inicio lo dice y no lo omite.

### 6. Base de datos y auditoría (media; condiciones de diseño)

- **`TR_ea_transition_guard` se vuelve a crear desde su última versión (`0139:130` y siguientes), no desde `0042`.** Si se parte de `0042`, se pierden en silencio `DIRECCION_EXCEPCIONAL` y `POR_BAJA`. Lo mismo con `CK_ea_cierre_sistema` (`0139:122-125`: se amplía, no se sustituye por una lista de dos).
- El cierre solo se admite desde un estado no cerrado, de un residente y centro con una suspensión **abierta y creada en la misma transacción** (`transaccion_id = CURRENT_TRANSACTION_ID()`), con autor la misma cuenta que suspende y comunicación `NO_COMUNICAR`; y **nunca desde `PROTOCOLO_URGENTE` ni `PROTOCOLO_URGENTE_MEDICO`** (la regla de `derivacion-urgencias.md` y `SqlResidentStatusRepository.cs:294-301` también va en la base, como hace `0139` con los informes de derivación). `TR_ea_suspension_guard` admite solo ese caso y sigue parando todo lo demás.
- **Auditoría:** `RESIDENT_SUSPEND` como hoy y, por episodio cerrado, una fila sin texto en la misma transacción, con acción propia (por ejemplo `CLINICAL_EVENT_CLOSE_SUSPENSION`), recurso el episodio y perfil Administración. Comprobado: el cierre por fallecimiento hoy **no** deja fila por episodio (`SqlResidentStatusRepository.cs:102-107` solo cuenta los cerrados); sería conveniente igualarlo, pero queda fuera de esta tarea. La acción nueva entra en `ClinicalTraceability.ActionCodes` (`ClinicalTraceability.cs:25-28`) con su etiqueta en español (`TrazabilidadModels.cs:10-61`; lo comprueba un test) y **no** en la lista de Administración (`AdministrativeAudit.cs:25`: es una acción clínica, y Administración solo ve `RESIDENT_SUSPEND`).
- La suspensión sigue siendo solo por «ingreso hospitalario prolongado». Si algún día hubiera otro motivo de suspensión, el cierre automático no se heredaría sin una decisión nueva.
- La transacción cierra en el mismo bloque con el bloqueo ya existente sobre los episodios (`SqlResidentStatusRepository.cs:294-298`); evitar un orden nuevo de bloqueos (el repositorio ha tenido varios scripts «sin interbloqueos»).

### 7. Qué debe ver cada perfil

| Perfil | Ve | No ve |
|---|---|---|
| Enfermería y Medicina (con ámbito sobre ese residente y unidad) | El episodio cerrado con su contenido intacto (valoración sin terminar, indicaciones, seguimientos), en el historial y la línea temporal, con la leyenda de cierre de sistema; el aviso del hallazgo 5 | Las indicaciones sin cumplir en sus listas y cifras; quién suspendió |
| Dirección Clínica | El cierre en la trazabilidad (quién lo hizo = la cuenta de Administración que suspendió, como en `0075` y `0139`) y el episodio cerrado; sin texto | Nada nuevo clínico |
| Administración | Antes: el número de episodios abiertos que se cerrarán. Después: cuántos se cerraron. `RESIDENT_SUSPEND` en su auditoría de siempre | Contenido, tipo, prioridad, estado, lista de episodios; las filas de auditoría por episodio |
| Familia (Portal Familiar) | Nada, como hoy con la suspensión (`fn_familiares_con_acceso`). El cierre no crea comunicado ni novedad | La existencia del cierre. Si más adelante se construye la lectura de lo ya publicado durante el ingreso (`acceso-familia-durante-ingreso-lectura-dpo.md`), el cierre no puede generar ninguna novedad |
| Auxiliar y Plataforma | Nada nuevo | Nada nuevo |

El residente o su representante tienen derecho de acceso a todo ello como parte de su historia (RGPD art. 15; Ley 41/2002 art. 18). Si la suspensión se hizo por error, la rectificación (art. 16 del RGPD: «declaración adicional») es completar la historia con un episodio nuevo y una nota; no se borra el cierre, que es exacto sobre lo que pasó.

## Antes de datos reales: qué anotar

Propongo añadir a `docs/privacidad/antes-de-datos-reales.md` un apartado 26 (el agente no lo escribe: va en otra rama y lo decide Orlando):

> ## 26. Cierre de los episodios al suspender por ingreso hospitalario (script por numerar; decisiones de CJ del 2026-12-19 y de Orlando del 2026-12-20; lectura de `dpo-residapp` del 2026-12-22 en `cierre-al-suspender-lectura-dpo.md`, borrador)
>
> Al suspender la atención por un ingreso hospitalario, la suspensión cierra sola los demás episodios abiertos del residente, sin valoración y sin comunicado a la familia. Administración ve el número antes de confirmar y no puede deshacer el cierre. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**
>
> 1. Que una persona experta valide que un cierre de sistema disparado por Administración, sin criterio clínico individual, y que no se puede reabrir, es compatible con la documentación clínica (Ley 41/2002 arts. 14.3 y 15.1; Llei 21/2000 art. 9.3), dado que la suspensión, a diferencia del fallecimiento, se puede reanudar.
> 2. Que la residencia tenga por escrito quién confirma que un ingreso es «prolongado» antes de pedir la suspensión (la app no lo regula), y que lo sepa Administración.
> 3. Que la información al personal lo diga: «Si suspendes a un residente por ingreso, los episodios abiertos se cierran solos y no se pueden reabrir; consta con tu cuenta» y «Si llevabas un episodio y se cierra por una suspensión, lo verás cerrado por el sistema, con su contenido intacto».
> 4. Una línea en el registro de actividades (cierre de sistema por suspensión y su fila de auditoría) y la mención en la evaluación de impacto: integridad (cierre irreversible por un error de suspensión), atribución (cierre de sistema, no de un sanitario) y finalidad cerrada (no se usa para medir a nadie).
> 5. El plazo de las filas de auditoría por episodio, sin decidir, como el de las de los apartados 23 a 25 (art. 5.1.e del RGPD).
> 6. Que la persona experta valide que Dirección Clínica ve el cierre en la trazabilidad con la cuenta de Administración que suspendió.

## A verificar o decidir

**Orlando**

- Si el aviso del Inicio (hallazgo 5) se hace (lo recomiendo) y cuántos días se muestra tras reanudar.
- Si, con el número de episodios sin poder leer, la suspensión se bloquea (lo recomiendo) o se permite avisando.
- Si cree suficiente la confirmación con número y «no se puede deshacer», o quiere una confirmación reforzada (casilla, como en el cierre excepcional).

**CJ (clínico)**

- Si el texto de la pantalla del episodio le parece correcto («cerrado por el sistema al suspender…, sin una valoración de cierre»).
- Si un episodio pendiente de valorar y de prioridad alta cerrado por suspensión debe además avisar de otro modo, o basta con el aviso del hallazgo 5.

**Persona experta (DPO real o abogado)**

- Los puntos 1 y 6 de arriba.
- Que la Llei 21/2000 cuente como «disposición de desarrollo» de la Ley 41/2002 a efectos de la disposición adicional 17.ª, y que una residencia sea «centro sanitario» a efectos del art. 12 (plazos): ya está pendiente en `cierre-por-baja-lectura-dpo.md`.
- La norma catalana que desarrolla el art. 16.7 de la Ley 41/2002 (constancia de los accesos a la historia clínica): no está en la base local.
- Si el lector final debe poder distinguir, en una copia de la historia entregada al residente, los cierres de sistema de los cierres clínicos.

**Pendiente de comprobar en el código, sin ser conclusión mía**

- Que un comunicado a la familia ya preparado antes de suspender (`acceso-familia-durante-ingreso-lectura-dpo.md` dice que «se publican a su hora») no pueda salir con la información del cierre; el cierre no crea ninguno, pero conviene una prueba.
- Que `DarDeBaja.cshtml:49` («reanuda antes su atención desde la ficha, porque mientras tanto no se pueden cerrar») y los avisos «Suspendido: no se puede cerrar hasta que se reanude» (`_AvisosBaja.cshtml:22`, `Direccion/Episodio.cshtml:108`, `Enfermeria/Indicaciones.cshtml:48`, `Medicina/Indicaciones.cshtml:38`) sigan siendo ciertos: con el cierre automático, un residente suspendido ya no tiene episodios abiertos y se le podrá dar de baja sin reanudar. Cambia texto visible: consulta a `doc-usuario-residapp`.

## Artículos citados y de qué fichero de `normativa-local\`

Textos consolidados, no versiones oficiales. Índice regenerado por el agente el 2026-12-22 (copia en `cierre-suspension`).

| Artículo | Fichero |
|---|---|
| RGPD arts. 5.1.b, c, d, e y f; 5.2; 9.2.h y 9.3; 15, 16, 22, 25 y 32 | `rgpd.txt` |
| LOPDGDD disposición adicional 17.ª, apartado 1 | `lopdgdd.txt` |
| Ley 41/2002 arts. 14.3, 15.1, 15.2.f, 16.4 y 18 | `ley-41-2002.txt` |
| Llei 21/2000 arts. 9.3, 11.4 y 12.4 | `llei-21-2000.txt` |
