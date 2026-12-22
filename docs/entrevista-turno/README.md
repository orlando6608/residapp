# Entrevista «Cuéntanos cómo es tu turno»

Un formulario para que una persona colaboradora de planta (que ha trabajado de auxiliar y de enfermería en residencias y no conoce ResidApp) cuente cómo es su turno: qué ayuda, qué estorba y qué no tiene que ver con ningún programa. Sirve para descubrir hipótesis de producto, no para validar la aplicación. El guion completo y las decisiones están fuera del repositorio (`privado-local/entrevista-turno/`), porque el repositorio es público.

La lectura de privacidad es [`docs/privacidad/entrevista-turno-lectura-dpo.md`](../privacidad/entrevista-turno-lectura-dpo.md). Manda su apartado final, «Decidido por Orlando». **El texto de información lo validó Orlando el 2026-12-14, sin persona experta y como riesgo asumido** (punto 11 de ese apartado). Si cambia, se sube `data-aviso` en la página y Orlando lo vuelve a validar; si solo cambian las preguntas, se sube `data-version`.

## Reglas que no se saltan

- **Sin IA.** Las respuestas no pasan por Claude, ChatGPT ni ninguna otra herramienta de IA (decisión de Orlando del 2026-12-14: su cuenta es personal, sin contrato de tratamiento de datos). Orlando las lee y prepara las fichas a mano. Ninguna sesión de IA ejecuta `tools/entrevista-turno.ps1`, abre la carpeta de respuestas o la del servidor, ni recibe citas. Solo recibe las conclusiones generalizadas que escriba Orlando.
- **Nada de la persona en el repositorio.** Ni respuestas, ni citas, ni su nombre o iniciales, ni el centro, tampoco en commits, PR, pruebas o trazas. El nombre público es «entrevista-turno».
- **Quién lee.** Orlando y CJ, juntos, desde la copia de Orlando (en persona o compartiendo pantalla). No se hacen otras copias.

## Cómo funciona

| Pieza | Dónde |
| --- | --- |
| Página | `docs/entrevista-turno/turno.html`, publicada en `/entrevista-turno/turno.html` (`ResidApp.Web.csproj`). No la enlaza ninguna otra página. |
| Clave de la persona | `EntrevistaTurno:Clave`. Se pide en `/AccesoEntrevista` (cookie de sesión, solo para su formulario). `EntrevistaTurnoAccess`. |
| Clave de Orlando | `EntrevistaTurno:ClaveOrlando`. Solo lee y borra por la API (`api/lectura`), con la cabecera `X-Clave-Orlando`. No abre el formulario. |
| API | `EntrevistaTurnoController` (`/entrevista-turno/api/`). La persona: `GET estado`, `PUT aceptar`, `PUT respuestas`, `PUT listo` y `DELETE respuestas` (retirarse). Orlando: `GET lectura` (lee) y `DELETE lectura` (borra). Ninguna escritura es un POST: un formulario de otra web no puede enviarlas. |
| Datos | `EntrevistaTurnoStore`: `turno.json` (aceptación, «Listo», último cambio y lo escrito), `turno.anterior.json` (la versión previa) y `registro.json` (solo anotaciones sin contenido: aceptación, retirada, borrado; si un día no se puede leer, se aparta como `registro.ilegible-<fecha>.json` y se empieza otro). Carpeta `EntrevistaTurno:Carpeta`; por defecto `/home/data/entrevista-turno` en App Service. Sin base de datos. |

- **Sin clave configurada no entra nadie**, tampoco en local. `appsettings.json` no lleva ninguna clave.
- **No se guarda nada antes de aceptar** el texto de información. Se anota la versión aceptada (`data-aviso` de la página) y la fecha del servidor. Si cambia el texto, hay que volver a aceptarlo.
- **Borrador:** mientras la persona no pulsa «Listo para Orlando», la API de Orlando no devuelve lo escrito, solo la aceptación y la fecha del último cambio. Lo que añada después de «Listo» sí lo ve.
- **Retirada:** el botón «Retirarme y borrar lo que he escrito» borra `turno.json`, `turno.anterior.json` y el temporal, y deja la anotación en `registro.json`. Retirarse y `-Accion Borrar` funcionan aunque el documento no se pueda leer.
- **Los plazos no se aplican solos:** «se borra a los 30 días» o «a los 3 meses» lo hace Orlando con el script. No hay limpieza automática.
- Lo escrito **no se guarda en el navegador**: si no hay conexión, la página avisa y reintenta, y pide confirmación antes de cerrar con cambios sin guardar.
- `Cache-Control: no-store` y `X-Robots-Tag: noindex` en todo `/entrevista-turno`. La página no carga nada de otras webs (ni siquiera fuentes).
- **Producción:** no se publica allí, igual que `/pendientes-cj` (ADR 0014). Si el paquete no lleva la carpeta `entrevista-turno`, la aplicación arranca igual.
- Sin correos ni avisos: la persona avisa a Orlando por su canal.

