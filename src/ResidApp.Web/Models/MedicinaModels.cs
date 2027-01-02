using System.ComponentModel.DataAnnotations;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;

namespace ResidApp.Web.Models;

/// <summary>MED-01: contadores de escalados recibidos, de indicaciones emitidas (con cuántas siguen sin leer
/// o tienen incidencia) y de seguimientos médicos abiertos (con cuántos están vencidos). Protocolos: protocolos urgentes activos.
/// Comunicaciones: las familiares de sus eventos que todavía no se han publicado (CJ, 2026-10-10). Un contador o Avisos a null es que no se
/// ha podido leer: no se enseña como cero. DerivacionesSinCerrar: los protocolos con la derivación firmada hace más de 24 horas (null si no se
/// han podido leer). CierresAlSuspender: los residentes a los que la suspensión por un ingreso cerró episodios (script 0142; null si no se han podido leer).</summary>
public sealed record MedicinaInicioViewModel(
    int? Escalados, int? Indicaciones, int IndicacionesSinLeer, int IndicacionesConIncidencia, int? Seguimientos, int SeguimientosVencidos,
    int? Protocolos, IReadOnlyList<MilestoneEntry>? Avisos = null, int? Comunicaciones = 0, IReadOnlyList<DischargeNoticeItem>? Bajas = null,
    IReadOnlyList<UrgentProtocolSummary>? DerivacionesSinCerrar = null, IReadOnlyList<SuspensionClosureNotice>? CierresAlSuspender = null,
    EmergencyReturnNotices? VueltasUrgencias = null);

/// <summary>MED-03: detalle del escalado con su información reunida (solo lectura), el basal vigente del
/// residente (null si no tiene) y la parte médica (valoración e indicaciones). CorrectionWindow decide si se
/// ofrece corregir o rectificar la valoración médica (COR-01/COR-02). BaselineUnread: el basal no se pudo leer. Links: los episodios enlazados, o por qué no se han leído.</summary>
public sealed record MedicinaEscaladoViewModel(
    PendingChangeDetail Event, CurrentBaselineSummary? Baseline, TimeSpan CorrectionWindow, bool BaselineUnread, ApplicationResult<LinkedEvents> Links);

/// <summary>MED-05 "valoración médica": hallazgos y exploración, valoración, actuaciones y constantes
/// opcionales. Revision es la del evento al abrir la pantalla (concurrencia optimista); el dominio
/// (MedicalAssessmentContent, VitalSigns) es quien decide si el contenido es válido.</summary>
public sealed class ValoracionMedicaFormModel : ConstantesFormModel
{
    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }

    [StringLength(MedicalAssessmentContent.MaxTextLength)]
    [Display(Name = "Hallazgos y exploración")]
    public string? HallazgosExploracion { get; set; }

    [StringLength(MedicalAssessmentContent.MaxTextLength)]
    [Display(Name = "Valoración")]
    public string? Valoracion { get; set; }

    [StringLength(MedicalAssessmentContent.MaxTextLength)]
    [Display(Name = "Actuaciones")]
    public string? Actuaciones { get; set; }

    public static ValoracionMedicaFormModel From(PendingChangeDetail detail)
    {
        var form = new ValoracionMedicaFormModel { EventoId = detail.EventId, Revision = detail.Revision };
        if (detail.Medical.Assessment is not { Content: var content })
        {
            return form;
        }
        form.HallazgosExploracion = content.FindingsAndExamination;
        form.Valoracion = content.Assessment;
        form.Actuaciones = content.Actions;
        form.FillVitals(content.Vitals);
        return form;
    }
}

public sealed record ValoracionMedicaViewModel(PendingChangeDetail Event, ValoracionMedicaFormModel Form);

/// <summary>MED-07 "indicación a Enfermería": texto, fecha prevista o criterio (al menos uno) e información
/// adicional. No hay selector de prioridad.</summary>
public sealed class IndicacionFormModel : IValidatableObject
{
    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }

    [Required(ErrorMessage = "Escribe la indicación.")]
    [StringLength(MedicalIndication.MaxTextLength)]
    [Display(Name = "Indicación")]
    public string? Texto { get; set; }

    [Display(Name = "Fecha prevista")]
    public DateOnly? FechaPrevista { get; set; }

    [Display(Name = "Hora prevista (opcional)")]
    public TimeOnly? HoraPrevista { get; set; }

    [StringLength(FollowUpPlan.MaxCriterionLength)]
    [Display(Name = "Criterio")]
    public string? Criterio { get; set; }

    [StringLength(MedicalIndication.MaxTextLength)]
    [Display(Name = "Información adicional")]
    public string? InformacionAdicional { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (HoraPrevista is not null && FechaPrevista is null)
        {
            yield return new ValidationResult("Para indicar una hora hay que indicar también la fecha.", [nameof(HoraPrevista)]);
        }
    }
}

public sealed record IndicacionViewModel(PendingChangeDetail Event, IndicacionFormModel Form);

