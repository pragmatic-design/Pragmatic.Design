namespace Pragmatic.Pdf.Reading;

/// <summary>
///     A file that went past one of the <see cref="PdfReadLimits" />. Not a <see cref="PdfReadException" /> on purpose: the
///     reader repairs what it cannot read, and a limit must stop the read, not send it looking elsewhere in the file.
/// </summary>
internal sealed class PdfLimitException(PdfReadLimit limit, string message) : Exception(message)
{
    public PdfReadLimit Limit { get; } = limit;
}
