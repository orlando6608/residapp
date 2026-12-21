# Centro de Día, fase 5d («regreso a casa»): lectura del esquema y de los permisos antes del ADR y del script

> **BORRADOR del agente `dpo-residapp`; lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** No soy el delegado de protección de datos designado ni abogado: es una segunda lectura, no un dictamen. No modifica código, esquema, ADR ni otros documentos.
>
> Fecha: 2026-12-11. Copia y rama leídas: `.claude/worktrees/regreso-a-casa`, rama `feat/regreso-a-casa` (limpia al empezar). **No he ejecutado nada de la aplicación ni de la base**; lo que digo de pruebas sale de leer. **Nada de esto está construido ni decidido por Orlando.**
>
> Lo leído: el encargo de Orlando (diseño de ingeniería de siete puntos y diez preguntas, a–j); `docs/tareas/alta-prioridad/pendientes-centro-de-dia.md` (apartados 5 septies, líneas 117-126, y 5 decies, 282-289); mis lecturas `centro-de-dia-lectura-dpo.md` (líneas 45-67, 86-95, 150-199, 214-240, 283), `centro-de-dia-asistencia-lectura-dpo.md`, `script-0127-lectura-dpo.md` y `expurgo-y-supresion.md` (apartados 2.3 y 3.3); ADR 0017 (punto 7), ADR 0019 (puntos 1 a 11) y ADR 0020 (puntos 14 a 17 y 22); los scripts `0115` (tablas `asistencia_centro`, `asistencia_pauta`) y `0127` (`fn_intervalos_dia`, `fn_etapas_dia`, reglas `TR_asp_reglas`). **No he leído** `0091` (la matriz de permisos): lo que digo de ella viene de tus indicaciones y de mis lecturas anteriores; **tampoco** las pantallas ni el código C# de asistencia salvo la nota de alcance del Auxiliar (`SqlAttendanceRepository.cs:31-33`).
>
> Normas citadas de `normativa-local/` (`INDICE.md` generado el 2026-12-04; la comprobación de hoy, `tools/normativa.ps1 -Comprobar` sobre `rgpd`, `lopdgdd`, `ley-41-2002`, `llei-12-2007`, `llei-21-2000` y `ley-8-2021`, las dio **«al día»**): RGPD (versión consolidada a 2016-05-04) y LOPDGDD (BOE actualizado el 2026-10-08). Son textos consolidados, no la versión oficial. **El dictamen WP260 rev.01 del CEPD sobre transparencia no está en la base local** y no pude abrirlo en la web (el servidor devolvió 404 desde mi herramienta): lo que digo de él va como **[A verificar]**.

Etiquetas: **[Hecho]** comprobado en el repositorio o en `normativa-local/` (con archivo y línea); **[Opinión]** mi criterio, discutible; **[Suposición]**; **[A verificar]**; **[Decide Orlando]**; **[CJ]**; **[Persona experta]** debe validarlo un DPO real o un abogado antes de datos reales. No incluyo datos reales ni comentarios de CJ copiados.

## Palabras que se usan

- **Responsable / encargado:** quien decide para qué se usan los datos (el centro) y quien los trata por su cuenta (ResidApp).
- **Tercero:** persona que no es ni la persona atendida ni el personal ni su familia registrada, y cuyo nombre aparece anotado sin que ella lo haya dado (aquí, quien «no puede llevársela»). Sus datos se tratan igual, pero ella **no sabe** que están.
- **De solo añadir:** tabla en la que la aplicación no puede cambiar ni borrar filas; un cambio es una fila nueva y vale la de mayor número.
- **Seguridad por filas:** filtro de la base que hace que cada centro vea solo lo suyo.
- **Etapa de día:** tiempo seguido en que una persona está en unidades de Centro de Día; «ahora en una unidad de día» es «tiene una etapa sin fin» (`fn_etapas_dia`, `0127:68-81`).
- **Bloqueo (LOPDGDD, art. 32):** reservar un dato sin usarlo ni verlo, salvo para jueces y autoridades, hasta que prescriba la responsabilidad. **Supresión:** destruirlo.
- **Procedimiento con permisos del dueño:** programa guardado en la base que puede hacer lo que la aplicación no (por eso comprueba él quién llama).
- **Falsa seguridad:** que alguien lea la pantalla («no hay restricciones») como una garantía que la aplicación no da.
- **EIPD / RAT:** evaluación de impacto / registro de actividades de tratamiento. **Art. 14:** el deber de informar a quien no nos dio sus datos.

## Conclusión

**Admisible con cambios.** El diseño es proporcionado en lo esencial: listas cerradas, sin motivo, sin teléfono ni DNI, tablas de solo añadir, interruptor y auditoría con identificadores. No lo veo inadmisible en ninguno de sus puntos. Lo que cambio:

1. **Guardar el nombre de la persona excluida es admisible, y es mejor que guardar solo «hay una restricción»**, pero el nombre debe vivir **en una tabla aparte de la fila estructural**, para poder suprimirlo sin romper lo de solo añadir (apartados 1 y 7). Es el cambio de esquema más importante.
2. **El riesgo más importante no es la confidencialidad del nombre sino dos errores de exactitud con consecuencias físicas:** (a) **falsa seguridad**, que el personal lea «sin restricciones anotadas» como «no hay restricciones», o que un fallo de lectura se pinte como lista vacía; (b) **entregar a la persona equivocada o negar la entrega a un familiar legítimo por un nombre igual** (el nombre sin DNI no identifica). Ambos se tratan con texto fijo, ausencia de valores por defecto y la regla de fallos de lectura del proyecto (apartados 1, 5 y 8).
3. **Interruptor propio, apagado por defecto y con confirmaciones propias** (apartado 6). Ni «ninguno» (lo prohíbe el ADR 0017, punto 7: `0017-tipo-de-servicio-del-centro.md:28`) ni ligarlo al de la asistencia (los terceros son un interesado nuevo que el interruptor de la asistencia no cubre).
4. **La lista de «no puede llevársela» solo puede nacer de quien tiene autoridad para pedirla** (la propia persona, su representante legal o una resolución), no de un familiar cualquiera. Si no, el centro puede acabar **negando la salida de un adulto con capacidad a quien él mismo quiere** (apartado 3). Esto es del procedimiento del centro, pero la pantalla debe decirlo.
5. **El deber del art. 14 existe y el riesgo de conflicto no es, por sí solo, una excepción** (no hay límite general del art. 23 del RGPD en la LOPDGDD que yo haya encontrado). La salida defendible es una **ponderación escrita de «esfuerzo desproporcionado» (14.5.b) más información pública general**, nunca el silencio (apartado 4).
6. **Antes de datos reales hace falta algo que la asistencia todavía no pide:** una vía escrita y probada para suprimir o bloquear un nombre ajeno (apartado 7).

## Resumen de respuestas

