// Recorrido de «Pregunta a ResidApp» (/pendientes-cj/pregunta, ADR 0022) en Chrome sin interfaz. Pasó en local en todos sus modos y, el 2026-12-22, en Azure dev
// (MODO=dev y caducada). Sale con código 1 si algo no es lo esperado, hay errores de consola o desplazamiento lateral.
// Uso: BASE_URL=<app> SALIDA=<carpeta de capturas> CARPETA=<carpeta de respuestas de la app> MODO=<modo> node recorrido-pregunta.js
// En local: la app como en el paso 2 de SKILL.md (con --urls y un puerto propio, si hay otra sesión), con PendientesCj__CarpetaRespuestas=<CARPETA> y, según el
// modo, estos ajustes PendientesCj__Pregunta__…:
//   - apagado, limite (agota las 30 peticiones por minuto) y caducada (token anti-CSRF caducado y clave perdida): ninguno;
//   - solo-avance: AvanceDeCj=true, Responsable="Responsable de prueba" y Contacto="contacto@ejemplo.test";
//   - encendido: lo de solo-avance, más GuardarPreguntas=true y PeticionesPorMinuto=1000.
//   solo-avance y encendido esperan en CARPETA el avance simulado de CJ, tus-respuestas-diciembre-cj.respuestas.json, con este contenido:
//   {"documento":"tus-respuestas-diciembre-cj","cuestionario":"2026-12-20","guardado":"2026-12-20T10:00:00.000Z","respondidas":3,"total":7,"respuestas":{}}
// En Azure dev (BASE_URL=https://dev.residapp.es, con los dos interruptores apagados): MODO=dev (apagado, en claro, oscuro y móvil) y MODO=caducada; CARPETA, una
// carpeta cualquiera que no exista. La clave de Documentos de CJ, sin verla: CLAVE_CJ="$(cat "$HOME/.residapp/clave-cj.txt")" delante de node. Orlando dio el
// visto bueno para recorrer esta página así; para otro uso, preguntarle. El informe no la imprime: de una excepción solo enseña la primera línea.
const fs = require("fs");
const path = require("path");
const { base, abrirChrome, contexto, captura, desborde } = require(process.env.COMUN ?? path.join(__dirname, "comun.js"));

const modo = process.env.MODO ?? "encendido";
const clave = process.env.CLAVE_CJ ?? "CJ123";
const carpeta = process.env.CARPETA;
const sub = path.join(carpeta, "pregunta-a-residapp");
const informe = { modo, fallos: [], notas: [], errores: [], peticiones: 0 };

const comprueba = (cond, que) => { if (!cond) informe.fallos.push(que); };
const nota = (que, dato) => informe.notas.push(dato === undefined ? que : `${que}: ${typeof dato === "string" ? dato : JSON.stringify(dato)}`);
const foco = (page) => page.evaluate(() => document.activeElement?.id || document.activeElement?.tagName);
const ficherosGuardados = () => (fs.existsSync(sub) ? fs.readdirSync(sub) : []);

async function abrir(browser, aspecto) {
  const ctx = await contexto(browser, aspecto);
  const page = await ctx.newPage();
  page.on("console", (m) => m.type() === "error" && informe.errores.push(`${aspecto} ${page.url()}: ${m.text()}`));
  page.on("pageerror", (e) => informe.errores.push(`${aspecto} ${page.url()}: ${e.message}`));
  page.on("request", (r) => r.url().includes("/api/pregunta/preguntar") && informe.peticiones++);
  await page.goto(base + "/pendientes-cj/pregunta");
  if (page.url().includes("/AccesoCj")) {
    await page.fill("#clave", clave);
    await Promise.all([page.waitForURL((u) => u.pathname === "/pendientes-cj/pregunta"), page.click("button[type=submit]")]);
  }
  await page.waitForSelector("#primera-capa:not([hidden])");
  return { ctx, page };
}

async function entrarComo(page, quien) {
  await page.check("#leido");
  await page.click(`[data-soy="${quien}"]`);
  await page.waitForSelector("#preguntar:not([hidden])");
}

async function preguntar(page, texto) {
  await page.fill("#pregunta", texto);
  await page.click("#formulario button[type=submit]");
  await page.waitForFunction(() => !document.getElementById("respuesta").hidden && !document.querySelector("#contenido .nota")?.textContent.startsWith("Buscando"));
}

