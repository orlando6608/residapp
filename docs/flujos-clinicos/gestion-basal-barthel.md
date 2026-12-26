# Gestión del estado basal y la escala Barthel

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

El estado basal es la referencia habitual de cada residente: nueve áreas asistenciales más la escala Barthel de diez ítems. Enfermería y Medicina comparten el mismo módulo para crearlo, completarlo y firmarlo; el resto de perfiles solo lo consultan, con distintos niveles de detalle.

## Alcance y exclusiones

Este flujo cubre la creación, edición, firma e historial del estado basal. No cubre:

- El alta administrativa que deja el basal en estado pendiente (ver `docs\historias-usuarios\administracion.md`).
- El registro cotidiano del Auxiliar, que solo consulta un resumen del basal vigente (ver [registro-cotidiano-auxiliar.md](registro-cotidiano-auxiliar.md)).
- El acceso de Dirección al basal, que es siempre de solo lectura y condicionado a permiso (ver [supervision-clinica-direccion.md](supervision-clinica-direccion.md)).

## Glosario mínimo

- **Borrador**: versión del basal en proceso de completarse; solo puede existir uno activo por residente.
- **Versión vigente**: la última versión firmada del basal, la que se usa como referencia habitual.
- **Versión histórica**: una versión firmada anterior, conservada y consultable con permiso.
- **Firma**: acción que congela una versión y la convierte en vigente, archivando la anterior.
- **Aportación**: colaboración de un profesional distinto del creador del borrador, identificada, pero sin transferir la autoría ni la capacidad de firmar.

## Flujo paso a paso

1. Enfermería o Medicina abre la ficha del residente y consulta si tiene basal vigente o si está pendiente.
2. Crea un borrador inicial o abre una reevaluación, siempre que tenga el permiso correspondiente para esa acción; solo puede existir un borrador activo por residente al mismo tiempo. Si el residente ya tiene un basal vigente, el borrador empieza con una copia de sus nueve áreas y de su Barthel, y se cambia solo lo que haya variado (CJ, 2026-12-17); el primer basal empieza en blanco. El motivo encaja con eso: sin basal vigente solo vale «Alta»; con él, «Revisión programada» o «Cambio funcional consolidado», también para quien vuelve tras una baja, que conserva su basal (Orlando, 2026-12-17). Lo copiado y no cambiado conserva quién lo anotó, su fuente y su fecha; al firmar y en la versión firmada se muestran la fuente y la fecha de cada área copiada, y el perfil de quien la anotó y cuándo, sin su nombre, como en el resto del historial (Orlando, 2026-12-17).
3. Otro profesional autorizado puede añadir una aportación identificada y auditada al borrador, sin convertirse por ello en autor del borrador ni adquirir la capacidad de firmarlo. La aportación es un cambio directo en un área o en el Barthel del borrador (CJ, 2026-10-06 y 2026-12-17). Puede aportar quien tenga, en la unidad del borrador, el permiso que haría falta para crearlo: «Basal inicial (al alta)» si es de alta y «Reevaluar el basal» si es una reevaluación (Orlando, 2026-12-18). Cada parte guarda quién la guardó por última vez y cada aportación deja un registro de auditoría sin el contenido. Quien creó el borrador ve el nombre, el perfil y la fecha de cada cambio ajeno, solo antes de firmar y solo en el borrador y en su confirmación; quien aporta no ve nombres, y la versión firmada tampoco los enseña. Se aparta de «el perfil, sin el nombre» del paso 2 porque el borrador es un documento de trabajo que ve una sola persona, y el historial lo ven muchas (`dpo-residapp`, 2026-12-18; a validar antes de datos reales: `docs/privacidad/antes-de-datos-reales.md`, apartado 23). Lo que otra persona guardó mientras se tenía abierta esa parte no se pisa: la pantalla la vuelve a abrir como está ahora.
4. Se completan las nueve áreas del estado basal (ver tabla siguiente), aplicando las reglas de las decisiones D1-P01 a D1-P08 (ver tabla de reglas). Las nueve áreas deben estar respondidas para poder firmar; `NO_DOCUMENTADO` nunca se interpreta como normalidad.
5. Se completa la escala Barthel común, de diez ítems, con cálculo automático y validado del total sobre 100. Las respuestas y puntuaciones se conservan junto a la versión del basal.
6. La escala CFS (Clinical Frailty Scale) y la escala Pfeiffer fueron retiradas por completo del producto: no existen como pantalla, campo, puntuación, resumen ni contenido de informe.
7. Se firma el borrador. Solo puede firmarlo la misma cuenta que lo creó, actuando con el mismo perfil profesional autorizado; la firma no se transfiere a otra persona. Al firmar se congelan el contenido, la autoría, el perfil firmante, la fecha y hora, la versión del catálogo y el contexto organizativo aplicable; la nueva versión pasa a vigente y la anterior a histórica, en una única operación atómica e idempotente.
8. Si la persona que creó el borrador no puede finalizarlo, el borrador se cancela con un motivo trazable, y otro profesional autorizado crea uno nuevo.
9. Las versiones firmadas quedan disponibles en el historial del basal, junto con su motivo, autoría y vínculos de reevaluación.
10. A los 12 meses de firmar el basal vigente, o de la última vez que se confirmó, la aplicación pregunta a Enfermería si sigue igual (CJ, 2026-12-19; script `0145`). Solo a quien tiene el permiso de reevaluarlo, y sin obligar a contestar. Ningún hecho adelanta la pregunta; tras un ingreso hospitalario espera al menos 2 meses desde que el residente vuelve, porque suele haber un deterioro que puede recuperarse (CJ, 2026-12-26). No sale con el residente suspendido o de baja, ni con un borrador de basal abierto. Se contesta con el basal delante (Orlando, 2026-12-26). «Sigue igual» no crea una versión: guarda quién lo confirmó y cuándo; el historial del basal enseña la fecha, sin nombre, y no sale en la ficha ni en la línea temporal. Si ha cambiado, se inicia una reevaluación.

