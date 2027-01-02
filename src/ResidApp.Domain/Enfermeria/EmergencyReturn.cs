using System.ComponentModel.DataAnnotations;
using ResidApp.Shared;

namespace ResidApp.Domain.Enfermeria;

/// <summary>Qué hay del informe del hospital cuando el residente vuelve (CJ, 2026-12-30, 1.2).</summary>
public enum HospitalReportStatus
{
    [Code("CON_INFORME")] [Display(Name = "Con informe")] ConInforme,
    [Code("SIN_INFORME")] [Display(Name = "Sin informe")] SinInforme,
    [Code("INCOMPLETO_O_ILEGIBLE")] [Display(Name = "Informe incompleto o ilegible")] IncompletoOIlegible,
    [Code("SIN_NUEVAS_INDICACIONES")] [Display(Name = "Sin nuevas indicaciones")] SinNuevasIndicaciones,
}

/// <summary>Por qué se corrige o se anula algo de la vuelta. Con «Residente equivocado» el texto deja de verse en toda la aplicación.</summary>
public enum EmergencyReturnAmendmentReason
{
    [Code("DATO_MAL_ANOTADO")] [Display(Name = "Dato mal anotado")] DatoMalAnotado,
    [Code("RESIDENTE_EQUIVOCADO")] [Display(Name = "Residente equivocado")] ResidenteEquivocado,
    [Code("TODAVIA_NO_HABIA_VUELTO")] [Display(Name = "Todavía no había vuelto")] TodaviaNoHabiaVuelto,
}

/// <summary>Cómo terminó un pendiente de la vuelta. «Anulado» no lo elige quien lo resuelve: es la anulación.</summary>
public enum ReturnPendingOutcome
{
    [Code("CONSEGUIDO")] [Display(Name = "Conseguido")] Conseguido,
    [Code("NO_CONSEGUIDO")] [Display(Name = "No se ha podido conseguir")] NoConseguido,
    [Code("ANULADO")] [Display(Name = "Anulado")] Anulado,
}

/// <summary>Cómo consta que una prueba indicada por Medicina se hizo en el hospital (CJ, 2026-12-30, 2.2). De una lista, sin texto libre.</summary>
public enum HospitalTestSource
{
    [Code("INFORME_DEL_HOSPITAL")] [Display(Name = "Informe del hospital")] InformeDelHospital,
    [Code("LLAMADA_AL_HOSPITAL")] [Display(Name = "Llamada al hospital")] LlamadaAlHospital,
    [Code("OTRA")] [Display(Name = "Otra")] Otra,
}

/// <summary>
/// La vuelta de Urgencias en el mismo episodio (Orlando, 2026-12-21; CJ, 2026-12-30, 1.1 y 1.2): a qué hora llegó, qué hay del informe del hospital, su resumen
/// en cuatro apartados y dónde está el original, que no se adjunta. La llegada se puede guardar aunque falte todo lo demás; solo «Con informe» exige resumir algo.
/// </summary>
public sealed record EmergencyReturn
{
    public const int MaxTextLength = 2000;
    public const int MaxLocationLength = 200;

    public DateTimeOffset ArrivedAt { get; }
    public HospitalReportStatus Report { get; }
    /// <summary>«Qué hay que hacer y cuándo».</summary>
    public string? WhatToDo { get; }
    /// <summary>«Cambios de tratamiento».</summary>
    public string? TreatmentChanges { get; }
    /// <summary>«Controles y citas».</summary>
    public string? Checkups { get; }
    /// <summary>«Cuándo volver a consultar».</summary>
    public string? WhenToConsult { get; }
    /// <summary>«Dónde está el informe original».</summary>
    public string? ReportLocation { get; }

    public EmergencyReturn(
        DateTimeOffset? arrivedAt, HospitalReportStatus? report, string? whatToDo, string? treatmentChanges, string? checkups, string? whenToConsult,
        string? reportLocation)
    {
        WhatToDo = VitalSigns.Normalize(whatToDo);
        TreatmentChanges = VitalSigns.Normalize(treatmentChanges);
        Checkups = VitalSigns.Normalize(checkups);
        WhenToConsult = VitalSigns.Normalize(whenToConsult);
        ReportLocation = VitalSigns.Normalize(reportLocation);
        if (arrivedAt is not { } at || report is not { } status || !Enum.IsDefined(status)
            || new[] { WhatToDo, TreatmentChanges, Checkups, WhenToConsult }.Any(t => t is { Length: > MaxTextLength })
            || ReportLocation is { Length: > MaxLocationLength })
        {
            throw new DomainValidationException("EMERGENCY_RETURN_INVALID");
        }
        if (status == HospitalReportStatus.ConInforme && (WhatToDo ?? TreatmentChanges ?? Checkups ?? WhenToConsult) is null)
        {
            throw new DomainValidationException("EMERGENCY_RETURN_SUMMARY_REQUIRED");
        }

        ArrivedAt = at;
        Report = status;
    }

