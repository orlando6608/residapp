// Deja el «Centro de demostración (ficticio)» (database/seed/demostracion.sql) listo para un ensayo, por la aplicación real y con las cuentas
// del juego «demo» (alta-juego.js con JUEGO=demo):
//   - La primera vez, Administración enciende la asistencia y el regreso a casa del Centro de Día (las dos funciones), con sus confirmaciones.
//   - Cierra los episodios abiertos de los residentes activos (Enfermería y, si son de Medicina, Medicina), sin comunicar a la familia salvo
//     cuando hubo derivación, y los da de baja con «Otro motivo: Reinicio de la demostración». Nada se borra: la auditoría queda.
//   - Da de alta a Rosa en la Residencia (primera plaza libre) y a Tomás en el Centro de Día, se los asigna a Lara (Auxiliar) y vincula a
//     Rosa con el familiar de demostración, contacto urgente y con el Portal Familiar autorizado.
// Si un episodio no se puede cerrar así, se para antes de dar de baja y dice cuál: ciérralo a mano y vuelve a lanzarlo.
// Uso: [BASE_URL=…] [SALIDA=…] node preparar-demo.js
const { base, abrirChrome, contexto, errores, entrar, captura } = require("./comun");

const MOTIVO = "Reinicio de la demostración";
const hecho = [];
let browser;

// Envía el formulario que contiene el botón y espera a la página siguiente.
async function pulsar(page, boton) {
  await Promise.all([page.waitForNavigation(), page.locator(boton).first().click()]);
}

// Elige en una lista la primera opción cuyo texto encaja.
async function elegir(page, lista, texto) {
  const opcion = await page.$$eval(`${lista} option`,
    (os, fuente) => os.find((o) => o.value && new RegExp(fuente, "i").test(o.textContent))?.value, texto.source);
  if (opcion === undefined) throw new Error(`No hay ninguna opción ${texto} en ${lista}.`);
  await page.selectOption(lista, opcion);
}

// Falla con el mensaje de la página si quedó un error de validación.
async function sinErrores(page, paso) {
  const texto = (await page.locator(".validation-summary-errors, .alert-danger, .text-danger:not(:empty)").allInnerTexts()).join(" ").trim();
  if (texto) {
    await captura(page, `fallo-${paso.replace(/[^a-z0-9]+/gi, "-")}`);
    throw new Error(`${paso}: ${texto}`);
  }
}

async function encenderCentroDeDia(admin) {
  await admin.goto(`${base}/Asistencia/Ajustes`);
  const formularios = [["/Asistencia/Ajustes", "Activar la asistencia", ["informada", "eipd"]],
    ["/Regreso/Ajustes", "Activar «Cómo vuelve»", ["informada", "eipd"]],
    ["/Regreso/Ajustes", "Activar la restricción de entrega", ["informada", "autoridad", "eipd", "personal"]]];
  for (const [ruta, etiqueta, casillas] of formularios) {
    await admin.goto(base + ruta);
    const formulario = admin.locator(`form[aria-label="${etiqueta}"]`);
    if (!(await formulario.count())) continue;
    for (const casilla of casillas) await formulario.locator(`input[name="${casilla}"]`).check();
    await Promise.all([admin.waitForNavigation(), formulario.locator('button[type="submit"]').click()]);
    await sinErrores(admin, etiqueta);
    hecho.push(etiqueta);
  }
}

async function residentesActivos(admin) {
  await admin.goto(`${base}/Administracion/Residentes`);
  await sinErrores(admin, "la lista de residentes");
  return admin.$$eval('div.d-none.d-md-block a[href*="/Administracion/Residente?"]',
    (as) => as.map((a) => ({ id: new URL(a.href).searchParams.get("residenteId"), nombre: a.textContent.trim() })));
}

