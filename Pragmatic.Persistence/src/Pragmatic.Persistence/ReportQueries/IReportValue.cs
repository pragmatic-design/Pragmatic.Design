namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A filter's value, read without its type: the documents engine writes it into its <c>$match</c> by the value's own type, where EF Core and
///     the Sql engine bind the typed <see cref="ReportValue{T}" /> the predicate captures.
/// </summary>
public interface IReportValue
{
    /// <summary>The value, boxed.</summary>
    object? Boxed { get; }
}