/// <summary>MED-10 "crear seguimiento médico": fecha prevista o criterio (al menos uno) y objetivo
/// obligatorio; lo decide el dominio (FollowUpPlan, MedicalFollowUp). El equipo responsable es Medicina de la
/// unidad.</summary>
public sealed class IniciarSeguimientoMedicoFormModel : IValidatableObject
{
    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }

    [Display(Name = "Fecha prevista de revisión")]
    public DateOnly? FechaPrevista { get; set; }

    [Display(Name = "Hora prevista (opcional)")]
    public TimeOnly? HoraPrevista { get; set; }

    [StringLength(FollowUpPlan.MaxCriterionLength)]
    [Display(Name = "Criterio de revisión")]
    public string? Criterio { get; set; }

    [Required(ErrorMessage = "Escribe el objetivo del seguimiento.")]
    [StringLength(MedicalFollowUp.MaxObjectiveLength)]
    [Display(Name = "Objetivo del seguimiento")]
    public string? Objetivo { get; set; }

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (HoraPrevista is not null && FechaPrevista is null)
        {
            yield return new ValidationResult("Para indicar una hora hay que indicar también la fecha.", [nameof(HoraPrevista)]);
        }
    }
}

public sealed record IniciarSeguimientoMedicoViewModel(PendingChangeDetail Event, IniciarSeguimientoMedicoFormModel Form);

/// <summary>MED-11: textos del seguimiento médico, y quién lo lleva según la última decisión de continuidad al
/// terminar un turno. El equipo responsable es siempre Medicina de la unidad.</summary>
public static class MedicalFollowUpDisplay
{
    /// <summary>En Medicina la actuación del seguimiento es "registrar revisión" (MED-11).</summary>
    public static string Label(FollowUpActionType type) =>
        type == FollowUpActionType.Actuacion ? "Revisión" : FollowUpDisplay.Label(type);

    public static string Continuity(FollowUpActionType? lastContinuity, string? team, bool byCurrentAccount) => lastContinuity switch
    {
        FollowUpActionType.Transferencia => $"Transferido a «{team}»",
        FollowUpActionType.Conservacion => byCurrentAccount ? "Lo conservas tú para tu próxima revisión" : "Lo conserva otro profesional de Medicina",
        _ => "Sin decisión de continuidad todavía",
    };
}

/// <summary>Estado de una indicación (MED-08, ENF-10), siempre en texto. "Pendiente de lectura" usa el
/// amarillo de aviso con texto oscuro; "No realizada" el rojo, porque tiene incidencia.</summary>
public static class MedicalIndicationDisplay
{
    public const string DoneInHospital = "Realizada en el hospital";
    public const string HospitalMarkVoided = "Marca anulada: no consta que se hiciera";

    /// <summary>El estado como se enseña: la que se dio por hecha en el hospital lo dice, y la que tiene esa marca anulada en un episodio cerrado no dice que se hizo (0149).</summary>
    public static string Label(MedicalIndicationSummary indication) => indication.Hospital switch
    {
        null => Label(indication.Status),
        { Void: null } => DoneInHospital,
        _ => HospitalMarkVoided,
    };

    public static string BadgeClass(MedicalIndicationSummary indication) =>
        indication.Hospital is { Void: not null } ? "text-bg-secondary" : BadgeClass(indication.Status);

    public static string Label(MedicalIndicationStatus status) => status switch
    {
        MedicalIndicationStatus.PendienteLectura => "Pendiente de lectura",
        MedicalIndicationStatus.Leida => "Leída, pendiente de realizar",
        MedicalIndicationStatus.Realizada => "Realizada",
        MedicalIndicationStatus.NoRealizada => "No realizada (con incidencia)",
        _ => status.ToString(),
    };

    public static string BadgeClass(MedicalIndicationStatus status) => status switch
    {
        MedicalIndicationStatus.PendienteLectura => "text-bg-warning",
        MedicalIndicationStatus.Leida => "text-bg-info",
        MedicalIndicationStatus.Realizada => "text-bg-success",
        _ => "text-bg-danger",
    };

    /// <summary>El ancla de una indicación en la bandeja de Enfermería. El aviso de su plazo solo conoce el evento y cuándo se emitió.</summary>
    public static string Anchor(Guid eventId, DateTimeOffset issuedAt) => $"indicacion-{eventId:N}-{issuedAt.UtcTicks}";

    /// <summary>Vencida: tiene fecha prevista ya pasada y sigue sin realizarse.</summary>
    public static bool IsOverdue(MedicalIndicationSummary indication) =>
        indication.Status is MedicalIndicationStatus.PendienteLectura or MedicalIndicationStatus.Leida
        && FollowUpDisplay.IsOverdue(indication.DueDate, indication.DueTime);

    /// <summary>Por qué lo que quedó sin cumplir ya no sale en Indicaciones (lo mismo que deja fuera ListIndicationsAsync); null si sigue saliendo.</summary>
    public static string? OutOfListsReason(PendingChangeDetail detail) =>
        detail.ResidentDeceased ? "El residente ha fallecido"
        : detail.Closure is { ClosedForDischarge: true } ? "El evento se cerró por baja"
        : detail.Closure is { ClosedBySystem: SystemClosureReason.Suspension } ? "El evento se cerró al suspender la atención del residente por un ingreso hospitalario"
        : detail.ClosedAfterReferral ? "El evento se cerró tras derivar a Urgencias"
        : null;
}
