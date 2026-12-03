using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Clips against the exact area of the clipping polygon in each pixel (<see cref="ExactArea" />), and against Skia's
///     anti-aliased <c>ClipPath</c>, one clip and two nested.
/// </summary>
/// <remarks>
///     The mask holds coverage in 8 bits, so against the exact area a pixel may differ by half a step, 0.002, and float
///     rounding. Against Skia the edges differ as for fills, so a scene is held to the SSIM of #987, 0.98, and a mean of
///     0.25 steps: measured 0.99974 and 0.040 with one clip, 0.99974 and 0.039 with two.
/// </remarks>
public class AClipMatchesItsAreaAndSkiaTests
{
    private const int Size = 64;
    private const float Tolerance = 0.5f / 255f + 1e-4f;

    private static readonly (double X, double Y)[] Outer = [(4.3, 6.7), (58.2, 3.1), (55.6, 59.4), (7.8, 52.2)];
    private static readonly (double X, double Y)[] Inner = [(20.4, 18.6), (44.7, 24.3), (30.2, 47.9)];

    [Fact]
    public void A_fill_through_a_clip_covers_each_pixel_by_the_clips_area()
    {
        using var clip = ClipMask.FromPath(Size, Size, Polygon(Outer));

        var alpha = FillEverything(clip);

        AssertExact(alpha, (x, y) => ExactArea.InPixel(Outer, x, y));
    }

    [Fact]
    public void A_clip_inside_a_clip_covers_each_pixel_by_the_inner_area()
    {
        // The inner polygon lies wholly inside the outer one, where the outer covers every pixel whole: their product is the
        // inner's area exactly.
        using var clip = ClipMask.FromPath(Size, Size, Polygon(Outer)).Intersect(Polygon(Inner));

        var alpha = FillEverything(clip);

        AssertExact(alpha, (x, y) => ExactArea.InPixel(Inner, x, y));
    }

    [Fact]
    public void A_clip_reset_to_another_path_covers_each_pixel_by_the_new_area_only()
    {
        // The first clip reaches rows and columns the inner polygon does not, which a reset draws nothing into: what the
        // first clip left there must not show through.
        using var clip = ClipMask.FromPath(Size, Size, Polygon(Outer));

        clip.Reset(Polygon(Inner));

        AssertExact(FillEverything(clip), (x, y) => ExactArea.InPixel(Inner, x, y));
    }

    [Fact]
    public void A_clip_reset_and_narrowed_covers_each_pixel_as_a_new_one()
    {
        using var clip = ClipMask.FromPath(Size, Size, new VectorPath().AddRectangle(0, 0, Size, Size));

        clip.Reset(Polygon(Outer)).Intersect(Polygon(Inner));

        AssertExact(FillEverything(clip), (x, y) => ExactArea.InPixel(Inner, x, y));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_shape_through_one_clip_or_two_matches_skia(bool nested)
    {
        const int size = 256;
        using var image = new PixelBuffer(size, size);
        image.Pixels.Fill(255);
        var shape = new VectorPath().AddEllipse(128.3f, 120.6f, 110.2f, 80.7f);
        var first = new VectorPath().MoveTo(20.3f, 30.6f).LineTo(230.7f, 50.2f).LineTo(200.4f, 240.8f).LineTo(30.1f, 210.5f).Close();
        var second = new VectorPath().AddEllipse(150.6f, 140.2f, 70.4f, 90.3f);
        using var clip = ClipMask.FromPath(size, size, first);
        if (nested)
            clip.Intersect(second);

        var expected = Skia(size, nested);
        ImageDrawing.Fill(image, shape, new Rgba(30, 90, 200), FillRule.NonZero, clip: clip);

        var actual = image.Pixels.ToArray();
        VisualComparison.AssertSimilar(new RgbaImage(size, size, actual), new RgbaImage(size, size, expected),
            new VisualThresholds { MinSsimLuma = 0.98 }, nested ? "two clips" : "one clip");
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        ((double)total / actual.Length).Should().BeLessThanOrEqualTo(0.25);
    }

    [Fact]
    public void A_clip_of_another_size_or_rule_is_refused()
    {
        using var image = new PixelBuffer(8, 8);
        using var clip = ClipMask.FromPath(9, 8, new VectorPath().AddRectangle(0, 0, 4, 4));

        Assert.Throws<ArgumentException>(() => ImageDrawing.Fill(image, new VectorPath().AddRectangle(0, 0, 4, 4), Rgba.Black, clip: clip));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClipMask.FromPath(8, 8, new VectorPath(), (FillRule)2));
        Assert.Throws<ArgumentOutOfRangeException>(() => ClipMask.FromPath(0, 8, new VectorPath()));
        Assert.Throws<ArgumentOutOfRangeException>(() => clip.Reset(new VectorPath(), (FillRule)2));
        clip.Dispose();
        Assert.Throws<ObjectDisposedException>(() => clip.Reset(new VectorPath()));
    }

