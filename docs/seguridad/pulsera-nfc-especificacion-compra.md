# Pulsera NFC con PIN: especificación de compra

**BORRADOR para Orlando (quien compra).** Está pensado para poder enseñarse a un proveedor o distribuidor, pero **no se manda tal cual**: los puntos marcados «a verificar» son hipótesis que hay que confirmar con el fabricante antes de pedir. Base: `docs/privacidad/pulsera-nfc-pin-lectura-dpo.md` (apartado 2.9 y 2.5) y la nota de aplicación de NXP **AN12196** («NTAG 424 DNA features and hints»). Los precios **no se han consultado**: se piden ofertas.

## 1. Qué se compra y en qué orden

1. **Primero, un lote de prueba de 5 a 10 pulseras**, para probar con las tablets reales del piloto. **No se compra el lote real todavía.**
2. Después, el lote real: **número de personal con pulsera + 15 % de reserva**, numerado.
3. Aparte, **un lector USB de NFC** compatible con el chip, y **al menos una tablet Android con NFC y Chrome** para probar. Muchas tablets baratas no traen NFC y el iPad queda fuera (ADR 0009).

**Antes de comprar nada** deben estar decididos: B corregida y solo Auxiliar (hecho el 2026-11-20), la lista blanca de acciones (CJ) y quién va a operar el lector y la herramienta de personalización (hoy, una sola persona).

## 2. Requisitos del producto

| Requisito | Por qué |
|---|---|
| Chip **NXP NTAG 424 DNA** original, con **certificado de autenticidad**. No sirven NTAG 213/215/216 ni MIFARE Classic | Solo el 424 DNA firma un mensaje distinto en cada lectura. Hay chips falsificados (suposición) |
| Entrega **sin datos escritos por el proveedor**: sin dirección web suya ni servicio de validación propio, con claves de transporte o por defecto | Que el proveedor no conozca las claves finales y no meta a un tercero en la lectura |
| **Random ID activado por nosotros** al personalizar (es irreversible: no debe venir activado por el proveedor con claves ajenas) | Evita que un tercero siga a la persona con el número de serie fijo |
| **Número de serie solo cifrado** dentro del mensaje, **sin dato del centro** en la dirección (ruta genérica) | Un tercero que lea el mensaje no debe saber de qué centro es |
| **Escritura del mensaje protegida por clave** (a verificar los derechos por defecto) | Que otro móvil no pueda reescribirlo |
| **Sin límite de lecturas** configurado en el chip | AN12196 lo avisa como riesgo de denegación de servicio |
| Pulsera de **silicona**, resistente al gel hidroalcohólico y al lavado, con cierre que se **cambie sin herramientas** (o precintado de un solo uso: ver la consulta laboral) | Uso diario en planta. No es de privacidad |
| **Sin nombre, foto, número de empleado ni código** que coincida con algo del sistema. Si lleva número visible, es de lote y no coincide con el del chip | Que el proveedor no reciba ni imprima datos personales |
| Declaración del fabricante sobre materiales (silicona en contacto con la piel) | Seguridad del producto |
| **Lote numerado** y trazable por caja | Custodia y existencias |

**El PIN no va en la pulsera:** el chip no lo guarda. El PIN solo lo conoce la persona y lo comprueba ResidApp.

## 3. Lo que NO se pide ni se envía al proveedor

- **Ningún dato personal**: ni nombres, ni listas de personal, ni asignaciones. Así el proveedor es un **proveedor de bienes** y no un encargado del tratamiento (art. 28 del RGPD). Si grabara nombres, sería encargado: el centro tendría que autorizarlo por escrito y habría que trasladarle las mismas obligaciones. **Se evita no enviándole nada.**
- **Ninguna clave final.** La mejor opción es que el proveedor programe con **claves de transporte** y que ResidApp las **cambie al recibir**, con un lector USB; así, si el proveedor las filtra, ya no valen. Si ofrece «claves a medida», hay que ver cómo se entregan (ver apartado 5).
- **Ninguna clave de producción mezclada con las de pruebas.** Claves distintas por **lote, centro y entorno**; nada se reutiliza entre clientes.

## 4. Lo que hay que tener para personalizar las pulseras

**Web NFC no puede cambiar las claves de un NTAG 424 DNA** (solo lee datos NDEF; el cambio de clave va por comandos de bajo nivel). Por eso hace falta, **fuera de la aplicación web**:

