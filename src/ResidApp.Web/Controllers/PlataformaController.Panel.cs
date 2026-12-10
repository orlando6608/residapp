using Microsoft.AspNetCore.Mvc;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Shared;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>El «Panel de servicio» de Plataforma: cifras calculadas al abrirlo. Lo que hay que atender sigue en «Centros».</summary>
public sealed partial class PlataformaController
{
    public async Task<IActionResult> Panel([FromServices] PlatformDashboardApplicationService dashboard, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Panel)) });
        }

        // Cada bloque se lee por separado: si uno falla, la pantalla lo dice en su sitio y enseña los demás.
        var query = Query(activeScope);
        var centers = await dashboard.ReadCentersAsync(query, ct);
        if (centers.Error is { Code: ApplicationFailureCode.AccessDenied } denied)
        {
            ModelState.AddModelError(string.Empty, denied.Message);
            return View(new PlatformPanelViewModel(CenterTime.Now, clock.GetUtcNow(), null, null, null));
        }

        var accounts = await dashboard.ReadAccountsAsync(query, ct);
        var invitations = await dashboard.ReadInvitationsAsync(query, ct);
        return View(new PlatformPanelViewModel(CenterTime.Now, clock.GetUtcNow(), centers.Value, accounts.Value, invitations.Value));
    }
}
