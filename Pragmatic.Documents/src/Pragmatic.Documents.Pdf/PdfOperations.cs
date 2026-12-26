using Pragmatic.Imaging.Codecs;
using Pragmatic.Pdf.Pages;
using Pragmatic.Pdf.Reading;

namespace Pragmatic.Documents.Pdf;

/// <summary>
/// Static one-liner helpers for common PDF operations on existing files: merge, split, page count.
/// They read files of any producer, encrypted ones with an empty user password included, and keep the
/// first document's information, the outlines and the named destinations whose pages they keep.
/// </summary>
public static class PdfOperations
{
    /// <summary>Merge multiple PDFs into a single PDF.</summary>
    public static byte[] Merge(params ReadOnlySpan<byte[]> pdfs)
    {
        if (pdfs.Length == 0) throw new ArgumentException("At least one PDF is required.", nameof(pdfs));
        if (pdfs.Length == 1) return pdfs[0];

        var sources = new ReadOnlyMemory<byte>[pdfs.Length];
        for (var i = 0; i < pdfs.Length; i++)
            sources[i] = pdfs[i];
        using var output = new PooledOutputStream();
        Read(() => PdfPageAssembly.MergeTo(output, sources));
        return output.ToArray();
    }

    /// <summary>Extract a range of pages from a PDF (1-based, inclusive).</summary>
    public static byte[] Split(ReadOnlyMemory<byte> pdf, uint fromPage, uint toPage)
    {
        var reader = Read(() => PdfDocumentReader.Open(pdf));
        var count = (uint)reader.PageCount;
        if (fromPage < 1 || toPage < fromPage || toPage > count)
            throw new PdfRenderException($"Pages {fromPage} to {toPage} are not within 1 to {count}.");

        using var output = new PooledOutputStream();
        Read(() => PdfPageAssembly.SplitTo(output, reader, (int)fromPage, (int)toPage));
        return output.ToArray();
    }

    /// <summary>Get the number of pages in a PDF.</summary>
    public static uint GetPageCount(ReadOnlyMemory<byte> pdf) => (uint)Read(() => PdfPageAssembly.PageCount(pdf));

    private static void Read(Action operation) => Read(() =>
    {
        operation();
        return true;
    });

    /// <summary>A file the reader cannot make sense of is the caller's input, reported as the renderer reports its failures.</summary>
    private static T Read<T>(Func<T> operation)
    {
        try
        {
            return operation();
        }
        catch (PdfReadException ex)
        {
            throw new PdfRenderException($"The PDF could not be read: {ex.Message}", ex);
        }
        catch (PdfLimitException ex)
        {
            throw new PdfRenderException($"The PDF could not be read: {ex.Message}", ex);
        }
    }
}
