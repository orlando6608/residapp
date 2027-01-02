# Módulo de medicación: análisis de consecuencias

**Estado: borrador de análisis (2026-12-04). No se ha construido ni decidido nada.** La prescripción y la administración de medicación siguen fuera de alcance ([`alcance.md`](alcance.md), líneas 39 y 45) y solo CJ puede reabrirlo. Documento para CJ, sin preguntas cerradas y con un recuadro de opinión por pieza: [`docs/pendientes-cj/medicacion-modulo-propuesta-cj.html`](../pendientes-cj/medicacion-modulo-propuesta-cj.html). Lectura de protección de datos: [`docs/privacidad/modulo-medicacion-lectura-dpo.md`](../privacidad/modulo-medicacion-lectura-dpo.md) (borrador del agente `dpo-residapp`). Lo jurídico lo valida un abogado o el DPO real; lo regulatorio, una persona experta en productos sanitarios; lo clínico, CJ.

**Respuesta de CJ (2026-12-08; solo escribió la 3.1, los otros 10 recuadros siguen en blanco):** recuerda que el módulo inicial era controlar la **medicación de base** del residente: transcribir la receta completa para que Enfermería tenga constancia de qué se administró y qué no. Le parece bien usar CIMA para ayudar a los profesionales, y no comparar alternativas. **Pide además avisos de dosis elevada o de riesgo de transcripción** (ejemplo suyo: un 10 convertido en 100 por un cero de más en unas gotas), apoyándose en la dosis máxima autorizada que figure en CIMA. Eso es la pieza 2 (alertas y comprobaciones), que este análisis deja fuera de la primera versión por la calificación regulatoria; vale lo anotado más abajo: si CJ insiste, lo primero que se estudia es comprarlas a un vademécum comercial. Sin comprobar: si CIMA da una dosis máxima en un campo estructurado o solo en texto de ficha técnica. Sin decidir nada.

**Respuestas de CJ a la primera ronda (`medicacion-primera-ronda-cj`, 7 de 7, 2026-12-19; documento retirado el 2026-12-20, ver el README de `docs/pendientes-cj`). No se ha construido ni decidido nada.**

- **Qué haría ResidApp (1.1):** transcribir la receta y anotar lo administrado y, además, que Medicina prescriba en ResidApp. Pide hacerlo **por módulos**: hay centros que solo transcriben la receta para controlar lo que se da y otros con stock propio de medicación; el stock, al final, sin prioridad. Por aclarar: si «prescribir» es la orden de tratamiento interna del centro o una receta para dispensar en la farmacia, que sería otra cosa (sin comprobar en `normativa-local/`).
- **Hoja oficial (1.2):** la de ResidApp, que sustituiría a la de papel o a la de otro programa. Como contingencia sin conexión propone guardar en papel la última receta electrónica. Ojo: si Medicina prescribe o cambia pautas en ResidApp, esa receta no refleja la hoja de ResidApp; la copia de contingencia tendría que salir de la propia hoja. Con esto queda contestado el punto 2 de «Antes de escribir código»; siguen pendientes quién responde de la hoja, cómo se firma y cuánto se conserva.
- **Quién transcribe y valida (2.1):** transcribe Enfermería y valida Medicina, salvo que un centro pida que valide Enfermería (un ajuste por centro). Los residentes llegan con informe y receta.
- **Pauta sin validar (2.2):** se puede dar, marcada «sin validar» hasta que se valide; puede pasar días así (por ejemplo, un tratamiento indicado en Urgencias que se empieza antes de que venga el médico). **CJ lo matiza el 2026-12-30** (`vuelta-de-urgencias-cj`, 1.3): antes hay que comprobar la prescripción vigente, qué cambia respecto a la pauta anterior y la última dosis; que la vuelta esté «Pendiente de revisión por Medicina», o que haya un resumen del informe, no autoriza por sí solo a dar un fármaco; y, si hay una contradicción o falta una orden, se consulta al profesional de guardia.
- **Quién administra (2.3):** Enfermería y, en algunas tomas, Auxiliar; casi siempre Auxiliar en la vía oral. Contradice el «sin acceso por defecto» del Auxiliar de este análisis: sigue haciendo falta la validación jurídica (tabla, «El Auxiliar no administra»).
- **Comprobar lo transcrito o avisar de dosis (3.1):** comprobar lo transcrito basta para empezar; el aviso de dosis sería importante más adelante. Coincide con la pieza 1 y deja la 2 para después de la calificación regulatoria.
- **Centro de Día (4.1):** se da alguna toma con la medicación que trae la familia, y algunos centros dan toda la medicación: depende del centro.

