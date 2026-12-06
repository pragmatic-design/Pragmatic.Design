using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A stroke as the outline of the band it covers, for the non-zero fill: each side of a polyline offset by half the
///     width, one side forward and the other back, so the band winds once. On the outside of a turn the join is drawn, a
///     miter, an arc or a bevel. On the inside the two edges stop where they cross, which keeps the outline simple and the
///     coverage exact. When that point lies past the end of a segment, too short for the width, the edges go through the
///     corner itself, as Skia's do, and there the band overlaps itself. An open polyline is closed by its two caps; a
///     closed one is two loops, the outer and the inner edge. A polyline of one point is a dot, round or square.
/// </summary>
internal static class Stroker
{
    // Two directions this close to parallel are taken as one, and a turn this close to half a circle as a reversal.
    private const float Parallel = 1e-6f;

    public static void Stroke<TSink>(PolylineSet set, StrokeStyle style, float tolerance, TSink sink, StrokeScratch scratch) where TSink : ILineSink
    {
        var half = style.Width / 2;
        var left = scratch.Left;
        var right = scratch.Right;
        foreach (var contour in set.Contours)
        {
            var points = set.Points(contour);
            left.Clear();
            right.Clear();
            if (points.Length == 1)
            {
                Dot(left, points[0], style.Cap, half, tolerance);
                Emit(sink, left, reversed: false);
            }
            else if (contour.Closed)
            {
                Closed(points, style, half, tolerance, left, right);
                Emit(sink, left, reversed: false);
                Emit(sink, right, reversed: true);
            }
            else
            {
                Open(points, style, half, tolerance, left, right);
                if (left.Count >= 3 && Vouched(points, style, half))
                    sink.DeclareSimple();
                Emit(sink, left, reversed: false);
            }
        }
    }

    // One loop: the left edge forward, the end cap, the right edge back, the start cap.
    private static void Open(ReadOnlySpan<Vector2> points, StrokeStyle style, float half, float tolerance, List<Vector2> left, List<Vector2> right)
    {
        var first = Direction(points[0], points[1]);
        left.Add(points[0] + Normal(first) * half);
        right.Add(points[0] - Normal(first) * half);
        for (var i = 1; i < points.Length - 1; i++)
        {
            var before = points[i] - points[i - 1];
            var after = points[i + 1] - points[i];
            Join(left, points[i], before, after, 1f, style, half, tolerance);
            Join(right, points[i], before, after, -1f, style, half, tolerance);
        }

        var last = Direction(points[^2], points[^1]);
        left.Add(points[^1] + Normal(last) * half);
        right.Add(points[^1] - Normal(last) * half);
        Cap(left, points[^1], last, style.Cap, half, tolerance);
        right.Reverse();
        left.AddRange(right);
        Cap(left, points[0], -first, style.Cap, half, tolerance);
    }

    private static void Closed(ReadOnlySpan<Vector2> points, StrokeStyle style, float half, float tolerance, List<Vector2> left, List<Vector2> right)
    {
        for (var i = 0; i < points.Length; i++)
        {
            var previous = points[(i + points.Length - 1) % points.Length];
            var next = points[(i + 1) % points.Length];
            Join(left, points[i], points[i] - previous, next - points[i], 1f, style, half, tolerance);
            Join(right, points[i], points[i] - previous, next - points[i], -1f, style, half, tolerance);
        }
    }

