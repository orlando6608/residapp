namespace ResidApp.Web.Models;

/// <summary>
/// Una lista larga se pinta de <see cref="PorPagina"/> en <see cref="PorPagina"/>: entera pesaba cientos de kB con el volumen de un centro grande.
/// La lectura sigue siendo la completa; aquí solo se elige qué parte se pinta. Una página pedida que no existe o no es un número lleva a la
/// primera o a la última.
/// </summary>
public sealed record Paginacion(int Pagina, int Paginas, int Total)
{
    public const int PorPagina = 50;

    public int Primero => (Pagina - 1) * PorPagina + 1;

    public int Ultimo => Math.Min(Pagina * PorPagina, Total);

    public static (IReadOnlyList<T> Visibles, Paginacion Datos) De<T>(IReadOnlyList<T> todos, string? pedida)
    {
        var paginas = Math.Max(1, (todos.Count + PorPagina - 1) / PorPagina);
        var pagina = Math.Clamp(int.TryParse(pedida, out var numero) ? numero : 1, 1, paginas);
        var datos = new Paginacion(pagina, paginas, todos.Count);
        return (todos.Skip(datos.Primero - 1).Take(PorPagina).ToList(), datos);
    }
}
