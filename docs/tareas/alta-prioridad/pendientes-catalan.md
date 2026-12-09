# La aplicación en catalán y castellano: traspaso

**Estado a 2026-11-20: propuesta de Orlando, sin ADR ni código. CJ contestó las 9 preguntas del documento `docs/pendientes-cj/app-catalan-castellano-cj.html` (bajadas el 2026-11-20; resumen en el apartado 3 bis).** **Actualización 2026-11-24:** lectura del DPO hecha (`docs/privacidad/app-catalan-castellano-lectura-dpo.md`, borrador por validar) y siete decisiones de Orlando tomadas (apartado 6 bis). Falta el ADR, las decisiones 2 y 3 del apartado 6 (prioridad y módulo base) y la validación experta; todavía no se construye nada.

**Actualización 2026-12-09:** Orlando decide que el mecanismo admita **más de dos idiomas activos** (apartado 9), aunque solo se traducen `es` y `ca`. Inglés: para familias de centros en España y Cataluña, después del catalán; para un mercado futuro, ADR propio. El ADR 0018 sigue como propuesta.

## 1. Qué se quiere (Orlando, conversación del 2026-11-19)

- **Toda la aplicación de los centros en castellano y catalán desde el primer uso en Cataluña.** Cada persona elige el idioma de su pantalla (cómo y dónde se guarda: apartado 5, sin decidir).
- **Plataforma queda fuera** (la parte con la que ResidApp opera el servicio; no es personal de un centro): sigue solo en castellano.
- **Nadie está obligado a escribir ni a dictar en catalán.** Lo que escribe o dicta el personal no se traduce.
- **Todo lo que sirve al personal y a su adiestramiento, en catalán**, y en especial **el Manual** (será la referencia y la ayuda en producción). Eso incluye la Guía por perfil, el Flujo de trabajo, «Acceso y sesión» y las guías de pruebas, es decir, todo lo registrado en `.claude/documentacion-usuario.json`.
- **Todo lo que se imprima o salga en PDF sale en el idioma elegido** en la aplicación.
- Para los términos clínicos se consultan diccionarios (apartado 7) y los revisan personas de cada perfil; los valores clínicos no se tocan.

**Choque con lo vigente:** el [ADR 0013](../../decisiones-arquitectura/0013-portal-familiar-dos-idiomas.md) (aceptado el 2026-10-30) deja la parte profesional **fuera de alcance**, y la landing catalana y el correo en catalán avisan de que la aplicación está en castellano. Nada de eso se toca todavía: el ADR se reescribe (o se sustituye por uno nuevo) tras la respuesta de CJ y la consulta al DPO (apartado 3, paso 6). **Lo que ya vale de ese ADR:** el valor cerrado `es`/`ca`, no inferir el idioma (ni por nombre, IP o `Accept-Language`), el parámetro `?idioma=` que nunca escribe en la cuenta y la cookie solo de idioma en las pantallas de entrada.

## 2. Tamaño (medido el 2026-11-19 en el repositorio)

| Qué | Medida |
|---|---|
| Vistas Razor | 262 ficheros, unas 23.300 líneas (Administración 6.150; Manual en `Home` 2.420; Enfermería 1.840; Medicina 1.480; Dirección 1.380; Portal Familiar 1.050) |
| Controladores | unas 12.500 líneas (mensajes de error y de confirmación) |
| Guía por perfil | 9 ficheros JSON, unas 5.000 líneas |
| PDF | 2 ficheros con QuestPDF más el bloque de impresión del `_Layout` |
| Textos totales | **6.000 a 9.000** (estimación mía, no medida; el Portal Familiar y la entrada eran 300 a 400) |

Además de las vistas: textos en capas internas (`ApplicationResult` y los errores), enums de los `<select>`, catálogos en base de datos (tipos de comunicado, equipos), correos (ya previstos por idioma, ADR 0012), página `Offline` y `sw.js`.

## 3. Cuando CJ conteste (en este orden)