async function catalogo(page, pregunta) {
  await page.click(`#catalogo button:text-is("${pregunta}")`);
  await page.waitForFunction((p) => document.querySelector("#contenido h3")?.textContent === p, pregunta);
}

const guardadas = (page) => page.$$eval("#lista-guardadas li", (lis) => lis.map((li) => li.querySelector("p").textContent));

async function encendido(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  comprueba(await page.isVisible('[data-si="guardar"]'), "con el guardado encendido se ve lo que se guarda");
  comprueba(!(await page.isVisible('[data-si="no-guardar"]')), "con el guardado encendido no dice «no se guarda nada»");
  comprueba(await page.isVisible('[data-si="avance"]'), "con el avance encendido se explica");
  comprueba((await page.textContent("[data-responsable]")) === "Responsable de prueba", "se ve el responsable");
  comprueba(await page.isVisible('[data-si="informar"]'), "se informa del responsable y de los derechos");
  comprueba((await page.textContent("[data-contacto]")) === "contacto@ejemplo.test", "se ve el contacto");
  await captura(page, "1-primera-capa-claro");

  await page.click('[data-soy="cj"]');
  comprueba(await page.isVisible("#falta-leido"), "sin «Lo he leído» lo pide");
  comprueba((await foco(page)) === "leido", "sin «Lo he leído» el foco va a la casilla");
  await entrarComo(page, "cj");
  comprueba((await foco(page)) === "pregunta", "al entrar el foco va al campo de la pregunta");
  const botones = await page.$$eval("#catalogo button", (bs) => bs.map((b) => b.textContent));
  comprueba(JSON.stringify(botones) === JSON.stringify(["¿Qué me queda por contestar?", "¿Dónde hay notas de ingeniería?"]), "catálogo de CJ: " + botones.join(" | "));
  await page.waitForSelector("#guardadas:not([hidden])");
  nota("lista vacía", await page.textContent("#lista-guardadas"));

  await preguntar(page, "¿Cómo cambio mi contraseña?");
  const codigos = await page.$$eval("#contenido .ficha .codigo", (cs) => cs.map((c) => c.textContent));
  comprueba(codigos[0] === "TOD-05", "contraseña → TOD-05: " + codigos.join(", "));
  const meta = await page.textContent("#contenido .ficha .meta");
  comprueba(meta.startsWith("Guía por perfil · Para todos, revisada para ResidApp "), "rótulo de la ficha común: " + meta);
  comprueba((await foco(page)) === "respuesta-t", "tras contestar el foco va a «Respuesta»");
  comprueba(await page.isVisible("#opinion"), "con el guardado encendido se pide la opinión");
  const voces = await page.evaluate(() => speechSynthesis.getVoices().map((v) => `${v.name} (${v.lang}, ${v.localService ? "local" : "remota"})`));
  nota("voces del navegador", voces);
  nota("botón Escuchar visible", await page.isVisible("#escuchar"));
  nota("aviso sin voz visible", await page.isVisible("#sin-voz"));
  await captura(page, "2-fichas-claro");

  await page.fill("#comentario", "Muy clara");
  await page.click('[data-opinion="sirve"]');
  await page.waitForFunction(() => document.getElementById("resultado-opinion").textContent.startsWith("Guardado"));
  await page.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 1);
  comprueba((await guardadas(page))[0] === "«¿Cómo cambio mi contraseña?»", "la lista enseña la pregunta guardada");
  comprueba(ficherosGuardados().filter((f) => f.includes("_cj_")).length === 1, "hay un fichero de CJ: " + ficherosGuardados().join(", "));

  const antes = informe.peticiones;
  await page.fill("#pregunta", "Mi DNI es 12345678Z");
  await page.click("#formulario button[type=submit]");
  comprueba(await page.isVisible("#error-pregunta"), "un DNI se para en la página");
  nota("mensaje del DNI", await page.textContent("#error-pregunta"));
  comprueba(informe.peticiones === antes, "con un DNI no se envía nada");
  comprueba((await foco(page)) === "pregunta", "con un DNI el foco vuelve a la pregunta");

  await preguntar(page, "receta de paella valenciana");
  nota("sin encajar", await page.textContent("#contenido"));
  comprueba((await page.textContent("#contenido")).startsWith("No lo encuentro en la documentación de ResidApp."), "lo que no encaja lo dice");
  await page.fill("#comentario", "llámame al 600123456");
  await page.click('[data-opinion="no-sirve"]');
  comprueba((await page.textContent("#resultado-opinion")).startsWith("No se ha enviado nada"), "un teléfono en el comentario no se envía");
  comprueba((await foco(page)) === "comentario", "con un teléfono el foco vuelve al comentario");

  await catalogo(page, "¿Qué me queda por contestar?");
  nota("queda", await page.textContent("#contenido"));
  comprueba((await page.textContent("#contenido")).includes("3 de 7 contestadas."), "queda enseña el avance simulado");
  await captura(page, "3-queda-claro");
  await catalogo(page, "¿Dónde hay notas de ingeniería?");
  nota("notas", (await page.textContent("#contenido")).slice(0, 200));

  await preguntar(page, "¿Qué me queda por contestar?");
  comprueba((await page.textContent("#contenido h3")) === "¿Qué me queda por contestar?", "escrita, se reconoce la pregunta del catálogo");
  await page.click('[data-opinion="sirve"]');
  await page.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 2);
  nota("guardadas", await guardadas(page));

  await page.click("#lista-guardadas li:first-child button");
  await page.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 1);
  comprueba((await foco(page)) === "guardadas-t", "tras «Quitar» el foco va a la lista");
  await page.click("#quitar-todas");
  comprueba((await foco(page)) === "si-todas", "«Quitar todas» pide confirmación con el foco en «Sí»");
  await page.click("#no-todas");
  comprueba((await foco(page)) === "quitar-todas", "«No» devuelve el foco a «Quitar todas»");
  await page.click("#quitar-todas");
  await page.click("#si-todas");
  await page.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 0);
  comprueba(ficherosGuardados().length === 0, "tras quitar todo no queda ningún fichero: " + ficherosGuardados().join(", "));

  await page.click("#cambiar");
  comprueba((await foco(page)) === "capa-t", "«Cambiar» lleva el foco a la primera capa");
  comprueba(await page.isVisible("#primera-capa #informacion"), "la información vuelve a la primera capa");
  await page.click('[data-soy="orlando"]');
  await page.waitForSelector("#preguntar:not([hidden])");
  await catalogo(page, "¿Qué ha contestado CJ?");
  nota("avance", await page.textContent("#contenido"));
  comprueba((await page.textContent("#contenido")).includes("Último cambio: 20 de diciembre de 2026."), "el avance dice el día del último cambio");
  await captura(page, "4-avance-orlando-claro");
  await preguntar(page, "¿Cómo dicto por voz?");
  await page.click('[data-opinion="sirve"]');
  await page.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 1);
  await page.click("#cambiar");
  await entrarComo(page, "cj");
  await page.waitForSelector("#guardadas:not([hidden])");
  comprueba((await guardadas(page)).length === 0, "CJ no ve lo guardado como Orlando");

  // La excepción decidida por Orlando: si la lista no carga, «Quitar todas» sigue. El 503 de ese paso es el esperado.
  const erroresAntes = informe.errores.length;
  fs.writeFileSync(path.join(sub, "2026-12-22_cj_" + "a".repeat(32) + ".json"), "{ esto no es JSON");
  await page.click("#cambiar");
  await entrarComo(page, "cj");
  await page.waitForSelector("#error-guardadas:not([hidden])");
  nota("lista que no carga", await page.textContent("#error-guardadas"));
  comprueba(await page.isVisible("#quitar-todas") && await page.isVisible("#reintentar-guardadas"), "si la lista no carga, quedan «Volver a intentarlo» y «Quitar todas»");
  await captura(page, "5-lista-no-carga-claro");
  await page.click("#quitar-todas");
  await page.click("#si-todas");
  await page.waitForSelector("#error-guardadas", { state: "hidden" });
  comprueba(ficherosGuardados().filter((f) => f.includes("_cj_")).length === 0, "«Quitar todas» borra el fichero ilegible");
  comprueba(ficherosGuardados().filter((f) => f.includes("_orlando_")).length === 1, "y no toca lo de Orlando");
  const esperados = informe.errores.slice(erroresAntes).filter((e) => e.includes("status of 503"));
  comprueba(esperados.length === 1, "la lista ilegible da un 503: " + esperados.length);
  informe.errores = informe.errores.filter((e, i) => i < erroresAntes || !e.includes("status of 503"));
  await ctx.close();

  for (const aspecto of ["oscuro", "movil", "movil-oscuro"]) {
    const { ctx: c, page: p } = await abrir(browser, aspecto);
    await captura(p, `6-primera-capa-${aspecto}`);
    informe[`desborde primera capa ${aspecto}`] = await desborde(p);
    await entrarComo(p, "orlando");
    await preguntar(p, "¿Cómo derivo al hospital?");
    await captura(p, `7-fichas-${aspecto}`);
    informe[`desborde fichas ${aspecto}`] = await desborde(p);
    await c.close();
  }

  // Deja limpia la etiqueta de Orlando.
  const { ctx: c, page: p } = await abrir(browser, "claro");
  await entrarComo(p, "orlando");
  await p.waitForSelector("#quitar-todas:not([hidden])");
  await p.click("#quitar-todas");
  await p.click("#si-todas");
  await p.waitForFunction(() => document.querySelectorAll("#lista-guardadas li").length === 0);
  comprueba(ficherosGuardados().length === 0, "al final no queda nada guardado");
  await c.close();
}

