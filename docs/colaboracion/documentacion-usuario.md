# Documentación de usuario: regla completa

Detalle de la regla resumida en [CLAUDE.md](../../CLAUDE.md).

- Documentación de usuario: antes de dar por cerrado un cambio funcional en una pantalla (texto visible, ruta, botón o comportamiento en las carpetas `disparadores` de `.claude\documentacion-usuario.json`), consulta al agente `doc-usuario-residapp` (`.claude\agents\doc-usuario-residapp.md`) para saber qué documentación hay que actualizar. La lista de documentos vive solo en ese registro: al crear documentación de usuario nueva, se añade allí. El agente solo informa y termina con «Tamaño de la actualización: breve / larga»:
  - **Breve**: la sesión principal aplica los cambios en el momento y los lista al final.
  - **Larga**: no se edita nada; se presentan los documentos afectados y una propuesta, y se pregunta. Subir el `data-version` de una guía de CJ requiere el visto bueno de la persona.
  - Si el cambio no altera texto visible, ruta ni comportamiento (p. ej. solo CSS), basta una línea en el mensaje final («no afecta a la documentación de usuario») y no se lanza el agente.
  - Lo que el agente no puede confirmar leyendo (JavaScript, sesión, passkeys) se comprueba con la skill `probar-en-navegador`.
  - En el Flujo de trabajo (`src\ResidApp.Web\wwwroot\flujo-de-trabajo.html`), cuando se construya algo que su recuadro «Lo que todavía no está» anuncia como pendiente, se quita de ahí.

## Dónde vive

- `src\ResidApp.Web\Guia\*.json` y `src\ResidApp.Web\Views\Guia\` (ruta `/Guia`) — Guía por perfil: «soy X, ¿cómo hago Y?». Una ficha por tarea; resume y enlaza al Manual, no lo copia. Está registrada en `.claude\documentacion-usuario.json`; `tests\FunctionalTests\GuiaDerivaTests.cs` avisa de lo mecánico (perfiles, permisos, rutas, botones, referencias al Manual, al Flujo y a Acceso). Plan y decisiones: `docs\producto\guia-por-perfil-plan.md`.
- `src\ResidApp.Web\Views\Home\Manual.cshtml` (ruta `/Home/Manual`) — manual de usuario integrado en la propia app, enlazado desde el pie de página. Actualízalo siempre que cambie el comportamiento funcional de cualquier pantalla ya descrita en él, o cuando se implemente un módulo listado ahí como "Próximamente".
