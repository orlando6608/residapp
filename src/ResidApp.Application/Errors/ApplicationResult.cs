using System.Text.RegularExpressions;
using ResidApp.Application.Ports;
using ResidApp.Domain.Families;

namespace ResidApp.Application.Errors;

/// <summary>Traduce AccessDeniedError de lib/application/errors.ts.</summary>
public sealed class AccessDeniedException() : Exception("ACCESS_DENIED");

/// <summary>Traduce el literal de código de ApplicationFailure en errors.ts.</summary>
public enum ApplicationFailureCode
{
    AccessDenied,
    InvalidInput,
    Conflict,
    Unavailable,
}

public sealed record ApplicationFailure(ApplicationFailureCode Code, string Message);

/// <summary>Traduce ApplicationResult&lt;T&gt; de errors.ts (unión ok:true/ok:false).</summary>
public sealed class ApplicationResult<T>
{
    public bool Ok { get; }
    public T? Value { get; }
    public ApplicationFailure? Error { get; }

    private ApplicationResult(bool ok, T? value, ApplicationFailure? error)
    {
        Ok = ok;
        Value = value;
        Error = error;
    }

    public static ApplicationResult<T> Success(T value) => new(true, value, null);
    public static ApplicationResult<T> Failed(ApplicationFailure error) => new(false, default, error);
}

/// <summary>
/// Traduce normalizeApplicationError y applicationResult de errors.ts. Sin causas, SQL, identificadores ni
/// distinción entre recurso ausente y ajeno en el mensaje expuesto. Añade BASELINE_DRAFT_REVISION_CONFLICT
/// al patrón de Conflict: código nuevo introducido por la corrección de concurrencia del Paso 3 (ver
/// SqlBaselineRepository), que no existía en el TS original.
/// </summary>
public static class ApplicationResultRunner
{
    private static readonly Regex AccessDeniedPattern =
        new("(?:RESIDENT_CREATE|BASELINE_SIGN|CLINICAL_DETAIL_READ|BASELINE_DRAFT|REFERENCE_RANGES|PROCESS_DEADLINES|ADMIN_PRINCIPAL)_NOT_AUTHORIZED", RegexOptions.Compiled);

    private static readonly Regex InvalidInputPattern = new(
        "^(?:RESIDENT_CREATE_INPUT_INVALID|BASELINE_SIGN_INPUT_INVALID|CLINICAL_DETAIL_READ_INPUT_INVALID|" +
        "APPLICATION_INPUT_INVALID|BASELINE_AREAS_INCOMPLETE|BASELINE_BARTHEL_INCOMPLETE|" +
        "DAILY_CLOSURE_REASON_REQUIRED|VOICE_DICTATION_INPUT_INVALID|DAILY_CHANGE_AREAS_REQUIRED|DAILY_CHANGE_TEMPERATURE_OUT_OF_RANGE|DAILY_CHANGE_AREA_CONTENT_REQUIRED|" +
        "DAILY_CHANGE_AREA_DUPLICATED|DAILY_CHANGE_AREA_OPTION_INVALID|DAILY_CHANGE_PRIORITY_DOCUMENTATION_REQUIRED|" +
        "BASELINE_MULTI_VALUE_INVALID|BASELINE_MULTI_VALUE_EXCLUSIVE|" +
        "BASELINE_OPEN_TEXT_REQUIRED|BASELINE_OPEN_TEXT_WITHOUT_OPTION|BASELINE_AREA_PAYLOAD_INVALID|" +
        "BASELINE_FEEDING_NOT_APPLICABLE_INVALID|BASELINE_COGNITION_ETIOLOGY_INVALID|BASELINE_COGNITION_SOURCE_INVALID|" +
        "BASELINE_COGNITION_REFERENCE_WITHOUT_DATA|BASELINE_BEHAVIOR_PATTERNS_INVALID|BASELINE_BARTHEL_OPTION_INVALID|" +
        "BASELINE_DRAFT_CANCELLATION_REASON_REQUIRED|CLINICAL_EVENT_OBSERVATION_REQUIRED|" +
        "NURSING_ASSESSMENT_VITALS_INVALID|NURSING_ASSESSMENT_TEXT_TOO_LONG|NURSING_ASSESSMENT_EMPTY|REFERENCE_RANGE_INVALID|PROCESS_DEADLINES_INVALID|FAMILY_COMMUNICATION_SCHEDULE_INVALID|" +
        "NURSING_ASSESSMENT_REQUIRED|FAMILY_COMMUNICATION_DECISION_REQUIRED|FAMILY_COMMUNICATION_INVALID|FAMILY_COMMUNICATION_WITHDRAWAL_INVALID|EXCEPTIONAL_CLOSURE_INVALID|TRANSFER_HISTORY_INVALID|APPOINTMENT_SERVICE_INVALID|APPOINTMENT_WINDOW_INVALID|APPOINTMENT_BLOCK_INVALID|APPOINTMENT_REASON_INVALID|APPOINTMENT_REQUEST_INVALID|APPOINTMENT_PROPOSAL_INVALID|APPOINTMENT_MODALITY_UNAVAILABLE|" +
        "FOLLOW_UP_PLAN_REQUIRED|FOLLOW_UP_ACTION_INVALID|FOLLOW_UP_TEAM_INVALID|CLINICAL_EVENT_ESCALATION_REASON_INVALID|" +
        "MEDICAL_ASSESSMENT_TEXT_TOO_LONG|MEDICAL_ASSESSMENT_EMPTY|MEDICAL_ASSESSMENT_REQUIRED|MEDICAL_INDICATIONS_PENDING|MEDICAL_INDICATION_INVALID|" +
        "MEDICAL_INDICATION_INCIDENT_INVALID|MEDICAL_FOLLOW_UP_OBJECTIVE_REQUIRED|MEDICAL_FOLLOW_UP_ALREADY_STARTED|" +
        "URGENT_PROTOCOL_ACTIVATION_INVALID|URGENT_PROTOCOL_ENTRY_INVALID|REFERRAL_REPORT_INVALID|FAMILY_CALL_ATTEMPT_INVALID|" +
        "REFERRAL_REPORT_REQUIRED|REFERRAL_FAMILY_UPDATE_REQUIRED|REFERRAL_CALL_ATTEMPT_REQUIRED|" +
        "ASSESSMENT_CORRECTION_NOT_AVAILABLE|ASSESSMENT_CORRECTION_WINDOW_EXPIRED|ASSESSMENT_RECTIFICATION_WINDOW_OPEN|" +
        "ASSESSMENT_CORRECTION_REASON_INVALID|ASSESSMENT_RECTIFICATION_TEXT_INVALID|RESIDENT_IDENTITY_CORRECTION_INVALID|RESIDENT_PHOTO_INVALID|HEALTH_BACKGROUND_INVALID|CENTER_LOGO_INVALID|RESIDENT_TRANSFER_INVALID|RESIDENT_DISCHARGE_INVALID|RESIDENT_SUSPENSION_INVALID|" +
        "FAMILY_MEMBER_INVALID|FAMILY_AUTHORIZATION_CHANGE_INVALID|EMERGENCY_CONTACT_INVALID|" +
        "ACCOUNT_INVALID|ACCOUNT_SELF_CHANGE|ACCOUNT_OTHER_CENTERS|ACCOUNT_LINK_INVALID|ACCOUNT_LINK_SECOND_FACTOR|PROFILE_UNIT_LAST|ADMIN_PRINCIPAL_LAST|PROFILE_SCOPE_INVALID|UNIT_INVALID|UNIT_HAS_RESIDENTS|BUILDING_INVALID|FLOOR_INVALID|ROOM_INVALID|PLACE_INVALID|STRUCTURE_HAS_ACTIVE_CHILDREN|LAYOUT_HAS_RESIDENTS|CENTER_INVALID|SHIFT_INVALID|TEAM_INVALID|SCHEDULE_INVALID)$",
        RegexOptions.Compiled);

