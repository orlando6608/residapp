using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>Encender o apagar «Mis turnos» en el centro. VersionVista es el número que vio quien cambia (0 si nunca se tocó). La confirmación solo cuenta al encender.</summary>
public sealed record SetStaffScheduleCommand(Guid AmbitoPerfilId, CenterId CentroId, int VersionVista, bool Encender, bool Informado);

/// <summary>«Mis turnos» (script 0146). Aquí se resuelve quién actúa y qué perfil puede hacer cada cosa; el almacén vuelve a comprobar el ámbito y el interruptor. Consultar los turnos no da
/// acceso a nada más.</summary>
public sealed class StaffScheduleApplicationService(IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IStaffScheduleStore store)
{
    public static readonly IReadOnlyCollection<SystemProfile> StaffProfiles = [SystemProfile.Auxiliar, SystemProfile.Enfermeria, SystemProfile.Medicina];

    public Task<ApplicationResult<StaffScheduleState>> ReadStateAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
            await store.ReadStateAsync(await ActorAsync(profileScopeId, centerId, [.. StaffProfiles, SystemProfile.Administracion], ct), ct));

    public Task<ApplicationResult<bool>> SetStateAsync(SetStaffScheduleCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var actor = await ActorAsync(command.AmbitoPerfilId, command.CentroId, [SystemProfile.Administracion], ct);
            if (command.Encender && !command.Informado)
            {
                throw new DomainValidationException(StaffSchedule.ConfirmationCode);
            }

            await store.SetStateAsync(actor, command.VersionVista, command.Encender, command.Informado, ct);
            return true;
        });

    /// <summary>De hoy (en el centro) en adelante, cuatro semanas, y el turno de anoche si sigue en curso. El intervalo no se elige: nadie pide fechas pasadas.</summary>
    public Task<ApplicationResult<StaffShifts>> ListMineAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var actor = await ActorAsync(profileScopeId, centerId, StaffProfiles, ct);
            var now = CenterTime.Now;
            var today = DateOnly.FromDateTime(now);
            var mine = await store.ListMineAsync(actor, today.AddDays(-1), today.AddDays(StaffSchedule.Days - 1), ct);
            return mine with { Shifts = mine.Shifts.Where(s => StaffSchedule.IsShown(s.Date, s.Start, s.End, now)).ToList() };
        });

    private async Task<StaffScheduleActor> ActorAsync(Guid profileScopeId, CenterId centerId, IReadOnlyCollection<SystemProfile> allowed, CancellationToken ct)
    {
        var identity = await session.GetVerifiedIdentityAsync(ct);
        if (identity is null || string.IsNullOrWhiteSpace(identity.ExternalSubject))
        {
            throw new AccessDeniedException();
        }

        var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct)).FirstOrDefault(s => s.ProfileScopeId == profileScopeId && s.CenterId == centerId);
        return scope is null || !allowed.Contains(scope.Profile)
            ? throw new AccessDeniedException()
            : new StaffScheduleActor(scope.AccountId, scope.ProfileScopeId, scope.Profile, scope.CenterId);
    }
}
