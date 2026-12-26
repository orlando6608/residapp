using System.Net;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Domain.Medicina;
using ResidApp.Infrastructure.Persistence;
using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>Pestaña «Semana» de la línea temporal (HIS-02): cómo se reparten los registros en semanas y días, qué se ve con cada uno plegado y que las dos pestañas
/// llevan lo mismo. El cambio de semana y de pestaña es JavaScript: se mira con la skill probar-en-navegador.</summary>
public partial class LineaTemporalSemanaTests(ResidentsFlowTests.WebAppFactory factory) : IClassFixture<ResidentsFlowTests.WebAppFactory>
{
    private static readonly Guid Fall = Guid.NewGuid();
    private static readonly Guid Sleep = Guid.NewGuid();
    private static readonly VitalSigns NoVitals = new(null, null, null, null, null, null, null, null, null, null, null, null);

    private static DateTimeOffset At(string utc) => DateTimeOffset.Parse(utc + "Z", System.Globalization.CultureInfo.InvariantCulture);

    private static TimelineEntry.EventRegistered Registered(string utc, Guid eventId, DailyChangeClassification classification, params DailyChangeAreaCode[] areas) =>
        new(At(utc), eventId, SystemProfile.Auxiliar, ClinicalEventOrigin.CambioAuxiliar, classification, null, areas);

    private static NursingAssessmentContent Nursing(string findings) => new(findings, null, null, null, null, NoVitals);

    /// <summary>Del más reciente al más antiguo, como los da la consulta: una semana con dos eventos, tres semanas sin nada y otra con el basal y la ubicación.</summary>
    internal static readonly IReadOnlyList<TimelineEntry> Entries =
    [
        new TimelineEntry.EventClosed(At("2026-12-13T10:20"), Fall, SystemProfile.Enfermeria, FamilyCommunicationDecision.NoComunicar),
        new TimelineEntry.FamilyCallAttempted(At("2026-12-12T10:35"), Fall, SystemProfile.Medicina, "Hija", At("2026-12-12T10:25"), FamilyCallResult.NoContesta, null),
        new TimelineEntry.ReferralSigned(At("2026-12-12T10:05"), Fall, SystemProfile.Medicina, "Dolor al apoyar la pierna."),
        new TimelineEntry.NursingAssessmentCorrected(At("2026-12-12T09:50"), Fall, Nursing("Dolor en la pierna derecha."), "Faltaba qué pierna."),
        new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T09:20"), Fall, Nursing("Dolor en una pierna.")),
        Registered("2026-12-12T09:05", Fall, DailyChangeClassification.Prioritario, DailyChangeAreaCode.IncidenciasCaidas),
        Registered("2026-12-12T03:00", Sleep, DailyChangeClassification.Ordinario, DailyChangeAreaCode.Sueno),
        new TimelineEntry.LocationStarted(At("2026-11-09T11:00"), "Unidad Jardín"),
    ];

    [Fact]
    public void LasSemanas_VanDeLunesADomingo_DeLaMasRecienteALaMasAntigua_YDicenCuantasSeSaltan()
    {
        var weeks = TimelineWeek.From(Entries, new DateOnly(2026, 12, 25));

        Assert.Equal([new DateOnly(2026, 12, 7), new DateOnly(2026, 11, 9)], weeks.Select(w => w.Monday));
        Assert.All(weeks, w => Assert.Equal(7, w.Days.Count));
        Assert.Equal([0, 0, 0, 0, 0, 6, 1], weeks[0].Days.Select(d => d.Entries.Count));
        Assert.Equal([false, false, false, false, false, true, false], weeks[0].Days.Select(d => d.Urgent));
        Assert.Equal([3, 0], weeks.Select(w => w.EmptyWeeksBefore));
        // Ningún registro se pierde y siguen en el orden de la lista.
        Assert.Equal(Entries, weeks.SelectMany(w => w.Days.Reverse()).SelectMany(d => d.Entries));
    }

