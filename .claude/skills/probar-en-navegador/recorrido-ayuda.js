// Recorre en local la ayuda de uso por escrito (ADR 0024): panel, espera, foco, avisos clínicos, fallos de red, sesión terminada, ocultar el botón, sin
// almacenamiento, sin JavaScript e impresión. Entra con la cuenta almendros-orlando-<PERFIL>, ya dada de alta, y no escribe nada en la base.
// Uso: PERFIL=auxiliar|enfermeria SALIDA="<scratchpad>/ayuda" [BASE_URL=…] node recorrido-ayuda.js. Sale con código 1 si algo no va como debe.
const path = require("path");
const { base, salida, abrirChrome, contexto, errores, entrar, desborde } = require("./comun");
const perfil = process.env.PERFIL;
const inicio = perfil === "auxiliar" ? "/Auxiliar" : "/Enfermeria";
const duda = perfil === "auxiliar" ? "¿Cómo apunto un cambio?" : "¿Cómo paso un seguimiento al turno que entra?";
const mal = [];
const ok = (bien, que) => { if (!bien) mal.push(que); };
const foto = (page, nombre) => page.screenshot({ path: path.join(salida, `${perfil}-${nombre}.png`) });
const abierto = (page) => page.waitForFunction(() => document.activeElement?.id === "ayuda-pregunta", null, { timeout: 5000 });
const cerrado = (page) => page.waitForFunction(() => { const p = document.getElementById("ayuda-panel"); return !p.classList.contains("show") && !p.classList.contains("hiding"); });
const preguntar = async (page, texto) => { await page.fill("#ayuda-pregunta", texto); await page.click("#ayuda-panel form button"); };

