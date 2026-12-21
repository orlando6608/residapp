# Corregir la asistencia y el regreso a casa de quien está de baja, suspendido o sin servicio: lectura de protección de datos

> **BORRADOR del agente `dpo-residapp`; lo valida una persona antes de usarlo con datos reales.** No soy el delegado de protección de datos designado ni abogado: es una segunda lectura, no un dictamen.
>
> Fecha: 2026-12-21. Leí el anexo `procedimiento-derechos-anexo-asistencia-via-manual.md` (apartados 2, 6 y 10), los disparadores de `0127` (líneas 255-352), `0130` y `0131`, `SqlResidentStatusDirectory.cs`, `SqlAttendanceRepository.cs`, `SqlReturnHomeRepository.cs`, `Attendance.cs` y `AdministracionController.Estado.cs`. **Escrito antes de construir; la revisión de lo construido, en el apartado 8.** Normas de `normativa-local/` (`INDICE.md` del 2026-12-14, siete días; la consulta no depende de una reforma reciente): RGPD consolidado a 2016-05-04 y LOPDGDD (BOE del 2026-10-08), textos consolidados, no oficiales.

Etiquetas: **[Hecho]** comprobado en el repositorio; **[Dato de ingeniería]** me lo dijo el encargo y no lo he releído; **[Decide Orlando]**; **[Persona experta]**; **[A verificar]**.

## Conclusión

**Recomiendo A, con un recorte: Administración corrige, desde la ficha de una persona concreta y solo lo que ya existe** (marcas ya anotadas, ausencias, retirada de restricciones). Es lo mínimo que cumple el art. 16 del RGPD sin que ResidApp lea datos de un centro y sin que Enfermería vea a quien ya no atiende. **Condición central:** la base debe seguir rechazando todo lo nuevo (primera marca, pauta, ausencia, alta de restricción) para esas personas; si no, la «corrección» abre de nuevo la asistencia de quien no asiste.

Riesgo mayor: dar a Administración, que no tiene perfil clínico, la firma de una marca (hoy solo Auxiliar, Enfermería y Medicina). Se acota con las condiciones 2, 4, 5 y 7. **Orlando lo aceptó el 2026-12-21** (decisión 1).

Palabras: **solo añadir:** corregir es una fila nueva y la anterior queda. **Bloqueo:** guardar un dato sin verlo ni usarlo (LOPDGDD art. 32). **Declaración adicional:** nota del centro junto al dato, que no lo cambia (RGPD art. 16).

## 1. Por qué A y no B ni C

| Opción | Lectura |
| --- | --- |
| **A. Administración, desde la ficha** | **Recomendada.** Administración ya lista a las personas de baja de su ámbito (`SqlResidentStatusDirectory.cs:15-35`), ya lee marcas y causas (no la nota: `Attendance.cs:74-86`), ya firma ausencias y la retirada de restricciones. Solo se le añade la firma de una marca ya existente. |
| **B. Cada perfil lo suyo** | **No.** Enfermería tendría que ver a quien ya no atiende, con la nota de «Otro motivo» y el motivo de las ausencias que sí lee: más datos de salud a más gente (RGPD art. 25.2: «accesibilidad»; art. 5.1.c). Dos perfiles, dos pantallas, más superficie. |
| **C. ResidApp a mano** | **No.** Exige el acceso excepcional del apartado 15 de `antes-de-datos-reales.md` (borrador), la lectura de salud por el encargado (solo con «instrucciones documentadas», art. 28.3.a) y no resuelve quién firma la fila: Plataforma no puede, y firmar como otro perfil sería una auditoría falsa (anexo, 6.3). Se queda para lo que ninguna pantalla pueda dar (apartado 5). |

**Quién corrige qué.** Administración: marcas con versión anterior, anular o acortar ausencias, retirar restricciones. Enfermería y Medicina siguen como hoy (nada nuevo). Auxiliar, Dirección y Plataforma, nada. **Pauta y «cómo vuelve»: ninguno** (apartado 4).

## 2. Condiciones obligatorias (cada una, con una prueba)

