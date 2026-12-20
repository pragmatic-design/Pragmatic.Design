namespace Pragmatic.Persistence.ReportQueries;

/// <summary>
///     A query an administrator writes as data: the entity it reads, its filters, its groups, its aggregates, its ordering and its limit. Stored as
///     JSON; checked against the entity's <see cref="ReportableAttribute" /> members when it is saved.
/// </summary>
/// <remarks>
///     The result has one column per group, then one per aggregate, named by <see cref="ReportGroup.Name" /> and
///     <see cref="ReportAggregate.Alias" />. Without groups the aggregates are computed over every row the filters keep, as one row; without
///     aggregates the groups are the distinct values.
/// </remarks>
public sealed record ReportQueryDefinition
{
    /// <summary>The entity the query reads, by the name its catalog is published under (the entity's name).</summary>
    public string Source { get; init; } = "";

    /// <summary>The conditions a row must meet, all of them.</summary>
    public IReadOnlyList<ReportFilter> Filters { get; init; } = [];

    /// <summary>The members the rows are grouped by, in order.</summary>
    public IReadOnlyList<ReportGroup> GroupBy { get; init; } = [];

    /// <summary>The values computed over each group.</summary>
    public IReadOnlyList<ReportAggregate> Aggregates { get; init; } = [];

    /// <summary>The ordering of the result, by its columns.</summary>
    public IReadOnlyList<ReportOrder> OrderBy { get; init; } = [];

    /// <summary>The most rows the query returns; null for the tenant's maximum.</summary>
    public int? Limit { get; init; }
}
