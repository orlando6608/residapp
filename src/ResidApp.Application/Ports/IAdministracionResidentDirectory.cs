using ResidApp.Domain.Families;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Application.Ports;

/// <summary>ADM-02: un residente del ámbito de Administración. Solo identidad administrativa, ubicación, fecha de alta y fecha de la foto
/// (PhotoUpdatedAt, null si no tiene; script 0059): nada de basal, Barthel ni contenido clínico (historia 1). AdmittedAt es cuándo se dio de
/// alta en ResidApp; AdmissionDate, la fecha de ingreso en el centro que trajo el fichero de la importación (script 0072), null si no consta.</summary>
public sealed record AdministrativeResidentSummary(
    ResidentId ResidentId, string DisplayName, DateOnly BirthDate, DocumentedSexCode DocumentedSex, UnitId UnitId,
    string UnitName, DateTimeOffset AdmittedAt, string? RoomName = null, string? PlaceName = null, DateTimeOffset? PhotoUpdatedAt = null,
    DateOnly? AdmissionDate = null, CenterServiceType? Service = null)
{
    /// <summary>La unidad con la habitación y la plaza actuales (script 0029).</summary>
    public string LocationLabel => ResidentLocationLabel.Format(UnitName, RoomName, PlaceName, Service);
}

/// <summary>RES-04: un intervalo del historial de ubicación. Until es null en el vigente.</summary>
/// <summary>RoomName y PlaceName son la habitación y la plaza de la ubicación (historia 2, script 0029), si las tiene.</summary>
public sealed record ResidentLocationInterval(
    string UnitName, DateTimeOffset From, DateTimeOffset? Until, SystemProfile RecordedBy, string? RoomName = null, string? PlaceName = null);

/// <summary>ADM-03 (0021): una corrección de identidad, con los valores anteriores y los nuevos.</summary>
public sealed record ResidentIdentityCorrectionEntry(
    int Number, ResidentIdentity Before, ResidentIdentity After, string Reason, DateTimeOffset CorrectedAt);

/// <summary>ADM-10 (0022): un cambio de la autorización de un familiar, tal como se guardó (nunca Caducada).</summary>
public sealed record FamilyAuthorizationChangeEntry(
    int Number, FamilyAuthorizationStatus Status, DateOnly? ValidUntil, string? Reason, DateTimeOffset At);

/// <summary>ADM-08 (0022): un familiar vinculado al residente. LinkId identifica el vínculo; AuthorizationChanges va del
/// primero al último y está vacía si la autorización no se ha abierto.</summary>
/// <summary>OtherResidentLinks es a cuántos otros residentes del centro está vinculado también el familiar (sus datos de contacto
/// son compartidos); no dice cuáles. PortalAccount es el usuario con el que entra al Portal Familiar (script 0052), null si aún no tiene acceso.
/// EmailConfirmedAt es cuándo se confirmó la dirección con la familia (script 0084); null si no hay correo o no está confirmado, y entonces no se le envía ningún aviso.
/// NoticesOptOutAt es desde cuándo está de baja de los avisos por correo (script 0123); null si no lo está.</summary>
public sealed record ResidentFamilyMember(
    Guid LinkId, string DisplayName, string Relationship, string Phone, string? Email,
    IReadOnlyList<FamilyAuthorizationChangeEntry> AuthorizationChanges, int OtherResidentLinks = 0, bool IsReferent = false,
    bool IsLegalGuardian = false, string? PortalAccount = null, DateTimeOffset? EmailConfirmedAt = null, DateTimeOffset? AnonymizedAt = null,
    DateTimeOffset? NoticesOptOutAt = null)
{
    /// <summary>Cuándo se anonimizó (script 0087): su nombre, teléfono y correo están borrados, no tiene acceso y ya no se puede editar.</summary>
    public bool IsAnonymized => AnonymizedAt is not null;

    public FamilyAuthorizationChangeEntry? CurrentAuthorization => AuthorizationChanges.Count == 0 ? null : AuthorizationChanges[^1];
}

/// <summary>Un familiar que dejó de estar vinculado al residente (CJ, 2026-10-07): el vínculo pasado se sigue viendo en el historial.</summary>
public sealed record FormerFamilyMember(
    string DisplayName, string Relationship, DateTimeOffset LinkedAt, DateTimeOffset UnlinkedAt, string Reason);

