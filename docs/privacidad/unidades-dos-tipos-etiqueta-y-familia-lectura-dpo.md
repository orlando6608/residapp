# ADR 0020: etiqueta de servicio, citas de la familia, solo consulta y hora de comunicados

> **BORRADOR del agente `dpo-residapp`. NO está validado.** Lo valida una persona (DPO real o abogado) antes de usarlo con datos reales. No soy el delegado de protección de datos designado ni abogado.
>
> Fecha: 2026-12-10. Rama `docs/historias-adr-0020` (con cambios sin commit). Sobre las decisiones de Orlando del 2026-12-09. No repite `unidades-dos-tipos-lectura-dpo.md`, `script-0126-lectura-dpo.md` ni `script-0127-lectura-dpo.md`. No he ejecutado pruebas.
>
> Norma: RGPD, versión consolidada a 2016-05-04 (`normativa-local/rgpd.txt`, comprobada al día hoy). Texto consolidado, no la versión oficial.

## Conclusión

Nada de lo consultado es inadmisible. Lo que más conviene cuidar: que las listas por urgencia no revelen más de lo que ya enseña cada fila y que un fallo de lectura no haga desaparecer la etiqueta sin decirlo. Nada de esto autoriza datos reales.

| Punto | Veredicto |
| --- | --- |
| 1. Etiqueta de servicio en listas | Admisible con condiciones |
| 2. `UnitService` en las citas de la familia | Admisible; una mejora pequeña en la guarda |
| 3. «Asistencia» en solo consulta si llegó a encenderse | Admisible con condiciones |
| 4. 17:30 y 30 minutos para centros y servicios nuevos | Admisible con condiciones |
| 5. Historias de usuario | Sin contradicción de fondo; un criterio que precisar |

## 1. Etiqueta de servicio

**Admisible con condiciones.** La etiqueta no da acceso nuevo: sale de la unidad, que cada fila ya enseña, y va solo en el cuerpo de la página (RGPD art. 5.1.c: «adecuados, pertinentes y limitados a lo necesario»).

Listas «Residentes» (construido): correctas. Un matiz: si falla la lectura de las unidades del ámbito, desaparecen el filtro **y la etiqueta de cada fila**, y el aviso solo nombra el filtro (`EnfermeriaController.cs:1154`, `MedicinaController.cs:1006`, `AdministracionController.cs:161`). El aviso debe nombrar las dos cosas.

> **Corrección de ingeniería (2026-12-10):** solo ocurre cuando todas las personas de la lista son del mismo servicio. Si la lectura falla, la lista toma los servicios de las personas que muestra (`ResidentListViewModel.From` y `AdministrativeResidentListViewModel.From`), así que con personas de los dos siguen saliendo el filtro y las etiquetas.

> **Cómo se construyó (2026-12-10, nota de ingeniería):** condiciones 1, 2, 4 y 5 tal cual. La 3 se resolvió de otra forma (**decidido por Orlando el 2026-12-10**): con las unidades del ámbito sin leer, cada fila dice su servicio (un dato que sí se ha leído), en vez de decir que no se ha podido comprobar; en un centro de un solo servicio no se etiqueta. El matiz de «Residentes» queda corregido igual: la etiqueta ya no desaparece, así que el aviso sigue nombrando solo el filtro. Hay prueba funcional con la lectura fallando.

Listas por urgencia, condiciones:

1. **El servicio es el de la unidad que muestra la fila** (`ea.unidad_id`, ya unida en `SqlChangeInboxDirectory.cs:34`), no el de la unidad actual de la persona. En un episodio abierto coinciden, porque el traslado lo mueve (`SqlResidentTransferRepository.cs:134-136`). En uno cerrado (puede salir en «Indicaciones»), el actual diría a quien solo tiene la unidad de origen dónde está ahora la persona.
2. Junto al nombre de la unidad, con texto, y solo si el ámbito tiene unidades de los dos servicios.
3. Si no se puede saber si el ámbito tiene los dos, la lista **no se bloquea**: dice que no se ha podido comprobar el servicio. Nunca se supone «Residencia». Con prueba funcional de esa lectura fallando.
4. Sin filtro, sin reordenar ni separar; nunca en dirección, título de pestaña, correo, cookie ni auditoría (ADR 0017, punto 9).
5. Solo las listas nombradas. Ni Auxiliar ni Dirección.

## 2. Citas de la familia

**Admisible.** Confirmado en el código:

