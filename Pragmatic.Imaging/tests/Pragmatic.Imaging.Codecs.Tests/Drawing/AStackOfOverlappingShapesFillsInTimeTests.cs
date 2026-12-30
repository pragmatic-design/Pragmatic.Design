using System.Diagnostics;
using System.Numerics;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Shapes stacked within a pixel or two of each other, as text squeezed to a few pixels by a horizontal scale of 1% lays
///     its glyphs. The search for overlaps cuts a row into a slab at each end of a line, and the exact area cuts it again at
///     each crossing, every slab sorting the row's lines: with hundreds of lines in one place that was the square or the cube
///     of their number, seconds for a thumbnail. 85 copies put up to 170 lines in a group, few enough to search, crossing too
///     often for the exact cut; 600 copies put 1,200, too many to search at all.
/// </summary>
public class AStackOfOverlappingShapesFillsInTimeTests
{
    private const int Size = 48;
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    [Theory]
    [InlineData(FillRule.NonZero, 85)]
    [InlineData(FillRule.EvenOdd, 85)]
    [InlineData(FillRule.NonZero, 600)]
    [InlineData(FillRule.EvenOdd, 600)]
    public void Shapes_stacked_within_a_pixel_are_filled_in_a_bounded_time(FillRule rule, int copies)
    {
        var path = Path(Shapes(copies));
        using var image = new PixelBuffer(Size, Size);
        var clock = Stopwatch.StartNew();
        ImageDrawing.Fill(image, path, Rgba.White, rule);

        clock.Elapsed.Should().BeLessThan(Limit);
    }

    [Theory]
    [InlineData(FillRule.NonZero)]
    [InlineData(FillRule.EvenOdd)]
    public void A_stack_too_costly_to_cut_is_sampled_close_to_the_area_the_rule_gives_it(FillRule rule)
    {
        // 85 copies take both ways out: rows with a group too large to search, and groups searched whose exact area would
        // cost too much. Against the area sampled 8 × 8 a pixel the difference is that of both samplings. Measured: on
        // average under 0.002 a pixel, at worst 0.14 under even-odd and 0.03 under non-zero; the accumulation these rows
        // fell back to at first missed by up to 0.95, the overlap counted twice.
        var shapes = Shapes(85);
        // A white draw on a transparent float image leaves the coverage in the alpha, unrounded.
        using var image = new PixelBuffer(Size, Size, PixelFormat.RgbaFloat);
        image.Pixels.Clear();
        ImageDrawing.Fill(image, Path(shapes), Rgba.White, rule);

        var pixels = MemoryMarshal.Cast<byte, float>(image.Pixels);
        var (total, worst) = (0.0, 0.0);
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var difference = Math.Abs(pixels[(y * Size + x) * 4 + 3] - Sampled(shapes, x, y, rule));
                (total, worst) = (total + difference, Math.Max(worst, difference));
            }
        }

        (total / (Size * Size)).Should().BeLessThan(0.005);
        worst.Should().BeLessThan(0.2);
    }

    // Twelve-sided shapes, each moved a little right and down from the last and turned a little, so that each copy's lines
    // end at heights of their own in every row.
    private static Vector2[][] Shapes(int copies)
    {
        var shapes = new Vector2[copies][];
        for (var k = 0; k < copies; k++)
        {
            var (x, y, turn) = (20 + 0.011f * k, 20 + 0.017f * k, 0.003f * k);
            shapes[k] = new Vector2[12];
            for (var i = 0; i < 12; i++)
            {
                var angle = turn + i * MathF.Tau / 12;
                shapes[k][i] = new Vector2(x + 9 * MathF.Cos(angle), y + 9 * MathF.Sin(angle));
            }
        }

        return shapes;
    }

    private static VectorPath Path(Vector2[][] shapes)
    {
        var path = new VectorPath();
        foreach (var shape in shapes)
        {
            path.MoveTo(shape[0].X, shape[0].Y);
            for (var i = 1; i < shape.Length; i++)
                path.LineTo(shape[i].X, shape[i].Y);
            path.Close();
        }

        return path;
    }

    // The share of 8 × 8 points of the pixel the rule covers, from the winding of every shape around each point.
    private static float Sampled(Vector2[][] shapes, int x, int y, FillRule rule)
    {
        var covered = 0;
        for (var sy = 0; sy < 8; sy++)
        {
            for (var sx = 0; sx < 8; sx++)
            {
                var point = new Vector2(x + (sx + 0.5f) / 8, y + (sy + 0.5f) / 8);
                var winding = 0;
                foreach (var shape in shapes)
                    winding += Winding(shape, point);
                if (rule == FillRule.NonZero ? winding != 0 : (winding & 1) != 0)
                    covered++;
            }
        }

        return covered / 64f;
    }

    private static int Winding(Vector2[] shape, Vector2 point)
    {
        var winding = 0;
        for (var i = 0; i < shape.Length; i++)
        {
            var (a, b) = (shape[i], shape[(i + 1) % shape.Length]);
            if (a.Y <= point.Y == b.Y <= point.Y)
                continue;
            var x = a.X + (point.Y - a.Y) * (b.X - a.X) / (b.Y - a.Y);
            if (x > point.X)
                winding += b.Y > a.Y ? 1 : -1;
        }

        return winding;
    }
}
