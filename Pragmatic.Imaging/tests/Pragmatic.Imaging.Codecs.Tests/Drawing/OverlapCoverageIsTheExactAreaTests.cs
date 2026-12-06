using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     A path that overlaps itself, against the exact area of the union the fill rule covers, in each pixel: the union's
///     outline is worked out here, clipped to the pixel's square and measured (<see cref="ExactArea" />). A white draw on a
///     transparent float image leaves the coverage in the alpha, unrounded.
/// </summary>
/// <remarks>
///     Summing the areas of the overlapping parts before the rule is applied counts the overlap twice in the pixels along
///     its edges: up to a whole pixel's coverage too much (#1098).
/// </remarks>
public class OverlapCoverageIsTheExactAreaTests
{
    private const float Tolerance = 1e-4f;

    [Fact]
    public void A_stroke_that_comes_back_along_itself_covers_each_pixel_by_the_area_of_its_band()
    {
        // Out from a to b and back to c, between them, on the same line: with butt caps and a bevel, which at a full turn
        // adds nothing, the union is the band from a to b.
        (double X, double Y) a = (6.3, 8.7);
        (double X, double Y) b = (55.2, 37.9);
        (double X, double Y) c = (a.X + 0.4 * (b.X - a.X), a.Y + 0.4 * (b.Y - a.Y));
        const double width = 5.5;
        var length = Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Y - a.Y) * (b.Y - a.Y));
        var (nx, ny) = (-(b.Y - a.Y) / length * width / 2, (b.X - a.X) / length * width / 2);
        (double X, double Y)[] band = [(a.X + nx, a.Y + ny), (b.X + nx, b.Y + ny), (b.X - nx, b.Y - ny), (a.X - nx, a.Y - ny)];
        var path = new VectorPath().MoveTo((float)a.X, (float)a.Y).LineTo((float)b.X, (float)b.Y).LineTo((float)c.X, (float)c.Y);

        using var image = Transparent(64, 48);
        ImageDrawing.Stroke(image, path, Rgba.White, new StrokeStyle((float)width) { Join = LineJoin.Bevel, Cap = LineCap.Butt });

        AssertCoverage(image, (x, y) => ExactArea.InPixel(band, x, y));
    }

    [Fact]
    public void A_pentagram_filled_non_zero_covers_each_pixel_by_the_area_of_its_star()
    {
        // Its five lines cross each other: under non-zero the centre is wound twice and covered once, so the union is the star.
        const double radius = 26.3;
        (double X, double Y) centre = (32.4, 31.7);
        var inner = radius * Math.Cos(2 * Math.PI / 5) / Math.Cos(Math.PI / 5);
        var star = new (double X, double Y)[10];
        var path = new VectorPath();
        for (var k = 0; k < 5; k++)
        {
            var angle = -Math.PI / 2 + k * 2 * Math.PI / 5;
            star[2 * k] = (centre.X + radius * Math.Cos(angle), centre.Y + radius * Math.Sin(angle));
            star[2 * k + 1] = (centre.X + inner * Math.Cos(angle + Math.PI / 5), centre.Y + inner * Math.Sin(angle + Math.PI / 5));
            var point = -Math.PI / 2 + 2 * k * 2 * Math.PI / 5;
            var (x, y) = ((float)(centre.X + radius * Math.Cos(point)), (float)(centre.Y + radius * Math.Sin(point)));
            if (k == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        path.Close();
        using var image = Transparent(64, 64);
        ImageDrawing.Fill(image, path, Rgba.White, FillRule.NonZero);

        AssertCoverage(image, (x, y) => ExactArea.InPixel(star, x, y));
    }

    [Theory]
    [InlineData(FillRule.NonZero, 10.65)]
    [InlineData(FillRule.EvenOdd, 10.65)]
    [InlineData(FillRule.NonZero, 24.5)]
    [InlineData(FillRule.EvenOdd, 24.5)]
    public void Two_rectangles_wound_the_same_way_cover_each_pixel_by_the_area_the_rule_gives_them(FillRule rule, double left)
    {
        // At 10.65 the second rectangle's left side is within a pixel of the first's, so one pixel holds windings 0, 1 and 2;
        // at 24.5 the band wound twice is wide, and no pixel holds a 0 beside a 2.
        (double Left, double Top, double Right, double Bottom) first = (10.3, 8.2, 40.6, 30.7);
        (double Left, double Top, double Right, double Bottom) second = (left, 12.4, 50.1, 35.3);
        var path = new VectorPath();
        foreach (var (l, t, r, b) in new[] { first, second })
            path.MoveTo((float)l, (float)t).LineTo((float)r, (float)t).LineTo((float)r, (float)b).LineTo((float)l, (float)b).Close();

        using var image = Transparent(56, 40);
        ImageDrawing.Fill(image, path, Rgba.White, rule);

        var both = (Math.Max(first.Left, second.Left), Math.Max(first.Top, second.Top), Math.Min(first.Right, second.Right),
            Math.Min(first.Bottom, second.Bottom));
        var twice = rule == FillRule.NonZero ? 1 : 2;
        AssertCoverage(image, (x, y) => InPixel(first, x, y) + InPixel(second, x, y) - twice * InPixel(both, x, y));
    }

    private static double InPixel((double Left, double Top, double Right, double Bottom) box, int x, int y) =>
        Math.Max(0, Math.Min(box.Right, x + 1) - Math.Max(box.Left, x)) * Math.Max(0, Math.Min(box.Bottom, y + 1) - Math.Max(box.Top, y));

    private static PixelBuffer Transparent(int width, int height)
    {
        var image = new PixelBuffer(width, height, PixelFormat.RgbaFloat);
        image.Pixels.Clear();
        return image;
    }

    private static void AssertCoverage(PixelBuffer image, Func<int, int, double> expected)
    {
        var floats = MemoryMarshal.Cast<byte, float>(image.Pixels);
        for (var y = 0; y < image.Height; y++)
        {
            for (var x = 0; x < image.Width; x++)
            {
                var area = expected(x, y);
                var actual = floats[(y * image.Width + x) * 4 + 3];
                Math.Abs(actual - area).Should().BeLessThanOrEqualTo(Tolerance, $"pixel {x},{y}: {actual} against the exact {area}");
            }
        }
    }
}
