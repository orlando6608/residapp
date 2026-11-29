using System.ComponentModel.DataAnnotations;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Residents;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>ENF-12/MED-14: el formulario de la derivación. Accion distingue "ver la vista previa" (obligatoria)
/// de "firmar", que además exige la Huella que mostró esa vista previa.</summary>
public sealed class DerivarFormModel
{
    public const string VistaPrevia = "VistaPrevia";
    public const string Firmar = "Firmar";
    public const string Editar = "Editar";

    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }

    [Required]
    public Guid OperacionId { get; set; }

    [Required(ErrorMessage = "Escribe el motivo de la derivación.")]
    [StringLength(ReferralReportInput.MaxReasonLength)]
    [Display(Name = "Motivo de la derivación")]
    public string? Motivo { get; set; }

    [StringLength(ReferralReportInput.MaxAdditionalInformationLength)]
    [Display(Name = "Información adicional para Urgencias (opcional)")]
    public string? InformacionAdicional { get; set; }

    [StringLength(ReferralReportInput.MaxCommunicationsLength)]
    [Display(Name = "Comunicaciones (opcional)")]
    public string? Comunicaciones { get; set; }

    public string? Huella { get; set; }

    public string? Accion { get; set; }
}

/// <summary>DER-06: un intento de llamada al contacto familiar. LlamadoEn llega de un datetime-local, en la
/// hora local del servidor, igual que se muestran las horas.</summary>
public sealed class IntentoLlamadaFormModel
{
    [Required]
    public Guid EventoId { get; set; }

    [Required]
    public int Revision { get; set; }

    [StringLength(FamilyCallAttempt.MaxContactLength)]
    [Display(Name = "A quién se llama")]
    public string? Contacto { get; set; }

    [Display(Name = "Hora de la llamada")]
    public DateTime? LlamadoEn { get; set; }

    [Display(Name = "Resultado")]
    public FamilyCallResult? Resultado { get; set; }

    [StringLength(FamilyCallAttempt.MaxNoteLength)]
    [Display(Name = "Nota (opcional)")]
    public string? Nota { get; set; }

    public DateTimeOffset? LlamadoEnOffset =>
        LlamadoEn is { } value ? CenterTime.FromLocal(value) : null;
}

/// <summary>ENF-12/MED-14: la pantalla de derivación: el evento, el formulario y, si se pidió, la vista previa
/// del informe completo con su huella (Preview null mientras se edita).</summary>
public sealed record DerivarViewModel(PendingChangeDetail Event, DerivarFormModel Form, ReferralReportContent? Preview);

/// <summary>ADM-08 (0022, 0044): la tarjeta de los contactos urgentes en la ficha de Enfermería y de Medicina. Va envuelto porque una
/// vista parcial con modelo null recibe el de la vista padre.</summary>
public sealed record EmergencyContactCardModel(ResidentEmergencyContacts? Contacts);

/// <summary>ADM-08 (0022): cómo se muestra el contacto urgente a Enfermería y Medicina.</summary>
public static class EmergencyContactDisplay
{
    /// <summary>Lo que se precarga en «A quién se llama» del intento de llamada (DER-06).</summary>
    public static string WhoIsCalled(EmergencyContactSummary contact) => $"{contact.DisplayName} ({contact.Relationship})";

    /// <summary>Enlace para llamar desde el móvil: solo «+» y dígitos del teléfono guardado.</summary>
    public static string TelHref(string phone) => "tel:" + new string(phone.Where(c => c == '+' || char.IsAsciiDigit(c)).ToArray());
}

/// <summary>Textos de la derivación a Urgencias (ENF-12/ENF-14, MED-14/MED-16).</summary>
public static class ReferralDisplay
{
    public static string Label(FamilyCallResult result) => result switch
    {
        FamilyCallResult.Contactado => "Contactado",
        FamilyCallResult.NoContesta => "No contesta",
        FamilyCallResult.NumeroErroneo => "Número erróneo",
        _ => result.ToString(),
    };

    public const string ChangedMessage =
        "El informe ha cambiado desde la vista previa (otro profesional registró algo, otra pestaña o pulsación tuya, o antes no se había podido leer una parte). " +
        "Revisa esta vista previa actualizada antes de firmar.";

    /// <summary>El evento no ha cambiado, pero al firmar ha fallado una lectura que en la vista previa iba bien.</summary>
    public const string ChangedUnreadMessage =
        "El informe ha cambiado desde la vista previa y ahora no se ha podido leer una parte. Esta vista previa actualizada dice cuál: revísala antes de firmar.";

    public const string InvalidMessage =
        "Revisa los datos: el motivo de la derivación es obligatorio y los textos no pueden superar su longitud máxima.";

    public const string CallInvalidMessage =
        "Para registrar la llamada indica a quién llamas, la hora (no puede ser futura) y el resultado.";

