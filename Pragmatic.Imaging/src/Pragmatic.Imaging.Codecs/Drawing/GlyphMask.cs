namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A glyph's coverage at one size and one quarter-pixel position, 0 to 255 a pixel, <see cref="Width" /> by
///     <see cref="Height" /> from (<see cref="Left" />, <see cref="Top" />) of the whole pixel its origin falls in.
/// </summary>
internal sealed class GlyphMask(int left, int top, int width, int height, byte[] coverage)
{
    public static readonly GlyphMask Empty = new(0, 0, 0, 0, []);

    public int Left { get; } = left;

    public int Top { get; } = top;

    public int Width { get; } = width;

    public int Height { get; } = height;

    /// <summary>The coverage, row after row, <see cref="Width" /> bytes each.</summary>
    public ReadOnlySpan<byte> Pixels => coverage;

    public ReadOnlySpan<byte> Row(int y) => coverage.AsSpan(y * Width, Width);
}
