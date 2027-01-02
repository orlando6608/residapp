using ResidApp.Application.Errors;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Shared;

namespace ResidApp.Web.Models;

/// <summary>Historial del residente (ENF-23/ENF-24, MED-22), vista común a Enfermería y Medicina. Una lista null
/// significa que no se pudo cargar, que es un estado distinto de la lista vacía. DetailAction es la acción de
/// detalle del controlador en curso (DetalleCambio en Enfermería, Escalado en Medicina).</summary>
public sealed record ResidentHistoryViewModel(
    ScopeResidentSummary Resident, IReadOnlyList<ClosedEventSummary>? Events, IReadOnlyList<BaselineHistoryEntry>? Baselines,
    string DetailAction, PreviousUnitHistoryModel? PreviousUnit = null, bool PreviousUnitUnread = false)
{
    public static ResidentHistoryViewModel From(
        ScopeResidentSummary resident, ApplicationResult<IReadOnlyList<ClosedEventSummary>> events,
        ApplicationResult<IReadOnlyList<BaselineHistoryEntry>> baselines, string detailAction, ApplicationResult<int> previousUnit) =>
        new(resident, events.Ok ? events.Value : null, baselines.Ok ? baselines.Value : null, detailAction,
            PreviousUnitHistoryModel.For(resident, previousUnit.Ok ? previousUnit.Value : 0, events.Ok && events.Value!.Any(e => e.FromPreviousUnit), "Historial"),
            PreviousUnitUnread: !previousUnit.Ok);
}

/// <summary>Historial tras un traslado (CJ, tercera tanda 5.2 C; script 0077), parcial _HistorialUnidadAnterior: cuántos episodios cerrados de una unidad
/// anterior se podrían pedir (Count) y si ya hay una petición vigente (Requested: entonces salen en la lista). ReturnAction es la pantalla a la que volver
/// tras pedir (Historial o LineaTemporal). Partial: la línea temporal va por tramos y pueden estar en otro. Null si no hay nada que ofrecer.</summary>
public sealed record PreviousUnitHistoryModel(Guid ResidentId, int Count, bool Requested, string ReturnAction, bool Partial = false)
{
    public static PreviousUnitHistoryModel? For(ScopeResidentSummary resident, int count, bool requested, string returnAction) =>
        count > 0 ? new(resident.ResidentId.Value, count, requested, returnAction) : null;
}

/// <summary>Pedir los episodios cerrados de la unidad anterior de un residente trasladado: una finalidad de una lista cerrada y un texto corto (obligatorio con «Otro motivo»)
/// que quedan auditados con cada lectura. Retorno: Historial o LineaTemporal.</summary>
public sealed class PedirHistorialAnteriorFormModel
{
    public Guid ResidenteId { get; set; }

    public ResidApp.Domain.Residents.TransferHistoryPurpose? Finalidad { get; set; }

    [System.ComponentModel.DataAnnotations.StringLength(ResidApp.Domain.Residents.TransferHistoryRequest.MaxTextLength)]
    public string? Motivo { get; set; }

    public string? Retorno { get; set; }
}

/// <summary>Lista de eventos cerrados (parcial _EventosCerradosLista) de Enfermería, Medicina y Dirección. DetailAction null: sin
/// enlace al detalle (la lectura auditada de Dirección no ofrece las pantallas de otros perfiles).</summary>
public sealed record ClosedEventsListModel(IReadOnlyList<ClosedEventSummary> Events, string? DetailAction);

/// <summary>Hitos de la línea temporal (parciales _LineaTemporalLista y _LineaTemporalSemana), con la misma convención de DetailAction. Entries son todos los del residente:
/// solo se enseñan los de Chunk, pero un hito puede necesitar otro de su evento que está en otro tramo. Missing: lo que falta en ellos, para que la semana, que dice qué días
/// no tienen registros, no lo dé por inexistente. OperationId, solo en Dirección: su consulta, de la que son todos los tramos.</summary>
public sealed record TimelineListModel(
    IReadOnlyList<TimelineEntry> Entries, Guid ResidentId, string? DetailAction, TimelineChunk Chunk, string? Missing = null, Guid? OperationId = null);

