// Recorre vieja.html (la prueba anterior, en «/vieja») en Chrome sin interfaz, con micrófono falso. Necesita el servidor arrancado en https://localhost:7443 (ver README.md).
// Deja las capturas en la carpeta temporal del equipo.
const fs = require("fs");
const os = require("os");
const path = require("path");
const npx = path.join(process.env.LOCALAPPDATA, "npm-cache", "_npx");
const core = fs.readdirSync(npx).map((d) => path.join(npx, d, "node_modules", "playwright-core")).find((p) => fs.existsSync(p));
const { chromium } = require(core);
const salida = os.tmpdir();

(async () => {
  const navegador = await chromium.launch({
    channel: "chrome",
    args: ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", "--autoplay-policy=no-user-gesture-required"],
  });
  const errores = [];
  const informe = {};
  for (const [nombre, esquema] of [["claro", "light"], ["oscuro", "dark"]]) {
    const ctx = await navegador.newContext({ ignoreHTTPSErrors: true, viewport: { width: 375, height: 800 }, colorScheme: esquema, hasTouch: false });
    await ctx.grantPermissions(["microphone", "clipboard-read", "clipboard-write"], { origin: "https://localhost:7443" });
    const p = await ctx.newPage();
    p.on("console", (m) => { if (m.type() === "error" || m.type() === "warning") errores.push(`${nombre}: ${m.text()}`); });
    p.on("pageerror", (e) => errores.push(`${nombre}: ${e.message}`));
    await p.goto("https://localhost:7443/vieja");
    informe[`desborde_${nombre}`] = await p.evaluate(() => document.documentElement.scrollWidth - innerWidth);
    await p.screenshot({ path: path.join(salida, `voz-${nombre}.png`), fullPage: true });
    if (nombre === "oscuro") { await ctx.close(); continue; }

    await p.click("#permiso");
    await p.waitForFunction(() => !document.getElementById("grabar").disabled);

    // 1. Grabar y parar
    await p.click("#grabar");
    await p.waitForFunction(() => document.getElementById("grabar").textContent === "Parar");
    await p.waitForTimeout(1500);
    await p.click("#grabar");
    await p.waitForFunction(() => document.getElementById("escucha").src.startsWith("blob:"));

    // 2 y 3. Voz y botón: se llama al mismo manejador que usaría el auricular
    await p.click("#leer");
    await p.click("#boton");
    await p.waitForFunction(() => document.getElementById("boton").disabled);
    await p.waitForTimeout(1000);
    await p.evaluate(() => pulsado("simulado"));
    await p.waitForFunction(() => estado === "grabando");
    await p.waitForTimeout(1200);
    await p.evaluate(() => pulsado("simulado"));
    await p.waitForFunction(() => estado === "libre", null, { timeout: 45000 });
    informe.turnos = await p.evaluate(() => turnos);

    // 4. Pantalla bloqueada (aquí solo se comprueba que graba y resume)
    await p.click("#bloqueo");
    await p.waitForTimeout(17000);
    await p.click("#bloqueo");
    await p.waitForFunction(() => document.getElementById("resumenBloqueo").textContent.startsWith("Duró"), null, { timeout: 20000 });
    informe.bloqueo = await p.textContent("#resumenBloqueo");

    // 5. Modo bolsillo: un toque suelto no sale, mantener 3 s sí
    await p.click("#entrar");
    await p.waitForTimeout(1000);
    await p.screenshot({ path: path.join(salida, "voz-bolsillo.png") });
    await p.mouse.click(100, 100);
    const boton = await p.locator("#salir").boundingBox();
    await p.mouse.click(boton.x + 20, boton.y + 20);
    await p.waitForTimeout(3500);
    informe.sigueTrasToqueCorto = await p.isVisible("#bolsillo");
    await p.waitForTimeout(18000); // deja completar un turno automático
    await p.mouse.move(boton.x + 40, boton.y + 20);
    await p.mouse.down();
    await p.waitForTimeout(3600);
    await p.mouse.up();
    await p.waitForFunction(() => document.getElementById("bolsillo").hidden, null, { timeout: 10000 });
    informe.bolsillo = await p.textContent("#resumenBolsillo");
    await p.waitForFunction(() => estado === "libre", null, { timeout: 45000 });

    // 6. Informe
    await p.selectOption("#p0", "Sí");
    await p.click("#informe");
    informe.estadoInforme = await p.textContent("#estadoInforme");
    informe.registro = (await p.inputValue("#textoInforme")).split("\n");
    await p.reload();
    informe.registroSobreviveRecarga = await p.evaluate(() => lineas.length > 5);
    await ctx.close();
  }
  await navegador.close();
  console.log(JSON.stringify({ ...informe, errores }, null, 1));
  process.exit(errores.length ? 1 : 0);
})().catch((e) => { console.error(e); process.exit(1); });
