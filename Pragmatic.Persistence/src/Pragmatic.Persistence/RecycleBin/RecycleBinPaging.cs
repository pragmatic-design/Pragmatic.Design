namespace Pragmatic.Persistence.RecycleBin;

/// <summary>
///     Turns the deleted rows the generated bin collected from each entity into the page asked for: newest deletion first, inside the
///     period, one page of it.
/// </summary>
/// <remarks>
///     In memory, after every type was read: the rows come from different tables, or different collections, and no engine unions them.
///     The cost is the size of the bin, not the size of the page.
/// </remarks>
public static class RecycleBinPaging
{
    /// <summary>The largest page a caller may ask for.</summary>
    public const int MaxPageSize = 200;

    /// <summary>
    ///     The page of <paramref name="entries" /> deleted at or after <paramref name="from" /> and before <paramref name="to" />.
    /// </summary>
    /// <param name="entries">Every row the bin may show, in any order.</param>
    /// <param name="from">The start of the period, inclusive; null for no start.</param>
    /// <param name="to">The end of the period, exclusive; null for no end.</param>
    /// <param name="page">The page, 1-based; below 1 reads the first.</param>
    /// <param name="pageSize">The rows of a page, between 1 and <see cref="MaxPageSize" />.</param>
    public static RecycleBinPage Page(
        IEnumerable<RecycleBinEntry> entries, DateTimeOffset? from, DateTimeOffset? to, int page, int pageSize)
    {
        Ensure.Ensure.ThrowIfNull(entries);

        var size = Math.Clamp(pageSize, 1, MaxPageSize);
        var number = Math.Max(page, 1);

        var inPeriod = entries
            .Where(e => (from is null || e.DeletedAt >= from) && (to is null || e.DeletedAt < to))
            // The type and the key break a tie, so two rows deleted in the same instant keep their places from one page to the next.
            .OrderByDescending(e => e.DeletedAt)
            .ThenBy(e => e.Type, StringComparer.Ordinal)
            .ThenBy(e => e.Id)
            .ToList();

        return new RecycleBinPage
        {
            Items = inPeriod.Skip((number - 1) * size).Take(size).ToList(),
            TotalCount = inPeriod.Count,
            Page = number,
            PageSize = size,
        };
    }
}
