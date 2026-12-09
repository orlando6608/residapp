using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;
using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>ADR 0020, punto 21: el filtro «Servicio» de la lista de residentes solo se ofrece si hay personas de más de un servicio, empieza sin filtrar y solo reduce lo que el ámbito ya ve.</summary>
public class ResidentListServiceFilterTests
{
    private static ScopeResidentSummary Person(string name, CenterServiceType? service) =>
        new(ResidentId.From(Guid.NewGuid()), name, UnitId.From(Guid.NewGuid()), "Unidad", true, Service: service);

    [Fact]
    public void ConPersonasDeLosDosServicios_SeOfreceElFiltro_Empieza_En_Todos_Y_Reduce_Sin_Ampliar()
    {
        IReadOnlyList<ScopeResidentSummary> all =
            [Person("Ana", CenterServiceType.Residencia), Person("Blas", CenterServiceType.CentroDeDia), Person("Clara", CenterServiceType.CentroDeDia)];

        var everyone = ResidentListViewModel.From(all, new ResidentListFilter());
        Assert.True(everyone.ServiceFilterOffered);
        Assert.Equal([CenterServiceType.Residencia, CenterServiceType.CentroDeDia], everyone.Services);
        Assert.Equal(3, everyone.Residents.Count);
        Assert.True(new ResidentListFilter().IsEmpty);

        var day = ResidentListViewModel.From(all, new ResidentListFilter { Servicio = CenterServiceType.CentroDeDia });
        Assert.Equal(["Blas", "Clara"], day.Residents.Select(r => r.DisplayName));
        Assert.Equal(3, day.TotalCount);
        Assert.False(new ResidentListFilter { Servicio = CenterServiceType.CentroDeDia }.IsEmpty);

        // Combinado con el nombre, solo reduce.
        var named = ResidentListViewModel.From(all, new ResidentListFilter { Servicio = CenterServiceType.CentroDeDia, Q = "ana" });
        Assert.Empty(named.Residents);
    }

    [Fact]
    public void ConPersonasDeUnSoloServicio_NoSeOfreceElFiltro()
    {
        IReadOnlyList<ScopeResidentSummary> all = [Person("Ana", CenterServiceType.Residencia), Person("Blas", CenterServiceType.Residencia)];

        Assert.False(ResidentListViewModel.From(all, new ResidentListFilter()).ServiceFilterOffered);
        Assert.False(ResidentListViewModel.From([], new ResidentListFilter()).ServiceFilterOffered);
    }
}
