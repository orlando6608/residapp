# Lecciones técnicas y del entorno

> Conocimiento que dura: trampas del entorno, cómo se ha verificado cada bloque y lecciones técnicas que conviene no redescubrir. Se **consulta** (búsqueda por texto) cuando una tarea toca el tema; no hace falta leerlo entero al arrancar.
> Movido tal cual desde `continuar-construccion.md` el 2026-11-18, al partir el relevo. Cuando aprendas algo que valga para más de un bloque, añádelo aquí y no en el relevo.

## Lecciones del entorno (sesión del 2026-10-23)

- Tras cada despliegue, Azure dev da 500 o 502 durante 30-45 s (reinicio del contenedor) y luego responde; sondea con `curl` antes de dar un fallo por real.
- En este equipo no hay Python: para ediciones por lotes de ficheros de texto, usa Node (`node script.js`) o la herramienta Edit. Ojo con los finales de línea: el
  repositorio trabaja en CRLF y un script que lea y escriba debe conservarlos.
- Dapper no admite `uint` como parámetro: pasa los contadores de 32 bits como `long`.
- Una passkey solo se prueba de verdad con un navegador: el recorrido de Chrome sin interfaz con autenticador virtual (CDP `WebAuthn.addVirtualAuthenticator`) está
  descrito en la entrada de I4; las pruebas HTTP usan `tests/FunctionalTests/SoftwareAuthenticator.cs`.
- **Bash y los heredocs largos:** en este equipo, un `cat <<'EOF'` largo con tildes, comillas o apóstrofos falla con «unexpected EOF» y no crea nada (curl con
  tildes en `-d` también rompe el cuerpo por la codificación). Crea los ficheros con la herramienta Write; para llamadas a APIs con acentos, usa un script de Node.
  `sleep` largo en el shell lo bloquea el entorno: para esperar, usa `run_in_background` (se avisa al terminar).
- ffmpeg está instalado (WinGet, en el `PATH`) y Chrome también: `chrome.exe --headless=new --screenshot` sirve para ver una página local; con `#ancla` en la URL
  la captura sale en blanco (haz una captura alta y recórtala con `ffmpeg -vf crop`).
- La clave de Mistral se lee del almacén con `dotnet user-secrets --project tools/PruebaDictado list`; para sondear un modelo, mira las cabeceras
  `x-ratelimit-limit-req-minute` (0 = sin cuota en ese modelo).
- Las mutaciones que sobreviven suelen indicar una defensa redundante (como la comprobación de cuenta del estado de la passkey, cubierta por la de sesión): decide si
  se quita el código o se añade la prueba que la aísla.

## Cómo se ha verificado cada bloque

Repite estos pasos antes de dar un bloque por cerrado:

1. **Plan:** plan aprobado por el usuario antes de tocar código. Las decisiones de producto se le preguntan
   a él, o a CJ con un documento en `docs/pendientes-cj/`.
2. **Copia de la BD local** antes de aplicar un script nuevo:
   `BACKUP DATABASE [ResidApp] TO DISK = N'...\Backup\ResidApp-antes-00XX-AAAAMMDD.bak'`.
3. **Aplicar el script en local:**
   `SQL_SERVER=ACER-ORLANDO SQL_DATABASE=ResidApp SQLCMD_EXTRA="-C" bash database/aplicar-scripts.sh`.
4. **Suite en verde varias veces** contra la BD local y, además, en el entorno tipo CI (ver «Cómo
   reproducir el CI en local» más abajo).
5. **BD temporal nueva** con todos los scripts y el seed (`APLICAR_SEED=1`), que se borra al terminar.
6. **Prueba manual con la app** del flujo completo, en un navegador real con la skill `probar-en-navegador` (entra como una persona:
   invitación, contraseña y código del móvil; ya no hay acceso de desarrollo para curl):
   - La app se levanta con `dotnet run --launch-profile http` desde `src/ResidApp.Web`, en
     `http://localhost:5203`.
   - Con una cuenta recién sembrada (`sembrar.sh`) o con el juego de Orlando de los centros de prueba (`almendros-orlando-*`), cuyas
     credenciales guarda `comun.js` en `~/.residapp/credenciales-localhost_5203.json`.
7. **Documentación:**
   - `Manual.cshtml`;
   - el pendiente del vertical;
   - este fichero;
   - el checklist y el README si cambia el estado.
8. **Commit en `main` sin push.** El push solo cuando el usuario lo pida. Después, comprueba que el
   pipeline termina en verde, con `build-and-test` y `deploy`.

## Lecciones técnicas que conviene no redescubrir

- **Un fichero subido puede pasar por el disco (2027-01-01):** si un `IFormFile` supera 64 KB, ASP.NET lo escribe en un temporal (`ASPNETCORE_*.tmp`) y lo borra al terminar la petición. Con datos personales, pon en `[RequestFormLimits]` un `MemoryBufferThreshold` igual al tope de la petición y añade la dirección a `SubidasEnMemoriaTests`.
- **Una tarea en segundo plano atrapa en cada vuelta todo salvo la cancelación del apagado (2026-12-22).** Con `when (ex is not OperationCanceledException)` se escapa una
  cancelación que no viene del apagado: la lanzan el SDK de correo de Azure (`TaskCanceledException`) si el proveedor responde con error y el último intento se cuelga, y un `HttpClient`
  al agotar su tiempo. Si sale de `ExecuteAsync`, .NET para la aplicación entera (`BackgroundServiceExceptionBehavior.StopHost`, el valor por defecto) y esa vuelta no deja latido. El filtro
  es `when (ex is not OperationCanceledException || !stoppingToken.IsCancellationRequested)`, como en las nueve tareas de `src/ResidApp.Web/Correo/`. Lo vigila
  `UnaCancelacionQueNoEsDelApagado_*` (`PlataformaOperacionTests`), que recorre todas las de `BackgroundTask`: una tarea nueva hace fallar la prueba hasta montarla en su `StartAsync`.
- **La hora de la auditoría no ordena dos líneas seguidas (2026-12-21).** `eventos_auditoria.ocurrido_en` guarda milésimas; la aplicación las manda redondeadas a 0, 3 o 7 (el tipo `datetime` con que
  viaja un `DateTime`) y los procedimientos ponen la hora exacta del servidor. Así, dos líneas de la misma operación pueden empatar o salir al revés, y la primera línea tras un «desde ahora» puede quedarse
  fuera por redondeo. En el equipo de Orlando no se ve (van separadas 5 ms o más); en GitHub, sí. Una prueba compara las líneas por código, no por hora, y deja unos milisegundos de margen antes de «desde
  ahora» (`CorregirAsistenciaTests`). Otras pruebas ordenan por `ocurrido_en`: si una falla a ratos por el orden, empieza por aquí. Lo mismo al preparar un caso con dos pasos seguidos por SQL: abrir una
  etapa y cerrarla en la misma milésima choca con `CK_rli_time`; antes de cerrarla, `WAITFOR DELAY '00:00:00.010'`.
