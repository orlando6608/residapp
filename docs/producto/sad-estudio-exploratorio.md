# Estudio exploratorio: el servicio de ayuda a domicilio (SAD) en ResidApp

**Estado:** borrador exploratorio, 2026-12-22. Orlando tomó sus decisiones el mismo día ([apartado 12](#12-preguntas-abiertas)): seguir ya, sin esperar a validar las residencias, si CJ está de acuerdo (pregunta 0.1 de su documento). Hasta que conteste, el SAD sigue fuera de alcance ([alcance.md](alcance.md), «Fuera de alcance»), y nada de esto autoriza a construir: antes van los ADR y la lectura del DPO de cada pieza. Lo encargó Orlando el 2026-12-22 con un objetivo: que ResidApp pueda ofrecer también este servicio. La lectura de protección de datos está en [sad-estudio-lectura-dpo.md](../privacidad/sad-estudio-lectura-dpo.md) (borrador sin validar). El estudio de mercado y de precio es confidencial y está fuera del repositorio, en `privado-local/estudio-sad/` (solo en el equipo de Orlando).

## En pocas palabras

- **Qué es.** El SAD (servicio de ayuda a domicilio) son los cuidados que una persona recibe en su casa: higiene, comidas, movilidad, tareas del hogar y compañía. En Cataluña lo organiza el ayuntamiento o el consejo comarcal y casi siempre lo presta una empresa o entidad por contrato; también hay SAD privado, que la familia contrata directamente.
- **La ley acaba de cambiar.** Desde octubre y noviembre de 2026 el SAD llega también al barrio de la persona, puede organizarse en común para vecinos y **se puede combinar** con el centro de día. ResidApp hoy no deja que una persona esté en dos unidades a la vez.
- **En el SAD público manda la Administración.** Decide qué recibe cada persona, los datos son suyos y cuatro de los cinco contratos leídos piden el Esquema Nacional de Seguridad de categoría media o superior. Dos de los cinco imponen su propio programa de gestión: ahí ResidApp no puede ser el programa del SAD.
- **El trabajo diario de un SAD choca con lo que ResidApp dejó fuera a propósito:** planificar visitas y rutas, fichar en cada casa, contar horas, avisar al móvil y trabajar sin cobertura.
- **Una parte de lo construido sí serviría:** el registro de cambios del Auxiliar con su aviso prioritario, el basal con el índice de Barthel, la ficha de alergias, enfermedades y medicación, el Portal Familiar y el traslado entre unidades que conserva lo de la persona.
- **El recorrido existe.** En el registro catalán de la dependencia, según un estudio de 2026 que falta cotejar, casi una de cada cuatro personas con SAD tuvo también residencia, y casi la mitad de las que fueron a un centro de día acabaron en una ([apartado 9](#9-el-historial-que-acompaña-a-la-persona)).
- **Propuesta del estudio, si se sigue:** empezar por un solo responsable de los datos (un centro de día que también atiende en casa, o una empresa con residencia que añade un SAD privado), sin fichaje ni facturación, y dejar fuera el SAD público completo ([apartado 11](#11-opciones-para-residapp)). Antes de cualquier código: hablar con alguien que trabaje en un SAD, escribir el ADR de «una persona en dos unidades a la vez» y validar la lectura del DPO.
- **Decidido por Orlando el 2026-12-22** ([apartado 12](#12-preguntas-abiertas)): seguir ya, sin esperar a validar las residencias, si CJ está de acuerdo; empezar por A o B, con C solo si la pide un cliente y D fuera; el ADR de dos unidades, cuando conteste CJ; y estudiar el fichaje con su propio ADR, que se aparta de la propuesta.

## 1. Qué se pidió y cómo se ha hecho

Orlando contestó el 2026-12-22 seis preguntas previas:

| Pregunta | Respuesta |
| --- | --- |
| Qué SAD | Los dos: el **público** (lo concede un ayuntamiento o un consejo comarcal y lo presta, a menudo, una empresa adjudicataria) y el **privado** (lo contrata la familia directamente a una empresa), comparados. |
| Ámbito | El marco estatal y Cataluña en detalle. |
| Qué parte del servicio | La social y la sanitaria; el estudio dice qué tiene sentido cubrir. |
| El historial que acompaña a la persona entre servicios | Un apartado propio, sin decidir nada ([apartado 9](#9-el-historial-que-acompaña-a-la-persona)). |
| Fuentes | Públicas, más un documento corto para CJ con lo que solo sabe alguien del sector. |
| Mercado y precio | Sí, pero solo fuera del repositorio. |

Las leyes se han leído en su texto literal (`normativa-local/`, ver [privacidad/normativa/README.md](../privacidad/normativa/README.md)); el 2026-12-22 se añadieron al catálogo el Real Decreto 1051/2013 (las horas del SAD), las disposiciones propias de la Ley 4/2026, el acuerdo estatal de 2022 sobre acreditación y la Llei 10/2025. Lo demás sale de fuentes públicas de la web (pliegos de contratos, guías de las Administraciones), citadas en el [apartado 13](#13-fuentes). **Nada de esto se ha contrastado todavía con una persona que trabaje en un SAD.**

## 2. Palabras que se usan aquí

| Palabra | Qué es |
| --- | --- |
| **SAD** | Servicio de ayuda a domicilio: cuidados y apoyos que una persona recibe en su casa (higiene, comidas, movilidad, limpieza, compañía). En Cataluña se dice igual en catalán («servei d'ajuda a domicili»). |
| **SAAD** | Sistema para la Autonomía y Atención a la Dependencia: el sistema público que crea la Ley 39/2006 y que reconoce el derecho a unos servicios según el grado de dependencia. |
| **Grado de dependencia** | I (moderada), II (severa) o III (gran dependencia), según cuánta ayuda necesita la persona para las actividades de la vida diaria (Ley 39/2006, art. 26). Lo valora la Administración con un baremo oficial. |
| **PIA** | Programa Individual de Atención: el documento en el que los servicios sociales públicos fijan, de acuerdo con la persona, qué servicios recibe y cuántas horas (Ley 39/2006, art. 29). |
| **Servicios sociales básicos** | El primer nivel de los servicios sociales públicos, el más cercano a la gente. En Cataluña los presta el ayuntamiento (o el consejo comarcal en los municipios de menos de 20.000 habitantes) y **el SAD forma parte de ellos** (Llei 12/2007, arts. 16, 17 y 31). |
| **Adjudicataria** | La empresa o entidad que gana un contrato público y presta el servicio en nombre de la Administración. |
| **Pliego** | El documento de un contrato público que dice qué debe hacer la adjudicataria y cómo. |
| **Responsable y encargado del tratamiento** | Quien decide para qué y cómo se usan unos datos personales (responsable) y quien los trata por cuenta de otro (encargado). ResidApp es hoy encargado de cada centro. |
| **Atención primaria a domicilio (ATDOM)** | El programa con el que el centro de salud atiende en casa a quien no puede desplazarse: medicina de familia, enfermería y trabajo social sanitario. En Cataluña se llama ATDOM. Los casos complejos y los paliativos tienen además equipos de apoyo (**PADES**). |
| **Plan personal de atención y de apoyos** | El plan que el servicio prepara con la persona: qué tareas, en qué horario, con qué objetivos. No es el PIA: el PIA dice qué servicio y cuántas horas; el plan, cómo se prestan. |
| **Fichaje (control de presencia)** | El registro de la hora a la que la auxiliar entra y sale de cada casa. Se hace acercando el móvil a una pegatina con chip (**NFC**) pegada en la casa, con una llamada desde el teléfono de la casa o con la ubicación del móvil. |
| **Esquema Nacional de Seguridad (ENS)** | Las medidas de seguridad informática que la ley exige a las Administraciones y a quien les presta servicios (Real Decreto 311/2022). Tiene tres categorías: básica, media y alta. |
| **Red pública de servicios sociales** | En Cataluña, los servicios y centros acreditados por la Generalitat para prestar servicios de la cartera pública, sean públicos o privados (Llei 12/2007, art. 15.2). |

## 3. Qué es el SAD según la ley vigente

**La ley acaba de cambiar.** La Ley 4/2026, de 1 de octubre, reformó la Ley 39/2006 y reescribió el artículo del SAD; el Real Decreto-ley 36/2026, de 10 de noviembre, reescribió a su vez el artículo del Real Decreto 1051/2013 que lo desarrolla. Lo que sigue es el texto consolidado del BOE con las reformas incorporadas hasta el 2026-11-11 (versiones de `normativa-local/INDICE.md`).

- **Qué es.** «El conjunto de actuaciones llevadas a cabo tanto en el domicilio en el que vive la persona en situación de dependencia como en el entorno comunitario próximo al mismo, con la finalidad de facilitar el desarrollo de las actividades de la vida diaria y promover su autonomía de acuerdo con su voluntad, deseos y preferencias» (Ley 39/2006, art. 23.1). Exige «formación especializada» de quien lo presta.
- **Qué incluye.** Dos clases de apoyo (RD 1051/2013, art. 8.2): **a)** los cuidados personales para las actividades de la vida diaria, incluido acompañar a la persona por su barrio, y **b)** los apoyos en las tareas domésticas y la gestión del hogar. Los de la letra b) solo se prestan junto con los de la a), salvo excepción motivada (art. 8.5). Cada comunidad autónoma puede añadir otros contenidos.
- **Cuánto.** Se mide en **horas al mes**, y una «hora» es una unidad de atención, no un reloj (art. 8.4). La intensidad mínima por grado (anexo II, según el Real Decreto 675/2023) es de 20 a 37 horas al mes en el grado I, de 38 a 64 en el II y de 65 a 94 en el III; cada Administración puede dar más. En el PIA se separan las horas de cuidados personales de las del hogar.
- **Atención conjunta (nuevo en 2026).** Si lo piden, a las personas que viven en la misma vivienda, en viviendas de un mismo equipamiento o en viviendas cercanas se les puede organizar el servicio «de forma coordinada, conjunta y participada» (Ley 39/2006, art. 23.2). Cada una conserva sus horas, las compartidas se reparten a partes iguales, no pueden reducirse sus cuidados individuales y puede volver al servicio individual cuando quiera (RD 1051/2013, art. 8.7).
- **Quién decide qué recibe cada persona.** La valoración del grado y la prescripción de servicios las hace siempre la Administración: «no pudiendo ser objeto de delegación, contratación o concierto con entidades privadas» (Ley 39/2006, art. 28.6). Una empresa presta el servicio, pero no decide a quién ni cuántas horas en el SAD público.
- **Quién puede prestarlo.** En el sistema público, centros y servicios públicos o concertados y acreditados (art. 14.8); un servicio privado no concertado también necesita la acreditación de su comunidad autónoma (art. 16.3).
- **Tecnología.** Quien preste los servicios «haciendo uso de tecnología» debe garantizar la libertad, la dignidad y «la privacidad y protección de datos de carácter personal especialmente cuando se utilicen sistemas de sensores, monitoreo y recolección de datos» (art. 14.7, nuevo en 2026). Vale para una aplicación como ResidApp.

**En Cataluña** (Llei 12/2007 de servicios sociales, texto del BOE en castellano):

- El SAD es un **servicio social básico** (art. 16.2), y prestarlo es función de los servicios sociales básicos, «sin perjuicio de las funciones de los servicios sanitarios a domicilio» (art. 17 i). Es competencia del municipio; en los de menos de 20.000 habitantes, de la comarca (arts. 31.2 y 34).
- Lo financian ayuntamiento y Generalitat, y la persona puede tener que **copagar** el SAD (art. 62.1). El ente local titular del área básica de servicios sociales «puede decidir el sistema de provisión» del SAD (art. 62.5): gestionarlo él mismo o encargarlo a una empresa o entidad.
- El catálogo de la ley lo nombra como «servicio de ayuda a domicilio», dentro de los «servicios de atención domiciliaria», junto al «servicio de las tecnologías de apoyo y cuidado» (teleasistencia) (anexo, 1.1.2).
- **La cartera catalana es de 2010.** El catálogo detallado de los servicios sociales de Cataluña (la «Cartera de serveis socials», Decret 142/2010) se prorroga cada año y sigue vigente: lo recuerda la Ordre DSI/242/2026. Su ficha del SAD (1.1.2.1) lo define como «prestació garantida» (un derecho que se puede exigir), servicio básico, para personas en «risc social i/o dependència», y deja «pendent de desplegament normatiu» el coste de referencia y el copago. Hay una cartera nueva en preparación, sin texto publicado.
- **Una sola puerta, dos motivos.** Todo apunta a que el SAD «social» (por necesidad social) y el de dependencia (por el PIA) son en Cataluña el mismo servicio municipal con dos vías de entrada. El formulario del PIA de la Generalitat ya separa las horas de «atenció personal» y de «atenció a la llar». No se ha encontrado una norma que lo diga con esas palabras [a verificar].
- **El copago** lo fija cada ayuntamiento o consejo comarcal con una ordenanza de precio público, según la capacidad económica de la persona (Ordre BSF/130/2014). Y la ley no deja excluir a nadie de un servicio garantizado «por falta de recursos económicos» (Llei 12/2007, art. 67.4).
- **Abrir un SAD privado.** En Cataluña basta una comunicación previa a la Generalitat, con la que el servicio puede empezar «desde el momento de la presentación», y la inscripción en el registro de entidades sociales (RESES) (Llei 12/2007, art. 71.3; Decret 205/2015). Para prestar servicio público por concierto o para atender a quien paga con una prestación vinculada hace falta además la acreditación (Llei 12/2007, art. 70.2; Decret 69/2020; Ley 39/2006, art. 14.5). Si un SAD privado que la familia paga sin ayuda pública necesita acreditación cuando la persona tiene grado de dependencia, la ley estatal (art. 16.3) y el acuerdo de 2022 no dicen lo mismo [a verificar].
- **Unas condiciones mínimas comunes** (Acuerdo del Consejo Territorial de 2022 sobre acreditación y calidad, BOE del 11-8-2022), que en el SAD piden: un plan personal por persona, comunicado a los servicios sociales «para su anotación en la correspondiente Historia Social»; un registro de personas usuarias con al menos nombre, fecha de nacimiento, DNI, grado de dependencia, inicio, baja y motivo; información sobre «los sistemas informáticos y dispositivos tecnológicos» que se usen; un 5 % de la jornada de cada auxiliar para coordinarse; que los desplazamientos entre casas cuenten como trabajo; y una plantilla mínima de 7,20 trabajadoras a jornada completa por cada 1.000 horas de atención al mes. El plazo para adaptarse acaba el 31-12-2029. No se ha encontrado que Cataluña lo haya pasado a una norma propia [a verificar].
- **Quién puede trabajar.** Desde el 14-12-2026 hay un certificado profesional nuevo para estas tareas (Real Decreto 1012/2026), que equipara a los anteriores; en Cataluña se puede pedir una habilitación excepcional hasta el 31-12-2027. La Ley 4/2026 (disposición adicional segunda, que no pasa a la Ley 39/2006) prohíbe dar un trabajo con contacto habitual con estas personas a quien tenga antecedentes en el Registro Central de Delincuentes Sexuales y de Trata de Seres Humanos o en el de violencia doméstica y de género. Es una obligación del empleador; la lectura del DPO desaconseja que ResidApp guarde esos certificados.
- **Datos entre servicios públicos.** La Llei 10/2025, que crea la Agencia de Atención Integrada Social y Sanitaria de Cataluña, habilita a los servicios sociales y sanitarios públicos para comunicarse ciertos datos de las personas que atienden sin su consentimiento (art. 10.3), con trazabilidad de cada acceso (art. 10.6), y da dos años para que sus sistemas se entiendan (disposición adicional primera). Se explica en el [apartado 9](#9-el-historial-que-acompaña-a-la-persona).

## 4. Los dos modelos: público y privado

Lo que cambia entre uno y otro no es el trabajo en la casa, que se parece mucho, sino **quién decide y quién responde de los datos**. Los roles y la autoridad de control salen de la [lectura del DPO](../privacidad/sad-estudio-lectura-dpo.md) (apartados 1, 2 y 9), que es un borrador sin validar.

| | SAD público | SAD privado |
| --- | --- | --- |
| Quién lo pide | La persona o su familia, a los servicios sociales del ayuntamiento; si tiene reconocida la dependencia, figura en su PIA. | La persona o su familia, directamente a la empresa. |
| Quién decide qué recibe y cuántas horas | La Administración. La ley prohíbe delegarlo en una empresa (Ley 39/2006, art. 28.6). | Quien contrata, con la empresa. |
| Quién paga | El ayuntamiento y la Generalitat, con un copago de la persona (Llei 12/2007, art. 62.1). | La familia. Si la persona tiene una «prestación económica vinculada al servicio» (dinero público para pagar un servicio privado, Ley 39/2006, arts. 14.5 y 17), la empresa tiene que estar acreditada y justificar el servicio ante la Administración. |
| Quién lo presta | El propio ayuntamiento o una empresa o entidad a la que se lo encarga, por contrato o concierto (Llei 12/2007, art. 62.5). | La empresa. |
| Quién es responsable de los datos | La Administración. La empresa es encargada y ResidApp sería subencargada, solo con autorización escrita de la Administración (RGPD, art. 28.2). En Cataluña, la Llei 10/2025 (art. 10.5) puede hacer a la empresa responsable de una parte (lectura del DPO, apartado 1.1 bis). | La empresa. ResidApp es encargada, como hoy con cada centro. |
| Autoridad de protección de datos en Cataluña | La catalana, APDCAT (Llei 32/2010, art. 3, letras c y f). | La española, AEPD, en principio. |
| Esquema Nacional de Seguridad | Casi seguro (RD 311/2022, art. 2.3: alcanza a quien presta servicios a una Administración y a su «cadena de suministro»). Cuatro de los cinco pliegos leídos lo piden de categoría media o superior ([apartado 5](#5-cómo-se-trabaja-en-un-sad)). | No. |
| Quién decide qué se cuenta a la familia | La Administración, no la empresa por su cuenta. | La empresa, con el consentimiento de la persona o de quien la apoye. |
| Cómo encajaría en ResidApp | Un **centro propio** por cada responsable. No puede ser una unidad dentro del centro de la residencia de la misma empresa: serían dos responsables. Y donde la Administración impone su propio programa, ResidApp no puede ser el programa del SAD. | Puede ser **una unidad de tipo SAD** dentro del centro de la empresa, porque el responsable es el mismo (ADR 0020). |

**Un tercer caso que ya prevé la ley.** Un centro de día puede prestar «servicios similares» a personas que viven cerca, también «en los domicilios de las personas» (Ley 39/2006, art. 24.2, redactado por la Ley 4/2026). Sería el SAD de una unidad que ResidApp ya tiene, con el mismo responsable.

**Combinar servicios es ahora la norma.** Con la redacción que le dio el Real Decreto-ley 36/2026, de 10 de noviembre (publicado en el BOE el 11), los servicios de la dependencia «podrán reconocerse de forma combinada en el programa individual de atención, de acuerdo con la voluntad, deseos y preferencias» de la persona (RD 1051/2013, art. 16). Una persona puede ir al centro de día y recibir el SAD en casa por la mañana y por la noche. ResidApp hoy no lo admite: una persona está en una sola unidad a la vez (ADR 0020, punto 23, que ya avisa de que ese caso pediría otro ADR).

## 5. Cómo se trabaja en un SAD

Sale de cinco pliegos públicos recientes (Ayuntamiento de Barcelona, 2026; Ayuntamiento de Lleida, 2026; Ayuntamiento de Sabadell, 2025; Consell Comarcal del Vallès Oriental, 2026; y, para comparar fuera de Cataluña, Comunidad de Madrid, 2025), de la guía de la Diputació de Barcelona para redactarlos (2020) y del acuerdo estatal de 2022. Es lo que la Administración exige, no necesariamente lo que pasa cada día en cada casa.

**El recorrido de un caso en el SAD público:**

1. **Entrada.** La trabajadora social del ayuntamiento valora a la persona y encarga el servicio a la empresa. La empresa la llama en pocos días (72 horas en Lleida; los casos urgentes, en 24 horas en Sabadell y en el Vallès Oriental) y hace una visita de presentación con la coordinadora y la auxiliar asignada. Antes de empezar, la persona o quien la represente firma un acuerdo del servicio.
2. **Plan de trabajo.** Cada persona tiene un plan con las tareas, el horario y los objetivos. El acuerdo de 2022 pide hacerlo con ella, «incluso cuando hay una afectación cognitiva», y con su historia de vida como «fuente de conocimiento central».
3. **Visitas.** Van por franjas: levantarse (de 7 a 10.30 en Barcelona), comida, cena y acostarse (de 20 a 22). Duran una hora como mínimo, o media hora en algunos casos. La auxiliar va de casa en casa, y en Barcelona el tiempo entre dos casas no puede ser de menos de 10 minutos. Barcelona organiza además equipos de proximidad por barrios, de 10 a 20 trabajadoras para 40 a 100 personas.
4. **En cada visita.** La auxiliar ficha al llegar y al salir, marca en una lista las tareas hechas, anota observaciones para quien la sustituya y registra las incidencias. **En ningún pliego la persona firma cada visita**: lo que prueba el servicio es el fichaje, y los contratos tienden a pagar solo las horas fichadas.
5. **Incidencias.** Hay una lista de lo que se comunica: caídas, ingreso en el hospital, pérdida de autonomía de la persona o de quien la cuida, gas o humo, cambios en la familia, situaciones de riesgo y agresiones al personal. Se comunica a la Administración en 24 horas, y lo grave de inmediato. Si la persona no abre la puerta, hay un protocolo propio («no obre la porta»). En Barcelona, ante un riesgo grave, la auxiliar no puede irse de la casa hasta que lleguen los recursos.
6. **Sustituciones.** Los pliegos limitan cuántas personas distintas entran en una casa. En Sabadell, no más de dos cambios al mes en un servicio de hasta 20 horas, y la persona recibe cada mes el calendario con los nombres; en Madrid, cualquier cambio de personal o de horario se avisa con 24 horas.
7. **Seguimiento.** La coordinadora visita la casa: cada mes, cada dos o cada tres según el riesgo (Sabadell); una vez por semestre (Vallès Oriental); al menos una vez al año en el grado I y más a menudo en los grados II y III (acuerdo de 2022).
8. **Llaves y dinero.** Si la persona lo autoriza por escrito, la empresa guarda una llave con un llavero codificado y un registro de quién la coge y la devuelve (Barcelona, Lleida, Vallès Oriental); Madrid lo prohíbe. Las compras y la retirada de dinero, solo con autorización, registro y límites.
9. **La familia.** Madrid exige una web para la persona y sus familiares con doble autenticación (entrar en dos pasos), donde ven el informe inicial, el seguimiento, el calendario, las incidencias, las encuestas y las facturas del copago. Sabadell pide un espacio para la persona con su calendario y «la verificació de la realització del servei». Lleida, avisar a la familia por SMS o WhatsApp si no se localiza a la persona. Barcelona obliga a grabar todas las comunicaciones con la persona y su entorno, WhatsApp incluido.
10. **El programa y los datos.** Barcelona y el Vallès Oriental imponen a la empresa su propio programa de gestión del SAD; Lleida exige que el de la empresa se comunique con el municipal; Sabadell y Madrid dejan que la empresa use el suyo, con acceso de la Administración en tiempo real. Cuatro de los cinco piden el ENS de categoría media o superior. Los datos son de la Administración: al acabar el contrato se devuelven o se destruyen (Barcelona) o pasan a la empresa siguiente (Madrid), y Barcelona pide permiso previo para llevar los servidores a otro país o a la nube.

**El SAD privado.** No hay documentación pública seria sobre cómo trabaja por dentro una empresa catalana. Las webs de las empresas y las normas de calidad del sector hablan de una valoración inicial, un plan individual que se revisa, una coordinadora de referencia y comunicación con la familia. Una norma de calidad de la Sociedad Española de Geriatría y Gerontología (2010) pide informar a la familia de las incidencias importantes «siempre que éste quiera que sean conocidas», es decir, solo si la persona atendida quiere. Y una evaluación pública del SAD catalán (Ivàlua, 2022) recoge por qué se paga un SAD privado: «Quan la persona contracta privat, pot decidir qui l'atén, a quines hores, etc.»

## 6. La parte sanitaria

**El SAD es un servicio social.** La atención sanitaria en casa es del sistema de salud: la Llei 12/2007 encarga el SAD a los servicios sociales «sin perjuicio de las funciones de los servicios sanitarios a domicilio» (art. 17 i). En Cataluña, el centro de salud atiende en casa a quien no puede desplazarse con el programa ATDOM: 68.708 personas en 2023, el 4,8 % de los mayores de 65 años, con una mortalidad anual del 20 %, «similar al observado en residencias geriátricas» (artículo de la revista *Atención Primaria*, 2025). Los casos complejos y los paliativos tienen además equipos de apoyo (PADES).

**Qué puede hacer la auxiliar.** Ninguna norma catalana general lo enumera; cada ayuntamiento lo fija en su reglamento o en el pliego. Lo que coincide en las fuentes:

- **Medicación.** Apoya o supervisa la toma de la medicación prescrita y ya preparada, por vía oral, tópica o rectal. El certificado profesional de 2026 (Real Decreto 1012/2026) lo dice así: «Presta apoyo a la persona en la toma de la medicación y en la realización de tratamientos básicos prescritos por los profesionales sanitarios competentes, por vía oral, tópica y rectal […] teniendo en cuenta que el manejo de otras vías de administración debe ser supervisado por profesionales sanitarios». Y espera que la auxiliar compruebe persona, medicamento, dosis, vía y hora, que no actúe si algo no cuadra y que registre el apoyo y las incidencias «en el soporte establecido». Las inyecciones quedan fuera, salvo que el servicio tenga personal sanitario (reglamento del SAD del Consell Comarcal del Vallès Oriental, 2024).
- **Curas y constantes.** Solo la guía de la Diputació de Barcelona (2020) incluye la toma de «constants bàsiques (tensió arterial, temperatura, glicèmia)» y las «petites cures segons les prescripcions mèdiques, excepte quan sigui exigible el títol sanitari». No se ha encontrado norma que lo confirme o lo prohíba: se pregunta a CJ (pregunta 3.1 de su documento), en particular la glucemia, que exige pinchar.
- **Prevenir y avisar.** El convenio estatal del sector incluye prevenir las úlceras por presión con higiene y cambios posturales, y avisar a la coordinadora de cualquier cambio en el estado de la persona.

**La coordinación con salud está en despliegue.** Cataluña extiende por territorios la atención integrada social y sanitaria en casa (acuerdo de Gobierno del 21-2-2023), y sus criterios piden mensajería entre profesionales, un mínimo de información compartida y un plan de atención único. El pliego de Barcelona de 2026 reconoce que el sistema de información social y sanitario integrado todavía no existe. La Llei 10/2025 encarga a la nueva agencia fijar los requisitos técnicos comunes de esos sistemas (art. 10.8).

**Qué supone para ResidApp.** La parte clínica de ResidApp (los perfiles de Medicina y Enfermería, las indicaciones, las derivaciones) da por hecho que el centro tiene su propio personal sanitario. En un SAD puede no haberlo: el equipo sanitario es el del centro de salud, de otra organización. Lo que sí encaja es lo del Auxiliar (registrar un cambio, con su motivo si es prioritario y el aviso directo documentado), el basal con el índice de Barthel y la ficha de alergias, enfermedades y medicación en modo consulta. Registrar el apoyo en la toma de la medicación chocaría con el alcance ([apartado 10](#10-lo-que-choca-con-el-alcance-actual)). Qué tiene sentido lo dirá CJ (preguntas 3.1 a 3.3 de su documento).

## 7. Qué de ResidApp ya serviría y qué falta

Comprobado en el código y en la guía por perfil el 2026-12-22. «Faltaría» no quiere decir que haya que construirlo: cada fila es una decisión.

| Lo que necesita un SAD | Qué hay hoy en ResidApp | Qué faltaría |
| --- | --- | --- |
| La ficha de la persona | El alta, el basal firmado con el índice de Barthel y la ficha de alergias, enfermedades y medicación habitual. | El domicilio y quién vive en él; el PIA y las horas reconocidas. La lectura del DPO pide no guardar llaves ni códigos de acceso. |
| Quién atiende a quién | Administración asigna sus residentes a cada Auxiliar, y el Auxiliar solo ve los suyos. | Asignaciones que cambian por días y por sustituciones; el calendario de visitas de cada persona. |
| El plan de trabajo | No hay: el registro del Auxiliar va por diez áreas fijas. | Un plan con las tareas de cada persona (el plan personal de atención y de apoyos) y la lista para marcarlas en cada visita. |
| Lo hecho en cada visita | El cierre cotidiano del Auxiliar: «Sin cambios», «Registrar cambio» o «No valorable»; la pantalla marca a cada persona como «Cerrado hoy» o pendiente. | Un cierre por visita, con la hora prevista y la real (pregunta 2.1 a CJ). |
| Las incidencias | El cambio prioritario, con su motivo y el aviso directo documentado; Enfermería lo valora. | A quién llega en un SAD sin enfermería (pregunta 2.2 a CJ); la comunicación a la Administración en 24 horas; el caso de «no abre la puerta». |
| Informar a la familia | El Portal Familiar: comunicados que revisa el centro antes de publicarlos, citas y solicitudes. | En el SAD público lo decide la Administración. Algunos pliegos piden además el calendario, las incidencias y las facturas. |
| Asistencia prevista y ausencias | En el Centro de Día: los días esperados, las ausencias programadas, corregir la asistencia y el regreso a casa. | Visitas con hora y duración, y el servicio que no se hizo con su motivo. |
| Acompañar a citas | Las citas externas, con quién acompaña (la familia puede ofrecerse). | Encaja con el acompañamiento en el barrio que la ley incluye ahora en el SAD. |
| Varios centros y servicios | Multicentro y grupos (ADR 0008), dos tipos de unidad (ADR 0020) y módulos opcionales por centro (ADR 0015). | Un tercer tipo de servicio y una persona en dos unidades a la vez ([apartado 8](#8-cómo-encajaría-en-la-arquitectura)). |
| Seguridad | La separación de los datos de cada centro en la propia base de datos y la auditoría de cada centro. | Con la Administración como cliente: el ENS certificado, un perfil de consulta para ella y la exportación o el borrado de los datos al acabar el contrato. |
| Planificar visitas y rutas, fichar, contar horas, facturar, trabajar sin cobertura | No hay. | Fuera de alcance a propósito ([apartado 10](#10-lo-que-choca-con-el-alcance-actual)). |

## 8. Cómo encajaría en la arquitectura

El ADR 0020 (punto 23) ya dejó sitio para un tercer tipo de servicio sin construirlo: el tipo es una lista cerrada, cada comprobación pregunta por el tipo que necesita y una prueba (`TiposDeServicioRecorridoTests`) recorre todos los tipos para que uno nuevo señale cada sitio que no lo contempla. Contado el 2026-12-22 en esta rama:

- **En el código**, el tipo (`CenterServiceType`, hoy Residencia y Centro de Día) aparece en 63 ficheros de código y 21 vistas de `src/`. El vocabulario que cambia con el servicio («la residencia», «el centro de día») está en un solo sitio (`CenterVocabulary`) y sus decisiones son completas: un tipo nuevo sin texto propio falla, no cae en otro por defecto.
- **En la base de datos**, los dos códigos están escritos en cuatro reglas de tablas (`servicios_centro`, `servicios_centro_constancia` y las dos del horario de comunicados) y en seis procedimientos (alta y corrección de centros y unidades). Un tercer tipo pediría un script nuevo y un ADR propio.
- **Lo que el ADR 0020 dejó fuera** y sería trabajo propio del SAD: planificar y anotar las visitas, el domicilio de la persona, el trabajo sin conexión y el paso del historial entre centros distintos.

**Qué sería la «unidad» de un SAD.** En ResidApp, una unidad agrupa a las personas de un mismo servicio, y la ubicación de cada persona baja, si hace falta, hasta la habitación y la plaza, que son opcionales. En un SAD, la unidad natural sería **un equipo por territorio** (un barrio, un municipio o una comarca, como los equipos de proximidad de Barcelona), y la persona estaría en esa unidad sin habitación ni plaza. Eso ya cabe en la tabla de ubicaciones.

**Lo que choca:**

- **Una sola ubicación a la vez.** La base de datos no deja que una persona tenga dos ubicaciones vigentes (un índice único por persona en `intervalos_ubicacion_residente`). Atender a la vez en el SAD y en el centro de día obligaría a cambiar esa regla y a revisar todo lo que lee «la unidad actual» de la persona.
- **El domicilio no es una ubicación del centro.** La dirección, quién vive en la casa y cómo se entra son datos nuevos, de la persona y de terceros, con sus propias condiciones (lectura del DPO, apartado 3).
- **El día frente a la visita.** El cierre del Auxiliar está pensado para el día (la pantalla marca a cada persona como «Cerrado hoy»); en un SAD hay varias visitas al día o unas pocas a la semana, cada una con su hora prevista y su hora real.
- **Varios responsables.** Un SAD municipal y una residencia de la misma empresa serían dos centros en ResidApp, no dos unidades del mismo ([apartado 4](#4-los-dos-modelos-público-y-privado)).

## 9. El historial que acompaña a la persona

La idea de Orlando, sin decidir: que lo anotado de una persona la acompañe cuando pasa del SAD al centro de día y a la residencia, sin repetir el alta, el basal ni los antecedentes.

**¿Es habitual ese recorrido?** Los datos públicos dicen que sí:

- En el registro catalán de la dependencia (320.618 personas de 60 años o más que entraron entre 2015 y 2024), el 23,4 % de quienes tuvieron SAD tuvieron también residencia en algún momento, y el 45,3 % de quienes fueron a un centro de día acabaron en una, que funciona como «a transitional stage before institutionalisation» (Banco Interamericano de Desarrollo, documento de trabajo de octubre de 2026). Ojo: solo cuenta el sistema público de la dependencia, no el SAD social municipal ni el privado, y la web del Banco no ha dejado descargar el documento para cotejarlo [a verificar].
- Un estudio catalán de 2025 encontró que, dos años después de empezar el SAD social, había ingresado en una residencia el 10,2 % de las personas de zonas con atención social y sanitaria integrada y el 12,3 % de las demás (*International Journal of Integrated Care*, 2025).
- Ninguno de los pliegos leídos prevé pasar información al servicio siguiente. Como mucho, un informe final con «l'estat funcional de la persona atesa a la finalització del servei» (Vallès Oriental).

**Lo que ResidApp ya hace dentro de un mismo centro.** Un traslado entre unidades conserva lo que es de la persona (basal firmado, ficha de antecedentes, familiares vinculados), deja constancia de en qué unidad estuvo y entre qué fechas, y los episodios cerrados de la unidad anterior solo se abren con un motivo, durante 1 hora y con auditoría (ADR 0020; [pendientes-centro-de-dia.md](../tareas/alta-prioridad/pendientes-centro-de-dia.md), «Ya funciona sin cambios»).

**Depende de si el responsable es el mismo** ([lectura del DPO](../privacidad/sad-estudio-lectura-dpo.md), apartado 7):

- **El mismo responsable** (una empresa privada con SAD, centro de día y residencia): cabe como un traslado entre unidades de hoy. Con un matiz propio del SAD: **no todo debe viajar**. Lo de la persona (identidad, basal, antecedentes) puede seguir; lo del domicilio y de terceros (dirección, acceso a la casa, quién convive, compras) se queda en la etapa del SAD.
- **Responsables distintos** (por ejemplo, un SAD municipal y una residencia privada): ya no es un traslado, es una **comunicación de datos entre dos responsables**, y cada uno necesita su propia base legal e informar a la persona. ResidApp no puede hacer que el historial pase solo.
  - **Dentro de la red pública catalana** (los servicios sociales públicos o acreditados, que incluyen las residencias y los centros de día concertados o acreditados, y el sistema sanitario público) hay una base en la ley: la Llei 10/2025 (art. 10.3) les permite comunicarse «sin el consentimiento de las personas interesadas» ciertos datos (identificación y contacto, servicios recibidos, lo de la historia social o clínica que repercuta en la salud, la autonomía o la vulnerabilidad, intervenciones y lo «estrictamente necesario») para una atención integrada. No es el historial entero, es una posibilidad y no una obligación, y las conexiones las fijará la nueva agencia (art. 10.8 a 10.10): ResidApp no debería construir un puente propio.
  - **Fuera de ella** (un SAD privado puro o una residencia privada no acreditada), el consentimiento explícito de la persona, que puede retirar y que no puede ser condición para recibir el servicio (la misma ley lo pide para conectar los sistemas privados, art. 10.9), o un **informe** que un profesional prepara y la persona lleva al servicio siguiente. La portabilidad del RGPD (art. 20) cubre poco: no alcanza las anotaciones del personal.
- **La reforma estatal de 2026 no lo resuelve.** La Ley 4/2026 pide coordinación sociosanitaria (art. 11.1.c) y que el Estado «impulsará» la interoperabilidad de los sistemas de información de la dependencia, «respetando en todo caso las competencias autonómicas y la normativa de protección de datos» (disposición adicional vigesimosegunda). Habla de sistemas de las Administraciones, no de que un proveedor privado reciba el historial de otro.
- **A la vez, no solo uno detrás de otro.** Como los servicios se pueden combinar ([apartado 4](#4-los-dos-modelos-público-y-privado)), el caso real puede ser SAD y centro de día **al mismo tiempo**. Hoy ResidApp no lo admite: una persona está en una sola unidad. Sería el primer ADR que habría que escribir si se sigue adelante con el mismo responsable.

## 10. Lo que choca con el alcance actual

Varias cosas que un SAD suele necesitar están hoy **fuera de alcance a propósito** ([alcance.md](alcance.md), «Fuera de alcance»). Cada una es una decisión de Orlando, no algo que el estudio pueda dar por hecho.

| Lo que el SAD suele necesitar | Qué dice hoy el alcance | Comentario |
| --- | --- | --- |
| Planificar las visitas de cada auxiliar, con sus rutas y sustituciones | No está previsto. «Sustituir… el software integral del centro» está fuera (línea 38). | Es la pieza más grande de un programa de gestión del SAD. Sería una herramienta para que la empresa se organice, no una regla de la aplicación, pero roza la «gestión laboral avanzada» (línea 45). |
| Control de presencia del auxiliar en cada domicilio | «Fichaje o gestión laboral avanzada», fuera (línea 45). | Todos los pliegos leídos lo exigen, y tienden a pagar solo las horas fichadas. Para controlar a la plantilla es un tratamiento del empleador; cuando el pliego impone el sistema y su fin, la Administración puede ser responsable de esa verificación. La lectura del DPO (apartado 4) da cinco opciones de menos a más intrusiva, desaconseja el seguimiento continuo y recomienda que ResidApp no haga el fichaje: como mucho, que reciba la hora ya verificada. |
| Contar las horas prestadas frente a las reconocidas y facturarlas al ayuntamiento o a la familia | «Facturación», fuera (línea 45). | La hora es la medida del SAD (RD 1051/2013, art. 8.3). Contar horas no es facturar, pero se le acerca. |
| Trabajar sin cobertura dentro de una casa | «Modo clínico offline», fuera (línea 44). | En una residencia hay wifi; en un domicilio, no siempre. El pliego de Barcelona exige el fichaje y el registro «fora línia, en qualsevol circumstància». La lectura del DPO (apartado 8) da ocho condiciones mínimas si algún día se construye. |
| Avisar al instante a la coordinadora de una incidencia | «Notificaciones push en el piloto», fuera (línea 42). | Los pliegos piden que la incidencia anotada en la casa avise a la coordinadora (Sabadell) y que lo grave llegue a la Administración de inmediato. En ResidApp, el cambio prioritario exige documentar antes el aviso directo, en persona o por teléfono; la aplicación no avisa al móvil. |
| Hablar con la familia por mensajería | «Mensajería libre» (línea 40) y «contenido sanitario por… WhatsApp» (línea 41), fuera. | ResidApp tiene ya el Portal Familiar, que publica comunicados revisados; no es un chat. |
| Usar el móvil del propio auxiliar | Aparcado: dispositivos autorizados, ADR 0016. | Sin un aparato compartido del centro, la única alternativa real al móvil personal es uno de empresa (lectura del DPO, apartado 8). Los pliegos ya lo dan por hecho: Barcelona obliga a la empresa a garantizar un móvil a todas sus auxiliares desde el primer día. |
| Dictar las notas por voz | En el Auxiliar está construido y sin probar todavía con voz real; en Enfermería, aparcado. | En una casa captaría la voz de quien convive: la lectura del DPO no lo da por aprobado para el SAD. |
| Registrar el apoyo en la toma de la medicación | «Administración de medicación (registro de lo dado…)», fuera (línea 45); la ficha informativa de medicación habitual sí está dentro. | El certificado profesional de 2026 espera que la auxiliar registre ese apoyo y sus incidencias ([apartado 6](#6-la-parte-sanitaria)). |
| Anotar lo hecho en cada visita (tareas, comidas, incidencias) | El «parte diario del Centro de Día», fuera hasta que CJ lo especifique (línea 51). | Es lo más parecido que ResidApp ha dejado pendiente: lo que CJ decida para uno serviría de modelo para el otro. |
| Conectarse al programa de gestión de la Administración | El alcance solo excluye las historias clínicas: «Integraciones con historias clínicas externas en la primera versión» (línea 49). | No es una historia clínica, sino el expediente social, pero sería una integración con un tercero: necesita la consulta al DPO y el visto bueno de Orlando. |

Y una regla que ya está escrita en el alcance: «Flujos específicos de SAAD antes de validar el modelo inicial en residencias» (línea 50). Mientras no se valide con residencias reales, el SAD no entra.

## 11. Opciones para ResidApp

Cuatro maneras de que ResidApp ofrezca el SAD, de la más cercana a lo construido a la más lejana. No se excluyen entre sí. El lado comercial de cada una está en el estudio de mercado privado.

| Opción | Qué sería | Quién responde de los datos | Lo que habría que decidir o construir | Lo que choca |
| --- | --- | --- | --- | --- |
| **A. Un centro de día que también atiende en casa** (Ley 39/2006, art. 24.2) | Las personas de una unidad de Centro de Día reciben además atención en su domicilio. | El mismo centro. | Anotar las visitas en casa y el domicilio. Si la persona va al centro y además la atienden en casa, una persona en dos sitios a la vez. | El trabajo sin cobertura; la regla de una sola ubicación. |
| **B. Un SAD privado en el centro de una empresa que ya tiene residencia o centro de día** | Una unidad de tipo SAD dentro de su centro. | La misma empresa. | Un tercer tipo de servicio (ADR y script nuevos), el plan de tareas, el cierre por visita y el domicilio. | La planificación de visitas, el fichaje y las horas, fuera de alcance. |
| **C. Un complemento de un programa de SAD** | ResidApp aporta solo lo asistencial (cambios, avisos, basal, ficha) y el historial; la logística sigue en el programa de la empresa. | La empresa o, en el SAD público, la Administración. | Integrarse con programas de terceros. | Una integración con terceros; en el público, la autorización de la Administración. |
| **D. El SAD público completo** | El programa de la empresa adjudicataria para todo el servicio. | La Administración. | ENS certificado, conexión con el sistema municipal, perfil de consulta para la Administración, fichaje, horas, trabajo sin cobertura e informes. | Casi todo lo que está fuera de alcance. Y donde la Administración impone su programa, ResidApp no puede ser el del SAD (lectura del DPO, apartado 1.1 bis). |

**Propuesta del estudio, si Orlando decide seguir:** empezar por **A o B**, que tienen un solo responsable de los datos y se apoyan en lo construido; dejar **C** para cuando un cliente concreto lo pida, y **D** fuera. En los tres primeros casos, el primer paso no es código:

1. Hablar con alguien que trabaje en un SAD (pregunta 4.1 a CJ).
2. Escribir el ADR que decida si una persona puede estar en dos unidades a la vez, como pide la combinación de servicios que ahora permite la ley (RD 1051/2013, art. 16): el SAD en casa y el centro de día, por ejemplo.
3. Que una persona experta valide la lectura del DPO.

El alcance dejaba el SAD para después de validar las residencias; Orlando decidió el 2026-12-22 no esperar, si CJ está de acuerdo ([apartado 12](#12-preguntas-abiertas)).

## 12. Preguntas abiertas

**Decidido por Orlando el 2026-12-22** (una a una):

1. **Seguir ya, sin esperar a validar las residencias, si CJ está de acuerdo.** Se le pregunta en la 0.1 de su documento, que sigue en el puesto 6 de su lista; con su respuesta se cambia [alcance.md](alcance.md). El estudio recomendaba seguir después de validar las residencias.
2. **Empezar por A o B,** según el primer cliente; **C** solo si la pide un cliente concreto, y **D** fuera. Por eso quedan para cuando se plantee el SAD público las preguntas 2, 7, 8 y 9 de la lectura del DPO: el ENS, el programa que impone la Administración, el fichaje y el trabajo sin conexión como requisitos, y la certificación del ENS.
3. **El ADR de «una persona en dos unidades a la vez», cuando CJ conteste la 1.2.** Si no es habitual tener a la vez el SAD y el centro de día, A y B pueden empezar con cada persona en una sola unidad.
4. **Orlando busca ya a alguien que trabaje en un SAD,** con un guion de preguntas que está fuera del repositorio (`privado-local/estudio-sad/`). Si CJ conoce a alguien (4.1), se suma.
5. **El fichaje en el domicilio se estudia, con su propio ADR y la lectura del DPO:** la llegada y la salida en cada casa, sin seguimiento continuo y cumpliendo las reglas laborales (informar a la plantilla). Se aparta de la propuesta del estudio y de la recomendación del DPO (pregunta 3 de su lectura).
6. **Del domicilio, lo que propone el DPO** (pregunta 4; [apartado 3 de su lectura](../privacidad/sad-estudio-lectura-dpo.md#3-datos-del-domicilio-y-de-terceros)): la dirección, visible solo para quien atiende a la persona y nunca en listas ni correos; unas instrucciones breves para entrar; de quién convive, solo lo imprescindible; ni códigos de acceso ni fotos del interior de la casa; de las llaves, como mucho «llave custodiada: sí o no»; y de las compras, «compra realizada» sin importes, que confirmará CJ.
7. **Entre responsables distintos, el historial no pasa por ResidApp:** se entrega un informe a la persona o a quien la apoye; dentro de la red pública catalana, por la vía que fije la Agencia (pregunta 6 del DPO). Con el mismo responsable pasa como hoy entre unidades.

La pregunta 5 del DPO (la parte sanitaria o solo la social) ya estaba contestada desde el encargo: las dos. La 1 (público, privado o los dos) la contesta la decisión 2: por ahora, solo el privado.

**Para CJ** (documento [sad-ayuda-a-domicilio-cj.html](../pendientes-cj/sad-ayuda-a-domicilio-cj.html)): si está de acuerdo en empezar ya, antes de validar las residencias (0.1); si el recorrido entre SAD, centro de día y residencia es habitual; qué anota y a quién avisa el auxiliar; quién hace las curas, los controles y la revisión de la medicación; si le serviría al auxiliar la ficha de alergias, enfermedades y medicación; el Barthel; y si conoce a alguien que trabaje en un SAD.

**Para un ayuntamiento o una empresa de SAD:** qué programa usan y si lo impone la Administración; cómo fichan; qué se cuenta a la familia y por qué vía; si aceptarían que el programa de la empresa fuera otro; qué se pierde hoy cuando la persona pasa al centro de día o a la residencia. La lectura del DPO trae una lista más completa.

**Para la persona experta en protección de datos:** el apartado «A verificar o decidir» de la lectura del DPO, sobre todo los papeles de la Administración, la empresa y ResidApp en el SAD público, el ENS, el control de presencia y el alcance de la Llei 10/2025.

**Sin comprobar todavía:** si el SAD social y el de dependencia son en Cataluña el mismo servicio; si Cataluña ha pasado el acuerdo de 2022 a una norma propia; si un SAD privado pagado por la familia necesita acreditación cuando la persona tiene grado de dependencia; si la agencia catalana de atención integrada ya funciona; y las cifras del documento del Banco Interamericano de Desarrollo.

## 13. Fuentes

Todas públicas; consultadas el 2026-12-22. Las normas marcadas con † están en `normativa-local/` y se han leído en su texto literal.

### Normas

- † Ley 39/2006, de dependencia, texto consolidado a 2026-11-11: <https://www.boe.es/buscar/act.php?id=BOE-A-2006-21990>
- † Ley 4/2026, de 1 de octubre, que la reforma: <https://www.boe.es/boe/dias/2026/10/03/pdfs/BOE-A-2026-20528.pdf>
- † Real Decreto 1051/2013, texto consolidado a 2026-11-12: <https://www.boe.es/buscar/act.php?id=BOE-A-2013-13811>
- Real Decreto-ley 36/2026, de 10 de noviembre: <https://www.boe.es/boe/dias/2026/11/11/pdfs/BOE-A-2026-23605.pdf>
- † Llei 12/2007, de servicios sociales de Cataluña, texto consolidado del BOE: <https://www.boe.es/buscar/act.php?id=BOE-A-2007-19189>
- † Acuerdo del Consejo Territorial de 2022 sobre acreditación y calidad: <https://www.boe.es/boe/dias/2022/08/11/pdfs/BOE-A-2022-13580.pdf>
- † Llei 10/2025, de la Agencia de Atención Integrada Social y Sanitaria de Cataluña: <https://www.boe.es/boe/dias/2026/02/14/pdfs/BOE-A-2026-3382.pdf>
- Real Decreto 1012/2026, certificado profesional de apoyos y cuidados: <https://www.boe.es/boe/dias/2026/11/24/pdfs/BOE-A-2026-24616.pdf>
- VIII Convenio colectivo marco estatal del sector: <https://www.boe.es/boe/dias/2023/06/09/pdfs/BOE-A-2023-13742.pdf>
- Decret 142/2010, Cartera de serveis socials (ficha del Portal Jurídic): <https://portaljuridic.gencat.cat/ca/document-del-pjur/?documentId=557820>
- Las de protección de datos (RGPD, LOPDGDD, Real Decreto 311/2022 del ENS, Llei 32/2010 de la APDCAT): ver la [lectura del DPO](../privacidad/sad-estudio-lectura-dpo.md).

### Documentos de las Administraciones

- Generalitat, formulario del PIA: <https://dretssocials.gencat.cat/web/.content/03ambits_tematics/10dependencia/recursos_professionals/elaboracio_pia/documents/protocol_gestio_pia/PIA_2025_v19.pdf>
- Generalitat, trámite de comunicación previa de un servicio social sin establecimiento: <https://web.gencat.cat/ca/seu-electronica/tramitacio/20499-comunicacio-previa-de-serveis-socials-que-no-es-prestin-en-un-es/mod/2>
- Generalitat, acuerdo de Gobierno del 21-2-2023 sobre la atención integrada social y sanitaria: <https://documents.dadesobertes.gencat.cat/acordsgovern/docs/SIG23DSO0094.pdf>
- Diputació de Barcelona, guía para elaborar los pliegos del SAD (2020): <https://xarxalocalsad.diba.cat/sites/xarxalocalsad.diba.cat/files/guia_per_elaborar_els_plecs_per_a_la_contractacio_del_sad_0.pdf>
- Consell Comarcal del Vallès Oriental, reglamento del SAD (BOP de Barcelona, 18-9-2024): <https://bop.diba.cat/anuncio/ver-pdf/3674876>

### Pliegos de contratos públicos

- Ayuntamiento de Barcelona, 2026 (pliego técnico): <https://contractaciopublica.cat/portal-api/descarrega-document/302224776/122D100E148C71649726B614A9CF479E>
- Ayuntamiento de Lleida, 2026 (pliego técnico): <https://contractaciopublica.cat/portal-api/descarrega-document/302498958/FA9C6B9F3B2C3A571C4D0440A23B4D17>
- Ayuntamiento de Sabadell, 2025 (pliego técnico): <https://contractaciopublica.cat/portal-api/descarrega-document/301633141/BFBADE525D039CC1340D33357BCC7A0C>
- Consell Comarcal del Vallès Oriental, 2026 (pliego técnico): <https://contractaciopublica.cat/portal-api/descarrega-document/302618431/280FCC813BC6BFA34FB290CF2B1C9BF2>
- Comunidad de Madrid, 2025 (ficha del contrato; el pliego es un documento escaneado): <https://contratos-publicos.comunidad.madrid/contrato-publico/0612025-servicio-ayuda-domicilio-dirigido-personas-situacion-dependencia-comunidad>

### Estudios

- Ivàlua, evaluación de la implantación del SAD en Cataluña (2022), en la copia publicada por el Ayuntamiento de Arenys de Mar: <https://arenysdemar.cat/ARXIUS/2026/Accio_Social/SAD/20260605_Annex_9_INFORME_IVALUA.pdf>
- Sociedad Española de Geriatría y Gerontología, autoevaluación para la acreditación de calidad del SAD (2010): <https://www.segg.es/media/descargas/ACREDITASEGG_5AutoevaluacionAyudaDomicilio.pdf>
- Morbilidad y uso de recursos de las personas en el programa ATDOM, *Atención Primaria* 57 (2025) 103276: <https://doi.org/10.1016/j.aprim.2025.103276>
- Impacto de la integración social y sanitaria en el SAD en Cataluña, *International Journal of Integrated Care* (2025): <https://pmc.ncbi.nlm.nih.gov/articles/PMC12083072/>
- Banco Interamericano de Desarrollo, «Long-Term Care Benefits and Functional Deterioration in Older Adults: Evidence from the Catalan/Spanish SAAD Registry (2015-2024)», documento de trabajo IDB-WP-01862 (octubre de 2026), sin cotejar: <https://publications.iadb.org/publications/english/document/Long-Term-Care-Benefits-and-Functional-Deterioration-in-Older-Adults-Evidence-from-the-CatalanSpanish-SAAD-Registry-2015-2024.pdf>