1. `git fetch` y mira `origin/main` y los PR abiertos (otras sesiones lo cambian). Comprueba que el PR #338 está desplegado en Azure dev y que CJ ha podido abrir el documento (la app le manda un correo al desplegar; no se ha verificado).
2. Orlando te avisa del correo «CJ ha respondido…». Baja las respuestas con `tools/respuestas-cj.ps1` (no leas ni imprimas la clave; ver `docs/pendientes-cj/README.md`) y lee `respuestas-cj-local/app-catalan-castellano-cj.respuestas.json`. **No rellenes lo que falte y no copies sus comentarios a ningún fichero del repositorio (es público).**
3. Qué decide cada respuesta:

   | Pregunta | Qué decide |
   |---|---|
   | 1.1 | Regla de desempate del glosario: forma oficial o forma de uso |
   | 1.2 | Cómo se escriben los títulos de las escalas con nombre propio (Barthel y otras) |
   | 1.3 | Lista de lo que no se traduce (términos, siglas, escalas, fármacos); es el arranque del glosario |
   | 2.1 | Quién revisa las pantallas en catalán (CJ, personas de cada perfil, traductor externo) |
   | 3.1 | Quién revisa el Manual y las guías |
   | 3.2 | Si CJ revisa cada plantilla de PDF o solo las clínicas o legales |
   | 3.3 | Si un informe en catalán con notas en castellano lleva aviso de idioma mixto |
   | 4.1 | Cuánto personal trabajaría en catalán (demanda real; no cambia lo propuesto) |
   | 4.2 | Qué área va primero |

4. Escribe las notas de ingeniería en `docs/pendientes-cj/app-catalan-castellano-cj.notas.json` (públicas: sin comentarios de CJ ni datos personales). Al desplegarlas, CJ recibe un correo.
5. **Pregunta a Orlando, de una en una (`AskUserQuestion`), lo que es suyo** (apartado 6).
6. **Consulta a `dpo-residapp` antes de tocar el ADR** (regla de `CLAUDE.md`), con las preguntas del apartado 4. Su borrador va en `docs/privacidad/` y lo valida una persona.
7. Reescribe el ADR 0013 (o escribe uno nuevo y marca el 0013 como sustituido en lo que cambie) y actualiza `docs/INDICE.md` y la landing (`docs/tareas/futuro/landing-textos-borrador.md`, fila Q9, y `pendientes-landing.md`).
8. Plan de construcción en PR pequeños (apartado 5) y consulta a `doc-usuario-residapp` y a `qa-revisor-residapp` en cada bloque.

## 3 bis. Respuestas de CJ (bajadas el 2026-11-20) y aclaración de Orlando

Las respuestas viven en el servidor (`respuestas-cj-local/app-catalan-castellano-cj.respuestas.json`, ignorada por git); aquí solo lo que decide cada una, sin sus comentarios.

| Pregunta | Respuesta de CJ | Qué implica |
|---|---|---|
| 1.1 | La forma oficial por defecto, con una lista de excepciones que se le irán pidiendo | El glosario parte de la forma oficial (TERMCAT, DEMCAT) |
| 1.2 | Se traduce la parte genérica y se deja el nombre propio («Índex de Barthel») | Regla para Barthel y las demás escalas con nombre de persona |
| 1.3 | Dio una lista de siglas y términos que se dicen siempre igual | Arranque del glosario de lo que no se traduce: **léela en el fichero local** (no se copia aquí) |
| 2.1 | Revisa él y busca además a personas del centro de distintos perfiles | Quién revisa las pantallas; falta decidir si hay traductor externo (apartado 6, punto 1) |
| 3.1 | Las mismas personas que revisan las pantallas | Quién revisa el Manual y las guías |
| 3.2 | Solo las plantillas de PDF con texto clínico o legal | Alcance de su revisión de PDF |
| 3.3 | Es aceptable un informe en catalán con notas en castellano | Sin aviso de idioma mixto por su parte (el DPO lo confirma, apartado 4, punto 4) |
| 4.1 | No lo sabe; da su impresión por perfiles (en el comentario) | No cambia lo propuesto |
| 4.2 | Medicina, Administración y Dirección primero | Orden de las áreas del personal (apartado 5, orden orientativo) |

**Aclaración de Orlando (2026-11-20) sobre la 4.2:** el comentario de CJ de que no sacaría una versión incompleta se refiere a **producción**, no al estado actual de desarrollo. CJ **está de acuerdo con el plan por fases**: en desarrollo se entrega por áreas completas; a producción no sale con áreas a medias.

## 4. Preguntas ya preparadas para `dpo-residapp`

