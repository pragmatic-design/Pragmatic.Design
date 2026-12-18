using System.Text;

namespace Pragmatic.Persistence.Sql.Planning;

/// <summary>
///     A column to order by, compiled for every dialect on the row alias <c>t</c>: a key of <see cref="SqlOrdering{T}" />. A key computed from
///     values the caller supplies (the label of an option, in the caller's language: #1134) holds <c>{v:i}</c> tokens of <see cref="Kinds" />,
///     the values given with the key to <see cref="SqlOrdering{T}.Then(SqlOrderKey, bool, object?[])" />.
/// </summary>
public sealed class SqlOrderKey(string sqlite, string postgreSql, string sqlServer, string mySql, string oracle, SqlParamKind[] kinds)
{
    private readonly string[] _texts = [sqlite, postgreSql, sqlServer, mySql, oracle];

    /// <summary>A key on a column, with no values.</summary>
    public SqlOrderKey(string sqlite, string postgreSql, string sqlServer, string mySql, string oracle)
        : this(sqlite, postgreSql, sqlServer, mySql, oracle, [])
    {
    }

    /// <summary>The kinds of the values the key's tokens stand for, in token order; empty for a key on a column.</summary>
    public SqlParamKind[] Kinds { get; } = kinds;

    public string Text(SqlDialect dialect) => _texts[(int)dialect];

    /// <summary>
    ///     A key on the value at a key of the JSON column <paramref name="column" /> known only at runtime (a custom field's id, #1135), read as
    ///     <paramref name="kind" />: the JSON key is the key's one value, a parameter, never part of the statement's text. A row without the key
    ///     orders as NULL.
    /// </summary>
    public static SqlOrderKey OnJsonKey(string column, Pragmatic.Persistence.Expressions.JsonKeyKind kind)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(column);
        var read = kind switch
        {
            Pragmatic.Persistence.Expressions.JsonKeyKind.Number => "double",
            Pragmatic.Persistence.Expressions.JsonKeyKind.Boolean => "bool",
            _ => "text",
        };
        string On(SqlDialect dialect) => Schema.SqlCatalog.JsonKeyWalk(dialect, "t." + SqlDialects.Quote(dialect, column), [], ["{v:0}"], read);
        return new(On(SqlDialect.Sqlite), On(SqlDialect.PostgreSql), On(SqlDialect.SqlServer), On(SqlDialect.MySql), On(SqlDialect.Oracle), [SqlParamKind.String]);
    }
}
