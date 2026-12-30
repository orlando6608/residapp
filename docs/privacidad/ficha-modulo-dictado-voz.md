# Ficha de privacidad del módulo «Dictado por voz» — versión 2

**Estado:** borrador de la versión 2 (2026-12-30), a partir de la ficha 1 (2026-11-16) y de la lectura de `dpo-residapp` del ADR 0025. **La valida una persona** (DPO real o abogado) **antes de activar el módulo en un centro con datos reales.** La versión que guarda `modulos_centro.version_ficha` al activarlo es la de `PrivacySheetVersion`, en `src/ResidApp.Domain/Modules/CenterModules.cs`. Si la ficha cambia de forma sustancial, se sube la versión y el centro vuelve a aceptarla.

## Qué cambia en la versión 2

- **La versión 1 cubría un solo uso:** que el Auxiliar dicte un cambio. **La 2 añade otro:** que el Auxiliar y Enfermería pregunten hablando cómo se usa ResidApp (ADR 0025, paso 1).
- **Un centro que aceptó la 1 conserva el dictado, sin la ayuda hablada, hasta que se registre una nueva activación o renovación.** El servidor lo comprueba en cada pregunta (`CenterModuleRules.AllowsSpokenHelp`).
- **Toda activación o renovación queda con la ficha 2 y enciende las dos cosas,** para Auxiliar y Enfermería a la vez: hoy no se pueden activar por separado ni por perfil. Antes de registrarla, el centro tiene que haber aceptado esta versión.
- **No cubre las consultas de datos habladas,** que son otro paso del ADR 0025: antes de construirlas se revisa esta ficha.

## Qué hace el módulo

**Ayuda hablada.** El Auxiliar o Enfermería toca el micrófono y pregunta cómo se hace algo en ResidApp. El servidor envía el audio a Mistral, que lo pasa a texto. Con ese texto, ResidApp busca en su Guía con reglas propias, sin IA, y enseña y lee en voz alta las fichas. No registra nada, no avisa a nadie y no consulta datos de residentes.

**Dictado.** El Auxiliar dicta de viva voz un cambio de un residente asignado. El servidor envía el audio a Mistral, que lo transcribe y devuelve una **sugerencia** de áreas y opciones; la persona la revisa antes de confirmar nada (ADR 0009 y 0011). Una temperatura fuera de 34,0 a 42,0 °C no se anota: se enseña en un aviso.

## Qué datos trata y qué conserva ResidApp

**En la ayuda hablada:**

- Trata la voz de quien pregunta y lo que diga. La duda puede incluir datos de salud de un residente (categoría especial, art. 9 RGPD), además de su nombre. Se pide no decir nombres de personas, pero el audio puede llevar uno, o la voz de alguien cercano: **ya habrá salido hacia Mistral antes de que nada pueda filtrarlo.** Lo reducen parar a los 15 segundos y borrar lo grabado, poder descartarlo (las dos cosas las hace la pantalla; el servidor no mide la duración) y la retención cero. El servidor solo rechaza los audios de más de 512 KB, que pueden durar más de 15 segundos.
- **No se guarda ni el audio ni el texto,** ni quedan en los registros técnicos. No hay una línea de auditoría por pregunta, para no vigilar el trabajo de cada persona. Por eso, si hubiera una fuga, no se sabría qué cuentas enviaron audio.
- Queda una línea técnica por envío (hora, tamaño, duración y resultado), sin cuenta, centro ni contenido. Tampoco se guardan recuentos de uso: el límite por cuenta y el tope diario por centro viven en la memoria del servidor y se borran al reiniciar.
- No se identifica a nadie por su voz ni se deducen emociones.
- La respuesta la lee la voz del aparato o del navegador, que puede no ser local. En este uso solo lee textos de la Guía y avisos fijos, sin datos de residentes.
- Hablar es voluntario: escribir la misma duda está siempre, sin IA y sin salir de ResidApp.
- **La voz a texto puede fallar, y entonces el aviso de urgencia puede no salir.** ResidApp no avisa a nadie: el protocolo del centro no cambia. La dirección médica o de enfermería valida las frases antes de usarlas con residentes.

**En el dictado:**

- Trata el audio y su transcripción, que pueden incluir datos de salud del residente, solo mientras dura la petición.
- **ResidApp no guarda ni el audio ni la transcripción.** Por eso, al apagar el módulo no queda nada propio en solo lectura: para este módulo, «solo lectura» equivale a «no disponible» (el botón desaparece y el servidor responde 404 sin llamar a Mistral). El catálogo lo marca con `HasOwnData = false`.
- No hay contadores de uso por persona.

