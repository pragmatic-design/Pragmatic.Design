using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>A TrueType or OpenType program as glyph outlines: <c>glyf</c> or <c>CFF </c>, whichever it holds, in units of its em.</summary>
internal sealed class TrueTypeProgram(TrueTypeFont font) : IGlyphProgram
{
    private readonly Matrix3x2 _scale = Matrix3x2.CreateScale(1f / font.UnitsPerEm);

    public TrueTypeFont Font => font;

    public Matrix3x2 FontMatrixOf(int glyph) => _scale;

    public void AppendOutline(int glyph, VectorPath path, Matrix3x2 transform)
    {
        if (glyph is > 0 and <= ushort.MaxValue && glyph < font.GlyphCount)
            font.AppendOutline((ushort)glyph, path, transform);
    }
}
