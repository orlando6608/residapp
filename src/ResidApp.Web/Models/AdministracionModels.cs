using System.ComponentModel.DataAnnotations;
using System.Globalization;
using Microsoft.AspNetCore.Mvc.Rendering;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Accounts;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Families;
using ResidApp.Domain.Residents;
using ResidApp.Domain.Structure;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>ADM-01: el inicio de Administración, con el número de residentes activos del ámbito y el de cuentas con
/// algún perfil en el centro.</summary>
/// <summary>El inicio de Administración. AccountsToReview son las cuentas suspendidas o sin ámbito (ProfessionalAccountAttention), null si no se
/// pudieron leer. ExternalAppointmentsUncovered son las citas externas de los próximos días con transporte o acompañante sin cubrir (null si no se pudieron leer; script 0101).
/// OpenInvitations son las cuentas con la invitación de acceso sin usar (y ExpiredInvitations, de ellas, las caducadas); RetentionDue, las bajas del
/// ámbito con el plazo de conservación vencido o a punto de vencer. Un null en cualquiera de las dos: no se pudo leer. ExternalAppointmentsOverdue son las «por cerrar» (null si no se pudieron leer) y
/// ExternalAppointmentsOfferedUnread, que no se ha podido comprobar cuáles de las «sin cubrir» ha ofrecido la familia.</summary>
public sealed record AdministracionInicioViewModel(
    int? Residents, int? Accounts, AdministrationOverview? Attention = null, AdministrationCommunicationsSummary? Communications = null,
    int? AccountsToReview = null, IReadOnlyList<ResidApp.Application.Ports.ExternalAppointmentRecord>? ExternalAppointmentsUncovered = null, DateOnly ExternalAppointmentsToday = default,
    IReadOnlyList<ResidApp.Application.Ports.ExternalAppointmentRecord>? ExternalAppointmentsOverdue = null, IReadOnlySet<Guid>? ExternalAppointmentsOffered = null,
    int? OpenInvitations = null, int ExpiredInvitations = 0, int? RetentionDue = null, bool ExternalAppointmentsOfferedUnread = false)
{
    /// <summary>Solo se afirma que no hay nada pendiente si se pudo leer todo (un fallo de carga no es un cero) y tampoco quedan citas externas sin cubrir ni por cerrar,
    /// que salen en sus propios bloques.</summary>
    public bool NothingPending => NothingListed && !ExternalAppointmentsUnread && !ExternalAppointmentsPending;

    /// <summary>La lista de «Requiere atención» está a cero, pero hay citas externas pendientes en sus bloques.</summary>
    public bool OnlyExternalAppointmentsPending => NothingListed && ExternalAppointmentsPending;

    public bool SomeFiguresMissing => AccountsToReview is null || OpenInvitations is null || RetentionDue is null || ExternalAppointmentsUnread;

    /// <summary>Hay alguna línea que enseñar en la lista, aunque otras lecturas hayan fallado; sin ninguna, no se pinta una lista vacía.</summary>
    public bool HasListedItems => Attention is { NothingPending: false } || AccountsToReview > 0 || OpenInvitations > 0 || RetentionDue > 0;

    private bool NothingListed => Attention is { NothingPending: true } && AccountsToReview == 0 && OpenInvitations == 0 && RetentionDue == 0;

    private bool ExternalAppointmentsPending => ExternalAppointmentsUncovered is { Count: > 0 } || ExternalAppointmentsOverdue is { Count: > 0 };

    private bool ExternalAppointmentsUnread => ExternalAppointmentsUncovered is null || ExternalAppointmentsOverdue is null;
}

/// <summary>ADM-02: buscar y filtrar la lista de residentes. Llega por GET (?q=&amp;unidad=); los campos vacíos no
/// filtran.</summary>
public sealed class AdministrativeResidentFilter
{
    [Display(Name = "Nombre")]
    public string? Q { get; set; }

    [Display(Name = "Unidad")]
    public Guid? Unidad { get; set; }

    /// <summary>Solo se ofrece si el ámbito tiene unidades de más de un servicio (ADR 0020, punto 21). Se filtra en el servidor y solo reduce lo que el ámbito ya ve.</summary>
    [Display(Name = "Servicio")]
    public ResidApp.Domain.Platform.CenterServiceType? Servicio { get; set; }