## Quién interviene
- **Mistral** es el único proveedor autorizado (ADR 0011), subencargado condicional del anexo de subencargados.
- Cada uso tiene su clave global, que es su interruptor maestro, aunque la fila del centro diga ACTIVO: `IA__Mistral__ApiKey` para el dictado e `IA__Ayuda__ApiKey` para la ayuda hablada. Quitar una no apaga la otra. La ayuda hablada usa siempre la dirección europea de Mistral, sin ajuste que la cambie, y solo el modelo que pasa la voz a texto.
- **Modelos fijos:** `voxtral-mini-2602` (transcripción) y `mistral-small-2603` (salida estructurada), comprobados el 2026-12-23 en la lista de modelos de la dirección europea de Mistral; la transcripción, además, con una voz sintética. No se usan alias que cambian de modelo sin aviso (como `-latest`) ni modelos «Labs» o «Public Preview», a los que Mistral no aplica la desactivación del entrenamiento ni la retención cero: la aplicación solo arranca con los de una lista cerrada (`IaOptions`). Sin datos reales, fijarlos no cambia el riesgo; antes de datos reales se valida el modelo de producción y se vuelve a medir la precisión con las muestras de `tools/PruebaDictado` (art. 35.11 RGPD). `voxtral-mini-2602` está en desuso: Mistral lo retira entre febrero y abril de 2027 (`docs/prompts-ia/avisos-abiertos.md`). Lectura: `dictado-modelos-fijos-lectura-dpo.md`.
- La página «Pregunta a ResidApp» de Documentos de CJ (ADR 0022) no usa esta clave ni este módulo: tiene su propia clave (`IA__Pregunta__ApiKey`), su propio espacio de trabajo en Mistral y su propio cliente. Ningún dato pasa de uno a otro.

## Cómo se enciende y se apaga
- **Enciende y apaga solo Plataforma**, a petición de la persona autorizada del centro y en el plazo que fije el anexo del contrato. El centro no apaga por sí solo y no hay apagado de emergencia global dentro de la aplicación (decisión de Orlando, 2026-11-16).
- Cada cambio guarda cuándo llegó la petición, por qué canal y con una referencia que asigna ResidApp (módulo y número del cambio; nadie la teclea, así que no puede llevar nombres), la referencia y versión del anexo, la vigencia (obligatoria: el contrato fija la duración del tratamiento), esta versión de la ficha y los códigos de las condiciones comprobadas.
- **Al vencer la vigencia, el módulo deja de funcionar solo**, sin tarea programada.
- Existe un historial de activaciones, con la cuenta y el perfil de la persona operadora (dato seudonimizado del operador de Plataforma). El plazo de conservación está **sin decidir** (`antes-de-datos-reales.md`).

## Cómo se corta para todos los centros
Quitar de la Web App los ajustes `IA__Mistral__ApiKey` (el dictado) e `IA__Ayuda__ApiKey` (la ayuda hablada), o solo el del uso que haya que cortar. Lo hace Plataforma. Procedimiento escrito (borrador, 2026-11-17): `procedimiento-corte-global-dictado.md`. Lo hace Orlando en menos de 4 horas en horario laborable; **falta un suplente** con permiso mínimo en Azure.

## Qué queda en Mistral al apagar
Con **retención cero por escrito**, nada. Sin ella, no se borra nada hasta que acabe el contrato con Mistral (anexo, cláusula 4.1.i).

## Condiciones que deben cumplirse antes de activarlo en un centro real
Son los códigos que guarda la activación (`condiciones_codigos`). **Hoy ninguna está cumplida.**

| Código | Condición |
|---|---|
| `ANEXO_FIRMADO` | El anexo de módulos del contrato, firmado, vale como instrucción documentada del centro (RGPD art. 28.3.a), con el plazo de apagado fijado y conciliado con la baja comercial. Lo valida el DPO real o un abogado. |
| `RETENCION_CERO_MISTRAL` | Retención cero por escrito de Mistral, con confirmación de que su acuerdo cubre datos de salud, región UE, entrenamiento desactivado y modelos no preliminares (anexo 4.1.c y 4.1.j). Mistral la concedió por escrito para toda la organización el 2026-12-24 (ADR 0022); falta lo de los datos de salud y la región, así que sigue sin cumplirse. |
| `EIPD_CENTRO` | La evaluación de impacto del centro cubre el dictado y la ayuda hablada. |
| `INFORMACION_PERSONAL_Y_RESIDENTES` | El personal y los residentes (o sus representantes) están informados (anexo 4.1.j). |

Además, antes de un centro real (no son casillas de esta ficha): contrato de encargado y anexo de subencargados con una parte contratante por el lado de ResidApp, política de privacidad corregida (incremento 6), salida completa de datos al fin del contrato (art. 28.3.g), suplente de Plataforma, aviso escrito al centro en cada alta, baja y vencimiento próximo, y el procedimiento de cuentas de personal para el operador que se va.
