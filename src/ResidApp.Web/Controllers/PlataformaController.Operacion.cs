using System.Globalization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using ResidApp.Application.Errors;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Modules;
using ResidApp.Infrastructure.Correo;
using ResidApp.Web.Correo;
using ResidApp.Web.Models;
using ResidApp.Web.Security;

namespace ResidApp.Web.Controllers;

/// <summary>
/// «Operación técnica» de Plataforma, fase 1 (especificación de dashboards; decidido por Orlando el 2026-12-22): si las tareas en segundo plano corren, la salud de la base, el correo
/// y el dictado (estos dos, solo por configuración), la versión, el enlace al panel de Azure y las reglas R1 a R6. La app no lee Azure Monitor ni lleva ninguna credencial de Azure.
/// </summary>
public sealed partial class PlataformaController
{
    public async Task<IActionResult> Operacion(
        [FromServices] PlatformOperationsApplicationService operations, [FromServices] IEnumerable<IHostedService> hosted, [FromServices] ServiceStart start,
        [FromServices] IOptions<CorreoOptions> mail, [FromServices] ChangeNoticeTaskIdentity identity, [FromServices] IConfiguration configuration, CancellationToken ct)
    {
        var activeScope = ActiveProfileScopeCookie.Read(Request);
        if (activeScope is null)
        {
            return RedirectToAction("Select", "ProfileScope", new { returnUrl = Url.Action(nameof(Operacion)) });
        }

        // Cada bloque se lee por separado y cada lectura vuelve a autorizar. Lo que sale de la configuración solo se enseña si alguna lectura ha confirmado que quien pide es Plataforma.
        var query = Query(activeScope);
        var heartbeats = await operations.ReadHeartbeatsAsync(query, ct);
        var ping = await operations.PingAsync(query, ct);
        var dictation = await operations.ReadDictationWithoutKeyAsync(query, ct);
        if (new[] { heartbeats.Error, ping.Error, dictation.Error }.FirstOrDefault(e => e?.Code == ApplicationFailureCode.AccessDenied) is { } denied)
        {
            ModelState.AddModelError(string.Empty, denied.Message);
            return View();
        }

        if (!heartbeats.Ok && !ping.Ok && !dictation.Ok)
        {
            ModelState.AddModelError(string.Empty, "No se ha podido cargar «Operación técnica». Vuelve a intentarlo.");
            return View();
        }

        return View(new PlatformOperationsViewModel(
            clock.GetUtcNow(), start.At, typeof(PlataformaController).Assembly.GetName().Version?.ToString(3), RegisteredTask.In(hosted), heartbeats.Value, ping.Value,
            MailHealth.Of(mail.Value), moduleSettings.IsThirdPartyConfigured(CenterModules.DictadoVoz), dictation.Value, identity.HasOwnConnection,
            AzureLink(configuration["Plataforma:EnlaceAzure"]), SlowDatabaseMs(configuration["Plataforma:UmbralBaseLentaMs"])));
    }

    /// <summary>Solo una dirección https del portal de Azure: el ajuste lo pone Plataforma en la Web App y el repositorio lo deja vacío.</summary>
    private static string? AzureLink(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var url) && url.Scheme == Uri.UriSchemeHttps
        && (url.Host == "portal.azure.com" || url.Host.EndsWith(".portal.azure.com", StringComparison.Ordinal))
            ? url.AbsoluteUri
            : null;

    private static int SlowDatabaseMs(string? value) =>
        int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var milliseconds) && milliseconds > 0 ? milliseconds : PlatformOperationsViewModel.DefaultSlowDatabaseMs;
}