async function apagado(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  comprueba(await page.isVisible('[data-si="no-guardar"]'), "apagado dice que no se guarda nada");
  comprueba(!(await page.isVisible('[data-si="guardar"]')), "apagado no explica el guardado");
  comprueba(await page.isVisible('[data-si="no-avance"]'), "apagado dice que el avance espera");
  comprueba(!(await page.isVisible('[data-si="informar"]')), "apagado no enseña el párrafo del responsable");
  await captura(page, "8-primera-capa-apagado");
  informe["desborde primera capa apagado claro"] = await desborde(page);
  await entrarComo(page, "cj");
  comprueba(!(await page.isVisible("#guardadas")), "apagado y sin nada guardado no hay lista");
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  comprueba(!(await page.isVisible("#opinion")), "apagado no pide la opinión");
  await catalogo(page, "¿Qué me queda por contestar?");
  nota("queda apagado", await page.textContent("#contenido"));
  comprueba((await page.textContent("#contenido")).includes("espera a que CJ acepte"), "apagado, «queda» espera la aceptación");
  await captura(page, "9-queda-apagado");
  informe["desborde queda apagado claro"] = await desborde(page);
  await ctx.close();
}

// Azure dev, con los dos interruptores apagados: el modo apagado y, además, el oscuro y el móvil. No guarda nada.
async function dev(browser) {
  await apagado(browser);
  for (const aspecto of ["oscuro", "movil", "movil-oscuro"]) {
    const { ctx: c, page: p } = await abrir(browser, aspecto);
    await captura(p, `14-primera-capa-apagado-${aspecto}`);
    informe[`desborde primera capa apagado ${aspecto}`] = await desborde(p);
    await entrarComo(p, "cj");
    await preguntar(p, "¿Cómo derivo al hospital?");
    comprueba(!(await p.isVisible("#opinion")), `apagado no pide la opinión (${aspecto})`);
    await captura(p, `15-fichas-apagado-${aspecto}`);
    informe[`desborde fichas apagado ${aspecto}`] = await desborde(p);
    await c.close();
  }
}

