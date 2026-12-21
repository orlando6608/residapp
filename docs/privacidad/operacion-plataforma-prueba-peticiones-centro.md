# Operación de Plataforma: la prueba de cada petición del centro

**Escrito para Orlando (opera ResidApp con el perfil «Plataforma»), para la Administración de un centro y para la persona experta que lo valide.**

**BORRADOR del agente `dpo-residapp`, 2026-12-21. Lo valida una persona experta antes de usarlo con datos reales.** No es un dictamen. Cumple el punto 9 de «Decidido antes del script `0127`» (ADR 0020): «dónde se guarda, quién la custodia, cuánto tiempo y cómo se encuentra con la referencia». Para los módulos opcionales, ADR 0015, punto 4. Hoy no hay contrato ni datos reales. **Actualizado el 2026-12-21 tras construir** la casilla de quién pide y el recordatorio de la baja de un servicio (apartado 8); la prueba se guarda en el buzón de ResidApp (4.1). Citas de `normativa-local/` (índice del 2026-12-14; texto consolidado, no oficial).

Palabras: **petición** es lo que el centro pide por escrito o por teléfono (añadir un servicio, crear una unidad…). **Referencia** es el número que ResidApp asigna al guardar. **Prueba** es el documento de fuera de la base (correo, ticket, nota de llamada). **Constancia** es la línea que queda en la base. **EIPD** es el análisis de riesgos que el centro hace antes de tratar datos de salud.

## 1. Por qué hay que guardar la prueba aparte

La constancia de la base guarda solo la referencia, la vía, la hora de recepción, la cuenta y el momento. **No guarda lo que se pidió ni quién lo pidió.** Y la referencia la genera el propio encargado, así que **por sí sola no es una «instrucción documentada»**: el encargado trata datos «únicamente siguiendo instrucciones documentadas del responsable» (RGPD art. 28.3.a). La prueba es el documento al que la referencia remite. La constancia **no se puede corregir**: lo que se teclea mal se queda mal.

## 2. Qué lleva cada petición en la base

| Petición | Referencia | ¿Lleva petición en la base? |
|---|---|---|
| Añadir un servicio | `{SERVICIO}-{nº de 4 cifras}`, por centro y servicio (por ejemplo `CENTRO_DE_DIA-0001`) | Sí: referencia, vía (correo, teléfono, ticket u otro) y hora de recepción (hora de Madrid, no futura) |
| Dar de baja un servicio | La misma forma | Sí |
| Crear una unidad (solo con varios servicios) | `UNIDAD-{nº de 4 cifras}`, por centro | Sí |
| **Corregir el tipo de una unidad** (o el servicio de un centro con uno solo) | **Ninguna** | **No.** Solo cuenta, motivo `ERROR_DE_ALTA` y momento (`0127`, `corregir_tipo_unidad`) |
| Módulos opcionales (ADR 0015) | `{MÓDULO}-{nº}` (por ejemplo `DICTADO_VOZ-0003`) | Sí, con la misma pantalla de petición |

Por eso, en las correcciones, **la fecha y la hora de la acción** (tal como salen en «Constancia de lo que firma Plataforma») hacen de referencia en el índice del apartado 4.4.

## 3. Qué es una buena prueba

1. **Quién pide** (cargo y centro), **qué pide**, **cuándo llegó** y **por qué canal**. Si es una llamada, una nota escrita en el momento: hora, a qué número del contrato se devolvió la llamada.
2. Que quien pide es la **dirección o la Administración principal** del centro, o la persona autorizada del contrato (el anexo de módulos, 5.3, la llama así) o su suplente.
3. **Sin datos de residentes ni de familias.** Si el centro los manda, no se copian y se le avisa.
4. Lleva el nombre y el contacto de un profesional del centro: es un dato personal. Por eso va en un sitio privado y no se cita en este repositorio.

## 4. Dónde, quién, cuánto tiempo, cómo se encuentra

**4.1 Dónde (decidido por Orlando).** Nunca en el repositorio de ResidApp (es público), ni en el chat, ni en la aplicación. **En el buzón de ResidApp:** el correo de Microsoft 365 que Orlando contratará **antes del primer centro real** (hoy no existe: **hasta entonces no se puede atender una petición real**). **Una carpeta por centro**, cada mensaje o nota de llamada con su referencia por nombre, y **acceso para Orlando y para el suplente**. No se reparte en dos sitios. `[Decide Orlando]` dónde vive el índice del apartado 4.4, porque un buzón no guarda bien una tabla.

