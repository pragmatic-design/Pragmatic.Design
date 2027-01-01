namespace Pragmatic.Pdf.Extraction;

/// <summary>
///     Where one shown glyph lands in user space: its origin, the vectors from the origin to the two long sides of its box
///     (the descender and ascender across a horizontal baseline, the left and right half-widths across a vertical one), and
///     the vector its advance moves the origin by. Its box is the parallelogram those vectors span. The advance is also given
///     in text space before horizontal scaling, which is what a <c>TJ</c> adjustment is measured against.
/// </summary>
internal readonly record struct GlyphPlacement(
    double X, double Y, double SideAX, double SideAY, double SideBX, double SideBY, double AdvanceX, double AdvanceY, double Size, double TextAdvance)
{
    /// <summary>
    ///     A glyph in horizontal writing: the current point is its origin, the advance runs along the baseline by its width,
    ///     the character and word spacing added and the whole scaled horizontally.
    /// </summary>
    public static GlyphPlacement Horizontal(TextState text, in PdfMatrix ctm, double width, bool isWordSpace)
    {
        var placed = text.Tm.Multiply(ctm);
        var trm = new PdfMatrix(text.Size * text.HorizontalScale, 0, 0, text.Size, 0, text.Rise).Multiply(placed);
        var (x0, y0) = trm.Apply(0, 0);
        var raw = width * text.Size + text.CharSpacing + (isWordSpace ? text.WordSpacing : 0);
        var (x1, y1) = placed.Apply(raw * text.HorizontalScale, 0);
        var (ox, oy) = placed.Apply(0, 0);
        var (ascent, descent) = text.Font is { } font ? (font.Ascent, font.Descent) : (FontDecoder.AssumedAscent, FontDecoder.AssumedDescent);
        var (ax, ay) = trm.Apply(0, ascent);
        var (dx, dy) = trm.Apply(0, descent);
        return new GlyphPlacement(x0, y0, ax - x0, ay - y0, dx - x0, dy - y0, x1 - ox, y1 - oy, text.Size * Math.Sqrt(Math.Abs(placed.Determinant)), raw);
    }

    /// <summary>
    ///     A glyph in vertical writing (§9.7.4.3): the current point is its vertical origin, the advance runs down the column
    ///     by w1 without horizontal scaling, and its box is the horizontal width across, centred on that origin, by the advance.
    /// </summary>
    public static GlyphPlacement Vertical(TextState text, in PdfMatrix ctm, in DecodedCode code)
    {
        var placed = text.Tm.Multiply(ctm);
        var trm = new PdfMatrix(text.Size * text.HorizontalScale, 0, 0, text.Size, 0, text.Rise).Multiply(placed);
        var (x0, y0) = trm.Apply(0, 0);
        var raw = code.VerticalAdvance * text.Size + text.CharSpacing + (code.IsWordSpace ? text.WordSpacing : 0);
        var (x1, y1) = placed.Apply(0, raw);
        var (ox, oy) = placed.Apply(0, 0);
        var (lx, ly) = trm.Apply(-code.Width / 2, 0);
        var (rx, ry) = trm.Apply(code.Width / 2, 0);
        return new GlyphPlacement(x0, y0, lx - x0, ly - y0, rx - x0, ry - y0, x1 - ox, y1 - oy, text.Size * Math.Sqrt(Math.Abs(placed.Determinant)), raw);
    }

    /// <summary>The box around the glyph's parallelogram, in user space.</summary>
    public PdfRectangle Bounds
    {
        get
        {
            var minX = Math.Min(Math.Min(X + SideAX, X + SideBX), Math.Min(X + SideAX + AdvanceX, X + SideBX + AdvanceX));
            var maxX = Math.Max(Math.Max(X + SideAX, X + SideBX), Math.Max(X + SideAX + AdvanceX, X + SideBX + AdvanceX));
            var minY = Math.Min(Math.Min(Y + SideAY, Y + SideBY), Math.Min(Y + SideAY + AdvanceY, Y + SideBY + AdvanceY));
            var maxY = Math.Max(Math.Max(Y + SideAY, Y + SideBY), Math.Max(Y + SideAY + AdvanceY, Y + SideBY + AdvanceY));
            return new PdfRectangle(minX, minY, maxX, maxY);
        }
    }
}
