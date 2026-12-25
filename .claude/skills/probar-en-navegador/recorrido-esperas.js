// Recorre las señales de espera (guía de diseño, «Señales de lo que está pasando»): el dictado, las passkeys, importar y las descargas. Retiene cada respuesta del servidor
// para mirar lo que se ve entre tanto, y la suelta: las respuestas son las de verdad, salvo la del dictado, que la simula el navegador (no llama a Mistral).
// Uso, con la app en local arrancada con IA__Mistral__ApiKey=clave-ficticia (el dictado se ofrece, pero la clave no vale) y una cuenta de Administración recién sembrada:
//   mapfile -t cuenta < <(bash sembrar.sh); SUJETO="${cuenta[0]}" ENLACE="${cuenta[1]}" SALIDA=<carpeta> node recorrido-esperas.js
// Usa además almendros-orlando-auxiliar (no pulsa «Continuar») y almendros-orlando-enfermeria (descarga un informe de derivación, que queda en la auditoría).
const fs = require("fs");
const path = require("path");
const { base, salida, abrirChrome, contexto, errores, entrar, leerCredenciales, codigoTotp, desborde } = require(path.join(__dirname, "comun.js"));

const datos = (fichero) => path.join(__dirname, "datos", fichero);
const informe = { fallos: [], notas: {}, desborde: {} };
const comprueba = (cond, que) => { if (!cond) informe.fallos.push(que); };

// Retiene la petición que coincide hasta que se llama a lo que devuelve; «responde», si no es la respuesta de verdad.
async function retener(page, patron, responde) {
  let soltar;
  let llega;
  const llegada = new Promise((ok) => { llega = ok; });
  await page.route(patron, async (ruta) => {
    const suelta = new Promise((ok) => { soltar = ok; });
    llega();
    await suelta;
    await (responde ? responde(ruta) : ruta.continue());
  }, { times: 1 });
  // Con límite: si la petición no sale nunca, el recorrido dice cuál en vez de quedarse esperando.
  const tarde = () => new Promise((_, no) => { setTimeout(() => no(new Error(`no ha salido la petición ${patron}`)), 20000).unref(); });
  return { get llegada() { return Promise.race([llegada, tarde()]); }, soltar: () => soltar() };
}

// Hay algo moviéndose dentro (el círculo o el punto), también con «menos movimiento».
const seMueve = (page, sel) => page.locator(sel).first().evaluate((e) => e.getAnimations({ subtree: true }).some((a) => a.playState === "running" && a.animationName));
const texto = async (page, sel) => (await page.locator(sel).first().innerText()).trim();

// El mismo momento en claro, oscuro y móvil, sin repetir los pasos.
async function capturas(page, nombre) {
  for (const [aspecto, tamano, colorScheme] of [["claro", { width: 1280, height: 900 }, "light"], ["oscuro", { width: 1280, height: 900 }, "dark"], ["movil", { width: 375, height: 800 }, "light"], ["movil-oscuro", { width: 375, height: 800 }, "dark"]]) {
    await page.setViewportSize(tamano);
    await page.emulateMedia({ colorScheme });
    informe.desborde[`${nombre} ${aspecto}`] = await desborde(page);
    await page.screenshot({ path: path.join(salida, `${nombre}-${aspecto}.png`) });
  }
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.emulateMedia({ colorScheme: "light" });
}

async function espera(page, boton, dice, nombre) {
  comprueba((await texto(page, boton)) === dice, `${nombre}: el botón dice «${await texto(page, boton)}» y no «${dice}»`);
  comprueba(await seMueve(page, boton), `${nombre}: el círculo se mueve`);
  comprueba((await page.locator(boton).first().getAttribute("aria-disabled")) === "true", `${nombre}: el botón consta como ocupado`);
  comprueba((await page.locator(boton).first().evaluate((e) => getComputedStyle(e).opacity)) === "1", `${nombre}: el texto no se atenúa`);
}