1. **Idioma del personal.** ¿Es el mismo dato personal que el de las familias (valor cerrado, no inferido, solo lo cambia la propia persona o Administración como rectificación)? Sin sugerencia agregada a nadie: ¿cambia algo respecto a la lectura del 2026-10-29 (`docs/privacidad/portal-familiar-dos-idiomas.md`)? ¿Conservación, registro de actividades e información al personal?
2. **Pantallas de entrada compartidas** por personal y familias: la cookie de idioma y el parámetro `?idioma=` siguen la regla del ADR 0013; ¿algo más cuando es personal?
3. **PDF e impresión en el idioma elegido.** Si un mismo documento clínico puede salir en dos idiomas, ¿hay que fijar cuál es el que vale o dejar constancia en el documento? ¿Qué pasa con los textos legales y de privacidad en catalán (quién los revisa y cuál prevalece si discrepan)?
4. **Notas del personal en un idioma distinto al del documento** (3.3 del documento de CJ): ¿hace falta algún aviso por transparencia o por exactitud?
5. **Traducir con ayuda de IA durante el desarrollo** textos fijos de la interfaz (no hay datos de nadie): confirmar que no choca con el ADR 0011, que solo regula funciones del producto.
6. **Derechos lingüísticos** en Cataluña (ya abierto: `docs/privacidad/portal-familiar-dos-idiomas.md`, punto 4 de «A verificar»): ¿obligan a la residencia a atender en catalán a residentes y familias? Cambia el peso de la petición.
7. **Catálogos en base de datos** que se muestran en pantalla (tipos de comunicado, equipos): nombres en dos idiomas; ¿alguna cautela?
8. **Autoridad de control** (AEPD o APDCAT) según el centro piloto, ya abierto: revisar si cambia con un centro en Cataluña.

## 5. Propuesta técnica (de ingeniería, **no decidida**)

- **Un solo punto que decide el idioma de cada petición.** Plataforma siempre en castellano. Personal y familias: idioma de la cuenta; si no lo ha elegido, el del centro; antes de entrar, selector, parámetro o castellano (ADR 0013, punto 4).
- **Ficheros de traducción por área** (recursos de .NET o JSON) con **castellano como respaldo por clave**. La prueba de «los dos ficheros tienen las mismas claves» se exige solo en las áreas ya marcadas como traducidas, para poder entregar por áreas sin dejar nada a medias en una pantalla.
- **Fechas y números:** hoy `Program.cs` fija `es-ES` aunque el servidor sea otro (líneas 443 a 450). Decidir si en catalán se usa `ca-ES` (fechas como «19 de novembre de 2026»). Hay que probarlo, también en el contenedor Linux de Azure.
- **Textos fuera de las vistas:** mensajes de controladores, de `ApplicationResult` y de la capa de aplicación, enums de `<select>` y catálogos. Cada uno necesita una clave, no un texto fijo.
- **PDF (QuestPDF) e impresión del navegador** reciben el idioma de la persona que los saca. `PdfBranding.AddHeader` y el bloque de impresión del `_Layout` incluidos.
- **Manual y guías:** dos versiones de cada documento registrado en `.claude/documentacion-usuario.json`; el registro, el sello «Revisado para ResidApp vX.Y», el `data-version` y `GuiaDerivaTests` hay que pensarlos por idioma. Se escriben **a la vez que las pantallas de su área**, no al final.
- **Orden orientativo:** (1) mecanismo, entrada y Portal Familiar (pasos 1 y 2 del ADR 0013); (2) campo de la cuenta, selector y idioma del centro (script nuevo, siguiente número libre al empezar; hoy el `0105` está en uso en la rama de citas externas, comprueba `origin/main`); (3) correos por idioma (ADR 0012); (4) las áreas del personal en el orden de la respuesta 4.2, con su Manual y guía; (5) PDF. La sugerencia al personal del ADR 0013 (punto 5) queda en pausa mientras el DPO real no la apruebe.
- **Glosario:** un fichero versionado con cada término, su traducción, la fuente (TERMCAT, DEMCAT u otra) y quién lo revisó. Los términos clínicos los valida CJ o la persona que él indique.

## 6. Decisiones que son de Orlando (se preguntan de una en una)

