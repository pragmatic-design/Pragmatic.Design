using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     Cuts polylines into the dashes of a pattern, each an open polyline that the stroker caps. The pattern starts afresh
///     on each contour, <c>offset</c> into it. On a closed contour a dash running over the end carries on into the first
///     one, so the seam is not capped twice, as Skia does.
/// </summary>
internal static class Dasher
{
    // Skia gives up dashing past this many dashes, and draws the path solid; so does this code. A pattern of tiny lengths
    // along a long path would otherwise take any amount of memory.
    private const long MostDashes = 1_000_000;

    /// <summary>The dashes of <paramref name="source" />, or <paramref name="source" /> itself when there would be too many.</summary>
    /// <param name="source">The polylines to cut.</param>
    /// <param name="pattern">An even number of lengths, drawn and skipped in turn, at least one of them more than zero.</param>
    /// <param name="offset">How far into the pattern each contour starts.</param>
    public static PolylineSet Dash(PolylineSet source, ReadOnlySpan<float> pattern, float offset)
    {
        var period = 0f;
        foreach (var length in pattern)
            period += length;
        if (Length(source) / period * pattern.Length > MostDashes)
            return source;

        var result = new PolylineSet();
        var piece = new List<Vector2>();
        var first = new List<Vector2>();
        foreach (var contour in source.Contours)
        {
            var points = source.Points(contour);
            var phase = offset % period;
            if (phase < 0)
                phase += period;
            var index = 0;
            while (phase >= pattern[index])
            {
                phase -= pattern[index];
                index = (index + 1) % pattern.Length;
            }

            var remaining = pattern[index] - phase;
            var on = index % 2 == 0;
            if (points.Length == 1)
            {
                if (on)
                    result.AddContour(points, false);
                continue;
            }

            piece.Clear();
            first.Clear();
            var startsOn = on;
            var holdingFirst = contour.Closed && startsOn;
            if (on)
                piece.Add(points[0]);

            var segments = contour.Closed ? points.Length : points.Length - 1;
            for (var i = 0; i < segments; i++)
            {
                var a = points[i];
                var b = points[(i + 1) % points.Length];
                var length = Vector2.Distance(a, b);
                var position = 0f;
                while (length - position > remaining)
                {
                    position += remaining;
                    var point = Vector2.Lerp(a, b, position / length);
                    piece.Add(point);
                    if (on)
                    {
                        if (holdingFirst)
                        {
                            first.AddRange(piece);
                            holdingFirst = false;
                        }
                        else
                        {
                            result.AddContour(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(piece), false);
                        }

                        piece.Clear();
                    }

                    on = !on;
                    index = (index + 1) % pattern.Length;
                    remaining = pattern[index];
                }

                remaining -= length - position;
                if (on)
                    piece.Add(b);
            }

            if (on && piece.Count > 0)
            {
                // Still drawing at the end of a closed contour that started drawing: the two halves are one dash.
                if (contour.Closed && startsOn && !holdingFirst)
                    piece.AddRange(first.Skip(1));
                else if (holdingFirst)
                    first.Clear();
                result.AddContour(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(piece), false);
            }
            else if (first.Count > 0)
            {
                result.AddContour(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(first), false);
            }
        }

        return result;
    }

    private static float Length(PolylineSet set)
    {
        var total = 0f;
        foreach (var contour in set.Contours)
        {
            var points = set.Points(contour);
            for (var i = 1; i < points.Length; i++)
                total += Vector2.Distance(points[i - 1], points[i]);
            if (contour.Closed)
                total += Vector2.Distance(points[^1], points[0]);
        }

        return total;
    }
}
