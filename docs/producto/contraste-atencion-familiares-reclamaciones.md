# Atención a familiares y reclamaciones: contraste con una lista externa

**Estado:** análisis (2026-12-28). Orlando decidió ese día dejarlo escrito como propuesta sin decidir: **no se construye nada** y todavía no se pregunta a CJ. Las citas legales no las ha validado un abogado (apartado 6).

**Origen.** Orlando trajo una lista de ocho funciones titulada «Módulo de atención a familiares y reclamaciones» y preguntó dos cosas: si alguna podría ser obligatoria por ley en el Portal Familiar y en qué se parece a lo que ResidApp ya tiene. La lista no cita ninguna ley y su original no está en el repositorio.

**Cómo se ha hecho.** Lectura del código, del alcance y de las historias de usuario de `main` (commit `33901c4e`). Las leyes las leyó primero el agente `dpo-residapp`; después se comprobaron en el texto literal las citas que más pesan: en la copia local de normas (`normativa-local/`, bajada el 2026-12-23; ver [normativa/README.md](../privacidad/normativa/README.md)) y en la interfaz de datos abiertos del BOE, el 2026-12-28. Cada cita dice si está comprobada. Las palabras que pueden sonar técnicas se explican al final.

La lista, tal como llegó:

1. Registro de consultas, sugerencias y reclamaciones.
2. Número identificativo y justificante de recepción.
3. Asignación de responsable.
4. Control de plazos legales.
5. Alertas de vencimiento.
6. Trazabilidad de las comunicaciones.
7. Solicitud de atención humana.
8. Indicadores de calidad para Dirección.

## 1. Resumen

1. **Ninguna norma encontrada obliga a ResidApp**, que es quien hace el programa, ni obliga al centro a hacerlo con un programa. El centro puede cumplir con hojas en papel, teléfono y correo.
2. **Sí obliga al centro** a casi todo lo que hay detrás de la lista: recoger quejas y sugerencias, dar un número y un justificante, contestar en plazo y atender con una persona.
3. **ResidApp hoy no tiene nada de esto**, salvo pedir cita, que es otra cosa.
4. **Un canal a medias sería peor que ninguno.** Si el Portal Familiar admitiera quejas, pasaría a ser un medio electrónico de atención al cliente del centro y tendría que cumplir la ley entero: número, justificante, persona y respuesta en plazo.

## 2. Lo que ResidApp ya tiene, función por función

| Nº | Función de la lista | Lo que hay hoy | ¿Cubierto? |
| --- | --- | --- | --- |
| 1 | Registro de consultas, sugerencias y reclamaciones | La familia solo puede pedir una cita, con un motivo de una lista cerrada de seis y un comentario breve (`AppointmentRequestReason`, en `src/ResidApp.Domain/Appointments/AppointmentRequests.cs`), y ofrecerse en las citas de fuera del centro. La «mensajería libre entre familia y profesionales» está fuera de alcance a propósito ([alcance.md](alcance.md), «Fuera de alcance»). El canal «Sugerencias y fallos» es otra cosa: va del personal del centro hacia ResidApp, está solo diseñado y su lectura de privacidad dice que no es un canal de quejas ([canal-sugerencias-fallos-lectura-dpo.md](../privacidad/canal-sugerencias-fallos-lectura-dpo.md)) | No |
| 2 | Número identificativo y justificante de recepción | Las solicitudes de cita tienen un estado que la familia ve, pero ni número ni justificante | No |
| 3 | Asignación de responsable | Administración gestiona las solicitudes de cita y puede apuntar un profesional interno que la familia no ve. No existe el «responsable de un caso» | Solo en las citas |
| 4 | Control de plazos legales | Hay plazos, pero de otras cosas: la propuesta de cita caduca a las 48 horas, o 24 horas antes de la cita; los plazos de los pasos asistenciales, que mide Calidad; y el mes para los derechos de protección de datos, que se lleva fuera de la aplicación ([procedimiento-derechos-borrador.md](../privacidad/procedimiento-derechos-borrador.md), apartado 3). Ninguno es el plazo de una reclamación | No |
| 5 | Alertas de vencimiento | Ninguna para reclamaciones | No |
| 6 | Trazabilidad de las comunicaciones | Del centro hacia la familia, sí: un comunicado publicado no se puede cambiar, una corrección va enlazada al original, una retirada lleva su motivo y todo queda en la auditoría; Dirección Clínica ve los comunicados y las llamadas a la familia. De la familia hacia el centro solo se guardan las citas | A medias |
| 7 | Solicitud de atención humana | El portal no tiene robot ni contestador. Pedir cita con el equipo médico o de Enfermería (presencial, por teléfono o por videollamada) ya es pedir que atienda una persona, y sus pantallas principales dicen que, si urge, se llame al centro. «Pregunta a ResidApp», la función que contesta con inteligencia artificial, no está abierta a las familias | Sí, de hecho |
| 8 | Indicadores de calidad para Dirección | Dirección Clínica tiene indicadores de la calidad del proceso asistencial (pasos cumplidos en plazo, comunicados, llamadas a la familia). Ninguno de reclamaciones | No |

