// Passkeys (ADR 0007, incremento I4): entrar con una passkey y registrar una nueva. El servidor da las opciones de WebAuthn, el dispositivo
// pide la huella, la cara o el PIN, y el servidor valida la credencial que vuelve. Aquí no se decide nada de seguridad.
(() => {
  const soportado = () => !!(window.PublicKeyCredential && PublicKeyCredential.parseCreationOptionsFromJSON
    && PublicKeyCredential.parseRequestOptionsFromJSON && navigator.credentials);

  const token = () => document.querySelector('input[name="__RequestVerificationToken"]')?.value ?? "";

  const enviar = (url, cuerpo) => {
    const opciones = { method: "POST", credentials: "same-origin", headers: { RequestVerificationToken: token() } };
    if (cuerpo instanceof FormData) {
      opciones.body = cuerpo;
    } else if (cuerpo) {
      opciones.headers["Content-Type"] = "application/json";
      opciones.body = JSON.stringify(cuerpo);
    }
    return fetch(url, opciones);
  };

  const mostrarError = (caja, texto) => {
    caja.textContent = texto;
    caja.hidden = false;
  };

  // Lo que dice el navegador cuando la persona cancela o el dispositivo no tiene nada que ofrecer.
  const textoDeError = (error, porDefecto) =>
    error && error.name === "NotAllowedError" ? "Se ha cancelado o ha pasado demasiado tiempo. Vuelve a intentarlo." : porDefecto;

  const botonEntrar = document.getElementById("entrar-passkey");
  if (botonEntrar) {
    const caja = document.getElementById("passkey-entrada-error");
    if (!soportado()) {
      botonEntrar.hidden = true;
      document.getElementById("entrar-passkey-ayuda").hidden = true;
    }

    botonEntrar.addEventListener("click", async () => {
      if (botonEntrar.hasAttribute("data-enviando")) {
        return;
      }
      caja.hidden = true;
      let entra = false;
      window.indicarEspera(botonEntrar, "Un momento…");
      try {
        const opciones = await enviar(botonEntrar.dataset.urlOpciones);
        if (!opciones.ok) {
          throw new Error("opciones");
        }
        const publicKey = PublicKeyCredential.parseRequestOptionsFromJSON(await opciones.json());
        window.indicarEspera(botonEntrar, "Confírmalo en tu dispositivo…");
        const credencial = await navigator.credentials.get({ publicKey });
        window.indicarEspera(botonEntrar, "Entrando…");
        const respuesta = await enviar(botonEntrar.dataset.urlEntrar, {
          credentialJson: JSON.stringify(credencial.toJSON()),
          returnUrl: botonEntrar.dataset.returnUrl || null,
        });
        const datos = await respuesta.json();
        if (!respuesta.ok) {
          mostrarError(caja, datos.error || "No se ha podido entrar con esa passkey.");
          return;
        }
        entra = true; // la espera sigue hasta que se abre la pantalla siguiente
        window.location.assign(datos.redirect);
      } catch (error) {
        mostrarError(caja, textoDeError(error, "No se ha podido entrar con una passkey. Entra con tu usuario y contraseña."));
      } finally {
        if (!entra) {
          window.quitarEspera(botonEntrar);
        }
      }
    });
  }

  const formularioAlta = document.getElementById("passkey-alta");
  if (formularioAlta) {
    const caja = document.getElementById("passkey-alta-error");
    if (!soportado()) {
      mostrarError(caja, "Este navegador no admite passkeys. Prueba con uno más reciente.");
      formularioAlta.hidden = true;
    }

    formularioAlta.addEventListener("submit", async (evento) => {
      evento.preventDefault();
      const boton = formularioAlta.querySelector('button[type="submit"]');
      if (boton.hasAttribute("data-enviando")) {
        return;
      }
      caja.hidden = true;
      let guardada = false;
      window.indicarEspera(boton, "Un momento…");
      try {
        const opciones = await enviar(formularioAlta.action, new FormData(formularioAlta));
        if (!opciones.ok) {
          const datos = await opciones.json().catch(() => ({}));
          mostrarError(caja, datos.error || "No se ha podido empezar el registro.");
          return;
        }
        const publicKey = PublicKeyCredential.parseCreationOptionsFromJSON(await opciones.json());
        window.indicarEspera(boton, "Confírmalo en tu dispositivo…");
        const credencial = await navigator.credentials.create({ publicKey });
        window.indicarEspera(boton, "Guardando la passkey…");
        const respuesta = await enviar(formularioAlta.dataset.urlAlta, {
          credentialJson: JSON.stringify(credencial.toJSON()),
          nombre: formularioAlta.elements.nombre.value,
        });
        if (!respuesta.ok) {
          const datos = await respuesta.json().catch(() => ({}));
          mostrarError(caja, datos.error || "No se ha podido registrar la passkey.");
          return;
        }
        guardada = true;
        window.location.reload();
      } catch (error) {
        mostrarError(caja, textoDeError(error, "No se ha podido crear la passkey en este dispositivo."));
      } finally {
        if (!guardada) {
          window.quitarEspera(boton);
        }
      }
    });
  }
})();
