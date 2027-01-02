using System.ComponentModel.DataAnnotations;
using System.Reflection;
using ResidApp.Application.Ports;
using ResidApp.Application.UseCases;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Baseline;
using ResidApp.Domain.Baseline.Answers;
using ResidApp.Domain.Platform;
using ResidApp.Domain.Scheduling;

namespace ResidApp.Web.Models;

/// <summary>AUX-03: identidad mínima del residente asignado más el resumen del basal vigente (null si
/// todavía no tiene ninguno firmado o si no se pudo leer, y entonces BaselineUnread es true).</summary>
public sealed record AuxiliarResidentDetailViewModel(AssignedResidentSummary Resident, CurrentBaselineSummary? Baseline, bool BaselineUnread = false);

/// <summary>AUX-02: igual que AuxiliarResidentDetailViewModel, más un OperacionId propio por cada una de
/// las dos acciones de cierre ya construidas (grupo A2) — cada formulario necesita el suyo para que un
/// reenvío accidental no duplique el cierre. Turno: el turno del día que se está cerrando.</summary>
public sealed record AuxiliarRegistroViewModel(
    AssignedResidentSummary Resident, CurrentBaselineSummary? Baseline, Guid SinCambiosOperacionId, Guid NoValorableOperacionId,
    AuxiliarTurnoViewModel Turno, bool BaselineUnread = false, string? Motivo = null);

/// <summary>El turno del día que mira un Auxiliar (script 0148): el que está en curso o, si lo pidió, el inmediatamente anterior. Sin turnos del día, Turno es null y
/// el cierre cuenta por día, como en una unidad de Centro de Día. No es el turno de la persona: lo dice el reloj del centro.</summary>
public sealed record AuxiliarTurnoViewModel(DayShiftContext Contexto, bool Anterior)
{
    public static readonly AuxiliarTurnoViewModel PorDia = new(DayShiftContext.ByDay, false);

    public bool EsAnterior => Anterior && Contexto.Previous is not null;

    public DayShiftOccurrence? Turno => EsAnterior ? Contexto.Previous : Contexto.Current;

    public string? Nombre => EsAnterior ? Contexto.PreviousName : Contexto.CurrentName;

    /// <summary>El cierre de ese residente cuenta por turno: el centro tiene turnos del día y su unidad es de residencia.</summary>
    public bool PorTurno(AssignedResidentSummary resident) => Turno is not null && resident.Service != CenterServiceType.CentroDeDia;

    /// <summary>La etiqueta de cierre de la tarjeta de un residente: por turno o, si no le toca, por día, como siempre.</summary>
    public string Cierre(AssignedResidentSummary resident) => PorTurno(resident)
        ? $"{Rotulo(Nombre!)}: {(resident.AusenciaTemporal ? "no corresponde" : resident.CerradoHoy ? "cerrado" : "pendiente")}"
        : $"Cierre cotidiano: {(resident.AusenciaTemporal ? "no corresponde" : resident.CerradoHoy ? "Cerrado hoy" : "Pendiente")}";

    /// <summary>«Turno de mañana», a partir del nombre que le puso el centro («Mañana»). Si ya empieza por «Turno» va tal cual, y una sigla («M1») no se pasa a minúsculas.</summary>
    public static string Rotulo(string nombre) => nombre.StartsWith("Turno", StringComparison.OrdinalIgnoreCase)
        ? nombre
        : $"Turno de {(nombre.Length > 1 && char.IsUpper(nombre[0]) && char.IsLower(nombre[1]) ? char.ToLowerInvariant(nombre[0]) + nombre[1..] : nombre)}";

    /// <summary>El turno que llevan el enlace y los campos ocultos de ese residente: el que se mira si su cierre cuenta por turno, y ninguno si cuenta por día.</summary>
    public DayShiftOccurrence? Para(AssignedResidentSummary resident) => PorTurno(resident) ? Turno : null;

    /// <summary>El turno que se eligió en la lista y que viaja en el enlace: el que está en curso (también si no viaja ninguno) o el inmediatamente anterior.
    /// Null si ya no es ninguno de los dos: ese turno no se puede cerrar.</summary>
    public static AuxiliarTurnoViewModel? Elegido(DayShiftContext contexto, DayShiftOccurrence? elegido) =>
        elegido is null || elegido == contexto.Current ? new AuxiliarTurnoViewModel(contexto, false)
        : elegido == contexto.Previous ? new AuxiliarTurnoViewModel(contexto, true)
        : null;

    /// <summary>El turno que lleva un formulario en sus campos ocultos; null si no lleva ninguno (el centro cierra por día).</summary>
    public static DayShiftOccurrence? De(Guid? turnoId, DateOnly? turnoFecha) =>
        turnoId is { } id && turnoFecha is { } fecha ? new DayShiftOccurrence(id, fecha) : null;
}

/// <summary>AUX-05 "No valorable": el único campo del formulario es el motivo, obligatorio.</summary>
public sealed class NoValorableFormModel
{
    [Required]
    public Guid ResidenteId { get; set; }

    [Required]
    public Guid OperacionId { get; set; }

