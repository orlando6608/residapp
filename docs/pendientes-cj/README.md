# Pendientes de CJ

Documentos que CJ tiene que completar: valores clínicos y decisiones de producto que ingeniería no puede
inventar. Cuando CJ los completa, ingeniería revisa las respuestas y las incorpora a la aplicación.

## Las secciones (dos para CJ y una para Orlando)

La web (`/pendientes-cj/index.html`) tiene dos secciones para CJ y una de trabajo para Orlando, cada una con su página:

| Sección | Página | Qué hay |
| --- | --- | --- |
| **Preguntas** | `preguntas.html` | Documentos con decisiones y valores que CJ tiene que responder, o ya respondidos pero todavía no implementados del todo |
| **Pruebas** | `pruebas.html` | Guías paso a paso para probar la aplicación (hoy, las 9 guías `pruebas-N-….html`), con el glosario y lo que todavía no se prueba |
| **Para Orlando** | `orlando.html` | Documentos de trabajo para Orlando, **no para CJ** (explicaciones en lenguaje llano y decisiones de dominio, correo, landing y privacidad), en `orlando/`. Se publican con la misma clave y la misma regla de la carpeta. Sus formularios siguen con **el script de antes** (descargan el `.respuestas.json`, que se guarda en `orlando/`, lo cargan solos del repositorio una vez publicado y avisan si es de otra versión); solo cambian la clave del navegador, la marca «Hecho» de las casillas y el aviso al guardar. Los `.md` que se dejaran en esa carpeta viven en el repositorio pero no se publican |

**Regla de cierre (sin archivo):** cuando CJ ha contestado **y** lo que pedía ya está implementado, la pregunta se **quita** del documento (y, si no queda ninguna, el documento entero). Ya no hay sección Archivo ni carpeta `archivados/`: se retiraron el 2026-11-11 porque el repositorio es público y llevaban las respuestas de CJ. Lo que quede sin hacer se pregunta en otro documento. Lo anterior queda en el historial de git. Las respuestas de CJ no se tocan: siguen en el servidor.

**Retirado el 2026-11-27: `portal-familiar-confirmaciones-cj`** (28 preguntas, contestadas el 2026-10-25 y ya construidas; la última, el código por correo, encendido en Azure dev ese día). Los documentos y scripts que lo citan no se reescriben: para verlo, `git show ad8c1dd:docs/pendientes-cj/portal-familiar-confirmaciones-cj.html`; las respuestas siguen en el servidor.

