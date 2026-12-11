using System.Text.Json;

namespace ResidApp.Infrastructure.Persistence;

/// <summary>
/// Una lista de identificadores que crece con los datos (historiales, comunicados, citas) va en un solo parámetro, como JSON, y la consulta la
/// abre con <c>IN (SELECT CAST(value AS UNIQUEIDENTIFIER) FROM OPENJSON(@Lista))</c>. Con <c>IN @Lista</c> Dapper pone un parámetro por elemento:
/// SQL Server admite 2.100 como mucho y, ya antes de llegar, tarda segundos en preparar la consulta (medido: 3,3 s con 2.000 frente a 0,1 s así).
/// Las listas acotadas (unidades, equipos, familiares de un residente) pueden seguir con <c>IN @Lista</c>.
/// </summary>
internal static class SqlIdList
{
    internal static string Json(IEnumerable<Guid> ids) => JsonSerializer.Serialize(ids);
}