| Pregunta | Veredicto |
| --- | --- |
| a) ¿Admisible el diseño? ¿Nombre o solo marca? | **Admisible con cambios.** Nombre sí, con el nombre en tabla aparte, sin cifras ni signos que permitan colar motivos, y con ALTA fácil y BAJA solo de Administración (apartado 1) |
| b) Bases jurídicas | **Admisible con condiciones**; la de la lista depende de quién la pide y de si el centro es público o concertado (apartado 2) |
| c) Art. 14 y terceros | **Hay que informar, o documentar por qué no se puede, y publicar**; la persona experta decide (apartado 3) |
| d) Auxiliar, lista del día, PDF | **Indicador en la lista; nombres al abrir a la persona; nunca en PDF, impresión ni exportación** (apartado 4) |
| e) Interruptor | **Propio, apagado por defecto, con confirmaciones propias**; dos funciones independientes (apartado 5) |
| f) Conservación y supresión | **Se puede construir ya sin plazo (datos ficticios); no usar con datos reales sin una vía de supresión y de bloqueo escrita** (apartado 6) |
| g) Texto de ayuda | Propuesto en el apartado 7 |
| h) RAT, EIPD, contrato | Una línea de RAT, cinco riesgos de EIPD y una cláusula de encargo (apartado 8) |
| i) Traslado y paso a la residencia | «Cómo vuelve» no cruza etapas; la restricción **no caduca sola** pero **nadie la ve en la residencia**: hace falta un aviso en el traslado (apartado 9) |
| j) Condiciones | Apartado 10 |

---

## 0. Lo que CJ dijo y lo que no (y lo que no se inventa)

**[Hecho]** (`pendientes-centro-de-dia.md:125-126`): (5.1) no quiere lista de autorizados a recoger; sí, si existe, la de quien **no** puede llevarse a la persona, guardando solo el hecho y no el motivo; (5.2) por persona, cómo vuelve, de una lista: transporte del centro, empresa, familia, o se va sin acompañante. **No contesta** si hace falta dirección, hora de recogida, silla de ruedas u otros datos de transporte, ni **quién lo anota ni quién lo ve.** Por eso:

- **No se piden ni se inventan** dirección, hora, ayudas técnicas, ruta, vehículo, empresa, parentesco ni teléfono. Lo confirma mi condición de la lectura general: «Lo que no hay que recoger» (`centro-de-dia-lectura-dpo.md:67`).
- Los perfiles que anotan y ven son **propuesta de ingeniería que CJ no ha validado** (`pendientes-centro-de-dia.md:123-126`). Sigue la misma regla que en la asistencia: se puede construir sin esperar; CJ lo confirma antes de datos reales.

---

## 1. Pregunta a): el diseño punto por punto

### 1.1 ¿Nombre o solo «hay una restricción, consulte a Administración»?

**[Opinión] Recomiendo guardar el nombre, con las salvaguardas de abajo.** Comparo tres formas:

| Forma | A favor | En contra |
| --- | --- | --- |
| **A. Solo una marca** («hay una restricción de entrega; consulte a Administración») | Ningún dato del tercero en ResidApp: sin art. 14 para la aplicación, sin supresión, sin RAT nuevo del encargado | **No es operativa en la puerta.** La marca obliga a consultar en cada recogida de esa persona, incluidas las legítimas: acaba ignorándose (fatiga de aviso) o retrasando la entrega. Y la lista real sigue en papel o en la memoria de alguien: el riesgo de entrega equivocada **no baja**, y la pantalla da una apariencia de control. Además **contradice lo que CJ pidió** (una lista de quién no puede llevársela, con el hecho y sin el motivo) |
| **B. Nombres para Administración y Enfermería; el Auxiliar solo ve la marca** | Menos gente ve nombres ajenos | Depende de que **siempre haya** alguien de Administración o Enfermería cuando se entrega a la persona. **[CJ]** debe decir si es así; yo no lo sé |
| **C. Nombres para los tres perfiles** (tu propuesta), con el indicador en la lista y los nombres al abrir a la persona (apartado 4) | Operativa en la puerta; el Auxiliar ve lo que necesita cuando lo necesita | Más personas ven nombres de terceros (solo las asignadas a esa persona) |

**Recomendación:** **C con la apertura en dos pasos y la lectura auditada**, y **B si CJ confirma que en la entrega siempre hay Administración o Enfermería**, por el art. 25.2 del RGPD («por defecto, solo sean objeto de tratamiento los datos personales que sean necesarios [...]. Esta obligación se aplicará a [...] su accesibilidad», `rgpd.txt:310`). **[Decide Orlando con CJ]**.

### 1.2 Lo que cambio, quito y añado

**Quito o aprieto**

1. **El texto del nombre no es libre del todo.** Una línea, sin saltos, con tope corto en la base (lo que quepa un nombre y dos apellidos; la cifra la fija ingeniería, como los 80 de la nota de asistencia, `0115:79`) y **sin cifras ni signos de puntuación** salvo espacio, guion, apóstrofo y punto. Con ello un DNI, un teléfono o «Juan (hermano, orden de alejamiento)» no caben. **[Opinión]** Es una defensa en profundidad, no una garantía: alguien puede escribir una palabra de más. Ingeniería debe comprobar que no rechaza nombres reales (nombres compuestos, apellidos con partícula).
2. **Sin «otro» en la lista de cómo vuelve.** CJ dio cuatro opciones. Un quinto «otro» invita a un texto o a un matiz. Una ambulancia o un taxi son `EMPRESA` por convención (**[CJ]** debe confirmarlo).
3. **Ninguna lectura por nombre ni entre personas.** No hay pantalla ni consulta «¿está X en alguna lista?», ni listado de todas las restricciones del centro, ni exportación, ni aviso que compare el nombre de un visitante con la lista. Sería otro tratamiento (un fichero de terceros) y otra lectura. Una prueba debe fijar que toda lectura de restricciones lleva el residente.
4. **Ninguna marca de «ha sido informada» por tercero.** Añadiría un dato más sobre una persona que no sabe que está (apartado 3).

**Añado**

5. **El nombre va en una tabla lateral** (nombre provisional: `restriccion_entrega_nombre`), con una fila por cada ALTA, y la fila estructural (cuenta, perfil, momento, residente, número) **no lleva ningún dato del tercero**. Permite suprimir el nombre con un procedimiento del dueño sin tocar la inmutabilidad de lo estructural ni dar `UPDATE` o `DELETE` a la aplicación (apartado 6). **La BAJA no copia el nombre**: apunta a su ALTA. Una BAJA por ALTA (índice único) y la BAJA exige que la ALTA sea del mismo residente.
6. **Asimetría de permisos: ALTA, Administración y Enfermería; BAJA, solo Administración.** **[Opinión]** Añadir una protección es el sentido seguro y debe ser fácil; **quitarla es lo peligroso** y debe exigir a quien tiene los documentos. Si Enfermería recibe de palabra «ya no hace falta», llama a Administración. Cambia tu punto 3.
7. **Tope de entradas vigentes por persona**, fijado en la base. **[CJ]** dijo que la lista sería «más corta» que la de autorizados: un tope bajo es minimización. La cifra no la pongo yo; **[Decide Orlando con CJ]**. Si hace falta mucho más que unos pocos, el mecanismo adecuado sería otro (una lista de autorizados, que CJ descartó).
8. **Una ALTA vigente por nombre y persona** (comparando sin mayúsculas ni acentos), para no inflar la lista con duplicados.
9. **La pantalla enseña la fecha de la ALTA («anotada el…») y el perfil que la anotó**, no la cuenta. Sirve para ver si un dato está viejo (exactitud, art. 5.1.d) y no añade identificadores.
10. **Confirmaciones en el formulario, no guardadas:** al anotar una restricción, «Consta por escrito: la petición de la persona o su representante, o una resolución»; al elegir «se va sin acompañante», «Consta por escrito en el expediente la autorización de la persona o su representante». Son declaraciones de quien anota, como las del interruptor de la asistencia (`0115:37-38`); **no prueban nada** y no se guardan más allá de la auditoría de la acción.
11. **Sin valor por defecto en ninguna de las dos listas.** Ninguna fila de «cómo vuelve» = **«No consta»**, nunca «solo» ni «familia». Ninguna fila de restricción = **«Sin restricciones anotadas en la aplicación»** (con el aviso del apartado 7.3), nunca «ninguna restricción».
12. **Fallo de lectura:** si no se puede leer la restricción o el medio de regreso, la pantalla lo dice («No se ha podido cargar… Vuelve a intentarlo») y **no ofrece anotar ni cambiar** (regla de `CLAUDE.md`: «lo que no se ha podido leer nunca se muestra como si no existiera»). Aquí la regla es de seguridad física, no solo de presentación: una lista vacía por un error sería la peor de las pantallas posibles. Prueba funcional con la lectura fallando, como exige el proyecto.

