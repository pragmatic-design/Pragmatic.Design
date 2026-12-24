using Pragmatic.Imaging.Codecs.Fonts;
using Pragmatic.Pdf.Graphics;

namespace Pragmatic.Documents.Pdf.Layout;

/// <summary>
///     Glyphs of one font, as a piece of a line is drawn: ids, the kerning adjustments between them in
///     TJ units, and the total advance in points.
/// </summary>
internal sealed class GlyphRun
{
    public GlyphRun(EmbeddedFont font, TextStyle style, ushort[] glyphs, int[] adjustments, double width)
    {
        Font = font;
        Style = style;
        Glyphs = glyphs;
        Adjustments = adjustments;
        Width = width;
    }

    public EmbeddedFont Font { get; }

    public TextStyle Style { get; }

    public ushort[] Glyphs { get; }

    /// <summary>After glyph i, in thousandths of the font size, positive moving the next glyph left.</summary>
    public int[] Adjustments { get; }

    public double Width { get; }
}
