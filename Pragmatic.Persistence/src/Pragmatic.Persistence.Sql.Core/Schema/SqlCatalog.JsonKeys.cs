using System.Collections.Generic;

namespace Pragmatic.Persistence.Sql.Schema;

/// <summary>
///     The catalog's entries for a key known only at runtime (a custom field's id): the key is a value (a parameter, or a text literal), matched by
///     equality against the object's keys, never spliced into a JSON path. PostgreSQL's <c>-&gt;</c>/<c>-&gt;&gt;</c> take a key as an operand;
///     SQLite and SQL Server walk the object (<c>json_each</c>, <c>OPENJSON</c>) for the member with that key; MySQL builds the path from the
///     quoted key. Oracle's <c>JSON_VALUE</c>, <c>JSON_QUERY</c> and <c>JSON_EXISTS</c> take a literal path, with the key a path variable passed as a
///     value (<see cref="OracleKeyPath" />).
/// </summary>
internal static partial class SqlCatalog
{
    /// <summary>
    ///     The walk into the JSON <paramref name="column" />: first the literal member path <paramref name="path" /> (plain names, as a member's), then
    ///     each of <paramref name="keys" /> (rendered: a parameter or a text literal) by equality. Ends in the value of <paramref name="kind" /> at the
    ///     last step, or, with a null kind, in the presence of the last key. Without keys it is the typed path's <c>JsonValue</c>, which every dialect
    ///     renders. Both paths call it with the same pieces, so the compiled and the runtime text agree by construction.
    /// </summary>
    internal static string JsonKeyWalk(SqlDialect dialect, string column, IReadOnlyList<string> path, IReadOnlyList<string> keys, string? kind)
    {
        if (keys.Count == 0)
            return JsonValue(dialect, [column, string.Join(".", path), kind ?? "text"]);
        var json = path.Count > 0 ? JsonPathElement(dialect, column, string.Join(".", path)) : column;
        for (var i = 0; i < keys.Count - 1; i++)
            json = JsonKeyElement(dialect, json, keys[i]);
        return kind is null ? JsonKeyExists(dialect, json, keys[keys.Count - 1]) : JsonKeyValue(dialect, json, keys[keys.Count - 1], kind);
    }

    /// <summary>The JSON below <paramref name="json" /> at the literal member path <paramref name="path" /> (a.b), as JSON: the start of a key's walk.</summary>
    private static string JsonPathElement(SqlDialect dialect, string json, string path) => dialect switch
    {
        SqlDialect.Sqlite => $"json_extract({json}, '$.{path}')",
        SqlDialect.PostgreSql => path.IndexOf('.') >= 0 ? $"({json} #> '{{{path.Replace('.', ',')}}}')" : $"({json} -> '{path}')", // IndexOf: the file compiles for netstandard2.0 too
        SqlDialect.MySql => $"JSON_EXTRACT({json}, '$.{path}')",
        _ => $"JSON_QUERY({json}, '$.{path}')",
    };

    /// <summary>The member of the object <paramref name="json" /> whose key is <paramref name="key" />, as JSON (an object to walk further).</summary>
    private static string JsonKeyElement(SqlDialect dialect, string json, string key) => dialect switch
    {
        SqlDialect.Sqlite => $"(SELECT jk.value FROM json_each({json}) jk WHERE jk.key = {key})",
        SqlDialect.PostgreSql => $"({json} -> {key})",
        SqlDialect.MySql => $"JSON_EXTRACT({json}, CONCAT('$.', JSON_QUOTE({key})))",
        SqlDialect.Oracle => $"JSON_QUERY({json}, {OracleKeyPath(key)})",
        _ => $"(SELECT jk.[value] FROM OPENJSON({json}) jk WHERE jk.[key] = {key})",
    };

    /// <summary>
    ///     Oracle's path for the member whose key is <paramref name="key" />: the path is a literal (a bound one is ORA-40454), so the key is not in it
    ///     but a path variable, passed as a value. On an object, <c>$[$k]</c> with a text <c>$k</c> reads the member named by it, whatever its
    ///     characters (measured on 23ai, #1147). Each call has its own <c>PASSING</c>, so every step of a walk can name its variable <c>k</c>.
    /// </summary>
    private static string OracleKeyPath(string key) => $"'$[$k]' PASSING {key} AS \"k\"";