    [Required]
    [StringLength(500)]
    [Display(Name = "Motivo")]
    public string Motivo { get; set; } = string.Empty;

    /// <summary>El turno del día que se está cerrando (script 0148), tal como estaba al abrir la pantalla; vacíos si el cierre cuenta por día.</summary>
    public Guid? TurnoId { get; set; }

    public DateOnly? TurnoFecha { get; set; }
}

/// <summary>AUX-06 a AUX-12 "Registrar cambio": una sola clase de formulario reutilizada en los dos pasos
/// (RegistrarCambio, que la rellena, y ConfirmarCambio, que la recibe otra vez por campos ocultos más
/// AvisoDirecto, solo exigido en el paso de confirmación cuando la clasificación es Prioritario — de ahí
/// que aquí no lleve [Required]).</summary>
public sealed class RegistrarCambioFormModel
{
    [Required]
    public Guid ResidenteId { get; set; }

    [Required]
    public Guid OperacionId { get; set; }

    /// <summary>Una entrada por cada una de las diez áreas con texto (AUX-06/AUX-07): opcional en las
    /// siete áreas con checklist (donde basta con AreaOpciones), obligatorio en las tres sin checklist.
    /// Una entrada vacía o ausente equivale a "sin texto".</summary>
    public Dictionary<string, string> AreaTexto { get; set; } = new();

    /// <summary>Opciones rápidas marcadas (AUX-07), una entrada por checkbox activado codificada como
    /// "AREA_CODE:OPCION_CODE" — evita el bindeo anidado Dictionary&lt;string, List&lt;string&gt;&gt;, más
    /// frágil desde checkboxes HTML. AuxiliarController la separa por área al construir el comando.</summary>
    public List<string> AreaOpciones { get; set; } = new();

    [Display(Name = "Temperatura (°C)")]
    public decimal? Temperatura { get; set; }

    [Required(ErrorMessage = "Elige una clasificación.")]
    [Display(Name = "Clasificación")]
    public DailyChangeClassification? Clasificacion { get; set; }

    [Display(Name = "Motivo prioritario")]
    public DailyChangePriorityReason? MotivoPrioritario { get; set; }

    [Display(Name = "Aviso directo documentado")]
    [StringLength(1000)]
    public string? AvisoDirecto { get; set; }

    /// <summary>El turno del día que se está cerrando (script 0148), tal como estaba al abrir el formulario; vacíos si el cierre cuenta por día.</summary>
    public Guid? TurnoId { get; set; }

    public DateOnly? TurnoFecha { get; set; }

    /// <summary>Se abrió para cerrar el turno anterior: las dos pantallas lo recuerdan mientras se rellena y se confirma.</summary>
    public bool Anterior { get; set; }
}

public static class DailyChangePriorityReasonDisplay
{
    public static string Label(DailyChangePriorityReason reason) => reason switch
    {
        DailyChangePriorityReason.AlteracionConcienciaEstadoGeneral => "Alteración de conciencia o del estado general",
        DailyChangePriorityReason.CaidaLesionTraumatismo => "Caída, lesión o traumatismo",
        DailyChangePriorityReason.FiebreSospechaInfeccion => "Fiebre o sospecha de infección",
        DailyChangePriorityReason.DolorNuevoIntenso => "Dolor nuevo o intenso",
        DailyChangePriorityReason.DificultadRespiratoria => "Dificultad respiratoria",
        DailyChangePriorityReason.DeficitNeurologicoNuevo => "Déficit neurológico nuevo",
        _ => reason.ToString(),
    };
}

public static class DailyChangeAreaDisplay
{
    public static string Label(DailyChangeAreaCode area) => area switch
    {
        DailyChangeAreaCode.AlimentacionHidratacion => "Alimentación / hidratación",
        DailyChangeAreaCode.MovilidadFuncionalidad => "Movilidad / funcionalidad",
        DailyChangeAreaCode.AnimoConducta => "Ánimo / conducta",
        DailyChangeAreaCode.DolorMalestar => "Dolor / malestar",
        DailyChangeAreaCode.HecesDiuresis => "Heces / diuresis",
        DailyChangeAreaCode.Sueno => "Sueño",
        DailyChangeAreaCode.LesionesPiel => "Lesiones en piel",
        DailyChangeAreaCode.ParticipacionRelacionSocial => "Participación / relación social",
        DailyChangeAreaCode.IncidenciasCaidas => "Incidencias / caídas",
        DailyChangeAreaCode.EstadoConciencia => "Estado de conciencia",
        _ => area.ToString(),
    };
}

