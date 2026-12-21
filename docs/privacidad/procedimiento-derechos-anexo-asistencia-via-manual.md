# Anexo del procedimiento de derechos: vía manual de acceso y rectificación de la asistencia y del regreso a casa

**Escrito para Orlando (opera ResidApp), para la Administración de un centro y para la persona experta que lo valide.**

**BORRADOR del agente `dpo-residapp`, 2026-12-21. Lo valida una persona experta antes de usarlo con datos reales.** No es un dictamen. Hoy no hay contrato ni datos reales: no puede llegar una petición real. Cumple el punto 10 de «Decidido antes del script `0127`» (ADR 0020) y los puntos 7 y 9 del ADR 0021.

**Actualizado el 2026-12-21 tras construir el script `0141`:** la **rectificación** de la asistencia y del regreso a casa de quien está de baja, suspendido o sin el servicio **ya no va por la vía manual de Plataforma: la hace la Administración del centro en «Corregir asistencia»** (apartados 2, 6, 8 y 10). **El acceso (extracto) sigue por la vía manual.**

**Es el anexo A de [`procedimiento-derechos-borrador.md`](procedimiento-derechos-borrador.md)** y va aparte porque allí se explica el caso general y esto cambia con cada script. Lo que ese documento dice de **plazos (apartado 3), identidad (4.3), entrega (4.6), terceros (5), registro de peticiones (6.5) y simulacro (7.2) vale tal cual y no se repite**. Su fila «Una copia de lo que consta de una persona» (4.5) dice que ResidApp no extrae; **para la asistencia y el regreso a casa, esa regla tiene esta excepción decidida por Orlando.**

Citas de `normativa-local/` (índice del 2026-12-14; textos consolidados, no oficiales): RGPD arts. 12, 15, 16 y 19; LOPDGDD arts. 13, 14 y 32. Palabras:
- **Vía manual:** lo que hace una persona de ResidApp, por escrito del centro, cuando ninguna pantalla lo permite. **Extracto:** copia legible de lo guardado de una persona.
- **De solo añadir:** tabla que no admite cambiar ni borrar filas; un cambio es una fila nueva y vale la última. Los disparadores de la base lo impiden **también al dueño**.
- **Etapa de día:** tiempo seguido en una unidad de Centro de Día. **Bloqueo:** guardar un dato sin verlo ni usarlo, salvo para jueces y autoridades (LOPDGDD art. 32).

---

## 1. Qué se guarda de verdad y qué enseña cada pantalla

| Dato (tabla; script) | Qué guarda la base | Qué enseña hoy la pantalla |
|---|---|---|
| Marca de un día (`asistencia_dia`; 0115) | Por día y versión: vino o no vino; causa cerrada; nota de hasta 80 caracteres solo con «Otro»; perfil, cuenta y momento de quien anota | Solo la última versión, de personas activas y no suspendidas que ese día estaban en una unidad de día, a quien tiene esa unidad. Ni versiones anteriores ni quién y cuándo. La nota, solo Auxiliar, Enfermería y Medicina |
| Pauta (`asistencia_pauta`; 0115, 0116) | Todas las versiones: días esperados, desde cuándo vale, perfil, cuenta y momento | Solo la de quien está **ahora** en una unidad de día y guardada en su etapa actual |
| Ausencias (`ausencias_programadas`; 0115, 0127) | `REGISTRADA` (desde, hasta, motivo, perfil, cuenta, momento), `ACORTADA` (nuevo último día) y `ANULADA`, cada una con perfil, cuenta y momento. **El último día que tenía antes de acortarse es el «hasta» de la fila anterior** | Las no anuladas, registradas en la etapa actual, de quien está ahora en una unidad de día, con el último día **vigente** (no el original). Motivo: Enfermería y Medicina. Quién y cuándo: Administración y Enfermería. **Una anulada no se ve nunca** |
| Cómo vuelve (`regreso_como_vuelve`; 0130) | Todas las versiones: uno de cuatro medios, perfil, cuenta, momento | Solo la de la etapa actual, de quien está ahora en una unidad de día |
| Restricción de entrega (`restriccion_entrega`, `restriccion_entrega_nombre`; 0130, 0131) | Cada entrada (`ALTA`) y su retirada (`BAJA`) con perfil, cuenta y momento; el nombre del tercero, aparte | Las no retiradas, de quien está ahora en una unidad de día; los nombres, al abrir a la persona. **Una retirada no se ve nunca** |

