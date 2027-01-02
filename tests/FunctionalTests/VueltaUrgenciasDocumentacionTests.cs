using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Pregunta;

namespace ResidApp.FunctionalTests;

/// <summary>
/// La vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149; CJ, 2026-12-30). El Manual y las fichas de Enfermería y Medicina citan los botones, los avisos y los
/// motivos tal como salen en la pantalla; si uno cambia y el otro no, la documentación contradice a la app.
/// </summary>
public class VueltaUrgenciasDocumentacionTests
{
    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", .. parts]));

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    public void ElManualYLasFichas_CitanLosTextosComoSalenEnLaPantalla(params string[] parts)
    {
        var text = Read(parts);
        var screens = string.Concat(Directory.EnumerateFiles(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Views", "VueltaUrgencias"), "*.cshtml").Select(File.ReadAllText))
            + Read("Views", "Shared", "_VueltaUrgencias.cshtml") + Read("Views", "Shared", "_AvisosVuelta.cshtml") + Read("Models", "EmergencyReturnModels.cs")
            + Read("Views", "Medicina", "Conducta.cshtml") + Read("Models", "MedicinaModels.cs")
            + File.ReadAllText(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Domain", "Enfermeria", "EmergencyReturn.cs"));

        foreach (var shown in new[]
                 {
                     "Registrar la vuelta de Urgencias", "Ha vuelto de Urgencias", "Informe incompleto o ilegible", "Sin nuevas indicaciones", "Qué hay que hacer y cuándo",
                     "Cambios de tratamiento", "Controles y citas", "Qué vigilar en el próximo turno", "Corregir la vuelta", "No se ha podido conseguir",
                     "Todavía no había vuelto", "Residente equivocado", "Era de otro residente", "Registrar una llamada a la familia",
                     "¿Otra urgencia? Registrar un evento nuevo", "Pendientes de la vuelta de Urgencias",
                     "Realizada en el hospital", "Marca anulada: no consta que se hiciera", "Hay otro episodio enlazado que tu perfil no puede ver.",
                     "Anular también las valoraciones de la vuelta, los pendientes y las marcas «Realizada en el hospital»",
                     "No se ha podido comprobar si hay vueltas de Urgencias sin revisar o con algo pendiente. Vuelve a intentarlo.",
                 })
        {
            Assert.Contains(shown, screens);
            Assert.Contains(shown, text);
        }
    }

    /// <summary>Lo que solo hace Enfermería: su ficha de indicaciones y el Manual citan los botones y los campos de la marca del hospital.</summary>
    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "enfermeria.json")]
    public void ElManualYLaFichaDeEnfermeria_CitanLaMarcaDelHospitalComoSaleEnLaPantalla(params string[] parts)
    {
        var text = Read(parts);
        var screens = Read("Views", "Enfermeria", "Indicaciones.cshtml") + Read("Views", "Shared", "_ParteMedicaResumen.cshtml") + Read("Models", "EmergencyReturnModels.cs");

        foreach (var shown in new[] { "Se hizo en el hospital", "Anular esta marca", "Cómo consta", "Qué día se hizo (si se sabe)", "Falta el resultado" })
        {
            Assert.Contains(shown, screens);
            Assert.Contains(shown, text);
        }
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("wwwroot", "flujo-de-trabajo.html")]
    public void ElManualYElFlujo_DicenQueSeSigueEnElMismoEpisodio_YQueUnPendienteFrenaElCierre(params string[] parts)
    {
        var text = Read(parts);

        Assert.Matches("se sigue en el mismo (evento|episodio)", text);
        Assert.Matches("Con un pendiente sin resolver, el (evento|episodio) no se (puede cerrar|cierra)", text);
    }

    /// <summary>La ayuda de uso de Enfermería encuentra la ficha con las palabras que usaría quien recibe al residente.</summary>
    [Theory]
    [InlineData("ha vuelto de urgencias, dónde lo apunto")]
    [InlineData("acaba de llegar del hospital sin el informe, cómo lo registro")]
    public void LaAyudaDeEnfermeria_EncuentraLaFicha(string pregunta)
    {
        var guia = GuiaCatalogo.Cargar(Path.Combine(GuiaDerivaTests.Raiz(), "src", "ResidApp.Web", "Guia"));

        Assert.Contains(new BuscadorAyuda(guia).Buscar(SystemProfile.Enfermeria, pregunta).Fichas, f => f.Ficha.Codigo == "ENF-35");
    }
}
