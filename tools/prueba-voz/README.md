# Prueba de voz (desechable)

Páginas aparte de ResidApp para saber qué permite una web en un móvil o una tablet reales con un auricular. No usan IA ni datos de ResidApp.
**Solo frases inventadas.** El audio no sale del aparato. Cuando se decida qué hacer, se puede borrar la carpeta.

- **`/` — prueba guiada** ([index.html](index.html)): un paso por pantalla, con una instrucción corta y un botón grande, y detecta sola lo que
  puede. Comprueba: si se oyen los pitidos según cuándo suenen (al abrir o al cerrar el micrófono), si llega el botón del auricular con el
  micrófono apagado y encendido, tres formas de terminar de hablar (pantalla, botón, parada automática al callar, también con ruido), el aviso
  de «no se oyó nada», qué aparatos de sonido ve la página, qué pasa al quitar el auricular a media frase y si la voz de lectura es del
  aparato. Solo lee en voz alta con voces **del aparato** (una voz de red mandaría el texto a un tercero); si no hay, usa pitidos. Termina
  con un resumen y «Copiar informe». Se hace una pasada por auricular: con el de cable, se repite y el informe lo anota.
- **`/vieja` — prueba anterior** ([vieja.html](vieja.html)): pantalla bloqueada y modo bolsillo, que la guiada no cubre.

No incluye la precisión de la transcripción real con el micrófono del auricular (mandaría audio a un proveedor de IA con una clave): queda
como idea en [RELEVO.md](RELEVO.md).

## Cómo probarla

1. En el ordenador, desde la raíz del repositorio (PowerShell):

   ```powershell
   dotnet run tools/prueba-voz/servidor.cs
   ```

   Si Windows pregunta por el cortafuegos, permite **solo redes privadas**. Hazlo en la red de casa, no en una red pública.
2. Con el móvil o la tablet en la misma red wifi, abre la dirección `https://…:7443/` que muestra el ordenador.
3. El navegador avisará de que el certificado no es de confianza (es el de desarrollo de este equipo): «Configuración avanzada» y
   continuar. El micrófono solo funciona por HTTPS.
4. Conecta el auricular y sigue los pasos de la pantalla. Al final, «Copiar informe».
5. Para el servidor con `Ctrl+C`.

## Comprobar las páginas en el ordenador

Antes de dárselas a alguien, se recorren en el Chrome de este equipo con un micrófono falso. Usa el `playwright-core` (la herramienta que maneja
el navegador desde un guion) que ya esté en la caché de `npx`. En dos ventanas de PowerShell, desde la raíz del repositorio:

```powershell
dotnet run tools/prueba-voz/servidor.cs -- https://localhost:7443
```

```powershell
node tools/prueba-voz/comprobar-guiada.js   # la guiada (usa «/?rapido», que acorta las esperas; no la uses en el móvil)
node tools/prueba-voz/comprobar.js          # la anterior
```

Escriben lo que ha pasado y terminan con error si la página da errores en la consola. El guion de la guiada pulsa siempre la primera opción y
simula el botón del auricular, así que sus «✔/✘» no significan nada: solo prueba que la página no se atasca. No demuestra nada del móvil ni
del auricular.

## Qué no demuestra

- Se prueba en una pestaña del navegador, no como aplicación instalada (con ese certificado normalmente no se puede instalar). El
  comportamiento instalado podría ser distinto.
- No reconoce lo que dices: la calidad del reconocimiento de voz queda para otra prueba. Escuchar la grabación da una primera idea.
- Que algo funcione en un aparato no garantiza que funcione en otro. Anota modelo y sistema (el informe incluye el navegador).