### 1.3 Los siete puntos de tu propuesta

| # | Propuesta | Veredicto | Cambio |
| --- | --- | --- | --- |
| 1 | «Cómo vuelve»: cuatro códigos, solo añadir con versión, sin dirección, hora, vehículo ni ubicación | **Admisible** | La versión **cuenta solo si se guardó en la etapa de día actual** (como la pauta, ADR 0020 punto 17: `0020...md:55`), porque «cómo vuelve» es del servicio y no de la persona. Un código igual al anterior de la misma etapa se rechaza (como `TR_asp_reglas`, `0127:306-315`). Sin «otro», sin valor por defecto |
| 2 | Restricciones: nombres, sin otro dato, ALTA y BAJA | **Admisible con cambios** | Los de 1.2: nombre aparte, tope de entradas, texto sin cifras, BAJA solo Administración, sin consulta por nombre |
| 3 | Escribe Administración y Enfermería; leen Administración, Enfermería y Auxiliar; no Medicina, Dirección ni familia | **Admisible con cambios** | BAJA solo Administración. **Medicina:** no la necesita para su fin (art. 25.2); **[CJ]** confirma. Plataforma, nunca (ADR 0020 punto 8: Plataforma no ve personas) |
| 4 | Solo en unidades de día, comprobación con `fn_etapas_dia`; seguridad por filas; permisos como `0091` | **Admisible** | Escribir exige **etapa sin fin** («ahora»); leer, también. Regla de la base: **solo en un centro con el servicio de Centro de Día** (`servicios_centro`, como `TR_asp_reglas`, `0127:295-298`). Tablas nuevas en la matriz de `0091`, en el catálogo de expurgo y en `CoberturaRlsTests`. `residapp_tareas` no recibe nada |
| 5 | Auditoría solo con identificadores | **Admisible**, con una adición | Acciones cerradas para: fijar cómo vuelve, anotar restricción, retirar restricción y **abrir los nombres** (la lectura de la lista de nombres, no la del indicador). Nunca el nombre, el medio, ni el número de entradas |
| 6 | Interruptor | Apartado 5 | |
| 7 | De baja o suspendido, no sale | **Admisible** | Lo ya anotado sigue guardado: la regla no sustituye al plazo de conservación (apartado 6) |

**Otras condiciones de esquema que no estaban en tu lista:**

- **Defensa en profundidad de perfiles:** `CHECK` de perfil en cada tabla (cómo vuelve y ALTA: `ADMINISTRACION`, `ENFERMERIA`; BAJA: `ADMINISTRACION`), como `CK_asp_perfil` (`0115:64`). La lectura por perfil la hace el servidor, con una **prueba por reflexión** que fije qué propiedades llegan a cada vista (la que pidió mi lectura de la asistencia y sigue sin construir: ADR 0019, «Sin construir o sin cumplir»).
- **El dictado y la IA no tocan estos campos** (ADR 0011: no son un caso de uso aprobado). Una prueba lo fija: ningún botón de dictado ni llamada a Mistral en estas pantallas.
- **PWA:** estas páginas con `Cache-Control: no-store` **y fuera de la caché del service worker**. Un nombre ajeno en la caché de un móvil compartido es una fuga; es el riesgo específico de una PWA.
- **El nombre no viaja en la dirección** (nada de GET con el nombre), ni en el título de la pestaña, ni en un `aria-label`, ni en un registro de errores ni en telemetría. Los campos con `autocomplete="off"`.
- **Los nombres no se envían al navegador con la lista del día**: se cargan solo al abrir a la persona. Así «ocultar al imprimir» (que solo oculta en la página: ADR 0019, punto 7) no es lo único que impide imprimirlos.
- **Concurrencia (patrón de `0117` y `0118`):** dos ALTA a la vez en el tope; ALTA y BAJA de la misma entrada a la vez; ALTA de una persona a la vez que su traslado a la residencia (nunca guardada **después** con la persona ya fuera de la unidad de día: el problema de `script-0127-lectura-dpo.md`, 6.4); BAJA con la persona en baja. Cada escritura bloquea antes la fila del residente.
- **Prueba de columnas** (como en el `0126`): ninguna columna más que las acordadas; en particular, ninguna de texto salvo el nombre.

---

## 2. Pregunta b): base jurídica

La base depende de **quién es el centro**: la titularidad del piloto no consta en el repositorio (`pendientes-centro-de-dia.md:30`, y `centro-de-dia-lectura-dpo.md:248`). **[Hecho]** el art. 6.1.f no vale para las autoridades públicas en el ejercicio de sus funciones: «Lo dispuesto en la letra f) [...] no será de aplicación al tratamiento realizado por las autoridades públicas en el ejercicio de sus funciones» (`rgpd.txt:88`). Si el centro es público, o presta un servicio concertado como misión de interés público, la base de lo que sigue para terceros pasa de 6.1.f a 6.1.e (con norma de Derecho, art. 6.3) o 6.1.c. **[A verificar]** por la persona experta.

| Dato | De quién | Base propuesta | Notas |
| --- | --- | --- | --- |
| **Cómo vuelve** | Persona atendida | **6.1.b** (organizar el fin de la jornada es parte del servicio contratado) o **6.1.e** (servicio social público o concertado); para el art. 9, **9.2.h** («gestión de los sistemas y servicios de asistencia [...] social», `rgpd.txt:124`) | Por sí solo no es dato de salud, pero en un Centro de Día revela dependencia por inferencia (`centro-de-dia-lectura-dpo.md:49`): se trata como de categoría especial. Aplica la misma duda abierta que a la asistencia: el 9.2.h pide Derecho o contrato con profesional sanitario, y la disposición adicional 17.ª de la LOPDGDD no cita la Llei 12/2007 ni la Ley 39/2006 (`centro-de-dia-lectura-dpo.md:83`). **[Persona experta]**. «Se va sin acompañante» es una **decisión de la persona o de su representante** (Ley 41/2002, art. 5; Ley 8/2021): la aplicación la registra, no la valora |
| **Quién no puede llevársela (el hecho para la persona atendida)** | Persona atendida | **6.1.b/6.1.e + 9.2.h** (deber de custodia y protección en el servicio); **6.1.c** si hay una resolución que lo ordena; **9.2.f** (reclamaciones) como fundamento adicional para conservar prueba de lo que se anotó y cuándo | **No** uso 6.1.d/9.2.c (intereses vitales) como base general: es excepcional y no sirve para una lista permanente |
| **Quién no puede llevársela (el nombre del tercero)** | Tercero | **6.1.f** si el centro es privado, con ponderación escrita; **6.1.e o 6.1.c** si es público, concertado o hay resolución | **Interés del centro y de la persona atendida:** entregarla solo a quien procede, evitar un daño. **Impacto en el tercero:** reputación, relaciones familiares; **mitigado** por solo nombre, sin motivo, visible a pocos, supresión y plazo corto. Mi lectura general proponía 6.1.f (`centro-de-dia-lectura-dpo.md:86`): **la matizo** por lo de las autoridades públicas. Ponderación: la hace y firma el centro, no yo |