**Citas a `archivados/…` en otros documentos.** Los ADR, `docs/tareas/`, `docs/privacidad/` y `tools/PruebaDictado/README.md` siguen citando rutas `docs/pendientes-cj/archivados/<documento>.html` o `.respuestas.json`: son citas históricas (qué se preguntó a CJ y cuándo) y esos ficheros ya no existen. Para ver uno, tal como estaba al retirarlos: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>.html` (o `.respuestas.json`), o el zip privado de Orlando. Los valores que decidió CJ ya están recogidos en `docs/flujos-clinicos/` y en el código (por ejemplo, los rangos de las constantes en `src/ResidApp.Domain/Enfermeria/VitalSignReferenceRanges.cs`); no se reescriben esas citas para no tocar texto ya cerrado. Desde el 2026-11-13, cada fichero que las cita lleva bajo su título una pista que remite aquí, y los enlaces Markdown que ya no llevaban a ningún sitio se convirtieron en texto.

## La clave

Toda la carpeta `/pendientes-cj` (índice, secciones, documentos y respuestas) está detrás de una clave: sin ella, las páginas
redirigen a `/AccesoCj` y los `.json` y la API de respuestas dan 401. Se pide una vez por sesión del navegador (cookie de sesión). La clave es
`PendientesCj:Clave` en `src/ResidApp.Web/appsettings.json` (hoy `CJ123`); se puede sobrescribir con la variable de entorno
`PendientesCj__Clave` en la Web App. Sin clave configurada, no entra nadie. «Salir» está al final del índice (`/AccesoCj/Salir`).

**Límite:** es un freno para la fase de desarrollo, no autenticación real. El repositorio de GitHub es público, así que la clave también lo es. Las respuestas de CJ **no** están en el repositorio (viven en el servidor), pero quien tenga la clave puede leerlas y escribirlas. Antes de usar la aplicación con
datos reales hará falta autenticación de verdad (ver el ADR 0007 de proveedor de identidad). Este sistema es solo de desarrollo: el entorno de producción no llevará `/pendientes-cj` (ADR 0014).

**No es la clave de la aplicación.** Desde el 2026-10-24 en la aplicación se entra como en un centro real, también en Azure dev: cada
cuenta de prueba de CJ (`database/seed/centros_prueba.sql`) la dio de alta Orlando el 2026-11-03, con una contraseña única y una clave del
código del móvil únicas para todo el personal (excepción solo de Azure dev, con datos ficticios, que nunca se aplica a un centro real, y sin escribirlas en el repositorio; ADR 0007). `pruebas.html` («Tus cuentas») se lo explica a CJ. Al cambiar las cuentas y los
residentes de las guías no se subió su `data-version`: los pasos y lo que se comprueba son los mismos, así que sus respuestas siguen valiendo.

## Cómo responderlos (CJ)

1. Abre la web de ResidApp, pulsa «Documentos de CJ» en el pie de página (o entra en `/pendientes-cj/index.html`), escribe la clave y abre
   una sección y el documento.
2. Responde en la propia página: pulsa una opción o escribe tu respuesta, y añade un comentario si quieres (sin datos personales reales).
3. **No hay que guardar ni enviar nada.** Unos segundos después de cada cambio, la página guarda tus respuestas en el servidor y lo dice abajo («Guardado en el servidor» con la hora). Si no hay conexión, avisa y lo reintenta; lo marcado se conserva también en ese navegador.
4. Para seguir en otro ordenador, abre el documento: recupera lo último que se guardó.

Ingeniería recibe un aviso por correo cuando CJ deja de responder un rato (ver «Aviso a Orlando»). Debajo de una respuesta puede aparecer una **nota de ingeniería**; si no hay, es que no hace falta más comentario. Cuando se despliegan notas nuevas, CJ recibe un correo (ver «Aviso a CJ»).

Los `.html` y los `.notas.json` de esta carpeta se publican con la aplicación en `/pendientes-cj/` (`ResidApp.Web.csproj` los incluye desde aquí, sin copiarlos), así que llegan a la web con el siguiente despliegue.

## Dónde están las respuestas (ingeniería)

- **En el servidor, no en el repositorio.** Un fichero JSON por documento, `<documento>.respuestas.json`, que cada guardado **sustituye** (sin historial; se conserva solo `<documento>.respuestas.anterior.json`, la versión de antes). Carpeta: `PendientesCj:CarpetaRespuestas`; por defecto `/home/data/pendientes-cj` en Linux (App Service conserva `/home` entre despliegues) y la carpeta de datos locales del usuario en Windows. Código: `RespuestasCjStore`, `RespuestasCjController` (API `/pendientes-cj/api/respuestas/<documento>`, detrás de la misma clave).
- **Bajarlas para analizarlas:** `.\tools\respuestas-cj.ps1` (PowerShell; pide la clave de CJ o la lee de `RESIDAPP_CLAVE_CJ`) deja un `<documento>.respuestas.json` por documento respondido en `respuestas-cj-local\` (carpeta **ignorada por git**). Es lo que se lee en la sesión de análisis, y sirve de **copia de seguridad**: no hay historial, así que conviene ejecutarlo antes de cada análisis y antes de un despliegue que toque esto. `-Url` apunta a otro servidor (por defecto `https://dev.residapp.es`).
- **Subir respuestas antiguas:** `.\tools\respuestas-cj.ps1 -Accion Subir` manda los `.respuestas.json` de `respuestas-cj-local\` al servidor; no pisa lo que ya haya (salvo `-Forzar`). Hizo falta una vez, al retirar los `.respuestas.json` del repositorio.
- **Nunca commitees las respuestas de CJ** ni las pegues en documentos o PR: el repositorio es público.

## Aviso a Orlando

Cuando CJ guarda algo, la app lo anota; cuando lleva `PendientesCj:SilencioAvisoMinutos` (10 por defecto) sin cambiar nada, manda **un solo correo** con los documentos cambiados y «N de M completadas» (nunca las respuestas). Usa el correo de la aplicación (ACS, ADR 0012) y la tarea `AvisoRespuestasCjWorker` (la Web App debe estar «Siempre activo»). Se configura en la Web App (no en el repositorio, que es público): `PendientesCj__AvisarA` (la dirección de Orlando; sin ella no avisa), y `Correo__Activo`, `Correo__CadenaConexion`, `Correo__UrlBase` y `Correo__DireccionesPermitidas__0` (debe incluir esa dirección; es una lista) como el resto de avisos. Un fallo del envío se registra en el log y se reintenta tras otro silencio.

## Aviso a CJ

Cuando se despliega **un documento nuevo con preguntas** (un `.html` de la raíz con `data-doc`; no cuentan el índice, las secciones, las páginas de flujo ni `orlando/`) o una nota nueva o cambiada (`<documento>.notas.json`), la app manda **un solo correo a CJ** (`AvisoNotasCjWorker`, `AvisoNotasCj`) con el título y el enlace de cada documento afectado; nunca el texto de las notas ni sus respuestas. Compara la huella del texto de cada nota con la última avisada (`avisos-notas.json`, en la carpeta de las respuestas: solo huellas, ni la dirección ni el texto); retirar una nota no avisa, aunque el documento conserve otras, y un fichero de notas que no se puede leer en ese momento no hace olvidar lo ya avisado. Los documentos nuevos se detectan con una marca por documento en ese mismo estado (`<documento>/#documento`): si el correo avisa de un documento nuevo, el asunto lo dice («Hay 1 documento nuevo con preguntas para ti») y, si a la vez hay notas, es un solo correo («Novedades en tus documentos»). Un estado anterior a esta marca da por conocidos, sin correo, los documentos que ya había (la primera vuelta tras desplegarlo aprende); **por eso este cambio debe desplegarse antes que el documento nuevo que se quiera avisar**. Retirar un documento al implementarlo no avisa; volver a publicarlo después sí. Si el envío falla, reintenta pasados 10 minutos.

