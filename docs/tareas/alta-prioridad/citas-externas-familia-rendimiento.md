# Citas externas de la familia: que la pantalla no dependa de cuántos familiares hay en el sistema

Estado (2026-12-15): **construido.** Orlando aprobó el diseño, incluido el desfase de milisegundos que se explica abajo. No cambia el esquema de la base ni lo que se ve en pantalla.

## El problema

La pantalla «Citas externas» del Portal Familiar dice, de cada cita, si el traslado y el acompañamiento los tiene quien mira, otra persona de la familia (sin decir quién) o nadie. Para saberlo llama cuatro veces por cita a
`fn_citas_externas_encargos_vigentes`, que comprueba además si quien se encargó conserva el acceso (`fn_familiares_con_acceso`).

- **Primera visita tras reiniciar la base:** unos 9 s en Azure dev, casi todo en preparar la consulta.
- **Todas las visitas, si se encarga otra persona:** SQL Server recorre todos los familiares del sistema por cada encargo.

## El cambio

Solo en `SqlFamilyExternalAppointments.SelectSql`, que usan la lista y la ficha de la cita. En la misma llamada a la base:

1. Se apuntan los encargos (identificador y vínculo) de las citas de **este residente y este centro** dentro de la ventana de 90 días, sin filtrar por acción, estado ni visibilidad: sobran, pero no falta ninguno.
2. Por cada vínculo distinto (normalmente, de uno a cinco) se pregunta a **la misma función de hoy** qué encargos suyos siguen vigentes. Se guarda cita, parte y vínculo en una variable de tabla, que solo existe mientras dura la
   llamada.
3. La consulta final es la de hoy, con sus mismos filtros de visibilidad, pero mira esa tabla en lugar de llamar a la función. Sigue devolviendo solo «tú», «otra persona», «ya no cuenta» o «nadie».

La regla de quién conserva el acceso no se copia ni se toca: sigue viviendo solo en las dos funciones.

## Lo medido

Medido antes de construirlo, con la misma consulta. «Hoy» es la consulta anterior. Copia local temporal de la base de pruebas; tiempo de las visitas siguientes a la primera. Lo nuevo, siempre con 23.000 familiares en el sistema.

| Caso | Hoy, con 3.400 familiares | Hoy, con 23.000 | Con el cambio, con 23.000 |
|---|---|---|---|
| Sin citas | 11–13 ms | 2–11 ms | 8–14 ms |
| 6 citas, se encarga quien mira | 18–32 ms | 5–38 ms | 13–28 ms |
| 6 citas, se encarga otra persona | 430–490 ms | 1–1,9 s | 12–29 ms |
| 72 citas (con 23.000, seis personas encargadas) | 67–254 ms | 11–13 s | 55–135 ms |

Primera visita en Azure dev (sin citas próximas, solo lectura): de 8,7–9,4 s a 1,1–1,3 s. Ya desplegado (2026-12-15), 1,9–2,1 s en
cuatro vueltas, y las siguientes visitas, menos de 0,1 s; sin averiguar la diferencia.

Los resultados son idénticos a los de hoy en 574 citas de 370 vínculos, con los cuatro estados, y en 2.432 citas de 150 vínculos con un usuario con los permisos de la aplicación y la seguridad por filas activa. Con la sesión de
una persona de otro centro no sale ninguna cita.

## Protección de datos

`dpo-residapp` (2026-12-15): **admisible con condiciones**; segunda lectura, no dictamen. No cambia qué datos se tratan, quién los ve, qué se conserva ni qué se audita, y no obliga a actualizar `docs/privacidad/`. Encontró dos fallos
en el primer esbozo, ya corregidos arriba y medidos:

- **La pantalla podía fallar entera** si una persona soltaba un encargo y otra lo tomaba a mitad de la lectura: la clave de la tabla incluye ahora el vínculo, y puede haber dos filas sin error.
- **Podía decir «ya no cuenta» a quien acababa de encargarse** desde otra pestaña: ese aviso solo sale si el encargo ya estaba en el paso 1.

Condiciones, cumplidas al construirlo:

- Los errores llegan a la pantalla («No se ha podido cargar…»): sin `TRY/CATCH` que deje la tabla vacía, porque parecería que no se encarga nadie.
- El filtro por cita de la ficha y el orden de la lista siguen en la consulta final.
- Un comentario avisa de que este patrón no se lleva a los correos ni a los avisos sin otra revisión.

**Lo aceptado por Orlando:** quién se encarga se lee unos milisegundos antes que las citas. Si alguien toma o suelta un encargo, o pierde el acceso, en ese instante, la pantalla puede enseñar el estado anterior hasta la
siguiente visita. La visibilidad de la cita no se adelanta, y al pulsar un botón se vuelve a comprobar todo dentro de la transacción, como hoy.

## Descartado

- **Rehacer la función con un script** (separar el encargo del acceso): unos 175 ms en todas las visitas, y 450 ms con 23.000 familiares.
- **Una sola consulta más corta** (`OUTER APPLY`, `TOP`, `EXISTS`, `FORCE ORDER`): hasta 9 s según con qué familia se estrene el plan.

## Pruebas

Las anteriores (`CitasExternasFamiliaTests`, `CitasExternasFamiliaActuaTests`, `AislamientoPortalFamiliarTests`), sin cambios. Nuevas, en `CitasExternasFamiliaEncargosTests` y la última en `ResidentsFlowTests`:

- Varias personas de la familia con encargos en citas distintas: cada una ve «tú» en lo suyo y «otra persona» en el resto.
- Lo que dice la pantalla coincide con la función llamada directamente: vínculo desvinculado, autorización revocada o caducada, cuenta suspendida, cita reprogramada o cancelada, parte confirmada y otro transporte.
- Quien se encargó y perdió el acceso deja de contar para el resto de la familia.
- Cita oculta, centro apagado, residente restringido o suspendido: no sale nada.
- Dos centros con encargos, con el usuario limitado y la seguridad por filas: cada familia ve solo lo suyo.
- Tomar y soltar mientras otra persona mira: ni error ni estado imposible.
- La lectura fallando, también solo en la pregunta por una persona: la pantalla dice que no se ha podido cargar.

## Fuera de este cambio

La ficha y la lista de citas del personal y los botones de la familia usan la misma función: unos 300–340 ms con 23.000 familiares. Se pueden mirar después.
