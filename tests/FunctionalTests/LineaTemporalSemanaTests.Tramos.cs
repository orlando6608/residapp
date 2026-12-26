using System.Text.RegularExpressions;
using ResidApp.Application.Ports;
using ResidApp.Domain.Auxiliar;
using ResidApp.Domain.Enfermeria;
using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.FunctionalTests;

/// <summary>La línea temporal por tramos (TimelineChunk): un historial largo se reparte en semanas completas. Los de Dirección Clínica, que son una sola
/// consulta en la auditoría, están en ResidentsFlowTests; el salto de tramo desde los botones de semana es JavaScript.</summary>
public partial class LineaTemporalSemanaTests
{
    private static readonly DateOnly Today = new(2026, 12, 25);
    private static readonly DateOnly LastMonday = new(2026, 12, 14);

    /// <summary>Un registro distinguible: «Unidad 03-07» es el séptimo de la semana 3, contando desde la más reciente, que es la 0.</summary>
    private static TimelineEntry.LocationStarted Record(int week, int number) =>
        new(new DateTimeOffset(LastMonday.AddDays(-7 * week).ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero).AddMinutes(number), $"Unidad {week:00}-{number:00}");

    /// <summary>perWeek registros en cada una de las semanas, del más reciente al más antiguo.</summary>
    private static IReadOnlyList<TimelineEntry> History(IEnumerable<int> weeks, int perWeek, params TimelineEntry[] more) =>
        [.. weeks.SelectMany(w => Enumerable.Range(1, perWeek).Select(n => (TimelineEntry)Record(w, n))).Concat(more).OrderByDescending(e => e.At)];

    /// <summary>30 semanas de 10 registros: tres tramos de 10 semanas.</summary>
    internal static readonly IReadOnlyList<TimelineEntry> Long = History(Enumerable.Range(0, 30), 10);

    private static DateOnly Monday(int week) => LastMonday.AddDays(-7 * week);

    [Fact]
    public void LosTramos_SonSemanasCompletas_YRecorrerlosNoPierdeNiRepiteNada()
    {
        // Semanas desiguales y con huecos, para que el corte no caiga siempre en el mismo sitio.
        var entries = History([0, 1, 5, 6, 7, 20, 21], 45);
        var seen = new List<TimelineEntry>();
        TimelineChunk? previous = null;
        DateOnly? week = null;
        do
        {
            var chunk = TimelineChunk.From(entries, Today, week, whole: false);
            seen.AddRange(chunk.Entries);
            Assert.True(chunk.Entries.Count >= TimelineChunk.MinEntries || chunk.OlderWeek is null);
            // El botón de vuelta lleva al tramo del que se viene.
            Assert.Equal(previous?.Entries, chunk.NewerWeek is { } newer ? TimelineChunk.From(entries, Today, newer, whole: false).Entries : null);
            (previous, week) = (chunk, chunk.OlderWeek);
        }
        while (week is not null);

        Assert.Equal(entries, seen);
    }

    [Theory]
    [InlineData(9, 10, false)] // 90
    [InlineData(10, 10, false)] // 100 justos
    [InlineData(11, 10, true)] // 110: la semana 11 ya es otro tramo
    [InlineData(1, 250, false)] // una semana no se parte
    public void UnHistorialCorto_VaEnteroYSinBotones(int weeks, int perWeek, bool split)
    {
        var entries = History(Enumerable.Range(0, weeks), perWeek);

        Assert.Equal(split, TimelineChunk.From(entries, Today, null, whole: false).Partial);
        var whole = TimelineChunk.From(entries, Today, null, whole: true);
        Assert.Equal((false, split, entries.Count), (whole.Partial, whole.WholeRequested, whole.Entries.Count));
    }

    [Theory]
    [InlineData(null, 0)]
    [InlineData(-5, 0)] // posterior al último registro
    [InlineData(9, 0)]
    [InlineData(10, 10)]
    [InlineData(19, 10)]
    [InlineData(29, 20)]
    [InlineData(80, 20)] // anterior al primero
    public void UnaSemana_AbreElTramoQueLaContiene(int? week, int firstWeek) =>
        Assert.Equal(Monday(firstWeek), TimelineChunk.From(Long, Today, week is { } w ? Monday(w) : null, whole: false).Weeks[0].Monday);

    [Fact]
    public void UnRegistroNuevoEntreDosPulsaciones_NoDejaSemanasSinVer()
    {
        var first = TimelineChunk.From(Long, Today, null, whole: false);
        // Mientras se lee el primer tramo llega otra semana con registros: el reparto se corre una semana.
        var next = TimelineChunk.From(History(Enumerable.Range(-1, 31), 10), Today, first.OlderWeek, whole: false);

        Assert.True(next.Weeks[0].Monday.AddDays(7) >= first.Weeks[^1].Monday, "Queda una semana sin enseñar entre los dos tramos.");
        Assert.Contains(next.Weeks, w => w.Monday == first.OlderWeek);
    }