    private static readonly Regex ConflictPattern = new(
        "^(?:IDEMPOTENCY_KEY_REUSED(?:_WITH_DIFFERENT_REQUEST)?|IDEMPOTENCY_OPERATION_IN_PROGRESS|CLINICAL_ACCESS_DECLARATION_INVALID|CLINICAL_DETAIL_READ_NOT_FOUND|" +
        "BASELINE_DRAFT_REVISION_CONFLICT|CLINICAL_EVENT_REVISION_CONFLICT|REFERENCE_RANGES_REVISION_CONFLICT|PROCESS_DEADLINES_REVISION_CONFLICT|FAMILY_COMMUNICATION_SCHEDULE_REVISION_CONFLICT|FAMILY_COMMUNICATION_ALREADY_PUBLISHED|EXCEPTIONAL_CLOSURE_NOT_APPLICABLE|TRANSFER_HISTORY_NOT_APPLICABLE|APPOINTMENT_SERVICE_REVISION_CONFLICT|APPOINTMENT_WINDOW_OVERLAP|APPOINTMENT_SLOT_UNAVAILABLE|APPOINTMENT_SERVICE_DISABLED|APPOINTMENT_LIMIT_REACHED|APPOINTMENT_CHANGE_TOO_LATE|APPOINTMENT_NOT_CHANGEABLE|APPOINTMENT_NOT_FINISHABLE|APPOINTMENT_REQUEST_DISABLED|APPOINTMENT_REQUEST_LIMIT_REACHED|APPOINTMENT_REQUEST_NOT_OPEN|APPOINTMENT_REQUEST_EXPIRED|FAMILY_COMMUNICATION_NOT_PUBLISHED|FAMILY_COMMUNICATION_WITHDRAWN|FAMILY_COMMUNICATION_NOT_VISIBLE|RESIDENT_PHOTO_REFUSED|HEALTH_BACKGROUND_REVISION_CONFLICT|FAMILY_COMMUNICATION_REVISION_CONFLICT|FAMILY_COMMUNICATION_CORRECTION_CLOSED|" +
        "FOLLOW_UP_TRANSFER_NOT_PENDING|MEDICAL_INDICATION_REVISION_CONFLICT|REFERRAL_REPORT_CHANGED|" +
        "REFERRAL_REPORT_ALREADY_SIGNED|ASSESSMENT_CORRECTION_CONFLICT|RESIDENT_IDENTITY_CORRECTION_CONFLICT|" +
        "FAMILY_AUTHORIZATION_CONFLICT|FAMILY_PORTAL_ACCESS_CONFLICT|FAMILY_MEMBER_CONFLICT|EMERGENCY_CONTACT_CONFLICT|ACCOUNT_SUBJECT_TAKEN|ACCOUNT_CHANGE_CONFLICT|" +
        "PROFILE_SCOPE_DUPLICATE|UNIT_CODE_TAKEN|UNIT_NAME_TAKEN|UNIT_CHANGE_CONFLICT|BUILDING_NAME_TAKEN|FLOOR_NAME_TAKEN|ROOM_NAME_TAKEN|PLACE_NAME_TAKEN|PLACE_OCCUPIED|RESIDENT_TRANSFER_CONFLICT|RESIDENT_STATUS_CONFLICT|STRUCTURE_CHANGE_CONFLICT|CENTER_CODE_TAKEN|SHIFT_NAME_TAKEN|TEAM_NAME_TAKEN|SCHEDULING_CHANGE_CONFLICT|SCHEDULE_CONFLICTS)$", RegexOptions.Compiled);

    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> PositionFailures = new()
    {
        ["POSITION_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Revisa los datos del cargo: el nombre es obligatorio (hasta 100 caracteres), la nota admite hasta 500 y las unidades tienen que ser de tu ámbito."),
        ["POSITION_OCCUPANT_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Elige una cuenta del centro o escribe un nombre (hasta 200 caracteres), pero no las dos cosas."),
        ["POSITION_CYCLE"] = (ApplicationFailureCode.InvalidInput, "Un cargo no puede depender de sí mismo ni de uno de sus subordinados."),
        ["POSITION_NAME_TAKEN"] = (ApplicationFailureCode.Conflict, "Ya existe un cargo con ese nombre en el centro."),
        ["POSITION_SINGLE_OCCUPANT"] = (ApplicationFailureCode.Conflict,
            "Un cargo de una sola persona no puede tener más de una: quita antes a las demás."),
        ["POSITION_HAS_OCCUPANTS"] = (ApplicationFailureCode.Conflict, "Quita antes a las personas que ocupan este cargo."),
        ["POSITION_HAS_SUBORDINATES"] = (ApplicationFailureCode.Conflict,
            "Hay cargos activos que dependen de este: cámbiales el superior o inactívalos antes."),
        ["POSITION_INACTIVE"] = (ApplicationFailureCode.Conflict, "El cargo está inactivo: reactívalo para ponerle personas."),
        ["POSITION_SUPERIOR_INACTIVE"] = (ApplicationFailureCode.Conflict,
            "Su cargo superior está inactivo: reactiva antes ese cargo o elige otro superior."),
        ["POSITION_TEMPLATE_NOT_EMPTY"] = (ApplicationFailureCode.Conflict, "La plantilla solo se carga cuando el centro aún no tiene cargos."),
        ["POSITION_CHANGE_CONFLICT"] = (ApplicationFailureCode.Conflict,
            "El cargo ya estaba así, o alguien lo ha cambiado mientras tanto: vuelve a cargar la pantalla."),
    };

