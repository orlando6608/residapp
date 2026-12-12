using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.ReturnHome;
using ResidApp.Shared;

namespace ResidApp.Application.UseCases;

/// <summary>Encender o apagar una de las dos funciones. VersionVista es el número que vio quien cambia (0 si nunca se tocó).</summary>
public sealed record SetReturnHomeFunctionCommand(
    Guid AmbitoPerfilId, CenterId CentroId, ReturnHomeFunction Funcion, int VersionVista, bool Encender, ReturnHomeConfirmations Confirmaciones);

/// <summary>Fijar cómo vuelve una persona. <paramref name="ConstaPorEscrito"/> solo se exige con «se va sin acompañante»: la declaración no se guarda.</summary>
public sealed record SetReturnModeCommand(
    Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, int VersionVista, ReturnMode Medio, bool ConstaPorEscrito);

/// <summary>Anotar quién no puede llevarse a la persona. La declaración de que consta por escrito es obligatoria y no se guarda.</summary>
public sealed record AddDeliveryRestrictionCommand(Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, string? Nombre, bool ConstaPorEscrito);

public sealed record DeliveryRestrictionChangeCommand(Guid AmbitoPerfilId, CenterId CentroId, ResidentId ResidenteId, Guid RestriccionId);

/// <summary>
/// Regreso a casa del Centro de Día (ADR 0021): cómo vuelve cada persona y quién no puede llevársela. Aquí se resuelve quién actúa y qué perfil puede hacer cada cosa; el almacén vuelve a comprobar el
/// ámbito, el servicio, los interruptores y el alcance dentro de cada operación. Sin IA ni dictado (ADR 0011).
/// </summary>
public sealed class ReturnHomeApplicationService(IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IReturnHomeStore store)
{
    private static readonly SystemProfile[] Readers = [SystemProfile.Administracion, SystemProfile.Enfermeria, SystemProfile.Auxiliar];
    private static readonly SystemProfile[] Writers = [SystemProfile.Administracion, SystemProfile.Enfermeria];
    private static readonly SystemProfile[] Administration = [SystemProfile.Administracion];

    public Task<ApplicationResult<ReturnHomeCenterState>> ReadCenterAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.ReadCenterAsync(await ActorAsync(profileScopeId, centerId, Readers, ct), ct));

    /// <summary>Solo Administración. Encender sin todas las confirmaciones de la función: entrada no válida.</summary>
    public Task<ApplicationResult<int>> SetFunctionAsync(SetReturnHomeFunctionCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var given = command.Confirmaciones;
            var complete = given.Informed && given.ImpactAssessment && (command.Funcion == ReturnHomeFunction.ComoVuelve || (given.Authority && given.Staff));
            if (command.Encender && !complete)
            {
                throw new DomainValidationException(ReturnHomeRules.InvalidCode);
            }

            return await store.SetFunctionAsync(
                await ActorAsync(command.AmbitoPerfilId, command.CentroId, Administration, ct), command.Funcion, command.VersionVista, command.Encender, given, ct);
        });

    public Task<ApplicationResult<ReturnHomeDay>> ListDayAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.ListDayAsync(await ActorAsync(profileScopeId, centerId, Readers, ct), ct));

    public Task<ApplicationResult<ReturnHomePerson>> OpenPersonAsync(Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.OpenPersonAsync(await ActorAsync(profileScopeId, centerId, Readers, ct), residentId, ct));

    public Task<ApplicationResult<int>> SetModeAsync(SetReturnModeCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            if (!Enum.IsDefined(command.Medio))
            {
                throw new DomainValidationException(ReturnHomeRules.InvalidCode);
            }

            if (command.Medio == ReturnMode.Solo && !command.ConstaPorEscrito)
            {
                throw new DomainValidationException(ReturnHomeRules.DeclarationRequiredCode);
            }

            return await store.SetModeAsync(
                await ActorAsync(command.AmbitoPerfilId, command.CentroId, Writers, ct), command.ResidenteId, command.VersionVista, command.Medio, ct);
        });

    public Task<ApplicationResult<Guid>> AddRestrictionAsync(AddDeliveryRestrictionCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            if (!command.ConstaPorEscrito)
            {
                throw new DomainValidationException(ReturnHomeRules.DeclarationRequiredCode);
            }

            var name = ReturnHomeRules.ValidateName(command.Nombre);
            return await store.AddRestrictionAsync(await ActorAsync(command.AmbitoPerfilId, command.CentroId, Writers, ct), command.ResidenteId, name, ct);
        });

    public Task<ApplicationResult<bool>> RemoveRestrictionAsync(DeliveryRestrictionChangeCommand command, bool eraseName, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await store.RemoveRestrictionAsync(
                await ActorAsync(command.AmbitoPerfilId, command.CentroId, Administration, ct), command.ResidenteId, command.RestriccionId, eraseName, ct);
            return true;
        });

    public Task<ApplicationResult<bool>> EraseNameAsync(DeliveryRestrictionChangeCommand command, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            await store.EraseNameAsync(await ActorAsync(command.AmbitoPerfilId, command.CentroId, Administration, ct), command.ResidenteId, command.RestriccionId, ct);
            return true;
        });

    /// <summary>Para el aviso del traslado: quien traslada es Administración o Enfermería.</summary>
    public Task<ApplicationResult<bool>> HasRestrictionAsync(Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await store.HasRestrictionAsync(await ActorAsync(profileScopeId, centerId, Writers, ct), residentId, ct));

    private async Task<ReturnHomeActor> ActorAsync(Guid profileScopeId, CenterId centerId, IReadOnlyCollection<SystemProfile> allowed, CancellationToken ct)
    {
        var identity = await session.GetVerifiedIdentityAsync(ct);
        if (identity is null || string.IsNullOrWhiteSpace(identity.ExternalSubject))
        {
            throw new AccessDeniedException();
        }

        var scope = (await scopes.ListActiveAsync(identity.ExternalSubject, ct)).FirstOrDefault(s => s.ProfileScopeId == profileScopeId && s.CenterId == centerId);
        return scope is null || !allowed.Contains(scope.Profile)
            ? throw new AccessDeniedException()
            : new ReturnHomeActor(scope.AccountId, scope.ProfileScopeId, scope.Profile, scope.CenterId);
    }
}