**Dos cautelas que son de fondo, no de forma**

1. **Quién puede pedir una restricción.** **[Hecho]** el centro solo puede **negar** la salida de una persona a un tercero si hay fundamento: la voluntad de la propia persona (con capacidad o con sus apoyos), la decisión de su representante legal, o una resolución. **[Opinión]** Un familiar sin esa autoridad que pide «que no se la lleve mi hermano» **no** genera una restricción que la aplicación deba registrar: es una situación (un posible conflicto o un riesgo) que el centro debe tratar con su protocolo y, si procede, con su dirección y las autoridades. Si la aplicación se usa para registrar peticiones sin autoridad, el centro puede negar la salida de un adulto con capacidad a la persona con quien quiere irse: un riesgo jurídico serio, que **[Persona experta]** debe acotar (no cito norma concreta: no la tengo en la base local). Por eso las confirmaciones del 1.2.10 y el texto del apartado 7.2.
2. **Art. 10 del RGPD y de la LOPDGDD.** Si la restricción procede de una orden de alejamiento, de protección o una medida cautelar, el dato «hay una orden contra X» sería de naturaleza penal («medidas cautelares y de seguridad conexas», `lopdgdd.txt:109`; art. 10 RGPD, `rgpd.txt:130`). **ResidApp no guarda ese dato**: solo el nombre, sin motivo. Pero el diseño solo se sostiene si **nada permite escribirlo** (de ahí la limitación del texto, 1.2.1, y la ayuda del apartado 7). El expediente del centro, donde sí conste, es otro tratamiento del centro, fuera de ResidApp.

**[Hecho]** El dato **no es historia clínica** (es gestión de la entrega); por tanto, el art. 18.3 de la Ley 41/2002 (acceso del paciente sin perjuicio de terceros, `ley-41-2002.txt:179`) **no** es el que protege al tercero aquí: lo es el art. 15.4 del RGPD («El derecho a obtener copia [...] no afectará negativamente a los derechos y libertades de otros», `rgpd.txt:219`). Conviene que el procedimiento de derechos del centro lo diga (apartado 3.3).

---

## 3. Pregunta c): art. 14 y las personas de la lista

### 3.1 ¿Hay que informarlas?

**[Hecho]** Sí, por defecto. El art. 14 se aplica «cuando los datos personales no se hayan obtenido del interesado» (`rgpd.txt:175`): el centro obtiene el nombre de la persona atendida, su representante o una resolución, no de la excluida. Debe darle la identidad del responsable, los datos del DPD, los fines y la base, las categorías de datos, los destinatarios, el plazo, los derechos, la reclamación y **la fuente** (14.1 y 14.2, `rgpd.txt:176-192`), «dentro de un plazo razonable [...] y a más tardar dentro de un mes» o, si se va a comunicar con ella, **en la primera comunicación** (14.3, `:194-195`). La LOPDGDD permite hacerlo por capas, y para el art. 14 la capa básica debe incluir también «las categorías de datos» y «las fuentes de las que procedieran los datos» (art. 11.3, `lopdgdd.txt:123-126`).

### 3.2 El riesgo de informarla

**[Opinión]** Informar puede: alertar a una persona contra la que hay una medida; exponer a quien pidió la restricción (en el art. 14.2.f se pide la fuente); desencadenar un conflicto familiar que acabe en la puerta del centro; contradecir la reserva que una resolución judicial pueda imponer. **No informar** incumple una obligación de transparencia. Ninguna de las dos opciones es gratis.

### 3.3 Qué excepción aplica y qué no

| Excepción (art. 14.5) | ¿Sirve? |
| --- | --- |
| **a)** ya dispone de la información | Casi nunca |
| **b)** «imposible o [...] esfuerzo desproporcionado» (`rgpd.txt:200`) | **La más defendible, para la comunicación individual:** el centro **no tiene datos de contacto** del tercero (solo el nombre), y conseguirlos exigiría recoger más datos, justo lo que el diseño evita, y podría exponer el conflicto. **Pero el propio texto exige «medidas adecuadas para proteger los derechos, libertades e intereses legítimos del interesado, inclusive haciendo pública la información»**: la información pública general no es opcional. **[A verificar]** en WP260 rev.01 (que no está en la base local) cómo exige el CEPD documentar la ponderación; yo recomiendo, en todo caso, dejarla escrita |
| **b)** segundo supuesto, «imposibilitar u obstaculizar gravemente el logro de los objetivos» | **Débil.** Informar al tercero no impide el objetivo (entregar a quien procede): la negativa de entrega funciona igual. **[Persona experta]** |
| **c)** establecido expresamente por una norma con garantías | Posible si el origen es una resolución que ordena al centro algo concreto. **[A verificar]** caso a caso |
| **d)** secreto profesional | **Cubre la fuente y el motivo, no la existencia del dato.** Apoya no decir quién pidió la restricción ni por qué. **[Persona experta]** |
| **Límite general por «protección de los derechos de otros»** (art. 23.1.i) | **No aplica por sí solo:** exige una medida legislativa (`rgpd.txt:278`) y en `lopdgdd.txt` **no he encontrado** ninguna que limite los arts. 12 a 22 por esa causa (la búsqueda de «artículo 23 del Reglamento» no da resultados). **[A verificar]** |

### 3.4 Qué debe hacer el centro y dónde queda constancia

**[Opinión]** En este orden:

1. **Información pública general**, en lenguaje llano, en la política del centro y en un cartel o hoja en recepción, que diga que puede anotarse el nombre de personas a quienes no se puede entregar a una persona atendida. Texto propuesto (adaptar y que lo valide la persona experta):

   > **Si su nombre figura como persona a quien no se puede entregar a una persona usuaria.** [CENTRO] puede anotar, solo cuando lo ha pedido la propia persona, su representante legal o lo dispone una resolución, el **nombre** de otras personas a quienes no debe entregarse. Solo se anota el nombre: **no** el motivo, ni su parentesco, teléfono o documento. Lo ven únicamente [perfiles] de la unidad de esa persona. Se conserva [plazo]. Procede de la persona usuaria, de su representante o de una resolución, según el caso. Puede pedir acceso, rectificación, supresión, limitación u oposición escribiendo a [correo], y reclamar ante [AUTORIDAD]. [DPO].

