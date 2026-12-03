using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Adds each glyph's outline to one path, scaled from font units and turned y down.</summary>
internal sealed class PathGlyphs(Font font, float scale, VectorPath path) : IGlyphRun
{
    public void Glyph(ushort glyph, float x, float baseline) =>
        path.Append(font.Outline(glyph), new Matrix3x2(scale, 0, 0, -scale, x, baseline));
}
