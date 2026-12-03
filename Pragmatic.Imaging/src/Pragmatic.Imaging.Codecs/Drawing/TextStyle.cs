namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>How text is set: its font, its size in pixels (the em), its alignment, the spacing of its lines and whether pairs are kerned.</summary>
/// <param name="Font">The font; <see cref="Drawing.Font.Default" /> is Noto Sans.</param>
/// <param name="Size">The em in pixels, greater than zero.</param>
public sealed record TextStyle(Font Font, float Size)
{
    public TextAlignment Alignment { get; init; } = TextAlignment.Left;

    /// <summary>The distance between baselines as a multiple of the font's own line height (ascender, descender and gap of <c>hhea</c>): 1 by default.</summary>
    public float LineSpacing { get; init; } = 1f;

    /// <summary>Whether the font's kerning pairs (GPOS, or the older <c>kern</c> table) move a glyph against the one before it. On by default.</summary>
    public bool Kerning { get; init; } = true;
}