    /// <summary>
    ///     The member of the object <paramref name="json" /> whose key is <paramref name="key" />, as a value of <paramref name="kind" /> (the kinds of
    ///     <c>JsonValue</c>); NULL when the object has no such key.
    /// </summary>
    private static string JsonKeyValue(SqlDialect dialect, string json, string key, string kind)
    {
        switch (dialect)
        {
            case SqlDialect.Sqlite:
                return JsonKeyElement(dialect, json, key); // json_each gives the scalar itself, typed as JSON typed it
            case SqlDialect.PostgreSql:
            {
                var type = kind switch { "int" => "integer", "long" => "bigint", "decimal" => "numeric", "double" => "double precision", "bool" => "boolean", "datetime" => "timestamptz", "uuid" => "uuid", _ => null };
                return type is null ? $"({json} ->> {key})" : $"CAST({json} ->> {key} AS {type})";
            }

            case SqlDialect.MySql:
            {
                var extracted = JsonKeyElement(dialect, json, key);
                return kind switch
                {
                    "int" or "long" => $"CAST({extracted} AS SIGNED)",
                    "decimal" => $"CAST({extracted} AS DECIMAL(18, 2))",
                    "double" => $"CAST({extracted} AS DOUBLE)",
                    "bool" => $"({extracted} = true)",
                    "datetime" => $"CAST(JSON_UNQUOTE({extracted}) AS DATETIME(6))",
                    _ => $"JSON_UNQUOTE({extracted})",
                };
            }

            case SqlDialect.Oracle:
                return kind switch
                {
                    "int" or "long" or "decimal" => $"JSON_VALUE({json}, {OracleKeyPath(key)} RETURNING NUMBER)",
                    "double" => $"JSON_VALUE({json}, {OracleKeyPath(key)} RETURNING BINARY_DOUBLE)",
                    "bool" => $"(JSON_VALUE({json}, {OracleKeyPath(key)}) = 'true')",
                    "datetime" => $"JSON_VALUE({json}, {OracleKeyPath(key)} RETURNING TIMESTAMP)",
                    _ => $"JSON_VALUE({json}, {OracleKeyPath(key)})",
                };
            default:
            {
                var text = JsonKeyElement(dialect, json, key); // OPENJSON's value is nvarchar: the scalar's text, cast to the kind
                var type = kind switch { "int" => "int", "long" => "bigint", "decimal" => "decimal(18, 2)", "double" => "float", "bool" => "bit", "datetime" => "datetimeoffset", "uuid" => "uniqueidentifier", _ => null };
                return type is null ? text : $"CAST({text} AS {type})";
            }
        }
    }

    /// <summary>True when the object <paramref name="json" /> has the key <paramref name="key" />, whatever its value (a JSON null included): a dictionary's ContainsKey.</summary>
    private static string JsonKeyExists(SqlDialect dialect, string json, string key) => dialect switch
    {
        SqlDialect.Sqlite => $"EXISTS (SELECT 1 FROM json_each({json}) jk WHERE jk.key = {key})",
        SqlDialect.PostgreSql => $"({json} -> {key}) IS NOT NULL",
        SqlDialect.MySql => $"(JSON_CONTAINS_PATH({json}, 'one', CONCAT('$.', JSON_QUOTE({key}))) = 1)",
        SqlDialect.Oracle => $"JSON_EXISTS({json}, {OracleKeyPath(key)})",
        _ => $"EXISTS (SELECT 1 FROM OPENJSON({json}) jk WHERE jk.[key] = {key})",
    };

    /// <summary>
    ///     True for a key both paths may write into a literal JSON path, as they write a member's name: ASCII letters, digits and underscores, not
    ///     starting with a digit. Any other key (a space, a dot, a quote) is compared as a value instead.
    /// </summary>
    internal static bool IsPlainJsonName(string name)
    {
        if (name.Length == 0 || name[0] is >= '0' and <= '9')
            return false;
        foreach (var c in name)
        {
            if (!(c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '_'))
                return false;
        }

        return true;
    }
}
