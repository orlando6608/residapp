# Módulo de gestión y administración de medicación: lectura de protección de datos y de regulación antes de decidir nada

**BORRADOR. Lo valida una persona antes de usarlo con datos reales: el DPO real o un abogado en lo jurídico, un experto regulatorio en lo de producto sanitario y el médico responsable en lo clínico.** Fecha: 2026-12-04. Segunda lectura experta del agente `dpo-residapp`, no un dictamen ni una designación de DPO. Es una consulta **previa**: no se ha construido ni decidido nada y este documento no modifica código, ADR ni otros documentos. No contiene datos de personas reales. La propuesta que se analiza es un texto de terceros que trae Orlando, sujeto a verificación.

Etiquetas: **[Hecho]** verificado en el repositorio (archivo y línea) o en el texto literal de `normativa-local/` (índice generado el 2026-12-04; comprobaciones del 2026-11-20 y del 2026-12-04; son textos consolidados, no la versión oficial); **[Hecho, sesión principal]** verificado por la sesión principal en fuente oficial el 2026-12-04 (apartado H, con su URL); **[Suposición]** mía; **[Opinión]** mi criterio, discutible; **[Decidir]** lo fija Orlando, CJ, el DPO real o un abogado; **[A verificar]** no confirmado en fuente oficial; **[Validar]** punto que debe revisar una persona experta.

Términos que se usan (una vez, en lenguaje llano):

- **Producto sanitario**: un software o aparato que la ley europea considera «médico» por lo que hace, y que por eso necesita marcado CE y control de un tercero antes de venderse. **MDSW** (*medical device software*) es el software que lo es.
- **Regla 11**: la regla del Reglamento (UE) 2017/745 (MDR) que clasifica el software médico por riesgo (clase I, IIa, IIb, III).
- **MDCG 2019-11**: guía de la Comisión Europea para decidir si un software es producto sanitario.
- **eMAR**: hoja electrónica de administración de medicación, donde se anota qué se ha dado, a quién, cuándo y por quién.
- **Sistema HCE**: «sistema de historia clínica electrónica» según el Reglamento (UE) 2025/327 (EEDS, Espacio Europeo de Datos de Salud).
- **SPD**: sistema personalizado de dosificación, con las tomas preparadas por la farmacia por residente.
- **EIPD**: evaluación de impacto sobre protección de datos.
- **Falso negativo**: que el sistema no avise cuando debería.

## Conclusión

**No es admisible tal como se propone (un solo bloque). Es admisible por piezas y como módulo opcional, con condiciones previas fuertes.**

El riesgo mayor no es la privacidad: es el **cambio de naturaleza del producto**. Con alertas bloqueantes, comprobación de dosis máxima y avisos de reevaluación, ResidApp pasaría de documentar a influir en una decisión terapéutica. Eso lleva al marco de producto sanitario y, probablemente, a ser un «sistema HCE» del EEDS. En ambos casos las obligaciones recaen sobre ResidApp como fabricante, no sobre la residencia.

## A. Calificación regulatoria (MDR regla 11, MDCG 2019-11)

**Qué queda previsiblemente fuera (registro y documentación).** [Hecho] La MDCG 2019-11 rev.1 dice que los sistemas de información que solo «transfer, store, convert, format, archive data» no son producto sanitario (`normativa-local/mdcg-2019-11.txt:970-972`), que un EHR que solo sustituye al papel tampoco (`:973-981`) y lista como no MDSW los módulos de «store patient medical history» y «link to drug prescription and dispensing systems» (`:867-871`). Por tanto, previsiblemente fuera:

- el registro de pauta y de administración **sin cálculo** (puntos 2 y 4 de la propuesta, solo documentar);
- la auditoría y la inmutabilidad (9);
- el catálogo consultado por nombre, principio activo o código nacional (1), si es una búsqueda simple;
- **[Opinión]** el cálculo de stock, que es logística (7).