/// <summary>El botón que abre otro tramo de la línea temporal (parcial _LineaTemporalIrATramo): el que contiene Week o, con All, el historial entero. Step, solo en la pestaña
/// «Semana»: el botón de semana al que sustituye en el borde del tramo (1, anterior; -1, siguiente); entonces abre esa semana en esa pestaña.</summary>
public sealed record TimelineJumpModel(TimelineListModel List, string Text, DateOnly? Week = null, bool All = false, int? Step = null, bool Hidden = false);

/// <summary>Los enlaces de un hito (parcial _AccionesHito), con la misma convención de DetailAction.</summary>
public sealed record TimelineEntryActionsModel(TimelineEntry Entry, string? DetailAction);

/// <summary>Un día de la pestaña «Semana» de la línea temporal, con sus registros del más reciente al más antiguo.</summary>
public sealed record TimelineDay(DateOnly Date, IReadOnlyList<TimelineEntry> Entries)
{
    public bool Urgent => Entries.Any(e => TimelineDisplay.Urgency(e) is not null);
}

/// <summary>Una semana de la pestaña «Semana» (parcial _LineaTemporalSemana), de lunes a domingo. Solo hay semanas con registros: las vacías que se saltan hasta la
/// anterior se cuentan en EmptyWeeksBefore, para decirlo. NothingSince: es la última y ya ha pasado.</summary>
public sealed record TimelineWeek(DateOnly Monday, IReadOnlyList<TimelineDay> Days, int EmptyWeeksBefore, bool NothingSince)
{
    /// <summary>De la más reciente a la más antigua, con los días de la hora del centro.</summary>
    public static IReadOnlyList<TimelineWeek> From(IReadOnlyList<TimelineEntry> entries, DateOnly today)
    {
        var byDay = entries.ToLookup(e => DateOnly.FromDateTime(CenterTime.Local(e.At).DateTime));
        var mondays = byDay.Select(day => ExternalAppointmentCalendarDisplay.MondayOf(day.Key)).Distinct().OrderDescending().ToList();
        return [.. mondays.Select((monday, i) => new TimelineWeek(
            monday,
            [.. Enumerable.Range(0, 7).Select(monday.AddDays).Select(day => new TimelineDay(day, [.. byDay[day]]))],
            i + 1 < mondays.Count ? (monday.DayNumber - mondays[i + 1].DayNumber) / 7 - 1 : 0,
            i == 0 && monday.AddDays(7) <= today))];
    }
}

/// <summary>El tramo de la línea temporal que lleva la página (Orlando, 2026-12-26): semanas completas, de la más reciente a la más antigua, hasta reunir MinEntries registros,
/// porque un historial de un año pesa varios megas. OlderWeek y NewerWeek son la semana por la que se entra en los tramos de al lado; null si no hay. WholeRequested: se
/// ha pedido entero un historial que se reparte en tramos.</summary>
public sealed record TimelineChunk(IReadOnlyList<TimelineWeek> Weeks, DateOnly? OlderWeek, DateOnly? NewerWeek, bool WholeRequested)
{
    public const int MinEntries = 100;

    public IReadOnlyList<TimelineEntry> Entries { get; } = [.. Weeks.SelectMany(w => w.Days.Reverse()).SelectMany(d => d.Entries)];

    public bool Partial => OlderWeek is not null || NewerWeek is not null;

    /// <summary>El tramo que contiene la semana pedida (sin ella, el más reciente). Se busca por fecha, no por número de tramo: un registro nuevo entre dos pulsaciones cambia el
    /// reparto, pero no puede dejar semanas sin enseñar.</summary>
    public static TimelineChunk From(IReadOnlyList<TimelineEntry> entries, DateOnly today, DateOnly? week, bool whole)
    {
        var weeks = TimelineWeek.From(entries, today);
        var chunks = new List<List<TimelineWeek>>();
        foreach (var next in weeks)
        {
            if (chunks.Count == 0 || chunks[^1].Sum(w => w.Days.Sum(d => d.Entries.Count)) >= MinEntries)
            {
                chunks.Add([]);
            }
            chunks[^1].Add(next);
        }
        if (whole || chunks.Count < 2)
        {
            return new(weeks, null, null, WholeRequested: chunks.Count > 1);
        }
        var index = week is null ? 0 : chunks.FindIndex(c => c[^1].Monday <= week);
        index = index < 0 ? chunks.Count - 1 : index;
        return new(
            chunks[index],
            index + 1 < chunks.Count ? chunks[index + 1][0].Monday : null,
            index > 0 ? chunks[index - 1][^1].Monday : null,
            WholeRequested: false);
    }
}

