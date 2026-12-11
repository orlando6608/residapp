using ResidApp.Domain.Modules;
using ResidApp.Shared;

namespace ResidApp.Domain.Platform;

// Servicios y unidades de un centro vistos por Plataforma (ADR 0020, script 0127; B2 del PR B). Solo lo que Plataforma puede ver de una unidad: nombre, código, tipo, estado y fecha; nunca personas.

/// <summary>Cómo y cuándo pidió el centro un cambio de servicios (ADR 0020, punto 3): lista cerrada de canales y la hora de recepción. La referencia no se teclea: la asigna ResidApp al guardar.</summary>
public sealed record CenterServiceRequest(ModuleRequestChannel Channel, DateTimeOffset ReceivedAt);

public static class CenterServiceRequestRules
{
    public const string Invalid = "CENTER_SERVICE_REQUEST_INVALID";

    /// <summary>La misma regla que la petición de un módulo: canal elegido, hora de recepción que no sea futura ni de hace más de un año (una fecha absurda no se admite en un registro inmutable).</summary>
    public static CenterServiceRequest Validate(ModuleRequestChannel? channel, DateTimeOffset? receivedAt, DateTimeOffset now) =>
        channel is { } value && Enum.IsDefined(value) && receivedAt is { } received
        && received <= now && received >= now.AddDays(-NewCenterModuleChangeRules.MaxRequestAgeDays)
            ? new CenterServiceRequest(value, received)
            : throw new DomainValidationException(Invalid);
}

/// <summary>Un servicio del centro y si tiene alguna unidad activa de él (sí o no): con una, no se puede dar de baja.</summary>
public sealed record CenterServiceEntry(CenterServiceType Type, bool HasActiveUnits);

/// <summary>Qué recoge una línea de la constancia que Plataforma ve. La corrección del tipo de una unidad no lleva petición del centro.</summary>
public enum CenterServicesHistoryKind
{
    ServiceOrigin,
    ServiceAdded,
    ServiceRemoved,
    ServiceCorrected,
    UnitCreated,
    UnitTypeCorrected,
}

/// <summary>Una línea de la constancia de servicios o de unidades firmada por Plataforma: cuándo, qué, de qué servicio y, si la hay, la referencia de la petición del centro. Sin la cuenta de quien la firmó. <c>Legacy</c>: viene de la constancia anterior al 0126 (DPO, condición 8.3).</summary>
public sealed record CenterServicesHistoryEntry(
    DateTimeOffset At, CenterServicesHistoryKind Kind, CenterServiceType Service, string? UnitName, string? Reference, bool Legacy = false);

/// <summary>Los servicios vigentes del centro (por orden de código) y la constancia de sus altas y bajas, la más reciente primero.</summary>
public sealed record CenterServicesState(IReadOnlyList<CenterServiceEntry> Services, IReadOnlyList<CenterServicesHistoryEntry> History);

/// <summary>Una unidad del centro tal como la ve Plataforma.</summary>
public sealed record PlatformUnitEntry(UnitId UnitId, string Code, string Name, CenterServiceType Type, bool Active, DateTimeOffset Since);

/// <summary>Las unidades del centro (activas o no) y la constancia de las que ha creado o corregido Plataforma.</summary>
public sealed record CenterUnitsState(IReadOnlyList<PlatformUnitEntry> Units, IReadOnlyList<CenterServicesHistoryEntry> History);

/// <summary>Por qué una unidad no admite cambiar su tipo, dicho solo como categoría cerrada (nunca qué personas ni cuántas).</summary>
public enum UnitTypeCorrectionBlock
{
    None,
    HasHadPeople,
    HasRooms,
}

/// <summary>Lo que se sabe al abrir la corrección de <b>una</b> unidad: el servicio al que pasaría y si se puede (ADR 0020, punto 6: nunca como columna de una lista).</summary>
public sealed record UnitTypeCorrectionState(PlatformUnitEntry Unit, CenterServiceType Target, UnitTypeCorrectionBlock Block);