    /// <summary>«Requiere atención» (?atencion=SinContactoUrgente, UbicacionPendiente, AutorizacionPendiente, AutorizacionCaducada, AutorizacionPorCaducar o
    /// FotoAntigua): los enlaces del inicio de Administración.</summary>
    [Display(Name = "Requiere atención")]
    public ResidentAttentionKind? Atencion { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Q) && Unidad is null && Atencion is null && Servicio is null;
}

/// <summary>ADM-02: la lista del ámbito (ya autorizada) filtrada en memoria, como la de Enfermería: el nombre se busca
/// sin distinguir mayúsculas ni acentos, y la unidad solo se ofrece si hay más de una.</summary>
public sealed record AdministrativeResidentListViewModel(
    IReadOnlyList<AdministrativeResidentSummary> Residents, int TotalCount, AdministrativeResidentFilter Filter,
    IReadOnlyList<(Guid Id, string Name)> Units, DateOnly Today, IReadOnlyList<ResidApp.Domain.Platform.CenterServiceType>? Services = null, bool ServicesUnread = false)
{
    /// <summary>El filtro «Servicio» solo sale si el ámbito tiene unidades de más de un servicio (ADR 0020, punto 21).</summary>
    public bool ServiceFilterOffered => Services is { Count: > 1 };

    /// <summary>El servicio de cada fila: cuando se ofrece el filtro y también si no se han podido leer las unidades del ámbito (el servicio de cada persona sí se ha leído), salvo en un centro de un solo servicio.</summary>
    public bool ServiceLabelsShown => ServiceFilterOffered || (ServicesUnread && ResidApp.Domain.Platform.CurrentCenterService.Services.Count != 1);

    /// <summary>«Ubicación pendiente» solo cuenta a las personas de unidades de Residencia (ADR 0020, punto 22): si el ámbito no tiene ninguna, el filtro no se ofrece. Sin servicios conocidos, sí.</summary>
    public bool LocationPendingFilterOffered => Services is not { Count: > 0 } || Services.Contains(ResidApp.Domain.Platform.CenterServiceType.Residencia);

    public static AdministrativeResidentListViewModel From(
        IReadOnlyList<AdministrativeResidentSummary> all, AdministrativeResidentFilter filter, DateOnly today,
        IReadOnlyList<ResidentAttention>? attention = null, IReadOnlyList<ResidApp.Domain.Platform.CenterServiceType>? scopeServices = null)
    {
        var name = filter.Q?.Trim();
        var flagged = filter.Atencion is { } kind
            ? (attention ?? []).Where(a => a.Matches(kind)).Select(a => a.ResidentId).ToHashSet()
            : null;
        var shown = all
            .Where(r => flagged is null || flagged.Contains(r.ResidentId))
            .Where(r => string.IsNullOrEmpty(name) || CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                r.DisplayName, name, CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace) >= 0)
            .Where(r => filter.Unidad is null || r.UnitId.Value == filter.Unidad)
            .Where(r => filter.Servicio is null || r.Service == filter.Servicio)
            .ToList();
        var units = all
            .GroupBy(r => r.UnitId.Value)
            .Select(g => (g.Key, g.First().UnitName))
            .OrderBy(u => u.Item2)
            .ToList();
        // Los servicios de las unidades del ámbito; si no se han podido leer, los de las personas de la lista (el controlador lo avisa).
        return new(shown, all.Count, filter, units, today, scopeServices ?? all.Select(r => r.Service).OfType<ResidApp.Domain.Platform.CenterServiceType>().Distinct().Order().ToList(), scopeServices is null);
    }
}

/// <summary>ADM-03: la ficha administrativa y la fecha de hoy, para la edad. Suspension es null si no está suspendido; SuspensionUnread, que
/// no se ha podido leer (no se sabe).</summary>
public sealed record AdministrativeResidentViewModel(
    AdministrativeResidentDetail Detail, DateOnly Today, ResidentSuspension? Suspension = null, ResidentPhotoEditorState? Photo = null,
    bool SuspensionUnread = false, bool OffersRectification = false);