Las fechas son las del día del centro (su zona horaria).

## 2. Los cuatro casos y quién los resuelve

| Caso | Acceso | Rectificación |
|---|---|---|
| **A. Pasó a la residencia u otra unidad**, sigue activa y el centro conserva el servicio | Las marcas de días pasados se ven en la lista de ese día (la pantalla del día retrocede 5 años; la de Auxiliar, 7 días). **No se ve:** pautas, ausencias y «cómo vuelve» de etapas anteriores, ausencias anuladas, último día original de las acortadas, retiradas de restricciones | Una marca: por la pantalla de siempre. Una ausencia de la etapa anterior y una restricción: **«Corregir asistencia»** (Administración). Pauta y «cómo vuelve»: declaración adicional (apartado 6) |
| **B. De baja** | «Corregir asistencia» enseña lo vigente, **sin nota, sin motivo y sin versiones anteriores**. El extracto completo, por la vía manual | **Administración, en «Corregir asistencia»:** marca ya anotada, ausencia y restricción. La base rechaza lo nuevo (errores 51153 y 51218) |
| **C. Suspendida** | Igual que B | Igual que B. No se espera a que termine: el plazo del mes corre |
| **D. El centro dio de baja el servicio de Centro de Día (solo consulta)** | Solo se lee la lista de un día; pautas, ausencias y seguimiento no se ven. **El regreso a casa no se enseña cuando el servicio terminó.** «Corregir asistencia» sí abre | **Administración, en «Corregir asistencia».** La base rechaza lo nuevo (errores 51150 y 51217) |

## 3. Quién puede pedirlo y cómo se comprueba

1. **Quien tiene el derecho** (residente, representante acreditado, familiar sobre sus propios datos) **lo pide al centro**. Si escribe a ResidApp: apartado 1.2 del procedimiento (reenviar, acuse, no contestar).
2. **A ResidApp solo le pide el centro**, por escrito y por el canal del contrato: su contacto de privacidad, la Dirección o la Administración principal `[PERSONA AUTORIZADA Y SUPLENTE DEL CONTRATO: en blanco]`.
3. **Cómo se comprueba:** ResidApp devuelve la llamada a un contacto **que ya figura en el contrato**, no al de la petición. Si no coincide, se para y se avisa a Orlando.
4. **La identidad y la representación las comprueba el centro** (RGPD art. 12.6 lo prevé para el responsable) y lo declara por escrito. ResidApp no pide DNI ni resoluciones.
5. **Otros solicitantes:** la persona nombrada en una restricción (apartado 7: la decide el centro con la persona experta); un fallecido (apartado 5.1 del procedimiento); un juzgado o una autoridad (4.7: esta vía no se usa).
6. **Cómo se señala a la persona sin mandar su nombre por correo:** `[Decide Orlando]` con el centro. **Comprobado: la ficha no enseña un identificador escrito** que el centro pueda copiar.

## 4. Qué se entrega y qué no

**Se entrega al centro** (nunca a la persona directamente): todas las filas de esa persona en las cinco tablas, **todas las versiones**, por orden de fecha, con perfil y fecha de quien anotó, los códigos escritos en palabras («no vino: sin aviso»), la versión vigente marcada y si la etapa ya terminó. Es lo que pide el art. 15 del RGPD; la copia «no afectará negativamente a los derechos y libertades de otros» (15.4).

