namespace Pragmatic.Persistence.ReportQueries;

/// <summary>An ordering of the result: <c>{ "column": "revenue", "descending": true }</c>.</summary>
public sealed record ReportOrder
{
    /// <summary>A column of the result: a group's name or an aggregate's alias.</summary>
    public string Column { get; init; } = "";

    /// <summary>Whether the largest comes first.</summary>
    public bool Descending { get; init; }
}
