# Que el personal vea sus turnos: propuesta

**Estado (2026-12-30):** decidido por Orlando qué se quiere, y aprobados ese mismo día esta propuesta y el script de base de datos (`0146`). **Construido; apagado en todos los centros.** Lectura de `dpo-residapp` del mismo día: admisible con condiciones (es un borrador; lo valida una persona experta antes de usar datos reales).

## Para qué

Antes de esto, la planificación de turnos solo la veía Administración. Se quiere que Auxiliar, Enfermería y Medicina sepan en ResidApp cuándo trabajan y con quién.

## Lo que decidió Orlando el 2026-12-30

| Pregunta | Decisión | Descartado |
| --- | --- | --- |
| Qué ve cada persona | Los turnos de los equipos en los que está y los nombres de sus compañeros de equipo | Solo sus turnos; toda la unidad |
| Fechas | De hoy en adelante, cuatro semanas, igual en todos los centros; el turno de noche que empezó ayer se ve hasta que termina (decidido ya construido) | Dos semanas; un año; que lo elija cada centro |
| Quién lo enciende | Administración del centro. Empieza apagado | Plataforma a petición; siempre encendido |
| Perfiles | Igual para Auxiliar, Enfermería y Medicina | Enfermería, toda su unidad; empezar por Auxiliar |

## Cómo sería

- **Una pantalla nueva, «Mis turnos»,** con un botón en el inicio de los tres perfiles. Solo lectura. Si el centro no la ha encendido, no hay botón y la dirección no abre.
- **Por cada día:** el turno con sus horas, la unidad, el equipo y los nombres de sus miembros actuales. Quien está en dos equipos ve los dos.
- **Una frase fija:** «Es lo que ha planificado Administración y puede cambiar. Si tienes dudas, pregunta a tu centro.» No es la notificación oficial del horario ni un registro de jornada.
- **Tres situaciones que no se confunden:** «No estás en ningún equipo», «No hay nada planificado para tus equipos en las próximas cuatro semanas» y «No se han podido cargar tus turnos. Vuelve a intentarlo.»
- **El interruptor,** en «Planificación de turnos», solo para Administración, como el de la asistencia del Centro de Día. Antes de encenderlo, Administración confirma que ha informado al personal y a su representación. Queda en la auditoría quién lo enciende y quién lo apaga.

## Lo que no sale nunca

- La justificación de un solapamiento ni su etiqueta: es texto libre y puede llevar datos de salud de un trabajador. La consulta del personal ni siquiera la lee.
- Ausencias, bajas o motivos; fechas retiradas y quién las retiró.
- El identificador de acceso. Si una cuenta no tiene nombre visible, pone «Sin nombre».
- Otros equipos, otras unidades u otros centros; correo, teléfono o perfiles de los compañeros; horas o totales por persona.
- Nada de esto en la voz ni en la ayuda por escrito sin una decisión aparte.

## Qué hay que tocar

- **Base de datos:** un script nuevo para guardar el interruptor de cada centro. La planificación, los equipos y sus miembros ya existen.
- **Permisos:** el servidor filtra por la cuenta que ha entrado y por los equipos a los que pertenece ahora; no vale con ocultarlo en la pantalla.
- **Administración:** avisar, al poner nombre a un equipo o a un turno, de que el personal lo verá.
- **Documentación:** Manual, Guía de los cuatro perfiles, historias de usuario y, en `docs/privacidad/`, la información al personal.
- **Pruebas:** otro equipo, otra unidad y otro centro no se ven; una persona dada de baja del equipo deja de verlo; la justificación no llega; apagado no abre; lectura fallida.

## Queda abierto

1. **CJ:** es una función de producto. Orlando decide cuándo se la cuenta.
2. **Conservación:** la planificación no tiene fijado cuánto tiempo se guarda, y la base de datos no deja borrarla. Ya es así hoy. Hace falta resolverlo antes de usar datos reales.
3. **Antes de encenderlo en un centro real:** que una persona experta valide la base legal y la información al personal, y que un abogado laboralista confirme si hay que pedir informe al comité de empresa (Estatuto de los Trabajadores, art. 64.5.f) y qué dice el convenio.
