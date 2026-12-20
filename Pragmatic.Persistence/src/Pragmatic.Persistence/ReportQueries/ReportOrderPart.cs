namespace Pragmatic.Persistence.ReportQueries;

/// <summary>An ordering of a checked query, by the index of a result column.</summary>
/// <param name="Column">The column's index: a group's below the number of groups, an aggregate's after.</param>
/// <param name="Descending">Whether the largest comes first.</param>
public sealed record ReportOrderPart(int Column, bool Descending);
