using ResidApp.Shared;
using ResidApp.Web.Models;

namespace ResidApp.Web.Pregunta;

/// <summary>
/// El buscador de la ayuda de uso por escrito (ADR 0024): por palabras y sin IA, solo entre las fichas del perfil de quien pregunta y las comunes. Puntúa como
/// <see cref="BuscadorGuia"/>, el de «Pregunta a ResidApp» en Documentos de CJ, con tres cambios que salen de probarlo con dudas dichas como habla el personal:
/// - lo rara que es una palabra se cuenta en la Guía entera, aunque solo se elija entre las fichas del perfil: con 25 fichas, «contraseña» parecería una palabra corriente;
/// - una palabra de la calle vale por cualquiera de las que usa la Guía, y cuenta como una sola;
/// - no cuentan las muletillas, y coincidir en «apuntar» o en «hoy» no basta para dar una ficha por buena.
/// Cuánto acierta lo vigila AyudaDeUsoTests con las dudas de tests/FunctionalTests/Ayuda/dudas.json.
/// </summary>
public sealed class BuscadorAyuda
{
    /// <summary>Los perfiles que tienen la ayuda. Otro perfil es un cambio del ADR 0024.</summary>
    public static readonly IReadOnlyList<SystemProfile> Perfiles = [SystemProfile.Auxiliar, SystemProfile.Enfermeria];

    private static readonly HashSet<string> Muletillas = Lista("oye mira venga vale hola gracias favor perdona bueno senora senor senores senoras decir dime ido sido acabo acaba acabado haber");

    /// <summary>Lo que dice el personal y cómo lo dice la Guía. Es vocabulario general, no frases: añadir aquí una palabra por cada fallo dejaría la medida sin valor.</summary>
    private static readonly Dictionary<string, string[]> DeLaCalle = Equivalencias(
        ("apunto apuntar apuntarlo apuntarla apuntado anoto anotar anotarlo pongo poner ponerlo ponerla puesto meto meter meterlo escribo escribir escribirlo registrar registrarlo", "registro anoto"),
        ("equivocado equivocada equivoque confundido confundida arreglar arreglarlo arreglo corregir corregirlo rectificar modificar", "corrijo error"),
        ("borrar borrarlo borro quitar quitarlo quito eliminar eliminarlo deshacer deshacerlo anular", "deshago quito borro corrijo"),
        ("mandar mando mandarlo enviar envio enviarlo pasar paso pasarlo pasarselo avisar aviso", "transfiero escalo derivo"),
        ("siguiente entra relevo", "entrante"),
        ("clave", "contrasena"),
        ("telefono", "movil"),
        ("oscura oscuro negro negra", "oscuro"),
        ("ingresa ingresar ingreso nuevo nueva", "nuevo alta"),
        ("dentista especialista analisis", "cita externa"),
        ("cierra cerrar cerrarlo cierro", "cierro"));

    /// <summary>Apuntar algo, y hoy o mañana, valen para muchas tareas: suman puntos, pero no bastan para dar una ficha por buena.</summary>
    private static readonly HashSet<string> NoDistinguen = [.. Palabras.Raices("registro anoto hoy mañana")];

    private readonly Dictionary<SystemProfile, List<BuscadorGuia.Entrada>> _fichas;
    private readonly Dictionary<string, double> _rareza = [];
    private readonly HashSet<string> _comunes = [];

    public BuscadorAyuda(GuiaCatalogo guia)
    {
        var comunes = guia.Comun is { } comun ? comun.Fichas.Select(f => BuscadorGuia.Preparar(GuiaComun.Slug, GuiaComun.Titulo, comun.RevisadoPara, f)).ToList() : [];
        var porPerfil = guia.Perfiles.ToDictionary(p => p.Profile, p => p.Fichas.Select(f => BuscadorGuia.Preparar(p.Slug, p.Titulo, p.RevisadoPara, f)).ToList());
        _fichas = Perfiles.ToDictionary(p => p, p => comunes.Concat(porPerfil[p]).ToList());

        var todas = comunes.Concat(porPerfil.Values.SelectMany(f => f)).ToList();
        foreach (var grupo in todas.SelectMany(e => e.Pregunta.Union(e.Palabras).Union(e.Cuerpo)).GroupBy(raiz => raiz))
        {
            _rareza[grupo.Key] = Math.Log(1 + ((double)todas.Count / grupo.Count()));
            if (grupo.Count() * 4 > todas.Count)
            {
                _comunes.Add(grupo.Key);
            }
        }
    }

    /// <summary>La ficha con ese código, si es de ese perfil o común.</summary>
    public BuscadorGuia.Entrada? Ficha(SystemProfile perfil, string codigo) => _fichas[perfil].FirstOrDefault(e => e.Ficha.Codigo == codigo);

    public BuscadorGuia.Resultado Buscar(SystemProfile perfil, string pregunta)
    {
        // Cada palabra, con todas las raíces por las que vale.
        var palabras = Palabras.Normalizadas(pregunta).Where(p => !Muletillas.Contains(p)).Distinct()
            .Select(p => Palabras.DePregunta(p).Concat(DeLaCalle.GetValueOrDefault(p, []).Select(Palabras.Raiz)).ToHashSet())
            .Where(raices => raices.Count > 0).ToList();
        var mejores = _fichas[perfil]
            .Select((entrada, orden) => (Entrada: entrada, Orden: orden, Puntos: palabras.Sum(p => p.Max(raiz => BuscadorGuia.Peso(entrada, raiz) * _rareza.GetValueOrDefault(raiz)))))
            .Where(x => x.Puntos > 0)
            .OrderByDescending(x => x.Puntos)
            .ThenBy(x => x.Orden)
            .Take(BuscadorGuia.Maximo)
            .Select(x => x.Entrada)
            .ToList();
        // «¿Cómo registro un cambio?»: son palabras corrientes en la Guía, pero están todas en el título.
        var esElTitulo = mejores.Count > 0 && palabras.Count > 1 && palabras.All(p => p.Any(mejores[0].Pregunta.Contains));
        var encaja = esElTitulo || (mejores.Count > 0
            && palabras.Count(p => p.Any(mejores[0].Tiene)) * 2 >= palabras.Count
            && palabras.Any(p => p.Any(raiz => !_comunes.Contains(raiz) && !NoDistinguen.Contains(raiz) && (mejores[0].Pregunta.Contains(raiz) || mejores[0].Palabras.Contains(raiz)))));
        return new BuscadorGuia.Resultado(encaja, mejores);
    }

    private static Dictionary<string, string[]> Equivalencias(params (string Calle, string Guia)[] grupos) =>
        grupos.SelectMany(g => g.Calle.Split(' ').Select(palabra => (palabra, Guia: g.Guia.Split(' ')))).ToDictionary(x => x.palabra, x => x.Guia);

    private static HashSet<string> Lista(string palabras) => [.. palabras.Split(' ')];
}
