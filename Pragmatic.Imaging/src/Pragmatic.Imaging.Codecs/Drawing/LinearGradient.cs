using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Colours that change along the line from <paramref name="Start" /> to <paramref name="End" />, in pixel coordinates:
///     a pixel takes the colour of the point of that line its centre projects onto.
/// </summary>
public sealed record LinearGradient(Vector2 Start, Vector2 End, IReadOnlyList<GradientStop> Stops, SpreadMethod Spread = SpreadMethod.Pad) : Paint
{
    internal override void Shade(int y, int left, Span<float> rgba)
    {
        var axis = End - Start;
        var inverse = axis / axis.LengthSquared();
        var centreY = y + 0.5f - Start.Y;
        for (var i = 0; i < rgba.Length; i += 4)
        {
            var t = (left + i / 4 + 0.5f - Start.X) * inverse.X + centreY * inverse.Y;
            GradientRamp.Colour(Stops, GradientRamp.Spread(t, Spread), rgba.Slice(i, 4));
        }
    }

    internal override void Validate()
    {
        GradientRamp.Validate(Stops, Spread);
        if (!float.IsFinite(Start.X) || !float.IsFinite(Start.Y) || !float.IsFinite(End.X) || !float.IsFinite(End.Y) || Start == End)
            throw new ArgumentOutOfRangeException(nameof(End), End, "A linear gradient runs between two different, finite points.");
    }
}