**Quién y desde dónde**
1. **Solo Administración, persona por persona.** Se entra desde «Residentes dados de baja» o desde la ficha de la persona suspendida, no desde una lista con datos. **Exige que alguna de las unidades de día donde estuvo la persona esté en el ámbito de quien corrige** (y la persona, si el ámbito limita residentes). Es más estricto que la asistencia normal, donde Administración ve todo el centro: se acepta (decidido 2026-12-21) por ser el mínimo acceso a datos de quien ya no atiende (art. 25.2). Consecuencia **documentada**: quien solo tiene la unidad de residencia desde la que se dio de baja no puede corregir, y quien solo tiene la de día no ve a la persona en su lista (esta usa la última unidad); lo resuelve la Administración principal ampliando ámbitos. Prueba: Administración sin esa unidad, Auxiliar, Enfermería, Medicina, Dirección y Plataforma reciben el mismo «acceso denegado» que ante una persona inexistente, con un texto neutro («No puedes corregir los datos de esta persona con tus unidades actuales») igual para quien nunca asistió; el listado de bajas no cambia.
2. **Solo donde no hay pantalla normal.** Persona de baja, suspendida, centro sin el servicio, o ausencia y restricción de una etapa anterior. La base rechaza una marca firmada por Administración si la persona está activa, no suspendida, en una unidad de día y con el servicio: no se salta el tope de 7 días ni «Administración no anota» (decisión del 2026-11-24). Prueba en ambos sentidos.
3. **Funciona aunque el centro ya no tenga el servicio**, y no lo reactiva: el acceso es la ficha, no `[SoloCentroDeDia]`.

**Qué se puede escribir**
4. **Solo corregir lo que existe.** Marca con versión anterior (nunca la primera de un día), anular o acortar una ausencia, retirar una restricción. La base sigue rechazando para esas personas una primera marca, una pauta, una ausencia nueva, un alta de restricción y un «cómo vuelve» (errores 51153, 51150, 51158, 51217 y 51218 como hoy: `0127:264-268, 299-303, 340-344`; `0131:37-42`). Prueba: una fila de cada tipo, rechazada, y su corrección, admitida. **[Dato de ingeniería]**: la retirada de una restricción ya se admite sin condiciones (`0131:24-26`).
5. **Valores cerrados, sin texto.** Marca firmada por Administración: «vino» o «no vino» con una causa de la lista, «Otro motivo» **solo sin nota**; la base rechaza **cualquier nota** con ese perfil. Así Administración puede quitar una nota equivocada u ofensiva sin falsear la causa: la fila nueva queda sin nota y la anterior se conserva (decidido 2026-12-21). Para no revelar si había nota, cuando la marca vigente ya es «Otro motivo» la pantalla responde con el estado resultante («Consta como No vino · Otro motivo, sin nota»), igual si escribió una fila que si no (la base rechaza la repetida). Ausencia: anular o fijar un último día. Ningún campo de texto en la pantalla. Pruebas: «Otro» sin nota, admitida; con nota, rechazada; mismo texto con y sin nota previa.
6. **Se mantienen las reglas de fecha:** ni futura, ni anterior a la ficha, dentro de una etapa de día de la persona; acortar no alarga.
7. **Solo añadir intacto.** La corrección es una fila nueva con el número siguiente, perfil `ADMINISTRACION`, cuenta y momento reales. Ni `UPDATE`, ni `DELETE`, ni disparador apagado. Prueba: recuento de filas +1 y la anterior igual.

**Constancia de la rectificación**
8. **Un valor cerrado por corrección**, obligatorio y con dos opciones: «a petición de la persona o su representante» o «error detectado por el centro». Sin texto y sin número de petición: la petición vive en el registro del centro (anexo, apartado 3). Va en la auditoría, no en las cinco tablas. Prueba: sin elegirlo no se confirma, y la línea lo lleva.

**Qué no debe verse (también en la respuesta del servidor, no solo oculto en la vista)**
9. La nota de «Otro motivo»; el motivo de una ausencia; el nombre de la cuenta de quien anotó (solo perfil y fecha); datos de otras personas; nada clínico (episodios, basal, medicación). Solo la versión **vigente**: las anteriores quedan fuera de pantalla (apartado 6).
10. El nombre del tercero de una restricción solo por el camino que ya existe, con `DELIVERY_RESTRICTION_OPEN` registrada antes de enseñarlo (`SqlReturnHomeRepository.cs:159-162`), **solo al pulsar** «ver restricciones» (decidido 2026-12-21), nunca al abrir la ficha.

**Auditoría**
11. Cada corrección deja una línea **con una acción propia**, distinta de la corrección normal: perfil, cuenta, centro, unidad, persona, id de la fila nueva y el valor de la condición 8. **Nunca el valor anterior ni el nuevo** (regla del repositorio: `SqlAttendanceRepository.cs:17, 663`). En la misma transacción: si no se puede registrar, no se guarda.
12. **Abrir la ficha deja línea antes de devolver datos** (apartado 3). Si no se puede registrar, no se enseña.