async function eventosAbiertos(page, residenteId) {
  await page.goto(`${base}/Enfermeria/Residente?residenteId=${residenteId}`);
  const tarjeta = page.locator("div.card", { has: page.locator('h2:has-text("Eventos abiertos")') });
  if (await tarjeta.locator(".alert-danger").count()) throw new Error(`No se han podido leer los eventos abiertos de ${residenteId}.`);
  return tarjeta.locator('a[href*="eventoId="]').evaluateAll((as) => as.map((a) => new URL(a.href).searchParams.get("eventoId")));
}

// Con derivación, el cierre pide una comunicación relevante y un intento de llamada: se apunta uno ficticio «No contesta».
async function intentoDeLlamada(page, perfil, eventoId) {
  await page.goto(`${base}/${perfil}/Protocolo?eventoId=${eventoId}`);
  const formulario = page.locator('form[action*="IntentoLlamada"]');
  if (!(await formulario.count())) return;
  if (!(await page.inputValue('input[name="Call.Contacto"]')).trim()) await page.fill('input[name="Call.Contacto"]', "Familiar (ficticio)");
  await elegir(page, 'select[name="Call.Resultado"]', /no contesta/i);
  await Promise.all([page.waitForNavigation(), formulario.locator('button[type="submit"]').click()]);
  await sinErrores(page, `la llamada del episodio ${eventoId}`);
}

// Cierra el episodio si el perfil puede (si no, la aplicación redirige y devuelve false).
async function cerrar(page, perfil, eventoId) {
  await page.goto(`${base}/${perfil}/Cerrar?eventoId=${eventoId}`);
  if (!(await page.locator(`form[action*="/${perfil}/Cerrar"]`).count())) return false;
  if (!(await page.locator('label[for="comunicacion-NoComunicar"]').count())) {
    await intentoDeLlamada(page, perfil, eventoId);
    await page.goto(`${base}/${perfil}/Cerrar?eventoId=${eventoId}`);
    await page.selectOption('select[name="Form.TipoComunicacion"]', "Relevante");
    await page.fill('textarea[name="Form.TextoComunicacion"]', `${MOTIVO}: comunicación ficticia.`);
  } else await page.locator('label[for="comunicacion-NoComunicar"]').click();
  await pulsar(page, `form[action*="/${perfil}/Cerrar"] button[type="submit"]`);
  await sinErrores(page, `cerrar el episodio ${eventoId}`);
  return true;
}

async function cumplirIndicaciones(page, eventoId) {
  for (let i = 0; i < 20; i++) {
    await page.goto(`${base}/Enfermeria/Indicaciones`);
    const formulario = page.locator('form[action*="ProgresoIndicacion"]', { has: page.locator(`input[name="eventoId"][value="${eventoId}" i]`) })
      .filter({ hasNot: page.locator('input[name="realizada"][value="false"]') });
    if (!(await formulario.count())) return;
    await Promise.all([page.waitForNavigation(), formulario.first().locator('button[type="submit"]').click()]);
    await sinErrores(page, `una indicación del episodio ${eventoId}`);
  }
}

async function avanzarEnfermeria(page, eventoId) {
  const detalle = `${base}/Enfermeria/DetalleCambio?eventoId=${eventoId}`;
  await page.goto(detalle);
  if (await page.locator('form[action*="EmpezarValoracion"]').count()) {
    await pulsar(page, 'form[action*="EmpezarValoracion"] button[type="submit"]');
    await page.goto(detalle);
  }
  if (await page.locator('a:has-text("Completar valoración")').count()) {
    await page.goto(`${base}/Enfermeria/Valoracion?eventoId=${eventoId}`);
    await page.fill('textarea[name="Form.Valoracion"]', `${MOTIVO}.`);
    await pulsar(page, 'form[action*="/Enfermeria/Valoracion"] button[type="submit"]');
    await sinErrores(page, `la valoración de Enfermería del episodio ${eventoId}`);
    await page.goto(detalle);
  }
  if (await page.locator('a:has-text("Leer y registrar las indicaciones")').count()) await cumplirIndicaciones(page, eventoId);
  return cerrar(page, "Enfermeria", eventoId);
}

