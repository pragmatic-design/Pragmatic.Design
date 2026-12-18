using Pragmatic.Persistence.DisplayNames;

namespace Pragmatic.Persistence.Sql;

/// <summary>A boundary's database on the Sql engine, for the display name recompute and triggers: its session, whose hooks see every statement.</summary>
/// <param name="session">The boundary's session.</param>
public sealed class SqlDisplayNameDatabase(SqlSession session) : IDisplayNameDatabase
{
    private const string Origin = "DisplayName";

    /// <inheritdoc />
    public string? Dialect => session.Dialect.ToString();

    /// <inheritdoc />
    public Task<int> ExecuteAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        => session.ExecuteStatementAsync(sql, values, Origin, ct);

    /// <inheritdoc />
    public async Task<Guid?> KeyAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct)
        => await session.ScalarStatementAsync(sql, values, Origin, ct).ConfigureAwait(false) switch
        {
            null => null,
            Guid key => key,
            string text => Guid.Parse(text), // the dialects that store a Guid as its text (SqlDialects.GuidsAsText)
            var other => throw new InvalidOperationException($"A key read as {other.GetType().Name}, not a Guid."),
        };
}