/// <summary>ENF-24 (historia 11 de Enfermería, 9 de Medicina): una versión firmada del basal, vista común a
/// Enfermería y Medicina. Review: a esta versión, que es la vigente, le toca la pregunta anual y quien mira puede contestarla (script 0145); ReviewUnread: no se
/// ha podido comprobar, que no es lo mismo que no tocarle.</summary>
public sealed record BaselineVersionViewModel(
    ScopeResidentSummary Resident, BaselineVersionDetail Version, BaselineReviewDue? Review = null, bool ReviewUnread = false);

public static class BaselineVersionDisplay
{
    /// <summary>La etiqueta de la opción elegida en un ítem del Barthel (BarthelCatalog); si el catálogo ya no la tiene,
    /// su código.</summary>
    public static string BarthelOption(BarthelItem item) =>
        BarthelCatalog.Options[item.ItemCode].FirstOrDefault(o => o.OptionCode == item.SelectedOptionCode)?.Label
        ?? item.SelectedOptionCode;

    /// <summary>Un área que la reevaluación copió del basal anterior y nadie volvió a guardar: de cuándo es, de qué fuente y quién la anotó.</summary>
    public static string Copied(CopiedBaselineInformation copied, BaselineRecordedBy? recordedBy) =>
        $"Copiado del basal anterior. Información del {copied.Date:dd/MM/yyyy}; fuente: {EnumDisplay.Label(copied.Source)}{(copied.SourceOtherText is null ? "" : $" ({copied.SourceOtherText})")}. {RecordedBy(recordedBy)}";

    /// <summary>Lo que cambió otra persona en el borrador, para quien lo creó y antes de firmar: con su nombre (Orlando, 2026-12-18). «Cambiada» para un área,
    /// «Cambiado» para el Barthel.</summary>
    public static string Contributed(BaselineContribution contribution, bool area) =>
        $"{(area ? "Cambiada" : "Cambiado")} por {contribution.Name} ({SystemProfileDisplay.Label(contribution.Profile)}) el {CenterTime.Local(contribution.At):dd/MM/yyyy} a las {CenterTime.Local(contribution.At):HH:mm}.";

    /// <summary>Quién anotó una parte del basal, por perfil y sin nombre. Vacío si no se sabe.</summary>
    public static string RecordedBy(BaselineRecordedBy? recordedBy) =>
        recordedBy is null ? "" : $"Anotado por {SystemProfileDisplay.Label(recordedBy.Profile)} el {CenterTime.Local(recordedBy.At):dd/MM/yyyy}.";
}

public static class ResidentHistoryDisplay
{
    /// <summary>El mismo resumen que las bandejas: la observación del evento propio o las áreas del cambio de
    /// Auxiliar.</summary>
    public static string Summary(ClosedEventSummary item) => Summary(item.Origin, item.Areas, item.Observation);

    /// <summary>ENF-18/MED-20: el mismo resumen para un evento abierto de la ficha del residente.</summary>
    public static string Summary(OpenEventSummary item) => Summary(item.Origin, item.Areas, item.Observation);

    public static string Summary(ClinicalEventOrigin origin, IReadOnlyList<DailyChangeAreaCode> areas, string? observation) => origin switch
    {
        ClinicalEventOrigin.CambioAuxiliar => string.Join(", ", areas.Select(DailyChangeAreaDisplay.Label)),
        _ => observation is null ? "—" : observation.Length <= 120 ? observation : observation[..120] + "…",
    };