async function avanzarMedicina(page, eventoId) {
  await page.goto(`${base}/Medicina/Escalado?eventoId=${eventoId}`);
  if (await page.locator('form[action*="EmpezarValoracion"]').count()) await pulsar(page, 'form[action*="EmpezarValoracion"] button[type="submit"]');
  await page.goto(`${base}/Medicina/Valoracion?eventoId=${eventoId}`);
  if (await page.locator('form[action*="/Medicina/Valoracion"]').count()) {
    const campos = ["HallazgosExploracion", "Valoracion", "Actuaciones"].map((c) => page.locator(`textarea[name="Form.${c}"]`));
    if ((await Promise.all(campos.map((c) => c.inputValue()))).every((v) => !v.trim())) {
      await campos[1].fill(`${MOTIVO}.`);
      await pulsar(page, 'form[action*="/Medicina/Valoracion"] button:has-text("Guardar borrador")');
      await sinErrores(page, `la valoración de Medicina del episodio ${eventoId}`);
    }
  }
  return cerrar(page, "Medicina", eventoId);
}

async function darDeBaja(admin, residente, enfermeria, medicina) {
  await admin.goto(`${base}/Administracion/Residente?residenteId=${residente.id}`);
  if (await admin.locator('button:has-text("Reanudar atención")').count()) await pulsar(admin, 'button:has-text("Reanudar atención")');
  for (let vuelta = 0; vuelta < 4; vuelta++) {
    const abiertos = await eventosAbiertos(enfermeria, residente.id);
    if (!abiertos.length) break;
    if (vuelta === 3) throw new Error(`${residente.nombre}: no se han podido cerrar los episodios ${abiertos.join(", ")}. Ciérralos a mano.`);
    for (const eventoId of abiertos) {
      if ((await avanzarEnfermeria(enfermeria, eventoId)) || (await avanzarMedicina(medicina, eventoId))) hecho.push(`episodio cerrado de ${residente.nombre}`);
    }
  }
  await admin.goto(`${base}/Administracion/DarDeBaja?residenteId=${residente.id}`);
  await elegir(admin, 'select[name="Form.Motivo"]', /^\s*otro/i);
  await admin.fill('textarea[name="Form.MotivoTexto"]', `${MOTIVO}.`);
  await pulsar(admin, 'form[action*="DarDeBaja"] button[type="submit"]');
  if (!admin.url().includes("/Administracion/Bajas")) {
    await sinErrores(admin, `la baja de ${residente.nombre}`);
    throw new Error(`La baja de ${residente.nombre} no terminó: ${admin.url()}`);
  }
  hecho.push(`baja de ${residente.nombre}`);
}

async function darDeAlta(admin, { nombre, nacimiento, sexo, unidad, conPlaza, sinContacto }) {
  await admin.goto(`${base}/Residents/Create`);
  await elegir(admin, 'select[name="UnidadId"]', unidad);
  if (conPlaza) {
    const plaza = await admin.$$eval('select[name="Ubicacion"] optgroup',
      (gs) => gs.find((g) => g.label === "Residencia")?.querySelector('option[value^="p:"]')?.value);
    if (!plaza) throw new Error("No queda ninguna plaza libre en la Residencia.");
    await admin.selectOption('select[name="Ubicacion"]', plaza);
  }
  await admin.fill('input[name="NombreVisible"]', nombre);
  await admin.fill('input[name="FechaNacimiento"]', nacimiento);
  await elegir(admin, 'select[name="SexoDocumentadoCodigo"]', sexo);
  await admin.fill('textarea[name="MotivoSinContacto"]', sinContacto);
  await pulsar(admin, 'form[action*="/Residents/Create"] button[type="submit"]');
  await sinErrores(admin, `el alta de ${nombre}`);
  const id = (await admin.textContent("main code"))?.trim();
  if (!admin.url().includes("/Residents/Confirmation") || !id) throw new Error(`El alta de ${nombre} no terminó: ${admin.url()}`);
  hecho.push(`alta de ${nombre}`);
  return id;
}