- **Los colores de serie de Bootstrap no llegan a 4,5:1 sobre el fondo de la página en claro (2026-12-20).** Sobre blanco dan 4,5:1 justos, pero la página es `#F5F7FA` y dentro de un aviso
  bajan hasta 3,4:1; el tema pasa a tonos más oscuros los botones de contorno, `text-danger`, `text-success` y el código (guía de diseño, «Contrastes medidos»). Un color de texto o de contorno
  que el tema no cubra se mide antes de darlo por bueno con `auditoria-contraste.js` (skill `probar-en-navegador`), en claro y en oscuro.
- **Un `IN @lista` de Dapper rompe con más de 2.100 elementos (2026-12-11).** Dapper pone un parámetro por elemento y SQL Server admite 2.100 por consulta (error 8003): los comunicados, el historial de
  solicitudes de cita y otras listas que crecen con el uso dejaban de cargar. Partir en tandas de 2.000 no basta: SQL Server tarda segundos en preparar cada una (3,3 s medidos con 2.000, frente a 0,1 s
  con un solo parámetro). Una lista que crece con los datos va en JSON (`SqlIdList.Json`) con `IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@Lista))`; `IN @lista` queda para las acotadas.
  Ninguna prueba con pocos datos lo ve: la cubre `ListasGrandesTests`.
- **Una lista en JSON puede volverse lentísima con un plan viejo (2026-12-15).** Con pocas filas, SQL Server puede elegir recorrer la tabla y abrir el `OPENJSON` una vez por cada fila; si conserva ese plan cuando la tabla
  crece, 2.150 cuentas tardan 28 s en vez de 0,15 s. Se reproduce calculando el plan con pocas filas y `OPTION (KEEPFIXED PLAN)`. Si los identificadores salen de la propia base, mejor una tabla temporal con clave
  primaria en el mismo lote (`SqlPlatformCenterDirectory.ListMultiCenterAccountsAsync`): 1,7 s en el mismo caso.
- **`KEEPFIXED PLAN` no garantiza que se mida el plan viejo (2026-12-16).** En el panel de Plataforma, una corrección parcial parecía buena porque SQL Server recalculaba el plan por su cuenta; obligándolo a usar el calculado con 5
  centros (`OPTION (USE PLAN N'…')`, con el XML de `sys.dm_exec_query_plan`), tardaba lo mismo que sin corregir. Comprobar también `execution_count` en `sys.dm_exec_query_stats`: si no sube, el plan es otro.
- **Una consulta enorme puede tardar más en prepararse que en ejecutarse (2026-12-15).** El Inicio de Administración repetía la regla del ámbito por cada cifra (un `WITH` no se calcula una sola vez: se copia en cada uso):
  30 ms de ejecución y 15 s de preparación en Azure dev. Se mide con `avg_compile_duration` en `sys.query_store_query`, o con un comentario único en el texto y `SET STATISTICS XML ON` (`CompileTime` frente a
  `CompileCPU`). Partida en pasos baja a 3,4 s. Para el resultado intermedio pequeño, variable de tabla con clave: con una temporal, SQL Server la prepara otra vez al pasar de un centro pequeño a otro mayor.
  **Antes de dar por buena una consulta partida, mídela en caliente y con el plan estrenado por el caso vacío, el normal y el grande, y compara los resultados con los de la vieja:** en las citas externas de la familia, la
  primera visita mejoraba y todas las siguientes empeoraban. Lo que sirvió: filtrar la función por un valor constante, una persona cada vez
  (`docs/tareas/alta-prioridad/citas-externas-familia-rendimiento.md`).
- **Medir cuánto tarda en prepararse una consulta sin ejecutarla (2026-12-16).** `SET SHOWPLAN_XML ON` devuelve el plan con `CompileTime`, `CompileCPU` y `CompileMemory` sin leer datos, así que también vale en Azure dev; pon un comentario
  distinto cada vez para que no use el plan guardado. Allí tarda entre 4 y 6 veces más que en local. La mayor parte del coste es la seguridad por filas, que añade su comprobación en cada tabla protegida: cuenta las tablas antes de partir una consulta.
  El Almacén de consultas de Azure no guarda las poco frecuentes: en la pantalla principal de Enfermería enseñaba 2,8 s de los 17. `sys.dm_exec_query_stats` ordenado por `creation_time` las enseña todas (2026-12-27).
- **El filtro por centro (RLS) se paga en cada fila y en cada consulta (2026-12-11).** Siete consultas que repetían el mismo recorrido de 30.000 episodios tardaban 6 s. Se lee una vez a una tabla temporal
  (`SELECT … INTO #…`) y las demás parten de ella, todo en un lote (`ProcessMilestoneQueries`, `SqlSupervisionDirectory`): 1,4 s. Con la cuenta `db_owner` de las pruebas el filtro no se aplica: para medirlo hay que activarlo.
- **La app que arrancan las funcionales también ejecuta sus tareas programadas (2026-12-15).** En local es `db_owner` y va contra la misma base que las de integración, que corren a la vez: a los 2 minutos,
  `UnresolvedNoticeWorker` cerraba con la hora real los avisos reservados con una hora simulada (las 11), y la suite fallaba solo a partir de las 11:30. `WebAppFactory` ya no arranca esa tarea ni las dos purgas (códigos de acceso y registro de correo), que hacían lo mismo. Si una prueba falla según
  la hora o solo con la suite entera, mirar qué tareas de `Program.cs` tocan filas de toda la base.
- **Una prueba que siembra mucho puede tumbar a otras (2026-12-11).** Fallaban pruebas distintas en cada pasada por tiempo de espera. Revocar 4.300 filas de `ambitos_perfil` de una vez tarda unos 26 s (su disparador crece con el
  cuadrado) con la tabla bloqueada. Los cambios masivos de una prueba van por tandas. Para ver quién espera a quién, consultar `sys.dm_exec_requests` mientras corre la suite.
- **`az sql server firewall-rule delete` no admite `--yes`, y un `|| true` lo escondió (2026-11-03, A3).** El primer despliegue con el paso de cerrar la regla del runner salió «correcto» aunque la regla `ci-runner-<run>` seguía en el servidor: el paso tenía `--yes` y `|| true`, y el error («unrecognized arguments: --yes») solo se veía en el registro. Se detectó porque tras el despliegue se listaron las reglas en vez de fiarse del ✓. Reglas: (1) no poner `|| true` a un comando de limpieza; comprobar antes si existe (`az sql server firewall-rule show` devuelve error si no, código 3) y dejar que falle a la vista; (2) **probar los pasos de un workflow contra el servicio real**, no con un `az` simulado: un simulacro no conoce la sintaxis y dio por bueno un comando que no existía; el arnés de la corrección (regla vieja, sobrante y faltante creadas a propósito en Azure con la puerta general abierta, y limpieza garantizada con `trap`) sí lo habría detectado.
- **Dos fusiones seguidas: la nueva cancela las pruebas de la anterior (2026-12-27).** Una ejecución «cancelled» en `main` no es un fallo: sus cambios van en la de la fusión siguiente, que es la que hay que vigilar. Antes se
  probaban las dos a la vez y, si acababa antes la nueva, la antigua se desplegaba encima: pasó en 5 de 297 despliegues, con dev en una versión anterior entre 9 minutos y 1 h 40 min. Se probó con un flujo desechable en dos ramas
  huérfanas de GitHub (solo `sleep`, sin claves): sin el `concurrency` del job `build-and-test` el cruce se reproduce; con él, el despliegue de la anterior se salta, uno ya empezado no se corta y, en 3 rondas de 3 fusiones
  separadas 3 segundos, solo se publicó la última. GitHub no garantiza el orden si dos llegan casi en el mismo instante: deja unos segundos entre dos fusiones.