    public const string CloseMessage =
        "Con una derivación a Urgencias, al cerrar hay que preparar la actualización relevante para la familia y " +
        "antes tiene que constar al menos un intento de llamada (salvo que el residente no tenga contacto urgente).";

    /// <summary>La línea del informe cuando no se ha podido leer la zona horaria del centro.</summary>
    public const string ZoneUnreadLine = "No se ha podido comprobar la hora del centro: las horas de este informe pueden no ser las del centro.";

    public static string FileName(DateTimeOffset signedAt) =>
        $"informe-derivacion-{CenterTime.Local(signedAt):yyyyMMdd-HHmm}.pdf";

    public static string Sex(DocumentedSexCode sex) => sex switch
    {
        DocumentedSexCode.Hombre => "Hombre",
        DocumentedSexCode.Mujer => "Mujer",
        DocumentedSexCode.OtraCategoriaDocumentada => "Otra categoría documentada",
        _ => "No consta",
    };
}

/// <summary>
/// DER-03: reúne los datos automáticos del informe de derivación a partir de los registros de origen, en el
/// orden del flujo: identificación y centro, alergias e intolerancias a medicamentos de la ficha de antecedentes (script 0094), basal (Barthel, cognición, comunicación y el resto de áreas),
/// observación de origen, valoraciones, constantes y oxigenoterapia, actuaciones y evolución. Nunca incluye
/// CFS (no existe en el producto) ni, de forma automática, los contactos: ni los servicios contactados del
/// protocolo ni el campo "Comunicaciones" de la valoración de Enfermería, que son trazabilidad interna (DER-04).
/// Las anotaciones de contacto que el profesional quiera que viajen con el informe las escribe él mismo en
/// el apartado «Comunicaciones» del informe (ReferralReportInput.Communications; CJ, 2026-10-06). Las horas se
/// escriben en la hora local del servidor con un formato fijo, para que la huella no dependa de la cultura.
/// </summary>
public static class ReferralReportBuilder
{
    private const string NoData = "Sin datos registrados.";

    public static IReadOnlyList<ReferralReportSection> Build(
        PendingChangeDetail detail, CurrentBaselineSummary? baseline, ResidentIdentification identification, HealthBackgroundView? health,
        bool baselineUnread = false, bool zoneUnread = false) =>
    [
        Section("Identificación del residente y del centro",
        [
            $"Nombre: {identification.DisplayName}",
            $"Fecha de nacimiento: {identification.BirthDate:dd'/'MM'/'yyyy}",
            $"Sexo documentado: {ReferralDisplay.Sex(identification.DocumentedSex)}",
            $"Centro: {identification.CenterName}",
            $"Unidad: {identification.UnitName ?? "Sin unidad"}",
            .. zoneUnread ? new[] { ReferralDisplay.ZoneUnreadLine } : [],
        ]),
        Section(HealthBackgroundDisplay.AllergiesTitle, HealthBackgroundDisplay.ReportLines(health)),
        Section(HealthBackgroundDisplay.ConditionsTitle, HealthBackgroundDisplay.ConditionsReportLines(health)),
        Section(HealthBackgroundDisplay.MedicationTitle, HealthBackgroundDisplay.MedicationReportLines(health)),
        Section("Basal vigente", BaselineLines(baseline, baselineUnread)),
        Section("Observación de origen", ObservationLines(detail)),
        Section("Valoraciones", AssessmentLines(detail)),
        Section("Constantes y oxigenoterapia", VitalLines(detail)),
        Section("Actuaciones", ActionLines(detail)),
        Section("Evolución", detail.UrgentProtocol is { } protocol
            ? protocol.Entries.Where(e => e.Type == UrgentProtocolEntryType.Evolucion).Select(e => $"{Time(e.RecordedAt)}: {e.Text}").ToList()
            : []),
    ];

    private static ReferralReportSection Section(string title, IReadOnlyList<string> lines) =>
        new(title, true, lines.Count == 0 ? [NoData] : lines);

    private static List<string> BaselineLines(CurrentBaselineSummary? baseline, bool unread)
    {
        // Una lectura fallida no es un residente sin basal: se dice, como con las fichas de antecedentes, y no impide firmar.
        if (unread)
        {
            return ["No se ha podido leer el basal: este dato no es fiable. Contrasta con la documentación clínica del centro."];
        }
        if (baseline is null)
        {
            return ["Sin basal vigente registrado."];
        }

        var lines = new List<string>
        {
            $"Versión {baseline.VersionNumber}, firmada el {Time(baseline.SignedAt)}.",
            $"Barthel total: {baseline.BarthelTotal} / 100",
        };
        // Cognición y comunicación primero (DER-03 las nombra); después el resto de áreas del basal.
        foreach (var area in baseline.Areas.OrderBy(a => a.AreaCode switch
                 {
                     Domain.Baseline.BaselineArea.Cognicion => 0,
                     Domain.Baseline.BaselineArea.Comunicacion => 1,
                     _ => 2,
                 }))
        {
            var summary = string.Join("; ", BaselineAreaDisplay.Summarize(area.Answer));
            var observation = area.Observation is null ? "" : $" (observación: {area.Observation})";
            lines.Add($"{BaselineAreaDisplay.Label(area.AreaCode)} — {(summary.Length == 0 ? "sin respuesta" : summary)}{observation}");
        }
        return lines;
    }