    [Theory]
    [InlineData("2026-12-13", false)] // el domingo de esa misma semana
    [InlineData("2026-12-14", true)]
    public void SoloLaUltimaSemana_YSiYaHaPasado_DiceQueNoHayNadaDespues(string today, bool expected) =>
        Assert.Equal([expected, false], TimelineWeek.From(Entries, DateOnly.Parse(today)).Select(w => w.NothingSince));

    [Fact]
    public void ElDia_EsElDeLaHoraDelCentro_NoElDeUtc()
    {
        // Domingo a las 23:30 en UTC: en Madrid ya es lunes, de la semana siguiente.
        TimelineEntry entry = new TimelineEntry.LocationStarted(At("2026-12-13T23:30"), "Unidad Jardín");
        Assert.Equal(new DateOnly(2026, 12, 14), Assert.Single(TimelineWeek.From([entry], new DateOnly(2026, 12, 25))).Monday);

        using (CenterTime.Use(TimeZoneInfo.FindSystemTimeZoneById("Atlantic/Canary")))
        {
            Assert.Equal(new DateOnly(2026, 12, 7), Assert.Single(TimelineWeek.From([entry], new DateOnly(2026, 12, 25))).Monday);
        }
    }

    [Fact]
    public void SoloLoPrioritarioOUrgente_LlevaEtiquetaRoja()
    {
        Assert.Equal([null, null, "Urgente", null, null, "Prioritario", null, null], Entries.Select(TimelineDisplay.Urgency));
        Assert.Equal("Urgente", TimelineDisplay.Urgency(new TimelineEntry.UrgentProtocolActivated(At("2026-12-12T09:42"), Fall, SystemProfile.Medicina, null)));
    }

    [Fact]
    public void UnaValoracionPlegada_DiceSiSeCorrigioORectificoDespues_YSoloLaSuya()
    {
        var saved = Entries.OfType<TimelineEntry.NursingAssessmentSaved>().Single();
        var corrected = Entries.OfType<TimelineEntry.NursingAssessmentCorrected>().Single();
        var medical = new TimelineEntry.MedicalAssessmentSaved(At("2026-12-12T09:30"), Fall, new MedicalAssessmentContent("Sin deformidad.", null, null, NoVitals));
        var rectified = new TimelineEntry.AssessmentRectified(At("2026-12-13T09:00"), Fall, SystemProfile.Enfermeria, "Era la izquierda.", "Error al escribir.");
        TimelineEntry[] all = [.. Entries.Where(e => e.EventId == Fall), medical, rectified];

        Assert.Equal(["Corregida después", "Rectificada después"], TimelineDisplay.LaterChanges(saved, all));
        Assert.Equal(["Rectificada después"], TimelineDisplay.LaterChanges(corrected, all));
        // La corrección es de Enfermería: la valoración médica del mismo evento no lleva el aviso, ni nada que no sea una valoración.
        Assert.Empty(TimelineDisplay.LaterChanges(medical, all));
        Assert.All(all.Except([saved, corrected]), e => Assert.Empty(TimelineDisplay.LaterChanges(e, all)));
    }

    [Fact]
    public void UnaCorreccionSuperadaPorOtra_LoDice_YLaUltimaNo()
    {
        static MedicalAssessmentContent Medical(string findings) => new(findings, null, null, NoVitals);
        TimelineEntry last = new TimelineEntry.MedicalAssessmentCorrected(At("2026-12-12T11:00"), Fall, Medical("Tercera."), "Otra vez.");
        TimelineEntry first = new TimelineEntry.MedicalAssessmentCorrected(At("2026-12-12T10:00"), Fall, Medical("Segunda."), "Faltaba algo.");
        TimelineEntry saved = new TimelineEntry.MedicalAssessmentSaved(At("2026-12-12T09:00"), Fall, Medical("Primera."));

        Assert.Empty(TimelineDisplay.LaterChanges(last, [last, first, saved]));
        Assert.Equal(["Corregida después"], TimelineDisplay.LaterChanges(first, [last, first, saved]));
        Assert.Equal(["Corregida después"], TimelineDisplay.LaterChanges(saved, [last, first, saved]));
    }

