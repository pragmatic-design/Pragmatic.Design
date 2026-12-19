using System.Text.Json;

namespace Pragmatic.Persistence.UserData;

/// <summary>
///     A grid's saved layout (kind <c>grid-layout</c>): its columns, its sort, its filter and its page size, saved under the grid's id as
///     the target.
/// </summary>
/// <remarks>
///     The filter is in the grid's own format, as the grid sent it (DevExpress's filter array). A grid request that names a saved layout
///     (<c>DevExpressLoadOptions.Layout</c>) gets the layout's filter and the request's, both; the request's sort when it has one, the layout's
///     otherwise; and the layout's page size when the request names none (<see cref="UserData{TBoundary}.WithLayoutAsync" />).
/// </remarks>
[UserData(Kind)]
public sealed record GridLayout
{
    /// <summary>The kind's name.</summary>
    public const string Kind = "grid-layout";

    /// <summary>The columns, in the order the grid shows them.</summary>
    public IReadOnlyList<GridLayoutColumn> Columns { get; init; } = [];

    /// <summary>The sort, first key first.</summary>
    public IReadOnlyList<GridLayoutSort> Sort { get; init; } = [];

    /// <summary>The filter, in the grid's own format; null for none.</summary>
    public JsonElement? Filter { get; init; }

    /// <summary>The rows of a page; null for the grid's own.</summary>
    public int? PageSize { get; init; }
}