2. **Ponderación escrita del art. 14.5.b**, firmada por la Dirección o el DPO, que diga: no se dispone de contacto, obtenerlo exigiría más datos, informar de forma individual puede exponer a la persona que pidió la restricción, y la medida compensatoria es el punto 1. Se revisa cuando cambie el riesgo (art. 35.11).
3. **El primer contacto** es, en la práctica, la negativa de entrega. Que el personal diga una frase fija y breve, sin motivo ni fuente, y remita a la Dirección y al texto del punto 1. **No** se pide a quien pidió la restricción que informe a la otra persona: puede agravar el conflicto.
4. **Si la persona excluida pide acceso (art. 15) o supresión:** no la atiende el Auxiliar ni ResidApp; la atiende el DPO o la Dirección del centro, con el art. 15.4 y el secreto profesional presentes, y **sin dar la fuente ni el motivo** salvo que lo dicte una resolución o lo valide la persona experta. ResidApp, si recibe una solicitud, **la remite al centro** (art. 28.3.e). Sin ese procedimiento escrito, no se usa con datos reales.
5. **Dónde queda constancia:** el registro de actividades del centro (apartado 8), la ponderación del punto 2, la EIPD y el registro de ejercicio de derechos del centro. **No en ResidApp:** ningún campo de «informada» por tercero (1.2.4).

**[CJ]** puede aportar cómo se hace hoy lo equivalente (qué hace el centro cuando se presenta alguien a quien no se debe entregar y qué dice); la ponderación y el texto son de la persona experta.

---

## 4. Pregunta d): el Auxiliar, la lista del día y los documentos

**[Opinión]**

- **En la lista de asistencia del día:** «cómo vuelve» (el nombre de la opción) y **solo un indicador** «Restricción de entrega» cuando haya una entrada vigente, **sin nombres**. El Auxiliar es quien entrega a la persona: necesita saberlo sin abrir nada.
- **Los nombres, al abrir a la persona** (su panel o ficha), en una carga aparte, **auditada** (apartado 1.2, punto 5 de la tabla del 1.3). Así no están en la página de la lista, que se ve de lejos, se imprime y puede quedar abierta en una pantalla compartida. Si Orlando prefiere los nombres en la propia lista por rapidez, el riesgo es de exposición; lo acepto con la lectura auditada y sin impresión, pero no es lo que recomiendo. **[Decide Orlando]**
- **Nunca en PDF, impresión, exportación, comunicado, resumen del Portal Familiar, correo, informe de derivación, ni un «parte» futuro (5b).** Tampoco como filtro de listas («solo quienes van en transporte del centro»): sería la hoja de ruta del conductor, que entrega nombres a otro tercero (una empresa) y que ResidApp **no** integra (`centro-de-dia-lectura-dpo.md:61` y `:77`). Si el centro la pide, es otra lectura.
- **Ninguna otra información de cambio puntual del día** («hoy la recoge mi hermana»): CJ no la pidió y exigiría un dato por persona y día. Sigue en el papel del centro.

---

## 5. Pregunta e): el interruptor

**Recomendación: interruptor propio, apagado por defecto, con confirmaciones propias, y separado en dos funciones independientes.**

- **[Hecho]** El ADR 0017, punto 7, dice que cualquier función nueva por tipo, **«quién recoge, transporte»** incluida, «exige ADR propio, lectura del esquema por el DPO, interruptor apagado por defecto y comprobación del tipo en el caso de uso» (`0017...md:28`; ratificado por el ADR 0020, punto 22, `0020...md:77`). **No tener interruptor no es una opción conforme al ADR.**
- **Ligarlo al de la asistencia no es suficiente [Opinión].** Las confirmaciones de la asistencia (`confirma_informada`, `confirma_eipd`: `0115:37-38`) cubren a las personas atendidas, sus representantes y sus familias; **no** a los terceros de la lista, un interesado nuevo con un art. 14 propio. Un centro que ya tenía la asistencia encendida activaría datos de terceros sin ninguna nueva decisión. Art. 25.2 del RGPD.
- **Dos funciones independientes** (una fila por función en la misma tabla de solo añadir, con la función como código cerrado): **«Cómo vuelve»** (riesgo bajo) y **«Restricción de entrega»** (el único tratamiento de terceros). Un centro puede querer solo lo primero. **Alternativa más simple:** un solo interruptor con las confirmaciones de la segunda; es más fácil de construir y menos prudente. **[Decide Orlando]**
- **Confirmaciones para encender «Cómo vuelve»:** las dos de la asistencia (ha informado; ha revisado RAT y EIPD o ha dejado por escrito por qué no hacía falta), con la frase de que **la aplicación no comparte nada con la empresa de transporte**.
- **Confirmaciones para encender «Restricción de entrega»** (casillas, como `CK_asc_confirmaciones`, `0115:45`, `activa = 0 OR (todas = 1)`): (1) ha informado a las personas atendidas y a sus representantes de que puede anotarse quién no puede llevárselas; (2) ha **decidido por escrito** quién puede pedir una restricción y qué documento exige, y cómo atiende a las personas anotadas (art. 14 y derechos); (3) ha revisado su RAT y su EIPD o ha dejado por escrito por qué no hacía falta; (4) el personal sabe que **se registra quién abre la lista** (la tercera casilla que propuse para la asistencia). Son **declaraciones**: no prueban nada. **Decidido por Orlando el 2026-12-12:** la casilla (1) dice «a las personas que acuden, a sus representantes y a sus familias» (admisible; ninguna activación hecha con el texto anterior debe pasar a datos reales).
- **Quién lo cambia:** Administración (`CK_asc_perfil`, `0115:43`), con cuenta y momento. **Solo en un centro con el servicio de Centro de Día y, como la asistencia, con al menos una unidad de día activa** (la regla del apagado automático: **[A verificar con ingeniería]** si debe aplicarse aquí también; mi inclinación es que sí).
- **Qué pasa al apagar. [Opinión]** Apagado no se anotan altas ni cambios, **pero sí bajas** (retirar es reducir datos y debe seguir posible). Para «Cómo vuelve» aplico lo de la asistencia: apagar **no oculta** lo ya anotado (ADR 0019, punto 8). Para la **restricción** no estoy seguro de que deba valer lo mismo: seguir enseñando nombres ajenos a quien ya no está en el tratamiento que el centro apagó va contra el art. 25.2, pero ocultarlos sin aviso es un riesgo físico. **Propuesta:** apagada, la restricción **solo la ve Administración** (para retirarla y atender derechos), y la **confirmación de apagar** avisa de que «la aplicación deja de enseñar las restricciones al personal que entrega; el centro debe tener otro medio». **[Decide Orlando]**, con la alternativa de «como la asistencia: no oculta».
- **Dependencia de la asistencia:** no exijo que la asistencia esté encendida; **[Opinión]** es indiferente en privacidad. Si el diseño de pantalla lo necesita (el indicador va en la lista del día), es de ingeniería.

---

## 6. Pregunta f): conservación y supresión de un nombre ajeno

### 6.1 Por qué es distinto de la asistencia

La asistencia y la pauta son datos de la persona atendida, con un plazo por decidir. **El nombre de un tercero** es un dato de alguien que no tiene relación con el servicio, con un riesgo propio (conflicto, error de identidad) y con un derecho de supresión y de oposición que nadie más puede atender. **[Hecho]** el art. 17 del RGPD no se aplica «cuando el tratamiento sea necesario [...] para la formulación, el ejercicio o la defensa de reclamaciones» (17.3.e, `rgpd.txt:238`), y el art. 21 permite oponerse a lo basado en 6.1.e o 6.1.f salvo «motivos legítimos imperiosos» (`rgpd.txt:261`); ninguna de las dos excepciones es automática.