    private static List<string> ObservationLines(PendingChangeDetail detail)
    {
        var lines = new List<string>
        {
            $"{(detail.Origin != ClinicalEventOrigin.CambioAuxiliar ? "Observada" : "Registrada")} por " +
            $"{SystemProfileDisplay.Label(detail.AuthorProfile)} el {Time(detail.OccurredAt)}.",
        };
        if (detail.Observation is not null)
        {
            lines.Add(detail.Observation);
        }
        if (detail.ClinicalData is not null)
        {
            lines.Add($"Datos clínicos pertinentes: {detail.ClinicalData}");
        }
        if (detail.TemperatureCelsius is { } temperature)
        {
            lines.Add($"Temperatura: {temperature:0.0} °C");
        }
        foreach (var area in detail.Areas)
        {
            var parts = area.Options.Select(DailyChangeAreaOptionDisplay.Label).ToList();
            if (area.FreeText is not null)
            {
                parts.Add(area.FreeText);
            }
            lines.Add($"{DailyChangeAreaDisplay.Label(area.AreaCode)}: {string.Join(" · ", parts)}");
        }
        if (detail.Escalation is { } escalation)
        {
            lines.Add($"Motivo del escalado a Medicina: {escalation.Reason}");
        }
        return lines;
    }

    private static List<string> AssessmentLines(PendingChangeDetail detail)
    {
        var lines = new List<string>();
        if (detail.Assessment?.Content is { } nursing)
        {
            AddIf(lines, "Enfermería, hallazgos", nursing.Findings);
            AddIf(lines, "Enfermería, valoración", nursing.Assessment);
            AddIf(lines, "Enfermería, resultado", nursing.Outcome);
        }
        if (detail.Medical.Assessment?.Content is { } medical)
        {
            AddIf(lines, "Medicina, hallazgos y exploración", medical.FindingsAndExamination);
            AddIf(lines, "Medicina, valoración", medical.Assessment);
        }
        return lines;
    }

    private static List<string> VitalLines(PendingChangeDetail detail)
    {
        var lines = new List<string>();
        if (detail.Assessment?.Content.Vitals is { IsEmpty: false } nursing)
        {
            lines.Add($"Enfermería: {VitalSignsDisplay.Summary(nursing)}");
        }
        if (detail.Medical.Assessment?.Content.Vitals is { IsEmpty: false } medical)
        {
            lines.Add($"Medicina: {VitalSignsDisplay.Summary(medical)}");
        }
        return lines;
    }

    private static List<string> ActionLines(PendingChangeDetail detail)
    {
        var lines = new List<string>();
        AddIf(lines, "Enfermería", detail.Assessment?.Content.Actions);
        AddIf(lines, "Medicina", detail.Medical.Assessment?.Content.Actions);
        foreach (var action in detail.FollowUp?.Actions.Where(a => a.Type == FollowUpActionType.Actuacion) ?? [])
        {
            lines.Add($"{Time(action.RecordedAt)} (seguimiento de Enfermería): {action.Text}");
        }
        foreach (var action in detail.Medical.FollowUp?.Tracking.Actions.Where(a => a.Type == FollowUpActionType.Actuacion) ?? [])
        {
            lines.Add($"{Time(action.RecordedAt)} (seguimiento médico): {action.Text}");
        }
        if (detail.UrgentProtocol is { } protocol)
        {
            lines.Add($"{Time(protocol.ActivatedAt)}: protocolo urgente activado por {UrgentProtocolDisplay.Profile(protocol.Profile)}" +
                (protocol.ActivationNote is null ? "." : $" ({protocol.ActivationNote})."));
            lines.AddRange(protocol.Entries
                .Where(e => e.Type == UrgentProtocolEntryType.Actuacion)
                .Select(e => $"{Time(e.RecordedAt)}: {e.Text}"));
        }
        return lines;
    }

    private static void AddIf(List<string> lines, string label, string? text)
    {
        if (text is not null)
        {
            lines.Add($"{label}: {text}");
        }
    }

    private static string Time(DateTimeOffset at) => CenterTime.Local(at).ToString("dd'/'MM'/'yyyy HH':'mm");
}
