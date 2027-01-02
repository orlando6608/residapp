# Antes de usar con residentes reales: lo que hay que hacer primero

> **Citas a `archivados/…`:** esos documentos de CJ se retiraron del repositorio el 2026-11-11 (son citas históricas). Para leer uno tal como estaba: `git show 571c6cb:docs/pendientes-cj/archivados/<documento>` (ver `docs/pendientes-cj/README.md`, «Citas a `archivados/…` en otros documentos»).

**Para quién es:** Orlando, CJ y cualquier sesión de Claude que retome el trabajo. Es una lista de cosas por cerrar, no un dictamen.
Hoy estas funciones solo se usan con datos de prueba (la base de Azure es de desarrollo). Esta lista dice qué falta para que se puedan usar con residentes de verdad.

**Instrucción para Claude:** si Orlando habla de activar el centro piloto, de usar datos reales o de mergear algo que toque el historial tras un traslado, el cierre excepcional
o Calidad de proceso, **recuérdale esta lista antes** de seguir. No la des por cumplida sin que él lo diga.

## Las funciones a las que afecta

| Función | Script | Dónde está explicada |
| --- | --- | --- |
| Historial de los episodios cerrados tras un traslado | `0077` | Borradores `historial-tras-traslado-01…05` de esta carpeta |
| Cierre excepcional de un episodio por Dirección Clínica | `0075` | Nota `historial-tras-traslado-06-nota-retroactiva-0075-0076.md` |
| Permiso y pantalla de Calidad de proceso | `0076` | La misma nota 06 |
| La baja cancela las citas futuras y cierra las solicitudes de cita del residente | `0078` | Más abajo, apartado 4 |
| Plazo de conservación de las bajas: 15 años desde la baja y lista de vencimientos | `0086` | Más abajo, apartado 8 |
| Anonimizar a un familiar que pide la supresión de sus datos | `0087` | Más abajo, apartado 8 |
| Respuestas de CJ a Dirección y traslados: finalidad del motivo, lista de peticiones, constancia de consulta, Calidad sin nombres | `0079` | Más abajo, apartado 5 |
| Landings en castellano y catalán, dominios propios y Portal Familiar en dos idiomas (aún sin construir) | — | Más abajo, apartado 6 |
| Citas externas de los residentes (pruebas, consultas y tratamientos fuera del centro): esquema y reglas, sin pantallas | `0101` | Más abajo, apartado 14 |
| Citas externas: la familia las ve (solo ver), con un interruptor por centro y otro por residente | `0104` | Más abajo, apartado 14 (PR 5) |

## 1. Que una persona valide los borradores

Los documentos de esta carpeta (`historial-tras-traslado-01…06`) los redactó el agente `dpo-residapp`: son una segunda lectura experta, **no** un DPO designado ni un abogado.
Hasta que **el DPO real de la residencia o un abogado** los lea, corrija y dé por buenos, no se usan con datos reales.

Qué tiene que mirar esa persona (cada borrador deja sus decisiones abiertas al final, en «A verificar o decidir»):
- el registro de actividades de tratamiento y el anexo a la evaluación de impacto (los análisis de riesgos que exige el RGPD cuando se tratan datos de salud);
- el texto informativo para residentes, representantes y personal;
- el procedimiento de revisión de las lecturas `TRANSFER_HISTORY_READ` (quién, cada cuánto);
- cuánto se conserva el motivo que escribe quien pide el historial y cómo se borraría, porque la tabla no admite cambios;
- los plazos legales de conservación de la documentación clínica en Cataluña: el texto literal del art. 12 de la Llei 21/2000 se leyó en el BOE el 2026-11-03 y el plazo por defecto de ResidApp es de 15 años desde la baja; lo que falta es que una persona confirme si una residencia cuenta como centro sanitario a efectos de ese artículo y quién es la «dirección médica» que decide el expurgo (`expurgo-y-supresion.md`);
- qué autoridad de control corresponde (AEPD o APDCAT) según el tipo de centro piloto.

## 2. Que Orlando y CJ decidan las mejoras que propone el agente

Son cambios en la aplicación que el agente aconseja y que **no están hechos**. Cada uno está explicado en `docs/tareas/alta-prioridad/pendientes-enfermeria.md` («Tras un traslado entre unidades»),
y la mayoría se han preguntado a CJ en `docs/pendientes-cj/archivados/direccion-y-traslados-confirmaciones-cj.html`:

1. **Hecho el 2026-10-28 (`0079`).** Una vista de Dirección con **todas las peticiones** del periodo. Hoy solo ve las lecturas residente por residente, y la pantalla dice «Dirección puede revisarlas». (Pregunta 3.3.)
2. **Hecho en parte el 2026-10-28 (`0079`):** el motivo con **lista cerrada** más texto corto opcional; las filas de lectura siguen copiando el texto. (Pregunta 3.2.)
3. **Registrar las peticiones rechazadas**, para detectar sondeos.
4. Un **límite de antigüedad** de los episodios que se pueden abrir. **CJ lo descartó el 2026-10-28** (3.1: sin límite; se mirará con datos de uso).
5. Una **vía de purga** del motivo (por ejemplo, sustituir el texto por una marca fija dejando constancia; **sin implementar**: `0075` solo aporta el patrón de la fila de constancia en la misma transacción, no sustituye ningún texto).
6. **Hecho el 2026-10-28 (`0079`).** **Auditar la consulta de Calidad de proceso** de `0076` (2.3) y quitar el nombre del residente de la lista de hitos (2.2).

## 3. Condiciones abiertas de `0075` y `0076`

Están en la nota 06. En resumen: clasificar el motivo del cierre excepcional (historia clínica o auditoría) y fijar su conservación, igualar su advertencia a la de `0077`,
confirmar con un abogado que Dirección Clínica puede cambiar el estado de un episodio, y decidir si la consulta nominal de Calidad de proceso se audita.

## 4. La baja que cancela citas (`0078`)

Informe del agente `dpo-residapp` (2026-10-28): admisible con condiciones, y las del código están hechas (causa y motivo fijo en el historial, aviso antes de confirmar, alcance exacto, auditoría solo con identificadores). Lo que **no** es código y valida una persona:

- el texto informativo del Portal Familiar: que, al terminar la estancia, se cancelan las citas futuras y se cierran las solicitudes abiertas, y que el centro avisa por su canal habitual (lo adopta la residencia como responsable);
- quién avisa a la familia y por qué canal, con cuidado en la baja por fallecimiento (la aplicación no envía correos y no avisa);
- que atribuir la cancelación a la cuenta de Administración que dio la baja, con causa y motivo fijos, es adecuado como registro (y que no sirve para evaluar a esa persona);
- una línea en el registro de actividades («cancelación de citas por baja», datos solo de identificación) y el plazo de conservación de las filas nuevas (hoy el de la baja, 15 años desde el 2026-11-03: texto literal del art. 12 de la Llei 21/2000 leído en el BOE; falta que una persona confirme que una residencia cuenta como centro sanitario a efectos de ese artículo).

## 5. Dirección y traslados: respuestas de CJ del 2026-10-28 (`0079`)

Informe del agente `dpo-residapp` (2026-10-28): admisible con condiciones. **Hecho en el código:** Calidad de proceso sin nombres (ni se leen), motivo con finalidad cerrada y texto de 150 como máximo (el tope lo fija CJ), lista de peticiones ordenada por fecha, sin ranking por cuenta ni exportación, constancia previa a entregar la lista, alcance por unidad del residente, y la frase «para detectar accesos indebidos, no para valorar el desempeño». **Lo que valida una persona:**

- la base jurídica del registro de quién consulta Indicadores, Calidad y la lista (control de accesos y seguridad: ¿obligación legal o interés legítimo?);
- el aviso por escrito a las Direcciones con el permiso y al personal que pide historiales, y a su representación si procede (asesoría laboral);
- quién revisa la lista de peticiones, cada cuánto, y que quien revisa no se revise a sí mismo;
- que el texto opcional del motivo siga copiándose a las filas de lectura (riesgo residual medio; la purga tendría que cubrir todas) o se deje solo la etiqueta;
- el plazo de conservación de las filas nuevas (siguen el de la auditoría, sin decidir) y, para las cifras pequeñas de Calidad por unidad y periodo, anotarlo en la evaluación de impacto.

**Borradores de esta carpeta que quedan desactualizados** (no se han reescrito): `historial-tras-traslado-01` (datos, destinatarios y la pantalla nueva), `-02` (riesgos 1, 2 y 5), `-03` (parte 2: qué escribir, quién lo revisa y qué queda registrado, y el aviso del registro de Indicadores y Calidad), `-04` (puntos 2, 3 y 5 y la pregunta 4), `-05` (la columna nueva) y `-06` (0076: nombres y auditoría resueltos, cifras pequeñas abiertas; 0075: la derivación a Urgencias ya no se cierra así).

## 6. Dominios, landings y portal en dos idiomas (decisiones de Orlando del 2026-10-29)

Informes del agente `dpo-residapp` del 2026-10-29: `landings-y-passkeys-por-subdominio.md` y `portal-familiar-dos-idiomas.md`, ambos de esta carpeta (borradores, los valida una persona). **Hoy no hay nada construido de esto**, pero si se construye hay que cerrar antes de usarlo con familias reales:

**Landings (`residapp.es` y `residapp.cat`) y dominios** (propuesta del agente, a decidir por Orlando):

- la política de privacidad, el aviso legal y la declaración de cookies de las dos landings, redactados y validados en castellano y en catalán, con el titular de la web identificado (persona o sociedad, NIF y domicilio) y la versión que prevalece si discrepan;
- ningún recurso de terceros en las landings ni en las pantallas de entrada, **tampoco imágenes ni letras** (hoy la maqueta carga Tailwind desde jsdelivr y fotos de Unsplash, lo que envía la IP de los visitantes a terceros; Orlando decidió el 2026-10-29 que todo sea local) y ningún enlace con rastreo ni analítica de terceros;
- precios y planes publicados (decidido el 2026-10-29): importes y módulos fijados, que cada módulo anunciado exista en la aplicación o diga «próximamente», condiciones de contratación e IVA, y el contrato de encargado con cada centro; qué obligaciones hay al publicar precios en una web B2B queda para un abogado;
- FAQ de las landings contrastada con la aplicación y con las frases prudentes de `analisis-landing-page.html` (sección 8), y validada por una persona experta en lo que toca a seguridad, protección de datos y dictado por voz;
- chat de las landings: solo un asistente guiado sin IA (sin texto libre ni servidor); un bot con IA conversacional exige antes un ADR nuevo (o ampliar el 0011) y la revisión del DPO real, porque hoy el único caso de uso de IA aprobado es el dictado;
- las landings se rediseñan con la guía visual del proyecto (`docs/bocetos-pantallas/guia-diseno-sistema-visual.md`), no contradicen lo que hace u ofrece la aplicación y no enlazan al Manual ni al Flujo;
- el botón «Acceso clientes» oculto hasta que exista `app.residapp.es`; `dev.residapp.es` nunca enlazado desde una web pública y sin indexar;
- `app.residapp.es` creado con su DNS, el registro `TXT` de verificación (`asuid`), HSTS sin `includeSubDomains` ni `preload` en el dominio raíz y cabeceras de seguridad y de referencia cerradas; ningún DNS colgante de un subdominio cuyo recurso de Azure ya no exista;
- la entrada de los contactos comerciales de la landing en el registro de actividades (ResidApp como responsable, no la residencia; hoy, Orlando como persona, por ahora: es la entrada 2, prevista, de su borrador del 2026-12-23 en `residapp-empresa`, que no decide quién será el titular de las webs) y su plazo de conservación (el análisis de la landing propone 6 a 12 meses, sin contrastar en fuente oficial);
- la política de la aplicación (`Views/Home/Privacy.cshtml`): **borrador publicado el 2026-11-03** (agente `dpo-residapp`, `politica-privacidad-portal.md`; la página lo avisa con «Texto en revisión» y marca cada dato pendiente como «Por completar»). Antes de datos reales: que una persona la valide; que se rellenen los datos que hoy faltan (identidad y contacto del prestador, datos del centro y de su delegado, autoridad de control, plazos de conservación, región de Azure y de Mistral); decidir si cada residencia la adopta como plantilla o se añade un bloque «Datos de tu centro» (D1 del documento); servir en local las letras de Google de «Flujo de trabajo» y «Acceso y sesión»; y no afirmar en ella que ResidApp no mide aperturas del correo hasta hacer el paso B10. El plazo de 15 años y su fuente (art. 12 de la Llei 21/2000, texto literal leído el 2026-11-03) están en `expurgo-y-supresion.md`; queda la pregunta de si el artículo se aplica a una residencia.

**Portal Familiar y entrada en castellano y catalán** (ADR 0013, aceptado el 2026-10-30; aún sin construir):

- la declaración de cookies y la política de privacidad del Portal Familiar validadas en castellano y en catalán, con la cookie de idioma recogida;
- la cláusula informativa al familiar sobre el campo de idioma (qué se guarda, para qué, que es voluntario, cómo cambiarlo, que no se deduce, qué versión prevalece), validada por el DPO real;
- la decisión del DPO real sobre la sugerencia al personal (sin cifras, o la alternativa de ofrecer siempre «redactar también en catalán») y sobre la base jurídica del campo (art. 6.1.b o 6.1.f);
- las plantillas de correo (ADR 0012) en catalán revisadas por una persona que sepa catalán, con el aviso contra fraude en los dos idiomas;
- el registro de actividades con el idioma preferido del familiar, el idioma por defecto del centro y la cookie técnica, y la misma conservación para el idioma anotado en el registro de envíos de correo;
- **a verificar con un abogado:** el tope de caducidad (el art. 22.2 de la LSSI y la guía de cookies de la AEPD ya están leídos en texto literal el 2026-11-12; ninguno da una cifra para las exentas) de una cookie de idioma exenta, si el art. 128-1 del Codi de consum exige la información legal en catalán en una web B2B, si los derechos lingüísticos en Cataluña obligan a la residencia a atender en catalán, y si la autoridad de control es la AEPD o la APDCAT según el centro piloto.

## 7. Aviso de cita por correo (ADR 0012, pieza 1; `0081`; apagado por defecto)

Construido el 2026-10-30 con datos de prueba y el envío apagado. **Antes de la primera dirección real** (lista completa en `docs/privacidad/aviso-cita-por-correo.md`, apartados 2.7 y 4):