async function dictado(browser) {
  const ctx = await contexto(browser, "claro", { reducedMotion: "reduce" });
  await ctx.grantPermissions(["microphone"], { origin: base });
  await ctx.addInitScript(() => {
    const abrir = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
    window.__microfonos = 0;
    navigator.mediaDevices.getUserMedia = async (o) => { window.__microfonos++; await new Promise((r) => { window.__abre = r; }); return abrir(o); };
  });
  const page = await entrar(ctx, "almendros-orlando-auxiliar", null);
  await page.goto(`${base}/Auxiliar`);
  const href = await page.$$eval('a[href*="/Auxiliar/Registro"]', (as) => as.find((a) => !/Integrado/i.test(a.textContent))?.href);
  if (!href) throw new Error("almendros-orlando-auxiliar no tiene residentes.");
  await page.goto(href);
  await Promise.all([page.waitForNavigation(), page.click('a[href*="RegistrarCambio"]')]);
  await page.waitForSelector("#dictado:not([hidden])");
  const boton = "#dictado-boton";

  await page.click(boton);
  await espera(page, boton, "Abriendo…", "dictado, al abrir");
  comprueba((await texto(page, "#dictado-estado")).startsWith("Abriendo el micrófono…"), "dictado: dice que abre el micrófono");
  comprueba(!(await page.locator(".senal-grabando").count()), "dictado: sin punto rojo mientras no graba");
  await page.click(boton, { force: true });
  comprueba((await page.evaluate(() => window.__microfonos)) === 1, "dictado: pulsar dos veces no abre dos micrófonos");
  await capturas(page, "1-dictado-abriendo");
  await page.evaluate(() => window.__abre());

  await page.waitForSelector("#dictado-estado.senal-grabando");
  comprueba((await texto(page, boton)) === "Parar" && (await page.getAttribute(boton, "aria-pressed")) === "true", "dictado: al grabar, el botón es «Parar»");
  comprueba((await page.getAttribute(boton, "aria-disabled")) === null, "dictado: «Parar» se puede pulsar");
  comprueba(await seMueve(page, "#dictado-estado"), "dictado: el punto rojo late");
  await page.waitForTimeout(1200);
  await capturas(page, "2-dictado-grabando");

  const envio = await retener(page, "**/DictarCambio*", (ruta) => ruta.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ transcripcion: "Texto simulado.", areas: [] }) }));
  await page.click(boton);
  await envio.llegada;
  await espera(page, boton, "Procesando…", "dictado, al procesar");
  await page.waitForFunction(() => /^[1-9] s$/.test(document.getElementById("dictado-tiempo").textContent));
  comprueba(!(await page.locator(".senal-grabando").count()), "dictado: al parar ya no hay punto rojo");
  await capturas(page, "3-dictado-procesando");
  envio.soltar();
  await page.waitForFunction(() => document.getElementById("dictado-boton").innerText.trim() === "Grabar");
  comprueba((await texto(page, "#dictado-estado")).startsWith("No se ha entendido nada") && (await page.textContent("#dictado-tiempo")) === "", "dictado: al acabar dice el resultado y para de contar");

  // Sin permiso, el botón vuelve a servir.
  await page.evaluate(() => { navigator.mediaDevices.getUserMedia = async () => { throw new DOMException("no", "NotAllowedError"); }; });
  await page.click(boton);
  await page.waitForFunction(() => document.getElementById("dictado-estado").textContent.startsWith("No hay permiso"));
  comprueba((await texto(page, boton)) === "Grabar", "dictado: sin permiso vuelve a «Grabar»");
  await ctx.close();
}

