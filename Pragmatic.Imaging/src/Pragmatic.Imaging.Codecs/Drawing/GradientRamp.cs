namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A gradient's colour at a position along it: the position spread as the gradient says, then the two stops around it
///     mixed linearly, in straight sRGB as Skia mixes them unless told to mix premultiplied. Before the first stop the first
///     colour holds, after the last the last.
/// </summary>
internal static class GradientRamp
{
    public static void Validate(IReadOnlyList<GradientStop>? stops, SpreadMethod spread)
    {
        if (stops is null || stops.Count == 0)
            throw new ArgumentOutOfRangeException(nameof(stops), "A gradient needs at least one stop.");
        if ((uint)spread > (uint)SpreadMethod.Reflect)
            throw new ArgumentOutOfRangeException(nameof(spread), spread, "Not a spread method.");
        var previous = 0f;
        foreach (var stop in stops)
        {
            if (!(stop.Offset >= previous) || !(stop.Offset <= 1f))
                throw new ArgumentOutOfRangeException(nameof(stops), stop.Offset, "Stop offsets run from 0 to 1 and never go back.");
            previous = stop.Offset;
        }
    }

    public static float Spread(float t, SpreadMethod spread)
    {
        switch (spread)
        {
            case SpreadMethod.Repeat:
                return t - MathF.Floor(t);
            case SpreadMethod.Reflect:
                var folded = t - 2 * MathF.Floor(t / 2);
                return folded > 1 ? 2 - folded : folded;
            default:
                return Math.Clamp(t, 0f, 1f);
        }
    }

    public static void Colour(IReadOnlyList<GradientStop> stops, float t, Span<float> rgba)
    {
        var last = stops.Count - 1;
        if (t <= stops[0].Offset)
        {
            Write(stops[0].Colour, rgba);
            return;
        }

        if (t >= stops[last].Offset)
        {
            Write(stops[last].Colour, rgba);
            return;
        }

        var next = 1;
        while (stops[next].Offset < t)
            next++;
        var (from, to) = (stops[next - 1], stops[next]);
        var span = to.Offset - from.Offset;
        var w = span > 0 ? (t - from.Offset) / span : 1f;
        rgba[0] = (from.Colour.R + w * (to.Colour.R - from.Colour.R)) / 255f;
        rgba[1] = (from.Colour.G + w * (to.Colour.G - from.Colour.G)) / 255f;
        rgba[2] = (from.Colour.B + w * (to.Colour.B - from.Colour.B)) / 255f;
        rgba[3] = (from.Colour.A + w * (to.Colour.A - from.Colour.A)) / 255f;
    }

    private static void Write(Rgba colour, Span<float> rgba)
    {
        rgba[0] = colour.R / 255f;
        rgba[1] = colour.G / 255f;
        rgba[2] = colour.B / 255f;
        rgba[3] = colour.A / 255f;
    }
}