**Una pieza que ya existe y encaja.** Dirección Clínica puede abrir el detalle clínico de un residente eligiendo la finalidad «Revisión de una incidencia o reclamación asistencial» (`ClinicalDetailAccessPurpose`, en `src/ResidApp.Application/Authorization/AuthorizationTypes.cs`), y esa consulta queda en la auditoría. La aplicación ya da por hecho, por tanto, que las reclamaciones existen y que el centro las documenta fuera de ella.

Lo que hace hoy el portal está en [portal-familiar.md](../historias-usuarios/portal-familiar.md).

## 3. Qué dice la ley

En la última columna, «Comprobado» significa leído en el texto literal el día que se indica arriba. «Sin comprobar» significa que el agente solo vio fragmentos, el texto original sin sus reformas o una copia no oficial.

| Norma | A quién obliga | Qué exige | Comprobación |
| --- | --- | --- | --- |
| **Ley catalana de servicios sociales** (Llei 12/2007), artículos 10.a, 10.e y 12.1.j | A los servicios sociales; la letra j del artículo 12.1, a las residencias y los centros de día | Que los mecanismos de quejas y reclamaciones estén «expuestos de forma visible en los centros de atención»; el derecho a «Presentar sugerencias, obtener información, poder presentar quejas y reclamaciones, y recibir respuesta dentro del periodo legalmente establecido»; y el derecho a «Acceder a un sistema interno de recepción, seguimiento y resolución de sugerencias y quejas» | Comprobado (copia local; última reforma incorporada, la del 2026-07-13) |
| **Ley de consumidores** (texto refundido aprobado por el Real Decreto Legislativo 1/2007, `BOE-A-2007-20555`), artículo 21, apartados 2 y 3, en la redacción que le dio la Ley 10/2025, vigente desde el 28/12/2025 | A las empresas que tratan con consumidores. El artículo no pone ningún mínimo de tamaño | Que el consumidor tenga constancia de sus quejas y reclamaciones «mediante la entrega de una clave identificativa y un justificante por escrito, en papel o en cualquier otro soporte duradero»; si se atiende por teléfono o por medios electrónicos, «garantizar una atención personal directa»; informar de los medios para reclamar, que deben incluir «la vía postal, telefónica y un medio de comunicación electrónica»; y contestar «en el plazo más breve posible y, en todo caso, en el plazo máximo de quince días desde la presentación de la reclamación» | Comprobado (BOE) |
| **Código de consumo de Cataluña** (Llei 22/2010, `BOE-A-2010-13115`), artículo 211-4, letra c | A los empresarios | Que la persona consumidora «tenga constancia, por escrito o en cualquier soporte duradero, de la presentación de cualquier tipo de queja o reclamación»; y contestar «lo antes posible, en cualquier caso en el plazo de un mes desde que son presentadas» | Comprobado (BOE) |
| **Ley 10/2025, de servicios de atención a la clientela** (`BOE-A-2025-26698`), artículo 2 y disposición transitoria única | Solo a dos grupos. Uno, las empresas de agua, gas, electricidad, transporte de viajeros, servicios postales, comunicaciones electrónicas y servicios financieros. Dos, las demás empresas o grupos de sociedades que el año anterior «hayan ocupado al menos a 250 personas trabajadoras», o cuyo volumen de negocios «haya excedido de 50 millones de euros», o cuyo balance «haya excedido de 43 millones de euros» | Un régimen completo de atención a la clientela. Los servicios sociales no están en la lista del primer grupo. Las empresas incluidas tenían «doce meses desde su entrada en vigor» para adaptarse; la ley entró en vigor el 28/12/2025 | Ámbito, plazo de adaptación y entrada en vigor, comprobados (BOE). Lo que exige por dentro (quince días hábiles, evaluación anual, auditoría externa), sin comprobar |
| **Decretos catalanes de las hojas de reclamación** (Decret 121/2013, de las hojas oficiales de queja, reclamación y denuncia; y Decret 284/1996, del sistema catalán de servicios sociales, artículo 18) | A quien presta servicios a consumidores; a los establecimientos de servicios sociales | Hojas oficiales en papel a disposición de quien las pida, un cartel que avise de que existen y un mes para contestar. No se podría usar un documento que se confunda con la hoja oficial | Sin comprobar |
| **Acuerdo de acreditación de los centros de la dependencia** (Consejo Territorial, 28 de junio de 2022, `BOE-A-2022-13580`) | A los centros acreditados, como mínimo común en toda España | Una carta de servicios que recoja «la forma de presentación de quejas, sugerencias y agradecimientos» y «Hojas de quejas, sugerencias y agradecimientos a disposición de las personas usuarias» | Comprobado (copia local, sin la modificación de 2024). Cómo lo aplica Cataluña, sin comprobar |