    /// <summary>Mientras se valora se puede guardar varias veces y cada vez es un registro: las versiones antiguas dicen que hay otra posterior.</summary>
    [Fact]
    public void UnaValoracionGuardadaDeNuevo_LoDiceEnLasAntiguas_NoEnLaUltima_NiPorLaDelOtroPerfil()
    {
        static MedicalAssessmentContent Medical(string findings) => new(findings, null, null, NoVitals);
        TimelineEntry[] all =
        [
            new TimelineEntry.MedicalAssessmentSaved(At("2026-12-12T12:00"), Fall, Medical("Médica, segunda.")),
            new TimelineEntry.MedicalAssessmentSaved(At("2026-12-12T11:00"), Fall, Medical("Médica, primera.")),
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T10:00"), Fall, Nursing("Enfermería, tercera.")),
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T09:30"), Fall, Nursing("Enfermería, segunda.")),
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T09:00"), Fall, Nursing("Enfermería, primera.")),
        ];

        Assert.Equal(
            [[], ["Guardada de nuevo después"], [], ["Guardada de nuevo después"], ["Guardada de nuevo después"]],
            all.Select(e => TimelineDisplay.LaterChanges(e, all)));
    }

    [Fact]
    public void LaLineaPlegada_EnseñaLoQueDistingueCadaRegistro()
    {
        Assert.Equal(
            ["Comunicación familiar: No comunicar", "No contesta", "Dolor al apoyar la pierna.", "Dolor en la pierna derecha.", "Dolor en una pierna.",
             "Incidencias / caídas", "Sueño", "Unidad Jardín"],
            Entries.Select(TimelineDisplay.Preview));
        // Una indicación no realizada enseña la incidencia, y una acción sin texto no enseña nada: la vista pone entonces el nombre del evento.
        Assert.Equal("La residente no quiso.", TimelineDisplay.Preview(new TimelineEntry.IndicationResolved(
            At("2026-12-12T12:00"), Fall, "Paseo corto.", MedicalIndicationStatus.NoRealizada, "La residente no quiso.")));
        Assert.Null(TimelineDisplay.Preview(new TimelineEntry.FollowUpActionRecorded(
            At("2026-12-12T12:00"), Fall, SystemProfile.Enfermeria, FollowUpActionType.Recepcion, null, null, null, null)));
    }

    [Theory]
    [InlineData("ENFERMERIA", "Enfermeria", "DetalleCambio")]
    [InlineData("MEDICINA", "Medicina", "Escalado")]
    public async Task LasDosPestañas_TraenLosMismosRegistros_YLosMismosEnlaces(string profile, string area, string detailAction)
    {
        var page = await PageAsync(profile, area);
        var (list, week) = (Panel(page, "vista-lista"), Panel(page, "vista-semana"));

        Assert.Matches("id=\"pestana-lista\"[^>]*aria-selected=\"true\"[^>]*>Lista</button>", page);
        Assert.Matches("id=\"pestana-semana\"[^>]*aria-selected=\"false\"[^>]*>Semana</button>", page);
        foreach (var panel in new[] { list, week })
        {
            Assert.All(Entries, e => Assert.Contains($">{TimelineDisplay.Title(e)}</span>", panel));
            Assert.All(Entries.SelectMany(TimelineDisplay.Fields), f => Assert.Contains(f.Value, panel));
            Assert.Equal(Entries.Count(e => e.EventId is not null), Regex.Matches(panel, $"href=\"/{area}/{detailAction}\\?eventoId=[^\"]+\"[^>]*>Ver evento</a>").Count);
            Assert.Single(Regex.Matches(panel, $"data-descarga[^>]*href=\"/{area}/InformeDerivacion\\?eventoId={Fall}\"[^>]*>Descargar PDF</a>"));
        }
        // Al imprimir sale siempre la lista, y «Atrás» desde un evento puede volver a la semana.
        Assert.Matches("class=\"tab-pane active d-print-block\" id=\"vista-lista\"", page);
        Assert.Matches("class=\"tab-pane d-print-none\" id=\"vista-semana\"[^>]*data-recordar=\"si\"", page);
        Assert.Contains("src=\"/js/linea-temporal.js", page);
    }

