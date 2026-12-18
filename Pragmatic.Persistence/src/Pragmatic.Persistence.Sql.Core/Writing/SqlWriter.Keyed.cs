using System.Data.Common;

namespace Pragmatic.Persistence.Sql.Writing;

/// <summary>A statement about one row of this table, the row's key its parameters: what a batch runs after the row's own write.</summary>
public sealed partial class SqlWriter<T>
{
    /// <summary>
    ///     <paramref name="sql" /> with the row's key bound from <c>@p0</c>, its count not checked; <paramref name="read" /> receives each row it returns
    ///     (null for a statement that returns none).
    /// </summary>
    private SqlWriteItem KeyedItem(T row, Func<SqlDialect, string> sql, Action<DbDataReader, SqlDialect>? read)
        => new(_table, -1, KeyKinds(), sql, (p, o, d) => _bindKeys(row, p, o, d), expected: -1) { ReturnsRows = read is not null, Row = read };

    SqlWriteItem ISqlWriter.KeyedItem(object row, Func<SqlDialect, string> sql, Action<DbDataReader, SqlDialect>? read) => KeyedItem((T)row, sql, read);
}
