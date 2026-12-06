namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     The part of an <see cref="EdgeLine" /> within one row of pixels: from <see cref="Top" /> down to <see cref="Bottom" />,
///     at <see cref="X" /> where it starts.
/// </summary>
internal readonly record struct RowSegment(float Top, float Bottom, float X, float Slope, float Winding)
{
    public float At(float y) => X + (y - Top) * Slope;
}