/// <summary>ADM-03 (0021): formulario de corrección de identidad. CorreccionesEsperadas es cuántas correcciones tenía el
/// residente al abrirlo: si otra se adelanta, la corrección da conflicto y se conserva lo escrito.</summary>
public sealed class CorrectIdentityFormModel
{
    public Guid ResidenteId { get; set; }

    public int CorreccionesEsperadas { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(ResidentIdentityCorrection.MaxDisplayNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? NombreVisible { get; set; }

    [Required(ErrorMessage = "Indica la fecha de nacimiento.")]
    [DataType(DataType.Date)]
    [Display(Name = "Fecha de nacimiento")]
    public DateOnly? FechaNacimiento { get; set; }

    [Display(Name = "Sexo documentado")]
    public DocumentedSexCode SexoDocumentado { get; set; }

    [Required(ErrorMessage = "Escribe el motivo de la corrección.")]
    [StringLength(ResidentIdentityCorrection.MaxReasonLength, ErrorMessage = "El motivo no puede pasar de {1} caracteres.")]
    [Display(Name = "Motivo de la corrección")]
    public string? Motivo { get; set; }
}

/// <summary>ADM-03: la ficha vigente junto al formulario de corrección.</summary>
public sealed record CorrectIdentityViewModel(AdministrativeResidentSummary Resident, CorrectIdentityFormModel Form);

/// <summary>ADM-09 (0022): formulario de un familiar, para añadirlo (OperacionId, que nace con el formulario y evita
/// duplicarlo al reenviar) o para editarlo (VinculoId).</summary>
public sealed class FamilyMemberFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid OperacionId { get; set; }

    public Guid? VinculoId { get; set; }

    /// <summary>Solo al editar: FamilyMemberData.Version de los datos con que se abrió el formulario.</summary>
    public string? Version { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(FamilyMember.MaxDisplayNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? NombreVisible { get; set; }

    [Required(ErrorMessage = "Escribe la relación con el residente.")]
    [StringLength(FamilyMember.MaxRelationshipLength, ErrorMessage = "La relación no puede pasar de {1} caracteres.")]
    [Display(Name = "Relación con el residente (p. ej., «Hija»)")]
    public string? Relacion { get; set; }

    [Required(ErrorMessage = "Escribe el teléfono.")]
    [StringLength(FamilyMember.MaxPhoneLength, ErrorMessage = "El teléfono no puede pasar de {1} caracteres.")]
    [Display(Name = "Teléfono")]
    public string? Telefono { get; set; }

    [StringLength(FamilyMember.MaxEmailLength, ErrorMessage = "El correo no puede pasar de {1} caracteres.")]
    [EmailAddress(ErrorMessage = "Escribe un correo válido.")]
    [Display(Name = "Correo para avisos de ResidApp (opcional)")]
    public string? Correo { get; set; }

    /// <summary>Aviso por correo (ADR 0012): Administración marca que le ha leído la dirección a la persona a quien pertenece y que le ha dicho que es correcta. Sin
    /// esta marca no se envía ningún aviso a esa dirección. Nunca viene marcada de antemano.</summary>
    [Display(Name = "Dirección confirmada con la familia: se la he leído a la persona a quien pertenece y me ha dicho que es correcta")]
    public bool ConfirmarCorreo { get; set; }

    [Display(Name = "Familiar referente")]
    public bool Referente { get; set; }

    [Display(Name = "Tutor legal")]
    public bool TutorLegal { get; set; }
}

/// <summary>ADM-09: el residente junto al formulario del familiar.</summary>
/// <summary>SharedWith es a cuántos otros residentes está vinculado también el familiar que se edita (sus datos de contacto valen para todos).</summary>
/// <summary>EmailConfirmedAt es cuándo se confirmó la dirección que tiene hoy el familiar (null: sin confirmar o sin correo).</summary>
/// <summary>NoticesOptOutAt es desde cuándo está de baja de los avisos por correo (script 0123; null: no lo está).</summary>
public sealed record FamilyMemberViewModel(
    AdministrativeResidentSummary Resident, FamilyMemberFormModel Form, int SharedWith = 0, DateTimeOffset? EmailConfirmedAt = null,
    bool HasPortalAccount = false, DateTimeOffset? NoticesOptOutAt = null);

/// <summary>Vincular a un residente un familiar que ya existe: se elige entre los vinculables y se escribe la relación con este residente.
/// OperacionId nace con el formulario y es el identificador del vínculo.</summary>
public sealed class LinkFamilyFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Elige un familiar.")]
    [Display(Name = "Familiar")]
    public Guid? FamiliarId { get; set; }

    [Required(ErrorMessage = "Escribe la relación con el residente.")]
    [StringLength(FamilyMember.MaxRelationshipLength, ErrorMessage = "La relación no puede pasar de {1} caracteres.")]
    [Display(Name = "Relación con este residente (p. ej., «Hija»)")]
    public string? Relacion { get; set; }

    /// <summary>La búsqueda con la que se llegó a la lista, para volver a pintarla si el envío falla.</summary>
    public string? Q { get; set; }
}

/// <summary>Q es el texto buscado (null o corto: todavía no se busca); Candidates, los familiares del centro que lo contienen, o null si no se ha podido buscar.</summary>
public sealed record LinkFamilyViewModel(
    AdministrativeResidentSummary Resident, IReadOnlyList<LinkableFamilyMember>? Candidates, LinkFamilyFormModel Form, string? Q = null)
{
    public bool Searched => LinkableFamilySearch.Normalize(Q) is not null;
}

/// <summary>ADM-10/ADM-11 (0022): un cambio de la autorización. CambiosEsperados es cuántos cambios tenía al abrir la
/// pantalla: si otro se adelanta, da conflicto.</summary>
public sealed class FamilyAuthorizationFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid VinculoId { get; set; }

    public int CambiosEsperados { get; set; }

    public FamilyAuthorizationChange Cambio { get; set; }

    [DataType(DataType.Date)]
    [Display(Name = "Válida hasta (opcional; ese día incluido)")]
    public DateOnly? ValidaHasta { get; set; }

    [StringLength(FamilyAuthorizationRules.MaxReasonLength, ErrorMessage = "El motivo no puede pasar de {1} caracteres.")]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }
}

