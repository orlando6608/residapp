using ResidApp.Domain.Modules;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.UnitTests;

/// <summary>La petición del centro para cambiar sus servicios o crear una unidad (ADR 0020, punto 3): canal de la lista y hora de recepción ni futura ni de hace más de un año.</summary>
public class CenterServiceRequestRulesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);

    // Un año son 366 días, para que quepa uno bisiesto.
    private static readonly DateTimeOffset OneYearAgo = Now.AddDays(-366);

    [Fact]
    public void La_fecha_de_recepcion_admite_justo_ahora_y_justo_hace_un_ano()
    {
        foreach (var received in new[] { Now, OneYearAgo })
        {
            Assert.Equal(received, CenterServiceRequestRules.Validate(ModuleRequestChannel.Correo, received, Now).ReceivedAt);
        }
    }

    [Fact]
    public void Un_instante_despues_de_ahora_o_antes_de_hace_un_ano_ya_no_vale()
    {
        foreach (var received in new[] { Now.AddTicks(1), OneYearAgo.AddTicks(-1) })
        {
            var error = Assert.Throws<DomainValidationException>(() => CenterServiceRequestRules.Validate(ModuleRequestChannel.Correo, received, Now));
            Assert.Equal(CenterServiceRequestRules.Invalid, error.Code);
        }
    }

    [Fact]
    public void Sin_canal_sin_fecha_o_con_un_canal_fuera_de_la_lista_no_vale()
    {
        Assert.Throws<DomainValidationException>(() => CenterServiceRequestRules.Validate(null, Now, Now));
        Assert.Throws<DomainValidationException>(() => CenterServiceRequestRules.Validate(ModuleRequestChannel.Correo, null, Now));
        Assert.Throws<DomainValidationException>(() => CenterServiceRequestRules.Validate((ModuleRequestChannel)99, Now, Now));
    }
}
