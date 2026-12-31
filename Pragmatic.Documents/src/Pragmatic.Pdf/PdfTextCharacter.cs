namespace Pragmatic.Pdf;

/// <summary>
///     One character a page shows, in the page's default user space (points, origin at the bottom left, before the page's
///     <c>/Rotate</c>).
/// </summary>
public readonly record struct PdfTextCharacter
{
    /// <summary>
    ///     The text the glyph stands for: usually one character, more for a ligature (<c>ﬁ</c> reads as <c>fi</c> when the
    ///     file maps it so), a space where the content shows one.
    /// </summary>
    public required string Text { get; init; }

    /// <summary>
    ///     The box the glyph occupies: along the baseline from the origin to the advance, across it from the font's descender
    ///     to its ascender; for text that is not upright, the box around that rotated rectangle.
    /// </summary>
    public required PdfRectangle Box { get; init; }

    /// <summary>The horizontal position of the glyph's origin on the baseline.</summary>
    public required double OriginX { get; init; }

    /// <summary>The vertical position of the glyph's origin on the baseline.</summary>
    public required double OriginY { get; init; }

    /// <summary>The direction of the baseline in degrees, counterclockwise from the x axis: 0 for upright text.</summary>
    public double Angle { get; init; }

    /// <summary>The font size as it appears on the page, the text and graphics transformations applied, in points.</summary>
    public required double FontSize { get; init; }

    /// <summary>The font's <c>/BaseFont</c> as the file names it, subset tag included; empty when it names none.</summary>
    public required string FontName { get; init; }

    /// <summary>The colour the glyph is filled with (stroked, when it is only stroked), converted to RGB.</summary>
    public PdfColor Color { get; init; }

    /// <summary>How the glyph is painted: an invisible one is the text layer over a scanned image.</summary>
    public PdfTextRenderingMode RenderingMode { get; init; }

    /// <summary>Whether the font writes vertically (a <c>-V</c> CMap): the glyphs then advance down the page.</summary>
    public bool Vertical { get; init; }
}
