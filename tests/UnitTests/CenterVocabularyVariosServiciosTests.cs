using ResidApp.Application.Ports;
using ResidApp.Domain.Platform;

namespace ResidApp.UnitTests;

/// <summary>Las palabras y el rótulo de ubicación en un centro con varios servicios (ADR 0020, puntos 20 y 22).</summary>
public class CenterVocabularyVariosServiciosTests
{
    private static readonly CenterServiceType[] Both = [CenterServiceType.CentroDeDia, CenterServiceType.Residencia];

    [Fact]
    public void LoQueHablaDelCentroEntero_DiceElCentro()
    {
        using var _ = CurrentCenterService.Use(Both);

        Assert.Equal("el centro", CenterVocabulary.TheService);
        Assert.Equal("El centro", CenterVocabulary.TheServiceStart);
        Assert.Equal("fuera del centro", CenterVocabulary.OutsideTheService);
    }

    [Fact]
    public void LoQueHablaDeUnaPersona_SigueElServicioDeSuUnidad_YSinUnidadDiceElCentro()
    {
        using var _ = CurrentCenterService.Use(Both);

        Assert.Equal("Unidad (y habitación o plaza)", CenterVocabulary.UnitAndPlaceHeadingOf(CenterServiceType.Residencia));
        Assert.Equal("Unidad", CenterVocabulary.UnitAndPlaceHeadingOf(CenterServiceType.CentroDeDia));
        Assert.Equal("Unidad", CenterVocabulary.UnitAndPlaceHeadingOf(null));
        Assert.Contains("habitación o plaza", CenterVocabulary.TransferChangesOf(CenterServiceType.Residencia));
        Assert.DoesNotContain("habitación", CenterVocabulary.TransferChangesOf(CenterServiceType.CentroDeDia));
        Assert.DoesNotContain("habitación", CenterVocabulary.TransferChangesOf(null));
    }

    [Fact]
    public void ElRotuloDeUbicacion_AvisaDeQueFaltaLaHabitacionSoloEnUnaUnidadDeResidencia()
    {
        using var _ = CurrentCenterService.Use(Both);

        Assert.Equal("Unidad 1 · Sin habitación asignada", ResidentLocationLabel.Format("Unidad 1", null, null, CenterServiceType.Residencia));
        Assert.Equal("Unidad 2", ResidentLocationLabel.Format("Unidad 2", null, null, CenterServiceType.CentroDeDia));
        Assert.Equal("Unidad 3", ResidentLocationLabel.Format("Unidad 3", null, null, (CenterServiceType?)null));
    }

    [Fact]
    public void FueraDelCentro_ParaUnaPersona_SigueElServicioDeSuUnidad_YSinUnidadMandaElCentro()
    {
        using var _ = CurrentCenterService.Use(Both);

        Assert.Equal("fuera de la residencia", CenterVocabulary.OutsideTheServiceOf(CenterServiceType.Residencia));
        Assert.Equal("fuera del centro de día", CenterVocabulary.OutsideTheServiceOf(CenterServiceType.CentroDeDia));
        Assert.Equal("fuera del centro", CenterVocabulary.OutsideTheServiceOf(null));
        Assert.Equal("fuera del centro", CenterVocabulary.OutsideTheService);
    }

    [Fact]
    public void ConUnSoloServicio_ElServicioDeLaUnidadNoCambiaLoDeSiempre()
    {
        using (CurrentCenterService.Use(CenterServiceType.Residencia))
        {
            Assert.True(CenterVocabulary.HasRooms(null));
        }

        using (CurrentCenterService.Use(CenterServiceType.CentroDeDia))
        {
            Assert.False(CenterVocabulary.HasRooms(null));
        }
    }

    [Fact]
    public void CadaTipoDeServicio_TieneUnaRespuestaParaCadaPregunta()
    {
        // Un tipo nuevo (ADR 0020, punto 23) tiene que hacer fallar esta prueba hasta que cada decisión lo contemple.
        foreach (var type in Enum.GetValues<CenterServiceType>())
        {
            using var scope = CurrentCenterService.Use([type]);
            Assert.NotNull(CenterVocabulary.UnitAndPlaceHeadingOf(type));
            _ = CenterVocabulary.HasRooms(type);
            _ = CenterVocabulary.UnitAndPlaceHeadingOf(type);
            _ = CenterVocabulary.TransferChangesOf(type);
            _ = CenterVocabulary.TheService;
        }
    }
}