**Fallos y plazo**
13. Si algo no se puede leer, la pantalla dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece corregir (regla del proyecto). Prueba con la lectura fallando.
14. **Plazo: sin plazo nuevo.** Se corrige mientras la persona figure de baja (la lista no corta por fecha: `SqlResidentStatusDirectory.cs:22-26`) o suspendida, hasta que el expurgo borre sus filas. «Conservar hasta» es cuándo **puede** purgarse, no cuándo se pierde el derecho: mientras el dato exista, existe el art. 16. Quien se reactiva vuelve a las pantallas normales. Prueba: persona con «conservar hasta» pasada y sin expurgar, aún corregible. **[Persona experta]** (apartado 7).
15. **La base decide si hubo un cambio entre abrir y confirmar** (reactivación en medio): la prueba de concurrencia es la de la condición 2.

## 3. ¿Leer a alguien de baja debe dejar auditoría?

**Sí.** Es una persona que ya no está en el circuito asistencial, con datos de salud (causas, motivos), y se la abre por un fin de derechos, no de cuidado. Hay dos precedentes en el repositorio: `ATTENDANCE_FOLLOWUP_OPEN` (`SqlAttendanceRepository.cs:424`) y `DELIVERY_RESTRICTION_OPEN`, que se escribe **antes** de devolver los nombres y, si falla, no se enseñan. Una línea por apertura de ficha (no por recarga), con persona y unidad, sin contenido. El volumen es mínimo. Las lecturas del listado «Residentes de baja» no cambian (solo identidad, sin salud).

## 4. ¿La pauta necesita corregirse?

**No, ni tampoco «cómo vuelve».** (1) La base solo admite una pauta nueva desde la vigente hacia delante (`0127:322-326`): no reescribe el pasado, así que no corregiría lo que la persona quiere. (2) Es un **plan**, no un hecho: para quien ya no está en una unidad de día ninguna lista la usa. (3) Las marcas y las ausencias son hechos que pueden decir «ingreso hospitalario»: ahí el dato inexacto daña. Si el centro quiere corregir una pauta o un medio, lo hace con la declaración adicional del anexo (6.4). **[Persona experta]**: si basta para un dato inexacto y no solo incompleto. Coste de añadir «cómo vuelve» después: bajo (mismos perfiles, ya firman Administración y Enfermería, `0130:75`).

## 5. El extracto (art. 15) con esta pantalla

**Lo que gana:** la misma pantalla, solo de lectura, da a Administración lo vigente de una persona sin que ResidApp lea nada. **Lo que no cierra:** Administración no puede leer la nota ni el motivo, que son datos de la persona y entran en su copia (art. 15.3). Esa parte sigue por la vía manual, con el apartado 15 cerrado, limitada a esos dos campos y a las versiones. Además, las versiones anteriores pueden ser **bloqueadas** al rectificar (LOPDGDD art. 32.2: impedir su tratamiento, «incluyendo su visualización»): no deben ir en un extracto hasta que la persona experta decida. Recomiendo **no construir el extracto en este script**: solo la lectura y la corrección.

## 6. Qué cambiaría en el anexo ya escrito

- **Apartado 2 (cuatro casos):** B, C y D pasan de «imposible hoy» a «Administración corrige desde la ficha, con las condiciones 1 a 15». A y los casos de etapas anteriores: ausencias y restricciones, por la misma pantalla. El acceso sigue sin versiones ni nota ni motivo.
- **Apartado 6 (rectificar):** el paso 2 pasa a «tres tipos de dato, por pantalla, lo hace el centro»; el 3 se mantiene (nada de atajos); el 4 (declaración adicional) queda **solo** para pauta, «cómo vuelve» y una marca sin versión previa; el 5 solo para esos. Añadir el aviso del art. 19 a quien se comunicó el dato.
- **Apartado 10:** el punto 1 pasa a «hecho, salvo pauta y primera marca» y el 2 a «hecho»; el 3 y el 4 siguen; el 5 se reduce a nota, motivo y versiones. Se retira del apartado «A verificar o decidir» la decisión (1) y se reformula la (2): «quién entrega nota y motivo de quien ya no está».
- **Apartado 8:** la constancia de una corrección es la auditoría del centro (condición 11), no la nuestra; ResidApp no interviene.

## 7. Qué decide Orlando y qué valida la persona experta

