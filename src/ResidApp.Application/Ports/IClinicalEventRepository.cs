using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Traduce el registro de un evento observado directamente por Enfermería (ENF-16), en su alcance
/// mínimo: solo registrar y guardar, sin bandeja ni valoración todavía (grupos E4/E5, pendientes).
/// Classification reutiliza DailyChangeClassification (Ordinario/Prioritario): mismo catálogo cerrado que
/// ya usa AUX-10 para clasificar un cambio, no un catálogo nuevo. Profile es el perfil que lo registra:
/// Enfermería (ENF-16) o Medicina (MED-18), cuyo evento nace ya en valoración médica. PreviousEventId es el episodio desde el que se registra, por otra urgencia después de
/// volver (script 0149): quedan enlazados; si ya no tiene una vuelta vigente, no se guarda nada (LINKED_EVENT_NOT_APPLICABLE).</summary>
public sealed record RegisterClinicalEventInput(
    AccountId AccountId, CenterId CenterId, UnitId UnitId, ResidentId ResidentId,
    string Observation, DailyChangeClassification Classification, string? ClinicalData, Guid OperationId,
    SystemProfile Profile = SystemProfile.Enfermeria, Guid? PreviousEventId = null);

public sealed record ClinicalEventResult(Guid EventId, DateTimeOffset OccurredAt);

/// <summary>ENF-16 y MED-18: registro idempotente de un evento clínico propio de Enfermería o de Medicina.</summary>
public interface IClinicalEventRepository
{
    Task<ClinicalEventResult> RegisterAsync(RegisterClinicalEventInput input, CancellationToken ct = default);

    /// <summary>Si esa operación de registro de la cuenta ya se guardó. Distingue el reenvío de un formulario guardado de un registro que nunca se hizo.</summary>
    Task<bool> WasRegisteredAsync(AccountId accountId, CenterId centerId, Guid operationId, CancellationToken ct = default);
}