// El caso que señaló la revisión de privacidad del código: el avance encendido sin el guardado también informa del responsable.
async function soloAvance(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  comprueba(await page.isVisible('[data-si="no-guardar"]'), "solo el avance: dice que no se guarda nada");
  comprueba(!(await page.isVisible('[data-si="guardar"]')), "solo el avance: no explica el guardado");
  comprueba(await page.isVisible('[data-si="avance"]'), "solo el avance: explica el avance");
  comprueba(await page.isVisible('[data-si="informar"]'), "solo el avance: informa del responsable y de los derechos");
  comprueba((await page.textContent("[data-responsable]")) === "Responsable de prueba", "solo el avance: se ve el responsable");
  comprueba((await page.textContent("[data-contacto]")) === "contacto@ejemplo.test", "solo el avance: se ve el contacto");
  await captura(page, "10-primera-capa-solo-avance");
  await entrarComo(page, "cj");
  comprueba(!(await page.isVisible("#guardadas")), "solo el avance: sin nada guardado no hay lista");
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  comprueba(!(await page.isVisible("#opinion")), "solo el avance: no pide la opinión");
  await catalogo(page, "¿Qué me queda por contestar?");
  nota("queda solo avance", await page.textContent("#contenido"));
  comprueba((await page.textContent("#contenido")).includes("3 de 7 contestadas."), "solo el avance: «queda» lee el avance");
  comprueba(ficherosGuardados().length === 0 && !fs.existsSync(sub), "solo el avance: no se crea la carpeta de lo guardado");
  await ctx.close();
}

