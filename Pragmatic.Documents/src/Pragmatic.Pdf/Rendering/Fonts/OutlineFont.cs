using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>
///     A font drawn from glyph outlines: an embedded program, or the substitute face of one the file does not embed. Each
///     glyph is read once, in text space for a font size of 1, and placed from there.
/// </summary>
internal abstract class OutlineFont(IGlyphProgram? program) : RenderFont
{
    private readonly Dictionary<int, VectorPath> _glyphs = [];

    /// <summary>The glyph a code draws, negative for none; glyph 0 of a TrueType or CFF program, its <c>.notdef</c>, is not drawn.</summary>
    protected abstract int GlyphOf(int code);

    /// <summary>
    ///     The horizontal scale a code's glyph is drawn with: 1, except for a substitute face, narrowed or widened to the
    ///     width the file gives the glyph so the line keeps its length.
    /// </summary>
    protected virtual float FitOf(int code) => 1f;

    /// <summary>Adds the outline of a code's glyph to <paramref name="path" />, text space mapped by <paramref name="transform" />; false when it draws nothing.</summary>
    public bool AppendGlyph(int code, VectorPath path, Matrix3x2 transform)
    {
        if (program is null)
            return false;
        var glyph = GlyphOf(code);
        if (glyph < 0)
            return false;
        if (!_glyphs.TryGetValue(glyph, out var outline))
        {
            outline = Outline(program, glyph);
            _glyphs[glyph] = outline;
        }

        if (outline.IsEmpty)
            return false;
        var fit = FitOf(code);
        path.Append(outline, fit == 1f ? transform : Matrix3x2.CreateScale(fit, 1f) * transform);
        return true;
    }

    // A glyph the program cannot draw (a charstring past its limits, a record that contradicts itself) is drawn as nothing;
    // the rest of the text still draws.
    private static VectorPath Outline(IGlyphProgram program, int glyph)
    {
        var outline = new VectorPath();
        try
        {
            program.AppendOutline(glyph, outline, program.FontMatrixOf(glyph));
        }
        catch (Exception e) when (e is FontFormatException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            return new VectorPath();
        }

        return outline;
    }
}