    [Fact]
    public async Task LaSemana_EnseñaLaMasReciente_ConSusDiasSusHuecosYSusAvisos()
    {
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria"), "vista-semana");
        var weeks = Regex.Matches(week, "<div data-semana=\"([0-9-]+)\" data-titulo=\"([^\"]+)\"( hidden=\"hidden\")?>").ToList();

        Assert.Equal(["2026-12-07", "2026-11-09"], weeks.Select(m => m.Groups[1].Value));
        Assert.Equal([false, true], weeks.Select(m => m.Groups[3].Success));
        Assert.Matches("id=\"semana-titulo\"[^>]*>7 – 13 de diciembre de 2026</h2>", week);
        Assert.Contains("aria-label=\"Sábado, 12 de diciembre: 6 registros, con algo prioritario o urgente\"", week);
        Assert.Contains("aria-label=\"Domingo, 13 de diciembre: 1 registro\"", week);
        Assert.Matches("data-ir=\"dia-2026-12-11\" disabled=\"disabled\"\\s+aria-label=\"Viernes, 11 de diciembre: sin registros\"", week);
        Assert.Contains("<p class=\"text-muted my-2\">Del lunes 7 al viernes 11 de diciembre · sin registros</p>", week);
        Assert.Contains(">6 h sin registros</li>", week); // de las 04:00 a las 10:05
        Assert.Single(Regex.Matches(week, "sin registros</li>"));
        Assert.Contains("Las 3 semanas de antes no tienen registros; «Semana anterior» las salta.", week);
        // Todos plegados, con la hora del centro, y el que no es la apertura dice de qué evento es.
        Assert.Equal(Entries.Count, Regex.Matches(week, "<details class=\"semana-nota\">").Count);
        Assert.Contains("<span class=\"semana-hora\">10:05</span>", week);
        Assert.Contains("Evento:</span> Incidencias / caídas (12/12/2026)", week);
        // Lo que un hueco no significa, y qué hora es la que se ve.
        Assert.Contains("La hora es la del registro, no la de lo ocurrido. Un día sin registros no significa que no pasara nada", week);
    }

    [Fact]
    public async Task LosDiasVaciosSeguidos_VanEnUnaLinea_YUnoSuelto_ConSuFecha()
    {
        TimelineEntry[] entries =
        [
            new TimelineEntry.LocationStarted(At("2026-12-05T11:00"), "Unidad Jardín"),
            new TimelineEntry.LocationStarted(At("2026-12-02T11:00"), "Unidad Patio"),
        ];
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria", entries), "vista-semana");

        Assert.Equal(
            ["Domingo, 6 de diciembre", "Del jueves 3 al viernes 4 de diciembre", "Del lunes 30 de noviembre al martes 1 de diciembre"],
            Regex.Matches(week, "<p class=\"text-muted my-2\">([^<]+) · sin registros</p>").Select(m => m.Groups[1].Value));
    }

