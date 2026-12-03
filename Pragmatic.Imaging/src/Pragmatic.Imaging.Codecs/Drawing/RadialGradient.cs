using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Colours that change with the distance from <paramref name="Centre" />, from the first stop there to the last at
///     <paramref name="Radius" /> pixels away.
/// </summary>
public sealed record RadialGradient(Vector2 Centre, float Radius, IReadOnlyList<GradientStop> Stops, SpreadMethod Spread = SpreadMethod.Pad)
    : Paint, IGradientGeometry
{
    void IGradientGeometry.Positions(int y, int left, Span<float> into)
    {
        var dy = y + 0.5f - Centre.Y;
        var inverse = 1f / Radius;
        var x = 0;
        if (Vector.IsHardwareAccelerated && into.Length >= Vector<float>.Count)
        {
            // The scalar distance below, in the same order, a vector of pixels at a time.
            var lanes = Vector<float>.Count;
            var half = new Vector<float>(0.5f);
            var centre = new Vector<float>(Centre.X);
            var down = new Vector<float>(dy * dy);
            var scale = new Vector<float>(inverse);
            for (; x + lanes <= into.Length; x += lanes)
            {
                var dx = Vector.ConvertToSingle(Vector<int>.Indices + new Vector<int>(left + x)) + half - centre;
                (Vector.SquareRoot(dx * dx + down) * scale).CopyTo(into[x..]);
            }
        }

        for (; x < into.Length; x++)
        {
            var dx = left + x + 0.5f - Centre.X;
            into[x] = MathF.Sqrt(dx * dx + dy * dy) * inverse;
        }
    }

    internal override void Shade(int y, int left, Span<float> rgba) => Prepared().Shade(y, left, rgba);

    internal override Paint Prepared() => new RampedGradient(this, new GradientRamp(Stops, Spread));

    internal override void Validate()
    {
        GradientRamp.Validate(Stops, Spread);
        if (!float.IsFinite(Centre.X) || !float.IsFinite(Centre.Y))
            throw new ArgumentOutOfRangeException(nameof(Centre), Centre, "A radial gradient's centre is a finite point.");
        if (!(Radius > 0) || !float.IsFinite(Radius))
            throw new ArgumentOutOfRangeException(nameof(Radius), Radius, "A radial gradient's radius is a finite number greater than zero.");
    }
}