/// <summary>Un familiar que se puede vincular a otro residente (CJ, 2026-10-10): cualquier familiar del centro que todavía no esté vinculado al residente
/// de la pantalla, buscado por nombre o teléfono. Nombre y teléfono bastan para distinguir a dos personas con el mismo nombre; ActiveLinks es a
/// cuántos residentes está vinculado ya, sin decir a cuáles (quien vincula no descubre qué residentes tiene cada familiar fuera de su ámbito).</summary>
public sealed record LinkableFamilyMember(Guid FamilyId, string DisplayName, string Phone, int ActiveLinks);

/// <summary>La búsqueda de familiares vinculables: no se lista el centro entero. Hace falta un mínimo de letras (o de cifras del teléfono) y
/// salen como mucho MaxResults.</summary>
public static class LinkableFamilySearch
{
    public const int MinLength = 3;

    public const int MaxResults = 30;

    /// <summary>El texto sin espacios sobrantes, o null si no llega al mínimo (no se busca).</summary>
    public static string? Normalize(string? search)
    {
        var term = search?.Trim();
        return term is { Length: >= MinLength } ? term : null;
    }

    /// <summary>Las cifras del texto, si hay al menos el mínimo: se busca también por teléfono, que se guarda con espacios, guiones o prefijo.</summary>
    public static string? PhoneDigits(string term)
    {
        var digits = new string(term.Where(char.IsAsciiDigit).ToArray());
        return digits.Length >= MinLength ? digits : null;
    }
}

/// <summary>ADM-08 (0022, 0044): una designación de contacto urgente (Action: ver EmergencyContactSet). LinkId null es «sin contacto urgente»; DisplayName es el
/// nombre vigente del familiar.</summary>
public sealed record EmergencyContactDesignation(int Number, string Action, Guid? LinkId, string? DisplayName, DateTimeOffset At, string? Reason = null);

/// <summary>ADM-03: la ficha administrativa. Corrections y EmergencyContacts van de la más antigua a la más reciente;
/// Family, por nombre.</summary>
public sealed record AdministrativeResidentDetail(
    AdministrativeResidentSummary Resident, IReadOnlyList<ResidentLocationInterval> Locations,
    IReadOnlyList<ResidentIdentityCorrectionEntry> Corrections, IReadOnlyList<ResidentFamilyMember> Family,
    IReadOnlyList<EmergencyContactDesignation> EmergencyContacts, IReadOnlyList<FormerFamilyMember>? FormerFamily = null)
{
    /// <summary>Los familiares que ya no están vinculados, del desvínculo más reciente al más antiguo.</summary>
    public IReadOnlyList<FormerFamilyMember> Former => FormerFamily ?? [];

    /// <summary>Los vínculos de los contactos urgentes vigentes, en el orden en que se designaron.</summary>
    public IReadOnlyList<Guid> CurrentEmergencyContacts => EmergencyContactSet.Current(EmergencyContacts.Select(d => (d.Action, d.LinkId)));

    /// <summary>El motivo de que no tenga contacto urgente (0050), si la última designación es «sin contacto».</summary>
    public string? NoContactReason => EmergencyContacts is [.., { Action: EmergencyContactSet.NoContact } last] ? last.Reason : null;
}

/// <summary>Por qué un residente del ámbito requiere atención (inicio de Administración, ADM-01): lo mismo que cuenta el inicio, ahora por residente.</summary>
public enum ResidentAttentionKind
{
    UbicacionPendiente,
    AutorizacionPendiente,
    AutorizacionCaducada,
    AutorizacionPorCaducar,
    SinContactoUrgente,
    FotoAntigua,
    BajaPreparada,
    AvisoBajaCaducado,
    IngresoLargo,
}

/// <summary>Los motivos de atención de un residente: ubicación pendiente (sin habitación, o sin cama en una unidad con camas), algún familiar con la
/// autorización pendiente, caducada o que caduca en <see cref="AdministrationOverviewRules.ExpiringSoonDays"/> días, sin contacto urgente ni motivo, o
/// una foto de más de 12 meses; con el aviso de baja (script 0139), ya sin episodios abiertos o caducado; o
/// suspendido por un ingreso desde hace 30 días o más.</summary>
public sealed record ResidentAttention(
    ResidentId ResidentId, bool LocationPending, bool AuthorizationPending, bool AuthorizationExpired, bool AuthorizationExpiringSoon,
    bool WithoutEmergencyContact = false, bool PhotoToRenew = false, bool DischargeReady = false, bool DischargeNoticeExpired = false,
    bool LongSuspension = false)
{
    public bool Matches(ResidentAttentionKind kind) => kind switch
    {
        ResidentAttentionKind.UbicacionPendiente => LocationPending,
        ResidentAttentionKind.SinContactoUrgente => WithoutEmergencyContact,
        ResidentAttentionKind.FotoAntigua => PhotoToRenew,
        ResidentAttentionKind.AutorizacionPendiente => AuthorizationPending,
        ResidentAttentionKind.AutorizacionCaducada => AuthorizationExpired,
        ResidentAttentionKind.AutorizacionPorCaducar => AuthorizationExpiringSoon,
        ResidentAttentionKind.BajaPreparada => DischargeReady,
        ResidentAttentionKind.AvisoBajaCaducado => DischargeNoticeExpired,
        ResidentAttentionKind.IngresoLargo => LongSuspension,
        _ => false,
    };
}

