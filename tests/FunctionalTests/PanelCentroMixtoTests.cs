using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>ADR 0020, punto 22: la ocupación del Panel solo habla de unidades de residencia; un ámbito de un centro con los dos servicios que solo tiene unidades de Centro de Día no la enseña.</summary>
public class PanelCentroMixtoTests
{
    private static DashboardUnit Unit(bool residence) => new(Guid.NewGuid(), "Unidad", null, 1, residence ? 4 : 0, 1, 1, 1, true, residence);

    private static AdministrationPanelViewModel Model(params DashboardUnit[] units) => new(
        DashboardPeriod.At(DashboardRange.TreintaDias, DateTimeOffset.UtcNow, TimeZoneInfo.Utc), DateTime.UtcNow, new DashboardOccupancy(units), null, null, null, null, null);

    [Fact]
    public void Con_dos_servicios_un_ambito_solo_de_unidades_de_dia_no_enseña_la_ocupacion_y_los_demas_si()
    {
        using var _ = CurrentCenterService.Use([CenterServiceType.Residencia, CenterServiceType.CentroDeDia]);

        Assert.False(Model(Unit(false)).ShowOccupancy);
        Assert.True(Model(Unit(true)).ShowOccupancy);
        Assert.True(Model(Unit(true), Unit(false)).ShowOccupancy);
        // Sin poder leer la ocupación no se esconde el bloque: dice que no se ha podido leer.
        Assert.True((Model() with { Occupancy = null }).ShowOccupancy);
    }

    [Fact]
    public void Con_un_solo_servicio_no_cambia_lo_de_siempre()
    {
        using (CurrentCenterService.Use(CenterServiceType.Residencia))
        {
            Assert.True(Model(Unit(true)).ShowOccupancy);
        }

        Assert.False((Model(Unit(false)) with { DayCenter = true }).ShowOccupancy);
    }
}
