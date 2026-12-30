// Recorre en local la ayuda hablada (ADR 0025, paso 1) con un micrófono falso de Chrome y la voz del navegador simulada: los estados del botón, cada forma de salir (se borra y se
// suelta el micrófono), los fallos, las preferencias y la lectura por pasos. Las respuestas de /Ayuda/Hablar son inventadas: no sale nada hacia Mistral.
// La aplicación necesita IA__Ayuda__ApiKey con cualquier valor, y el centro de la cuenta, el módulo de voz con la ficha 2.
// Uso: PERFIL=auxiliar|enfermeria SUJETO=… [ENLACE=…] SALIDA="<scratchpad>/hablada" [BASE_URL=…] node recorrido-ayuda-hablada.js. Sale con código 1 si algo no va como debe.
const path = require("path");
const { base, salida, abrirChrome, contexto, errores, entrar, desborde } = require("./comun");
const perfil = process.env.PERFIL;
const inicio = perfil === "auxiliar" ? "/Auxiliar" : "/Enfermeria";
const mal = [];
const ok = (bien, que) => { if (!bien) mal.push(que); };
// La espera deja terminar el cambio de color de Bootstrap.
const foto = async (page, nombre) => { await page.waitForTimeout(250); await page.screenshot({ path: path.join(salida, `${perfil}-${nombre}.png`) }); };

const ficha = (titulo) => ({
  titulo, antes: ["Tener la sesión <strong>abierta</strong>."], enlace: "/Guia/para-todos#TOD-05",
  pasos: [{ html: "Pulsa <strong>Mi cuenta</strong>.", decir: "Pulsa Mi cuenta." }, { html: "Pulsa <strong>Guardar</strong>.", decir: "Pulsa Guardar." }],
});
const contestada = { fin: "contestada", entendido: "¿Cómo cambio mi contraseña?", decir: "Hay 2 fichas. La primera: ¿Cómo cambio mi contraseña?", avisos: [], fichas: [ficha("¿Cómo cambio mi contraseña?"), ficha("¿Cómo entro?")] };
const urgente = {
  fin: "no-se-contesta", entendido: "Se ha caído un residente", decir: "ResidApp no avisa a nadie. Activa ya el protocolo del centro. Si es una emergencia, llama al 112.",
  avisos: ["Si está pasando ahora, no dejes sola a la persona y avisa ya según el protocolo del centro. Si es una emergencia, llama al 112. Esta ayuda no avisa a nadie. Regístralo después."], fichas: [ficha("¿Cómo registro un cambio prioritario?")],
};

// La voz del navegador, simulada: apunta lo que se dice y termina cuando se le pide. Y los micrófonos que se abren, para ver que se sueltan.
const ocultarPagina = () => { Object.defineProperty(document, "hidden", { value: true, configurable: true }); document.dispatchEvent(new Event("visibilitychange")); };
const simular = () => {
  window.dicho = [];
  window.pistas = [];
  let ahora = null;
  class Frase { constructor(texto) { this.text = texto; } }
  window.SpeechSynthesisUtterance = Frase;
  Object.defineProperty(window, "speechSynthesis", {
    value: {
      getVoices: () => [{ lang: "es-ES", localService: true }], addEventListener() {},
      cancel() { const a = ahora; ahora = null; if (a) setTimeout(() => a.onerror?.(), 0); },
      speak(f) { ahora = f; if (f.volume !== 0) window.dicho.push(f.text); },
    },
  });
  window.acabarVoz = () => { const a = ahora; ahora = null; a?.onend?.(); };
  const abrir = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
  navigator.mediaDevices.getUserMedia = async (o) => { const f = await abrir(o); window.pistas.push(...f.getTracks()); return f; };
};