    /// <summary>Quién cerró: el sistema (fallecimiento o suspensión, scripts 0042 y 0142); si no, el perfil de la auditoría del cierre, también Dirección
    /// Clínica (cierre excepcional); sin él, la deducción de siempre (un escalado o un evento propio de Medicina lo cerraba Medicina).</summary>
    public static string ClosedBy(ClosedEventSummary item) => item.ClosedBySystem switch
    {
        SystemClosureReason.Fallecimiento => "el sistema, al dar de baja al residente por fallecimiento",
        SystemClosureReason.Suspension => "el sistema, al suspender su atención por un ingreso hospitalario",
        _ => item.ClosedByProfile switch
        {
            SystemProfile.Medicina => "Medicina",
            SystemProfile.DireccionClinica => "Dirección Clínica",
            { } => "Enfermería",
            null => item.Escalated || item.Origin == ClinicalEventOrigin.EventoMedicina ? "Medicina" : "Enfermería",
        },
    };

    /// <summary>HIS-03: basal y ubicación de la fecha del evento.</summary>
    public static string Context(ClinicalEventContext? context) => context is null
        ? "Sin datos de contexto"
        : $"{Baseline(context)} · {context.UnitName ?? "sin ubicación registrada"}";

    public static string Baseline(ClinicalEventContext context) => context.BaselineVersionNumber is null
        ? "Sin basal firmado"
        : $"Basal versión {context.BaselineVersionNumber}, firmado el {CenterTime.Local(context.BaselineSignedAt!.Value):g}";
}

/// <summary>Línea temporal del residente (HIS-02, MED-24), vista común a Enfermería y Medicina. Entries null
/// significa que no se pudo cargar. Week y Whole: el tramo pedido (TimelineChunk).</summary>
public sealed record ResidentTimelineViewModel(
    ScopeResidentSummary Resident, IReadOnlyList<TimelineEntry>? Entries, string DetailAction, int PreviousUnitCount = 0, bool PreviousUnitUnread = false,
    DateOnly? Week = null, bool Whole = false)
{
    public PreviousUnitHistoryModel? PreviousUnit =>
        PreviousUnitHistoryModel.For(Resident, PreviousUnitCount, Entries?.Any(e => e.FromPreviousUnit) == true, "LineaTemporal");

    public string? Missing => PreviousUnitUnread ? "Aquí pueden faltar episodios cerrados de una unidad anterior: no se ha podido comprobar si los hay."
        : PreviousUnit is { Requested: false } ? "Aquí faltan los episodios cerrados de la unidad anterior: no se ven si no los pides."
        : null;
}

/// <summary>Textos en español de cada hito de la línea temporal: su título y sus campos, sin los vacíos.</summary>
public static class TimelineDisplay
{
    /// <summary>Quién lo hizo, para DIR-15: el nombre visible de la cuenta con su perfil, o solo el perfil si la cuenta aún no tiene nombre.</summary>
    public static string Author(TimelineEntry entry)
    {
        var profile = entry.Profile is { } p ? SystemProfileDisplay.Label(p) : "perfil desconocido";
        return string.IsNullOrWhiteSpace(entry.AuthorName) ? $"{profile} (cuenta sin nombre registrado)" : $"{entry.AuthorName} ({profile})";
    }

