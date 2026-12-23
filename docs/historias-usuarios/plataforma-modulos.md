# Historias de usuario — Plataforma y módulos opcionales por centro

Las historias 6 (2026-12-10) y 7 (2026-12-22) no son de módulos: son del panel de Plataforma.

Plataforma es el perfil del proveedor (ResidApp): provisiona los centros y, desde el ADR 0015, **enciende y apaga los módulos opcionales de cada centro**, solo a petición del centro. Un módulo es una función que no tienen todos los centros; hoy solo existe **Dictado por voz** (`DICTADO_VOZ`). Todo lo demás es base. Estas historias cubren Plataforma y lo que ven los demás perfiles; el procedimiento de operación está en `docs/privacidad/procedimiento-corte-global-dictado.md` y la ficha de privacidad en `docs/privacidad/ficha-modulo-dictado-voz.md`.

## Cómo leer estas historias

Cada historia sigue el formato "Como [perfil], quiero..., para...", e incluye criterios de aceptación verificables en lenguaje llano.

**Criterio de aceptación común a toda historia que muestra datos (fallos de lectura):** si un dato no se ha podido leer, la pantalla no lo muestra como si no existiera (ni lista vacía, ni cero, ni «No hay…», ni un bloque que desaparece): dice «No se ha podido cargar… Vuelve a intentarlo.» y no ofrece acciones que escriban o sustituyan ese dato. La regla completa y sus excepciones están en `CLAUDE.md`, apartado «Fallos de lectura»; cada historia la cumple aunque no la repita.

## Historias de usuario

### 1. Activar o renovar un módulo en un centro

**Como** Plataforma, **quiero** activar un módulo en un centro, o renovarlo, a petición suya y con el respaldo del contrato, **para** que el centro lo use solo durante el periodo contratado y quede prueba de que lo pidió.

Criterios de aceptación:
- Solo Plataforma activa un módulo; la Administración o la Dirección del centro no tienen ningún botón para hacerlo.
- Solo se puede activar en un centro activo. Hay que indicar la vigencia («desde» y «hasta», este último día incluido, con el día de Madrid), la referencia y la versión del anexo del contrato, y marcar una a una las condiciones de la ficha de privacidad; si falta alguna, no se activa.
- Hay que indicar cuándo recibió Plataforma la petición del centro (no puede ser de hace más de un año) y por qué canal. La referencia de la petición no se escribe: la asigna ResidApp al guardar (el código del módulo y el número del cambio, por ejemplo `DICTADO_VOZ-0003`) y se muestra en el aviso de confirmación para anotarla en la respuesta al centro.
- Una renovación empieza hoy o antes, nunca en el futuro, y no puede nacer ya vencida.
- Cada cambio se guarda como una fila nueva de un historial al que solo se añade: no se editan ni se borran, ni se corrigen fechas. El centro ve el cambio en su auditoría, con el nombre del módulo y sin datos de residentes.
- Activar un módulo no concede permisos a ningún perfil: quién puede usarlo dentro del centro lo sigue decidiendo su Administración.
- La aplicación no envía aviso al centro: Plataforma avisa por escrito a la persona autorizada que figure en el anexo.

Códigos de origen: `PLA-09`, ADR 0015.

### 2. Apagar un módulo en un centro

**Como** Plataforma, **quiero** apagar un módulo en un centro cuando el centro me lo pide, **para** dejar de tratar datos en ese centro en cuanto lo instruye y poder probar cuándo se pidió y cuándo se ejecutó.

Criterios de aceptación:
- Se apaga a petición del centro y en el plazo que fije el anexo; el centro no lo apaga por sí solo.
- Se puede apagar siempre, también en un centro inactivo.
- Hay que elegir un motivo de una lista cerrada e indicar cuándo llegó la petición, por qué canal; la referencia la asigna ResidApp.
- El apagado tiene efecto inmediato en el servidor: desde ese momento, el módulo no está disponible en ese centro, también para lo que estaba abierto en una pantalla.
- Si otra persona de Plataforma cambió el módulo mientras tanto, la aplicación lo dice y pide recargar, sin duplicar el cambio.
- Apagar nunca quita funciones base ni borra lo ya registrado.

Códigos de origen: `PLA-10`, ADR 0015.

### 3. Vigilar los vencimientos y consultar el historial de un módulo

**Como** Plataforma, **quiero** ver qué módulos vencen pronto y el historial de cada módulo en cada centro, **para** renovarlos a tiempo y poder atender cualquier consulta sobre quién cambió qué y cuándo.

