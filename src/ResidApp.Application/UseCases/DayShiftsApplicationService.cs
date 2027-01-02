using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>Marcar los turnos del día del centro. VersionVista es el cambio que vio quien los marca (0 si nunca se tocaron); sin turnos, el centro vuelve a cerrar por día.</summary>
public sealed record SetDayShiftsCommand(Guid AmbitoPerfilId, CenterId CentroId, int VersionVista, IReadOnlyCollection<Guid> Turnos);

/// <summary>Los turnos del día vistos por un Auxiliar: el que está en curso y el inmediatamente anterior, con sus nombres. Sin turnos del día, los dos son null y el
/// cierre cuenta por día.</summary>
public sealed record DayShiftContext(DayShiftOccurrence? Current, string? CurrentName, DayShiftOccurrence? Previous, string? PreviousName)
{
    public static readonly DayShiftContext ByDay = new(null, null, null, null);
}

/// <summary>Los turnos del día (script 0148). Los marca Administración; el Auxiliar solo los lee, para saber en qué turno cierra. No conceden acceso a nada.</summary>
public sealed class DayShiftsApplicationService(IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IDayShiftStore store)
{
    public Task<ApplicationResult<DayShiftsState>> ReadAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await ActorAsync(profileScopeId, centerId, [SystemProfile.Administracion], ct);
            return await store.ReadAsync(centerId, ct);
        });

    public Task<ApplicationResult<bool>> SetAsync(SetDayShiftsCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var actor = await ActorAsync(command.AmbitoPerfilId, command.CentroId, [SystemProfile.Administracion], ct);
            await store.SetAsync(actor, command.VersionVista, command.Turnos, ct);
            return true;
        });

    /// <summary>El turno en curso y el anterior, con la hora del centro de ahora.</summary>
    public Task<ApplicationResult<DayShiftContext>> ContextAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await ActorAsync(profileScopeId, centerId, [SystemProfile.Auxiliar], ct);
            var shifts = (await store.ReadAsync(centerId, ct)).Shifts;
            var now = CenterTime.Now;
            var current = DayShifts.Current(shifts, now);
            var previous = DayShifts.Previous(shifts, now);
            return current is null
                ? DayShiftContext.ByDay
                : new DayShiftContext(current, Name(shifts, current), previous, Name(shifts, previous));
        });

    private static string? Name(IReadOnlyList<DayShift> shifts, DayShiftOccurrence? occurrence) =>
        occurrence is null ? null : shifts.First(s => s.ShiftId == occurrence.ShiftId).Name;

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