/// <summary>ADM-02/ADM-03: lectura de Administración. Aplica en la propia consulta la regla de ámbito de
/// SqlEnfermeriaResidentDirectory (ámbito activo de ADMINISTRACION, sus unidades y, si los restringe, sus residentes),
/// así que un residente ajeno devuelve null, sin distinguir si existe.</summary>
public interface IAdministracionResidentDirectory
{
    Task<IReadOnlyList<AdministrativeResidentSummary>> ListAsync(Guid profileScopeId, CenterId centerId, CancellationToken ct = default);

    /// <summary>Qué residentes del ámbito requieren atención (ResidentAttention), con la misma regla que las cifras
    /// del inicio de Administración. <paramref name="today"/> es el día natural del centro.</summary>
    Task<IReadOnlyList<ResidentAttention>> ListAttentionAsync(Guid profileScopeId, CenterId centerId, DateOnly today, CancellationToken ct = default);

    Task<AdministrativeResidentDetail?> FindAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, CancellationToken ct = default);

    /// <summary>Los familiares del centro vinculables al residente (ver LinkableFamilyMember) cuyo nombre o teléfono contiene el texto, por nombre.
    /// El texto ya viene normalizado (LinkableFamilySearch.Normalize). El residente ya está comprobado en el ámbito.</summary>
    Task<IReadOnlyList<LinkableFamilyMember>> ListLinkableFamilyAsync(
        Guid profileScopeId, CenterId centerId, ResidentId residentId, string search, CancellationToken ct = default);
}

public sealed record CorrectResidentIdentityInput(
    AccountId AccountId, CenterId CenterId, UnitId UnitId, ResidentId ResidentId, ResidentIdentity Identity, string Reason,
    int ExpectedCorrections);

/// <summary>ADM-03 (0021): guarda una corrección de identidad y devuelve cuántas tiene ya el residente.</summary>
public interface IResidentIdentityRepository
{
    Task<int> CorrectAsync(CorrectResidentIdentityInput input, CancellationToken ct = default);
}

/// <summary>Un residente sobre el que Administración ya está autorizada (RequestAuthorizationContextResolver
/// .RequireResidentAdministration), con la cuenta que firma el cambio.</summary>
public sealed record AdministrativeResidentTarget(AccountId AccountId, CenterId CenterId, UnitId UnitId, ResidentId ResidentId);

/// <summary>
/// ADM-08 a ADM-11 (0022): familiares, autorizaciones y contacto urgente de un residente. Cada escritura va en una
/// transacción con su auditoría. Un vínculo que no es del residente da acceso denegado, sin distinguir si existe.
/// </summary>
public interface IResidentFamilyRepository
{
    /// <summary>Crea el familiar con el identificador operationId y lo vincula al residente, sin autorización. Un reenvío
    /// con el mismo operationId no duplica nada: devuelve el vínculo ya creado.</summary>
    Task<Guid> AddAsync(
        AdministrativeResidentTarget target, Guid operationId, FamilyMemberData data, bool confirmEmail = false, CancellationToken ct = default);

