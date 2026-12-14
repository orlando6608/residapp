# Operación, detección de caídas y recuperación: contraste con dos propuestas externas

**Estado:** análisis (2026-12-14). No decide ni construye nada. Las decisiones que pide están al final y son de Orlando.

**Origen.** Orlando encargó a ChatGPT, el 12 y 13 de diciembre de 2026, varias propuestas sobre ResidApp. Dos tratan este tema: «Mantenibilidad y preparación para producción» y «Encargo para Claude Code» (sus entregas E3 y E4). No están en el repositorio: contienen datos de organización interna y se guardan fuera. Este documento recoge solo su parte técnica, contrastada con el código de `main` (commit `34c3181`, el mismo código que revisó ChatGPT, `4c277db`, más actualizaciones de dependencias).

**Para quién.** Orlando y cualquier sesión que retome la operación técnica. Las palabras técnicas se explican la primera vez que salen.

## 1. Qué proponen, en pocas líneas

1. **Enterarse de una caída aunque la web esté caída.** Una comprobación desde fuera (una «sonda»: un servicio que abre una dirección cada minuto y avisa si no responde) y un aviso que no dependa de la propia aplicación ni de su base de datos.
2. **Distinguir tres cosas:** la web no responde; la web responde pero la base de datos falla o va lenta; la página abre bien (código HTTP 200, «todo correcto» para el navegador) pero una lectura ha fallado y la lista está incompleta.
3. **Vigilar las tareas en segundo plano** (las que envían correos o limpian datos sin que nadie pulse nada): saber si están apagadas a propósito, sin trabajo, atascadas o fallando.
4. **Ensayar una recuperación** con dos centros ficticios, sabiendo que la base es compartida: volver toda la base a una hora anterior por un problema de un centro borraría el trabajo correcto de los demás.
5. **Que otra persona pueda atender una incidencia** sin depender de Orlando: procedimiento escrito, suplente y una ficha en papel para el centro.
6. **No construir una aplicación de vigilancia propia** ni microservicios: usar Azure Monitor y mantener el monolito .NET.

## 2. Qué es cierto en el código y qué no

| Afirmación de las propuestas | Comprobado en `main` | Evidencia |
|---|---|---|
| Ya hay un registro técnico de fallos, con filtro de datos personales | **Cierto.** Registra accesos denegados y fallos inesperados; excluye conflictos, datos no válidos, mensajes, parámetros, cuenta y residente | `src/ResidApp.Web/Program.cs:513-523`, `src/ResidApp.Infrastructure/Registro/TechnicalFailureLog.cs`, `tests/IntegrationTests/RegistroFallosTecnicosTests.cs` |
| No hay ruta de salud (`/healthz`) | **Cierto.** No existe ninguna comprobación de salud | Búsqueda de `AddHealthChecks`, `MapHealthChecks` y `healthz` sin resultados; prevista en el incremento 1 del ADR 0014 y en la fase 1 de «Operación técnica» |
| No hay «latido» de las tareas (última vuelta y última vuelta correcta) | **Cierto.** Hay **8** tareas y ninguna deja rastro de su última vuelta | `Program.cs:263-378`; las tareas están en `src/ResidApp.Web/Correo/*Worker.cs` |
| «Si la única alarma está dentro de ResidApp, nadie la verá durante una caída» | **Incompleto.** Ya existen en Azure dev tres alertas por métricas (errores 5xx, denegaciones 403, conexiones SQL fallidas) que avisan por correo a titular y suplente desde Azure, fuera de la aplicación (A4, 2026-11-12). Lo que falta es una comprobación **desde fuera**: si la web no recibe peticiones, no hay errores que contar y esas alertas callan | Relevo de A4 en `docs/prompts-ia/historial/2026-11-02_a_2026-11-18.md` |
| La restauración de Azure SQL crea una base nueva y deshace revocaciones | **Ya recogido** en el ADR 0014, apartado 4: restaurar siempre en una base nueva y reaplicar un registro externo de supresiones y revocaciones | `docs/decisiones-arquitectura/0014-entorno-produccion.md:110-123` |
| «No sustituir toda la base compartida para corregir un solo centro» | **Nuevo y acertado.** El ADR 0014 no dice qué hacer cuando el daño afecta a un solo centro. La respuesta es una corrección selectiva a partir de la copia aislada, nunca cambiar la base entera | — |
| El cierre de episodios lo comparten Medicina y Enfermería, con una excepción en el protocolo urgente | **Cierto.** Desde «protocolo urgente médico» se puede cerrar con indicaciones pendientes; en los demás casos, no | `src/ResidApp.Infrastructure/Persistence/ClinicalEventCloser.cs:21-37,91-93` |
| El aislamiento entre centros tiene pruebas | **Cierto,** y más de lo que citan: además de `RlsCentroTests` existen `CoberturaRlsTests` (falla si una tabla nueva queda sin seguridad por filas) y la revalidación al guardar (diciembre de 2026) | `tests/IntegrationTests/` |
| El entorno de GitHub se llama `production` pero despliega a Azure dev | **Cierto.** No hay que fiarse del nombre | `.github/workflows/ci-cd.yml:143,279` |

