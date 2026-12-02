using System.Numerics;

namespace Pragmatic.Imaging.Codecs.Drawing;

/// <summary>
///     A path as straight lines, every contour closed. A Bézier is cut into equal steps of its parameter, as many as Wang's
///     formula says keep every point of the curve within the tolerance of the lines that stand for it.
/// </summary>
internal static class PathFlattener
{
    // Enough for a curve thousands of pixels across at the default tolerance; a longer one is cut no finer, so its lines
    // may stray further than the tolerance, never into an unbounded loop.
    private const int MostSteps = 4096;

    public static void Flatten<TSink>(VectorPath path, float tolerance, TSink sink) where TSink : ILineSink
    {
        var verbs = path.Verbs;
        var points = path.Points;
        var next = 0;
        var start = Vector2.Zero;
        var current = Vector2.Zero;
        var open = false;
        foreach (var verb in verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    if (open)
                        sink.Add(current, start);
                    start = current = points[next++];
                    open = true;
                    break;
                case PathVerb.Line:
                    sink.Add(current, points[next]);
                    current = points[next++];
                    break;
                case PathVerb.Quadratic:
                    Quadratic(sink, current, points[next], points[next + 1], tolerance);
                    current = points[next + 1];
                    next += 2;
                    break;
                case PathVerb.Cubic:
                    Cubic(sink, current, points[next], points[next + 1], points[next + 2], tolerance);
                    current = points[next + 2];
                    next += 3;
                    break;
                default:
                    sink.Add(current, start);
                    current = start;
                    open = false;
                    break;
            }
        }

        if (open)
            sink.Add(current, start);
    }

    /// <summary>The path as polylines, each contour open or closed as the path left it, for a stroke.</summary>
    public static void Polylines(VectorPath path, float tolerance, PolylineSet set)
    {
        var points = path.Points;
        var next = 0;
        var current = Vector2.Zero;
        var start = Vector2.Zero;
        foreach (var verb in path.Verbs)
        {
            switch (verb)
            {
                case PathVerb.Move:
                    start = current = points[next++];
                    set.Begin(current);
                    break;
                case PathVerb.Line:
                    set.Add(current, points[next]);
                    current = points[next++];
                    break;
                case PathVerb.Quadratic:
                    Quadratic(set, current, points[next], points[next + 1], tolerance);
                    current = points[next + 1];
                    next += 2;
                    break;
                case PathVerb.Cubic:
                    Cubic(set, current, points[next], points[next + 1], points[next + 2], tolerance);
                    current = points[next + 2];
                    next += 3;
                    break;
                default:
                    set.End(closed: true);
                    current = start;
                    break;
            }
        }

        set.End(closed: false);
    }

    // Wang: n steps of a degree-d curve stay within tolerance when n ≥ sqrt(d(d - 1) / 8 · M / tolerance), M the largest
    // second difference of its control points. For a quadratic d(d - 1) / 8 is 1/4.
    private static void Quadratic<TSink>(TSink sink, Vector2 p0, Vector2 p1, Vector2 p2, float tolerance) where TSink : ILineSink
    {
        var steps = Steps(0.25f * (p0 - 2 * p1 + p2).Length() / tolerance);
        var previous = p0;
        for (var i = 1; i < steps; i++)
        {
            var t = (float)i / steps;
            var u = 1 - t;
            var point = u * u * p0 + 2 * u * t * p1 + t * t * p2;
            sink.Add(previous, point);
            previous = point;
        }

        sink.Add(previous, p2);
    }

    // For a cubic d(d - 1) / 8 is 3/4.
    private static void Cubic<TSink>(TSink sink, Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float tolerance) where TSink : ILineSink
    {
        var second = MathF.Max((p0 - 2 * p1 + p2).Length(), (p1 - 2 * p2 + p3).Length());
        var steps = Steps(0.75f * second / tolerance);
        var previous = p0;
        for (var i = 1; i < steps; i++)
        {
            var t = (float)i / steps;
            var u = 1 - t;
            var point = u * u * u * p0 + 3 * u * u * t * p1 + 3 * u * t * t * p2 + t * t * t * p3;
            sink.Add(previous, point);
            previous = point;
        }

        sink.Add(previous, p3);
    }

    private static int Steps(float squared) => (int)Math.Clamp(MathF.Ceiling(MathF.Sqrt(squared)), 1, MostSteps);
}
