// Recorre en Azure dev el dictado de «Registrar cambio» con un micrófono falso (voz sintética en VOZ), con almendros-orlando-auxiliar y un residente de su
// lista que no sea «Residente Integrado Uno». No guarda nada: nunca pulsa «Continuar». Pasó el 2026-12-22, tras el paso 1 de «Pregunta a ResidApp» (ADR 0022).
// Llama de verdad a Mistral (cuesta y envía la voz sintética): solo con el visto bueno de Orlando.
// Uso: BASE_URL=https://app-residapp-dev.azurewebsites.net SALIDA=<carpeta> VOZ=<wav> node recorrido-dictado-dev.js
// El micrófono falso son tres opciones de Chrome (más abajo) que leen el WAV como si fuera el micrófono. El WAV se hace en PowerShell con la voz de Windows:
//   Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.SelectVoice('Microsoft Helena Desktop'); $s.Rate = -1
//   $f = New-Object System.Speech.AudioFormat.SpeechAudioFormatInfo(16000, [System.Speech.AudioFormat.AudioBitsPerSample]::Sixteen, [System.Speech.AudioFormat.AudioChannel]::Mono)
//   $s.SetOutputToWaveFile('<ruta>\voz.wav', $f); $s.Speak('Hoy en la comida ha comido menos de la mitad del plato. Y por la tarde estaba más somnoliento de lo habitual.')
//   $s.SetOutputToNull(); $s.Dispose()
const fs = require("fs");
const path = require("path");
const { base, salida, contexto, errores, entrar, captura, desborde } = require(path.join(__dirname, "comun.js"));

// La misma búsqueda de playwright-core que comun.js (que no la exporta).
function playwright() {
  const cache = path.join(process.env.LOCALAPPDATA ?? "", "npm-cache", "_npx");
  const copias = (fs.existsSync(cache) ? fs.readdirSync(cache) : [])
    .map((d) => path.join(cache, d, "node_modules", "playwright-core"))
    .filter((d) => fs.existsSync(path.join(d, "package.json")))
    .sort((a, b) => fs.statSync(a).mtimeMs - fs.statSync(b).mtimeMs);
  return require(copias.at(-1));
}

(async () => {
  const voz = process.env.VOZ;
  if (!voz || !fs.existsSync(voz)) throw new Error("Falta VOZ (el WAV de la voz sintética).");
  const browser = await playwright().chromium.launch({
    channel: "chrome",
    headless: true,
    args: ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", `--use-file-for-fake-audio-capture=${voz}%noloop`],
  });
  const informe = { base };
  let page;
  try {
    const ctx = await contexto(browser, "movil");
    await ctx.grantPermissions(["microphone"], { origin: base });
    page = await entrar(ctx, "almendros-orlando-auxiliar");
    informe.inicio = new URL(page.url()).pathname;
    await page.goto(`${base}/Auxiliar`);

    // Un residente de su lista que no sea «Residente Integrado Uno».
    const enlaces = await page.$$eval("a[href]", (as) => as
      .filter((a) => /\/Auxiliar\/Registro/i.test(a.getAttribute("href")))
      .map((a) => ({ href: a.href, texto: a.textContent.trim().replace(/\s+/g, " ") })));
    informe.residentesEnlazados = enlaces.length;
    const elegido = enlaces.find((e) => !/Integrado/i.test(e.texto));
    if (!elegido) {
      informe.hrefs = await page.$$eval("a[href]", (as) => as.map((a) => a.getAttribute("href")).slice(0, 40));
      throw new Error("No encuentro en Inicio ningún residente que no sea «Residente Integrado Uno».");
    }
    informe.residente = elegido.texto;
    await page.goto(elegido.href);
    await Promise.all([page.waitForNavigation(), page.click('a[href*="RegistrarCambio"]')]);
    informe.registrarCambio = new URL(page.url()).pathname;

    // dictado.js enseña la tarjeta solo si el navegador puede grabar.
    await page.waitForSelector("#dictado:not([hidden])", { timeout: 15000 });
    informe.desbordeAntes = await desborde(page);
    await captura(page, "1-antes");

    await page.click("#dictado-boton");
    await page.waitForFunction(() => document.getElementById("dictado-boton").getAttribute("aria-pressed") === "true", null, { timeout: 10000 });
    informe.estadoGrabando = (await page.textContent("#dictado-estado")).trim();
    await page.waitForTimeout(9000);
    await page.click("#dictado-boton");
    const inicio = Date.now();
    // Termina cuando el botón vuelve a «Grabar» (con respuesta o con un mensaje de error).
    await page.waitForFunction(() => document.getElementById("dictado-boton").textContent.includes("Grabar"), null, { timeout: 90000 });
    informe.segundosHastaRespuesta = Math.round((Date.now() - inicio) / 100) / 10;
    informe.estado = (await page.textContent("#dictado-estado")).trim();
    informe.entendidoVisible = await page.$eval("#dictado-entendido", (e) => !e.hidden);
    informe.transcripcion = (await page.textContent("#dictado-transcripcion")).trim();
    informe.sugerencias = await page.$$eval("#dictado-revision-lista li", (li) => li.map((x) => x.textContent.trim().replace(/\s+/g, " ")));
    informe.continuarBloqueado = await page.$eval('[data-bloqueado-dictado]', () => true).catch(() => false);
    informe.foco = await page.evaluate(() => document.activeElement?.id || document.activeElement?.tagName);
    informe.desbordeDespues = await desborde(page);
    await captura(page, "2-despues");
  } catch (e) {
    informe.fallo = e.message;
    if (page) await page.screenshot({ path: path.join(salida, "fallo.png"), fullPage: true }).catch(() => {});
  } finally {
    informe.erroresConsola = errores;
    await browser.close();
    console.log(JSON.stringify(informe, null, 2));
    process.exitCode = informe.fallo || errores.length ? 1 : 0;
  }
})();