    /// <summary>Módulos opcionales por centro (ADR 0015, script 0098): cada fallo dice qué pasa. Los triggers de la base de datos lanzan CENTER_MODULE_*.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> ModuleFailures = new()
    {
        ["MODULE_NOT_AVAILABLE"] = (ApplicationFailureCode.AccessDenied, "Este módulo no está disponible en tu centro."),
        ["MODULE_READ_ONLY"] = (ApplicationFailureCode.Conflict,
            "Este módulo está en solo lectura: puedes consultar lo registrado, pero no crear ni cambiar nada."),
        ["MODULE_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Revisa los datos del módulo: referencias sin nombres de personas, fechas de vigencia, canal y condiciones comprobadas."),
        ["MODULE_CENTER_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "El centro no existe o no está activo: en un centro inactivo se puede apagar un módulo, pero no activarlo."),
        ["MODULE_CHANGE_CONFLICT"] = (ApplicationFailureCode.Conflict, "El módulo ya estaba así en ese centro, o alguien lo ha cambiado mientras tanto: vuelve a cargar la pantalla."),
        ["MODULE_DEPENDENCY_MISSING"] = (ApplicationFailureCode.Conflict, "Falta activar antes un módulo del que este depende."),
    };

    /// <summary>Zona horaria por centro (script 0109): cada fallo dice qué pasa. Los triggers de la base de datos lanzan CENTER_TIMEZONE_*.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> CenterTimeZoneFailures = new()
    {
        ["CENTER_TIMEZONE_INVALID"] = (ApplicationFailureCode.InvalidInput, "Elige una zona horaria de la lista."),
        ["CENTER_TIMEZONE_REASON_INVALID"] = (ApplicationFailureCode.InvalidInput, "Elige el motivo del cambio de zona horaria."),
        ["CENTER_TIMEZONE_CENTER_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "El centro no existe, o es el de Plataforma, que usa siempre la hora de la península: su zona no se cambia."),
        ["CENTER_TIMEZONE_CONFLICT"] = (ApplicationFailureCode.Conflict,
            "El centro ya tiene esa zona horaria, o alguien la ha cambiado mientras tanto: vuelve a cargar la pantalla."),
        ["CENTER_TIMEZONE_SEQUENCE_INVALID"] = (ApplicationFailureCode.Conflict,
            "El centro ya tiene esa zona horaria, o alguien la ha cambiado mientras tanto: vuelve a cargar la pantalla."),
        ["CENTER_TIMEZONE_IMPACT_CHANGED"] = (ApplicationFailureCode.Conflict,
            "Han cambiado las franjas o las citas afectadas desde que las viste: revisa los números y confirma otra vez."),
    };

    /// <summary>«Mis turnos» (script 0146) y los turnos del día (script 0148).</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> StaffScheduleFailures = new()
    {
        ["STAFF_SCHEDULE_DISABLED"] = (ApplicationFailureCode.Conflict, "Tu centro no tiene activado «Mis turnos»."),
        ["STAFF_SCHEDULE_REVISION_CONFLICT"] = (ApplicationFailureCode.Conflict, "Alguien ha cambiado esto mientras tanto, o ya estaba así: revisa cómo está ahora."),
        ["STAFF_SCHEDULE_CONFIRMATION_REQUIRED"] = (ApplicationFailureCode.InvalidInput, "Para activarlo tienes que confirmar que el centro ha informado al personal."),
        ["DAY_SHIFTS_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Los turnos del día tienen que estar activos y cubrir las 24 horas sin pisarse: cada uno acaba justo cuando empieza el siguiente. Si el centro cierra por día, no marques ninguno."),
        ["DAY_SHIFTS_REVISION_CONFLICT"] = (ApplicationFailureCode.Conflict, "Alguien ha cambiado los turnos del día mientras tanto, o ya estaban así: revisa cómo están ahora."),
        ["DAY_SHIFT_STALE"] = (ApplicationFailureCode.InvalidInput, ApplicationResultRunner.DayShiftStaleMessage),
        ["SHIFT_IS_DAY_SHIFT"] = (ApplicationFailureCode.InvalidInput, "Este turno es uno de los turnos del día. Cambia antes los turnos del día y después inactívalo."),
    };

    /// <summary>Si el fallo lo explica ya la vuelta de Urgencias: las pantallas que avisan de un cambio de otra persona enseñan entonces este texto.</summary>
    public static bool IsEmergencyReturnFailure(ApplicationFailure error) => EmergencyReturnFailures.Values.Any(f => f.Text == error.Message);

    /// <summary>El episodio del que se venía ya no admite el enlace: la pantalla lo reconoce por este texto, conserva lo escrito y deja guardarlo sin enlace.</summary>
    public const string LinkedEventNotApplicableMessage =
        "No se ha guardado: ya no se puede enlazar con el episodio del que venías, porque se ha anulado su vuelta de Urgencias o ya no está entre los tuyos. "
        + "Lo que has escrito sigue aquí. Si lo guardas ahora, el evento se registra sin enlace.";

    /// <summary>Vuelta de Urgencias en el mismo episodio (scripts 0147 y 0149).</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> EmergencyReturnFailures = new()
    {
        ["EMERGENCY_RETURN_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: faltan la fecha y hora de llegada o qué hay del informe del hospital, o algún texto es más largo de lo que se admite."),
        ["EMERGENCY_RETURN_SUMMARY_REQUIRED"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: con informe, resume al menos uno de los cuatro apartados. Si no dice nada nuevo, elige «Sin nuevas indicaciones»."),
        ["EMERGENCY_RETURN_ARRIVAL_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: la hora de llegada no puede ser futura ni anterior a la firma del informe de derivación."),
        ["EMERGENCY_RETURN_ARRIVAL_BEFORE_TEST"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: hay una indicación marcada como realizada en el hospital un día posterior a esa llegada. Revisa la fecha o anula antes esa marca."),
        ["EMERGENCY_RETURN_REASON_REQUIRED"] = (ApplicationFailureCode.InvalidInput, "No se ha anulado: elige el motivo."),
        ["EMERGENCY_RETURN_NOT_APPLICABLE"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: el episodio ha cambiado y ya no admite esto. Abre el episodio y revisa cómo está ahora."),
        ["RETURN_ASSESSMENT_EMPTY"] = (ApplicationFailureCode.InvalidInput, "No se ha guardado: escribe al menos uno de los tres textos de la valoración."),
        ["RETURN_ASSESSMENT_ONLY_AUTHOR"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: esta valoración solo la corrige quien la escribió. Puedes añadir la tuya."),
        ["RETURN_PENDING_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: di qué falta (500 caracteres como máximo), a qué perfil le toca y para qué día."),
        ["RETURN_PENDING_RESULT_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: elige si se ha conseguido; si no, explica por qué en la nota (500 caracteres como máximo)."),
        ["RETURN_PENDING_NEEDS_ESCALATION"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: Medicina no ve este episodio. Para dejarle un pendiente, antes hay que escalarlo."),
        ["RETURN_PENDING_OPEN"] = (ApplicationFailureCode.Conflict,
            "No se puede cerrar: queda algún pendiente de la vuelta de Urgencias sin resolver. Resuélvelo o anúlalo en el detalle del episodio."),
        ["URGENT_PROTOCOL_ALREADY_USED"] = (ApplicationFailureCode.Conflict,
            "Este episodio ya tuvo un protocolo urgente y no admite otro. Si vuelve a haber una urgencia, registra un episodio nuevo."),
        ["ASSESSMENT_BEFORE_REFERRAL"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: esta valoración es de antes de la derivación y se conserva como estaba. Anota lo de ahora en la valoración de la vuelta."),
        ["HOSPITAL_MARK_SOURCE_REQUIRED"] = (ApplicationFailureCode.InvalidInput, "No se ha guardado: elige cómo consta que se hizo."),
        ["HOSPITAL_MARK_DATE_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "No se ha guardado: el día de la prueba no puede ser anterior al de la derivación ni posterior al de la llegada. Si no lo sabes, déjalo en blanco."),
        ["HOSPITAL_MARK_NOT_APPLICABLE"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: la indicación ha cambiado y ya no admite esto. Revisa en el detalle cómo está ahora."),
        ["LINKED_EVENT_NOT_APPLICABLE"] = (ApplicationFailureCode.Conflict, LinkedEventNotApplicableMessage),
    };

    /// <summary>Asistencia del Centro de Día (ADR 0019, script 0115): cada fallo dice qué pasa. Los códigos ATTENDANCE_* son los de la aplicación y los disparadores de la base de datos los traducen el almacén.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> AttendanceFailures = new()
    {
        ["ATTENDANCE_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Revisa lo anotado: si no vino, elige por qué; la nota solo con «Otro motivo», de una línea y de 80 caracteres como máximo; y la pauta necesita al menos un día."),
        ["ATTENDANCE_DISABLED"] = (ApplicationFailureCode.Conflict, "La asistencia no está activada en este centro."),
        ["ATTENDANCE_NEEDS_DAY_UNIT"] = (ApplicationFailureCode.Conflict,
            "Para activar la asistencia, el centro necesita al menos una unidad de Centro de Día activa. Reactiva una en Estructura del centro y vuelve a intentarlo."),
        ["ATTENDANCE_REVISION_CONFLICT"] = (ApplicationFailureCode.Conflict, "Alguien ha cambiado esto mientras tanto, o ya estaba así: vuelve a cargar la pantalla."),
        ["ATTENDANCE_DATE_NOT_ALLOWED"] = (ApplicationFailureCode.InvalidInput,
            "Esa fecha no se puede anotar: no puede ser futura y, desde Auxiliar, solo hasta 7 días atrás (pídelo a Enfermería o Medicina)."),
        ["ATTENDANCE_BEFORE_RECORD"] = (ApplicationFailureCode.InvalidInput, "Ese día la persona todavía no tenía ficha en el centro: no se puede anotar."),
        ["ATTENDANCE_ABSENCE_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Revisa la ausencia: el último día no puede ser anterior al primero, dura 90 días como máximo, y no se puede anular ni acortar una ausencia ya anulada o más allá de su fin."),
        ["ATTENDANCE_PATTERN_DATE_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "La fecha de la pauta no puede ser anterior a la de la pauta que está en vigor ni más de 90 días posterior a hoy."),
        ["ATTENDANCE_PATTERN_REPLACES_SCHEDULED"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: hay un cambio programado y esta pauta lo sustituiría. Si es lo que quieres, marca «Sustituir el cambio programado» y guarda otra vez."),
        ["ATTENDANCE_ABSENCE_OVERLAP"] = (ApplicationFailureCode.Conflict, "Esa persona ya tiene una ausencia programada que coincide con esas fechas."),
        ["ATTENDANCE_ABSENCE_BEFORE_STAGE"] = (ApplicationFailureCode.InvalidInput,
            "La ausencia no puede empezar antes del día en que la persona entró en su unidad de Centro de Día."),
        ["ATTENDANCE_RECTIFICATION_NOT_ALLOWED"] = (ApplicationFailureCode.Conflict,
            "No se ha guardado: la situación de la persona ha cambiado y esto se corrige ahora en «Asistencia», como lo de las demás personas."),
        ["ATTENDANCE_RECTIFICATION_INCOMPLETE"] = (ApplicationFailureCode.InvalidInput, "No se ha guardado: elige cómo debe quedar y por qué se corrige."),
        ["ATTENDANCE_RECTIFICATION_NOTHING"] = (ApplicationFailureCode.InvalidInput, "No se ha guardado: ese día no tiene nada anotado, y aquí solo se corrige lo que ya está."),
        ["ATTENDANCE_NOT_IN_DAY_UNIT"] = (ApplicationFailureCode.InvalidInput,
            "La asistencia solo se anota de quien está en una unidad de Centro de Día: esa persona no lo estaba ese día o, para una pauta o una ausencia nueva, no lo está ahora."),
    };

    /// <summary>Regreso a casa del Centro de Día (ADR 0021, script 0130). REGRESO_NEEDS_DAY_UNIT lo lanza la base cuando una operación dejaría al centro sin unidad de día con una función encendida.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> ReturnHomeFailures = new()
    {
        ["REGRESO_INVALID"] = (ApplicationFailureCode.InvalidInput, "Revisa lo elegido: falta marcar alguna confirmación o elegir una opción de la lista."),
        ["REGRESO_NAME_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Escribe solo el nombre y los apellidos, en una línea de 2 a 60 caracteres: sin cifras, paréntesis, comas ni otros signos."),
        ["REGRESO_DECLARATION_REQUIRED"] = (ApplicationFailureCode.InvalidInput, "No se ha guardado: falta marcar que consta por escrito."),
        ["REGRESO_DISABLED"] = (ApplicationFailureCode.Conflict, "Esta función no está activada en este centro."),
        ["REGRESO_FUNCTION_NEEDS_DAY_UNIT"] = (ApplicationFailureCode.Conflict,
            "Para activarla, el centro necesita al menos una unidad de Centro de Día activa. Reactiva una en Estructura del centro y vuelve a intentarlo."),
        ["REGRESO_NEEDS_DAY_UNIT"] = (ApplicationFailureCode.Conflict,
            "El centro tiene activada alguna función de «Regreso a casa»: antes de dejarlo sin unidades de Centro de Día, su Administración tiene que desactivarla."),
        ["REGRESO_REVISION_CONFLICT"] = (ApplicationFailureCode.Conflict, "Alguien ha cambiado esto mientras tanto, o ya estaba así: vuelve a cargar la pantalla."),
        ["REGRESO_NOT_IN_DAY_UNIT"] = (ApplicationFailureCode.InvalidInput, "Esa persona no está ahora en una unidad de Centro de Día."),
        ["REGRESO_RESTRICTION_LIMIT"] = (ApplicationFailureCode.Conflict,
            "Esa persona ya tiene 5 restricciones de entrega, que es el máximo. Antes de anotar otra, Administración tiene que retirar una."),
        ["REGRESO_NAME_DUPLICATE"] = (ApplicationFailureCode.Conflict, "Ese nombre ya está anotado en las restricciones de esa persona."),
        ["REGRESO_RESTRICTION_INVALID"] = (ApplicationFailureCode.Conflict, "Esa restricción ya no está como la veías: vuelve a cargar la pantalla."),
    };

    /// <summary>Tipo de servicio del centro y de sus unidades (ADR 0017 y 0020, scripts 0113 y 0126): cada fallo dice qué pasa. Los procedimientos y los disparadores de la base de datos lanzan
    /// CENTER_SERVICE_TYPE_* y UNIT_SERVICE_TYPE_*.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> CenterServiceTypeFailures = new()
    {
        [ResidApp.Domain.Structure.CenterLayout.RoomUnitNotResidenceCode] = (ApplicationFailureCode.Conflict, ResidApp.Domain.Structure.CenterLayout.RoomUnitNotResidenceText),
        ["CENTER_SERVICE_TYPE_INVALID"] = (ApplicationFailureCode.InvalidInput, "Elige el tipo de servicio: Residencia o Centro de Día."),
        ["CENTER_SERVICE_TYPE_CENTER_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "El centro no existe, es el de Plataforma, o ofrece más de un servicio: con varios, el tipo se corrige unidad a unidad."),
        ["CENTER_SERVICE_TYPE_SEQUENCE_INVALID"] = (ApplicationFailureCode.Conflict,
            "El centro ya tiene ese tipo de servicio, o alguien lo ha cambiado mientras tanto: vuelve a cargar la pantalla."),
        ["CENTER_SERVICE_TYPE_NOT_EMPTY"] = (ApplicationFailureCode.Conflict,
            "El centro ya tiene personas dadas de alta (residentes o familiares): su tipo de servicio no se puede cambiar. Si se eligió mal, hay que crear un centro nuevo."),
        ["CENTER_SERVICE_TYPE_FORBIDDEN"] = (ApplicationFailureCode.AccessDenied, "Solo Plataforma puede cambiar los servicios de un centro, crear sus unidades cuando ofrece más de uno y corregir el tipo de una unidad."),
        ["CENTER_SERVICE_TYPE_HISTORY_IMMUTABLE"] = (ApplicationFailureCode.Conflict, "La constancia del tipo de servicio no se puede modificar ni borrar."),
        ["CENTER_SERVICE_TYPE_HISTORY_MISSING"] = (ApplicationFailureCode.Conflict, "El tipo de servicio no se puede cambiar sin su constancia."),
        ["CENTER_SERVICE_TYPE_HAS_ROOMS"] = (ApplicationFailureCode.Conflict,
            "El centro tiene habitaciones activas, y un Centro de Día no tiene habitaciones: antes de corregirlo, la Administración del centro tiene que desactivarlas."),
        ["UNIT_SERVICE_TYPE_INVALID"] = (ApplicationFailureCode.Conflict, "El servicio del centro ha cambiado mientras tanto: vuelve a cargar la pantalla y crea la unidad otra vez."),
        ["UNIT_CREATE_PLATFORM_ONLY"] = (ApplicationFailureCode.Conflict, UnitCreatePlatformOnlyMessage),
        ["UNIT_SERVICE_NOT_OFFERED"] = (ApplicationFailureCode.Conflict, UnitServiceNotOfferedMessage),
        // B2 (ADR 0020, decididos por Orlando el 2026-12-09): lo que ve Plataforma al añadir o quitar un servicio, crear una unidad o corregir su tipo.
        ["CENTER_SERVICE_PRESENT"] = (ApplicationFailureCode.Conflict, "El centro ya ofrece ese servicio, o alguien lo ha añadido mientras tanto: vuelve a cargar la pantalla."),
        ["CENTER_SERVICE_ABSENT"] = (ApplicationFailureCode.Conflict, "El centro no ofrece ese servicio, o alguien lo ha dado de baja mientras tanto: vuelve a cargar la pantalla."),
        ["CENTER_SERVICE_LAST"] = (ApplicationFailureCode.Conflict,
            "No se puede dar de baja el único servicio del centro. Si se dio de alta con un servicio equivocado, usa «Corregir un error de alta»."),
        ["CENTER_SERVICE_HAS_UNITS"] = (ApplicationFailureCode.Conflict,
            "El centro tiene unidades activas de ese servicio: su Administración tiene que desactivarlas antes de dar de baja el servicio."),
        ["CENTER_SERVICE_REQUEST_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "La petición del centro no es válida: elige el canal e indica una fecha de recepción que no sea futura ni de hace más de un año."),
        ["UNIT_SERVICE_TYPE_HAS_ROOMS"] = (ApplicationFailureCode.Conflict,
            "La unidad tiene habitaciones activas y un Centro de Día no tiene habitaciones: la Administración del centro tiene que desactivarlas antes de corregir su tipo."),
        ["FAMILY_SCHEDULE_SERVICE_INVALID"] = (ApplicationFailureCode.Conflict, ScheduleServicesMismatchMessage),
        ["UNIT_NAME_TAKEN"] = (ApplicationFailureCode.Conflict, "Ya existe una unidad con ese nombre en el centro."),
        ["UNIT_CODE_TAKEN"] = (ApplicationFailureCode.Conflict, "Ya existe una unidad con un código igual: cambia un poco el nombre de la unidad."),
        ["UNIT_SERVICE_TYPE_UNIT_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "La unidad no existe en este centro, o falta su nombre o su código: vuelve a cargar la pantalla."),
        ["UNIT_SERVICE_TYPE_SINGLE_SERVICE"] = (ApplicationFailureCode.Conflict,
            "El centro ofrece un solo servicio: sus unidades toman ese tipo y no se eligen ni se corrigen una a una. Para elegirlo, añade antes el segundo servicio."),
        ["UNIT_SERVICE_TYPE_UNCHANGED"] = (ApplicationFailureCode.Conflict,
            "La unidad ya es de ese servicio, o alguien lo ha cambiado mientras tanto: vuelve a cargar la pantalla."),
        ["UNIT_SERVICE_TYPE_IMMUTABLE"] = (ApplicationFailureCode.Conflict,
            "El tipo de esta unidad no se puede cambiar: una unidad que ya ha tenido personas no cambia nunca. Para reconvertirla, crea otra unidad, traslada a cada persona y desactiva la antigua."),
        ["FAMILY_COMMUNICATION_SCHEDULE_SEVERAL_SERVICES"] = (ApplicationFailureCode.Conflict,
            "Este centro ofrece más de un servicio y cada uno tiene su horario de comunicados: se ven y se cambian en la pantalla del horario por servicio. Vuelve a cargar la pantalla."),
        ["FAMILY_COMMUNICATION_SCHEDULE_SINGLE_SERVICE"] = (ApplicationFailureCode.Conflict,
            "Este centro ofrece un solo servicio, o lo ha cambiado mientras tanto: vuelve a cargar la pantalla del horario."),
        ["FAMILY_COMMUNICATION_SCHEDULE_UNAVAILABLE"] = (ApplicationFailureCode.Unavailable,
            "No se ha podido saber qué horario de comunicados le corresponde a esta persona, así que no se ha guardado nada. Vuelve a intentarlo y, si sigue igual, avisa a Plataforma."),
    };

    /// <summary>Citas externas de los residentes (script 0101): cada fallo dice qué pasa. Los triggers de la base de datos lanzan los mismos códigos. Una cita que no existe o que
    /// no está en el ámbito de quien la pide dan el mismo error (acceso denegado), sin distinguirlas.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> ExternalAppointmentFailures = new()
    {
        ["EXTERNAL_APPOINTMENT_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Revisa los datos de la cita: el día no puede ser anterior a hoy, el lugar y «qué preparar» son una sola línea corta y la reprogramación y la cancelación llevan un motivo."),
        ["EXTERNAL_APPOINTMENT_NOT_FOUND"] = (ApplicationFailureCode.AccessDenied, "No tienes acceso a esta cita."),
        ["EXTERNAL_APPOINTMENT_REVISION_CONFLICT"] = (ApplicationFailureCode.Conflict, "Otra persona ha cambiado esta cita: vuelve a cargarla y revisa los cambios."),
        ["EXTERNAL_APPOINTMENT_VERSION_INVALID"] = (ApplicationFailureCode.Conflict, "Otra persona ha cambiado esta cita: vuelve a cargarla y revisa los cambios."),
        ["EXTERNAL_APPOINTMENT_CLOSED"] = (ApplicationFailureCode.Conflict, "La cita ya está cerrada (realizada, no se acudió o cancelada) y no se puede cambiar."),
        ["EXTERNAL_APPOINTMENT_MAIL_NEEDS_FAMILY"] = (ApplicationFailureCode.Conflict, "Primero abre las citas externas a las familias: sin eso no hay a quién avisar por correo."),
    };

    /// <summary>Anonimizar a un familiar (script 0087): cada fallo dice qué pasa y qué hacer. Los triggers de la base de datos lanzan los mismos códigos.</summary>
    private static readonly Dictionary<string, (ApplicationFailureCode Code, string Text)> FamilyAnonymizationFailures = new()
    {
        ["FAMILY_ANONYMIZATION_INVALID"] = (ApplicationFailureCode.InvalidInput,
            "Elige quién lo pide y marca la casilla de confirmación: hay que comprobar la identidad y es algo que no se puede deshacer."),
        ["FAMILY_ANONYMIZATION_NOT_PRINCIPAL"] = (ApplicationFailureCode.AccessDenied,
            "Solo la Administración principal del centro puede anonimizar a un familiar. Pásale la petición."),
        ["FAMILY_ANONYMIZATION_BLOCKED"] = (ApplicationFailureCode.Conflict,
            "Es contacto urgente o representante legal de algún residente: cámbialo antes de anonimizarlo."),
        ["FAMILY_ANONYMIZATION_ALREADY"] = (ApplicationFailureCode.Conflict, "Este familiar ya está anonimizado: no se puede cambiar."),
        ["FAMILY_MEMBER_ANONYMIZED_IMMUTABLE"] = (ApplicationFailureCode.Conflict, "Este familiar ya está anonimizado: no se puede cambiar."),
    };

    public static async Task<ApplicationResult<T>> RunAsync<T>(Func<Task<T>> run)
    {
        try
        {
            return ApplicationResult<T>.Success(await run());
        }
        catch (Exception error)
        {
            var failure = Normalize(error);
            Observe(error, failure);
            return ApplicationResult<T>.Failed(failure);
        }
    }

    /// <summary>Quien deja constancia técnica de los fallos (hallazgo A4 de seguridad). El runner convierte toda excepción en un mensaje genérico para el
    /// usuario; sin esto no quedaría ningún rastro. Recibe la excepción original y el fallo ya normalizado, y decide qué se escribe (ver
    /// <c>TechnicalFailureLog</c> en Infrastructure): nunca el mensaje de la excepción tal cual, que puede llevar datos personales.</summary>
    public static Action<Exception, ApplicationFailure>? FailureObserver { get; set; }

    private static void Observe(Exception error, ApplicationFailure failure)
    {
        try
        {
            FailureObserver?.Invoke(error, failure);
        }
        catch (Exception)
        {
            // Registrar un fallo nunca debe tumbar la operación ni cambiar su resultado.
        }
    }

    /// <summary>Dos conflictos de las unidades que la pantalla de la Administración muestra con este texto y no con su texto genérico de conflicto.</summary>
    public const string UnitCreatePlatformOnlyMessage =
        "Este centro ofrece más de un servicio: una unidad nueva la crea Plataforma, que necesita saber de qué servicio es. Pídeselo a Plataforma.";

    public const string UnitServiceNotOfferedMessage = "El centro ya no ofrece el servicio de esta unidad: no se puede reactivar.";

    /// <summary>El horario por servicio enviado sin exactamente los servicios del centro: la pantalla lo reconoce por este texto y no dice que otra persona haya cambiado nada.</summary>
    public const string ScheduleServicesMismatchMessage = "El servicio de ese horario no es uno de los que ofrece el centro: vuelve a cargar la pantalla.";

    /// <summary>El alta sin cama en una unidad con camas libres (CJ, foto 3.1): el formulario lo reconoce por este texto.</summary>
    public const string PlaceRequiredMessage = "Esta unidad tiene camas libres: elige una o «Pendiente de asignar».";

    /// <summary>Reactivar en otra unidad con un episodio abierto o un basal a medias en la de antes: la pantalla lo reconoce por este texto.</summary>
    public const string ReactivationOtherUnitMessage =
        "Tiene un episodio abierto o un basal a medias en otra unidad. Reactívalo en la que tenía al darle de baja («última unidad»; si esa unidad " +
        "está inactiva, reactívala antes) y trasládalo después: el traslado se lleva los episodios abiertos y cancela el basal a medias.";

    /// <summary>Una baja o un traslado entre la autorización y la escritura: las pantallas lo reconocen por este texto.</summary>
    public const string ResidentChangedMessage =
        "No se ha guardado: mientras lo registrabas, el residente se ha dado de baja o ha cambiado de unidad. Comprueba su situación antes de volver a registrarlo.";

    public const string ResidentSuspendedMessage =
        "El residente está suspendido por un ingreso hospitalario: no se puede actuar sobre él hasta que Administración reanude su atención.";

    /// <summary>El formulario llevaba un turno del día que ya no es ni el que está en curso ni el anterior (script 0148): la pantalla lo reconoce por este texto
    /// para no perder lo escrito.</summary>
    public const string DayShiftStaleMessage = "No se ha guardado: el turno ha cambiado desde que abriste la pantalla. Ábrela otra vez y repítelo.";

    /// <summary>Anotar, al volver, una indicación de un episodio que cerró la suspensión (CJ, 2026-12-26): la pantalla lo reconoce por este texto.</summary>
    public const string IndicationClosedAtSuspensionMessage =
        "No se ha guardado: el episodio de esta indicación se cerró al suspender al residente por un ingreso hospitalario. " +
        "Si hace falta, Medicina la vuelve a indicar en un evento nuevo.";

    /// <summary>Una baja que no es por fallecimiento con episodios abiertos (CJ, 2026-12-08): la pantalla lo reconoce por este texto.</summary>
    public const string DischargeOpenEventsMessage =
        "No se puede dar la baja: tiene episodios abiertos. Salvo por fallecimiento, antes tienen que cerrarlos Enfermería o Medicina: " +
        "avísales con «Avisar a Enfermería y Medicina», en esta misma pantalla. Si está suspendido, reanuda antes su atención en la ficha.";

    /// <summary>Avisar de una baja sin episodios abiertos o con el residente suspendido (script 0139).</summary>
    public const string DischargeNoticeNotApplicableMessage =
        "No se ha avisado: ya no tiene episodios abiertos (puedes darle la baja) o está suspendido (reanuda antes su atención en la ficha).";

    public const string DischargeClosureInvalidMessage =
        "No se ha cerrado: escribe el motivo del cierre por baja, de 300 caracteres como mucho.";

    public const string DischargeClosureNotApplicableMessage =
        "No se ha cerrado por baja: este episodio ya no está abierto, no lo llevas tú o tiene una derivación a Urgencias, que se cierra con su llamada y su actualización a la familia.";

    public const string DischargeNoticeGoneMessage =
        "No se ha cerrado: ya no hay un aviso de baja vigente para este residente (se ha retirado, ha caducado o ya se ha dado la baja). Si el episodio sigue abierto, ciérralo con su valoración.";

    /// <summary>Suspender con un episodio en protocolo urgente, que es donde se deriva a Urgencias (CJ, 2026-12-17): la pantalla lo reconoce por este texto.</summary>
    public const string SuspendUnfinishedReferralMessage =
        "No se puede suspender: tiene sin cerrar un episodio con protocolo urgente o derivación a Urgencias. " +
        "Antes tiene que cerrarlo Enfermería o Medicina; después podrás suspenderlo.";

    /// <summary>«Sigue igual» sobre un basal al que ya no le toca la pregunta anual, también al pulsar dos veces (script 0145).</summary>
    public const string BaselineConfirmationNotApplicableMessage =
        "Ya no hace falta contestar: este basal ya se ha confirmado, se ha firmado uno nuevo o se está reevaluando, o el residente acaba de volver de un ingreso. " +
        "No se ha anotado nada más.";

    /// <summary>Un motivo que no encaja con que haya o no un basal firmado (Orlando, 2026-12-17): la pantalla vuelve a ofrecer solo los que valen.</summary>
    public const string BaselineReasonMismatchMessage =
        "No se ha creado el borrador: «Alta» es el motivo del primer basal, y los otros son para cuando el residente ya tiene uno firmado. " +
        "Elige uno de los que salen ahora en la lista.";

    /// <summary>Un área o el Barthel del borrador del basal guardados por otra persona (o en otra pestaña) mientras estaban abiertos: no se pisan, y la pantalla, que
    /// lo reconoce por este texto, vuelve a abrirlos como están ahora.</summary>
    public const string BaselineDraftPartChangedMessage =
        "No se ha guardado: mientras lo tenías abierto, se ha vuelto a guardar. Aquí tienes cómo está ahora: revísalo y guarda de nuevo si hace falta.";

    /// <summary>Crear el borrador del basal desde una pantalla abierta antes de que otra persona (u otra pestaña) empezara uno: solo puede haber uno activo, y la
    /// pantalla, al volver, enseña el que hay.</summary>
    public const string BaselineDraftAlreadyActiveMessage =
        "No se ha creado: mientras tenías abierta esta pantalla, se ha empezado otro borrador para este residente (solo puede haber uno). Aquí tienes el que hay ahora.";

    /// <summary>Con el código por correo, dar acceso o invitar a un familiar sin dirección: las pantallas lo reconocen por este texto.</summary>
    public const string FamilyEmailRequiredMessage =
        "Este familiar no tiene correo en su ficha y lo necesita para entrar en el portal: añádelo antes.";

    public const string FamilyNoticesRequestRequiredMessage =
        "Para volver a activar los avisos, marca «Esta persona me ha pedido volver a recibir los avisos».";

    public static ApplicationFailure Normalize(Exception error)
    {
        var message = error.Message;
        var code = ApplicationFailureCode.Unavailable;

        if (message == FamilyAccessCodes.EmailRequired)
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput, FamilyEmailRequiredMessage);
        }

        if (message == FamilyMember.NoticesRequestRequiredCode)
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput, FamilyNoticesRequestRequiredMessage);
        }

        if (message == "PLACE_REQUIRED")
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput, PlaceRequiredMessage);
        }

        if (message == "RESIDENT_REACTIVATION_OTHER_UNIT")
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput, ReactivationOtherUnitMessage);
        }

        if (message == "RESIDENT_DISCHARGE_OPEN_EVENTS")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, DischargeOpenEventsMessage);
        }

        if (message == "RESIDENT_SUSPEND_UNFINISHED_REFERRAL")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, SuspendUnfinishedReferralMessage);
        }

        if (message == ResidApp.Domain.Residents.DischargeNotice.NoticeNotApplicableCode)
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, DischargeNoticeNotApplicableMessage);
        }

        if (message == ResidApp.Domain.Residents.DischargeNotice.ClosureInvalidCode)
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput, DischargeClosureInvalidMessage);
        }

