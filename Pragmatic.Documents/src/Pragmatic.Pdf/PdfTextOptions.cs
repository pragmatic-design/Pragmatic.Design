namespace Pragmatic.Pdf;

/// <summary>How <see cref="PdfDocument.ExtractPageText" /> groups and orders a page's text.</summary>
public sealed record PdfTextOptions
{
    /// <summary>The order of the lines; <see cref="PdfReadingOrder.Content" /> by default.</summary>
    public PdfReadingOrder ReadingOrder { get; init; } = PdfReadingOrder.Content;
}
