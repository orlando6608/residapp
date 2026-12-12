using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>Quién puede qué en el regreso a casa (ADR 0021, puntos 3, 5 y 6) y qué es un nombre válido (punto 4).</summary>
public class ReturnHomeRulesTests
{
    [Fact]
    public void Cada_perfil_lee_escribe_y_retira_solo_lo_suyo()
    {
        foreach (var profile in Enum.GetValues<SystemProfile>())
        {
            var reads = profile is SystemProfile.Administracion or SystemProfile.Enfermeria or SystemProfile.Auxiliar;
            Assert.Equal(reads, ReturnHomeRules.CanRead(profile));
            Assert.Equal(profile is SystemProfile.Administracion or SystemProfile.Enfermeria, ReturnHomeRules.CanWrite(profile));
            Assert.Equal(profile == SystemProfile.Administracion, ReturnHomeRules.CanRemove(profile));
            Assert.Equal(reads, ReturnHomeRules.CanSeeRestriction(profile, active: true));
            Assert.Equal(profile == SystemProfile.Administracion, ReturnHomeRules.CanSeeRestriction(profile, active: false));
        }
    }

    [Theory]
    [InlineData("..")]
    [InlineData("- -")]
    [InlineData("\u00b7\u00b7")]
    public void Solo_signos_no_es_un_nombre(string name) =>
        Assert.Throws<DomainValidationException>(() => ReturnHomeRules.ValidateName(name));

    [Fact]
    public void Una_tilde_pegada_como_caracter_aparte_se_guarda_como_la_letra_con_tilde() =>
        Assert.Equal("Jos\u00e9", ReturnHomeRules.ValidateName("Jose\u0301"));
}
