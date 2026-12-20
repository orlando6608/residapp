using ResidApp.Application.Ports;
using ResidApp.Domain.Audit;

namespace ResidApp.Web.Models;

/// <summary>ADM-28: filtros de la auditoría por GET (?desde=&amp;hasta=&amp;accion=&amp;cuenta=). Un valor mal formado se ignora. No hay
/// filtro por quien actuó: la auditoría no es un ranking de trabajadores (AUD-02).</summary>
public sealed class AuditFilter
{
    public DateOnly? Desde { get; set; }

    public DateOnly? Hasta { get; set; }

    public string? Accion { get; set; }

    public Guid? Cuenta { get; set; }

    /// <summary>El periodo con las mismas reglas que los indicadores de Dirección (por defecto 30 días, máximo 366).</summary>
    public IndicatorPeriodFilter Period() => new() { Desde = Desde, Hasta = Hasta };
}

/// <summary>ADM-28: Page es null si el periodo no es válido o falló la lectura. Accounts son las cuentas del centro, para el
/// filtro de cuenta afectada.</summary>
public sealed record AuditViewModel(
    AuditFilter Filter, DateOnly From, DateOnly To, AuditPage? Page, IReadOnlyList<ProfessionalAccountSummary> Accounts, bool AccountsUnread = false);

