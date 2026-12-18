namespace Pragmatic.Persistence.Auditing;

/// <summary>Which part of a record's history to read: one member or all, a period, a page. Filters are optional and combine with AND.</summary>
public sealed record AuditHistoryQuery
{
    /// <summary>Only the changes of this member.</summary>
    public string? Member { get; init; }

    /// <summary>Only changes at or after this instant.</summary>
    public DateTimeOffset? From { get; init; }

    /// <summary>Only changes before this instant.</summary>
    public DateTimeOffset? Until { get; init; }

    /// <summary>The page, 1-based; newest first.</summary>
    public int Page { get; init; } = 1;

    /// <summary>How many member changes a page holds.</summary>
    public int PageSize { get; init; } = 50;

    /// <summary>The page and its size a store reads: the page at least 1, the size between 1 and <paramref name="maxPageSize" />.</summary>
    public (int Page, int PageSize) Paging(int maxPageSize) => (Math.Max(1, Page), Math.Clamp(PageSize, 1, maxPageSize));
}
