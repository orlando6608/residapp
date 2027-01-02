using System.ComponentModel.DataAnnotations;
using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>Textos de la vuelta de Urgencias (scripts 0147 y 0149), comunes al detalle, la línea temporal y los formularios.</summary>
public static class EmergencyReturnDisplay
{
    public const string Badge = "Ha vuelto de Urgencias";
    public const string PendingMedicalReview = "Pendiente de revisión por Medicina";
    public const string WrongResident = "Anotación anulada: residente equivocado";

    /// <summary>Lo único que se dice de un episodio enlazado que el perfil no puede ver: ni fecha, ni estado, ni enlace (dpo-residapp, 2027-01-02, condición 26).</summary>
    public const string HiddenLink = "Hay otro episodio enlazado que tu perfil no puede ver.";
    public const string TestDateUnknown = "No se sabe qué día se hizo";

    /// <summary>La ayuda que va junto a cada texto (dpo-residapp, 2027-01-02, condición 8).</summary>
    public const string TextHelp =
        "Resume con tus palabras; no copies el informe. Solo lo observado o lo que dice el informe. Sin nombres de familiares, profesionales ni otros residentes.";
    public const string LocationHelp = "Solo el lugar o el programa donde está. Sin nombres, claves ni enlaces.";

    public static string Label(ReturnNoteKind kind) => kind switch
    {
        ReturnNoteKind.Vuelta => "Registro de la vuelta",
        ReturnNoteKind.Valoracion => "Valoración de la vuelta",
        _ => "Pendiente de la vuelta",
    };

    public static string Who(SystemProfile profile, bool byCurrentAccount) => byCurrentAccount ? "ti" : $"otro profesional de {UrgentProtocolDisplay.Profile(profile)}";

    public static string When(DateTimeOffset at) => CenterTime.Local(at).ToString("g");

    public static IReadOnlyList<(string Label, string? Value)> Fields(EmergencyReturn content) => Written(
        ("Llegada", When(content.ArrivedAt)), ("Informe del hospital", EnumDisplay.Label(content.Report)),
        ("Qué hay que hacer y cuándo", content.WhatToDo), ("Cambios de tratamiento", content.TreatmentChanges),
        ("Controles y citas", content.Checkups), ("Cuándo volver a consultar", content.WhenToConsult),
        ("Dónde está el informe original", content.ReportLocation));

    public static IReadOnlyList<(string Label, string? Value)> Fields(ReturnAssessment content) => Written(
        ("Cómo está respecto a su estado habitual", content.UsualState), ("Qué ha cambiado desde la derivación", content.Changes),
        ("Qué vigilar en el próximo turno", content.Watch));

    public static IReadOnlyList<(string Label, string? Value)> Fields(ReturnPendingItem item) => Written(
        ("Qué falta", item.What), ("Le toca a", SystemProfileDisplay.Label(item.Responsible)), ("Para cuándo", Due(item.DueDate, item.DueTime)));

    public static IReadOnlyList<(string Label, string? Value)> Fields(HospitalTest test) => Written(
        ("Cómo consta", EnumDisplay.Label(test.Source)), ("Qué día se hizo", test.Date is { } date ? $"{date:dd/MM/yyyy}" : TestDateUnknown));

    public static string Due(DateOnly date, TimeOnly? time) => time is { } at ? $"{date:dd/MM/yyyy} a las {at:HH:mm}" : $"{date:dd/MM/yyyy}";

    private static IReadOnlyList<(string Label, string? Value)> Written(params (string Label, string? Value)[] fields) => [.. fields.Where(f => f.Value is not null)];
}

/// <summary>Parcial _VueltaUrgencias: lo anotado sobre la vuelta, con sus botones. Controller es el del perfil activo; con ReadOnly solo se lee.</summary>
public sealed record VueltaUrgenciasModel(PendingChangeDetail Event, string Controller, bool ReadOnly = false)
{
    /// <summary>Con el episodio abierto se puede anotar, corregir y anular; cerrado, solo anular por residente equivocado, también con el residente suspendido:
    /// es un dato de otra persona.</summary>
    public bool CanWrite => !ReadOnly && !Event.FromPreviousUnit && Event.Status != ClinicalEventStatus.Cerrado && !Event.ResidentSuspended;

    public bool CanVoid => !ReadOnly && !Event.FromPreviousUnit;
}

/// <summary>Parcial _EpisodiosEnlazados (script 0149). Read lleva el fallo si no se han podido leer: la vista lo dice, no calla que puede haber otro episodio.</summary>
public sealed record EpisodiosEnlazadosModel(ApplicationResult<LinkedEvents> Read, string Controller, string DetailAction);

