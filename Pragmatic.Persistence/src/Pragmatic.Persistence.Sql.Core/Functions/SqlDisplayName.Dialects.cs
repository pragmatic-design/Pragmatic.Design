using Pragmatic.Persistence.Sql.Schema;

namespace Pragmatic.Persistence.Sql.Functions;

/// <summary>What the display name statements write differently per dialect.</summary>
#if PRAGMATIC_SOURCE_GENERATOR
internal
#else
public
#endif
    static partial class SqlDisplayName
{
    /// <summary>The parts of a pattern's JSON as rows, in order: the <c>FROM</c> item, and each part's position, token name and text.</summary>
    private readonly struct PartRows(string from, string order, string token, string literal)
    {
        public string From { get; } = from;
        public string Order { get; } = order;
        public string Token { get; } = token;
        public string Literal { get; } = literal;
    }

    private static PartRows Expand(SqlDialect dialect, string json) => dialect switch
    {
        SqlDialect.PostgreSql => new PartRows($"jsonb_array_elements(CAST({json} AS jsonb)) WITH ORDINALITY dnx(part, ord)", "dnx.ord", "(dnx.part ->> 't')", "(dnx.part ->> 'l')"),
        SqlDialect.Sqlite => new PartRows($"json_each({json}) dnx", "dnx.key", "json_extract(dnx.value, '$.t')", "json_extract(dnx.value, '$.l')"),
        SqlDialect.SqlServer => new PartRows($"OPENJSON({json}) dnx", "CAST(dnx.[key] AS int)", "JSON_VALUE(dnx.[value], '$.t')", "JSON_VALUE(dnx.[value], '$.l')"),
        SqlDialect.MySql => new PartRows($"JSON_TABLE({json}, '$[*]' COLUMNS (ord FOR ORDINALITY, t VARCHAR(200) PATH '$.t', l VARCHAR(1024) PATH '$.l')) dnx", "dnx.ord", "dnx.t", "dnx.l"),
        _ => new PartRows($"JSON_TABLE({json}, '$[*]' COLUMNS (ord FOR ORDINALITY, t VARCHAR2(200) PATH '$.t', l VARCHAR2(4000) PATH '$.l')) dnx", "dnx.ord", "dnx.t", "dnx.l"),
    };

    /// <summary>The values joined in <paramref name="order" />, with nothing between them.</summary>
    private static string StringAggregate(SqlDialect dialect, string value, string order) => dialect switch
    {
        SqlDialect.PostgreSql => $"string_agg({value}, '' ORDER BY {order})",
        SqlDialect.Sqlite => $"group_concat({value}, '' ORDER BY {order})",
        SqlDialect.SqlServer => $"STRING_AGG(CAST({value} AS nvarchar(max)), '') WITHIN GROUP (ORDER BY {order})",
        SqlDialect.MySql => $"GROUP_CONCAT({value} ORDER BY {order} SEPARATOR '')",
        _ => $"LISTAGG({value}, '') WITHIN GROUP (ORDER BY {order})",
    };

    /// <summary>A JSON object of the rows' <paramref name="key" /> to <paramref name="value" />, as text.</summary>
    private static string ObjectAggregate(SqlDialect dialect, string key, string value) => dialect switch
    {
        SqlDialect.PostgreSql => $"CAST(jsonb_object_agg({key}, {value}) AS text)",
        SqlDialect.Sqlite => $"json_group_object({key}, {value})",
        // STRING_ESCAPE since 2016; JSON_OBJECTAGG only since 2025.
        SqlDialect.SqlServer => $"('{{' + STRING_AGG(CAST(N'\"' + STRING_ESCAPE({key}, 'json') + N'\":\"' + STRING_ESCAPE(COALESCE({value}, N''), 'json') + N'\"' AS nvarchar(max)), N',') + '}}')",
        SqlDialect.MySql => $"CAST(JSON_OBJECTAGG({key}, {value}) AS CHAR)",
        _ => $"JSON_OBJECTAGG(KEY {key} VALUE {value} RETURNING VARCHAR2(4000))",
    };

