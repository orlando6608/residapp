using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>
/// Fachada del vertical Auxiliar (grupo A1: AUX-01/AUX-02/AUX-03). Se registra en el contenedor de DI de
/// ResidApp.Web y es lo único que AuxiliarController debería inyectar de este vertical, igual que
/// ResidentBaselineApplicationService para Residente/Basal.
/// </summary>
public sealed class AuxiliarApplicationService(
    ListAssignedResidents listAssignedResidents, FindAssignedResident findAssignedResident,
    ReadCurrentBaseline readCurrentBaseline, RegisterDailyClosure registerDailyClosure, RegisterDailyChange registerDailyChange,
    SuggestDailyChangeFromVoice suggestDailyChangeFromVoice)
{
    public Task<ApplicationResult<IReadOnlyList<AssignedResidentSummary>>> ListAssignedResidentsAsync(
        ListAssignedResidentsCommand command, CancellationToken ct = default) =>
        listAssignedResidents.ExecuteAsync(command, ct);

    public Task<ApplicationResult<AssignedResidentSummary?>> FindAssignedResidentAsync(
        FindAssignedResidentCommand command, CancellationToken ct = default) =>
        findAssignedResident.ExecuteAsync(command, ct);

    public Task<ApplicationResult<CurrentBaselineSummary?>> ReadCurrentBaselineAsync(
        ReadCurrentBaselineCommand command, CancellationToken ct = default) =>
        readCurrentBaseline.ExecuteAsync(command, ct);

    public Task<ApplicationResult<DailyClosureResult>> RegisterDailyClosureAsync(
        RegisterDailyClosureCommand command, CancellationToken ct = default) =>
        registerDailyClosure.ExecuteAsync(command, ct);

    public Task<ApplicationResult<bool>> WasDailyClosureAlreadySavedAsync(
        Guid ambitoPerfilId, CenterId centroId, Guid operacionId, CancellationToken ct = default) =>
        registerDailyClosure.WasAlreadySavedAsync(ambitoPerfilId, centroId, operacionId, ct);

    public Task<ApplicationResult<DailyClosureResult>> RegisterDailyChangeAsync(
        RegisterDailyChangeCommand command, CancellationToken ct = default) =>
        registerDailyChange.ExecuteAsync(command, ct);

    public Task<ApplicationResult<VoiceSuggestion>> SuggestDailyChangeFromVoiceAsync(
        SuggestDailyChangeFromVoiceCommand command, CancellationToken ct = default) =>
        suggestDailyChangeFromVoice.ExecuteAsync(command, ct);
}