**Qué queda dentro o en zona gris.**

- [Hecho] El cruce con alergias y la alerta (3) se parece al ejemplo de módulo de HCE que ofrece «alerts for potential adverse drug interactions» (`mdcg-2019-11.txt:469-474`, `:989-990`) y al de módulos que «generate alarms» (`:1021-1022`, `:1051-1052`). **[Opinión]** Es el caso más claro de producto sanitario de toda la propuesta.
- [Hecho] Un cálculo se califica por su finalidad médica (`:325-327`), y una búsqueda deja de ser «simple» si contribuye a un fin médico (`:321-324`). Afecta a la dosis máxima en 24 h, al intervalo mínimo del «si precisa», a las pautas descendentes o en ciclos y a la reevaluación a los 45-60 minutos. **[A verificar]** Si expandir una pauta que el prescriptor escribió explícitamente cuenta como mera presentación; si ResidApp «interpreta» o calcula, es MDSW.
- [Hecho] La MDCG pide incluir las funciones no médicas cuando el módulo médico depende de ellas (`:903-922`) y avisa de que añadir funciones puede cambiar la calificación (`:925-934`). La partición ayuda, pero no aísla del todo.
- [Hecho] La MDCG admite módulos activables y desactivables y somete a evaluación a cada uno que cumpla la definición (`:855-865`). **Un interruptor por centro no libra al fabricante: el código sale en el producto.**
- [Hecho] No hay en `normativa-local` ningún ejemplo de la MDCG sobre eMAR ni sobre alertas de alergia en concreto. Solo los de interacciones, dosis y alarmas citados arriba (ver también apartado H, punto 3).

**Clase.** [Hecho] La regla 11 (`mdr.txt:2560-2562`) da clase IIa por defecto; IIb si la decisión puede causar un deterioro grave del estado de salud; III si puede causar la muerte o un deterioro irreversible. **[Opinión]** Una alerta de alergia que falla puede causar una anafilaxia, así que defender IIa sería difícil y IIb o III es más realista.

**Qué significa para un proveedor pequeño [Hecho, de `mdr.txt`].** Organismo notificado (ya en IIa: `mdr.txt:731`); sistema de gestión de la calidad proporcionado a la clase (art. 10.9, `:238`); persona responsable del cumplimiento normativo, que las microempresas y pequeñas empresas pueden «disponer» de ella de forma permanente sin tenerla en plantilla (`:331`); evaluación clínica y vigilancia posterior a la comercialización, con informe periódico de seguridad (PSUR) al menos cada dos años en IIa (`:1113`). **[Opinión]** Es un proyecto de otra escala, no un módulo más. No doy costes ni plazos de memoria: **[A verificar]**.

**[A verificar]** Si usar en un piloto con residentes reales un software que sea producto sanitario sin marcado CE es posible. Lo normal es que no; lo debe confirmar un experto regulatorio.

## B. Espacio Europeo de Datos de Salud (Reglamento 2025/327)

[Hecho] Un «sistema HCE» es todo sistema que permite «almacenar, intermediar, exportar, importar, convertir, editar o visualizar» datos de las categorías prioritarias y «está destinado por el fabricante» a prestadores de asistencia sanitaria (art. 2.2.k, `normativa-local/ehds.txt:209`). Las categorías (art. 14.1, `:293-299`) incluyen la historia clínica resumida, que lleva alergias y medicamentos (anexo I, `:1197, :1205`), las recetas electrónicas (`:1212-1213`) y las dispensaciones (`:1214-1215`).

**[Opinión]** La ficha de alergias y medicación habitual ya nos acerca a la historia resumida. Con prescripción y «transcripción de la receta electrónica» tocamos la categoría de recetas, y con pedidos y SPD quizá la de dispensaciones. La probabilidad de ser sistema HCE pasa de «a verificar» a «alta».

