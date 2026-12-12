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
}