Cuatro aclaraciones:

- **Los dos plazos no cuadran.** La ley estatal dice quince días y la catalana, un mes. Cuál manda en una residencia de Cataluña lo tiene que decir un abogado. Hasta entonces, lo prudente es contar con el más corto.
- **Una residencia normal queda fuera de la Ley 10/2025; un grupo grande, dentro.** La ley cuenta el tamaño «de forma individual o en el seno del grupo de sociedades». Un centro que pertenezca a un grupo que supere esos umbrales sí tendría que cumplirla entera.
- **Ninguna de estas normas pide un programa.** Hablan de papel o «soporte duradero», de teléfono y de un medio electrónico para reclamar, que puede ser una dirección de correo.
- **No es lo mismo que los derechos de protección de datos.** Pedir una copia de los datos o que se corrijan tiene su propio plazo, de un mes, y su procedimiento ya escrito. Tampoco es el canal interno de denuncias de la Ley 2/2023, que es otra obligación distinta.

## 4. Veredicto por función

| Nº | Función | ¿Se lo exige la ley al centro? |
| --- | --- | --- |
| 1 | Registro de consultas, sugerencias y reclamaciones | **Sí** para las sugerencias, las quejas y las reclamaciones. Registrar también las consultas, solo a las empresas grandes |
| 2 | Número identificativo y justificante | **Sí**, desde el 28/12/2025 |
| 3 | Asignación de responsable | No. Es recomendable |
| 4 | Control de plazos legales | El deber es contestar en plazo. Llevar el control es el modo de lograrlo |
| 5 | Alertas de vencimiento | No. Es recomendable |
| 6 | Trazabilidad de las comunicaciones | La ley catalana pide «seguimiento». Guardar el rastro es lo que permite demostrarlo |
| 7 | Solicitud de atención humana | **Sí**, si se atiende por teléfono o por medios electrónicos. No obliga a tener un botón para pedirla |
| 8 | Indicadores de calidad para Dirección | Solo a las empresas grandes |

## 5. Recomendación

**No construir nada ahora.**

- No es una obligación del programa, y la aplicación no organiza el centro por dentro: quién recibe una queja y quién la contesta lo decide el centro.
- La mensajería libre con las familias está fuera de alcance. Abrir un canal de quejas es abrir una parte de ella, y eso lo decide CJ.
- Falta la validación jurídica del plazo y de las hojas oficiales. Construir antes sería fijar en la aplicación un plazo que puede estar mal.
- Sí tiene valor de venta: desde diciembre de 2025 toda residencia privada debe dar número y justificante. Encaja como módulo opcional de los que cada centro contrata ([ADR 0015](../decisiones-arquitectura/0015-modulos-opcionales.md)), cuando toque.