    public static string Title(TimelineEntry entry) => entry switch
    {
        TimelineEntry.EventRegistered e => e.Origin == ClinicalEventOrigin.CambioAuxiliar ? "Cambio registrado por Auxiliar" : "Evento registrado",
        TimelineEntry.NursingAssessmentSaved => "Valoración de Enfermería guardada",
        TimelineEntry.MedicalAssessmentSaved => "Valoración médica guardada",
        TimelineEntry.NursingAssessmentCorrected => "Valoración de Enfermería corregida",
        TimelineEntry.MedicalAssessmentCorrected => "Valoración médica corregida",
        TimelineEntry.AssessmentRectified r => r.Profile == SystemProfile.Medicina
            ? "Rectificación de la valoración médica"
            : "Rectificación de la valoración de Enfermería",
        TimelineEntry.Escalated => "Escalado a Medicina",
        TimelineEntry.IndicationIssued => "Indicación de Medicina",
        TimelineEntry.IndicationRead => "Indicación leída",
        TimelineEntry.IndicationResolved r => r.Status == MedicalIndicationStatus.Realizada ? "Indicación realizada" : "Indicación no realizada",
        TimelineEntry.IndicationDoneInHospital => "Indicación realizada en el hospital",
        TimelineEntry.HospitalMarkVoided => "Marca «Realizada en el hospital» anulada",
        TimelineEntry.FollowUpStarted f => f.Profile == SystemProfile.Medicina ? "Seguimiento médico iniciado" : "Seguimiento iniciado",
        TimelineEntry.FollowUpActionRecorded a => a.Profile == SystemProfile.Medicina
            ? $"Seguimiento médico: {MedicalFollowUpDisplay.Label(a.Type)}"
            : $"Seguimiento: {FollowUpDisplay.Label(a.Type)}",
        TimelineEntry.UrgentProtocolActivated => "Protocolo urgente activado",
        TimelineEntry.UrgentProtocolEntryRecorded p => $"Protocolo urgente: {UrgentProtocolDisplay.Label(p.Type)}",
        TimelineEntry.ReferralSigned => "Informe de derivación a Urgencias firmado",
        TimelineEntry.EmergencyReturnRecorded r => r.Marks.Correction ? "Vuelta de Urgencias corregida" : "Vuelta de Urgencias registrada",
        TimelineEntry.ReturnAssessmentRecorded r => r.Marks.Correction ? "Valoración de la vuelta de Urgencias corregida" : "Valoración de la vuelta de Urgencias",
        TimelineEntry.ReturnPendingOpened => "Pendiente de la vuelta de Urgencias",
        TimelineEntry.ReturnPendingResolved r => r.Outcome == ReturnPendingOutcome.Conseguido
            ? "Pendiente de la vuelta conseguido"
            : "Pendiente de la vuelta que no se ha podido conseguir",
        TimelineEntry.ReturnNoteVoided { Reason: EmergencyReturnAmendmentReason.ResidenteEquivocado } => EmergencyReturnDisplay.WrongResident,
        TimelineEntry.ReturnNoteVoided v => $"{EmergencyReturnDisplay.Label(v.Kind)}: se ha anulado",
        TimelineEntry.FamilyCallAttempted => "Llamada a la familia",
        TimelineEntry.FamilyCommunicationPrepared => "Comunicación familiar preparada",
        TimelineEntry.FamilyCommunicationCorrected => "Comunicación familiar corregida",
        TimelineEntry.EventClosed { ClosedBySystem: SystemClosureReason.Fallecimiento } => "Evento cerrado por el sistema al dar de baja al residente por fallecimiento",
        TimelineEntry.EventClosed { ClosedBySystem: SystemClosureReason.Suspension } => "Evento cerrado por el sistema al suspender su atención por un ingreso hospitalario",
        TimelineEntry.EventClosed => "Evento cerrado",
        TimelineEntry.BaselineSigned b => $"Basal firmado (versión {b.VersionNumber})",
        TimelineEntry.LocationStarted => "Ubicación",
        _ => entry.GetType().Name,
    };

    /// <summary>La etiqueta roja de lo prioritario o urgente en la pestaña «Semana»; null si no lo es.</summary>
    public static string? Urgency(TimelineEntry entry) => entry switch
    {
        TimelineEntry.EventRegistered { Classification: DailyChangeClassification.Prioritario } => "Prioritario",
        TimelineEntry.UrgentProtocolActivated or TimelineEntry.ReferralSigned => "Urgente",
        _ => null,
    };

