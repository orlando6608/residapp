using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>Reglas del aviso de baja y del cierre por baja (script 0139; Orlando, 2026-12-20).</summary>
public class DischargeNoticeTests
{
    [Fact]
    public void EntreEnfermeriaYMedicina_SeCierranTodosLosEstadosAbiertos_YOtrosPerfilesNinguno()
    {
        var both = DischargeNotice.ClosableStates(SystemProfile.Enfermeria).Concat(DischargeNotice.ClosableStates(SystemProfile.Medicina)).ToHashSet();

        Assert.Equal(Enum.GetValues<ClinicalEventStatus>().Where(s => s != ClinicalEventStatus.Cerrado).ToHashSet(), both);
        Assert.Contains(ClinicalEventStatus.Pendiente, DischargeNotice.ClosableStates(SystemProfile.Enfermeria));
        Assert.DoesNotContain(ClinicalEventStatus.EscaladoMedicina, DischargeNotice.ClosableStates(SystemProfile.Enfermeria));
        Assert.Contains(ClinicalEventStatus.EscaladoMedicina, DischargeNotice.ClosableStates(SystemProfile.Medicina));
        Assert.Empty(DischargeNotice.ClosableStates(SystemProfile.Administracion));
    }

    [Fact]
    public void ElAviso_CaducaALos30Dias_Justos()
    {
        var notifiedAt = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

        Assert.False(DischargeNotice.IsExpired(notifiedAt, notifiedAt.AddDays(30).AddSeconds(-1)));
        Assert.True(DischargeNotice.IsExpired(notifiedAt, notifiedAt.AddDays(30)));
        Assert.Equal(notifiedAt.AddDays(30), DischargeNotice.ExpiresAt(notifiedAt));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void ElMotivo_EsObligatorio(string? reason) =>
        Assert.Equal(DischargeNotice.ClosureInvalidCode, Assert.Throws<DomainValidationException>(() => DischargeNotice.NormalizeClosureReason(reason)).Message);

    [Fact]
    public void ElMotivo_SeRecorta_YNoPasaDe300()
    {
        Assert.Equal("Sin novedades.", DischargeNotice.NormalizeClosureReason("  Sin novedades.  "));
        Assert.Equal(300, DischargeNotice.NormalizeClosureReason(new string('x', 300)).Length);
        Assert.Throws<DomainValidationException>(() => DischargeNotice.NormalizeClosureReason(new string('x', 301)));
    }
}
