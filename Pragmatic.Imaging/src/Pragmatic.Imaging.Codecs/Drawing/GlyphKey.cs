namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>A glyph at a size, its origin <see cref="Quarter" /> quarters of a pixel right and down of a whole pixel: x × 4 + y.</summary>
internal readonly record struct GlyphKey(ushort Glyph, float Size, byte Quarter);
