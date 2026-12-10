using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>El «Panel de servicio» de Plataforma: cifras calculadas al abrirlo. Lo que hay que atender sigue en «Centros».</summary>
public sealed partial class PlataformaController
{
    public async Task<IActionResult> Panel(string? periodo, [FromServices] PlatformDashboardApplicationService dashboard, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Panel), new { periodo }) });
        }

        // Cada bloque se lee por separado: si uno falla, la pantalla lo dice en su sitio y enseña los demás.
        var query = Query(activeScope);
        var now = clock.GetUtcNow();
        var period = DashboardPeriod.At(PlatformPanelDisplay.Range(periodo), now, CenterTime.Madrid);
        var centers = await dashboard.ReadCentersAsync(query, ct);
        if (centers.Error is { Code: ApplicationFailureCode.AccessDenied } denied)
        {
            ModelState.AddModelError(string.Empty, denied.Message);
            return View(new PlatformPanelViewModel(CenterTime.Now, now, null, null, null, period, null));
        }

        var accounts = await dashboard.ReadAccountsAsync(query, ct);
        var invitations = await dashboard.ReadInvitationsAsync(query, ct);
        var access = await dashboard.ReadAccessCountsAsync(query, period.From, period.Today, ct);
        return View(new PlatformPanelViewModel(CenterTime.Now, now, centers.Value, accounts.Value, invitations.Value, period, access.Value));
    }
}
