using System.Net;
using System.Reflection;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.FunctionalTests;

/// <summary>«Mi cuenta», la hoja de otro centro: un fallo al leerla o al pedir el acceso no se cuenta como un código que no vale.</summary>
public partial class AccesoTests
{
    private const string SheetCode = "cualquier-codigo";

    /// <summary>Personal con el segundo factor, que entra en una aplicación cuyo repositorio de vinculaciones es el indicado.</summary>
    private async Task<HttpClient> SignedInWithBrokenLinksAsync<TProxy>() where TProxy : DispatchProxy
    {
        var (subject, accountId, _) = await SeedWithTwoFactorAsync();
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            services.AddScoped(_ => DispatchProxy.Create<IAccountLinkRepository, TProxy>())));
        var person = Client(app);
        await EnterAsync(person, subject, Password);
        Assert.True(OpensSession(await PostAsync(person, "/Acceso/SegundoFactor", new() { ["codigo"] = Totp.Code(await KeyAsync(accountId)) }, "/Acceso/SegundoFactor")));
        return person;
    }

    [Fact]
    public async Task Vinculacion_SiNoSePuedeLeer_NoDiceQueElCodigoNoValeNiLoCuentaComoFallo()
    {
        const string notChecked = "No se ha podido comprobar el código. Vuelve a intentarlo.";
        var person = await SignedInWithBrokenLinksAsync<ClinicoFalloDeLecturaPagesTests.FailingPort>();

        var byAddress = await TextAsync(await person.GetAsync($"/Cuenta/Vincular/{SheetCode}"));
        var accepted = await TextAsync(await PostAsync(person, "/Cuenta/AceptarVinculacion", new() { ["token"] = SheetCode }, "/Cuenta"));

        Assert.All(new[] { byAddress, accepted }, page =>
        {
            Assert.Contains(notChecked, page);
            Assert.DoesNotContain("Ese código no vale", page);
        });
        // El límite por IP salta a los 20 fallos: estos intentos no lo son.
        for (var i = 0; i < 25; i++)
        {
            Assert.Equal(HttpStatusCode.OK, (await person.GetAsync($"/Cuenta/Vincular/{SheetCode}")).StatusCode);
        }
    }

    [Fact]
    public async Task Vinculacion_SiFallaAlPedirElAcceso_NoDiceQueElCodigoNoVale()
    {
        var person = await SignedInWithBrokenLinksAsync<OnlyReadsTheSheet>();

        var accepted = await TextAsync(await PostAsync(person, "/Cuenta/AceptarVinculacion", new() { ["token"] = SheetCode }, "/Cuenta"));

        Assert.Contains("No se ha podido pedir el acceso. Vuelve a intentarlo.", accepted);
        Assert.DoesNotContain("Ese código no vale", accepted);
    }

    /// <summary>La hoja se lee; todo lo demás falla. Es público porque DispatchProxy hereda de él.</summary>
    public class OnlyReadsTheSheet : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) => targetMethod!.Name == nameof(IAccountLinkRepository.FindLiveAsync)
            ? Task.FromResult<LiveAccountLink?>(new LiveAccountLink(
                Guid.NewGuid(), "Centro inventado", SystemProfile.Enfermeria, ["Unidad inventada"], DateTime.UtcNow.AddDays(1)))
            : throw new InvalidOperationException("Fallo de prueba.");
    }
}