- **Ficheros subidos (foto del residente, el primer formulario `multipart/form-data`):**
  - el servidor no tiene librería de imágenes: el navegador reduce y recodifica la foto (`site.js`, `createImageBitmap` con `imageOrientation: "from-image"`, y
    `DataTransfer` para cambiar el fichero del `<input>`);
  - el servidor solo acepta un JPEG y lo limpia recorriendo sus bloques (`ResidentPhoto.Normalize`): sin el reductor, una foto del móvil llevaría la posición GPS;
  - `RequestSizeLimit` alto (20 MB) y comprobación de 1 MB antes de leer el fichero, para dar un mensaje en vez de un 413;
  - la imagen se sirve con `nosniff`, `Cross-Origin-Resource-Policy: same-origin` y `Cache-Control: private`, y su dirección lleva `?v=` con la fecha de la foto;
  - una acción que responde a un `<img>` devuelve 404, nunca una redirección: `ResidentId.From(Guid.Empty)` lanzaría y `InvalidIdentifierFilter` respondería con un
    302 a una página HTML. Por eso se comprueba `Guid.Empty` antes.
- **Autorizar algo que no es del basal sobre un residente:** `ResidentPhotoApplicationService` llama directamente a
  `IAuthorizationEvidenceProvider.LoadEvidenceAsync(..., new AuthorizationTarget.Read(id))` (la misma regla de ámbito que las listas) y añade su propia lista de
  perfiles. `RequestAuthorizationContextResolver` rechaza `Read` salvo para Dirección y el basal.
- **Una foto en la cabecera no va con `loading="lazy"`:** las capturas (y el primer pintado) la enseñaban vacía. Solo las miniaturas de las listas cargan en diferido.
- **Formularios por `fetch` (importar y exportar, `intercambio.js`):**
  - **Redirección:** `fetch` sigue el 302 él solo y consume el TempData de la página de destino antes de que el JavaScript navegue a ella. El mensaje de
    éxito va en la dirección (`?plantillaGuardada=`).
  - **«change» de un campo de texto:** salta al pulsar el botón siguiente (al perder el foco). Si el manejador borra el bloque donde está el botón, el clic no
    llega: solo los desplegables borran la vista previa.
  - **Pruebas en navegador real:** los dos fallos solo salieron al probar con un navegador real; las pruebas por HTTP no los ven. Cómo arrancar la app,
    sembrar una cuenta de cualquier perfil y recorrer pantallas en Chrome sin interfaz: skill `.claude/skills/probar-en-navegador/` (con el recorrido de
    Importar y Exportar como ejemplo).

- **`border-start border-4 border-<color>` en una `.card` dibuja un marco**, no una franja: `.border-4` fija el ancho de los
  cuatro lados y `.border-<color>` los colorea todos. `residapp-theme.css` devuelve los otros tres lados al borde neutro;
  no lo quites.
- **`<legend>` como columna de una `fieldset.row`** solo funciona con el `float: left` que le da Bootstrap: con `float-none` vuelve a
  ser la leyenda del recuadro, sale de la rejilla y ocupa toda la fila.
- **`input.btn-check` es `position: absolute`** sin coordenadas: se queda al principio de su contenedor y, al recibir el foco, el
  navegador desplaza la página hasta allí y no hasta el chip. Por eso cada pareja va en `.chip-par`.
- **Puppeteer `page.type` en un campo dentro de un `<details>` cerrado** no escribe nada (no se puede enfocar) y no da error.
- **El CSS aislado (`_Layout.cshtml.css`) no llega a los enlaces con tag helper** (`<a asp-action>`): no reciben el atributo
  `b-xxxx`. Las reglas para esos enlaces van en `residapp-theme.css`.
- **Modo oscuro:** los colores salen de los tokens `--color-*` de `residapp-theme.css`, asignados a las variables de Bootstrap.
  En oscuro, `text-danger`/`text-success` y los `btn-outline-*` de serie se quedan en 3,7:1 y el tema los pasa a
  `--bs-*-text-emphasis`; para un color nuevo, usa esos tonos. `text-warning` no sirve como texto ni en claro (1,6:1): usa
  `text-warning-emphasis`.
- **Capturas con sesión para revisar una pantalla:** la skill `probar-en-navegador` (Playwright con el Chrome instalado) inicia
  sesión como una persona (`comun.js`, `entrar`), emula `prefers-color-scheme` y, con `isMobile` y `hasTouch`, también `any-pointer: coarse`.
  En Git Bash, un argumento que empiece por `/` se convierte en una ruta de Windows: exporta `MSYS_NO_PATHCONV=1`.

- **Enums en español en pantalla:** un enum con `[Code("X_Y")]` que el formulario envía como texto se pinta con
  `EnumDisplay.Label(valor)` (necesita `[Display(Name=…)]` en español) y `value="@valor.ToCode()"`; no sirve
  `GetEnumSelectList` porque envía el número. Nunca imprimas `@x.AlgoCode` ni `ToString()` de un enum: sale el nombre
  del miembro o el código en inglés. Revisado el 2026-10-02: Dirección Clínica (tipo de recurso y propósito) y el
  motivo del basal ya cumplen.
- **(Histórico: hasta el cambio a QuestPDF del 2026-11-15; ya no hay que serializar y las pruebas leen el PDF con PDFsharp 6.2.4 solo en `tests/`.) PDFsharp/MigraDoc no admite generar documentos a la vez:** comparten estado de fuentes y un título puede salir con una
  palabra en la fuente equivocada. Cualquier renderizador nuevo debe serializar el renderizado como
  `ReferralReportPdfRenderer`. Para revisar un PDF sin abrirlo, compara el contenido de su página
  (`PdfReader.Open(...).Pages[0].Contents`, `UnfilteredValue`): el texto va con la fuente incrustada y no se busca como
  texto plano.
- **Identidad de marca en PDF e impresión** (obligatoria, ver sección 4 de `guia-diseno-sistema-visual.md`): todo PDF
  nuevo de servidor llama a `PdfBranding.ComposeHeader(container)` en el encabezado de cada página. Las impresiones del navegador ya llevan el encabezado
  del `_Layout`, y ninguna vista debe ocultarlo al imprimir. Se repite en cada página porque, al imprimir, el contenedor
  es una tabla CSS y el encabezado su `table-header-group`. Sin `break-inside: avoid`, Chrome no lo repite (comprobado
  imprimiendo Indicadores en dos páginas).
