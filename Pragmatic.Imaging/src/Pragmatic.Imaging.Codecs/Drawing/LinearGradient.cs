using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Colours that change along the line from <paramref name="Start" /> to <paramref name="End" />, in pixel coordinates:
///     a pixel takes the colour of the point of that line its centre projects onto.
/// </summary>
public sealed record LinearGradient(Vector2 Start, Vector2 End, IReadOnlyList<GradientStop> Stops, SpreadMethod Spread = SpreadMethod.Pad)
    : Paint, IGradientGeometry
{
    void IGradientGeometry.Positions(int y, int left, Span<float> into)
    {
        var axis = End - Start;
        var inverse = axis / axis.LengthSquared();
        var centreY = y + 0.5f - Start.Y;
        var x = 0;
        if (Vector.IsHardwareAccelerated && into.Length >= Vector<float>.Count)
        {
            // The scalar sum below, in the same order, a vector of pixels at a time.
            var lanes = Vector<float>.Count;
            var half = new Vector<float>(0.5f);
            var start = new Vector<float>(Start.X);
            var along = new Vector<float>(inverse.X);
            var across = new Vector<float>(centreY * inverse.Y);
            for (; x + lanes <= into.Length; x += lanes)
            {
                var column = Vector.ConvertToSingle(Vector<int>.Indices + new Vector<int>(left + x));
                ((column + half - start) * along + across).CopyTo(into[x..]);
            }
        }

        for (; x < into.Length; x++)
            into[x] = (left + x + 0.5f - Start.X) * inverse.X + centreY * inverse.Y;
    }

    internal override void Shade(int y, int left, Span<float> rgba) => Prepared().Shade(y, left, rgba);

    internal override Paint Prepared() => new RampedGradient(this, new GradientRamp(Stops, Spread));

    internal override void Validate()
    {
        GradientRamp.Validate(Stops, Spread);
        if (!float.IsFinite(Start.X) || !float.IsFinite(Start.Y) || !float.IsFinite(End.X) || !float.IsFinite(End.Y) || Start == End)
            throw new ArgumentOutOfRangeException(nameof(End), End, "A linear gradient runs between two different, finite points.");
    }
}
