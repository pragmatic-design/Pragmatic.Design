namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A simple font (Type 1, TrueType, or one of the standard 14 the file names without embedding): one byte per code, a
///     glyph, a width and a fit for each of the 256, worked out when the font is loaded.
/// </summary>
internal sealed class SimpleFont(IGlyphProgram? program, int[] glyphs, float[] widths, float[] fits) : OutlineFont(program)
{
    public override float Width(int code) => widths[code & 0xFF];

    protected override int GlyphOf(int code) => glyphs[code & 0xFF];

    protected override float FitOf(int code) => fits[code & 0xFF];
}