    /// <summary>La llegada la escribe el profesional, por minutos: no es futura (se admiten unos minutos de desfase entre relojes) ni anterior al minuto en que
    /// se firmó el informe de derivación.</summary>
    public void RequireArrivalWithin(DateTimeOffset referralSignedAt, DateTimeOffset now)
    {
        if (ArrivedAt > now + UrgentProtocolEntry.ClockTolerance || ArrivedAt.AddMinutes(1) <= referralSignedAt)
        {
            throw new DomainValidationException("EMERGENCY_RETURN_ARRIVAL_INVALID");
        }
    }
}

/// <summary>Una indicación de Medicina que se hizo en el hospital: cómo consta y, si se sabe, qué día. Sin día conocido se dice; nunca se rellena con el de la llegada.</summary>
public sealed record HospitalTest
{
    public HospitalTestSource Source { get; }
    public DateOnly? Date { get; }

    public HospitalTest(HospitalTestSource? source, DateOnly? date)
    {
        if (source is not { } value || !Enum.IsDefined(value))
        {
            throw new DomainValidationException("HOSPITAL_MARK_SOURCE_REQUIRED");
        }

        Source = value;
        Date = date;
    }

    /// <summary>La prueba se hizo mientras estuvo fuera: entre el día en que se firmó la derivación y el de la llegada, los dos incluidos, con la hora del centro.</summary>
    public void RequireDateWithin(DateTimeOffset referralSignedAt, DateTimeOffset arrivedAt)
    {
        if (Date is { } date
            && (date < DateOnly.FromDateTime(CenterTime.Local(referralSignedAt).DateTime) || date > DateOnly.FromDateTime(CenterTime.Local(arrivedAt).DateTime)))
        {
            throw new DomainValidationException("HOSPITAL_MARK_DATE_INVALID");
        }
    }
}

/// <summary>La valoración breve de la vuelta (CJ, 2026-12-30, 2.1), aparte de la que tenía el episodio: al menos uno de los tres textos.</summary>
public sealed record ReturnAssessment
{
    public const int MaxTextLength = 1000;

    /// <summary>«Cómo está respecto a su estado habitual».</summary>
    public string? UsualState { get; }
    /// <summary>«Qué ha cambiado desde la derivación».</summary>
    public string? Changes { get; }
    /// <summary>«Qué vigilar en el próximo turno».</summary>
    public string? Watch { get; }

    public ReturnAssessment(string? usualState, string? changes, string? watch)
    {
        UsualState = VitalSigns.Normalize(usualState);
        Changes = VitalSigns.Normalize(changes);
        Watch = VitalSigns.Normalize(watch);
        if ((UsualState ?? Changes ?? Watch) is null)
        {
            throw new DomainValidationException("RETURN_ASSESSMENT_EMPTY");
        }
        if (new[] { UsualState, Changes, Watch }.Any(t => t is { Length: > MaxTextLength }))
        {
            throw new DomainValidationException("EMERGENCY_RETURN_INVALID");
        }
    }
}

/// <summary>Algo que falta por conseguir después de la vuelta (por ejemplo, el informe): a qué perfil le toca, nunca a una persona, y para cuándo. Sin hora,
/// vence al día siguiente de la fecha (<see cref="FollowUpPlan.IsOverdue(DateOnly?, TimeOnly?, DateTime)"/>).</summary>
public sealed record ReturnPendingItem
{
    public const int MaxTextLength = 500;

    public string What { get; }
    public SystemProfile Responsible { get; }
    public DateOnly DueDate { get; }
    public TimeOnly? DueTime { get; }

    public ReturnPendingItem(string? what, SystemProfile? responsible, DateOnly? dueDate, TimeOnly? dueTime)
    {
        if (VitalSigns.Normalize(what) is not { Length: <= MaxTextLength } text || dueDate is not { } date
            || responsible is not (SystemProfile.Enfermeria or SystemProfile.Medicina))
        {
            throw new DomainValidationException("RETURN_PENDING_INVALID");
        }

        What = text;
        Responsible = responsible.Value;
        DueDate = date;
        DueTime = dueTime is { } time ? new TimeOnly(time.Hour, time.Minute) : null;
    }
}

/// <summary>Cómo se resuelve un pendiente: conseguido, con una nota si hace falta, o no conseguido, diciendo por qué.</summary>
public sealed record ReturnPendingResult
{
    public const int MaxNoteLength = 500;

    public ReturnPendingOutcome Outcome { get; }
    public string? Note { get; }

    public ReturnPendingResult(ReturnPendingOutcome? outcome, string? note)
    {
        Note = VitalSigns.Normalize(note);
        if (outcome is not (ReturnPendingOutcome.Conseguido or ReturnPendingOutcome.NoConseguido) || Note is { Length: > MaxNoteLength }
            || (outcome == ReturnPendingOutcome.NoConseguido && Note is null))
        {
            throw new DomainValidationException("RETURN_PENDING_RESULT_INVALID");
        }

        Outcome = outcome.Value;
    }
}
