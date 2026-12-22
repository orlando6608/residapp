using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>
/// Aviso del cierre al suspender (CJ, 2026-12-19, 2.1; Orlando, 2026-12-20 y 2026-12-22; script 0142; dpo-residapp, 2026-12-22): la suspensión por un ingreso
/// hospitalario cierra sola los episodios abiertos del residente, que salen de las bandejas. Enfermería y Medicina ven en su Inicio, durante
/// <see cref="SuspensionClosure.NoticeDays"/> días desde que se suspende y otros tantos desde que se reanuda, a qué residentes les cerró episodios de su ámbito,
/// cuántos y cuántos no se habían llegado a valorar. Así se nota una suspensión hecha al residente equivocado o un episodio prioritario cerrado sin valorar.
/// </summary>
public sealed class ListSuspensionClosures(IProfileScopeDirectoryProvider scopes, IChangeInboxDirectory directory, ISessionIdentityProvider session)
{
    public Task<ApplicationResult<IReadOnlyList<SuspensionClosureNotice>>> ExecuteAsync(
        Guid ambitoPerfilId, CenterId centroId, DateTimeOffset now, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var identity = await session.GetVerifiedIdentityAsync(ct) ?? throw new AccessDeniedException();
            var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct))
                .FirstOrDefault(s => s.ProfileScopeId == ambitoPerfilId && s.CenterId == centroId);
            if (scope?.Profile is not (SystemProfile.Enfermeria or SystemProfile.Medicina))
            {
                throw new AccessDeniedException();
            }

            return await directory.ListSuspensionClosuresAsync(ambitoPerfilId, centroId, now.AddDays(-SuspensionClosure.NoticeDays), ct);
        });
}