    /// <summary>Si una valoración se guardó de nuevo, se corrigió o se rectificó después, o si se corrigió una comunicación a la familia: en la pestaña «Semana» el texto está
    /// plegado y, al abrir la versión antigua, tiene que verse que no es la última palabra. eventEntries son los hitos de su mismo evento.</summary>
    public static IReadOnlyList<string> LaterChanges(TimelineEntry entry, IEnumerable<TimelineEntry> eventEntries)
    {
        if (entry is TimelineEntry.FamilyCommunicationPrepared { Text: null } or TimelineEntry.FamilyCommunicationCorrected { Text: null })
        {
            return ["Corregida después"];
        }
        if (EmergencyReturnState(entry) is { } state)
        {
            return [state];
        }
        if (entry is not (TimelineEntry.NursingAssessmentSaved or TimelineEntry.MedicalAssessmentSaved
            or TimelineEntry.NursingAssessmentCorrected or TimelineEntry.MedicalAssessmentCorrected))
        {
            return [];
        }
        var later = eventEntries.Where(e => e.Profile == entry.Profile && e.At > entry.At).ToList();
        var labels = new List<string>();
        if (later.Any(e => e is TimelineEntry.NursingAssessmentSaved or TimelineEntry.MedicalAssessmentSaved))
        {
            labels.Add("Guardada de nuevo después");
        }
        if (later.Any(e => e is TimelineEntry.NursingAssessmentCorrected or TimelineEntry.MedicalAssessmentCorrected))
        {
            labels.Add("Corregida después");
        }
        if (later.Any(e => e is TimelineEntry.AssessmentRectified))
        {
            labels.Add("Rectificada después");
        }
        return labels;
    }

    /// <summary>La línea que se ve con el hito plegado en la pestaña «Semana»: lo que mejor lo distingue, sin repetir el título. Null si no tiene texto propio.</summary>
    public static string? Preview(TimelineEntry entry) => entry switch
    {
        TimelineEntry.EventRegistered e => ResidentHistoryDisplay.Summary(e.Origin, e.Areas, e.Observation),
        TimelineEntry.NursingAssessmentCorrected or TimelineEntry.MedicalAssessmentCorrected => Fields(entry).Skip(1).Select(f => f.Value).FirstOrDefault(),
        TimelineEntry.IndicationResolved { Incident: { Length: > 0 } incident } => incident,
        TimelineEntry.IndicationDoneInHospital d => d.Text,
        TimelineEntry.UrgentProtocolEntryRecorded p => p.Text ?? p.Service,
        TimelineEntry.EmergencyReturnRecorded r => EnumDisplay.Label(r.Content.Report),
        TimelineEntry.ReturnAssessmentRecorded r => EmergencyReturnDisplay.Fields(r.Content).Select(f => f.Value).FirstOrDefault(),
        TimelineEntry.ReturnPendingOpened p => p.Item.What,
        TimelineEntry.ReturnPendingResolved p => p.What,
        TimelineEntry.FamilyCallAttempted c => ReferralDisplay.Label(c.Result),
        TimelineEntry.FamilyCommunicationPrepared c => c.Text,
        TimelineEntry.FamilyCommunicationCorrected c => c.Text,
        TimelineEntry.EventClosed c => $"Comunicación familiar: {FamilyCommunicationDisplay.Label(c.Decision)}",
        _ => Fields(entry).Select(f => f.Value).FirstOrDefault(),
    };