1. **Quién revisa el catalán:** el ADR 0012 dice ingeniería más traductor externo y el ADR 0013 dice CJ. El documento de CJ pregunta a CJ; queda decidir si hay traductor externo y quién lo paga.
2. **Prioridad frente al resto:** el PR 6 de citas externas y el hito 0.5.0 ya están cerrados (comprobado el 2026-11-24). Queda decidir el orden frente al Centro de Día y a lo demás; esta tarea tiene que estar antes del primer centro con personal en catalán.
3. **Catalán como módulo base:** decidido el 2026-11-24, sí; no se cobra aparte.
4. **Dónde se elige el idioma del personal** (supuesto: «Mi cuenta», con el idioma del centro por defecto) y quién fija el idioma por defecto del centro.
5. **La versión que prevalece** si los textos legales discrepan, ya abierto en el ADR 0013.

## 6 bis. Decisiones de Orlando del 2026-11-24 (tras la lectura del DPO)

1. **Documentos hacia residentes y familias** (PDF, impresión): el idioma se elige al generarlos (castellano o catalán, con el del centro por defecto) y queda impreso en el documento. No se crea un «idioma del residente».
2. **Textos legales** (privacidad, cookies, cláusulas): las dos versiones son oficiales y se mantienen idénticas; la fórmula la fija un abogado. No se traduce `Privacy.cshtml` hasta que el castellano esté validado (tiene `@Pend` abiertos).
3. **Idioma del personal:** cada persona elige el suyo en su perfil; si no, el del centro, que fija el administrador del centro. Es dato laboral: ninguna pantalla ni exportación lo lista (LOPDGDD arts. 87 a 91).
4. **Catalán jurídico:** lo revisa la persona experta que valide el castellano (o un jurista catalán). CJ revisa las pantallas.
5. **Traductor externo:** no por ahora. Si lo hubiera, solo con ficheros de texto, sin Azure ni datos reales.
6. **Titularidad y financiación del centro piloto:** se desconoce; preguntar a CJ. Decide AEPD o APDCAT. No bloquea construir.
7. **Dictado en catalán:** fuera de la primera versión (seguiría en castellano). Antes, probar Voxtral con voz real en catalán y actualizar el ADR 0011 con el DPO.

**Reglas de construcción que salen de la lectura del DPO:**
- Los textos del sistema que se guardan (registros clínicos, auditoría) se guardan como código, no como frase traducida.
- Los mensajes de error de acceso y recuperación dicen lo mismo en los dos idiomas.
- Cuidado con la búsqueda de personas (acentos y ordenación: «Núria») y con el formato de números clínicos.
- Catálogos: se guarda el código y se traduce la etiqueta.
- Nunca se pegan capturas, pantallas con datos, respuestas de CJ ni el Manual con imágenes en una herramienta de traducción.

**Comprobado en el código el 2026-11-24:**
- **Auditoría:** `audit_events` ya guarda códigos (`action_code`, `purpose_code`), no frases. Sin cambio.
- **Nombres de equipo:** `equipos.nombre_visible` es texto libre por centro y unidad; no se traduce y puede contener nombres de personas. Los tipos de comunicado quedan por mirar.
- **Números clínicos:** los límites de `Range` usan cultura invariante (`ParseLimitsInInvariantCulture`), pero el valor que escribe la persona se interpreta con la cultura de la petición. `es-ES` y `ca-ES` usan coma decimal, así que no debería cambiar, pero **hay que probarlo** (temperatura, flujo, rangos de referencia) antes de cambiar la cultura. Hay formatos fijos a `es-ES` en `_ComunicadosFrecuencia.cshtml` (líneas 33 y 48) y sin cultura en `DetalleCambio.cshtml:126`.
- **Mensajes de validación:** 154 `ErrorMessage` con texto fijo en `Models/` que necesitarán clave.
- **Sin comprobar aún:** qué aceptaciones guarda la aplicación (consentimientos con versión e idioma) y qué mensajes de resultado de la capa de aplicación acaban guardados como frase.

## 7. Fuentes consultadas el 2026-11-19 (a verificar antes de apoyarse en ellas)