Lo siguiente, según el plan del 2026-12-14: una segunda ronda de preguntas con lo que queda de D01 a D15 (`contraste-medicacion.md`) y lo que abren estas respuestas. **Orlando decidió el 2026-12-20 esperar:** no se prepara hasta que CJ conteste lo que tiene abierto o se decida reabrir el alcance (la medicación sigue fuera, `alcance.md`).

## De dónde sale

Orlando trajo el 2026-12-04 una propuesta de terceros, sujeta a verificación: catálogo oficial de medicamentos (CIMA), prescripción y pauta activa por residente, alerta bloqueante por alergia, hoja de administración de las tomas (eMAR, del inglés *electronic medication administration record*), identificación con «RFID» en la cama, dictado con Mistral, stock, pedidos y SPD (blísteres semanales), libro de estupefacientes y permisos por perfil. Pidió analizar las consecuencias y si conviene tratarlo como módulo.

## Conclusión

1. **Si se hace: un módulo opcional (ADR 0015), nunca base, y por piezas.** No todos los centros lo querrán (los ERP del sector, como ResiPlus o Gerosalus, ya incluyen medicación: `estudio-mercado-ux-2026-10.md`, línea 22), cambia el precio y la naturaleza del producto.
2. **El interruptor por centro es comercial, no regulatorio.** La guía MDCG 2019-11 rev.1 (la guía oficial europea para decidir si un programa es producto sanitario) admite módulos activables, pero cada uno que cumpla la definición se evalúa: lo que se califica es el código que se entrega.
3. **Lo que cambia la escala del proyecto son las alertas y comprobaciones** (cruce con alergias, dosis máxima, intervalo mínimo, interacciones, reevaluación calculada): convierten previsiblemente a ResidApp en producto sanitario de clase IIa como mínimo (marcado CE, organismo notificado, sistema de calidad, evaluación clínica, vigilancia). Fuera de la primera versión.
4. **Incluso sin alertas, ResidApp guardaría parte de la historia clínica.** La Ley 41/2002, art. 15.2, incluye en su contenido mínimo «las órdenes médicas» (f) y «la aplicación terapéutica de enfermería» (n) (`normativa-local/ley-41-2002.txt:132,140`); la Llei 21/2000, las «hojas de tratamiento médico» (`llei-21-2000.txt:102`). La frase «no sustituye la historia clínica oficial» (`alcance.md:38`) dejaría de ser cierta.

## Lo que ya hay (comprobado)

- Ficha de antecedentes en la base (scripts `0094`, `0096`, `0097`): medicación habitual como texto (nombre, dosis, pauta), sin vía, fechas ni prescriptor, sin alertas ni cruces (`ficha-antecedentes-salud-diseno.md`, decisión 5).
- Alergias en texto corto (`HealthBackground.cs`, `MaxNameLength = 100`), sin código de principio activo: con eso no se puede cruzar.
- La política de privacidad promete que ResidApp «no guarda la administración de la medicación… no avisa de alergias ni de interacciones» (`Privacy.cshtml:64`). El ADR 0011 y el Manual dicen lo mismo.
- El ADR 0015 («Cautelas anotadas para los módulos futuros», «Medicamentos») ya anticipó las condiciones: contradice el alcance, posible producto sanitario, fuente única de verdad, incompatible con el dictado y fuera del Portal Familiar.
- La infraestructura de módulos existe (`CenterModules.cs`): un módulo con datos propios queda en solo lectura al apagarlo y admite dependencias y condiciones de privacidad.

## La propuesta de terceros, contrastada

