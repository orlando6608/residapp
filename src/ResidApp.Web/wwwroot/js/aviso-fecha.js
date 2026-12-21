// Avisos al elegir una fecha en la asistencia del Centro de Día (docs/decisiones-arquitectura/0019-asistencia-centro-de-dia.md).
// Enseña el aviso de fecha pasada o futura según el día del centro (data-hoy, lo da el servidor). Solo informa: no bloquea nada.
(() => {
  document.querySelectorAll("[data-avisos-fecha]").forEach((avisos) => {
    const campo = document.getElementById(avisos.dataset.avisosFecha);
    if (!campo) {
      return;
    }

    const mostrar = () => {
      const hoy = avisos.dataset.hoy;
      const cuando = campo.value === "" || campo.value === hoy ? "" : campo.value < hoy ? "pasada" : "futura";
      avisos.querySelectorAll("[data-aviso-fecha]").forEach((aviso) => {
        aviso.hidden = aviso.dataset.avisoFecha !== cuando;
      });
    };

    campo.addEventListener("change", mostrar);
    mostrar();
  });
})();
