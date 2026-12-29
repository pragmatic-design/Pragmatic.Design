using System.Numerics;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Imaging.Codecs.Fonts;

namespace Pragmatic.Pdf.Rendering.Fonts;

/// <summary>A bare CFF program (<c>FontFile3</c> of subtype Type1C or CIDFontType0C) as glyph outlines, through its own font matrix.</summary>
internal sealed class CffProgram(CffFont font) : IGlyphProgram
{
    public CffFont Font => font;

    public Matrix3x2 FontMatrixOf(int glyph) => font.FontMatrixOf(glyph is >= 0 and <= ushort.MaxValue ? (ushort)glyph : (ushort)0);

    public void AppendOutline(int glyph, VectorPath path, Matrix3x2 transform)
    {
        if (glyph is > 0 and <= ushort.MaxValue && glyph < font.GlyphCount)
            font.AppendOutline((ushort)glyph, path, transform);
    }
}
