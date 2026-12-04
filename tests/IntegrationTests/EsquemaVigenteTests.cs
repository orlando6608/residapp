using System.Text;
using Dapper;
using ResidApp.IntegrationTests.TestSupport;

namespace ResidApp.IntegrationTests;

/// <summary>database/esquema-vigente/ es una copia de lectura de cómo queda la base tras aplicar database/scripts/: un fichero por tabla (columnas, claves, CHECK,
/// índices, seguridad por filas y sus disparadores enteros) y uno por procedimiento, función, vista y política. Sirve para ver la versión vigente de un objeto sin
/// buscar el último de los scripts que lo redefinió; la fuente de verdad siguen siendo los scripts. Esta prueba falla si la copia no coincide con la base de las
/// pruebas (en el CI, recién creada con todos los scripts). Para regenerarla, sobre una base con exactamente los scripts de la rama (tools/recrear-bd-pruebas.ps1):
/// $env:RESIDAPP_ACTUALIZAR_ESQUEMA = '1'; dotnet test tests/IntegrationTests --filter EsquemaVigenteTests.
/// Para que salga igual en cualquier máquina: el orden lo fija C# (la intercalación de la base cambia el de ORDER BY), la intercalación de una columna solo se
/// escribe si no es la de la base (la local y la del CI son distintas), los nombres que pone SQL Server por su cuenta se omiten y no se escribe si un disparador
/// está activo (una prueba funcional desactiva uno unos segundos mientras corren las demás).</summary>
public sealed class EsquemaVigenteTests
{
    private const string Cabecera =
        "-- Copia de lectura generada por tests/IntegrationTests/EsquemaVigenteTests.cs: no se edita a mano. La fuente de verdad son los scripts de database/scripts/.\n";

    private sealed record Fila(string Clave, string Orden, string Texto);

