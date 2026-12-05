using Dapper;
using ResidApp.IntegrationTests.TestSupport;

namespace ResidApp.IntegrationTests;

/// <summary>
/// El tipo de una unidad solo se corrige si nunca ha tenido personas (ADR 0020, punto 6; script 0127, <c>corregir_tipo_unidad</c>). El procedimiento busca su rastro en una lista de tablas escrita a
/// mano: esta prueba recorre todas las columnas con clave ajena a <c>unidades</c> y falla si aparece una sin clasificar, o si una de las que son rastro de una persona no está en el procedimiento.
/// Al añadir una tabla nueva que nombre una unidad, clasifícala aquí y, si guarda algo de una persona, añádela a <c>corregir_tipo_unidad</c> en un script nuevo.
/// </summary>
public class UnidadRastrosTests
{
    /// <summary>Columnas cuya fila dice que una persona estuvo en la unidad: el procedimiento las mira todas.</summary>
    private static readonly string[] PersonTraces =
    [
        "dbo.bajas_residente.unidad_id",
        "dbo.basales_borrador.creado_en_unidad_id",
        "dbo.basales_version.creado_en_unidad_id",
        "dbo.cierres_cotidianos_residente.unidad_id",
        "dbo.eventos_asistenciales.unidad_id",
        "dbo.eventos_clinicos.unidad_id",
        "dbo.intervalos_ubicacion_residente.unidad_id",
        "dbo.suspensiones_residente.unidad_id",
        "dbo.traslados_residente.unidad_destino_id",
        "dbo.traslados_residente.unidad_origen_id",
    ];

    /// <summary>Columnas que no son rastro de una persona: organización del centro, configuración, la constancia del propio tipo y la auditoría (la de una persona en la unidad va siempre con su
    /// intervalo de ubicación, que ya se mira). Las habitaciones activas se comprueban aparte, con su propio código.</summary>
    private static readonly string[] NotTraces =
    [
        "dbo.ambitos_perfil_unidad.unidad_id",
        "dbo.cargos_unidades.unidad_id",
        "dbo.equipos.unidad_id",
        "dbo.eventos_auditoria.unidad_id",
        "dbo.habitaciones.unidad_id",
        "dbo.tipos_servicio_unidad.unidad_id",
        "dbo.vinculaciones_cuenta_unidades.unidad_id",
    ];

    [Fact]
    public async Task Cada_columna_que_nombra_una_unidad_esta_clasificada_y_las_de_una_persona_las_mira_la_correccion_del_tipo()
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        var columns = (await connection.QueryAsync<string>("""
            SELECT CONCAT(OBJECT_SCHEMA_NAME(fk.parent_object_id), '.', OBJECT_NAME(fk.parent_object_id), '.', c.name)
              FROM sys.foreign_key_columns fkc
              JOIN sys.foreign_keys fk ON fk.object_id = fkc.constraint_object_id
              JOIN sys.columns c ON c.object_id = fkc.parent_object_id AND c.column_id = fkc.parent_column_id
              JOIN sys.columns referenced ON referenced.object_id = fkc.referenced_object_id AND referenced.column_id = fkc.referenced_column_id
             WHERE fkc.referenced_object_id = OBJECT_ID(N'dbo.unidades') AND referenced.name = N'id'
            """)).Order(StringComparer.Ordinal).ToList();

        Assert.Equal(PersonTraces.Concat(NotTraces).Order(StringComparer.Ordinal), columns);

        var procedure = await connection.ExecuteScalarAsync<string>("SELECT OBJECT_DEFINITION(OBJECT_ID(N'dbo.corregir_tipo_unidad'))");
        Assert.NotNull(procedure);
        foreach (var trace in PersonTraces)
        {
            var table = trace[..trace.LastIndexOf('.')];
            var column = trace[(trace.LastIndexOf('.') + 1)..];
            Assert.True(procedure.Contains($"FROM {table} ", StringComparison.Ordinal) && procedure.Contains($"{column} = @unidad_id", StringComparison.Ordinal),
                $"corregir_tipo_unidad no mira {trace}");
        }
    }
}
