using ResidApp.Application.Authorization;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Baseline.Catalogs;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>Traduce SignBaselineDraftInput de db/repositories/baseline-repository.ts. ExpectedDraftRevision
/// implementa la concurrencia optimista equivalente a expectedDraftRevision del TS original.</summary>
public sealed record SignBaselineDraftInput(
    AccountId AccountId, SystemProfile ActiveProfile, CenterId CenterId, UnitId UnitId,
    ResidentId ResidentId, BaselineDraftId DraftId, int ExpectedDraftRevision, Guid OperationId);

/// <summary>Traduce SignBaselineDraftResult de baseline-repository.ts.</summary>
public sealed record SignBaselineDraftResult(BaselineVersionId BaselineVersionId, int VersionNumber);

/// <summary>Traduce ClinicalDirectionReadInput de db/repositories/audit-repository.ts. OperationId es una
/// desviación deliberada del original (que no lo tenía): el esquema SQL ya reservaba 'CLINICAL_DETAIL_READ'
/// como action_code válido en idempotency_operations sin que ningún código lo usara — un reintento desde
/// una tablet con cobertura inestable duplicaba la fila de auditoría. Ver
/// docs/decisiones-arquitectura/directrices-pwa-movil.md, punto 4. ProfileScopeId es el ámbito activo del que lee (la
/// declaración vale solo para él). Con ReuseDeclarationId la lectura se ampara en esa declaración vigente (su finalidad y su
/// justificación son las que se auditan); sin ella se crea una declaración nueva con Purpose y Justification, cuyo id es el
/// OperationId, y DeclarationMinutes es lo que dura. Repetir una operación exige que su declaración siga vigente; durante RetryMinutes es un
/// reintento y no deja otra fila, y después es otro acceso (Orlando, 2026-12-26). RepeatOnly: solo repite una operación ya hecha, nunca empieza otra (la
/// dirección de un resultado, que cualquiera puede escribir o enlazar). Part: qué parte se pide de una línea temporal larga; otra parte es otra operación.</summary>
public sealed record ClinicalDirectionReadInput(
    AccountId AccountId, CenterId CenterId, UnitId UnitId, ResidentId ResidentId,
    ClinicalResourceType ResourceType, ClinicalDetailAccessPurpose Purpose, Guid OperationId,
    Guid ProfileScopeId, string Justification, Guid? ReuseDeclarationId, int DeclarationMinutes, int RetryMinutes = 2,
    bool RepeatOnly = false, string? Part = null);

/// <summary>Declaración de acceso clínico vigente de una cuenta para un residente (CJ, 2026-10-06): finalidad y
/// justificación declaradas una vez y válidas hasta ExpiresAt para todas las pantallas clínicas de ese residente.</summary>
public sealed record ClinicalAccessDeclaration(
    Guid Id, ClinicalDetailAccessPurpose Purpose, string Justification, DateTimeOffset ExpiresAt);

/// <summary>Traduce AuditedBaselineHeader de audit-repository.ts.</summary>
public sealed record AuditedBaselineHeader(BaselineVersionId Id, int VersionNumber, BaselineReason ReasonCode, DateTimeOffset SignedAt);

/// <summary>DIR-05, DIR-06 y DIR-07: lo que recibe Dirección Clínica de una lectura auditada, solo después de escrita su auditoría.
/// Content (las nueve áreas y el Barthel) viene al leer el basal vigente; el historial de basal devuelve únicamente las cabeceras;
/// Timeline y ClosedEvents vienen con sus tipos de recurso (entonces no hay cabeceras).</summary>
public sealed record DirectionBaselineRead(
    IReadOnlyList<AuditedBaselineHeader> Headers, BaselineVersionDetail? Content,
    IReadOnlyList<TimelineEntry>? Timeline = null, IReadOnlyList<ClosedEventSummary>? ClosedEvents = null,
    ResidentAmendmentHistory? Amendments = null, ClinicalTraceabilityPage? Traceability = null,
    IReadOnlyList<DirectionReferralReport>? ReferralReports = null);

/// <summary>DIR-12: un informe de derivación firmado de un evento del residente (sin su contenido: el PDF se descarga aparte, con su auditoría).
/// SignerName es el nombre visible de la cuenta que firmó, null si no tiene.</summary>
public sealed record DirectionReferralReport(
    Guid EventId, DateTimeOffset EventRegisteredAt, DateTimeOffset SignedAt, SystemProfile SignerProfile, string? SignerName);

/// <summary>Entrada de la lectura resumida del basal vigente para el cuidado cotidiano (AUX-03/ENF-20/MED-21):
/// no lleva OperationId porque, a diferencia de ClinicalDirectionReadInput, no escribe ningún evento de
/// auditoría — ResidentBaselinePolicy.AuthorizeBaselineCurrentRead permite esta lectura a Auxiliar,
/// Enfermería y Medicina sin esa obligación.</summary>
public sealed record ReadCurrentBaselineSummaryInput(CenterId CenterId, ResidentId ResidentId);

