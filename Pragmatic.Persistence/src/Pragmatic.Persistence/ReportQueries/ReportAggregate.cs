namespace Pragmatic.Persistence.ReportQueries;

/// <summary>A value computed over a group: <c>{ "function": "sum", "field": "Total", "alias": "revenue" }</c>.</summary>
public sealed record ReportAggregate
{
    /// <summary><c>count</c> (of rows; no field), <c>sum</c> and <c>average</c> (of a number), <c>min</c> and <c>max</c> (of a number or a date).</summary>
    public string Function { get; init; } = "count";

    /// <summary>The member, by its catalog name; none for <c>count</c>.</summary>
    public string? Field { get; init; }

    /// <summary>The column's name in the result.</summary>
    public string Alias { get; init; } = "";
}
