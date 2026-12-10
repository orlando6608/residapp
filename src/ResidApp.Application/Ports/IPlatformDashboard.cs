using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

// Panel de Plataforma «Servicio» (docs/producto/Especificación de dashboards de ResidApp.md). Solo recuentos y nombres de centros y de unidades: nunca cuentas,
// personas ni direcciones, así que ninguna pantalla puede enseñarlos sin cambiar estos tipos (ADR 0006; docs/privacidad/dashboards-lectura-dpo.md).

/// <summary>Cuántas unidades tiene un centro de un servicio, activas o no.</summary>
public sealed record PlatformUnitCount(CenterServiceType Type, bool Active, int Units);

/// <summary>Un centro con lo que Plataforma necesita saber de su arranque. <paramref name="AdministrationCanEnter"/>: alguna cuenta de Administración activa tiene
/// contraseña y el código del móvil. <paramref name="UnitsWithoutAdministration"/>: nombres de las unidades activas que ninguna Administración vigente tiene.
/// <paramref name="AdministrationOnlyShared"/>: todas sus Administraciones trabajan además en otro centro.</summary>
public sealed record PlatformCenterFigures(
    CenterId CenterId, string Name, bool Active, DateTimeOffset CreatedAt, IReadOnlyList<CenterServiceType> Services, IReadOnlyList<PlatformUnitCount> Units,
    bool AdministrationCanEnter, IReadOnlyList<string> UnitsWithoutAdministration, bool AdministrationOnlyShared = false);

/// <summary>Cuentas de personal (sin Familia) con algún perfil vigente en el centro. Las tres primeras cifras no se solapan; en <paramref name="ByProfile"/> una cuenta
/// con dos perfiles cuenta en los dos. <paramref name="WithPasskey"/>: cuántas de ellas tienen alguna passkey.</summary>
public sealed record PlatformCenterAccounts(
    CenterId CenterId, int Active, int Suspended, int WithoutUnits, IReadOnlyDictionary<SystemProfile, int> ByProfile, int WithPasskey);

/// <summary>Cuentas de personal del servicio entero, contada una vez cada una. <paramref name="Locked"/>: las bloqueadas ahora por intentos fallidos.</summary>
public sealed record PlatformAccounts(int Total, int Suspended, int InSeveralCenters, IReadOnlyList<PlatformCenterAccounts> Centers, int Locked, int WithPasskey);

/// <summary>Cuántos eventos de acceso de un tipo hubo en un día (de la península). Nada más: ni cuenta, ni dirección IP, ni centro, ni hora.</summary>
public sealed record PlatformAccessCount(DateOnly Day, AccessEventType Type, int Count);

/// <summary>Los eventos de acceso que se cuentan, de todas las cuentas (también familias y Plataforma). El bloqueo no es un intento: se anota además del fallo
/// que lo provoca.</summary>
public static class PlatformAccessTypes
{
    public static readonly IReadOnlyList<AccessEventType> Entries = [AccessEventType.Entrada, AccessEventType.EntradaPasskey];

    public static readonly IReadOnlyList<AccessEventType> Failures =
        [AccessEventType.ContrasenaFallida, AccessEventType.SegundoFactorFallido, AccessEventType.PasskeyFallida, AccessEventType.InvitacionNoValida];
}

/// <summary>Invitaciones sin usar ni anular de cuentas de personal activas de un centro. <paramref name="ExpiredAdministration"/>: las caducadas de Administración
/// que Plataforma puede volver a crear desde la ficha del centro (la cuenta no trabaja en otro centro).</summary>
public sealed record PlatformCenterInvitations(CenterId CenterId, int Pending, int Expired, int ExpiredAdministration);

/// <summary>Pending y Expired cuentan cada cuenta de personal una vez. <paramref name="ExpiredSeveralCenters"/>: cuentas de varios centros con la invitación caducada,
/// que solo Plataforma puede volver a crear.</summary>
public sealed record PlatformInvitations(IReadOnlyList<PlatformCenterInvitations> Centers, int Pending, int Expired, int ExpiredSeveralCenters);

public interface IPlatformDashboardReader
{
    Task<IReadOnlyList<PlatformCenterFigures>> ReadCentersAsync(PlatformAccess access, CancellationToken ct = default);

    Task<PlatformAccounts> ReadAccountsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default);

    Task<PlatformInvitations> ReadInvitationsAsync(PlatformAccess access, DateTime now, CancellationToken ct = default);

    /// <summary>Entradas e intentos fallidos entre dos días de la península, los dos incluidos.</summary>
    Task<IReadOnlyList<PlatformAccessCount>> ReadAccessCountsAsync(PlatformAccess access, DateOnly from, DateOnly to, CancellationToken ct = default);
}