async function administracion(browser) {
  const ctx = await contexto(browser, "claro", { acceptDownloads: true });
  const page = await entrar(ctx);
  const sujeto = process.env.SUJETO;

  // Importar: el botón pulsado y, al cambiar un desplegable, junto a él.
  await page.goto(`${base}/Administracion/Importar`);
  await page.click('label[for="entidad-Residentes"]');
  await page.setInputFiles("#fichero", datos("residentes-erp.csv"));
  await page.evaluate(() => { document.querySelector("form[data-intercambio] button[type=submit]").id = "analizar"; });
  let envio = await retener(page, "**/ImportarAnalizar");
  await page.click("#analizar");
  await envio.llegada;
  await espera(page, "#analizar", "Procesando…", "importar");
  await capturas(page, "4-importar");
  envio.soltar();
  await page.waitForSelector("text=Columnas del fichero");
  comprueba((await texto(page, "#analizar")) === "Analizar el fichero", "importar: el botón vuelve a lo suyo");
  const pendiente = await page.locator('select[name^="SexoCodigos"]').filter({ has: page.locator('option[value=""]:checked') }).first().getAttribute("id");
  envio = await retener(page, "**/ImportarAnalizar");
  await page.selectOption(`#${pendiente}`, "unknown");
  await envio.llegada;
  comprueba(await page.locator(`#${pendiente} + .spinner-border`).isVisible(), "importar: al cambiar un desplegable, el círculo sale junto a él");
  envio.soltar();
  await page.waitForSelector('button:has-text("Ver la vista previa")');
  comprueba((await page.locator("[data-intercambio] .spinner-border").count()) === 0, "importar: no queda ningún círculo");

  // Exportar: espera, fichero, corte de la conexión y error del servidor.
  await page.goto(`${base}/Administracion/Exportar`);
  await page.evaluate(() => { document.querySelectorAll("form[data-descarga] button").forEach((b, i) => { b.id = `descarga-${i}`; }); });
  const censo = await page.locator("form[data-descarga]:has-text('censo') button").getAttribute("id");
  envio = await retener(page, "**/Administracion/Exportar");
  const llega = page.waitForEvent("download");
  await page.click(`#${censo}`);
  await envio.llegada;
  await espera(page, `#${censo}`, "Preparando el fichero…", "exportar");
  await page.click(`#${censo}`, { force: true });
  await capturas(page, "5-exportar");
  envio.soltar();
  const fichero = await llega;
  await fichero.saveAs(path.join(salida, "censo.csv"));
  const contenido = fs.readFileSync(path.join(salida, "censo.csv"), "utf8");
  informe.notas.censo = { nombre: fichero.suggestedFilename(), bytes: contenido.length, cabecera: contenido.split("\n")[0].trim() };
  comprueba(/\.csv$/.test(fichero.suggestedFilename()) && contenido.charCodeAt(0) === 0xfeff, "exportar: llega el CSV con su nombre y su marca UTF-8");
  await page.waitForFunction((id) => document.getElementById(id).innerText === "Descargar el censo de residentes", censo);
  const antes = errores.length;
  await page.route("**/Administracion/Exportar", (ruta) => ruta.abort(), { times: 1 });
  await page.click(`#${censo}`);
  await page.waitForSelector("[data-descarga-fallo]");
  comprueba((await texto(page, "[data-descarga-fallo]")) === "No se ha podido descargar. Comprueba la conexión y vuelve a intentarlo." && (await page.locator(".btn[data-enviando]").count()) === 0, "exportar: si se corta, lo dice y el botón vuelve");
  errores.length = antes; // Chrome apunta el corte provocado
  await capturas(page, "6-exportar-cortada");
  await page.evaluate((id) => { const i = document.createElement("input"); i.type = "hidden"; i.name = "plantillaId"; i.value = "11111111-1111-1111-1111-111111111111"; document.getElementById(id).form.append(i); }, censo);
  await Promise.all([page.waitForNavigation(), page.click(`#${censo}`)]);
  informe.notas.plantillaInexistente = await texto(page, ".alert-danger");

  // Passkeys, con un dispositivo simulado por Chrome: añadir una y entrar con ella. Lo que tarda la persona en confirmarlo lo retiene __confirma.
  await ctx.addInitScript(() => {
    for (const que of ["create", "get"]) {
      const real = navigator.credentials[que].bind(navigator.credentials);
      navigator.credentials[que] = async (o) => { await new Promise((ok) => { window.__confirma = ok; }); return real(o); };
    }
  });
  const cdp = await ctx.newCDPSession(page);
  await cdp.send("WebAuthn.enable");
  await cdp.send("WebAuthn.addVirtualAuthenticator", { options: { protocol: "ctap2", transport: "internal", hasResidentKey: true, hasUserVerification: true, isUserVerified: true, automaticPresenceSimulation: true } });
  await page.goto(`${base}/Cuenta`);
  const { contrasena, clave } = leerCredenciales()[sujeto];
  const alta = "#passkey-alta button[type=submit]";
  // Hace falta un código que no se haya usado al entrar.
  const usado = codigoTotp(clave);
  while (codigoTotp(clave) === usado) await page.waitForTimeout(1000);
  await page.fill("#passkey-nombre", "Dispositivo simulado");
  await page.fill("#passkey-contrasena", contrasena);
  await page.fill("#passkey-codigo", codigoTotp(clave));
  envio = await retener(page, "**/PasskeyOpciones");
  await page.click(alta);
  await envio.llegada;
  await espera(page, alta, "Un momento…", "añadir passkey");
  envio.soltar();
  await page.waitForFunction((s) => document.querySelector(s).innerText.trim() === "Confírmalo en tu dispositivo…", alta);
  await espera(page, alta, "Confírmalo en tu dispositivo…", "añadir passkey");
  await page.locator(alta).scrollIntoViewIfNeeded();
  await capturas(page, "7-passkey-alta");
  envio = await retener(page, "**/PasskeyAlta");
  await page.evaluate(() => window.__confirma());
  await envio.llegada;
  await espera(page, alta, "Guardando la passkey…", "añadir passkey");
  const recarga = page.waitForNavigation();
  envio.soltar();
  await recarga;
  comprueba((await page.textContent("body")).includes("Dispositivo simulado"), "añadir passkey: queda en la lista");

  await ctx.clearCookies();
  await page.goto(`${base}/Acceso/Entrar`);
  const boton = "#entrar-passkey";
  envio = await retener(page, "**/Passkey/OpcionesEntrada");
  await page.click(boton);
  await envio.llegada;
  await espera(page, boton, "Un momento…", "entrar con passkey");
  envio.soltar();
  await page.waitForFunction((s) => document.querySelector(s).innerText.trim() === "Confírmalo en tu dispositivo…", boton);
  await capturas(page, "8-passkey-entrar");
  envio = await retener(page, "**/Passkey/Entrar");
  await page.evaluate(() => window.__confirma());
  await envio.llegada;
  await espera(page, boton, "Entrando…", "entrar con passkey");
  const entrada = page.waitForURL((u) => !u.pathname.startsWith("/Acceso"));
  envio.soltar();
  await entrada;

  // Si no se puede, el botón vuelve y se dice.
  await ctx.clearCookies();
  await page.goto(`${base}/Acceso/Entrar`);
  await page.route("**/Passkey/OpcionesEntrada", (ruta) => ruta.abort(), { times: 1 });
  const previos = errores.length;
  await page.click(boton);
  await page.waitForSelector("#passkey-entrada-error:not([hidden])");
  errores.length = previos;
  comprueba((await texto(page, boton)) === "Entrar con passkey" && (await page.getAttribute(boton, "aria-disabled")) === null, "entrar con passkey: si falla, el botón vuelve");
  await ctx.close();
}

