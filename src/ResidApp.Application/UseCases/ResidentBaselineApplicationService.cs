using ResidApp.Application.Errors;
using ResidApp.Application.Ports;

namespace ResidApp.Application.UseCases;

/// <summary>
/// Traduce createResidentBaselineService de lib/application/resident-baseline-service.ts: fachada que
/// agrupa los 3 casos de uso del vertical residente/basal. Se registra en el contenedor de DI de
/// ResidApp.Web y es lo único que los controladores MVC deberían inyectar de este vertical.
/// </summary>
public sealed class ResidentBaselineApplicationService(
    CreateResident createResident, SignBaseline signBaseline, ReadDirectionBaseline readDirectionBaseline,
    CreateBaselineDraft createBaselineDraft, LoadBaselineDraft loadBaselineDraft, SaveBaselineDraftArea saveBaselineDraftArea,
    SaveBaselineDraftBarthel saveBaselineDraftBarthel, CancelBaselineDraft cancelBaselineDraft)
{
    public Task<ApplicationResult<CreateResidentResult>> CreateResidentAsync(
        CreateResidentCommand command, CancellationToken ct = default) =>
        createResident.ExecuteAsync(command, ct);

    public Task<ApplicationResult<SignBaselineDraftResult>> SignBaselineAsync(
        SignBaselineCommand command, CancellationToken ct = default) =>
        signBaseline.ExecuteAsync(command, ct);

    public Task<ApplicationResult<DirectionBaselineRead>> ReadDirectionBaselineAsync(
        ReadDirectionBaselineCommand command, CancellationToken ct = default) =>
        readDirectionBaseline.ExecuteAsync(command, ct);

    public Task<ApplicationResult<CreateBaselineDraftResult>> CreateBaselineDraftAsync(
        CreateBaselineDraftCommand command, CancellationToken ct = default) =>
        createBaselineDraft.ExecuteAsync(command, ct);

    public Task<ApplicationResult<bool>> CanManageBaselineAsync(
        Guid ambitoPerfilId, Shared.CenterId centroId, Shared.ResidentId residenteId, bool tieneBasalVigente, CancellationToken ct = default) =>
        createBaselineDraft.CanCreateAsync(ambitoPerfilId, centroId, residenteId, tieneBasalVigente, ct);

    public Task<ApplicationResult<BaselineDraftDetail?>> LoadBaselineDraftAsync(
        LoadBaselineDraftCommand command, CancellationToken ct = default) =>
        loadBaselineDraft.ExecuteAsync(command, ct);

    public Task<ApplicationResult<Shared.SystemProfile?>> FindActiveDraftProfileAsync(
        LoadBaselineDraftCommand command, CancellationToken ct = default) =>
        loadBaselineDraft.FindActiveDraftProfileAsync(command, ct);

    public Task<ApplicationResult<bool>> SaveBaselineDraftAreaAsync(
        SaveBaselineDraftAreaCommand command, CancellationToken ct = default) =>
        saveBaselineDraftArea.ExecuteAsync(command, ct);

    public Task<ApplicationResult<bool>> SaveBaselineDraftBarthelAsync(
        SaveBaselineDraftBarthelCommand command, CancellationToken ct = default) =>
        saveBaselineDraftBarthel.ExecuteAsync(command, ct);

    public Task<ApplicationResult<bool>> CancelBaselineDraftAsync(
        CancelBaselineDraftCommand command, CancellationToken ct = default) =>
        cancelBaselineDraft.ExecuteAsync(command, ct);
}