    public static IReadOnlyList<(string Label, string Value)> Fields(TimelineEntry entry)
    {
        var fields = new List<(string Label, string? Value)>();
        switch (entry)
        {
            case TimelineEntry.EventRegistered e:
                fields.Add(("Clasificación", e.Classification == DailyChangeClassification.Prioritario ? "Prioritario" : "Ordinario"));
                fields.Add(e.Origin == ClinicalEventOrigin.CambioAuxiliar
                    ? ("Áreas", string.Join(", ", e.Areas.Select(DailyChangeAreaDisplay.Label)))
                    : ("Observación", e.Observation));
                fields.AddRange(e.Links.Select(l => ("Episodio enlazado", (string?)(l switch
                {
                    { RegisteredAt: null } => EmergencyReturnDisplay.HiddenLink,
                    { Later: true, RegisteredAt: { } at } => $"Desde este se registró otro el {CenterTime.Local(at):g}",
                    { RegisteredAt: { } at } => $"Registrado desde el episodio del {CenterTime.Local(at):g}",
                }))).Distinct());
                break;
            case TimelineEntry.NursingAssessmentSaved n:
                fields.Add(("Hallazgos", n.Content.Findings));
                fields.Add(("Valoración", n.Content.Assessment));
                fields.Add(("Actuaciones", n.Content.Actions));
                fields.Add(("Comunicaciones", n.Content.Communications));
                fields.Add(("Resultado", n.Content.Outcome));
                fields.Add(("Constantes", VitalSignsDisplay.Summary(n.Content.Vitals)));
                break;
            case TimelineEntry.MedicalAssessmentSaved m:
                fields.Add(("Hallazgos y exploración", m.Content.FindingsAndExamination));
                fields.Add(("Valoración", m.Content.Assessment));
                fields.Add(("Actuaciones", m.Content.Actions));
                fields.Add(("Constantes", VitalSignsDisplay.Summary(m.Content.Vitals)));
                break;
            case TimelineEntry.NursingAssessmentCorrected n:
                fields.Add(("Motivo de la corrección", n.Reason));
                fields.Add(("Hallazgos", n.Content.Findings));
                fields.Add(("Valoración", n.Content.Assessment));
                fields.Add(("Actuaciones", n.Content.Actions));
                fields.Add(("Comunicaciones", n.Content.Communications));
                fields.Add(("Resultado", n.Content.Outcome));
                fields.Add(("Constantes", VitalSignsDisplay.Summary(n.Content.Vitals)));
                break;
            case TimelineEntry.MedicalAssessmentCorrected m:
                fields.Add(("Motivo de la corrección", m.Reason));
                fields.Add(("Hallazgos y exploración", m.Content.FindingsAndExamination));
                fields.Add(("Valoración", m.Content.Assessment));
                fields.Add(("Actuaciones", m.Content.Actions));
                fields.Add(("Constantes", VitalSignsDisplay.Summary(m.Content.Vitals)));
                break;
            case TimelineEntry.AssessmentRectified r:
                fields.Add(("Rectificación", r.Text));
                fields.Add(("Motivo", r.Reason));
                break;
            case TimelineEntry.Escalated s:
                fields.Add(("Motivo", s.Reason));
                break;
            case TimelineEntry.IndicationIssued i:
                fields.Add(("Indicación", i.Text));
                fields.Add(("Fecha prevista o criterio", FollowUpDisplay.Plan(i.DueDate, i.DueTime, i.Criterion)));
                fields.Add(("Información adicional", i.AdditionalInformation));
                break;
            case TimelineEntry.IndicationRead r:
                fields.Add(("Indicación", r.Text));
                break;
            case TimelineEntry.IndicationResolved r:
                fields.Add(("Indicación", r.Text));
                fields.Add(("Incidencia", r.Incident));
                break;
            case TimelineEntry.IndicationDoneInHospital d:
                fields.Add(("Situación", EmergencyReturnState(d)));
                fields.Add(("Indicación", d.Text));
                fields.AddRange(EmergencyReturnDisplay.Fields(d.Test));
                break;
            case TimelineEntry.HospitalMarkVoided v:
                fields.Add(("Indicación", v.Text));
                fields.Add(("Qué se ha anulado", $"La marca que anotó {SystemProfileDisplay.Label(v.RecordedBy)} el {CenterTime.Local(v.RecordedAt):g}"));
                break;
            case TimelineEntry.FollowUpStarted f:
                fields.Add(("Fecha prevista o criterio", FollowUpDisplay.Plan(f.DueDate, f.DueTime, f.Criterion)));
                fields.Add((f.Profile == SystemProfile.Medicina ? "Objetivo" : "Indicaciones de continuidad", f.Notes));
                break;
            case TimelineEntry.FollowUpActionRecorded a:
                fields.Add(("Texto", a.Text));
                fields.Add(("Nueva fecha o criterio", FollowUpDisplay.Plan(a.DueDate, a.DueTime, a.Criterion)));
                fields.Add(("Equipo o turno entrante", a.IncomingTeam));
                break;
            case TimelineEntry.UrgentProtocolActivated p:
                fields.Add(("Nota", p.Note));
                break;
            case TimelineEntry.UrgentProtocolEntryRecorded p:
                fields.Add(("Servicio", p.Service));
                fields.Add(("Hora del contacto", p.ContactedAt is { } contactedAt ? CenterTime.Local(contactedAt).ToString("g") : null));
                fields.Add(("Texto", p.Text));
                break;
            case TimelineEntry.ReferralSigned r:
                fields.Add(("Motivo", r.Reason));
                break;
            case TimelineEntry.EmergencyReturnRecorded r:
                fields.Add(("Situación", EmergencyReturnState(r)));
                fields.AddRange(EmergencyReturnDisplay.Fields(r.Content));
                break;
            case TimelineEntry.ReturnAssessmentRecorded r:
                fields.Add(("Situación", EmergencyReturnState(r)));
                fields.AddRange(EmergencyReturnDisplay.Fields(r.Content));
                break;
            case TimelineEntry.ReturnPendingOpened p:
                fields.Add(("Situación", EmergencyReturnState(p)));
                fields.AddRange(EmergencyReturnDisplay.Fields(p.Item));
                break;
            case TimelineEntry.ReturnPendingResolved p:
                fields.Add(("Situación", EmergencyReturnState(p)));
                fields.Add(("Qué faltaba", p.What));
                fields.Add(("Nota", p.Note));
                break;
            case TimelineEntry.ReturnNoteVoided v:
                fields.Add(("Qué se ha anulado",
                    $"{EmergencyReturnDisplay.Label(v.Kind)}, que anotó {SystemProfileDisplay.Label(v.RecordedBy)} el {CenterTime.Local(v.RecordedAt):g}"));
                fields.Add(("Motivo", v.Reason is { } reason ? EnumDisplay.Label(reason) : null));
                break;
            case TimelineEntry.FamilyCallAttempted c:
                fields.Add(("A quién", c.Contact));
                fields.Add(("Hora de la llamada", CenterTime.Local(c.CalledAt).ToString("g")));
                fields.Add(("Resultado", ReferralDisplay.Label(c.Result)));
                fields.Add(("Nota", c.Note));
                break;
            case TimelineEntry.FamilyCommunicationPrepared c:
                fields.AddRange(FamilyCommunicationFields(c.Type, c.Text));
                break;
            case TimelineEntry.FamilyCommunicationCorrected c:
                fields.AddRange(FamilyCommunicationFields(c.Type, c.Text));
                break;
            case TimelineEntry.EventClosed c:
                fields.Add(("Comunicación familiar", FamilyCommunicationDisplay.Label(c.Decision)));
                break;
            case TimelineEntry.BaselineSigned b:
                fields.Add(("Motivo", BaselineReasonDisplay.Label(b.Reason)));
                fields.Add(("Barthel", $"{b.BarthelTotal} / 100"));
                break;
            case TimelineEntry.LocationStarted l:
                fields.Add(("Unidad", l.UnitName ?? "Sin unidad"));
                break;
        }
        return fields.Where(f => !string.IsNullOrWhiteSpace(f.Value)).Select(f => (f.Label, f.Value!)).ToList();
    }