### 6.2 Qué hace falta

1. **El nombre en una tabla lateral** (1.2.5), para que una supresión no toque la tabla de solo añadir. Con el diseño del borrador, suprimir un nombre exigiría abrir la inmutabilidad de la tabla estructural (el patrón del apartado 2.3 de `expurgo-y-supresion.md`, líneas 123-124: constancia en la misma transacción, procedimiento con permisos del dueño, rol aparte, sin `INSERT` de la aplicación). Con la lateral, el procedimiento solo borra nombres. La fila estructural queda, **sin dato del tercero**, y la pantalla la muestra como «entrada sin nombre (suprimida)».
2. **Bloqueo en el sentido del art. 32 de la LOPDGDD.** **[Hecho]** «El responsable del tratamiento estará obligado a bloquear los datos cuando proceda a su rectificación o supresión» y el bloqueo es «impedir su tratamiento, incluyendo su visualización, excepto para [...] jueces y tribunales, el Ministerio Fiscal o las Administraciones Públicas competentes [...] y solo por el plazo de prescripción de las mismas. Transcurrido ese plazo deberá procederse a la destrucción de los datos» (`lopdgdd.txt:246-248`). **[Opinión]** Una **BAJA** deja el nombre **fuera de toda pantalla**, también de Administración: eso se parece a un bloqueo, con el acceso a la base como medida organizativa (las cuentas de ResidApp con acceso directo, restringidas). **[Persona experta]** debe aceptar que esto es bloqueo y no solo ocultación. El plazo de prescripción de las infracciones es de uno, dos o tres años según su gravedad (arts. 72 a 74, `lopdgdd.txt:548`, `568`, `600`); **no decido el plazo del nombre.**
3. **Tres plazos distintos, todos «sin decidir»** [Opinión sobre la estructura, no sobre la cifra]: (a) una **BAJA por error de anotación** (un nombre equivocado, quizá de una persona que no tiene nada que ver): la más corta; (b) una **BAJA por «ya no procede»**: la del bloqueo; (c) **al terminar el servicio de la persona atendida** (baja definitiva): corre desde la última baja y debe ser **corta**, porque desaparece el fin. Ni los 15 años de lo clínico por defecto ni «mientras exista la fila».
4. **Copias de seguridad.** **[Hecho, según mi lectura anterior]** lo suprimido sigue en las copias de Azure hasta que caduquen (`expurgo-y-supresion.md:178`, «resumen de búsqueda»); esto debe constar en la información al tercero y en el procedimiento.
5. **Entrada en el catálogo de expurgo desde el primer script**, con categoría y plazo «sin decidir» (la prueba falla si falta una tabla), y en la matriz de `0091`: la aplicación lee e inserta, **deniega** `UPDATE` y `DELETE`; `residapp_tareas` no recibe nada.

### 6.3 ¿Se puede construir ya sin plazo?

**Sí, con datos ficticios, como la asistencia.** **Pero para datos reales pido más que en la asistencia**, porque el afectado no está en la relación de servicio:

- **Antes de datos reales:** (1) **un procedimiento escrito y ensayado** para suprimir o bloquear una entrada concreta a petición del centro (manual, por ingeniería, con instrucción escrita del centro, como la vía manual del ADR 0020, punto 10); (2) la **decisión de la persona experta sobre si BAJA equivale a bloqueo** y sobre los tres plazos; (3) que el procedimiento automático de purga esté construido **antes de que venza el primer plazo**, no necesariamente en el mismo script.
- **No** se puede dar por bueno «el plazo se decidirá» sin más: un nombre equivocado de una persona inocente no puede esperar a una purga futura.

---

## 7. Pregunta g): textos de ayuda de la pantalla

**Para el DOCUMENTO de ayuda y los textos visibles hay que consultar a `doc-usuario-residapp`** (regla del proyecto). Propuesta de partida, en lenguaje llano:

### 7.1 Cómo vuelve a casa

> **Cómo vuelve a casa.** Elige una opción. **No escribas** direcciones, horas, teléfonos ni datos del vehículo o de la empresa. Esto no sustituye a lo que consta por escrito en el expediente: si no consta, no lo anotes. «Se va sin acompañante» solo si la persona o su representante lo han dejado por escrito. Si no hay nada anotado, la pantalla dice «No consta»: no significa que se vaya sola.

### 7.2 Quién no puede llevársela

> **Personas a quienes no se puede entregar a [persona].** Escribe solo el **nombre y los apellidos**. **No escribas** el motivo, el parentesco, el teléfono, el DNI, diagnósticos, conflictos, resoluciones ni lo que haya contado otra persona de la familia. Si hace falta el motivo, consta en el expediente del centro, no aquí.
> **Anota solo lo que haya pedido la propia persona, su representante legal o lo que diga una resolución.** Si lo pide un familiar sin esa autoridad, **no lo anotes**: avisa a la Dirección.
> Solo lo ven [perfiles] de la unidad de esta persona. No se enseña a la familia ni fuera del centro. Cada vez que se abre, queda registrado quién y cuándo.

### 7.3 Pantalla de quien entrega

> **Antes de entregar.** Cómo vuelve: [opción]. [Hay una restricción de entrega. Ver nombres.]
> Si quien viene coincide con un nombre de la lista, **no entregues** y avisa a [Administración / Enfermería]. **Un nombre igual no prueba que sea la misma persona:** pide a Administración que lo compruebe. No digas el motivo ni discutas delante de otras personas.
> **«Sin restricciones anotadas en la aplicación» no significa que no las haya:** si dudas, consulta el expediente.

### 7.4 Si no se ha podido cargar

> **No se ha podido cargar la restricción de entrega.** Vuelve a intentarlo. Hasta que se cargue, consulta con Administración antes de entregar.

### 7.5 Para quien enciende o apaga

Textos del apartado 5 (confirmaciones). No prometas nada que la aplicación no haga: **no es un aviso de seguridad ni una verificación de identidad.** (Mismo riesgo de «falsa seguridad» que tiene la lista de seguimiento de la asistencia: ADR 0019, punto 7.)

---

## 8. Pregunta h): registro de actividades, EIPD y contrato de encargado

### 8.1 RAT (art. 30)

**Del centro (responsable, art. 30.1), una actividad nueva** (el cuadro es un borrador para que lo adopte; los corchetes son del centro):

| Campo | Contenido |
| --- | --- |
| Actividad | Gestión de la entrega de la persona usuaria al terminar la jornada: cómo vuelve a casa y personas a quienes no puede entregarse |
| Finalidad | Entregar a la persona a quien corresponde, evitar entregas indebidas, organizar el regreso |
| Interesados | Personas usuarias y sus representantes; **terceros anotados como excluidos** |
| Datos | Medio de regreso (lista cerrada); **nombre** del tercero. Sin motivo, parentesco, teléfono, documento, foto, dirección, hora ni vehículo |
| Base | Apartado 2 [adaptar a la titularidad] |
| Destinatarios | Personal con permiso de la unidad; ResidApp como encargada. **Nadie más; no se comunica a empresas de transporte** |
| Transferencias | Ninguna [según Azure y la región] |
| Plazo | **Sin decidir** (apartado 6) |
| Seguridad | Seguridad por filas, perfiles, auditoría con identificadores, sin dictado ni IA, sin caché |

