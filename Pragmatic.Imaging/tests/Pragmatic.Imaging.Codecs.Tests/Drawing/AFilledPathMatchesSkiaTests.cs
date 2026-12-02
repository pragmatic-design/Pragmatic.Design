using System.Numerics;
using System.Runtime.InteropServices;
using Pragmatic.Imaging.Codecs.Drawing;
using Pragmatic.Testing.Assertions;
using Pragmatic.Testing.Visual;
using SkiaSharp;

namespace Pragmatic.Imaging.Codecs.Tests.Drawing;

/// <summary>
///     Filled paths against Skia's anti-aliased fill, the oracle: each scene is built once as a <see cref="VectorPath" />
///     and once as an <see cref="SKPath" /> from the same calls, filled over the same background, and the two compared
///     premultiplied, as Skia holds them.
/// </summary>
/// <remarks>
///     <para>
///         Skia's coverage is not exact area: it samples each pixel on a sub-pixel grid and flattens curves more coarsely.
///         Measured against the exact area of each scene's curves (below), Skia is off by up to 70 steps on a curve, 96 at
///         the crossings of the pentagram, 12 to 14 along straight edges; this code by up to 24 on a curve and 0 on lines.
///         So against Skia a scene is held to the SSIM of #987, 0.98 (the lowest measured is 0.9987), and to a mean
///         difference of 0.25 steps a sample (the highest measured is 0.12), not to a largest difference, which would
///         measure Skia.
///     </para>
///     <para>
///         The largest difference is held against the scene filled with curves cut 100 times finer: the exact area,
///         since <see cref="FillCoverageIsTheExactAreaTests" /> shows the lines are filled by their exact area, of lines
///         within a thousandth of a pixel of each curve. A chord within <see cref="ImageDrawing.CurveTolerance" /> of its
///         curve moves the edge of a pixel by that much along at most √2 of it, so no sample moves by more than
///         0.1 · √2 · 255, 36 steps; the largest measured is 24.
///     </para>
/// </remarks>
public class AFilledPathMatchesSkiaTests
{
    private const int Size = 256;
    private const double MinSsim = 0.98;
    private const double Mean = 0.25;
    private const float FineTolerance = 0.001f;
    private const int CurveWorst = 36;

    public static TheoryData<string> Scenes() => new(SceneNames);

    private static readonly string[] SceneNames =
    [
        "triangle", "ellipse", "rotated-ellipse", "quadratic", "cubic", "arcs", "pentagram-nonzero", "pentagram-evenodd",
        "hole-nonzero", "hole-evenodd", "same-direction-nonzero", "off-the-edges", "translucent", "sliver",
    ];

    [Theory]
    [MemberData(nameof(Scenes))]
    public void A_scene_over_white_matches_skia(string scene)
    {
        using var image = Background(Size, Size, new Rgba(255, 255, 255));
        using var path = Build(scene, out var colour, out var rule);
        using var skiaPath = path.Skia(rule);
        var expected = Skia(image, skiaPath, colour);

        ImageDrawing.Fill(image, path.Ours, colour, rule);

        AssertClose(Premultiplied(image), expected, scene);
    }

    [Theory]
    [MemberData(nameof(Scenes))]
    public void A_scene_strays_from_its_exact_area_by_no_more_than_the_curve_tolerance(string scene)
    {
        using var image = Background(Size, Size, new Rgba(255, 255, 255));
        using var fine = Background(Size, Size, new Rgba(255, 255, 255));
        using var path = Build(scene, out var colour, out var rule);

        ImageDrawing.Fill(image, path.Ours, colour, rule);
        ImageDrawing.FillWithin(fine, path.Ours, colour, rule, FineTolerance);

        VisualComparison.AssertSimilar(new RgbaImage(Size, Size, Premultiplied(image)), new RgbaImage(Size, Size, Premultiplied(fine)),
            new VisualThresholds { MaxAbsolute = CurveWorst }, $"{scene} against its exact area");
    }