(async () => {
  const browser = await abrirChrome(["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"]);
  const primero = await contexto(browser, "claro");
  await (await entrar(primero)).close();
  const storageState = await primero.storageState();
  await primero.close();

  const abrir = async (aspecto, respuesta = contestada, espera = 0) => {
    const ctx = await contexto(browser, aspecto, { storageState, permissions: ["microphone"] });
    await ctx.addInitScript(simular);
    const page = await ctx.newPage();
    page.on("console", (m) => m.type() === "error" && errores.push(`${aspecto} ${page.url()}: ${m.text()}`));
    page.on("pageerror", (e) => errores.push(`${aspecto} ${page.url()}: ${e.message}`));
    page.envios = [];
    await page.route("**/Ayuda/Hablar", async (r) => {
      page.envios.push({ tipo: r.request().headers()["content-type"], bytes: r.request().postDataBuffer()?.length ?? 0, token: !!r.request().headers().requestverificationtoken });
      await new Promise((s) => setTimeout(s, espera));
      await (typeof respuesta === "function" ? respuesta(r) : r.fulfill({ json: respuesta })).catch(() => {});
    });
    await page.goto(base + inicio);
    await page.waitForSelector("#ayuda-boton", { state: "visible" });
    return { ctx, page };
  };
  const estado = (page, cual) => page.waitForFunction((c) => document.getElementById("ayuda-voz-boton").dataset.estado === c, cual, { timeout: 6000 });
  const texto = (page) => page.textContent("#ayuda-voz-estado");
  const suelto = (page) => page.evaluate(() => window.pistas.every((p) => p.readyState === "ended"));
  const escuchar = async (page) => { await page.click("#ayuda-boton"); await estado(page, "escuchando"); await page.waitForTimeout(500); };

  await Promise.all(["claro", "oscuro", "movil", "movil-oscuro"].map(async (aspecto) => {
    const { ctx, page } = await abrir(aspecto, contestada, 1500);
    ok((await page.getAttribute("#ayuda-boton use", "href")).endsWith("#dictado"), `${aspecto}: el botón no lleva micrófono`);
    await foto(page, `1-inicio-${aspecto}`);
    await escuchar(page);
    ok(await page.isHidden("#ayuda-pregunta"), `${aspecto}: el recuadro se ve mientras escucha`);
    ok(await page.evaluate(() => document.activeElement?.id) === "ayuda-voz-boton", `${aspecto}: el foco no está en «Parar y enviar»`);
    ok(/^0:0\d de 0:15$/.test(await page.innerText("#ayuda-voz-tiempo")), `${aspecto}: no se ve el tiempo`);
    await foto(page, `2-escuchando-${aspecto}`);
    ok(page.envios.length === 0, `${aspecto}: envía antes de tiempo`);
    await page.keyboard.press("Enter");
    await estado(page, "consultando");
    await page.waitForTimeout(150);
    await foto(page, `3-consultando-${aspecto}`);
    await estado(page, "respondiendo");
    ok(page.envios.length === 1 && page.envios[0].tipo === "audio/webm" && page.envios[0].bytes > 100 && page.envios[0].token, `${aspecto}: envío raro ${JSON.stringify(page.envios)}`);
    ok(await suelto(page), `${aspecto}: el micrófono sigue abierto al contestar`);
    ok(await page.inputValue("#ayuda-pregunta") === contestada.entendido, `${aspecto}: no se ve lo entendido`);
    ok(await page.evaluate(() => { const a = document.getElementById("ayuda-voz-aviso").getBoundingClientRect(); return a.top >= document.querySelector("#ayuda-panel .offcanvas-body").getBoundingClientRect().top - 1 && a.bottom <= innerHeight; }), `${aspecto}: el aviso fijo queda fuera de la vista al contestar`);
    await foto(page, `4-respondiendo-${aspecto}`);
    await page.click("#ayuda-voz-boton");
    await estado(page, "disponible");
    ok(await page.isVisible("#ayuda-voz-repetir"), `${aspecto}: no queda «Repítemelo»`);
    // Abrir la ficha lee el primer paso; «Siguiente paso», el segundo.
    await page.click("#ayuda-respuesta details summary");
    await estado(page, "respondiendo");
    await page.waitForTimeout(150);
    await foto(page, `5-pasos-${aspecto}`);
    await page.click("#ayuda-respuesta details button");
    ok(JSON.stringify(await page.evaluate(() => window.dicho)) === JSON.stringify([contestada.decir, "Paso 1. Pulsa Mi cuenta.", "Paso 2. Pulsa Guardar."]), `${aspecto}: ha dicho ${await page.evaluate(() => window.dicho.join(" | "))}`);
    await page.evaluate(() => window.acabarVoz());
    await estado(page, "disponible");
    ok(await page.evaluate(() => { const b = document.querySelector("#ayuda-panel .offcanvas-body"); return b.scrollWidth <= b.clientWidth; }) && await desborde(page) === 0, `${aspecto}: se desborda`);
    ok(await suelto(page), `${aspecto}: el micrófono se ha vuelto a abrir solo`);
    await ctx.close();
  }));

  // Cada forma de salir borra lo grabado, suelta el micrófono y no envía nada.
  const salidas = {
    descartar: (page) => page.click("#ayuda-voz-descartar"),
    escribir: (page) => page.click("#ayuda-voz-escribir"),
    cerrar: (page) => page.click("#ayuda-panel .offcanvas-header button"),
    escape: (page) => page.keyboard.press("Escape"),
    ocultar: (page) => page.evaluate(ocultarPagina),
    cortado: (page) => page.evaluate(() => window.pistas.forEach((p) => { p.stop(); })),
  };
  await Promise.all([
    ...Object.entries(salidas).map(async ([nombre, salirDe]) => {
      const { ctx, page } = await abrir("claro");
      await escuchar(page);
      await salirDe(page);
      await estado(page, "disponible");
      await page.waitForTimeout(600);
      ok(await suelto(page), `${nombre}: el micrófono sigue abierto`);
      ok(page.envios.length === 0, `${nombre}: se ha enviado`);
      if (nombre === "escribir") ok(await page.evaluate(() => document.activeElement?.id) === "ayuda-pregunta", "escribir: el foco no va al recuadro");
      if (nombre === "descartar") ok(/No se ha enviado nada/.test(await texto(page)), "descartar: no lo dice");
      await ctx.close();
    }),
    (async () => {
      const { ctx, page } = await abrir("movil");
      await escuchar(page);
      await page.waitForFunction(() => document.getElementById("ayuda-voz-boton").dataset.estado === "disponible", null, { timeout: 18000 });
      ok(/15 segundos/.test(await texto(page)) && page.envios.length === 0 && await suelto(page), "a los 15 segundos no se borra");
      await foto(page, "6-tope-movil");
      await ctx.close();
    })(),
    (async () => {
      const { ctx, page } = await abrir("movil", urgente);
      await escuchar(page);
      await page.click("#ayuda-voz-boton");
      await estado(page, "respondiendo");
      ok((await page.evaluate(() => window.dicho[0])) === urgente.decir, "urgencia: no dice la frase corta");
      ok((await page.textContent("#ayuda-respuesta .alert")) === urgente.avisos[0], "urgencia: no se ve el aviso entero");
      ok(await page.evaluate(() => document.querySelector("#ayuda-respuesta .alert").getBoundingClientRect().bottom <= innerHeight), "urgencia: el aviso queda fuera de la vista");
      await foto(page, "7-urgente-movil");
      await ctx.close();
    })(),
    (async () => {
      // Los fallos no se confunden con no haber entendido, y no se lee nada.
      const casos = [
        [(r) => r.abort(), "No se ha podido consultar."],
        [(r) => r.fulfill({ status: 500, body: "no" }), "No se ha podido consultar."],
        [(r) => r.fulfill({ status: 503, json: { mensaje: "No se ha podido pasar a texto lo que has dicho." } }), "No se ha podido pasar a texto"],
        [(r) => r.fulfill({ status: 429 }), "muchas veces seguidas"],
      ];
      await Promise.all(casos.map(async ([fallo, dice]) => {
        const { ctx, page } = await abrir("claro", fallo);
        await escuchar(page);
        await page.click("#ayuda-voz-boton");
        await page.waitForFunction((t) => document.getElementById("ayuda-voz-estado").textContent.includes(t), dice, { timeout: 6000 }).catch(() => mal.push(`fallo sin decir «${dice}»`));
        ok(await page.isVisible("#ayuda-pregunta") && (await page.evaluate(() => window.dicho.length)) === 0, `fallo «${dice}»: no deja escribir o lee algo`);
        await ctx.close();
      }));
    })(),
    (async () => {
      // Cerrar mientras consulta: la respuesta no llega después.
      const { ctx, page } = await abrir("claro", contestada, 1200);
      await escuchar(page);
      await page.click("#ayuda-voz-boton");
      await estado(page, "consultando");
      await page.keyboard.press("Escape");
      await page.waitForTimeout(1600);
      ok(await page.locator("#ayuda-respuesta details").count() === 0 && (await page.evaluate(() => window.dicho.length)) === 0, "cerrado a medias: llega la respuesta");
      await ctx.close();
    })(),
    (async () => {
      // Lo que ya ha salido no se da por borrado, y lo entendido no se queda a la vista al bloquear el aparato.
      const { ctx, page } = await abrir("claro", contestada, 700);
      await escuchar(page);
      await page.click("#ayuda-voz-boton");
      await estado(page, "consultando");
      await page.click("#ayuda-voz-escribir");
      ok(/ya se había enviado/.test(await texto(page)), "escribir mientras consulta: no dice que ya se ha enviado");
      await page.click("#ayuda-voz-boton");
      await estado(page, "escuchando");
      await page.waitForTimeout(400);
      await page.click("#ayuda-voz-boton");
      await estado(page, "respondiendo");
      await page.evaluate(ocultarPagina);
      ok(await page.inputValue("#ayuda-pregunta") === "", "bloquear: lo dicho sigue escrito");
      await ctx.close();
    })(),
    (async () => {
      // Una búsqueda escrita que llega tarde no aparece mientras se habla ni tapa lo hablado.
      const { ctx, page } = await abrir("claro", urgente);
      await page.route("**/Ayuda", async (r) => { await new Promise((s) => setTimeout(s, 1500)); await r.fulfill({ body: "<details><summary>TARDE</summary><ol><li>x</li></ol></details>", contentType: "text/html" }).catch(() => {}); });
      await escuchar(page);
      await page.click("#ayuda-voz-escribir");
      await page.fill("#ayuda-pregunta", "contraseña");
      await page.click("#ayuda-panel form button");
      await page.click("#ayuda-voz-boton");
      await estado(page, "escuchando");
      await page.waitForTimeout(400);
      await page.click("#ayuda-voz-boton");
      await estado(page, "respondiendo");
      await page.waitForTimeout(1500);
      ok(!/TARDE/.test(await page.textContent("#ayuda-respuesta")) && await page.isVisible("#ayuda-respuesta .alert"), "la búsqueda escrita tapa la respuesta hablada");
      await ctx.close();
    })(),
    (async () => {
      // Con el dictado del cambio en la pantalla se abre para escribir, y mientras graba no se abre otro micrófono.
      const { ctx, page } = await abrir("claro");
      await page.evaluate(() => { const b = document.createElement("button"); b.id = "dictado-boton"; b.setAttribute("aria-pressed", "true"); document.body.append(b); });
      await page.click("#ayuda-boton");
      await page.waitForFunction(() => document.activeElement?.id === "ayuda-pregunta", null, { timeout: 5000 });
      await page.click("#ayuda-voz-boton");
      await page.waitForTimeout(400);
      ok((await page.evaluate(() => window.pistas.length)) === 0 && /Termina antes el dictado/.test(await texto(page)), "graba a la vez que el dictado");
      await ctx.close();
    })(),
    (async () => {
      // Se cierra mientras el permiso del micrófono sigue pendiente: al llegar, se suelta.
      const { ctx, page } = await abrir("claro");
      await page.evaluate(() => { const antes = navigator.mediaDevices.getUserMedia; navigator.mediaDevices.getUserMedia = async (o) => { await new Promise((s) => setTimeout(s, 1000)); return antes(o); }; });
      await page.click("#ayuda-boton");
      await estado(page, "abriendo");
      await page.waitForTimeout(400);
      await page.keyboard.press("Escape");
      await page.waitForFunction(() => window.pistas.length > 0, null, { timeout: 5000 });
      await page.waitForTimeout(200);
      ok(await suelto(page), "cerrar con el permiso pendiente: el micrófono se queda abierto");
      await ctx.close();
    })(),
    (async () => {
      // Un navegador que no puede grabar: la ayuda escrita, con su icono.
      const ctx = await contexto(browser, "claro", { storageState });
      await ctx.addInitScript(() => { delete window.MediaRecorder; });
      const page = await ctx.newPage();
      await page.goto(base + inicio);
      await page.click("#ayuda-boton");
      await page.waitForFunction(() => document.activeElement?.id === "ayuda-pregunta", null, { timeout: 5000 });
      ok(await page.isHidden("#ayuda-voz") && (await page.getAttribute("#ayuda-boton use", "href")).endsWith("#ayuda") && !/hablando/.test(await page.textContent("#ayuda-boton")), "sin poder grabar: ofrece hablar");
      await ctx.close();
    })(),
    (async () => {
      // Sin permiso del micrófono.
      const { ctx, page } = await abrir("claro");
      await page.evaluate(() => { navigator.mediaDevices.getUserMedia = async () => { throw new DOMException("no", "NotAllowedError"); }; });
      await page.click("#ayuda-boton");
      await page.waitForFunction(() => document.getElementById("ayuda-voz-estado").textContent.includes("No hay permiso"), null, { timeout: 5000 });
      ok(await page.isVisible("#ayuda-pregunta"), "sin permiso: no deja escribir");
      await foto(page, "8-sin-permiso-claro");
      await ctx.close();
    })(),
    (async () => {
      // Las preferencias, que se recuerdan, y la pregunta escrita, que solo se lee al pedirlo.
      const { ctx, page } = await abrir("movil");
      await escuchar(page);
      await page.click("#ayuda-voz-escribir");
      await page.check("#ayuda-voz-abrir-escribir");
      await page.check("#ayuda-voz-sin-leer");
      await foto(page, "9-preferencias-movil");
      await page.reload();
      await page.click("#ayuda-boton");
      await page.waitForFunction(() => document.activeElement?.id === "ayuda-pregunta", null, { timeout: 5000 });
      ok((await page.evaluate(() => window.pistas.length)) === 0, "abrir para escribir: abre el micrófono");
      await page.fill("#ayuda-pregunta", "¿Cómo cambio mi contraseña?");
      await page.click("#ayuda-panel form button");
      await page.click("#ayuda-respuesta details summary");
      await page.waitForTimeout(200);
      ok((await page.evaluate(() => window.dicho.length)) === 0, "escrita: lee sola");
      await page.locator("#ayuda-respuesta details").first().getByRole("button", { name: "Escuchar los pasos" }).click();
      ok(/^Paso 1\. /.test((await page.evaluate(() => window.dicho[0])) ?? ""), "escrita: «Escuchar los pasos» no lee");
      await page.click("#ayuda-voz-boton"); // Callar
      await page.click("#ayuda-voz-boton"); // Hablar
      await estado(page, "escuchando");
      await page.waitForTimeout(400);
      const antes = await page.evaluate(() => window.dicho.length);
      await page.click("#ayuda-voz-boton");
      await page.waitForSelector("#ayuda-respuesta details");
      ok((await page.evaluate(() => window.dicho.length)) === antes, "sin leer: lee la respuesta");
      await ctx.close();
    })(),
  ]);

  await browser.close();
  const deVerdad = errores.filter((e) => !/Failed to load resource|ERR_FAILED/.test(e));
  console.log(JSON.stringify({ perfil, mal, errores: deVerdad }, null, 1));
  process.exit(mal.length || deVerdad.length ? 1 : 0);
})().catch((e) => { console.error(perfil, e.message.slice(0, 900), JSON.stringify(mal)); process.exit(1); });