(async () => {
  const browser = await abrirChrome();
  const primero = await contexto(browser, "claro");
  const entrada = await entrar(primero, `almendros-orlando-${perfil}`);
  const storageState = await primero.storageState();
  await entrada.close();

  const abrir = async (aspecto, opciones = {}) => {
    const ctx = await contexto(browser, aspecto, { storageState, ...opciones });
    const page = await ctx.newPage();
    page.on("console", (m) => m.type() === "error" && errores.push(`${aspecto} ${page.url()}: ${m.text()}`));
    page.on("pageerror", (e) => errores.push(`${aspecto} ${page.url()}: ${e.message}`));
    return { ctx, page };
  };

  await Promise.all(["claro", "oscuro", "movil", "movil-oscuro"].map(async (aspecto) => {
    const { ctx, page } = await abrir(aspecto);
    await page.goto(base + inicio);
    await page.waitForSelector("#ayuda-boton", { state: "visible" });
    ok(await desborde(page) === 0, `${aspecto}: el inicio se desborda`);
    await foto(page, `1-inicio-${aspecto}`);
    await page.click("#ayuda-boton");
    await abierto(page);
    await page.waitForTimeout(400);
    await foto(page, `2-panel-${aspecto}`);
    // La espera se ve en el botón; una segunda pulsación no repite.
    let veces = 0;
    await page.route("**/Ayuda", async (r) => { veces++; await new Promise((s) => setTimeout(s, 700)); await r.continue(); });
    await preguntar(page, duda);
    ok((await page.textContent("#ayuda-panel form button")).includes("Buscando…"), `${aspecto}: no dice «Buscando…»`);
    ok(await page.isVisible("#ayuda-panel form button .spinner-border"), `${aspecto}: no se mueve nada`);
    if (aspecto === "movil") await foto(page, `3-buscando-${aspecto}`);
    await page.click("#ayuda-panel form button", { force: true });
    await page.waitForSelector("#ayuda-respuesta details");
    ok(veces === 1, `${aspecto}: ha preguntado ${veces} veces`);
    ok((await page.textContent("#ayuda-panel form button")).trim() === "Preguntar", `${aspecto}: el botón no vuelve`);
    ok(/fichas? parecidas?/.test(await page.textContent("#ayuda-estado")), `${aspecto}: no se anuncia`);
    await foto(page, `4-respuesta-${aspecto}`);
    await page.click("#ayuda-respuesta details summary");
    await page.waitForTimeout(150);
    await foto(page, `5-ficha-${aspecto}`);
    ok(await page.evaluate(() => { const b = document.querySelector("#ayuda-panel .offcanvas-body"); return b.scrollWidth <= b.clientWidth; }), `${aspecto}: el panel se desborda`);
    // Con Escape se cierra, el foco vuelve al botón, el recuadro queda vacío y la respuesta sigue.
    await page.keyboard.press("Escape");
    await cerrado(page);
    ok(await page.evaluate(() => document.activeElement?.id) === "ayuda-boton", `${aspecto}: el foco no vuelve al botón`);
    ok(await page.inputValue("#ayuda-pregunta") === "", `${aspecto}: el recuadro no se vacía`);
    ok(await page.locator("#ayuda-respuesta details").count() > 0, `${aspecto}: la respuesta se pierde`);
    await ctx.close();
  }));

  // Lo clínico, lo que no se encuentra y los fallos.
  await Promise.all([
    (async () => {
      const { ctx, page } = await abrir("movil");
      await page.goto(base + inicio);
      await page.click("#ayuda-boton");
      await abierto(page);
      await preguntar(page, "La noto más dormida de lo normal, ¿es grave?");
      await page.waitForSelector("#ayuda-respuesta .alert");
      await foto(page, "6-clinica-movil");
      // Urgencia y tratamiento a la vez: primero lo urgente.
      await preguntar(page, "Tiene 38 de fiebre, ¿le doy paracetamol?");
      await page.waitForFunction(() => document.querySelectorAll("#ayuda-respuesta .alert").length === 2);
      const avisos = await page.locator("#ayuda-respuesta .alert").allTextContents();
      ok(/Si está pasando ahora/.test(avisos[0]) && /tratamientos/.test(avisos[1]), `avisos en otro orden: ${avisos.map((t) => t.trim()).join(" / ")}`);
      await foto(page, "6b-dos-avisos-movil");
      await preguntar(page, "xilófono");
      await page.waitForFunction(() => document.getElementById("ayuda-respuesta").textContent.includes("No encuentro"));
      await foto(page, "7-nada-movil");
      // La Guía se abre aparte: no se pierde la pantalla en la que se estaba.
      const antes = page.url();
      const [otra] = await Promise.all([ctx.waitForEvent("page"), page.click("#ayuda-respuesta a[href*=\"/Guia\"]")]);
      await otra.waitForLoadState();
      ok(otra.url().includes("/Guia") && page.url() === antes, `la Guía no se abre aparte: ${otra.url()}`);
      await otra.close();
      await page.click("#ayuda-panel .offcanvas-header button");
      await cerrado(page);
      await ctx.close();
    })(),
    (async () => {
      const { ctx, page } = await abrir("claro");
      await page.goto(base + inicio);
      await page.click("#ayuda-boton");
      await abierto(page);
      const fallo = async (texto) => {
        await preguntar(page, duda);
        await page.waitForFunction((t) => !document.getElementById("ayuda-fallo").hidden && document.getElementById("ayuda-fallo").textContent.includes(t), texto, { timeout: 5000 });
        ok(await page.locator("#ayuda-respuesta details").count() === 0, `fallo «${texto}» con fichas de antes`);
        ok(await page.inputValue("#ayuda-pregunta") === duda, `fallo «${texto}»: se pierde lo escrito`);
        ok((await page.textContent("#ayuda-panel form button")).trim() === "Preguntar", `fallo «${texto}»: el botón no vuelve`);
      };
      await page.route("**/Ayuda", (r) => r.abort());
      await fallo("No se ha podido buscar. Vuelve a intentarlo.");
      await foto(page, "8-fallo-claro");
      await page.unroute("**/Ayuda");
      await page.route("**/Ayuda", (r) => r.fulfill({ status: 500, body: "no" }));
      await fallo("No se ha podido buscar. Vuelve a intentarlo.");
      await page.unroute("**/Ayuda");
      await page.route("**/Ayuda", (r) => r.fulfill({ status: 429 }));
      await fallo("Has preguntado muchas veces seguidas.");
      await page.unroute("**/Ayuda");
      // Cerrar mientras busca: no queda ni fallo ni espera al volver a abrir.
      await page.route("**/Ayuda", async (r) => { await new Promise((s) => setTimeout(s, 1500)); await r.continue().catch(() => {}); });
      await preguntar(page, duda);
      await page.keyboard.press("Escape");
      await cerrado(page);
      await page.waitForTimeout(1700);
      ok(await page.locator("#ayuda-respuesta details").count() === 0, "cerrado a medias: llega la respuesta");
      ok(!(await page.evaluate(() => !document.getElementById("ayuda-fallo").hidden)), "cerrado a medias: queda un fallo");
      ok((await page.evaluate(() => document.querySelector("#ayuda-panel form button").textContent.trim())) === "Preguntar", "cerrado a medias: el botón sigue esperando");
      await page.unroute("**/Ayuda");
      // La sesión ha terminado: otra pestaña ha salido.
      await page.click("#ayuda-boton");
      await abierto(page);
      await ctx.clearCookies({ name: "residapp_sesion" });
      await fallo("tu sesión ha terminado");
      await ctx.close();
    })(),
    (async () => {
      // Ocultarlo desde la cabecera, que se recuerde, que no se vea con otra cuenta y volver a mostrarlo.
      const { ctx, page } = await abrir("claro");
      await page.goto(base + inicio);
      await page.waitForSelector("#ayuda-boton", { state: "visible" });
      const claves = () => page.evaluate(() => Object.keys(localStorage).filter((k) => k.startsWith("residapp-ayuda")));
      ok((await claves()).length === 0, "guarda algo sin ocultarlo");
      const menu = page.locator("nav .dropdown", { has: page.locator("#ayuda-alternar") }).locator("button.dropdown-toggle");
      await menu.click();
      await page.waitForTimeout(200);
      await foto(page, "9-menu-claro");
      await page.click("#ayuda-alternar");
      ok(!(await page.isVisible("#ayuda-boton")), "no se oculta");
      const guardadas = await claves();
      ok(guardadas.length === 1 && /^residapp-ayuda-oculta:[0-9a-f-]{36}$/.test(guardadas[0]), `clave rara: ${guardadas}`);
      await page.reload();
      ok(!(await page.isVisible("#ayuda-boton")), "al recargar vuelve a salir");
      ok(await page.evaluate(() => getComputedStyle(document.body).paddingBottom) === "0px", "oculto, sigue dejando sitio");
      await menu.click();
      ok((await page.textContent("#ayuda-alternar")).includes("Mostrar el botón de ayuda"), "el menú no dice «Mostrar»");
      await page.click("#ayuda-alternar");
      ok(await page.isVisible("#ayuda-boton"), "no vuelve a salir");
      ok((await claves()).length === 0, "la clave no se borra al mostrarlo");
      await page.emulateMedia({ media: "print" });
      ok(!(await page.isVisible("#ayuda-boton")), "sale al imprimir");
      await ctx.close();
    })(),
    (async () => {
      // Sin almacenamiento, el botón se ve y se puede ocultar en esa página.
      const { ctx, page } = await abrir("movil");
      await page.addInitScript(() => Object.defineProperty(window, "localStorage", { get() { throw new Error("bloqueado"); } }));
      await page.goto(base + inicio);
      await page.waitForSelector("#ayuda-boton", { state: "visible" });
      await ctx.close();
      // Sin JavaScript queda la página, con su enlace en el pie.
      const sin = await abrir("movil", { javaScriptEnabled: false });
      await sin.page.goto(base + inicio);
      ok(!(await sin.page.isVisible("#ayuda-boton")), "sin JavaScript sale un botón que no hace nada");
      await sin.page.click('footer a[href="/Ayuda"]');
      await sin.page.fill("#ayuda-pregunta", duda);
      await sin.page.click("main form button");
      ok(await sin.page.locator("main details").count() > 0, "sin JavaScript no contesta");
      ok(!sin.page.url().includes("?"), "la pregunta va en la dirección");
      await foto(sin.page, "10-sin-javascript-movil");
      await sin.ctx.close();
    })(),
  ]);

  await browser.close();
  const deVerdad = errores.filter((e) => !/Failed to load resource|ERR_FAILED/.test(e));
  console.log(JSON.stringify({ perfil, mal, errores: deVerdad }, null, 1));
  process.exit(mal.length || deVerdad.length ? 1 : 0);
})().catch((e) => { console.error(perfil, e.message.slice(0, 900), JSON.stringify(mal)); process.exit(1); });