- Se configura en la Web App con `PendientesCj__AvisarACj` (la dirección de CJ; sin ella no avisa) y esa dirección debe estar también en `Correo__DireccionesPermitidas__N`. **No pongas su dirección sin que CJ haya aceptado por escrito** (un mensaje basta), y retírala cuando acabe su colaboración. Mejor una dirección personal o de proyecto que la del hospital (lectura del DPO: `docs/privacidad/aviso-cj-notas-lectura-dpo.md`).
- El asunto y el cuerpo no nombran a CJ ni a Orlando (se ven en pantallas de bloqueo); solo el pie dice a quién decírselo para dejar de recibirlo (Orlando). El correo no pide la clave: dice que ResidApp nunca la pide por correo.
- Si el paquete no lleva los documentos de CJ (como en producción, ADR 0014), el aviso no hace nada. Ojo: hoy `Program.cs` crea un `PhysicalFileProvider` sobre esa carpeta, que falla si no existe; al excluir `/pendientes-cj` de producción hay que protegerlo (parte del incremento del ADR 0014).
- Con el estado vacío (carpeta nueva) avisa de todas las notas que haya: un correo de más, nunca uno de menos.

## Notas de ingeniería (retroalimentación)

Cada documento tiene un `<documento>.notas.json` (`{"documento": "<documento>", "notas": {"<data-q>": "texto"}}`) que se despliega con la aplicación. La página pinta cada nota, de solo lectura y como texto plano, bajo su pregunta; sin nota, no se muestra nada. Se escriben en la sesión de análisis de las respuestas (Claude propone, Orlando revisa). Las notas **son públicas** (van en el repositorio): no citan datos personales ni copian los comentarios de CJ; analizan y preguntan. Un documento sin fichero de notas da un 404 en la consola del navegador: crea siempre el suyo (con `"notas": {}`). Al desplegar notas nuevas, CJ recibe el aviso por correo (ver «Aviso a CJ»). Tener `.html` y `.notas.json` en la raíz es lo que hace válido a un documento para la API de respuestas (los índices y las páginas de flujo no lo son).

## Cómo cerrar lo implementado (ingeniería)

