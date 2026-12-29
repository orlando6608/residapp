using ResidApp.Web.Models;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// El buscador de «Pregunta a ResidApp» (ADR 0022, apartado 1): por palabras y sin IA, sobre las fichas de la Guía por perfil («Para todos» incluido). Cada palabra de la
/// pregunta (su raíz, ver <see cref="Palabras"/>) suma si está en la ficha: tres veces si está en la pregunta de la ficha, dos si está en sus palabras clave, una si está en
/// el resto, y más cuanto menos fichas la tienen. La mejor ficha «encaja» si comparte con la pregunta al menos la mitad de sus palabras y, entre ellas, una poco común (que
/// no esté en más de una de cada cuatro fichas) en su pregunta o sus palabras clave. Si no encaja, la página dice que no lo encuentra y enseña las más cercanas.
/// </summary>
public sealed class BuscadorGuia
{
    public const int Maximo = 3;

    private const double PesoPregunta = 3;
    private const double PesoPalabras = 2;
    private const double PesoCuerpo = 1;

    /// <summary>Una ficha con su guía y las raíces de su pregunta, de sus palabras clave y del resto.</summary>
    public sealed record Entrada(string Slug, string Guia, string? RevisadaPara, GuiaFicha Ficha, HashSet<string> Pregunta, HashSet<string> Palabras, HashSet<string> Cuerpo)
    {
        public bool Tiene(string raiz) => Pregunta.Contains(raiz) || Palabras.Contains(raiz) || Cuerpo.Contains(raiz);
    }

    /// <summary>Las fichas más cercanas, de más a menos (como mucho <see cref="Maximo"/>), y si la primera encaja de verdad.</summary>
    public sealed record Resultado(bool Encaja, IReadOnlyList<Entrada> Fichas);

    private readonly List<Entrada> _fichas = [];
    private readonly Dictionary<string, double> _rareza = [];
    private readonly HashSet<string> _comunes = [];

    public BuscadorGuia(GuiaCatalogo catalogo)
    {
        if (catalogo.Comun is { } comun)
        {
            foreach (var ficha in comun.Fichas)
            {
                _fichas.Add(Preparar(GuiaComun.Slug, GuiaComun.Titulo, comun.RevisadoPara, ficha));
            }
        }

        foreach (var perfil in catalogo.Perfiles)
        {
            foreach (var ficha in perfil.Fichas)
            {
                _fichas.Add(Preparar(perfil.Slug, perfil.Titulo, perfil.RevisadoPara, ficha));
            }
        }

        var fichasCon = new Dictionary<string, int>();
        foreach (var entrada in _fichas)
        {
            foreach (var raiz in entrada.Pregunta.Union(entrada.Palabras).Union(entrada.Cuerpo))
            {
                fichasCon[raiz] = fichasCon.GetValueOrDefault(raiz) + 1;
            }
        }

        foreach (var (raiz, cuantas) in fichasCon)
        {
            _rareza[raiz] = Math.Log(1 + (double)_fichas.Count / cuantas);
            if (cuantas * 4 > _fichas.Count)
            {
                _comunes.Add(raiz);
            }
        }
    }

    /// <summary>La ficha con ese código, o null si la Guía no la tiene.</summary>
    public Entrada? Ficha(string codigo) => _fichas.FirstOrDefault(e => e.Ficha.Codigo == codigo);

    public Resultado Buscar(string pregunta)
    {
        var raices = Palabras.DePregunta(pregunta).ToHashSet();
        var mejores = _fichas
            .Select((entrada, orden) => (Entrada: entrada, Orden: orden, Puntos: raices.Sum(r => Puntos(entrada, r))))
            .Where(x => x.Puntos > 0)
            .OrderByDescending(x => x.Puntos)
            .ThenBy(x => x.Orden)
            .Take(Maximo)
            .Select(x => x.Entrada)
            .ToList();
        var encaja = mejores.Count > 0
            && raices.Count(mejores[0].Tiene) * 2 >= raices.Count
            && raices.Any(r => !_comunes.Contains(r) && (mejores[0].Pregunta.Contains(r) || mejores[0].Palabras.Contains(r)));
        return new Resultado(encaja, mejores);
    }

    private double Puntos(Entrada entrada, string raiz) =>
        _rareza.GetValueOrDefault(raiz) * Peso(entrada, raiz);

    /// <summary>Cuánto pesa una palabra según dónde la tenga la ficha. Lo usa también <see cref="BuscadorAyuda"/>.</summary>
    internal static double Peso(Entrada entrada, string raiz) =>
        entrada.Pregunta.Contains(raiz) ? PesoPregunta : entrada.Palabras.Contains(raiz) ? PesoPalabras : entrada.Cuerpo.Contains(raiz) ? PesoCuerpo : 0;

    /// <summary>Una ficha lista para buscar en ella. La usa también <see cref="BuscadorAyuda"/>.</summary>
    internal static Entrada Preparar(string slug, string guia, string? revisadaPara, GuiaFicha ficha)
    {
        var pregunta = Palabras.Raices(ficha.Pregunta).ToHashSet();
        var palabras = ficha.Palabras.SelectMany(Palabras.Raices).ToHashSet();
        var cuerpo = ficha.Antes
            .Concat(ficha.Pasos.Select(p => p.Texto))
            .Concat(ficha.Despues.SelectMany(d => new[] { d.Para, d.Texto }))
            .Concat(ficha.Dudas.SelectMany(d => new[] { d.P, d.R }))
            .SelectMany(Palabras.Raices)
            .ToHashSet();
        return new Entrada(slug, guia, revisadaPara, ficha, pregunta, palabras, cuerpo);
    }
}