    private static float[] FillEverything(ClipMask clip)
    {
        using var image = new PixelBuffer(Size, Size, PixelFormat.RgbaFloat);
        image.Pixels.Clear();
        ImageDrawing.Fill(image, new VectorPath().AddRectangle(0, 0, Size, Size), Rgba.White, FillRule.NonZero, clip: clip);
        var floats = MemoryMarshal.Cast<byte, float>(image.Pixels);
        var alpha = new float[Size * Size];
        for (var i = 0; i < alpha.Length; i++)
            alpha[i] = floats[i * 4 + 3];
        return alpha;
    }

    private static void AssertExact(float[] alpha, Func<int, int, double> expected)
    {
        for (var y = 0; y < Size; y++)
        {
            for (var x = 0; x < Size; x++)
            {
                var exact = expected(x, y);
                Math.Abs(alpha[y * Size + x] - exact).Should().BeLessThanOrEqualTo(Tolerance, $"pixel {x},{y}: {alpha[y * Size + x]} against the exact {exact}");
            }
        }
    }

    private static VectorPath Polygon((double X, double Y)[] points)
    {
        var path = new VectorPath().MoveTo((float)points[0].X, (float)points[0].Y);
        foreach (var (x, y) in points.Skip(1))
            path.LineTo((float)x, (float)y);
        return path.Close();
    }

    // The same shape and clips as the test builds, for Skia.
    private static byte[] Skia(int size, bool nested)
    {
        using var bitmap = new SKBitmap(new SKImageInfo(size, size, SKColorType.Rgba8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.White);
            using var first = new SKPathBuilder();
            first.MoveTo(20.3f, 30.6f);
            first.LineTo(230.7f, 50.2f);
            first.LineTo(200.4f, 240.8f);
            first.LineTo(30.1f, 210.5f);
            first.Close();
            using var firstPath = first.Snapshot();
            canvas.ClipPath(firstPath, SKClipOperation.Intersect, true);
            if (nested)
            {
                using var second = new SKPathBuilder();
                second.AddOval(Oval(150.6f, 140.2f, 70.4f, 90.3f), SKPathDirection.Clockwise);
                using var secondPath = second.Snapshot();
                canvas.ClipPath(secondPath, SKClipOperation.Intersect, true);
            }

            using var shape = new SKPathBuilder();
            shape.AddOval(Oval(128.3f, 120.6f, 110.2f, 80.7f), SKPathDirection.Clockwise);
            using var shapePath = shape.Snapshot();
            using var paint = new SKPaint { IsAntialias = true, Color = new SKColor(30, 90, 200) };
            canvas.DrawPath(shapePath, paint);
        }

        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    private static SKRect Oval(float cx, float cy, float rx, float ry) => new(cx - rx, cy - ry, cx + rx, cy + ry);
}
