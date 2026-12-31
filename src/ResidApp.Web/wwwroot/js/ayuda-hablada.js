// Preguntar hablando cómo se usa ResidApp (docs/decisiones-arquitectura/0025-interfaz-operativa-con-voz.md, paso 1), en el panel de ayuda.js.
// Tocar el botón flotante abre el panel y el micrófono. El audio vive en la memoria de esta página y solo sale al tocar «Parar y enviar»: a los 15 segundos, al
// descartar, al escribir, al cerrar el panel, al ocultar la página o si se corta, se borra. El micrófono no se vuelve a abrir solo, ni escucha mientras se lee.
(() => {
  const zona = document.getElementById("ayuda-voz");
  const tipos = ["audio/webm;codecs=opus", "audio/mp4", "audio/ogg;codecs=opus"];
  const tipo = navigator.mediaDevices?.getUserMedia && window.MediaRecorder ? tipos.find((t) => MediaRecorder.isTypeSupported(t)) : null;
  const flotante = document.getElementById("ayuda-boton");
  if (!tipo) {
    flotante.querySelector("use").setAttribute("href", `${zona.dataset.iconos}#ayuda`);
    document.getElementById("ayuda-boton-hablando").remove();
    return; // Sin micrófono o sin poder grabar: queda la ayuda escrita, con su botón de siempre.
  }

  const maxSegundos = 15;
  const panel = document.getElementById("ayuda-panel");
  const formulario = panel.querySelector("form");
  const recuadro = formulario.querySelector("textarea");
  const respuesta = document.getElementById("ayuda-respuesta");
  const falloEscrita = document.getElementById("ayuda-fallo");
  const estado = document.getElementById("ayuda-voz-estado");
  const tiempo = document.getElementById("ayuda-voz-tiempo");
  const boton = document.getElementById("ayuda-voz-boton");
  const descartar = document.getElementById("ayuda-voz-descartar");
  const escribir = document.getElementById("ayuda-voz-escribir");
  const repetir = document.getElementById("ayuda-voz-repetir");
  const puedeLeer = "speechSynthesis" in window;

  // ---- las dos preferencias: solo en este navegador y solo de esta cuenta ----

  const preferencia = (id, nombre) => {
    const casilla = document.getElementById(id);
    const clave = `residapp-ayuda-${nombre}:${flotante.dataset.cuenta}`;
    try {
      casilla.checked = localStorage.getItem(clave) !== null;
    } catch {
      // Sin almacenamiento: vale solo para esta página.
    }
    casilla.addEventListener("change", () => {
      try {
        if (casilla.checked) {
          localStorage.setItem(clave, "1");
        } else {
          localStorage.removeItem(clave);
        }
      } catch {
        // Lo mismo.
      }
    });
    return casilla;
  };
  const abrirParaEscribir = preferencia("ayuda-voz-abrir-escribir", "escribir");
  const sinLeer = preferencia("ayuda-voz-sin-leer", "sin-leer");
  sinLeer.addEventListener("change", () => sinLeer.checked && callar());

  // ---- los estados del botón (docs/producto/voz-operativa-propuesta.md, 2.1): siempre icono y texto ----

  const aspectos = {
    disponible: ["dictado", "Hablar"],
    escuchando: ["escuchando", "Parar y enviar"],
    respondiendo: ["voz", "Callar"],
  };
  let actual = "disponible";

  const poner = (nuevo, texto) => {
    actual = nuevo;
    window.quitarEspera(boton);
    boton.dataset.estado = nuevo;
    if (aspectos[nuevo]) {
      boton.querySelector("use").setAttribute("href", `${zona.dataset.iconos}#${aspectos[nuevo][0]}`);
      boton.querySelector("span").textContent = aspectos[nuevo][1];
    } else {
      window.indicarEspera(boton, nuevo === "abriendo" ? "Abriendo…" : "Consultando…", false);
    }
    const ocupado = ["abriendo", "escuchando", "consultando"].includes(nuevo);
    descartar.hidden = tiempo.hidden = nuevo !== "escuchando";
    escribir.hidden = !ocupado;
    formulario.hidden = ocupado;
    repetir.hidden = ocupado || !ultimoDicho || !puedeLeer;
    if (texto !== undefined) {
      estado.textContent = texto;
    }
  };

  // ---- leer en voz alta ----

  let ultimoDicho = "";
  let frase = null;

  const callar = () => {
    frase = null;
    if (puedeLeer) {
      speechSynthesis.cancel();
    }
    if (actual === "respondiendo") {
      poner("disponible", "");
    }
  };

  const decir = (texto) => {
    ultimoDicho = texto;
    if (!puedeLeer) {
      return;
    }
    speechSynthesis.cancel();
    const nueva = frase = new SpeechSynthesisUtterance(texto);
    const voces = speechSynthesis.getVoices().filter((v) => v.localService && /^es([-_]|$)/i.test(v.lang));
    nueva.voice = voces.find((v) => /^es[-_]ES$/i.test(v.lang)) ?? voces[0] ?? null;
    nueva.lang = nueva.voice?.lang ?? "es-ES";
    // Al terminar, o si el navegador no la deja sonar: queda «Repítemelo».
    nueva.onend = nueva.onerror = () => {
      if (frase === nueva) {
        frase = null;
        poner("disponible", "");
      }
    };
    poner("respondiendo", "Leyendo la respuesta.");
    speechSynthesis.speak(nueva);
  };

  // iPhone y iPad solo dejan sonar la voz si la primera vez sale de un toque.
  let despierta = !puedeLeer;
  const despertarVoz = () => {
    if (!despierta) {
      despierta = true;
      const muda = new SpeechSynthesisUtterance(" ");
      muda.volume = 0;
      speechSynthesis.speak(muda);
    }
  };

  // ---- escuchar ----

  let turno = 0; // Cambia al empezar y al soltar: lo que llegue de un turno anterior ya no cuenta.
  let grabadora = null;
  let flujo = null;
  let reloj = 0;
  let peticion = null;
  let transcrito = null; // Lo que se ha entendido, tal como se puso en el recuadro.

  /** Suelta el micrófono, borra lo grabado y deja de esperar la respuesta. */
  const soltar = () => {
    turno += 1;
    clearInterval(reloj);
    peticion?.abort();
    peticion = null;
    const anterior = grabadora;
    grabadora = null;
    if (anterior && anterior.state !== "inactive") {
      anterior.stop();
    }
    flujo?.getTracks().forEach((pista) => pista.stop());
    flujo = null;
  };

  const dejarlo = (texto) => {
    soltar();
    poner("disponible", texto);
  };

  /** El dictado de «Registrar cambio» está usando el micrófono, o esperando su respuesta. */
  const dictando = () => document.querySelector('#dictado-boton[aria-pressed="true"], #dictado-boton[data-enviando]') !== null;

  const empezar = async () => {
    soltar();
    callar();
    ultimoDicho = "";
    respuesta.replaceChildren();
    falloEscrita.hidden = true;
    recuadro.value = "";
    transcrito = null;
    formulario.dispatchEvent(new Event("ayuda:cancelar"));
    panel.querySelector(".offcanvas-body").scrollTop = 0;
    if (dictando()) {
      poner("disponible", "Termina antes el dictado del cambio. Mientras, puedes escribir.");
      return;
    }
    const mio = turno;
    poner("abriendo", "Abriendo el micrófono… Espera a que ponga «Escuchando».");
    let abierto;
    try {
      abierto = await navigator.mediaDevices.getUserMedia({ audio: true });
    } catch (error) {
      if (mio === turno) {
        dejarlo(error?.name === "NotFoundError" ? "No se encuentra ningún micrófono. Escribe tu duda." : "No hay permiso para usar el micrófono. Da el permiso en el navegador o escribe tu duda.");
      }
      return;
    }
    if (mio !== turno) {
      abierto.getTracks().forEach((pista) => pista.stop()); // Se cerró el panel mientras se abría.
      return;
    }
    flujo = abierto;
    const trozos = [];
    try {
      const nueva = grabadora = new MediaRecorder(abierto, { mimeType: tipo, audioBitsPerSecond: 32000 });
      nueva.addEventListener("dataavailable", (e) => mio === turno && e.data.size > 0 && trozos.push(e.data));
      nueva.addEventListener("stop", () => {
        if (mio !== turno) {
          return;
        }
        if (actual === "consultando") {
          enviar(new Blob(trozos, { type: tipo.split(";")[0] }));
        } else {
          dejarlo("Se ha cortado el micrófono y se ha borrado lo grabado. No se ha enviado nada."); // Un auricular que se apaga, un permiso retirado.
        }
      });
      nueva.start();
    } catch {
      dejarlo("Este navegador no puede grabar. Escribe tu duda.");
      return;
    }
    const inicio = Date.now();
    const contar = () => {
      tiempo.textContent = `0:${String(Math.floor((Date.now() - inicio) / 1000)).padStart(2, "0")} de 0:${maxSegundos}`;
    };
    contar();
    poner("escuchando", "Escuchando… Pregunta cómo se hace algo.");
    reloj = setInterval(() => {
      contar();
      if (Date.now() - inicio >= maxSegundos * 1000) {
        dejarlo(`Han pasado ${maxSegundos} segundos y se ha borrado lo grabado. No se ha enviado nada. Prueba con una pregunta más corta.`);
      }
    }, 200);
  };

  const pitar = () => {
    try {
      const sonido = new AudioContext();
      const tono = sonido.createOscillator();
      const volumen = sonido.createGain();
      volumen.gain.value = 0.08;
      tono.frequency.value = 660;
      tono.connect(volumen).connect(sonido.destination);
      tono.onended = () => sonido.close();
      tono.start();
      tono.stop(sonido.currentTime + 0.12);
    } catch {
      // Sin sonido: lo dice la pantalla.
    }
  };

  const pararYEnviar = () => {
    clearInterval(reloj);
    despertarVoz();
    pitar();
    poner("consultando", "Consultando… Se está pasando a texto lo que has dicho.");
    grabadora.stop();
    flujo.getTracks().forEach((pista) => pista.stop());
  };

  // ---- enviar y contestar ----

  const motivoDe = async (recibida) => {
    if (recibida.type === "opaqueredirect") {
      return "No se ha podido consultar: tu sesión ha terminado. Vuelve a entrar.";
    }
    try {
      return (await recibida.json()).mensaje;
    } catch {
      return recibida.status === 429 ? "Has preguntado muchas veces seguidas. Espera un minuto o escribe tu duda." : null;
    }
  };

  const enviar = async (audio) => {
    const mio = turno;
    const esta = peticion = new AbortController();
    const limite = setTimeout(() => esta.abort(), 15000);
    let datos = null;
    let motivo = null;
    try {
      const recibida = await fetch(zona.dataset.url, {
        method: "POST", body: audio, credentials: "same-origin", redirect: "manual", signal: esta.signal,
        headers: { "Content-Type": audio.type, RequestVerificationToken: formulario.querySelector('input[name="__RequestVerificationToken"]').value },
      });
      if (recibida.ok) {
        datos = await recibida.json();
      } else {
        motivo = await motivoDe(recibida);
      }
    } catch {
      // Sin conexión, o ha tardado demasiado: queda el motivo general.
    }
    clearTimeout(limite);
    if (mio !== turno) {
      return;
    }
    soltar();
    if (!datos) {
      poner("disponible", motivo ?? "No se ha podido consultar. Vuelve a intentarlo o escribe tu duda.");
      return;
    }
    recuadro.value = transcrito = datos.entendido.slice(0, recuadro.maxLength);
    pintar(datos);
    ultimoDicho = datos.decir;
    if (sinLeer.checked || !puedeLeer) {
      poner("disponible", datos.decir);
    } else {
      decir(datos.decir);
    }
    document.getElementById("ayuda-voz-aviso").scrollIntoView({ block: "start" }); // En un móvil, la respuesta (y un aviso de urgencia) quedaría por debajo de lo que se ve.
  };

  const nuevo = (etiqueta, clase, texto) => {
    const elemento = document.createElement(etiqueta);
    elemento.className = clase;
    if (texto) {
      elemento.textContent = texto;
    }
    return elemento;
  };

  /** Lo mismo que Views/Ayuda/_Respuesta.cshtml. El html de los pasos lo escapa el servidor (GuiaTexto). */
  const pintar = (datos) => {
    const partes = datos.avisos.map((aviso) => nuevo("p", datos.fin === "con-dudas" ? "border rounded p-3 mt-3 mb-0" : "alert alert-warning mt-3 mb-0", aviso));
    if (datos.fichas.length > 0) {
      partes.push(nuevo("h2", "h5 mt-3", "¿Es alguna de estas?"));
    }
    for (const ficha of datos.fichas) {
      const detalle = nuevo("details", "border rounded p-3 mb-2");
      const antes = nuevo("ul", "");
      antes.append(...ficha.antes.map((html) => Object.assign(document.createElement("li"), { innerHTML: html })));
      const pasos = nuevo("ol", "");
      pasos.append(...ficha.pasos.map((paso) => {
        const li = Object.assign(document.createElement("li"), { innerHTML: paso.html });
        li.dataset.decir = paso.decir;
        return li;
      }));
      const enlace = Object.assign(nuevo("a", "", "Ver la ficha completa en la Guía"), { href: ficha.enlace, target: "_blank" });
      detalle.append(nuevo("summary", "fw-semibold", ficha.titulo), nuevo("h3", "h6 mt-3", "Qué necesitas antes"), antes, nuevo("h3", "h6", "Pasos"), pasos, enlace);
      partes.push(detalle);
    }
    const guia = Object.assign(nuevo("a", "", "abre la Guía"), { href: falloEscrita.querySelector("a").href, target: "_blank" });
    const final = nuevo("p", "mt-3 mb-0", datos.fichas.length > 0 ? "Si no es ninguna, prueba con otras palabras o " : "Si preguntabas cómo se hace algo en ResidApp, prueba con otras palabras o ");
    final.append(guia, ".");
    respuesta.replaceChildren(...partes, final);
    prepararPasos(true);
  };

  // ---- los pasos, de uno en uno ----

  /** Pone en cada ficha los botones para oír sus pasos. Si se ha preguntado hablando, abrir la ficha lee el primero; si se ha escrito, solo al pulsar «Escuchar». */
  const prepararPasos = (hablada) => {
    if (!puedeLeer) {
      return;
    }
    for (const detalle of respuesta.querySelectorAll("details")) {
      const pasos = [...detalle.querySelectorAll("ol > li")];
      if (pasos.length === 0) {
        continue;
      }
      let paso = -1;
      const siguiente = nuevo("button", "btn btn-outline-primary btn-lg d-block mb-3", "Escuchar los pasos");
      siguiente.type = "button";
      const leer = (cual) => {
        pasos[paso]?.removeAttribute("aria-current");
        paso = cual;
        pasos[paso].setAttribute("aria-current", "step");
        pasos[paso].scrollIntoView({ block: "nearest" });
        siguiente.textContent = paso + 1 < pasos.length ? "Siguiente paso" : "Volver al primer paso";
        decir(`Paso ${paso + 1}. ${pasos[paso].dataset.decir ?? pasos[paso].textContent}`);
      };
      siguiente.addEventListener("click", () => leer((paso + 1) % pasos.length));
      detalle.querySelector("ol").after(siguiente);
      detalle.addEventListener("toggle", () => {
        if (!detalle.open) {
          callar();
        } else if (hablada && !sinLeer.checked && paso < 0) {
          leer(0);
        }
      });
    }
  };
  respuesta.addEventListener("ayuda:escrita", () => prepararPasos(false));
  formulario.addEventListener("submit", () => {
    callar();
    ultimoDicho = "";
    poner("disponible", "");
  });

  // ---- los botones y las salidas ----

  boton.addEventListener("click", () => {
    if (actual === "disponible") {
      empezar();
    } else if (actual === "escuchando") {
      pararYEnviar();
    } else if (actual === "respondiendo") {
      callar();
    }
  });
  descartar.addEventListener("click", () => {
    dejarlo("Se ha borrado lo grabado. No se ha enviado nada.");
    boton.focus();
  });
  const yaEnviado = "Lo que has dicho ya se había enviado para pasarlo a texto. No se mostrará la respuesta.";
  escribir.addEventListener("click", () => {
    dejarlo(actual === "consultando" ? yaEnviado : "");
    recuadro.focus();
  });
  repetir.addEventListener("click", () => decir(ultimoDicho));

  zona.hidden = false;
  document.getElementById("ayuda-voz-preferencias").hidden = false;
  poner("disponible", "");

  panel.addEventListener("show.bs.offcanvas", () => {
    // En «Registrar cambio» ya hay un micrófono, el del dictado: allí se abre para escribir.
    const dictado = document.getElementById("dictado-boton") !== null;
    const hablando = !abrirParaEscribir.checked && !dictado;
    panel.toggleAttribute("data-hablando", hablando);
    if (hablando) {
      empezar();
    } else if (dictado) {
      estado.textContent = "Para apuntar un cambio hablando, usa «Dictar el cambio».";
    }
  });
  panel.addEventListener("shown.bs.offcanvas", () => panel.hasAttribute("data-hablando") && boton.focus());

  const salir = () => {
    const texto = { escuchando: "Se ha borrado lo grabado al salir de aquí. No se ha enviado nada.", consultando: yaEnviado }[actual] ?? "";
    soltar();
    callar();
    if (recuadro.value === transcrito) {
      recuadro.value = ""; // En una tableta compartida, lo dicho no se queda a la vista de quien la coja después. Lo tecleado no se toca.
    }
    transcrito = null;
    poner("disponible", texto);
  };
  panel.addEventListener("hide.bs.offcanvas", () => {
    salir();
    ultimoDicho = "";
    poner("disponible", "");
  });
  document.addEventListener("visibilitychange", () => {
    // El permiso del micrófono no oculta la página: esto es cambiar de aplicación o de pestaña, o bloquear el aparato.
    if (document.hidden) {
      salir();
    }
  });
  window.addEventListener("pagehide", salir);
  // Al quitar o apagar el auricular, la voz no debe pasar al altavoz.
  navigator.mediaDevices.addEventListener?.("devicechange", callar);
})();