## 3. Lectura crítica

**Lo que aportan y vale la pena.**

- La distinción entre «la web responde», «la web puede servir datos» y «el resultado está completo» es correcta y encaja con la regla de los fallos de lectura de `CLAUDE.md`: la pantalla ya lo dice a la persona; lo que falta es que el equipo técnico **se entere** sin que llame el centro.
- La recuperación por centro (punto 4 de la sección 1) es la aportación nueva más importante. Conviene añadirla al ADR 0014 cuando se retome.
- La prueba de «dependencia de una persona» (que otra persona encuentre el procedimiento y atienda el aviso sin Orlando) es una condición razonable para un piloto real, no para una demo.

**Lo que sobra o está desenfocado.**

- **Exceso de proceso para el tamaño del equipo.** Las propuestas piden informes con cuatro inventarios, matrices de doce escenarios, actas de ensayo, niveles P1-P3 de incidencia y revisiones semanales. Cada pieza tiene sentido, pero todas juntas consumirían el tiempo disponible antes de construir nada. Aquí se proponen solo las que cambian una decisión.
- **Ignoran lo que ya hay:** las alertas de A4 y su grupo de avisos con titular y suplente, el plan ya decidido de «Operación técnica» (fases 1 y 2, reglas R1 a R9 deterministas y sin IA) y las pruebas de cobertura de la seguridad por filas.
- **Medir «lecturas fallidas con HTTP 200» como señal de vigilancia** exige que cada fallo de lectura deje un rastro técnico. Hoy esos fallos se muestran a la persona, pero el registro técnico solo guarda accesos denegados y fallos inesperados. Antes de diseñar una métrica nueva hay que mirar si basta con que el registro técnico cuente también los fallos de lectura, sin datos personales. Eso es una fase 2 y pasa por `dpo-residapp`.
- **Los umbrales que proponen** (sonda cada minuto, aviso tras tres fallos, escalar al suplente a los diez minutos) son razonables como punto de partida de un ensayo, nunca como compromiso con un centro. Ellas mismas lo dicen.

## 4. Propuesta mínima, por orden

| Orden | Qué | Por qué ahora | Coste aproximado |
|---|---|---|---|
| 1 | **`/healthz` mínimo** (solo dice que el proceso responde, sin versión ni detalles y **sin consultar la base**, como pide la lectura del DPO de Operación técnica, apartado 6: la base se mira en Plataforma) y activar el *health check* de App Service con él | Es la base de todo lo demás y ya está decidido (fase 1 de «Operación técnica»). Sin datos personales | Pequeño; un PR con pruebas |
| 2 | **Una comprobación externa** que abra `/healthz` y avise al grupo de avisos que ya existe (titular y suplente) | Es lo único que detecta la caída total. Se usa Azure (prueba de disponibilidad de Application Insights) o, si se quiere independencia de Azure, un servicio externo; tiene coste mensual: medirlo antes de decidir | Configuración en Azure, sin código; la aplica Orlando |
| 3 | **Latido de las 8 tareas** y reglas R1 a R4 en el panel de Plataforma | Ya decidido (fase 1); detecta tareas atascadas. Necesita un script SQL nuevo y consultar antes a `dpo-residapp` | Medio |
| 4 | **Simulacro de caída en dev**: apagar la web de pruebas y comprobar que el aviso llega por correo; aparte, con la web encendida, provocar un fallo de lectura y ver qué ve la persona | Demuestra que los puntos 1 a 3 sirven. Sin datos reales | Una sesión |
| 5 | **Ensayo de recuperación con dos centros ficticios** en una base aislada (punto en el tiempo, una revocación en A y una operación en B posteriores a la copia) | Condición para un piloto real, no para una demo. Añadir al ADR 0014 la regla «nunca sustituir la base entera por un solo centro» | Medio; necesita recursos de Azure aislados |
| 6 | **Procedimiento escrito y suplente técnico** | Condición para un piloto real | Depende de encontrar a la persona |

**Lo que se deja para después,** como también dicen las propuestas: las reglas R7 a R9 (fase 2, ADR nuevo), varias instancias, segunda región, separar las tareas en otro servicio y cualquier diagnóstico con IA.

## 5. Decisiones que esto pide (de Orlando, de una en una)

1. ~~Si se construye ya la fase 1 de «Operación técnica» (`/healthz`, latido y R1 a R6) o solo `/healthz` primero.~~ **Decidido el 2026-12-14:** solo `/healthz`, porque aún no hay
   producción; el latido, las reglas y la comprobación externa se retoman con el ADR 0014.
2. Qué comprobación externa: la de Azure (más sencilla, comparte proveedor) o un servicio fuera de Azure (más independiente). Con la cifra de coste delante.
3. Cuándo añadir al ADR 0014 la recuperación por centro (cuando se retome el ADR o ya, como enmienda de solo documentación).
