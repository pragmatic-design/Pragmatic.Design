namespace Pragmatic.Pdf.Comparison.Benchmarks;

/// <summary>
///     One page of the text comparison: how alike each pair of extractions is, as <see cref="TextSimilarity.Sequence" />
///     gives it, and the word count MuPDF found. A reader that failed on the page leaves its pairs null and says why.
/// </summary>
internal sealed record TextPageResult(string File, int Page, int Words)
{
    /// <summary>This library's <c>ExtractText(page)</c> against MuPDF's text.</summary>
    public double? OursToMupdf { get; init; }

    /// <summary>This library's text in columns (<c>PdfReadingOrder.Columns</c>) against MuPDF's text.</summary>
    public double? ColumnsToMupdf { get; init; }

    /// <summary>This library's <c>ExtractText(page)</c> against PdfPig's content-order text.</summary>
    public double? OursToPdfPig { get; init; }

    /// <summary>PdfPig's text against MuPDF's: how far apart two other readers are on the same page.</summary>
    public double? PdfPigToMupdf { get; init; }

    /// <summary>The word bag F1 of this library's text against MuPDF's: the words found, whatever the order.</summary>
    public double? OursBagToMupdf { get; init; }

    public string? Failure { get; init; }
}
