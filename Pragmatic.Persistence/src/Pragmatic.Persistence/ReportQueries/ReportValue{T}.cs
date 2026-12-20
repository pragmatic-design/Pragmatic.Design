namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     The value a filter compares with, held so that the predicate reads it as a captured value: EF Core and the Sql engine bind it as a
///     parameter, and two runs of one query with different values share a translation.
/// </summary>
/// <typeparam name="T">The type of the member's read.</typeparam>
public sealed class ReportValue<T>(T value) : IReportValue
{
    /// <summary>The value.</summary>
    public T Value { get; } = value;

    /// <inheritdoc />
    object? IReportValue.Boxed => Value;
}