**Desde cuándo** (art. 105, `ehds.txt:1135-1140`) [Hecho]:

- El Reglamento es aplicable desde el **26-03-2027**.
- Para historia resumida, recetas y dispensaciones, y los sistemas HCE destinados a ellas: desde el **26-03-2029**.
- El capítulo III, para los sistemas puestos en servicio según el art. 26.2 (fabricados y usados en centros, u ofrecidos «como un servicio»): desde el **26-03-2031**.

**[A verificar]** Cuál de las dos fechas rige para un servicio en la nube como ResidApp y si la residencia es «prestador de asistencia sanitaria» (la definición remite a la Directiva 2011/24, que no está en local). Si hay marcado, ResidApp asume obligaciones de fabricante (art. 30, `ehds.txt:410`).

## C. Historia clínica (Llei 21/2000, Ley 41/2002)

- [Hecho] La Llei 21/2000 incluye entre los datos clinicoasistenciales las «hojas de tratamiento médico» (art. 10.1.b, `normativa-local/llei-21-2000.txt:102`) y exige que consten «individualizadas» las «prescripciones realizadas por cada profesional» (art. 10.2, `:111`). La Ley 41/2002 incluye las «órdenes médicas» (art. 15.2.f, `ley-41-2002.txt:132`).
- **[Opinión]** Con prescripción y administración, ResidApp **pasa a contener parte de la historia clínica**: se acaba el matiz de «lista informativa» de la ficha. Choca con `docs/producto/alcance.md:38` («no sustituir la historia clínica oficial») salvo que haya otro sistema oficial y ResidApp sea solo copia; entonces aparece la **doble fuente**, el riesgo de exactitud que ya señalé en la lectura de la ficha (apartado 4.2).
- [Hecho] Obligaciones si el centro es sanitario: historia única por centro (art. 9.1, `llei-21-2000.txt:80`); registro de todos los cambios con su autor (art. 9.3, `:82`); custodia por la dirección (art. 12.1, `:121`); autenticidad y reproducibilidad (art. 12.2-3, `:122-123`).
- [Hecho] **Conservación.** La lista de 15 años (art. 12.4, `:124-131`) no incluye las hojas de tratamiento; el resto puede destruirse a los 5 años (art. 12.6, `:133`); la comisión técnica puede fijar otros criterios (art. 12.7, `:134`). El cuadro de la CTMDC recomienda 15 años para el curso clínico (`ctmdc-terminis-conservacio.txt:43-48`) y no menciona hoja de administración. **[A verificar]** Plazo de la hoja de tratamiento y de administración.
- **[Suposición]** Volumen: decenas de filas por residente y día, inmutables, durante años. Sería la tabla más grande del sistema; obliga a decidir plazo, expurgo y bloqueo (art. 32 LOPDGDD).
- **[Decidir]** Si la hoja de ResidApp es **la oficial** del centro o una copia. Si es la oficial, el centro debe poder demostrar autenticidad, firma e identificación de quien prescribe (art. 9.3 y 10.2).
- **[Opinión]** Llamar «prescripción» a lo que ResidApp guarde es engañoso: no es una receta ni genera dispensación. Mejor «pauta» u «orden de tratamiento». **[A verificar]** Cómo encaja con la receta electrónica del sistema sanitario catalán.

## D. RGPD y LOPDGDD