- una persona (DPO real o abogado) valida la base jurídica del aviso (art. 6.1.b, 6.1.f o 6.1.e), la cláusula informativa en castellano y catalán, y si la LSSI aplica;
- ~~CJ modifica FAM-10 por escrito~~ — **hecho el 2026-11-02** (`archivados/aviso-citas-por-correo-cj.respuestas.json`, 6/6; FAM-10 reescrita en `docs/bocetos-pantallas/wireframes-funcionales/portal-familiar.md`): el asunto es «Propuesta de cita» (1.2) y la dirección la confirma Administración de palabra, con la casilla «Dirección confirmada con la familia» (2.1): **la casilla está construida (2026-11-02, script `0084`, rama `direccion-confirmada-familia`) y sin la marca no sale ningún aviso**; lectura del DPO con 10 condiciones en `docs/privacidad/direccion-confirmada-familia.md` (apartado 6: lo que valida una persona y lo que hace la residencia; persona de referencia con suplente y procedimiento escrito, información a la plantilla sobre la marca, familias que ya tenían correo). Quién atiende a una familia con dudas: Administración (3.1), con persona de referencia y suplente, procedimiento corto por escrito, constancia como incidente si el aviso llegó a un desconocido y cambio de dirección en la auditoría (hecho el 2026-11-02: `FAMILY_EMAIL_CHANGE`, sin la dirección). La familia podrá apagar los avisos desde el portal (3.2, más adelante; la pantalla dirá que el correo no sustituye al teléfono);
- el procedimiento de alta de Administración (leer la dirección al familiar, cómo se quita, qué hacer si alguien recibe un aviso ajeno: registro de brechas, art. 33);
- contrato de encargado con Azure Communication Services (Microsoft como subencargado), garantía de transferencias y retención de ACS; **B10** (decidido por Orlando el 2026-11-02, 1.3 A; **paso suyo en el portal de Azure, aún sin hacer**): seguimiento de aperturas y clics apagado, registros de envío activados y estado de entrega solo en un Log Analytics propio de la UE (30 días, acceso restringido); **DMARC** en `quarantine` antes de producción (Orlando, 1.4 A): primero unos días de informes con `p=none`, después subida gradual por porcentaje y una comprobación de entrega tras el cambio; **entrega en Outlook.com** (visto el 2026-11-02: el aviso de cambio de cita llegó a «Correo no deseado» con SPF, DKIM y DMARC en `pass`, probablemente por la reputación de un dominio nuevo): antes de un centro real, pedir la revisión del dominio a Microsoft, y enlazar a `app.residapp.es` (la frase que pide a las familias que añadan el remitente a sus contactos ya está en la ayuda de la casilla, el Manual y el Portal Familiar desde el 2026-11-02);
- plazo de conservación del registro `envios_correo`: **12 meses desde `resuelto_en` como tope** (Orlando, 2026-11-02, 1.2 A; la persona experta lo confirma o lo acorta) y su **vía de purga, construida el 2026-11-02 (script `0085`)**: el procedimiento `dbo.purgar_envios_correo` borra cada día lo que supera ese plazo (el plazo vive en la base de datos y el rol de la tarea solo puede ejecutarlo); **en Azure hace falta la conexión `ResidAppTareas` (paso de Orlando, el mismo que para el aviso de cambio) o no se purga y solo queda un aviso en el registro de la Web App**; **la misma conexión la usa el cierre de los avisos que se quedan PENDIENTE (script `0089`, 2026-11-04)**: sin ella no cierra nada y solo avisa en el registro; lo cerrado queda `FALLIDO / RESULTADO_DESCONOCIDO` («sin confirmar»: puede haber salido), y la persona experta o el DPO real deben confirmar que la política «como mucho una vez» y ese significado son aceptables ante una familia que diga «no me llegó» o «me llegó»;
- **el titular de ResidApp en el pie del correo** (nombre o razón social, NIF y domicilio): hoy el correo sale sin esa línea (Orlando, 2026-11-02, 1.1 C). Es requisito previo a cualquier dato real, y elegir entre persona física y sociedad condiciona los contratos de encargado con los centros, así que se decide antes del primer centro real;
- el registro de actividades y la información al familiar (apartados 5 y 6 del borrador), y el primer envío real con las cabeceras comprobadas (ni `Reply-To` ni más destinatarios).
- el catalán lo revisa ingeniería con un traductor externo (CJ, 2026-11-02, 2.2 B; sustituye a «lo revisa CJ») antes de usarlo; hoy el idioma configurado es el castellano y no existe el ajuste por centro;
- **la persona experta** (DPO real o abogado) aún no existe (Orlando, 2026-11-02, 1.6 C): se deja para antes del primer centro real, pero encontrarla puede llevar semanas, así que conviene empezar la búsqueda en cuanto haya un centro interesado y, en todo caso, antes de cargar ningún dato real.

## 8. Plazo de 15 años, expurgo y supresión de un familiar (`0086` y `0087`; decisiones de Orlando del 2026-11-03)

Informe del agente `dpo-residapp` del 2026-11-03: `expurgo-y-supresion.md` (borrador; lo valida una persona). El texto literal del art. 12 de la Llei 21/2000 (Ley 16/2010, BOE-A-2010-10215) se leyó en el BOE y se volvió a comprobar el 2026-11-12 contra la base normativa local:
15 años desde el alta de cada proceso asistencial para consentimientos, informes de alta y de pruebas, entre otros; el resto «puede destruirse» a los 5 años; y la Comissió Tècnica de Documentació Clínica
recomienda 15 años para el curso clínico (cuadro de 07-04-2017). ResidApp fija **15 años desde la baja** para todo lo clínico y **no borra nada sola**: la pantalla de bajas avisa de lo vencido y de lo que vence en 12 meses.

**Lo que no se puede usar con datos reales hasta que una persona lo decida:**

- **Anonimizar a un familiar borra de verdad, sin copia bloqueada del dato anterior** (Orlando, 2026-11-03, opción A). El art. 32 de la LOPDGDD parece exigir **bloquear** los datos al suprimirlos (reservarlos sin uso,
  a disposición de jueces y autoridades, durante el plazo de las responsabilidades); el agente lo leyó en un resumen del BOE, no en el texto literal, y un análisis de un despacho lee que la Agencia entiende que el bloqueo
  excluye el borrado material. **Antes de anonimizar a una familia real, el DPO real o un abogado debe decir por escrito si basta con borrar o hace falta bloquear.** Si hace falta bloquear: una tabla de copias sin lectura
  para la aplicación, con plazo y procedimiento de destrucción, dentro de la misma transacción de `AnonymizeAsync` y con un script nuevo (no cambia nada más).
- **Interruptor técnico para «Anonimizar a este familiar…»: HECHO el 2026-11-14 (PR pendiente de fusión).** La opción `Privacidad:AnonimizarFamiliarActivo` está apagada por defecto en `appsettings.json`, encendida en `appsettings.Development.json` y, en Azure dev, la enciende el paso «Encender «Anonimizar a este familiar» en dev» de `ci-cd.yml` (ajuste `Privacidad__AnonimizarFamiliarActivo`). Con ella apagada, «Editar familiar» no ofrece el botón y la ruta responde 404; hay prueba en `ResidentsFlowTests`. **Al preparar un entorno con centros reales, comprobar que ese ajuste no está a `true`.** Lo que sigue es la propuesta original (Orlando, 2026-11-14). Hasta este cambio **no había bloqueo técnico**: la función solo se frena con avisos escritos (`Manual.cshtml`, 506-507; cabecera de `0087`), así que cualquier Administración principal puede usarla con una familia real (comprobado el 2026-11-14 en `AdministracionController.Anonimizar.cs`, `AdministracionApplicationService.AnonymizeFamilyMemberAsync` y la vista). Propuesta: una opción de configuración, **apagada por defecto y apagada en todo entorno con centros reales**, y encendida en local, en los tests y en Azure dev (como `Acceso__PasskeyDominio`: se decide por entorno, no por centro). Con ella apagada, la pantalla no ofrece el botón y la ruta se rechaza. **No es un bloqueo duro:** quitar la función impediría probarla y rompería `tests/IntegrationTests/AnonimizarFamiliarTests.cs` y parte de `tests/FunctionalTests/ResidentsFlowTests.cs`, que tendrían que arrancar con la opción encendida. No sustituye la decisión de la persona experta entre borrar y bloquear (arriba): cuando esa decisión exista y la función se ajuste a ella, se enciende. Es un cambio pequeño de código y de pruebas; lo hace una sesión con el visto bueno de Orlando antes de dar datos reales a ningún centro. Hasta entonces, mientras todo sea desarrollo, basta con el aviso escrito.
- **No es anonimato total** mientras exista el identificador de acceso de la cuenta (`sujeto_externo`, inmutable; si lo eligió Administración puede llevar un nombre o un correo), el vínculo con el residente y los textos que
  otros escribieron a mano en filas inmutables (llamadas de derivación, comunicados, comentarios de cita). Propuesta del agente: que ResidApp genere el identificador de acceso de los familiares nuevos (código aleatorio);
  lo decide Orlando.
- **El texto de la pantalla** (qué pasa y qué no cambia) y la política de «Privacidad» (apartados 8 y 12) los valida esa persona.
- **Cuentas del personal:** no hay función; procedimiento escrito en `expurgo-y-supresion.md`, apartado 4. Los registros de entradas (con IP), sesiones y auditoría hoy **no se pueden borrar** y no tienen plazo decidido.

**Sin resolver (decide una persona):** si una residencia cuenta como «centro sanitario» a efectos del art. 12 y quién es la «dirección médica» que decide el expurgo; el plazo de `eventos_acceso`, `sesiones` y auditoría;
el expurgo real (no se construye hasta que se acerque el primer vencimiento, 2041 como pronto: condiciones en el apartado 2.10 del informe);. CJ ya está avisado de que sus «5 años» pasan a 15 (guía 5, `pruebas.html` y documento archivado, 2026-11-03).

## 9. Qué ve Plataforma de la estructura de cada centro (`0090`, M1; lectura de `dpo-residapp` del 2026-11-04)

Las tablas `unidades`, `ambitos_perfil_unidad`, `administraciones_principales_cambios` y `logos_centro` están ya bajo la seguridad por filas. Plataforma (el personal de ResidApp, que actúa como encargada del tratamiento) conserva
lo que su código ya hacía, ahora escrito en la base: **ve e inserta** unidades, asignaciones de personal a unidad e historial de Administración principal de cualquier centro; en los logos **solo inserta** (al dar de alta un centro) y no
ve ni cambia el de un centro ya creado. No ve la auditoría de otros centros (`0088`) ni nada clínico.

- **A validar por el DPO real o abogado:** que el contrato de encargado (art. 28) con cada residencia y la información al personal recojan que el operador de ResidApp ve la estructura y las Administraciones de todos los centros (qué cuenta está en qué unidad, quién es principal), no la actividad asistencial.
- **Sin decidir (producto o DPO):** si la lectura del detalle de un centro por Plataforma (`FindAsync`, que muestra el identificador de acceso y el nombre de las Administraciones) debe dejar constancia; hoy no la deja.
- **Límites conocidos (revisión de calidad, 2026-11-04):** los `UPDATE` solo comprueban el centro, no el autor (`revocado_por_cuenta_id`, `actualizado_por_*` pueden fijarse a cualquier valor); el salto de Plataforma se apoya en el disparador que limita su ámbito al centro reservado y en que `ambitos_perfil` no tiene política (M2, permisos mínimos del usuario de la app, hecho en `0091`: apartado 10); crear una unidad con el identificador de una de otro centro daría un error 500 (clave primaria) en vez del error de dominio de antes, solo con una petición manipulada.
- **Plazo de conservación** del historial de `administraciones_principales_cambios` (inmutable): debe seguir al de la auditoría, que sigue sin decidir (apartado 8).
- **Política de privacidad para profesionales:** aún no existe; cuando se redacte debe decir que el operador ve estructura y administradores.
- **Coste medido** (2026-11-04, SQL Server 2022 en contenedor, 501 centros, 6.000 unidades, 4.000 ámbitos y 16.000 asignaciones, usuario `residapp_app`): la consulta de autorización por petición pasa de 0,05-0,06 ms a 0,08 ms; las listas de un centro (sus unidades, sus asignaciones), de 0,01-0,03 ms a 0,07-0,10 ms. **Lo que sí crece es la pantalla de centros de Plataforma** (cuenta las unidades de todos los centros): de 0,6-1 ms a 16-18 ms con 500 centros, en proporción a las unidades (unos 3 µs por unidad). No medido: Azure SQL (nivel B1, más lento), concurrencia ni caché fría. Una consulta sobre estas tablas **sin** `WHERE centro_id` pasa a evaluar la política fila a fila (unos 8 ms con 6.000 filas); el código no las hace.

## 10. Permisos mínimos del usuario de la app (`0091`, M2; lectura de `dpo-residapp` del 2026-11-04)

`residapp_app`, el usuario con el que la web entra en la base, ya **no** es `db_datawriter`: pertenece al rol `residapp_aplicacion`, que recibe en cada tabla solo lo que el código hace en ella (INSERT en las 100 tablas, UPDATE en 48,
DELETE en 12) y lleva un `DENY` de todo lo demás, que gana aunque alguien vuelva a meter a la aplicación en `db_datawriter`. Las tablas inmutables (auditoría, versiones, correcciones, cambios) quedan protegidas dos veces:
por sus disparadores y por permisos. Las dos declaraciones de acceso clínico (`declaraciones_*`) solo permiten actualizar la columna `terminada_en`. Es una medida técnica del artículo 32 (integridad y mínimo privilegio):
no cambia ningún tratamiento, finalidad ni dato.

- **A validar por la persona experta (DPO real o abogado):** que esta medida figure como medida de seguridad del artículo 32 en el registro de actividades y en la EIPD, y la política de borrado y purga de auditoría, `eventos_acceso` y `sesiones`
  (sigue sin decidir: apartado 8).
- **Límites conocidos, que no hay que confundir con cobertura de la autoría:** (1) el INSERT sigue concedido donde la aplicación inserta: M2 protege contra la **alteración y el borrado** de lo escrito, no contra que la aplicación
  inserte filas falsas (en la auditoría lo acota `0088`, que exige la cuenta y el perfil del ámbito activo); (2) salvo cerrar una declaración (`0091`) y corregir el Barthel de un borrador de basal (`0136`), que van por columnas, los `UPDATE` concedidos lo son de **tabla entera**: pueden cambiar columnas como `revocado_por_cuenta_id` o
  `actualizado_por_*` (apartado 9); (3) hay tablas con UPDATE que son registro de hechos pero mutables por diseño (`sesiones`, `invitaciones_acceso`, borradores de basal); (4) la clave TOTP en claro (puerta abierta) sigue
  siendo legible por la aplicación: M2 no la mitiga; (5) el borrado de `passkeys` no deja evento de auditoría (`SqlCredentialStore`): mejora aparte.
