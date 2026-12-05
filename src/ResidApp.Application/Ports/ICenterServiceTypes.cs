using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>
/// El servicio de un centro (ADR 0017 y 0020, scripts 0113 y 0126), visto y corregido por Plataforma. La fuente de verdad es la lista <c>servicios_centro</c> (desde el 0127, uno o varios servicios por centro; esta corrección es solo de un centro con uno);
/// la constancia es <c>servicios_centro_constancia</c> y, de antes del 0126, <c>tipos_servicio_centro</c>. Corregir es una sola transacción que llama al procedimiento <c>corregir_servicio_centro</c>,
/// única vía de cambio: comprueba otra vez que el ámbito es de Plataforma y que el centro no tiene ninguna persona, cambia también el tipo de sus unidades y deja la auditoría
/// <c>CENTER_SERVICE_TYPE_CHANGE</c> sin datos.
/// </summary>
/// <summary>Los servicios del centro de un ámbito de perfil, para fijarlos durante toda la petición (<see cref="CurrentCenterService"/>).</summary>
public interface ICenterServiceTypeDirectory
{
    /// <summary>
    /// Los servicios del centro del ámbito activo de esa cuenta, ordenados por código, comprobando en SQL que el ámbito es de esa cuenta y sigue vigente. Nulo si no lo es o si el centro es el de
    /// Plataforma (no es un servicio).
    /// </summary>
    Task<IReadOnlyList<CenterServiceType>?> FindForScopeAsync(string externalSubject, Guid profileScopeId, CancellationToken ct = default);
}

/// <summary>El tipo de un centro visto y corregido por Plataforma (ver arriba).</summary>
public interface ICenterServiceTypeRepository
{
    /// <summary>El tipo vigente de un centro, su constancia y si tiene personas (sí o no, nunca cuántas). El centro de Plataforma o uno que no existe: CENTER_SERVICE_TYPE_CENTER_INVALID.</summary>
    Task<CenterServiceTypeState> GetAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default);

    /// <summary>
    /// Corrige el tipo de un centro (error de alta). El mismo tipo que ya tiene: CENTER_SERVICE_TYPE_SEQUENCE_INVALID. Un centro con personas: CENTER_SERVICE_TYPE_NOT_EMPTY. Quien no es Plataforma:
    /// CENTER_SERVICE_TYPE_FORBIDDEN.
    /// </summary>
    Task ChangeAsync(PlatformAccess access, CenterId centerId, CenterServiceType type, CancellationToken ct = default);
}
