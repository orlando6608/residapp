using ResidApp.Domain.Accounts;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Quién opera la plataforma: ProfileScopeId es el ámbito activo de Plataforma de AccountId, siempre en el centro
/// reservado (PlatformCenter.Id). El repositorio lo vuelve a comprobar dentro de la transacción.</summary>
public sealed record PlatformAccess(Guid ProfileScopeId, AccountId AccountId);

/// <summary>Un centro del sistema distinto del reservado. UnitCount cuenta todas sus unidades, activas o no.</summary>
public sealed record PlatformCenterSummary(
    CenterId CenterId, string Code, string Name, bool Active, int UnitCount, DateTimeOffset CreatedAt, IReadOnlyList<CenterServiceType> Services)
{
    /// <summary>El servicio si el centro tiene uno solo; nulo si tiene varios o ninguno.</summary>
    public CenterServiceType? ServiceType => Services is [var only] ? only : null;
}

/// <summary>Lectura de los centros para el operador de plataforma. Solo trae datos del centro, nunca de residentes.</summary>
public interface IPlatformCenterDirectory
{
    Task<IReadOnlyList<PlatformCenterSummary>> ListAsync(PlatformAccess access, CancellationToken ct = default);

    /// <summary>Un centro con sus unidades y sus ámbitos de Administración vigentes (con su marca de principal y las unidades que tiene cada
    /// uno). Null si el centro no existe o es el reservado. Nunca residentes.</summary>
    Task<PlatformCenterDetail?> FindAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default);

    /// <summary>Las cuentas con perfiles vigentes en dos o más centros, salvo la del operador (ADR 0007, I2b).</summary>
    Task<IReadOnlyList<PlatformMultiCenterAccount>> ListMultiCenterAccountsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default);
}

/// <summary>
/// Alta de un centro. Una sola transacción que comprueba de nuevo el ámbito del operador, bloquea la fila del centro reservado
/// y escribe el centro, su primera unidad, la cuenta de su primer administrador, el ámbito de Administración y la concesión de la
/// unidad, con su auditoría sin datos. O queda todo, o nada.
/// </summary>
public interface IPlatformCenterRepository
{
    /// <summary>Crea el centro (con OperationId como id). Reenviar la misma operación con los mismos datos devuelve el centro ya
    /// creado; con otros datos, es un conflicto.</summary>
    Task<CenterId> CreateCenterAsync(PlatformAccess access, Guid operationId, NewCenterData data, CancellationToken ct = default);

    /// <summary>Marca o desmarca como principal un ámbito de Administración vigente del centro (el soporte puede dejar el centro sin
    /// ninguna). Ya tenía esa marca: ACCOUNT_CHANGE_CONFLICT; ámbito ajeno al centro: acceso denegado.</summary>
    Task SetAdministrationPrincipalAsync(PlatformAccess access, CenterId centerId, Guid profileScopeId, bool principal, CancellationToken ct = default);

    /// <summary>Añade una unidad activa del centro al ámbito de una Administración del centro. Ya la tenía: ACCOUNT_CHANGE_CONFLICT.</summary>
    Task AddUnitToAdministrationAsync(PlatformAccess access, CenterId centerId, Guid profileScopeId, UnitId unitId, CancellationToken ct = default);

    /// <summary>Suspende o reactiva una cuenta con perfiles en varios centros (ADR 0005 del legado: la baja global la decide la plataforma;
    /// una Administración solo retira su propio perfil). Cada centro afectado lo ve en su auditoría. No la propia, ni una de un solo
    /// centro (ACCOUNT_INVALID); ya estaba así: ACCOUNT_CHANGE_CONFLICT.</summary>
    Task ChangeMultiCenterAccountStatusAsync(PlatformAccess access, AccountId accountId, AccountStatus status, CancellationToken ct = default);
}

/// <summary>Una cuenta con perfiles vigentes en dos o más centros (ADR 0007, I2b). Ninguna Administración la suspende ni le entrega
/// invitaciones: lo hace Plataforma. LiveInvitationExpiresAt, la de la invitación sin usar, si la hay; ExpiredInvitationAt, la de la que caducó sin usarse.</summary>
public sealed record PlatformMultiCenterAccount(
    AccountId AccountId, string Subject, string? DisplayName, bool Active, bool HasPassword, DateTime? LiveInvitationExpiresAt,
    IReadOnlyList<PlatformAccountScope> Scopes, DateTime? ExpiredInvitationAt = null);

/// <summary>Un perfil vigente de una cuenta en un centro. Services son los servicios del centro (ADR 0017 y 0020); vacío o nulo en el centro reservado de Plataforma, que no es un servicio.</summary>
public sealed record PlatformAccountScope(string CenterName, SystemProfile Profile, IReadOnlyList<CenterServiceType>? Services = null);