/// <summary>Quién pregunta (la cuenta que creó el borrador), por qué residente y desde cuándo mira.</summary>
public sealed record DraftCancelledNoticeInput(AccountId AccountId, CenterId CenterId, ResidentId ResidentId, DateTimeOffset Since);

/// <summary>Aviso a quien creó un borrador de basal que otra persona canceló al trasladar al residente de unidad: solo cuándo. No lleva el contenido del
/// borrador ni quién trasladó.</summary>
/// <summary>CreatorAbsent: lo canceló otra persona porque desde la cuenta que lo creó ya no se podía firmar (0138); si no, un traslado.</summary>
public sealed record DraftCancelledNotice(DateTimeOffset CancelledAt, bool CreatorAbsent = false);

/// <summary>Una de las nueve áreas del basal vigente, ya deserializada a su tipo de dominio (nunca el
/// Barthel detallado por ítem: eso está fuera del alcance de esta lectura, ver AUX-03).</summary>
public sealed record BaselineAreaSummary(
    BaselineArea AreaCode, IBaselineAreaAnswer Answer, string? Observation, CopiedBaselineInformation? Copied = null, BaselineRecordedBy? RecordedBy = null);

/// <summary>Quién anotó una parte del basal y cuándo: solo el perfil, como en el resto del historial clínico. En lo copiado es quien lo anotó entonces, no quien firma.</summary>
public sealed record BaselineRecordedBy(SystemProfile Profile, DateTimeOffset At);

/// <summary>De dónde sale un área que la reevaluación copió del basal anterior y nadie volvió a guardar: conserva su fuente y su fecha, porque las del borrador son de lo que se cambia
/// (CJ, 2026-12-17). Null si el área se anotó en este mismo basal.</summary>
public sealed record CopiedBaselineInformation(InformationSourceCode Source, string? SourceOtherText, DateOnly Date);

/// <summary>Resumen del basal vigente: las nueve áreas y el total de Barthel, sin versiones históricas,
/// borradores, respuestas detalladas de Barthel, aportaciones, firma ni corrección (AUX-03).</summary>
public sealed record CurrentBaselineSummary(
    BaselineVersionId Id, int VersionNumber, BaselineReason ReasonCode, DateTimeOffset SignedAt,
    IReadOnlyList<BaselineAreaSummary> Areas, int BarthelTotal);

/// <summary>Entrada de ENF-19/ENF-20 "crear borrador": los campos comunes de versión se exigen desde la
/// creación (no hay un paso posterior para editarlos en este alcance), así que viajan aquí en vez de como
/// una actualización separada del borrador.</summary>
public sealed record CreateBaselineDraftInput(
    AccountId AccountId, SystemProfile ActiveProfile, CenterId CenterId, UnitId UnitId, ResidentId ResidentId,
    BaselineReason ReasonCode, InformationSourceCode CommonInformationSourceCode, string? CommonInformationSourceOtherText,
    DateOnly CommonInformationDate, Guid OperationId);

/// <summary>CopiedFromVersionNumber: la versión vigente de la que se copió el borrador, o null si el residente no tenía basal y empieza en blanco.</summary>
public sealed record CreateBaselineDraftResult(BaselineDraftId DraftId, int DraftRevision, int? CopiedFromVersionNumber = null);

/// <summary>Quién pide el borrador activo de un residente (esta cuenta, con este perfil). LoadOwnedDraftAsync, SaveAreaAsync y SaveBarthelAsync aceptan también el borrador
/// de otra persona si tiene el permiso que haría falta para crearlo, en su unidad: es aportar (CJ, 2026-12-17, 1.2; Orlando, 2026-12-18). Cancelarlo y firmarlo
/// siguen siendo solo de quien lo creó, con el mismo perfil.</summary>
public sealed record OwnedActiveDraftInput(AccountId AccountId, SystemProfile ActiveProfile, CenterId CenterId, ResidentId ResidentId);

/// <summary>Una parte del borrador que guardó otra persona (otra cuenta, u otro perfil de la misma cuenta) que quien lo creó: su nombre, su perfil y cuándo. Solo la
/// ve quien creó el borrador, antes de firmar; la versión firmada enseña solo el perfil y la fecha (Orlando, 2026-12-18, con la lectura de dpo-residapp).</summary>
public sealed record BaselineContribution(string Name, SystemProfile Profile, DateTimeOffset At);

