using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Una anotación de la vuelta de Urgencias (script 0147): el registro, una corrección o la anulación. Content es null en la anulación y en todo lo
/// anulado por residente equivocado, cuyo texto ni siquiera se lee (dpo-residapp, 2027-01-02).</summary>
public sealed record ReturnEntry<TContent>(
    bool Voided, EmergencyReturnAmendmentReason? Reason, TContent? Content, SystemProfile Profile, bool ByCurrentAccount, DateTimeOffset RecordedAt)
    where TContent : class;

/// <summary>Un registro con sus correcciones y su anulación, del más antiguo al más reciente. Vale el último, si no es una anulación.</summary>
public sealed record ReturnChain<TContent>(Guid RecordId, IReadOnlyList<ReturnEntry<TContent>> Entries) where TContent : class
{
    private ReturnEntry<TContent> Last => Entries[^1];

    public ReturnEntry<TContent>? Current => Last.Voided ? null : Last;

    public ReturnEntry<TContent>? Void => Last.Voided ? Last : null;

    public bool WrongResident => Void?.Reason == EmergencyReturnAmendmentReason.ResidenteEquivocado;

    /// <summary>Lo último que se escribió, aunque después se anulara; null si se anuló por residente equivocado, que ya no se lee.</summary>
    public TContent? LastContent => Entries.LastOrDefault(e => !e.Voided)?.Content;

    /// <summary>Quién hizo el registro: una valoración solo la corrige su autor.</summary>
    public bool AuthoredByCurrentAccount => Entries[0].ByCurrentAccount;
}

/// <summary>Cómo terminó un pendiente (Result) o su anulación (Reason).</summary>
public sealed record ReturnPendingClosure(
    ReturnPendingOutcome Outcome, EmergencyReturnAmendmentReason? Reason, string? Note, SystemProfile Profile, bool ByCurrentAccount, DateTimeOffset RecordedAt);

/// <summary>Un pendiente de la vuelta. Un pendiente ya resuelto también se puede anular: entonces lleva las dos cosas. Item es null si se anuló por residente equivocado.</summary>
public sealed record ReturnPendingDetail(
    Guid Id, ReturnPendingItem? Item, SystemProfile Profile, bool ByCurrentAccount, DateTimeOffset RecordedAt, ReturnPendingClosure? Result, ReturnPendingClosure? Void)
{
    public bool IsOpen => Result is null && Void is null;

    public bool WrongResident => Void?.Reason == EmergencyReturnAmendmentReason.ResidenteEquivocado;
}

/// <summary>Todo lo anotado sobre la vuelta de Urgencias de un episodio, del más antiguo al más reciente. Se lee con el informe de derivación, así que si no se
/// puede leer falla el detalle entero: un pendiente sin leer no puede parecer resuelto.</summary>
public sealed record EmergencyReturnDetail(
    IReadOnlyList<ReturnChain<EmergencyReturn>> Returns, IReadOnlyList<ReturnChain<ReturnAssessment>> Assessments, IReadOnlyList<ReturnPendingDetail> Pendings)
{
    public static readonly EmergencyReturnDetail None = new([], [], []);

    /// <summary>La vuelta vigente: solo puede haber una.</summary>
    public ReturnChain<EmergencyReturn>? Current => Returns.LastOrDefault(r => r.Current is not null);

    public IReadOnlyList<ReturnPendingDetail> OpenPendings => [.. Pendings.Where(p => p.IsOpen)];

    public bool Any => Returns.Count > 0 || Assessments.Count > 0 || Pendings.Count > 0;

    /// <summary>La anulación que tiene ya una anotación de este episodio; null si no la tiene o la anotación no es suya.</summary>
    public EmergencyReturnAmendmentReason? VoidReason(ReturnNoteKind kind, Guid recordId) => kind switch
    {
        ReturnNoteKind.Vuelta => Returns.SingleOrDefault(r => r.RecordId == recordId)?.Void?.Reason,
        ReturnNoteKind.Valoracion => Assessments.SingleOrDefault(a => a.RecordId == recordId)?.Void?.Reason,
        _ => Pendings.SingleOrDefault(p => p.Id == recordId)?.Void?.Reason,
    };
}

/// <summary>Una vuelta que registró Enfermería en un episodio que lleva Medicina y que Medicina no ha revisado.</summary>
public sealed record UnreviewedReturn(Guid EventId, ResidentId ResidentId, string ResidentDisplayName, string? UnitName, DateTimeOffset ArrivedAt);

/// <summary>Un pendiente abierto del perfil que consulta. Sin lo que falta: el texto se lee dentro del episodio (dpo-residapp, condición 11).</summary>
public sealed record OpenReturnPending(
    Guid EventId, ResidentId ResidentId, string ResidentDisplayName, string? UnitName, DateOnly DueDate, TimeOnly? DueTime);

/// <summary>Los avisos del Inicio sobre la vuelta de Urgencias; los pendientes, por orden de vencimiento.</summary>
public sealed record EmergencyReturnNotices(IReadOnlyList<UnreviewedReturn> Unreviewed, IReadOnlyList<OpenReturnPending> Pendings);

