namespace Pragmatic.Persistence.Sql;

/// <summary>
///     A statement written whole by its caller, its values bound from <c>@p0</c>: what a generated job or a schema step runs that is not a plan, a
///     write or a query (the set-based recompute of a <c>[HasDisplayName]</c> name and its triggers, #1136). It runs in the session's transaction
///     when there is one, its tables qualified by the session's schema, and the session's hooks see it as they see the plans.
/// </summary>
public sealed partial class SqlSession
{
    /// <summary>Runs <paramref name="sql" /> with <paramref name="values" /> bound from <c>@p0</c>; the rows it touched.</summary>
    /// <param name="sql">The statement, its parameters written <c>@p0</c>, <c>@p1</c>…, each once (Oracle binds by name).</param>
    /// <param name="values">The parameters' values, in order.</param>
    /// <param name="origin">What the hooks name the statement by.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<int> ExecuteStatementAsync(string sql, IReadOnlyList<object?> values, string origin, CancellationToken ct = default)
    {
        using var command = StatementCommand(sql, values);
        return await RunAsync(command, origin, ct).ConfigureAwait(false);
    }

    /// <summary>Runs <paramref name="sql" /> with <paramref name="values" /> bound from <c>@p0</c>; the first column of its first row, null for none or a NULL.</summary>
    /// <param name="sql">The statement, its parameters written <c>@p0</c>, <c>@p1</c>…, each once.</param>
    /// <param name="values">The parameters' values, in order.</param>
    /// <param name="origin">What the hooks name the statement by.</param>
    /// <param name="ct">The cancellation token.</param>
    public async Task<object?> ScalarStatementAsync(string sql, IReadOnlyList<object?> values, string origin, CancellationToken ct = default)
    {
        using var command = StatementCommand(sql, values);
        var value = await ScalarAsync(command, origin, ct).ConfigureAwait(false);
        return value is DBNull ? null : value;
    }

    private System.Data.Common.DbCommand StatementCommand(string sql, IReadOnlyList<object?> values)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(values);
        var kinds = new SqlParamKind[values.Count];
        for (var i = 0; i < kinds.Length; i++)
            kinds[i] = Planning.SqlValue.KindOf(values[i]);
        var command = FreshCommand(sql, kinds);
        for (var i = 0; i < kinds.Length; i++)
            command.Parameters[i].Value = Planning.SqlValue.ToDatabase(Dialect, values[i]);
        return command;
    }
}