    private const string Consulta = """
        -- 1. Columnas, en su orden.
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name AS Clave, RIGHT(N'0000' + CAST(c.column_id AS nvarchar(10)), 5) AS Orden,
               CONCAT(c.name, N' ',
                   CASE WHEN cc.definition IS NOT NULL THEN CONCAT(N'AS ', cc.definition, IIF(cc.is_persisted = 1, N' PERSISTED', N''))
                   ELSE CONCAT(UPPER(TYPE_NAME(c.user_type_id)),
                       CASE WHEN TYPE_NAME(c.user_type_id) IN (N'nvarchar', N'nchar') THEN CONCAT(N'(', IIF(c.max_length = -1, N'MAX', CAST(c.max_length / 2 AS nvarchar(10))), N')')
                            WHEN TYPE_NAME(c.user_type_id) IN (N'varchar', N'char', N'varbinary', N'binary') THEN CONCAT(N'(', IIF(c.max_length = -1, N'MAX', CAST(c.max_length AS nvarchar(10))), N')')
                            WHEN TYPE_NAME(c.user_type_id) IN (N'decimal', N'numeric') THEN CONCAT(N'(', c.precision, N', ', c.scale, N')')
                            WHEN TYPE_NAME(c.user_type_id) IN (N'datetime2', N'time', N'datetimeoffset') THEN CONCAT(N'(', c.scale, N')') END,
                       IIF(c.collation_name <> CAST(DATABASEPROPERTYEX(DB_NAME(), 'Collation') AS sysname), N' COLLATE ' + c.collation_name, N''),
                       IIF(ic.column_id IS NULL, N'', CONCAT(N' IDENTITY(', CAST(ic.seed_value AS nvarchar(40)), N', ', CAST(ic.increment_value AS nvarchar(40)), N')')),
                       IIF(c.is_nullable = 1, N' NULL', N' NOT NULL'),
                       IIF(dc.object_id IS NULL, N'', CONCAT(IIF(dc.is_system_named = 1, N'', N' CONSTRAINT ' + dc.name), N' DEFAULT ', dc.definition)))
                   END) AS Texto
          FROM sys.tables t
          JOIN sys.columns c ON c.object_id = t.object_id
          LEFT JOIN sys.computed_columns cc ON cc.object_id = c.object_id AND cc.column_id = c.column_id
          LEFT JOIN sys.identity_columns ic ON ic.object_id = c.object_id AND ic.column_id = c.column_id
          LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id
         WHERE t.is_ms_shipped = 0;

        -- 2. Restricciones: clave primaria, únicas, claves ajenas y CHECK.
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name AS Clave, IIF(kc.type = 'PK', N'1', N'2') AS Orden,
               CONCAT(IIF(kc.is_system_named = 1, N'', N'CONSTRAINT ' + kc.name + N' '), IIF(kc.type = 'PK', N'PRIMARY KEY ', N'UNIQUE '), i.type_desc COLLATE DATABASE_DEFAULT, N' (',
                   (SELECT STRING_AGG(col.name + IIF(xc.is_descending_key = 1, N' DESC', N''), N', ') WITHIN GROUP (ORDER BY xc.key_ordinal)
                      FROM sys.index_columns xc JOIN sys.columns col ON col.object_id = xc.object_id AND col.column_id = xc.column_id
                     WHERE xc.object_id = i.object_id AND xc.index_id = i.index_id AND xc.key_ordinal > 0), N')') AS Texto
          FROM sys.key_constraints kc
          JOIN sys.tables t ON t.object_id = kc.parent_object_id
          JOIN sys.indexes i ON i.object_id = kc.parent_object_id AND i.index_id = kc.unique_index_id
        UNION ALL
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name, N'3',
               CONCAT(IIF(fk.is_system_named = 1, N'', N'CONSTRAINT ' + fk.name + N' '), N'FOREIGN KEY (',
                   (SELECT STRING_AGG(col.name, N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id)
                      FROM sys.foreign_key_columns fkc JOIN sys.columns col ON col.object_id = fkc.parent_object_id AND col.column_id = fkc.parent_column_id
                     WHERE fkc.constraint_object_id = fk.object_id),
                   N') REFERENCES ', SCHEMA_NAME(rt.schema_id), N'.', rt.name, N' (',
                   (SELECT STRING_AGG(col.name, N', ') WITHIN GROUP (ORDER BY fkc.constraint_column_id)
                      FROM sys.foreign_key_columns fkc JOIN sys.columns col ON col.object_id = fkc.referenced_object_id AND col.column_id = fkc.referenced_column_id
                     WHERE fkc.constraint_object_id = fk.object_id), N')',
                   IIF(fk.delete_referential_action = 0, N'', N' ON DELETE ' + REPLACE(fk.delete_referential_action_desc COLLATE DATABASE_DEFAULT, N'_', N' ')),
                   IIF(fk.update_referential_action = 0, N'', N' ON UPDATE ' + REPLACE(fk.update_referential_action_desc COLLATE DATABASE_DEFAULT, N'_', N' ')))
          FROM sys.foreign_keys fk
          JOIN sys.tables t ON t.object_id = fk.parent_object_id
          JOIN sys.tables rt ON rt.object_id = fk.referenced_object_id
        UNION ALL
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name, N'4', CONCAT(IIF(ck.is_system_named = 1, N'', N'CONSTRAINT ' + ck.name + N' '), N'CHECK ', ck.definition)
          FROM sys.check_constraints ck
          JOIN sys.tables t ON t.object_id = ck.parent_object_id;

        -- 3. Índices que no son de una restricción.
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name AS Clave, N'' AS Orden,
               CONCAT(N'CREATE ', IIF(i.is_unique = 1, N'UNIQUE ', N''), i.type_desc COLLATE DATABASE_DEFAULT, N' INDEX ', i.name, N' ON ', SCHEMA_NAME(t.schema_id), N'.', t.name, N' (',
                   (SELECT STRING_AGG(col.name + IIF(xc.is_descending_key = 1, N' DESC', N''), N', ') WITHIN GROUP (ORDER BY xc.key_ordinal)
                      FROM sys.index_columns xc JOIN sys.columns col ON col.object_id = xc.object_id AND col.column_id = xc.column_id
                     WHERE xc.object_id = i.object_id AND xc.index_id = i.index_id AND xc.key_ordinal > 0), N')',
                   (SELECT N' INCLUDE (' + STRING_AGG(col.name, N', ') WITHIN GROUP (ORDER BY xc.index_column_id) + N')'
                      FROM sys.index_columns xc JOIN sys.columns col ON col.object_id = xc.object_id AND col.column_id = xc.column_id
                     WHERE xc.object_id = i.object_id AND xc.index_id = i.index_id AND xc.is_included_column = 1),
                   N' WHERE ' + i.filter_definition, N';') AS Texto
          FROM sys.indexes i
          JOIN sys.tables t ON t.object_id = i.object_id
         WHERE i.type > 0 AND i.is_primary_key = 0 AND i.is_unique_constraint = 0;

        -- 4. Seguridad por filas de cada tabla.
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name AS Clave, N'' AS Orden,
               CONCAT(N'ALTER SECURITY POLICY ', SCHEMA_NAME(p.schema_id), N'.', p.name, N' ADD ', sp.predicate_type_desc COLLATE DATABASE_DEFAULT, N' PREDICATE ', sp.predicate_definition,
                   N' ON ', SCHEMA_NAME(t.schema_id), N'.', t.name, N' ' + sp.operation_desc COLLATE DATABASE_DEFAULT, N';') AS Texto
          FROM sys.security_predicates sp
          JOIN sys.security_policies p ON p.object_id = sp.object_id
          JOIN sys.tables t ON t.object_id = sp.target_object_id;

        -- 5. Disparadores de cada tabla, enteros.
        SELECT SCHEMA_NAME(t.schema_id) + N'.' + t.name AS Clave, tr.name AS Orden, m.definition AS Texto
          FROM sys.triggers tr
          JOIN sys.tables t ON t.object_id = tr.parent_id
          JOIN sys.sql_modules m ON m.object_id = tr.object_id;

        -- 6. Procedimientos, funciones, vistas y políticas, cada uno en su carpeta.
        SELECT CASE o.type WHEN 'P' THEN N'procedimientos' WHEN 'V' THEN N'vistas' ELSE N'funciones' END AS Clave,
               SCHEMA_NAME(o.schema_id) + N'.' + o.name AS Orden, m.definition AS Texto
          FROM sys.sql_modules m
          JOIN sys.objects o ON o.object_id = m.object_id
         WHERE o.type IN ('P', 'V', 'FN', 'IF', 'TF') AND o.is_ms_shipped = 0
        UNION ALL
        SELECT N'politicas', SCHEMA_NAME(p.schema_id) + N'.' + p.name,
               CONCAT(N'CREATE SECURITY POLICY ', SCHEMA_NAME(p.schema_id), N'.', p.name, N' WITH (STATE = ', IIF(p.is_enabled = 1, N'ON', N'OFF'),
                   N', SCHEMABINDING = ', IIF(p.is_schema_bound = 1, N'ON', N'OFF'), N');', NCHAR(10), N'-- Sus predicados están en el fichero de cada tabla, en tablas/.')
          FROM sys.security_policies p;
        """;

