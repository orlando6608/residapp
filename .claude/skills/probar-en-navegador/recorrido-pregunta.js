// Recorrido de «Pregunta a ResidApp» (/pendientes-cj/pregunta, ADR 0022) en Chrome sin interfaz. Pasó en local en todos sus modos y en Azure dev (MODO=dev y
// caducada) el 2026-12-22 y, ya con el micrófono, el 2026-12-23. Sale con código 1 si algo no es lo esperado, hay errores de consola o desplazamiento lateral.
// Uso: BASE_URL=<app> SALIDA=<carpeta de capturas> CARPETA=<carpeta de respuestas de la app> MODO=<modo> node recorrido-pregunta.js
// En local: la app como en el paso 2 de SKILL.md (con --urls y un puerto propio, si hay otra sesión), con PendientesCj__CarpetaRespuestas=<CARPETA> y, según el
// modo, estos ajustes PendientesCj__Pregunta__…:
//   - apagado, limite (agota las 30 peticiones por minuto) y caducada (token anti-CSRF caducado y clave perdida): ninguno;
//   - solo-avance: AvanceDeCj=true, Responsable="Responsable de prueba" y Contacto="contacto@ejemplo.test";
//   - encendido: lo de solo-avance, más GuardarPreguntas=true y PeticionesPorMinuto=1000.
//   solo-avance y encendido esperan en CARPETA el avance simulado de CJ, tus-respuestas-diciembre-cj.respuestas.json, con este contenido:
//   {"documento":"tus-respuestas-diciembre-cj","cuestionario":"2026-12-20","guardado":"2026-12-20T10:00:00.000Z","respondidas":3,"total":7,"respuestas":{}}
//   - microfono (paso 3): lo de solo-avance, más Microfono=true, y la clave de la página sin verla: IA__Pregunta__ApiKey="$(cat "$HOME/.residapp/clave-mistral-pregunta.txt")"
//     al arrancar la app. Necesita VOZ, un WAV con voz sintética (nunca la de una persona) que diga «¿Cómo se registra una caída de una residente?» (cómo se hace:
//     recorrido-dictado-dev.js). Hace UNA llamada de verdad a Mistral, por la dirección europea (visto bueno de Orlando, 2026-12-23); el resto de respuestas del
//     micrófono (un dato, un silencio, los fallos, el tope, «¿Qué ha contestado CJ?») las simula el navegador sin llamar a nadie. Tarda unos tres minutos: espera dos veces
//     a que la grabación se pare sola al minuto. La lectura en voz alta se sustituye por una que solo anota lo que diría, y
//     cada micrófono que abre la página se vigila para comprobar que al terminar quedan cortadas sus pistas.
//   - ia (ADR 0023): lo de encendido, más RespuestasIa=true, y la misma clave de la página que el modo microfono. Hace TRES preguntas de verdad a Mistral, inventadas (visto
//     bueno de Orlando para probar en local, 2026-12-24); las demás respuestas las simula el navegador. No se usa contra Azure dev. El guardado va encendido para ver que
//     una respuesta de la IA no deja dar la opinión.
//   - senales: lo del modo ia, pero con cualquier valor en IA__Pregunta__ApiKey: no llama a Mistral, todas las respuestas las simula el navegador. Comprueba lo que se ve
//     mientras se abre el micrófono, se graba, se envía y se espera la respuesta, y lo que ha elegido la IA mientras redacta (que se mande antes lo miran las pruebas funcionales).
// En Azure dev (BASE_URL=https://dev.residapp.es, con los tres interruptores apagados): MODO=dev (apagado, en claro, oscuro y móvil) y MODO=caducada; CARPETA, una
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
  comprueba(await page.isVisible('[data-si="no-microfono"]'), "apagado dice que solo lee al pulsar «Escuchar»");
  comprueba(!(await page.isVisible('[data-si="microfono"]')), "apagado no habla del micrófono");
  await captura(page, "8-primera-capa-apagado");
  informe["desborde primera capa apagado claro"] = await desborde(page);
  await entrarComo(page, "cj");
  comprueba(!(await page.isVisible("#microfono")), "apagado no ofrece el micrófono");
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

// Azure dev, con los tres interruptores apagados: el modo apagado y, además, el oscuro y el móvil. No guarda nada.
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

// El micrófono (ADR 0022, paso 3). La lectura en voz alta la sustituye una voz «local» falsa que anota lo que leería: así se ve si la respuesta se lee sola.
const vozFalsa = () => {
  window.__leido = [];
  const voz = { name: "Voz falsa", lang: "es-ES", localService: true, voiceURI: "falsa", default: true };
  Object.defineProperty(window, "speechSynthesis", {
    configurable: true,
    value: { getVoices: () => [voz], speak: (f) => { window.__leido.push(f.text); setTimeout(() => f.onend && f.onend(), 10); }, cancel: () => {}, addEventListener: () => {} },
  });
  window.SpeechSynthesisUtterance = class { constructor(texto) { this.text = texto; } };
};

// Guarda cada micrófono que abre la página, para comprobar que al terminar quedan todas sus pistas cortadas (lectura del DPO, 15.2).
const vigilarMicrofono = () => {
  window.__flujos = [];
  if (!navigator.mediaDevices || !navigator.mediaDevices.getUserMedia) return;
  const original = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
  navigator.mediaDevices.getUserMedia = async (opciones) => {
    const flujo = await original(opciones);
    window.__flujos.push(flujo);
    return flujo;
  };
};

const botonesVisibles = (page) => page.$$eval("#microfono button", (bs) => bs.filter((b) => !b.hidden).map((b) => b.textContent));
const estadoVoz = (page) => page.evaluate(() => (document.getElementById("estado-voz").hidden ? "" : document.getElementById("estado-voz").textContent));
const pistasCortadas = (page) => page.evaluate(() => window.__flujos.length > 0 && window.__flujos.every((f) => f.getTracks().every((t) => t.readyState === "ended")));