| Afirmación | Veredicto |
| --- | --- |
| CIMA, API REST gratuita | **Cierto.** Documento técnico oficial v1.23: el apartado «Forma de acceso» no menciona clave; responde en JSON; busca por nombre, principio activo, código nacional o ATC; filtra receta, comercializado, estupefaciente y psicótropo; problemas de suministro; `registroCambios` desde una fecha. **Sin verificar:** condiciones de reutilización y que el código nacional tenga «6 dígitos». |
| Nomenclátor oficial | **Cierto.** El Nomenclátor de prescripción de la AEMPS está pensado para sistemas asistenciales, se descarga y, según la AEMPS, se actualiza a diario. Mejor una copia local sincronizada que consultas en vivo a cada tecla. |
| Tomas a horas fijas | Organización del centro: configurable, nunca en el código. |
| Dosis máxima e intervalo del «si precisa» | Guardarlos, sí. Hacerlos cumplir es calcular para una decisión terapéutica: zona de producto sanitario. |
| Alerta bloqueante por alergia | **Desaconsejada.** Producto sanitario (la MDCG pone como ejemplo de MDSW el módulo que «flag potential drug interactions»), art. 22 RGPD (decisión automatizada con datos de salud) y alergias sin codificar. |
| Reevaluación a los 45-60 min | Valor clínico: lo fija CJ. Sin notificaciones push en el piloto (`alcance.md:42`); encaja con la «hora prevista» de los seguimientos. |
| «RFID» en la cama | Es NFC. El ADR 0009 prevé una pegatina NTAG 424 DNA en la cama, sin construir; Web NFC solo funciona en Chrome para Android; identifica la cama, no a la persona. |
| Dictado en la ronda | **No.** ADR 0015 (incompatible sin ADR nuevo), ADR 0009 (el nombre del residente no se envía a Mistral) y ADR 0011 (un solo caso de uso aprobado). |
| SPD y stock | El SPD lo prepara la farmacia comunitaria (Canal Salut). Un pedido por residente comunica datos de salud a un destinatario nuevo; integraciones fuera de alcance (`alcance.md:49`). |
| Libro de estupefacientes | **No sustituirlo.** Según la AEMPS (RD 1675/2012), lo llevan quienes fabrican, distribuyen o dispensan y debe estar autorizado por la administración sanitaria. Sin verificar si obliga a una residencia con depósito. |
| Depósitos en residencias | **Comprobado en el BOE** (RDL 16/2012, art. 6, consolidado a 01/07/2017): servicio de farmacia propio con 100 camas o más «en régimen de asistidos», salvo convenio con depósito vinculado al hospital público; depósito vinculado para los que presten asistencia sanitaria específica. En Cataluña, un decreto de atención farmacéutica en residencias en trámite (consulta de 2024), con su estado sin confirmar. |
| «Firma electrónica simple y sello de tiempo, como en el basal y las derivaciones» | **Inexacto.** «Firmar» un informe es fijar su contenido con la persona identificada, la hora del servidor y una huella; no hay sello de tiempo de un tercero. Para miles de tomas al día basta un registro que no se puede modificar, con autor y hora (opinión, a validar). |
| El Auxiliar no administra | **No verificado.** La cartera de servicios catalana recoge la administración de la medicación como servicio de la residencia sin decir qué perfil la hace. Permiso por centro, apagado por defecto; lo confirma un abogado. |

## Qué supone para el desarrollo

- **Datos (script nuevo, con su lectura del DPO antes):** catálogo local versionado y una tarea diaria de sincronización; líneas de prescripción de solo inserción (como la ficha); un motor que convierta cada pauta en tomas previstas en la hora del centro (Madrid o Canarias, con cambio de hora); administraciones con unicidad por toma prevista (dos enfermeras a la vez); anulación con otra fila, nunca un UPDATE.
- **Volumen:** la tabla más grande del sistema. Por cada 10 administraciones diarias por residente, un centro de 100 plazas suma unas 365.000 filas al año (cifra ilustrativa), durante el plazo de conservación que se fije (sin decidir).
- **Una sola fuente:** con el módulo activo, la medicación de la ficha y la del informe de derivación salen del tratamiento activo; sin él, la ficha sigue como hoy. Hay que fijar con CJ la frontera entre indicaciones (órdenes puntuales del episodio) y tratamiento.
- **Fallos de lectura (`CLAUDE.md`):** si la pauta o las alergias no se pueden leer, nunca «sin medicación» ni «sin alergias», y no se ofrece registrar administraciones; cada lectura nueva, con su prueba funcional fallando.
- **Sin conexión:** fuera de alcance (`alcance.md:44`). Una ronda sin cobertura exige un plan en papel y un registro tardío con hora real y hora de anotación.
- **Permisos:** nuevos en `ProfilePermissions`; Auxiliar, Administración, Plataforma y Familia sin acceso por defecto; la familia nunca ve la lista de fármacos (revela diagnósticos).
- **Ley 39/2006:** el derecho a una atención libre de sujeciones, también farmacológicas o químicas, y la exigencia de prescripción no genérica (`ley-39-2006.txt:104,243`) piden que el motivo de un «si precisa» sea obligatorio; cómo tratar los psicofármacos lo decide CJ.
- **Centro de Día y catalán:** el alcance en un Centro de Día (medicación traída de casa) está por decidir; los nombres de CIMA están en castellano.
- **Documentos que cambiarían:** `alcance.md`, ADR 0011 y 0015 (o un ADR nuevo), `Privacy.cshtml`, el Manual («No diagnostica ni sustituye protocolos clínicos»), la guía por perfil, las guías de CJ y el estudio de mercado («deja fuera medicación»).
- **Tamaño (opinión):** solo la parte sin alertas es claramente mayor que las citas externas (seis entregas y cinco scripts).

