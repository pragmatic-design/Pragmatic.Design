namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A gradient as a draw shades it: its geometry, and the ramp of its stops read once for the draw instead of once a row.
///     <see cref="Paint.Prepared" /> makes one from a <see cref="LinearGradient" /> or a <see cref="RadialGradient" />.
/// </summary>
internal sealed record RampedGradient(IGradientGeometry Geometry, GradientRamp Ramp) : Paint
{
    internal override void Shade(int y, int left, Span<float> rgba)
    {
        Geometry.Positions(y, left, rgba[..(rgba.Length / 4)]);
        Ramp.Colour(rgba);
    }

    // Made by Prepared from a paint already checked.
    internal override void Validate()
    {
    }
}