    [Fact]
    public void A_scene_over_a_transparent_image_matches_skia_premultiplied()
    {
        using var image = Background(Size, Size, Rgba.Transparent);
        using var path = Build("cubic", out _, out var rule);
        var colour = new Rgba(30, 120, 200, 180);
        using var skiaPath = path.Skia(rule);
        var expected = Skia(image, skiaPath, colour);

        ImageDrawing.Fill(image, path.Ours, colour, rule);

        AssertClose(Premultiplied(image), expected, "cubic over transparent");
    }

    [Theory]
    [InlineData(PixelFormat.Rgba16)]
    [InlineData(PixelFormat.RgbaFloat)]
    public void Sixteen_bit_and_float_images_take_the_eight_bit_result(PixelFormat format)
    {
        using var eight = Background(Size, Size, new Rgba(240, 200, 40, 160));
        using var deep = Deepen(eight, format);
        using var path = Build("translucent", out var colour, out var rule);

        ImageDrawing.Fill(eight, path.Ours, colour, rule);
        ImageDrawing.Fill(deep, path.Ours, colour, rule);

        using var back = PixelConversion.ToRgba8(deep);
        var expected = eight.Pixels;
        var actual = back.Pixels;
        for (var i = 0; i < expected.Length; i++)
            Math.Abs(actual[i] - expected[i]).Should().BeLessThanOrEqualTo(1, $"{format} at sample {i}");
    }

    [Fact]
    public void A_grey_image_takes_the_luma_of_the_colour_result()
    {
        using var colourImage = Background(64, 64, new Rgba(90, 90, 90));
        using var grey = new PixelBuffer(64, 64, PixelFormat.Gray8);
        grey.Pixels.Fill(90);
        var path = new VectorPath().AddEllipse(30.3f, 28.6f, 20.2f, 14.7f);
        var fill = new Rgba(250, 30, 60, 200);

        ImageDrawing.Fill(colourImage, path, fill);
        ImageDrawing.Fill(grey, path, fill);

        for (var i = 0; i < grey.Pixels.Length; i++)
        {
            var c = colourImage.Pixels.Slice(i * 4, 3);
            var luma = 0.299 * c[0] + 0.587 * c[1] + 0.114 * c[2];
            Math.Abs(grey.Pixels[i] - luma).Should().BeLessThanOrEqualTo(1.0, $"pixel {i}");
        }
    }