## Las nueve áreas del estado basal

| Área |
| --- |
| Movilidad |
| Alimentación |
| Continencia |
| Aseo / higiene |
| Cognición |
| Comunicación |
| Conducta |
| Sueño |
| Ayudas habituales |

Las nueve áreas no generan una puntuación conjunta; la escala Barthel conserva su puntuación independiente.

## Decisiones D1-P01 a D1-P08

| Decisión | Regla aplicada |
| --- | --- |
| `D1-P01` — Sexo documentado | Catálogo cerrado (`male`/`female`/`other`/`unknown`), tomado literalmente de una fuente administrativa; nunca se infiere ni admite texto libre |
| `D1-P08a` — Ayuda técnica | `NINGUNA` significa que consta que no usa ayuda técnica; `NO_DOCUMENTADO` significa que se desconoce; `NO_APLICA` no está permitido en este campo; `OTRA` exige una descripción breve no vacía |
| `D1-P08b` — Alimentación enteral | `NO_APLICA` en textura o consistencia de líquidos solo se admite si la vía es exclusivamente enteral; una vía mixta exige registrar la parte oral o `NO_DOCUMENTADO` |
| `D1-P08c` — Opciones abiertas | Toda opción `OTRO` u `OTRA` exige una descripción breve no vacía; si no se selecciona la opción abierta, su texto debe quedar vacío |

Tres decisiones relacionadas siguen diferidas y denegadas por defecto — no existen todavía como capacidad del producto, por decisión explícita, no por omisión:

| Decisión diferida | Qué queda sin resolver |
| --- | --- |
| `D1-P04` | Traslado entre centros/unidades e inactivación o reactivación del residente |
| `D1-P05` | Cancelación excepcional de un borrador cuando su creador no está disponible, más allá del motivo trazable ya previsto |
| `D1-P06` | Actor, alcance y procedimiento para iniciar una rectificación de un basal firmado |

`D1-P04` (traslado) la respondió CJ el 2026-10-07 (`docs/pendientes-cj/archivados/traslado-y-baja-residente.html`): solo entre unidades del mismo centro, los episodios abiertos pasan a la unidad de destino y el borrador de basal a medias se rehace en ella; hecho en el script `0040`. Los episodios **cerrados** no se mueven; la unidad de destino los abre (historial, línea temporal y detalle, en solo lectura) solo si lo pide con un motivo, 1 hora, auditado (CJ, tercera tanda 5.2 C; script `0077`).