public static class DailyChangeAreaOptionDisplay
{
    public static string Label(DailyChangeAreaOptionCode option) => option switch
    {
        DailyChangeAreaOptionCode.NulaIngesta => "Nula ingesta",
        DailyChangeAreaOptionCode.RechazaIngesta => "Rechaza ingesta",
        DailyChangeAreaOptionCode.DisminucionIngestaLiquidos => "Disminución de ingesta de líquidos",
        DailyChangeAreaOptionCode.Atragantamiento => "Atragantamiento",
        DailyChangeAreaOptionCode.ComeMenosHabitual => "Come menos de lo habitual",
        DailyChangeAreaOptionCode.NoQuiereLevantarse => "No quiere levantarse",
        DailyChangeAreaOptionCode.IncapacidadCaminar => "Incapacidad para caminar",
        DailyChangeAreaOptionCode.CaminaConDificultad => "Camina con dificultad",
        DailyChangeAreaOptionCode.DebilidadGeneralizada => "Debilidad generalizada",
        DailyChangeAreaOptionCode.DisminucionAnimo => "Disminución del ánimo",
        DailyChangeAreaOptionCode.Irritabilidad => "Irritabilidad",
        DailyChangeAreaOptionCode.Agresividad => "Agresividad",
        DailyChangeAreaOptionCode.Hiperreactividad => "Hiperreactividad",
        DailyChangeAreaOptionCode.Cefalea => "Cefalea",
        DailyChangeAreaOptionCode.DolorMmss => "Dolor MMSS",
        DailyChangeAreaOptionCode.DolorMmii => "Dolor MMII",
        DailyChangeAreaOptionCode.DolorAbdominal => "Dolor abdominal",
        DailyChangeAreaOptionCode.DolorOtro => "Otro",
        DailyChangeAreaOptionCode.Diarrea => "Diarrea",
        DailyChangeAreaOptionCode.Estrenimiento => "Estreñimiento",
        DailyChangeAreaOptionCode.DisminucionDiuresis => "Disminución de diuresis",
        DailyChangeAreaOptionCode.CambiosColoracionOrina => "Cambios de coloración de la orina",
        DailyChangeAreaOptionCode.Insomnio => "Insomnio",
        DailyChangeAreaOptionCode.Somnolencia => "Somnolencia",
        DailyChangeAreaOptionCode.Herida => "Herida",
        DailyChangeAreaOptionCode.Upp => "UPP",
        DailyChangeAreaOptionCode.Hematoma => "Hematoma",
        DailyChangeAreaOptionCode.PielEnrojecida => "Piel enrojecida",
        _ => option.ToString(),
    };
}

public static class BaselineAreaDisplay
{
    public static string Label(BaselineArea area) => area switch
    {
        BaselineArea.Movilidad => "Movilidad",
        BaselineArea.Alimentacion => "Alimentación",
        BaselineArea.Continencia => "Continencia",
        BaselineArea.AseoHigiene => "Aseo e higiene",
        BaselineArea.Cognicion => "Cognición",
        BaselineArea.Comunicacion => "Comunicación",
        BaselineArea.Conducta => "Conducta",
        BaselineArea.Sueno => "Sueño",
        BaselineArea.AyudasHabituales => "Ayudas habituales",
        _ => area.ToString(),
    };

    /// <summary>Id del icono del área en el sprite (guía de diseño, 2.E). Orienta sobre el tema; nunca dice nada del valor.</summary>
    public static string Icon(BaselineArea area) => area switch
    {
        BaselineArea.Movilidad => "area-movilidad",
        BaselineArea.Alimentacion => "area-alimentacion",
        BaselineArea.Continencia => "area-continencia",
        BaselineArea.AseoHigiene => "area-aseo",
        BaselineArea.Cognicion => "area-cognicion",
        BaselineArea.Comunicacion => "area-comunicacion",
        BaselineArea.Conducta => "area-conducta",
        BaselineArea.Sueno => "area-sueno",
        BaselineArea.AyudasHabituales => "area-ayudas",
        _ => "areas",
    };

    /// <summary>Resumen genérico de una respuesta de área: una línea «Campo: valores» por cada campo con dato,
    /// con el nombre en español del campo ([Display] de la respuesta) y la etiqueta de cada valor de catálogo
    /// (EnumDisplay). Las respuestas de varias opciones se unen con comas. Lo usan AUX-03, la confirmación del
    /// basal y el informe de derivación.</summary>
    public static IReadOnlyList<string> Summarize(IBaselineAreaAnswer answer) =>
        answer.GetType().GetProperties()
            .Select(property => (
                Label: property.GetCustomAttribute<DisplayAttribute>()?.Name ?? property.Name,
                Values: (property.GetValue(answer) switch
                    {
                        null => [],
                        string text => [text],
                        System.Collections.IEnumerable items => items.Cast<object>(),
                        var value => [value],
                    })
                    .Select(value => value is Enum option ? EnumDisplay.Label(option) : value.ToString()!)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .ToList()))
            .Where(field => field.Values.Count > 0)
            .Select(field => $"{field.Label}: {string.Join(", ", field.Values)}")
            .ToList();
}

/// <summary>Etiqueta en español de un valor de enum ([Display(Name)], la misma que usa GetEnumSelectList); si no
/// la tiene, su nombre.</summary>
public static class EnumDisplay
{
    public static string Label(Enum value) =>
        value.GetType().GetField(value.ToString())?
            .GetCustomAttributes(typeof(DisplayAttribute), false).OfType<DisplayAttribute>().FirstOrDefault()?.Name
        ?? value.ToString();
}