- **EIPD [Opinión].** Obligatoria con o sin módulo. Hay que abrir una **EIPD propia**, como anticipé en `docs/privacidad/ficha-alergias-enfermedades-medicacion-lectura-dpo.md:166`, con análisis de seguridad clínica del paciente.
- **Art. 22.** [Hecho] El derecho es a no ser objeto de una decisión «basada únicamente en el tratamiento automatizado» (`normativa-local/rgpd.txt:268`); el apartado 4 prohíbe esas decisiones con datos de salud salvo art. 9.2.a o 9.2.g y con garantías (`:274`). **[Opinión]** Un bloqueo duro sin humano en el circuito se acerca a esa figura. La alternativa es una alerta que Medicina pueda **anular dejando un motivo escrito y auditado**. La anulación debe ser real, sin pulsar «aceptar» por rutina.
- **Falsos negativos [Opinión].** Para cruzar, las alergias deben estar **codificadas** (principio activo o grupo). La ficha actual es texto corto, y las fichas antiguas quedarían sin cruzar. La pantalla debe decir «no se ha podido comprobar» y nunca callar (regla de fallos de lectura del `CLAUDE.md`).
- **Minimización.** La lista de fármacos revela diagnósticos. Auxiliar, Administración, Plataforma y familia no deben verla; Dirección, solo con finalidad declarada (como en la ficha, apartado 2.2). **[Opinión]** El stock debería ir **por centro y por producto, sin residente**, para que Administración gestione pedidos sin datos de salud.
- **CIMA y Nomenclátor [matizo].** Con una copia local versionada no sale ningún dato personal, como recomendé en la ficha (`:257`). Si se consulta la API en vivo por cada tecla, la AEMPS recibe IP y metadatos de ResidApp. Una descarga programada del catálogo no envía datos de residentes. Datos de la API: apartado H, punto 1. **[A verificar]** Condiciones de reutilización. Quién responde de un catálogo desactualizado está sin decidir.
- **Farmacia y SPD [A verificar].** Un pedido por residente comunica datos de salud a la farmacia: hay que determinar su papel (responsable independiente o encargado) y la base jurídica. Además, las integraciones están fuera de alcance (`alcance.md:49`).
- **Dictado.** [Hecho] El ADR 0011 aprueba un solo caso de uso, la extracción estructurada para el dictado de reportes (`docs/decisiones-arquitectura/0011-arquitectura-ia.md:38`). El ADR 0015 declara Medicamentos incompatible con el dictado hasta que haya ADR nuevo (`0015-modulos-opcionales.md:165`). El ADR 0009 prohíbe enviar el nombre del residente a Mistral (`0009-nfc-voz-acceso-fisico.md:50`), y el ejemplo de la propuesta lleva nombre y fármaco. La región de procesamiento del proveedor está sin comprobar (`0011:70-72`). **[Opinión]** Dejarlo fuera de cualquier primera versión: marcar «administrada» por sugerencia de un modelo es un riesgo clínico en sí mismo.
- **Etiqueta NFC en la cama.** [Hecho] El ADR 0009 prevé un chip seguro (NTAG 424 DNA) con código firmado distinto en cada lectura, verificado en servidor, que identifica una **cama** (`0009:16-17`). No lleva datos del residente, así que **la etiqueta no es dato personal por sí sola**; la asociación cama-residente está en servidor y sí lo es. Matices: la cama no es la persona (cambios de cama, habitaciones compartidas), por lo que para administrar hace falta confirmar en pantalla la identidad; Web NFC solo funciona en Chrome para Android (`0009:10`); el NFC está sin implementar (`0009:4`); lo de «RFID» es en realidad NFC.
- **Sin conexión.** [Hecho] El modo offline está fuera de alcance (`alcance.md:44`). Una ronda de medicación sin conexión necesita un plan de contingencia en papel: es un riesgo operativo serio.
- **Roles.** La residencia es la responsable y ResidApp la encargada. Con prescripción, el contenido clínico lo fija la residencia por escrito (art. 28.3.a RGPD); ResidApp no valida lo clínico.

## E. Quién puede administrar

**[A verificar]** `normativa-local` no tiene la ley de ordenación de las profesiones sanitarias ni la normativa catalana de residencias sobre personal. Solo hay lo siguiente:

