using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Colours that change with the distance from <paramref name="Centre" />, from the first stop there to the last at
///     <paramref name="Radius" /> pixels away.
/// </summary>
public sealed record RadialGradient(Vector2 Centre, float Radius, IReadOnlyList<GradientStop> Stops, SpreadMethod Spread = SpreadMethod.Pad) : Paint
{
    internal override void Shade(int y, int left, Span<float> rgba)
    {
        var dy = y + 0.5f - Centre.Y;
        var inverse = 1f / Radius;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var dx = left + i / 4 + 0.5f - Centre.X;
            var t = MathF.Sqrt(dx * dx + dy * dy) * inverse;
            GradientRamp.Colour(Stops, GradientRamp.Spread(t, Spread), rgba.Slice(i, 4));
        }
    }

    internal override void Validate()
    {
        GradientRamp.Validate(Stops, Spread);
        if (!float.IsFinite(Centre.X) || !float.IsFinite(Centre.Y))
            throw new ArgumentOutOfRangeException(nameof(Centre), Centre, "A radial gradient's centre is a finite point.");
        if (!(Radius > 0) || !float.IsFinite(Radius))
            throw new ArgumentOutOfRangeException(nameof(Radius), Radius, "A radial gradient's radius is a finite number greater than zero.");
    }
}
