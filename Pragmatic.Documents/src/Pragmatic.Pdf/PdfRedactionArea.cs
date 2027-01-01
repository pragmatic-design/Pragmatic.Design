namespace Pragmatic.Pdf;

/// <summary>
///     An area of a page to redact: what lies under it is removed from the file when the redactions are applied, and the
///     area is then filled with <see cref="Fill" /> and, when given, <see cref="OverlayText" />.
/// </summary>
/// <param name="Page">The page, from 1.</param>
/// <param name="Bounds">The area, in the page's default user space (points, origin at the bottom left, before its <c>/Rotate</c>).</param>
public sealed record PdfRedactionArea(int Page, PdfRectangle Bounds)
{
    /// <summary>
    ///     The colour the area is filled with once its content is gone, and the colour image pixels under it take; null leaves
    ///     the area unpainted, and the pixels white.
    /// </summary>
    public PdfColor? Fill { get; init; } = PdfColor.Black;

    /// <summary>Text drawn centred in the area over the fill, in Helvetica, upright as the page is shown; null for none.</summary>
    public string? OverlayText { get; init; }

    /// <summary>The colour of <see cref="OverlayText" />.</summary>
    public PdfColor OverlayTextColor { get; init; } = new(255, 255, 255);
}