    // The corner at point, from the edge offset to one side (+1 left, −1 right) of the segment before to that of the
    // segment after.
    private static void Join(List<Vector2> edge, Vector2 point, Vector2 before, Vector2 after, float side, StrokeStyle style, float half, float tolerance)
    {
        var lengthBefore = before.Length();
        var lengthAfter = after.Length();
        var d0 = before / lengthBefore;
        var d1 = after / lengthAfter;
        var n0 = Normal(d0) * side;
        var n1 = Normal(d1) * side;
        var a0 = point + n0 * half;
        var a1 = point + n1 * half;
        var cross = d0.X * d1.Y - d0.Y * d1.X;
        var dot = Vector2.Dot(d0, d1);
        var straight = MathF.Abs(cross) < Parallel;
        if (straight && dot > 0)
        {
            edge.Add(a1);
            return;
        }

        // The normal is the direction turned a quarter towards positive cross products: a turn that way bends towards it.
        // A reversal turns both ways at once; its join goes on the left edge only, or the two edges would each draw it and
        // the band would wind twice there.
        var outside = straight ? side > 0 : side * cross < 0;
        var denominator = 1 + dot;
        if (!outside)
        {
            if (denominator > Parallel)
            {
                var corner = point + (n0 + n1) * (half / denominator);
                if (Vector2.Dot(point - corner, d0) <= lengthBefore && Vector2.Dot(corner - point, d1) <= lengthAfter)
                {
                    edge.Add(corner);
                    return;
                }
            }

            edge.Add(a0);
            edge.Add(point);
            edge.Add(a1);
            return;
        }

        switch (style.Join)
        {
            // The miter's length over the width is 1 / cos(φ / 2), φ the angle between the normals; cos(φ / 2)² = (1 + dot) / 2.
            case LineJoin.Miter when denominator > Parallel && 2 / denominator <= style.MiterLimit * style.MiterLimit:
                edge.Add(point + (n0 + n1) * (half / denominator));
                return;
            case LineJoin.Round:
                edge.Add(a0);
                var turn = straight ? -MathF.PI : MathF.Atan2(n0.X * n1.Y - n0.Y * n1.X, Vector2.Dot(n0, n1));
                Arc(edge, point, n0, turn, half, tolerance);
                edge.Add(a1);
                return;
            default:
                edge.Add(a0);
                edge.Add(a1);
                return;
        }
    }

    // The points between an end's corner at point + normal · half and the other at point − normal · half, the normal a
    // quarter turn from outward: none for a butt, the square's two outer corners, or a half circle through outward.
    private static void Cap(List<Vector2> outline, Vector2 point, Vector2 outward, LineCap cap, float half, float tolerance)
    {
        var normal = Normal(outward);
        if (cap == LineCap.Square)
        {
            outline.Add(point + (normal + outward) * half);
            outline.Add(point + (outward - normal) * half);
        }
        else if (cap == LineCap.Round)
        {
            Arc(outline, point, normal, -MathF.PI, half, tolerance);
        }
    }

    private static void Dot(List<Vector2> outline, Vector2 point, LineCap cap, float half, float tolerance)
    {
        if (cap == LineCap.Square)
        {
            outline.Add(point + new Vector2(-half, -half));
            outline.Add(point + new Vector2(half, -half));
            outline.Add(point + new Vector2(half, half));
            outline.Add(point + new Vector2(-half, half));
        }
        else if (cap == LineCap.Round)
        {
            outline.Add(point + new Vector2(half, 0));
            Arc(outline, point, Vector2.UnitX, 2 * MathF.PI, half, tolerance);
        }
    }

    // The points strictly between the start and the end of an arc around centre, from the unit direction from, turning by
    // angle radians: as many as keep each chord within tolerance of the circle.
    private static void Arc(List<Vector2> edge, Vector2 centre, Vector2 from, float angle, float radius, float tolerance)
    {
        var step = tolerance < radius ? 2 * MathF.Acos(1 - tolerance / radius) : MathF.PI / 2;
        var steps = (int)Math.Clamp(MathF.Ceiling(MathF.Abs(angle) / step), 1, 4096);
        for (var k = 1; k < steps; k++)
        {
            var (sin, cos) = MathF.SinCos(angle * k / steps);
            edge.Add(centre + new Vector2(from.X * cos - from.Y * sin, from.X * sin + from.Y * cos) * radius);
        }
    }

    // Past this many segments an open polyline is not vouched for: every pair of them is measured.
    private const int MostVouched = 64;