**No se entrega por defecto:**
- **La cuenta de quien anotó** (ni identificador ni nombre): solo perfil y fecha. `[Persona experta]` si en un centro pequeño perfil y fecha señalan a una persona.
- **El nombre del tercero de una restricción:** quien pide podría ser el propio tercero. Lo entrega el centro, caso por caso, `[Persona experta]`.
- **Datos de otras personas:** listas del día, otros residentes. El extracto es de una sola persona.
- **El texto de la nota:** lo repasa quien lo recibe; puede nombrar a un tercero o decir algo de salud.
- **Auditoría y registros de acceso:** pregunta abierta (procedimiento, 9.6). **Nada clínico:** sigue 2.2 y 4.5 del procedimiento.

**Quién lo recibe en el centro:** el extracto lleva el motivo de las ausencias (puede ser un ingreso hospitalario: salud) y notas que Administración no lee en la aplicación. Debe ir al contacto de privacidad o a la Dirección asistencial, no a un buzón de Administración. `[El centro decide; Persona experta]`.

**Cómo se entrega:** 4.6 del procedimiento: fichero legible de uso común, cifrado, clave por otro canal, nunca por correo normal. **Hoy no hay canal seguro** `[Decide Orlando]`.

## 5. Pasos para un extracto

1. Anota la petición en el registro de peticiones (6.5 del procedimiento) y guarda su prueba según [`operacion-plataforma-prueba-peticiones-centro.md`](operacion-plataforma-prueba-peticiones-centro.md). Sin copiar su contenido.
2. Comprueba quién pide (apartado 3). Pide al centro su declaración de identidad y representación.
3. Abre el **acceso excepcional** (`antes-de-datos-reales.md`, apartado 15): motivo escrito (esta petición), temporal, anotando inicio y fin. **Sin eso, no se lee nada.** `[Persona experta]`: que ese apartado, hoy borrador, esté cerrado antes.
4. Lee **solo esa persona**, **solo lectura**, en las cinco tablas. **No existe aún una consulta preparada** (apartado 10).
5. Monta el extracto (apartado 4) y quita lo que no se entrega. Cuenta las filas de cada tabla y comprueba la cifra con una segunda lectura; si hay segunda persona, que la haga ella `[Decide Orlando]`.
6. Entrégalo al centro y pide el acuse. Cierra el acceso excepcional.
7. **No guardes copia del extracto en ResidApp** tras el acuse `[Decide Orlando; Persona experta]`. Anota fechas, tablas y número de filas, **sin contenido** (apartado 8).

## 6. Rectificar en tablas de solo añadir

1. El centro dice **qué dato es inexacto y cuál es el correcto**, con documentación si hace falta (LOPDGDD art. 14). **Decide el centro** si procede; si no, contesta con motivos (RGPD art. 12.4).
2. **Lo corrige la Administración del centro, en «Corregir asistencia»** (script `0141`; lectura `correccion-asistencia-baja-suspension-lectura-dpo.md`), desde «Residentes dados de baja» o la ficha. Vale para una persona de baja, suspendida o de un centro sin el servicio, y para las ausencias y restricciones de una etapa anterior. Se corrige: una **marca ya anotada** (queda sin nota), **anular o acortar una ausencia** y **retirar una restricción**. Cada corrección pide **por qué** (lo pide la persona o su representante / el centro ha detectado un error). Es una fila nueva y la anterior queda (si el día era «Otro motivo» de otro perfil, se escribe siempre la nueva, sin nota, tuviera nota o no: así no se sabe qué días la tenían). **ResidApp no hace nada.** Hace falta que esa Administración tenga en su ámbito una unidad de día donde estuvo la persona; si no, la pantalla dice lo mismo que si la persona no existiera y **la Administración principal amplía el ámbito**.
3. **La marca de un día de una persona activa** se corrige por la pantalla de siempre. **Si no hay pantalla para ese dato, ResidApp no inventa un atajo.** Responde al centro con el motivo técnico. **Está prohibido:** apagar un disparador, editar o borrar una fila, o guardar una fila con la cuenta de una Administración o de Enfermería. Firmarla como otro perfil sería una auditoría falsa.
4. **Lo que la pantalla no corrige** (pauta, «cómo vuelve», marca de un día sin anotación previa, ausencia o restricción nuevas): el art. 16 permite completar un dato «inclusive mediante una declaración adicional». El centro redacta la corrección en su propio registro; ResidApp guarda copia con la referencia y la **añade al lado del dato en cada extracto futuro**. `[Persona experta]`: si basta cuando el dato es inexacto y no incompleto.
5. Anota en el registro «declaración adicional pendiente» solo para esos datos y avisa a Orlando.