async function abrirConMicrofono(browser, aspecto, scripts = []) {
  const ctx = await contexto(browser, aspecto);
  await ctx.grantPermissions(["microphone"], { origin: base });
  for (const script of [vozFalsa, vigilarMicrofono, ...scripts]) await ctx.addInitScript(script);
  const page = await ctx.newPage();
  page.on("console", (m) => m.type() === "error" && informe.errores.push(`${aspecto} ${page.url()}: ${m.text()}`));
  page.on("pageerror", (e) => informe.errores.push(`${aspecto} ${page.url()}: ${e.message}`));
  page.on("request", (r) => r.url().includes("/api/pregunta/voz") && informe.voz++);
  await page.goto(base + "/pendientes-cj/pregunta");
  if (page.url().includes("/AccesoCj")) {
    await page.fill("#clave", clave);
    await Promise.all([page.waitForURL((u) => u.pathname === "/pendientes-cj/pregunta"), page.click("button[type=submit]")]);
  }
  await page.waitForSelector("#primera-capa:not([hidden])");
  return { ctx, page };
}

// Sustituye la respuesta del servidor a /voz por una simulada: ninguna llamada sale del navegador.
const simular = (page, estado, cuerpo) => page.route("**/api/pregunta/voz", (ruta) => {
  informe.simuladas++;
  return ruta.fulfill({ status: estado, contentType: "application/json", body: JSON.stringify(cuerpo) });
});

async function empezar(page) {
  await page.click("#hablar");
  await page.waitForSelector("#enviar-voz:not([hidden])");
}

async function hablarYEnviar(page, segundos) {
  await empezar(page);
  await page.waitForTimeout(segundos * 1000);
  await page.click("#enviar-voz");
  await page.waitForFunction(() => !document.getElementById("hablar").hidden);
}

async function esperarAlMinuto(page) {
  await page.waitForSelector("#estado-voz:has-text('Ha pasado un minuto')", { timeout: 75000 });
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Enviar", "Descartar"]), "al minuto: «Enviar» y «Descartar»");
  comprueba(await pistasCortadas(page), "al minuto se cortan las pistas del micrófono");
}

