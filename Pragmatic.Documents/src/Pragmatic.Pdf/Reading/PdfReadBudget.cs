using System.Diagnostics;

namespace Pragmatic.Pdf.Reading;

/// <summary>
///     The <see cref="PdfReadLimits" /> of one opened file, checked where the reader does the work each one bounds. The clock
///     runs only inside an operation (<see cref="BeginOperation" /> to <see cref="EndOperation" />): a document held open
///     between operations does not time out.
/// </summary>
internal sealed class PdfReadBudget(PdfReadLimits limits)
{
    private long _deadline = long.MaxValue;

    public PdfReadLimits Limits { get; } = limits;

    public void BeginOperation()
    {
        var timeout = Limits.Timeout;
        _deadline = timeout == Timeout.InfiniteTimeSpan
            ? long.MaxValue
            : Stopwatch.GetTimestamp() + (long)(timeout.TotalSeconds * Stopwatch.Frequency);
    }

    public void EndOperation() => _deadline = long.MaxValue;

    public void CheckTime()
    {
        if (_deadline != long.MaxValue && Stopwatch.GetTimestamp() >= _deadline)
            throw new PdfLimitException(PdfReadLimit.Time, $"Reading took longer than {Limits.Timeout}.");
    }

    public void CheckDepth(int depth)
    {
        if (depth > Limits.MaxObjectDepth)
            throw new PdfLimitException(PdfReadLimit.ObjectDepth, $"Objects nested deeper than {Limits.MaxObjectDepth} levels.");
    }

    public void CheckStreamLength(long length)
    {
        if (length > Limits.MaxStreamLength)
            throw new PdfLimitException(PdfReadLimit.StreamLength, $"A stream of {length} bytes, longer than {Limits.MaxStreamLength}.");
    }

    public void CheckDecodedLength(long length)
    {
        if (length > Limits.MaxDecodedLength)
            throw new PdfLimitException(PdfReadLimit.DecodedLength, $"A stream decodes to more than {Limits.MaxDecodedLength} bytes.");
    }

    /// <summary>
    ///     The content one page's operation interprets, its streams and every form they draw, each time drawn: what a form
    ///     drawn by forms that draw it many times would multiply, bounded like one stream's output.
    /// </summary>
    public void CheckContentLength(long length)
    {
        if (length > Limits.MaxDecodedLength)
            throw new PdfLimitException(PdfReadLimit.DecodedLength, $"A page's content, with the forms it draws, comes to more than {Limits.MaxDecodedLength} bytes.");
    }

    public void CheckPageCount(int count)
    {
        if (count > Limits.MaxPageCount)
            throw new PdfLimitException(PdfReadLimit.PageCount, $"More than {Limits.MaxPageCount} pages.");
    }
}
