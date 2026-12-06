using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Strokes whose band is a polygon this test can write down, against the exact area of that polygon in each pixel
///     (<see cref="ExactArea" />): a thin line, with butt and with square caps, and the frame a rectangle's stroke makes,
///     turned so no edge is on the grid. A white stroke on a transparent float image leaves the coverage in the alpha.
/// </summary>
public class StrokeCoverageIsTheExactAreaTests
{
    private const float Tolerance = 1e-4f;

    [Theory]
    [InlineData(LineCap.Butt)]
    [InlineData(LineCap.Square)]
    public void A_thin_diagonal_line_covers_each_pixel_by_its_area(LineCap cap)
    {
        // A third of a pixel wide, at a slope that crosses every pixel boundary at a different place.
        var (x0, y0, x1, y1, width) = (2.3, 3.1, 58.7, 27.6, 0.35);
        var path = new VectorPath().MoveTo((float)x0, (float)y0).LineTo((float)x1, (float)y1);
        var length = Math.Sqrt((x1 - x0) * (x1 - x0) + (y1 - y0) * (y1 - y0));
        var (dx, dy) = ((x1 - x0) / length, (y1 - y0) / length);
        var (nx, ny) = (-dy * width / 2, dx * width / 2);
        var extend = cap == LineCap.Square ? width / 2 : 0;
        var (sx, sy) = (x0 - dx * extend, y0 - dy * extend);
        var (ex, ey) = (x1 + dx * extend, y1 + dy * extend);
        (double X, double Y)[] band = [(sx + nx, sy + ny), (ex + nx, ey + ny), (ex - nx, ey - ny), (sx - nx, sy - ny)];

        AssertExact(64, 32, path, new StrokeStyle((float)width) { Cap = cap }, (x, y) => ExactArea.InPixel(band, x, y));
    }

    [Theory]
    [InlineData(LineJoin.Miter)]
    [InlineData(LineJoin.Bevel)]
    public void A_turned_rectangles_stroke_is_its_frame(LineJoin join)
    {
        // A rectangle turned by 0.3 radians, stroked 3 pixels wide: the frame between the rectangle grown and shrunk by 1.5,
        // its outer corners mitered (a right angle is within any limit) or cut by the bevel.
        const double half = 1.5;
        var (cos, sin) = (Math.Cos(0.3), Math.Sin(0.3));
        (double X, double Y) Corner(double u, double v) => (32.4 + u * cos - v * sin, 30.7 + u * sin + v * cos);
        var path = new VectorPath();
        (double U, double V)[] corners = [(-20, -12), (20, -12), (20, 12), (-20, 12)];
        for (var i = 0; i < 4; i++)
        {
            var (x, y) = Corner(corners[i].U, corners[i].V);
            if (i == 0)
                path.MoveTo((float)x, (float)y);
            else
                path.LineTo((float)x, (float)y);
        }

        path.Close();
        (double X, double Y)[] inner = [Corner(-20 + half, -12 + half), Corner(20 - half, -12 + half), Corner(20 - half, 12 - half), Corner(-20 + half, 12 - half)];
        (double X, double Y)[] outer = join == LineJoin.Miter
            ? [Corner(-20 - half, -12 - half), Corner(20 + half, -12 - half), Corner(20 + half, 12 + half), Corner(-20 - half, 12 + half)]
            :
            [
                Corner(-20, -12 - half), Corner(20, -12 - half), Corner(20 + half, -12), Corner(20 + half, 12), Corner(20, 12 + half),
                Corner(-20, 12 + half), Corner(-20 - half, 12), Corner(-20 - half, -12),
            ];

        AssertExact(64, 64, path, new StrokeStyle((float)(half * 2)) { Join = join },
            (x, y) => ExactArea.InPixel(outer, x, y) - ExactArea.InPixel(inner, x, y));
    }

    [Theory]
    [InlineData(LineJoin.Miter)]
    [InlineData(LineJoin.Bevel)]
    public void A_short_segment_between_two_inner_turns_on_one_side_covers_the_union_of_its_bands(LineJoin join)
    {
        // A U turned by 0.3 radians: out 26, across 4.6, back 26, two right angles to the left, 7 wide. Each inner corner
        // stands 3.5 back along the short segment, within it, so the stroker keeps both, and the inner edge runs back from
        // the first to the second: the band overlaps itself there. The bands meet across the U, which leaves no gap: the
        // union is the U's outer outline, the two outer corners mitered or cut by the bevel.
        const double half = 3.5;
        const double across = 4.6;
        var (cos, sin) = (Math.Cos(0.3), Math.Sin(0.3));
        (double X, double Y) Corner(double u, double v) => (16.3 + u * cos - v * sin, 12.8 + u * sin + v * cos);
        (double U, double V)[] points = [(0, 0), (26, 0), (26, across), (0, across)];
        var path = new VectorPath();
        for (var i = 0; i < points.Length; i++)
        {
            var (x, y) = Corner(points[i].U, points[i].V);
            if (i == 0)
                path.MoveTo((float)x, (float)y);
            else
                path.LineTo((float)x, (float)y);
        }

        (double X, double Y)[] union = join == LineJoin.Miter
            ? [Corner(0, -half), Corner(26 + half, -half), Corner(26 + half, across + half), Corner(0, across + half)]
            :
            [
                Corner(0, -half), Corner(26, -half), Corner(26 + half, 0), Corner(26 + half, across), Corner(26, across + half),
                Corner(0, across + half),
            ];

        AssertExact(64, 48, path, new StrokeStyle((float)(half * 2)) { Join = join }, (x, y) => ExactArea.InPixel(union, x, y));
    }

    private static void AssertExact(int width, int height, VectorPath path, StrokeStyle style, Func<int, int, double> expected)
    {
        using var image = new PixelBuffer(width, height, PixelFormat.RgbaFloat);
        image.Pixels.Clear();

        ImageDrawing.Stroke(image, path, Rgba.White, style);

        var floats = MemoryMarshal.Cast<byte, float>(image.Pixels);
        var covered = 0.0;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var exact = expected(x, y);
                var actual = floats[(y * width + x) * 4 + 3];
                covered += actual;
                Math.Abs(actual - exact).Should().BeLessThanOrEqualTo(Tolerance, $"pixel {x},{y}: {actual} against the exact {exact}");
            }
        }

        covered.Should().BeGreaterThan(1, "the stroke drew something");
    }
}