- **Cualquier purga futura** (los 15 años, `envios_correo`, el motivo de un cambio de cita, `eventos_acceso`, `sesiones`, la auditoría) debe hacerse con un procedimiento `EXECUTE AS OWNER` aprobado por el DPO, como `0085` y `0089`, **no quitando
  un `DENY`**. Ninguna cuenta de la aplicación puede borrar por la vía ordinaria fuera de las 12 tablas de configuración, borradores y credenciales que la matriz declara. Al borrar la cabecera del Barthel de un borrador, la base borra en cascada sus ítems (`0132`), pero desde el `0137` la aplicación no puede borrar ni la cabecera ni los ítems: solo el dueño de la base o un procedimiento `EXECUTE AS OWNER`.
- **Reversión de emergencia:** `ALTER ROLE db_datawriter ADD MEMBER residapp_app;`. En un centro con datos reales debe autorizarla Orlando y dejar constancia (incidencia), no quedar como parche silencioso.
- **Pendiente de CJ:** que los rangos de referencia (`rangos_referencia_constantes`) y los borradores de basal se puedan borrar sin perder historial clínico (los valores ya registrados se copian en el registro; a confirmar).
- **Cargos (`cargos_ocupantes`, `cargos_unidades`):** se borran filas al cambiar de ocupante; el historial de quién ocupó un cargo lo conserva la auditoría (`0073`: quién cambió qué cargo y cuándo, no los nombres de quienes lo ocuparon). Aceptado así en el organigrama.

## 11. Medicación, enfermedades y alergias en el informe de derivación (decisiones de Orlando del 2026-11-13)

Lecturas de `dpo-residapp`: `antecedentes-medicacion-alergias-lectura-dpo.md` (2026-11-11) y `ficha-alergias-enfermedades-medicacion-lectura-dpo.md` (2026-11-15), ambas borradores. Orlando decidió el 2026-11-13: ayuda escrita en «Información adicional para Urgencias» (hecha, sin datos nuevos) y una ficha en la base, solo como lista informativa, sin alertas ni cruces con las indicaciones. CJ contestó el 2026-11-14 que quiere la ficha con las **tres cosas** (alergias, enfermedades e intervenciones, medicación) y Orlando decidió el 2026-11-15: los tres apartados diseñados juntos y activados por fases (alergias, enfermedades y, la última, medicación); la medicación va en la base, no en el módulo «Medicamentos»; los textos públicos se corrigen **antes de construir** (hecho en el PR de textos); y el centro piloto se supone privado pequeño (AEPD, sin ENS; a verificar con la persona experta). CJ contestó las dos aclaraciones (`medicina-ficha-aclaraciones-cj.html`) el 2026-11-15: el informe distingue «No refiere» de «No consta» y Medicina también rellena y cambia la ficha. Las tres fases (alergias, enfermedades e intervenciones y medicación habitual) están construidas (ver abajo).

- **A validar por una persona (abogado o DPO real) antes de usar la función con residentes reales, y solo cuando haya una residencia piloto concreta:** base legal para datos de salud, si la residencia cuenta como centro sanitario, si hace falta DPO designado, la información a residentes y familias con los servicios de urgencias como destinatarios (hoy no figuran en la política de privacidad) y el registro de actividades.
- **Hecho (2026-11-15):** corregidas la política (`Privacy.cshtml` y `politica-privacidad-portal.md`), el ADR 0011, el ADR 0015 y `alcance.md`. Los textos de la política describen la ficha antes de construirla y llevan una marca de pendiente hasta que exista. La ayuda de `_Derivacion.cshtml` («ResidApp no guarda estos datos en otro sitio») se corrigió en la fase 1 para las alergias; al construir enfermedades y medicación, habrá que volver a corregirla.
- **Fase 1 construida (alergias; script `0094`, 2026-11-15), con la revisión del esquema por `dpo-residapp` (borrador; la valida una persona antes de datos reales):** admisible en desarrollo y con datos inventados. Condiciones y riesgos que quedan **antes de datos reales**: (1) **anulación de una versión por error** (datos de otro residente): aplazada; sin ella, o se implementa (tabla de solo inserción con motivo, cuenta, perfil y fecha, que excluya la versión de pantallas y PDF y deje su acción de auditoría) o se acepta el riesgo por escrito en la EIPD, con responsable y fecha límite y con el procedimiento «datos de otro residente» (versión de corrección, incidente, evaluar si es brecha y avisar al responsable sin dilación); el dato erróneo queda guardado bajo el residente equivocado hasta el expurgo, que hoy no existe, y el `contenido_json` de los informes ya firmados guarda su propia copia; (2) **derecho de acceso (art. 15 RGPD; Llei 21/2000, art. 13)**: ninguna pantalla enseña versiones anteriores, así que se atiende con una consulta o exportación manual que debe describirse en el procedimiento de derechos; (3) **catálogo de expurgo**: las dos tablas (`fichas_antecedentes_versiones` y `fichas_antecedentes_elementos`) deben entrar cuando exista; (4) **auditoría de lecturas del personal asistencial**: sigue la decisión general (hoy no se auditan) y debe constar en la EIPD como decisión pendiente del DPO real; si se añade una pantalla de versiones anteriores o anuladas, su lectura se audita desde el primer día, y la lectura de Dirección Clínica (fase posterior) exigirá finalidad y auditoría previa; (5) **versiones anteriores sin pantalla**: el DPO real debe confirmar que cuentan como bloqueo (art. 32 LOPDGDD); (6) **plazo de 15 años** y su encaje en el catálogo de expurgo; (7) **EIPD**: riesgo de que una versión quede sin todos sus elementos (la BD no lo impide del todo; la lectura lo detecta y el informe lo dice) y de que la copia de la ficha no coincida con la receta electrónica. CJ debe validar si «No se sabe o no consta» admite intolerancias (hoy sí).
- **Fase 2 construida (enfermedades e intervenciones; script `0096`, 2026-11-16), con la segunda lectura del esquema por `dpo-residapp` (borrador; la valida una persona antes de datos reales):** admisible en desarrollo y con datos inventados; no necesita tablas ni permisos nuevos (reutiliza las de `0094` y `HEALTH_BACKGROUND_EDIT`). Las condiciones de la fase 1 se aplican también a ella. **Hecho en la pantalla** (condición C del DPO, con prueba): ayuda visible junto al campo («Solo enfermedades e intervenciones de esta persona. No escribas antecedentes de familiares, nombres de otras personas, explicaciones ni opiniones…»), nombre en un `<input>` de una línea con `maxlength` 100 (nunca un `textarea`), el año en su casilla y ningún campo de observaciones; la BD rechaza además un nombre de más de 100 caracteres o con CR/LF (defensa en profundidad). **Antes de datos reales:** (1) la **EIPD** añade el riesgo «datos de terceros o narrativa en el nombre del elemento» (la BD no puede impedirlo) y su mitigación: ayuda, límites, dato mínimo y procedimiento de corrección (el de «datos de otro residente» más el de «dato de un tercero»: versión de corrección y evaluar si es incidente), que se agrava mientras no exista la anulación de versiones (condición 1 de la fase 1) porque el texto erróneo queda en versiones anteriores; (2) **volver a corregir** la política de privacidad (`Privacy.cshtml`: quitar la marca de pendiente de las enfermedades; sigue pendiente la de medicación); (3) **informar a residentes y representantes** de que la lista completa, con los diagnósticos que tenga, viaja en cada derivación a Urgencias; el DPO real decidirá si hay diagnósticos de especial sensibilidad (salud mental, VIH, adicciones) que merezcan otro tratamiento en el PDF; (4) las dos tablas ya están previstas en el catálogo de expurgo. **Recomendable en el piloto:** una revisión por muestreo de los nombres de elementos por la dirección clínica o el DPO real, para detectar antecedentes familiares o narrativa (exigiría finalidad y auditoría; decisión del DPO real). **Abiertas para CJ u Orlando:** el tope técnico de 100 elementos (CJ pidió «no importa que crezca la lista») y la frase del informe para enfermedades, que dice «Contrastar con la documentación clínica del centro y con el residente o su familia» en vez de «hoja de tratamiento oficial» (esa hoja es de la medicación).
- **Fase 3 construida (medicación habitual; script `0097`, 2026-11-16), con la tercera lectura del esquema por `dpo-residapp` (borrador; la valida una persona antes de datos reales):** admisible en desarrollo y con datos inventados; el SQL no necesitó cambios obligatorios (se ajustó el tamaño de las columnas de la dosis y la pauta a 50 y 100). Reutiliza las tablas de `0094`/`0096` y `HEALTH_BACKGROUND_EDIT`; las condiciones de las fases 1 y 2 se aplican también a ella. **Hecho en la pantalla y en el informe** (con pruebas): texto fijo «Copia informativa: la fuente es la receta electrónica o la hoja de tratamiento oficial del centro; si no coinciden, manda la oficial» en la tarjeta, en el formulario y en el informe; fecha y perfil de la última modificación visibles antes de editar; «Pendiente» y «No se sabe o no consta» dicen que no equivalen a que no tome medicación y el estado «No refiere medicación habitual» no afirma «no toma»; dosis y pauta obligatorias (vale «no consta»; la aplicación exige al menos una letra o un número); tres `<input>` de una línea, sin `textarea`, sin observaciones y sin ninguna presentación de hoja de administración (sin rejilla por horas ni casillas); la ayuda dice que no se anote adherencia, motivo, quién la receta, fechas ni datos de terceros; la ayuda de `_Derivacion.cshtml` ya no pide repetir la medicación en «Información adicional» (dos copias discrepantes). La marca de pendiente de la política de privacidad pública (`Privacy.cshtml`) y su espejo (`politica-privacidad-portal.md`) se **quitaron** en el PR de la fase 3, con dos frases nuevas (copia informativa; cada cambio crea una versión nueva y las anteriores se conservan): **Orlando debe dar su visto bueno** a ese cambio del texto público. **Antes de datos reales:** (1) la **EIPD** analiza el daño al paciente por una dosis o pauta desactualizada o mal copiada, la inferencia de diagnósticos por los fármacos (psicótropos, antirretrovirales, tratamientos de adicciones) y el riesgo de datos de terceros, adherencia u observaciones en los tres campos (la BD no puede impedirlo); (2) **informar a residentes y representantes** de que la lista completa de medicación viaja en cada derivación a Urgencias; el DPO real decide si algún fármaco de especial sensibilidad merece otro trato en el PDF (opinión del DPO: no hace falta filtro); (3) la residencia, como responsable, necesita un **procedimiento escrito de actualización** que traslade a ResidApp los cambios de la receta o de la hoja de tratamiento, con la responsabilidad sobre la exactitud en el contrato de encargado y su anexo (ResidApp no regula la organización del centro); (4) **anulación de versiones** (condición 1 de la fase 1): con medicación se agrava, porque un error queda en versiones anteriores y en el `contenido_json` de informes ya firmados; mejor implementarla antes de datos reales o aceptar el riesgo por escrito con responsable y fecha, junto con un procedimiento de corrección de un informe firmado (llamar al servicio receptor y dejarlo escrito en el protocolo del evento); (5) **cero IA y cero importación**: sin dictado, sin lectura de recetas por OCR o IA y sin integración con la receta electrónica; cualquier cosa de ese tipo exige un ADR nuevo, contrato y EIPD. Desde el 2026-12-22, la prueba `AislamientoIaTests` vigila que ni la IA (`src/ResidApp.IA`, su código y sus prompts) ni lo que el dictado manda a Mistral nombren los tipos de la ficha o hablen de alergias, enfermedades o medicación: lee el texto del código y obliga a revisar cada uso nuevo, pero no demuestra que no lo haya, ni vigila lo que alguien diga al dictar; (6) **cualificación regulatoria escrita antes de cualquier alerta o cruce** (Reglamento (UE) 2017/745, regla 11): la ficha se queda en guardar, mostrar e imprimir; (7) datos de prueba, capturas y ejemplos del Manual, solo inventados; (8) tras restaurar una copia de seguridad, avisar al centro de que una ficha puede volver a una versión antigua. **Recomendable en el piloto:** revisión por muestreo de dosis y pauta (exigiría finalidad y auditoría; decisión del DPO real). **A validar por CJ:** que «No refiere medicación habitual» (y no «No toma») sea la frase; que la condición «si precisa» entre en la pauta tal como figura en la receta (el motivo de la prescripción sigue excluido); que «no consta» valga en dosis y pauta; que el tope técnico de 60 sea suficiente.

## 12. Licencia de la librería de PDF (decisión de Orlando del 2026-11-13)

**Estado (2026-11-15): el cambio a QuestPDF está hecho en la rama `feat-questpdf` (PR por fusionar).** El informe de derivación se genera con QuestPDF 2026.9.1 y `LicenseType.Community` (fijado en `ReferralReportPdfRenderer`, que es una declaración de quien explota ResidApp); PDFsharp 6.2.4 (MIT) solo queda en las pruebas de integración, para leer el PDF, y no se distribuye. **Sigue pendiente, antes del primer centro real:** que la sociedad titular compruebe que cumple la licencia Community (segunda viñeta de abajo) y, si no la cumple, comprar la licencia de QuestPDF. Lo que sigue describe la situación y la decisión de partida.

ResidApp generaba el informe de derivación con PDFsharp-MigraDoc **6.2.4 (licencia MIT)**. Desde la 6.5.0 la librería tiene doble licencia (AGPL o comercial de pago; comprobado en el `LICENSE` oficial de empira), por lo que Dependabot ignora esas versiones. Orlando decidió **quedarse en la 6.2.4 por ahora y pasar después a QuestPDF**. Antes del primer centro real o de privatizar el repositorio:

