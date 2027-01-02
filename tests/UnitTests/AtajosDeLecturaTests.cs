using System.Text.RegularExpressions;

namespace ResidApp.UnitTests;

/// <summary>
/// Prueba «de trinquete» de los atajos que pueden esconder un fallo de lectura (regla «Fallos de lectura» de <c>CLAUDE.md</c>). Cuenta, en el código de <c>src</c>, dos formas:
/// <c>resultado.Value ?? []</c> (una lista que no se pudo leer sale como lista vacía) y <c>resultado.Ok ? resultado.Value : null</c> (un dato que no se pudo leer sale como «no hay»).
/// No detecta el fallo: obliga a mirar cada atajo nuevo. Solo cuenta estas dos formas (no, por ejemplo, <c>: 0</c> ni un <c>catch</c> que devuelve vacío), así que no sustituye
/// a la prueba funcional con la lectura fallando que lleva cada lectura nueva que se muestre.
/// </summary>
public class AtajosDeLecturaTests
{
    // Cifras vigentes (2026-12-02): cada atajo está revisado, la vista distingue el vacío o el null de «no hay» y la lectura fallando tiene su prueba. Se suben a propósito, al
    // revisar el atajo nuevo; se bajan al quitar uno (así el tope no se queda holgado y un atajo nuevo no entra a cambio de uno viejo).
    private const int EmptyListShortcuts = 19;
    // 2026-12-09: +3 (servicios, unidades y corrección de tipo de la ficha de Plataforma, ADR 0020 B2); la vista los distingue de «no hay» y cada uno tiene su prueba funcional con la lectura fallando.
    // 2026-12-09 (B3a): +1 (el horario de comunicados por servicio al volver a mostrar la pantalla tras un error al guardar); la vista lo distingue de «no hay» (data-horario-no-disponible) y la lectura fallando tiene su prueba funcional.
    // 2026-12-10: +2 (el aviso del traslado hacia Centro de Día, en Administración y en Enfermería); la vista lo distingue («No se ha podido comprobar…») y la lectura fallando tiene su prueba funcional.
    // 2026-12-12: +4 (regreso a casa, ADR 0021): la lista de la asistencia y el aviso del traslado hacia la Residencia en Administración y en Enfermería, que dicen que no se ha podido cargar o comprobar y tienen
    // su prueba funcional con la lectura fallando; y las unidades de día al inactivar una unidad, que sin leerse pide confirmar igual.
    // 2026-12-18: +3 (el permiso del basal que toca, en la ficha de Enfermería y en la pantalla del borrador, y el borrador empezado por otra persona); las vistas dicen
    // «No se ha podido comprobar…», no ofrecen crear el borrador y cada lectura fallando tiene su prueba funcional.
    // 2026-12-20: +6 (cierre por baja, script 0139): las bajas que esperan en el Inicio, la baja que espera y el aviso al volver a enseñar el cierre, en Enfermería y en
    // Medicina; las vistas dicen «No se ha podido cargar…» o «No se ha podido comprobar…», la baja que espera sin leer no ofrece cerrar y cada lectura fallando tiene su prueba
    // funcional (CierrePorBajaPagesTests).
    // 2026-12-22: +3 (cierre al suspender, script 0142): los episodios que cerraría la suspensión, en «Suspender», y los cierres al suspender del Inicio de
    // Enfermería y de Medicina; las vistas dicen «No se ha podido comprobar…», «Suspender» sin leer no ofrece suspender y cada lectura fallando tiene su prueba
    // funcional (CierreAlSuspenderPagesTests).
    // 2026-12-26: +1 (pregunta anual del basal, script 0145): los basales por confirmar del Inicio de Enfermería; la vista dice «No se ha podido comprobar…» y la
    // lectura fallando tiene su prueba funcional (PreguntaAnualBasalPagesTests), también en la pantalla del basal, que entonces no ofrece contestar.
    // 2027-01-02: +2 (vuelta de Urgencias, script 0147): los avisos de la vuelta en el Inicio de Enfermería y de Medicina; la vista dice «No se ha podido comprobar…» y la
    // lectura fallando tiene su prueba funcional (VueltaUrgenciasPagesTests).
    private const int NullShortcuts = 104;

    private static readonly Regex EmptyList = new(@"\.Value\s*\?\?\s*(\[\]|new\b|Array\.Empty|Enumerable\.Empty)", RegexOptions.Compiled);
    private static readonly Regex NullOnFailure = new(@"\bOk\s*\?\s*[\w.!?]+\.Value[\w.!]*\s*:\s*null\b", RegexOptions.Compiled);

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

    private static void Check(string shortcut, Regex pattern, int expected)
    {
        var found = Occurrences(pattern);
        Assert.True(
            found.Count == expected,
            $"Atajos «{shortcut}»: hay {found.Count} y la cifra vigente es {expected}. Si has añadido uno: comprueba que la vista distingue ese resultado de «no hay» (una marca como " +
            "Unread o Failed en el modelo, con su «No se ha podido cargar… Vuelve a intentarlo.») y que la lectura fallando tiene su prueba funcional; después sube la cifra. " +
            "Si has quitado uno, baja la cifra. Los que hay ahora:" + Environment.NewLine + string.Join(Environment.NewLine, found));
    }

    [Fact]
    public void No_crecen_los_atajos_de_lista_vacia_con_Value_que_pueden_esconder_un_fallo_de_lectura() =>
        Check("resultado.Value ?? []", EmptyList, EmptyListShortcuts);

    [Fact]
    public void No_crecen_los_atajos_de_Ok_Value_o_null_que_pueden_esconder_un_fallo_de_lectura() =>
        Check("resultado.Ok ? resultado.Value : null", NullOnFailure, NullShortcuts);
}