**Si un día se construye,** lo mínimo para no dejar al centro peor que sin canal:

1. Entero o nada: número, justificante que la familia pueda guardar, respuesta de una persona y plazo a la vista.
2. No llamarlo «hoja oficial» ni parecerse a ella.
3. Poder anotar también lo que llega en papel, por teléfono o en persona; si no, el registro del centro queda partido en dos.
4. El plazo, configurable por centro, y no fijado por ResidApp.
5. En castellano y en catalán.
6. Antes de empezar: decisión de CJ, un ADR, la lectura de `dpo-residapp` y el visto bueno de Orlando al cambio de la base de datos.

**Lo que adelantó `dpo-residapp` sobre protección de datos,** como borrador que valida una persona:

- El centro sería el responsable de esos datos y ResidApp, su encargada; habría que nombrarlo en el contrato entre los dos.
- El texto libre de una queja acabará llevando datos de salud y nombres de trabajadores: aviso junto al campo, sin ficheros adjuntos al principio y sin inteligencia artificial.
- No se ha encontrado un plazo de conservación propio; habría que decidirlo.
- La queja no la debe ver la persona de la que se quejan, y la respuesta no puede dar datos clínicos a quien no esté autorizado.

## 6. Lo que debe validar un abogado o una persona experta

1. Qué plazo manda en Cataluña, los quince días de la ley estatal o el mes del Código de consumo, y si los quince días son naturales (el artículo no dice «hábiles»).
2. Si todo esto vale igual para las plazas públicas y concertadas y para las entidades sin ánimo de lucro.
3. Si una residencia usa la hoja oficial del Decret 121/2013 u otra propia del Departamento, y el texto vigente de los dos decretos.
4. Qué añaden la acreditación o el concierto (el Decret 69/2020 y la Orden TSF/218/2020 no se han leído).
5. Si a una residencia le alcanza el teléfono gratuito que el artículo 21.2 de la ley de consumidores exige a los «servicios de carácter básico de interés general», entre los que nombra «los sanitarios».
6. Quién puede reclamar en nombre de un residente y qué se le puede contestar (Ley 8/2021, de apoyo a las personas con discapacidad).

## 7. Una observación, sin corregir

Nada impide hoy que una familia escriba una queja en el comentario de una solicitud de cita, con el motivo «Otro motivo». El centro la leería en la lista de solicitudes de Administración, pero la aplicación no le da número ni justificante. Se deja anotado; no se ha tocado.

## Palabras que se usan aquí

- **Orlando** decide lo técnico, la seguridad y qué se construye. **CJ** es el Product Owner: el médico que decide qué debe hacer el producto.
- **`dpo-residapp`:** el agente que asesora al proyecto en protección de datos. Lo que redacta es borrador hasta que una persona lo valida.
- **BOE:** Boletín Oficial del Estado. Su interfaz de datos abiertos sirve el texto de cada artículo. Los códigos como `BOE-A-2007-20555` identifican cada norma allí.
- **Texto consolidado:** el de una ley con todas sus reformas ya incorporadas. Sirve para consultar; la versión oficial es la publicada en el boletín.
- **Texto refundido:** una ley que reúne en un solo texto varias leyes anteriores sobre lo mismo.
- **Disposición transitoria:** la parte de una ley que dice cuánto tiempo hay para adaptarse a ella.
- **Consumidor:** quien contrata un servicio para sí, fuera de su trabajo. Aquí, el residente o el familiar que paga la plaza.
- **Clave identificativa:** el número o código que identifica una queja concreta.
- **Soporte duradero:** un medio que permite guardar la información y volver a leerla sin que cambie, como el papel, un correo electrónico o un PDF.
- **Hoja oficial:** el impreso de queja o reclamación que fija la Administración y que el establecimiento debe tener a mano.
- **Grupo de sociedades:** varias empresas con una misma empresa matriz.
- **Centro acreditado o concertado:** el que la Administración ha reconocido para atender a personas con dependencia, o con el que ha contratado plazas.
- **Módulo opcional:** una función que cada centro contrata o no.
- **ADR** (registro de decisión de arquitectura): documento corto que explica qué se decidió sobre cómo se construye algo y por qué.