    /// <summary>Vincula al residente un familiar que ya existe y que es vinculable (ver LinkableFamilyMember; si no, acceso denegado,
    /// sin distinguir el motivo), con la relación propia de este residente y sin abrir su autorización. operationId es el identificador del
    /// vínculo: un reenvío no lo duplica. Si ya estaba vinculado al residente, FAMILY_MEMBER_CONFLICT. Devuelve el vínculo.</summary>
    Task<Guid> LinkExistingAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid operationId, Guid familyId, string relationship,
        CancellationToken ct = default);

    /// <summary>expectedVersion es FamilyMemberData.Version de los datos que vio quien edita; si ya no coincide con los actuales,
    /// FAMILY_MEMBER_CONFLICT. confirmEmail es la casilla «Dirección confirmada con la familia» (CJ, 2026-11-02): confirma el correo tal como queda
    /// tras este guardado; si el correo cambia o se quita sin ella, la confirmación anterior se pierde. Con emailGivesAccess (la familia entra con un código por
    /// correo), cambiar o borrar la dirección que tenía un familiar con acceso cierra en la misma transacción las sesiones de su cuenta y anula su código, y se
    /// devuelve la dirección anterior para avisarla; en cualquier otro caso devuelve null.</summary>
    Task<FamilyEmailChanged?> UpdateAsync(
        AdministrativeResidentTarget target, Guid linkId, FamilyMemberData data, string expectedVersion, bool confirmEmail = false,
        bool emailGivesAccess = false, CancellationToken ct = default);

    /// <summary>Quita solo la confirmación de la dirección. Con la versión que vio quien la quita; si ya no estaba confirmada, FAMILY_MEMBER_CONFLICT.</summary>
    Task RemoveEmailConfirmationAsync(
        AdministrativeResidentTarget target, Guid linkId, string expectedVersion, CancellationToken ct = default);

    /// <summary>Da de baja al familiar de los avisos por correo (optOut), o vuelve a activarlos (script 0123). La baja es de la persona en el centro, para todos sus
    /// residentes, y no depende de que tenga correo. seenOptOutAt es la fecha de la baja que enseñaba la pantalla (null si no estaba de baja): si ya no es la
    /// actual, o la persona ya está como se pide, FAMILY_MEMBER_CONFLICT.</summary>
    Task SetNoticesOptOutAsync(
        AdministrativeResidentTarget target, Guid linkId, bool optOut, DateTimeOffset? seenOptOutAt, CancellationToken ct = default);

    /// <summary>Registra el cambio si el vínculo sigue teniendo expectedChanges cambios (si no, conflicto) y es válido desde
    /// su estado efectivo de hoy. Devuelve cuántos cambios tiene ya.</summary>
    Task<int> ChangeAuthorizationAsync(
        AdministrativeResidentTarget target, Guid linkId, FamilyAuthorizationChange change, DateOnly? validUntil, string? reason,
        int expectedChanges, DateOnly today, CancellationToken ct = default);

    /// <summary>Deja como contactos urgentes exactamente a linkIds (vacío: ninguno, con su motivo noContactReason: CJ, 2026-10-10) si el
    /// residente sigue teniendo expectedDesignations designaciones (si no, conflicto) y cambia algo. Devuelve cuántas tiene ya (una por cada
    /// familiar añadido o quitado, o una si se queda sin contacto). Dejarlo sin contacto sin motivo es EMERGENCY_CONTACT_INVALID.</summary>
    Task<int> DesignateEmergencyContactAsync(
        AdministrativeResidentTarget target, IReadOnlyList<Guid> linkIds, int expectedDesignations, string? noContactReason = null,
        CancellationToken ct = default);

    /// <summary>Desvincula al familiar del residente con un motivo (CJ, 2026-10-07): el vínculo se conserva como pasado y el familiar sigue con
    /// los demás residentes. Si su autorización seguía abierta se revoca, y si era uno de los contactos urgentes se quita de ellos; si era el
    /// único, el residente se queda sin contacto urgente (CJ, 2026-10-10) y el motivo de la desvinculación consta también como motivo de ello.
    /// Un vínculo que ya está desvinculado: FAMILY_MEMBER_CONFLICT.</summary>
    Task UnlinkAsync(AdministrativeResidentTarget target, Guid linkId, string reason, CancellationToken ct = default);

    /// <summary>Da al familiar del vínculo acceso al Portal Familiar (script 0052): crea su cuenta con el usuario subject, con un ámbito FAMILIAR en
    /// el centro y sin unidades, y la enlaza al familiar. No toca la autorización, que se abre y se activa aparte. Si el familiar ya tiene cuenta,
    /// FAMILY_PORTAL_ACCESS_CONFLICT; si el usuario ya existe, ACCOUNT_SUBJECT_TAKEN; un vínculo que no es del residente, acceso denegado. Con requireEmail,
    /// un familiar sin correo en la ficha no recibe acceso (FAMILY_EMAIL_REQUIRED).</summary>
    Task GrantPortalAccessAsync(
        AdministrativeResidentTarget target, Guid linkId, string subject, bool requireEmail = false, CancellationToken ct = default);

    /// <summary>Lo que la pantalla de «Anonimizar a este familiar» tiene que decir antes de confirmar (script 0087): sin cambiar nada.</summary>
    Task<FamilyAnonymizationPreview> PreviewAnonymizationAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid linkId, CancellationToken ct = default);

    /// <summary>Anonimiza al familiar del vínculo en todos sus residentes (script 0087), en una transacción: sobrescribe nombre, teléfono y correo, revoca sus autorizaciones y cierra su acceso al
    /// portal. Solo la Administración principal del centro (FAMILY_ANONYMIZATION_NOT_PRINCIPAL, comprobado dentro de la transacción). Con la versión que vio quien anonimiza (si cambió,
    /// FAMILY_MEMBER_CONFLICT). Si es contacto urgente o representante legal de algún residente, FAMILY_ANONYMIZATION_BLOCKED: se cambia antes. Ya anonimizado, FAMILY_ANONYMIZATION_ALREADY.
    /// Se deja una fila de auditoría sin datos, con el motivo de la lista cerrada. Sin copia bloqueada del dato anterior: pendiente de la decisión del DPO real.</summary>
    Task AnonymizeAsync(
        AdministrativeResidentTarget target, Guid profileScopeId, Guid linkId, FamilyAnonymizationReason reason, string expectedVersion,
        CancellationToken ct = default);
}