public static class AuditActionDisplay
{
    private static readonly Dictionary<string, string> Labels = new()
    {
        ["ACCOUNT_CREATE"] = "Cuenta creada",
        ["ACCOUNT_RENAME"] = "Nombre de la cuenta cambiado",
        ["ACCOUNT_SUSPEND"] = "Cuenta suspendida",
        ["ACCOUNT_ACTIVATE"] = "Cuenta reactivada",
        ["ACCOUNT_INVITATION_ISSUE"] = "Invitación de acceso entregada",
        ["ACCOUNT_RECOVERY_ISSUE"] = "Invitación de recuperación entregada",
        ["ACCOUNT_INVITATION_CANCEL"] = "Invitación de acceso anulada",
        ["ACCOUNT_LINK_ISSUE"] = "Vinculación con otro centro entregada",
        ["ACCOUNT_LINK_CANCEL"] = "Vinculación con otro centro anulada",
        ["ACCOUNT_LINK_CONFIRM"] = "Vinculación con otro centro confirmada",
        ["ACCOUNT_LINK_REJECT"] = "Vinculación con otro centro rechazada",
        ["PROFILE_SCOPE_GRANT"] = "Perfil concedido",
        ["PROFILE_SCOPE_REVOKE"] = "Perfil revocado",
        ["PROFILE_UNIT_GRANT"] = "Unidad concedida a un perfil",
        ["ADMIN_SCOPE_UNIT_ADD"] = "Unidad añadida al ámbito de una Administración",
        ["ADMIN_PRINCIPAL_SET"] = "Marca de Administración principal cambiada",
        ["PROFILE_UNIT_REVOKE"] = "Unidad revocada a un perfil",
        ["PROFILE_RESIDENT_GRANT"] = "Residente asignado a un perfil",
        ["PROFILE_RESIDENT_REVOKE"] = "Residente retirado de un perfil",
        ["PROFILE_PERMISSION_GRANT"] = "Permiso concedido",
        ["PROFILE_PERMISSION_REVOKE"] = "Permiso revocado",
        ["CENTER_CREATE"] = "Centro creado",
        ["CENTER_RENAME"] = "Centro renombrado",
        ["CENTER_MODULE_ENABLE"] = "Módulo activado",
        ["CENTER_MODULE_DISABLE"] = "Módulo desactivado",
        ["CENTER_TIMEZONE_CHANGE"] = "Zona horaria del centro cambiada",
        ["CENTER_SERVICE_TYPE_CHANGE"] = "Tipo de servicio del centro corregido",
        ["CENTER_SERVICE_ADD"] = "Servicio añadido por petición del centro",
        ["CENTER_SERVICE_REMOVE"] = "Servicio dado de baja por petición del centro",
        ["UNIT_SERVICE_TYPE_CHANGE"] = "Tipo de servicio de una unidad corregido",
        ["ATTENDANCE_CENTER_ON"] = "Asistencia del centro activada",
        ["ATTENDANCE_CENTER_OFF"] = "Asistencia del centro desactivada",
        ["ATTENDANCE_MARK"] = "Asistencia anotada",
        ["ATTENDANCE_CORRECT"] = "Asistencia corregida",
        ["ATTENDANCE_PATTERN_SET"] = "Días de asistencia previstos fijados",
        ["ATTENDANCE_FOLLOWUP_OPEN"] = "Lista de seguimiento de la asistencia abierta",
        ["ABSENCE_REGISTER"] = "Ausencia programada registrada",
        ["ABSENCE_ANNUL"] = "Ausencia programada anulada",
        ["ABSENCE_SHORTEN"] = "Ausencia programada acortada",
        ["RETURN_MODE_ON"] = "«Cómo vuelve» activado",
        ["RETURN_MODE_OFF"] = "«Cómo vuelve» desactivado",
        ["RETURN_MODE_SET"] = "Cómo vuelve a casa una persona, anotado",
        ["DELIVERY_RESTRICTION_ON"] = "«Restricción de entrega» activada",
        ["DELIVERY_RESTRICTION_OFF"] = "«Restricción de entrega» desactivada",
        ["DELIVERY_RESTRICTION_ADD"] = "Restricción de entrega anotada",
        ["DELIVERY_RESTRICTION_REMOVE"] = "Restricción de entrega retirada",
        ["DELIVERY_RESTRICTION_OPEN"] = "Restricciones de entrega de una persona consultadas",
        ["DELIVERY_RESTRICTION_ERASE"] = "Nombre de una restricción de entrega borrado",
        ["CENTER_LOGO_SET"] = "Logo del centro cambiado",
        ["CENTER_LOGO_REMOVE"] = "Logo del centro quitado",
        ["UNIT_CREATE"] = "Unidad creada",
        ["UNIT_RENAME"] = "Unidad renombrada",
        ["UNIT_ACTIVATE"] = "Unidad reactivada",
        ["UNIT_DEACTIVATE"] = "Unidad inactivada",
        ["UNIT_LOCATE"] = "Edificio y planta de una unidad cambiados",
        ["BUILDING_CREATE"] = "Edificio creado",
        ["BUILDING_RENAME"] = "Edificio renombrado",
        ["BUILDING_ACTIVATE"] = "Edificio reactivado",
        ["BUILDING_DEACTIVATE"] = "Edificio inactivado",
        ["FLOOR_CREATE"] = "Planta creada",
        ["FLOOR_RENAME"] = "Planta renombrada",
        ["FLOOR_ACTIVATE"] = "Planta reactivada",
        ["FLOOR_DEACTIVATE"] = "Planta inactivada",
        ["ROOM_CREATE"] = "Habitación creada",
        ["ROOM_RENAME"] = "Habitación renombrada",
        ["ROOM_ACTIVATE"] = "Habitación reactivada",
        ["ROOM_DEACTIVATE"] = "Habitación inactivada",
        ["PLACE_CREATE"] = "Plaza creada",
        ["PLACE_RENAME"] = "Plaza renombrada",
        ["PLACE_ACTIVATE"] = "Plaza reactivada",
        ["PLACE_DEACTIVATE"] = "Plaza inactivada",
        ["RESIDENT_CREATE"] = "Residente dado de alta",
        ["RESIDENT_IDENTITY_CORRECT"] = "Identidad del residente corregida",
        ["RESIDENT_PHOTO_SET"] = "Foto del residente puesta o cambiada",
        ["RESIDENT_PHOTO_REMOVE"] = "Foto del residente quitada",
        ["RESIDENT_PHOTO_REFUSAL_SET"] = "Anotado que el residente no quiere foto",
        ["RESIDENT_PHOTO_REFUSAL_CLEAR"] = "Quitada la marca «No quiere foto»",
        ["RESIDENT_TRANSFER"] = "Residente trasladado",
        ["RESIDENT_DISCHARGE"] = "Residente dado de baja",
        ["DISCHARGE_NOTICE"] = "Aviso a Enfermería y Medicina de una baja que espera",
        ["DISCHARGE_NOTICE_WITHDRAW"] = "Aviso de baja retirado",
        ["RESIDENT_REACTIVATE"] = "Residente reactivado",
        ["RESIDENT_SUSPEND"] = "Residente suspendido por ingreso hospitalario",
        ["RESIDENT_RESUME"] = "Suspensión del residente terminada",
        ["FAMILY_MEMBER_CREATE"] = "Familiar añadido",
        ["FAMILY_MEMBER_UPDATE"] = "Datos del familiar cambiados",
        ["FAMILY_EMAIL_CHANGE"] = "Correo del familiar añadido, cambiado o quitado",
        ["FAMILY_EMAIL_CONFIRM"] = "Correo del familiar confirmado con la familia",
        ["FAMILY_MEMBER_ANONYMIZE"] = "Familiar anonimizado (nombre, teléfono y correo borrados, acceso cerrado)",
        ["FAMILY_EMAIL_UNCONFIRM"] = "Confirmación del correo del familiar quitada",
        ["FAMILY_NOTICES_OPT_OUT"] = "Familiar dado de baja de los avisos por correo",
        ["FAMILY_NOTICES_OPT_IN"] = "Avisos por correo del familiar activados de nuevo",
        ["FAMILY_MEMBER_LINK"] = "Familiar vinculado a otro residente",
        ["FAMILY_PORTAL_ACCESS_GRANT"] = "Acceso al Portal Familiar dado a un familiar",
        ["FAMILY_MEMBER_UNLINK"] = "Familiar desvinculado del residente",
        ["FAMILY_COMMUNICATION_PUBLISH_NOW"] = "Comunicado a la familia publicado antes de su hora",
        ["FAMILY_COMMUNICATION_CORRECTIVE"] = "Corrección publicada de un comunicado a la familia",
        ["FAMILY_COMMUNICATION_WITHDRAW"] = "Comunicado a la familia retirado",
        ["FAMILY_SCHEDULE_UPDATE"] = "Horario de los comunicados a la familia cambiado",
        ["FAMILY_AUTHORIZATION_CHANGE"] = "Autorización del familiar cambiada",
        ["EMERGENCY_CONTACT_DESIGNATE"] = "Contacto urgente designado",
        ["SHIFT_CREATE"] = "Turno creado",
        ["SHIFT_RENAME"] = "Turno renombrado",
        ["SHIFT_ACTIVATE"] = "Turno reactivado",
        ["SHIFT_DEACTIVATE"] = "Turno inactivado",
        ["TEAM_CREATE"] = "Equipo creado",
        ["TEAM_RENAME"] = "Equipo renombrado",
        ["TEAM_ACTIVATE"] = "Equipo reactivado",
        ["TEAM_DEACTIVATE"] = "Equipo inactivado",
        ["TEAM_MEMBER_ADD"] = "Miembro añadido a un equipo",
        ["TEAM_MEMBER_REMOVE"] = "Miembro dado de baja de un equipo",
        ["SCHEDULE_CREATE"] = "Turno planificado",
        ["SCHEDULE_RETIRE"] = "Planificación retirada",
        ["SCHEDULE_SERIES_RETIRE"] = "Serie de turnos retirada",
        ["APPOINTMENT_SERVICE_UPDATE"] = "Servicio de citas configurado",
        ["APPOINTMENT_WINDOW_ADD"] = "Franja de citas añadida",
        ["APPOINTMENT_WINDOW_RETIRE"] = "Franja de citas retirada",
        ["APPOINTMENT_BLOCK_ADD"] = "Bloqueo de citas añadido",
        ["APPOINTMENT_BLOCK_RETIRE"] = "Bloqueo de citas retirado",
        ["APPOINTMENT_BOOK"] = "Cita reservada por la familia",
        ["APPOINTMENT_RESCHEDULE"] = "Cita reprogramada por la familia",
        ["APPOINTMENT_CANCEL"] = "Cita cancelada por la familia",
        ["APPOINTMENT_RESCHEDULE_ADMIN"] = "Cita reprogramada por Administración",
        ["APPOINTMENT_CANCEL_ADMIN"] = "Cita cancelada por Administración",
        ["APPOINTMENT_CANCEL_DISCHARGE"] = "Cita cancelada por el sistema al dar de baja al residente",
        ["APPOINTMENT_FINISH"] = "Cita finalizada",
        ["EXT_APPOINTMENT_CREATE"] = "Cita externa registrada",
        ["EXT_APPOINTMENT_UPDATE"] = "Cita externa modificada",
        ["EXT_APPOINTMENT_RESCHEDULE"] = "Cita externa reprogramada",
        ["EXT_APPOINTMENT_STATUS"] = "Estado de una cita externa cambiado",
        ["EXT_APPOINTMENT_CANCEL"] = "Cita externa cancelada",
        ["EXT_APPOINTMENT_VISIBILITY"] = "Visibilidad de una cita externa para la familia cambiada",
        ["EXT_APPOINTMENT_CANCEL_DISCHARGE"] = "Cita externa cancelada por el sistema al dar de baja al residente",
        ["EXT_APPOINTMENT_FAMILY_ON"] = "Citas externas abiertas a las familias del centro",
        ["EXT_APPOINTMENT_FAMILY_OFF"] = "Citas externas cerradas a las familias del centro",
        ["EXT_APPOINTMENT_RESIDENT_HIDE"] = "Citas externas de un residente ocultas a su familia",
        ["EXT_APPOINTMENT_RESIDENT_SHOW"] = "Citas externas de un residente abiertas de nuevo a su familia",
        ["EXT_APPOINTMENT_ARRANGE_TAKE"] = "Una persona de la familia se encargó de una parte de una cita externa",
        ["EXT_APPOINTMENT_ARRANGE_RELEASE"] = "Una persona de la familia soltó una parte de una cita externa",
        ["EXT_APPOINTMENT_ARRANGE_REFUSE"] = "Una persona de la familia dijo que no podía en una cita externa",
        ["EXT_APPOINTMENT_ARRANGE_UNDO"] = "Una persona de la familia retiró su «No puedo» en una cita externa",
        ["EXT_APPOINTMENT_MAIL_ON"] = "Avisos por correo de citas externas encendidos en el centro",
        ["EXT_APPOINTMENT_MAIL_OFF"] = "Avisos por correo de citas externas apagados en el centro",
        ["EXT_APPOINTMENT_MAIL_OPT_OUT"] = "Una persona de la familia dada de baja de los avisos por correo de citas externas",
        ["EXT_APPOINTMENT_MAIL_OPT_IN"] = "Una persona de la familia dada de alta otra vez en los avisos por correo de citas externas",
        ["APPOINTMENT_REQUEST_CREATE"] = "Solicitud de cita enviada",
        ["APPOINTMENT_REQUEST_PROPOSE"] = "Horario propuesto a una solicitud de cita",
        ["APPOINTMENT_REQUEST_OTHER_TIME"] = "Otro horario pedido para una solicitud de cita",
        ["APPOINTMENT_REQUEST_ACCEPT"] = "Propuesta de cita aceptada",
        ["APPOINTMENT_REQUEST_CANCEL"] = "Solicitud de cita cancelada por la familia",
        ["APPOINTMENT_REQUEST_CLOSE"] = "Solicitud de cita cerrada por el centro",
        ["APPOINTMENT_REQUEST_CLOSE_SYSTEM"] = "Solicitud de cita cerrada por el sistema al dar de baja al residente",
        ["IMPORT_RUN"] = "Datos importados desde un fichero",
        ["EXPORT_RUN"] = "Datos exportados a un fichero",
        ["EXCHANGE_TEMPLATE_SAVE"] = "Plantilla de importación o exportación guardada",
        ["POSITION_CREATE"] = "Cargo creado",
        ["POSITION_UPDATE"] = "Cargo cambiado",
        ["POSITION_DEACTIVATE"] = "Cargo inactivado",
        ["POSITION_REACTIVATE"] = "Cargo reactivado",
        ["POSITION_OCCUPANT_ADD"] = "Persona puesta en un cargo",
        ["POSITION_OCCUPANT_REMOVE"] = "Persona quitada de un cargo",
        ["POSITION_TEMPLATE_LOAD"] = "Plantilla de cargos cargada",
        ["DIRECTION_INDICATORS_VIEW"] = "Dirección consultó los indicadores",
        ["DIRECTION_QUALITY_VIEW"] = "Dirección consultó la calidad de proceso",
        ["TRANSFER_HISTORY_REVIEW"] = "Dirección revisó las peticiones de historial tras un traslado",
    };

    public static string Label(string code) => Labels.TryGetValue(code, out var label) ? label : "Acción administrativa";

    public static string CategoryLabel(AuditCategory category) => category switch
    {
        AuditCategory.Cuentas => "Cuentas",
        AuditCategory.PerfilesYPermisos => "Perfiles y permisos",
        AuditCategory.Estructura => "Estructura del centro",
        AuditCategory.ResidentesYFamilias => "Residentes y familias",
        AuditCategory.TurnosYEquipos => "Turnos y equipos",
        AuditCategory.Citas => "Citas",
        AuditCategory.ImportacionYExportacion => "Importación y exportación",
        AuditCategory.OrganigramaYCargos => "Organigrama y cargos",
        AuditCategory.ConsultasDeDireccion => "Consultas de Dirección",
        _ => category.ToString(),
    };

    /// <summary>Las acciones agrupadas por categoría, para el desplegable del filtro.</summary>
    public static IEnumerable<(string Category, IEnumerable<(string Code, string Label)> Actions)> Groups() =>
        AdministrativeAudit.Actions.GroupBy(a => a.Category)
            .Select(g => (CategoryLabel(g.Key), g.Select(a => (a.Code, Label(a.Code)))));
}