- La guarda: `tests/UnitTests/ExternalAppointmentFamilyViewTests.cs:29-38`. El modelo: `src/ResidApp.Application/Ports/IExternalAppointmentFamily.cs:111-112`.
- Solo viaja un valor de lista cerrada, sin nombre ni código de unidad; el modelo de cada cita no cambia.
- Se lee después de comprobar el acceso y la visibilidad (`SqlFamilyExternalAppointments.cs:52-69`), del único intervalo abierto, y no se guarda.
- Solo se usa en el texto de la página (`CitasFuera.cshtml:21`); el título sigue siendo neutro (línea 8).
- Dice el servicio actual, no el historial. Sin unidad, «fuera del centro».

La finalidad es entender la propia pantalla (art. 5.1.c).

**Cambio recomendado:** la guarda fija los nombres de las propiedades, pero no el tipo de `UnitService`. Añadir la comprobación de que es `CenterServiceType?`, como ya se hace con `Appointments` (línea 37), para que no pueda pasar a ser un texto (por ejemplo, el nombre de la unidad) sin tocar la prueba. El comentario de la línea 35 puede decir que el agente lo ve admisible, pero la validación de una persona experta **sigue pendiente**.

Para la información del centro a residentes y representantes (arts. 12 y 13): la familia autorizada ve en el portal si la persona está en la residencia o en el centro de día.

## 3. «Asistencia» en solo consulta

**Admisible con condiciones.** No deja nada oculto: toda escritura exige la asistencia encendida (`SqlAttendanceRepository.cs:221, 291, 474, 514`) y la primera fila del interruptor no puede ser un apagado (`0127`, `TR_asc_reglas`, línea 249). Así, «llegó a encenderse» incluye siempre todo lo anotado (art. 15, acceso). No hay perfiles ni datos nuevos.

Condiciones:

1. La frase «en el peor caso se abre una consulta vacía» **no es exacta**: la lista de un día parte de quién estuvo en una unidad de día, no de lo anotado (`SqlAttendanceRepository.cs:169-193`). En una fecha pasada puede listar personas «Sin anotar» sin que se anotara nunca nada. No es un acceso nuevo; corregir la frase del ADR.
2. Ajustar el texto de Plataforma «mientras haya algo anotado» (`_ServiciosYUnidadesCentro.cshtml:50`).
3. En solo consulta no se puede rectificar (art. 16): la vía manual de la decisión 10 debe cubrir expresamente el centro que dio de baja el servicio. **Resuelto el 2026-12-21:** corrige la Administración del centro en «Corregir asistencia» (`correccion-asistencia-baja-suspension-lectura-dpo.md`).

## 4. Hora de partida 17:30

**Admisible con condiciones.** La hora de partida no es un dato personal; afecta a cuándo ve la familia un comunicado y al margen para corregirlo (art. 5.1.d, exactitud).

1. El `0128` solo cambia el procedimiento (`CREATE OR ALTER`, partiendo del cuerpo del `0127` sin tocar comprobaciones, `EXECUTE AS` ni permisos) y la constante. **Sin `UPDATE` de filas** ni recálculo de `publicacion_programada_en`.
2. Margen de 30 minutos sin reducir.
3. Prueba: un centro existente conserva 18:00 y un comunicado ya guardado conserva su hora.
4. Actualizar Manual y guías que dicen 18:00, aclarando que los centros anteriores la conservan. «Ver el horario sugerido» propondrá 17:30 también a ellos (no se guarda solo).

Fuera de protección de datos: en un centro que cierre a las 19:00, las 17:30 saldrían antes de que la persona se vaya (respuesta 6.1 de CJ). El centro debe poder cambiarla, como hoy.

## 5. Historias de usuario

`docs/historias-usuarios/centros-con-dos-servicios.md` no contradice mis condiciones. Precisar un criterio de la historia 9: «cada fila dice el servicio de la persona» debería decir, en las listas por urgencia, «el servicio de la unidad que muestra la fila» (condición 1.1).

## A verificar o decidir

- **Decidido** (Orlando, 2026-12-10): se adopta la condición 1.1 (servicio de la unidad de la fila).
- **[Persona experta]** Puntos 2 y 3, y la vía manual de acceso y rectificación.
- **Resuelto:** margen de partida del Centro de Día. CJ lo fijó en 1 hora el 2026-12-19 (`confirmaciones-rapidas-cj`, 3.4) y Orlando decidió construirlo el 2026-12-20: script `0140`, con las mismas condiciones del apartado 4 y el 60 en lugar del 30 (lectura de `dpo-residapp` del 2026-12-20: amplía el tiempo de corrección, sin riesgo nuevo).
- **Sin comprobar:** el cuerpo completo de `fijar_horario_inicial_centro` y sus pruebas; las pruebas citadas no se han ejecutado; las demás pantallas del portal y la política del portal frente al punto 2; la consulta de ausencias y seguimiento en solo consulta.