    [Fact]
    public async Task La_copia_del_esquema_vigente_coincide_con_la_base()
    {
        var carpeta = Carpeta();
        var generada = await GenerarAsync();
        if (Environment.GetEnvironmentVariable("RESIDAPP_ACTUALIZAR_ESQUEMA") == "1")
        {
            foreach (var sobra in Leer(carpeta).Keys.Except(generada.Keys))
            {
                File.Delete(Path.Combine(carpeta, sobra));
            }

            foreach (var (ruta, texto) in generada)
            {
                var destino = Path.Combine(carpeta, ruta);
                Directory.CreateDirectory(Path.GetDirectoryName(destino)!);
                File.WriteAllText(destino, texto, new UTF8Encoding(false));
            }
        }

        var guardada = Leer(carpeta);
        var faltan = generada.Keys.Except(guardada.Keys).ToList();
        var sobran = guardada.Keys.Except(generada.Keys).ToList();
        var distintos = generada.Keys.Intersect(guardada.Keys).Where(ruta => generada[ruta] != guardada[ruta]).ToList();

        Assert.True(faltan.Count + sobran.Count + distintos.Count == 0,
            "database/esquema-vigente/ no coincide con la base de las pruebas. " +
            $"Faltan: {Lista(faltan)}. Sobran: {Lista(sobran)}. Distintos: {Lista(distintos)}. " +
            (distintos.Count > 0 ? PrimeraDiferencia(distintos[0], guardada[distintos[0]], generada[distintos[0]]) : "") +
            "Si has añadido o cambiado un script, regenera la copia sobre una base con exactamente los scripts de esta rama (tools/recrear-bd-pruebas.ps1): " +
            "$env:RESIDAPP_ACTUALIZAR_ESQUEMA = '1'; dotnet test tests/IntegrationTests --filter EsquemaVigenteTests; y súbela con el script. " +
            "Si no has tocado los scripts, tu base local tiene objetos de otra rama: recréala.");
    }

