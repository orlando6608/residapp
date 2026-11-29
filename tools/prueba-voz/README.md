# Prueba de voz (desechable)

Página aparte de ResidApp para saber qué permite una web en un móvil o una tablet reales con un auricular inalámbrico: grabar, leer una
respuesta en voz alta, usar el botón del auricular, seguir con la pantalla bloqueada y funcionar en un «modo bolsillo» (pantalla encendida
en negro). No usa IA ni datos de ResidApp. **Solo frases inventadas.** El audio no sale del aparato; algunas voces del sistema sí pueden
enviar por internet el texto que leen (la lista lo indica). Cuando se decida qué hacer, se puede borrar la carpeta.

## Cómo probarla

1. En el ordenador, desde la raíz del repositorio (PowerShell):

   ```powershell
   dotnet run tools/prueba-voz/servidor.cs
   ```

   Si Windows pregunta por el cortafuegos, permite **solo redes privadas**. Hazlo en la red de casa, no en una red pública.
2. Con el móvil o la tablet en la misma red wifi, abre la dirección `https://…:7443/` que muestra el ordenador.
3. El navegador avisará de que el certificado no es de confianza (es el de desarrollo de este equipo): «Configuración avanzada» y
   continuar. El micrófono solo funciona por HTTPS.
4. Conecta el auricular y haz los apartados en orden. Al final, «Copiar informe».
5. Para el servidor con `Ctrl+C`.

## Comprobar la página en el ordenador

Antes de dársela a alguien, se recorre en el Chrome de este equipo con un micrófono falso. Usa el `playwright-core` (la herramienta que maneja
el navegador desde un guion) que ya esté en la caché de `npx`. En dos ventanas de PowerShell, desde la raíz del repositorio:

```powershell
dotnet run tools/prueba-voz/servidor.cs -- https://localhost:7443
```

```powershell
node tools/prueba-voz/comprobar.js
```

Escribe lo que ha pasado y termina con error si la página da errores en la consola. No demuestra nada del móvil ni del auricular.

## Qué no demuestra

- Se prueba en una pestaña del navegador, no como aplicación instalada (con ese certificado normalmente no se puede instalar). El
  comportamiento instalado podría ser distinto.
- No reconoce lo que dices: la calidad del reconocimiento de voz queda para otra prueba. Escuchar la grabación da una primera idea.
- Que algo funcione en un aparato no garantiza que funcione en otro. Anota modelo y sistema (el informe incluye el navegador).
