using ResidApp.Domain.Platform;
using ResidApp.Domain.Scheduling;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Un residente con asignación vigente para un ámbito de perfil Auxiliar (AUX-01). UnitId viaja
/// aquí (y no solo UnitName) porque los cierres cotidianos (AUX-04/AUX-05, grupo A2) necesitan la unidad
/// real para dejar constancia de dónde se registró el cierre. CerradoHoy sustituye al placeholder fijo
/// "Pendiente" del grupo A1, ahora que existe la tabla de cierres cotidianos. AusenciaTemporal: Administración tiene suspendida su
/// atención por un ingreso; no le corresponde cierre y no se registra nada sobre él (CJ, 2026-12-30). Desde el script 0148, CerradoHoy dice si tiene cierre en
/// el turno del día que se mira (el centro los tiene marcados y su unidad es de residencia) o, si no, en el día del centro.</summary>
public sealed record AssignedResidentSummary(
    ResidentId ResidentId, string DisplayName, UnitId UnitId, string? UnitName, bool TieneBasalVigente, bool CerradoHoy,
    string? RoomName = null, string? PlaceName = null, DateTimeOffset? PhotoUpdatedAt = null, CenterServiceType? Service = null,
    bool AusenciaTemporal = false)
{
    /// <summary>La unidad con la habitación y la plaza actuales, si las tiene (script 0029).</summary>
    public string LocationLabel => ResidentLocationLabel.Format(UnitName, RoomName, PlaceName, Service);
}

/// <summary>
/// A diferencia de IAuthorizationEvidenceProvider (evidencia para un ResidentId ya conocido, pensada para
/// Create/Read/Sign de un único residente), este puerto descubre el conjunto completo de residentes con
/// ambitos_perfil_residente vigente para un ámbito de perfil, dentro de las unidades que ese ámbito tiene
/// concedidas — la definición de "residente asignado" del vertical Auxiliar
/// (docs/flujos-clinicos/registro-cotidiano-auxiliar.md).
/// </summary>
public interface IAssignedResidentDirectory
{
    Task<IReadOnlyList<AssignedResidentSummary>> ListAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default);

    /// <summary>Lo mismo, mirando el cierre de ese turno del día (script 0148) en las unidades de residencia; las de Centro de Día siguen por día. Sin turno, por día.
    /// Lleva implementación por defecto para que los dobles de las pruebas, que no saben de turnos, sigan valiendo tal cual.</summary>
    Task<IReadOnlyList<AssignedResidentSummary>> ListAsync(Guid profileScopeId, CenterId centerId, DayShiftOccurrence? shift, CancellationToken ct = default) =>
        ListAsync(profileScopeId, centerId, ct);
}
