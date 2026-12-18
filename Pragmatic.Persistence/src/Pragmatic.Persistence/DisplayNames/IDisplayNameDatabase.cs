namespace Pragmatic.Persistence.DisplayNames;

/// <summary>
///     The database of a boundary as the generated recompute of <c>[HasDisplayName]</c> names and its triggers reach it: statements written
///     whole (<see cref="DisplayNameStatements" />), run by the boundary's engine in its connection and transaction, seen by its logging and
///     interceptors. Registered per boundary, keyed by the boundary's type, by the engine that persists it.
/// </summary>
public interface IDisplayNameDatabase
{
    /// <summary>The dialect the statements are keyed by (<c>PostgreSql</c>, <c>SqlServer</c>, <c>Sqlite</c>, <c>MySql</c>, <c>Oracle</c>); null for a database that runs no SQL.</summary>
    string? Dialect { get; }

    /// <summary>Runs <paramref name="sql" />, its parameters <c>@p0</c>… bound from <paramref name="values" /> in order; the rows it touched.</summary>
    Task<int> ExecuteAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct);

    /// <summary>Runs <paramref name="sql" />, a key read as a single column named <c>Value</c>; null for none or a NULL.</summary>
    Task<Guid?> KeyAsync(string sql, IReadOnlyList<object?> values, CancellationToken ct);
}
