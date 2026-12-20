// Auditoría de contraste (WCAG 1.4.3): entra con cada cuenta, recorre las pantallas enlazadas desde su Inicio (solo GET, sin pulsar botones ni
// enviar formularios) y mide cada texto visible contra el fondo que tiene detrás. Apunta lo que no llega a 4,5:1 (3:1 si es texto grande).
// Uso: CUENTAS="cuenta-a,cuenta-b" TEMA=claro|oscuro [MAX=40] [BASE_URL=…] node auditoria-contraste.js
// Las cuentas tienen que estar dadas de alta (credenciales en ~/.residapp). Sale con código 1 si algo no llega al mínimo.
// No ve lo que solo sale al enviar un formulario (mensajes de error) ni las pantallas a las que no llegan los datos de esas cuentas.
const { base, abrirChrome, contexto, entrar } = require("./comun");

const cuentas = (process.env.CUENTAS ?? "").split(",").filter(Boolean);
const tema = process.env.TEMA ?? "claro";
const maxPaginas = Number(process.env.MAX ?? 40);
const fallos = new Map();
const visitadas = [];

const medir = () => {
  const rgb = (s) => (s.match(/[\d.]+/g) ?? []).map(Number);
  const mezcla = (arriba, abajo) => { const a = arriba[3] ?? 1; return [0, 1, 2].map(i => arriba[i] * a + abajo[i] * (1 - a)); };
  const fondo = (e) => {
    const capas = [];
    for (; e; e = e.parentElement) {
      const c = rgb(getComputedStyle(e).backgroundColor);
      if (c.length >= 3 && (c.length < 4 || c[3] > 0)) { capas.push(c); if (c.length < 4 || c[3] >= 1) break; }
    }
    let r = [255, 255, 255];
    for (let i = capas.length - 1; i >= 0; i--) r = mezcla(capas[i], r);
    return r;
  };
  const lum = (c) => c.slice(0, 3).map(v => v / 255).map(v => v <= 0.04045 ? v / 12.92 : ((v + 0.055) / 1.055) ** 2.4)
    .reduce((t, v, i) => t + v * [0.2126, 0.7152, 0.0722][i], 0);
  const hex = (c) => "#" + c.slice(0, 3).map(v => Math.round(v).toString(16).padStart(2, "0")).join("");
  const salida = [];
  for (const el of document.querySelectorAll("body *")) {
    if (!el.offsetParent && getComputedStyle(el).position !== "fixed") continue;
    const texto = [...el.childNodes].filter(n => n.nodeType === 3).map(n => n.textContent.trim()).join(" ").trim();
    if (!texto) continue;
    const st = getComputedStyle(el);
    if (st.visibility === "hidden" || Number(st.opacity) === 0) continue;
    const r = el.getBoundingClientRect();
    if (r.width === 0 || r.height === 0) continue;
    const bg = fondo(el);
    const color = mezcla(rgb(st.color), bg);
    const a = lum(color), b = lum(bg);
    const ratio = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    const px = parseFloat(st.fontSize), peso = Number(st.fontWeight) || 400;
    const grande = px >= 24 || (px >= 18.66 && peso >= 700);
    if (ratio < (grande ? 3 : 4.5)) {
      const clases = [...el.classList].filter(c => /^(btn|text-|link-|badge|alert|form-text|small|nav-link|breadcrumb)/.test(c)).join(".");
      const contenedor = el.closest(".alert, .card, .table, .list-group-item, .badge, .navbar, footer");
      salida.push({
        tag: el.tagName.toLowerCase(), clases, color: hex(color), fondo: hex(bg), ratio: Math.round(ratio * 100) / 100,
        dentro: contenedor ? [...contenedor.classList].filter(c => /^(alert|card|table|list-group-item|badge|navbar)/.test(c)).slice(0, 2).join(".") || contenedor.tagName.toLowerCase() : "página",
        texto: texto.slice(0, 50),
      });
    }
  }
  return salida;
};

(async () => {
  if (cuentas.length === 0) throw new Error("Falta CUENTAS: una o varias cuentas dadas de alta, separadas por comas.");
  const browser = await abrirChrome();
  try {
    for (const cuenta of cuentas) {
      const page = await entrar(await contexto(browser, tema), cuenta);
      await page.goto(`${base}/`);
      const cola = [new URL(page.url()).pathname + new URL(page.url()).search];
      const porRuta = new Map();
      const vistas = new Set();
      for (let i = 0; i < cola.length && vistas.size < maxPaginas; i++) {
        const url = cola[i];
        const ruta = url.split("?")[0];
        if (vistas.has(url) || (porRuta.get(ruta) ?? 0) >= 2) continue;
        vistas.add(url); porRuta.set(ruta, (porRuta.get(ruta) ?? 0) + 1);
        try {
          const resp = await page.goto(`${base}${url}`, { waitUntil: "load" });
          if (!resp || resp.status() >= 400) continue;
          visitadas.push(`${cuenta} ${url}`);
          for (const h of await page.$$eval("a[href]", as => as.map(a => a.getAttribute("href")))) {
            if (!h || !h.startsWith("/") || h.startsWith("//") || /Salir|Descargar|Pdf|Exportar|Imprimir|Csv|\.pdf|\/Acceso|Tema|Guia\/|flujo-de-trabajo|\.html|#/i.test(h)) continue;
            if (!cola.includes(h)) cola.push(h);
          }
          for (const f of await page.evaluate(medir)) {
            const clave = `${f.clases || f.tag} | ${f.color} sobre ${f.fondo} (${f.dentro})`;
            const e = fallos.get(clave) ?? { ...f, veces: 0, paginas: new Set() };
            e.veces++; e.paginas.add(ruta); fallos.set(clave, e);
          }
        } catch (err) { visitadas.push(`ERROR ${url}: ${err.message.slice(0, 80)}`); }
      }
    }
  } finally {
    await browser.close();
    const lista = [...fallos.entries()].sort((a, b) => b[1].veces - a[1].veces)
      .map(([k, v]) => `${String(v.veces).padStart(4)}  ${v.ratio.toFixed(2)}  ${k}  «${v.texto}»  [${[...v.paginas].slice(0, 4).join(", ")}${v.paginas.size > 4 ? ", …" : ""}]`);
    console.log(`Tema ${tema}: ${visitadas.length} páginas visitadas, ${fallos.size} combinaciones por debajo del mínimo.\n`);
    console.log(lista.join("\n"));
    console.log("\nPáginas:\n" + visitadas.join("\n"));
    if (fallos.size > 0) process.exitCode = 1;
  }
})();