**[Decide Orlando]**, de más a menos importante:
1. **Abrir a Administración la firma de una marca existente** (revierte en parte la decisión del 2026-11-24). **Decidida por Orlando el 2026-12-21: sí, entera, marcas incluidas**, con las condiciones 2, 4 y 5. *Alternativa descartada:* no; entonces el script cubre solo ausencias y restricciones (Administración ya firma ambas, sin cambiar ninguna regla de perfil) y las marcas quedan por declaración adicional.
2. **Dónde vive la pantalla:** una persona cada vez, desde «Residentes dados de baja» o la ficha. **Decidida por Orlando el 2026-12-21.** Una lista con datos, no (art. 25.2).
3. **Pauta y «cómo vuelve»: fuera del script, según lo recomendado** (2026-12-21). Añadir «cómo vuelve» después cuesta poco.
4. **La constancia con dos valores cerrados** en la auditoría. **Decidida por Orlando el 2026-12-21.**
5. **Restricciones:** retirar por entrada, con el nombre por el camino ya auditado y solo al pulsar. **Decidida por Orlando el 2026-12-21.** (Retirarlas todas sin nombres quitaría una protección que, si la persona vuelve, nadie repone.)
6. **Extracto: fuera del script, según lo recomendado** (2026-12-21); la copia completa, por la vía manual cuando el apartado 15 esté cerrado.
7. **Auditar la apertura de la ficha.** **Decidida por Orlando el 2026-12-21.**

**[Persona experta]:** (a) que Administración, sin conocimiento clínico, ejecute la rectificación de una causa a petición del centro; (b) si las versiones anteriores son datos **bloqueados** y si salen en un extracto; (c) si la declaración adicional vale para un dato inexacto (pauta, medio); (d) si se puede rectificar tras «conservar hasta» y antes del expurgo; (e) el art. 19: quién recibió el dato fuera del centro **[A verificar]**; (f) si la asistencia cuenta como documentación clínica y, en Cataluña, qué añade la Llei 21/2000 **[A verificar]**; (g) si una suspensión larga justifica corregir sin esperar a su fin (el plazo del art. 12.3 es un mes, prorrogable dos más); (h) quién del centro recibe la copia completa.

## 8. Revisión de lo construido (2026-12-21)

Leí `0141`, `SqlAttendanceRectificationRepository.cs` («repo»), el servicio, el controlador, las vistas, la auditoría y los nombres de las pruebas. **No ejecuté las pruebas.**
**Veredicto: cumple las 15 condiciones; nada bloquea fusionar.** Hay cuatro mejoras (abajo); dos quedaron resueltas el mismo día (marcadas). **Segunda lectura, 2026-12-21:** la condición 5 no se cumplía del todo (se escribía versión nueva solo si había nota, y eso delataba qué días la tenían, en pantalla y en auditoría); el cambio posterior la corrige y **no veo objeción** (último párrafo).