**4.2 Quién la custodia.** Orlando. **Hace falta un suplente de Plataforma** (ADR 0015), con acceso a la carpeta de cada centro; su nombre no consta en este repositorio `[Decide Orlando]`.

**4.3 Cuánto tiempo.** **Sin cifra mía.** Criterio: no menos que la línea de la base a la que da sentido (su plazo está sin decidir) ni menos que el contrato, mientras pueda exigirse responsabilidad por haber actuado. `[Persona experta]`.

**4.4 Cómo se encuentra con la referencia.** Un **índice** de una línea por petición, en el mismo sitio privado: referencia (o fecha y hora, si es una corrección) · centro · tipo · hora de recepción · canal · cargo de quien pidió · dónde está la prueba · fecha de la respuesta. **Sin nombres de personas atendidas.** Se busca en los dos sentidos: de la referencia de la pantalla o de la auditoría del centro a la prueba, y de la prueba a la constancia. `[Decide Orlando]` cada cuánto se comprueba que toda línea tiene su prueba.

## 5. Pasos comunes

1. Anota **la hora de recepción y el canal** tal como llegaron. Esa hora es la que vas a teclear.
2. **Comprueba quién pide** (apartado 3). Devuelve la llamada a un contacto que ya constaba en el contrato. Si no coincide, o no hay contrato firmado, **no se hace nada** y se avisa a Orlando.
3. **Guarda la prueba** y abre la línea del índice.
4. En la pantalla del centro (Plataforma), rellena «Recibida el» y «Canal» **igual que en la prueba. Compruébalo antes de guardar: no hay corrección.**
5. Marca las casillas y guarda. **La casilla «Confirmo que la petición viene de la dirección o de la Administración principal del centro.» solo se marca si hiciste la comprobación del paso 2.** La pantalla no guarda nada sin ella. **La pantalla devuelve la referencia.**
6. Cópiala en la prueba y en el índice, y **responde al centro con la plantilla del apartado 7**.
7. Si te equivocaste de hora o canal: no se corrige. Anota en el índice el dato bueno y avisa a la persona experta.

## 6. Qué cambia según la petición

- **Añadir un servicio.** Desde ese momento **solo Plataforma crea las unidades** del centro. Si es Centro de Día, su asistencia empieza apagada. El centro revisa su EIPD «al menos cuando exista un cambio del riesgo» (art. 35.11).
- **Dar de baja un servicio.** No se puede si es el único ni si tiene unidades activas. Si es el de Centro de Día, su asistencia ya se apagó al desactivar la última unidad de día y, si llegó a encenderse, queda en **solo consulta**: **lo anotado se conserva** (la consulta no muestra pautas ni ausencias). **Corregirlo lo hace la Administración del centro** en «Corregir asistencia» (la pantalla de Plataforma lo recuerda). **Un extracto** de todo lo guardado se pide a ResidApp por escrito: [`procedimiento-derechos-anexo-asistencia-via-manual.md`](procedimiento-derechos-anexo-asistencia-via-manual.md).
- **Crear una unidad.** No se concede a nadie: la Administración principal la añade a sus unidades. Sin Administración principal, se marca una antes.
- **Corregir una unidad.** Solo un error de alta en una unidad que nunca tuvo personas. Sin referencia (apartado 2): guarda la prueba y anota por qué. Si deja al centro sin unidad de día con la asistencia encendida, la apaga.
- **Módulos opcionales.** Solo la persona autorizada del anexo; no se activa sin contrato firmado que lo incluya. El plazo de apagado lo fija el anexo `[sin decidir]`; el efecto en el servidor es inmediato. Se avisa por escrito a la persona autorizada en cada alta, baja y vencimiento (ADR 0015, punto 4).

## 7. Plantilla de respuesta al centro