    // What Vouched leaves of a length, and of the distance two bands keep, for the rounding of the points Join works out:
    // a corner Join keeps on the edge only just is not vouched for.
    private const float Margin = 1e-3f;

    // Whether the band of an open polyline is a simple outline, so its rows need no search for overlaps (#1098). It is when
    // every inner corner is the crossing of the two edges, within both segments, and two segments that do not meet are
    // further apart than their bands reach: half the width, or the miter's or a square cap's corner, on each.
    // The second also keeps the inner edge from running back along a short segment, where the corners at its two ends, on
    // the same side, take more than its length (Join keeps both, each within it): then the inner edges of the segments
    // either side pass through one point, and those two segments are within a width of each other.
    private static bool Vouched(ReadOnlySpan<Vector2> points, StrokeStyle style, float half)
    {
        var segments = points.Length - 1;
        if (segments < 1 || segments > MostVouched)
            return false;

        for (var i = 1; i < points.Length - 1; i++)
        {
            var (before, after) = (points[i] - points[i - 1], points[i + 1] - points[i]);
            var (lengthBefore, lengthAfter) = (before.Length(), after.Length());
            if (!(lengthBefore > 0) || !(lengthAfter > 0))
                return false;
            var (d0, d1) = (before / lengthBefore, after / lengthAfter);
            var cross = d0.X * d1.Y - d0.Y * d1.X;
            var dot = Vector2.Dot(d0, d1);
            if (MathF.Abs(cross) < Parallel)
            {
                if (dot < 0)
                    return false;
                continue;
            }

            var denominator = 1 + dot;
            if (!(denominator > Parallel))
                return false;
            // The corner is (n0 + n1) · half / (1 + dot) from the point, which stands half · |cross| / (1 + dot) along each.
            var retreat = half * MathF.Abs(cross) / denominator;
            if (retreat > (1 - Margin) * lengthBefore || retreat > (1 - Margin) * lengthAfter)
                return false;
        }

        var reach = half * MathF.Max(style.Join == LineJoin.Miter ? style.MiterLimit : 1, style.Cap == LineCap.Square ? MathF.Sqrt(2) : 1);
        var apart = 2 * (1 + Margin) * reach;
        for (var i = 0; i < segments; i++)
        {
            for (var j = i + 2; j < segments; j++)
            {
                if (Distance(points[i], points[i + 1], points[j], points[j + 1]) <= apart)
                    return false;
            }
        }

        return true;
    }

    // The distance between two segments: 0 when they cross, else the least of each end's distance to the other.
    private static float Distance(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
    {
        if (Side(a, b, c) * Side(a, b, d) < 0 && Side(c, d, a) * Side(c, d, b) < 0)
            return 0;
        return MathF.Min(MathF.Min(ToSegment(a, c, d), ToSegment(b, c, d)), MathF.Min(ToSegment(c, a, b), ToSegment(d, a, b)));
    }

    // Which side of the line through p and q the point r is on, by the sign.
    private static float Side(Vector2 p, Vector2 q, Vector2 r) => (q.X - p.X) * (r.Y - p.Y) - (q.Y - p.Y) * (r.X - p.X);

    private static float ToSegment(Vector2 p, Vector2 a, Vector2 b)
    {
        var ab = b - a;
        var t = Math.Clamp(Vector2.Dot(p - a, ab) / ab.LengthSquared(), 0f, 1f);
        return Vector2.Distance(p, a + ab * t);
    }

    private static void Emit<TSink>(TSink sink, List<Vector2> outline, bool reversed) where TSink : ILineSink
    {
        if (outline.Count < 3)
            return;
        if (reversed)
            outline.Reverse();
        for (var i = 0; i < outline.Count; i++)
            sink.Add(outline[i], outline[(i + 1) % outline.Count]);
    }

    private static Vector2 Direction(Vector2 from, Vector2 to) => Vector2.Normalize(to - from);

    // A quarter turn towards positive cross products: (x, y) to (−y, x).
    private static Vector2 Normal(Vector2 direction) => new(-direction.Y, direction.X);
}