`[Persona experta]`: si la versión anterior, que sigue guardada y fuera de pantalla, cuenta como **bloqueada** (LOPDGDD art. 32.2) y si va en el extracto. Hay que avisar a quien se comunicó el dato salvo esfuerzo desproporcionado (RGPD art. 19).

## 7. Regreso a casa: el nombre de un tercero

Hasta el 2026-12-21, fuera de una unidad de día **nadie veía la restricción ni su nombre, ni se podía retirar**. Desde el `0141`, la Administración de la persona (con su unidad de día en el ámbito) puede, en «Corregir asistencia», **retirar la restricción** y, si el centro lo decide, **borrar el nombre**; los nombres solo se ven al pedirlos y queda anotado.
1. **Decide el centro** (RGPD arts. 17.3 y 21), antes de tocar nada, si procede: **borrar** el nombre o **dejarlo bloqueado**. Lo bloquea la retirada: queda sin verse en ninguna pantalla, pero guardado (la pantalla lo dice). `[Persona experta]`: que eso es bloqueo (LOPDGDD art. 32), y qué contesta el centro a la persona nombrada sin revelar la restricción a quien pudiera ser su destinataria.
2. **Borrar** lo hace la Administración del centro en esa pantalla, con confirmación; la fila estructural queda como «nombre suprimido». **Solo vale en el mismo acto de retirar:** una entrada ya retirada antes solo se borra por la vía manual: ResidApp localiza la entrada, **el único caso en que se busca por nombre**, solo en ese centro, por instrucción escrita del centro.
3. Anota **fuera de la base** el identificador de la entrada, **no el nombre**, para repetir el borrado si se restaura una copia (procedimiento, 4.8).
4. **Avisa a la persona:** el nombre sigue en las copias de seguridad hasta que caduquen. **La pantalla ya lo dice** (2026-12-21): «El nombre deja de estar en la aplicación, pero sigue en sus copias de seguridad hasta que caducan. Díselo a quien haya pedido que se borre.»
5. En la vía manual, dos personas si existen; hoy, Orlando, tras el ensayo y con constancia de quién y cuándo `[Decide Orlando]`.

## 8. Qué constancia queda

**Rectificar por pantalla (la hace el centro): la constancia es la auditoría del centro,** no la nuestra. Quedan `ATTENDANCE_RECTIFY_OPEN` (quién abre), `ATTENDANCE_RECTIFY`, `ABSENCE_RECTIFY_ANNUL`, `ABSENCE_RECTIFY_SHORTEN` y `DELIVERY_RESTRICTION_RECTIFY`, cada una con cuenta, perfil, persona, unidad, momento y **por qué** («lo pide la persona o su representante» o «el centro ha detectado un error»). Solo identificadores: **nunca** lo que había ni lo que queda. La petición de la persona vive en el registro del propio centro. **ResidApp no interviene ni guarda nada.**

**Extracto y declaración adicional (vía manual).** La lectura directa **no pasa por la aplicación ni por su auditoría**, así que la constancia es nuestra:
1. **Registro de peticiones** (6.5), con tipo (extracto, declaración adicional, nombre), centro, tablas leídas, nº de filas por tabla y canal de entrega, fecha de borrado de la copia. **Sin nombres ni contenido.**
2. **Prueba de la petición del centro** con su referencia (documento de operación de Plataforma).
3. **Acceso excepcional** anotado: quién, cuándo, para qué, hasta cuándo.
4. Un borrado de nombre **hecho a mano** (entrada ya retirada antes): identificador de la entrada, fecha y hora. `[Decide Orlando]` dónde y cuánto tiempo se conserva (sin cifra mía).

