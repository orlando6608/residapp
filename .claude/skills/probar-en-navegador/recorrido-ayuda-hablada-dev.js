// Pregunta de verdad a la ayuda hablada (ADR 0025) en Azure dev con un micrófono falso: un Chrome por cada WAV de la carpeta VOCES, en paralelo. Solo se simula la voz que lee.
// Dice qué ha entendido, qué fichas salen, qué diría y cuánto tarda desde «Parar y enviar». No guarda nada en ResidApp.
// Llama a Mistral (cuesta y envía la voz sintética): solo con el visto bueno de Orlando. Como mucho 10 preguntas por minuto y cuenta. Los WAV se hacen como en recorrido-dictado-dev.js.
// Uso: BASE_URL=https://app-residapp-dev.azurewebsites.net SUJETO=almendros-orlando-enfermeria VOCES=<carpeta> SALIDA=<carpeta> node recorrido-ayuda-hablada-dev.js
const fs = require("fs");
const path = require("path");
const { base, salida, abrirChrome, contexto, errores, entrar } = require("./comun");
const inicio = /auxiliar$/.test(process.env.SUJETO ?? "") ? "/Auxiliar" : "/Enfermeria";
const voces = fs.readdirSync(process.env.VOCES).filter((f) => f.endsWith(".wav"));

const simular = () => {
  window.dicho = [];
  window.pistas = [];
  window.SpeechSynthesisUtterance = class { constructor(texto) { this.text = texto; } };
  Object.defineProperty(window, "speechSynthesis", {
    value: { getVoices: () => [{ lang: "es-ES", localService: true }], addEventListener() {}, cancel() {}, speak(f) { if (f.volume !== 0) window.dicho.push(f.text); } },
  });
  const abrir = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
  navigator.mediaDevices.getUserMedia = async (o) => { const f = await abrir(o); window.pistas.push(...f.getTracks()); return f; };
};

(async () => {
  const primero = await abrirChrome();
  const ctx = await contexto(primero, "movil");
  const page = await entrar(ctx);
  await page.goto(base + inicio);
  await page.waitForSelector("#ayuda-boton", { state: "visible" });
  const encendida = await page.locator("#ayuda-voz").count() > 0;
  await page.screenshot({ path: path.join(salida, "inicio.png") });
  const storageState = await ctx.storageState();
  await primero.close();

  const preguntas = !encendida ? [] : await Promise.all(voces.map(async (wav) => {
    const informe = { wav };
    const browser = await abrirChrome(["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", `--use-file-for-fake-audio-capture=${path.resolve(process.env.VOCES, wav)}%noloop`]);
    try {
      const suyo = await contexto(browser, "movil", { storageState, permissions: ["microphone"] });
      await suyo.addInitScript(simular);
      const p = await suyo.newPage();
      p.on("pageerror", (e) => errores.push(`${wav}: ${e.message}`));
      await p.goto(base + inicio);
      await p.click("#ayuda-boton");
      await p.waitForFunction(() => document.getElementById("ayuda-voz-boton").dataset.estado === "escuchando", null, { timeout: 10000 });
      await p.waitForTimeout(((fs.statSync(path.join(process.env.VOCES, wav)).size - 46) / 32) + 800); // 16 kHz, 16 bits: 32 bytes por milisegundo.
      const llega = p.waitForResponse((r) => r.url().endsWith("/Ayuda/Hablar"), { timeout: 30000 });
      const antes = Date.now();
      await p.click("#ayuda-voz-boton");
      const respuesta = await llega;
      await p.waitForFunction(() => document.getElementById("ayuda-voz-boton").dataset.estado !== "consultando", null, { timeout: 10000 });
      informe.segundos = Math.round((Date.now() - antes) / 10) / 100;
      informe.http = respuesta.status();
      const json = await respuesta.json().catch(() => null);
      Object.assign(informe, { fin: json?.fin, entendido: json?.entendido, avisos: json?.avisos?.length, fichas: json?.fichas?.map((f) => f.titulo) });
      informe.estado = (await p.textContent("#ayuda-voz-estado")).trim();
      informe.dice = await p.evaluate(() => window.dicho);
      informe.microfonoSuelto = await p.evaluate(() => window.pistas.length > 0 && window.pistas.every((t) => t.readyState === "ended"));
      await p.screenshot({ path: path.join(salida, `${path.parse(wav).name}.png`) });
    } catch (e) {
      informe.fallo = e.message.split("\n")[0];
    } finally {
      await browser.close();
    }
    return informe;
  }));
  console.log(JSON.stringify({ encendida, preguntas, errores }, null, 1));
  process.exit(!encendida || errores.length || preguntas.some((q) => q.fallo || q.http !== 200 || !q.microfonoSuelto) ? 1 : 0);
})().catch((e) => { console.error(e.message.split("\n")[0]); process.exit(1); });