- [Hecho] La Llei 12/2007 deja en reglamentos las ratios, titulaciones y perfiles profesionales (`normativa-local/llei-12-2007.txt:34`) y tipifica como infracción incumplir las condiciones de «correcta administración de los medicamentos» (`:760`).
- [Hecho, sesión principal] El RDL 16/2012, art. 6, regula el servicio de farmacia o depósito de los centros (apartado H, punto 2). **No dice quién administra ni nada de registros de administración.**

No afirmo de memoria qué perfiles pueden administrar. **[Opinión]** ResidApp no debe fijar en código «el Auxiliar no administra»: debe ser un **permiso por centro, apagado por defecto**, coherente con el criterio de no regular la organización del centro. **[Decidir, abogado o departamento competente]** Quién puede administrar y con qué delegación.

## F. Estupefacientes y SPD

- [Hecho] No hay nada sobre estupefacientes, psicótropos ni dispensación en `normativa-local`.
- [Hecho, sesión principal] El RD 1675/2012, según la página de la AEMPS, exige el libro de contabilidad de estupefacientes y permite que sea electrónico si está autorizado por la administración sanitaria (apartado H, punto 4). Si obliga a una residencia con depósito sigue **[A verificar]**.
- **[Opinión]** No sustituir el libro oficial. Como mucho, un registro auxiliar declarado como tal, hasta confirmar qué exige la autoridad y a quién.
- [Hecho] Nota de contexto: la Ley 39/2006 define la «sujeción farmacológica o química» y reconoce el derecho a una atención libre de ella (`normativa-local/ley-39-2006.txt:67, :104`). Un eMAR con psicofármacos «si precisa» deja constancia inspeccionable, así que el motivo del rescate debe ser obligatorio y claro.
- **[A verificar]** SPD: el papel de la farmacia y qué datos recibe (apartado D).

## G. Base o módulo, y partir en piezas

**Módulo opcional: sí.** Contradice `docs/producto/alcance.md:39` y `:45`, cambia el perfil regulatorio y el precio, y no todo centro lo querrá (ADR 0015, `:164-166`). **Base, no.** Pero el interruptor es una decisión comercial: no resuelve la regulación (apartado A).

**Piezas, de menor a mayor riesgo:**

1. **Pauta y hoja de administración, sin cálculos ni alertas.** Es documentación, aunque cuenta como historia clínica (C) y quizá como sistema HCE (B). Para acercar la seguridad sin cruzar nada, se puede mostrar la ficha de alergias **siempre visible, sin cálculo**, junto a la pantalla de prescripción y administración.
2. **Alertas, cruces, dosis máxima, intervalos y reevaluación.** Pieza separada, **no antes** de una cualificación regulatoria escrita. Puede acabar en proyecto de producto sanitario, o no hacerse nunca.
3. **Stock, pedidos y SPD.** Logística con un destinatario nuevo (farmacia). Módulo aparte.
4. **Estupefacientes.** Solo tras verificar la norma; quizá nunca.
5. **Dictado y NFC.** Dependen del ADR 0011 y del ADR 0009, sin construir. Fuera de la primera versión.

**Antes de construir en desarrollo, con datos inventados [Decidir]:**

1. CJ reabre por escrito `alcance.md:39` y `:45` (solo él puede).
2. ADR nuevo, con corrección de los ADR 0011 y 0015, del alcance y de `Privacy.cshtml:58, :64`.
3. Decidir si la hoja es la oficial o una copia.
4. Nota de cualificación regulatoria que fije la finalidad prevista por pieza.
5. Ficha de alergias codificada.
6. Test que impida que `Infrastructure/IA` referencie los tipos del módulo.
7. Condiciones de reutilización de CIMA confirmadas.

**Antes de datos reales [Validar]:**

- EIPD propia y registro de actividades.
- Contrato de encargado con el anexo ampliado.
- Información a residentes, representantes y personal.
- Base jurídica, si el centro es sanitario o no, y DPO.
- Plazo de conservación y bloqueo.
- Decisión sobre auditar lecturas.
- Procedimiento de transcripción de la receta, con validación médica.
- Plan de contingencia sin conexión.
- Decisión del abogado sobre quién administra.
- Situación regulatoria (producto sanitario y EEDS) resuelta por escrito.

