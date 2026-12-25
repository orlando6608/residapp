using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Modules;

namespace ResidApp.Application.UseCases;

/// <summary>R5. <paramref name="ByDevelopmentSetting"/>: el ajuste de desarrollo da el dictado por activo en los centros sin ningún cambio registrado. <paramref name="Centers"/>: los centros activos con el dictado
/// vigente hoy, por nombre. Con la clave global puesta no se mira nada y las dos cosas quedan vacías.</summary>
public sealed record DictationWithoutKey(bool ByDevelopmentSetting, IReadOnlyList<string> Centers);

/// <summary>
/// Plataforma «Operación técnica», fase 1. Cada bloque se lee por separado: si uno falla, la pantalla lo dice en su sitio y enseña los demás. Cada lectura vuelve a autorizar.
/// </summary>
public sealed class PlatformOperationsApplicationService(
    IProfileScopeDirectoryProvider scopes, ISessionIdentityProvider session, IPlatformOperationsReader reader, IModuleSettings modules, IEnvironmentMarker environment,
    TimeProvider clock)
{
    public Task<ApplicationResult<IReadOnlyList<TaskHeartbeat>>> ReadHeartbeatsAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.ReadHeartbeatsAsync(await AccessAsync(query, ct), ct));

    public Task<ApplicationResult<DatabasePing>> PingAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () => await reader.PingAsync(await AccessAsync(query, ct), ct));

    /// <summary>
    /// R5: dónde está activo el dictado si falta su clave global. Con el ajuste de desarrollo con todo activo (solo en una base que declara ser de desarrollo) basta decir que cubre a los
    /// centros sin cambios registrados: el remedio, poner la clave, es el mismo para todos. Si no, el último cambio de cada centro y su vigencia, como <see cref="CenterModuleAccess"/>.
    /// </summary>
    public Task<ApplicationResult<DictationWithoutKey>> ReadDictationWithoutKeyAsync(PlatformQuery query, CancellationToken ct = default) =>
        ApplicationResultRunner.RunAsync(async () =>
        {
            var access = await AccessAsync(query, ct);
            if (modules.IsThirdPartyConfigured(CenterModules.DictadoVoz))
            {
                return new DictationWithoutKey(false, []);
            }

            if (modules.ActivateAll && await environment.IsDevelopmentDatabaseAsync(ct))
            {
                return new DictationWithoutKey(true, []);
            }

            var module = CenterModules.Find(CenterModules.DictadoVoz)!;
            var now = clock.GetUtcNow();
            var changes = await reader.ListLastModuleChangesAsync(access, module.Code, ct);
            return new DictationWithoutKey(false, changes.Where(c => CenterModuleRules.ResolveAt(module, c.Last, now) == ModuleState.Active).Select(c => c.CenterName).ToList());
        });

    private Task<PlatformAccess> AccessAsync(PlatformQuery query, CancellationToken ct) =>
        PlatformApplicationService.ResolveAccessAsync(scopes, session, query.AmbitoPerfilId, query.CentroId, ct);
}