/// <summary>Parcial _EpisodioDeOrigen, al registrar un evento: el episodio desde el que se registra, o Lost si se venía de uno y no se puede enlazar.</summary>
public sealed record EpisodioDeOrigenModel(PendingChangeDetail? Previous, bool Lost)
{
    /// <summary>Solo se enlaza con uno que el perfil ve, del mismo residente y con una vuelta vigente. El servidor lo comprueba otra vez al guardar.</summary>
    public static EpisodioDeOrigenModel From(Guid? asked, PendingChangeDetail? found, Guid residenteId) =>
        asked is null ? new(null, false)
        : found is { ReturnedFromEmergency: true } && found.ResidentId.Value == residenteId ? new(found, false)
        : new(null, true);
}

/// <summary>Los avisos de la vuelta de Urgencias en el Inicio de Enfermería o de Medicina: Items a null es que no se han podido leer (la vista lo dice, no lo
/// calla).</summary>
public sealed record AvisosVueltaModel(EmergencyReturnNotices? Items, string Controller);

/// <summary>Una pantalla de la vuelta de Urgencias: el episodio, el perfil con el que se abre y su formulario.</summary>
public sealed record VueltaPageModel<TForm>(PendingChangeDetail Event, SystemProfile Profile, TForm Form)
{
    public VueltaPageHeader Header(string title) => new(Event, Profile, title);
}

/// <summary>Cabecera común de esas pantallas y vuelta al detalle del perfil activo.</summary>
public sealed record VueltaPageHeader(PendingChangeDetail Event, SystemProfile Profile, string Title)
{
    public string Controller => Profile == SystemProfile.Medicina ? "Medicina" : "Enfermeria";

    public string DetailAction => Profile == SystemProfile.Medicina ? "Escalado" : "DetalleCambio";
}

public abstract class VueltaFormBase
{
    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }
}

/// <summary>El registro de la vuelta o su corrección (RegistroId). Valoracion solo se escribe al registrar y es opcional.</summary>
public sealed class VueltaFormModel : VueltaFormBase
{
    public Guid? RegistroId { get; set; }

    [Required(ErrorMessage = "Indica la fecha y la hora de llegada.")]
    [Display(Name = "Fecha y hora de llegada")]
    public DateTime? LlegadaEn { get; set; }

    [Required(ErrorMessage = "Elige qué hay del informe del hospital.")]
    [Display(Name = "Informe del hospital")]
    public HospitalReportStatus? Informe { get; set; }

    [StringLength(EmergencyReturn.MaxTextLength)]
    [Display(Name = "Qué hay que hacer y cuándo")]
    public string? QueHacer { get; set; }

    [StringLength(EmergencyReturn.MaxTextLength)]
    [Display(Name = "Cambios de tratamiento")]
    public string? CambiosTratamiento { get; set; }

    [StringLength(EmergencyReturn.MaxTextLength)]
    [Display(Name = "Controles y citas")]
    public string? ControlesCitas { get; set; }

    [StringLength(EmergencyReturn.MaxTextLength)]
    [Display(Name = "Cuándo volver a consultar")]
    public string? VolverAConsultar { get; set; }

    [StringLength(EmergencyReturn.MaxLocationLength)]
    [Display(Name = "Dónde está el informe original")]
    public string? UbicacionInforme { get; set; }

    public ValoracionVueltaCampos Valoracion { get; set; } = new();

    public EmergencyReturnInput ToInput() => new(
        LlegadaEn is { } at ? CenterTime.FromLocal(at) : null, Informe, QueHacer, CambiosTratamiento, ControlesCitas, VolverAConsultar, UbicacionInforme);

    public static VueltaFormModel From(PendingChangeDetail detail, Guid registroId, EmergencyReturn content) => new()
    {
        EventoId = detail.EventId, Revision = detail.Revision, RegistroId = registroId, LlegadaEn = CenterTime.Local(content.ArrivedAt).DateTime, Informe = content.Report,
        QueHacer = content.WhatToDo, CambiosTratamiento = content.TreatmentChanges, ControlesCitas = content.Checkups, VolverAConsultar = content.WhenToConsult,
        UbicacionInforme = content.ReportLocation,
    };
}

public sealed class ValoracionVueltaCampos
{
    [StringLength(ReturnAssessment.MaxTextLength)]
    [Display(Name = "Cómo está respecto a su estado habitual")]
    public string? EstadoHabitual { get; set; }

