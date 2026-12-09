using System.Text.RegularExpressions;

namespace ResidApp.UnitTests;

/// <summary>
/// Desde el script 0127 un centro puede tener más de un servicio (ADR 0020). Una lectura que tome «el» servicio del centro con una subconsulta de una fila, <c>TOP</c>, <c>MAX</c> o <c>MIN</c>
/// fallaría o elegiría uno al azar en un centro con dos. Esta prueba busca esas formas en las consultas de <c>src</c> y cuenta las lecturas de <c>servicios_centro</c> («de trinquete», como
/// <see cref="AtajosDeLecturaTests"/>): cada una nueva se revisa antes de subir la cifra. La lista entera se lee con <c>CenterServiceCodes.ListSql</c>.
/// </summary>
public class LecturaServicioUnicoTests
{
    // Cifra vigente (2026-12-05): la lista entera (CenterServiceCodes.ListSql), tres «¿ofrece Centro de Día?» con EXISTS y el servicio de una unidad con JOIN.
    // 2026-12-09: +1, la lista entera de servicios de la ficha de Plataforma (SqlCenterServices, B2); lee todas las filas, sirve con dos servicios.
    // 2026-12-09: -1, «Ubicación pendiente» del Panel ya no pregunta por los servicios del centro sino por el tipo de cada unidad (B3b, ADR 0020 punto 22).
    private const int Reads = 5;

    private static readonly Regex Read = new(@"dbo\.servicios_centro\b", RegexOptions.Compiled);

    private static readonly Regex SingleService = new(
        @"SELECT\s+(TOP\s*\(?\s*\d+\s*\)?\s+)?[\w.]*servicio_codigo\s+FROM\s+dbo\.servicios_centro\b|\b(MAX|MIN)\s*\(\s*[\w.]*servicio_codigo\s*\)",
        RegexOptions.Compiled | RegexOptions.IgnoreCase);

    private static List<string> Occurrences(Regex pattern)
    {
        var src = Path.Combine(CenterTimeTests.Raiz(), "src");
        var found = new List<string>();
        foreach (var file in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(src, file);
            if (relative.Split(Path.DirectorySeparatorChar).Any(part => part is "obj" or "bin"))
            {
                continue;
            }

            var text = File.ReadAllText(file);
            var lines = text.Split('\n');
            foreach (var match in pattern.Matches(text).Cast<Match>())
            {
                var number = text.AsSpan(0, match.Index).Count('\n') + 1;
                var line = lines[number - 1].Trim();
                if (line.StartsWith("//") || line.StartsWith('*'))
                {
                    continue;
                }

                found.Add($"{relative}:{number}: {(line.Length > 170 ? line[..170] + "…" : line)}");
            }
        }

        return found;
    }

    [Fact]
    public void Ninguna_consulta_toma_un_solo_servicio_del_centro_con_una_subconsulta_TOP_MAX_o_MIN()
    {
        var found = Occurrences(SingleService);
        Assert.True(found.Count == 0,
            "Estas consultas toman un solo servicio del centro, y un centro puede tener dos (script 0127): lee la lista entera con CenterServiceCodes.ListSql o pregunta por un servicio " +
            "concreto con EXISTS." + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void No_crecen_las_lecturas_de_la_lista_de_servicios_sin_revisarlas()
    {
        var found = Occurrences(Read);
        Assert.True(found.Count == Reads,
            $"Lecturas de dbo.servicios_centro: hay {found.Count} y la cifra vigente es {Reads}. Si has añadido una, comprueba que vale para un centro con dos servicios y sube la cifra; " +
            "si has quitado una, bájala. Las que hay ahora:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }
}
