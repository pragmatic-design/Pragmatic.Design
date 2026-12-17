namespace Pragmatic.Persistence.RecycleBin;

/// <summary>One page of a recycle bin, newest deletion first.</summary>
public sealed record RecycleBinPage
{
    /// <summary>The rows of this page.</summary>
    public required IReadOnlyList<RecycleBinEntry> Items { get; init; }

    /// <summary>How many rows the bin holds for the filters asked, across every page.</summary>
    public required int TotalCount { get; init; }

    /// <summary>The page, 1-based.</summary>
    public required int Page { get; init; }

    /// <summary>How many rows a page holds.</summary>
    public required int PageSize { get; init; }
}