/// <summary>ADM-10: la autorización de un familiar, con su estado de hoy y los cambios posibles.</summary>
public sealed record FamilyAuthorizationViewModel(
    AdministrativeResidentSummary Resident, ResidentFamilyMember Member, DateOnly Today, FamilyAuthorizationFormModel Form)
{
    public FamilyAuthorizationStatus? Effective => Member.CurrentAuthorization is { } current
        ? FamilyAuthorizationRules.Effective(current.Status, current.ValidUntil, Today)
        : null;

    public IReadOnlyList<FamilyAuthorizationChange> Allowed => FamilyAuthorizationRules.Allowed(Effective);
}

/// <summary>ADM-08 (0022, 0044): designar los contactos urgentes. VinculosIds son los que quedan (vacío es «sin contacto urgente»);
/// DesignacionesEsperadas es cuántas designaciones tenía el residente al abrir la pantalla.</summary>
public sealed class EmergencyContactFormModel
{
    public Guid ResidenteId { get; set; }

    public int DesignacionesEsperadas { get; set; }

    public List<Guid> VinculosIds { get; set; } = [];

    /// <summary>Si no queda ningún contacto urgente marcado, el motivo (CJ, 2026-10-10: «sin familia conocida»).</summary>
    [StringLength(ResidApp.Domain.Families.NoContact.MaxReasonLength, ErrorMessage = "El motivo no puede pasar de {1} caracteres.")]
    [Display(Name = "Motivo de no tener contacto urgente")]
    public string? MotivoSinContacto { get; set; }
}

public sealed record EmergencyContactViewModel(AdministrativeResidentDetail Detail, EmergencyContactFormModel Form);

