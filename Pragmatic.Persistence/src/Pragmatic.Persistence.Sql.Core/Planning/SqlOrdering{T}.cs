using System.Linq.Expressions;
using System.Text;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     An ordering over <typeparamref name="T" />'s rows chosen at runtime from compiled keys (a declared query's sorts, the request picking the
///     columns and directions): rendered in the statement's ORDER BY where the chain says <c>OrderedBy</c>. Without a key it orders by the
///     fallback (the entity's key), so a page is the same page on every execution.
/// </summary>
public sealed class SqlOrdering<T> : SqlComposed
{
    private readonly SqlOrderKey _fallback;
    private readonly (SqlOrderKey Key, bool Descending, bool? NullsLast, object?[] Values)[] _keys;

    private SqlOrdering(SqlOrderKey fallback, (SqlOrderKey, bool, bool?, object?[])[] keys)
    {
        _fallback = fallback;
        _keys = keys;
    }

    /// <summary>No key yet: the rows in <paramref name="fallback" />'s order until one is added.</summary>
    public static SqlOrdering<T> By(SqlOrderKey fallback) => new(fallback, []);

    /// <summary>This ordering, then <paramref name="key" />, null keys where the database puts them.</summary>
    public SqlOrdering<T> Then(SqlOrderKey key, bool descending) => new(_fallback, [.. _keys, (key, descending, null, [])]);

    /// <summary>
    ///     This ordering, then <paramref name="key" />, the rows whose key is null last (<paramref name="nullsLast" />) or first, whatever the
    ///     direction (<c>[Sort(Nulls = …)]</c>, #733).
    /// </summary>
    public SqlOrdering<T> Then(SqlOrderKey key, bool descending, bool nullsLast) => new(_fallback, [.. _keys, (key, descending, nullsLast, [])]);

    /// <summary>This ordering, then <paramref name="key" /> computed from <paramref name="values" /> (its tokens', in order), null keys where the database puts them.</summary>
    public SqlOrdering<T> Then(SqlOrderKey key, bool descending, object?[] values) => new(_fallback, [.. _keys, (key, descending, null, Valued(key, values))]);

    /// <summary>This ordering, then <paramref name="key" /> computed from <paramref name="values" />, the rows whose key is null last or first.</summary>
    public SqlOrdering<T> Then(SqlOrderKey key, bool descending, bool nullsLast, object?[] values)
        => new(_fallback, [.. _keys, (key, descending, nullsLast, Valued(key, values))]);

    /// <summary>
    ///     This ordering, then the text <paramref name="key" /> computes from the row (the label of an option, in the caller's language: a declared
    ///     query's <c>[Sort(ByLabel = true)]</c>). The Sql generator compiles the lambda where it is written into a key and its values, and the call
    ///     into <see cref="Then(SqlOrderKey, bool, object?[])" />; a call it did not compile has no key to order by.
    /// </summary>
    public SqlOrdering<T> Then(Expression<Func<T, string?>> key, bool descending)
        => throw NotCompiled(key);

    /// <summary>The same, the rows whose key is null last (<paramref name="nullsLast" />) or first.</summary>
    public SqlOrdering<T> Then(Expression<Func<T, string?>> key, bool descending, bool nullsLast)
        => throw NotCompiled(key);

    private static InvalidOperationException NotCompiled(Expression<Func<T, string?>> key)
        => new($"The ordering key '{key}' was not compiled by the Sql generator: it compiles a key written in this compilation, on an entity it serves.");

    public override void Render(SqlDialect dialect, string alias, StringBuilder text, List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
    {
        if (_keys.Length == 0)
        {
            text.Append(OnAlias(_fallback.Text(dialect), alias));
            return;
        }

        for (var i = 0; i < _keys.Length; i++)
        {
            var (key, descending, nullsLast, keyValues) = _keys[i];
            text.Append(i == 0 ? "" : ", ");
            if (nullsLast is { } last && !HasNullsClause(dialect))
            {
                // No NULLS FIRST/LAST in T-SQL and MySQL: the rows ordered by their null-ness first, then by the column.
                text.Append("CASE WHEN ");
                Column(key, keyValues, dialect, alias, text, values, firstParameter);
                text.Append(last ? " IS NULL THEN 1 ELSE 0 END, " : " IS NULL THEN 0 ELSE 1 END, ");
            }

            Column(key, keyValues, dialect, alias, text, values, firstParameter);
            text.Append(descending ? " DESC" : " ASC");
            if (nullsLast is { } nulls && HasNullsClause(dialect))
                text.Append(nulls ? " NULLS LAST" : " NULLS FIRST");
        }
    }

    /// <summary>The key's text on the alias, its tokens written from the values (a parameter each, once per time the key is written).</summary>
    private static void Column(SqlOrderKey key, object?[] keyValues, SqlDialect dialect, string alias, StringBuilder text,
        List<(SqlParamKind Kind, object? Value)> values, int firstParameter)
        => SqlValueTokens.Write(OnAlias(key.Text(dialect), alias), dialect, key.Kinds, keyValues, text, values, firstParameter);

    /// <summary>The values of a key that has tokens: as many as its kinds.</summary>
    private static object?[] Valued(SqlOrderKey key, object?[] values)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(values);
        if (values.Length != key.Kinds.Length)
            throw new ArgumentException($"The key takes {key.Kinds.Length} values; {values.Length} were given.", nameof(values));
        return values;
    }

    /// <summary>Whether the dialect writes <c>NULLS FIRST</c>/<c>NULLS LAST</c> after a sort key: PostgreSQL, Oracle and SQLite (3.30 and later).</summary>
    private static bool HasNullsClause(SqlDialect dialect)
        => dialect is SqlDialect.PostgreSql or SqlDialect.Oracle or SqlDialect.Sqlite;

    private static string OnAlias(string column, string alias)
        => alias == "t" ? column : column.Replace("t.\"", alias + ".\"", StringComparison.Ordinal).Replace("t.[", alias + ".[", StringComparison.Ordinal);
}