    [StringLength(ReturnAssessment.MaxTextLength)]
    [Display(Name = "Qué ha cambiado desde la derivación")]
    public string? Cambios { get; set; }

    [StringLength(ReturnAssessment.MaxTextLength)]
    [Display(Name = "Qué vigilar en el próximo turno")]
    public string? Vigilancia { get; set; }

    public ReturnAssessmentInput ToInput() => new(EstadoHabitual, Cambios, Vigilancia);
}

/// <summary>Una valoración de la vuelta nueva o la corrección de la propia (RegistroId).</summary>
public sealed class ValoracionVueltaFormModel : VueltaFormBase
{
    public Guid? RegistroId { get; set; }

    public ValoracionVueltaCampos Valoracion { get; set; } = new();
}

public sealed class PendienteVueltaFormModel : VueltaFormBase
{
    [Required(ErrorMessage = "Escribe qué falta.")]
    [StringLength(ReturnPendingItem.MaxTextLength)]
    [Display(Name = "Qué falta")]
    public string? QueFalta { get; set; }

    [Required(ErrorMessage = "Elige a qué perfil le toca.")]
    [Display(Name = "A quién le toca")]
    public SystemProfile? Responsable { get; set; }

    [Required(ErrorMessage = "Indica para qué día.")]
    [Display(Name = "Para qué día")]
    public DateOnly? FechaPrevista { get; set; }

    [Display(Name = "Hora (opcional)")]
    public TimeOnly? HoraPrevista { get; set; }
}

public sealed class ResolverPendienteFormModel : VueltaFormBase
{
    [Required]
    public Guid PendienteId { get; set; }

    [Required(ErrorMessage = "Elige cómo ha quedado.")]
    [Display(Name = "Cómo ha quedado")]
    public ReturnPendingOutcome? Resultado { get; set; }

    [StringLength(ReturnPendingResult.MaxNoteLength)]
    [Display(Name = "Nota")]
    public string? Nota { get; set; }
}

/// <summary>Una indicación de Medicina que se hizo en el hospital (script 0149).</summary>
public sealed class RealizadaEnHospitalFormModel : VueltaFormBase
{
    [Required]
    public Guid IndicacionId { get; set; }

    [Required(ErrorMessage = "Elige cómo consta que se hizo.")]
    [Display(Name = "Cómo consta")]
    public HospitalTestSource? Fuente { get; set; }

    [Display(Name = "Qué día se hizo (si se sabe)")]
    public DateOnly? FechaPrueba { get; set; }

    [Display(Name = "Falta el resultado")]
    public bool FaltaResultado { get; set; }
}

public sealed class AnularRealizadaFormModel : VueltaFormBase
{
    [Required]
    public Guid IndicacionId { get; set; }
}

/// <summary>Anular una anotación de la vuelta. AnularResto solo cuenta al anular el registro de la vuelta: también las valoraciones, los pendientes y las marcas del
/// hospital.</summary>
public sealed class AnularVueltaFormModel : VueltaFormBase
{
    [Required]
    public ReturnNoteKind Clase { get; set; }

    [Required]
    public Guid RegistroId { get; set; }

    [Required(ErrorMessage = "Elige el motivo.")]
    [Display(Name = "Motivo")]
    public EmergencyReturnAmendmentReason? Motivo { get; set; }

    [Display(Name = "Anular también las valoraciones de la vuelta, los pendientes y las marcas «Realizada en el hospital»")]
    public bool AnularResto { get; set; }

    /// <summary>Los motivos que admite cada clase. Con el episodio cerrado, solo residente equivocado.</summary>
    public static IReadOnlyList<EmergencyReturnAmendmentReason> Reasons(ReturnNoteKind kind, bool closed) => (kind, closed) switch
    {
        (ReturnNoteKind.Vuelta, false) => [EmergencyReturnAmendmentReason.ResidenteEquivocado, EmergencyReturnAmendmentReason.TodaviaNoHabiaVuelto],
        (ReturnNoteKind.Pendiente, false) => [EmergencyReturnAmendmentReason.ResidenteEquivocado, EmergencyReturnAmendmentReason.DatoMalAnotado],
        _ => [EmergencyReturnAmendmentReason.ResidenteEquivocado],
    };
}

/// <summary>El formulario de una llamada a la familia (_LlamadaFamilia), en el protocolo urgente o, con Profile, en su pantalla propia después de la vuelta.</summary>
public sealed record LlamadaFamiliaModel(PendingChangeDetail Event, SystemProfile? Profile, IntentoLlamadaFormModel Form);
