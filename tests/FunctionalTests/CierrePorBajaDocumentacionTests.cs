namespace ResidApp.FunctionalTests;

/// <summary>
/// Aviso de baja y cierre «por baja» (script 0139; Orlando, 2026-12-20): el Manual, el Flujo de trabajo y la Guía de Administración decían «ResidApp no avisa a
/// Enfermería ni a Medicina de que hay una baja esperando: díselo tú». Ahora la pantalla «Dar de baja» avisa, y Enfermería y Medicina cierran por baja: si un
/// documento vuelve a la frase antigua o deja de contar el aviso, contradice a la app.
/// </summary>
public class CierrePorBajaDocumentacionTests
{
    private static string Raiz()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "src", "ResidApp.Web", "Guia")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("No se encuentra la raíz del repositorio.");
    }

    private static string Read(params string[] parts) => File.ReadAllText(Path.Combine([Raiz(), "src", "ResidApp.Web", .. parts]));

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("wwwroot", "flujo-de-trabajo.html")]
    [InlineData("Guia", "administracion.json")]
    public void ElManualElFlujoYLaGuiaDeAdministracion_CuentanElAvisoDeBaja_YNoDicenQueNoSeAvisa(params string[] parts)
    {
        var text = Read(parts);

        Assert.Contains("Avisar a Enfermería y Medicina", text);
        Assert.Contains("Cerrar por baja", text);
        Assert.DoesNotContain("ResidApp no avisa a Enfermería ni a Medicina", text);
        Assert.DoesNotContain("ResidApp no les avisa de que hay una baja esperando", text);
    }

    [Theory]
    [InlineData("Views", "Home", "Manual.cshtml")]
    [InlineData("Guia", "enfermeria.json")]
    [InlineData("Guia", "medicina.json")]
    public void ElManualYLasGuiasClinicas_ExplicanLaBajaQueEspera_YQueElCierreNoSeDeshace(params string[] parts)
    {
        var text = Read(parts);

        Assert.Contains("Bajas que esperan a que cierres episodios", text);
        Assert.Contains("Baja que espera", text);
        Assert.Contains("Motivo del cierre por baja", text);
        Assert.Contains("no se puede deshacer", text);
    }

    /// <summary>El Manual cita la frase del detalle por cada motivo por el que lo que quedó sin cumplir deja de salir en Indicaciones (MedicalIndicationDisplay.OutOfListsReason).</summary>
    [Theory]
    [InlineData("El residente ha fallecido")]
    [InlineData("El evento se cerró por baja")]
    [InlineData("El evento se cerró tras derivar a Urgencias")]
    [InlineData("El evento se cerró al suspender la atención del residente por un ingreso hospitalario")]
    public void ElManual_CitaLaFraseDeCadaMotivo_PorElQueUnaIndicacionDejaDeSalir(string reason) =>
        Assert.Contains($"{reason}: lo que quedó sin cumplir ya no sale en Indicaciones.", Read("Views", "Home", "Manual.cshtml"));
}
