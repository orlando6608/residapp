// Aviso informativo del traslado entre servicios (docs/decisiones-arquitectura/0020-tipo-de-servicio-de-la-unidad.md, punto 9).
// El servidor ya deja visible el aviso de la unidad elegida al abrir la página; aquí solo se cambia al elegir otra. No bloquea nada.
(() => {
  const unidad = document.getElementById("Form_UnidadDestinoId");
  const avisos = document.getElementById("aviso-servicio");
  if (!unidad || !avisos) {
    return;
  }

  const servicios = new Map(
    (avisos.dataset.unidadesServicio || "").split(";").filter(Boolean).map((par) => par.split(":")),
  );
  const mostrar = () => {
    const destino = servicios.get(unidad.value);
    avisos.querySelectorAll("[data-aviso-destino]").forEach((aviso) => {
      aviso.hidden = aviso.dataset.avisoDestino !== destino;
    });
  };

  unidad.addEventListener("change", mostrar);
  mostrar();
})();