async function asignarALara(admin, residenteId) {
  await admin.goto(`${base}/Administracion/Usuarios`);
  await admin.goto(base + await admin.locator("tr", { has: admin.locator('code:text-is("demo-auxiliar-lara")') })
    .locator('a[href*="/Administracion/Usuario?"]').getAttribute("href"));
  await admin.goto(base + await admin.locator('a[href*="/Administracion/PerfilUsuario?"]').first().getAttribute("href"));
  await admin.selectOption('select[name="residenteId"]', residenteId);
  await pulsar(admin, 'form:has(#residente-nuevo) button[type="submit"]');
  await sinErrores(admin, "la asignación a Lara");
}

async function vincularFamiliar(admin, residenteId) {
  await admin.goto(`${base}/Administracion/VincularFamiliar?residenteId=${residenteId}&q=${encodeURIComponent("demostración")}`);
  await elegir(admin, 'select[name="Form.FamiliarId"]', /Familiar de demostración/);
  await admin.fill('input[name="Form.Relacion"]', "Hija");
  await pulsar(admin, 'form[action*="VincularFamiliar"][method="post"] button[type="submit"]');
  await sinErrores(admin, "el vínculo con el familiar");
  // Contacto urgente: el familiar recién vinculado (el único).
  await admin.goto(`${base}/Administracion/ContactoUrgente?residenteId=${residenteId}`);
  await admin.locator('input[name="Form.VinculosIds"]').first().check();
  await admin.fill('textarea[name="Form.MotivoSinContacto"]', "");
  await pulsar(admin, 'form[action*="ContactoUrgente"] button[type="submit"]');
  await sinErrores(admin, "el contacto urgente");
  // Portal Familiar: la cuenta va con el familiar; basta abrir y activar la autorización de este vínculo.
  await admin.goto(`${base}/Administracion/Residente?residenteId=${residenteId}`);
  const autorizacion = await admin.getAttribute('a[href*="/Administracion/AutorizacionFamiliar?"]', "href");
  for (const cambio of ["Abrir", "Activar"]) {
    await admin.goto(base + autorizacion);
    await pulsar(admin, `form:has(input[name="Form.Cambio"][value="${cambio}"]) button[type="submit"]`);
    await sinErrores(admin, `la autorización del Portal Familiar (${cambio})`);
  }
  hecho.push("familiar vinculado a Rosa");
}

(async () => {
  browser = await abrirChrome();
  const admin = await entrar(await contexto(browser), "demo-administracion", null);
  const enfermeria = await entrar(await contexto(browser), "demo-enfermeria-eva", null);
  const medicina = await entrar(await contexto(browser), "demo-medicina", null);

  await encenderCentroDeDia(admin);
  for (const residente of await residentesActivos(admin)) await darDeBaja(admin, residente, enfermeria, medicina);

  const rosa = await darDeAlta(admin, { nombre: "Rosa Martín (ficticia)", nacimiento: "1938-05-12", sexo: /mujer/i, unidad: /^Residencia/,
    conPlaza: true, sinContacto: "Se vincula a continuación al familiar de demostración." });
  const tomas = await darDeAlta(admin, { nombre: "Tomás Ruiz (ficticio)", nacimiento: "1941-09-03", sexo: /hombre/i, unidad: /Centro de Día/,
    conPlaza: false, sinContacto: "Sin familia conocida (demostración)." });
  for (const id of [rosa, tomas]) await asignarALara(admin, id);
  hecho.push("Rosa y Tomás asignados a Lara");
  await vincularFamiliar(admin, rosa);

  await browser.close();
  console.log(JSON.stringify({ hecho, erroresConsola: errores }, null, 2));
  process.exit(errores.length ? 1 : 0);
})().catch(async (error) => {
  console.error(error);
  console.error(JSON.stringify({ hecho }));
  await browser?.close();
  process.exit(1);
});