public sealed record BaselineDraftAreaDetail(
    BaselineArea AreaCode, IBaselineAreaAnswer Answer, string? Observation, DateTimeOffset RecordedAt, BaselineRecordedBy RecordedBy, CopiedBaselineInformation? Copied = null,
    BaselineContribution? ContributedBy = null);

/// <summary>IsCopied: viene del basal anterior y nadie lo ha vuelto a guardar en este borrador, así que AssessmentDate es la de entonces.</summary>
public sealed record BaselineDraftBarthelDetail(
    DateOnly? AssessmentDate, int? TotalScore, IReadOnlyList<BarthelItem> Items, DateTimeOffset? RecordedAt, bool IsCopied = false, BaselineRecordedBy? RecordedBy = null,
    BaselineContribution? ContributedBy = null);

/// <summary>Estado completo del borrador activo (ENF-20/ENF-21/ENF-22): las áreas ya completadas
/// (nunca las 9 rellenas de null — el llamador decide cómo mostrar las que faltan) y el Barthel si ya
/// tiene fecha y algún ítem. IsOwn: lo creó quien lo pide, con este perfil; si no, lo pide para aportar y no lleva ningún nombre.</summary>
public sealed record BaselineDraftDetail(
    BaselineDraftId Id, ResidentId ResidentId, int DraftRevision, BaselineReason ReasonCode,
    InformationSourceCode CommonInformationSourceCode, string? CommonInformationSourceOtherText, DateOnly CommonInformationDate,
    DateTimeOffset CreatedAt, IReadOnlyList<BaselineDraftAreaDetail> Areas, BaselineDraftBarthelDetail Barthel, bool IsOwn = true, SystemProfile? CreatedByProfile = null,
    bool CreatorCanSign = true);

/// <summary>SeenRecordedAt: cuándo se había guardado esa área al abrir el formulario (UTC; null si aún no lo estaba). Si ahora es otra, alguien la ha guardado mientras
/// tanto y no se pisa (BASELINE_DRAFT_PART_CHANGED). CheckSeen falso: no se comprueba (llamadas sin formulario o pantallas abiertas antes de este cambio).</summary>
public sealed record SaveBaselineDraftAreaInput(
    OwnedActiveDraftInput Owner, BaselineArea AreaCode, IBaselineAreaAnswer Answer, string? Observation, bool CheckSeen = false, DateTimeOffset? SeenRecordedAt = null);

/// <summary>SeenRecordedAt y CheckSeen: como en SaveBaselineDraftAreaInput, con el Barthel.</summary>
public sealed record SaveBaselineDraftBarthelInput(
    OwnedActiveDraftInput Owner, DateOnly AssessmentDate, IReadOnlyList<BarthelItem> Items, bool CheckSeen = false, DateTimeOffset? SeenRecordedAt = null);

/// <summary>Lo cancela quien lo creó o, si desde esa cuenta y ese perfil ya no se puede firmar, quien tenga el permiso para crearlo en su unidad (D1-P05; 0138).
/// En ese caso el motivo lo escribe otra persona y es corto (dpo-residapp).</summary>
public sealed record CancelBaselineDraftInput(OwnedActiveDraftInput Owner, string Reason)
{
    public const int AbsentCreatorReasonMaxLength = 300;
}

/// <summary>Traduce signBaselineDraft y readBaselineAsClinicalDirection (baseline-repository.ts y
/// audit-repository.ts): ambas operaciones combinan lectura autorizada, validación de dominio y escritura
/// atómica dentro de la misma transacción SQL Server. CreateDraftAsync/LoadOwnedDraftAsync/SaveAreaAsync/
/// SaveBarthelAsync/CancelDraftAsync (ENF-19 a ENF-22) completan el hueco: crear y editar el contenido de
/// un borrador antes de poder firmarlo.</summary>
public interface IBaselineRepository
{
    Task<CreateBaselineDraftResult> CreateDraftAsync(CreateBaselineDraftInput input, CancellationToken ct = default);

    /// <summary>El borrador activo propio o, con el permiso que haría falta para crearlo, el de otra persona para aportar (IsOwn falso); null si no hay ninguno que
    /// se pueda abrir.</summary>
    Task<BaselineDraftDetail?> LoadOwnedDraftAsync(OwnedActiveDraftInput input, CancellationToken ct = default);

    /// <summary>El perfil con el que se creó el borrador activo del residente (solo puede haber uno), o null si no hay ninguno.</summary>
    Task<SystemProfile?> FindActiveDraftProfileAsync(CenterId centerId, ResidentId residentId, CancellationToken ct = default);

    Task SaveAreaAsync(SaveBaselineDraftAreaInput input, CancellationToken ct = default);

    Task SaveBarthelAsync(SaveBaselineDraftBarthelInput input, CancellationToken ct = default);

    Task CancelDraftAsync(CancelBaselineDraftInput input, CancellationToken ct = default);