- **Imágenes en el PDF (desde 2026-11-15 con QuestPDF, que tampoco importa SVG; el recurso se pasa como bytes, no con `base64:`):** El icono del encabezado es `wwwroot\images\logo.svg` rasterizado a
  PNG de 256 px (`Infrastructure\Pdf\Images\logo.png`, generado con Chrome headless `--screenshot` y
  `--default-background-color=00000000`), incrustado como recurso y pasado a MigraDoc con el prefijo `base64:`, sin
  ficheros temporales. Si cambia el SVG, hay que regenerar el PNG. Para ver un PDF como imagen sin poppler, usa
  `Windows.Data.Pdf` desde Windows PowerShell 5.1; Chrome headless no pinta su visor de PDF.
- **Probar una impresión con sesión en local:** entra con `comun.js` (`entrar`; con un ámbito único se elige solo) e imprime con
  `page.pdf()` de Playwright, o con Chrome por DevTools (`Network.setCookie` con la cookie de la sesión + `Page.printToPDF`; Node 20
  necesita `--experimental-websocket`). En local, la app devuelve 0 bytes en los estáticos
  si el navegador pide compresión (`Accept-Encoding: br/gzip`): para la prueba, manda `Accept-Encoding: identity`.
- **Decimales en formularios:** la cultura del servidor es es-ES. Un decimal enlazado desde
  `type="text"` convierte «37.8» en 378. Usa `type="number" step="0.1"`, que ASP.NET Core enlaza con
  cultura invariante gracias al campo oculto `__Invariant`. En un campo oculto que reenvía un decimal,
  escribe el valor en formato invariante y añade también `__Invariant`.
- **`[Range]` con decimales:** necesita `ParseLimitsInInvariantCulture = true`; si no, da un error 500
  en es-ES.
- **`OUTPUT` en SQL:** no se puede usar `UPDATE ... OUTPUT` sin `INTO` en tablas con triggers. Comprueba
  las filas afectadas con la revisión en el `WHERE`.
- **Códigos de error:** los que lanza la BD o el dominio se traducen a acceso denegado, entrada inválida
  o conflicto mediante patrones en `src/ResidApp.Application/Errors/ApplicationResult.cs`. Un código nuevo
  necesita su patrón allí.
- **Patrones ya asentados** que se reutilizan en vez de reinventarlos:
  - Concurrencia optimista por revisión o versión, con un mensaje de conflicto neutro que conserva lo
    escrito.
  - Tablas de solo inserción con triggers `INSTEAD OF UPDATE, DELETE` que lanzan `THROW`.
  - Comprobación de ámbito deny-by-default en cada caso de uso.
  - Auditoría en `eventos_auditoria`.
  - Cierre de evento común a Enfermería y Medicina en `ClinicalEventCloser`, con la regla de cada perfil en
    `ClinicalEventCloseRule`.
- **Nuevos orígenes del evento:** la vista de «propio» se decide con `Origin != ClinicalEventOrigin.CambioAuxiliar`
  (`_InformacionReunida`, `DetalleCambio`, `ReferralReportBuilder`). Un origen nuevo necesita su
  etiqueta, su rama en `CK_ea_origen` y `CK_ea_inicio`, y revisar `ScopedEventsFrom`. Todo código que
  inserte en `eventos_asistenciales` debe llamar también a `EventContextSnapshot.CaptureAsync` en la misma
  transacción (HIS-03, `0019`); si no, el evento sale en el Historial «Sin datos de contexto».
- **Cambiar una valoración ya cerrada:** desde `0020`, `TR_ve_guard` y `TR_vm_guard` solo lo permiten si
  antes se insertó en `valoraciones_*_correcciones` una fila con el mismo contenido, autor y hora
  (`actualizado_en`), usando el mismo parámetro de fecha en las dos sentencias. La comparación usa
  `INTERSECT`, que trata los `NULL` como iguales. Si se añade una columna de contenido a una valoración, hay
  que añadirla también a su tabla de correcciones y al `INTERSECT` del trigger.
- **Sin Python en esta máquina:** para ediciones en lote, usa Edit o `sed`, no scripts de Python.
- **Nuevos estados del evento:** añádelos también a `ClinicalEventStatusDisplay` (`EnfermeriaModels.cs`).
  Si no, la insignia muestra el nombre interno en inglés. Busca además los filtros por estado en los casos
  de uso y en las consultas (`grep` de los `ClinicalEventStatus.` vecinos). Con `EN_SEGUIMIENTO_MEDICO`,
  `ListMedicalIndications` habría ocultado las indicaciones de un evento que pasa de «con indicación
  pendiente» a seguimiento médico.
- **Comandos locales:** la solución está en `src/ResidApp.sln`, así que se ejecuta
  `dotnet test src/ResidApp.sln`. La app se levanta con `dotnet run --launch-profile http` desde
  `src/ResidApp.Web`. Con `--no-launch-profile` no carga los user-secrets y falla por falta de la cadena de
  conexión.
- **Quién puede leer o hacer algo:** antes de proponer una decisión de autorización, consulta la matriz de
  permisos del prototipo
  (`legado-cloudflare-final:docs/legado-cloudflare/docs/product/permissions/2026-09-06-matriz-permisos-seis-perfiles-v0.2.1.md`). En el
  bloque 1 del Historial se decidió un permiso nuevo para la línea temporal sin mirarla, y hubo que cambiar
  la decisión en el bloque 2, porque la matriz la da por ámbito.
- **`NULL` sin tipo en una consulta de Dapper:** un `NULL AS Columna` suelto llega como `int`, y Dapper no
  encuentra el constructor del record si el parámetro es `string?`. El caso de uso solo devuelve «No se ha
  podido completar la operación». Escribe `CAST(NULL AS NVARCHAR(…))`. En un test, `Assert.True(r.Ok,
  r.Error?.Message)` ayuda a llegar antes al fallo.
- **Suite lenta o con tiempos de espera:** en el bloque 1 del Historial, dos vueltas de la solución completa
  fallaron: la primera con 51 fallos (tiempos de espera de 30 s, y en `DatabaseTriggerTests` fallos
  inmediatos en cascada) y otra con 1. En esas vueltas las pruebas de integración tardaban de 40 s a 2 min en
  vez de 6 s. Cómo se descartó el código:
  - sin `xml_deadlock_report` en `system_health`;
  - la máquina tenía 1,3 GB libres de 15,7;
  - las pruebas de integración solas pasaron enteras en 10 s;
  - una vuelta completa muestreando `sys.dm_exec_requests` cada 2 s no encontró ningún bloqueo de más de
    0,5 s, y tardó 6 s;
  - las 3 vueltas siguientes pasaron en 5-10 s.

  Si vuelve a pasar, repite este diagnóstico antes de tocar código.

  El 2026-10-01 (bloque 1 de Administración) se repitió a lo grande: 188 y 52 fallos, todos «tiempo de espera durante
  la fase previa al inicio de sesión», con 1 GB libre y SQL Server con 267 MB en memoria. Había 13 nodos de MSBuild
  (unos 1,5 GB) que las compilaciones dejan vivos para reutilizarlos. `dotnet build-server shutdown` los cerró, dejó 2,1 GB
  libres, y las 6 vueltas siguientes (3 locales y 3 tipo CI) salieron limpias en 7-13 s. Antes de una tanda de vueltas,
  compila primero y lanza ese comando.
