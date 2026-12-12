using System.Collections;
using System.Globalization;
using System.Text;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     The values of a piece compiled at compile time and composed at runtime (a predicate's leaf, an ordering's key): its <c>{v:i}</c> tokens
///     written as parameters named after the statement's own, or as a literal for a <see cref="SqlParamKind.JsonKey" />.
/// </summary>
internal static class SqlValueTokens
{
    /// <summary><paramref name="source" /> into <paramref name="text" />, its tokens replaced by <paramref name="leafValues" /> of <paramref name="kinds" />.</summary>
    public static void Write(string source, SqlDialect dialect, IReadOnlyList<SqlParamKind> kinds, object?[] leafValues, StringBuilder text,
        List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
    {
        var at = 0;
        for (var start = source.IndexOf("{v:", StringComparison.Ordinal); start >= 0; start = source.IndexOf("{v:", at, StringComparison.Ordinal))
        {
            var close = source.IndexOf('}', start);
            var index = int.Parse(source.AsSpan(start + 3, close - start - 3), CultureInfo.InvariantCulture);
            text.Append(source, at, start - at);
            Parameter(dialect, text, values, firstParameter, kinds[index], leafValues[index]);
            at = close + 1;
        }

        text.Append(source, at, source.Length - at);
    }

    /// <summary>One value as a parameter; an IN list as one parameter per item (NULL for an empty list, which matches nothing), one array on PostgreSQL; a JSON key as its path.</summary>
    private static void Parameter(SqlDialect dialect, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter, SqlParamKind kind, object? value)
    {
        if (kind == SqlParamKind.JsonKey)
        {
            // json_extract_path_text takes the key itself; the others a JSON path, the key quoted so a '-' is part of it.
            var key = Name(value);
            text.Append(dialect == SqlDialect.PostgreSql ? "'" + key + "'" : "'$.\"" + key + "\"'");
            return;
        }

        if (kind != SqlParamKind.List || dialect == SqlDialect.PostgreSql)
        {
            text.Append("@p").Append((firstParameter + values.Count).ToString(CultureInfo.InvariantCulture));
            values.Add((kind == SqlParamKind.List ? SqlParamKind.Unknown : kind, value));
            return;
        }

        var any = false;
        if (value is IEnumerable items and not string)
        {
            foreach (var item in items)
            {
                text.Append(any ? ", @p" : "@p").Append((firstParameter + values.Count).ToString(CultureInfo.InvariantCulture));
                values.Add((SqlParamKind.Unknown, item));
                any = true;
            }
        }

        if (!any)
            text.Append("NULL");
    }

    /// <summary>A key the statement's text holds: refused unless it is letters, digits, '-' and '_', so nothing but a name gets into the text.</summary>
    private static string Name(object? value)
    {
        if (value is not string { Length: > 0 } name)
            throw new ArgumentException("A JSON key written into a statement is a non-empty string.", nameof(value));
        foreach (var c in name)
        {
            if (!char.IsAsciiLetterOrDigit(c) && c is not '-' and not '_')
                throw new ArgumentException($"'{name}' is not a key a statement's text can hold: letters, digits, '-' and '_' only.", nameof(value));
        }

        return name;
    }
}
