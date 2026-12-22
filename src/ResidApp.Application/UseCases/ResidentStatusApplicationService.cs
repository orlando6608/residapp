using ResidApp.Application.Authorization;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

public sealed record DischargeResidentCommand(
    Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid OperacionId, ResidentDischargeReason Motivo, string? MotivoTexto);

public sealed record ReactivateResidentCommand(
    Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid OperacionId, UnitId UnidadId, Guid? HabitacionId, Guid? PlazaId);

public sealed record SuspendResidentCommand(Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid OperacionId, string? Nota);

/// <summary>
/// Baja, reactivación y suspensión del residente (CJ, 2026-10-07). Las hace Administración sobre un residente de su ámbito. La baja y la
/// suspensión parten de un residente activo (se autorizan como la corrección de identidad); la reactivación parte de uno dado de baja,
/// que ya no es «activo» para la autorización, así que comprueba el ámbito de Administración, que la baja sea visible en él y que la
/// unidad de destino sea de su ámbito, como al dar de alta.
/// </summary>
public sealed class ResidentStatusApplicationService(
    IAuthorizationEvidenceProvider evidenceProvider, ISessionIdentityProvider session, AdministrationAccessResolver administrationAccess,
    IResidentStatusRepository statuses, IResidentStatusDirectory directory)
{
    private const int MaxNoteLength = 500;

    public Task<ApplicationResult<IReadOnlyList<DischargedResident>>> ListDischargedAsync(
        Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await administrationAccess.ResolveAsync(profileScopeId, centerId, ct);
            return await directory.ListDischargedAsync(profileScopeId, centerId, ct);
        });

    public Task<ApplicationResult<DischargedResident>> FindDischargedAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await administrationAccess.ResolveAsync(profileScopeId, centerId, ct);
            return await directory.FindDischargedAsync(profileScopeId, centerId, residentId, ct) ?? throw new AccessDeniedException();
        });

    /// <summary>La suspensión abierta del residente, o null si no la tiene.</summary>
    public Task<ApplicationResult<ResidentSuspension?>> FindSuspensionAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await administrationAccess.ResolveAsync(profileScopeId, centerId, ct);
            return await directory.FindSuspensionAsync(centerId, residentId, ct);
        });

    /// <summary>Las citas futuras y solicitudes abiertas que la baja de este residente cancelaría y cerraría (se enseña antes de confirmarla).</summary>
    public Task<ApplicationResult<ResidentAppointmentLoad>> PreviewDischargeAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await ResolveActiveResidentAsync(profileScopeId, centerId, residentId, ct);
            return await directory.CountAppointmentLoadAsync(centerId, residentId, DateTimeOffset.UtcNow, ct);
        });

    /// <summary>Devuelve cuántos eventos abiertos cerró la baja (solo por fallecimiento), cuántas citas canceló y cuántas solicitudes cerró.</summary>
    public Task<ApplicationResult<DischargeOutcome>> DischargeAsync(DischargeResidentCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var target = await ResolveActiveResidentAsync(command.AmbitoPerfilId, command.CentroId, command.ResidenteId, ct);
            var text = ResidentDischarge.ValidateReasonText(command.Motivo, command.MotivoTexto);
            return await statuses.DischargeAsync(new DischargeResidentInput(target, command.OperacionId, command.Motivo, text), ct);
        });

    /// <summary>Avisa a Enfermería y Medicina de que la baja espera a que se cierren los episodios abiertos (script 0139).</summary>
    public Task<ApplicationResult<bool>> NotifyDischargeAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, Guid operationId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await statuses.NotifyDischargeAsync(await ResolveActiveResidentAsync(profileScopeId, centerId, residentId, ct), operationId, ct);
            return true;
        });

    /// <summary>Retira el aviso de baja. Los episodios ya cerrados por baja siguen cerrados.</summary>
    public Task<ApplicationResult<bool>> WithdrawDischargeNoticeAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, Guid noticeId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await statuses.WithdrawDischargeNoticeAsync(await ResolveActiveResidentAsync(profileScopeId, centerId, residentId, ct), noticeId, ct);
            return true;
        });

    public Task<ApplicationResult<bool>> ReactivateAsync(ReactivateResidentCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var (access, _) = await administrationAccess.ResolveAsync(command.AmbitoPerfilId, command.CentroId, ct);
            _ = await directory.FindDischargedAsync(command.AmbitoPerfilId, command.CentroId, command.ResidenteId, ct)
                ?? throw new AccessDeniedException();
            // La unidad de destino tiene que ser de su ámbito, como al dar de alta.
            await RequestAuthorizationContextResolver.ResolveAsync(
                evidenceProvider, session, new AuthorizationSelection(command.AmbitoPerfilId, command.CentroId),
                new AuthorizationTarget.Create(command.UnidadId), ct: ct);
            await statuses.ReactivateAsync(new ReactivateResidentInput(
                access.AccountId, command.CentroId, command.ResidenteId, command.OperacionId, command.UnidadId,
                command.HabitacionId, command.PlazaId), ct);
            return true;
        });

    /// <summary>Cuántos episodios abiertos tiene el residente, que cerraría la suspensión (script 0142), y si alguno está en protocolo urgente, que la impide. Se
    /// enseña antes de confirmarla.</summary>
    public Task<ApplicationResult<SuspensionPreview>> PreviewSuspendAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await ResolveActiveResidentAsync(profileScopeId, centerId, residentId, ct);
            return await directory.PreviewSuspensionAsync(centerId, residentId, ct);
        });

    /// <summary>Devuelve cuántos episodios abiertos cerró la suspensión (script 0142).</summary>
    public Task<ApplicationResult<int>> SuspendAsync(SuspendResidentCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var target = await ResolveActiveResidentAsync(command.AmbitoPerfilId, command.CentroId, command.ResidenteId, ct);
            var note = string.IsNullOrWhiteSpace(command.Nota) ? null : command.Nota.Trim();
            if (note?.Length > MaxNoteLength)
            {
                throw new DomainValidationException("RESIDENT_SUSPENSION_INVALID");
            }

            return await statuses.SuspendAsync(new SuspendResidentInput(target, command.OperacionId, note), ct);
        });

    /// <summary>Devuelve cuántos episodios había cerrado la suspensión al empezar: siguen cerrados.</summary>
    public Task<ApplicationResult<int>> ResumeAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
            await statuses.ResumeAsync(await ResolveActiveResidentAsync(profileScopeId, centerId, residentId, ct), ct));

    private async Task<AdministrativeResidentTarget> ResolveActiveResidentAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct) =>
        RequestAuthorizationContextResolver.RequireResidentAdministration(
            await RequestAuthorizationContextResolver.ResolveAsync(
                evidenceProvider, session, new AuthorizationSelection(profileScopeId, centerId),
                new AuthorizationTarget.IdentityUpdate(residentId), ct: ct));
}
