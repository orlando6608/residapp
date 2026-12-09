namespace ResidApp.Domain.Platform;

/// <summary>
/// Los servicios del centro del ámbito activo durante la petición (ADR 0017, punto 7; ADR 0020): el único ayudante con el que las pantallas y los textos de cara a las personas se adaptan al servicio.
/// Como <c>CenterTime</c>, es de la petición (<see cref="AsyncLocal{T}"/>): quien conozca el centro lo fija con <see cref="Use(IReadOnlyList{CenterServiceType})"/> (el middleware, leyéndolo de la base
/// de datos, nunca de la cookie del ámbito). Sin fijar, o en el centro de Plataforma, no hay servicios y todo se comporta como una Residencia, que es lo de siempre. Desde el script 0127 un centro puede
/// tener varios servicios: entonces <see cref="Type"/> es nulo (las palabras siguen siendo las de una Residencia hasta el PR B) y <see cref="Offers"/> dice cuáles ofrece.
/// </summary>
public static class CurrentCenterService
{
    private static readonly AsyncLocal<IReadOnlyList<CenterServiceType>?> Current = new();

    /// <summary>El servicio del centro del ámbito activo si tiene uno solo; nulo si no se conoce (sin sesión, sin ámbito o centro de Plataforma) o si tiene varios.</summary>
    public static CenterServiceType? Type => Current.Value is [var only] ? only : null;

    /// <summary>Los servicios del centro del ámbito activo, siempre en el mismo orden (Residencia, Centro de Día); vacío si no se conocen.</summary>
    public static IReadOnlyList<CenterServiceType> Services => Current.Value?.Order().ToList() ?? [];

    /// <summary>Solo un Centro de Día (sin otro servicio) cambia las pantallas: sin tipo conocido, es el comportamiento de una Residencia.</summary>
    public static bool IsDayCenter => Type == CenterServiceType.CentroDeDia;

    /// <summary>Si el centro del ámbito activo ofrece ese servicio, solo o con otros. Sin servicios conocidos, ninguno.</summary>
    public static bool Offers(CenterServiceType type) => Current.Value?.Contains(type) == true;

    /// <summary>Fija un solo servicio (o ninguno) hasta que se libere lo devuelto.</summary>
    public static IDisposable Use(CenterServiceType? type) => Use(type is { } only ? [only] : null);

    /// <summary>Fija los servicios del centro hasta que se libere lo devuelto.</summary>
    public static IDisposable Use(IReadOnlyList<CenterServiceType>? services)
    {
        var previous = Current.Value;
        Current.Value = services;
        return new Restore(previous);
    }

    private sealed class Restore(IReadOnlyList<CenterServiceType>? previous) : IDisposable
    {
        public void Dispose() => Current.Value = previous;
    }
}
