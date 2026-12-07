namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     A shaped read's field: a member of the rows, or a key in a JSON member (<c>Spec.title</c>: the member before the first dot, the key
///     after it, whatever it holds). Only a member the plan exposes as JSON takes a key, and the key is a parameter, compared by equality
///     (<see cref="SqlCatalog.JsonKeyWalk" />): a client names a key, it never writes the statement. A row without the key reads NULL.
/// </summary>
public sealed partial class SqlPlan<T>
{
    /// <summary>
    ///     The field as the statement reads it over the derived table <c>s</c>, and the kind its values compare as: a member's own kind; for a key,
    ///     the kind <see cref="SqlShape.JsonKinds" /> declares, else the kind of the filter's value (<paramref name="value" />), text for a sort.
    /// </summary>
    private static (string Sql, SqlParamKind Kind) FieldOf(SqlShapeColumn[] columns, string field, IReadOnlyDictionary<string, SqlParamKind>? jsonKinds, object? value, bool sorting, SqlDialect dialect, List<SqlParamKind> kinds, List<object?> values)
    {
        foreach (var column in columns)
        {
            if (string.Equals(column.Name, field, StringComparison.OrdinalIgnoreCase))
                return ("s." + SqlDialects.Quote(dialect, column.Name), column.Kind);
        }

        var dot = field.IndexOf('.', StringComparison.Ordinal);
        var json = dot > 0 ? Array.Find(columns, c => c.IsJson && string.Equals(c.Name, field[..dot], StringComparison.OrdinalIgnoreCase)) : null;
        if (json is null || dot == field.Length - 1)
            return ("s." + SqlDialects.Quote(dialect, Column(columns, field).Name), SqlParamKind.String); // Column refuses, naming the members
        var kind = jsonKinds is not null && jsonKinds.TryGetValue(field, out var declared) ? declared
            : sorting ? SqlParamKind.String
            : value switch { long or decimal => SqlParamKind.Decimal, bool => SqlParamKind.Boolean, _ => SqlParamKind.String };
        var key = Add(kinds, values, SqlParamKind.String, field[(dot + 1)..]);
        var text = SqlCatalog.JsonKeyWalk(dialect, "s." + SqlDialects.Quote(dialect, json.Name), [], [key], CatalogKind(kind));
        if (SqlCatalog.HasNoRendering(text))
            throw new NotSupportedException($"'{field}' addresses a key in a JSON column on {dialect}: {SqlCatalog.OracleKeys}.");
        return (text, kind);
    }

    /// <summary>The catalog's name for the kind a JSON value is cast to.</summary>
    private static string CatalogKind(SqlParamKind kind) => kind switch
    {
        SqlParamKind.Int32 => "int",
        SqlParamKind.Int64 => "long",
        SqlParamKind.Decimal => "decimal",
        SqlParamKind.Double => "double",
        SqlParamKind.Boolean => "bool",
        SqlParamKind.DateTime or SqlParamKind.DateTimeOffset => "datetime",
        SqlParamKind.Guid => "uuid",
        _ => "text",
    };
}