## 9. Cómo se ensaya antes de usarlo

Con datos **inventados**, en una base de prueba, nunca en producción, y en la sesión del simulacro de derechos (7.2 del procedimiento). Un caso por fila del apartado 2 (A, B, C, D) **para el extracto**, más: ausencia acortada y otra anulada de una etapa anterior; entrada retirada con borrado de nombre hecho a mano; una pauta o un «cómo vuelve» inexactos que acaban en declaración adicional. La rectificación por pantalla la cubren las pruebas automáticas del `0141`. **Se da por ensayado si:** cada extracto cuadra en filas con una segunda lectura; no sale la cuenta ni el nombre del tercero; no viaja nada por un canal no acordado; el registro no lleva contenido. Se cronometra. Se levanta acta.

## 10. Lo que hay y lo que falta (script `0141`, construido el 2026-12-21; no escribo SQL)

1. **Rectificar para personas de baja o suspendidas y en un centro sin el servicio: hecho,** para marcas ya anotadas y ausencias. **Sigue sin vía** (solo declaración adicional): pauta, «cómo vuelve» y una marca de un día sin anotación previa. Lo decidió Orlando: no son hechos que sigan usándose.
2. **Anular o acortar una ausencia de una etapa anterior y retirar una restricción: hecho,** en «Corregir asistencia».
3. **Borrar o cambiar** filas de las cinco tablas: nunca, salvo el nombre del tercero.
4. **Borrar un nombre con constancia en la base: hecho para las restricciones que se retiran desde la pantalla** (queda `DELIVERY_RESTRICTION_ERASE`, con quién y cuándo). **Sigue manual** el de una entrada ya retirada antes por otra vía.
5. **Una consulta de solo lectura, revisada, que dé las cinco tablas de una persona** (y el acceso excepcional del apartado 15 cerrado y un canal seguro de entrega): **pendiente.** Es el extracto; lo que la pantalla enseña es solo lo vigente, sin nota, sin motivo y sin versiones anteriores.
6. **Pendiente menor:** si se quiere, un identificador en la ficha. El aviso de las copias de seguridad al borrar un nombre **está hecho**. Con la asistencia y la restricción de entrega apagadas, la corrección funciona igual (prueba nueva).

## A verificar o decidir

**`[Decide Orlando]`, de más a menos importante:** (1) si ResidApp lee datos de salud de un centro para el extracto, con el acceso excepcional del apartado 15 de `antes-de-datos-reales.md`, o se pide al centro que lo haga: ahora solo hace falta para la **nota, el motivo y las versiones anteriores**, que «Corregir asistencia» no enseña; (2) cómo se señala a la persona sin su nombre por correo: **comprobado que la ficha no enseña ningún identificador escrito**; (3) canal de entrega; (4) segunda persona; (5) dónde y cuánto se conserva el registro; (6) si el aviso de las copias de seguridad de la pantalla de borrado basta.

**`[Persona experta]`:** que la declaración adicional basta para pauta, «cómo vuelve» y una marca sin anotación previa; si las versiones anteriores, guardadas y sin verse, son datos **bloqueados** y si van en el extracto; si retirar una restricción sin borrar el nombre es bloquearlo; que Administración, sin criterio clínico, ejecute la corrección de una causa; si se puede rectificar después de «conservar hasta» y antes del expurgo; el aviso del art. 19; quién del centro recibe el extracto; perfil y fecha como dato de quien anota; plazos de conservación de las cinco tablas y de la auditoría (sin decidir).

**Hechos comprobados el 2026-12-21 (ingeniería):** la pantalla del día retrocede 5 años y la de Auxiliar 7 días; el regreso a casa no se enseña cuando el servicio terminó; la ficha no enseña un identificador escrito.
