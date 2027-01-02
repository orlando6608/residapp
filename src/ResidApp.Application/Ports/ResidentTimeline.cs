using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Las tres clases de anotación de la vuelta de Urgencias que se pueden anular.</summary>
public enum ReturnNoteKind
{
    Vuelta,
    Valoracion,
    Pendiente,
}

/// <summary>Qué fue de una anotación de la vuelta: si es una corrección, y si después se corrigió (entonces está «Sustituida») o se anuló.</summary>
public sealed record ReturnNoteMarks(bool Correction, bool CorrectedLater, bool VoidedLater);

/// <summary>Otro episodio enlazado con este: Later, si se registró desde este; si no, es el anterior. RegisteredAt es null si quien consulta no puede verlo.</summary>
public sealed record TimelineLink(bool Later, DateTimeOffset? RegisteredAt);

/// <summary>
/// HIS-02 (ENF-04, MED-03, MED-24): un hito de la línea temporal del residente, con su texto. Solo lectura. At es
/// cuándo se registró; EventId, el evento al que pertenece (null en los hitos del residente: basal y ubicación);
/// Profile, el perfil que lo hizo (las cuentas no tienen nombre). Cada tipo de hito lleva sus propios campos.
/// </summary>
public abstract record TimelineEntry(DateTimeOffset At, Guid? EventId, SystemProfile? Profile)
{
    /// <summary>El nombre visible de la cuenta que lo hizo, solo en la lectura auditada de Dirección que lo pide (DIR-15) y solo en
    /// los hitos que tienen autor de cuenta (valoraciones guardadas, correcciones y rectificaciones); null si no se pidió o la cuenta no tiene nombre.</summary>
    public string? AuthorName { get; init; }

    /// <summary>El hito es de un episodio cerrado en la unidad anterior del residente, abierto con la petición del historial tras un traslado (0077).</summary>
    public bool FromPreviousUnit { get; init; }

    public sealed record EventRegistered(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, ClinicalEventOrigin Origin, DailyChangeClassification Classification,
        string? Observation, IReadOnlyList<DailyChangeAreaCode> Areas) : TimelineEntry(At, EventId, Profile)
    {
        /// <summary>Los episodios enlazados con este (script 0149); vacío si no los hay.</summary>
        public IReadOnlyList<TimelineLink> Links { get; init; } = [];
    }

    public sealed record NursingAssessmentSaved(DateTimeOffset At, Guid? EventId, NursingAssessmentContent Content)
        : TimelineEntry(At, EventId, SystemProfile.Enfermeria);

    public sealed record MedicalAssessmentSaved(DateTimeOffset At, Guid? EventId, MedicalAssessmentContent Content)
        : TimelineEntry(At, EventId, SystemProfile.Medicina);

    /// <summary>COR-01: versión corregida por su autor dentro de la ventana, con el motivo.</summary>
    public sealed record NursingAssessmentCorrected(DateTimeOffset At, Guid? EventId, NursingAssessmentContent Content, string Reason)
        : TimelineEntry(At, EventId, SystemProfile.Enfermeria);

    public sealed record MedicalAssessmentCorrected(DateTimeOffset At, Guid? EventId, MedicalAssessmentContent Content, string Reason)
        : TimelineEntry(At, EventId, SystemProfile.Medicina);

    /// <summary>COR-02: rectificación añadida a la valoración de Profile, fuera de la ventana.</summary>
    public sealed record AssessmentRectified(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string Text, string Reason)
        : TimelineEntry(At, EventId, Profile);

    public sealed record Escalated(DateTimeOffset At, Guid? EventId, string Reason) : TimelineEntry(At, EventId, SystemProfile.Enfermeria);

    public sealed record IndicationIssued(
        DateTimeOffset At, Guid? EventId, string Text, DateOnly? DueDate, string? Criterion, string? AdditionalInformation, TimeOnly? DueTime = null)
        : TimelineEntry(At, EventId, SystemProfile.Medicina);

    public sealed record IndicationRead(DateTimeOffset At, Guid? EventId, string Text) : TimelineEntry(At, EventId, SystemProfile.Enfermeria);

    public sealed record IndicationResolved(DateTimeOffset At, Guid? EventId, string Text, MedicalIndicationStatus Status, string? Incident)
        : TimelineEntry(At, EventId, SystemProfile.Enfermeria);