public static class AdministrativeResidentDisplay
{
    /// <summary>El texto de cada filtro «requiere atención» de la lista de residentes.</summary>
    public static string Label(ResidentAttentionKind kind) => kind switch
    {
        ResidentAttentionKind.SinContactoUrgente => "Sin contacto urgente ni motivo indicado",
        ResidentAttentionKind.UbicacionPendiente => "Ubicación pendiente (sin habitación o sin cama)",
        ResidentAttentionKind.FotoAntigua => $"Con una foto de más de {ResidentPhotoRenewal.Months} meses",
        ResidentAttentionKind.AutorizacionPendiente => "Con una autorización de familiar pendiente de activar",
        ResidentAttentionKind.AutorizacionCaducada => "Con una autorización de familiar caducada",
        ResidentAttentionKind.AutorizacionPorCaducar => $"Con una autorización de familiar que caduca en {AdministrationOverviewRules.ExpiringSoonDays} días o menos",
        ResidentAttentionKind.BajaPreparada => "Con el aviso de baja y ya sin episodios abiertos: se le puede dar la baja",
        ResidentAttentionKind.AvisoBajaCaducado => "Con el aviso de baja caducado y episodios aún abiertos",
        ResidentAttentionKind.IngresoLargo => $"Suspendido por un ingreso desde hace {FamilyPortalVisibility.SuspensionReadDays} días o más",
        _ => kind.ToString(),
    };

    /// <summary>Aviso por correo (ADR 0012, script 0084): si la dirección está confirmada con la familia. Sin confirmar, ResidApp no envía ningún aviso a ese correo. Solo la
    /// fecha: no se enseña qué cuenta la confirmó (dato del personal, docs/privacidad/direccion-confirmada-familia.md, riesgo 2).</summary>
    public static string EmailConfirmation(ResidentFamilyMember member) => member.EmailConfirmedAt is { } at
        ? $"Dirección confirmada el {CenterTime.Local(at):dd/MM/yyyy}."
        : "Correo sin confirmar: ResidApp no enviará avisos a esta dirección.";

    /// <summary>La baja de avisos por correo (script 0123): solo la fecha, no la cuenta que la anotó.</summary>
    public static string NoticesOptOut(DateTimeOffset at) => $"De baja de los avisos por correo desde el {CenterTime.Local(at):dd/MM/yyyy}.";

    /// <summary>Con el código de acceso encendido, quien tiene cuenta de familia y no tiene correo en su ficha no puede entrar (ADR 0012, pieza 3).</summary>
    public const string PortalWithoutEmail = "Tiene acceso al portal, pero sin correo no puede entrar.";

    /// <summary>ADM-08: la autorización tal como cuenta hoy, p. ej. «Activa hasta el 31/10/2026» o «Sin autorización».</summary>
    public static string Authorization(ResidentFamilyMember member, DateOnly today)
    {
        if (member.CurrentAuthorization is not { } current)
        {
            return "Sin autorización";
        }

        var effective = FamilyAuthorizationRules.Effective(current.Status, current.ValidUntil, today);
        return effective switch
        {
            FamilyAuthorizationStatus.Activa when current.ValidUntil is { } until => $"Activa hasta el {until:dd/MM/yyyy}",
            FamilyAuthorizationStatus.Caducada => $"Caducada (fue válida hasta el {current.ValidUntil:dd/MM/yyyy})",
            _ => EnumDisplay.Label(effective),
        };
    }

    /// <summary>RES-03: la edad se calcula desde la fecha de nacimiento y la de hoy; no se guarda.</summary>
    public static int Age(DateOnly birthDate, DateOnly today)
    {
        var age = today.Year - birthDate.Year;
        return birthDate.AddYears(age) > today ? age - 1 : age;
    }

    public static string Identity(ResidentIdentity identity) =>
        $"{identity.DisplayName} · {identity.BirthDate:dd/MM/yyyy} · {EnumDisplay.Label(identity.DocumentedSex)}";
}