// Con el límite normal (30 por minuto y por IP): agotarlo y comprobar el mensaje de la página. Los 429 de este modo son los esperados.
async function limite(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  await entrarComo(page, "cj");
  const codigos = await page.evaluate(async () => {
    const vistos = [];
    for (let i = 0; i < 35; i++) vistos.push((await fetch("/pendientes-cj/api/pregunta/estado", { cache: "no-store" })).status);
    return vistos;
  });
  nota("códigos al agotar el límite", codigos.join(","));
  comprueba(codigos.includes(429), "el límite acaba respondiendo 429");
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  const texto = await page.textContent("#contenido");
  comprueba(texto === "Has hecho muchas preguntas seguidas. Espera un minuto y vuelve a intentarlo.", "con el límite agotado lo dice: " + texto);
  await captura(page, "11-limite");
  informe.errores = informe.errores.filter((e) => !e.includes("status of 429"));
  await ctx.close();
}

// El token anti-CSRF de la visita deja de valer (aquí, borrando su cookie): la página pide volver a cargarla y, al hacerlo, contesta. Después, sin la cookie de la
// clave: la página lo dice y su enlace lleva a escribirla y vuelve a la página. Los 400 y el 401 de este modo son los esperados.
async function caducada(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  nota("cookies tras abrir la página", (await ctx.cookies()).map((c) => `${c.name.startsWith(".AspNetCore.Antiforgery") ? "token anti-CSRF" : c.name} (HttpOnly ${c.httpOnly}, Secure ${c.secure}, de sesión ${c.expires === -1}, ${c.sameSite})`));
  comprueba((await page.$$('input[name="__RequestVerificationToken"]')).length === 1, "la página lleva un token");
  const token = (await ctx.cookies()).filter((c) => c.name.startsWith(".AspNetCore.Antiforgery"));
  comprueba(token.length === 1, "hay una cookie del token: " + token.length);
  await entrarComo(page, "cj");
  for (const c of token) await ctx.clearCookies({ name: c.name });
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  const caducado = await page.textContent("#contenido");
  comprueba(caducado === "No se ha podido contestar. Vuelve a cargar la página y repítelo.", "con el token caducado lo dice: " + caducado);
  await captura(page, "12-token-caducado");

  await page.reload();
  await page.waitForSelector("#primera-capa:not([hidden])");
  comprueba((await ctx.cookies()).some((c) => c.name.startsWith(".AspNetCore.Antiforgery")), "al volver a cargar vuelve la cookie del token");
  await entrarComo(page, "cj");
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  const respuesta = await page.textContent("#contenido");
  comprueba(respuesta.includes("Guía por perfil"), "tras volver a cargar contesta: " + respuesta.slice(0, 120));

  await ctx.clearCookies({ name: "residapp_cj_acceso" });
  await page.fill("#pregunta", "¿Cómo cambio mi contraseña?");
  await page.click("#formulario button[type=submit]");
  await page.waitForSelector("#sin-acceso:not([hidden])");
  await captura(page, "13-sin-acceso");
  await Promise.all([
    page.waitForURL((u) => u.pathname === "/AccesoCj" && u.searchParams.get("returnUrl") === "/pendientes-cj/pregunta"),
    page.click("#sin-acceso a"),
  ]);
  await page.fill("#clave", clave);
  await Promise.all([page.waitForURL((u) => u.pathname === "/pendientes-cj/pregunta"), page.click("button[type=submit]")]);
  await page.waitForSelector("#primera-capa:not([hidden])");
  nota("vuelve a la página tras escribir la clave", page.url());
  informe.errores = informe.errores.filter((e) => !e.includes("status of 400") && !e.includes("status of 401"));
  await ctx.close();
}

(async () => {
  const browser = await abrirChrome();
  try {
    await (modo === "apagado" ? apagado(browser) : modo === "dev" ? dev(browser) : modo === "solo-avance" ? soloAvance(browser)
      : modo === "limite" ? limite(browser) : modo === "caducada" ? caducada(browser) : encendido(browser));
  } catch (e) {
    informe.fallos.push("excepción: " + e.message.split("\n")[0]);
  } finally {
    await browser.close();
  }
  for (const [k, v] of Object.entries(informe)) if (k.startsWith("desborde") && v > 0) informe.fallos.push(`${k}: ${v} px`);
  console.log(JSON.stringify(informe, null, 2));
  process.exit(informe.fallos.length || informe.errores.length ? 1 : 0);
})();
