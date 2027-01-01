using Pragmatic.Pdf.Extraction;

namespace Pragmatic.Pdf.Redaction;

/// <summary>
///     When something on a page counts as under an area. A glyph does when the area covers more than a fifth of its box: an
///     area found by search is the union of the matched glyphs' boxes, and the neighbours a kerned pair pulls into it by a
///     tenth of their width stay. Anything else, a pixel or an annotation, does as soon as it overlaps the area at all.
/// </summary>
internal static class RedactionGeometry
{
    /// <summary>The share of a glyph's box an area must cover for the glyph to go.</summary>
    public const double GlyphCoverage = 0.2;

    private const double Epsilon = 1e-6;

    /// <summary>Whether <paramref name="area" /> takes the glyph whose box is <paramref name="box" />; a box with no area goes by its centre.</summary>
    public static bool TakesGlyph(in PdfRectangle area, in PdfRectangle box)
    {
        var boxArea = box.Width * box.Height;
        if (boxArea <= Epsilon)
        {
            var cx = (box.Left + box.Right) / 2;
            var cy = (box.Bottom + box.Top) / 2;
            return cx > area.Left && cx < area.Right && cy > area.Bottom && cy < area.Top;
        }

        var w = Math.Min(area.Right, box.Right) - Math.Max(area.Left, box.Left);
        var h = Math.Min(area.Top, box.Top) - Math.Max(area.Bottom, box.Bottom);
        return w > 0 && h > 0 && w * h > GlyphCoverage * boxArea;
    }

    /// <summary>Whether the two rectangles share some area; touching edges do not.</summary>
    public static bool Overlaps(in PdfRectangle a, in PdfRectangle b)
        => Math.Min(a.Right, b.Right) - Math.Max(a.Left, b.Left) > Epsilon && Math.Min(a.Top, b.Top) - Math.Max(a.Bottom, b.Bottom) > Epsilon;

    /// <summary>Whether <paramref name="box" /> lies within <paramref name="area" />.</summary>
    public static bool Inside(in PdfRectangle area, in PdfRectangle box)
        => box.Left >= area.Left - Epsilon && box.Right <= area.Right + Epsilon && box.Bottom >= area.Bottom - Epsilon && box.Top <= area.Top + Epsilon;

    /// <summary>The box around <paramref name="rectangle" /> once <paramref name="matrix" /> maps it.</summary>
    public static PdfRectangle Map(in PdfMatrix matrix, in PdfRectangle rectangle)
    {
        var (x1, y1) = matrix.Apply(rectangle.Left, rectangle.Bottom);
        var (x2, y2) = matrix.Apply(rectangle.Right, rectangle.Bottom);
        var (x3, y3) = matrix.Apply(rectangle.Right, rectangle.Top);
        var (x4, y4) = matrix.Apply(rectangle.Left, rectangle.Top);
        return new PdfRectangle(
            Math.Min(Math.Min(x1, x2), Math.Min(x3, x4)), Math.Min(Math.Min(y1, y2), Math.Min(y3, y4)),
            Math.Max(Math.Max(x1, x2), Math.Max(x3, x4)), Math.Max(Math.Max(y1, y2), Math.Max(y3, y4)));
    }
}