- **Interbloqueos entre tests:** los tres proyectos de test se ejecutan en paralelo contra la misma BD. Un
  `UPDATE` o una lectura por una columna sin índice recorre la tabla entera y puede provocar interbloqueos
  intermitentes. Pasó con `valoraciones_enfermeria.evento_id` y se resolvió con `IX_ve_evento` en `0011`.
  Toda columna por la que se filtre un `UPDATE` necesita un índice. Si un test falla solo a veces, ejecuta
  `dotnet test src/ResidApp.sln` varias veces y busca `xml_deadlock_report` en `system_health`: está en
  `sys.fn_xe_file_target_read_file('system_health*.xel', ...)`, con `sqlcmd -I`.
- **Una prueba que cambia miles de filas de una tabla compartida va en la categoría «Concurrencia» (2026-12-15).** La CI ejecuta esa categoría después y aparte. `ListasGrandesTests` sembraba y
  revocaba 4.300 perfiles en paralelo con las demás y tumbó hasta 18 pruebas ajenas con interbloqueos. No sirvió pedir la tabla entera (`TABLOCKX`: la espera crea cruces nuevos) ni escribir
  fila a fila (sin interbloqueos, pero los datos duran más y hacen lentas las pantallas que leen otras pruebas). En local, pasa la suite como la CI: primero `Categoria!=Concurrencia` y después
  `Categoria=Concurrencia`.
