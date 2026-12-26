// Pestaña «Semana» de la línea temporal (_LineaTemporalSemana.cshtml). El servidor ya trae en la página todas las semanas con registros del tramo; aquí solo se enseña
// una cada vez y se lleva al día elegido. Dentro del tramo no se pide nada al servidor: volver a leer contaría como otro acceso en la auditoría.
(() => {
  // Los enlaces a otro tramo tardan lo que tarde la página. Los de Dirección son formularios: su espera la pone site.js.
  document.addEventListener("click", (evento) => {
    const enlace = evento.target.closest("a[data-cargar]");
    if (!enlace || evento.ctrlKey || evento.metaKey || evento.shiftKey || evento.altKey) {
      return;
    }
    if (enlace.hasAttribute("data-enviando")) {
      evento.preventDefault();
      return;
    }
    window.indicarEspera(enlace, "Cargando…");
  });

  const vista = document.getElementById("vista-semana");
  if (!vista) {
    return;
  }

  const semanas = [...vista.querySelectorAll("[data-semana]")]; // de la más reciente a la más antigua
  const titulo = document.getElementById("semana-titulo");
  const pestana = document.getElementById("pestana-semana");
  let actual = 0;

  const mostrar = (indice) => {
    actual = indice;
    semanas.forEach((semana, i) => {
      semana.hidden = i !== indice;
    });
    titulo.textContent = semanas[indice].dataset.titulo;
    vista.querySelectorAll("[data-pasar]").forEach((boton) => {
      const hay = !!semanas[indice + Number(boton.dataset.pasar)];
      const tramo = vista.querySelector(`[data-tramo="${boton.dataset.pasar}"]`);
      boton.disabled = !hay;
      boton.hidden = !hay && !!tramo;
      if (tramo) {
        tramo.hidden = hay;
      }
    });
  };

  // La semana que se mira queda en la dirección para que «Atrás», desde «Ver evento», vuelva a ella y no a la lista. Se sustituye la entrada del historial, no se añade
  // otra. En la lectura de Dirección no se toca: no tiene enlaces a eventos y su página es la respuesta a un formulario.
  const recordar = (marca) => {
    if (vista.dataset.recordar === "si") {
      history.replaceState(history.state, "", location.pathname + location.search + marca);
    }
  };
  const recordarSemana = () => recordar(`#semana-${semanas[actual].dataset.semana}`);

  vista.addEventListener("click", (evento) => {
    const boton = evento.target.closest("button");
    if (boton?.dataset.pasar) {
      mostrar(actual + Number(boton.dataset.pasar));
      recordarSemana();
      if (boton.disabled) {
        titulo.focus(); // un botón que se desactiva pierde el foco
      }
    } else if (boton?.dataset.ir) {
      const dia = document.getElementById(boton.dataset.ir);
      dia.scrollIntoView();
      dia.focus({ preventScroll: true });
    }
  });

  pestana.addEventListener("shown.bs.tab", recordarSemana);
  document.getElementById("pestana-lista").addEventListener("shown.bs.tab", () => recordar(""));

  const guardada = semanas.findIndex((semana) => location.hash === `#semana-${semana.dataset.semana}`);
  if (guardada >= 0) {
    mostrar(guardada);
    bootstrap.Tab.getOrCreateInstance(pestana).show();
  }
})();