La misma regla vale cuando el traslado cambia de servicio, entre una unidad de Centro de Día y una de Residencia del mismo centro, en los dos sentidos (CJ, 2026-12-04, `estancia-temporal-residencia-cj` 2.2; ADR 0020).

La baja y la reactivación del residente, la otra parte de `D1-P04`, también las respondió CJ el 2026-10-07 y están hechas (script `0041`). Si al darle de baja quedaba un episodio abierto o un borrador de basal a medias, solo se puede reactivar en la unidad que tenía entonces; para cambiarlo de unidad se traslada después, y el traslado se lleva los episodios abiertos y cancela el borrador (Orlando, 2026-12-03). Salvo por fallecimiento, no se puede dar de baja a un residente con episodios abiertos: antes hay que cerrarlos (CJ, 2026-12-08), así que lo del episodio abierto solo alcanza ya a las bajas anteriores. Para que una baja no se quede esperando por episodios que nadie va a valorar ya, Administración puede avisar a Enfermería y Medicina desde «Dar de baja», y cada perfil cierra «por baja» los episodios que lleva, sin valoración y con un motivo corto; el aviso caduca a los 30 días y la baja la sigue dando Administración (CJ, 2026-12-17, `bajas-ingresos-y-basal-cj` 2.1 B y 2.2 B; Orlando, 2026-12-20; script `0139`).

`D1-P05` la decidió Orlando el 2026-12-18 (script `0138`). Si desde la cuenta y el perfil que crearon un borrador ya no se puede firmar, porque la cuenta está desactivada o le falta ese perfil en el centro, la unidad del borrador o el permiso que toca, lo puede cancelar quien tenga el permiso para crear ese borrador en su unidad (el mismo que para aportar). Tiene que dar un motivo, de 300 caracteres como mucho. Mientras quien lo creó pueda firmarlo, solo esa persona lo cancela. Quien cancela no ve quién lo creó ni por qué ya no puede seguir. Quien lo creó, si sigue entrando, lo ve en la ficha del residente durante 14 días, y Dirección Clínica lo ve en la trazabilidad. CJ lo confirmó tal cual el 2026-12-19 (`confirmaciones-rapidas-cj`, 1.5).

## Reglas de negocio adicionales

- Un basal firmado es inmutable: no se elimina ni se sobrescribe. Un error se corrige mediante una nueva versión de rectificación vinculada al original, con motivo, autoría y fecha propios.
- La ventana de corrección de seis horas, cuando existe para otros tipos de nota clínica, **nunca** se aplica al basal firmado.
- Medicina nunca obtiene el permiso de alta administrativa por el simple hecho de poder valorar o reevaluar el basal; son permisos independientes.
- Solo puede existir una versión basal vigente por residente; la firma y la sustitución de la versión vigente se ejecutan de forma atómica e idempotente.

## Trazabilidad

| Paso del flujo | Requisitos PRD | Pantalla de referencia |
| --- | --- | --- |
| Ficha del residente y estado del basal | `RES-01` a `RES-05` | ENF-17, ENF-18, MED-19, MED-20 |
| Crear borrador o reevaluar, un único borrador activo | `BAS-09` | ENF-19, ENF-20, MED-21 |
| Aportaciones de terceros | `BAS-11` | ENF-20 |
| Completar las nueve áreas | `BAS-01`, `BAS-15` a `BAS-18` | ENF-20, MED-21 |
| Completar Barthel común | `BAS-02`, `BAS-03` | ENF-21 |
| Retirada de CFS y Pfeiffer | `BAS-02` (retirado `BAS-08`) | ENF-22 |
| Firma del borrador | `BAS-10`, `BAS-13` | ENF-23 |
| Cancelación de borrador | `BAS-12` | ENF-20 |
| Inmutabilidad y rectificación | `BAS-14` | ENF-25, MED-23 |
| Historial del basal | `BAS-05` | ENF-25, MED-22 a MED-24 |

## Nota de procedencia

Este flujo consolida los requisitos `BAS-01` a `BAS-19` del PRD v0.5, las pantallas de basal de los wireframes funcionales de Enfermería v0.3 (ENF-17 a ENF-25) y Medicina v0.3 (MED-19 a MED-24), y el documento de decisiones de producto que cierra `D1-P01` a `D1-P08`, todos documentados durante la fase de diseño del producto previa a la migración hacia el monolito ASP.NET Core / SQL Server.
