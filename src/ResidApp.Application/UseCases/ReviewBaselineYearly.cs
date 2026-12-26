using ResidApp.Application.Authorization;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Baseline;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>
/// Pregunta anual del basal, «¿Sigue igual?» (CJ, 2026-12-19 y 2026-12-26; script 0145; lectura de dpo-residapp, 2026-12-20): qué basales de su ámbito esperan
/// respuesta (<see cref="BaselineAnnualReview"/>) y guardar que uno sigue igual. Solo Enfermería, y solo con el permiso de reevaluar el basal: es una afirmación
/// clínica, no un acuse de lectura. «Ha cambiado» no se guarda: es empezar la reevaluación. La lista sirve para saber cuándo preguntar; no es para medir cuánto
/// tarda en contestar cada persona, y ese uso necesitaría una lectura nueva.
/// </summary>
public sealed class ReviewBaselineYearly(
    IProfileScopeDirectoryProvider scopes, IAuthorizationEvidenceProvider evidenceProvider, ISessionIdentityProvider session, IBaselineRepository repository)
{
    /// <summary>Vacía también si el ámbito no tiene el permiso de reevaluar: no se le pregunta lo que no puede contestar.</summary>
    public Task<ApplicationResult<IReadOnlyList<BaselineReviewDue>>> ListAsync(
        Guid ambitoPerfilId, CenterId centroId, DateTimeOffset now, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var identity = await session.GetVerifiedIdentityAsync(ct) ?? throw new AccessDeniedException();
            var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct))
                .FirstOrDefault(s => s.ProfileScopeId == ambitoPerfilId && s.CenterId == centroId);
            if (scope?.Profile is not SystemProfile.Enfermeria)
            {
                throw new AccessDeniedException();
            }

            return await repository.ListReviewsDueAsync(ambitoPerfilId, centroId, now, ct);
        });

    /// <summary>Con la misma autorización que empezar una reevaluación (BASELINE_REEVALUATE en la unidad del residente). NumeroVersion es la que tenía delante
    /// quien contesta: si entre tanto se ha firmado otra, no se confirma nada.</summary>
    public Task<ApplicationResult<bool>> ConfirmAsync(
        Guid ambitoPerfilId, CenterId centroId, ResidentId residenteId, int numeroVersion, DateTimeOffset now, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var context = await RequestAuthorizationContextResolver.ResolveAsync(
                evidenceProvider, session, new AuthorizationSelection(ambitoPerfilId, centroId),
                new AuthorizationTarget.Draft(residenteId, BaselineReason.RevisionProgramada), ct: ct);
            await RequestAuthorizationContextResolver.ExecuteBaselineConfirmAsync(context, repository, numeroVersion, now, ct);
            return true;
        });
}