/// <summary>El otro episodio de un enlace (script 0149), con lo que hace falta para decidir si se abre. ReturnedAt es null si se anuló la vuelta. Unresolved y Pendings solo
/// se rellenan en el anterior: lo que queda por hacer allí, que no pasa solo al nuevo.</summary>
public sealed record LinkedEventSummary(
    Guid EventId, DateTimeOffset RegisteredAt, ClinicalEventStatus Status, DateTimeOffset? ReferredAt, string? ReferralReason, DateTimeOffset? ReturnedAt,
    IReadOnlyList<MedicalIndicationSummary> Unresolved, IReadOnlyList<ReturnPendingItem> Pendings);

/// <summary>Un enlace visto desde un episodio. Visible es null si el perfil no puede ver el otro: entonces solo se sabe que existe, sin fecha, estado ni identificador
/// (dpo-residapp, 2027-01-02, condición 26).</summary>
public sealed record LinkedEvent(LinkedEventSummary? Visible);

/// <summary>El episodio desde el que se registró este, si lo hay, y los que se han registrado desde él, del más antiguo al más reciente.</summary>
public sealed record LinkedEvents(LinkedEvent? Previous, IReadOnlyList<LinkedEvent> Later);

/// <summary>Quién escribe, sobre qué episodio y con qué revisión lo vio.</summary>
public sealed record EmergencyReturnWrite(AccountId AccountId, SystemProfile Profile, CenterId CenterId, Guid EventId, int ExpectedRevision);

/// <summary>
/// Vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149). Cada operación bloquea el episodio, exige su revisión y la avanza en 1, y deja una fila de auditoría
/// sin texto por cada cosa escrita, todo en la misma transacción. Nada se cambia ni se borra: corregir y anular añaden filas. Con el episodio cerrado, o
/// sobre algo ya anulado por otro motivo, solo se puede anular por residente equivocado, y el episodio no cambia. Devuelven la revisión del episodio.
/// </summary>
public interface IEmergencyReturnRepository
{
    /// <summary>Los avisos del Inicio, con la misma regla de ámbito que las bandejas: Medicina no ve los episodios que no se le han escalado.</summary>
    Task<EmergencyReturnNotices> ListNoticesAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default);

    /// <summary>Registra la vuelta y, si la hay, su primera valoración. Saca el episodio del protocolo urgente a la valoración del perfil que lo llevaba.</summary>
    Task<int> RegisterAsync(EmergencyReturnWrite write, EmergencyReturn content, ReturnAssessment? assessment, CancellationToken ct = default);

    Task<int> CorrectAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturn content, CancellationToken ct = default);

    /// <summary>Con includeRest anula también las valoraciones, los pendientes y las marcas «Realizada en el hospital» vigentes. Si después nadie ha hecho nada, el episodio
    /// regresa al protocolo urgente, salvo que ya tenga otro enlazado.</summary>
    Task<int> VoidAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturnAmendmentReason reason, bool includeRest, CancellationToken ct = default);

    Task<int> AddAssessmentAsync(EmergencyReturnWrite write, ReturnAssessment content, CancellationToken ct = default);

    /// <summary>Solo su autor.</summary>
    Task<int> CorrectAssessmentAsync(EmergencyReturnWrite write, Guid recordId, ReturnAssessment content, CancellationToken ct = default);

    Task<int> VoidAssessmentAsync(EmergencyReturnWrite write, Guid recordId, EmergencyReturnAmendmentReason reason, CancellationToken ct = default);

    /// <summary>Un pendiente para Medicina exige que Medicina vea el episodio (escalado o suyo): RETURN_PENDING_NEEDS_ESCALATION.</summary>
    Task<int> AddPendingAsync(EmergencyReturnWrite write, ReturnPendingItem item, CancellationToken ct = default);

    Task<int> ResolvePendingAsync(EmergencyReturnWrite write, Guid pendingId, ReturnPendingResult result, CancellationToken ct = default);

    Task<int> VoidPendingAsync(EmergencyReturnWrite write, Guid pendingId, EmergencyReturnAmendmentReason reason, CancellationToken ct = default);

    /// <summary>Da por hecha en el hospital una indicación ya leída y anterior a la derivación: pasa a realizada y queda la marca con su fuente. Solo Enfermería.</summary>
    Task<int> MarkDoneInHospitalAsync(EmergencyReturnWrite write, Guid indicationId, HospitalTest content, CancellationToken ct = default);

    /// <summary>Anula la marca vigente. Con el episodio abierto la indicación vuelve a estar pendiente («Leída»); cerrado, no cambia nada más, y la pantalla dice que no
    /// consta que se hiciera. Solo Enfermería; quien anula la vuelta entera la anula con includeRest.</summary>
    Task<int> VoidHospitalMarkAsync(EmergencyReturnWrite write, Guid indicationId, CancellationToken ct = default);
}