    /// <summary>Plegar no puede esconder lo prioritario, lo urgente, que una valoración se cambió después ni que es de otra unidad: tiene que verse en el resumen.</summary>
    [Fact]
    public async Task ConElRegistroPlegado_SeVenSusEtiquetas()
    {
        TimelineEntry[] entries =
        [
            new TimelineEntry.AssessmentRectified(At("2026-12-13T11:00"), Fall, SystemProfile.Enfermeria, "Era la izquierda.", "Error al escribir."),
            .. Entries.Where(e => e.EventId == Fall),
            new TimelineEntry.EventClosed(At("2026-12-01T10:00"), Sleep, SystemProfile.Enfermeria, FamilyCommunicationDecision.NoComunicar) { FromPreviousUnit = true },
        ];
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria", entries), "vista-semana");

        string Row(string title) => Assert.Single(Regex.Matches(week, "<li class=\"[^\"]*\"> <span class=\"semana-punto\".*?</summary>|<li> <span class=\"semana-punto\".*?</summary>")
            .Select(m => m.Value), row => row.Contains($">{title}</span>", StringComparison.Ordinal));
        string[] Labels(string title) => [.. Regex.Matches(Row(title), "<span class=\"badge [^\"]+\">([^<]+)</span>").Select(m => m.Groups[1].Value)];

        Assert.Equal(["Prioritario", "Auxiliar"], Labels(TimelineDisplay.Title(entries.OfType<TimelineEntry.EventRegistered>().Single())));
        Assert.Equal(["Urgente", "Medicina"], Labels(TimelineDisplay.Title(entries.OfType<TimelineEntry.ReferralSigned>().Single())));
        Assert.Equal(["Corregida después", "Rectificada después", "Enfermería"], Labels(TimelineDisplay.Title(entries.OfType<TimelineEntry.NursingAssessmentSaved>().Single())));
        Assert.Equal(["Rectificada después", "Enfermería"], Labels(TimelineDisplay.Title(entries.OfType<TimelineEntry.NursingAssessmentCorrected>().Single())));
        Assert.Single(Regex.Matches(week, ">De una unidad anterior</span> </span> <span class=\"semana-adelanto"));
        Assert.Equal(2, Regex.Matches(week, "<li class=\"semana-urgente\">").Count);
    }

