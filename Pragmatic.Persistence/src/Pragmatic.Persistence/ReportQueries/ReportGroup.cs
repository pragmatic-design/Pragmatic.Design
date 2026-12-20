namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A member the rows are grouped by: <c>{ "field": "PlacedAt", "bucket": "month" }</c>.</summary>
public sealed record ReportGroup
{
    /// <summary>The member, by its catalog name.</summary>
    public string Field { get; init; } = "";

    /// <summary>
    ///     For a date, the period it is grouped by: <c>year</c> (the year, as a number), <c>month</c> (<c>yyyymm</c>, as a number) or <c>day</c>
    ///     (the date at midnight). Null groups by the value itself; a bucket on a member that is not a date is refused.
    /// </summary>
    public string? Bucket { get; init; }

    /// <summary>The column's name in the result; by default the member's, with the bucket after an underscore (<c>PlacedAt_month</c>).</summary>
    public string? Name { get; init; }
}