        if (message == ResidApp.Domain.Residents.DischargeNotice.ClosureNotApplicableCode)
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, DischargeClosureNotApplicableMessage);
        }

        if (message == ResidApp.Domain.Residents.DischargeNotice.NoticeGoneCode)
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, DischargeNoticeGoneMessage);
        }

        if (message == "RESIDENT_CHANGED_WHILE_REGISTERING")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, ResidentChangedMessage);
        }

        if (message == "BASELINE_DRAFT_REVISION_CONFLICT")
        {
            // La firma vuelve a la confirmación, que ya enseña el borrador como está ahora.
            return new ApplicationFailure(ApplicationFailureCode.Conflict,
                "El borrador ha cambiado desde que abriste esta pantalla, así que no se ha firmado. Revísalo aquí y vuelve a firmarlo.");
        }

        if (message == "BASELINE_DRAFT_PART_CHANGED")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, BaselineDraftPartChangedMessage);
        }

        if (message == "BASELINE_DRAFT_ALREADY_ACTIVE")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, BaselineDraftAlreadyActiveMessage);
        }

        if (message == "BASELINE_DRAFT_CANCELLATION_REASON_TOO_LONG")
        {
            return new ApplicationFailure(ApplicationFailureCode.InvalidInput,
                $"No se ha cancelado: el motivo puede tener como mucho {CancelBaselineDraftInput.AbsentCreatorReasonMaxLength} caracteres.");
        }

        if (message == "BASELINE_CONFIRMATION_NOT_APPLICABLE")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, BaselineConfirmationNotApplicableMessage);
        }

        if (message == "BASELINE_DRAFT_REASON_MISMATCH")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, BaselineReasonMismatchMessage);
        }

        if (message == "RESIDENT_SUSPENDED")
        {
            // Script 0041: la base de datos impide escribir sobre un residente suspendido por un ingreso hospitalario prolongado.
            return new ApplicationFailure(ApplicationFailureCode.Conflict, ResidentSuspendedMessage);
        }

        if (message == "MEDICAL_INDICATION_CLOSED_AT_SUSPENSION")
        {
            return new ApplicationFailure(ApplicationFailureCode.Conflict, IndicationClosedAtSuspensionMessage);
        }

        if (FamilyAnonymizationFailures.TryGetValue(message, out var anonymization))
        {
            return new ApplicationFailure(anonymization.Code, anonymization.Text);
        }

        if (ExternalAppointmentFailures.TryGetValue(message, out var externalAppointment))
        {
            return new ApplicationFailure(externalAppointment.Code, externalAppointment.Text);
        }

        if (ModuleFailures.TryGetValue(message, out var module))
        {
            return new ApplicationFailure(module.Code, module.Text);
        }

        if (CenterTimeZoneFailures.TryGetValue(message, out var timeZone))
        {
            return new ApplicationFailure(timeZone.Code, timeZone.Text);
        }

        if (CenterServiceTypeFailures.TryGetValue(message, out var serviceType))
        {
            return new ApplicationFailure(serviceType.Code, serviceType.Text);
        }

        if (StaffScheduleFailures.TryGetValue(message, out var staffSchedule))
        {
            return new ApplicationFailure(staffSchedule.Code, staffSchedule.Text);
        }

        if (EmergencyReturnFailures.TryGetValue(message, out var emergencyReturn))
        {
            return new ApplicationFailure(emergencyReturn.Code, emergencyReturn.Text);
        }

        if (AttendanceFailures.TryGetValue(message, out var attendance))
        {
            return new ApplicationFailure(attendance.Code, attendance.Text);
        }

        if (ReturnHomeFailures.TryGetValue(message, out var returnHome))
        {
            return new ApplicationFailure(returnHome.Code, returnHome.Text);
        }

        if (PositionFailures.TryGetValue(message, out var position))
        {
            // ADM-07 (script 0073): el organigrama dice qué pasa con el cargo, no un mensaje genérico. Los triggers de la BD lanzan los mismos códigos.
            return new ApplicationFailure(position.Code, position.Text);
        }

        if (message.StartsWith("EXCHANGE_", StringComparison.Ordinal))
        {
            // ADR 0010: el fichero de la importación (o el de ejemplo de una exportación) o lo elegido en la pantalla no se puede usar; se
            // dice por qué.
            var exchangeText = message switch
            {
                "EXCHANGE_FILE_INVALID" => "No se puede leer el fichero: tiene que ser CSV, XLS o XLSX, con los nombres de las columnas en la primera fila.",
                "EXCHANGE_FILE_TOO_LARGE" => "El fichero es demasiado grande: como mucho 5 MB, 2.000 filas y 60 columnas.",
                "EXCHANGE_MAPPING_INVALID" => "Lo elegido en la pantalla no corresponde al fichero: vuelve a pulsar «Analizar el fichero».",
                "EXCHANGE_TEMPLATE_NAME_INVALID" => "Escribe un nombre para la plantilla (hasta 100 caracteres).",
                "EXCHANGE_EXPORT_EMPTY" => "Elige al menos una columna que se rellene con datos de ResidApp.",
                _ => null,
            };
            if (exchangeText is not null)
            {
                return new ApplicationFailure(ApplicationFailureCode.InvalidInput, exchangeText);
            }
        }

        if (error is AccessDeniedException || AccessDeniedPattern.IsMatch(message))
        {
            code = ApplicationFailureCode.AccessDenied;
        }
        else if (InvalidInputPattern.IsMatch(message))
        {
            code = ApplicationFailureCode.InvalidInput;
        }
        else if (ConflictPattern.IsMatch(message))
        {
            code = ApplicationFailureCode.Conflict;
        }

        var text = code switch
        {
            ApplicationFailureCode.AccessDenied => "No se puede acceder a esta operación.",
            ApplicationFailureCode.InvalidInput => "Revisa los datos de la operación.",
            ApplicationFailureCode.Conflict => "La operación entra en conflicto con una solicitud anterior.",
            _ => "No se ha podido completar la operación.",
        };
        return new ApplicationFailure(code, text);
    }
}
