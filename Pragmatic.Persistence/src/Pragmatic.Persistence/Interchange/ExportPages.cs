using Pragmatic.Persistence.Query.Adapters;

namespace Pragmatic.Persistence.Interchange;

/// <summary>
///     What a generated export reads and writes besides its rows: the grid's request split into pages, and the file it writes them to.
/// </summary>
/// <remarks>
///     The rows are read a page at a time through the grid's own <c>LoadAsync</c>, so the filter, the sort and the caller's visibility are the
///     ones the grid applies; they are written to a temporary file as they are read, so the export holds one page in memory and not the file.
/// </remarks>
public static class ExportPages
{
    /// <summary>The rows of one read.</summary>
    public const int Size = 500;

    /// <summary>
    ///     The <paramref name="index" />th page of the rows <paramref name="request" /> selects: its filter and its sort, a page of <see cref="Size" />
    ///     rows, and the total asked for with the first, which the declared maximum is judged against.
    /// </summary>
    public static DevExpressLoadOptions Page(DevExpressLoadOptions? request, int index) => new()
    {
        Filter = request?.Filter,
        Sort = request?.Sort,
        Skip = index * Size,
        Take = Size,
        RequireTotalCount = index == 0,
    };

    /// <summary>A file the export writes to and serves from, deleted when the response that sends it is disposed.</summary>
    public static Stream TemporaryFile()
        => new FileStream(Path.GetTempFileName(), FileMode.Create, FileAccess.ReadWrite, FileShare.None, 81920, FileOptions.DeleteOnClose);
}