## Piezas propuestas

1. **Catálogo, tratamiento activo y hoja de administración, sin cálculos ni alertas**, con las alergias siempre a la vista. Sigue siendo historia clínica y quizá «sistema HCE» (sistema de historia clínica electrónica) del Reglamento (UE) 2025/327, el del Espacio Europeo de Datos de Salud (fechas a verificar). El DPO marca como [A verificar] si convertir una pauta en tomas previstas ya cuenta como «calcular».
2. **Alertas y comprobaciones:** solo tras una calificación regulatoria escrita; puede no hacerse nunca. **Si CJ insiste en ellas** (posibilidad anotada por Orlando el 2026-12-04), lo primero que se estudia es comprarlas a un vademécum comercial en lugar de construirlas. Según su [aviso legal](https://www.vademecum.es/aviso-legal), Vademecum distribuye en su servicio Vademecum Integrated el programa VIDAL Sécurisation, que analiza las líneas de prescripción de un paciente y detalla los riesgos según su perfil; es producto sanitario de clase IIb (organismo notificado CE0459, GMED), fabricado por VIDAL France y solo para profesionales sanitarios. Alternativa: BOT PLUS (Consejo General de Farmacéuticos), que según su [página de integración](https://www.farmaceuticos.com/botplus/soporte-ayuda/integrar-bot-plus/) ofrece servicios web para llevar su información, interacciones incluidas, a programas ajenos. Sin verificar: cómo se integra cada uno (en nuestros servidores o en los suyos), precio y licencia; hay que pedírselo. Aun así hace falta que una persona experta diga qué obligaciones trae para ResidApp integrarlo, alergias codificadas y la lectura de `dpo-residapp` (un tercero nuevo que podría recibir la medicación de cada residente).
3. **Stock y pedidos:** módulo aparte y, si se puede, por producto y sin residente.
4. **Estupefacientes:** no.
5. **NFC y dictado:** fuera de la primera versión.

**Alternativa barata, a decidir por Orlando:** no abrir la administración y añadir solo el buscador de CIMA a la ficha actual. Contradice el diseño de la ficha («nada de columnas por si viene una base de datos de fármacos»).

## Antes de escribir código

1. CJ reabre el alcance por escrito y dice qué piezas necesita (primero leerá el documento de propuesta; después, uno de preguntas).
2. Decidir si la hoja de ResidApp es la oficial del centro o una copia.
3. Nota de calificación regulatoria por pieza, de una persona experta.
4. ADR nuevo que corrija el alcance, los ADR 0011 y 0015 y la política de privacidad.
5. Alergias codificadas (si alguna vez hay cruce) y licencia de CIMA confirmada.
6. Antes de datos reales, las condiciones de la lectura del DPO (EIPD propia, plazo de conservación, quién administra, contingencia sin conexión, entre otras).

## Fuentes externas consultadas (2026-12-04)

- [CIMA REST API v1.23 (AEMPS)](https://cima.aemps.es/cima/resources/docs/CIMA_REST_API.pdf)
- [Nomenclátor de prescripción](https://www.sanidad.gob.es/areas/saludDigital/interoperabilidadSemantica/factoriaRecursos/nomenPresc.htm)
- [RDL 16/2012, consolidado](https://www.boe.es/buscar/pdf/2012/BOE-A-2012-5403-consolidado.pdf)
- [MDCG 2019-11 rev.1 (junio de 2025)](https://health.ec.europa.eu/latest-updates/update-mdcg-2019-11-rev1-qualification-and-classification-software-regulation-eu-2017745-and-2025-06-17_en)
- [RD 1675/2012](https://www.boe.es/eli/es/rd/2012/12/14/1675/con)
- [Web NFC](https://caniuse.com/webnfc)
- [Aviso legal de Vademecum](https://www.vademecum.es/aviso-legal) (la página del producto Vademecum Integrated daba 404)
- [Integrar BOT PLUS](https://www.farmaceuticos.com/botplus/soporte-ayuda/integrar-bot-plus/)
- [SPD (Canal Salut)](https://canalsalut.gencat.cat/ca/professionals/medicaments/oficines-farmacia/seguiment-farmacoterapeutic-sistemes-personalitzats-dosificacio-spd/)
