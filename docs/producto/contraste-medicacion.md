# Módulo de medicación: contraste con una propuesta externa

**Estado:** análisis (2026-12-14). No decide nada. La administración y la prescripción de medicación siguen **fuera de alcance** (`alcance.md`, líneas 39 y 45) mientras CJ no lo reabra; la propuesta a CJ y su análisis siguen siendo [modulo-medicacion-analisis.md](modulo-medicacion-analisis.md) y `docs/pendientes-cj/medicacion-modulo-propuesta-cj.html`.

**Origen.** Orlando encargó a ChatGPT, el 12 de diciembre de 2026, «Gestión y administración de medicación» en dos versiones: una para Orlando y CJ (PDF) y otra igual con un anexo técnico para Claude Code. Se guardan fuera del repositorio. Partía del mismo código que hoy (`4c277db`) y de nuestro análisis del 4 de diciembre con la respuesta de CJ.

**Para quién.** Orlando, y CJ si quiere ver qué se aprovecharía de la propuesta. Las palabras técnicas se explican la primera vez.

## 1. Lo comprobado

Todo lo que la propuesta dice del código es cierto:

- La ficha de antecedentes distingue tres situaciones: hay medicamentos anotados, «No toma medicación habitual» y «No se sabe o no consta» (`database/scripts/0097_ficha_antecedentes_medicacion.sql:12`). Es informativa: no registra lo que se da.
- Una indicación médica pasa por «pendiente de lectura», «leída», «realizada» y «no realizada» (`src/ResidApp.Domain/Medicina/MedicalIndication.cs:11-14`). Es una orden puntual, no un tratamiento que se repite.
- No hay ninguna tabla ni pantalla de administración de medicación.
- CJ contestó 1 de las 11 preguntas del documento (la 3.1): la idea inicial era la medicación de base, transcribir la receta para que Enfermería deje constancia de lo dado y lo no dado; le parece bien CIMA (el catálogo oficial de medicamentos de la AEMPS); no quiere comparar alternativas; y pide un aviso de dosis elevada o de error al transcribir (su ejemplo: un 10 que se convierte en 100).

## 2. Lo que aporta y conviene conservar

1. **La pregunta que lo decide todo: ¿qué hoja es la oficial?** Si el centro ya tiene otro programa donde se prescribe y se anota lo administrado, ResidApp no debe ser una segunda hoja editable que diverja. Si ResidApp lleva la hoja oficial, hay que definir responsables, firma, conservación y contingencia antes de un piloto. Nuestro análisis no lo planteaba con esta claridad.
2. **Separar dos cosas que la respuesta de CJ mezcla.** Comprobar que lo transcrito coincide con la receta (detectar que alguien escribió 100 donde ponía 10) es una comprobación documental: comparar dos textos, mostrar un resumen destacado antes de validar y, si el centro quiere, pedir una segunda lectura independiente. Decidir si una dosis es demasiado alta para un residente es otra cosa: apoyo a una decisión terapéutica, que nuestra lectura de privacidad y regulación sitúa como producto sanitario (regla 11 del reglamento europeo de productos sanitarios). **La primera parte responde a la preocupación de CJ sin entrar en la segunda.** Es la aportación más útil del documento.
3. **«Pendiente fuera de plazo» no es «no administrada».** Una toma sin registrar a las 10:00 es información que falta, no una omisión confirmada; solo una persona puede decir qué pasó. Es la misma idea que nuestra regla de los fallos de lectura.
4. **Tres horas distintas:** la prevista, la que la persona declara y la de registro en el sistema (por ejemplo, tras una caída de la red). Nunca se sustituye una por otra.
5. **Quince preguntas para CJ y Enfermería (D01 a D15):** si se transcribe, se prescribe o se integra otro programa; qué hoja es oficial; quién transcribe, valida y administra; qué pasa si cambia la pauta durante la ronda; el «si precisa»; quién asume una toma sin registro al cambiar de turno; la conciliación al volver del hospital; la contingencia sin red; el Centro de Día. Son buen material para el **documento de preguntas cerradas** que Orlando decidió hacer después de la propuesta abierta.
6. **Sobre CIMA:** la propuesta no encontró en su documentación un campo de dosis máxima por residente y desaconseja deducirlo de texto libre con IA. Coincide con nuestra duda abierta («sin comprobar si CIMA da la dosis máxima como campo»).

## 3. Lo que sobra o es prematuro

- **Diseña el módulo entero antes de que CJ haya contestado:** once tablas, catorce casos de uso, diez invariantes y veintiocho pruebas. Con 1 de 11 respuestas, ese diseño anclaría decisiones que son de CJ y de los centros. Sirve como referencia cuando toque, no como plan.
- **Su prioridad es incoherente con las otras propuestas.** Este documento (12 de diciembre) pone el diseño de la medicación en prioridad «muy alta», por delante de la voz; el plan del 13 de diciembre la deja para después de la demostración. Lo segundo es lo coherente: sin respuestas de CJ no hay nada que construir.
- **Presupone que ResidApp llevará la hoja de administración.** Para un centro que ya tiene un programa de farmacia, lo útil puede ser solo integrarse o recibir un resumen de pendientes; la propuesta lo reconoce al final, pero diseña como si no.
- El anexo técnico pide a Claude Code un informe de seis apartados con un registro de D01 a D15; hoy ese registro estaría casi vacío.

## 4. Propuesta

1. **No construir nada** ni ampliar el análisis técnico hasta que CJ conteste la propuesta abierta o Orlando decida pasar ya a las preguntas cerradas.
2. Cuando toque el documento de preguntas cerradas, partir de D01 a D15 y ponerlas en el formato de `docs/pendientes-cj/`, una pregunta por decisión y en lenguaje de planta.
3. Llevar a CJ, en ese documento, la distinción del apartado 2.2: «¿te basta con que la aplicación te enseñe lo transcrito junto a la receta y pida una segunda lectura, o necesitas que avise de dosis altas?». Lo segundo se queda fuera mientras no haya una calificación regulatoria escrita.
4. Anotar en `modulo-medicacion-analisis.md`, cuando se retome, la pregunta de la hoja oficial y las tres horas.

## 5. Decisión pendiente (de Orlando)

~~Si se prepara ya el documento de preguntas cerradas para CJ con D01 a D15 o se sigue esperando a que conteste las otras 10 preguntas de la propuesta abierta.~~ **Decidido el 2026-12-14:** una primera ronda corta, `docs/pendientes-cj/medicacion-primera-ronda-cj.html` (7 preguntas: D01, D02, D03, D04, la pauta sin validar, el apartado 2.2 y D14). La propuesta abierta se mantiene como contexto. El resto de D01 a D15 y de los temas de su apartado 6, en una segunda ronda según lo que conteste.
