using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

public sealed record CloseForDischargeCommand(
    Guid AmbitoPerfilId, CenterId CentroId, Guid EventoId, int Revision, Guid OperacionId, string? Motivo,
    FamilyCommunicationDecision? Comunicacion, FamilyCommunicationType? TipoComunicacion, string? TextoComunicacion);

/// <summary>
/// Aviso de baja y cierre «por baja» para Enfermería y Medicina (CJ, 2026-12-17, bajas-ingresos-y-basal-cj 2.1 B y 2.2 B; Orlando, 2026-12-20; script 0139).
/// Administración avisa en «Dar de baja»; mientras el aviso está vivo y no ha caducado, cada perfil ve en su Inicio las bajas que esperan y cierra los
/// episodios que lleva (DischargeNotice.ClosableStates) con un motivo corto, sin valoración. La comunicación a la familia la decide quien cierra, como en un
/// cierre normal. Un episodio con informe de derivación no se cierra así. Cada perfil actúa solo con su ámbito activo y sobre episodios de su ámbito.
/// </summary>
public sealed class DischargeClosures(
    IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IChangeInboxDirectory inbox,
    IDischargeClosureDirectory directory, IDischargeClosureRepository repository)
{
    public Task<ApplicationResult<IReadOnlyList<DischargeNoticeItem>>> ListAsync(Guid ambitoPerfilId, CenterId centroId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var scope = await RequireClinicalScopeAsync(ambitoPerfilId, centroId, ct);
            return await directory.ListAsync(ambitoPerfilId, centroId, scope.Profile, DateTimeOffset.UtcNow, ct);
        });

    /// <summary>La baja que espera del residente; null si no hay aviso vigente o el residente no es del ámbito.</summary>
    public Task<ApplicationResult<DischargeWaiting?>> FindAsync(Guid ambitoPerfilId, CenterId centroId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var scope = await RequireClinicalScopeAsync(ambitoPerfilId, centroId, ct);
            return await directory.FindAsync(ambitoPerfilId, centroId, scope.Profile, residentId, DateTimeOffset.UtcNow, ct);
        });

    public Task<ApplicationResult<int>> CloseAsync(CloseForDischargeCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var reason = DischargeNotice.NormalizeClosureReason(command.Motivo);
            var communication = new FamilyCommunicationChoice(command.Comunicacion, command.TipoComunicacion, command.TextoComunicacion);
            var scope = await RequireClinicalScopeAsync(command.AmbitoPerfilId, command.CentroId, ct);
            if (await inbox.FindAsync(command.AmbitoPerfilId, command.CentroId, command.EventoId, ct) is null)
            {
                throw new AccessDeniedException();
            }

            return await repository.CloseAsync(new CloseForDischargeInput(
                scope.AccountId, scope.Profile, command.CentroId, command.EventoId, command.Revision, command.OperacionId, reason, communication), ct);
        });

    private async Task<ActiveProfileScope> RequireClinicalScopeAsync(Guid ambitoPerfilId, CenterId centroId, CancellationToken ct)
    {
        var identity = await session.GetVerifiedIdentityAsync(ct) ?? throw new AccessDeniedException();
        var activeScopes = await scopes.ListActiveAsync(identity.ExternalSubject, ct);
        var scope = activeScopes.FirstOrDefault(s => s.ProfileScopeId == ambitoPerfilId && s.CenterId == centroId);
        return scope is { Profile: SystemProfile.Enfermeria or SystemProfile.Medicina } ? scope : throw new AccessDeniedException();
    }
}