    private static async Task<SortedDictionary<string, string>> GenerarAsync()
    {
        using var connection = await TestDatabase.ConnectionFactory.OpenAsync();
        using var lectura = await connection.QueryMultipleAsync(Consulta);
        var columnas = (await lectura.ReadAsync<Fila>()).ToList();
        var restricciones = (await lectura.ReadAsync<Fila>()).ToList();
        var indices = (await lectura.ReadAsync<Fila>()).ToList();
        var predicados = (await lectura.ReadAsync<Fila>()).ToList();
        var disparadores = (await lectura.ReadAsync<Fila>()).ToList();
        var objetos = (await lectura.ReadAsync<Fila>()).ToList();

        var ficheros = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var tabla in columnas.Select(f => f.Clave).Distinct())
        {
            List<string> De(List<Fila> filas) =>
            [
                .. filas.Where(f => f.Clave == tabla).OrderBy(f => f.Orden, StringComparer.Ordinal).ThenBy(f => f.Texto, StringComparer.Ordinal).Select(f => Normalizar(f.Texto)),
            ];

            List<string> partes = [$"CREATE TABLE {tabla} (\n    {string.Join(",\n    ", De(columnas).Concat(De(restricciones)))}\n);"];
            if (De(indices) is { Count: > 0 } suyos)
            {
                partes.Add(string.Join("\n", suyos));
            }

            if (De(predicados) is { Count: > 0 } politica)
            {
                partes.Add(string.Join("\n", politica));
            }

            partes.AddRange(De(disparadores));
            ficheros[$"tablas/{tabla}.sql"] = Cabecera + string.Join("\nGO\n", partes) + "\nGO\n";
        }

        foreach (var objeto in objetos)
        {
            ficheros[$"{objeto.Clave}/{objeto.Orden}.sql"] = Cabecera + Normalizar(objeto.Texto) + "\nGO\n";
        }

        return ficheros;
    }

    private static string Normalizar(string texto) => texto.Replace("\r\n", "\n").TrimEnd();

    private static SortedDictionary<string, string> Leer(string carpeta) => new(
        Directory.Exists(carpeta)
            ? Directory.EnumerateFiles(carpeta, "*.sql", SearchOption.AllDirectories)
                .ToDictionary(f => Path.GetRelativePath(carpeta, f).Replace('\\', '/'), f => File.ReadAllText(f).Replace("\r\n", "\n"))
            : new Dictionary<string, string>(),
        StringComparer.Ordinal);

    /// <summary>Si la diferencia solo sale en el CI, esta línea dice cuál es sin tener que reproducirla.</summary>
    private static string PrimeraDiferencia(string ruta, string guardado, string generado)
    {
        var antes = guardado.Split('\n');
        var ahora = generado.Split('\n');
        var linea = 0;
        while (linea < antes.Length && linea < ahora.Length && antes[linea] == ahora[linea])
        {
            linea++;
        }

        return $"Primera diferencia, en {ruta}, línea {linea + 1}: en la copia «{(linea < antes.Length ? antes[linea] : "(fin)")}»; " +
            $"en la base «{(linea < ahora.Length ? ahora[linea] : "(fin)")}». ";
    }

    private static string Lista(List<string> rutas) =>
        rutas.Count == 0 ? "ninguno" : string.Join(", ", rutas.Take(20)) + (rutas.Count > 20 ? $" y {rutas.Count - 20} más" : "");

    private static string Carpeta()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "database", "scripts")))
        {
            directory = directory.Parent;
        }

        Assert.NotNull(directory);
        return Path.Combine(directory!.FullName, "database", "esquema-vigente");
    }
}