Criterios de aceptación:
- La lista de centros muestra un panel «Módulos que vencen» con los vencimientos próximos.
- El historial de un módulo en un centro muestra cada cambio (activación, renovación, baja) con sus fechas, el anexo, el canal y la referencia. No contiene datos de residentes ni texto libre.
- Un módulo que nunca se ha activado no tiene historial.

Códigos de origen: ADR 0015, Guía `PLA-09`.

### 4. Que un módulo vencido o apagado deje de aparecer solo

**Como** profesional de un centro (por ejemplo, Auxiliar), **quiero** ver una función de módulo solo si mi centro la tiene activa y vigente, **para** no usar algo que el centro no ha contratado o que ya no puede tratar.

Criterios de aceptación:
- Con el dictado activo y vigente, el bloque «Dictar el cambio» aparece al registrar un cambio (si el dispositivo tiene micrófono). En otro caso, no aparece.
- Al vencer la vigencia, el módulo deja de estar disponible en ese centro **sin que nadie lo apague** y sin tarea programada: se calcula al consultar, con el día de Madrid.
- Para el dictado, «apagado o vencido» equivale a «no disponible», no a «solo lectura»: ResidApp no guarda el audio ni el texto dictado, así que no queda nada propio que consultar. Si se intenta usar por una dirección directa, el servidor responde como si no existiera.
- Lo que la persona confirmó y guardó en el registro sigue ahí, como cualquier otro registro.
- Un módulo apagado o vencido nunca quita funciones base.

Códigos de origen: ADR 0015, ADR 0009, ADR 0011.

### 5. Poder cortar el dictado en todos los centros a la vez

**Como** Plataforma (quien administra el servidor), **quiero** poder cortar el dictado en todos los centros a la vez si el proveedor de IA da problemas, **para** contener un incidente sin esperar a apagar centro por centro.

Criterios de aceptación:
- Quitar el ajuste `IA__Mistral__ApiKey` de la Web App deja el dictado no disponible en todos los centros, aunque el módulo de un centro figure activo; el servidor no llama al proveedor.
- Mientras la clave falte, la pantalla de módulos de Plataforma avisa de que el módulo no funciona en ningún centro.
- El corte, sus pasos, el plazo y cómo se vuelve a poner están en un procedimiento escrito; no se vuelve a encender sin comprobar que desapareció el motivo.

Códigos de origen: ADR 0015 (punto 6), `procedimiento-corte-global-dictado.md`.

### 6. Ver lo que requiere atención y las cifras del servicio

**Como** Plataforma, **quiero** que «Centros» me diga lo que solo yo puedo resolver y ver en una pantalla las cifras de los centros, **para** que ningún centro se quede sin poder trabajar sin que nadie se entere.

Criterios de aceptación:
- «Requiere atención», arriba en «Centros», solo mira centros activos y va en este orden: invitaciones caducadas que Plataforma puede volver a crear (de Administración con cuenta en un solo centro, por centro; y de cuentas de varios centros), solo de quien todavía no puede entrar; centros en los que ninguna cuenta de Administración puede entrar (sin contraseña, sin el código del móvil o suspendida); en centros con varios servicios, cada servicio sin ninguna unidad activa; y unidades activas que ninguna Administración tiene asignadas. Cada línea enlaza a la pantalla donde se resuelve; si las Administraciones de un centro trabajan además en otro, lleva también a «Cuentas de varios centros».
- «No hay nada pendiente» solo sale si se ha podido leer todo y no vence ningún módulo.
- El «Panel de servicio», con su tarjeta en «Inicio», muestra los centros (en tres grupos: solo Residencia, solo Centro de Día, Residencia y Centro de Día), los activos, las unidades activas por tipo, las cuentas de personal, las de varios centros, las invitaciones sin usar, las cuentas bloqueadas ahora y las cuentas con passkey (estas, también por centro, en la columna «Con passkey»); una fila por centro, en orden de nombre; y un gráfico de cuentas por centro, con su tabla por perfil en pantallas anchas.
- Las cifras de cuentas son solo de personal (sin Familia ni Plataforma) y no se desglosan por servicio. No salen nombres de personas, residentes ni ocupación.
- «Cuentas bloqueadas ahora» es solo un número (incluye las suspendidas): el bloqueo (15 minutos tras 5 intentos fallidos) se levanta solo y no entra en «Requiere atención».
- «Accesos» cuenta las entradas correctas y los intentos fallidos de todas las cuentas, también familias y Plataforma, por días de la península: 7 días día a día (al abrir) o 30 días por semanas de lunes a domingo. El bloqueo no cuenta como intento. No enseña cuenta, centro, dirección IP ni hora.
- Un bloque que no se puede leer lo dice en su sitio («Sin cargar» en su columna) y los demás se ven; nunca se pinta como cero.
- Se calcula al abrirlo y no guarda ninguna cifra. Solo lo ve Plataforma: a cualquier otro perfil se le dice que no, sin cifras ni nombres de centros.
- Al imprimir sale con la fecha y «Datos agregados, no reidentificar». No se usa con datos reales hasta decidir la cifra mínima y el plazo del registro de accesos.

