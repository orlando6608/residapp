// En el alta, el traslado y la reactivación, la lista de habitaciones y camas enseña solo las de la unidad elegida. Es mejora progresiva: sin
// JavaScript salen todas, agrupadas por unidad, y el servidor rechaza la que no sea de la unidad.
(() => {
  document.querySelectorAll("select[data-ubicaciones-de]").forEach((ubicacion) => {
    const unidad = document.getElementById(ubicacion.dataset.ubicacionesDe);
    const aviso = ubicacion.parentElement.querySelector("[data-aviso-ubicacion]");
    if (!unidad || !aviso) {
      return;
    }

    // Se quitan y se ponen los grupos enteros: Safari no oculta las opciones de una lista con «hidden».
    const grupos = [...ubicacion.querySelectorAll("optgroup[data-unidad]")];
    const mostrar = () => {
      const antes = ubicacion.value;
      // Sin unidad elegida salen todas, para no dar a entender que no hay camas.
      const visibles = grupos.filter((grupo) => !unidad.value || grupo.dataset.unidad === unidad.value);
      grupos.forEach((grupo) => grupo.remove());
      ubicacion.append(...visibles);
      ubicacion.value = antes;
      const quitada = ubicacion.selectedIndex === -1;
      if (quitada) {
        ubicacion.value = "";
      }

      aviso.textContent = [
        quitada ? "Se ha quitado la ubicación que habías elegido: no es de esta unidad." : "",
        visibles.length === 0 ? "Esta unidad no tiene habitaciones ni camas: puedes dejarlo así." : "",
      ].filter(Boolean).join(" ");
    };

    unidad.addEventListener("change", mostrar);
    // «pageshow» y no al ejecutar el script: al volver atrás, el navegador repone después la unidad y la ubicación.
    window.addEventListener("pageshow", mostrar);
  });
})();