> **Asunto:** `[ResidApp] Petición [REFERENCIA] atendida`
>
> Hola. El `[FECHA Y HORA]` hemos atendido la petición que nos hicisteis por `[CANAL]` el `[FECHA DE RECEPCIÓN]`: `[añadir el servicio X / dar de baja el servicio X / crear la unidad Y / corregir el tipo de la unidad Y / activar el módulo Z]`. **La referencia es `[REFERENCIA]`.** Sale en la constancia de Plataforma y en la auditoría de vuestro centro: guardadla con vuestra petición. Actuamos como encargada de `[RESIDENCIA]`, siguiendo vuestra instrucción.
>
> **Os toca a vosotros** (nosotros no podemos hacerlo): revisar vuestro **registro de actividades**, vuestra **evaluación de impacto** (el análisis de riesgos previo al tratamiento de datos de salud) y la **información que dais** a las personas atendidas, a sus representantes, a sus familias y a vuestro personal, y comprobar que el contrato con ResidApp nombra el servicio.
>
> `[Si se añadió Centro de Día:]` La asistencia empieza apagada: la enciende vuestra Administración y, al hacerlo, confirma que ya lo habéis hecho. `[Si se creó una unidad:]` No está concedida a nadie: vuestra Administración principal debe añadirla a sus unidades y repartirla al personal.
>
> `[Si se dio de baja un servicio:]` **Lo ya anotado se conserva.** Dar de baja el servicio no lo borra. Si una persona pide **corregir** algo, **lo hace vuestra Administración** en «Corregir asistencia» (desde «Residentes dados de baja» o la ficha); nosotros no intervenimos. Si pide **ver todo lo guardado** de ella, **pedídnoslo por escrito citando `[REFERENCIA]`**, según el anexo de asistencia del procedimiento de derechos. Vosotros decidís y contestáis a la persona.
>
> `[CONTACTO DE PRIVACIDAD DE RESIDAPP]`

## 8. Lo construido en la pantalla de Plataforma (2026-12-21)

Antes, la pantalla de baja solo llevaba su casilla «Confirmo que el centro ha pedido dar de baja…» y un aviso amarillo, sin el recordatorio que sí lleva «Añadir un servicio». Ahora:
- **Casilla nueva, obligatoria, en los tres formularios** (añadir un servicio, dar de baja un servicio y crear una unidad), junto a la que ya había: «Confirmo que la petición viene de la dirección o de la Administración principal del centro.» (`_ConfirmoSolicitante.cshtml`; sin ella el servidor no guarda). **Es una confirmación del operador y no deja constancia propia en la base**: el servidor la exige, pero no la guarda con la petición. La constancia es la prueba del buzón. `[A verificar]` que no falta en otro formulario de petición (por ejemplo, los módulos).
- **Recordatorio construido** (aviso azul, `role="status"`, `data-recordatorio-baja-servicio`, en `Views/Plataforma/_ServiciosYUnidadesCentro.cshtml`): «Al dar de baja un servicio, el centro (no Plataforma) tiene que revisar su registro de actividades, su EIPD (el análisis de riesgos que hace antes de tratar datos de salud) y la información que da a las personas atendidas, a sus representantes, a sus familias y a su personal. En tu respuesta al centro, recuérdaselo y anota la referencia de esta petición.» **Solo si el servicio es el Centro de Día añade:** «Dile también que lo ya anotado de la asistencia se conserva y que, si hay un error, su Administración puede corregirlo con «Corregir asistencia».» **Difiere de mi propuesta:** ya no dice que el extracto se pide a ResidApp; eso queda solo en la plantilla del apartado 7.

## A verificar o decidir

**`[Decide Orlando]`, de más a menos importante:** (1) contratar el buzón antes del primer centro real y nombrar al suplente con acceso; (2) dónde vive el índice (4.4); (3) si se pide un script que dé referencia, vía y fecha a las correcciones (hoy no la tienen); (4) cada cuánto se comprueba el índice; (5) si la casilla de quién pide se exige también al activar un módulo (ADR 0015) y si se guarda en la base con la petición, en vez de solo exigirla; (6) si el recordatorio de la baja dice también que el extracto se pide a ResidApp.

**`[Persona experta]`:** que referencia, vía, fecha y prueba bastan como instrucción documentada (art. 28.3.a); cuánto se conserva la prueba; quién es la persona autorizada (ahora en blanco en el anexo de módulos); si el contrato recoge añadir, quitar, crear y corregir.

**A verificar:** que ninguna otra pantalla de Plataforma cambie un centro sin petición, y que la casilla esté en todos los formularios que lo piden.
