using ResidApp.Application.Errors;
using ResidApp.Application.Ports;

namespace ResidApp.Application.UseCases;

/// <summary>
/// El panel de Plataforma «Servicio» y los avisos de «Centros». Cada bloque se lee por separado: si uno falla, los demás se siguen mostrando. Cada lectura vuelve a autorizar.
/// </summary>
public sealed class PlatformDashboardApplicationService(
    IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IPlatformDashboardReader reader, TimeProvider clock)
{
    public Task<ApplicationResult<IReadOnlyList<PlatformCenterFigures>>> ReadCentersAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.ReadCentersAsync(await AccessAsync(query, ct), ct));

    public Task<ApplicationResult<PlatformAccounts>> ReadAccountsAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.ReadAccountsAsync(await AccessAsync(query, ct), clock.GetUtcNow().UtcDateTime, ct));

    public Task<ApplicationResult<PlatformInvitations>> ReadInvitationsAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.ReadInvitationsAsync(await AccessAsync(query, ct), clock.GetUtcNow().UtcDateTime, ct));

    public Task<ApplicationResult<IReadOnlyList<PlatformAccessCount>>> ReadAccessCountsAsync(
        PlatformQuery query, DateOnly from, DateOnly to, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.ReadAccessCountsAsync(await AccessAsync(query, ct), from, to, ct));

    private Task<PlatformAccess> AccessAsync(PlatformQuery query, CancellationToken ct) =>
        PlatformApplicationService.ResolveAccessAsync(scopes, session, query.AmbitoPerfilId, query.CentroId, ct);
}