## H. Hechos verificados por la sesión principal en fuente oficial (2026-12-04)

Los cuatro [Hecho, sesión principal] no se han releído en `normativa-local` salvo el tercero, que coincide con el texto local de la MDCG.

1. **CIMA REST API v1.23** (https://cima.aemps.es/cima/resources/docs/CIMA_REST_API.pdf). El apartado «Forma de acceso» no menciona clave ni registro. Devuelve JSON. `medicamentos` busca por nombre, principio activo (`practiv1`/`practiv2`), código nacional (`cn`) y ATC, y filtra por receta, comercializado, estupefaciente y psicótropo. `registroCambios` lista los cambios desde una fecha. El documento **no habla de condiciones de reutilización**: siguen **[A verificar]**.
2. **RDL 16/2012, art. 6** (BOE consolidado, última modificación 01/07/2017). Servicio de farmacia propio obligatorio en «los centros de asistencia social que tengan cien camas o más en régimen de asistidos» (6.1.b); exención por convenio con un depósito vinculado al hospital público de referencia (6.2); depósito vinculado para los que presten asistencia sanitaria específica sin servicio propio (6.3). No dice quién administra ni nada de registros de administración. **[A verificar]** Cómo se aplica a la residencia piloto (camas y régimen).
3. **MDCG 2019-11 rev.1 (junio de 2025), texto de la Comisión.** Un EHR «used solely to replace traditional paper-based patient files» no es producto sanitario; «Link to drug prescription and dispensing systems (non-MDSW)»; son MDSW los módulos que «suggest dosage adjustments or flag potential drug interactions» y los «Drug planning systems… calculate the drug dosage»; y «It is the responsibility of the manufacturer to clearly delineate the boundaries and interfaces of the various modules».
4. **RD 1675/2012, según la página de la AEMPS.** El libro de contabilidad de estupefacientes es obligatorio para «todas las entidades que fabriquen, distribuyan o dispensen», puede ser electrónico y debe estar «autorizado por la administración sanitaria competente». Si obliga a una residencia con depósito sigue **[A verificar]**.

## A verificar o decidir

**Para CJ (clínico, no lo decide el DPO):** si reabre el alcance; qué pautas y qué «si precisa» entran en una primera pieza; quién rellena y quién valida una pauta transcrita.

**Para Orlando:** base u opcional (mi opinión: opcional, por piezas); si el módulo se construye en desarrollo antes de la nota regulatoria; si la hoja es la oficial del centro o una copia; tipo de centro piloto (público, concertado o privado) para fijar AEPD o APDCAT y ENS, y número de camas para el art. 6 del RDL 16/2012.

**Para el experto regulatorio:** calificación escrita por pieza; clase probable; si el piloto con residentes reales es posible sin marcado; si ResidApp es sistema HCE y desde qué fecha (2029 o 2031).

**Para el DPO real o un abogado [Validar]:**

1. Base jurídica y condición del art. 9, y si la residencia es centro sanitario.
2. Plazo de conservación de la hoja de tratamiento y de administración.
3. Bloqueo de versiones anteriores y auditoría de lecturas.
4. Quién puede administrar y con qué delegación.
5. Papel de la farmacia en pedidos y SPD.
6. Obligación del libro de estupefacientes en una residencia con depósito.
7. Condiciones de reutilización de CIMA.
8. EIPD propia.

**A verificar (fuente oficial):** receta electrónica en Cataluña y su relación con una «pauta» en ResidApp; texto literal de la Llei 21/2000 en el DOGC; definición de «prestador de asistencia sanitaria» (Directiva 2011/24) aplicada a una residencia.

Este documento es un borrador del agente `dpo-residapp`: lo valida una persona antes de usarse con datos reales.