**De ResidApp como encargada (art. 30.2):** la categoría de tratamiento «gestión de listas de regreso de una persona atendida» con sus categorías de datos. Incluye la **cuenta** del personal (seudonimizada) que anota.

### 8.2 EIPD (anexo del centro; borrador)

El centro ya está en el supuesto del art. 35.3.b y en los puntos de la lista de la AEPD sobre personas vulnerables (`centro-de-dia-lectura-dpo.md:126`). **No exige una EIPD nueva de ResidApp**, pero **añade al anexo del apartado 4.2** de esa lectura (art. 35.11: revisar «al menos cuando exista un cambio del riesgo», `rgpd.txt:420`):

| Riesgo | Medida |
| --- | --- |
| Entrega a una persona no autorizada porque la lista falló o estaba vacía por un error de lectura | Fallo de lectura visible; frase fija «sin restricciones anotadas no significa que no las haya»; el procedimiento del centro es el control principal |
| Negativa de entrega a un familiar legítimo por un nombre igual | El texto de la pantalla; confirmar con Administración; el nombre sin DNI no prueba identidad |
| Se registra una restricción por un familiar sin autoridad, o se niega la salida de un adulto con capacidad | Confirmación en el formulario; procedimiento del centro sobre quién puede pedirla |
| Los terceros anotados no saben que lo están (art. 14) | Información pública, ponderación escrita del 14.5.b, procedimiento de derechos |
| Conflicto familiar o violencia: el tercero o el solicitante se exponen | Sin motivo, sin fuente, a pocos perfiles, lectura auditada, sin impresión |
| «Se va sin acompañante» registrado sin autorización, o usado como evaluación de capacidad | Confirmación; la aplicación no lo valora ni lo recomienda |
| Retención desproporcionada de nombres ajenos | Tabla lateral, bloqueo y plazos del apartado 6 |
| Fuga por pantalla compartida o impresión | Nombres solo al abrir, sin PDF ni caché |

### 8.3 Contrato de encargado (art. 28.3)

**[Hecho]** El art. 28.3 exige que el contrato fije «el objeto, la duración, la naturaleza y la finalidad del tratamiento, el tipo de datos personales y categorías de interesados» (`centro-de-dia-lectura-dpo.md:76`, que cita `rgpd.txt:329`). Línea nueva:

- **Tipo de datos y categorías de interesados:** medio de regreso de la persona atendida; **nombre de terceros excluidos de la entrega** (categoría nueva de interesados).
- **Instrucciones:** ResidApp **no contacta con los terceros, no atiende sus solicitudes (las remite al centro, art. 28.3.e), no entrega ninguna lista a empresas de transporte y no incluye estos datos en ningún informe, exportación o correo.**
- **Subencargados:** los mismos (Azure). **Mistral no interviene** (ningún campo de dictado).
- **Devolución y supresión al terminar (art. 28.3.g):** estas tablas entran en la salida de datos, que hoy no existe (bloqueante general: `antes-de-datos-reales.md`).

Sin RAT, EIPD, ponderación del 14.5.b y política actualizada, **no** se enciende la restricción en un centro real (apartado 10).

---

## 9. Pregunta i): traslado y paso a la residencia

**[Hecho]** El ADR 0020, punto 15, ya fija que la pauta y las ausencias se muestran solo de quien **está ahora** en una unidad de día (`0020...md:53`); y el punto 17, que la pauta de una etapa anterior no vale (`:55`).

| Caso | «Cómo vuelve» | «Restricción de entrega» |
| --- | --- | --- |
| **Traslado entre dos unidades de día** (la etapa no se corta, `fn_etapas_dia`) | Sigue vigente | **Sigue vigente.** La ve el personal con la **unidad actual** en su ámbito (continuidad de la protección) |
| **Paso a la residencia** (la etapa acaba) | **Deja de valer y no se enseña**; si la persona vuelve, no vale la de la etapa anterior (**[Opinión]** regla del punto 17) | **No caduca sola.** Sigue guardada y **no la ve nadie en la residencia**, porque ninguna pantalla de residencia existe. Aquí está el riesgo: la residencia puede pensar que no hay restricción |
| **Vuelta a una unidad de día** | «No consta» hasta que se anote de nuevo | Vuelve a verse **con su fecha**, para que el centro compruebe que sigue vigente |
| **Baja o suspensión** | No sale | No sale; los datos siguen guardados (apartado 6) |

**Mi recomendación para el paso a la residencia [Opinión]:**

1. **No crear una pantalla de restricciones en la residencia** (sería ampliar la función más allá de lo que CJ pidió: quien recoge es del Centro de Día).
2. **Un aviso en el traslado** (el PR B del ADR 0020 ya prevé un «aviso del traslado», `0020...md:118`): «Esta persona tiene una restricción de entrega anotada en el Centro de Día. La aplicación no la muestra en la residencia: el centro debe decidir si sigue en vigor.» **Solo existencia, sin nombres, y solo para quien tiene permiso de leerla.** **[A verificar con ingeniería]** quién puede trasladar; si hay un perfil que traslada y no lee, el aviso debe decir lo mismo sin dato.
3. **Retirar y rectificar** con la persona fuera de la unidad de día: **no se puede por pantalla** (nadie la ve). Se atiende por la **vía manual escrita** del ADR 0020, punto 10. Es coherente con el acceso a la asistencia de quien ya no está en una unidad de día (`0020...md:134`). **Cambiado el 2026-12-21:** Administración retira la restricción, y borra el nombre si procede, en «Corregir asistencia» (`correccion-asistencia-baja-suspension-lectura-dpo.md`); la vía manual queda para el nombre de una entrada ya retirada (`procedimiento-derechos-anexo-asistencia-via-manual.md`, apartado 7).

**[CJ]** debe responder si la restricción **debe seguir en la residencia** (visitas y salidas): si sí, es otro tratamiento con su lectura (la residencia ya tiene otros controles de salida) y no lo resuelvo aquí.

---

## 10. Pregunta j): condiciones

### 10.1 Solo de construcción (con datos ficticios)

1. Las condiciones de esquema del apartado 1.2 y 1.3: tablas de solo añadir, nombre en tabla lateral, `CHECK` de perfiles y de formato del nombre, tope de entradas, una BAJA por ALTA, regla de «centro con el servicio» y «etapa sin fin», seguridad por filas, permisos de `0091`, fila en el catálogo de expurgo, `CoberturaRlsTests`, prueba de columnas, regeneración de `esquema-vigente/`.
2. Auditoría con acciones cerradas y **prueba de que no lleva nombre, medio ni número de entradas**.
3. **Pruebas de comportamiento y de concurrencia** del apartado 1.3.
4. **Prueba por reflexión** de qué propiedades llegan a cada vista y de que el Auxiliar no recibe nombres con la lista del día.
5. **Pruebas funcionales con la lectura fallando** (regla del proyecto) para las dos listas.
6. Ningún dato en título, dirección, `aria-label`, caché de la PWA ni telemetría; sin impresión ni exportación.
7. Interruptor con sus confirmaciones, apagado por defecto, comprobación del tipo **desde la base** y no desde la cookie (ADR 0017, punto 7).
8. Textos del apartado 7 revisados con `doc-usuario-residapp`.
9. **ADR 0021** (o el número que corresponda) con el apartado «Qué NO es ni cambia»: no es alerta, no verifica identidad, no integra transporte, no contacta con terceros.