/// <summary>ADM-13 (0023): alta de una cuenta profesional con su primer perfil. OperacionId nace con el formulario y es el
/// id de la cuenta: reenviarlo no la duplica.</summary>
public sealed class NewProfessionalAccountFormModel
{
    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Escribe el identificador de acceso.")]
    [StringLength(ProfessionalAccount.MaxSubjectLength, MinimumLength = ProfessionalAccount.MinSubjectLength,
        ErrorMessage = "El identificador lleva entre {2} y {1} caracteres.")]
    [Display(Name = "Identificador de acceso")]
    public string? Identificador { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(ProfessionalAccount.MaxDisplayNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? NombreVisible { get; set; }

    [Required(ErrorMessage = "Elige el perfil.")]
    [Display(Name = "Perfil")]
    public SystemProfile? Perfil { get; set; }

    [Display(Name = "Unidades")]
    public List<Guid> Unidades { get; set; } = [];
}

/// <summary>ADM-13: Units son las unidades del ámbito de quien gestiona, las únicas que puede conceder.</summary>
public sealed record NewProfessionalAccountViewModel(NewProfessionalAccountFormModel Form, IReadOnlyList<ScopeUnit>? Units);

public sealed class RenameProfessionalAccountFormModel
{
    public Guid CuentaId { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(ProfessionalAccount.MaxDisplayNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? NombreVisible { get; set; }
}

public sealed record RenameProfessionalAccountViewModel(ProfessionalAccountSummary Account, RenameProfessionalAccountFormModel Form);

/// <summary>ADM-13: conceder un perfil más. OperacionId es el id del ámbito nuevo.</summary>
public sealed class GrantAccountProfileFormModel
{
    public Guid CuentaId { get; set; }

    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Elige el perfil.")]
    [Display(Name = "Perfil")]
    public SystemProfile? Perfil { get; set; }

    [Display(Name = "Unidades")]
    public List<Guid> Unidades { get; set; } = [];
}

/// <summary>ADM-13: Profiles son los concedibles que la cuenta no tiene vigentes en este centro.</summary>
public sealed record GrantAccountProfileViewModel(
    ProfessionalAccountSummary Account, GrantAccountProfileFormModel Form, IReadOnlyList<SystemProfile> Profiles, IReadOnlyList<ScopeUnit>? Units);

/// <summary>ADM-13: un perfil de la cuenta con sus unidades, residentes y permisos. AdministratorUnits son las unidades del ámbito
/// de quien gestiona (las únicas que puede conceder o revocar); CanChange es falso en la propia cuenta, en un perfil
/// revocado y en Familiar. AdministratorUnits, AssignableResidents o ViewerIsPrincipal son null si no se han podido leer.</summary>
public sealed record AccountProfileViewModel(
    ProfessionalAccountDetail Detail, AccountProfileScope Profile, IReadOnlyList<ScopeUnit>? AdministratorUnits,
    IReadOnlyList<AssignableResident>? AssignableResidents, bool? ViewerIsPrincipal = false)
{
    public bool CanChange => !Detail.IsOwnAccount && Profile.Active && ProfessionalAccount.IsGrantable(Profile.Profile);

    public bool Manages(Guid unitId) => AdministratorUnits?.Any(u => u.UnitId.Value == unitId) == true;

    public IReadOnlyList<ScopeUnit> AddableUnits => (AdministratorUnits ?? [])
        .Where(u => !Profile.Units.Any(g => g.Active && g.TargetId == u.UnitId.Value))
        .ToList();

    /// <summary>0024: cada permiso del catálogo del perfil con su concesión vigente, o null si no lo tiene.</summary>
    public IReadOnlyList<(string Code, AccountScopeGrant? Grant)> Permissions => ProfilePermissions.For(Profile.Profile)
        .Select(code => (code, Profile.Permissions.FirstOrDefault(p => p.Active && p.Name == code)))
        .ToList();
}

public static class ProfessionalAccountDisplay
{
    /// <summary>El nombre, o el identificador de acceso en las cuentas que aún no lo tienen.</summary>
    public static string Name(ProfessionalAccountSummary account) => account.DisplayName ?? account.Subject;

    public static string Status(AccountStatus status) => status == AccountStatus.Active ? "Activa" : "Suspendida";

    /// <summary>El estado de la invitación sin usar de la cuenta, con la hora del centro.</summary>
    public static string Invitation(ProfessionalAccountSummary account, DateTimeOffset now)
    {
        if (account.OpenInvitationExpiresAt is not { } expires)
        {
            return "Sin invitación pendiente";
        }

        var local = CenterTime.Local(expires);
        var when = $"{local:dd/MM/yyyy} a las {local:HH:mm}";
        return expires <= now ? $"Invitación caducada el {when}" : $"Invitación pendiente: caduca el {when}";
    }

    public static string ActiveUnits(AccountProfileScope profile) =>
        string.Join(", ", profile.Units.Where(u => u.Active).Select(u => u.Name));

    public static IEnumerable<SelectListItem> ProfileOptions(IEnumerable<SystemProfile> profiles) =>
        profiles.Select(p => new SelectListItem(SystemProfileDisplay.Label(p), p.ToString()));
}

/// <summary>ADM-13: las casillas de unidades (Form.Unidades) del alta y de «Conceder perfil».</summary>
public sealed record ProfileUnitsFieldModel(IReadOnlyList<ScopeUnit> Units, IReadOnlyList<Guid> Selected);

/// <summary>ADM-05: alta de una unidad. OperacionId es el id de la unidad nueva, así que reenviar no la duplica. El código no se
/// pide: la aplicación lo deriva del nombre.</summary>
public sealed class NewUnitFormModel
{
    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(CenterUnit.MaxNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? Nombre { get; set; }
}

public sealed class RenameUnitFormModel
{
    public Guid UnidadId { get; set; }

    [Required(ErrorMessage = "Escribe el nombre.")]
    [StringLength(CenterUnit.MaxNameLength, ErrorMessage = "El nombre no puede pasar de {1} caracteres.")]
    [Display(Name = "Nombre")]
    public string? Nombre { get; set; }
}

public sealed record RenameUnitViewModel(StructureUnit Unit, RenameUnitFormModel Form);

/// <summary>Confirmar la inactivación de la última unidad de Centro de Día con la asistencia encendida (ADR 0020, punto 12). <paramref name="Name"/> es null si no se ha podido leer.</summary>
public sealed record LastDayUnitViewModel(Guid UnitId, string? Name)
{
    /// <summary>No se ha podido leer si la asistencia o el regreso a casa están encendidos.</summary>
    public bool AttendanceUnread { get; init; }

    public bool ReturnHomeUnread { get; init; }

    public bool StateUnread => AttendanceUnread || ReturnHomeUnread;

    /// <summary>Lo que está encendido y se apagará, de lo que se ha podido leer.</summary>
    public bool Attendance { get; init; }

    public bool HowReturns { get; init; }

    public bool Restriction { get; init; }
}

public sealed record NewUnitViewModel(NewUnitFormModel Form);

/// <summary>CJ, 2026-10-07: desvincular a un familiar de un residente. El motivo es obligatorio.</summary>
public sealed class UnlinkFamilyFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid VinculoId { get; set; }

    [Required(ErrorMessage = "Indica el motivo.")]
    [StringLength(500, ErrorMessage = "El motivo no puede pasar de {1} caracteres.")]
    [Display(Name = "Motivo")]
    public string? Motivo { get; set; }
}

/// <summary>Anonimizar a un familiar (script 0087). Version es la de los datos que enseñaba la pantalla; Motivo es quién lo pide, de una lista cerrada.</summary>
public sealed class AnonymizeFamilyFormModel
{
    public Guid ResidenteId { get; set; }

    public Guid VinculoId { get; set; }

    public string Version { get; set; } = string.Empty;

    [Required(ErrorMessage = "Elige quién lo pide.")]
    [Display(Name = "¿Quién lo pide?")]
    public ResidApp.Domain.Families.FamilyAnonymizationReason? Motivo { get; set; }

    // Sin este mensaje, la validación del navegador de una casilla sin marcar sale en inglés («The ... field is required»).
    [Required(ErrorMessage = "Marca la casilla para continuar: hay que comprobar la identidad y no se puede deshacer.")]
    [Display(Name = "He comprobado la identidad de quien lo pide y entiendo que no se puede deshacer")]
    public bool Confirmado { get; set; }
}

public sealed record AnonymizeFamilyViewModel(
    AdministrativeResidentSummary Resident, ResidentFamilyMember Member, FamilyAnonymizationPreview Preview, AnonymizeFamilyFormModel Form);

public sealed record UnlinkFamilyViewModel(
    AdministrativeResidentSummary Resident, ResidentFamilyMember Member, UnlinkFamilyFormModel Form, bool OnlyEmergencyContact = false);

/// <summary>CJ, 2026-10-07: las unidades del centro vistas por una Administración y si esta es la principal.</summary>
public sealed record AdministrationScopeViewModel(ResidApp.Application.UseCases.AdministrationScopeView? View);

/// <summary>Hora de publicación y margen de los comunicados a la familia del centro (script 0051; CJ, 2026-10-10). Version es la leída: si otra
/// persona cambió el horario entretanto, el guardado se rechaza.</summary>
public sealed class HorarioComunicadosFormModel
{
    public int Version { get; set; }

    [Required(ErrorMessage = "Indica la hora de publicación.")]
    [Display(Name = "Hora de publicación")]
    public TimeOnly? HoraPublicacion { get; set; }

    [Required(ErrorMessage = "Indica el margen en minutos.")]
    [Range(0, FamilyCommunicationScheduleSettings.MaxMarginMinutes, ErrorMessage = "El margen va de 0 a {2} minutos.")]
    [Display(Name = "Margen (minutos)")]
    public int? MargenMinutos { get; set; }

    [Display(Name = "Frecuencia del resumen")]
    public FamilyCommunicationSummaryFrequency ResumenFrecuencia { get; set; } = FamilyCommunicationSummaryFrequency.Semanal;

    public static HorarioComunicadosFormModel From(FamilyCommunicationScheduleSettings settings, int version) => new()
    {
        Version = version, HoraPublicacion = settings.PublicationTime, MargenMinutos = settings.MarginMinutes, ResumenFrecuencia = settings.SummaryFrequency,
    };
}

/// <summary>View es null si no se pudo leer (perfil sin acceso); RestoredDefaults, que el formulario trae el horario sugerido sin guardarlo.</summary>
public sealed record HorarioComunicadosViewModel(
    FamilyCommunicationScheduleView? View, HorarioComunicadosFormModel Form, bool RestoredDefaults = false);

/// <summary>La hora y el margen de un servicio del centro en la pantalla del horario por servicio (B3a, ADR 0020, punto 18).</summary>
public sealed class HorarioServicioFormModel
{
    public ResidApp.Domain.Platform.CenterServiceType Servicio { get; set; }

    [Required(ErrorMessage = "Indica la hora de publicación.")]
    [Display(Name = "Hora de publicación")]
    public TimeOnly? HoraPublicacion { get; set; }

    [Required(ErrorMessage = "Indica el margen en minutos.")]
    [Range(0, FamilyCommunicationScheduleSettings.MaxMarginMinutes, ErrorMessage = "El margen va de 0 a {2} minutos.")]
    [Display(Name = "Margen (minutos)")]
    public int? MargenMinutos { get; set; }
}

/// <summary>El horario de todos los servicios del centro y la frecuencia del resumen, que es una por centro. Version es la leída, como en el horario de un solo servicio.</summary>
public sealed class HorarioPorServicioFormModel
{
    public int Version { get; set; }

    public List<HorarioServicioFormModel> Servicios { get; set; } = [];

    [Display(Name = "Frecuencia del resumen")]
    public FamilyCommunicationSummaryFrequency ResumenFrecuencia { get; set; } = FamilyCommunicationSummaryFrequency.Semanal;

    public static HorarioPorServicioFormModel From(
        IEnumerable<(ResidApp.Domain.Platform.CenterServiceType Service, FamilyCommunicationScheduleSettings Settings)> services, FamilyCommunicationSummaryFrequency frequency, int version) => new()
    {
        Version = version, ResumenFrecuencia = frequency,
        Servicios = services.Select(s => new HorarioServicioFormModel { Servicio = s.Service, HoraPublicacion = s.Settings.PublicationTime, MargenMinutos = s.Settings.MarginMinutes }).ToList(),
    };
}

/// <summary>View es null si no se pudo leer; RestoredDefaults, que el formulario trae el horario sugerido de cada servicio sin guardarlo.</summary>
public sealed record HorarioPorServicioViewModel(
    FamilyCommunicationSchedulesView? View, HorarioPorServicioFormModel Form, bool RestoredDefaults = false);
