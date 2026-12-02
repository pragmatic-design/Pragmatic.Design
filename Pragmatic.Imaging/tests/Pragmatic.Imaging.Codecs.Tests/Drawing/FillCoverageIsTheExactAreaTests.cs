using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     The coverage of a polygon against its exact area in each pixel, which this test works out itself: the polygon is
///     clipped to the pixel's square (Sutherland-Hodgman) and the area of what is left taken by the shoelace formula. A
///     white fill on a transparent float image leaves the coverage in the alpha, unrounded.
/// </summary>
/// <remarks>
///     The accumulation rasterizer is exact for edges that do not cross inside a pixel, which holds for every polygon here;
///     what is left is float rounding, measured below 1e-5.
/// </remarks>
public class FillCoverageIsTheExactAreaTests
{
    private const float Tolerance = 1e-4f;

    [Fact]
    public void A_thin_diagonal_covers_each_pixel_by_its_area()
    {
        // Less than half a pixel wide and at a slope that crosses every pixel boundary at a different place.
        (double X, double Y)[] sliver = [(1.3, 2.1), (60.7, 27.9), (60.7, 28.3), (1.3, 2.5)];

        AssertExact(64, 32, [sliver], FillRule.NonZero);
    }

    [Fact]
    public void A_steep_thin_diagonal_covers_each_pixel_by_its_area()
    {
        (double X, double Y)[] sliver = [(3.2, 0.4), (3.55, 0.4), (21.8, 63.3), (21.45, 63.3)];

        AssertExact(32, 64, [sliver], FillRule.NonZero);
    }

    [Fact]
    public void A_triangle_with_vertices_inside_pixels_covers_each_by_its_area()
    {
        (double X, double Y)[] triangle = [(2.25, 30.6), (17.8, 1.15), (29.4, 22.05)];

        AssertExact(32, 32, [triangle], FillRule.NonZero);
    }

    [Fact]
    public void A_polygon_past_every_edge_covers_what_falls_inside()
    {
        (double X, double Y)[] polygon = [(-7.3, 3.2), (12.6, -5.1), (40.2, 14.7), (18.9, 38.4), (-3.1, 26.6)];

        AssertExact(32, 32, [polygon], FillRule.NonZero);
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void A_contour_inside_another_turning_the_same_way_follows_the_rule(FillRule rule)
    {
        (double X, double Y)[] outer = [(2.3, 2.7), (29.6, 3.1), (28.8, 29.4), (3.4, 28.2)];
        (double X, double Y)[] inner = [(9.6, 10.2), (21.3, 9.85), (20.7, 21.4), (10.1, 20.6)];

        AssertExact(32, 32, [outer, inner], rule);
    }

    private static void AssertExact(int width, int height, (double X, double Y)[][] contours, FillRule rule)
    {
        using var image = new PixelBuffer(width, height, PixelFormat.RgbaFloat);
        image.Pixels.Clear();
        var path = new VectorPath();
        foreach (var contour in contours)
        {
            path.MoveTo((float)contour[0].X, (float)contour[0].Y);
            foreach (var (x, y) in contour.Skip(1))
                path.LineTo((float)x, (float)y);
            path.Close();
        }

        ImageDrawing.Fill(image, path, Rgba.White, rule);

        var floats = MemoryMarshal.Cast<byte, float>(image.Pixels);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var expected = Expected(contours, rule, x, y);
                var actual = floats[(y * width + x) * 4 + 3];
                Math.Abs(actual - expected).Should().BeLessThanOrEqualTo(Tolerance, $"pixel {x},{y}: {actual} against the exact {expected}");
            }
        }
    }

    // The contours here are each simple, and a second one lies wholly inside the first: so a pixel's coverage is the outer
    // area alone under non-zero (both turn the same way), and the outer less the inner under even-odd.
    private static double Expected((double X, double Y)[][] contours, FillRule rule, int x, int y)
    {
        var outer = Area(Clip(contours[0], x, y));
        if (contours.Length == 1 || rule == FillRule.NonZero)
            return outer;
        return outer - Area(Clip(contours[1], x, y));
    }

    private static List<(double X, double Y)> Clip((double X, double Y)[] polygon, int x, int y)
    {
        var points = polygon.ToList();
        points = ClipEdge(points, p => p.X >= x, (a, b) => Cross(a, b, (x - a.X) / (b.X - a.X)));
        points = ClipEdge(points, p => p.X <= x + 1, (a, b) => Cross(a, b, (x + 1 - a.X) / (b.X - a.X)));
        points = ClipEdge(points, p => p.Y >= y, (a, b) => Cross(a, b, (y - a.Y) / (b.Y - a.Y)));
        return ClipEdge(points, p => p.Y <= y + 1, (a, b) => Cross(a, b, (y + 1 - a.Y) / (b.Y - a.Y)));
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