async function pdf(browser) {
  // Las peticiones GET las hace el service worker y ahí no se pueden retener: esta mitad va sin él y la otra, con él.
  const sinSw = await contexto(browser, "claro", { acceptDownloads: true, serviceWorkers: "block" });
  let page = await entrar(sinSw, "almendros-orlando-enfermeria", null);
  // Pilar tiene una derivación con su informe firmado (preparar-almendros.js).
  const residente = (n) => `1A000000-0000-4000-8000-00000000000${n}`;
  await page.goto(`${base}/Enfermeria/Historial?residenteId=${residente(6)}`);
  await Promise.all([page.waitForNavigation(), page.click('a:has-text("Ver línea temporal")')]);
  const enlace = "a[data-descarga]";
  if (!(await page.locator(enlace).count())) throw new Error("Pilar no tiene ningún informe: pasa antes preparar-almendros.js.");
  informe.notas.pantallaPdf = new URL(page.url()).pathname;
  const decia = await texto(page, enlace);
  const envio = await retener(page, "**/InformeDerivacion*");
  const llega = page.waitForEvent("download");
  await page.locator(enlace).first().click();
  await envio.llegada;
  await espera(page, enlace, "Preparando el fichero…", "PDF");
  await page.locator(enlace).first().scrollIntoViewIfNeeded();
  await capturas(page, "9-pdf");
  envio.soltar();
  const fichero = await llega;
  await fichero.saveAs(path.join(salida, "informe.pdf"));
  const bytes = fs.readFileSync(path.join(salida, "informe.pdf"));
  informe.notas.pdf = { nombre: fichero.suggestedFilename(), bytes: bytes.length };
  comprueba(bytes.subarray(0, 5).toString() === "%PDF-" && /\.pdf$/.test(fichero.suggestedFilename()), "PDF: llega el fichero, con su nombre");
  await page.waitForFunction(([s, d]) => document.querySelector(s).innerText.trim() === d, [enlace, decia]);
  // Lo mismo en el detalle del evento, con el service worker en marcha, como en la aplicación de verdad.
  const evento = await page.locator(enlace).first().evaluate((a) => new URL(a.href).searchParams.get("eventoId"));
  const ctx = await contexto(browser, "claro", { acceptDownloads: true, storageState: await sinSw.storageState() });
  await sinSw.close();
  page = await ctx.newPage();
  await page.goto(`${base}/Enfermeria/DetalleCambio?eventoId=${evento}`);
  await page.waitForFunction(() => navigator.serviceWorker.controller);
  const [otro] = await Promise.all([page.waitForEvent("download"), page.click('a[data-descarga]:has-text("Descargar el informe en PDF")')]);
  comprueba(otro.suggestedFilename() === fichero.suggestedFilename(), "PDF: el detalle del evento descarga el mismo informe");
  await page.waitForFunction((s) => !document.querySelector(s).hasAttribute("data-enviando"), enlace);
  // Con la sesión caducada no llega un fichero: se va a entrar, como siempre.
  await ctx.clearCookies();
  await page.locator(enlace).first().click();
  await page.waitForURL(/\/Acceso\/Entrar/);
  await ctx.close();
}

(async () => {
  const browser = await abrirChrome(["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"]);
  const partes = { dictado, administracion, pdf };
  const elegidas = (process.env.PARTES ?? "dictado,administracion,pdf").split(",");
  await Promise.all(elegidas.map((p) => partes[p](browser).catch((e) => informe.fallos.push(`${p}, excepción: ${e.message.split("\n").slice(0, 2).join(" ")}`))));
  await browser.close();
  for (const [k, v] of Object.entries(informe.desborde)) if (v > 0) informe.fallos.push(`desborde ${k}: ${v} px`);
  informe.desborde = `${Object.keys(informe.desborde).length} momentos mirados`;
  informe.erroresConsola = errores;
  console.log(JSON.stringify(informe, null, 2));
  process.exit(informe.fallos.length || errores.length ? 1 : 0);
})();