Códigos de origen: (sin código del PRD; `docs\producto\Especificación de dashboards de ResidApp.md`), ADR 0006, ADR 0020.

### 7. Saber si las tareas automáticas y la base funcionan

**Como** Plataforma, **quiero** ver en una pestaña si las tareas automáticas de la aplicación dan sus vueltas, si la base responde y qué falta en la configuración, **para** enterarme de un fallo antes que los centros, sobre todo cuando se pierden recordatorios sin ningún error a la vista.

Criterios de aceptación:
- «Operación técnica» es la segunda pestaña del «Panel de servicio», junto a «Servicio». Solo la ve Plataforma: a cualquier otro perfil se le dice que no, sin ningún estado ni cifra.
- «Tareas en segundo plano» enseña las nueve tareas en orden fijo, con su estado (correcta, error, apagada por configuración o sin identidad propia), la última vuelta, la última correcta, la duración y el tipo de error, nunca el mensaje. Una tarea que no se ejecuta en ese entorno lo dice («No se ejecuta en este entorno»), y una que aún no ha dado ninguna vuelta, también («Sin ninguna vuelta todavía»).
- «Salud» dice si la base responde y en cuántos milisegundos, si el correo está encendido y tiene su cadena de conexión y si está la clave global del dictado. Solo mira la configuración: no enseña ningún valor ni llama a ningún proveedor.
- «Recomendaciones» aplica las reglas R1 a R6 en orden fijo, cada una con un texto fijo que dice qué hacer y, si procede, un enlace a «Centros» o al panel de Azure. Sin hallazgos dice «Ninguna: todo lo que se comprueba aquí está en orden.», y solo si se ha podido leer todo.
- Si no se puede leer el latido de las tareas, la base o los módulos de los centros, lo dice en su sitio, no da por cumplidas las reglas que dependen de ese dato y los demás bloques se ven. Si no se puede leer nada, solo dice que no se ha podido cargar.
- «Versión y enlace» enseña la versión desplegada, la hora de arranque de la aplicación y el enlace al panel de Azure, que solo sale si es una dirección https del portal de Azure; sin el ajuste, dice que falta.
- El latido guarda una fila por tarea, sobrescrita en cada vuelta, sin centro, persona ni mensaje. Si no se puede anotar, la tarea sigue funcionando.

Códigos de origen: (sin código del PRD; `docs\producto\Especificación de dashboards de ResidApp.md`, «Operación técnica»), ADR 0006, ADR 0008.

## Tabla resumen de trazabilidad

| Historia | Códigos de origen |
| --- | --- |
| 1. Activar o renovar un módulo | `PLA-09`, ADR 0015 |
| 2. Apagar un módulo | `PLA-10`, ADR 0015 |
| 3. Vencimientos e historial | ADR 0015, `PLA-09` |
| 4. Un módulo vencido o apagado deja de aparecer | ADR 0015, ADR 0009, ADR 0011 |
| 5. Corte global del dictado | ADR 0015, `procedimiento-corte-global-dictado.md` |
| 6. Requiere atención y cifras del servicio | (sin código del PRD; especificación de dashboards), ADR 0006, ADR 0020 |
| 7. Tareas automáticas y base (Operación técnica) | (sin código del PRD; especificación de dashboards), ADR 0006, ADR 0008 |

## Nota de procedencia

Escritas el 2026-11-17 a partir del ADR 0015 y de lo construido en los PR #305 a #309 (script `0098`). Cubren el hueco que señaló `qa-revisor-residapp`: hasta hoy los módulos tenían ADR y guía, pero ninguna historia de usuario de la que partir para las pruebas.
