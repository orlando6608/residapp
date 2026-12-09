using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Un residente dentro del ámbito de un perfil Enfermería (ENF-17). A diferencia de
/// AssignedResidentSummary (Auxiliar, que exige siempre una fila en ambitos_perfil_residente),
/// Enfermería sigue la regla de "ámbito por defecto" ya usada en SqlAuthorizationEvidenceProvider: sin
/// ninguna restricción explícita, todos los residentes ubicados en las unidades concedidas son visibles;
/// si existe al menos una restricción, solo esos residentes lo son.</summary>
public sealed record ScopeResidentSummary(
    ResidentId ResidentId, string DisplayName, UnitId UnitId, string? UnitName, bool TieneBasalVigente,
    string? RoomName = null, string? PlaceName = null, DateTimeOffset? PhotoUpdatedAt = null, CenterServiceType? Service = null)
{
    /// <summary>La unidad con la habitación y la plaza actuales, si las tiene (script 0029).</summary>
    public string LocationLabel => ResidentLocationLabel.Format(UnitName, RoomName, PlaceName, Service);
}

/// <summary>Texto de ubicación actual de un residente para las pantallas de Enfermería, Medicina, Auxiliar y Administración: «Unidad ·
/// Habitación · Plaza». Sin habitación lo dice («Sin habitación asignada», estudio de mercado R2), para que el hueco no pase desapercibido;
/// la plaza se omite si no consta.</summary>
public static class ResidentLocationLabel
{
    public const string WithoutRoom = "Sin habitación asignada";

    public static string Format(string? unitName, string? roomName, string? placeName) =>
        Format(unitName, roomName, placeName, ResidApp.Domain.Platform.CurrentCenterService.IsDayCenter);

    /// <summary>Según el servicio de la unidad de la persona (ADR 0020, punto 20); sin él, según el centro.</summary>
    public static string Format(string? unitName, string? roomName, string? placeName, ResidApp.Domain.Platform.CenterServiceType? service) =>
        Format(unitName, roomName, placeName, !ResidApp.Domain.Platform.CenterVocabulary.HasRooms(service));

    /// <summary>En un Centro de Día no hay habitaciones: no se avisa de que falta una (ADR 0017, fase 2); si algún día consta una, se muestra.</summary>
    public static string Format(string? unitName, string? roomName, string? placeName, bool dayCenter) =>
        string.Join(" · ", new[] { unitName ?? "Sin unidad", string.IsNullOrEmpty(roomName) ? (dayCenter ? null : WithoutRoom) : roomName, placeName }
            .Where(part => !string.IsNullOrEmpty(part)));
}

/// <summary>
/// Descubre el conjunto de residentes visibles para un ámbito de perfil Enfermería (ENF-17), aplicando el
/// mismo criterio "ámbito por defecto o restringido" que SqlAuthorizationEvidenceProvider aplica para un
/// único residente — para que "aparece en mi lista" y "puedo abrirlo" sean siempre la misma cosa.
/// </summary>
public interface IEnfermeriaResidentDirectory
{
    Task<IReadOnlyList<ScopeResidentSummary>> ListAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default);

    /// <summary>ADM-08 (0022, 0044): los contactos urgentes vigentes de un residente que el caso de uso ya ha comprobado que está en
    /// el ámbito (FindEmergencyContact), en el orden en que se designaron; vacío si no tiene.</summary>
    Task<ResidentEmergencyContacts> FindEmergencyContactAsync(CenterId centerId, ResidentId residentId, CancellationToken ct = default);
}

/// <summary>ADM-08 (0022): el contacto urgente designado por Administración, tal como lo leen Enfermería y Medicina (la
/// matriz les da lectura): nombre, relación y teléfono, sin correo.</summary>
public sealed record EmergencyContactSummary(string DisplayName, string Relationship, string Phone);

/// <summary>Los contactos urgentes vigentes de un residente y, si consta que no tiene ninguno, el motivo (script 0050, «sin familia conocida»).
/// NoContactReason es null si tiene contacto, o si no tiene y nunca se anotó un motivo (los residentes anteriores al 0050).</summary>
public sealed record ResidentEmergencyContacts(IReadOnlyList<EmergencyContactSummary> Contacts, string? NoContactReason = null);
