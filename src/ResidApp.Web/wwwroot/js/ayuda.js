// La ayuda de uso por escrito (docs/decisiones-arquitectura/0024-ayuda-de-uso-por-escrito.md): el botón flotante, su panel y la opción de la cabecera que lo oculta.
// La pregunta no se guarda en el navegador: el recuadro se vacía al cerrar el panel. La respuesta, que no la lleva, se queda para poder ir siguiendo los pasos.
(() => {
  const boton = document.getElementById("ayuda-boton");
  const opcion = document.getElementById("ayuda-alternar");
  const panel = document.getElementById("ayuda-panel");
  const formulario = panel.querySelector("form");
  const enviar = formulario.querySelector("button");
  const estado = document.getElementById("ayuda-estado");
  const fallo = document.getElementById("ayuda-fallo");
  const respuesta = document.getElementById("ayuda-respuesta");

  // ---- ocultar el botón: solo en este navegador y solo a esta cuenta ----

  const clave = `residapp-ayuda-oculta:${boton.dataset.cuenta}`;
  let oculto = false;
  try {
    oculto = localStorage.getItem(clave) !== null;
  } catch {
    // Sin almacenamiento (modo privado, bloqueado): el botón se ve.
  }

  const aplicar = () => {
    boton.hidden = oculto;
    opcion.querySelector("span").textContent = oculto ? "Mostrar el botón de ayuda" : "Ocultar el botón de ayuda";
  };
  aplicar();
  opcion.hidden = false;

  opcion.addEventListener("click", () => {
    oculto = !oculto;
    try {
      if (oculto) {
        localStorage.setItem(clave, "1");
      } else {
        localStorage.removeItem(clave);
      }
    } catch {
      // Sin almacenamiento: vale solo para esta página.
    }
    aplicar();
  });

  // Dos pantallas llevan su acción en una barra pegada abajo: el botón va por encima y, para tapar menos, solo con el icono.
  const barra = document.querySelector(".barra-accion");
  if (barra) {
    boton.querySelector("span").classList.add("visually-hidden");
    new ResizeObserver(() => document.documentElement.style.setProperty("--alto-barra-accion", `${barra.offsetHeight}px`)).observe(barra);
  }

  // ---- preguntar ----

  let enCurso = null;

  const terminar = () => {
    enCurso = null;
    window.quitarEspera(enviar);
  };

  formulario.addEventListener("submit", async (evento) => {
    evento.preventDefault();
    if (enCurso) {
      return;
    }
    const peticion = enCurso = new AbortController();
    const limite = setTimeout(() => peticion.abort(), 15000);
    fallo.hidden = true;
    respuesta.replaceChildren();
    window.indicarEspera(enviar, "Buscando…", false);
    estado.textContent = "Buscando…";

    let html = null;
    let motivo = "No se ha podido buscar. Vuelve a intentarlo.";
    try {
      const recibida = await fetch(formulario.action, {
        method: "POST", body: new URLSearchParams(new FormData(formulario)), headers: { "X-Ayuda-ResidApp": "1" },
        credentials: "same-origin", redirect: "manual", signal: peticion.signal,
      });
      if (recibida.ok) {
        html = await recibida.text();
      } else if (recibida.type === "opaqueredirect") {
        motivo = "No se ha podido buscar: tu sesión ha terminado. Vuelve a entrar.";
      } else if (recibida.status === 404) {
        motivo = "No se ha podido buscar: has cambiado de perfil en otra pestaña.";
      } else if (recibida.status === 429) {
        motivo = "Has preguntado muchas veces seguidas. Espera un minuto y vuelve a intentarlo.";
      }
    } catch {
      // Sin conexión, o ha tardado demasiado: queda el motivo general.
    }
    clearTimeout(limite);
    if (enCurso !== peticion) {
      return; // Se cerró el panel mientras buscaba.
    }
    terminar();

    if (html === null) {
      fallo.querySelector("span").textContent = motivo;
      fallo.hidden = false;
      estado.textContent = motivo;
      return;
    }
    respuesta.innerHTML = html;
    const fichas = respuesta.querySelectorAll("details").length;
    estado.textContent = [...[...respuesta.querySelectorAll("[data-ayuda-aviso]")].map((aviso) => aviso.textContent), fichas === 0 ? "" : fichas === 1 ? "Hay 1 ficha parecida." : `Hay ${fichas} fichas parecidas.`]
      .filter(Boolean).join(" ");
    respuesta.dispatchEvent(new Event("ayuda:escrita"));
  });

  // Al ponerse a hablar (ayuda-hablada.js), lo que se estaba buscando por escrito ya no se enseña: taparía la respuesta hablada.
  formulario.addEventListener("ayuda:cancelar", () => {
    enCurso?.abort();
    terminar();
    estado.textContent = "";
  });

  // ---- abrir y cerrar ----

  // Si se abre escuchando (ayuda-hablada.js), el foco va a su botón: en el recuadro sacaría el teclado del móvil.
  panel.addEventListener("shown.bs.offcanvas", () => {
    if (!panel.hasAttribute("data-hablando")) {
      formulario.querySelector("textarea").focus();
    }
  });
  panel.addEventListener("hide.bs.offcanvas", () => {
    enCurso?.abort();
    terminar();
    formulario.reset();
    estado.textContent = "";
    fallo.hidden = true;
  });
  window.addEventListener("pagehide", () => formulario.reset());
})();
