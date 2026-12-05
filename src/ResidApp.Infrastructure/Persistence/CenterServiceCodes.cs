using ResidApp.Domain.Platform;
using ResidApp.Shared;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Cómo se leen los servicios de un centro (ADR 0020, script 0127; lectura del DPO, 6.10): desde el 0127 un centro puede tener varios, así que cada consulta lee el conjunto entero, ordenado por
/// código, y nunca uno elegido con <c>MAX</c>, <c>MIN</c> o <c>TOP</c>. Lo que solo vale para un centro de un servicio usa <see cref="Single"/>, que con varios da nulo.
/// </summary>
internal static class CenterServiceCodes
{
    /// <summary>Subconsulta con los códigos del centro de alias <c>center</c>, separados por comas y ordenados. Nula si el centro no tiene ninguno.</summary>
    public const string ListSql =
        "(SELECT STRING_AGG(service.servicio_codigo, N',') WITHIN GROUP (ORDER BY service.servicio_codigo) FROM dbo.servicios_centro service WHERE service.centro_id = center.id)";

    public static IReadOnlyList<CenterServiceType> Parse(string? codes) =>
        string.IsNullOrEmpty(codes) ? [] : codes.Split(',').Select(code => EnumCode.ParseCode<CenterServiceType>(code.Trim())).ToList();

    /// <summary>El servicio si el centro tiene uno solo; nulo si tiene varios o ninguno.</summary>
    public static CenterServiceType? Single(string? codes) => Parse(codes) is [var only] ? only : null;
}