    [Theory]
    [InlineData("ENFERMERIA", "Enfermeria")]
    [InlineData("MEDICINA", "Medicina")]
    public async Task ElPrimerTramo_DiceQueSeVeUnaParte_YSoloTraeSusRegistros(string profile, string area)
    {
        var page = await PageAsync(profile, area, Long);
        var (list, week) = (Panel(page, "vista-lista"), Panel(page, "vista-semana"));

        Assert.Matches("<strong>Se ven 100 de 300 registros</strong>, del 12/10/2026 al 14/12/2026\\.", Flat(page));
        // También en papel: ni la frase ni lo que la envuelve se ocultan al imprimir; el botón, sí.
        Assert.Matches("<div class=\"(?![^\"]*d-print-none)[^\"]*\"> <p class=\"(?![^\"]*d-print-none)[^\"]*\"> <strong>Se ven 100", Flat(page));
        Assert.Matches("d-print-none\"[^>]*>Ver todo en una página</a>", page);
        Assert.Equal([$"/{area}/LineaTemporal?residenteId=R&todo=true"], Links(page, "Ver todo en una página"));
        Assert.Equal([$"/{area}/LineaTemporal?residenteId=R&semana=2026-10-05"], Links(list, "Ver registros anteriores"));
        Assert.Empty(Links(page, "Ver registros más recientes"));
        // En «Semana», el botón de la última semana del tramo abre el siguiente en esa pestaña; mientras quedan semanas en la página está oculto.
        Assert.Equal([$"/{area}/LineaTemporal?residenteId=R&semana=2026-10-05#semana-2026-10-05"], Links(week, "‹ Semana anterior"));
        Assert.Matches("data-tramo=\"1\"[^>]*hidden=\"hidden\"", week);
        Assert.Empty(Links(week, "Semana siguiente ›"));
        // Lo que no se enseña no llega al navegador.
        Assert.Equal(100, Regex.Matches(week, "<details class=\"semana-nota\">").Count);
        Assert.Contains("Unidad 09-01", page);
        Assert.DoesNotContain("Unidad 10-", page);
    }

    [Fact]
    public async Task UnTramoDeEnMedio_LlevaALosDosLados_YElUltimoNoOfreceMas()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", Long, query: "&semana=2026-10-05");
        var (list, week) = (Panel(page, "vista-lista"), Panel(page, "vista-semana"));

        Assert.Contains("<strong>Se ven 100 de 300 registros</strong>, del 03/08/2026 al 05/10/2026.", Flat(page));
        Assert.Equal(["/Enfermeria/LineaTemporal?residenteId=R&semana=2026-10-12"], Links(list, "Ver registros más recientes"));
        Assert.Equal(["/Enfermeria/LineaTemporal?residenteId=R&semana=2026-07-27"], Links(list, "Ver registros anteriores"));
        Assert.Equal(["/Enfermeria/LineaTemporal?residenteId=R&semana=2026-10-12#semana-2026-10-12"], Links(week, "Semana siguiente ›"));
        // En la primera semana del tramo, «Semana siguiente» es ya el enlace: el botón que no lleva a ningún sitio no se ve.
        Assert.Matches("data-pasar=\"-1\" disabled(=\"[^\"]*\")? hidden=\"hidden\"", week);
        Assert.DoesNotMatch("data-tramo=\"-1\"[^>]*hidden", week);
        Assert.DoesNotContain("Aquí no hay registros posteriores", week);