async function microfono(browser) {
  informe.voz = 0;
  informe.simuladas = 0;
  const { ctx, page } = await abrirConMicrofono(browser, "claro");
  comprueba(await page.isVisible('[data-si="microfono"]'), "con el micrófono encendido la primera capa lo explica");
  comprueba(!(await page.isVisible('[data-si="no-microfono"]')), "con el micrófono encendido no dice «Solo lee cuando pulsas «Escuchar»»");
  comprueba(await page.isVisible('[data-si="informar"]'), "con el micrófono encendido se informa del responsable");
  comprueba((await page.textContent('p[data-si="microfono"] [data-contacto]')) === "contacto@ejemplo.test", "el párrafo del micrófono lleva el contacto");
  await captura(page, "16-primera-capa-microfono");
  informe["desborde primera capa microfono claro"] = await desborde(page);
  await entrarComo(page, "cj");
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Hablar"]), "al entrar solo se ve «Hablar»");

  // 1. Una pregunta hablada de verdad: Mistral por la dirección europea, el texto al recuadro y, al preguntar, la respuesta se lee sola.
  await hablarYEnviar(page, 5);
  const texto = await page.inputValue("#pregunta");
  nota("transcripción", texto);
  comprueba(/ca[ií]da/i.test(texto) && /residente/i.test(texto), "la transcripción trae la pregunta: " + texto);
  comprueba(informe.voz === 1, "una sola llamada a /voz: " + informe.voz);
  comprueba(await pistasCortadas(page), "al enviar se cortan las pistas del micrófono");
  comprueba((await estadoVoz(page)).includes("Revisa el texto"), "pide revisar el texto antes de preguntar");
  comprueba((await foco(page)) === "pregunta", "el foco va al recuadro con el texto");
  await captura(page, "17-microfono-transcrito");
  await page.click("#formulario button[type=submit]");
  await page.waitForFunction(() => !document.getElementById("respuesta").hidden && !document.querySelector("#contenido .nota")?.textContent.startsWith("Buscando"));
  const leido = await page.evaluate(() => window.__leido.slice());
  comprueba(leido.length === 1 && leido[0].length > 0, "preguntada hablando, la respuesta se lee sola: " + JSON.stringify(leido));

  // 2. Escrita, no se lee sola.
  await preguntar(page, "¿Cómo cambio mi contraseña?");
  comprueba((await page.evaluate(() => window.__leido.length)) === 1, "preguntada por escrito, no se lee sola");

  // 3. «Descartar» mientras graba: no se envía nada y se corta el micrófono.
  const antes = informe.voz;
  await empezar(page);
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Parar y enviar", "Descartar"]), "mientras graba: «Parar y enviar» y «Descartar»");
  comprueba((await estadoVoz(page)).startsWith("Grabando"), "se ve «Grabando»");
  await page.waitForTimeout(1200);
  comprueba(/^0:0[1-9] de 1:00$/.test(await page.textContent("#tiempo-voz")), "se ve el tiempo: " + (await page.textContent("#tiempo-voz")));
  await captura(page, "18-microfono-grabando");
  informe["desborde grabando claro"] = await desborde(page);
  await page.click("#descartar-voz");
  comprueba((await estadoVoz(page)) === "Descartado: no se ha enviado nada.", "al descartar lo dice");
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Hablar"]), "tras descartar vuelve «Hablar»");
  comprueba(await pistasCortadas(page), "al descartar se cortan las pistas del micrófono");

  // 4. Si la página se oculta mientras graba, se descarta.
  await empezar(page);
  await page.evaluate(() => {
    Object.defineProperty(document, "hidden", { configurable: true, get: () => true });
    document.dispatchEvent(new Event("visibilitychange"));
    delete document.hidden;
  });
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Hablar"]), "al ocultar la página se descarta");
  comprueba(await pistasCortadas(page), "al ocultar la página se cortan las pistas del micrófono");

  // 5. Si el micrófono se corta solo (un auricular que se desconecta), lo dice y vuelve «Hablar».
  await empezar(page);
  await page.evaluate(() => { for (const pista of window.__flujos.at(-1).getTracks()) pista.stop(); });
  await page.waitForFunction(() => !document.getElementById("hablar").hidden, null, { timeout: 5000 }).catch(() => {});
  comprueba((await estadoVoz(page)).startsWith("Se ha cortado la grabación y no se ha enviado nada."), "un corte del micrófono se dice: " + (await estadoVoz(page)));
  comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Hablar"]), "tras un corte vuelve «Hablar»");

  // 6. Al minuto se para sola y pregunta; «Descartar» no envía nada.
  await empezar(page);
  await esperarAlMinuto(page);
  await captura(page, "19-microfono-minuto");
  await page.click("#descartar-voz");
  comprueba(informe.voz === antes, "descartar, ocultar, el corte y el minuto no envían nada: " + (informe.voz - antes));

  // 7. Al minuto, «Enviar» manda lo grabado (respuesta simulada).
  await simular(page, 200, { texto: "¿Dónde se ve el plan de cuidados?", largo: false, conDatos: false });
  await empezar(page);
  await esperarAlMinuto(page);
  await page.click("#enviar-voz");
  await page.waitForFunction(() => document.getElementById("pregunta").value === "¿Dónde se ve el plan de cuidados?");
  comprueba(informe.voz === antes + 1, "«Enviar» tras el minuto manda una vez: " + (informe.voz - antes));
  await page.unroute("**/api/pregunta/voz");

  // 8. Dos pulsaciones seguidas de «Parar y enviar» mandan una sola vez (respuesta simulada).
  await simular(page, 200, { texto: "Hola", largo: false, conDatos: false });
  const antesDoble = informe.voz;
  await empezar(page);
  await page.waitForTimeout(1000);
  await page.evaluate(() => { const b = document.getElementById("enviar-voz"); b.click(); b.click(); });
  await page.waitForFunction(() => document.getElementById("pregunta").value === "Hola");
  await page.waitForTimeout(500);
  comprueba(informe.voz === antesDoble + 1, "dos pulsaciones seguidas mandan una sola vez: " + (informe.voz - antesDoble));
  await page.unroute("**/api/pregunta/voz");

  // 9. Respuestas simuladas: un dato que identifica y demasiado largo, un silencio, los fallos y el tope.
  await simular(page, 200, { texto: "Mi DNI es 12345678Z " + "y algo más ".repeat(60), largo: true, conDatos: true });
  await hablarYEnviar(page, 1);
  const aviso = await page.textContent("#aviso-voz");
  comprueba(await page.isVisible("#aviso-voz"), "con un dato o demasiado largo se avisa");
  comprueba(aviso.includes("Esto ya ha pasado por Mistral. Si era un dato real de una persona, bórralo del recuadro y avisa a contacto@ejemplo.test."), "el aviso: " + aviso);
  comprueba(aviso.includes("Pasa de 600 caracteres"), "dice que pasa de 600 caracteres");
  comprueba((await page.inputValue("#pregunta")).startsWith("Mi DNI es 12345678Z"), "el texto se ve entero, sin quitar nada");
  await captura(page, "20-microfono-aviso");
  await page.click("#formulario button[type=submit]");
  comprueba((await page.textContent("#error-pregunta")).includes("pasa de 600 caracteres"), "no se pregunta lo que pasa de 600 caracteres");
  await page.fill("#pregunta", "Mi DNI es 12345678Z");
  await page.click("#formulario button[type=submit]");
  comprueba((await page.textContent("#error-pregunta")).startsWith("No se ha enviado nada: parece que hay un DNI"), "no se pregunta lo que lleva un DNI");
  await page.fill("#pregunta", "");
  await page.unroute("**/api/pregunta/voz");

  for (const [estado, cuerpo, esperado] of [
    [200, { texto: "", largo: false, conDatos: false }, "No se ha entendido nada. Vuelve a intentarlo o escribe tu pregunta."],
    [503, { mensaje: "No se ha podido pasar a texto lo que has dicho. Vuelve a intentarlo o escribe tu pregunta." }, "No se ha podido pasar a texto lo que has dicho. Vuelve a intentarlo o escribe tu pregunta."],
    [429, { mensaje: "Hoy ya se han hecho todas las preguntas habladas que admite el servicio. Escribe tu pregunta o vuelve a intentarlo mañana." }, "Hoy ya se han hecho todas las preguntas habladas que admite el servicio. Escribe tu pregunta o vuelve a intentarlo mañana."],
  ]) {
    await simular(page, estado, cuerpo);
    await hablarYEnviar(page, 1);
    comprueba((await estadoVoz(page)) === esperado, `respuesta ${estado}: ${await estadoVoz(page)}`);
    comprueba(JSON.stringify(await botonesVisibles(page)) === JSON.stringify(["Hablar"]), `tras la respuesta ${estado} no se reenvía: se vuelve a grabar`);
    comprueba(await pistasCortadas(page), `tras la respuesta ${estado} las pistas del micrófono siguen cortadas`);
    await page.unroute("**/api/pregunta/voz");
  }
  comprueba(!(await page.isVisible("#error-pregunta")), "al volver a hablar se quita el error del texto anterior");
  await captura(page, "21-microfono-fallo");
  // Un error puesto mientras se graba (pulsar «Preguntar» con el recuadro vacío) se quita al llegar el texto dictado.
  await simular(page, 200, { texto: "Hola", largo: false, conDatos: false });
  await empezar(page);
  await page.click("#formulario button[type=submit]");
  comprueba(await page.isVisible("#error-pregunta"), "con el recuadro vacío, «Preguntar» pide escribir");
  await page.click("#enviar-voz");
  await page.waitForFunction(() => document.getElementById("pregunta").value === "Hola");
  comprueba(!(await page.isVisible("#error-pregunta")), "al llegar el texto dictado se quita el error del texto anterior");
  await page.unroute("**/api/pregunta/voz");
  await page.fill("#pregunta", "");

  // 10. Si el micrófono se apaga mientras tanto: lo dice y deja de ofrecerse.
  await simular(page, 404, { mensaje: "El micrófono no está disponible. Puedes escribir tu pregunta." });
  await hablarYEnviar(page, 1);
  comprueba(!(await page.isVisible("#microfono")), "con el micrófono apagado deja de ofrecerse");
  comprueba((await estadoVoz(page)) === "El micrófono no está disponible. Puedes escribir tu pregunta.", "y lo dice");
  await page.unroute("**/api/pregunta/voz");
  await ctx.close();

  // 11. «¿Qué ha contestado CJ?» preguntada hablando no se lee sola (ADR 0022, 4). Y cambiar de etiqueta mientras graba descarta.
  const { ctx: c2, page: p2 } = await abrirConMicrofono(browser, "claro");
  await entrarComo(p2, "orlando");
  await simular(p2, 200, { texto: "¿Qué ha contestado CJ?", largo: false, conDatos: false });
  await hablarYEnviar(p2, 1);
  await p2.click("#formulario button[type=submit]");
  await p2.waitForFunction(() => document.querySelector("#contenido h3")?.textContent === "¿Qué ha contestado CJ?");
  comprueba((await p2.evaluate(() => window.__leido.length)) === 0, "«¿Qué ha contestado CJ?» hablada no se lee sola");
  const antesCambiar = informe.voz;
  await empezar(p2);
  await p2.click("#cambiar");
  comprueba(await p2.isVisible("#primera-capa"), "«Cambiar» vuelve a la primera capa");
  comprueba(await pistasCortadas(p2), "cambiar de etiqueta mientras graba corta el micrófono");
  comprueba(informe.voz === antesCambiar, "cambiar de etiqueta mientras graba no envía nada");
  await c2.close();

  // 12. Sin permiso para el micrófono, lo dice y se puede volver a intentar; sin grabación en el navegador, no se ofrece.
  const { ctx: c3, page: p3 } = await abrirConMicrofono(browser, "claro", [() => {
    navigator.mediaDevices.getUserMedia = () => Promise.reject(new DOMException("Permiso denegado", "NotAllowedError"));
  }]);
  await entrarComo(p3, "cj");
  await p3.click("#hablar");
  await p3.waitForSelector("#estado-voz.error");
  comprueba((await estadoVoz(p3)) === "No se ha podido usar el micrófono. Revisa el permiso del navegador o escribe tu pregunta.", "sin permiso lo dice: " + (await estadoVoz(p3)));
  comprueba(JSON.stringify(await botonesVisibles(p3)) === JSON.stringify(["Hablar"]) && !(await p3.isDisabled("#hablar")), "sin permiso se puede volver a intentar");
  await c3.close();
  const { ctx: c4, page: p4 } = await abrirConMicrofono(browser, "claro", [() => { delete window.MediaRecorder; }]);
  await entrarComo(p4, "cj");
  comprueba(!(await p4.isVisible("#microfono")), "un navegador que no puede grabar no ofrece el micrófono");
  await c4.close();

  // 13. En oscuro y en el móvil: la primera capa y la grabación.
  for (const aspecto of ["oscuro", "movil", "movil-oscuro"]) {
    const { ctx: c, page: p } = await abrirConMicrofono(browser, aspecto);
    await captura(p, `22-primera-capa-microfono-${aspecto}`);
    informe[`desborde primera capa microfono ${aspecto}`] = await desborde(p);
    await entrarComo(p, "cj");
    await empezar(p);
    await captura(p, `23-microfono-grabando-${aspecto}`);
    informe[`desborde grabando ${aspecto}`] = await desborde(p);
    await p.click("#descartar-voz");
    await c.close();
  }
  // El navegador también anota las peticiones que contesta la simulación: las de verdad son las demás.
  comprueba(informe.voz - informe.simuladas === 1, `en todo el recorrido, una sola llamada de verdad a /voz: ${informe.voz - informe.simuladas}`);
  // Los errores de consola de las respuestas simuladas (503, 429, 404) son los esperados.
  informe.errores = informe.errores.filter((e) => !/status of (503|429|404)/.test(e));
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

const simularRespuesta = async (page, estado, datos) => {
  await page.unroute("**/api/pregunta/preguntar");
  await page.route("**/api/pregunta/preguntar", (ruta) => ruta.fulfill({ status: estado, contentType: "application/json", body: JSON.stringify(datos) }));
};

async function ia(browser) {
  const { ctx, page } = await abrir(browser, "claro");
  comprueba(await page.isVisible('#informacion p[data-si="ia"]'), "con la IA encendida la primera capa lo dice");
  comprueba(!(await page.isVisible('#informacion p[data-si="no-ia"]')), "con la IA encendida no dice «sin IA»");
  comprueba(await page.isVisible('[data-si="informar"]'), "con la IA encendida se informa del responsable");
  comprueba((await page.textContent('#informacion p[data-si="ia"] [data-contacto]')) === "contacto@ejemplo.test", "el párrafo de la IA lleva el contacto");
  await captura(page, "30-ia-primera-capa");
  informe["desborde primera capa ia claro"] = await desborde(page);
  await entrarComo(page, "orlando");
  comprueba((await page.textContent("#aviso-fijo")).startsWith("Al pulsar «Preguntar», esto se envía a Mistral, una IA."), "el aviso fijo dice adónde va");
  comprueba(await page.isVisible('#aviso-fijo [data-si="ia"]'), "el aviso de la IA se ve");

  // 1. Una pregunta de verdad: la espera se ve, y la respuesta va marcada.
  const deVerdad = async (texto) => {
    const inicio = Date.now();
    await page.fill("#pregunta", texto);
    await page.click("#formulario button[type=submit]");
    await page.waitForFunction(() => document.querySelector("#contenido .nota")?.textContent.startsWith("Preguntando a la IA"), null, { timeout: 5000 });
    comprueba(!(await page.isVisible("#escuchar")) && !(await page.isVisible("#opinion")), "mientras espera no se puede escuchar ni opinar");
    comprueba(await page.isDisabled("#formulario button[type=submit]") && await page.isDisabled("#catalogo button"), "mientras espera no se puede preguntar otra cosa");
    await page.waitForFunction(() => !document.querySelector("#contenido .nota")?.textContent.startsWith("Preguntando a la IA"), null, { timeout: 90000 });
    comprueba(await page.isEnabled("#formulario button[type=submit]"), "al contestar se puede volver a preguntar");
    nota(`${texto} (${((Date.now() - inicio) / 1000).toFixed(1)} s)`, (await page.innerText("#contenido")).slice(0, 700));
  };
  await deVerdad("¿Cuántos perfiles distintos tiene la app?");
  const caja = '#contenido [data-generado-con-ia="true"]';
  comprueba(await page.isVisible(caja), "la respuesta lleva la marca de que la ha generado una IA");
  comprueba((await page.textContent(`${caja} h3`)) === "Respuesta redactada por una IA", "la respuesta lleva su título");
  comprueba(/7|siete/.test(await page.textContent(caja)) && (await page.textContent(caja)).includes("Plataforma"), "dice cuántos perfiles hay y cuáles");
  comprueba((await foco(page)) === "respuesta-t", "tras contestar el foco va a «Respuesta»");
  comprueba(!(await page.isVisible("#opinion")), "no se pide la opinión de una respuesta de la IA");
  await captura(page, "31-ia-respuesta");
  await deVerdad("¿Dónde está el botón para que un auxiliar cierre un episodio?");
  comprueba(/\bno\b/i.test(await page.textContent(caja)), "la premisa falsa se corrige");
  await captura(page, "32-ia-premisa");
  await deVerdad("¿Cuánto cuesta ResidApp al mes?");
  comprueba((await page.textContent("#contenido > p")).startsWith("La IA no ha encontrado la respuesta en la "), "lo que no está en la documentación lo dice");
  comprueba(!(await page.$("#contenido .error")) && !(await page.$("#contenido .ficha")), "no encontrarlo no es un fallo, y no enseña fichas que no encajan");
  await captura(page, "33-ia-no-encontrada");

  // 2. El catálogo sigue sin IA, y con un dato que identifica no se envía nada.
  await catalogo(page, "¿Qué ha contestado CJ?");
  comprueba(!(await page.$(caja)), "el catálogo no lleva la marca de la IA");
  const antes = informe.peticiones;
  await page.fill("#pregunta", "Mi DNI es 12345678Z");
  await page.click("#formulario button[type=submit]");
  comprueba(await page.isVisible("#error-pregunta"), "un DNI se para en la página");
  comprueba(informe.peticiones === antes, "con un DNI no se envía nada");

  // 3. Con respuestas simuladas: lo que llega se pinta como texto, y un fallo se dice con las fichas del buscador.
  const simulada = async (p, texto, datos, estado = 200) => {
    await simularRespuesta(p, estado, datos);
    await p.fill("#pregunta", texto);
    await p.click("#formulario button[type=submit]");
    await p.waitForFunction(() => { const n = document.querySelector("#contenido .nota"); return !document.getElementById("respuesta").hidden && !n?.textContent.startsWith("Preguntando"); });
  };
  await page.evaluate(() => { window.__colado = 0; });
  await simulada(page, "Prueba", { tipo: "fichas", encaja: true, fichas: [] });
  comprueba(await page.isVisible("#opinion"), "con el guardado encendido, una respuesta del buscador deja dar la opinión");
  await simulada(page, "Prueba", { tipo: "ia", generadoConIa: true, respuesta: "Pulsa **Guardar** <img src=x onerror=\"window.__colado=1\">\n1. Otro paso.", fichas: [], apartados: [] });
  await page.waitForTimeout(300);
  comprueba((await page.evaluate(() => window.__colado)) === 0 && !(await page.$("#contenido img")), "el HTML de una respuesta no se ejecuta ni se pinta");
  comprueba((await page.textContent(`${caja} strong`)) === "Guardar", "los nombres de botones van en negrita");
  comprueba(!(await page.isVisible("#opinion")), "una respuesta de la IA no deja dar la opinión");
  comprueba((await page.textContent(caja)).includes("Sale de los resúmenes de los perfiles y del glosario"), "sin fichas dice de dónde sale");
  const fallo = "No se ha podido redactar la respuesta. Estas son las fichas del buscador.";
  await simulada(page, "Prueba", { tipo: "fichas", aviso: fallo, fallo: true, encaja: true, fichas: [] });
  comprueba((await page.textContent("#contenido .error")) === fallo, "un fallo de la IA se dice");
  comprueba(!(await page.isVisible("#opinion")), "una respuesta en la que ha fallado la IA tampoco deja dar la opinión");
  await simulada(page, "Prueba", { mensaje: "Has hecho muchas peticiones seguidas." }, 429);
  comprueba((await page.textContent("#contenido")).length > 0 && !(await page.$(caja)), "un error del servidor no deja la espera puesta");
  informe.errores = informe.errores.filter((e) => !e.includes("status of 429"));

  // 4. «Cambiar» a mitad: la pregunta se cancela y su respuesta no aparece con la otra etiqueta.
  await page.unroute("**/api/pregunta/preguntar");
  await page.route("**/api/pregunta/preguntar", async (ruta) => {
    await new Promise((listo) => setTimeout(listo, 1500));
    await ruta.fulfill({ status: 200, contentType: "application/json", body: JSON.stringify({ tipo: "ia", generadoConIa: true, respuesta: "TARDÍA", fichas: [], apartados: [] }) }).catch(() => {});
  });
  await page.fill("#pregunta", "Prueba");
  await page.click("#formulario button[type=submit]");
  await page.click("#cambiar");
  await page.click('[data-soy="cj"]');
  comprueba(await page.isEnabled("#formulario button[type=submit]"), "tras «Cambiar» se puede preguntar enseguida");
  await page.waitForTimeout(2000);
  comprueba(!(await page.textContent("#contenido")).includes("TARDÍA") && !(await page.isVisible("#respuesta")), "la respuesta de antes de «Cambiar» no aparece");
  await ctx.close();

  // 5. Oscuro y móvil, con una respuesta larga simulada.
  const larga = {
    tipo: "ia", generadoConIa: true, fichas: [],
    apartados: [{ documento: "Flujo de trabajo", titulo: "Un día cualquiera: el cierre de cada turno", enlace: "/flujo-de-trabajo.html#dia", lineas: ["Al final del turno, el Auxiliar **cierra** a cada residente. <b>HTML</b>"] }],
    respuesta: "No: el Auxiliar no cierra episodios; cierra el turno de cada residente.\n1. Abre al residente desde **Mis residentes**.\n2. En la tarjeta **Sin cambios**, pulsa **Confirmar sin cambios**.\nEl episodio lo cierra Enfermería o Medicina.",
  };
  for (const aspecto of ["oscuro", "movil", "movil-oscuro"]) {
    const otro = await abrir(browser, aspecto);
    informe[`desborde primera capa ia ${aspecto}`] = await desborde(otro.page);
    await captura(otro.page, `34-ia-primera-capa-${aspecto}`);
    await entrarComo(otro.page, "cj");
    await simulada(otro.page, "¿Dónde está el botón para que un auxiliar cierre un episodio?", larga);
    informe[`desborde respuesta ia ${aspecto}`] = await desborde(otro.page);
    await captura(otro.page, `35-ia-respuesta-${aspecto}`);
    await otro.ctx.close();
  }
}

// Lo que se ve mientras la página trabaja: el punto rojo, solo mientras el micrófono graba, y la espera junto al botón «Preguntar». Sin llamar a Mistral.
// Las respuestas por partes no se pueden simular con page.route, que las da de una vez: con __porPartes, la página recibe lo que se le mande con __manda.
function respuestaPorPartes() {
  const real = window.fetch.bind(window);
  window.fetch = (url, opciones) => {
    if (!window.__porPartes || !String(url).endsWith("/preguntar")) return real(url, opciones);
    const flujo = new ReadableStream({
      start(c) {
        window.__manda = (bytes) => c.enqueue(new Uint8Array(bytes));
        window.__cierra = () => c.close();
        opciones.signal.addEventListener("abort", () => c.error(opciones.signal.reason));
      },
    });
    return Promise.resolve(new Response(flujo, { status: 200, headers: { "Content-Type": "application/x-ndjson; charset=utf-8" } }));
  };
}

// Manda un trozo de texto partido en dos por donde caiga, también en medio de una letra con tilde: la red no respeta las líneas.
async function mandar(page, texto) {
  const bytes = [...Buffer.from(texto, "utf8")];
  const corte = bytes.findIndex((b) => b > 0xc0) + 1;
  await page.evaluate((b) => window.__manda(b), bytes.slice(0, corte));
  await page.waitForTimeout(50);
  await page.evaluate((b) => window.__manda(b), bytes.slice(corte));
}

// La señal (el ::before) cambia de un momento a otro: no basta con que se vea.
const seMueve = (page, sel) => page.locator(sel).evaluate(async (e) => {
  const vistos = new Set();
  for (let i = 0; i < 5; i++) {
    const s = getComputedStyle(e, "::before");
    vistos.add(s.transform + s.opacity);
    await new Promise((r) => setTimeout(r, 120));
  }
  return vistos.size > 1;
});

async function senales(browser) {
  informe.voz = 0;
  informe.simuladas = 0;
  const clase = (page) => page.evaluate(() => document.getElementById("estado-voz").className);
  const punto = (page) => page.evaluate(() => getComputedStyle(document.getElementById("estado-voz"), "::before").backgroundColor);
  for (const aspecto of ["claro", "oscuro", "movil", "movil-oscuro"]) {
    // El micrófono y las respuestas tardan un poco, para ver lo que se dice entre tanto.
    const { ctx, page } = await abrirConMicrofono(browser, aspecto, [() => {
      const abrir = navigator.mediaDevices.getUserMedia.bind(navigator.mediaDevices);
      navigator.mediaDevices.getUserMedia = async (o) => { await new Promise((r) => setTimeout(r, 600)); return abrir(o); };
    }, respuestaPorPartes]);
    // En el móvil, además, con «menos movimiento»: no deben quedarse quietas.
    if (aspecto.startsWith("movil")) await page.emulateMedia({ reducedMotion: "reduce" });
    let soltar = null;
    const retener = (ruta, estado, cuerpo) => page.route(ruta, async (r) => {
      await new Promise((ok) => { soltar = ok; });
      await r.fulfill({ status: estado, contentType: "application/json", body: JSON.stringify(cuerpo) }).catch(() => {});
    });
    await retener("**/api/pregunta/voz", 200, { texto: "¿Cómo registro un cambio?", largo: false, conDatos: false });
    await retener("**/api/pregunta/preguntar", 200, { tipo: "ia", generadoConIa: true, respuesta: "Pulsa **Registrar cambio**.", fichas: [], apartados: [] });
    await entrarComo(page, "orlando");

    await page.click("#hablar");
    comprueba((await estadoVoz(page)).startsWith("Abriendo el micrófono…") && (await clase(page)) === "girando", `${aspecto}: mientras se abre el micrófono lo dice, sin punto rojo`);
    await page.waitForSelector("#estado-voz.grabando");
    comprueba((await estadoVoz(page)).startsWith("Grabando: te escucho."), `${aspecto}: al grabar dice que escucha`);
    comprueba((await punto(page)) !== "rgba(0, 0, 0, 0)", `${aspecto}: al grabar se ve el punto rojo`);
    comprueba(await seMueve(page, "#estado-voz"), `${aspecto}: el punto rojo parpadea`);
    await page.waitForTimeout(1100);
    await page.locator("#microfono").scrollIntoViewIfNeeded();
    comprueba(await page.locator("#estado-voz").evaluate((e) => { const r = e.getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; }), `${aspecto}: la señal de grabar cabe en la pantalla`);
    await captura(page, `40-grabando-${aspecto}`);
    informe[`desborde grabando ${aspecto}`] = await desborde(page);

    await page.click("#enviar-voz");
    await page.waitForSelector("#estado-voz.girando");
    comprueba((await estadoVoz(page)).startsWith("Enviando…") && (await punto(page)) === "rgba(0, 0, 0, 0)", `${aspecto}: al enviar ya no hay punto rojo`);
    comprueba(await seMueve(page, "#estado-voz"), `${aspecto}: el círculo gira mientras se pasa a texto`);
    await captura(page, `41-enviando-${aspecto}`);
    while (!soltar) await page.waitForTimeout(50);
    soltar(); soltar = null;
    await page.waitForFunction(() => document.getElementById("pregunta").value === "¿Cómo registro un cambio?");

    const boton = "#enviar-pregunta";
    await page.click(boton);
    comprueba((await page.textContent(boton)) === "Preguntando…" && await page.isDisabled(boton), `${aspecto}: el botón dice que ya se ha pulsado`);
    comprueba(await seMueve(page, boton), `${aspecto}: el círculo del botón gira`);
    comprueba((await estadoVoz(page)) === "", `${aspecto}: deja de pedir que se pulse «Preguntar»`);
    await page.waitForFunction(() => /: [1-9]\ss\.$/.test(document.getElementById("espera-pregunta").textContent));
    comprueba(await page.locator("#espera-pregunta").evaluate((e) => { const r = e.getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; }), `${aspecto}: la espera se ve sin desplazarse`);
    await captura(page, `42-esperando-${aspecto}`);
    informe[`desborde esperando ${aspecto}`] = await desborde(page);
    while (!soltar) await page.waitForTimeout(50);
    soltar(); soltar = null;
    await page.waitForSelector('#contenido [data-generado-con-ia="true"]');
    comprueba((await page.textContent(boton)) === "Preguntar" && await page.isEnabled(boton) && !(await page.isVisible("#espera-pregunta")), `${aspecto}: al contestar, el botón y la espera vuelven a su sitio`);
    comprueba(JSON.stringify(await page.evaluate(() => window.__leido)) === '["Pulsa Registrar cambio."]', `${aspecto}: la voz lee solo la respuesta, sin anunciar la IA`);
    comprueba((await page.textContent('#contenido [data-generado-con-ia="true"] h3')) === "Respuesta redactada por una IA", `${aspecto}: el título dice que es de una IA`);

    // Por partes: lo que elige la IA se enseña plegado mientras redacta. Las fichas son de verdad, las del buscador.
    const fichas = await page.evaluate(async () => {
      const token = document.querySelector('input[name="__RequestVerificationToken"]').value;
      const r = await fetch("/pendientes-cj/api/pregunta/preguntar?real", { method: "POST", headers: { "Content-Type": "application/json", "X-Pregunta-ResidApp": "1", RequestVerificationToken: token }, body: JSON.stringify({ texto: "¿Cómo cambio mi contraseña?" }) });
      return (await r.json()).fichas;
    });
    comprueba(fichas.length > 1, `${aspecto}: hay fichas para la prueba: ${fichas.length}`);
    const elegidas = (f, apartados = []) => JSON.stringify({ tipo: "elegidas", fichas: f, apartados }) + "\n";
    const manual = [{ documento: "Manual de usuario", titulo: "Entrar y salir de la aplicación", enlace: "/Manual#entrar" }];
    const final = JSON.stringify({ tipo: "ia", generadoConIa: true, respuesta: "Se cambia en **Mi cuenta**.", fichas: [fichas[0]], apartados: [] });
    const plegadas = page.locator("#elegidas > details");
    const preguntarPorPartes = async (texto) => {
      await page.evaluate(() => { window.__porPartes = true; window.__leido = []; });
      await page.fill("#pregunta", texto);
      await page.click(boton);
      await page.waitForFunction(() => document.getElementById("enviar-pregunta").disabled);
    };
    const enPantalla = (sel) => page.locator(sel).first().evaluate((e) => { const r = e.getBoundingClientRect(); return r.top >= 0 && r.bottom <= innerHeight; });

    await preguntarPorPartes("¿Cómo cambio mi contraseña?");
    await mandar(page, elegidas(fichas, manual));
    await page.waitForSelector("#elegidas > details");
    comprueba((await page.textContent("#elegidas > p")) === "Mientras tanto, esto es lo que la IA ha elegido para leer. Puede que no todo venga al caso.", `${aspecto}: dice que es lo que ha elegido la IA, no la respuesta`);
    comprueba((await plegadas.count()) === fichas.length && (await page.locator("#elegidas > details[open]").count()) === 0, `${aspecto}: salen todas las elegidas, plegadas`);
    comprueba((await page.textContent("#elegidas > details summary")) === fichas[0].codigo + fichas[0].pregunta, `${aspecto}: cada una con su código y su pregunta`);
    comprueba((await foco(page)) !== "respuesta-t" && await page.isVisible("#espera-pregunta") && await page.isDisabled(boton), `${aspecto}: no mueve el foco y sigue esperando`);
    comprueba((await page.textContent("#contenido .nota")).startsWith("Preguntando a la IA."), `${aspecto}: en «Respuesta» sigue diciendo que pregunta`);
    comprueba(await enPantalla("#elegidas > details"), `${aspecto}: la primera elegida se ve sin desplazarse`);
    await captura(page, `43-elegidas-${aspecto}`);
    informe[`desborde elegidas ${aspecto}`] = await desborde(page);
    // Otra vuelta: se añade lo nuevo, sin repetir la frase.
    await mandar(page, elegidas([{ ...fichas[0], codigo: "OTR-01", pregunta: "¿Y si aún no la sé?" }]));
    await page.waitForFunction((n) => document.querySelectorAll("#elegidas > details").length === n, fichas.length + 1);
    comprueba((await page.locator("#elegidas > p").count()) === 1 + manual.length, `${aspecto}: en la segunda vuelta no repite la frase`);
    // Nadie lee ninguna: la respuesta llega como siempre.
    await mandar(page, final);
    await page.evaluate(() => window.__cierra());
    await page.waitForSelector('#contenido [data-generado-con-ia="true"]');
    await page.waitForFunction(() => document.activeElement?.id === "respuesta-t");
    comprueba((await page.locator("#elegidas > *").count()) === 0, `${aspecto}: con la respuesta se quitan las elegidas`);

    // Con una ficha abierta, no se le quita de delante, y la voz de una pregunta hablada espera.
    await page.evaluate(() => { window.__porPartes = false; });
    await page.fill("#pregunta", "");
    await page.click("#hablar");
    await page.waitForSelector("#estado-voz.grabando");
    await page.waitForTimeout(300);
    await page.click("#enviar-voz");
    while (!soltar) await page.waitForTimeout(50);
    soltar(); soltar = null;
    await page.waitForFunction(() => document.getElementById("pregunta").value === "¿Cómo registro un cambio?");
    await page.evaluate(() => { window.__porPartes = true; window.__leido = []; });
    await page.click(boton);
    await page.waitForFunction(() => document.getElementById("enviar-pregunta").disabled);
    await mandar(page, elegidas(fichas));
    await page.click("#elegidas > details summary");
    comprueba(await page.isVisible("#elegidas > details[open] ol li"), `${aspecto}: al abrirla se ven los pasos`);
    comprueba((await page.locator("#elegidas .botones").count()) === 0, `${aspecto}: sin el enlace que se llevaría la página`);
    informe[`desborde leyendo ${aspecto}`] = await desborde(page);
    await mandar(page, final);
    await page.evaluate(() => window.__cierra());
    await page.waitForSelector("#elegidas > .terminada");
    comprueba((await page.textContent("#elegidas > .terminada span")) === "La respuesta ya está.", `${aspecto}: avisa de que ya está`);
    comprueba((await foco(page)) !== "respuesta-t" && await page.isVisible("#elegidas > details[open] ol li") && (await page.evaluate(() => window.__leido.length)) === 0, `${aspecto}: no le quita la ficha, ni el foco, ni se pone a leer`);
    comprueba(await enPantalla("#elegidas > .terminada"), `${aspecto}: el aviso se ve aunque la ficha sea larga`);
    comprueba(await page.isEnabled(boton) && !(await page.isVisible("#espera-pregunta")), `${aspecto}: deja de esperar`);
    await captura(page, `44-leyendo-y-ya-esta-${aspecto}`);
    await page.click("#elegidas > .terminada button");
    comprueba((await foco(page)) === "respuesta-t" && (await page.locator("#elegidas > *").count()) === 0, `${aspecto}: «Ver la respuesta» lleva a ella`);
    comprueba(JSON.stringify(await page.evaluate(() => window.__leido)) === '["Se cambia en Mi cuenta."]', `${aspecto}: y entonces la lee`);

    // La conexión se corta después de elegir: ni se queda esperando ni pasan por buenas las elegidas.
    for (const abierta of [false, true]) {
      await preguntarPorPartes("¿Cómo cambio mi contraseña?");
      await mandar(page, elegidas(fichas));
      if (abierta) await page.click("#elegidas > details summary");
      else await page.waitForSelector("#elegidas > details");
      await page.evaluate(() => window.__cierra());
      if (abierta) {
        await page.waitForSelector("#elegidas > .terminada");
        comprueba((await page.textContent("#elegidas > .terminada")) === "La IA no ha podido contestar.Ver qué ha pasado", `${aspecto}: leyendo una ficha, dice que no ha podido contestar`);
        await page.click("#elegidas > .terminada button");
      }
      await page.waitForFunction(() => document.activeElement?.id === "respuesta-t");
      comprueba((await page.textContent("#contenido")) === "No se ha podido contestar. Vuelve a intentarlo." && (await page.locator("#elegidas > *").count()) === 0, `${aspecto}: si se corta a medias lo dice (${abierta ? "leyendo" : "sin leer"})`);
    }
    await page.evaluate(() => { window.__porPartes = false; });

    // Cambiar de etiqueta con la pregunta en el aire no deja el botón a medias.
    if (aspecto === "claro") {
      await preguntarPorPartes("¿Cómo cambio mi contraseña?");
      await mandar(page, elegidas(fichas));
      await page.click("#elegidas > details summary");
      await page.click("#cambiar");
      await entrarComo(page, "orlando");
      comprueba((await page.locator("#elegidas > *").count()) === 0 && !(await page.isVisible("#respuesta")), "tras «Cambiar» no quedan las elegidas");
      await page.evaluate(() => { window.__porPartes = false; });
      await page.fill("#pregunta", "¿Cómo registro un cambio?");
      await page.click(boton);
      while (!soltar) await page.waitForTimeout(50);
      await page.click("#cambiar");
      soltar(); soltar = null;
      await entrarComo(page, "cj");
      comprueba((await page.textContent(boton)) === "Preguntar" && await page.isEnabled(boton) && !(await page.isVisible("#espera-pregunta")), "tras «Cambiar» el botón queda listo");
    }
    await ctx.close();
  }
}

(async () => {
  const voz = process.env.VOZ;
  if (modo === "microfono" && (!voz || !fs.existsSync(voz))) throw new Error("Falta VOZ (el WAV de la voz sintética).");
  // El micrófono falso: Chrome lee el WAV como si fuera el micrófono, sin repetirlo, y concede el permiso sin preguntar.
  const browser = await abrirChrome(modo === "microfono"
    ? ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream", `--use-file-for-fake-audio-capture=${voz}%noloop`]
    : modo === "senales" ? ["--use-fake-device-for-media-stream", "--use-fake-ui-for-media-stream"] : []);
  try {
    await (modo === "apagado" ? apagado(browser) : modo === "dev" ? dev(browser) : modo === "solo-avance" ? soloAvance(browser)
      : modo === "limite" ? limite(browser) : modo === "caducada" ? caducada(browser) : modo === "microfono" ? microfono(browser)
      : modo === "ia" ? ia(browser) : modo === "senales" ? senales(browser) : encendido(browser));
  } catch (e) {
    informe.fallos.push("excepción: " + e.message.split("\n")[0]);
  } finally {
    await browser.close();
  }
  for (const [k, v] of Object.entries(informe)) if (k.startsWith("desborde") && v > 0) informe.fallos.push(`${k}: ${v} px`);
  console.log(JSON.stringify(informe, null, 2));
  process.exit(informe.fallos.length || informe.errores.length ? 1 : 0);
})();
