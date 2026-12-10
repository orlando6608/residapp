using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.FunctionalTests;

/// <summary>
/// ADR 0020, punto 23: recorren todos los tipos de servicio para que un tipo nuevo (por ejemplo el SAD) haga fallar la prueba en cada sitio que todavía no lo contempla.
/// Solo la Residencia tiene habitaciones y plazas.
/// </summary>
public class TiposDeServicioRecorridoTests
{
    public static TheoryData<CenterServiceType> AllTypes => [.. Enum.GetValues<CenterServiceType>()];

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void SoloResidencia_DejaPasarUnicamenteAUnCentroDeResidencia(CenterServiceType type)
    {
        using var _ = CurrentCenterService.Use([type]);
        var context = new ActionExecutingContext(
            new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()), [], new Dictionary<string, object?>(), new object());

        new SoloResidenciaAttribute("Estructura").OnActionExecuting(context);

        Assert.Equal(type == CenterServiceType.Residencia, context.Result is null);
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void ElRotuloDeUbicacion_SoloEchaEnFaltaLaHabitacionEnUnaUnidadDeResidencia(CenterServiceType type)
    {
        using (CurrentCenterService.Use([type]))
        {
            Assert.Equal(type == CenterServiceType.Residencia, ResidentLocationLabel.Format("Unidad", null, null, service: null).Contains(ResidentLocationLabel.WithoutRoom));
        }

        using (CurrentCenterService.Use(Enum.GetValues<CenterServiceType>()))
        {
            Assert.Equal(type == CenterServiceType.Residencia, ResidentLocationLabel.Format("Unidad", null, null, type).Contains(ResidentLocationLabel.WithoutRoom));
        }
    }

    [Theory]
    [MemberData(nameof(AllTypes))]
    public void ElAvisoDelTraslado_TieneTextoParaCadaCambioDeServicio_YNingunoSiNoCambia(CenterServiceType from)
    {
        foreach (var to in Enum.GetValues<CenterServiceType>())
        {
            var notice = TransferTexts.ServiceChangeNotice(from, to);

            Assert.Equal(from == to, notice is null);
        }
    }
}
