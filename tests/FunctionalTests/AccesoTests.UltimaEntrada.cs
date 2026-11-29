using Microsoft.AspNetCore.TestHost;
using ResidApp.Application.Ports;

namespace ResidApp.FunctionalTests;

/// <summary>La fecha de la última entrada que ve la familia: si no se puede leer, el portal lo dice en lugar de quitar la línea.</summary>
public partial class AccesoTests
{
    [Fact]
    public async Task ElPortal_SiNoPuedeLeerLaUltimaEntrada_LoDice()
    {
        var mailbox = new Mailbox();
        var app = WithFamilyCode(mailbox).WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
            ResidentsFlowTests.FailMethod<IAccessEventLog>(services, nameof(IAccessEventLog.FindOtherEntryAsync))));
        var family = await ResidentWithFamilyAsync(app);
        var subject = $"familia-{Guid.NewGuid():N}"[..20];
        await SaveEmailAsync(family, $"{subject}@example.test");
        await GrantAccessAsync(family, subject);
        await AuthorizeAsync(family);
        var sheet = await TextAsync(await IssueAsync(family.Admin, subject, family.Authorization));
        var relative = Client(app);
        await ChoosePasswordAsync(relative, InvitationUrl(sheet));
        Assert.True(OpensSession(await TypeCodeAsync(relative, mailbox.LastCode)));

        var portal = await PortalAsync(relative, family.LinkId);

        Assert.Contains("No se ha podido comprobar cuándo fue la última entrada en tu cuenta. Vuelve a intentarlo.", portal);
        Assert.DoesNotContain("No consta otra entrada.", portal);
    }
}
