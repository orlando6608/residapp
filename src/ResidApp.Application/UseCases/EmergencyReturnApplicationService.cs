using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>El episodio sobre el que se escribe, con el ámbito activo y la revisión con la que se abrió la pantalla.</summary>
public sealed record EmergencyReturnTarget(Guid AmbitoPerfilId, CenterId CentroId, Guid EventoId, int Revision);

public sealed record EmergencyReturnInput(
    DateTimeOffset? LlegadaEn, HospitalReportStatus? Informe, string? QueHacer, string? CambiosTratamiento, string? ControlesCitas, string? VolverAConsultar,
    string? UbicacionInforme)
{
    internal EmergencyReturn ToContent() => new(LlegadaEn, Informe, QueHacer, CambiosTratamiento, ControlesCitas, VolverAConsultar, UbicacionInforme);
}

public sealed record ReturnAssessmentInput(string? EstadoHabitual, string? Cambios, string? Vigilancia)
{
    internal bool IsEmpty => string.IsNullOrWhiteSpace(EstadoHabitual) && string.IsNullOrWhiteSpace(Cambios) && string.IsNullOrWhiteSpace(Vigilancia);

    internal ReturnAssessment ToContent() => new(EstadoHabitual, Cambios, Vigilancia);
}

/// <summary>
/// Vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149; plan aprobado por Orlando el 2027-01-02). La registran, la corrigen y la anulan Enfermería y Medicina en
/// los episodios que ya ven en su ámbito, que es la regla de las bandejas: Medicina, solo los escalados o los suyos. Nadie más. Una valoración de la vuelta solo la
/// corrige quien la escribió; la anulación por residente equivocado, cualquiera de los dos perfiles y también con el episodio cerrado. La marca «Realizada en el hospital»
/// de una indicación la pone y la quita Enfermería, como el resto de resoluciones de una indicación.
/// </summary>
public sealed class EmergencyReturnApplicationService(
    IProfileScopeDirectoryProvider scopes, IChangeInboxDirectory directory, ISessionIdentityProvider session, IEmergencyReturnRepository repository)
{
    /// <summary>Los avisos del Inicio. Comprueba el ámbito como las demás lecturas; la consulta aplica su regla.</summary>
    public Task<ApplicationResult<EmergencyReturnNotices>> ListNoticesAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var identity = await session.GetVerifiedIdentityAsync(ct) ?? throw new AccessDeniedException();
            var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct)).FirstOrDefault(s => s.ProfileScopeId == profileScopeId && s.CenterId == centerId);
            return scope is not null && ReferralScope.Clinical.Contains(scope.Profile)
                ? await repository.ListNoticesAsync(profileScopeId, centerId, ct)
                : throw new AccessDeniedException();
        });

    /// <summary>Los episodios enlazados con uno del ámbito (script 0149). La consulta aplica la regla de las bandejas a los dos lados.</summary>
    public Task<ApplicationResult<LinkedEvents>> FindLinkedEventsAsync(
        Guid profileScopeId, CenterId centerId, Guid eventId, Guid? transferDeclarationId = null, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var identity = await session.GetVerifiedIdentityAsync(ct) ?? throw new AccessDeniedException();
            var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct)).FirstOrDefault(s => s.ProfileScopeId == profileScopeId && s.CenterId == centerId);
            return scope is not null && ReferralScope.Clinical.Contains(scope.Profile)
                ? await directory.FindLinkedEventsAsync(profileScopeId, centerId, eventId, ct, transferDeclarationId)
                : throw new AccessDeniedException();
        });

    /// <summary>La valoración es opcional: con los tres textos vacíos se guarda solo la vuelta.</summary>
    public Task<ApplicationResult<int>> RegisterAsync(
        EmergencyReturnTarget target, EmergencyReturnInput input, ReturnAssessmentInput assessment, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.RegisterAsync(write, input.ToContent(), assessment.IsEmpty ? null : assessment.ToContent(), ct), ct);

    public Task<ApplicationResult<int>> CorrectAsync(EmergencyReturnTarget target, Guid recordId, EmergencyReturnInput input, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.CorrectAsync(write, recordId, input.ToContent(), ct), ct);

    public Task<ApplicationResult<int>> VoidAsync(
        EmergencyReturnTarget target, Guid recordId, EmergencyReturnAmendmentReason? reason, bool includeRest, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.VoidAsync(write, recordId, Require(reason, EmergencyReturnAmendmentReason.ResidenteEquivocado,
            EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto), includeRest, ct), ct);

    public Task<ApplicationResult<int>> AddAssessmentAsync(EmergencyReturnTarget target, ReturnAssessmentInput input, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.AddAssessmentAsync(write, input.ToContent(), ct), ct);

    public Task<ApplicationResult<int>> CorrectAssessmentAsync(EmergencyReturnTarget target, Guid recordId, ReturnAssessmentInput input, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.CorrectAssessmentAsync(write, recordId, input.ToContent(), ct), ct);

    /// <summary>Una valoración suelta solo se anula por residente equivocado; lo demás se corrige.</summary>
    public Task<ApplicationResult<int>> VoidAssessmentAsync(
        EmergencyReturnTarget target, Guid recordId, EmergencyReturnAmendmentReason? reason, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.VoidAssessmentAsync(write, recordId, Require(reason, EmergencyReturnAmendmentReason.ResidenteEquivocado), ct), ct);

    public Task<ApplicationResult<int>> AddPendingAsync(
        EmergencyReturnTarget target, string? what, SystemProfile? responsible, DateOnly? dueDate, TimeOnly? dueTime, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.AddPendingAsync(write, new ReturnPendingItem(what, responsible, dueDate, dueTime), ct), ct);

    public Task<ApplicationResult<int>> ResolvePendingAsync(
        EmergencyReturnTarget target, Guid pendingId, ReturnPendingOutcome? outcome, string? note, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.ResolvePendingAsync(write, pendingId, new ReturnPendingResult(outcome, note), ct), ct);

    public Task<ApplicationResult<int>> VoidPendingAsync(
        EmergencyReturnTarget target, Guid pendingId, EmergencyReturnAmendmentReason? reason, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.VoidPendingAsync(write, pendingId, Require(reason, EmergencyReturnAmendmentReason.ResidenteEquivocado,
            EmergencyReturnAmendmentReason.DatoMalAnotado), ct), ct);

    public Task<ApplicationResult<int>> MarkDoneInHospitalAsync(
        EmergencyReturnTarget target, Guid indicationId, HospitalTestSource? source, DateOnly? date, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.MarkDoneInHospitalAsync(write, indicationId, new HospitalTest(source, date), ct), ct, SystemProfile.Enfermeria);

    public Task<ApplicationResult<int>> VoidHospitalMarkAsync(EmergencyReturnTarget target, Guid indicationId, CancellationToken ct = default) =>
        WriteAsync(target, write => repository.VoidHospitalMarkAsync(write, indicationId, ct), ct, SystemProfile.Enfermeria);

    /// <summary>only: el único perfil que puede; sin él, los dos.</summary>
    private Task<ApplicationResult<int>> WriteAsync(
        EmergencyReturnTarget target, Func<EmergencyReturnWrite, Task<int>> write, CancellationToken ct, SystemProfile? only = null) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var (scope, _, _) = await ReferralScope.RequireAsync(
                scopes, session, directory, only is { } profile ? [profile] : ReferralScope.Clinical, target.AmbitoPerfilId, target.CentroId, target.EventoId, ct);
            return await write(new EmergencyReturnWrite(scope.AccountId, scope.Profile, target.CentroId, target.EventoId, target.Revision));
        });

    private static EmergencyReturnAmendmentReason Require(EmergencyReturnAmendmentReason? reason, params EmergencyReturnAmendmentReason[] allowed) =>
        reason is { } value && allowed.Contains(value) ? value : throw new DomainValidationException("EMERGENCY_RETURN_REASON_REQUIRED");
}