    /// <summary>Una indicación dada por hecha en el hospital (script 0149). Sustituye a su IndicationResolved: es la misma resolución, con su fuente.</summary>
    public sealed record IndicationDoneInHospital(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string Text, HospitalTest Test, bool VoidedLater) : TimelineEntry(At, EventId, Profile);

    /// <summary>La anulación de esa marca: quién la anotó y cuándo.</summary>
    public sealed record HospitalMarkVoided(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string Text, SystemProfile RecordedBy, DateTimeOffset RecordedAt) : TimelineEntry(At, EventId, Profile);

    /// <summary>Seguimiento de Enfermería (Notes = indicaciones de continuidad) o médico (Notes = objetivo).</summary>
    public sealed record FollowUpStarted(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, DateOnly? DueDate, string? Criterion, string? Notes, TimeOnly? DueTime = null)
        : TimelineEntry(At, EventId, Profile);

    public sealed record FollowUpActionRecorded(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, FollowUpActionType Type, string? Text, DateOnly? DueDate,
        string? Criterion, string? IncomingTeam, TimeOnly? DueTime = null) : TimelineEntry(At, EventId, Profile);

    public sealed record UrgentProtocolActivated(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string? Note)
        : TimelineEntry(At, EventId, Profile);

    public sealed record UrgentProtocolEntryRecorded(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, UrgentProtocolEntryType Type, string? Text, string? Service,
        DateTimeOffset? ContactedAt) : TimelineEntry(At, EventId, Profile);

    public sealed record ReferralSigned(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string Reason)
        : TimelineEntry(At, EventId, Profile);

    /// <summary>La vuelta de Urgencias anotada en el episodio, o una corrección de lo anotado (script 0147).</summary>
    public sealed record EmergencyReturnRecorded(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, EmergencyReturn Content, ReturnNoteMarks Marks)
        : TimelineEntry(At, EventId, Profile);

    public sealed record ReturnAssessmentRecorded(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, ReturnAssessment Content, ReturnNoteMarks Marks)
        : TimelineEntry(At, EventId, Profile);

    public sealed record ReturnPendingOpened(DateTimeOffset At, Guid? EventId, SystemProfile? Profile, ReturnPendingItem Item, bool VoidedLater)
        : TimelineEntry(At, EventId, Profile);

    public sealed record ReturnPendingResolved(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string What, ReturnPendingOutcome Outcome, string? Note, bool VoidedLater)
        : TimelineEntry(At, EventId, Profile);

    /// <summary>La anulación de una anotación de la vuelta: qué era, quién la hizo y cuándo. Con «Residente equivocado» es lo único que queda a la vista.</summary>
    public sealed record ReturnNoteVoided(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, ReturnNoteKind Kind, EmergencyReturnAmendmentReason? Reason, SystemProfile RecordedBy,
        DateTimeOffset RecordedAt) : TimelineEntry(At, EventId, Profile);

    public sealed record FamilyCallAttempted(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, string Contact, DateTimeOffset CalledAt, FamilyCallResult Result,
        string? Note) : TimelineEntry(At, EventId, Profile);

    /// <summary>Text null: se corrigió después, antes de publicarse. La familia no lo leyó, y no se enseña (decisión de Orlando, 2026-12-25): puede llevar el error que se corrigió.</summary>
    public sealed record FamilyCommunicationPrepared(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, FamilyCommunicationType Type, string? Text)
        : TimelineEntry(At, EventId, Profile);

    /// <summary>Una corrección de la comunicación antes de publicarse (0049). Text null: hubo otra corrección después.</summary>
    public sealed record FamilyCommunicationCorrected(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, FamilyCommunicationType Type, string? Text)
        : TimelineEntry(At, EventId, Profile);

    /// <summary>Un cierre que hizo el sistema (ClosedBySystem) no lleva perfil: no lo cerró Enfermería ni Medicina.</summary>
    public sealed record EventClosed(
        DateTimeOffset At, Guid? EventId, SystemProfile? Profile, FamilyCommunicationDecision Decision, SystemClosureReason? ClosedBySystem = null)
        : TimelineEntry(At, EventId, Profile);

    public sealed record BaselineSigned(
        DateTimeOffset At, SystemProfile? Profile, int VersionNumber, BaselineReason Reason, int BarthelTotal)
        : TimelineEntry(At, null, Profile);

    public sealed record LocationStarted(DateTimeOffset At, string? UnitName) : TimelineEntry(At, null, null);
}
