using ResidApp.Application.UseCases;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Web.Security;

/// <summary>
/// Dice, una vez por petición, si cada fila de una lista ordenada por urgencia lleva su servicio (ADR 0020, punto 21): sí cuando el ámbito tiene unidades de más de uno. En un centro con un solo servicio no
/// se pregunta nada. Si no se pueden leer las unidades del ámbito, también sí: el servicio de la fila ya viene leído con ella, y ocultarlo haría parecer que no hay nada que distinguir.
/// </summary>
public sealed class ServiceLabelProbe(ListActiveScopeUnits listUnits)
{
    private Task<bool>? shown;

    public Task<bool> ShownAsync(HttpContext context) => shown ??= ReadAsync(context);

    private async Task<bool> ReadAsync(HttpContext context)
    {
        if (CurrentCenterService.Services.Count == 1 || ActiveProfileScopeCookie.Read(context.Request) is not { } scope)
        {
            return false;
        }

        var units = await listUnits.ExecuteAsync(scope.ProfileScopeId, CenterId.From(scope.CenterId), context.RequestAborted);
        return !units.Ok || units.Value!.Select(unit => unit.Service).OfType<CenterServiceType>().Distinct().Count() > 1;
    }
}