| Cond. | Estado y dónde |
| --- | --- |
| 1 | Cumple. Alcance por unidad de día y por residentes (`repo:26-40, 258`), solo Administración (`AttendanceRectificationApplicationService.cs:66`), texto neutro (`AdministracionController.CorregirAsistencia.cs:17, 117`). Pruebas: `CorregirAsistenciaTests.cs:384`, `CorregirAsistenciaPaginasTests.cs:263`. |
| 2 | Cumple. Error 51232 (`0141:43-49`) y relectura en la transacción (`repo:143-146, 292`). Pruebas `:340, :509, :525`. |
| 3 | Cumple. Sin `[SoloCentroDeDia]`; `SinServicio` cuenta como situación especial (`repo:289`) y el disparador no pide el servicio a Administración (`0141:34-36`). |
| 4 | Cumple. `CHECK` con `numero > 1` (`0141:22-24`); lo nuevo sigue rechazado (`0141:37-42, 77-88`). Pruebas `:289, :301-311`. |
| 5 | Cumple. Nota nula en el `CHECK` y en el `INSERT`; mismo texto con y sin nota previa. **Corregida tras mi primera lectura:** «Otro motivo» sobre el de otro perfil escribe **siempre** una versión nueva (excepción en `TR_asd_reglas`, `0141:68-69`; `RectifyMarkAsync`), y repetirlo sobre el de Administración no escribe nada. Pruebas `Otro_motivo_queda_igual_tuviera_o_no_nota…` y `La_base_solo_admite_repetir_lo_anotado…`. |
| 6 | Cumple (`0141:50-60`, igual que `0127`). |
| 7 | Cumple. Solo `INSERT` (`repo:165, 192, 221`). Prueba `:213`. |
| 8 | Cumple. Valor obligatorio (`Application…Service.cs:54-55`), botones sin texto (`_MotivoCorreccion.cshtml`), a `proposito_codigo`. Prueba `:454`. |
| 9 | Cumple. Las consultas no leen nota ni motivo (`repo:84-89, 97-107`), solo la versión vigente, perfil y día. Pruebas `Paginas:190, 241` y `:238`. |
| 10 | Cumple. Nombres solo al pedirlos, con `DELIVERY_RESTRICTION_OPEN` antes de leer (`repo:116-128`). |
| 11 | Cumple. Acciones propias y sin valores, en la misma transacción (`repo:173, 201, 225`). La auditoría enseña «Por qué» solo en `ATTENDANCE` y `DELIVERY_RESTRICTION` (`SqlAdministrativeAuditDirectory.cs:40`). Prueba `:563`. Desde el cambio, la línea lleva la **última** unidad de día de las del ámbito de quien corrige. |
| 12 | **Cumple con matiz.** Línea antes de devolver datos (`repo:69`), pero **por carga de pantalla**: también al cambiar de mes y tras cada corrección. Un intento denegado no deja línea. Admisible. **Prueba nueva** `Si_no_se_puede_anotar_en_la_auditoria_no_se_ensena_ni_se_corrige_nada`: con la tabla bloqueada, abrir, corregir un día, anular una ausencia y retirar una restricción fallan y no se enseña ni se guarda nada (cubre también 10 y 11). |
| 13 | Cumple (`CorregirAsistencia.cshtml:42-49`). Prueba `Paginas:290`. |
| 14 | Cumple. Nada filtra por fecha y **sí hay prueba**: `DischargeAsync` da la baja con «conservar hasta» del día anterior y casi todas las pruebas corrigen con ella (**corrijo mi frase anterior**). |
| 15 | Cumple. `UPDLOCK` y relectura (`repo:241-246`). Pruebas `:509-547`. |

**Los cuatro puntos que sus condiciones no cubrían, o cubrían en parte:**
1. **Borrar el nombre del tercero** (`repo:226-231`; vista `:215-231`): no estaba en mis condiciones. Es admisible porque lo elige el centro, con confirmación y su línea `DELIVERY_RESTRICTION_ERASE`. **[Resuelto] La pantalla ya avisa:** «El nombre deja de estar en la aplicación, pero sigue en sus copias de seguridad hasta que caducan. Díselo a quien haya pedido que se borre.» La línea de borrado no lleva «por qué» (la de retirada, del mismo instante, sí).
2. La pantalla se ofrece a cualquier persona del centro que tiene o tuvo Centro de Día (`Controller:122-127`): no revela quién asistió. El clic sí lo distingue, pero solo para quien ya ve todo el centro; el resto recibe el mismo rechazo.
3. **[Resuelto]** La prueba de la tabla de auditoría bloqueada hace fallar solo la línea y comprueba que no se enseña ni se guarda nada.
4. Retirar una restricción no exige haber pedido los nombres (`RetirarRestriccionAnotada`): no revela ninguno, pero la apertura no queda anotada.

**Abierto, de Orlando:** si se quiere borrar nombres desde la pantalla (hoy sí); si una línea por carga basta o se pide una por apertura.
**Abierto, de la persona experta:** las versiones anteriores quedan guardadas y sin verse: ¿bloqueo? Y si retirar una restricción sin borrar el nombre equivale a bloquearlo.

**Cambio posterior, «Otro motivo» se anota siempre (consulta del 2026-12-21): sin objeción.** Si el día era «No vino · Otro motivo» de otro perfil, Administración escribe siempre una versión nueva, sin nota y con el mismo contenido; solo con la de Administración encima no escribe. Así la pantalla y la auditoría no dicen qué días tenían nota (RGPD art. 5.1.c; art. 25.2). El coste es una versión más con el mismo contenido, firmada por Administración: la anterior, con su nota, queda guardada y sin verse (mismo asunto de bloqueo, apartado 8). Dos matices: la línea `ATTENDANCE_RECTIFY` dirá «corregido» aunque el contenido no cambie, y el «por qué» elegido quedará en esa línea; es lo que pedí (una línea por corrección). Sigue rechazada por la base cualquier otra versión idéntica y cualquier nota con ese perfil.
