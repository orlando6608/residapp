// Recorre index.html (la prueba guiada) en Chrome sin interfaz, con micrófono falso y con las esperas acortadas («?rapido»).
// Necesita el servidor arrancado en https://localhost:7443 (ver README.md). Deja las capturas en la carpeta temporal del equipo.
// Pulsa siempre la primera opción de cada pantalla y simula el botón del auricular: comprueba que la página no se atasca ni da errores,
// no que el auricular funcione.
const fs = require("fs");
const os = require("os");
const path = require("path");
const npx = path.join(process.env.LOCALAPPDATA, "npm-cache", "_npx");
const core = fs.readdirSync(npx).map((d) => path.join(npx, d, "node_modules", "playwright-core")).find((p) => fs.existsSync(p));
const { chromium } = require(core);
const salida = os.tmpdir();
const origen = "https://localhost:7443";

(async () => {
  const navegador = await chromium.launch({
    channel: "chrome",
    args: ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", "--autoplay-policy=no-user-gesture-required"],
  });
  const errores = [];
  const informe = { desbordes: {}, pantallas: [] };
  for (const [nombre, esquema] of [["claro", "light"], ["oscuro", "dark"]]) {
    const ctx = await navegador.newContext({ ignoreHTTPSErrors: true, viewport: { width: 375, height: 800 }, colorScheme: esquema, hasTouch: false });
    await ctx.grantPermissions(["microphone", "clipboard-read", "clipboard-write"], { origin: origen });
    const p = await ctx.newPage();
    p.on("console", (m) => { if (m.type() === "error" || m.type() === "warning") errores.push(`${nombre}: ${m.text()}`); });
    p.on("pageerror", (e) => errores.push(`${nombre}: ${e.message}`));
    await p.goto(`${origen}/?rapido`);

    const vistas = new Set();
    const hasta = nombre === "claro" ? "Esto es lo que ha salido" : "Todo listo";
    const limite = Date.now() + 6 * 60 * 1000;
    for (;;) {
      if (Date.now() > limite) throw new Error(`Tiempo agotado en «${await p.textContent("#titulo")}» (${await p.textContent("#progreso")})`);
      const titulo = await p.textContent("#titulo");
      const clave = `${await p.textContent("#progreso")} | ${titulo}`;
      if (!vistas.has(clave)) {
        vistas.add(clave);
        if (nombre === "claro") informe.pantallas.push(clave);
        const desborde = await p.evaluate(() => document.documentElement.scrollWidth - innerWidth);
        informe.desbordes[clave] = Math.max(informe.desbordes[clave] ?? 0, desborde);
        if (["Prueba de voz guiada", "Todo listo", "Terminar de hablar: tocar la pantalla", "Esto es lo que ha salido"].includes(titulo) || clave.includes("Intento 1 de 5")) {
          await p.screenshot({ path: path.join(salida, `voz-guiada-${nombre}-${vistas.size}.png`), fullPage: true });
        }
      }
      if (titulo === hasta) break;
      // En la parada automática no se pulsa el «Parar» de reserva: se deja que pare sola al callar.
      const sola = titulo.includes("parada automática") && (await p.locator("#acciones button").first().textContent().catch(() => "")).startsWith("Parar con la pantalla");
      if (!sola) {
        await p.evaluate(() => {
          if (alBoton) { pulsado("pause"); return; }
          document.querySelector("#acciones button")?.click();
        });
      }
      await p.waitForTimeout(150);
    }
    if (nombre === "oscuro") { await ctx.close(); continue; }

    informe.resultados = await p.evaluate(() => resultados.map((r) => `${SIMBOLO[r.estado]} ${r.titulo}: ${r.detalle}`));
    await p.click("#acciones button");
    await p.waitForFunction(() => document.getElementById("estadoInforme").textContent.length > 0);
    informe.estadoInforme = await p.textContent("#estadoInforme");
    const texto = await p.inputValue("#textoInforme");
    informe.informeTiene = { resultados: texto.includes("RESULTADOS"), registro: texto.includes("REGISTRO"), auricular: texto.includes("Auricular de esta pasada") };
    await p.reload();
    informe.registroSobreviveRecarga = await p.evaluate(() => lineas.length > 5);
    await ctx.close();
  }
  await navegador.close();
  console.log(JSON.stringify({ ...informe, errores }, null, 1));
  process.exit(errores.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
