namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>Whole pixels from <see cref="Left" /> and <see cref="Top" /> up to, not including, <see cref="Right" /> and <see cref="Bottom" />.</summary>
internal readonly record struct PixelRectangle(int Left, int Top, int Right, int Bottom)
{
    public bool IsEmpty => Right <= Left || Bottom <= Top;

    public PixelRectangle Intersect(PixelRectangle other) =>
        new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
}
