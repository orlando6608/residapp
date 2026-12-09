using ResidApp.Domain.Platform;
using ResidApp.Domain.Structure;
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

    // ---- Servicios y unidades del centro (ADR 0020, B2). Cada alta o baja y cada unidad que crea Plataforma van con la petición del centro; la base lo comprueba todo otra vez y deja la constancia y la auditoría.

    /// <summary>Los servicios vigentes del centro y su constancia. El centro de Plataforma o uno que no existe: CENTER_SERVICE_TYPE_CENTER_INVALID.</summary>
    Task<CenterServicesState> GetServicesAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default);

    /// <summary>Las unidades del centro, activas o no, y la constancia de las que Plataforma ha creado o corregido. Nunca personas.</summary>
    Task<CenterUnitsState> GetUnitsAsync(PlatformAccess access, CenterId centerId, CancellationToken ct = default);

    /// <summary>Añade un servicio a petición del centro y devuelve la referencia de la petición. Ya lo tiene: CENTER_SERVICE_PRESENT.</summary>
    Task<string> AddServiceAsync(PlatformAccess access, CenterId centerId, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default);

    /// <summary>Da de baja un servicio a petición del centro y devuelve la referencia. Nunca el único (CENTER_SERVICE_LAST) ni con una unidad activa de él (CENTER_SERVICE_HAS_UNITS).</summary>
    Task<string> RemoveServiceAsync(PlatformAccess access, CenterId centerId, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default);

    /// <summary>
    /// Crea una unidad de un servicio del centro (solo con más de un servicio) y devuelve la referencia de la petición. <paramref name="unitId"/> lo genera el formulario al dibujarse: un reenvío con el mismo identificador
    /// y los mismos datos devuelve la referencia de la unidad ya creada, sin crear otra; con otros datos, IDEMPOTENCY_KEY_REUSED_WITH_DIFFERENT_REQUEST. Un código derivado del nombre recibe -2, -3… si ya existe.
    /// </summary>
    Task<string> CreateUnitAsync(
        PlatformAccess access, CenterId centerId, Guid unitId, CenterUnitData unit, CenterServiceType service, CenterServiceRequest request, CancellationToken ct = default);

    /// <summary>
    /// Qué pasa si se corrige el tipo de <b>esta</b> unidad: a qué servicio pasaría y si se puede. Lo decide la propia base con el procedimiento de corrección, dentro de una transacción que siempre se deshace: nada se
    /// escribe y no hay una segunda copia de la regla de «nunca ha tenido personas».
    /// </summary>
    Task<UnitTypeCorrectionState> GetUnitTypeCorrectionAsync(PlatformAccess access, CenterId centerId, UnitId unitId, CancellationToken ct = default);

    /// <summary>Corrige el tipo de una unidad que nunca ha tenido personas (error de alta). Sin petición del centro.</summary>
    Task CorrectUnitTypeAsync(PlatformAccess access, CenterId centerId, UnitId unitId, CenterServiceType service, CancellationToken ct = default);
}