    Task<SignBaselineDraftResult> SignDraftAsync(SignBaselineDraftInput input, CancellationToken ct = default);

    Task<IReadOnlyList<AuditedBaselineHeader>> ReadAsClinicalDirectionAsync(
        ClinicalDirectionReadInput input, CancellationToken ct = default);

    /// <summary>La declaración vigente de esta cuenta para ese residente y ese ámbito, o null si no existe, es de otra
    /// cuenta, residente o ámbito, ya terminó o caducó. No autoriza nada: solo evita repetir finalidad y justificación.</summary>
    Task<ClinicalAccessDeclaration?> FindActiveAccessDeclarationAsync(
        string externalSubject, Guid declarationId, Guid profileScopeId, ResidentId residentId, CancellationToken ct = default);

    /// <summary>Termina las declaraciones abiertas de la cuenta (al cambiar de ámbito o cerrar sesión).</summary>
    Task EndAccessDeclarationsAsync(string externalSubject, CancellationToken ct = default);

    Task<CurrentBaselineSummary?> ReadCurrentSummaryAsync(ReadCurrentBaselineSummaryInput input, CancellationToken ct = default);

    /// <summary>El borrador de esta cuenta, para este residente, que otra persona canceló al trasladarlo de unidad desde «Since», o null (traslado, script 0040).</summary>
    Task<DraftCancelledNotice?> FindDraftCancelledByTransferAsync(DraftCancelledNoticeInput input, CancellationToken ct = default);

    Task<IReadOnlyList<BaselineHistoryEntry>> ReadHistoryAsync(ReadCurrentBaselineSummaryInput input, CancellationToken ct = default);

    Task<BaselineVersionDetail?> ReadVersionAsync(ReadCurrentBaselineSummaryInput input, int versionNumber, CancellationToken ct = default);

    /// <summary>Los basales vigentes del ámbito de Enfermería a los que les toca la pregunta anual (BaselineAnnualReview), si ese ámbito puede reevaluar.</summary>
    Task<IReadOnlyList<BaselineReviewDue>> ListReviewsDueAsync(Guid profileScopeId, CenterId centerId, DateTimeOffset now, CancellationToken ct = default);

    /// <summary>Guarda que el basal vigente sigue igual, ya autorizado. Si ya no le toca la pregunta, BASELINE_CONFIRMATION_NOT_APPLICABLE.</summary>
    Task ConfirmCurrentAsync(ConfirmBaselineInput input, CancellationToken ct = default);
}

/// <summary>Un basal vigente que espera la pregunta anual «¿Sigue igual?» (script 0145): de quién es, dónde está y desde cuándo vale. LastConfirmedAt es null si
/// nadie lo ha confirmado desde que se firmó. No lleva quién lo confirmó.</summary>
public sealed record BaselineReviewDue(
    ResidentId ResidentId, string ResidentDisplayName, string UnitName, int VersionNumber, DateTimeOffset SignedAt, DateTimeOffset? LastConfirmedAt);

/// <summary>«Sigue igual» sobre la versión que tenía delante Enfermería. At es la hora del servidor, no la del navegador.</summary>
public sealed record ConfirmBaselineInput(
    AccountId AccountId, CenterId CenterId, UnitId UnitId, ResidentId ResidentId, int VersionNumber, DateTimeOffset At);

/// <summary>ENF-24 (historia 11 de Enfermería, 9 de Medicina): el contenido de una versión firmada del basal, vigente
/// o histórica: su cabecera del historial, la información común, las nueve áreas y el Barthel con sus diez ítems.</summary>
public sealed record BaselineVersionDetail(
    BaselineHistoryEntry Header, InformationSourceCode InformationSource, string? InformationSourceOtherText,
    DateOnly InformationDate, IReadOnlyList<BaselineAreaSummary> Areas, DateOnly BarthelDate, IReadOnlyList<BarthelItem> BarthelItems, BaselineRecordedBy BarthelRecordedBy);

/// <summary>ENF-24: una versión firmada del basal en el historial de Enfermería y Medicina, sin sus nueve áreas.
/// ReplacesVersionNumber es la versión a la que sustituyó (basales_sustituciones), null en la primera. Confirmations: cuándo confirmó Enfermería que seguía
/// igual, de la más reciente a la más antigua y sin quién (CJ, 2026-12-26, 2.3; script 0145); solo la rellena la lista del historial.</summary>
public sealed record BaselineHistoryEntry(
    int VersionNumber, BaselineReason ReasonCode, SystemProfile SignedByProfile, DateTimeOffset SignedAt, int BarthelTotal,
    bool IsCurrent, int? ReplacesVersionNumber, IReadOnlyList<DateTimeOffset>? Confirmations = null);
