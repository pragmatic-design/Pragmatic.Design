namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Receives the glyphs <see cref="TextLayout" /> sets, each with the point its origin falls on, y down.</summary>
internal interface IGlyphRun
{
    void Glyph(ushort glyph, float x, float baseline);
}