    [Fact]
    public void An_argument_outside_its_range_is_refused()
    {
        using var image = new PixelBuffer(8, 8);
        var path = new VectorPath();

        Assert.Throws<ArgumentOutOfRangeException>(() => ImageDrawing.Fill(image, new VectorPath().AddRectangle(0, 0, 4, 4), Rgba.Black, (FillRule)2));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.MoveTo(float.NaN, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.LineTo(0, float.PositiveInfinity));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.CubicTo(0, 0, float.NaN, 0, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.ArcTo(float.NaN, 1, 0, false, true, 1, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => path.Transform(new Matrix3x2(float.NaN, 0, 0, 1, 0, 0)));
        path.IsEmpty.Should().BeTrue();
    }

    [Fact]
    public void A_path_wholly_outside_or_empty_changes_nothing()
    {
        using var image = Background(64, 64, new Rgba(10, 20, 30));
        var before = image.Pixels.ToArray();

        ImageDrawing.Fill(image, new VectorPath().AddRectangle(70, 10, 20, 20), Rgba.Black);
        ImageDrawing.Fill(image, new VectorPath().AddRectangle(-30, -30, 20, 20), Rgba.Black);
        ImageDrawing.Fill(image, new VectorPath(), Rgba.Black);
        ImageDrawing.Fill(image, new VectorPath().MoveTo(5, 5).LineTo(40, 40), Rgba.Black);
        ImageDrawing.Fill(image, new VectorPath().AddRectangle(10, 10, 20, 20), Rgba.Transparent);

        image.Pixels.ToArray().Should().Equal(before);
    }

    [Fact]
    public void A_shape_covering_whole_pixels_writes_the_colour_exactly()
    {
        using var image = Background(16, 16, new Rgba(255, 255, 255));

        ImageDrawing.Fill(image, new VectorPath().AddRectangle(4, 4, 8, 8), new Rgba(200, 10, 90));

        for (var y = 0; y < 16; y++)
        {
            for (var x = 0; x < 16; x++)
            {
                var inside = x is >= 4 and < 12 && y is >= 4 and < 12;
                var pixel = image.Pixels.Slice((y * 16 + x) * 4, 4).ToArray();
                pixel.Should().Equal(inside ? [200, 10, 90, 255] : [255, 255, 255, 255], $"pixel {x},{y}");
            }
        }
    }

    // The scenes. Coordinates fall between pixel centres on purpose, so every edge is anti-aliased.
    private static TwinPath Build(string scene, out Rgba colour, out FillRule rule)
    {
        colour = new Rgba(20, 60, 160);
        rule = FillRule.NonZero;
        var path = new TwinPath();
        switch (scene)
        {
            case "triangle":
                path.MoveTo(20.3f, 230.7f).LineTo(128.6f, 18.2f).LineTo(240.1f, 200.45f).Close();
                break;
            case "ellipse":
                path.Ellipse(128.4f, 120.7f, 100.2f, 60.35f);
                break;
            case "rotated-ellipse":
                path.Ellipse(0, 0, 110, 40).Transform(Matrix3x2.CreateRotation(0.6f) * Matrix3x2.CreateTranslation(128.3f, 128.6f));
                break;
            case "quadratic":
                path.MoveTo(10.5f, 240.2f).QuadraticTo(128.3f, -80.7f, 245.6f, 240.2f).QuadraticTo(128.2f, 120.3f, 10.5f, 240.2f).Close();
                break;
            case "cubic":
                path.MoveTo(30.2f, 200.6f).CubicTo(-20.4f, 20.1f, 260.3f, 10.8f, 210.7f, 190.2f)
                    .CubicTo(160.1f, 260.4f, 100.6f, 130.3f, 30.2f, 200.6f).Close();
                break;
            case "arcs":
                path.MoveTo(128.5f, 128.5f).LineTo(228.5f, 128.5f).ArcTo(100, 100, 0, false, true, 128.5f, 228.5f).Close();
                path.MoveTo(20.2f, 60.3f).ArcTo(50, 25, 30, true, false, 110.7f, 40.1f).Close();
                break;
            case "pentagram-nonzero":
            case "pentagram-evenodd":
                Pentagram(path, 128.3f, 130.6f, 115.2f);
                rule = scene.EndsWith("evenodd", StringComparison.Ordinal) ? FillRule.EvenOdd : FillRule.NonZero;
                break;
            case "hole-nonzero":
            case "hole-evenodd":
                // The outer contour clockwise, the inner one anticlockwise: a hole under both rules.
                path.MoveTo(20.5f, 20.5f).LineTo(236.3f, 20.5f).LineTo(236.3f, 236.3f).LineTo(20.5f, 236.3f).Close();
                path.MoveTo(80.25f, 80.25f).LineTo(80.25f, 170.75f).LineTo(170.75f, 170.75f).LineTo(170.75f, 80.25f).Close();
                rule = scene.EndsWith("evenodd", StringComparison.Ordinal) ? FillRule.EvenOdd : FillRule.NonZero;
                break;
            case "same-direction-nonzero":
                // Both clockwise: non-zero fills the inner one too.
                path.Rectangle(20.5f, 20.5f, 215.8f, 215.8f).Ellipse(128.4f, 128.4f, 50.3f, 50.3f);
                break;
            case "off-the-edges":
                path.MoveTo(-60.3f, 40.2f).LineTo(300.7f, -20.4f).LineTo(310.1f, 290.6f).LineTo(-40.8f, 220.3f).Close();
                path.Ellipse(-10.2f, 128.4f, 60.3f, 80.6f);
                rule = FillRule.EvenOdd;
                break;
            case "translucent":
                path.Ellipse(100.3f, 110.6f, 80.2f, 80.7f).Ellipse(160.4f, 150.2f, 80.6f, 70.1f);
                colour = new Rgba(200, 40, 40, 128);
                break;
            case "sliver":
                // A quarter of a pixel wide, along a shallow diagonal: no pixel is ever wholly covered.
                path.MoveTo(5.1f, 20.3f).LineTo(250.6f, 120.8f).LineTo(250.6f, 121.05f).LineTo(5.1f, 20.55f).Close();
                colour = Rgba.Black;
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(scene), scene, "No such scene.");
        }

        return path;
    }

