namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A gradient as a draw shades it: its stops and spread, which a <see cref="GradientRamp" /> reads once for the draw, and
///     where along it the centres of a row's pixels fall, before the spread: 0 where it starts, 1 where it ends.
/// </summary>
internal interface IGradient
{
    IReadOnlyList<GradientStop> Stops { get; }

    SpreadMethod Spread { get; }

    void Positions(int y, int left, Span<float> into);
}