1. Baja las respuestas (`tools\respuestas-cj.ps1`; la ejecuta Claude cuando Orlando le avisa de que ha recibido el correo, con la clave del fichero local `~\.residapp\clave-cj.txt`, que el script lee y Claude nunca ve), léelas y, donde haga falta, escribe la nota en el `.notas.json`.
2. Cuando lo que pedía una pregunta ya está implementado: **quita la pregunta** del HTML y su nota. Cambia lo que CJ contesta, así que sube el `data-version` del documento (**con el visto bueno de Orlando**). Las respuestas viejas siguen en el servidor.
3. Si el documento se queda sin preguntas: quita el `.html` y su `.notas.json`, su entrada de `preguntas.html` o `pruebas.html` y de la tabla de abajo. Si `preguntas.html` se queda sin documentos, la ficha «Preguntas» de `index.html` lleva la clase `sin-pendientes` y el texto «Nada pendiente por ahora»; mientras haya documentos de Preguntas, la ficha es la normal.
4. Actualiza las rutas que lo citan en `docs/` (`pendientes-*.md`, `docs/prompts-ia/continuar-construccion.md`).
5. Tras el despliegue, comprueba que la ruta antigua (`/pendientes-cj/<documento>.html`) da 404. No hay que borrar nada a mano en Azure: el despliegue usa `clean: true` (`.github/workflows/ci-cd.yml`) y quita del servidor los ficheros que ya no están en el repositorio (no toca la carpeta de respuestas, que está fuera del paquete).

Los documentos de la sección «Para Orlando» (`orlando/`) se quitan igual cuando están hechos (se quitan también de `orlando.html` y se corrigen los enlaces de otros documentos de `orlando/`).

## Cómo leer las respuestas (ingeniería)

