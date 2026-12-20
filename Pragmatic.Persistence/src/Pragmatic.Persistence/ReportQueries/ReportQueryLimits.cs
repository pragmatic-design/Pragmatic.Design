namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     How long a report query may run and how many rows it may answer. These are the application's defaults; a tenant overrides them in the
///     configuration store (<c>ReportQueries:TimeoutSeconds</c>, <c>ReportQueries:MaxRows</c>, set for the tenant), read at each run.
/// </summary>
/// <remarks>
///     A query's own <see cref="ReportQueryDefinition.Limit" /> may ask for fewer rows, never for more: a run whose result would exceed
///     <see cref="MaxRows" /> stops with an error that names the limit, rather than answering a cut that reads as complete.
/// </remarks>
public sealed class ReportQueryLimits
{
    /// <summary>The configuration key of the timeout, in seconds.</summary>
    public const string TimeoutKey = "ReportQueries:TimeoutSeconds";

    /// <summary>The configuration key of the most rows.</summary>
    public const string MaxRowsKey = "ReportQueries:MaxRows";

    /// <summary>The longest a run may take; 30 seconds by default.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);

    /// <summary>The most rows a run may answer; 10,000 by default.</summary>
    public int MaxRows { get; init; } = 10_000;
}
