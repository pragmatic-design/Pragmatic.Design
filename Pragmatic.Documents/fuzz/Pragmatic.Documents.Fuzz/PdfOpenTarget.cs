using Pragmatic.Pdf;

namespace Pragmatic.Documents.Fuzz;

/// <summary>
///     <see cref="PdfDocument.Open(ReadOnlyMemory{byte}, PdfOpenOptions?)" /> on a file a user uploads (#992).
/// </summary>
/// <remarks>
///     Open declares every outcome as a value: a document, or a <see cref="PdfOpenError" /> for a file it refuses, a limit
///     it went past included. Nothing is caught here: any exception is a crash. An opened document's pages and metadata are
///     read at open, so touching them reaches no code the open did not.
/// </remarks>
public static class PdfOpenTarget
{
    public static void Run(ReadOnlySpan<byte> data)
    {
        var opened = PdfDocument.Open(data.ToArray());
        if (opened.IsSuccess)
            _ = opened.Value.Pages.Count + (opened.Value.Metadata.Xmp?.Length ?? 0);
    }
}