- **Hacer el cambio a QuestPDF** (solo afecta a `Pdf/ReferralReportPdfRenderer.cs` y `Pdf/PdfBranding.cs`) o, si no se hace, volver a decidir entre seguir en la 6.2.4 (MIT, sin arreglos nuevos de la librería) y comprar la licencia comercial.
- **Comprobar la licencia de QuestPDF para la entidad titular de ResidApp** (la sociedad que aún no existe): es gratuita por debajo de 1 millón de dólares de facturación anual y no lo es para empresas que cotizan en bolsa ni para el sector público; se autocertifica según su guía de selección de licencia (https://www.questpdf.com/license/guide.html). Si algún cliente fuera un centro público, comprobar también cómo le afecta.
- Al migrar, comparar el PDF nuevo con el actual (fuente Liberation Sans incrustada, icono en color en la cabecera, pie con huella SHA-256) y mantener la prueba de que el informe firmado no cambia.

## 13. Módulos opcionales por centro (ADR 0015, `0098`; decisiones de Orlando del 2026-11-16 y segunda lectura de `dpo-residapp`)

Plataforma enciende y apaga los módulos, solo ella y a petición del centro (sin apagado de emergencia global; para el dictado, el corte global es quitar `IA__Mistral__ApiKey` y, para la ayuda hablada, `IA__Ayuda__ApiKey`). El diseño es **admisible con condiciones**: el riesgo pasa al **retraso** entre la petición del centro y el apagado (cada hora es tratar contra una instrucción, RGPD art. 28.3.a), así que el plazo lo fija el anexo y la aplicación guarda cuándo llegó la petición y cuándo se ejecutó. Ficha de privacidad del dictado: `ficha-modulo-dictado-voz.md`. **Hoy no se cumple ninguna de estas condiciones; no se usa con un centro real hasta entonces.**

- **Papeles (los valida el DPO real o un abogado):**
  - Que el anexo de módulos valga como instrucción documentada del centro (art. 28.3.a), con el plazo de apagado fijado y la conciliación con la baja comercial.
  - Contrato de encargado (art. 28.3) y anexo de subencargados con Mistral como condicional (hace falta una parte contratante por el lado de ResidApp: hoy no hay sociedad titular).
  - **Plazo de conservación del historial de activaciones** y su reflejo en el registro de actividades. Criterio de partida: la duración de la activación más el plazo de prescripción que interese (infracciones muy graves tres años, graves dos y leves uno, LOPDGDD arts. 72 a 74); el plazo de las acciones contractuales no está en la base normativa local: **a verificar**. La tabla es inmutable: un expurgo futuro exigirá un procedimiento escrito, que no se construye ahora.
  - **Retención cero por escrito de Mistral**, con confirmación de que su acuerdo cubre datos de salud, región UE, entrenamiento desactivado y modelos no preliminares (anexo 4.1.c y 4.1.j). Es la condición bloqueante del dictado.
  - **Dirección y ubicación de Mistral (ADR 0011).** En producción la aplicación usa `api.eu.mistral.ai`. Antes de datos reales: (1) comprobar que ofrece los dos modelos y que funcionan las dos llamadas; (2) respuesta escrita de Mistral: que la garantía regional y la retención cero cubren las dos en esa dirección, en qué países se trata (su documentación dice UE y AELC, no solo UE) y qué se trata o guarda fuera de ellos; (3) producción sin `Entorno__Tipo=Desarrollo`, con `IA__Mistral__SoloUe=true`, y comprobado en el registro a qué dirección llama; (4) ningún dato real en un entorno declarado de desarrollo.
  - **Modelos fijos (2026-12-23):** el dictado usa `voxtral-mini-2602` y `mistral-small-2603` (lista cerrada en `IaOptions`). Antes de datos reales: confirmación escrita de Mistral de que la retención cero y el entrenamiento desactivado los cubren; **antes del 2027-02-28**, cuando la API europea da por en desuso `voxtral-mini-2602` (Mistral lo retira, como tarde, el 2027-04-30), elegir un reemplazo que no sea «Labs» ni «Public Preview» y cambiar la lista con un PR; si solo hay modelos en vista previa, el dictado no se activa en producción hasta nueva decisión; volver a medir la precisión con `tools/PruebaDictado` y nombrar el modelo y la fecha en la evaluación de impacto (`dictado-modelos-fijos-lectura-dpo.md`).
  - **Precisión del dictado: puede dejar sin anotar algo que se dijo, incluida una caída** (exactitud, RGPD art. 5.1.d; riesgo para la evaluación de impacto). Medido el 2026-12-25 con frases inventadas y solo texto (`tools/PruebaDictado`, `mistral-small-2603`): con las instrucciones v4 se perdieron 23 caídas de 84 en las 12 frases usadas para corregirlas, 2 de ellas sin ningún aviso porque se dictaron junto con otra cosa, y 1 de 66 en 15 frases que no se usaron; con las v5, ninguna. No es una garantía: son pocas frases, el modelo no contesta siempre igual y no se ha medido con voz. **También hay el error contrario:** las v5 anotan a veces como incidencia que se ha caído un objeto (14 de 24 con una bandeja) y marcaron «Camina con dificultad» en «va muy bien con el andador» (6 de 24; con las v4, 1 de 24); la persona lo ve y lo revisa antes de guardar. Antes de datos reales: medirlo con el modelo de producción, con voz y con frases nuevas, que CJ diga qué margen es aceptable, y recogerlo en la evaluación de impacto con el modelo, la versión de las instrucciones y la fecha.
  - Evaluación de impacto del centro que cubra el dictado, e información al personal y a los residentes o sus representantes.
  - Política de privacidad corregida (incremento 6), **incluida la frase del correo** (`Privacy.cshtml`, «Solo interviene si el centro los tiene activados»): el correo es base y se enciende por entorno, así que ningún módulo la vuelve cierta.
  - Salida completa de datos al fin del contrato (art. 28.3.g), que hoy no existe: bloqueante general del servicio, no solo de este módulo.
  - **Base y titularidad de los datos del operador en el historial:** el supuesto de la lectura es que ResidApp es responsable de esos datos (cuenta y perfil de quien opera Plataforma), con interés legítimo en acreditar el cumplimiento (art. 6.1.f) y sin supresión mientras dure la defensa de reclamaciones (art. 17.3.e); una línea en el registro de actividades de ResidApp como responsable y mención en el de encargada (art. 30). La política para profesionales debe decir que las acciones de Plataforma sobre módulos quedan registradas con su cuenta.
- **Técnicos (comprobados en el PR 1):** la activación y el apagado solo existen como caso de uso con su auditoría en la misma transacción (no hay activación por SQL suelto); prueba de «apagado o vencido y clave puesta, cero llamadas a Mistral» (hecha con el incremento 3: `DictadoCambioTests`, funcionales y unitarias); la aplicación no arranca en producción con `Modulos__ActivarTodos`.
- **Operativos:** suplente de Plataforma (con permiso mínimo en Azure; sin él el corte depende solo de Orlando) y el procedimiento escrito del corte por clave, **redactado en borrador el 2026-11-17** (`procedimiento-corte-global-dictado.md`: Orlando, menos de 4 horas en horario laborable; falta que lo valide una persona experta); aviso escrito a la persona autorizada del centro en cada alta, baja y vencimiento próximo (compensa que no haya pantalla de módulos para la Administración, incremento 5 descartado); procedimiento de cuentas de personal que cubra al operador que se va (la cuenta se desactiva, no se borra, para que el historial siga atribuible).
- **Pregunta abierta del DPO:** ámbito de la APDCAT frente a la AEPD para el centro piloto (depende de si es público, concertado o privado y de si todas sus plazas lo están; Llei 32/2010, art. 3). Afecta al contrato y al ENS, no al diseño.
- **A verificar:** la pantalla de auditoría del centro muestra hoy al actor de las acciones de Plataforma con el nombre visible de su cuenta (como ya ocurre con `CENTER_CREATE` y `ADMIN_PRINCIPAL_SET`), no con la palabra «Plataforma»; decidir si se quiere ocultar el nombre del operador (afecta a todos los eventos de Plataforma, no solo a los de módulos).

## 14. Citas externas de los residentes (`0101`, PR 1 de 6; diseño aprobado por Orlando el 2026-11-17 y lectura de `dpo-residapp` del mismo día, borrador)

Un registro de las citas del residente **fuera del centro** (pruebas, consultas, tratamientos), con un calendario para el personal y, más adelante, para la familia. Hoy solo existe la base de datos, las reglas y las pruebas: **ninguna pantalla** (llegan en los PR 2 a 6) y **nada se envía a la familia**. Con datos inventados no hay nada que validar todavía. **Toda la ficha de la cita es dato de salud** (RGPD, art. 4.15): saber que alguien tiene «cardiología, hospital X, el día 25» lo es, aunque cada campo suelto parezca inocente.

**Qué hace ya el PR 1 para proteger los datos** (lo prueba `CitasExternasTests`): listas cerradas y límites cortos que la propia base impone (lugar de 80 caracteres y «qué preparar» de 100, ambos de una línea, sin saltos; sin texto libre largo); cada cambio deja una fila de historial que nadie puede modificar ni borrar; la auditoría lleva solo identificadores, nunca el contenido; un centro no ve las citas de otro ni con el ámbito manipulado, y Enfermería y Medicina solo ven las de sus unidades; Plataforma no las ve; el permiso para que Enfermería registre (`EXTERNAL_APPOINTMENT_MANAGE`) nace apagado y solo lo concede Administración; y la baja del residente cancela solas sus citas de hoy en adelante, con causa y texto fijos (art. 25 y 32).

**Dos apartamientos de la recomendación del DPO, decididos por Orlando y que el centro debe aceptar por escrito en su EIPD** (la evaluación de impacto, el análisis de riesgos que el centro hace antes de empezar un tratamiento delicado):
- **La familia verá siempre la especialidad** de una cita visible (como contestó CJ, 4.2 A): el DPO recomendaba ocultar por defecto salud mental, oncología, infecciosas, adicciones, paliativos y genética. El personal puede elegir en una cita concreta «sin especialidad» u «oculta», y cada residente tendrá un interruptor «la familia no ve sus citas externas». Riesgo: que un familiar sepa algo que el residente no quería contarle (Ley 41/2002, art. 5.1).
- **El correo de 7 días saldrá en toda cita visible**, no solo en las que tienen algo que cubrir (4.5 B de CJ). Riesgo: más correos a más familiares autorizados, con más direcciones tratadas (RGPD, art. 5.1.c).

**Lo que valida una persona experta (DPO real o abogado) antes de usar la parte de la familia con familias reales** (las diez condiciones de la lectura del DPO, apartado 9.2):
1. La voluntad del residente: un procedimiento escrito de la residencia sobre qué puede ver cada familia y dónde se anota.
2. La base jurídica de la cita (art. 6 y 9.2.h) y de los datos del familiar que se ofrece a ayudar (6.1.f u otra).
3. El contrato de encargado con la agenda de citas externas en su objeto, el registro de actividades y la EIPD con el anexo de riesgos de este módulo.
4. La información al residente o su representante y a cada familiar (castellano y, si se pide, catalán).
5. La conservación del dato del familiar y de la ficha, y la política de borrar o bloquear (LOPDGDD, art. 32), que sigue sin decidir (apartado 8).
6. La lista de especialidades de la ficha, que es una propuesta del DPO a la espera de que CJ la revise.
7. FAM-10 y el alcance del producto actualizados por escrito.
8. La autoridad de control (AEPD o APDCAT) y, si el centro es público o concertado, el Esquema Nacional de Seguridad: **falta saber la titularidad del centro piloto y si tiene plazas concertadas**.
9. El contrato de Azure Communication Services, el paso B10 y DMARC en `quarantine` antes de enviar correos con direcciones reales (apartado 7).
10. Si algún día el módulo pasa a ser opcional (hoy es base), la exportación de sus datos y las condiciones de su ficha.

**A verificar** (no confirmado en texto literal): que `sw.js` no guarde respuestas del calendario en el dispositivo (PR 3); la terminología de `es_tutor_legal` frente a la Ley 8/2021; la regla 11 del Reglamento (UE) 2017/745 (un calendario no ayuda a decidir tratamientos, pero lo confirma una persona experta); y la Llei 12/2007.

**Límites conocidos del PR 1:** (1) la cita no guarda la unidad: se calcula con la ubicación vigente del residente, así que un traslado de unidad mueve su visibilidad, y un residente dado de baja deja de ser visible para Enfermería y Medicina (Administración sigue viéndolo); (2) el resumen previo de la baja que ve Administración todavía no cuenta las citas externas que se cancelarán (se añade con las pantallas del PR 2); (3) el texto de «qué preparar» y del motivo es de una línea, pero ninguna regla de la base impide escribir en él un dato clínico: lo único que lo frena es la ayuda visible junto al campo, que llega con las pantallas.

### 14.1 PR 5 (`0104`): la familia solo ve (2026-11-19; plan del apartado 10 de `docs/tareas/alta-prioridad/pendientes-citas-externas.md` con la lectura del DPO del 2026-11-18; borrador)

Desde este PR, si el centro lo abre, cada familiar autorizado ve en el Portal Familiar las citas de su residente: **solo ver**, sin botones de acción ni correos (llegan en el PR 6). Nace **apagado** en cada centro y, hasta que alguien lo restrinja, abierto para cada residente (art. 25.2). Con datos inventados no hay nada que validar todavía; con familias reales, sí.

**Qué hace para proteger los datos** (lo prueban `CitasExternasFamiliaTests`, `ExternalAppointmentFamilyViewTests` y `PortalFamiliarFlowTests`):

- **Una sola regla de visibilidad**, evaluada en cada lectura y sin caché en memoria: la familia ve una cita solo si el centro está encendido, el residente no está restringido y la cita no es «oculta». Sin fila de configuración, apagado. Si la consulta falla, no sale nada.
- **El nivel se aplica en el servidor, no en la pantalla:** de una cita «sin especialidad» la especialidad ni siquiera sale de la base (una prueba recorre todas las especialidades). La familia nunca recibe la nota «al terminar», el motivo de cancelar, quién se encarga del transporte, el historial ni quién registró la cita (una prueba fija las propiedades del modelo). Las realizadas y las «no se acudió» no se ven nunca; las canceladas, sin motivo, hasta su día; la lista llega a 90 días.
- **Un vínculo ajeno, un interruptor apagado, una cita oculta y una cita inexistente dan el mismo 404**, así que la dirección directa no distingue. Las pantallas llevan `Cache-Control: no-store`; ningún dato de la cita va en el título de la pestaña, en la dirección ni en un `aria-label`; el mes solo marca los días, sin decir cuál es la cita. El `sw.js` solo guarda ficheros estáticos y deja pasar las navegaciones por la red (comprobado en el código).
- **Encender el centro** lo hace Administración tras tres confirmaciones (la residencia informó a residentes y familias, tiene el procedimiento de voluntad del residente y actualizó su EIPD) y con el recuento de las citas que se verían; **el interruptor del residente** lo cambian Administración y la Enfermería de su unidad (sin el permiso de gestionar citas). Todos los cambios son filas de solo añadir (nadie las modifica ni las borra) y se auditan con solo identificadores, sin texto libre.

**Riesgos que deben constar por escrito en la EIPD del centro y que valida la persona experta:**

1. **El interruptor del residente es todo o nada:** no distingue entre familiares. «A mi hija no se lo cuentes» solo se resuelve ocultando una cita concreta o retirando a ese familiar del acceso. Queda abierta la decisión de un nivel por familiar (Orlando, CJ y el DPO real).
2. Al encender el centro, las citas ya registradas (todas nacieron visibles) pasan a verse; por eso la confirmación con recuento.
3. Que el botón «Citas fuera del centro» aparezca o desaparezca dice algo: si se restringe a un residente, un familiar atento lo deduce. Aceptado.
4. La frecuencia de las marcas del mes y el patrón semanal pueden delatar un tratamiento aunque no salga la especialidad; el lugar y «qué preparar» son texto libre de una línea y pueden repetirla. El límite de 90 días lo reduce.
5. Lo que un familiar ya vio antes de una restricción no se puede deshacer.
6. La decisión de que la familia vea siempre la especialidad de una cita visible (apartamiento del DPO, apartado 14) consta por escrito en la EIPD con responsable y fecha.
7. Las lecturas de la familia no se auditan (decisión general del portal).
8. **La frase de la pantalla** «Esta información la ve quien está autorizado a acompañar a [nombre] y solo en la medida en que él o ella lo permite» solo es cierta si el centro tiene de verdad el procedimiento de voluntad del residente. Administración lo confirma al encender, pero nadie lo comprueba: lo valida la persona experta.

**Decide la persona experta (con Orlando y CJ):** si encender el interruptor del centro debe hacerlo Dirección y no Administración; si el nivel «sin especialidad» debe bajar a «Cita fuera del centro» (es un cambio de una línea); si hace falta un nivel por familiar; y el plazo de conservación de las filas de los interruptores (sin decidir, como el del historial de módulos).

**Para el PR 6 (resuelto en 14.2):** con el interruptor del residente apagado desaparecen las tareas y no salen correos, y el correo comprueba la cuenta del familiar, que `AccessibleLinks` no mira.

### 14.2 PR 6 (`0105`): la familia actúa y los correos (2026-11-19; plan del apartado 11 de `docs/tareas/alta-prioridad/pendientes-citas-externas.md` con la lectura del DPO del mismo día; borrador)

Desde este PR, la familia puede **ofrecerse a llevar o acompañar** («Me encargo yo»), soltarlo («Ya no puedo») o decir que no puede («No puedo»), y, si el centro lo enciende, recibe **avisos por correo** (a 7 días, la víspera y, a los 2 días, solo si sigue sin cubrir). Es un tratamiento nuevo de datos **del familiar** (que se ha encargado de una cita, o que no puede), no solo del residente. Con datos inventados no hay nada que validar todavía; con familias reales, sí. **No se envía ningún correo real hasta que la persona experta valide la base jurídica y los textos.**

**Qué hace para proteger los datos** (lo prueban `CitasExternasFamiliaActuaBaseTests`, `CitasExternasFamiliaActuaTests`, `AvisosCitasExternasCorreoTests`, `AislamientoPortalFamiliarTests` y `PortalFamiliarFlowTests`):

- **La asignación es atómica:** de dos pulsaciones a la vez gana una y la otra recibe «ya lo tiene otra persona» (índice único en la base). Lo guardado es el **vínculo** del familiar con el residente, no su nombre ni su cuenta; el nombre se resuelve al leer, así que al anonimizar a un familiar (`0087`) sale «Persona anonimizada» y su encargo deja de contar. Las demás familias solo ven «lo hará un familiar»; el nombre lo ven Administración y Enfermería con el permiso de gestionar citas; Medicina y el Auxiliar, no.
- **Quien lo tiene hoy se calcula al leer:** si la cita se reprograma, cambia de modo o se cancela, o la persona pierde el acceso (autorización revocada, cuenta suspendida, perfil de familia revocado, invitación sin aceptar, residente suspendido o de baja), el encargo deja de contar sin escribir nada. El botón, la tarea y el correo usan **la regla del PR 5** y la misma regla de acceso, no copias.
- **«No puedo»** se guarda por persona y cita, es revocable, excluye a esa persona del correo «sigue sin cubrir» y el personal ve **solo un recuento**, nunca quién ni un total por familiar (no se perfila a las familias).
- **Los correos** son plantillas propias (`AVISO_CITA_EXTERNA` y `AVISO_CITA_EXTERNA_SIN_CUBRIR`), con un texto que no dice ni cuándo, ni dónde, ni de qué: solo que hay un aviso sobre una cita. Un mensaje por persona, sin copia ni copia oculta. A 7 días y la víspera van a quien tiene un encargo y, si nadie, a todas las personas autorizadas con correo confirmado; a 2 días, solo si la familia aún puede cubrir algo y no a quien se encargó o dijo «No puedo». **La comprobación se repite al enviar** y el aviso queda omitido, con un motivo cerrado, si alguien se encargó, la cita se movió, se ocultó o se canceló, el residente se restringió, el centro apagó los correos, la persona se dio de baja o ya no tiene acceso. Interruptor del entorno, del centro (apagado por defecto; solo Administración, con confirmación y con las familias ya abiertas) y franja de las 10:00 a las 18:59, hora de Madrid. La clave de envío incluye al familiar: con la anterior (`UX_envios_correo_referencia`) solo se habría reservado el primero y los demás se habrían perdido sin aviso.
- **El rol de la tarea** no lee el lugar, la especialidad ni «qué preparar» de la cita, ni los encargos: reserva y comprueba con procedimientos que devuelven solo un motivo cerrado, la cuenta y el vínculo (una prueba lo comprueba con el rol real).
- **Información previa y baja (art. 13 y 21.4):** una línea fija junto a «Me encargo yo» («el personal del centro verá tu nombre; otros familiares solo verán que lo hará un familiar; el centro no te llamará solo por esto»), una frase aparte en cada correo («Si no quieres recibir estos avisos, díselo a la Administración del centro») y el texto ampliado junto al campo del correo de la ficha del familiar. La baja la registra Administración, por persona (vale para todos sus residentes del centro), desde «Lo que ve la familia» del residente; no hay baja en el portal todavía.
- **Auditoría** solo con identificadores y perfil `FAMILIAR` (tomar, soltar, «No puedo», deshacerlo; encender o apagar los correos del centro; baja o alta de una persona). Los correos no se auditan: su huella es la fila de `envios_correo` (sin dirección).

**Riesgos que deben constar por escrito en la EIPD del centro y que valida la persona experta:**

1. **Volumen de correo** (decisión 8 de Orlando): el aviso de 7 días sale en toda cita visible, también a quien no tiene nada que cubrir, y a todos si nadie se ha encargado. El DPO lo admite porque desde el PR 5 la familia ya ve la cita (el correo no añade ningún dato, solo empuje), pero **debe constar como riesgo aceptado con responsable y fecha**. La persona que no quiera recibirlo se da de baja con Administración.
2. **«No puedo» es un dato nuevo del familiar** y no puede usarse para valorar a las familias (sin contadores históricos ni informes por persona). Con solo dos familiares, el recuento permite deducir quién fue; se acepta.
3. **El interruptor del residente sigue siendo todo o nada** (14.1, punto 1) y el correo a «todos» lo hereda.
4. **Encargo desfasado:** no hay aviso de cambio para las citas externas. Si el centro reprograma o cancela, quien se había encargado deja de constar, pero solo se entera si entra en el portal. Un encargo puede «resucitar» si el modo de la cita vuelve a ser de familia en la misma fecha. Aceptado.
5. **Falsa seguridad de «Me encargo yo»:** la familia puede creer que el centro ya lo ha confirmado. La pantalla dice que no sustituye al teléfono; para el personal figura «ofrecido, sin confirmar» hasta que lo confirma.
6. **Correo a quien ya no debería recibirlo:** se evita con la comprobación al enviar (cuenta, perfil de familia, activación, autorización mirada en la fecha de la cita, baja, interruptores), pero la residencia debe **registrar a tiempo el fallecimiento o la baja del residente**: es lo que corta los avisos.
7. **Lo que ve el personal del aviso de «Ya no puedo»:** no hay un aviso nuevo; la cita vuelve a la lista «Citas externas con algo sin cubrir» del inicio de Administración, que solo incluye las que empiezan dentro de 7 días.
8. **Retención:** sin decidir. Propuesta del DPO: 12 meses desde la fecha de la cita para los encargos y los «No puedo» (como `envios_correo`), y borrado antes con el expurgo del residente. Ver `expurgo-y-supresion.md`.

**Antes de enviar el primer correo real, lo valida la persona experta:** la base jurídica del dato del familiar (interés legítimo, art. 6.1.f, o misión pública, 6.1.e) y su cláusula; la información previa y el mecanismo de baja; la retención; el contrato y la configuración de Azure Communication Services (B10 y DMARC en `quarantine`, apartado 7); el catalán de las plantillas; la decisión «borrar o bloquear» de un familiar (art. 32 LOPDGDD, apartado 3 de `expurgo-y-supresion.md`); y, por escrito, que CJ da por incluidos estos avisos en FAM-10.

**Decisiones mías de ingeniería que Orlando puede cambiar:** el aviso de 2 días solo sale si la familia aún tiene algo que cubrir (no si lo que falta es del centro o de una ambulancia); el interruptor de correos del centro pide **una** confirmación (que se informó a las familias), no tres como el de las citas; y la baja del correo vale para todos los residentes de esa persona.

## 15. Acceso excepcional del equipo técnico a datos de un centro (pendiente heredado de la matriz de permisos del prototipo, sección 14, que está en la etiqueta `legado-cloudflare-final`; borrador de `dpo-residapp` del 2026-11-18)

Quien opera ResidApp (hoy Orlando) podría necesitar ver datos reales de un centro: una avería, restaurar una copia de seguridad, un incidente. Puede hacerlo desde Azure o entrando en la base de datos (donde se guarda todo), sin pasar por la aplicación ni por sus permisos. El ADR 0014 (apartado 5, propuesta aplazada) fija los principios; antes de datos reales hay que cerrarlos:

- **No es un séptimo perfil.** Plataforma sigue sin ver nada clínico (apartado 9). Es un procedimiento, no una cuenta ni un permiso permanente.
- **Temporal, mínimo y auditado:** solo con motivo escrito (instrucción del centro o incidente), acceso que caduca, solo lo imprescindible y registro de cada intervención (quién, cuándo, para qué; sin copiar contenido).
- **Base legal ya verificada:** el encargado trata datos solo con instrucciones documentadas (RGPD 28.3.a y 29), con compromiso de confidencialidad de cada persona autorizada (28.3.b; LOPDGDD 5) y avisa «sin dilación indebida» de una brecha (33.2).
- **Decide una persona (DPO real o abogado, con Orlando):** quién autoriza (¿siempre el centro, o ResidApp sola en una urgencia?); cómo y en cuánto tiempo se avisa al centro de un acceso que no es brecha (**a verificar**; no hay plazo fijado en la norma local); caducidad máxima; dónde se registra y cuánto se conserva; quién revisa el registro si solo hay una persona técnica; cláusula en el contrato.
- **A verificar:** si el art. 16.4 y 16.6 de la Ley 41/2002 y el art. 11.4 y 11.6 de la Llei 21/2000 (acceso del personal solo a lo relacionado con sus funciones, deber de secreto) alcanzan a un encargado externo.
- **Efecto en los otros papeles (solo anotado; no redactado):** el contrato de encargado necesita una cláusula (28.3.a, 28.3.b y 28.3.h), la EIPD el riesgo de acceso privilegiado y el registro de actividades del encargado (30.2.d) las medidas de seguridad.

Textos del BOE consolidados, no oficiales (`normativa-local\INDICE.md`, comprobación del 2026-11-12). Las citas del RGPD y de la LOPDGDD de este apartado se cotejaron con `normativa-local\` el 2026-11-18.

## 16. Traslado de un residente por Enfermería con permiso (`0108`; decisión de Orlando del 2026-11-20 y lectura de `dpo-residapp`)

Desde el script `0108`, Enfermería puede trasladar a un residente de unidad, habitación o plaza si Administración le concede el permiso `RESIDENT_TRANSFER` (apagado por defecto). Lectura completa, condiciones de código y su estado: `docs/privacidad/traslado-por-enfermeria-lectura-dpo.md` (**admisible con condiciones; lo valida una persona**).

- **Antes de datos reales, de una persona:** la base jurídica del traslado por Enfermería y por Administración (art. 9.2.h RGPD; Llei 21/2000, art. 11), una entrada nueva en el registro de actividades, un anexo en la EIPD general (visibilidad, disponibilidad e integridad), un párrafo en la información al personal (con asesoría laboral) y que el centro decida por escrito a quién concede el permiso y quién revisa los traslados.
- **Pregunta para CJ (clínica):** si Enfermería puede cancelar, al trasladar, el borrador de basal creado por Medicina (Orlando eligió cancelar y avisar a quien lo creó, 14 días).

## 17. Pulsera NFC con PIN (I5 del ADR 0007; decisiones de Orlando del 2026-11-20 y lectura de `dpo-residapp`; nada construido)

Entrada rápida de la Auxiliar en tablets compartidas con pulsera NTAG 424 DNA y PIN. Lectura completa y condiciones: `docs/privacidad/pulsera-nfc-pin-lectura-dpo.md` (**admisible con condiciones; en desarrollo con datos de prueba sí, con datos reales no hasta cerrar lo de abajo**; lo valida una persona). Guías: `docs/seguridad/pulsera-nfc-guia-implementacion.md`, `docs/seguridad/pulsera-nfc-guia-administracion.md` (con el texto para el personal) y `docs/seguridad/pulsera-nfc-especificacion-compra.md`.

- **Bloqueantes antes de datos reales:** plazo y vía de borrado de `eventos_acceso` (hoy inmutable y con la IP); validación de una persona (base jurídica, autoridad de control, ponderación); **laboralista** (voluntariedad, consulta a la representación del personal, pulsera perdida, exclusión del registro de jornada); texto al personal entregado antes de activar; registro de actividades, anexo de la EIPD y política de privacidad; contrato de suministro y procedimiento del centro; prueba con las tablets reales; Key Vault en producción; y que **CJ apruebe la lista blanca** de acciones de una sesión de pulsera.
- **Decidido por Orlando:** solo se ofrece en tablets compartidas registradas (D0 a D2 del ADR 0016 antes de la pulsera); se descarta la llave FIDO2; solo Auxiliar; voluntaria y apagada por defecto.
- **No se registra** cada lectura de la pulsera ni la tablet usada (sería un control de horarios y ubicación del personal).

## 18. Centro en una zona horaria fuera de España (estudio aparte, fuera del repositorio; nada construido)

Un centro fuera de España exige un **estudio de cumplimiento propio** (normativa local, dónde se alojan los datos, transferencia internacional) que se mantiene **fuera del repositorio**, porque el repositorio es público. La zona horaria de ese centro no se activa sin ese estudio (F4 de `docs/producto/zonas-horarias-por-centro-estudio.md`). **Con datos de prueba sí; con datos reales no, hasta que lo cierre una persona experta.** No se escribe en el repositorio el nombre, el titular ni la dirección de ese centro.

## 19. Zona horaria por centro (script 0109, F1; lectura de `dpo-residapp` del 2026-11-21 en `docs/privacidad/zona-horaria-centro-lectura-dpo.md`)

Admisible: la zona de un centro y los recuentos de lo afectado **no son datos personales**; la cuenta del operador que la fija sí (seudónimo, como en `modulos_centro`).

- **Plazo de conservación de `zonas_centro`:** sin decidir, igual que `modulos_centro`; que lo fije una persona en el mismo acto que el de los módulos.
- **Registro de actividades de ResidApp (art. 30.2):** una línea para la zona horaria del centro y quién la fija.
- **La zona la declara el centro al darse de alta** y Plataforma solo la ejecuta (instrucción documentada, art. 28.3.a): que conste en el alta o el contrato del centro.
- **Nombre de la cuenta operadora:** la historia de la zona en la pantalla de Plataforma no lo muestra, pero **la auditoría de la Administración del centro sí muestra el nombre de la cuenta que hizo un cambio de Plataforma** (como en los módulos o el alta del centro; comportamiento anterior a este script). El DPO recomienda mostrar al centro «Plataforma de ResidApp» y no la cuenta: decidirlo para todos los eventos de Plataforma a la vez.
- **A validar con ingeniería y CJ:** cómo se muestran las horas históricas tras un cambio de ubicación, y que un informe firmado no cambie de hora al reimprimirse.
- **Una zona fuera de España no se añade al catálogo sin su propio estudio** (apartado 18).

## 20. Tipo de servicio de cada unidad (ADR 0020, script `0126`; lecturas de `dpo-residapp` del 2026-12-04 en `unidades-dos-tipos-lectura-dpo.md` y `script-0126-lectura-dpo.md`)

El `0126` pasa el tipo de servicio del centro a cada unidad y a una lista de servicios del centro. Hasta el `0127` cada centro tiene exactamente uno, y lo impone la base. No trata datos nuevos de residentes.

- **Plazo de conservación** de `servicios_centro_constancia`, `tipos_servicio_unidad` y `tipos_servicio_centro` (cerrada desde el `0126`): sin decidir, el mismo que `modulos_centro` (`expurgo-y-supresion.md`, apartado 1.5).
- **A validar por el DPO real o abogado:** que para el servicio inicial basta la instrucción del contrato y del alta del centro, sin una petición aparte (RGPD art. 28.3.a), y cómo recoge el contrato los servicios; y que apagar la asistencia al corregir el servicio de un centro, que hace Plataforma, queda dentro de la instrucción del responsable.
- **Qué ve Plataforma:** la constancia de los servicios de todos los centros, con la cuenta del operador (como en `modulos_centro`), y de la constancia del tipo de cada unidad solo las líneas que firma Plataforma (Orlando, 2026-12-04). Nunca personas ni ocupación.
- **Con cada centro, antes de datos reales:** comprobar que no usa ya una unidad de una «Residencia» como unidad de día. Una vez ocupada, ya no se podría corregir (ADR 0020, «Decidido antes del script `0126`», punto 1).
- **Comprobar solo con lecturas:** que todo centro salvo el reservado tiene exactamente un servicio en la lista y que todo centro creado después del `0126` tiene su línea `ALTA_CENTRO` (segunda lectura del DPO).
- **Ningún centro con dos servicios** hasta que estén las reglas por persona del `0127`, con su propia lectura del DPO.

### 20.1 Segundo servicio y asistencia por persona (script `0127`, PR A; lectura de `dpo-residapp` del 2026-12-05 en `script-0127-lectura-dpo.md`)

El `0127` permite que un centro tenga los dos servicios y aplica las reglas de la asistencia a cada persona según la unidad en la que estaba cada día. Las pantallas llegan con el PR B. Las decisiones citadas por número son las del ADR 0020, apartado «Decidido antes del script `0127`».

- **Ningún centro real con dos servicios sin el PR B fusionado** y sin que el centro haya revisado su EIPD y su registro de actividades (RGPD art. 35.11). Hasta entonces, un centro mixto solo existe con datos ficticios y por procedimientos que ninguna pantalla llama.
- **Límites del día:** la fecha es la local del centro (su zona horaria). El día del traslado cuenta en los dos servicios (decisión 4; CJ lo confirmó en su pregunta 2.1). Una etapa de día la corta cualquier día completo fuera de una unidad de día (decisión 5).
- **Horario de comunicados por servicio:** `comunicados_horario_centro` tiene una fila por servicio y su historial dice de qué servicio es cada cambio. Un comunicado toma el horario del servicio de la ubicación actual de la persona o, de baja, el de la unidad del episodio; nunca el horario por defecto en un centro con varios servicios (decisión 6 y ADR 0020, «Decidido al construir el `0127`»).
- **Comprobar solo con lecturas, tras aplicar el `0127` en cada base:** que todo centro salvo el reservado sigue con un solo servicio; que ninguno tiene líneas nuevas en las dos constancias; que cada fila del horario es del servicio de su centro; que las filas del historial del horario anteriores al `0127` tienen el servicio nulo; y cuántas marcas de asistencia caen fuera de una etapa de día (`dbo.fn_etapas_dia`). Con la aplicación real no puede haber ninguna, porque la ficha y la primera ubicación nacen juntas; en la base local de desarrollo hubo 8, de una preparación a mano que atrasó la ficha y no la entrada. Se conservan, pero esos días la persona ya no sale en la lista. **Azure dev, 2026-12-05:** todo a cero (también las ausencias programadas de una etapa anterior, que ya no se muestran).
- **A validar por el DPO real o abogado:** que referencia, vía y fecha de la petición bastan como instrucción documentada (art. 28.3.a) y que el contrato de encargado recoge añadir o quitar un servicio, crear una unidad y corregir su tipo; el apagado automático de la asistencia al desactivar la última unidad de día o al dar de baja el servicio; los plazos del horario por servicio y de su historial (`expurgo-y-supresion.md`, apartado 1.5).
- **Escritos el 2026-12-21, sin validar ni ensayar:** el documento de operación de Plataforma que regula la prueba de cada petición del centro (decisión 9; `operacion-plataforma-prueba-peticiones-centro.md`) y la vía manual de acceso a la asistencia y al regreso a casa de quien ya no está en una unidad de día (decisión 10; `procedimiento-derechos-anexo-asistencia-via-manual.md`), que abarca la nota, el motivo, las ausencias anuladas y las versiones anteriores: ocultarlas no sustituye al derecho. **La rectificación ya no va por esa vía:** la hace la Administración del centro en «Corregir asistencia» (ADR 0019, punto 12; script `0141`; `correccion-asistencia-baja-suspension-lectura-dpo.md`). **Falta, antes de datos reales:** contratar el buzón de ResidApp donde se guarda la prueba, nombrar al suplente, las decisiones de Orlando que listan los dos documentos, el ensayo con datos inventados y la validación de la persona experta.
- **Lectura del 2026-12-10** (`unidades-dos-tipos-etiqueta-y-familia-lectura-dpo.md`): la información del centro a residentes y representantes dice que la familia autorizada ve en el portal si la persona está en la residencia o en el centro de día (RGPD arts. 12 y 13); corregir en un centro que dio de baja el servicio de Centro de Día está resuelto en «Corregir asistencia» (2026-12-21); y la persona experta valida la propiedad del servicio en las citas de la familia y la solo consulta.

## 21. Panel de servicio de Plataforma (`/Plataforma/Panel`; lecturas de `dpo-residapp` del 2026-11-10 y del 2026-12-10, borradores)

Cuenta entradas e intentos fallidos de todas las cuentas (también familias y Plataforma; Orlando, 2026-12-10), por día o por semana, y las cuentas de personal bloqueadas y con passkey. Solo recuentos. **Con datos de prueba sí; con datos reales no hasta cerrar los puntos 1 y 2** (ningún ajuste lo impide: el freno es esta lista).

1. Plazo y vía de borrado de `eventos_acceso` (apartados 8 y 10).
2. Cifra mínima: desde qué número se enseña cada cifra. Agrupar por semana no basta (en «7 días» se ve por día y las semanas de los extremos pueden ser de un solo día). La cifra de hoy cambia al recargar, así que con pocos usuarios dejaría ver a qué hora entra alguien: valorar enseñar solo días cerrados.
3. **Registro de actividades y contrato de encargado.** El registro de ResidApp como encargada (RGPD art. 30.2) está sin redactar y debe recoger la finalidad de seguridad y disponibilidad del servicio, con el registro de entradas de todas las cuentas y los recuentos del panel. El contrato de encargado con cada centro debe incluir esa finalidad como instrucción (arts. 28.3 y 28.3.a), sin uso comercial ni para medir la actividad de personas o centros (art. 28.10).
4. Información al personal y a las familias (política, apartados 2.2 a 2.4): la valida una persona experta.

## 22. Regreso a casa del Centro de Día (ADR 0021, script `0130`; lectura de `dpo-residapp` del 2026-12-11 en `centro-de-dia-regreso-a-casa-lectura-dpo.md`, borrador)

Cómo vuelve cada persona (cuatro opciones) y el nombre de quien no puede llevársela (un dato de un tercero). **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Información a las personas atendidas, a sus representantes y a sus familias (general: que la función existe, nunca quién está anotado ni sobre quién), y a las personas de la lista de restricciones (informar a las familias no la sustituye, aunque sean familiares): o se les informa, o el centro deja por escrito la ponderación de «esfuerzo desproporcionado» (art. 14.5.b RGPD) y publica información general. La firma el centro, no ResidApp.
2. Una vía manual de supresión o bloqueo de un nombre, escrita (2026-12-21, sin validar: `procedimiento-derechos-anexo-asistencia-via-manual.md`, apartado 7) y **ensayada**. En la aplicación, Administración borra un nombre de una entrada vigente o al retirarla (`suprimir_nombre_restriccion`), también si la persona ya no asiste (al retirarla, en «Corregir asistencia»); el de una entrada ya retirada no se ve en ninguna pantalla y **no puede borrarse con ese procedimiento** sin suplantar la sesión de una Administración (la auditoría diría algo falso): la vía manual es un borrado directo con instrucción escrita del centro y constancia de quién y cuándo (lectura de `dpo-residapp`, 2026-12-12). La persona experta valida además que la baja de una entrada equivale a bloqueo (art. 32 LOPDGDD), que borrar sin bloqueo previo es admisible para errores y supresiones concedidas, y que una petición de supresión de la persona anotada la decide el centro antes de borrar (arts. 17.3 y 21 RGPD; la pantalla ya lo dice).
3. Plazos de conservación decididos (cada tabla el suyo; el nombre, el más corto) y la purga automática construida antes de que venza el primero.
4. Registro de actividades (una línea), evaluación de impacto (cinco riesgos) y cláusula de encargo con las categorías nuevas (el tercero como interesado).
5. Que la persona experta valide las bases jurídicas (con titularidad pública el art. 6.1.f no vale), quién puede pedir una restricción y el límite del centro para negar una entrega a un adulto con capacidad, y si el nombre es proporcionado frente a una simple marca.
6. Que CJ conteste sus preguntas (`centro-de-dia-pendiente-cj`, temas 1 y 2). Que la baja solo de Administración encaja en la práctica del centro lo confirmó el 2026-12-26 (`tus-respuestas-diciembre-cj`, 3.1; es una condición del DPO, no un valor que CJ elija; cambiarla pasa por la persona experta). Quién anota y quién ve y las 5 entradas por persona los confirmó el 2026-12-19 (`confirmaciones-rapidas-cj`, 3.6 y 3.7).
7. Leer el dictamen WP260 del CEPD sobre transparencia, que no se pudo abrir, y añadirlo a `normativa-local/`.

## 23. Aportar a un borrador de basal ajeno (sin script; decisiones de Orlando del 2026-12-18 y lectura de `dpo-residapp` del mismo día, borrador)

Puede aportar quien tenga, en la unidad del borrador, el permiso que haría falta para crearlo. Quien lo creó ve el nombre, el perfil y la fecha de cada cambio ajeno, solo antes de firmar y solo en el borrador y
en su confirmación; quien aporta no ve nombres, y la versión firmada no los enseña (en la base consta, como antes, qué cuenta guardó cada parte). Cada aportación deja una fila de auditoría sin contenido
(quién, cuándo, qué parte y qué borrador). Se aparta de «el perfil, sin el nombre» del historial (2026-12-17) porque el borrador es un documento de trabajo que ve una sola persona, y el historial lo ven
muchas. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Que una persona experta valide que un borrador sin firmar no es historia clínica a efectos del art. 9.3 de la Llei 21/2000. Si lo fuera, habría que conservar las versiones intermedias, y hoy cada parte
   guarda solo lo último.
2. Que valide que enseñar el nombre solo a quien creó el borrador, y solo antes de firmar, es proporcionado.
3. Que la información al personal lo mencione (por ejemplo: «Si aportas a un borrador de basal de otra persona, esa persona verá tu nombre, tu perfil y la fecha de cada cambio antes de firmarlo»).
4. Una línea en el registro de actividades (aportaciones al basal y su auditoría) y la mención en la evaluación de impacto (integridad: lo que otra persona guardó mientras se tenía abierto no se pisa).
5. El plazo de conservación de esas filas de auditoría, sin decidir.

## 24. Cancelar un borrador de basal cuando quien lo creó ya no puede firmarlo (script `0138`; decisiones de Orlando del 2026-12-18 y lectura de `dpo-residapp` del mismo día, borrador)

Si desde la cuenta y el perfil que crearon un borrador de basal ya no se puede firmar (cuenta desactivada, o sin ese perfil, la unidad o el permiso), lo puede cancelar quien pueda aportar (apartado 23). Quien
cancela no ve el nombre de quien lo creó ni la causa: solo «Este borrador lo dejó abierto otra persona y ahora no puede continuarlo desde la aplicación». El motivo es obligatorio, de 300 caracteres como mucho,
con una ayuda para no escribir nombres, datos de salud ni motivos personales o laborales. Queda solo en la fila del borrador, que después no se puede cambiar. La cancelación deja una fila de auditoría sin el
motivo y sale en la trazabilidad de Dirección Clínica con quien la hizo. Quien lo creó, si sigue entrando, ve en la ficha del residente durante 14 días que otra persona lo canceló, sin su nombre ni el motivo.
**Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Los puntos 1, 4 y 5 del apartado 23 valen también aquí. El 1 pesa más, porque ahora cancela otra persona: si el borrador fuera historia clínica, habría que conservar lo que tenía al cancelarse (la fila del
   borrador no se borra, pero cada parte guarda solo lo último).
2. El motivo en texto libre: aunque la ayuda lo pida, puede acabar contando por qué no está quien lo creó, y no se puede retirar después (el mismo asunto que `historial-tras-traslado-05-conservacion-motivo-y-purga.md`).
   Que una persona experta valide que la ayuda y el límite bastan, o si hace falta una lista cerrada de motivos (lo que `dpo-residapp` ve aún mejor).
3. Que valide que Dirección Clínica vea esta cancelación en la trazabilidad, con quien la hizo (decidido así por ser un acto excepcional sobre el trabajo de otra persona).
4. Que la información al personal lo mencione (por ejemplo: «Si ya no puedes firmar un borrador que dejaste abierto, otra persona con el permiso necesario podrá cancelarlo indicando un motivo»).
5. Una línea en el registro de actividades («cancelación de un borrador de basal por otra persona» y su fila de auditoría) y el plazo de conservación de esa fila, sin decidir, como el de las del apartado 23
   (art. 5.1.e del RGPD).

## 25. Aviso de baja y cierre «por baja» de un episodio (script `0139`; decisiones de Orlando del 2026-12-20 y lectura de `dpo-residapp` del mismo día en `cierre-por-baja-lectura-dpo.md`, borrador)

Administración puede avisar a Enfermería y Medicina de que una baja espera a que se cierren los episodios abiertos del residente. El aviso guarda quién avisó y cuándo, sin el motivo de la baja, y caduca a
los 30 días. Mientras haya aviso, cada perfil cierra «por baja» los episodios que lleva, con un motivo de texto libre de 300 caracteres como mucho y sin valoración. El cierre queda en una tabla que no se
puede cambiar y el episodio queda cerrado con un código propio. La auditoría registra aviso, retirada y cierre sin el texto del motivo; Dirección Clínica ve en su trazabilidad que se cerró por baja y
quién lo hizo, sin el motivo. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Que una persona experta valide que el cierre «por baja» y su motivo son historia clínica, con el plazo de 15 años desde la última baja, y quién es la «dirección médica» que decide su conservación
   (Llei 21/2000, art. 12.8). Lo mismo para la pregunta de si una residencia cuenta como centro sanitario a efectos del art. 12.
2. El motivo en texto libre no se puede retirar una vez escrito, aunque la ayuda pide no escribir el motivo de la baja, nombres ni diagnósticos nuevos. Es el mismo asunto que
   `historial-tras-traslado-05-conservacion-motivo-y-purga.md`. Que una persona experta valide que la ayuda y el límite bastan, o si hace falta una lista cerrada de motivos con texto opcional corto (las
   opciones las fija CJ), y que haya una vía escrita y ensayada para retirar solo el texto de un motivo.
3. Que una persona experta valide que cerrar sin valoración, a petición de Administración y con el residente sin baja todavía, es compatible con la documentación clínica (Ley 41/2002 art. 15.4 y
   Llei 21/2000 art. 9.3). La pantalla de cierre dice cuándo avisó Administración, sin el nombre de quien avisó (decisión de Orlando, 2026-12-20), y que el cierre no se deshace.
4. El plazo del aviso retirado o terminado sin cierre que dependa de él (art. 5.1.e del RGPD), sin decidir, y el plazo de las filas de auditoría de aviso, retirada y cierre, como las del apartado 23. Que la
   residencia confirme o cambie la caducidad de 30 días. Que ambas tablas entren en el catálogo del expurgo (`expurgo-y-supresion.md`, apartado 1.5) y en el del procedimiento de derechos.
5. Que la información al personal lo mencione. Por ejemplo: «Si avisas de una baja, el personal de Enfermería y Medicina de la unidad verá el nombre del residente y que una baja espera; queda registrado
   quién avisó y cuándo» y «Si cierras un episodio por baja, queda registrado con tu nombre, tu perfil, la fecha y el motivo que escribas, como parte de la historia clínica del residente».
6. Una línea en el registro de actividades para cada tabla («aviso de baja» y «cierre de un episodio por baja») y la mención en la evaluación de impacto: integridad (un cierre sin valoración que no se puede
   deshacer) y finalidad cerrada (no se usa para medir con qué rapidez cierra cada persona ni para indicadores de personal).
7. Que la persona experta valide, junto con las condiciones de `0075` (apartado 3), que Dirección Clínica vea en la trazabilidad el cierre «por baja» con quien lo hizo.

## 26. Cierre de los episodios al suspender por un ingreso hospitalario (script `0142`; decisiones de CJ del 2026-12-19 y de Orlando del 2026-12-20 y del 2026-12-22; lectura de `dpo-residapp` del 2026-12-22 en `cierre-al-suspender-lectura-dpo.md`, borrador)

Al suspender la atención por un ingreso hospitalario, la suspensión cierra sola los demás episodios abiertos del residente, sin valoración y sin comunicado a la familia, y deja una fila de auditoría sin texto por
episodio con la cuenta de Administración que suspendió. Administración ve el número antes de confirmar, lo confirma con una casilla y no puede deshacer el cierre. Enfermería y Medicina lo ven en su Inicio una
semana al suspender y otra al reanudar, sin el contenido ni quién suspendió. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Que una persona experta valide que un cierre de sistema disparado por Administración, sin criterio clínico individual, y que no se puede reabrir, es compatible con la documentación clínica (Ley 41/2002
   arts. 14.3 y 15.1; Llei 21/2000 art. 9.3), dado que la suspensión, a diferencia del fallecimiento, se puede reanudar.
2. Que la residencia tenga por escrito quién confirma que un ingreso es «prolongado» antes de pedir la suspensión (la aplicación no lo regula), y que lo sepa Administración.
3. Que la información al personal lo diga. Por ejemplo: «Si suspendes a un residente por ingreso, los episodios abiertos se cierran solos y no se pueden reabrir; consta con tu cuenta» y «Si llevabas un
   episodio y se cierra por una suspensión, lo verás cerrado por el sistema, con su contenido intacto».
4. Una línea en el registro de actividades (el cierre de sistema por suspensión y su fila de auditoría) y la mención en la evaluación de impacto: integridad (un cierre que no se deshace tras un error de
   suspensión), atribución (un cierre de sistema, no de un sanitario) y finalidad cerrada (no se usa para medir a nadie).
5. El plazo de las filas de auditoría por episodio, sin decidir, como el de los apartados 23 a 25 (art. 5.1.e del RGPD).
6. Que la persona experta valide que Dirección Clínica vea el cierre en su trazabilidad con la cuenta de Administración que suspendió.

### 26.1 Lo mismo al dar de baja por fallecimiento (sin script; decisión de Orlando del 2026-12-22 y lectura de `dpo-residapp` del mismo día, borrador)

La baja por fallecimiento, que ya cerraba sola los episodios abiertos (script `0042`), deja ahora una fila de auditoría sin texto por cada episodio cerrado, con la cuenta de Administración que dio la baja,
como el cierre al suspender. Dirección Clínica la ve en su trazabilidad, que solo se abre con el residente activo (tras un fallecimiento, si se reactiva porque la baja fue un error); Administración no. No
se han rellenado las bajas anteriores: en ellas solo consta la fila de la baja. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. El plazo de estas filas de auditoría, sin decidir, igual que el de los apartados 23 a 26 (art. 5.1.e del RGPD).
2. Que se incluyan en la misma línea del registro de actividades y en la misma mención de la evaluación de impacto del punto 4 del apartado 26 («cierre de sistema por baja por fallecimiento y su fila de
   auditoría»).
3. Que la persona experta valide, junto con el punto 6 del apartado 26, que Dirección Clínica vea el cierre por fallecimiento con la cuenta de Administración que dio la baja.
4. Que quien examine la historia de un residente fallecido antes del 2026-12-22 sepa que la falta de filas por episodio es una limitación de la auditoría de entonces, no una ausencia de cierre.

## 27. «Pregunta a ResidApp» (ADR 0022 y 0023; decisiones de Orlando y lecturas de `dpo-residapp` del 2026-12-22 al 2026-12-25, borradores; construida solo en desarrollo; en Azure dev, con el micrófono y las respuestas con IA encendidos y los otros dos interruptores apagados)

- **Producción, condición de la Puerta 2 del ADR 0014 (decidida por Orlando):** una organización de Mistral distinta para producción, a nombre de la entidad que firme con los centros. Sin cuenta, organización ni clave compartida con desarrollo: la clave de desarrollo nunca llega al Key Vault de producción. Afecta al dictado, aunque esta página no vaya a producción.
- La página solo existe en desarrollo (Documentos de CJ no va a producción) y no admite datos de residentes. Lo que trata sí son datos reales de CJ y de Orlando (su voz y sus preguntas): sus condiciones de encendido están en el ADR, no aquí.
- **En la Web App de producción no existe ningún ajuste `IA__Pregunta__*` ni `PendientesCj__Pregunta__*`** (lectura, 15.9): ni la clave de la página ni sus interruptores. Se comprueba, por el nombre y sin ver los valores, al crear producción.
- Su parte de Plataforma (etapa 2) no se construye con datos reales hasta cerrar los puntos 1 y 2 del apartado 21.
- **Responsable y registro (decididos por Orlando el 2026-12-23):** Orlando, como persona y por ahora, para este tratamiento y para las otras cuatro entradas de su registro de actividades (el correo con CJ, los contactos de las landings, las respuestas de CJ y la entrevista de turno). El registro está en `residapp-empresa` (`registro-actividades.md`, borrador sin validar, con un apartado para las aceptaciones escritas de CJ). Eso **no decide quién es el titular de ResidApp** (persona o sociedad), que sigue abierto (ADR 0014). Antes de datos reales de CJ: el contacto (su correo personal) puesto en el ajuste `Contacto` sin escribirlo en este repositorio, su nombre completo en el registro y la validación de una persona.
- **La sesión de análisis con IA (Claude) corre en una cuenta personal, sin contrato de tratamiento de datos** (decisión del 2026-12-14; por eso la entrevista de turno no pasa por IA). Decidido por Orlando el 2026-12-23: se le dice a CJ en el mensaje de aceptación (Anthropic, EE. UU., cuenta sin contrato, entrenamiento desactivado y hasta 30 días de conservación según sus páginas) y CJ lo acepta por separado; una persona valida que basta. **Antes de datos de más personas, o de producción, una cuenta con contrato de tratamiento.**

## 28. Indicadores de Dirección Clínica que son base (`ISupervisionDirectory`; lecturas de `dpo-residapp` del 2026-11-10 en `dashboards-lectura-dpo.md` y del 2026-12-22, borradores)

Indicadores y Calidad de proceso siguen siendo base (Orlando, 2026-12-22, puerta 1 del ADR 0015). Sus cifras por unidad y por mes no tienen ninguna regla de cifras pequeñas (`dashboards-lectura-dpo.md`, apartado 4). **Con datos de prueba sí; con datos reales no hasta cerrar esto**, haya módulo «Dashboard de Dirección» o no:

1. Regla de cifras pequeñas con supresión de la celda complementaria: aplicarla a esos indicadores o dejar justificada por escrito la excepción (Dirección ya ve las listas nominales de su ámbito). El número lo fijan el DPO y CJ, junto con la cifra mínima del apartado 21.

## 29. «Operación técnica» de Plataforma, fase 1 (script `0143`; decisiones de Orlando y lectura de `dpo-residapp` del 2026-12-22, borrador)

La tabla del latido de las tareas (`latidos_tareas`) no lleva centro, persona ni mensaje: una fila por tarea que se sobrescribe en cada vuelta. **Con datos de prueba sí; con datos reales, antes:**

1. Que una persona (DPO real o abogado) confirme que la tabla no es un dato personal.
2. Que valide la cláusula del encargo y la frase del registro de actividades de ResidApp (`operacion-tecnica-plataforma-lectura-dpo.md`, «Fase 1 construida»).

## 30. Pregunta anual del basal, «¿Sigue igual?» (script `0145`; decisiones de CJ del 2026-12-19 y del 2026-12-26 y de Orlando del 2026-12-24 y del 2026-12-26; lectura de `dpo-residapp` del 2026-12-20 en `pregunta-anual-basal-lectura-dpo.md`, borrador)

A los 12 meses de firmarse un basal o de su última confirmación (y nunca antes de 2 meses desde que el residente vuelve de un ingreso), Enfermería con el permiso de reevaluar lo ve en su Inicio y contesta desde el basal. Cada «Sigue igual» guarda la versión, la cuenta, el perfil y la hora, sin texto, en una tabla que no se puede cambiar ni borrar, con su fila de auditoría. El historial del basal enseña la fecha sin nombre a Enfermería y Medicina; Dirección Clínica ve quién y cuándo en su trazabilidad. No sale en la ficha, la línea temporal, los PDF ni el Portal Familiar. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Que una persona experta valide que la confirmación es documentación clínica, con el plazo de 15 años desde la última baja, quién es la «dirección médica» que decide su conservación (Llei 21/2000, art. 12.8) y si una residencia cuenta como centro sanitario a efectos del art. 12.
2. Que valide la base jurídica (arts. 6 y 9.2.h del RGPD y disposición adicional 17.ª de la LOPDGDD, la misma que el resto del basal) y que no mostrarla en la ficha ni en la cronología, pero sí en el historial del basal, en la trazabilidad y en cualquier copia que se entregue, cumple el derecho de acceso.
3. Que la información al personal lo diga. Por ejemplo: «Si contestas "Sigue igual" sobre el basal de un residente, queda registrado con tu nombre, tu perfil y la fecha, como parte de su documentación clínica. En el historial del basal se ve la fecha sin tu nombre; Dirección Clínica puede ver quién lo confirmó».
4. Una línea en el registro de actividades de la residencia (art. 30.1) y en el de ResidApp como encargada (art. 30.2): «Confirmación periódica del estado funcional de base. Finalidad: asistencia y documentación clínica. Datos: de salud del residente; cuenta, perfil y hora del profesional. Acceden: Enfermería y Medicina del ámbito (la fecha) y Dirección Clínica (quién y cuándo). Conservación: 15 años desde la última baja, por validar. Encargado: ResidApp».
5. Una línea en la evaluación de impacto: «Tabla clínica nueva, a la que solo se añade, con la misma seguridad por centro que el basal. Riesgos: una confirmación dada sin revisar el basal (se contesta con el basal entero delante y queda a nombre de quien contesta) y su uso para medir al personal (excluido: finalidad cerrada)».
6. El plazo de la fila de auditoría que la acompaña, sin decidir, como el de las de los apartados 23 a 26 (art. 5.1.e del RGPD).

## 31. Lectura de la familia durante un ingreso hospitalario (sin script; decisiones de CJ del 2026-12-19 y del 2026-12-26 y de Orlando de esos mismos días; lecturas de `dpo-residapp` del 2026-12-19 y del 2026-12-26 en `acceso-familia-durante-ingreso-lectura-dpo.md`, borrador)

Con la atención suspendida por un ingreso, la familia con autorización activa sigue leyendo las novedades publicadas, sin citas, solicitudes ni avisos por correo sobre ellas, durante 30 días desde que Administración registra el ingreso. El portal no dice el motivo. Pasado el plazo deja de verlo hasta que se reanude, y el Inicio de Administración lo avisa. La baja corta en el acto. **Con datos de prueba sí; con datos reales no hasta cerrar estos puntos:**

1. Que una persona experta valide que la autorización actual de la familia cubre este uso o hay que reformularla, el plazo de 30 días (igual en todos los centros), que las citas queden fuera, la frase del portal y el caso de un fallecimiento en el hospital que el centro anota tarde.
2. Que la residencia, como responsable, lo adopte por escrito e informe al residente, o a su representante, y a la familia.
3. Un procedimiento para Administración: registrar el ingreso el mismo día; revisar los comunicados pendientes de publicar y corregir o retirar, cuando estén publicados, los que dejen de ser ciertos; mirar los avisos de ingresos de 30 días o más; reanudar solo cuando el residente haya vuelto, porque reanudar y suspender otra vez empieza a contar otros 30 días; y, si el residente o su representante no quiere que la familia siga leyendo, suspender su autorización.
4. Una línea en el registro de actividades de la residencia (art. 30.1) y en el de ResidApp como encargada (art. 30.2): «Información a la familia durante un ingreso hospitalario. Finalidad: mantener informadas a las personas autorizadas. Datos: novedades ya publicadas, que pueden incluir datos de salud. Acceden: familiares con autorización activa, solo lectura. Plazo de acceso: 30 días desde que se registra el ingreso. Encargado: ResidApp».
5. Una línea en la evaluación de impacto: «Lectura de la familia durante un ingreso. Riesgos: un fallecimiento en el hospital que el centro anota tarde (lo acotan el plazo y el aviso) y un comunicado preparado antes del ingreso que ya no es cierto (se corrige o se retira cuando está publicado)».

No cambia qué se guarda ni cuánto tiempo, solo quién lee y hasta cuándo: `expurgo-y-supresion.md` se queda igual.

## 32. Registro de las consultas clínicas de Dirección (sin script; decisiones de Orlando y lecturas de `dpo-residapp` del 2026-12-26, borradores)

Pulsar «Consultar» deja una fila `CLINICAL_DETAIL_READ` en la auditoría (el historial de basal, una por versión; un residente sin basal, ninguna). Recargar esa consulta, volver a ella o abrir otras partes de una línea temporal larga no deja otra, mientras dure su declaración de acceso (una hora como máximo). El resultado tiene su propia dirección, que lleva el identificador del residente pero no la finalidad ni la justificación. **Con datos de prueba sí; con datos reales, antes:**

1. Que una persona experta (DPO real o abogado) valide que una fila por consulta basta para la trazabilidad exigible, incluidos el Esquema Nacional de Seguridad y la normativa catalana según el tipo de centro, y escriba ese criterio en la política de registro. Debe saber que no queda constancia de cuándo se volvió a mirar dentro de esa hora y que lo que se enseña puede incluir registros añadidos después de la hora anotada. `dpo-residapp` lo ve defendible, aunque preferiría una fila nueva pasados unos 15 minutos.
2. Que sigan apagados los registros HTTP de Azure, que guardarían esas direcciones. En Azure dev lo estaban el 2026-12-26, y la aplicación tampoco las escribe en la salida de consola, que sí se guarda. Si se activan, que esa persona acepte cuánto se conservan y quién los ve.

## 33. Datos de residentes en asistentes de IA ajenos a ResidApp (sin script y sin función nueva; lectura de `dpo-residapp` del 2026-12-29 en `voz-operativa-lectura-dpo.md`, apartado 14, borrador)

No es una función de ResidApp: es algo que una persona puede hacer hoy con cualquier aplicación web. Quien tiene la sesión abierta puede copiar lo que ve y pegarlo en un asistente de IA (ChatGPT, Claude u otro), o usar un asistente que maneje su navegador y lea las pantallas por ella. Si lo que sale son datos de residentes, llegan a una empresa con la que el centro puede no tener ningún contrato, y el centro tendría que valorarlo como un posible fallo de seguridad. ResidApp no puede impedirlo de forma fiable. Salió al analizar los agentes de IA externos ([voz-operativa-propuesta.md](../producto/voz-operativa-propuesta.md), apartado 8.3). **Con datos de prueba no cambia nada; con datos reales, antes:**

1. Que cada centro dé a su personal una instrucción escrita: no llevar datos de residentes a asistentes de IA que el centro no haya autorizado, ni copiando y pegando ni dejando que un asistente maneje el navegador con la sesión de ResidApp abierta. La instrucción es del centro, que es el responsable de esos datos; ResidApp le facilita un texto de partida: el borrador está en [asistentes-ia-instruccion-al-personal.md](asistentes-ia-instruccion-al-personal.md) desde el 2026-12-29, **sin validar**.
2. Que una persona experta (DPO real o abogado) valide ese texto y diga si la prohibición basta o hacen falta además medidas técnicas, y quién responde si un trabajador lo hace con su cuenta personal. `dpo-residapp` lo deja como interpretación suya.
3. Que el texto entre en lo que ResidApp entrega a cada centro, la información al personal y la [guía de cumplimiento](guia-cumplimiento-propietarios.md), cuando se revisen. La guía ya lo enlaza; lo demás, todavía no.

## 34. Ayuda de uso por escrito: los avisos ante lo clínico (sin script; ADR 0024; textos de CJ del 2026-12-29)

Cuando alguien escribe en la ayuda algo que puede ser urgente, si es grave o qué tratamiento dar, no se le contesta: sale un aviso fijo. Los textos los escribió CJ, que pidió que los valide la dirección médica o de enfermería. **Con datos de prueba sí; con residentes de verdad no hasta cerrar estos puntos:**

1. Que la dirección médica o de enfermería de cada centro valide los textos (`src/ResidApp.Web/Pregunta/AyudaDeUso.cs`).
2. Que diga cómo encaja «Si es una emergencia, llama al 112» con el protocolo del centro, con los residentes en cuidados paliativos y con las voluntades anticipadas.
3. Que el personal sepa que la ayuda no avisa a nadie y que el aviso no sale siempre: reconoce palabras. En una prueba con 90 frases inventadas que podían ser urgentes, salió con 63; con otras 17 salió solo el recordatorio de que, si hace falta ayuda urgente, se avise ya; y con 10, ninguno de los dos. CJ pidió medirlo también con frases del personal: hay que hacerlo en el piloto, sin guardar aquí lo que escriban.
4. Que la dirección sepa que el aviso es general y no sustituye el protocolo del centro ante un maltrato, una agresión, una idea de muerte o un error de medicación, tampoco cuando la persona señalada es quien tendría que recibir el aviso. ResidApp no se lo comunica a nadie.
5. Que una persona experta confirme que estos avisos no convierten la ayuda en un producto sanitario (Reglamento (UE) 2017/745).

## 35. «Mis turnos»: el personal ve los turnos de sus equipos (script `0146`; decisiones de Orlando y lecturas de `dpo-residapp` del 2026-12-30, borradores)

Empieza apagado en todos los centros. **Con datos de prueba sí; en un centro real no se enciende hasta cerrar estos puntos:**

1. Que el DPO real confirme la base jurídica (artículo 6.1.b o 6.1.f del RGPD; en un centro público puede ser otra).
2. Que un abogado laboralista diga si hace falta informe previo de la representación del personal (Estatuto de los Trabajadores, artículo 64.5.f) y qué dice el convenio.
3. Que se valide y reparta el texto de [turnos-visibles-informacion-al-personal.md](turnos-visibles-informacion-al-personal.md).
4. Que se decida cuánto se guardan la planificación, los equipos y sus miembros: hoy no se pueden borrar ([expurgo-y-supresion.md](expurgo-y-supresion.md)).

## 36. Preguntar hablando cómo se usa ResidApp (ADR 0025, paso 1; sin script; lecturas de `dpo-residapp` del 2026-12-30, borradores)

Auxiliar y Enfermería dicen una duda de uso; el audio va a Mistral para pasarlo a texto y no se guarda. **Con datos inventados sí; en un centro real no se enciende hasta cerrar estos puntos:**

1. Contrato con Mistral que cubra datos de salud, región, retención cero y sin entrenamiento, para el modelo y la clave de este uso; y un sustituto de `voxtral-mini-2602`, que se retira el 2027-04-30.
2. Contrato y anexo con el centro, y ficha versión 2 aceptada, con sus cuatro condiciones cumplidas. Las marcas hechas en desarrollo con `PRUEBAS-DEV` no prueban nada.
3. Que el DPO real fije la base jurídica de la voz del personal y valide la evaluación de impacto, con las voces ajenas, los nombres dichos en el audio, la voz que lee (que otros la oyen y puede no ser la del aparato) y que el micrófono se abre al primer toque, sin confirmación previa (decisión de Orlando, 2026-12-30).
4. Información al personal, a residentes y representantes, y cartel para visitas y familias.
5. Criterios escritos para el micrófono en el móvil personal (LOPDGDD, artículo 87.3; falta confirmar si le alcanza) y en tabletas compartidas, donde el navegador recuerda el permiso para todas las cuentas.
6. Contadores por centro y día y un tope que no se pierda al reiniciar, o que la evaluación de impacto explique por qué no. No hay auditoría por pregunta: ante una brecha no se sabrá qué cuentas enviaron audio.
7. Que la dirección médica o de enfermería valide las frases habladas, sabiendo que la voz a texto puede fallar y entonces el aviso de urgencia puede no salir.
8. Suplente para el corte por clave ([procedimiento-corte-global-dictado.md](procedimiento-corte-global-dictado.md)).

## 37. Vuelta de Urgencias en el mismo episodio (scripts `0147` y `0149`; decisiones de CJ del 2026-12-30 y de Orlando del 2027-01-02; lectura de `dpo-residapp` del 2027-01-02 en `vuelta-de-urgencias-lectura-dpo.md`, borrador)

Enfermería y Medicina resumen el informe del hospital, anotan una valoración breve y lo que falta por conseguir. El informe no se adjunta. Enfermería puede marcar que una indicación de Medicina se hizo en el hospital, y un evento registrado por otra urgencia queda enlazado con el anterior. **Con datos inventados sí; con datos reales, antes:**

1. Que el DPO real valide la lectura, también su apartado 11 (la marca del hospital y el enlace), la diferencia entre «Dato mal anotado» (lo anterior se sigue viendo) y «Residente equivocado» (el texto deja de leerse en toda la aplicación), y que el tratamiento entre en la evaluación de impacto y en el registro de actividades del centro.
2. Una instrucción al personal: resumir con sus palabras y sin nombres de terceros, qué hacer si se anota en el residente equivocado y a quién avisar en el centro.
3. El procedimiento escrito para entregar una copia al residente o a su representante ([procedimiento-derechos-borrador.md](procedimiento-derechos-borrador.md)).
4. Decidir cuándo se destruye el texto anulado por residente equivocado: hoy ninguna tabla permite borrarlo ([expurgo-y-supresion.md](expurgo-y-supresion.md)).

## 38. Turnos del día y cierre del Auxiliar por turno (script `0148`; decisiones de Orlando y lectura de `dpo-residapp` del 2027-01-02, borrador)

Administración marca qué turnos parten el día del centro, y cada cierre del personal auxiliar queda apuntado a uno de ellos. El turno guardado es el del centro, no el de la persona: lo dice el reloj, nunca la planificación. **Con datos de prueba sí; en un centro real no se marcan turnos del día hasta cerrar estos puntos:**

1. Que se informe al personal con el texto del apartado 2.3 de la [política de privacidad](politica-privacidad-portal.md) («Cierres del registro cotidiano»), y que el centro lo lleve a su registro de actividades y a su evaluación de impacto. La aplicación no pide ni comprueba que se haya informado (a diferencia de «Mis turnos»): lo comprueba quien autorice marcar los turnos.
2. Que un abogado laboralista diga si hace falta informe previo de la representación del personal (Estatuto de los Trabajadores, artículo 64.5.f), como en el apartado 35.
3. Que el DPO real confirme la base jurídica de este dato del personal y su finalidad, que es cerrada: el cuidado de la persona residente y saber quién hizo cada anotación. Usar los cierres para controlar la jornada sería otra finalidad (RGPD, artículo 5.1.b).
4. Que siga siendo verdad lo que hoy cumple el código: ninguna pantalla, exportación ni función de IA saca cifras de cierres por persona ni por turno (de noche puede haber una sola persona en una unidad) ni cruza los cierres con los equipos o la planificación. Una pantalla nueva que lo haga, incluido el «Relevo» de la fase 2, pasa antes por `dpo-residapp`.
5. Que se decida cuánto se guardan las dos tablas nuevas ([expurgo-y-supresion.md](expurgo-y-supresion.md)).

## Cómo se marca como hecho

Cuando una persona valide los borradores y se decidan las mejoras, anótalo aquí con la fecha y quién lo hizo, y quita el recordatorio del traspaso (`docs/prompts-ia/continuar-construccion.md`)
y de la memoria de Claude. Mientras tanto, no se borra nada de esta lista.
