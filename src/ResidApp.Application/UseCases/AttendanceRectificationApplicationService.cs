using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Attendance;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

public sealed record RectifyMarkCommand(
    Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, DateOnly Fecha, int VersionVista, AttendanceState? Estado, AttendanceCause? Causa, RectificationReason? Motivo);

/// <summary>Sin <paramref name="NuevoHasta"/>, se anula.</summary>
public sealed record RectifyAbsenceCommand(Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid AusenciaId, DateOnly? NuevoHasta, RectificationReason? Motivo);

public sealed record RectifyRestrictionCommand(Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid RestriccionId, bool BorrarNombre, RectificationReason? Motivo);

/// <summary>Corregir la asistencia ya anotada de quien está de baja, suspendido o en un centro sin el servicio. Solo Administración; el resto lo comprueba el almacén en su transacción y la base.</summary>
public sealed class AttendanceRectificationApplicationService(IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IAttendanceRectificationStore store)
{
    public Task<ApplicationResult<bool>> CenterHadDayUnitsAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.CenterHadDayUnitsAsync(await ActorAsync(profileScopeId, centerId, ct), ct));

    public Task<ApplicationResult<AttendanceRectification>> OpenAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, DateOnly? month, bool withRestrictions, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.OpenAsync(await ActorAsync(profileScopeId, centerId, ct), residentId, month, withRestrictions, ct));

    public Task<ApplicationResult<bool>> RectifyMarkAsync(RectifyMarkCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var actor = await ActorAsync(command.AmbitoPerfilId, command.CentroId, ct);
            var reason = Required(command.Motivo);
            var state = command.Estado ?? throw new DomainValidationException(AttendanceRules.RectificationIncompleteCode);
            AttendanceRules.Validate(state, command.Causa, null);
            await store.RectifyMarkAsync(actor, command.ResidenteId, command.Fecha, command.VersionVista, state, command.Causa, reason, ct);
            return true;
        });

    public Task<ApplicationResult<bool>> RectifyAbsenceAsync(RectifyAbsenceCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await store.RectifyAbsenceAsync(
                await ActorAsync(command.AmbitoPerfilId, command.CentroId, ct), command.ResidenteId, command.AusenciaId, command.NuevoHasta, Required(command.Motivo), ct);
            return true;
        });

    public Task<ApplicationResult<bool>> RemoveRestrictionAsync(RectifyRestrictionCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await store.RemoveRestrictionAsync(
                await ActorAsync(command.AmbitoPerfilId, command.CentroId, ct), command.ResidenteId, command.RestriccionId, command.BorrarNombre, Required(command.Motivo), ct);
            return true;
        });

    private static RectificationReason Required(RectificationReason? reason) =>
        reason is { } value && Enum.IsDefined(value) ? value : throw new DomainValidationException(AttendanceRules.RectificationIncompleteCode);

    private async Task<AttendanceActor> ActorAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct)
    {
        var identity = await session.GetVerifiedIdentityAsync(ct);
        if (identity is null || string.IsNullOrWhiteSpace(identity.ExternalSubject))
        {
            throw new AccessDeniedException();
        }

        var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct)).FirstOrDefault(s => s.ProfileScopeId == profileScopeId && s.CenterId == centerId);
        return scope is not { Profile: SystemProfile.Administracion }
            ? throw new AccessDeniedException()
            : new AttendanceActor(scope.AccountId, scope.ProfileScopeId, scope.Profile, scope.CenterId);
    }
}