        var last = await PageAsync("ENFERMERIA", "Enfermeria", Long, query: "&semana=2026-07-27");
        Assert.Empty(Links(last, "Ver registros anteriores"));
        Assert.Empty(Links(last, "‹ Semana anterior"));
        Assert.Single(Links(last, "Ver registros más recientes"));
    }

    [Fact]
    public async Task VerTodo_TraeElHistorialEntero_YDejaVolverALosTramos()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", Long, query: "&todo=true");

        Assert.Contains("<strong>Se ven los 300 registros</strong>, del 25/05/2026 al 14/12/2026.", Flat(page));
        Assert.Equal(["/Enfermeria/LineaTemporal?residenteId=R"], Links(page, "Ver por tramos"));
        Assert.All(Long.OfType<TimelineEntry.LocationStarted>(), e => Assert.Contains(e.UnitName!, page));
        Assert.DoesNotMatch("data-tramo=\"-?1\"", page);
    }

    [Fact]
    public async Task ConUnHistorialCorto_NoSaleNadaDeTramos()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria");

        Assert.DoesNotContain("Se ven", page);
        Assert.DoesNotContain("Ver registros", page);
        Assert.DoesNotContain("Ver todo en una página", page);
        Assert.DoesNotContain("data-tramo", page);
    }

    /// <summary>Un evento puede quedar entre dos tramos: la valoración antigua dice que se corrigió después aunque la corrección no esté en la página, y la corrección dice de qué evento es.</summary>
    [Fact]
    public async Task LoQueUnRegistroDiceDeSuEvento_NoDependeDelTramo()
    {
        var entries = History(Enumerable.Range(0, 30), 10,
            Registered("2026-10-06T07:00", Fall, DailyChangeClassification.Ordinario, DailyChangeAreaCode.IncidenciasCaidas),
            new TimelineEntry.NursingAssessmentSaved(At("2026-10-06T08:00"), Fall, Nursing("Dolor en una pierna.")),
            new TimelineEntry.NursingAssessmentCorrected(At("2026-10-13T08:00"), Fall, Nursing("Dolor en la pierna derecha."), "Faltaba qué pierna."));

        var newer = Panel(await PageAsync("ENFERMERIA", "Enfermeria", entries), "vista-semana");
        Assert.Contains("Dolor en la pierna derecha.", newer);
        Assert.DoesNotContain("Dolor en una pierna.", newer);
        Assert.Contains("Evento:</span> Incidencias / caídas (06/10/2026)", newer);

        var older = Panel(await PageAsync("ENFERMERIA", "Enfermeria", entries, query: "&semana=2026-10-05"), "vista-semana");
        Assert.Contains("Dolor en una pierna.", older);
        Assert.DoesNotContain("Dolor en la pierna derecha.", older);
        Assert.Contains(">Corregida después</span>", older);
    }

    /// <summary>Ya se han pedido los episodios de la unidad anterior, pero los suyos están en otro tramo: no se dan por no pedidos ni se vuelven a ofrecer.</summary>
    [Fact]
    public async Task LosEpisodiosDeLaUnidadAnterior_YaPedidos_NoSeVuelvenAPedirPorEstarEnOtroTramo()
    {
        var entries = History(Enumerable.Range(0, 30), 10,
            new TimelineEntry.EventClosed(At("2026-06-02T08:00"), Sleep, SystemProfile.Enfermeria, FamilyCommunicationDecision.NoComunicar) { FromPreviousUnit = true });

        var page = await PageAsync("ENFERMERIA", "Enfermeria", entries, previousUnit: () => 1);

        Assert.DoesNotContain(">De una unidad anterior</span>", page);
        Assert.DoesNotContain("Aquí faltan", page);
        Assert.DoesNotContain("Pedir los episodios", page);
        // Tampoco se dice que se están viendo.
        Assert.DoesNotContain("Estás viendo también", page);
        Assert.Contains("La línea temporal incluye también el episodio cerrado de la unidad anterior", Flat(page));
        Assert.Contains("Pueden estar entre los registros que ahora no se ven.", page);

        var whole = await PageAsync("ENFERMERIA", "Enfermeria", entries, previousUnit: () => 1, query: "&todo=true");
        Assert.Contains("Estás viendo también el episodio cerrado de la unidad anterior", Flat(whole));
        Assert.DoesNotContain("Pueden estar entre los registros", whole);
        Assert.Contains(">De una unidad anterior</span>", whole);
    }

    /// <summary>La petición del historial de la unidad anterior vale una hora: si caduca entre dos tramos, el siguiente sale sin esos episodios y lo dice.</summary>
    [Fact]
    public async Task SiLaPeticionDeLaUnidadAnterior_CaducaEntreDosTramos_ElSiguienteDiceQueFaltan()
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", Long, previousUnit: () => 1, query: "&semana=2026-10-05");

        Assert.Contains("Se ven 100 de 300 registros", page);
        Assert.Contains("Aquí faltan los episodios cerrados de la unidad anterior: no se ven si no los pides.", page);
        Assert.Contains("Pedir los episodios de la unidad anterior", page);
    }

    [Theory]
    [InlineData("&semana=abc", 100, "14/12/2026")]
    [InlineData("&todo=si", 100, "14/12/2026")]
    [InlineData("&semana=2026-10-07", 100, "05/10/2026")] // un miércoles
    public async Task UnaDireccionMalEscritaOAMitadDeSemana_AbreUnTramo_YDiceCual(string query, int count, string last)
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", Long, query: query);

        Assert.Matches($"<strong>Se ven {count} de 300 registros</strong>, del [0-9/]+ al {last}\\.", Flat(page));
    }

    [Theory]
    [InlineData("&semana=2026-10-05")]
    [InlineData("&todo=true")]
    public async Task SiUnTramoNoSePuedeLeer_LoDice_YNoLoDaPorVacio(string query)
    {
        var page = await PageAsync("ENFERMERIA", "Enfermeria", fails: true, query: query);

        Assert.Contains("No se ha podido cargar la línea temporal. Vuelve a intentarlo.", page);
        Assert.DoesNotContain("todavía no tiene registros", page);
        Assert.DoesNotContain("Se ven", page);
    }

    private static string Flat(string html) => Regex.Replace(html, "\\s+", " ");

    /// <summary>Los destinos de los enlaces con ese texto, con R en lugar del residente, que es aleatorio.</summary>
    private static string[] Links(string html, string text) =>
        [.. Regex.Matches(html, $"<a [^>]*href=\"([^\"]+)\"[^>]*>{Regex.Escape(text)}</a>").Select(m => Regex.Replace(m.Groups[1].Value, "residenteId=[0-9a-f-]{36}", "residenteId=R"))];
}