Cada `<documento>.respuestas.json` (el del servidor o el bajado a `respuestas-cj-local\`) se entiende sin abrir el HTML:

```json
{
  "documento": "traslado-y-baja-residente",
  "cuestionario": "2026-10-01",
  "guardado": "2026-10-05T08:12:00.000Z",
  "respondidas": 4,
  "total": 6,
  "respuestas": {
    "1.1": { "pregunta": "¿Qué traslados necesita el centro?", "opcion": "A",
             "textoOpcion": "Solo entre unidades del mismo centro.", "texto": "", "respondida": true }
  }
}
```

- `opcion` y `textoOpcion` solo aparecen en las preguntas con opciones; `texto` es la respuesta libre o el comentario.
- Las tablas (rangos, plazos) guardan una entrada por fila con sus campos (`minimo`, `maximo`, `sinRango`, `notas`;
  `plazo`, `plazoPrioritario`, `notas`).
- `cuestionario` es la versión de las preguntas (`data-version` del `<body>`). Si se cambian preguntas ya
  respondidas, sube la versión: el documento avisa a CJ de que sus respuestas son de otra versión.
- Una respuesta no se da por buena hasta revisarla: si algo no queda claro, se pregunta a CJ.

## Cómo añadir un documento nuevo

Copia uno existente y cambia el `<title>`, `data-doc` (el nombre del fichero, sin `.html`), `data-version` y el
contenido de `<div class="page">`. El estilo y el script del final son iguales en todos y no hace falta tocarlos (guardan solos en el servidor y pintan las notas). Crea también su `<documento>.notas.json` con `{"documento": "<documento>", "notas": {}}`. Cada
pregunta es un elemento con `data-q` (clave única en el JSON); sus campos llevan `data-field`, y las opciones son
`input type="radio"` dentro de `label.choice`. Para agrupar el avance por temas, cada tema es una `section.tema` con `id`. Añade también su entrada a `preguntas.html` (o a `pruebas.html`: listas estáticas de la web) y a la tabla de abajo. Si es un documento de Preguntas y la ficha de `index.html` estaba como «sin pendientes», vuelve a dejarla normal (quita la clase `sin-pendientes` y repón su texto).

Las guías de pruebas (`pruebas-1-auxiliar-enfermeria.html` a `pruebas-9-citas-externas.html`) son una variante: cada pregunta es una **prueba** con pasos y «qué debería ocurrir», y las opciones son A funciona · B con problema · C no funciona · D no probada. Usan el mismo estilo y script; solo cambian los textos del script («Sin probar»/«Probada» y «completadas», y «Pendiente»/«Respondida» en las preguntas con `class="abierta"`). Se dividió la guía única de 82 pruebas (2026-10-13) agrupando por **dependencias**, no solo por tema: las pruebas que usan lo que deja otra van en la misma guía y en el orden en que se hacen, numeradas 1, 2, 3… en cada guía. Cada guía es autónoma: lleva arriba el `<nav class="back">` («← Pruebas», «Documentos para CJ», «Volver a ResidApp»), su «Antes de empezar» con solo las cuentas y residentes que usa, lo que necesita de otra guía y el orden, y en el pie el enlace a la siguiente; lo común a todas (glosario y lo que todavía no se prueba) está en `pruebas.html`. Si cambia una pantalla descrita en un paso, edita la guía, sube su `data-version` y revisa las referencias «guía N, prueba M» de las demás. Si una prueba nueva cambia la numeración de una guía, revisa también esas referencias. **El sello «Revisado para ResidApp vX.Y.Z»** de la línea `meta` de cada guía y de cada flujo significa que alguien los repasó de punta a punta contra esa versión de la app (`src\Directory.Build.props`; el registro `.claude\documentacion-usuario.json` guarda la misma cifra en `revisadoPara`). No dice que cambiaran los pasos: ponerlo o actualizarlo **no** sube el `data-version`, que solo cambia cuando cambia lo que CJ responde.

Cada guía tiene además una **página de flujo** (`pruebas-N-…-flujo.html`): un diagrama de carriles con qué perfil hace cada prueba y qué información pasa de un perfil a otro, el mismo recorrido en texto y «Dónde mirar» para los puntos que confunden. No es un cuestionario (no lleva `data-doc` ni script de respuestas) y se enlaza desde la cabecera y el «Antes de empezar» de su guía y desde `pruebas.html`. **Si cambias una guía que tiene flujo, revisa su flujo** (números, perfiles y nombres de botones). Las de las guías 1 y 2 se escribieron a mano; las de la 3 a la 8 (2026-10-14) siguen el mismo estilo y se generaron con un script de un solo uso que no está en el repositorio: para cambiarlas, edita su HTML.

## Documentos

### Preguntas

| Documento | Notas | Qué hay que completar | Estado |
| --- | --- | --- | --- |
| [bajas-firma-basal-y-colores-cj.html](bajas-firma-basal-y-colores-cj.html) | `bajas-firma-basal-y-colores-cj.notas.json` | Tres dudas salidas de la revisión de avisos abiertos: qué hacer con los episodios abiertos de un residente dado de baja por un motivo distinto del fallecimiento, qué quiso decir CJ sobre la firma de una aportación al basal (historia 9 de Enfermería, sin construir) y el color de «Basal pendiente» y de los seguimientos atrasados; 4 preguntas en 3 temas | Publicado el 2026-12-03, sin contestar. Mientras tanto Dirección marca «Residente de baja» y no se cambia nada más |
| [centro-de-dia-parte-diario-cj.html](centro-de-dia-parte-diario-cj.html) | `centro-de-dia-parte-diario-cj.notas.json` | Estudio de Orlando para abrir ResidApp también a un Centro de Día: quién viene y quién trabaja, llegada, salida y ausencias, lo que se anota del día (comidas, actividades, dietas, incidencias), cómo se cuenta a la familia (quién escribe y revisa, aviso por correo, cuánto tiempo se ve) y quién recoge y transporte; 26 preguntas en 7 temas: las 18 primeras salen de la lectura del DPO (`docs/privacidad/centro-de-dia-lectura-dpo.md`), el tema 6 (2026-11-26) pregunta por el horario de comunicados y los plazos de los hitos con los que nace un Centro de Día y el tema 7 (2026-11-26) por la escala de Lawton y Brody que CJ propuso en la 1.2 (el propio cuestionario transcribe la hoja de partida) | Contestado en parte: el 2026-11-23, 11 preguntas (temas 1 a 3); el 2026-12-01, la 7.1, que da por buena la hoja de Lawton tal cual, sin decir de dónde sale. Faltan los temas 4 a 6 y las 7.2 a 7.6 (hasta tenerlas, la escala no se construye). La asistencia diaria (fase 5a, ADR 0019) está construida en Azure dev, con valores que CJ aún no ha confirmado; las notas de ingeniería del 2026-11-25 (#415) los preguntan, junto con las dudas de lo demás. Comidas, actividades, dietas, parte a la familia, correo y quién recoge, sin construir. Decidido por Orlando: parte diario como circuito propio (no reutiliza el registro del Auxiliar ni `comunicaciones_familiares`), base y apagado por defecto. Sigue aquí mientras queden preguntas sin contestar o sin construir |
| [app-catalan-castellano-cj.html](app-catalan-castellano-cj.html) | `app-catalan-castellano-cj.notas.json` | Propuesta de Orlando de pasar toda la aplicación de los centros (menos Plataforma, que se queda en castellano), el Manual, las guías de adiestramiento y los PDF a catalán y castellano (sin obligar a escribir ni dictar en catalán): cómo se dicen en la práctica los términos clínicos (forma oficial o de uso, escalas, siglas, fármacos), quién revisa el catalán, el límite de las notas del personal en los PDF y por dónde empezar; 9 preguntas en 4 temas | Contestado el 2026-11-19 (9 de 9): de acuerdo con el plan por fases (resumen de cada respuesta en `docs/tareas/alta-prioridad/pendientes-catalan.md`, apartado 3 bis). Nada construido: quedan la lectura de `dpo-residapp`, reescribir el ADR 0013 (la parte profesional estaba fuera), las decisiones de Orlando y las notas de ingeniería. Sigue aquí hasta que se construya |
| [citas-externas-modulo-cj.html](citas-externas-modulo-cj.html) | `citas-externas-modulo-cj.notas.json` | Qué hace hoy ResidApp con las citas (solo las de la familia con el centro) y la propuesta de un módulo de citas externas de los residentes (especialistas, pruebas, revisión de aparatos): ficha de la cita, quién la registra y ve, avisos al personal y a la familia, y bocetos de calendario mensual y semanal para ambos; 14 preguntas en 5 temas | Contestado el 2026-11-17 (14 de 14). Orlando decidió que es módulo base con interruptores por centro. Construido y recorrido en Azure dev, con los interruptores apagados (`docs/tareas/alta-prioridad/pendientes-citas-externas.md`); se prueba con la guía 9. Pendiente: la confirmación de CJ sobre FAM-10 (se pregunta en la guía 9), un documento breve con dos confirmaciones (sin hacer) y la validación de una persona experta antes de usar la parte de la familia con familias reales |
| [medicina-alergias-y-plazos-cj.html](medicina-alergias-y-plazos-cj.html) | `medicina-alergias-y-plazos-cj.notas.json` | Una sola pregunta (3.1): cómo medir los casos anteriores cuando Dirección cambia un plazo de los hitos del proceso | Contestado el 2026-11-14 (se sigue midiendo con el plazo vigente, pero al cambiar un plazo debe quedar un aviso a Calidad). Construido el 2026-11-16 como «cada hito con el plazo que valía cuando empezó» más una nota de aviso (decisión de Orlando, que lee la respuesta como «el pasado no se toca»); la pregunta sigue aquí, con una nota de ingeniería, hasta que CJ confirme que era eso. Los otros dos temas (atajo en el flujo de Medicina y ficha de antecedentes de salud) se quitaron el 2026-11-16 por estar hechos, igual que `medicina-ficha-aclaraciones-cj`, `iconos-pantallas-cj` y `direccion-comunicados-flujo-cj` |
| [guia-cumplimiento-datos-cj.html](guia-cumplimiento-datos-cj.html) | `guia-cumplimiento-datos-cj.notas.json` | Versión para leer de la guía de cumplimiento de protección de datos (la completa está en `docs/privacidad/guia-cumplimiento-propietarios.md`, que manda; si cambia una, revisa la otra) y 10 preguntas: confirmar lo decidido por Orlando el 2026-11-13 (búsqueda de la persona experta, sociedad antes de firmar, aviso de brecha en 24 h, plantilla de información), la aceptación de CJ como suplente de contacto de privacidad y de la confidencialidad, su disponibilidad y lo que sabe del centro piloto | Contestado el 2026-11-15 (10 de 10): confirma las decisiones de Orlando, acepta ser suplente de contacto de privacidad y firmar la confidencialidad; incorporado a la guía de propietarios el 2026-11-17. Sigue aquí como versión para leer (quitarla, con el visto bueno de Orlando, cuando ya no haga falta). Vive aquí (no en `orlando/`) para que sus respuestas se guarden en el servidor; `orlando.html` la enlaza |
| [modulos-base-y-opcionales-cj.html](modulos-base-y-opcionales-cj.html) | `modulos-base-y-opcionales-cj.notas.json` | Qué funciones son la base de ResidApp y cuáles podrían ser módulos opcionales cobrados aparte (modelo de suscripción), qué no debe faltar nunca por seguridad del residente y qué debe tener activado el centro piloto (16 respuestas) | Contestado el 2026-10-30 (todo es base salvo exportar la estructura/censo y el dictado por voz, que serían opcionales; en el centro piloto, todo activado); el interruptor de módulos por centro ya está construido (ADR 0015); sigue aquí hasta la sección de precios de la landing |
| [portal-familiar-dos-idiomas-cj.html](portal-familiar-dos-idiomas-cj.html) | `portal-familiar-dos-idiomas-cj.notas.json` | Si hace falta el Portal Familiar, las pantallas de entrada y los correos a las familias en catalán además de castellano, cuándo, idioma por defecto del centro, qué hacer con los comunicados que escribe el personal y quién revisa las traducciones (7 respuestas) | Contestado el 2026-10-30 (sí, muchas familias; antes del primer centro con familias reales; castellano por defecto; revisa CJ); ADR 0013 aceptado el mismo día. Sigue aquí hasta construir el portal en catalán |
| [confirmaciones-tercera-tanda-cj.html](confirmaciones-tercera-tanda-cj.html) | `confirmaciones-tercera-tanda-cj.notas.json` | El resumen periódico para la familia y la finalidad de calidad asistencial de Dirección, y confirmaciones de Dirección (registro, nombres, comunicados, frecuencia), del inicio de Administración, de los episodios y traslados y de los avisos a la familia; 21 preguntas en 6 temas | Contestado el 2026-10-25; todo hecho: la 6.1 (aviso de propuesta de cita por correo) y la 6.2 (recordatorio el día antes, 2026-11-14) están construidas pero apagadas por defecto. Sigue aquí hasta que CJ confirme que «solo un recordatorio» significa uno por cita y fecha (y elija la frase opcional «Si no vas a poder acudir, avísalo cuanto antes») |

### Pruebas

| Documento | Notas | Qué hay que completar | Estado |
| --- | --- | --- | --- |
| [pruebas-1-auxiliar-enfermeria.html](pruebas-1-auxiliar-enfermeria.html) | `pruebas-1-auxiliar-enfermeria.notas.json` | Guía 1: Auxiliar y Enfermería (14 pruebas, 5 imprescindibles) | Contestada el 2026-11-20 (14 de 14), con notas de ingeniería. Con problema, la 2 (sin comentario: se le pregunta), la 4 (no reproducida) y la 14 (propone escribir los antecedentes en texto libre; sin decidir ni construir). En la 10 pidió la hora prevista: hecha, falta que la vuelva a probar |
| [pruebas-2-medicina-indicaciones.html](pruebas-2-medicina-indicaciones.html) | `pruebas-2-medicina-indicaciones.notas.json` | Guía 2: escalado a Medicina, indicaciones y cierre del episodio (14 pruebas, 6 imprescindibles) | Contestada el 2026-11-20 (14 de 14), con notas de ingeniería. Corregidas, para volver a probar: la 5 y la 6. La 9 tiene un primer paso («Guardar e indicar a Enfermería»), pendiente de saber si le basta; en la 12 se le pregunta por el motivo de la derivación, y las alergias, enfermedades y medicación que pidió ya salen en el informe, para probar; la 13 no la entendió; la 14 remite a la guía 1 |
| [pruebas-3-basal-barthel.html](pruebas-3-basal-barthel.html) | `pruebas-3-basal-barthel.notas.json` | Guía 3: basal y Barthel (7 pruebas, 3 imprescindibles) | Contestada el 2026-11-20 (7 de 7), con notas de ingeniería. La 6 está corregida (nota del 2026-11-24), para volver a probar. Esperan su respuesta la 2 («Transferencias» y etiología en deterioro cognitivo leve) y la 5 (en qué pantalla vio el aviso, y la reevaluación a partir del basal vigente, sin construir) |
| [pruebas-4-direccion.html](pruebas-4-direccion.html) | `pruebas-4-direccion.notas.json` | Guía 4: Dirección Clínica, con la consulta auditada del expediente (10 pruebas, 3 imprescindibles) | Pendiente |
| [pruebas-5-administracion.html](pruebas-5-administracion.html) | `pruebas-5-administracion.notas.json` | Guía 5: Administración del centro (19 pruebas, 3 imprescindibles) | Pendiente |
| [pruebas-6-comunicados-portal.html](pruebas-6-comunicados-portal.html) | `pruebas-6-comunicados-portal.notas.json` | Guía 6: comunicados a la familia y Portal Familiar (15 pruebas, 5 imprescindibles) | Cambiada el 2026-11-27 (prueba 15 nueva: la entrada de la familia con el código del correo, con nota para avisar a CJ). Pendiente |
| [pruebas-7-citas.html](pruebas-7-citas.html) | `pruebas-7-citas.notas.json` | Guía 7: citas con la familia e inicio de Administración (9 pruebas, 4 imprescindibles) | Pendiente |
| [pruebas-8-aislamiento.html](pruebas-8-aislamiento.html) | `pruebas-8-aislamiento.notas.json` | Guía 8: aislamiento entre centros (5 pruebas, 2 imprescindibles) y 3 preguntas finales | Pendiente |
| [pruebas-9-citas-externas.html](pruebas-9-citas-externas.html) | `pruebas-9-citas-externas.notas.json` | Guía 9: citas externas de los residentes (11 pruebas, 5 imprescindibles) y 2 preguntas finales, una de ellas la confirmación de FAM-10 (avisos por correo). Nueva el 20/11/2026 | Cambiada el 2026-11-26 (la familia entra con un código por correo). Pendiente |

### Para Orlando (no son de CJ)

| Documento | Respuestas | Qué hay | Estado |
| --- | --- | --- | --- |
| [orlando/dominio-y-correo.html](orlando/dominio-y-correo.html) | `orlando/dominio-y-correo.respuestas.json` | Guía paso a paso de dominio, certificado y correo (ACS Email) con un formulario de 7 decisiones y 6 casillas de lo hecho | Contestado el 2026-10-30 (13/13) y hecho salvo B10 (registros de actividad de Azure) y DMARC en cuarentena; Microsoft 365 y `app.residapp.es`, para antes del primer centro real (el seguimiento de B10 y DMARC está en `aviso-correo-decisiones`) |
| [orlando/aviso-correo-decisiones.html](orlando/aviso-correo-decisiones.html) | `orlando/aviso-correo-decisiones.respuestas.json` | Lo que falta por decidir del aviso de cita por correo: 6 decisiones de Orlando (titular de ResidApp en el pie, conservación del registro, registros de Azure B10, DMARC, prueba real, persona experta) y una tabla de 9 puntos para llevar al DPO o abogado | Contestado el 2026-11-02 (6/6: sin línea de titular en el pie mientras sean datos de prueba; registro de envíos 12 meses como tope; Azure B10 sin seguimiento y con registros a 30 días en la UE; DMARC a cuarentena antes de producción; prueba real ya hecha; la persona experta se busca antes del primer centro real). La purga a los 12 meses ya está hecha (script `0085`). Sigue aquí hasta hacer lo que queda para producción (titular, B10, DMARC) |
| [orlando/guia-pruebas-dictado.html](orlando/guia-pruebas-dictado.html) | (sin formulario) | Guía para que Orlando pruebe el dictado por voz desde el móvil en Azure dev (frases inventadas, errores a provocar y, opcional, apagado y caducidad desde Plataforma). Se actualiza si cambia el bloque «Dictar el cambio» | Vigente |
| [orlando/hoja-de-acceso-cj.html](orlando/hoja-de-acceso-cj.html) | (sin formulario) | Plantilla **en blanco** de la hoja que se entrega a CJ con sus cuentas de prueba: instalar Microsoft Authenticator, añadir la clave, entrar, qué guías hacer y en qué orden. Orlando teclea en la propia página la dirección, la contraseña, la clave del móvil y su contacto, y la guarda como PDF con «Imprimir»; los datos no se guardan ni se envían. Enlazada desde `orlando.html` | Creada el 2026-11-03. **Nunca guardes en el repositorio la hoja ya rellena** (lleva la contraseña y la clave) |
