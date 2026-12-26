# Acceso de la familia al Portal Familiar durante un ingreso hospitalario: lectura de protección de datos

**BORRADOR de `dpo-residapp` (2026-12-19). Es una segunda lectura, no un DPO designado ni un abogado: lo valida una persona (DPO real o abogado) antes de usarlo con datos reales.** Las citas de la ley salen de `normativa-local\` (no oficial): RGPD (arts. 5 y 9.1), Ley 41/2002 (art. 5.1) y LOPDGDD (art. 3). El agente no leyó el código ni las cláusulas vigentes: se basó en los hechos comprobados que se le dieron, que son los de abajo.

**Estado (2026-12-26): construido**, sin script SQL. Una segunda lectura de `dpo-residapp`, esta vez del código, da por cumplidas las condiciones 1, 2, 3, 5 y 6; la 4, solo con el procedimiento de revisar los comunicados pendientes (`antes-de-datos-reales.md`, apartado 31). Ver «Cómo ha quedado», al final.

## La pregunta

Si la familia debe conservar el acceso al Portal Familiar mientras el residente está suspendido por un ingreso hospitalario.

## Cómo era antes (2026-12-19)

- En la app, suspender a un residente solo significa «ingreso hospitalario prolongado» (`Views/Administracion/Suspender.cshtml`). Conserva su plaza y se reanuda al volver. Durante la suspensión no se registra nada clínico ni se crean comunicados nuevos (trigger `TR_cf_suspension_guard`); los ya preparados se publican a su hora.
- Con el residente suspendido o de baja, la familia no ve nada de él (novedades, citas con el centro, citas externas) y no recibe correos; si era su único residente, ve «Ahora no tienes acceso a ningún residente», sin explicación. Criterio único: `SqlFamilyPortalReader.AccessibleLinks`, que comparten la lectura del portal, las citas con el centro y los correos; las citas externas usan una copia y la función `dbo.fn_familiares_con_acceso`. Prueba: `PortalFamiliarTests`, `AlSuspenderODarDeBajaAlResidente_LaFamiliaPierdeElAcceso_YLoRecuperaAlVolver` (cambiada al construirlo, con permiso de Orlando).
- La actualización de una derivación a Urgencias se prepara al cerrar el episodio, y el residente solo se puede suspender después. Así que, si queda ingresado, la familia no puede leer esa actualización hasta que vuelve.
- CJ eligió el 2026-10-25 (portal 1.3) que el acceso se cortara solo «al suspender o dar de baja», en una pregunta que juntaba los dos casos; su motivo era que la familia no siguiera viendo información de alguien que ya no está en el centro. El 2026-12-19 (`aclaraciones-bajas-y-basal-cj`, comentario de la 3.1) pidió que un ingreso no corte el acceso, y que un fallecimiento sí.

## Veredicto

**Mantener la lectura durante el ingreso es admisible con condiciones**, y mejor que cortarla del todo o que dejar solo una semana de lectura de la última actualización (lectura previa del 2026-12-17).

- La autorización del residente o de su representante sigue vigente y el residente sigue siendo del centro: la finalidad del acceso no ha terminado. La Ley 41/2002, art. 5.1, informa a las personas vinculadas al paciente «en la medida que el paciente lo permita de manera expresa o tácita». No hay cambio de finalidad (art. 5.1.b RGPD).
- El motivo de octubre se refiere a quien ya no está en el centro, que es la baja. Su riesgo (que nadie retire el acceso a tiempo) es real, pero se acota con un tope.
- Un corte total sin explicación puede chocar con la lealtad y la transparencia (art. 5.1.a RGPD): la familia no sabe si el acceso se ha roto o se ha retirado.

## Condiciones

1. **Minimización (art. 5.1.c):** solo lectura de las novedades ya publicadas, dentro de sus ventanas actuales. Sin citas, reservas, solicitudes ni correos.
2. **Plazo (art. 5.1.e):** un tope de días desde la suspensión. Al pasarlo, el acceso se corta y se avisa a Administración para que compruebe si sigue ingresado. La cifra no se inventa.
3. **Fallecimiento:** la baja corta el acceso al instante, como ahora. Si el centro se entera tarde de un fallecimiento en el hospital, el tope limita el daño. El acceso de las personas vinculadas a un fallecido va por otro cauce (LOPDGDD, art. 3.1), no por el portal.
4. **Exactitud (art. 5.1.d):** lo que se ve lleva su fecha de publicación; comprobar que lo preparado antes de suspender y publicado después no resulte equívoco.
5. **Frase en el portal:** solo neutra, del tipo «Sin novedades nuevas por ahora». Nunca «ingreso hospitalario»: es un dato de salud (art. 9.1 RGPD) y lo vería cada familiar autorizado.
6. **Implementación:** el criterio de lectura va aparte de `AccessibleLinks` y de `fn_familiares_con_acceso`, con una prueba de que no se cuelan escrituras ni correos.

## Decisiones de Orlando (2026-12-19)

- **Se construye la lectura durante el ingreso, con las seis condiciones.** El fallecimiento y las demás bajas cortan como ahora.
- **El tope es una cifra que da CJ, igual para todos los centros** (sin ajuste por centro ni script SQL). Si la persona experta dice que la tiene que fijar cada centro, se añade el ajuste después.
- Se le contó a CJ en una nota, con la petición de la cifra.
- **2026-12-26: el tope son 30 días desde que Administración registra el ingreso.** CJ contestó que lo mismo que con cualquier residente, y dio esa cifra. Los comunicados ordinarios se ven 30 días de todos modos; los relevantes (6 meses) se dejan de ver al pasar el tope y vuelven al reanudar, si siguen en su ventana.

## Documentos que cambian con la construcción

- Política de privacidad y cláusula del portal: qué ve la familia durante una suspensión, cuánto tiempo y que la baja lo corta.
- `antes-de-datos-reales.md`: la suspensión, el tope y el aviso a Administración (hoy solo trata el final de la estancia).
- Procedimiento de Administración: revisar las suspensiones largas.
- Registro de actividades.
- Historia 1 del Portal Familiar (`docs/historias-usuarios/portal-familiar.md`, «Mientras el residente está suspendido… no lo veo»), Manual y Guía de Familia (`Guia/familia.json`, «Ahora no tienes acceso a ningún residente»): antes, `doc-usuario-residapp`.

## Lo valida la persona experta

Que la autorización actual de la familia cubre este uso o hay que reformularla; el tope y el caso del fallecimiento no registrado; la frase neutra; que las citas queden fuera; y que la decisión la adopte la residencia como responsable del tratamiento, no ResidApp ni CJ.

## Cómo ha quedado (2026-12-26)

- **Criterio de lectura aparte (condiciones 1 y 6):** `SqlFamilyPortalReader.ReadableLinks`, privado de esa clase, para la lista de residentes, las novedades y el detalle de una. Las citas, las solicitudes, las citas externas y los cuatro avisos por correo siguen con `AccessibleLinks` o `fn_familiares_con_acceso`, sin cambios.
- **Tope (condición 2):** `FamilyPortalVisibility.SuspensionReadDays` (30), desde `suspensiones_residente.iniciada_en`. Al pasarlo, el Inicio de Administración lo dice («Requiere atención») y la lista de residentes lo filtra.
- **Baja, revocación y desvinculación (condición 3):** cortan en el acto, también durante el ingreso.
- **Exactitud (condición 4):** se ve solo la fecha de publicación. Un comunicado preparado antes del ingreso sale a su hora y no se puede corregir antes, porque el residente está suspendido (`TR_cfc_valid`); una vez publicado, Administración o Dirección Clínica lo corrigen o lo retiran, y la familia lo ve. La pantalla de suspender lo dice.
- **Frase (condición 5):** «En este momento no puedes ver ni pedir citas en el portal, ni te llegan avisos por correo sobre ellas. Si tenías alguna cita o necesitas algo, llama por teléfono al centro.», con «Sin novedades nuevas por ahora.» delante si no hay ninguna nueva. No dice el motivo, aunque se puede deducir: las citas solo desaparecen así. Se acepta porque quien la lee es familia autorizada, y callar del todo dejaría a alguien esperando una cita que ya no ve.
- **Límite conocido:** reanudar la atención y volver a suspender empieza a contar otros 30 días. Es lo correcto si el residente volvió de verdad; va al procedimiento de Administración.
- **Pruebas:** `FamiliaDuranteIngresoTests` (el tope al segundo, ninguna cita se ve ni se toca, los cortes, la corrección y la retirada, y el aviso a Administración), `PortalFamiliarFlowTests` (`DuranteUnIngreso_…`, que también mira que ninguna pantalla nombre el motivo) y los casos «suspension» de cada aviso por correo.