### 10.2 Antes de datos reales (no antes de construir)

1. **[Persona experta]** valida este borrador: bases (apartado 2), art. 14 (apartado 3), bloqueo y plazos (apartado 6), titularidad del piloto y autoridad (AEPD o APDCAT, ENS: art. 3 de la Llei 32/2010, `centro-de-dia-lectura-dpo.md:108-112`), y los límites del centro para negar una entrega a un adulto.
2. **Procedimiento escrito del centro** sobre quién puede pedir una restricción, qué documento exige, quién la anota, quién la retira, y qué hace el personal cuando se presenta alguien de la lista. **Es del centro; ResidApp no regula la organización** (`feedback_app_no_regula_organizacion_centro`).
3. **Información al tercero** (apartado 3.4): texto público, ponderación del 14.5.b, procedimiento de derechos.
4. **Vía manual probada** para suprimir o bloquear una entrada, y decisión sobre los plazos (apartado 6.3).
5. **RAT, EIPD y contrato** actualizados (apartado 8). Información a personas atendidas, representantes y familias (art. 13), y **al personal** (qué se registra de su lectura).
6. **CJ confirma** los perfiles que anotan y leen, el tope de entradas y las respuestas del apartado «Qué decide CJ».
7. **Todo lo que ya bloquea el resto de la aplicación** (`antes-de-datos-reales.md`; apartados 1, 7, 8, 13) y lo de la asistencia: la vía de acceso a lo que ninguna pantalla muestra, plazos, información.
8. **Retirar de `docs/pendientes-cj/` lo construido** y anotar lo que no esté confirmado (instrucción del proyecto).

---

## Qué decide Orlando

1. **Nombre o solo marca** (apartado 1.1). *Recomiendo el nombre* (opción C, con apertura en dos pasos y lectura auditada); *alternativa más estricta*: opción B si CJ confirma que hay siempre Administración o Enfermería en la entrega.
2. **Interruptor** (apartado 5): propio y apagado por defecto, **dos funciones independientes** (recomendado) o uno solo con las confirmaciones de la restricción; **qué pasa al apagar la restricción** (solo Administración la ve, recomendado; o como la asistencia, que no oculta).
3. **ALTA y BAJA** (1.2.6): ALTA Administración y Enfermería, BAJA solo Administración (recomendado) o ambas por igual.
4. **Auxiliar** (apartado 4): indicador en la lista y nombres al abrir a la persona (recomendado) o nombres en la lista.
5. **Auditar la lectura de los nombres** (recomendado) o solo las escrituras. Hay un coste de volumen que ingeniería debe medir.
6. **Nombre en tabla lateral** y **si el procedimiento automático de purga entra en el mismo script** o en uno posterior (recomiendo: la tabla lateral sí desde el primero; la purga, antes del primer plazo).
7. **Cómo vuelve no cruza etapas** (recomendado, regla del punto 17) y **la restricción no caduca con la etapa** pero se avisa en el traslado (apartado 9).
8. **Tope de entradas vigentes** (con CJ), y el **tope de longitud** del nombre (ingeniería).
9. **Con qué perfil** se redacta la información al tercero y la ponderación: la firma el centro, no ResidApp. Orlando decide cuándo se la pide a la residencia piloto.

## Qué decide CJ

1. ¿«Cómo vuelve» **cambia según el día de la semana** (lunes con la familia, martes con el transporte)? Si sí, hay que anotar más datos (un calendario más) y es otra lectura. Con un solo valor por persona, el dato puede quedar inexacto.
2. ¿**Medicina** necesita ver cómo vuelve o la restricción? Mi inclinación: no (art. 25.2).
3. ¿Hay **siempre** alguien de Administración o Enfermería cuando se entrega a las personas, o a veces solo auxiliares? (Decide entre las opciones B y C del apartado 1.1.)
4. ¿**Una ambulancia o un taxi** entran en «empresa»? ¿Hay algún otro medio que no cuadre en las cuatro opciones?
5. ¿**Quién pide** hoy que una persona no se entregue a alguien (la propia persona, su representante, una resolución, otro familiar) y cómo llega al centro? ¿Cuántas entradas son razonables por persona?
6. ¿«**Se va sin acompañante**» incluye a personas con deterioro cognitivo? Quién lo autoriza y por escrito. (Es una decisión de seguridad asistencial; la aplicación no la valora.)
7. ¿La restricción **debe seguir cuando la persona pasa a la residencia** (visitas, salidas)?
8. Cómo se atiende hoy a quien se presenta y está en la lista: qué se le dice, quién le atiende.

## Qué valida la persona experta

Las bases y la ponderación (apartado 2); el art. 14 y sus excepciones, incluida la fuente (apartado 3); que **BAJA** equivalga a bloqueo y los plazos (apartado 6); si el nombre aislado, sin motivo, es proporcionado frente a la alternativa de guardar solo la marca; el límite del centro para negar una entrega (apartado 2, cautela 1); **que ResidApp, como encargada, no deba tener datos de terceros que no necesita** (frente a la opción de no guardar el nombre); la titularidad y la autoridad de control del piloto.

## A verificar

- **[A verificar]** WP260 rev.01 del CEPD (transparencia): cómo documentar el «esfuerzo desproporcionado» del 14.5.b y cuándo puede omitirse el nombre de la fuente concreta (14.2.f). No está en `normativa-local/` y mi herramienta no pudo abrirlo; propongo añadirlo a `docs/privacidad/normativa/catalogo.json` (tipo `pdf`) antes de la lectura de la persona experta. No lo cito.
- **[A verificar]** Que en la LOPDGDD no hay una limitación general de los arts. 12 a 22 del RGPD por «protección de derechos de otros» (la búsqueda del art. 23 del Reglamento en `lopdgdd.txt` dio vacío; no he leído las disposiciones adicionales ni la normativa catalana).
- **[A verificar]** La Llei 12/2007 y la Ley 39/2006 como Derecho para el 9.2.h y como base de deberes de custodia de una persona usuaria; no he buscado artículos concretos para este apartado.
- **[A verificar con ingeniería]** Si la regla de apagado automático (`0127`, 6.5 de mi lectura) debe cubrir también estos interruptores; quién puede trasladar y qué ve en el aviso; que los nombres con partículas y apóstrofos pasan el formato.
- **[A verificar]** Una prueba de concurrencia de ALTA con tope y con traslado: la regla es la de `script-0127-lectura-dpo.md`, 6.4; no he leído el código nuevo.
- **[A verificar]** La matriz de `0091` y el catálogo de expurgo admiten las tablas nuevas con las pruebas actuales (no leí `0091`).
- **[A verificar]** Que `doc-usuario-residapp` y `qa-revisor-residapp` han revisado los textos y las pruebas antes del cierre, como pide `CLAUDE.md`.
- **[Suposición]** Que el piloto es un centro **privado** a efectos de la base 6.1.f; si es público o concertado, véase el apartado 2.

**No soy DPO designado ni abogado.** Fuentes consultadas el 2026-12-11: `normativa-local/rgpd.txt` (arts. 5, 6, 9, 10, 14, 15, 17, 21, 23, 25, 28, 30, 35), `lopdgdd.txt` (arts. 10, 11, 32, 72 a 74), `ley-41-2002.txt` (art. 18.3) y los documentos del repositorio citados arriba.