    /// <summary>A JSON object of one member, as text.</summary>
    private static string SingleObject(SqlDialect dialect, string key, string value) => dialect switch
    {
        SqlDialect.PostgreSql => $"CAST(jsonb_build_object({key}, {value}) AS text)",
        SqlDialect.Sqlite => $"json_object({key}, {value})",
        SqlDialect.SqlServer => $"CAST(N'{{\"' + STRING_ESCAPE({key}, 'json') + N'\":\"' + STRING_ESCAPE(COALESCE({value}, N''), 'json') + N'\"}}' AS nvarchar(max))",
        SqlDialect.MySql => $"CAST(JSON_OBJECT({key}, {value}) AS CHAR)",
        _ => $"JSON_OBJECT(KEY {key} VALUE {value} RETURNING VARCHAR2(4000))",
    };

    /// <summary>The object, or null when it has no member: an aggregate over no row writes <c>{}</c> on some dialects.</summary>
    private static string Empty(SqlDialect dialect, string json) => $"NULLIF({json}, {Literal(dialect, "{}")})";

    /// <summary>A value as text.</summary>
    private static string AsText(SqlDialect dialect, string value) => dialect switch
    {
        SqlDialect.PostgreSql => $"CAST({value} AS text)",
        SqlDialect.Sqlite => $"CAST({value} AS TEXT)",
        SqlDialect.SqlServer => $"CAST({value} AS nvarchar(max))",
        SqlDialect.MySql => $"CAST({value} AS CHAR)",
        _ => $"TO_CHAR({value})",
    };

    /// <summary>A number as text; on Oracle with its leading zero, which <c>TO_CHAR</c> drops (<c>.5</c>).</summary>
    private static string NumberText(SqlDialect dialect, string value) => dialect == SqlDialect.Oracle
        ? $"RTRIM(TO_CHAR({value}, 'FM99999999999999999999990.9999999999'), '.')"
        : AsText(dialect, value);

    /// <summary>A date, or a date and time, as <c>yyyy-MM-dd</c>.</summary>
    private static string DateText(SqlDialect dialect, string value) => dialect switch
    {
        SqlDialect.PostgreSql => $"to_char({value}, 'YYYY-MM-DD')",
        SqlDialect.Sqlite => $"substr(CAST({value} AS TEXT), 1, 10)",
        SqlDialect.SqlServer => $"CONVERT(nvarchar(10), {value}, 23)",
        SqlDialect.MySql => $"DATE_FORMAT({value}, '%Y-%m-%d')",
        _ => $"TO_CHAR({value}, 'YYYY-MM-DD')",
    };

    /// <summary>The text from position <paramref name="from" /> (1-based) to the end.</summary>
    private static string Substring(SqlDialect dialect, string value, int from) => dialect switch
    {
        SqlDialect.SqlServer => $"SUBSTRING({value}, {from}, 4000)",
        SqlDialect.MySql => $"SUBSTRING({value}, {from})",
        _ => $"substr({value}, {from})",
    };

    /// <summary>
    ///     The member <paramref name="key" /> (an expression) of the JSON object in the text <paramref name="json" />, as text; null without it. On
    ///     SQL Server the key is a column of the database's collation, which <c>OPENJSON</c>'s binary key does not compare with: it takes the key's.
    /// </summary>
    private static string JsonText(SqlDialect dialect, string json, string key) => dialect switch
    {
        SqlDialect.PostgreSql => SqlCatalog.JsonKeyWalk(dialect, $"CAST({json} AS jsonb)", [], [key], "text"),
        SqlDialect.SqlServer => SqlCatalog.JsonKeyWalk(dialect, json, [], [$"({key}) COLLATE Latin1_General_BIN2"], "text"),
        _ => SqlCatalog.JsonKeyWalk(dialect, json, [], [key], "text"),
    };

    /// <summary>A text literal: quotes doubled; on MySQL, whose strings read a backslash as an escape, backslashes doubled too.</summary>
    private static string Literal(SqlDialect dialect, string text)
    {
        var escaped = text.Replace("'", "''");
        if (dialect == SqlDialect.MySql)
            escaped = escaped.Replace("\\", "\\\\");
        return (dialect == SqlDialect.SqlServer ? "N'" : "'") + escaped + "'";
    }
}
