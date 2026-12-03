namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     The exact area of a simple polygon inside one pixel, worked out independently of the rasterizer: the polygon is
///     clipped to the pixel's square (Sutherland-Hodgman) and the area of what is left taken by the shoelace formula.
/// </summary>
internal static class ExactArea
{
    public static double InPixel((double X, double Y)[] polygon, int x, int y)
    {
        var points = polygon.ToList();
        points = ClipEdge(points, p => p.X >= x, (a, b) => Cross(a, b, (x - a.X) / (b.X - a.X)));
        points = ClipEdge(points, p => p.X <= x + 1, (a, b) => Cross(a, b, (x + 1 - a.X) / (b.X - a.X)));
        points = ClipEdge(points, p => p.Y >= y, (a, b) => Cross(a, b, (y - a.Y) / (b.Y - a.Y)));
        points = ClipEdge(points, p => p.Y <= y + 1, (a, b) => Cross(a, b, (y + 1 - a.Y) / (b.Y - a.Y)));
        return Area(points);
    }

    private static List<(double X, double Y)> ClipEdge(List<(double X, double Y)> points, Func<(double X, double Y), bool> inside,
        Func<(double X, double Y), (double X, double Y), (double X, double Y)> intersect)
    {
        var result = new List<(double X, double Y)>();
        for (var i = 0; i < points.Count; i++)
        {
            var current = points[i];
            var previous = points[(i + points.Count - 1) % points.Count];
            if (inside(current))
            {
                if (!inside(previous))
                    result.Add(intersect(previous, current));
                result.Add(current);
            }
            else if (inside(previous))
            {
                result.Add(intersect(previous, current));
            }
        }

        return result;
    }

    private static (double X, double Y) Cross((double X, double Y) a, (double X, double Y) b, double t) => (a.X + t * (b.X - a.X), a.Y + t * (b.Y - a.Y));

    private static double Area(List<(double X, double Y)> polygon)
    {
        var sum = 0.0;
        for (var i = 0; i < polygon.Count; i++)
        {
            var (x0, y0) = polygon[i];
            var (x1, y1) = polygon[(i + 1) % polygon.Count];
            sum += x0 * y1 - x1 * y0;
        }

        return Math.Abs(sum) / 2;
    }
}
