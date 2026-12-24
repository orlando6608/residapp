// Que los documentos de CJ (docs/pendientes-cj) no pierdan respuestas ya guardadas. Cada guardado sustituye el fichero entero, así que una página que no tenga lo último que hay
// en el servidor lo borraría. Un documento de cada variante del guion y tres casos: la lectura tarda, falla, o la página se quedó abierta mientras se contestaba en otro sitio.
// Uso, solo en local (borra las respuestas de esos documentos): la app como en el paso 2 de SKILL.md, con PendientesCj__CarpetaRespuestas=<CARPETA>, una carpeta de usar y tirar:
//   BASE_URL=<app> CARPETA=<carpeta de respuestas de la app> node recorrido-respuestas-cj.js
const fs = require("fs");
const path = require("path");
const { base, abrirChrome, contexto } = require("./comun.js");

if (!["localhost", "127.0.0.1"].includes(new URL(base).hostname)) throw new Error("Solo en local: este recorrido borra respuestas.");
const carpeta = process.env.CARPETA;
const informe = { fallos: [], bien: [], errores: [] };
const comprueba = (cond, que) => (cond ? informe.bien : informe.fallos).push(que);

const fichero = (doc) => path.join(carpeta, doc + ".respuestas.json");
const contestadas = (doc) => {
  const r = JSON.parse(fs.readFileSync(fichero(doc), "utf8")).respuestas;
  return Object.keys(r).filter((q) => r[q].respondida).join(" ");
};

// Otro navegador, sin nada guardado en él. Sin service worker: se saltaría la espera y el fallo simulados.
async function abrir(browser, doc, antes) {
  const page = await (await contexto(browser, "claro", { serviceWorkers: "block" })).newPage();
  page.on("pageerror", (e) => informe.errores.push(`${doc}: ${e.message}`));
  await page.goto(`${base}/AccesoCj?returnUrl=${encodeURIComponent("/pendientes-cj/index.html")}`);
  await page.fill("#clave", "CJ123");
  await Promise.all([page.waitForURL((u) => u.pathname.endsWith("/index.html")), page.click("button[type=submit]")]);
  if (antes) await antes(page);
  await page.goto(`${base}/pendientes-cj/${doc}.html`);
  return page;
}
const lectura = (page, hacer) => page.route("**/api/respuestas/**", (r) => (r.request().method() === "GET" ? hacer(r) : r.continue()));
const estado = (page) => page.textContent("#estado");
const cargada = (page) => page.waitForFunction(() => /^(Guardado en el servidor|Lo que marques)/.test(document.getElementById("estado").textContent), null, { timeout: 30000 });
const opcion = (page, q) => page.locator(`[data-q="${q}"] label.choice`).first();
// Marca como lo haría una persona: si la opción está bloqueada, el clic no hace nada.
const marcar = (page, q) => opcion(page, q).click({ force: true });
const marcada = (page, q) => page.isChecked(`[data-q="${q}"] input >> nth=0`);
async function guardar(page) {
  await page.waitForTimeout(2500); // el guion espera 2 segundos desde el último cambio
  await cargada(page);
}
// La pestaña se esconde y se vuelve a ella: Chrome sin interfaz no lo hace al cambiar de pestaña.
const pestana = (page, visible) => page.evaluate((v) => {
  Object.defineProperty(document, "visibilityState", { configurable: true, get: () => (v ? "visible" : "hidden") });
  document.dispatchEvent(new Event("visibilitychange"));
}, visible);

async function recorrer(browser, doc, [a, b, c, d]) {
  fs.rmSync(fichero(doc), { force: true });
  const uno = await abrir(browser, doc);
  await cargada(uno);
  await marcar(uno, a);
  await marcar(uno, b);
  await guardar(uno);
  comprueba(contestadas(doc) === [a, b].join(" "), `${doc}: se guardan las dos primeras`);

  // 1. En otro ordenador la lectura tarda y se intenta marcar antes de que llegue.
  const dos = await abrir(browser, doc, (p) => lectura(p, async (r) => { await new Promise((ok) => setTimeout(ok, 3000)); await r.continue(); }));
  await marcar(dos, c);
  if (await dos.locator("[data-lote]").count()) await dos.locator("[data-lote]").first().click({ force: true });
  await cargada(dos);
  await guardar(dos);
  comprueba(contestadas(doc) === [a, b].join(" "), `${doc}: marcar antes de que cargue no borra lo guardado (${contestadas(doc)})`);
  await marcar(dos, c);
  await guardar(dos);
  comprueba(contestadas(doc) === [a, b, c].join(" "), `${doc}: después de cargar, se suma a lo que había (${contestadas(doc)})`);

  // 2. La primera página sigue abierta, sin la tercera respuesta. Se vuelve a ella y se marca otra.
  await uno.locator(`[data-q="${d}"] textarea`).first().focus();
  await pestana(uno, false);
  await pestana(uno, true);
  await cargada(uno);
  comprueba(await marcada(uno, c), `${doc}: al volver a la página, enseña lo contestado en otro sitio`);
  comprueba(await uno.evaluate((q) => document.activeElement.closest("[data-q]")?.dataset.q === q, d), `${doc}: al volver, el cursor sigue en su recuadro`);
  await marcar(uno, d);
  await guardar(uno);
  comprueba(contestadas(doc) === [a, b, c, d].join(" "), `${doc}: una página que se quedó abierta no borra lo de la otra (${contestadas(doc)})`);

  // 3. La lectura falla: no se puede marcar, lo dice, y se arregla sola.
  let falla = true;
  const tres = await abrir(browser, doc, (p) => lectura(p, (r) => (falla ? r.fulfill({ status: 503 }) : r.continue())));
  await tres.waitForFunction(() => document.getElementById("estado").classList.contains("error"));
  comprueba((await estado(tres)).startsWith("No se han podido leer las respuestas guardadas en el servidor."), `${doc}: si la lectura falla, lo dice`);
  await marcar(tres, a);
  comprueba(!(await marcada(tres, a)), `${doc}: si la lectura falla, no se puede marcar`);
  falla = false;
  await cargada(tres);
  comprueba((await marcada(tres, a)) && (await opcion(tres, a).locator("input").isEnabled()), `${doc}: cuando vuelve, enseña lo guardado y deja marcar`);
  comprueba(contestadas(doc) === [a, b, c, d].join(" "), `${doc}: al final siguen las cuatro (${contestadas(doc)})`);
}

(async () => {
  const browser = await abrirChrome();
  // A la vez: cada documento tiene su fichero.
  await Promise.all([
    recorrer(browser, "tablet-y-recuperacion-cuentas-cj", ["1.1", "1.2", "1.3", "1.4"]),
    recorrer(browser, "pruebas-3-basal-barthel", ["1", "2", "3", "4"]),
    recorrer(browser, "preguntas-por-perfil-cj", ["1", "2", "3", "faltan-auxiliar"]),
    recorrer(browser, "preguntas-por-perfil-orlando", ["1", "2", "3", "faltan-auxiliar"]),
  ]);
  await browser.close();
  console.log(JSON.stringify(informe, null, 1));
  process.exit(informe.fallos.length || informe.errores.length ? 1 : 0);
})().catch((e) => { console.log(JSON.stringify(informe, null, 1)); console.error(e); process.exit(2); });