## Configurar y revocar (Orlando, en la Web App de dev)

1. Crea dos claves largas y distintas, por ejemplo con `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(18))` en PowerShell.
2. En Azure, Web App de dev → Configuración → Variables de entorno: `EntrevistaTurno__Clave` (la de la persona) y `EntrevistaTurno__ClaveOrlando` (la tuya). Guarda tu clave en `~\.residapp\clave-entrevista-orlando.txt` (lo explica la ayuda del script). Al guardarlas, la app se reinicia, pero durante un minuto o dos puede seguir respondiendo la versión anterior, sin las claves: si la clave falla justo después, espera y vuelve a probar antes de buscar otro fallo.
3. Envía a la persona el enlace (`https://dev.residapp.es/entrevista-turno/turno.html`) y la clave **en mensajes separados**.
4. **Revocar:** borra las dos variables (o cámbialas). Sin ellas, nadie entra.

## Leer las respuestas (Orlando)

`.\tools\entrevista-turno.ps1` baja el documento a `privado-local\entrevista-turno\respuestas\`, solo si ya está marcado «Listo». Si sigue siendo un borrador, dice la fecha del último cambio. La copia lleva la fecha y la hora en el nombre.

## Plazos y borrado

| Qué | Plazo |
| --- | --- |
| Borrador sin marcar «Listo» | Se borra a los **30 días sin cambios** (`-Accion Borrar`). El script te dice la fecha del último cambio. |
| Lo escrito, en el servidor y en tu copia | Como máximo **3 meses** desde el primer «Listo». El script te dice la fecha límite. Después, en los **7 días siguientes**: `.\tools\entrevista-turno.ps1 -Accion Borrar` y borra tus copias. |
| Conclusiones generalizadas | Pueden quedar, solo si de verdad no señalan a la persona ni a su centro. |
| `registro.json` (sin contenido) | Pendiente de una persona experta (LOPDGDD art. 32, bloqueo). |

**Copias que hay que borrar al cerrar** (detalle en la lectura de privacidad, apartado 3):

- [ ] Servidor: `-Accion Borrar`.
- [ ] Copias de Azure de `/home`, si las hay en dev. Está pendiente de comprobar si existen.
- [ ] Tu copia: `privado-local\entrevista-turno\respuestas\`, `fichas\`, notas de la llamada y copias sueltas (Descargas, papelera, copias de seguridad, nube).
- [ ] Las dos claves (revocar) y el mensaje con la clave.
- [ ] Anota la fecha del borrado y qué copias comprobaste, sin contenido.

## Si se cuela un dato que identifica a alguien

1. Lo ves al leer. No lo copies a ninguna parte.
2. En tu copia y en las fichas, sustitúyelo por «[quitado]».
3. Pide a la persona que lo borre en su formulario y que después haga cualquier otro cambio, por ejemplo añadir y quitar un espacio. Así el segundo guardado sustituye también la copia anterior del servidor. Comprueba con el script que ya no está. Si no puede hacerlo, borra todo con `-Accion Borrar` y vuelve a empezar.
4. Explícale qué se ha quitado y por qué. No contactes con su centro. Si es un dato de salud de un residente, decide la persona si avisa a su centro.

## Pruebas

`tests/FunctionalTests/EntrevistaTurnoTests.cs`, solo con texto inventado:

- sin clave no se entra;
- la clave de la persona no abre `/pendientes-cj` y la de CJ no abre la entrevista;
- no se guarda nada sin aceptar;
- Orlando no recibe lo escrito antes de «Listo» y sí después;
- la retirada borra lo escrito;
- se aplican los límites de tamaño y tipo.