    private static void Pentagram(TwinPath path, float cx, float cy, float radius)
    {
        for (var i = 0; i < 5; i++)
        {
            var angle = -MathF.PI / 2 + i * 4 * MathF.PI / 5;
            var (x, y) = (cx + radius * MathF.Cos(angle), cy + radius * MathF.Sin(angle));
            if (i == 0)
                path.MoveTo(x, y);
            else
                path.LineTo(x, y);
        }

        path.Close();
    }

    private static byte[] Skia(PixelBuffer background, SKPath path, Rgba colour)
    {
        var info = new SKImageInfo(background.Width, background.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var bitmap = new SKBitmap(info);
        Marshal.Copy(Premultiplied(background), 0, bitmap.GetPixels(), background.ByteLength);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = new SKColor(colour.R, colour.G, colour.B, colour.A) })
            canvas.DrawPath(path, paint);

        var result = new byte[bitmap.ByteCount];
        Marshal.Copy(bitmap.GetPixels(), result, 0, result.Length);
        return result;
    }

    private static void AssertClose(byte[] actual, byte[] expected, string scene)
    {
        VisualComparison.AssertSimilar(new RgbaImage(Size, Size, actual), new RgbaImage(Size, Size, expected),
            new VisualThresholds { MinSsimLuma = MinSsim }, scene);
        var total = 0L;
        for (var i = 0; i < actual.Length; i++)
            total += Math.Abs(actual[i] - expected[i]);
        ((double)total / actual.Length).Should().BeLessThanOrEqualTo(Mean, scene);
    }

    private static PixelBuffer Background(int width, int height, Rgba colour)
    {
        var image = new PixelBuffer(width, height);
        var pixels = image.Pixels;
        for (var i = 0; i < pixels.Length; i += 4)
        {
            pixels[i] = colour.R;
            pixels[i + 1] = colour.G;
            pixels[i + 2] = colour.B;
            pixels[i + 3] = colour.A;
        }

        return image;
    }

    private static PixelBuffer Deepen(PixelBuffer eight, PixelFormat format)
    {
        var deep = new PixelBuffer(eight.Width, eight.Height, format);
        if (format == PixelFormat.Rgba16)
        {
            var words = MemoryMarshal.Cast<byte, ushort>(deep.Pixels);
            for (var i = 0; i < eight.Pixels.Length; i++)
                words[i] = (ushort)(eight.Pixels[i] * 257);
        }
        else
        {
            var floats = MemoryMarshal.Cast<byte, float>(deep.Pixels);
            for (var i = 0; i < eight.Pixels.Length; i++)
                floats[i] = eight.Pixels[i] / 255f;
        }

        return deep;
    }

    private static byte[] Premultiplied(PixelBuffer image)
    {
        var pixels = image.Pixels;
        var result = new byte[pixels.Length];
        for (var i = 0; i < pixels.Length; i += 4)
        {
            var a = pixels[i + 3];
            for (var c = 0; c < 3; c++)
                result[i + c] = (byte)((pixels[i + c] * a + 127) / 255);
            result[i + 3] = a;
        }

        return result;
    }
}
