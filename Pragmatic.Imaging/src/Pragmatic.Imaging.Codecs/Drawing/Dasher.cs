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
    /// <param name="simplify">
    ///     How far from the source a dash may stray: the source is flattened finely, so that the dashes fall where they should
    ///     along a curve, and each dash keeps only the points it needs to stay this close, so the stroker and the rasterizer
    ///     are not handed the fine lines.
    /// </param>
    /// <param name="scratch">Where the dashes are collected; the set returned is its <see cref="StrokeScratch.Dashes" />.</param>
    public static PolylineSet Dash(PolylineSet source, ReadOnlySpan<float> pattern, float offset, float simplify, StrokeScratch scratch)
    {
        var period = 0f;
        foreach (var length in pattern)
            period += length;
        if (Length(source) / period * pattern.Length > MostDashes)
            return source;

        var result = scratch.Dashes;
        var piece = scratch.Piece;
        var first = scratch.First;
        var kept = scratch.Kept;
        foreach (var contour in source.Contours)
        {
            var points = source.Points(contour);
            var phase = offset % period;
            if (phase < 0)
                phase += period;
            var index = 0;
            // A dash of length zero where the contour starts is drawn, a dot or a square cap there, as Skia draws it: only
            // an interval the phase is past, or reaches and has length, is skipped.
            while (phase > pattern[index] || (phase == pattern[index] && pattern[index] > 0))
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
                            AddDash(result, piece, simplify, kept);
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
                    piece.AddRange(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(first)[1..]);
                else if (holdingFirst)
                    first.Clear();
                AddDash(result, piece, simplify, kept);
            }
            else if (first.Count > 0)
            {
                AddDash(result, first, simplify, kept);
            }
        }

        return result;
    }

    // A dash with only the points it needs: from each kept point, the line runs to the furthest point that leaves every
    // point skipped on the way within tolerance of it. The dash's ends are always kept.
    private static void AddDash(PolylineSet result, List<Vector2> dash, float tolerance, List<Vector2> kept)
    {
        var points = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(dash);
        kept.Clear();
        kept.Add(points[0]);
        var anchor = 0;
        for (var candidate = 2; candidate < points.Length; candidate++)
        {
            if (WithinChord(points, anchor, candidate, tolerance))
                continue;
            anchor = candidate - 1;
            kept.Add(points[anchor]);
        }

        if (points.Length > 1)
            kept.Add(points[^1]);
        result.AddContour(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(kept), false);
    }

    // Whether every point strictly between from and to lies within tolerance of the segment between them.
    private static bool WithinChord(ReadOnlySpan<Vector2> points, int from, int to, float tolerance)
    {
        var start = points[from];
        var chord = points[to] - start;
        var lengthSquared = chord.LengthSquared();
        for (var i = from + 1; i < to; i++)
        {
            var offset = points[i] - start;
            var along = lengthSquared > 0 ? Math.Clamp(Vector2.Dot(offset, chord) / lengthSquared, 0f, 1f) : 0f;
            if (Vector2.DistanceSquared(offset, chord * along) > tolerance * tolerance)
                return false;
        }

        return true;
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