/// <summary>Lo que ve quien va a anonimizar: a cuántos residentes está vinculado, de cuáles es contacto urgente o representante (lo que impide anonimizarlo hasta cambiarlo) y qué pasa con su cuenta.
/// IsPrincipal es si quien mira es la Administración principal (solo ella puede). Version es la de los datos que se enseñan, para detectar que otra persona los cambió.</summary>
public sealed record FamilyAnonymizationPreview(
    string DisplayName, bool IsPrincipal, bool AlreadyAnonymized, int ResidentCount, IReadOnlyList<string> UrgentContactOf,
    IReadOnlyList<string> LegalGuardianOf, bool HasPortalAccount, bool AccountInOtherCenters, string Version)
{
    /// <summary>Mientras sea contacto urgente o representante de alguien, no se puede anonimizar.</summary>
    public bool IsBlocked => UrgentContactOf.Count > 0 || LegalGuardianOf.Count > 0;
}

/// <summary>Traslado del residente (script 0040). ExpectedUnitId es la unidad en la que estaba al abrir el formulario; OperationId
/// es el identificador del traslado, así que un reenvío no lo repite. Sin habitación ni plaza, queda sin ellas. ActorProfile es el perfil con el que se
/// traslada (Administración o Enfermería con permiso): es el que queda en la ubicación, el traslado, la auditoría y la cancelación del borrador.
/// ProfileScopeId es el ámbito de perfil con el que se traslada: el repositorio vuelve a comprobar con él, dentro de la transacción, el permiso de Enfermería.</summary>
public sealed record TransferResidentInput(
    AdministrativeResidentTarget Target, SystemProfile ActorProfile, Guid ProfileScopeId, Guid OperationId, UnitId ExpectedUnitId, UnitId DestinationUnitId, Guid? RoomId, Guid? PlaceId);

/// <summary>Qué hizo el traslado: cuántos eventos abiertos pasaron a la unidad de destino y si se canceló un borrador de basal.</summary>
public sealed record TransferResidentResult(int OpenEventsMoved, bool BaselineDraftCancelled);

/// <summary>
/// Traslado del residente a otra unidad del centro, o a otra habitación o plaza de la misma. En una transacción cierra la ubicación
/// vigente y abre la nueva, pasa a la unidad de destino los eventos no cerrados, cancela el borrador de basal si cambia de unidad y
/// deja RESIDENT_TRANSFER en la auditoría. Si el residente ya no está en ExpectedUnitId, RESIDENT_TRANSFER_CONFLICT; si no cambia
/// nada, RESIDENT_TRANSFER_INVALID.
/// </summary>
public interface IResidentTransferRepository
{
    Task<TransferResidentResult> TransferAsync(TransferResidentInput input, CancellationToken ct = default);

    /// <summary>Si volver hoy a una unidad de Centro de Día deja valiendo la pauta y las ausencias programadas de antes: sí, cuando la última etapa de día
    /// llega hasta ayer o hoy (no ha pasado ningún día completo fuera). Solo se usa para el aviso del formulario de traslado.</summary>
    Task<bool> KeepsDayRecordsAsync(AdministrativeResidentTarget target, DateOnly today, CancellationToken ct = default);
}