    [Fact]
    public async Task UnaValoracionGuardadaDeNuevo_LoDiceConElRegistroPlegado_YNoPorLaDeOtroEvento()
    {
        TimelineEntry[] entries =
        [
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T11:00"), Sleep, Nursing("Ha dormido bien.")),
            new TimelineEntry.NursingAssessmentCorrected(At("2026-12-12T10:10"), Fall, Nursing("Dolor en la pierna derecha."), "Faltaba qué pierna."),
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T09:40"), Fall, Nursing("Dolor en una pierna.")),
            new TimelineEntry.NursingAssessmentSaved(At("2026-12-12T09:20"), Fall, Nursing("Dolor.")),
            Registered("2026-12-12T09:05", Fall, DailyChangeClassification.Ordinario, DailyChangeAreaCode.IncidenciasCaidas),
        ];
        var page = await PageAsync("ENFERMERIA", "Enfermeria", entries);

        Assert.Equal(
            ["Ha dormido bien.: Enfermería", "Dolor en la pierna derecha.: Enfermería", "Dolor en una pierna.: Corregida después, Enfermería",
             "Dolor.: Guardada de nuevo después, Corregida después, Enfermería", "Incidencias / caídas: Auxiliar"],
            Regex.Matches(Panel(page, "vista-semana"), "<summary>.*?</summary>").Select(row =>
                $"{Regex.Match(row.Value, "<span class=\"semana-adelanto [^\"]*\">([^<]*)</span>").Groups[1].Value}: " +
                string.Join(", ", Regex.Matches(row.Value, "<span class=\"badge [^\"]+\">([^<]+)</span>").Select(m => m.Groups[1].Value))));
        Assert.DoesNotContain("Guardada de nuevo después", Panel(page, "vista-lista")); // en la lista está todo el texto a la vista
    }

    [Fact]
    public async Task UnInformeDeUnaUnidadAnterior_LlevaSuMarca_YNoSeDescargaEnNingunaPestaña()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria",
            [new TimelineEntry.ReferralSigned(At("2026-12-12T10:05"), Fall, SystemProfile.Medicina, "Dolor al apoyar la pierna.") { FromPreviousUnit = true }], previousUnit: () => 1);

        Assert.DoesNotContain("Descargar PDF", page);
        Assert.DoesNotContain("InformeDerivacion", page);
        foreach (var panel in new[] { Panel(page, "vista-lista"), Panel(page, "vista-semana") })
        {
            Assert.Contains(">De una unidad anterior</span>", panel);
            Assert.Contains(">Ver evento</a>", panel);
        }
        Assert.DoesNotContain("Aquí faltan", page); // ya se han pedido
    }

    /// <summary>La semana dice qué días no tienen registros: si faltan episodios, no puede darlos por inexistentes. El aviso general va encima de las pestañas.</summary>
    [Theory]
    [InlineData(2, "tiene 2 episodios cerrados en una unidad anterior", "Aquí faltan los episodios cerrados de la unidad anterior: no se ven si no los pides.")]
    [InlineData(null, "No se ha podido comprobar si hay episodios cerrados de una unidad anterior.", "Aquí pueden faltar episodios cerrados de una unidad anterior: no se ha podido comprobar si los hay.")]
    [InlineData(0, null, null)]
    public async Task SiFaltanEpisodiosDeLaUnidadAnterior_LoDicenElAvisoDeArriba_YCadaSemana(int? count, string? notice, string? missing)
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", previousUnit: () => count ?? throw new InvalidOperationException("Fallo de prueba."));
        var week = Panel(page, "vista-semana");

        if (missing is null)
        {
            Assert.DoesNotMatch("Aquí (pueden faltar|faltan)", page);
            return;
        }
        Assert.InRange(page.IndexOf(notice!, StringComparison.Ordinal), 0, page.IndexOf("id=\"pestana-lista\"", StringComparison.Ordinal));
        Assert.Equal(2, Regex.Matches(week, Regex.Escape(missing)).Count); // una por semana
    }

    /// <summary>Una comunicación a la familia corregida antes de publicarse: las dos pestañas lo dicen, y el texto que se sustituyó no sale (llega sin él).</summary>
    [Fact]
    public async Task UnaComunicacionCorregida_LoDiceEnLasDosPestañas_YSoloEnseñaElTextoVigente()
    {
        TimelineEntry[] entries =
        [
            new TimelineEntry.FamilyCommunicationCorrected(At("2026-12-12T12:00"), Fall, SystemProfile.Medicina, FamilyCommunicationType.Relevante, "Está mejor; la vigilamos."),
            new TimelineEntry.FamilyCommunicationCorrected(At("2026-12-12T11:30"), Fall, SystemProfile.Enfermeria, FamilyCommunicationType.Ordinaria, null),
            new TimelineEntry.FamilyCommunicationPrepared(At("2026-12-12T11:00"), Fall, SystemProfile.Enfermeria, FamilyCommunicationType.Ordinaria, null),
            Registered("2026-12-12T09:05", Fall, DailyChangeClassification.Ordinario, DailyChangeAreaCode.IncidenciasCaidas),
        ];
        const string superseded = "El texto se corrigió después, antes de publicarse: la familia no leyó este.";
        Assert.Equal([[], ["Corregida después"], ["Corregida después"], []], entries.Select(e => TimelineDisplay.LaterChanges(e, entries)));
        Assert.Equal([("Tipo", FamilyCommunicationDisplay.Label(FamilyCommunicationType.Relevante)), ("Texto", "Está mejor; la vigilamos.")], TimelineDisplay.Fields(entries[0]));
        Assert.All(entries[1..3], e => Assert.Equal([("Texto", superseded)], TimelineDisplay.Fields(e)));

        var page = await PageAsync("ENFERMERIA", "Enfermeria", entries);
        var (list, week) = (Panel(page, "vista-lista"), Panel(page, "vista-semana"));

        foreach (var panel in new[] { list, week })
        {
            Assert.Equal(2, Regex.Matches(panel, ">Comunicación familiar corregida</span>").Count);
            Assert.Single(Regex.Matches(panel, ">Comunicación familiar preparada</span>"));
            Assert.Equal(2, Regex.Matches(panel, Regex.Escape(superseded)).Count);
            Assert.Contains(">Está mejor; la vigilamos.</dd>", panel);
        }
        Assert.Equal(2, Regex.Matches(week, ">Corregida después</span>").Count);
        // Plegada, la vigente enseña su texto; las otras, de qué evento son.
        Assert.Equal(["Está mejor; la vigilamos.", "Incidencias / caídas (12/12/2026)", "Incidencias / caídas (12/12/2026)", "Incidencias / caídas"],
            Regex.Matches(week, "<span class=\"semana-adelanto [^\"]*\">([^<]*)</span>").Select(m => m.Groups[1].Value));
    }

    [Theory]
    [InlineData("2026-12-12T10:00", "2026-12-12T12:59", null)]
    [InlineData("2026-12-12T10:00", "2026-12-12T13:00", "3")]
    // Los días del cambio de hora cuentan las horas que pasaron, no la resta de las que se ven: de 01:30 a 05:30 en marzo y de 01:30 a 03:30 en octubre.
    [InlineData("2026-03-29T00:30", "2026-03-29T03:30", "3")]
    [InlineData("2026-10-24T23:30", "2026-10-25T02:30", "3")]
    public async Task ElHueco_SaleDesdeTresHorasDeVerdad(string first, string second, string? hours)
    {
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria",
            [new TimelineEntry.LocationStarted(At(second), "Unidad Patio"), new TimelineEntry.LocationStarted(At(first), "Unidad Jardín")]), "vista-semana");

        Assert.Equal(hours is null ? [] : [hours], Regex.Matches(week, "<li class=\"semana-hueco\">(\\d+) h sin registros</li>").Select(m => m.Groups[1].Value));
    }

    [Fact]
    public async Task ElCambioDeAño_YUnaSolaSemanaVacia_SeDicenBien()
    {
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria",
            [new TimelineEntry.LocationStarted(At("2026-01-14T11:00"), "Unidad Patio"), new TimelineEntry.LocationStarted(At("2026-01-01T11:00"), "Unidad Jardín")]), "vista-semana");

        Assert.Contains("data-semana=\"2025-12-29\" data-titulo=\"29 de diciembre de 2025 – 4 de enero de 2026\"", week);
        Assert.Contains("La semana de antes no tiene registros; «Semana anterior» la salta.", week);
        Assert.Contains("Del lunes 29 al miércoles 31 de diciembre · sin registros", week);
    }

    [Fact]
    public async Task LaSemanaEnCurso_MarcaHoy_YNoDaPorVaciosLosDiasQueNoHanLlegado()
    {
        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(CenterTime.Local(now).DateTime);
        var week = Panel(await PageAsync("ENFERMERIA", "Enfermeria", [new TimelineEntry.LocationStarted(now, "Unidad Jardín")]), "vista-semana");

        Assert.Matches($"data-ir=\"dia-{today:yyyy-MM-dd}\" aria-current=\"date\"", week);
        Assert.Single(Regex.Matches(week, "aria-current"));
        Assert.DoesNotContain("Aquí no hay registros posteriores", week);
        // Solo se dan por vacíos los días de la semana anteriores a hoy, si los hay.
        var empty = Regex.Matches(week, "<p class=\"text-muted my-2\">([^<]+) · sin registros</p>").Select(m => m.Groups[1].Value).ToList();
        if (today.DayOfWeek == DayOfWeek.Monday)
        {
            Assert.Empty(empty);
        }
        else
        {
            Assert.EndsWith(today.AddDays(-1).ToString("d 'de' MMMM", System.Globalization.CultureInfo.GetCultureInfo("es-ES")), Assert.Single(empty));
        }
    }

    [Fact]
    public async Task SiNoSePuedeLeer_LoDice_YNoEnseñaPestañas()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", fails: true);

        Assert.Contains("No se ha podido cargar la línea temporal. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("pestana-semana", page);
        Assert.DoesNotContain("todavía no tiene registros", page);
    }

    [Fact]
    public async Task SinNingunRegistro_LoDice_YNoEnseñaPestañas()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", entries: []);

        Assert.Contains("Este residente todavía no tiene registros en la línea temporal.", page);
        Assert.DoesNotContain("pestana-semana", page);
    }

    private static string Panel(string page, string id)
    {
        var start = page.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        Assert.True(start >= 0, $"No está el panel {id}.");
        var end = page.IndexOf("id=\"vista-semana\"", start + 10, StringComparison.Ordinal);
        return Regex.Replace(end < 0 ? page[start..] : page[start..end], "[ \t\r\n]+", " ");
    }

    /// <summary>La pantalla entera, con un residente y una línea temporal inventados: las fechas fijas no se pueden conseguir registrando por la aplicación.</summary>
    private async Task<string> PageAsync(
        string profile, string area, IReadOnlyList<TimelineEntry>? entries = null, bool fails = false, Func<int>? previousUnit = null, string query = "")
    {
        var resident = new ScopeResidentSummary(ResidentId.From(Guid.NewGuid()), "Residente Semana", UnitId.From(Guid.NewGuid()), "Unidad Jardín", false);
        var app = factory.WithWebHostBuilder(builder => builder.ConfigureTestServices(services =>
        {
            services.AddScoped(provider => Fake<IEnfermeriaResidentDirectory>(
                ActivatorUtilities.CreateInstance<SqlEnfermeriaResidentDirectory>(provider),
                (nameof(IEnfermeriaResidentDirectory.ListAsync), () => Task.FromResult<IReadOnlyList<ScopeResidentSummary>>([resident]))));
            services.AddScoped(provider => Fake<IChangeInboxDirectory>(
                ActivatorUtilities.CreateInstance<SqlChangeInboxDirectory>(provider),
                (nameof(IChangeInboxDirectory.ListTimelineAsync), () => fails ? throw new InvalidOperationException("Fallo de prueba.") : Task.FromResult(entries ?? Entries)),
                (nameof(IChangeInboxDirectory.CountPreviousUnitClosedEventsAsync), () => Task.FromResult(previousUnit?.Invoke() ?? 0))));
        }));
        var (subject, _) = await SesionTests.SeedAccountAsync(profile);
        var client = await SesionTests.LoginAsync(app, subject);
        Assert.Equal(HttpStatusCode.Redirect, (await client.GetAsync("/ProfileScope/Select")).StatusCode);
        return WebUtility.HtmlDecode(await client.GetStringAsync($"/{area}/LineaTemporal?residenteId={resident.ResidentId.Value}{query}"));
    }

    internal static T Fake<T>(T inner, params (string Method, Func<object> Result)[] results) where T : class
    {
        var proxy = DispatchProxy.Create<T, SomeMethods>();
        var fake = (SomeMethods)(object)proxy;
        (fake.Inner, fake.Results) = (inner, results.ToDictionary(r => r.Method, r => r.Result));
        return proxy;
    }

    /// <summary>El puerto de verdad, salvo algunas consultas. Es público porque DispatchProxy hereda de él.</summary>
    public class SomeMethods : DispatchProxy
    {
        public object Inner { get; set; } = null!;
        public IReadOnlyDictionary<string, Func<object>> Results { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args) =>
            Results.TryGetValue(targetMethod!.Name, out var result) ? result() : targetMethod.Invoke(Inner, args);
    }
}