- Un **PC con lector USB de NFC** y un programa propio (por ejemplo, un script en `tools\`) que: cambie las claves, active **Random ID**, configure el mensaje con firma, proteja la escritura y compruebe una lectura.
- Un sitio y una persona responsables: el equipo y quien lo usa **forman parte de la cadena de custodia** de las claves.

## 5. Preguntas para el fabricante o el distribuidor (a verificar antes de pedir)

1. ¿Entregáis el NTAG 424 DNA **sin Random ID activado** y con claves de transporte, para activarlo nosotros?
2. ¿Qué **derechos de acceso** trae por defecto el fichero del mensaje (lectura y escritura sin clave)?
3. ¿Ofrecéis **claves a medida**? Si es así: ¿cómo las generáis, cómo nos las entregáis (canal cifrado), cuánto tiempo las retenéis y certificáis su **destrucción**?
4. ¿Podéis **no escribir nada** ni usar vuestro servicio de validación, y entregarlas **numeradas por lote**?
5. ¿Certificado de **autenticidad** del chip y declaración de **materiales** de la pulsera?
6. ¿Plazo, mínimo de pedido, **lote de prueba de 5 a 10 unidades**, y precio por unidad en cada tramo? (Precio: **a pedir**; no hay cifra consultada.)
7. ¿Qué **lector USB** recomendáis para cambiar claves y activar Random ID, y qué herramienta oficial de NXP existe?
8. ¿Cómo responde la pulsera con **guantes, humedad y puesta en la muñeca** a la distancia de lectura de una tablet?

## 6. Cláusulas del contrato de suministro (no son las del art. 28 si no hay datos personales)

- Confidencialidad de las claves y **destrucción comprobable** de las de transporte tras el trabajo.
- Claves distintas por lote y por centro; **nunca reutilizadas** entre clientes.
- Entrega de claves por **canal cifrado**.
- **No subcontratar** la programación sin permiso.
- **Aviso inmediato** de cualquier incidente que afecte a las claves.
- Certificado de autenticidad del chip y especificación completa del lote.

## 7. Recepción y custodia del lote (lista de comprobación)

1. Contar las cajas y comprobar la **numeración del lote** con el albarán; anotar quién recibe.
2. Probar **una pulsera por caja** con el lector: que se lee, que el chip es el esperado, que **no viene con Random ID activado** (si el proveedor no lo activó) y que las claves son las de transporte.
3. **Personalizar** las pulseras (cambiar claves, activar Random ID, configurar el mensaje, proteger la escritura) y **probar una lectura** de cada una.
4. Guardar el lote **bajo llave**, con registro de quién retira cada pulsera y a quién se entrega, y con cuenta de existencias (asignadas, sin asignar, retiradas).
5. **Las claves** de cada lote se guardan **fuera del repositorio y de la base de datos** (Key Vault en producción; valores de prueba en desarrollo) con una versión (`kid`).

## 8. Cantidades y reposición

- **Lote real = personal con pulsera + 15 % de reserva.** Rotar las claves de las pulseras **equivale a cambiarlas** (el cambio de clave exige la herramienta de personalización), así que la reserva sirve también para una rotación de emergencia ante sospecha. No hay rotación periódica por calendario.
- Si se pierde una caja sin asignar, **las pulseras no sirven** mientras no se den de alta (el alta exige a Administración y a la persona), pero hay que registrar la pérdida.

## 9. Pruebas del lote de prueba (con las tablets reales)

Antes de comprar el lote real, comprobar con 5 a 10 pulseras:

- Lectura con la pulsera **puesta**, con **guantes**, con **humedad** y con la tablet en su funda.
- Que la tablet **tiene NFC activado**, es **Android con Chrome** y la página lee la etiqueta con Web NFC en primer plano.
- La pulsera **con Random ID activado** (es lo que se usará).
- Qué ocurre si **otro móvil** abre el mensaje: la dirección debe abrir una página inocua que no comprueba ni registra nada.
- **Intentos de reescritura** desde otro móvil: no debe poder.
- Si la tablet o el móvil de un tercero ve el mensaje, que no revele el centro ni la persona.
- Si la prueba incluye un **móvil de la residencia** registrado como compartido (ver el apartado 1 de la guía de implementación), repetir en él la lectura con funda y con la pulsera puesta.

### Pegatina de la cama (pieza 1 del ADR 0009; sin lectura del DPO todavía)

Notas recogidas el 2026-12-02 de una revisión de propuestas externas, para cuando se reactive el bloque NFC. Son ideas, salvo lo marcado como decisión de Orlando:

- **La pegatina identifica la cama (la plaza), no al residente.** Un traslado entre habitaciones no obligaría a cambiarla; la aplicación resuelve quién ocupa la cama en ese momento. Confirmarlo con el modelo de plazas antes de diseñar.
- **Decisión de Orlando (2026-12-02): la lectura de la pegatina se contrasta con el registro de ubicación y la auxiliar confirma, en las dos direcciones.** Cama y residente se unen por el registro de ubicación, y ese registro puede estar desfasado (por ejemplo, un traslado reciente aún sin anotar).
  - **Primero la pegatina:** la aplicación muestra, en pantalla, el residente que figura en esa cama (nombre y foto) y pide confirmar que es él antes de abrir su ficha.
  - **Primero el residente:** si la auxiliar ya ha abierto a un residente y lee una pegatina, la aplicación comprueba que ese residente figura en esa cama. **Decidido por Orlando (2026-12-02): si coinciden, solo una marca «✔ Cama 104-A», sin pedir otro toque** (el cruce de dos fuentes ya es la comprobación); **solo avisa y pide confirmar si no coinciden** o la cama figura vacía.
  - **Si no coinciden — decidido por Orlando (2026-12-02):** la auxiliar **no cambia el registro** y **solo elige**: seguir con el residente abierto, ir al de la cama o cancelar. **El aviso a Administración es automático**: no depende de que ella decida avisar. Administración lo corrige por el traslado de siempre (puede apoyarse en la «Ubicación pendiente» del inicio de Administración; a comprobar).
  - **Qué se guarda — decidido por Orlando (2026-12-02):** solo la **discrepancia**. **No se guarda quién leyó qué cama ni cuándo** (sería un rastro de ubicación del personal, el mismo problema que el DPO vio en la pulsera), y el aviso **no lleva la identidad de la auxiliar**. Falta la consulta a `dpo-residapp` antes de definir el dato exacto (qué lleva el aviso, cuánto se conserva y quién lo ve).
  - **Avisos repetidos — decidido por Orlando (2026-12-02):** los avisos de una misma cama se **agrupan en uno solo** hasta que Administración lo resuelva, en vez de generar uno por lectura. Sin la identidad de la auxiliar, el aviso no puede decir quién lo originó, y eso es coherente con la decisión anterior. A definir al diseñar, con el DPO: si el aviso lleva un contador de lecturas (sin personas ni horas por lectura) y qué pasa si, ya resuelto, vuelve a aparecer.
  - **Por afinar (propuestas de Claude, sin decidir):**
    - Si no se puede leer quién ocupa la cama, decirlo («No se ha podido cargar…»); nunca tratarla como vacía (regla de fallos de lectura de `CLAUDE.md`). «Cama sin residente» es un estado distinto y válido.
    - El nombre se confirma en pantalla; con voz, no se lee en alto sin la prueba del auricular ni se envía a Mistral (ADR 0009).
- **Pantalla de Administración «Mapa de camas y etiquetas»:** pestañas por planta, tarjetas por habitación con sus camas, «Vincular etiqueta» pensado para recorrer las habitaciones con una tablet y un **indicador de «leída al menos una vez»** tras pegarla. Más un comprobador suelto (acercar cualquier etiqueta y ver si es una cama, está libre, o es de otra cosa). Cuidado: no debe mostrar el identificador fijo del chip (con NTAG 424 DNA y Random ID cambia en cada lectura).
- **Metal.** Si el cabecero es metálico, la lectura puede fallar o acortarse. Probar el lote **en la cama real** y, si hace falta, usar etiquetas para metal. [A verificar con el proveedor.]
- **Lo que no se adopta:** identificar etiquetas por su número de serie (una pegatina ordinaria se clona, y con Random ID ese número cambia), ni mostrar la edad del residente en esa pantalla.

## 10. Alternativa anotada, no elegida

Una **llave de seguridad FIDO2 con NFC y PIN propio** evitaría que ResidApp custodie el PIN y las claves del chip, resiste a webs falsas y reutiliza las passkeys ya hechas. Se **descartó** el 2026-11-20 por coste (decenas de euros por unidad frente a un euro o dos), formato (llavero o tarjeta, no pulsera) y porque no está comprobada con las tablets. Queda como opción futura si el coste de custodiar el PIN y las claves resulta alto.

## 11. Lo que no se ha podido confirmar (y quién lo confirma)

- Comportamiento exacto de Web NFC con Random ID y con la dirección abierta fuera de la página: **prueba con aparatos reales** (apartado 9).
- Derechos de acceso por defecto, qué entregan los proveedores y los servicios de «claves a medida»: **el fabricante o el distribuidor** (apartado 5).
- Precio por unidad y del lector USB: **ofertas** (no consultadas).
- Si el centro piloto tiene tablets con NFC: **el centro**.