- **Sembrar cientos de filas de golpe puede tumbar a otra prueba, aunque sean de un centro propio (2026-12-16).** En una base recién creada SQL Server comprueba las claves ajenas de un `INSERT ... SELECT` grande
  recorriendo enteras las tablas a las que apuntan (`Merge Join` con `Clustered Index Scan`), con páginas de la tabla destino ya bloqueadas. Si tropieza con una fila a medias de otra transacción y esa transacción escribe
  después en la tabla destino, error 1205, también con `READ_COMMITTED_SNAPSHOT`. Fila a fila va directa a la suya (`Seek`) y no espera a nadie. Pasó con 501 eventos de auditoría (`AdministracionAuditoriaTests`) y el alta de un
  centro (CI de `main` tras el PR #644). La categoría «Concurrencia» no lo arregla: en esa tanda hay centros a medias a propósito durante segundos. Para reproducirlo, una sesión que inserte un centro con un
  identificador que ordene el primero, espere y escriba después en la auditoría. `ListasGrandesTests` siembra de golpe en tablas clínicas y de citas, pero no choca (medido: 5 vueltas en base nueva).
  Sus cuentas con varios centros sí chocaban, con 4.300 perfiles de golpe: 12 altas de centro canceladas en 8 vueltas desde una base nueva; sembradas cuenta a cuenta, ninguna en 16.
- **El índice no basta en una BD recién creada, como la de CI.** El plan se compila con las tablas vacías y
  recorre la clave primaria. Pasó en el CI de `0013`: dos guardados de valoración se bloqueaban en `PK_ve` a
  pesar de `IX_ve_evento`. Por eso las sentencias que leen o actualizan la valoración por evento dentro de
  una transacción de escritura llevan `WITH (FORCESEEK)`, y un `UPDATE` con esa pista se escribe
  `UPDATE v ... FROM tabla v WITH (FORCESEEK)`.
- **Las lecturas de un disparador de solo `INSERT` también interbloquean (script `0117`, 2026-11-25).** `TR_aup_reglas` leía por `id` y por
  `ausencia_id` y, con `READ_COMMITTED_SNAPSHOT` apagado, dos altas de personas distintas se esperaban entre sí. Remedio: filtrar toda lectura por
  centro y residente y `WITH (FORCESEEK (<índice> (columnas)))`. Se reproduce siempre con una prueba que haga el ciclo completo con varias personas a la vez.
- **`FORCESEEK` sin nombrar el índice no basta con una desigualdad (script `0126`, 2026-12-04).** `WHERE x.unidad_id = @u AND x.id <> @id WITH (FORCESEEK)` lo cumplía
  «buscando» por la clave primaria en dos tramos (menor y mayor que `@id`), que es leer la tabla entera: dos altas de unidades a la vez se interbloqueaban. Con una
  desigualdad se nombra el índice: `WITH (FORCESEEK (UX_tsu_numero (unidad_id)))`. Lo delata el grafo de `system_health`: la espera es en la clave primaria y no en el
  índice por el que se quería buscar.
- **`FORCESEEK` dentro de una función en línea puede dejar sin plan la consulta que la aplica a muchas filas (script `0127`, 2026-12-05).** `fn_intervalos_dia` llevaba
  `FORCESEEK (IX_rli_residente (residente_id))`; en un disparador (una fila de `inserted`) iba bien, pero `CROSS APPLY` a cada residente del centro dio el error 8622
  («could not produce a query plan because of the hints») solo en una base recién creada: el optimizador convirtió el `APPLY` en un `JOIN` según las estadísticas.
  En una función que se aplica por filas, el índice se indica con `INDEX (...)`, que nunca deja sin plan. Lo enseña la suite contra una base recién recreada, no una usada.
- **En local las funcionales corren como dueño de la base; en la CI, como `residapp_app` (PR #511, 2026-12-05).** Una consulta nueva de la aplicación que leía la vista
  `zonas_vigentes_centros` (denegada a la aplicación desde el `0110`) pasó en local y tumbó nueve funcionales en la CI: la seguridad por filas y los `DENY` no se aplican al
  dueño. Si una consulta nueva de la aplicación toca una tabla o vista que no leía antes, repite las funcionales con el usuario limitado: contenedor de SQL Server 2022,
  scripts aplicados, `database/seguridad/crear_usuario_aplicacion.sql` y `RESIDAPP_TEST_APP_CONNECTION_STRING` con `residapp_app` (las contraseñas, generadas en un fichero,
  nunca en el chat). La zona del propio centro la lee la aplicación de `zonas_centro` y `zonas_horarias`, como `SqlCenterTimeZones`; las funciones y los disparadores sí
  usan la vista, por la cadena de propiedad.
- **Toda base de pruebas lleva `READ_COMMITTED_SNAPSHOT` encendido, como Azure (2026-12-16).** La CI, `tools/recrear-bd-pruebas.ps1` y las bases locales ya lo tienen; una base temporal hecha a mano lo necesita
  también (`ALTER DATABASE ... SET READ_COMMITTED_SNAPSHOT ON`). Apagado, la concurrencia falla distinto: una regla de disparador sin bloqueo previo acaba en error 1205 y en Azure deja pasar los dos cambios, y leer una
  lista mientras otro escribe da interbloqueos que en Azure no existen. Encendido, una lectura normal no espera a una fila bloqueada: una prueba que necesite que espere lo pide solo para la tabla de esa fila,
  con `WITH (READCOMMITTEDLOCK, FORCESEEK)` (`CitasExternasFamiliaEncargosTests.WaitingForArrangementLocks`), y comprueba antes que, sin el bloqueo, esa misma lectura funciona.
  **No envuelvas la lectura entera en una transacción `REPEATABLE READ`:** retiene todo lo que lee y, en una base recién creada, recorre tablas enteras; así chocaba con quien anonimizaba a un familiar
  de otro centro. **Ni provoques el fallo con un `CommandTimeout` corto:** en el arranque de la suite, preparar una consulta larga tarda hasta 2 s sin que nada la bloquee, y un interbloqueo sale como tiempo agotado
  porque SQL Server los busca cada 5 s. `SET LOCK_TIMEOUT` cuenta solo la espera por bloqueos y da el error 1222, que la prueba puede exigir.
  **Se enciende después de aplicar los scripts, no al crear la base:** encendido antes, cambian los números internos de las restricciones y, si un dato incumple dos, SQL Server nombra la otra
  (`RegresoEsquemaTests.Cada_funcion_tiene_su_interruptor_…` espera `CK_rfc_funcion` y salía `CK_rfc_confirmaciones`; comprobado con seis bases nuevas).
- **`HOLDLOCK` sobre una tabla casi vacía interbloquea a personas distintas, también en Azure (script `0118`, 2026-11-25).** Leer «la última versión» con
  `WITH (UPDLOCK, HOLDLOCK)` reserva un tramo del índice que abarca a otros. Si antes ya se bloquea la fila del residente, sobra: basta
  `WITH (FORCESEEK (...))` en la consulta y en el disparador. **Una base local usada no lo enseña:** hay que lanzar la prueba de varias personas a la vez
  contra una base recién creada, y que sea la primera que toque esa tabla.
- **`FORCESEEK` por una columna que solo admite un valor deja el disparador sin plan (script `0135`, 2026-12-15).** `CK_mc_modulo` solo permite `DICTADO_VOZ`; dentro del disparador SQL Server da por
  sabido el módulo, y exigirle buscar también por él da el error 8622: no se guarda nada. Se nombra solo lo anterior a esa columna: `FORCESEEK (UX_mc_numero (centro_id))`. La misma consulta suelta no falla.
- **Borrar una fila con `ON DELETE CASCADE` bloquea también filas vecinas del índice de la tabla hija (2026-12-15),** aunque el plan vaya por el índice y también con `READ_COMMITTED_SNAPSHOT`: dos personas que
  guardan cosas distintas se pueden interbloquear. Lo delata el grafo: `RangeS-U` en el índice de la tabla hija, pedido por el `DELETE` de la madre.
- **Una prueba de guardados a la vez se comprueba también sin el arreglo, y mirando el mensaje (2026-12-15).** `GuardadosALaVezTests` fallaba por un error suyo y parecía demostrar el interbloqueo.
- **Un interbloqueo que va y viene puede depender del plan (2026-12-16).** El borrado en cascada del Barthel de un borrador recorría `basales_borrador_barthel_items` entera con la tabla casi vacía y, con más filas, iba
  directo por `UX_bdbi_item`: chocaba en una base nueva y no en una usada. Mira el plan en las dos (`SET SHOWPLAN_TEXT ON`) antes de dar por bueno que ya no pasa. `OPTION (LOOP JOIN)` también alcanza a la cascada, donde no se
  puede poner `FORCESEEK`: 9 choques de 20 recorriendo la tabla, 0 de 20 con él.
- **Si una fila incumple dos `CHECK`, no exijas cuál nombra el error (2026-12-16).** Depende del `object_id` de cada restricción, que cambia de una base nueva a otra: la prueba pasa en unas y falla siempre en otras.
- **Un interbloqueo que depende de la página se reproduce a mano (script `0124`, 2026-12-03).** El de la reserva de avisos no salía con pruebas en paralelo:
  hacía falta que el alta de un familiar metiera su vínculo justo en la página de `residentes_familiares` que la reserva tenía bloqueada. Receta, en una base
  temporal llena con la integración: (1) `ALTER INDEX ... SET (ALLOW_ROW_LOCKS = OFF)` en las dos tablas, para que SQL Server bloquee por página como hizo en la
  CI (por fila no se cruzan); (2) una sesión abre una transacción, inserta en la primera tabla y espera unos segundos; (3) otra lanza la reserva; (4) mientras
  espera, `sys.dm_tran_locks` dice qué página tiene; (5) la primera sesión inserta en la segunda tabla con un identificador pegado al de una fila de esa página
  (cambiando solo el primer grupo del GUID, el menos significativo al ordenar) y que no sea la primera de la página, que cae en la anterior. `sys.fn_PhysLocFormatter(%%physloc%%)`
  da la página de cada fila. Y **la prioridad de interbloqueo que se pone dentro de un procedimiento se ve en `sys.dm_exec_requests.deadlock_priority`**, no en
  `sys.dm_exec_sessions`, que sigue mostrando la de fuera.
- **`NOT EXISTS (...) OR EXISTS (...)` sobre la misma tabla no usa el índice (script `0125`, 2026-12-03).** En `fn_familiares_con_acceso` hacía que el cálculo
  de avisos recorriera `invitaciones_acceso` (413.000 lecturas, el 95 %) y `familiares` por cada vínculo, y de ahí el interbloqueo del `0124`. Se escribe como
  una sola subconsulta: `ISNULL((SELECT MAX(CASE WHEN ... THEN 0 ELSE 1 END) FROM ... WHERE ...), 1) = 1`. Para encontrarlo: los `Scan` del plan en caché
  (`sys.dm_exec_procedure_stats` y `sys.dm_exec_query_plan`, contando ejecuciones estimadas) y `SET STATISTICS IO ON`. `WITH (FORCESEEK)` en `familiares` empeoró
  (30 s) y en toda la función no compila (error 8622). Antes de cambiar una función así, comparar el resultado del cálculo en varios días con la versión anterior.
- **Cómo reproducir el CI en local:** crea una BD nueva, aplica solo los scripts, sin seed, y ejecuta
  `dotnet test` en Release con `RESIDAPP_TEST_CONNECTION_STRING` apuntando a ella. Hazlo varias veces, con una
  BD nueva en cada vuelta. Los logs del pipeline piden autenticación y `gh` no está instalado. Una vuelta, en
  Git Bash (compila antes con `dotnet build src/ResidApp.sln -c Release`):

  ```bash
  db=ResidAppCi1
  sqlcmd -S ACER-ORLANDO -E -C -b -Q "IF DB_ID('$db') IS NOT NULL BEGIN ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]; END; CREATE DATABASE [$db]"
  SQL_SERVER=ACER-ORLANDO SQL_DATABASE=$db SQLCMD_EXTRA=-C bash database/aplicar-scripts.sh > /dev/null
  sqlcmd -S ACER-ORLANDO -E -C -b -Q "ALTER DATABASE [$db] SET READ_COMMITTED_SNAPSHOT ON"
  RESIDAPP_TEST_CONNECTION_STRING="Server=ACER-ORLANDO;Database=$db;Integrated Security=True;MultipleActiveResultSets=true;TrustServerCertificate=True" \
    dotnet test src/ResidApp.sln --no-build -c Release
  sqlcmd -S ACER-ORLANDO -E -C -Q "ALTER DATABASE [$db] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [$db]"
  ```

  No la solapes con otra carga sobre SQL Server (aplicar el seed, la app con curl, otra compilación): el
  2026-09-30 una vuelta que coincidió con la aplicación del seed a la base local tardó 1 min 13 s y dio 3
  fallos en tests no relacionados; las tres siguientes, sin nada en paralelo, salieron limpias.
- **Una prueba funcional que falla solo en la CI, con un 500 al abrir una pantalla (2026-11-26, PR #436):** las copias de la aplicación que arrancan las pruebas
  agotaban los vigilantes de ficheros de Linux (inotify, un tope por usuario); `VigilantesDeFicheros.cs` los sustituye en las pruebas por consultas periódicas.
  En Windows no se ve, y en la imagen Docker `mcr.microsoft.com/dotnet/sdk` tampoco, porque ya trae `DOTNET_USE_POLLING_FILE_WATCHER=true`. El registro de la CI
  no guarda los errores de la aplicación: para verlos, reprodúcelo en contenedores Linux.
- **Un 410 («ya no existe») sin `Cache-Control` se queda en el navegador para siempre (2026-11-27):** Chrome lo da por válido sin límite y lo sirve también al llegar por una redirección, sin preguntar al servidor. Así, a quien vio una vez «Esta invitación ya no vale» antes del 2026-11-04 (cuando las páginas pasaron a pedir `no-store`) las invitaciones nuevas le seguían fallando en la ventana normal, y en la privada no. Señales: en incógnito funciona, recargar lo arregla y el servidor no recibe la segunda petición. Lo vigila `LaPaginaDeLaInvitacionQueYaNoVale_NoSePuedeGuardarEnElNavegador`. Las pruebas por HTTP y un navegador recién abierto no lo ven: para reproducirlo hay que visitar primero la página de error en el mismo navegador.
- **Estado de un push en GitHub:** busca su run con `.../actions/runs?head_sha=<sha completo>`; la lista con
  `per_page=1` a veces devuelve un run antiguo. Después, `.../actions/runs/<id>/jobs` da la conclusión de
  `build-and-test` y `deploy`.
- **`sqlcmd` y los índices filtrados:** un `UPDATE` manual sobre una tabla con índices filtrados (como
  `permisos_perfil`) falla con «SET options have incorrect settings: 'QUOTED_IDENTIFIER'» si no se lanza con
  `sqlcmd -I`. Los scripts ya lo llevan (`aplicar-scripts.sh` usa `-I`).
- **Filtros por GET:** un valor mal formado en la URL (por ejemplo `basal=xyz` en un enum) deja un error de
  enlace de modelo en inglés en `ModelState`, que sale en el `asp-validation-summary`. En una acción de lista
  que solo filtra, `ModelState.Clear()` al empezar lo ignora (ver `Residentes`).
- **Buscar sin acentos:** `CultureInfo.InvariantCulture.CompareInfo.IndexOf(texto, busqueda,
  CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace)` funciona igual en Windows y en Linux con ICU
  (probado en Azure: «DÓS» encuentra «Dos»). No actives `InvariantGlobalization`, o dejaría de ignorarlos.
- **Recorrido con curl de un escalado:** Enfermería `RegistrarEvento` (`ResidenteId`, `OperacionId`,
  `Observacion`, `Clasificacion`) → `EmpezarValoracion` (`eventoId`, `revision`) → `Valoracion` (`Form.*`, con
  `Form.Revision` de la página) → `Escalar` (`Form.EventoId`, `Form.Revision`, `Form.Motivo`). Medicina
  `EmpezarValoracion` → `Valoracion` (`Form.HallazgosExploracion`, `Form.Valoracion`) → `Cerrar`
  (`Form.OperacionId`, `Form.Comunicacion=NoComunicar`). Lee cada revisión de la página anterior: sube en
  cada paso.
- **Acentos con curl en Git Bash:** `--data-urlencode` recibe los argumentos en Latin-1, así que «ó» llega
  como `%F3` y ASP.NET lo guarda tal cual. Un navegador envía UTF-8 y se guarda bien. En pruebas con curl,
  escribe los acentos ya codificados en UTF-8 (`--data "Form.Motivo=Desaturaci%C3%B3n"`).
- **Razor:** dentro de un bloque `@if`, el texto que sigue a una etiqueta vacía (`<br />Texto`) se interpreta
  como C#. Envuélvelo en un `<span>`.
- **Vistas comunes a dos perfiles:** en una vista parcial, `asp-action` sin `asp-controller` apunta al
  controlador en curso. Así, `Shared/_ProtocoloUrgente` sirve a Enfermería y a Medicina sin pasarle el
  controlador.
- **`CHECK` antes que el trigger:** en un test de BD que fuerza un estado prohibido, un `CHECK` de la fila
  (como `CK_ea_inicio_medico`) salta antes que `TR_ea_transition_guard` y cambia el mensaje esperado.
- **Cultura en Azure:** el contenedor Linux de la Web App corre con la cultura invariante (fechas
  `MM/dd/yyyy`), y Windows con la del usuario. Por eso la cultura `es-ES` se fija en `Program.cs`, y en local
  no se nota si falta. Además, `es-ES` no formatea igual en los dos sistemas:
  - con ICU (Linux) es `d/M/yyyy H:mm`;
  - con Windows es `dd/MM/yyyy HH:mm`.

  Por eso los patrones cortos se fijan a mano. El primer intento (`21b293f`, run 36579577575) no los fijaba,
  y su test falló en el CI por esa diferencia. Cualquier aserción sobre texto formateado debe probarse
  también en Linux:
  - `docker run --rm -v <repo>:/repo:ro mcr.microsoft.com/dotnet/sdk:10.0`, copiando el repo dentro del
    contenedor y quitando `bin` y `obj`;
  - `LocalizationTests` no necesita BD.
- **PDF (QuestPDF desde 2026-11-15; lo que sigue describe PDFsharp-MigraDoc 6.2.4, MIT, y solo sigue valiendo la fuente incrustada y la hora local):**
  - en Linux (Azure y CI), PDFsharp no lee fuentes del sistema y lanza una excepción sin un `IFontResolver`
    propio;
  - la fuente Liberation Sans (OFL, con su licencia en `Infrastructure/Pdf/Fonts/OFL.txt`) va incrustada
    como recurso y la resuelve `ReferralReportPdfRenderer`, así que el PDF sale igual en Windows y Linux;
  - las horas del PDF se escriben con formato fijo en la hora local del servidor.
- **Idempotencia antes que las reglas de unicidad:** si un caso de uso rechaza «ya existe» antes de llegar
  al repositorio, repetir la misma operación da error en vez de devolver su resultado. La regla de «uno por
  evento» va en la BD, después de consultar `operaciones_idempotencia` (como en `ReferralWriter.SignAsync`).
- **Campos ocultos tras un POST:** `asp-for` pinta el valor enviado (ModelState) y no el del modelo. Para
  una revisión o una huella que el servidor actualiza al volver a mostrar la vista, escribe `value="@..."`
  explícito (ver `Shared/_Derivacion`).
- **`ListScopeResidents` es una puerta clínica, no solo un listado:** `FindScopeResident` lo reutiliza, y de él dependen la
  ficha, la línea temporal, el contacto de urgencia y el basal de Enfermería y Medicina (`EnfermeriaBasalController.ResolveAsync`
  pasa el perfil activo). No lo abras a otro perfil para obtener una lista de residentes: haz un caso de uso propio que exija ese
  perfil y llame al directorio (como `DireccionApplicationService.ListResidentsAsync`). Lo comprueba
  `Residentes_OtrosPerfilesNoEntran_YDireccionSigueSinLaFichaDeEnfermeriaNiMedicina`.
- **Desplegable que conserve la elección tras un POST:** usa `asp-items` con `SelectListItem` (como `Residents/Create`). Con
  `<option>` escritos a mano dentro de un `<select asp-for>`, la opción enviada no salía marcada como `selected`.
- **Consulta auditada de basal sin basal firmado:** `SqlBaselineRepository.ReadAsClinicalDirectionAsync` evalúa primero la
  autorización (`@Authorized`) y solo entonces audita cada versión. Sin autorización lanza `CLINICAL_DETAIL_READ_NOT_AUTHORIZED`,
  como el prototipo; autorizado y sin basal devuelve una lista vacía, sin auditoría, y la pantalla dice que no hay basal (desvío
  deliberado del prototipo, que denegaba también este caso). Para ver versiones hace falta un residente con basal, como «Residente
  Integrado Uno» de la semilla.
- **Verificación manual con curl:** una cuenta con un solo ámbito se autoselecciona, y
  `ProfileScope/Select` redirige. Sigue las redirecciones con `-L`. Guarda cada página con formulario en un
  fichero y lee de él el token, la revisión y el `OperacionId`. En la prueba en Azure del evento propio, una
  captura en variable salió vacía y la indicación se envió sin revisión: la app la rechazó sin guardar nada,
  pero hubo que repetirla.

- **Dapper con registros posicionales (`record Fila(...)`): la columna nueva va en el mismo sitio que en el `SELECT`.** Dapper empareja el
  constructor por el orden y el tipo de las columnas, no solo por el nombre: al añadir `hora_prevista` (script `0106`) al final del registro y a
  mitad del `SELECT`, la lectura de supervisión fallaba y cuatro pruebas de integración se caían con un `NullReferenceException` lejos del
  origen. Pon el campo nuevo del registro justo donde sale la columna.
- **Un `UPDATE` legal que reescribe una columna protegida por `TR_im_guard`** (por ejemplo `indicaciones_medicas`) se prueba con el cambio de
  estado válido más la columna tocada: la guardia debe rechazarlo, y el mismo cambio sin tocarla debe pasar (`MedicinaApplicationServiceTests`).
- **No lances `dotnet test` mientras hay otra suite en marcha en segundo plano**: reconstruye los mismos `bin` y da fallos falsos. Tampoco desde otra copia de trabajo (`.claude\worktrees`) en el mismo equipo: los `bin` son distintos, pero la memoria y SQL Server son los mismos (2026-11-25: con las dos a la vez, las funcionales tardaron 7 minutos y medio en vez de uno o dos y fallaron 3, que no se repitieron; causa sin confirmar). Guarda la salida de la pasada que falle.
- **Las copias de la aplicación que arrancan las pruebas se quedaban en memoria (2026-12-25).** Una pasada funcional arranca cerca de 700 (`WithWebHostBuilder`) y su proceso llegaba a 8,8 GB, a veces a 10,5; ahora se queda entre 3,2 y 3,4. Cerrarlas no bastaba: las sujetaban tres temporizadores (límite de peticiones, vigilancia de ficheros estáticos y `HttpClient`) y la lista donde ASP.NET las guarda (`SoltarAlParar` y `WebAppFactory.DisposeCopies`). Una clase nueva que cree copias lleva `public void Dispose() => factory.DisposeCopies();`. Si falla `CopiasEnMemoriaTests`, algo nuevo las sujeta: se encuentra sin instalar nada, recorriendo por reflexión las referencias desde los campos estáticos y desde `TimerQueue.Instances` hasta un `WeakReference` de la copia. Dos suites funcionales a la vez deberían caber, pero no se ha probado.
- **SQL Server local (`ACER-ORLANDO`), revisado el 2026-12-25.** Memoria entre 3 y 8 GB (`min` y `max server memory`), «Bloquear páginas en la memoria» para su cuenta de servicio y `ResidApp` en recuperación simple. Medido en siete pasadas funcionales completas, sin otra suite a la vez: usa menos de 3 GB, no espera por memoria, hilos ni preparación de consultas y ninguna prueba falla por tiempo de espera, tampoco al arrancar en una base recién creada. Ese mismo día, con dos suites a la vez, la RAM libre bajó a 0,5 GB, SQL Server redujo su objetivo a 1,5 GB y hubo esperas de un minuto y sesiones cortadas (error 596). Si vuelve a pasar, mira primero la RAM libre y los `testhost.exe`, y después `committed_target_kb` en `sys.dm_os_sys_info` y los `RING_BUFFER_RESOURCE_MONITOR` de `sys.dm_os_ring_buffers`. Analizado y sin motivo para tocarlo: paralelismo, `tempdb`, confirmación en disco e intercalación.
- **Una base temporal para pruebas necesita la marca de entorno** además de `database/aplicar-scripts.sh`: `sqlcmd … -d <base> -I -f 65001 -i database/seed/entorno_desarrollo.sql`. Sin ella `Modulos:ActivarTodos` no activa nada y fallan 8 pruebas de `DictadoCambioTests` con 404. Las pruebas van a esa base con `RESIDAPP_TEST_CONNECTION_STRING`.
- **`HOLDLOCK` en una lectura de tabla de solo añadir da interbloqueos si ya hay una fila padre bloqueada (citas externas, 2026-11-20).** `WITH (UPDLOCK, HOLDLOCK)` toma bloqueos de rango sobre el índice único; con las tablas vacías, citas vecinas comparten el mismo hueco y se bloquean entre sí (`RangeS-U` contra `RangeI-N`). Si la acción ya bloquea la fila de su cita con `UPDLOCK` y un índice único decide quién gana, basta `UPDLOCK`. Para encontrarlo: la receta «Cómo reproducir el CI en local» con `--filter FullyQualifiedName~<clase>` (2 minutos por vuelta en vez de la suite entera) y `database/diagnostico/interbloqueos_recientes.sql`; si la CI imprime la tabla de grafos vacía, es que `system_health` aún no la había volcado: reprodúcelo en local. Una prueba de regresión que falla solo en una base nueva (`CitasExternasFamiliaActuaEstresTests`) no se ve en la base de pruebas habitual.
- **Las pruebas que leen `eventos_auditoria` llevan `WITH (NOLOCK)` (2026-10-12).** La tabla solo crece y otras pruebas escriben en ella a la vez: sin esa pista, la
  lectura de la prueba sale como víctima de un interbloqueo.
- **La aplicación no reintenta ante el error 1205, a propósito (decidido el 2026-10-12).** `ApplicationResultRunner` lo devuelve como «No disponible». Un reintento
  general ahí no es seguro: varios casos de uso encadenan llamadas a repositorios que son transacciones distintas (`ReadDirectionBaseline` audita y después lee) y
  repetirlo todo duplicaría la fila de auditoría. Solo valdría un reintento dentro de un repositorio, sobre una transacción única; si aparece un interbloqueo en
  producción, `database/diagnostico/interbloqueos_recientes.sql` dice qué sentencias chocan y se reintenta solo ahí.