- **TERMCAT, Cercaterm** (buscador oficial de terminología, más de 400.000 conceptos): <https://www.termcat.cat/en/cercaterm>. Parte de sus datos están en abierto con licencia Creative Commons («Terminologia Oberta»); **no he podido confirmar que valga para todo Cercaterm**. Consultar y citar está bien; no copiar en masa sin leer sus condiciones.
- **DEMCAT** (Diccionari enciclopèdic de medicina, con la Acadèmia de Ciències Mèdiques, el IEC, Enciclopèdia Catalana y el TERMCAT; actualización de diciembre de 2024, unos 75.000 términos): <https://docs.academia.cat/noticies/4311/1/g319-20241203-actualitzaciodemcat.pdf>.
- **Cosnautas** ofrece unos 130.000 términos médicos de Cercaterm: <https://www.termcat.cat/sites/default/files/2023-10/G319_20231018_CercatermCosnautas_cat.pdf>.
- **Uso real del catalán en los centros** (Gordillo, *Llengua i Ús*, historias de 2003, muy antiguo): el 74 % de los impresos y plantillas estaban en catalán, pero menos del 23 % de los documentos se rellenaban en catalán: <https://raco.cat/index.php/LlenguaUs/article/download/128199/177728>.
- **No encontré** (búsqueda del 2026-11-19) cómo han resuelto la interfaz otras aplicaciones sanitarias bilingües de Cataluña (La Meva Salut, E-CAP, HC3), ni una traducción validada al catalán del Barthel, el Lawton o el Pfeiffer. Para saberlo habría que preguntar al Servei Català de la Salut, al ICS o al TERMCAT (da asesoramiento), o a quien CJ conozca.

## 8. Qué no hacer

- No construir nada antes del ADR y de las decisiones que faltan (CJ y el DPO ya han respondido).
- No traducir ni «normalizar» valores clínicos, rangos ni umbrales; solo los nombres con que se muestran. Un término clínico dudoso se pregunta, no se inventa.
- No tocar Plataforma.
- No traducir lo que escribe el personal, ni con IA (el ADR 0011 no lo aprueba).
- No deducir el idioma de nadie por su nombre, su IP, el centro ni `Accept-Language`.
- No dejar una pantalla a medias: se entrega por áreas completas.

## 9. Más idiomas: inglés (decisión de Orlando del 2026-12-09, lectura del DPO)

**Decidido:** el mecanismo se construye para N idiomas activos (ADR 0018, decisiones 3, 8 y 13); solo se traducen `es` y `ca`. El inglés no compite con el catalán: entra después de que el catalán esté completo en las áreas del personal.

**Al crear el script del idioma de la cuenta y del centro** (apartado 5, paso 2): código corto sin restricción cerrada a `es`/`ca`; el valor se valida contra la lista de idiomas activos, que vive en un solo sitio. Ahora es el momento más barato de decidirlo: un script ya aplicado no se edita.

**Qué cuesta lo mismo ahora o después (no se adelanta):** las cadenas, el Manual, las guías y los PDF; un glosario clínico validado por cada idioma; los textos legales con su jurista; la revisión y las pruebas por área.

**Inglés para familias en España y Cataluña (después del catalán):**
- Empezar por las pantallas de entrada y el Portal Familiar (unos 300 a 400 textos).
- No se ofrece un idioma para entrar sin sus textos legales validados (el respaldo en castellano no vale para cláusulas ni consentimientos; RGPD art. 12.1). Sin traducción validada no se recoge consentimiento en ese idioma.
- Traducción fiel de las cláusulas, validada por un jurista, con versión y fecha; si discrepan, prevalecen castellano y catalán.
- Preguntas para una persona experta (el DPO real o un abogado): fórmula de prevalencia para el inglés; si la normativa lingüística catalana (Estatut, Llei 1/1998, Codi de consum; no están en `normativa-local`) cambia algo para una residencia privada, concertada o pública.

**Mercado futuro:** no se hace nada hasta que haya un país concreto, y entonces con ADR propio (RGPD y representante, transferencias fuera de la UE, EIPD, normativa clínica local, equivalente de CJ para los valores clínicos, premisas de los ADR 0007 y 0011). No escribir en el repositorio ningún país, titular ni dirección.

**Por actualizar al aceptar el ADR:** la línea del art. 30 («idioma de la interfaz del personal») y la información al personal, en `docs/privacidad/`; el borrador lo hace `dpo-residapp` y lo valida una persona.
