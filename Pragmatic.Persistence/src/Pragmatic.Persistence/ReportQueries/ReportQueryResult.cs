using System.Text.Json;

namespace Pragmatic.Persistence.ReportQueries;

/// <summary>What a run of a published report query answers: the columns fixed at publication, and the rows.</summary>
public sealed record ReportQueryResult
{
    /// <summary>The columns, in the order of each row's values.</summary>
    public required IReadOnlyList<ReportColumn> Columns { get; init; }

    /// <summary>The rows, as a JSON array of arrays: integers and numbers as JSON numbers, dates as ISO 8601 strings, an enum by its name.</summary>
    public required JsonElement Rows { get; init; }
}