    /// <summary>Qué fue después de una anotación de la vuelta de Urgencias: lo sustituido y lo anulado se sigue viendo, y tiene que decirlo. Null si sigue valiendo.</summary>
    private static string? EmergencyReturnState(TimelineEntry entry)
    {
        var (corrected, voided) = entry switch
        {
            TimelineEntry.EmergencyReturnRecorded r => (r.Marks.CorrectedLater, r.Marks.VoidedLater),
            TimelineEntry.ReturnAssessmentRecorded r => (r.Marks.CorrectedLater, r.Marks.VoidedLater),
            TimelineEntry.ReturnPendingOpened p => (false, p.VoidedLater),
            TimelineEntry.ReturnPendingResolved p => (false, p.VoidedLater),
            TimelineEntry.IndicationDoneInHospital d => (false, d.VoidedLater),
            _ => (false, false),
        };
        return voided ? "Anulada después" : corrected ? "Sustituida por una corrección posterior" : null;
    }

    private static IEnumerable<(string Label, string? Value)> FamilyCommunicationFields(FamilyCommunicationType type, string? text) => text is null
        ? [("Texto", "El texto se corrigió después, antes de publicarse: la familia no leyó este.")]
        : [("Tipo", FamilyCommunicationDisplay.Label(type)), ("Texto", text)];
}

public static class BaselineReasonDisplay
{
    public static string Label(BaselineReason reason) => reason switch
    {
        BaselineReason.Alta => "Alta",
        BaselineReason.RevisionProgramada => "Revisión programada",
        BaselineReason.CambioFuncionalConsolidado => "Cambio funcional consolidado",
        _ => reason.ToString(),
    };
}
