using System.Text.Json;
using Pragmatic.Persistence.Query.Adapters;

namespace Pragmatic.Persistence.UserData;

/// <summary>How a saved <see cref="GridLayout" /> combines with the grid request that names it.</summary>
public static class GridLayouts
{
    /// <summary>
    ///     <paramref name="request" /> with <paramref name="layout" /> applied: both filters, joined by <c>and</c>, so the layout's is never lost;
    ///     the request's sort when it has one, the layout's otherwise; the request's page size when it names one, the layout's otherwise.
    /// </summary>
    /// <remarks>
    ///     A DevExpress filter is a clause or a group, and a group's element may be either: the two filters become the two sides of one group,
    ///     which every generated adapter reads as it reads one the grid nested itself.
    /// </remarks>
    public static DevExpressLoadOptions Apply(DevExpressLoadOptions request, GridLayout layout)
    {
        Ensure.Ensure.ThrowIfNull(request);
        Ensure.Ensure.ThrowIfNull(layout);

        var saved = Filter(layout);
        var asked = request.Filter is { Count: > 0 } filter ? filter : null;
        IReadOnlyList<object?>? combined = (saved, asked) switch
        {
            (null, _) => asked,
            (_, null) => saved,
            _ => [saved, "and", asked],
        };

        var sort = request.Sort is { Count: > 0 }
            ? request.Sort
            : layout.Sort.Count > 0 ? [.. layout.Sort.Select(s => new DevExpressSortDescriptor { Selector = s.Field, Desc = s.Desc })] : request.Sort;

        return new DevExpressLoadOptions
        {
            Filter = combined,
            Sort = sort,
            Skip = request.Skip,
            Take = request.Take ?? layout.PageSize,
            RequireTotalCount = request.RequireTotalCount,
            RequireGroupCount = request.RequireGroupCount,
        };
    }

    /// <summary>The layout's filter as the request carries one, its elements as they came; null when it has none.</summary>
    private static List<object?>? Filter(GridLayout layout)
        => layout.Filter is { ValueKind: JsonValueKind.Array } filter && filter.GetArrayLength() > 0
            ? [.. filter.EnumerateArray().Select(e => (object?)e.Clone())]
            : null;
}
